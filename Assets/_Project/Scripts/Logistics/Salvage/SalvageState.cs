using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Map;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Logistics.Salvage
{
    /// <summary>Política de salida automática de los equipos de recuperación.</summary>
    public enum SalvagePolicy
    {
        /// <summary>Los equipos solo salen por orden del mando.</summary>
        Manual = 0,

        /// <summary>Salen a por la carga dispersa y los restos mayores fuera de las rutas de riesgo alto.</summary>
        Valuable = 1,

        /// <summary>Salen a por todo resto con itinerario, del más rentable al menos.</summary>
        All = 2,
    }

    public static class SalvagePolicies
    {
        public static string Label(SalvagePolicy policy)
        {
            switch (policy)
            {
                case SalvagePolicy.Valuable: return "CARGA Y RESTOS MAYORES";
                case SalvagePolicy.All: return "TODO RESTO ACCESIBLE";
                default: return "MANUAL";
            }
        }

        public static SalvagePolicy Next(SalvagePolicy policy) => policy == SalvagePolicy.All ? SalvagePolicy.Manual : (SalvagePolicy)((int)policy + 1);
    }

    public enum SalvageTeamPhase
    {
        /// <summary>En Base Central, disponible.</summary>
        Idle = 0,

        /// <summary>En camino hacia los restos.</summary>
        Outbound = 1,

        /// <summary>Cargando sobre los restos.</summary>
        Working = 2,

        /// <summary>De vuelta a Base Central con lo recuperado.</summary>
        Return = 3,

        /// <summary>En Base Central tras sufrir bajas: fuera de servicio hasta reponerse.</summary>
        Recovering = 4,
    }

    public static class SalvageTeamPhases
    {
        public static string Label(SalvageTeamPhase phase)
        {
            switch (phase)
            {
                case SalvageTeamPhase.Outbound: return "EN CAMINO";
                case SalvageTeamPhase.Working: return "CARGANDO";
                case SalvageTeamPhase.Return: return "DE REGRESO";
                case SalvageTeamPhase.Recovering: return "REPONIENDO BAJAS";
                default: return "EN BASE CENTRAL";
            }
        }
    }

    /// <summary>
    /// Tramo del itinerario de un equipo: sobre la ruta <see cref="Edge"/>, medido en km desde el nodo
    /// <see cref="From"/>, de <see cref="Start"/> a <see cref="End"/> (en cualquier sentido).
    /// </summary>
    public sealed class SalvageLeg
    {
        public SalvageLeg(RouteEdgeState edge, RouteNodeDefinition from, double start, double end)
        {
            Edge = edge;
            From = from;
            Start = start;
            End = end;
        }

        public RouteEdgeState Edge { get; }

        public RouteNodeDefinition From { get; }

        public double Start { get; }

        public double End { get; }

        public double Length => Math.Abs(End - Start);

        /// <summary>Km desde <see cref="From"/> tras recorrer <paramref name="km"/> del tramo.</summary>
        public double Offset(double km) => Start + Math.Sign(End - Start) * Math.Max(0, Math.Min(Length, km));

        public MapPoint PointAt(double km) => MapGeometry.Along(Edge.Definition, From, Offset(km));
    }

    /// <summary>Restos recuperables sobre una ruta.</summary>
    public sealed class SalvageSite
    {
        internal SalvageSite(int number, SalvageKindDefinition kind, RouteEdgeState edge, double at)
        {
            Number = number;
            Kind = kind;
            Edge = edge;
            At = at;
        }

        public int Number { get; }

        public SalvageKindDefinition Kind { get; }

        public RouteEdgeState Edge { get; }

        /// <summary>Fracción del trazado desde el nodo de origen de la ruta.</summary>
        public double At { get; }

        /// <summary>Quién dejó los restos ("CONVOY 12", "BLOQUEO DESPEJADO", "PATRULLA DE RUTA"…).</summary>
        public string Origin { get; internal set; } = string.Empty;

        /// <summary>Contenido recuperable (cantidades continuas; se cargan unidades enteras salvo líquidos).</summary>
        public List<ConvoyLoad> Contents { get; } = new List<ConvoyLoad>();

        public long Created { get; internal set; }

        /// <summary>Hay una trampa explosiva sin localizar (no se revela al mando).</summary>
        public bool Trapped { get; internal set; }

        /// <summary>Un equipo localizó y desactivó la trampa.</summary>
        public bool Defused { get; internal set; }

        /// <summary>Kilogramos perdidos por saqueo.</summary>
        public double LootedKg { get; internal set; }

        /// <summary>Kilogramos al registrarse.</summary>
        public double InitialKg { get; internal set; }

        /// <summary>Equipo asignado (0 ninguno).</summary>
        public int Team { get; internal set; }

        public MapPoint Point => MapGeometry.OnRoute(Edge.Definition, At);

        public long Expires => Created + (long)Math.Round(Kind.LifetimeHours * 60);

        public string Title => SalvageSources.Label(Kind.Source) + " N.º " + Number;

        /// <summary>El mismo texto que <see cref="Title"/>, compuesto sin crear cadenas (0.0.96).</summary>
        public TextComposer AddTitle(TextComposer into) => into.Add(SalvageSources.Label(Kind.Source)).Add(" N.º ").Add(Number);
    }

    /// <summary>Equipo de recuperación: camión grúa y escuadra.</summary>
    public sealed class SalvageTeam
    {
        internal SalvageTeam(int index)
        {
            Index = index;
            // El número no cambia: el indicativo se compone una vez (0.0.96).
            Callsign = "RECUPERACIÓN-" + index.ToString(CultureInfo.InvariantCulture);
        }

        public int Index { get; }

        public string Callsign { get; }

        public SalvageTeamPhase Phase { get; internal set; }

        /// <summary>Número de los restos de la salida (0 ninguno).</summary>
        public int Site { get; internal set; }

        public List<SalvageLeg> Legs { get; } = new List<SalvageLeg>();

        public int Leg { get; internal set; }

        /// <summary>Km recorridos del tramo actual.</summary>
        public double LegKm { get; internal set; }

        public double WorkLeft { get; internal set; }

        public double WorkTotal { get; internal set; }

        public List<ConvoyLoad> Load { get; } = new List<ConvoyLoad>();

        /// <summary>Detenido por un ataque hasta este minuto.</summary>
        public long HaltUntil { get; internal set; }

        /// <summary>De vuelta en servicio en este minuto (tras bajas).</summary>
        public long ReadyAt { get; internal set; }

        public long Departed { get; internal set; }

        /// <summary>La salida sufrió bajas (trampa): al volver queda fuera de servicio.</summary>
        public bool Casualties { get; internal set; }

        /// <summary>El tramo actual está cortado o cerrado: espera.</summary>
        public bool RouteCut { get; internal set; }

        public int Missions { get; internal set; }

        public bool Away => Phase == SalvageTeamPhase.Outbound || Phase == SalvageTeamPhase.Working || Phase == SalvageTeamPhase.Return;

        public SalvageLeg Current => Leg >= 0 && Leg < Legs.Count ? Legs[Leg] : null;

        /// <summary>Km que quedan hasta el final del itinerario.</summary>
        public double RemainingKm
        {
            get
            {
                double km = 0;
                for (int i = Math.Max(0, Leg); i < Legs.Count; i++) km += Legs[i].Length;
                return Math.Max(0, km - LegKm);
            }
        }

        /// <summary>Punto del plano: en Base Central, sobre su tramo o sobre los restos.</summary>
        public MapPoint PointOn(RouteNetworkState network)
        {
            SalvageLeg leg = Current;
            if (leg != null) return leg.PointAt(LegKm);
            if (Legs.Count > 0 && Phase == SalvageTeamPhase.Working) return Legs[Legs.Count - 1].PointAt(Legs[Legs.Count - 1].Length);
            return network != null && network.Base != null ? MapGeometry.Of(network.Base) : default;
        }

        internal void Clear()
        {
            Site = 0;
            Legs.Clear();
            Leg = 0;
            LegKm = 0;
            WorkLeft = 0;
            WorkTotal = 0;
            RouteCut = false;
        }
    }

    /// <summary>
    /// Salvamento en ruta (0.0.38): restos registrados en las rutas y equipos de recuperación, con la
    /// política de salida automática y los totales de campaña. Se guarda y entra en la huella.
    /// </summary>
    public sealed class SalvageState : ISaveParticipant, IStateHashContributor
    {
        public const string Unlock = "unl.salvage";
        public const string Callsign = "SALVAMENTO EN RUTA";

        /// <summary>Marcha de un equipo de recuperación (km/h, antes del firme).</summary>
        public const double TeamKmh = 40;

        /// <summary>Carga de un equipo sin grúa pesada (kg).</summary>
        public const double BaseCapacityKg = 1200;

        /// <summary>Ritmo de carga sin grúa pesada (kg por minuto, a pleno rendimiento).</summary>
        public const double LoadRateKg = 15;

        /// <summary>Minutos de asegurar la zona antes de cargar.</summary>
        public const double SetupMinutes = 20;

        /// <summary>Minutos de desactivar una trampa localizada.</summary>
        public const double DefuseMinutes = 30;

        /// <summary>Probabilidad base de localizar una trampa antes de que estalle.</summary>
        public const double EodBase = 0.4;

        /// <summary>Contenido que destruye una trampa al estallar.</summary>
        public const double TrapLoss = 0.5;

        /// <summary>Minutos fuera de servicio tras una trampa con bajas.</summary>
        public const int TrapRecoverMinutes = 720;

        /// <summary>Probabilidad de ataque por evaluación de 10 min con el riesgo de referencia de la red.</summary>
        public const double AttackChance = 0.006;

        /// <summary>Un equipo parado cargando sobre los restos atrae más ataques que en marcha.</summary>
        public const double WorkingExposure = 1.5;

        public const double MinAttackLoss = 0.3;
        public const double MaxAttackLoss = 0.6;
        public const double MinAttackHalt = 20;
        public const double MaxAttackHalt = 40;
        public const double AttackActivity = 0.15;

        /// <summary>Probabilidad de que el equipo se repliegue tras un ataque en camino o cargando.</summary>
        public const double AbortChance = 0.25;

        /// <summary>Probabilidad por hora y km de ruta de que las patrullas localicen vehículos abandonados.</summary>
        public const double DiscoveryPerKmHour = 0.00008;

        /// <summary>Por encima de esta actividad hostil las patrullas no se detienen a buscar.</summary>
        public const double DiscoveryMaxActivity = 0.35;

        public const int MaxSites = 12;
        public const int MaxTeams = 4;

        /// <summary>Por debajo de estos kg los restos dejan de contar.</summary>
        public const double MinKg = 5;

        /// <summary>Restos mayores para la política CARGA Y RESTOS MAYORES.</summary>
        public const double ValuableKg = 250;

        /// <summary>La política CARGA Y RESTOS MAYORES no entra en rutas con más riesgo por tránsito.</summary>
        public const double ValuableMaxRisk = 0.15;

        public const int EventMinutes = 10;
        public const int ReportMinutes = 360;

        private readonly List<SalvageSite> _sites = new List<SalvageSite>();
        private readonly int[] _bySource = new int[SalvageSources.Count];
        private readonly List<SalvageTeam> _teams = new List<SalvageTeam>();
        private readonly GameCatalog _catalog;
        private readonly RouteNetworkState _network;

        public SalvageState(GameCatalog catalog, RouteNetworkState network)
        {
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _network = network;
        }

        public GameCatalog Catalog => _catalog;

        public bool HasCatalog => _catalog.SalvageKinds.Count > 0;

        public IReadOnlyList<SalvageSite> Sites => _sites;

        public IReadOnlyList<SalvageTeam> Teams => _teams;

        public SalvagePolicy Policy { get; internal set; }

        public bool Announced { get; internal set; }

        public long Minute { get; internal set; }

        public int NextNumber { get; internal set; } = 1;

        public int TotalSites { get; internal set; }

        /// <summary>Restos registrados en campaña con el origen indicado.</summary>
        public int SitesFrom(SalvageSource source) => (int)source >= 0 && (int)source < _bySource.Length ? _bySource[(int)source] : 0;

        internal void CountSource(SalvageSource source)
        {
            if ((int)source >= 0 && (int)source < _bySource.Length) _bySource[(int)source]++;
        }

        public int TotalMissions { get; internal set; }

        public double TotalRecoveredKg { get; internal set; }

        /// <summary>Artículos entregados en Base Central por los equipos.</summary>
        public List<ConvoyLoad> Recovered { get; } = new List<ConvoyLoad>();

        public double TotalLootedKg { get; internal set; }

        public int TotalExpired { get; internal set; }

        public int TotalTraps { get; internal set; }

        public int TotalDefused { get; internal set; }

        public int TotalAttacks { get; internal set; }

        public double TotalWastedKg { get; internal set; }

        public double PeriodRecoveredKg { get; internal set; }

        public double PeriodLootedKg { get; internal set; }

        public int PeriodSites { get; internal set; }

        public int Revision { get; private set; }

        internal void Touch() => Revision++;

        internal List<SalvageSite> SiteList => _sites;

        internal List<SalvageTeam> TeamList => _teams;

        public SalvageSite Site(int number)
        {
            for (int i = 0; i < _sites.Count; i++)
            {
                if (_sites[i].Number == number) return _sites[i];
            }

            return null;
        }

        public SalvageTeam Team(int index) => index >= 1 && index <= _teams.Count ? _teams[index - 1] : null;

        public SalvageSite SiteOn(RouteEdgeState edge)
        {
            for (int i = 0; i < _sites.Count; i++)
            {
                if (_sites[i].Edge == edge) return _sites[i];
            }

            return null;
        }

        public int IdleTeams
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _teams.Count; i++)
                {
                    if (_teams[i].Phase == SalvageTeamPhase.Idle) n++;
                }

                return n;
            }
        }

        public double SitesKg
        {
            get
            {
                double kg = 0;
                for (int i = 0; i < _sites.Count; i++) kg += Kg(_sites[i].Contents);
                return kg;
            }
        }

        internal void EnsureTeams(int count)
        {
            count = Math.Max(1, Math.Min(MaxTeams, count));
            while (_teams.Count < count) _teams.Add(new SalvageTeam(_teams.Count + 1));
        }

        /// <summary>Masa aprovechable de unas líneas (kg): unidades enteras, líquidos y combustible por décimas.</summary>
        public double Kg(List<ConvoyLoad> lines)
        {
            double kg = 0;
            for (int i = 0; i < lines.Count; i++) kg += Whole(lines[i].Item, lines[i].Amount) * _catalog.Items[lines[i].Item].UnitMassKg;
            return kg;
        }

        /// <summary>Cantidad que se puede cargar: unidades enteras salvo líquidos y combustible (décimas).</summary>
        public double Whole(ItemId item, double amount) => Bulk(item) ? Math.Floor(amount * 10 + 1e-9) / 10 : Math.Floor(amount + 1e-9);

        /// <summary>Líquidos y combustibles se cargan a granel; el resto por unidades enteras.</summary>
        public bool Bulk(ItemId item)
        {
            StorageClass c = _catalog.Items[item].StorageClass;
            return c == StorageClass.Liquid || c == StorageClass.Fuel;
        }

        /// <summary>Hay carga de convoy (palés, cajas de suministro) entre los restos.</summary>
        public bool HasCargo(SalvageSite site)
        {
            for (int i = 0; i < site.Contents.Count; i++)
            {
                ItemCategory c = _catalog.Items[site.Contents[i].Item].Category;
                if (c == ItemCategory.Cargo || c == ItemCategory.Supply) return true;
            }

            return false;
        }

        /// <summary>El mismo texto que <see cref="Describe"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public TextComposer AddDescribe(TextComposer into, List<ConvoyLoad> lines)
        {
            int start = into.Length;
            for (int i = 0; i < lines.Count; i++)
            {
                double amount = Whole(lines[i].Item, lines[i].Amount);
                if (amount <= 1e-9) continue;
                if (into.Length > start) into.Add(", ");
                ConvoyPlanner.AddAmountText(into, _catalog, lines[i].Item, amount);
            }

            return into.Length > start ? into : into.Add("NADA APROVECHABLE");
        }

        /// <summary>"12 CHATARRA, 3 REPUESTOS" con unidades enteras (salvo líquidos).</summary>
        public string Describe(List<ConvoyLoad> lines)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < lines.Count; i++)
            {
                double amount = Whole(lines[i].Item, lines[i].Amount);
                if (amount <= 1e-9) continue;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(ConvoyPlanner.AmountText(_catalog, lines[i].Item, amount));
            }

            return sb.Length > 0 ? sb.ToString() : "NADA APROVECHABLE";
        }

        public string SaveKey => "log.salvage";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            root.Set("minute", Minute);
            root.Set("announced", Announced);
            root.Set("policy", (int)Policy);
            root.Set("next", NextNumber);
            root.Set("sites", TotalSites);
            var bySource = new JsonArray();
            for (int i = 0; i < _bySource.Length; i++) bySource.Add(_bySource[i]);
            root.Set("bySource", bySource);
            root.Set("missions", TotalMissions);
            root.Set("kg", TotalRecoveredKg);
            root.Set("looted", TotalLootedKg);
            root.Set("expired", TotalExpired);
            root.Set("traps", TotalTraps);
            root.Set("defused", TotalDefused);
            root.Set("attacks", TotalAttacks);
            root.Set("wasted", TotalWastedKg);
            root.Set("periodKg", PeriodRecoveredKg);
            root.Set("periodLooted", PeriodLootedKg);
            root.Set("periodSites", PeriodSites);
            root.Set("recovered", Lines(Recovered));
            var sites = new JsonArray();
            foreach (SalvageSite s in _sites)
            {
                sites.Add(new JsonObject().Set("n", s.Number).Set("kind", s.Kind.Id).Set("edge", s.Edge.Definition.Id).Set("at", s.At).Set("origin", s.Origin)
                    .Set("created", s.Created).Set("trapped", s.Trapped).Set("defused", s.Defused).Set("looted", s.LootedKg).Set("initial", s.InitialKg)
                    .Set("team", s.Team).Set("contents", Lines(s.Contents)));
            }

            root.Set("list", sites);
            var teams = new JsonArray();
            foreach (SalvageTeam t in _teams)
            {
                var legs = new JsonArray();
                foreach (SalvageLeg l in t.Legs) legs.Add(new JsonObject().Set("edge", l.Edge.Definition.Id).Set("from", l.From.Id).Set("start", l.Start).Set("end", l.End));
                teams.Add(new JsonObject().Set("phase", (int)t.Phase).Set("site", t.Site).Set("leg", t.Leg).Set("km", t.LegKm).Set("work", t.WorkLeft)
                    .Set("workTotal", t.WorkTotal).Set("halt", t.HaltUntil).Set("ready", t.ReadyAt).Set("departed", t.Departed).Set("casualties", t.Casualties)
                    .Set("cut", t.RouteCut).Set("missions", t.Missions).Set("legs", legs).Set("load", Lines(t.Load)));
            }

            root.Set("teams", teams);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            Minute = Math.Max(0, state.GetLong("minute", 0));
            Announced = state.GetBool("announced", Minute > 0);
            int policy = state.GetInt("policy", 0);
            Policy = policy >= 0 && policy <= (int)SalvagePolicy.All ? (SalvagePolicy)policy : SalvagePolicy.Manual;
            NextNumber = Math.Max(1, state.GetInt("next", 1));
            TotalSites = Math.Max(0, state.GetInt("sites", 0));
            JsonArray bySource = state.GetArray("bySource", true);
            for (int i = 0; i < _bySource.Length; i++) _bySource[i] = bySource != null && i < bySource.Count ? Math.Max(0, bySource[i].AsInt()) : 0;
            TotalMissions = Math.Max(0, state.GetInt("missions", 0));
            TotalRecoveredKg = Positive(state.GetDouble("kg", 0));
            TotalLootedKg = Positive(state.GetDouble("looted", 0));
            TotalExpired = Math.Max(0, state.GetInt("expired", 0));
            TotalTraps = Math.Max(0, state.GetInt("traps", 0));
            TotalDefused = Math.Max(0, state.GetInt("defused", 0));
            TotalAttacks = Math.Max(0, state.GetInt("attacks", 0));
            TotalWastedKg = Positive(state.GetDouble("wasted", 0));
            PeriodRecoveredKg = Positive(state.GetDouble("periodKg", 0));
            PeriodLootedKg = Positive(state.GetDouble("periodLooted", 0));
            PeriodSites = Math.Max(0, state.GetInt("periodSites", 0));
            ReadLines(state.GetArray("recovered", true), Recovered, context);
            _sites.Clear();
            _teams.Clear();
            JsonArray sites = state.GetArray("list", true);
            for (int i = 0; i < sites.Count && _sites.Count < MaxSites; i++)
            {
                JsonObject o = sites[i].AsObject();
                SalvageKindDefinition kind;
                RouteEdgeState edge = _network != null ? _network.Edge(o.GetString("edge", string.Empty)) : null;
                if (!_catalog.SalvageKinds.TryGet(o.GetString("kind", string.Empty), out kind) || edge == null)
                {
                    context.Warn("RESTOS EN RUTA DESCARTADOS (CLASE O RUTA RETIRADA DEL CATÁLOGO): N.º " + o.GetInt("n", 0));
                    continue;
                }

                int number = Math.Max(1, o.GetInt("n", NextNumber));
                if (Site(number) != null) continue;
                var s = new SalvageSite(number, kind, edge, Math.Max(0, Math.Min(1, Finite(o.GetDouble("at", 0.5), 0.5))))
                {
                    Origin = o.GetString("origin", string.Empty),
                    Created = Math.Max(0, Math.Min(Minute, o.GetLong("created", Minute))),
                    Trapped = o.GetBool("trapped", false),
                    Defused = o.GetBool("defused", false),
                    LootedKg = Positive(o.GetDouble("looted", 0)),
                    InitialKg = Positive(o.GetDouble("initial", 0)),
                    Team = Math.Max(0, o.GetInt("team", 0)),
                };
                ReadLines(o.GetArray("contents", true), s.Contents, context);
                if (number >= NextNumber) NextNumber = number + 1;
                _sites.Add(s);
            }

            JsonArray teams = state.GetArray("teams", true);
            for (int i = 0; i < teams.Count && _teams.Count < MaxTeams; i++)
            {
                JsonObject o = teams[i].AsObject();
                var t = new SalvageTeam(_teams.Count + 1);
                int phase = o.GetInt("phase", 0);
                t.Phase = phase >= 0 && phase <= (int)SalvageTeamPhase.Recovering ? (SalvageTeamPhase)phase : SalvageTeamPhase.Idle;
                t.Site = Math.Max(0, o.GetInt("site", 0));
                t.WorkLeft = Positive(o.GetDouble("work", 0));
                t.WorkTotal = Positive(o.GetDouble("workTotal", 0));
                t.HaltUntil = Math.Max(0, o.GetLong("halt", 0));
                t.ReadyAt = Math.Max(0, o.GetLong("ready", 0));
                t.Departed = Math.Max(0, Math.Min(Minute, o.GetLong("departed", 0)));
                t.Casualties = o.GetBool("casualties", false);
                t.RouteCut = o.GetBool("cut", false);
                t.Missions = Math.Max(0, o.GetInt("missions", 0));
                JsonArray legs = o.GetArray("legs", true);
                bool broken = false;
                for (int k = 0; k < legs.Count; k++)
                {
                    JsonObject l = legs[k].AsObject();
                    RouteEdgeState edge = _network != null ? _network.Edge(l.GetString("edge", string.Empty)) : null;
                    RouteNodeDefinition from;
                    if (edge == null || !_catalog.RouteNodes.TryGet(l.GetString("from", string.Empty), out from)
                        || (edge.Definition.From != from && edge.Definition.To != from))
                    {
                        broken = true;
                        break;
                    }

                    double length = edge.Definition.DistanceKm;
                    t.Legs.Add(new SalvageLeg(edge, from, Clamp(l.GetDouble("start", 0), length), Clamp(l.GetDouble("end", length), length)));
                }

                ReadLines(o.GetArray("load", true), t.Load, context);
                t.Leg = Math.Max(0, Math.Min(t.Legs.Count, o.GetInt("leg", 0)));
                SalvageLeg current = t.Current;
                t.LegKm = current != null ? Math.Max(0, Math.Min(current.Length, Finite(o.GetDouble("km", 0), 0))) : 0;
                if (broken || (t.Away && t.Phase != SalvageTeamPhase.Working && t.Current == null))
                {
                    context.Warn("EQUIPO " + t.Callsign + " CON ITINERARIO NO VÁLIDO: SE DA POR REGRESADO A BASE CENTRAL");
                    t.Clear();
                    t.Phase = SalvageTeamPhase.Idle;
                }

                _teams.Add(t);
            }

            // Restos y equipos se apuntan mutuamente: se descartan las referencias rotas.
            foreach (SalvageSite s in _sites)
            {
                SalvageTeam t = Team(s.Team);
                if (t == null || t.Site != s.Number || !t.Away || t.Phase == SalvageTeamPhase.Return) s.Team = 0;
            }

            foreach (SalvageTeam t in _teams)
            {
                if ((t.Phase == SalvageTeamPhase.Outbound || t.Phase == SalvageTeamPhase.Working) && Site(t.Site) == null) t.Site = 0;
            }

            Revision++;
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Minute).Add(Announced).Add((int)Policy).Add(NextNumber).Add(TotalSites).Add(TotalMissions).Add(TotalRecoveredKg).Add(TotalLootedKg)
                .Add(TotalExpired).Add(TotalTraps).Add(TotalDefused).Add(TotalAttacks).Add(TotalWastedKg).Add(PeriodRecoveredKg).Add(PeriodLootedKg).Add(PeriodSites);
            Hash(hasher, Recovered);
            for (int i = 0; i < _bySource.Length; i++) hasher.Add(_bySource[i]);
            hasher.Add(_sites.Count);
            foreach (SalvageSite s in _sites)
            {
                hasher.Add(s.Number).Add(s.Kind.Index).Add(s.Edge.Definition.Index).Add(s.At).Add(s.Origin).Add(s.Created).Add(s.Trapped).Add(s.Defused)
                    .Add(s.LootedKg).Add(s.InitialKg).Add(s.Team);
                Hash(hasher, s.Contents);
            }

            hasher.Add(_teams.Count);
            foreach (SalvageTeam t in _teams)
            {
                hasher.Add((int)t.Phase).Add(t.Site).Add(t.Leg).Add(t.LegKm).Add(t.WorkLeft).Add(t.WorkTotal).Add(t.HaltUntil).Add(t.ReadyAt).Add(t.Departed)
                    .Add(t.Casualties).Add(t.RouteCut).Add(t.Missions).Add(t.Legs.Count);
                foreach (SalvageLeg l in t.Legs) hasher.Add(l.Edge.Definition.Index).Add(l.From.Index).Add(l.Start).Add(l.End);
                Hash(hasher, t.Load);
            }
        }

        private static void Hash(StateHasher hasher, List<ConvoyLoad> lines)
        {
            hasher.Add(lines.Count);
            for (int i = 0; i < lines.Count; i++) hasher.Add(lines[i].Item.Index).Add(lines[i].Amount);
        }

        private JsonArray Lines(List<ConvoyLoad> lines)
        {
            var array = new JsonArray();
            for (int i = 0; i < lines.Count; i++) array.Add(new JsonObject().Set("item", _catalog.Items[lines[i].Item].Id).Set("amount", lines[i].Amount));
            return array;
        }

        private void ReadLines(JsonArray array, List<ConvoyLoad> lines, RestoreContext context)
        {
            lines.Clear();
            for (int i = 0; i < array.Count; i++)
            {
                JsonObject o = array[i].AsObject();
                ItemId item;
                if (!_catalog.Items.TryGet(o.GetString("item", string.Empty), out item))
                {
                    context.Warn("ARTÍCULO RETIRADO DEL CATÁLOGO EN EL SALVAMENTO: " + o.GetString("item", "?"));
                    continue;
                }

                double amount = Positive(o.GetDouble("amount", 0));
                if (amount > 1e-9) ConvoyState.AddTo(lines, item, amount);
            }
        }

        private static double Positive(double value) => double.IsNaN(value) || double.IsInfinity(value) ? 0 : Math.Max(0, value);

        private static double Finite(double value, double fallback) => double.IsNaN(value) || double.IsInfinity(value) ? fallback : value;

        private static double Clamp(double value, double length) => Math.Max(0, Math.Min(length, Finite(value, 0)));
    }
}
