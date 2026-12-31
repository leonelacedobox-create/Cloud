using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Timing;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Presentation
{
    /// <summary>Banda de riesgo para el color de rutas e itinerarios.</summary>
    public enum RiskBand
    {
        Low = 0,
        Medium = 1,
        High = 2,

        /// <summary>Intransitable: bloqueada o cerrada por el mando.</summary>
        Cut = 3,
    }

    /// <summary>Nodo del mapa táctico tal como lo dibuja la vista.</summary>
    public sealed class RouteNodeView
    {
        public string Id { get; internal set; }

        public string Callsign { get; internal set; }

        public string Name { get; internal set; }

        public RouteNodeKind Kind { get; internal set; }

        /// <summary>Posición normalizada en el plano [0, 1] (x al este, y hacia abajo = sur).</summary>
        public double X { get; internal set; }

        public double Y { get; internal set; }

        /// <summary>Puesto avanzado sin ruta terrestre desde Base Central.</summary>
        public bool Isolated { get; internal set; }

        /// <summary>Texto de ayuda: "PUESTO AVANZADO PUENTE NORTE · 18 KM · BC › DIN › PN".</summary>
        public string Hint { get; internal set; }
    }

    /// <summary>Ruta del mapa táctico con su situación y riesgo.</summary>
    public sealed class RouteEdgeView
    {
        public string Id { get; internal set; }

        /// <summary>"NACIONAL NORTE".</summary>
        public string Name { get; internal set; }

        /// <summary>"BC–DIN".</summary>
        public string Ends { get; internal set; }

        public int From { get; internal set; }

        public int To { get; internal set; }

        /// <summary>"AUTOVÍA · 10 KM".</summary>
        public string RoadText { get; internal set; }

        /// <summary>"ABIERTA" / "FIRME DAÑADO · 6 H 20 MIN" / "BLOQUEADA · DESPEJE 45 %"...</summary>
        public string StatusText { get; internal set; }

        /// <summary>"RIESGO 3.4 %" (con actividad hostil si la hay).</summary>
        public string RiskText { get; internal set; }

        public double Risk { get; internal set; }

        public RiskBand Band { get; internal set; }

        public bool Closed { get; internal set; }

        public bool Blocked { get; internal set; }

        public bool Degraded { get; internal set; }

        /// <summary>Los zapadores la despejan primero por orden del mando.</summary>
        public bool Prioritized { get; internal set; }

        /// <summary>Una sección de zapadores trabaja en ella.</summary>
        public bool Clearing { get; internal set; }

        /// <summary>Forma parte del itinerario elegido a algún sector.</summary>
        public bool OnRoute { get; internal set; }

        /// <summary>Actividad hostil elevada.</summary>
        public bool Hostile { get; internal set; }

        /// <summary>Vía secundaria aún sin abrir (0.0.37): se dibuja tenue y no admite órdenes de tráfico.</summary>
        public bool Unopened { get; internal set; }

        /// <summary>Vía secundaria (abierta o no).</summary>
        public bool Secondary { get; internal set; }
    }

    /// <summary>Itinerario elegido de Base Central a un sector.</summary>
    public sealed class SectorRouteRow
    {
        public string NodeId { get; internal set; }

        public string Callsign { get; internal set; }

        /// <summary>"PUENTE NORTE".</summary>
        public string Name { get; internal set; }

        /// <summary>"BC › DIN › PN".</summary>
        public string Path { get; internal set; }

        /// <summary>"18 KM · 0 H 25 MIN · RIESGO 3.1 %" / "SIN RUTA TERRESTRE DESDE BASE CENTRAL".</summary>
        public string Text { get; internal set; }

        public double Risk { get; internal set; }

        public RiskBand Band { get; internal set; }

        public bool Isolated { get; internal set; }

        /// <summary>El itinerario elegido supera la distancia mínima del sector (desvío).</summary>
        public bool Detour { get; internal set; }
    }

    /// <summary>
    /// MAPA TÁCTICO DE RUTAS (0.0.26) en la pestaña LOGÍSTICA: plano de Base Central, depósitos
    /// intermedios y puestos avanzados con sus rutas coloreadas por estado y riesgo, itinerario
    /// elegido a cada sector (distancia, tiempo del vehículo de referencia y riesgo acumulado),
    /// lista de rutas con cierre/reapertura y prioridad de despeje, zapadores y criterio de ruta.
    /// </summary>
    public sealed class RouteMapModel
    {
        /// <summary>Umbrales de banda de riesgo por tramo.</summary>
        public const double EdgeMedium = 0.04;

        public const double EdgeHigh = 0.10;

        /// <summary>Umbrales de banda de riesgo acumulado por itinerario.</summary>
        public const double PathMedium = 0.10;

        public const double PathHigh = 0.25;

        private readonly List<RouteNodeView> _nodes = new List<RouteNodeView>();
        private readonly List<RouteEdgeView> _edges = new List<RouteEdgeView>();
        private readonly List<SectorRouteRow> _sectors = new List<SectorRouteRow>();
        private readonly RefreshGate _gate = new RefreshGate();

        public bool Visible { get; private set; }

        /// <summary>"15 ABIERTAS · 1 DEGRADADA · 1 BLOQUEADA · NOCHE: RIESGO ×1.7".</summary>
        public string StatusText { get; private set; } = string.Empty;

        /// <summary>"ZAPADORES (1 SECCIÓN): DESPEJANDO …" / "SIN BLOQUEOS QUE DESPEJAR".</summary>
        public string EngineersText { get; private set; } = string.Empty;

        /// <summary>"TIEMPOS PARA CAMIÓN 6X6 (55 KM/H) · CRITERIO EQUILIBRADA".</summary>
        public string ReferenceText { get; private set; } = string.Empty;

        /// <summary>"BLOQUEOS 4 · DESPEJES 3 · DAÑOS EN FIRME 1 · AVISTAMIENTOS 22".</summary>
        public string SummaryText { get; private set; } = string.Empty;

        public RouteCriterion Criterion { get; private set; }

        /// <summary>Algún puesto aislado o alguna ruta bloqueada.</summary>
        public bool Alert { get; private set; }

        public IReadOnlyList<RouteNodeView> Nodes => _nodes;

        public IReadOnlyList<RouteEdgeView> Edges => _edges;

        public IReadOnlyList<SectorRouteRow> Sectors => _sectors;

        /// <summary>Cambia cuando cambia el número de nodos o rutas.</summary>
        public int StructureRevision { get; private set; }

        /// <summary>Firma del aspecto del plano: si no cambia, no hace falta repintar.</summary>
        public string Signature { get; private set; } = string.Empty;

        public void Refresh(GameManager game)
        {
            RouteNetworkState state;
            if (game == null || !game.Context.Services.TryGet(out state) || !state.HasNetwork)
            {
                Visible = false;
                _gate.Reset();
                return;
            }

            Visible = RouteNetworkSystem.IsUnlocked(game.Context);
            if (!Visible)
            {
                _gate.Reset();
                return;
            }

            // Puerta de refresco (0.0.86): la firma común de la logística.
            _gate.Begin(game);
            LogisticsSignature.Add(_gate, game.Context);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            Criterion = state.Criterion;
            double speed = RouteNetworkSystem.ReferenceSpeed(state);
            VehicleDefinition reference = RoutePlanner.ReferenceVehicle(state.Catalog.Vehicles);
            BindNodes(state);
            var onRoute = new HashSet<RouteEdgeState>();
            BindSectors(state, speed, onRoute);
            BindEdges(state, onRoute);

            int blocked = state.Count(RouteStatus.Blocked);
            int isolated = state.IsolatedCount;
            Alert = blocked > 0 || isolated > 0;
            var sb = new StringBuilder();
            sb.Append(state.Count(RouteStatus.Open)).Append(" ABIERTAS · ").Append(state.Count(RouteStatus.Degraded)).Append(" DEGRADADAS · ")
                .Append(blocked).Append(" BLOQUEADAS");
            int closed = state.ClosedCount;
            if (closed > 0) sb.Append(" · ").Append(closed).Append(" CERRADAS POR EL MANDO");
            int unopened = state.UnopenedCount;
            if (unopened > 0) sb.Append(" · ").Append(unopened).Append(unopened == 1 ? " VÍA SECUNDARIA SIN ABRIR" : " VÍAS SECUNDARIAS SIN ABRIR");
            if (isolated > 0) sb.Append(" · ").Append(isolated).Append(" SECTOR(ES) SIN RUTA");
            sb.Append(" · ").Append(state.Phase.ToLabel()).Append(": RIESGO ×")
                .Append(RouteNetworkState.PhaseRisk(state.Phase).ToString("0.0#", CultureInfo.InvariantCulture));
            StatusText = sb.ToString();
            ReferenceText = (reference != null ? "TIEMPOS PARA " + reference.Name + " (" + F0(reference.SpeedKmh) + " KM/H)" : "TIEMPOS PARA 50 KM/H")
                + " · CRITERIO " + RoutePlanner.Label(state.Criterion);
            EngineersText = EngineersOf(state);
            SummaryText = "EN CAMPAÑA: " + state.TotalBlocks + " BLOQUEOS · " + state.TotalCleared + " DESPEJES · " + state.TotalDamage + " DAÑOS EN FIRME · "
                + state.TotalSightings + " AVISTAMIENTOS";
            Signature = SignatureOf();
        }

        private void BindNodes(RouteNetworkState state)
        {
            var nodes = state.Catalog.RouteNodes;
            if (_nodes.Count != nodes.Count)
            {
                StructureRevision++;
                _nodes.Clear();
                for (int i = 0; i < nodes.Count; i++) _nodes.Add(new RouteNodeView());
            }

            double minX = 0, maxX = 0, minY = 0, maxY = 0;
            for (int i = 0; i < nodes.Count; i++)
            {
                minX = Math.Min(minX, nodes[i].X);
                maxX = Math.Max(maxX, nodes[i].X);
                minY = Math.Min(minY, nodes[i].Y);
                maxY = Math.Max(maxY, nodes[i].Y);
            }

            double spanX = Math.Max(1e-6, maxX - minX);
            double spanY = Math.Max(1e-6, maxY - minY);
            for (int i = 0; i < nodes.Count; i++)
            {
                RouteNodeDefinition d = nodes[i];
                RouteNodeView v = _nodes[i];
                v.Id = d.Id;
                v.Callsign = d.Callsign;
                v.Name = d.Name;
                v.Kind = d.Kind;
                v.X = (d.X - minX) / spanX;
                v.Y = (maxY - d.Y) / spanY;
                OutpostLink link = d.Kind == RouteNodeKind.Outpost ? state.Outpost(d) : null;
                v.Isolated = link != null && link.Isolated;
                v.Hint = d.Name + (string.IsNullOrEmpty(d.Description) ? string.Empty : ": " + d.Description.ToUpperInvariant());
            }
        }

        private void BindSectors(RouteNetworkState state, double speed, HashSet<RouteEdgeState> onRoute)
        {
            if (_sectors.Count != state.Outposts.Count)
            {
                StructureRevision++;
                _sectors.Clear();
                for (int i = 0; i < state.Outposts.Count; i++) _sectors.Add(new SectorRouteRow());
            }

            for (int i = 0; i < state.Outposts.Count; i++)
            {
                OutpostLink link = state.Outposts[i];
                SectorRouteRow row = _sectors[i];
                RouteNodeDefinition node = link.Node;
                row.NodeId = node.Id;
                row.Callsign = node.Callsign;
                row.Name = node.Sector != null ? node.Sector.Name : node.Name;
                RoutePlan plan = RoutePlanner.Plan(state, state.Base, node, speed);
                row.Isolated = !plan.Reachable;
                if (!plan.Reachable)
                {
                    row.Path = "SIN RUTA";
                    row.Text = "SIN RUTA TERRESTRE DESDE BASE CENTRAL";
                    row.Risk = 1;
                    row.Band = RiskBand.Cut;
                    row.Detour = false;
                    _nodes[node.Index].Isolated = true;
                    continue;
                }

                for (int k = 0; k < plan.Legs.Count; k++) onRoute.Add(plan.Legs[k]);
                row.Path = plan.Path;
                row.Risk = plan.Risk;
                row.Band = plan.Risk >= PathHigh ? RiskBand.High : plan.Risk >= PathMedium ? RiskBand.Medium : RiskBand.Low;
                double minimum = node.Sector != null ? node.Sector.DistanceKm : plan.DistanceKm;
                row.Detour = plan.DistanceKm > minimum + 0.5;
                bool shortcut = plan.DistanceKm < minimum - 0.5;
                row.Text = RouteNetworkSystem.Km(plan.DistanceKm) + " · " + RouteNetworkSystem.Hours(plan.Hours * 60) + " · RIESGO " + RouteNetworkSystem.Percent(plan.Risk)
                    + (row.Detour ? " · DESVÍO +" + RouteNetworkSystem.Km(plan.DistanceKm - minimum) : string.Empty)
                    + (shortcut ? " · ATAJO POR VÍA SECUNDARIA −" + RouteNetworkSystem.Km(minimum - plan.DistanceKm) : string.Empty);
            }
        }

        private void BindEdges(RouteNetworkState state, HashSet<RouteEdgeState> onRoute)
        {
            if (_edges.Count != state.Edges.Count)
            {
                StructureRevision++;
                _edges.Clear();
                for (int i = 0; i < state.Edges.Count; i++) _edges.Add(new RouteEdgeView());
            }

            for (int i = 0; i < state.Edges.Count; i++)
            {
                RouteEdgeState e = state.Edges[i];
                RouteDefinition d = e.Definition;
                RouteEdgeView v = _edges[i];
                v.Id = d.Id;
                v.Name = d.Name;
                v.Ends = d.From.Callsign + "–" + d.To.Callsign;
                v.From = d.From.Index;
                v.To = d.To.Index;
                v.RoadText = RoadClasses.Label(e.Road) + " · " + RouteNetworkSystem.Km(d.DistanceKm) + (e.Road != d.Road ? " · AFIRMADA" : string.Empty)
                    + (e.Fortification < 1 - 1e-9 ? " · PUESTOS DE CONTROL" : string.Empty);
                v.Unopened = !e.Opened;
                v.Secondary = d.Secondary;
                v.Closed = e.Closed;
                v.Blocked = e.Status == RouteStatus.Blocked;
                v.Degraded = e.Status == RouteStatus.Degraded;
                v.Prioritized = state.ClearingPriority == e;
                v.Clearing = e.Clearing;
                v.OnRoute = onRoute.Contains(e);
                v.Hostile = e.Activity + 1e-9 >= RouteNetworkState.ActivityAlert;
                v.Risk = state.Risk(e);
                v.Band = !e.Passable ? RiskBand.Cut : v.Risk >= EdgeHigh ? RiskBand.High : v.Risk >= EdgeMedium ? RiskBand.Medium : RiskBand.Low;
                v.StatusText = StatusOf(e);
                v.RiskText = "RIESGO " + RouteNetworkSystem.Percent(v.Risk)
                    + (e.Activity >= 0.05 ? " · ACTIVIDAD HOSTIL " + F0(e.Activity * 100) + " %" : string.Empty);
            }
        }

        /// <summary>Situación de una ruta en una línea.</summary>
        public static string StatusOf(RouteEdgeState e)
        {
            if (!e.Opened) return "VÍA SECUNDARIA SIN ABRIR: PENDIENTE DE OBRA DE APERTURA";
            string physical;
            switch (e.Status)
            {
                case RouteStatus.Degraded:
                    physical = "FIRME DAÑADO: " + RouteNetworkState.DamageCauses[e.Cause] + " · REPARACIÓN " + RouteNetworkSystem.Hours(e.RepairMinutes);
                    break;
                case RouteStatus.Blocked:
                    physical = "BLOQUEADA: " + RouteNetworkState.BlockCauses[e.Cause] + " · DESPEJE " + F0(e.ClearFraction * 100) + " % · RESTAN "
                        + RouteNetworkSystem.Hours(e.ClearMinutes) + (e.Clearing ? " (ZAPADORES TRABAJANDO)" : " (EN ESPERA DE ZAPADORES)");
                    break;
                default:
                    physical = "ABIERTA";
                    break;
            }

            return e.Closed ? "CERRADA POR EL MANDO · " + physical : physical;
        }

        private static string EngineersOf(RouteNetworkState state)
        {
            string head = "ZAPADORES (" + state.Engineers + (state.Engineers == 1 ? " SECCIÓN" : " SECCIONES") + "): ";
            var working = new StringBuilder();
            int waiting = 0;
            for (int i = 0; i < state.Edges.Count; i++)
            {
                RouteEdgeState e = state.Edges[i];
                if (e.Status != RouteStatus.Blocked) continue;
                if (!e.Clearing)
                {
                    waiting++;
                    continue;
                }

                if (working.Length > 0) working.Append(" · ");
                working.Append("DESPEJANDO ").Append(RouteNetworkSystem.Label(e)).Append(' ').Append(F0(e.ClearFraction * 100)).Append(" %, RESTAN ")
                    .Append(RouteNetworkSystem.Hours(e.ClearMinutes));
                if (state.ClearingPriority == e) working.Append(" (PRIORIDAD DEL MANDO)");
            }

            if (working.Length == 0 && waiting == 0) return head + "SIN BLOQUEOS QUE DESPEJAR";
            if (working.Length == 0) working.Append("SIN TAREA");
            return head + working + (waiting > 0 ? " · " + waiting + " BLOQUEO(S) EN COLA" : string.Empty);
        }

        private string SignatureOf()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < _edges.Count; i++)
            {
                RouteEdgeView e = _edges[i];
                sb.Append((int)e.Band).Append(e.OnRoute ? 'R' : '-').Append(e.Degraded ? 'D' : '-').Append(e.Closed ? 'C' : '-').Append(e.Blocked ? 'B' : '-').Append(e.Unopened ? 'U' : '-');
            }

            sb.Append('/');
            for (int i = 0; i < _nodes.Count; i++) sb.Append(_nodes[i].Isolated ? 'I' : '-');
            return sb.ToString();
        }

        /// <summary>Texto corto para el panel de mando: "RUTAS: 16/17 TRANSITABLES · 1 BLOQUEO · CE SIN RUTA".</summary>
        public static string DashboardText(GameManager game) => AddDashboardText(new TextComposer(), game).ToString();

        /// <summary>El mismo texto que <see cref="DashboardText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.86).</summary>
        public static TextComposer AddDashboardText(TextComposer into, GameManager game)
        {
            RouteNetworkState state;
            if (game == null || !game.Context.Services.TryGet(out state) || !state.HasNetwork || !RouteNetworkSystem.IsUnlocked(game.Context)) return into;
            int passable = 0, opened = 0;
            for (int i = 0; i < state.Edges.Count; i++)
            {
                if (state.Edges[i].Passable) passable++;
                if (state.Edges[i].Opened) opened++;
            }

            into.Add("RUTAS: ").Add(passable).Add('/').Add(opened).Add(" TRANSITABLES");
            int blocked = state.Count(RouteStatus.Blocked);
            if (blocked > 0) into.Add(" · ").Add(blocked).Add(blocked == 1 ? " BLOQUEO" : " BLOQUEOS");
            for (int i = 0; i < state.Outposts.Count; i++)
            {
                if (state.Outposts[i].Isolated) into.Add(" · ").Add(state.Outposts[i].Node.Callsign).Add(" SIN RUTA");
            }

            return into.Add(" · CRITERIO ").Add(RoutePlanner.Label(state.Criterion));
        }

        public static bool DashboardAlert(GameManager game)
        {
            RouteNetworkState state;
            return game != null && game.Context.Services.TryGet(out state) && (state.IsolatedCount > 0 || state.Count(RouteStatus.Blocked) > 0);
        }

        /// <summary>Cierra o reabre la ruta de la fila.</summary>
        public static SetRouteClosedCommand ToggleClosed(GameManager game, RouteEdgeView edge)
        {
            if (game == null || edge == null || game.State != GameState.Running) return null;
            var cmd = new SetRouteClosedCommand(edge.Id, !edge.Closed);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Prioriza el despeje de la ruta bloqueada de la fila (de nuevo sobre la priorizada: la retira).</summary>
        public static PrioritizeClearingCommand Prioritize(GameManager game, RouteEdgeView edge)
        {
            if (game == null || edge == null || game.State != GameState.Running) return null;
            var cmd = new PrioritizeClearingCommand(edge.Prioritized ? null : edge.Id);
            game.Enqueue(cmd);
            return cmd;
        }

        public static SetRouteCriterionCommand SetCriterion(GameManager game, RouteCriterion criterion)
        {
            if (game == null || game.State != GameState.Running) return null;
            var cmd = new SetRouteCriterionCommand(criterion);
            game.Enqueue(cmd);
            return cmd;
        }

        private static string F0(double v) => v.ToString("0", CultureInfo.InvariantCulture);
    }
}
