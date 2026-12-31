using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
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
    /// </summary>
    public sealed class RoadWorksModel
    {
        private readonly List<RoadWorkRow> _rows = new List<RoadWorkRow>();
        private readonly List<string> _weakLines = new List<string>();
        private readonly List<RoadWork> _queue = new List<RoadWork>();
        private readonly Dictionary<string, string> _impact = new Dictionary<string, string>(StringComparer.Ordinal);
        private string _impactKey = string.Empty;
        private int _shape = -1;
        private readonly RefreshGate _gate = new RefreshGate();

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

            // Puerta de refresco (0.0.80): la firma común de la logística (entre minutos, el material de Base Central).
            _gate.Begin(game);
            LogisticsSignature.Add(_gate, context);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();

            int clearing = 0;
            for (int i = 0; i < network.Edges.Count; i++)
            {
                if (network.Edges[i].Clearing) clearing++;
            }

            int working = state.WorkingCount;
            double rate = RoadWorksState.PhaseRate(network.Phase) * Math.Max(0, context.Modifiers.Factor(StatKeys.RoadWorksSpeed));
            EngineersText = "SECCIONES DE ZAPADORES " + network.Engineers + " · EN DESPEJE " + clearing + " · EN OBRA " + working + " · LIBRES "
                + Math.Max(0, network.Engineers - clearing - working) + " · RITMO DE OBRA " + Percent(rate) + " (" + network.Phase.ToLabel() + ")";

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

            var sb = new StringBuilder("OBRAS DE VÍAS: EN COLA ").Append(_queue.Count).Append('/').Append(RoadWorksState.MaxOrdered)
                .Append(" · TERMINADAS ").Append(state.TotalCompleted)
                .Append(" · VÍAS SECUNDARIAS ABIERTAS ").Append(opened).Append(" DE ").Append(secondary);
            if (halted > 0) sb.Append(" · ").Append(halted).Append(halted == 1 ? " OBRA EN REPLIEGUE" : " OBRAS EN REPLIEGUE");
            StatusText = sb.ToString();
            Alert = halted > 0;

            List<RouteWeakPoint> weak = RouteRedundancy.WeakPoints(network);
            WeakPoints = weak.Count;
            List<RouteNodeDefinition> exposed = RouteRedundancy.Exposed(weak);
            _weakLines.Clear();
            for (int i = 0; i < weak.Count; i++) _weakLines.Add(RouteNetworkSystem.Label(weak[i].Edge) + " → " + weak[i].Callsigns);
            RedundancyText = weak.Count == 0
                ? "SIN PUNTOS ÚNICOS DE FALLO: TODO PUESTO CONECTADO CONSERVA RUTA SI CAE CUALQUIER TRAMO"
                : "PUNTOS ÚNICOS DE FALLO: " + weak.Count + (weak.Count == 1 ? " RUTA" : " RUTAS") + " · PUESTOS EXPUESTOS: " + Callsigns(exposed);

            SummaryText = "EN CAMPAÑA: " + state.TotalCompleted + " OBRAS TERMINADAS · " + state.TotalOpened + " VÍAS ABIERTAS · " + state.TotalFindings
                + " OBSTÁCULOS EN RECONOCIMIENTO · " + state.TotalAttacks + " ATAQUES (" + RouteNetworkSystem.Hours(state.TotalLostMinutes) + " DE TRABAJO PERDIDO) · "
                + state.TotalCanceled + " CANCELADAS";

            Impacts(context, state, network, weak, exposed);
            Bind(context, state, network, economy);
            if (_rows.Count == _shape) return;
            _shape = _rows.Count;
            StructureRevision++;
        }

        private void Bind(SimulationContext context, RoadWorksState state, RouteNetworkState network, EconomyState economy)
        {
            while (_rows.Count < state.Works.Count) _rows.Add(new RoadWorkRow());
            while (_rows.Count > state.Works.Count) _rows.RemoveAt(_rows.Count - 1);
            for (int i = 0; i < state.Works.Count; i++)
            {
                RoadWork w = state.Works[i];
                RoadWorkDefinition d = w.Definition;
                RoadWorkRow row = _rows[i];
                RouteEdgeState edge = network.Edge(d.Route);
                row.Id = d.Id;
                row.Kind = d.Kind;
                row.Title = RoadWorkKinds.Label(d.Kind) + " · " + d.Name;
                row.RouteId = d.Route.Id;
                row.RouteText = RouteNetworkSystem.Label(d.Route) + " · " + RoadClasses.Label(edge != null ? edge.Road : d.Route.Road) + " · "
                    + RouteNetworkSystem.Km(d.Route.DistanceKm) + (edge != null && !edge.Opened ? " · SIN ABRIR" : string.Empty);
                row.EffectText = d.EffectText;
                row.CostText = d.Cost.Describe(economy.Catalog);
                row.DurationText = (d.ReconMinutes > 0 ? RouteNetworkSystem.Hours(d.ReconMinutes) + " DE RECONOCIMIENTO + " : string.Empty)
                    + RouteNetworkSystem.Hours(d.BuildMinutes) + " DE OBRA";
                row.Status = w.Status;
                row.Progress = w.Fraction;
                row.Working = w.Working;
                row.Held = w.Ordered && !w.Working;
                row.CanCancel = w.Ordered;
                row.CanPrioritize = w.Ordered && state.PositionOf(w) > 1;
                string block = w.Status == RoadWorkStatus.Planned ? BlockOf(context, state, economy, w) : string.Empty;
                row.CanOrder = w.Status == RoadWorkStatus.Planned && block.Length == 0;
                row.OrderBlock = block;
                row.Short = block.StartsWith("FALTAN ", StringComparison.Ordinal);
                row.StateText = StateOf(state, w, block);
                string impact;
                row.ImpactText = w.Done
                    ? "TERMINADA TRAS " + RouteNetworkSystem.Hours(w.FinishedAt - w.OrderedAt) + (w.Attacks > 0 ? " · " + w.Attacks + (w.Attacks == 1 ? " ATAQUE" : " ATAQUES") : string.Empty)
                    : _impact.TryGetValue(d.Id, out impact) ? impact : string.Empty;
                row.Hint = d.Name + ": " + d.Description.ToUpperInvariant();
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
        /// Impacto de cada obra pendiente con el planificador sobre la red supuesta: tiempos más rápidos
        /// a los puestos que mejoran y puntos únicos de fallo; para los puestos de control, el riesgo de
        /// la ruta. Se recalcula solo si cambian la red, las obras o la marcha.
        /// </summary>
        private void Impacts(SimulationContext context, RoadWorksState state, RouteNetworkState network, List<RouteWeakPoint> weak, List<RouteNodeDefinition> exposed)
        {
            string key = network.Revision + "|" + state.Revision + "|" + network.SpeedFactor.ToString("R", CultureInfo.InvariantCulture) + "|" + (int)network.Phase;
            if (key == _impactKey) return;
            _impactKey = key;
            _impact.Clear();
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

                    _impact[w.Id] = "IMPACTO: RIESGO POR TRÁNSITO " + RouteNetworkSystem.Percent(network.Risk(edge)) + " → "
                        + RouteNetworkSystem.Percent(network.Risk(edge, network.Phase, variant.Fortification))
                        + (users.Count > 0 ? " · EN EL ITINERARIO DE " + Callsigns(users) : " · FUERA DE LOS ITINERARIOS ACTUALES");
                    continue;
                }

                var gains = new StringBuilder();
                for (int i = 0; i < before.Length; i++)
                {
                    RoutePlan after = RoutePlanner.Plan(network, network.Base, network.Outposts[i].Node, speed, RouteCriterion.Fastest, variant);
                    if (!after.Reachable) continue;
                    if (before[i].Reachable && after.Hours >= before[i].Hours - 1.0 / 60) continue;
                    if (gains.Length > 0) gains.Append(", ");
                    gains.Append(network.Outposts[i].Node.Callsign).Append(' ')
                        .Append(before[i].Reachable ? RouteNetworkSystem.Hours(before[i].Hours * 60) : "SIN RUTA").Append(" → ").Append(RouteNetworkSystem.Hours(after.Hours * 60));
                }

                List<RouteWeakPoint> weakAfter = RouteRedundancy.WeakPoints(network, variant);
                List<RouteNodeDefinition> exposedAfter = RouteRedundancy.Exposed(weakAfter);
                var covered = new List<RouteNodeDefinition>();
                for (int i = 0; i < exposed.Count; i++)
                {
                    if (!exposedAfter.Contains(exposed[i])) covered.Add(exposed[i]);
                }

                var text = new StringBuilder("IMPACTO: ");
                text.Append(gains.Length > 0 ? gains.ToString() : "SIN CAMBIO DE TIEMPOS");
                text.Append(" · PUNTOS ÚNICOS DE FALLO ").Append(weak.Count);
                if (weakAfter.Count != weak.Count) text.Append(" → ").Append(weakAfter.Count);
                if (covered.Count > 0) text.Append(" (CUBRE ").Append(Callsigns(covered)).Append(')');
                _impact[w.Id] = text.ToString();
            }
        }

        private static string Callsigns(List<RouteNodeDefinition> nodes)
        {
            if (nodes.Count == 0) return "NINGUNO";
            var sb = new StringBuilder();
            for (int i = 0; i < nodes.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(nodes[i].Callsign);
            }

            return sb.ToString();
        }

        private static string Percent(double fraction) => (fraction * 100).ToString("0", CultureInfo.InvariantCulture) + " %";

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
