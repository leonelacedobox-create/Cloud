using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Text;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Logistics.Routes
{
    /// <summary>Estado físico de una ruta.</summary>
    public enum RouteStatus
    {
        /// <summary>Firme en servicio.</summary>
        Open = 0,

        /// <summary>Firme dañado: circulación lenta y más expuesta hasta que la cuadrilla de vías lo repara.</summary>
        Degraded = 1,

        /// <summary>Calzada cortada: intransitable hasta que los zapadores la despejan.</summary>
        Blocked = 2,
    }

    /// <summary>Criterio con que el centro de control elige la ruta a cada destino.</summary>
    public enum RouteCriterion
    {
        /// <summary>Menor tiempo de tránsito, sin atender al riesgo.</summary>
        Fastest = 0,

        /// <summary>Tiempo y riesgo ponderados.</summary>
        Balanced = 1,

        /// <summary>Menor riesgo acumulado, aunque se alargue el tránsito.</summary>
        Safest = 2,
    }

    /// <summary>Situación de una ruta del mapa táctico.</summary>
    public sealed class RouteEdgeState
    {
        internal RouteEdgeState(RouteDefinition definition)
        {
            Definition = definition;
            Opened = !definition.Secondary;
            Road = definition.Road;
            Fortification = 1;
        }

        public RouteDefinition Definition { get; }

        public RouteStatus Status { get; internal set; }

        /// <summary>Cerrada al tráfico por orden del mando (independiente del estado físico).</summary>
        public bool Closed { get; internal set; }

        /// <summary>Actividad hostil observada [0, 1]: multiplica el riesgo y decae con el tiempo.</summary>
        public double Activity { get; internal set; }

        /// <summary>Minutos de reparación pendientes del firme dañado.</summary>
        public double RepairMinutes { get; internal set; }

        /// <summary>Minutos de trabajo de zapadores pendientes para despejar el bloqueo.</summary>
        public double ClearMinutes { get; internal set; }

        /// <summary>Minutos de trabajo que estimaron los zapadores al producirse el bloqueo.</summary>
        public double ClearTotal { get; internal set; }

        /// <summary>Minuto de red en que empezó el estado actual.</summary>
        public long Since { get; internal set; }

        /// <summary>Causa del bloqueo o del daño en curso (índice en las tablas de causas).</summary>
        public int Cause { get; internal set; }

        /// <summary>Fracción del trazado donde está el bloqueo en curso (0.0.38: allí quedan los restos apartados).</summary>
        public double BlockAt { get; internal set; } = 0.5;

        /// <summary>Ya se avisó de actividad hostil elevada (se rearma al remitir).</summary>
        public bool Alerted { get; internal set; }

        /// <summary>Una sección de zapadores trabaja en el bloqueo en este minuto.</summary>
        public bool Clearing { get; internal set; }

        /// <summary>
        /// Vía abierta al tráfico (0.0.37). Las rutas de la red principal lo están siempre; las vías
        /// secundarias, desde que termina su obra de apertura.
        /// </summary>
        public bool Opened { get; internal set; }

        /// <summary>Clase de firme efectiva (0.0.37): la del catálogo o la que dejó un afirmado.</summary>
        public RoadClass Road { get; internal set; }

        /// <summary>Factor del riesgo base por puestos de control (1 sin ellos; 0.0.37).</summary>
        public double Fortification { get; internal set; }

        /// <summary>Riesgo base efectivo: el del catálogo por el factor de los puestos de control.</summary>
        public double BaseRisk => Definition.BaseRisk * Fortification;

        /// <summary>El vehículo puede circular: abierta, ni bloqueada ni cerrada por el mando.</summary>
        public bool Passable => Opened && Status != RouteStatus.Blocked && !Closed;

        /// <summary>
        /// Convoyes en marcha por la ruta al empezar el minuto (0.0.81, en ambos sentidos). Lo recalcula el despacho de
        /// convoyes cada minuto; no se guarda.
        /// </summary>
        public int Traffic { get; internal set; }

        /// <summary>Convoyes que admite la vía sin estorbarse (por su clase de firme efectiva).</summary>
        public int Capacity => RoadClasses.Capacity(Road);

        /// <summary>Carga de la vía: tráfico entre capacidad.</summary>
        public double Load => RoadClasses.Load(Road, Traffic);

        /// <summary>Factor de marcha por congestión (1 sin saturar).</summary>
        public double Congestion => RoadClasses.CongestionFactor(Road, Traffic);

        /// <summary>Avance del despeje [0, 1].</summary>
        public double ClearFraction => ClearTotal <= 0 ? 0 : Math.Max(0, Math.Min(1, 1 - ClearMinutes / ClearTotal));

        /// <summary>
        /// Rótulo de sus avistamientos en el plano, "AVISTAMIENTO EN NACIONAL NORTE (BC–DIN)" (0.0.96): no cambia, se crea con
        /// el primero y lo comparten todos. No se guarda.
        /// </summary>
        internal string SightingText;
    }

    /// <summary>Enlace terrestre de un puesto avanzado con Base Central.</summary>
    public sealed class OutpostLink
    {
        internal OutpostLink(RouteNodeDefinition node)
        {
            Node = node;
        }

        public RouteNodeDefinition Node { get; }

        /// <summary>Sin ruta transitable desde Base Central.</summary>
        public bool Isolated { get; internal set; }

        /// <summary>Minuto de red en que quedó aislado.</summary>
        public long IsolatedSince { get; internal set; }
    }

    /// <summary>
    /// Red de rutas del perímetro (0.0.26): estado de cada tramo del mapa táctico (abierto,
    /// degradado, bloqueado; cerrado por el mando), actividad hostil, trabajo de zapadores,
    /// aislamiento de puestos avanzados y criterio de elección de ruta. Las métricas de cada
    /// tramo (riesgo y horas de tránsito) se derivan aquí para el planificador, la presentación
    /// y, desde 0.0.28, los convoyes.
    /// </summary>
    public sealed class RouteNetworkState : ISaveParticipant, IStateHashContributor
    {
        /// <summary>Autorización que constituye el centro de control de rutas.</summary>
        public const string Unlock = "unl.routes";

        /// <summary>Cadencia de evaluación de incidencias en ruta (minutos de campaña).</summary>
        public const int EventMinutes = 10;

        /// <summary>Intervalo del parte de rutas (6 h de campaña).</summary>
        public const int ReportMinutes = 360;

        /// <summary>Constante de tiempo con que remite la actividad hostil (minutos).</summary>
        public const double ActivityDecayMinutes = 360;

        /// <summary>Actividad que dispara el aviso de actividad hostil elevada.</summary>
        public const double ActivityAlert = 0.5;

        /// <summary>Actividad por debajo de la cual se rearma el aviso.</summary>
        public const double ActivityCalm = 0.2;

        /// <summary>Incremento de actividad por avistamiento.</summary>
        public const double SightingActivity = 0.25;

        /// <summary>Multiplicador de riesgo con actividad hostil máxima: 1 + 2 × actividad.</summary>
        public const double ActivityRiskWeight = 2.0;

        /// <summary>Probabilidad base de avistamiento por evaluación (ruta de riesgo 0,05, amenaza 1, de día).</summary>
        public const double SightingChance = 0.003;

        /// <summary>Probabilidad base de bloqueo por evaluación (ruta de riesgo 0,05, amenaza 1, de día, sin actividad).</summary>
        public const double BlockChance = 0.0002;

        /// <summary>Probabilidad base de daño del firme por evaluación (vía de desgaste 1, sin actividad).</summary>
        public const double DegradeChance = 0.00018;

        /// <summary>Riesgo de referencia de las probabilidades anteriores.</summary>
        public const double ReferenceRisk = 0.05;

        /// <summary>Un firme dañado multiplica la probabilidad de bloqueo.</summary>
        public const double DegradedBlockFactor = 1.5;

        /// <summary>Velocidad relativa sobre firme dañado.</summary>
        public const double DegradedSpeed = 0.6;

        /// <summary>Riesgo relativo sobre firme dañado.</summary>
        public const double DegradedRisk = 1.3;

        /// <summary>Riesgo máximo por tramo.</summary>
        public const double MaxRisk = 0.95;

        /// <summary>Trabajo de despeje de un bloqueo (minutos de sección de zapadores).</summary>
        public const double MinClearMinutes = 180;

        public const double MaxClearMinutes = 540;

        /// <summary>Reparación del firme dañado por la cuadrilla de vías (minutos).</summary>
        public const double MinRepairMinutes = 480;

        public const double MaxRepairMinutes = 1200;

        /// <summary>Secciones de zapadores como máximo.</summary>
        public const int MaxEngineers = 4;

        /// <summary>Causas de bloqueo para los partes de radio.</summary>
        public static readonly string[] BlockCauses =
        {
            "VEHÍCULOS ABANDONADOS SOBRE LA CALZADA",
            "CONCENTRACIÓN DE INFECTADOS SOBRE LA CALZADA",
            "DERRUMBE DE ESTRUCTURA SOBRE LA VÍA",
            "BARRICADA CIVIL ABANDONADA",
            "ARRASTRE DE ESCOMBROS EN PASO INFERIOR",
            "VEHÍCULOS CALCINADOS DE UN CONVOY EMBOSCADO",
        };

        /// <summary>Causa de bloqueo por los restos de un convoy emboscado (0.0.30).</summary>
        public const int WreckCause = 5;

        /// <summary>Causa de bloqueo por vehículos abandonados sobre la calzada (0.0.38: deja restos al despejar).</summary>
        public const int AbandonedCause = 0;

        /// <summary>Causas de daño del firme para los partes de radio.</summary>
        public static readonly string[] DamageCauses =
        {
            "SOCAVÓN EN LA CALZADA",
            "FIRME HUNDIDO POR TRÁFICO PESADO",
            "CUNETA DESBORDADA",
            "RESTOS DE INCENDIO SOBRE EL FIRME",
        };

        private readonly List<RouteEdgeState> _edges = new List<RouteEdgeState>();
        private readonly List<OutpostLink> _outposts = new List<OutpostLink>();
        private readonly Dictionary<string, RouteEdgeState> _byId = new Dictionary<string, RouteEdgeState>(StringComparer.Ordinal);
        private readonly List<RouteEdgeState>[] _adjacency;

        /// <summary>
        /// Búferes de búsqueda del planificador, con un elemento por nodo del catálogo (0.0.96).
        /// El aislamiento de los puestos y los itinerarios de las órdenes permanentes se
        /// recalculan en cada cambio de la red, y cada cálculo creaba sus propias tablas.
        /// <see cref="RoutePlanner.Connected(RouteNetworkState, RouteNodeDefinition, RouteNodeDefinition, RouteVariant, RouteEdgeState)"/>
        /// usa los visitados y la cola; <see cref="RoutePlanner.Plan(RouteNetworkState, RouteNodeDefinition, RouteNodeDefinition, double, RouteCriterion, RouteVariant)"/>,
        /// los visitados, el coste y el tramo de llegada. Ninguno de los dos llama al otro, y cada
        /// uno los prepara al empezar. <see cref="RoutePlanner.Legs"/> deja además en
        /// <see cref="SearchLegs"/> los tramos del camino, del origen al destino.
        /// </summary>
        internal readonly bool[] SearchSeen;

        internal readonly RouteNodeDefinition[] SearchQueue;

        internal readonly double[] SearchCost;

        internal readonly RouteEdgeState[] SearchVia;

        internal readonly RouteEdgeState[] SearchLegs;

        public RouteNetworkState(GameCatalog catalog)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            Catalog = catalog;
            Base = catalog.BaseNode;
            foreach (RouteDefinition r in catalog.Routes)
            {
                var edge = new RouteEdgeState(r);
                _edges.Add(edge);
                _byId[r.Id] = edge;
            }

            _adjacency = new List<RouteEdgeState>[catalog.RouteNodes.Count];
            SearchSeen = new bool[catalog.RouteNodes.Count];
            SearchQueue = new RouteNodeDefinition[catalog.RouteNodes.Count];
            SearchCost = new double[catalog.RouteNodes.Count];
            SearchVia = new RouteEdgeState[catalog.RouteNodes.Count];
            SearchLegs = new RouteEdgeState[catalog.RouteNodes.Count];
            for (int i = 0; i < _adjacency.Length; i++) _adjacency[i] = new List<RouteEdgeState>();
            foreach (RouteEdgeState e in _edges)
            {
                _adjacency[e.Definition.From.Index].Add(e);
                _adjacency[e.Definition.To.Index].Add(e);
            }

            foreach (RouteNodeDefinition n in catalog.RouteNodes)
            {
                if (n.Kind == RouteNodeKind.Outpost) _outposts.Add(new OutpostLink(n));
            }

            Criterion = RouteCriterion.Balanced;
            Engineers = 1;
        }

        public GameCatalog Catalog { get; }

        /// <summary>Nodo de Base Central (null sin red).</summary>
        public RouteNodeDefinition Base { get; }

        public bool HasNetwork => Base != null && _edges.Count > 0;

        public IReadOnlyList<RouteEdgeState> Edges => _edges;

        public IReadOnlyList<OutpostLink> Outposts => _outposts;

        /// <summary>Minutos de red transcurridos desde que se constituyó el centro de control.</summary>
        public long Minute { get; internal set; }

        public RouteCriterion Criterion { get; internal set; }

        /// <summary>Ruta cuyo bloqueo despejan primero los zapadores (null: el más antiguo).</summary>
        public RouteEdgeState ClearingPriority { get; internal set; }

        /// <summary>
        /// Secciones de zapadores sin bloqueo que despejar en este minuto (0.0.37): las toman las obras
        /// de vías. Se recalcula cada minuto antes que las obras; no se guarda.
        /// </summary>
        public int IdleEngineers { get; internal set; }

        /// <summary>Secciones de zapadores disponibles (estadística log.engineers).</summary>
        public int Engineers { get; internal set; }

        /// <summary>Fase del día de la última evaluación (rige el riesgo mostrado).</summary>
        public DayPhase Phase { get; internal set; }

        /// <summary>Multiplicador de riesgo de modificadores (log.risk) en la última evaluación.</summary>
        public double RiskFactor { get; internal set; } = 1;

        /// <summary>Multiplicador de velocidad de modificadores (log.speed) en la última evaluación.</summary>
        public double SpeedFactor { get; internal set; } = 1;

        /// <summary>Multiplicador de velocidad en pistas (log.speed.track, 0.0.81: barro y hielo) en la última evaluación.</summary>
        public double TrackFactor { get; internal set; } = 1;

        /// <summary>Ya se informó de la constitución del centro de control.</summary>
        public bool Announced { get; internal set; }

        /// <summary>Bloqueos, despejes, daños, reparaciones y avistamientos desde el último parte.</summary>
        public int PeriodBlocks { get; internal set; }

        public int PeriodCleared { get; internal set; }

        public int PeriodDamage { get; internal set; }

        public int PeriodRepaired { get; internal set; }

        public int PeriodSightings { get; internal set; }

        /// <summary>Totales de campaña.</summary>
        public int TotalBlocks { get; internal set; }

        public int TotalCleared { get; internal set; }

        public int TotalDamage { get; internal set; }

        public int TotalSightings { get; internal set; }

        /// <summary>Versión de la topología transitable: cambia con cada apertura, cierre, bloqueo o despeje.</summary>
        public int Revision { get; internal set; }

        public RouteEdgeState Edge(string id)
        {
            RouteEdgeState e;
            return id != null && _byId.TryGetValue(id, out e) ? e : null;
        }

        public RouteEdgeState Edge(RouteDefinition definition) => definition != null ? Edge(definition.Id) : null;

        /// <summary>Rutas que salen de un nodo, en orden de catálogo.</summary>
        public IReadOnlyList<RouteEdgeState> EdgesOf(RouteNodeDefinition node) => _adjacency[node.Index];

        public OutpostLink Outpost(RouteNodeDefinition node)
        {
            for (int i = 0; i < _outposts.Count; i++)
            {
                if (_outposts[i].Node == node) return _outposts[i];
            }

            return null;
        }

        /// <summary>Vías abiertas al tráfico en el estado indicado (las secundarias sin abrir no cuentan).</summary>
        public int Count(RouteStatus status)
        {
            int n = 0;
            for (int i = 0; i < _edges.Count; i++)
            {
                if (_edges[i].Opened && _edges[i].Status == status) n++;
            }

            return n;
        }

        /// <summary>Vías secundarias aún sin abrir (0.0.37).</summary>
        public int UnopenedCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _edges.Count; i++)
                {
                    if (!_edges[i].Opened) n++;
                }

                return n;
            }
        }

        public int ClosedCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _edges.Count; i++)
                {
                    if (_edges[i].Closed) n++;
                }

                return n;
            }
        }

        public int IsolatedCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _outposts.Count; i++)
                {
                    if (_outposts[i].Isolated) n++;
                }

                return n;
            }
        }

        /// <summary>Multiplicador de riesgo por fase del día.</summary>
        public static double PhaseRisk(DayPhase phase)
        {
            switch (phase)
            {
                case DayPhase.Dawn: return 1.2;
                case DayPhase.Dusk: return 1.4;
                case DayPhase.Night: return 1.7;
                default: return 1.0;
            }
        }

        /// <summary>Riesgo por tránsito de una ruta con las condiciones de la última evaluación.</summary>
        public double Risk(RouteEdgeState edge) => Risk(edge, Phase);

        /// <summary>Riesgo por tránsito de una ruta en la fase indicada.</summary>
        public double Risk(RouteEdgeState edge, DayPhase phase) => Risk(edge, phase, edge.Fortification);

        /// <summary>Riesgo por tránsito con otro factor de puestos de control (supuestos de obra, 0.0.37).</summary>
        public double Risk(RouteEdgeState edge, DayPhase phase, double fortification)
        {
            RouteDefinition d = edge.Definition;
            double risk = d.BaseRisk * fortification * d.SectorThreat * PhaseRisk(phase) * (1 + ActivityRiskWeight * edge.Activity) * Math.Max(0, RiskFactor);
            if (edge.Status == RouteStatus.Degraded) risk *= DegradedRisk;
            return Math.Max(0, Math.Min(MaxRisk, risk));
        }

        /// <summary>Velocidad efectiva sobre la ruta de un vehículo con la marcha indicada (km/h).</summary>
        public double SpeedOn(RouteEdgeState edge, double vehicleKmh) => SpeedOn(edge, vehicleKmh, edge.Road);

        /// <summary>Velocidad efectiva con otra clase de firme (supuestos de obra, 0.0.37).</summary>
        public double SpeedOn(RouteEdgeState edge, double vehicleKmh, RoadClass road)
        {
            double speed = vehicleKmh * RoadClasses.SpeedFactor(road) * Math.Max(0.05, SpeedFactor);
            if (road == RoadClass.Track) speed *= Math.Max(0.05, TrackFactor);
            if (edge.Status == RouteStatus.Degraded) speed *= DegradedSpeed;
            if (edge.Traffic > 0) speed *= RoadClasses.CongestionFactor(road, edge.Traffic);
            return Math.Max(1e-3, speed);
        }

        /// <summary>Horas de tránsito de la ruta para la marcha indicada.</summary>
        public double Hours(RouteEdgeState edge, double vehicleKmh) => edge.Definition.DistanceKm / SpeedOn(edge, vehicleKmh);

        /// <summary>Aumenta la actividad hostil de una ruta (avistamientos; desde 0.0.30, contactos de convoy).</summary>
        public void RaiseActivity(RouteEdgeState edge, double amount)
        {
            if (edge == null || double.IsNaN(amount) || amount <= 0) return;
            edge.Activity = Math.Min(1, edge.Activity + amount);
        }

        internal void Touch() => Revision++;

        // Búfer de los partes y rótulos de las incidencias en ruta (0.0.96).
        private TextComposer _draft;

        /// <summary>El búfer vacío en que <see cref="RouteIncidents"/> compone cada parte y cada rótulo (0.0.96).</summary>
        internal TextComposer Draft() => (_draft ??= new TextComposer(160)).Begin();

        public string SaveKey => "log.routes";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            root.Set("minute", Minute);
            root.Set("criterion", (int)Criterion);
            root.Set("priority", ClearingPriority != null ? ClearingPriority.Definition.Id : null);
            root.Set("engineers", Engineers);
            root.Set("phase", (int)Phase);
            root.Set("riskFactor", RiskFactor);
            root.Set("speedFactor", SpeedFactor);
            root.Set("trackFactor", TrackFactor);
            root.Set("announced", Announced);
            root.Set("periodBlocks", PeriodBlocks);
            root.Set("periodCleared", PeriodCleared);
            root.Set("periodDamage", PeriodDamage);
            root.Set("periodRepaired", PeriodRepaired);
            root.Set("periodSightings", PeriodSightings);
            root.Set("totalBlocks", TotalBlocks);
            root.Set("totalCleared", TotalCleared);
            root.Set("totalDamage", TotalDamage);
            root.Set("totalSightings", TotalSightings);
            var edges = new JsonArray();
            for (int i = 0; i < _edges.Count; i++)
            {
                RouteEdgeState e = _edges[i];
                var o = new JsonObject();
                o.Set("id", e.Definition.Id);
                o.Set("status", (int)e.Status);
                o.Set("closed", e.Closed);
                o.Set("activity", e.Activity);
                o.Set("repair", e.RepairMinutes);
                o.Set("clear", e.ClearMinutes);
                o.Set("clearTotal", e.ClearTotal);
                o.Set("since", e.Since);
                o.Set("cause", e.Cause);
                if (e.Status == RouteStatus.Blocked) o.Set("blockAt", e.BlockAt);
                o.Set("alerted", e.Alerted);
                o.Set("clearing", e.Clearing);
                o.Set("opened", e.Opened);
                o.Set("road", (int)e.Road);
                o.Set("fortification", e.Fortification);
                if (e.Traffic > 0) o.Set("traffic", e.Traffic);
                edges.Add(o);
            }

            root.Set("edges", edges);
            var outposts = new JsonArray();
            for (int i = 0; i < _outposts.Count; i++)
            {
                OutpostLink l = _outposts[i];
                var o = new JsonObject();
                o.Set("node", l.Node.Id);
                o.Set("isolated", l.Isolated);
                o.Set("since", l.IsolatedSince);
                outposts.Add(o);
            }

            root.Set("outposts", outposts);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            Minute = Math.Max(0, state.GetLong("minute", 0));
            int criterion = state.GetInt("criterion", (int)RouteCriterion.Balanced);
            Criterion = criterion >= 0 && criterion <= (int)RouteCriterion.Safest ? (RouteCriterion)criterion : RouteCriterion.Balanced;
            Engineers = Math.Max(1, Math.Min(MaxEngineers, state.GetInt("engineers", 1)));
            int phase = state.GetInt("phase", (int)DayPhase.Day);
            Phase = phase >= 0 && phase <= (int)DayPhase.Night ? (DayPhase)phase : DayPhase.Day;
            RiskFactor = Finite(state.GetDouble("riskFactor", 1), 1);
            SpeedFactor = Finite(state.GetDouble("speedFactor", 1), 1);
            TrackFactor = Finite(state.GetDouble("trackFactor", 1), 1);
            Announced = state.GetBool("announced", Minute > 0);
            PeriodBlocks = Math.Max(0, state.GetInt("periodBlocks", 0));
            PeriodCleared = Math.Max(0, state.GetInt("periodCleared", 0));
            PeriodDamage = Math.Max(0, state.GetInt("periodDamage", 0));
            PeriodRepaired = Math.Max(0, state.GetInt("periodRepaired", 0));
            PeriodSightings = Math.Max(0, state.GetInt("periodSightings", 0));
            TotalBlocks = Math.Max(0, state.GetInt("totalBlocks", 0));
            TotalCleared = Math.Max(0, state.GetInt("totalCleared", 0));
            TotalDamage = Math.Max(0, state.GetInt("totalDamage", 0));
            TotalSightings = Math.Max(0, state.GetInt("totalSightings", 0));
            foreach (RouteEdgeState e in _edges) Reset(e);
            JsonArray edges = state.GetArray("edges", true);
            for (int i = 0; i < edges.Count; i++)
            {
                JsonObject o = edges[i].AsObject();
                RouteEdgeState e = Edge(o.GetString("id", string.Empty));
                if (e == null)
                {
                    context.Warn("RUTA RETIRADA DEL MAPA DESCARTADA: " + o.GetString("id", "?"));
                    continue;
                }

                int status = o.GetInt("status", 0);
                e.Status = status >= 0 && status <= (int)RouteStatus.Blocked ? (RouteStatus)status : RouteStatus.Open;
                e.Closed = o.GetBool("closed", false);
                e.Activity = Math.Max(0, Math.Min(1, Finite(o.GetDouble("activity", 0), 0)));
                e.Since = Math.Max(0, Math.Min(Minute, o.GetLong("since", 0)));
                e.Alerted = o.GetBool("alerted", false);
                e.Opened = o.GetBool("opened", !e.Definition.Secondary);
                int road = o.GetInt("road", (int)e.Definition.Road);
                // El afirmado solo mejora el firme: nunca por debajo del catálogo.
                e.Road = road >= (int)RoadClass.Highway && road <= (int)e.Definition.Road ? (RoadClass)road : e.Definition.Road;
                e.Fortification = Math.Max(0.1, Math.Min(1, Finite(o.GetDouble("fortification", 1), 1)));
                e.Traffic = Math.Max(0, Math.Min(1000, o.GetInt("traffic", 0)));
                if (!e.Opened)
                {
                    // Una vía sin abrir no tiene estado físico ni cierre.
                    e.Status = RouteStatus.Open;
                    e.Closed = false;
                }

                if (e.Status == RouteStatus.Degraded)
                {
                    e.RepairMinutes = Math.Max(1, Math.Min(MaxRepairMinutes, Finite(o.GetDouble("repair", MinRepairMinutes), MinRepairMinutes)));
                    e.Cause = Math.Max(0, Math.Min(DamageCauses.Length - 1, o.GetInt("cause", 0)));
                }
                else if (e.Status == RouteStatus.Blocked)
                {
                    e.ClearTotal = Math.Max(1, Math.Min(MaxClearMinutes, Finite(o.GetDouble("clearTotal", MaxClearMinutes), MaxClearMinutes)));
                    e.ClearMinutes = Math.Max(1e-6, Math.Min(e.ClearTotal, Finite(o.GetDouble("clear", e.ClearTotal), e.ClearTotal)));
                    e.Cause = Math.Max(0, Math.Min(BlockCauses.Length - 1, o.GetInt("cause", 0)));
                    e.BlockAt = Math.Max(0, Math.Min(1, Finite(o.GetDouble("blockAt", 0.5), 0.5)));
                    e.Clearing = o.GetBool("clearing", false);
                }
            }

            RouteEdgeState priority = Edge(state.GetString("priority", null));
            ClearingPriority = priority != null && priority.Status == RouteStatus.Blocked ? priority : null;
            foreach (OutpostLink l in _outposts)
            {
                l.Isolated = false;
                l.IsolatedSince = 0;
            }

            JsonArray outposts = state.GetArray("outposts", true);
            for (int i = 0; i < outposts.Count; i++)
            {
                JsonObject o = outposts[i].AsObject();
                string id = o.GetString("node", string.Empty);
                OutpostLink link = _outposts.Find(l => l.Node.Id == id);
                if (link == null)
                {
                    context.Warn("PUESTO AVANZADO RETIRADO DEL MAPA DESCARTADO: " + id);
                    continue;
                }

                link.Isolated = o.GetBool("isolated", false);
                link.IsolatedSince = link.Isolated ? Math.Max(0, Math.Min(Minute, o.GetLong("since", 0))) : 0;
            }

            Revision++;
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Minute).Add((int)Criterion).Add(ClearingPriority != null ? ClearingPriority.Definition.Id : string.Empty).Add(Engineers)
                .Add((int)Phase).Add(RiskFactor).Add(SpeedFactor).Add(TrackFactor).Add(Announced)
                .Add(PeriodBlocks).Add(PeriodCleared).Add(PeriodDamage).Add(PeriodRepaired).Add(PeriodSightings)
                .Add(TotalBlocks).Add(TotalCleared).Add(TotalDamage).Add(TotalSightings).Add(_edges.Count);
            for (int i = 0; i < _edges.Count; i++)
            {
                RouteEdgeState e = _edges[i];
                hasher.Add((int)e.Status).Add(e.Closed).Add(e.Activity).Add(e.RepairMinutes).Add(e.ClearMinutes).Add(e.ClearTotal)
                    .Add(e.Since).Add(e.Cause).Add(e.Status == RouteStatus.Blocked ? e.BlockAt : 0.5).Add(e.Alerted).Add(e.Clearing).Add(e.Opened).Add((int)e.Road).Add(e.Fortification).Add(e.Traffic);
            }

            for (int i = 0; i < _outposts.Count; i++) hasher.Add(_outposts[i].Isolated).Add(_outposts[i].IsolatedSince);
        }

        private static void Reset(RouteEdgeState e)
        {
            e.Traffic = 0;
            e.Status = RouteStatus.Open;
            e.Closed = false;
            e.Activity = 0;
            e.RepairMinutes = 0;
            e.ClearMinutes = 0;
            e.ClearTotal = 0;
            e.Since = 0;
            e.Cause = 0;
            e.BlockAt = 0.5;
            e.Alerted = false;
            e.Clearing = false;
            e.Opened = !e.Definition.Secondary;
            e.Road = e.Definition.Road;
            e.Fortification = 1;
        }

        private static double Finite(double value, double fallback) => double.IsNaN(value) || double.IsInfinity(value) ? fallback : value;
    }
}
