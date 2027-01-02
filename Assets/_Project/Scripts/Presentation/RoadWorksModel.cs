using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Depots;
using Retaguardia.Logistics.Routes;
using Retaguardia.Logistics.Works;

namespace Retaguardia.Presentation
{
    /// <summary>Fila del panel OBRAS DE VÍAS: una obra del catálogo con su estado, coste e impacto.</summary>
    public sealed class RoadWorkRow
    {
        public string Id { get; internal set; } = string.Empty;

        /// <summary>"APERTURA · TABLERO PROVISIONAL DEL VIADUCTO".</summary>
        public string Title { get; internal set; } = string.Empty;

        public RoadWorkKind Kind { get; internal set; }

        /// <summary>"PASO DEL VIADUCTO (DF–HC) · CARRETERA · 20 KM".</summary>
        public string RouteText { get; internal set; } = string.Empty;

        public string RouteId { get; internal set; } = string.Empty;

        public string EffectText { get; internal set; } = string.Empty;

        public string CostText { get; internal set; } = string.Empty;

        /// <summary>"2 H DE RECONOCIMIENTO + 16 H DE OBRA".</summary>
        public string DurationText { get; internal set; } = string.Empty;

        public string StateText { get; internal set; } = string.Empty;

        /// <summary>Qué aporta a la red: tiempos de los puestos y puntos únicos de fallo.</summary>
        public string ImpactText { get; internal set; } = string.Empty;

        public RoadWorkStatus Status { get; internal set; }

        public double Progress { get; internal set; }

        public bool Working { get; internal set; }

        /// <summary>Ordenada pero detenida (sin sección, repliegue o ruta bloqueada).</summary>
        public bool Held { get; internal set; }

        public bool CanOrder { get; internal set; }

        public string OrderBlock { get; internal set; } = string.Empty;

        /// <summary>Falta material para ordenarla (el resto de condiciones se cumple).</summary>
        public bool Short { get; internal set; }

        public bool CanCancel { get; internal set; }

        public bool CanPrioritize { get; internal set; }

        public string Hint { get; internal set; } = string.Empty;
    }

    /// <summary>
    /// Panel OBRAS DE VÍAS de la pestaña LOGÍSTICA (0.0.37): secciones de zapadores (despeje, obra,
    /// libres) y ritmo, cola de obras, puntos únicos de fallo de la red y el catálogo de obras con
    /// estado, coste, plazo, efecto e impacto medido con el planificador sobre la red supuesta.
    /// Desde la 0.0.92 compone sus textos en un búfer y conserva la cadena de lo que no cambia, y los
    /// puntos únicos de fallo se recalculan solo si cambia qué tramos son transitables.
    /// </summary>
    public sealed class RoadWorksModel
    {
        private readonly List<RoadWorkRow> _rows = new List<RoadWorkRow>();
        private readonly List<string> _weakLines = new List<string>();
        private readonly List<RoadWork> _queue = new List<RoadWork>();
        private Dictionary<string, string> _impact = new Dictionary<string, string>(StringComparer.Ordinal);
        private Dictionary<string, string> _impactBefore = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly TextComposer _text = new TextComposer(256);
        private int _shape = -1;
        private readonly RefreshGate _gate = new RefreshGate();

        // Lo que decide el impacto de las obras (antes, una clave concatenada en cada refresco).
        private bool _impactKnown;
        private int _impactNetwork, _impactWorks, _impactPhase;
        private long _impactSpeed;

        // Puntos únicos de fallo de la red real y qué tramos eran transitables al calcularlos.
        private RouteNetworkState _weakNetwork;
        private bool[] _weakPassable = Array.Empty<bool>();
        private List<RouteWeakPoint> _weak = new List<RouteWeakPoint>();
        private List<RouteNodeDefinition> _exposed = new List<RouteNodeDefinition>();

        public bool Visible { get; private set; }

        public bool Alert { get; private set; }

        public string StatusText { get; private set; } = string.Empty;

        public string EngineersText { get; private set; } = string.Empty;

        public string RedundancyText { get; private set; } = string.Empty;

        public string SummaryText { get; private set; } = string.Empty;

        /// <summary>Puntos únicos de fallo: "ACCESO AL AERÓDROMO (DIS–AD) → AD".</summary>
        public IReadOnlyList<string> WeakLines => _weakLines;

        public IReadOnlyList<RoadWorkRow> Rows => _rows;

        public int WeakPoints { get; private set; }

        public int StructureRevision { get; private set; }

        /// <summary>Veces que el panel ha recompuesto (0.0.92): solo cuando lo que lee ha cambiado.</summary>
        public int Compositions { get; private set; }

        /// <summary>Veces que ha recalculado los puntos únicos de fallo de la red (0.0.92): cuando cambia algún tramo transitable.</summary>
        public int WeakComputations { get; private set; }

        public void Refresh(GameManager game)
        {
            RoadWorksState state;
            RouteNetworkState network;
            EconomyState economy;
            if (game == null || !game.Context.Services.TryGet(out state) || !game.Context.Services.TryGet(out network) || !game.Context.Services.TryGet(out economy)
                || !state.HasWorks || !network.HasNetwork)
            {
                Visible = false;
                _gate.Reset();
                return;
            }

            SimulationContext context = game.Context;
            Visible = RoadWorksSystem.IsUnlocked(context);
            if (!Visible)
            {
                _gate.Reset();
                return;
            }

            // Puerta de refresco (0.0.92): la firma común de la logística (entre minutos, el material de Base Central).
            _gate.Begin(game);
            LogisticsSignature.Add(_gate, context);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            Compositions++;
            TextComposer t = _text;

            int clearing = 0;
            for (int i = 0; i < network.Edges.Count; i++)
            {
                if (network.Edges[i].Clearing) clearing++;
            }

            int working = state.WorkingCount;
            double rate = RoadWorksState.PhaseRate(network.Phase) * Math.Max(0, context.Modifiers.Factor(StatKeys.RoadWorksSpeed));
            t.Begin().Add("SECCIONES DE ZAPADORES ").Add(network.Engineers).Add(" · EN DESPEJE ").Add(clearing).Add(" · EN OBRA ").Add(working).Add(" · LIBRES ")
                .Add(Math.Max(0, network.Engineers - clearing - working)).Add(" · RITMO DE OBRA ");
            EngineersText = AddPercent(t, rate).Add(" (").Add(network.Phase.ToLabel()).Add(')').Text(EngineersText);

            int secondary = 0, opened = 0;
            for (int i = 0; i < network.Edges.Count; i++)
            {
                if (!network.Edges[i].Definition.Secondary) continue;
                secondary++;
                if (network.Edges[i].Opened) opened++;
            }

            state.Queue(_queue);
            int halted = 0;
            for (int i = 0; i < _queue.Count; i++)
            {
                if (_queue[i].Hold == RoadWorkHold.Halted) halted++;
            }

            t.Begin().Add("OBRAS DE VÍAS: EN COLA ").Add(_queue.Count).Add('/').Add(RoadWorksState.MaxOrdered)
                .Add(" · TERMINADAS ").Add(state.TotalCompleted)
                .Add(" · VÍAS SECUNDARIAS ABIERTAS ").Add(opened).Add(" DE ").Add(secondary);
            if (halted > 0) t.Add(" · ").Add(halted).Add(halted == 1 ? " OBRA EN REPLIEGUE" : " OBRAS EN REPLIEGUE");
            StatusText = t.Text(StatusText);
            Alert = halted > 0;

            Weak(network);
            List<RouteWeakPoint> weak = _weak;
            List<RouteNodeDefinition> exposed = _exposed;
            WeakPoints = weak.Count;
            for (int i = 0; i < weak.Count; i++)
            {
                RouteNetworkSystem.AddLabel(t.Begin(), weak[i].Edge.Definition).Add(" → ");
                Set(_weakLines, i, AddJoined(t, weak[i].Outposts));
            }

            Trim(_weakLines, weak.Count);
            if (weak.Count == 0) RedundancyText = "SIN PUNTOS ÚNICOS DE FALLO: TODO PUESTO CONECTADO CONSERVA RUTA SI CAE CUALQUIER TRAMO";
            else
            {
                t.Begin().Add("PUNTOS ÚNICOS DE FALLO: ").Add(weak.Count).Add(weak.Count == 1 ? " RUTA" : " RUTAS").Add(" · PUESTOS EXPUESTOS: ");
                RedundancyText = AddCallsigns(t, exposed).Text(RedundancyText);
            }

            t.Begin().Add("EN CAMPAÑA: ").Add(state.TotalCompleted).Add(" OBRAS TERMINADAS · ").Add(state.TotalOpened).Add(" VÍAS ABIERTAS · ").Add(state.TotalFindings)
                .Add(" OBSTÁCULOS EN RECONOCIMIENTO · ").Add(state.TotalAttacks).Add(" ATAQUES (");
            RouteNetworkSystem.AddHours(t, state.TotalLostMinutes).Add(" DE TRABAJO PERDIDO) · ").Add(state.TotalCanceled).Add(" CANCELADAS");
            SummaryText = t.Text(SummaryText);

            Impacts(context, state, network, weak, exposed);
            Bind(context, state, network, economy);
            if (_rows.Count == _shape) return;
            _shape = _rows.Count;
            StructureRevision++;
        }

        private void Bind(SimulationContext context, RoadWorksState state, RouteNetworkState network, EconomyState economy)
        {
            TextComposer t = _text;
            while (_rows.Count < state.Works.Count) _rows.Add(new RoadWorkRow());
            if (_rows.Count > state.Works.Count) _rows.RemoveRange(state.Works.Count, _rows.Count - state.Works.Count);
            for (int i = 0; i < state.Works.Count; i++)
            {
                RoadWork w = state.Works[i];
                RoadWorkDefinition d = w.Definition;
                RoadWorkRow row = _rows[i];
                RouteEdgeState edge = network.Edge(d.Route);
                row.Id = d.Id;
                row.Kind = d.Kind;
                row.Title = t.Begin().Add(RoadWorkKinds.Label(d.Kind)).Add(" · ").Add(d.Name).Text(row.Title);
                row.RouteId = d.Route.Id;
                RouteNetworkSystem.AddLabel(t.Begin(), d.Route).Add(" · ").Add(RoadClasses.Label(edge != null ? edge.Road : d.Route.Road)).Add(" · ");
                RouteNetworkSystem.AddKm(t, d.Route.DistanceKm);
                if (edge != null && !edge.Opened) t.Add(" · SIN ABRIR");
                row.RouteText = t.Text(row.RouteText);
                row.EffectText = d.AddEffect(t.Begin()).Text(row.EffectText);
                row.CostText = d.Cost.AddDescribe(t.Begin(), economy.Catalog).Text(row.CostText);
                t.Begin();
                if (d.ReconMinutes > 0) RouteNetworkSystem.AddHours(t, d.ReconMinutes).Add(" DE RECONOCIMIENTO + ");
                row.DurationText = RouteNetworkSystem.AddHours(t, d.BuildMinutes).Add(" DE OBRA").Text(row.DurationText);
                row.Status = w.Status;
                row.Progress = w.Fraction;
                row.Working = w.Working;
                row.Held = w.Ordered && !w.Working;
                row.CanCancel = w.Ordered;
                row.CanPrioritize = w.Ordered && state.PositionOf(w) > 1;
                bool planned = w.Status == RoadWorkStatus.Planned;
                row.OrderBlock = planned && AddBlockOf(t.Begin(), context, state, economy, w).Length > 0 ? t.Text(row.OrderBlock) : string.Empty;
                row.CanOrder = planned && row.OrderBlock.Length == 0;
                row.Short = row.OrderBlock.StartsWith("FALTAN ", StringComparison.Ordinal);
                row.StateText = w.Status == RoadWorkStatus.Ordered ? AddStateOf(t.Begin(), state, w, row.OrderBlock).Text(row.StateText) : StateOf(state, w, row.OrderBlock);
                string impact;
                if (w.Done)
                {
                    RouteNetworkSystem.AddHours(t.Begin().Add("TERMINADA TRAS "), w.FinishedAt - w.OrderedAt);
                    if (w.Attacks > 0) t.Add(" · ").Add(w.Attacks).Add(w.Attacks == 1 ? " ATAQUE" : " ATAQUES");
                    row.ImpactText = t.Text(row.ImpactText);
                }
                else row.ImpactText = _impact.TryGetValue(d.Id, out impact) ? impact : string.Empty;

                row.Hint = t.Begin().Add(d.Name).Add(": ").AddUpperInvariant(d.Description).Text(row.Hint);
            }
        }

        /// <summary>Situación de la obra en una línea.</summary>
        public static string StateOf(RoadWorksState state, RoadWork w, string block)
        {
            switch (w.Status)
            {
                case RoadWorkStatus.Done:
                    return "TERMINADA";
                case RoadWorkStatus.Ordered:
                    string phase = w.InRecon ? "RECONOCIMIENTO" : "OBRA";
                    string finding = w.Finding >= 0 ? " · OBSTÁCULO: " + RoadWorksState.Findings[w.Finding] + " (+" + RouteNetworkSystem.Hours(w.Extra) + ")" : string.Empty;
                    return "EN COLA " + state.PositionOf(w) + " · " + phase + " " + Percent(w.Fraction) + " · RESTAN " + RouteNetworkSystem.Hours(w.RemainingMinutes)
                        + (w.Working ? " · SECCIÓN TRABAJANDO" : " · " + RoadWorkHolds.Label(w.Hold)) + finding;
                default:
                    return block.Length == 0 ? "DISPONIBLE" : block;
            }
        }

        /// <summary>Motivo por el que no se puede ordenar la obra (vacío si se puede).</summary>
        public static string BlockOf(SimulationContext context, RoadWorksState state, EconomyState economy, RoadWork w)
        {
            if (w == null) return "OBRA DESCONOCIDA";
            if (w.Done) return "YA TERMINADA";
            if (w.Ordered) return "YA EN LA COLA";
            RoadWorkDefinition d = w.Definition;
            if (!RoadWorksSystem.IsUnlocked(context)) return "OBRAS DE VÍAS SIN AUTORIZAR";
            if (!RoadWorksSystem.Authorized(context, d))
            {
                UnlockDefinition unlock;
                return "REQUIERE AUTORIZACIÓN: " + (state.Catalog.Unlocks.TryGet(d.Unlock, out unlock) ? unlock.Name : d.Unlock);
            }

            RoadWork previous = state.Find(d.Requires);
            if (previous != null && !previous.Done) return "EXIGE ANTES " + previous.Name;
            if (state.OrderedCount >= RoadWorksState.MaxOrdered) return "COLA DE OBRAS COMPLETA";
            if (!economy.Base.CanAfford(d.Cost)) return "FALTAN " + BuildDepotCommand.Missing(economy, d.Cost);
            return string.Empty;
        }

        /// <summary>
        /// El mismo texto que <see cref="StateOf"/>, compuesto sin crear cadenas (0.0.92): la situación de una obra
        /// en la cola cambia con su avance, y la del plano y la del panel se componen al recomponer.
        /// </summary>
        public static TextComposer AddStateOf(TextComposer into, RoadWorksState state, RoadWork w, string block)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            switch (w.Status)
            {
                case RoadWorkStatus.Done:
                    return into.Add("TERMINADA");
                case RoadWorkStatus.Ordered:
                    into.Add("EN COLA ").Add(state.PositionOf(w)).Add(" · ").Add(w.InRecon ? "RECONOCIMIENTO" : "OBRA").Add(' ');
                    RouteNetworkSystem.AddHours(AddPercent(into, w.Fraction).Add(" · RESTAN "), w.RemainingMinutes);
                    if (w.Working) into.Add(" · SECCIÓN TRABAJANDO");
                    else into.Add(" · ").Add(RoadWorkHolds.Label(w.Hold));
                    if (w.Finding >= 0) RouteNetworkSystem.AddHours(into.Add(" · OBSTÁCULO: ").Add(RoadWorksState.Findings[w.Finding]).Add(" (+"), w.Extra).Add(')');
                    return into;
                default:
                    return into.Add(block.Length == 0 ? "DISPONIBLE" : block);
            }
        }

        /// <summary>
        /// El mismo texto que <see cref="BlockOf"/>, compuesto sin crear cadenas (0.0.92); no escribe nada si la obra
        /// se puede ordenar.
        /// </summary>
        public static TextComposer AddBlockOf(TextComposer into, SimulationContext context, RoadWorksState state, EconomyState economy, RoadWork w)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            if (w == null) return into.Add("OBRA DESCONOCIDA");
            if (w.Done) return into.Add("YA TERMINADA");
            if (w.Ordered) return into.Add("YA EN LA COLA");
            RoadWorkDefinition d = w.Definition;
            if (!RoadWorksSystem.IsUnlocked(context)) return into.Add("OBRAS DE VÍAS SIN AUTORIZAR");
            if (!RoadWorksSystem.Authorized(context, d))
            {
                UnlockDefinition unlock;
                return into.Add("REQUIERE AUTORIZACIÓN: ").Add(state.Catalog.Unlocks.TryGet(d.Unlock, out unlock) ? unlock.Name : d.Unlock);
            }

            RoadWork previous = state.Find(d.Requires);
            if (previous != null && !previous.Done) return into.Add("EXIGE ANTES ").Add(previous.Name);
            if (state.OrderedCount >= RoadWorksState.MaxOrdered) return into.Add("COLA DE OBRAS COMPLETA");
            if (!economy.Base.CanAfford(d.Cost)) return BuildDepotCommand.AddMissing(into.Add("FALTAN "), economy, d.Cost);
            return into;
        }

        /// <summary>
        /// Puntos únicos de fallo de la red real (0.0.92). Dependen solo de qué tramos son transitables, porque los
        /// tramos, los puestos y Base Central de una red no cambian; así que se recalculan cuando cambia alguno
        /// (o la red), no en cada refresco.
        /// </summary>
        private void Weak(RouteNetworkState network)
        {
            IReadOnlyList<RouteEdgeState> edges = network.Edges;
            bool same = _weakNetwork == network && _weakPassable.Length == edges.Count;
            for (int i = 0; same && i < edges.Count; i++) same = _weakPassable[i] == edges[i].Passable;
            if (same) return;
            if (_weakPassable.Length != edges.Count) _weakPassable = new bool[edges.Count];
            for (int i = 0; i < edges.Count; i++) _weakPassable[i] = edges[i].Passable;
            _weakNetwork = network;
            _weak = RouteRedundancy.WeakPoints(network);
            _exposed = RouteRedundancy.Exposed(_weak);
            WeakComputations++;
        }

        /// <summary>
        /// Impacto de cada obra pendiente con el planificador sobre la red supuesta: tiempos más rápidos
        /// a los puestos que mejoran y puntos únicos de fallo; para los puestos de control, el riesgo de
        /// la ruta. Se recalcula solo si cambian la red, las obras o la marcha; desde la 0.0.92 lo decide
        /// sin componer una clave, y conserva la cadena del impacto que dice lo mismo que antes.
        /// </summary>
        private void Impacts(SimulationContext context, RoadWorksState state, RouteNetworkState network, List<RouteWeakPoint> weak, List<RouteNodeDefinition> exposed)
        {
            long speedBits = BitConverter.DoubleToInt64Bits(network.SpeedFactor);
            int phase = (int)network.Phase;
            if (_impactKnown && _impactNetwork == network.Revision && _impactWorks == state.Revision && _impactSpeed == speedBits && _impactPhase == phase) return;
            _impactKnown = true;
            _impactNetwork = network.Revision;
            _impactWorks = state.Revision;
            _impactSpeed = speedBits;
            _impactPhase = phase;
            Dictionary<string, string> last = _impact;
            _impact = _impactBefore;
            _impactBefore = last;
            _impact.Clear();
            TextComposer t = _text;
            double speed = RouteNetworkSystem.ReferenceSpeed(network);
            var before = new RoutePlan[network.Outposts.Count];
            for (int i = 0; i < before.Length; i++) before[i] = RoutePlanner.Plan(network, network.Base, network.Outposts[i].Node, speed, RouteCriterion.Fastest);
            for (int k = 0; k < state.Works.Count; k++)
            {
                RoadWork w = state.Works[k];
                if (w.Done) continue;
                RouteEdgeState edge = network.Edge(w.Definition.Route);
                if (edge == null) continue;
                RouteVariant variant = RouteVariant.After(edge, w.Definition);
                string lastText;
                last.TryGetValue(w.Id, out lastText);
                if (w.Definition.Kind == RoadWorkKind.Fortify)
                {
                    var users = new List<RouteNodeDefinition>();
                    for (int i = 0; i < network.Outposts.Count; i++)
                    {
                        if (network.Outposts[i].Isolated) continue;
                        RoutePlan plan = RoutePlanner.Plan(network, network.Base, network.Outposts[i].Node, speed);
                        for (int l = 0; l < plan.Legs.Count; l++)
                        {
                            if (plan.Legs[l] == edge) users.Add(network.Outposts[i].Node);
                        }
                    }

                    RouteNetworkSystem.AddPercent(t.Begin().Add("IMPACTO: RIESGO POR TRÁNSITO "), network.Risk(edge)).Add(" → ");
                    RouteNetworkSystem.AddPercent(t, network.Risk(edge, network.Phase, variant.Fortification));
                    if (users.Count > 0) AddCallsigns(t.Add(" · EN EL ITINERARIO DE "), users);
                    else t.Add(" · FUERA DE LOS ITINERARIOS ACTUALES");
                    _impact[w.Id] = t.Text(lastText);
                    continue;
                }

                t.Begin().Add("IMPACTO: ");
                int gains = t.Length;
                for (int i = 0; i < before.Length; i++)
                {
                    RoutePlan after = RoutePlanner.Plan(network, network.Base, network.Outposts[i].Node, speed, RouteCriterion.Fastest, variant);
                    if (!after.Reachable) continue;
                    if (before[i].Reachable && after.Hours >= before[i].Hours - 1.0 / 60) continue;
                    if (t.Length > gains) t.Add(", ");
                    t.Add(network.Outposts[i].Node.Callsign).Add(' ');
                    if (before[i].Reachable) RouteNetworkSystem.AddHours(t, before[i].Hours * 60);
                    else t.Add("SIN RUTA");
                    RouteNetworkSystem.AddHours(t.Add(" → "), after.Hours * 60);
                }

                if (t.Length == gains) t.Add("SIN CAMBIO DE TIEMPOS");
                List<RouteWeakPoint> weakAfter = RouteRedundancy.WeakPoints(network, variant);
                List<RouteNodeDefinition> exposedAfter = RouteRedundancy.Exposed(weakAfter);
                var covered = new List<RouteNodeDefinition>();
                for (int i = 0; i < exposed.Count; i++)
                {
                    if (!exposedAfter.Contains(exposed[i])) covered.Add(exposed[i]);
                }

                t.Add(" · PUNTOS ÚNICOS DE FALLO ").Add(weak.Count);
                if (weakAfter.Count != weak.Count) t.Add(" → ").Add(weakAfter.Count);
                if (covered.Count > 0) AddCallsigns(t.Add(" (CUBRE "), covered).Add(')');
                _impact[w.Id] = t.Text(lastText);
            }
        }

        /// <summary>Distintivos separados por comas ("PN, DF"), como los de un punto único de fallo.</summary>
        private static TextComposer AddJoined(TextComposer into, IReadOnlyList<RouteNodeDefinition> nodes)
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                if (i > 0) into.Add(", ");
                into.Add(nodes[i].Callsign);
            }

            return into;
        }

        private static TextComposer AddCallsigns(TextComposer into, List<RouteNodeDefinition> nodes) => nodes.Count == 0 ? into.Add("NINGUNO") : AddJoined(into, nodes);

        private static string Percent(double fraction) => (fraction * 100).ToString("0", CultureInfo.InvariantCulture) + " %";

        private static TextComposer AddPercent(TextComposer into, double fraction) => into.Add(fraction * 100, "0").Add(" %");

        private static void Set(List<string> list, int i, TextComposer t)
        {
            if (i < list.Count) list[i] = t.Text(list[i]);
            else list.Add(t.ToString());
        }

        private static void Trim(List<string> list, int count)
        {
            if (list.Count > count) list.RemoveRange(count, list.Count - count);
        }

        /// <summary>ORDENAR la obra de la fila.</summary>
        public static OrderRoadWorkCommand Order(GameManager game, RoadWorkRow row)
        {
            if (game == null || row == null || !row.CanOrder || game.State != GameState.Running) return null;
            var cmd = new OrderRoadWorkCommand(row.Id);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>CANCELAR la obra de la fila.</summary>
        public static CancelRoadWorkCommand Cancel(GameManager game, RoadWorkRow row)
        {
            if (game == null || row == null || !row.CanCancel || game.State != GameState.Running) return null;
            var cmd = new CancelRoadWorkCommand(row.Id);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Pasa la obra de la fila al primer puesto de la cola.</summary>
        public static PrioritizeRoadWorkCommand Prioritize(GameManager game, RoadWorkRow row)
        {
            if (game == null || row == null || !row.CanPrioritize || game.State != GameState.Running) return null;
            var cmd = new PrioritizeRoadWorkCommand(row.Id);
            game.Enqueue(cmd);
            return cmd;
        }
    }
}
