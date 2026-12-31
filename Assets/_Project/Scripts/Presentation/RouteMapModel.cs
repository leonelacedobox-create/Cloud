using System;
using System.Collections.Generic;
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
        private readonly TextComposer _text = new TextComposer();
        private readonly HashSet<RouteEdgeState> _onRoute = new HashSet<RouteEdgeState>();
        private readonly List<RouteNodeDefinition> _planNodes = new List<RouteNodeDefinition>();
        private readonly List<RouteEdgeState> _planLegs = new List<RouteEdgeState>();

        public bool Visible { get; private set; }

        /// <summary>Veces que ha recompuesto (0.0.89): la puerta decide cuándo; los textos que no cambian conservan su cadena.</summary>
        public int Compositions { get; private set; }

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

            // Puerta de refresco (0.0.89): la firma común de la logística.
            _gate.Begin(game);
            LogisticsSignature.Add(_gate, game.Context);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            Compositions++;
            Criterion = state.Criterion;
            double speed = RouteNetworkSystem.ReferenceSpeed(state);
            VehicleDefinition reference = RoutePlanner.ReferenceVehicle(state.Catalog.Vehicles);
            BindNodes(state);
            _onRoute.Clear();
            BindSectors(state, speed, _onRoute);
            BindEdges(state, _onRoute);

            // Textos compuestos (0.0.89): los mismos que antes, y la misma cadena si no cambian.
            int blocked = state.Count(RouteStatus.Blocked);
            int isolated = state.IsolatedCount;
            Alert = blocked > 0 || isolated > 0;
            _text.Begin().Add(state.Count(RouteStatus.Open)).Add(" ABIERTAS · ").Add(state.Count(RouteStatus.Degraded)).Add(" DEGRADADAS · ")
                .Add(blocked).Add(" BLOQUEADAS");
            int closed = state.ClosedCount;
            if (closed > 0) _text.Add(" · ").Add(closed).Add(" CERRADAS POR EL MANDO");
            int unopened = state.UnopenedCount;
            if (unopened > 0) _text.Add(" · ").Add(unopened).Add(unopened == 1 ? " VÍA SECUNDARIA SIN ABRIR" : " VÍAS SECUNDARIAS SIN ABRIR");
            if (isolated > 0) _text.Add(" · ").Add(isolated).Add(" SECTOR(ES) SIN RUTA");
            StatusText = _text.Add(" · ").Add(state.Phase.ToLabel()).Add(": RIESGO ×").Add(RouteNetworkState.PhaseRisk(state.Phase), "0.0#").Text(StatusText);
            _text.Begin();
            if (reference != null) _text.Add("TIEMPOS PARA ").Add(reference.Name).Add(" (").Add(reference.SpeedKmh, "0").Add(" KM/H)");
            else _text.Add("TIEMPOS PARA 50 KM/H");
            ReferenceText = _text.Add(" · CRITERIO ").Add(RoutePlanner.Label(state.Criterion)).Text(ReferenceText);
            EngineersText = AddEngineers(_text.Begin(), state).Text(EngineersText);
            SummaryText = _text.Begin().Add("EN CAMPAÑA: ").Add(state.TotalBlocks).Add(" BLOQUEOS · ").Add(state.TotalCleared).Add(" DESPEJES · ")
                .Add(state.TotalDamage).Add(" DAÑOS EN FIRME · ").Add(state.TotalSightings).Add(" AVISTAMIENTOS").Text(SummaryText);
            Signature = AddSignature(_text.Begin()).Text(Signature);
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
                _text.Begin().Add(d.Name);
                if (!string.IsNullOrEmpty(d.Description)) _text.Add(": ").AddUpperInvariant(d.Description);
                v.Hint = _text.Text(v.Hint);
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
                // El itinerario de RoutePlanner.Plan, sin crear el plan (0.0.89).
                bool reachable = RoutePlanner.PlanInto(state, state.Base, node, speed, state.Criterion, _planNodes, _planLegs, out double km, out double hours, out double risk);
                row.Isolated = !reachable;
                if (!reachable)
                {
                    row.Path = "SIN RUTA";
                    row.Text = "SIN RUTA TERRESTRE DESDE BASE CENTRAL";
                    row.Risk = 1;
                    row.Band = RiskBand.Cut;
                    row.Detour = false;
                    _nodes[node.Index].Isolated = true;
                    continue;
                }

                for (int k = 0; k < _planLegs.Count; k++) onRoute.Add(_planLegs[k]);
                _text.Begin();
                for (int k = 0; k < _planNodes.Count; k++)
                {
                    if (k > 0) _text.Add(" › ");
                    _text.Add(_planNodes[k].Callsign);
                }

                row.Path = _text.Text(row.Path);
                row.Risk = risk;
                row.Band = risk >= PathHigh ? RiskBand.High : risk >= PathMedium ? RiskBand.Medium : RiskBand.Low;
                double minimum = node.Sector != null ? node.Sector.DistanceKm : km;
                row.Detour = km > minimum + 0.5;
                bool shortcut = km < minimum - 0.5;
                RouteNetworkSystem.AddKm(_text.Begin(), km).Add(" · ");
                RouteNetworkSystem.AddHours(_text, hours * 60).Add(" · RIESGO ");
                RouteNetworkSystem.AddPercent(_text, risk);
                if (row.Detour) RouteNetworkSystem.AddKm(_text.Add(" · DESVÍO +"), km - minimum);
                if (shortcut) RouteNetworkSystem.AddKm(_text.Add(" · ATAJO POR VÍA SECUNDARIA −"), minimum - km);
                row.Text = _text.Text(row.Text);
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
                v.Ends = _text.Begin().Add(d.From.Callsign).Add('–').Add(d.To.Callsign).Text(v.Ends);
                v.From = d.From.Index;
                v.To = d.To.Index;
                RouteNetworkSystem.AddKm(_text.Begin().Add(RoadClasses.Label(e.Road)).Add(" · "), d.DistanceKm);
                if (e.Road != d.Road) _text.Add(" · AFIRMADA");
                if (e.Fortification < 1 - 1e-9) _text.Add(" · PUESTOS DE CONTROL");
                v.RoadText = _text.Text(v.RoadText);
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
                v.StatusText = AddStatusOf(_text.Begin(), e).Text(v.StatusText);
                RouteNetworkSystem.AddPercent(_text.Begin().Add("RIESGO "), v.Risk);
                if (e.Activity >= 0.05) _text.Add(" · ACTIVIDAD HOSTIL ").Add(e.Activity * 100, "0").Add(" %");
                v.RiskText = _text.Text(v.RiskText);
            }
        }

        /// <summary>Situación de una ruta en una línea.</summary>
        public static string StatusOf(RouteEdgeState e) => AddStatusOf(new TextComposer(), e).ToString();

        /// <summary>El mismo texto que <see cref="StatusOf"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.89).</summary>
        public static TextComposer AddStatusOf(TextComposer into, RouteEdgeState e)
        {
            if (!e.Opened) return into.Add("VÍA SECUNDARIA SIN ABRIR: PENDIENTE DE OBRA DE APERTURA");
            if (e.Closed) into.Add("CERRADA POR EL MANDO · ");
            switch (e.Status)
            {
                case RouteStatus.Degraded:
                    return RouteNetworkSystem.AddHours(into.Add("FIRME DAÑADO: ").Add(RouteNetworkState.DamageCauses[e.Cause]).Add(" · REPARACIÓN "), e.RepairMinutes);
                case RouteStatus.Blocked:
                    into.Add("BLOQUEADA: ").Add(RouteNetworkState.BlockCauses[e.Cause]).Add(" · DESPEJE ").Add(e.ClearFraction * 100, "0").Add(" % · RESTAN ");
                    return RouteNetworkSystem.AddHours(into, e.ClearMinutes).Add(e.Clearing ? " (ZAPADORES TRABAJANDO)" : " (EN ESPERA DE ZAPADORES)");
                default:
                    return into.Add("ABIERTA");
            }
        }

        /// <summary>Zapadores y lo que despejan (0.0.89: compuesto, el mismo texto que antes).</summary>
        private static TextComposer AddEngineers(TextComposer into, RouteNetworkState state)
        {
            into.Add("ZAPADORES (").Add(state.Engineers).Add(state.Engineers == 1 ? " SECCIÓN" : " SECCIONES").Add("): ");
            bool working = false;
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

                if (working) into.Add(" · ");
                working = true;
                RouteNetworkSystem.AddLabel(into.Add("DESPEJANDO "), e.Definition).Add(' ').Add(e.ClearFraction * 100, "0").Add(" %, RESTAN ");
                RouteNetworkSystem.AddHours(into, e.ClearMinutes);
                if (state.ClearingPriority == e) into.Add(" (PRIORIDAD DEL MANDO)");
            }

            if (!working && waiting == 0) return into.Add("SIN BLOQUEOS QUE DESPEJAR");
            if (!working) into.Add("SIN TAREA");
            if (waiting > 0) into.Add(" · ").Add(waiting).Add(" BLOQUEO(S) EN COLA");
            return into;
        }

        private TextComposer AddSignature(TextComposer into)
        {
            for (int i = 0; i < _edges.Count; i++)
            {
                RouteEdgeView e = _edges[i];
                into.Add((int)e.Band).Add(e.OnRoute ? 'R' : '-').Add(e.Degraded ? 'D' : '-').Add(e.Closed ? 'C' : '-').Add(e.Blocked ? 'B' : '-').Add(e.Unopened ? 'U' : '-');
            }

            into.Add('/');
            for (int i = 0; i < _nodes.Count; i++) into.Add(_nodes[i].Isolated ? 'I' : '-');
            return into;
        }

        /// <summary>Texto corto para el panel de mando: "RUTAS: 16/17 TRANSITABLES · 1 BLOQUEO · CE SIN RUTA".</summary>
        public static string DashboardText(GameManager game) => AddDashboardText(new TextComposer(), game).ToString();

        /// <summary>El mismo texto que <see cref="DashboardText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.89).</summary>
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
    }
}
