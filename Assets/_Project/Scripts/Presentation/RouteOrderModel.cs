using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Depots;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Orders;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Presentation
{
    /// <summary>Sostenimiento de un puesto avanzado: autonomía, consumo diario y órdenes que lo sirven.</summary>
    public sealed class SustainmentRow
    {
        public string SectorId { get; internal set; } = string.Empty;

        /// <summary>"PN · PUENTE NORTE".</summary>
        public string Name { get; internal set; } = string.Empty;

        /// <summary>Días hasta agotar el artículo que antes se acaba (infinito sin consumo).</summary>
        public double Autonomy { get; internal set; }

        /// <summary>Autonomía sobre los 3 días de la dotación inicial (0–1), para la barra.</summary>
        public double Fill { get; internal set; }

        /// <summary>"AUTONOMÍA 2.4 DÍAS · LIMITA 7.62MM".</summary>
        public string AutonomyText { get; internal set; } = string.Empty;

        /// <summary>"CONSUMO DIARIO: 48 CAJAS 7.62MM · 16 CAJAS 9MM · 300 L · 2 LOTES DE REPUESTOS".</summary>
        public string DailyText { get; internal set; } = string.Empty;

        /// <summary>"7.62MM 120 (2.5 DÍAS) · 9MM 40 (2.5 DÍAS) · GASÓLEO 900 L (3 DÍAS) · REPUESTOS 6 (3 DÍAS)".</summary>
        public string LinesText { get; internal set; } = string.Empty;

        /// <summary>"DEMANDA DESATENDIDA: 12 CAJAS 7.62MM" (vacío sin demanda desatendida).</summary>
        public string UnmetText { get; internal set; } = string.Empty;

        /// <summary>"ÓRDENES: 3 (PALÉS), 5 (GASÓLEO)" o "SIN ORDEN PERMANENTE".</summary>
        public string OrdersText { get; internal set; } = string.Empty;

        /// <summary>Menos de un día de algún artículo.</summary>
        public bool Low { get; internal set; }

        /// <summary>Algún artículo agotado con consumo desatendido.</summary>
        public bool Dry { get; internal set; }
    }

    /// <summary>Orden permanente de ruta con su condición, su lectura del destino y su motivo de espera.</summary>
    public sealed class RouteOrderRow
    {
        public int Id { get; internal set; }

        /// <summary>"ORDEN 3".</summary>
        public string Title { get; internal set; } = string.Empty;

        /// <summary>"BC › PN · PALÉS".</summary>
        public string RouteText { get; internal set; } = string.Empty;

        /// <summary>"CUANDO EL SUMINISTRO DEL PUESTO BAJE DEL 40 %" / "SERVICIO CADA 6 H".</summary>
        public string TriggerText { get; internal set; } = string.Empty;

        /// <summary>"SIN LÍMITE DE RIESGO · SOLO DE DÍA · CON ESCOLTA · 1 CONVOY EN MARCHA".</summary>
        public string ConditionsText { get; internal set; } = string.Empty;

        /// <summary>"PALÉS SEGÚN NECESIDAD Y REPUESTOS PARA 7 DÍAS" / "GASÓLEO HASTA LLENAR · RESERVA EN BC 200 L".</summary>
        public string LoadText { get; internal set; } = string.Empty;

        /// <summary>"EXISTENCIA CON LO QUE VA EN CAMINO: 34 % · MÍNIMO 40 %" o "PRÓXIMO SERVICIO EN 2 H 10 MIN".</summary>
        public string GaugeText { get; internal set; } = string.Empty;

        /// <summary>Llenado del destino con lo que va en camino (0–1).</summary>
        public double Fill { get; internal set; }

        public double Threshold { get; internal set; }

        /// <summary>"CUMPLIDA: CONVOY 14", "EN ESPERA: SALIDA SOLO DE DÍA"…</summary>
        public string HoldText { get; internal set; } = string.Empty;

        /// <summary>"8 CONVOYES DESPACHADOS · 1 NEGATIVA · ÚLTIMO HACE 3 H".</summary>
        public string RecordText { get; internal set; } = string.Empty;

        /// <summary>"PRIORIDAD 1 DE 4".</summary>
        public string PriorityText { get; internal set; } = string.Empty;

        public bool Active { get; internal set; }

        /// <summary>Vencida y retenida por una condición o negativa (no por plazo o convoy en camino).</summary>
        public bool Blocked { get; internal set; }

        /// <summary>Vencida más de 6 h sin cumplirse.</summary>
        public bool Escalated { get; internal set; }

        public bool IsFuel { get; internal set; }

        public bool IsInterval { get; internal set; }

        /// <summary>Dispara por tiempo restante de combate (0.0.48): los pasos ajustan las horas.</summary>
        public bool IsCombat { get; internal set; }

        public bool DaylightOnly { get; internal set; }

        public bool RequireEscort { get; internal set; }

        public bool CanRaise { get; internal set; }

        public bool CanLower { get; internal set; }
    }

    /// <summary>
    /// Panel SOSTENIMIENTO Y ÓRDENES PERMANENTES de la pestaña LOGÍSTICA (0.0.33): autonomía y
    /// consumo diario de cada puesto avanzado; órdenes permanentes de ruta con su disparo,
    /// condiciones, lectura del destino, motivo de espera y registro, ajustables paso a paso; y
    /// el alta de nuevas órdenes eligiendo origen, destino, carga y disparo.
    /// </summary>
    public sealed class RouteOrderModel
    {
        private readonly List<SustainmentRow> _outposts = new List<SustainmentRow>();
        private readonly List<RouteOrderRow> _orders = new List<RouteOrderRow>();
        private readonly List<RouteNodeDefinition> _origins = new List<RouteNodeDefinition>();
        private readonly List<RouteNodeDefinition> _targets = new List<RouteNodeDefinition>();
        private readonly List<RouteNodeDefinition> _all = new List<RouteNodeDefinition>();
        private int _shape = -1;
        private readonly RefreshGate _gate = new RefreshGate();
        private readonly TextComposer _text = new TextComposer(256);
        private int _originIndex;
        private int _targetIndex;

        public bool Visible { get; private set; }

        /// <summary>
        /// Veces que el panel ha recompuesto (0.0.92): sus textos conservan la cadena mientras dicen lo mismo, así que la
        /// cadena ya no dice si ha recompuesto.
        /// </summary>
        public int Compositions { get; private set; }

        /// <summary>Órdenes permanentes autorizadas.</summary>
        public bool OrdersUnlocked { get; private set; }

        /// <summary>Algún puesto bajo mínimo o seco, o alguna orden vencida más de 6 h.</summary>
        public bool Alert { get; private set; }

        /// <summary>"SOSTENIMIENTO: 6 PUESTOS · AUTONOMÍA MÍNIMA 1.2 DÍAS (AD) · 1 BAJO MÍNIMO".</summary>
        public string StatusText { get; private set; } = string.Empty;

        /// <summary>"CONSUMIDO EN CAMPAÑA: 340 CAJAS · 2100 L · 6 LOTES DE REPUESTOS · 0.3 DÍAS CON CONSUMO DESATENDIDO".</summary>
        public string SustainmentSummary { get; private set; } = string.Empty;

        /// <summary>"ÓRDENES PERMANENTES: 4/12 · 3 ACTIVAS · 1 EN ESPERA · 22 CONVOYES DESPACHADOS".</summary>
        public string OrdersStatusText { get; private set; } = string.Empty;

        /// <summary>"ÓRDENES PERMANENTES SIN AUTORIZAR: 7/15 SERVICIOS DE CONVOY CUMPLIDOS" (vacío si autorizadas).</summary>
        public string LockedText { get; private set; } = string.Empty;

        public IReadOnlyList<SustainmentRow> Outposts => _outposts;

        public IReadOnlyList<RouteOrderRow> Orders => _orders;

        /// <summary>Cambia cuando cambia el número de filas (la vista reconstruye sus líneas).</summary>
        public int StructureRevision { get; private set; }

        /// <summary>Origen de la orden en preparación (null antes del primer refresco).</summary>
        public RouteNodeDefinition DraftOrigin => _origins.Count > 0 ? _origins[Wrap(_originIndex, _origins.Count)] : null;

        /// <summary>Destino de la orden en preparación (null sin destinos).</summary>
        public RouteNodeDefinition DraftTarget => _targets.Count > 0 ? _targets[Wrap(_targetIndex, _targets.Count)] : null;

        public ConvoyKind DraftKind { get; private set; } = ConvoyKind.Pallets;

        public RouteOrderTrigger DraftTrigger { get; private set; } = RouteOrderTrigger.Threshold;

        /// <summary>"ORIGEN: BC · BASE CENTRAL".</summary>
        public string DraftOriginText { get; private set; } = string.Empty;

        /// <summary>"DESTINO: PN · PUENTE NORTE".</summary>
        public string DraftTargetText { get; private set; } = string.Empty;

        /// <summary>"CARGA: PALÉS".</summary>
        public string DraftKindText { get; private set; } = string.Empty;

        /// <summary>"DISPARO: EXISTENCIAS BAJO MÍNIMO".</summary>
        public string DraftTriggerText { get; private set; } = string.Empty;

        /// <summary>Motivo por el que no se puede registrar la orden en preparación (vacío si se puede).</summary>
        public string CreateBlock { get; private set; } = string.Empty;

        public bool CanCreate => CreateBlock.Length == 0;

        public void CycleOrigin(int step)
        {
            if (_origins.Count == 0) return;
            _originIndex = Wrap(_originIndex + step, _origins.Count);
            RouteNodeDefinition target = DraftTarget;
            BuildTargets(DraftOrigin);
            int index = target != null ? _targets.IndexOf(target) : -1;
            _targetIndex = index >= 0 ? index : 0;
        }

        public void CycleTarget(int step)
        {
            if (_targets.Count == 0) return;
            _targetIndex = Wrap(_targetIndex + step, _targets.Count);
        }

        public void ToggleKind() => DraftKind = DraftKind == ConvoyKind.Pallets ? ConvoyKind.Fuel : ConvoyKind.Pallets;

        /// <summary>Existencias → intervalo → tiempo de combate (0.0.48) → existencias.</summary>
        public void ToggleTrigger() => DraftTrigger = DraftTrigger == RouteOrderTrigger.Threshold ? RouteOrderTrigger.Interval
            : DraftTrigger == RouteOrderTrigger.Interval ? RouteOrderTrigger.Endurance : RouteOrderTrigger.Threshold;

        public void Refresh(GameManager game)
        {
            OutpostState outposts;
            RouteOrderState orders;
            ConvoyState convoys;
            FleetState fleet;
            if (game == null || !game.Context.Services.TryGet(out outposts) || !game.Context.Services.TryGet(out orders)
                || !game.Context.Services.TryGet(out convoys) || !game.Context.Services.TryGet(out fleet))
            {
                Visible = false;
                _gate.Reset();
                return;
            }

            SimulationContext context = game.Context;
            Visible = OutpostSystem.IsActive(context);
            if (!Visible)
            {
                _gate.Reset();
                return;
            }

            // Puerta de refresco (0.0.92): la firma común de la logística y la orden en preparación.
            _gate.Begin(game);
            LogisticsSignature.Add(_gate, context);
            _gate.Add(_originIndex);
            _gate.Add(_targetIndex);
            _gate.Add((int)DraftKind);
            _gate.Add((int)DraftTrigger);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            Compositions++;
            DepotState depots;
            DockState dock;
            context.Services.TryGet(out depots);
            context.Services.TryGet(out dock);
            OrdersUnlocked = RouteOrderSystem.IsUnlocked(context);
            BindShape(outposts, orders);
            double factor = OutpostSystem.Factor(context);
            bool alert = BindOutposts(outposts, orders, factor);
            alert |= BindOrders(orders, convoys, depots, dock, fleet, outposts);
            Alert = alert;
            double completed = context.Counters.Get(LogisticsCounters.ConvoysCompleted);
            LockedText = OrdersUnlocked ? string.Empty
                : _text.Begin().Add("ÓRDENES PERMANENTES SIN AUTORIZAR: ").Add(Math.Min(completed, OrdersRequirement), "0").Add('/').Add(OrdersRequirement, "0")
                    .Add(" SERVICIOS DE CONVOY CUMPLIDOS").Text(LockedText);
            BindDraft(orders, fleet);
        }

        /// <summary>Servicios de convoy cumplidos que exige la autorización de las órdenes permanentes.</summary>
        public const double OrdersRequirement = 15;

        private void BindShape(OutpostState outposts, RouteOrderState orders)
        {
            int n = 0;
            for (int i = 0; i < outposts.Outposts.Count; i++)
            {
                if (outposts.Outposts[i].Lines.Count > 0) n++;
            }

            while (_outposts.Count < n) _outposts.Add(new SustainmentRow());
            if (_outposts.Count > n) _outposts.RemoveRange(n, _outposts.Count - n);
            int m = orders.Orders.Count;
            while (_orders.Count < m) _orders.Add(new RouteOrderRow());
            if (_orders.Count > m) _orders.RemoveRange(m, _orders.Count - m);
            int shape = n * 100 + m;
            if (shape != _shape)
            {
                _shape = shape;
                StructureRevision++;
            }

            if (_origins.Count == 0) BuildNodes(outposts.Catalog);
        }

        /// <summary>
        /// Al recomponer, los textos se componen en un búfer y conservan la cadena que dice lo mismo (0.0.92); antes se
        /// concatenaban y cada fila creaba dos <see cref="StringBuilder"/>.
        /// </summary>
        private bool BindOutposts(OutpostState state, RouteOrderState orders, double factor)
        {
            GameCatalog catalog = state.Catalog;
            TextComposer t = _text;
            bool alert = false;
            int low = 0;
            double minDays = double.PositiveInfinity;
            string minAt = string.Empty;
            int row = 0;
            for (int i = 0; i < state.Outposts.Count; i++)
            {
                Outpost o = state.Outposts[i];
                if (o.Lines.Count == 0) continue;
                SustainmentRow r = _outposts[row++];
                r.SectorId = o.Sector.Id;
                r.Name = t.Begin().Add(o.Callsign).Add(" · ").Add(o.Sector.Name).Text(r.Name);
                OutpostUpkeepLine critical = o.Critical(factor);
                r.Autonomy = o.Autonomy(factor);
                r.Fill = double.IsInfinity(r.Autonomy) ? 1 : Math.Max(0, Math.Min(1, r.Autonomy / OutpostState.InitialDays));
                OutpostSystem.AddDays(t.Begin().Add("AUTONOMÍA "), r.Autonomy);
                if (critical != null && !double.IsInfinity(r.Autonomy)) t.Add(" · LIMITA ").Add(catalog.Items[critical.Item].Name);
                r.AutonomyText = t.Text(r.AutonomyText);
                if (factor > 1e-9) OutpostSystem.AddDailyText(t.Begin().Add("CONSUMO DIARIO: "), catalog, o, factor);
                else t.Begin().Add("SIN CONSUMO");
                r.DailyText = t.Text(r.DailyText);
                bool lowLine = false, dry = false;
                t.Begin();
                for (int k = 0; k < o.Lines.Count; k++)
                {
                    OutpostUpkeepLine line = o.Lines[k];
                    if (k > 0) t.Add(" · ");
                    OutpostSystem.AddAmount(t, catalog, line, o.Stock.Get(line.Item)).Add(" (");
                    OutpostSystem.AddDays(t, o.DaysOf(line, factor)).Add(')');
                    lowLine |= line.Low;
                    dry |= line.Dry;
                }

                r.LinesText = t.Text(r.LinesText);
                bool unmet = false;
                t.Begin();
                for (int k = 0; k < o.Lines.Count; k++)
                {
                    OutpostUpkeepLine line = o.Lines[k];
                    if (line.Unmet <= 1e-6) continue;
                    t.Add(unmet ? ", " : "DEMANDA DESATENDIDA EN CAMPAÑA: ");
                    OutpostSystem.AddAmount(t, catalog, line, line.Unmet);
                    unmet = true;
                }

                r.UnmetText = unmet ? t.Text(r.UnmetText) : string.Empty;
                r.Low = lowLine || r.Autonomy < OutpostState.LowDays;
                r.Dry = dry;
                r.OrdersText = OrdersFor(t, orders, o.Node, r.OrdersText);
                if (r.Low || r.Dry)
                {
                    alert = true;
                    low++;
                }

                if (r.Autonomy < minDays)
                {
                    minDays = r.Autonomy;
                    minAt = o.Callsign;
                }
            }

            t.Begin().Add("SOSTENIMIENTO: ").Add(_outposts.Count).Add(_outposts.Count == 1 ? " PUESTO" : " PUESTOS");
            if (minAt.Length > 0) OutpostSystem.AddDays(t.Add(" · AUTONOMÍA MÍNIMA "), minDays).Add(" (").Add(minAt).Add(')');
            if (low > 0) t.Add(" · ").Add(low).Add(" BAJO MÍNIMO");
            if (factor > 1e-9 && Math.Abs(factor - 1) > 1e-9) t.Add(" · CONSUMO AL ").Add(factor * 100, "0").Add(" %");
            StatusText = t.Text(StatusText);
            t.Begin().Add("CONSUMIDO EN CAMPAÑA: ").Add(state.TotalBoxes, "0").Add(" CAJAS · ");
            FleetSystem.AddL(t, state.TotalLiters).Add(" L · ").Add(state.TotalParts, "0").Add(" LOTES DE REPUESTOS · ").Add(state.DryDays, "0.#")
                .Add(" DÍAS CON CONSUMO DESATENDIDO");
            SustainmentSummary = t.Text(SustainmentSummary);
            return alert;
        }

        private static string OrdersFor(TextComposer t, RouteOrderState orders, RouteNodeDefinition node, string current)
        {
            if (node == null) return "SIN PUESTO EN LA RED DE RUTAS";
            bool any = false;
            t.Begin();
            for (int i = 0; i < orders.Orders.Count; i++)
            {
                StandingRouteOrder o = orders.Orders[i];
                if (o.Target != node) continue;
                t.Add(any ? ", " : "ÓRDENES: ").Add(o.Id).Add(" (").Add(o.Origin.Callsign).Add(' ').Add(o.KindText);
                if (!o.Active) t.Add(", SUSPENDIDA");
                t.Add(')');
                any = true;
            }

            return any ? t.Text(current) : "SIN ORDEN PERMANENTE";
        }

        private bool BindOrders(RouteOrderState state, ConvoyState convoys, DepotState depots, DockState dock, FleetState fleet, OutpostState outposts)
        {
            TextComposer t = _text;
            bool alert = false;
            int waiting = 0;
            for (int i = 0; i < state.Orders.Count; i++)
            {
                StandingRouteOrder o = state.Orders[i];
                RouteOrderRow r = _orders[i];
                r.Id = o.Id;
                r.Title = t.Begin().Add("ORDEN ").Add(o.Id).Text(r.Title);
                r.RouteText = t.Begin().Add(o.Origin.Callsign).Add(" › ").Add(o.Target.Callsign).Add(" · ").Add(o.KindText).Text(r.RouteText);
                r.TriggerText = RouteOrders.AddTriggerText(t.Begin(), o).Text(r.TriggerText);
                r.ConditionsText = RouteOrders.AddConditionsText(t.Begin(), o).Text(r.ConditionsText);
                r.IsFuel = o.Kind == ConvoyKind.Fuel;
                r.IsInterval = o.Trigger == RouteOrderTrigger.Interval;
                r.IsCombat = o.Trigger == RouteOrderTrigger.Endurance;
                r.DaylightOnly = o.DaylightOnly;
                r.RequireEscort = o.RequireEscort;
                if (r.IsFuel)
                {
                    FleetSystem.AddL(t.Begin().Add("GASÓLEO HASTA LLENAR · RESERVA EN ").Add(o.Origin.Callsign).Add(' '), o.ReserveLiters).Add(" L");
                    if (o.Origin.Kind == RouteNodeKind.Depot) t.Add(" MÁS LA DE LA GUARNICIÓN");
                }
                else if (o.Target.Kind == RouteNodeKind.Outpost) t.Begin().Add("PALÉS SEGÚN NECESIDAD Y REPUESTOS PARA ").Add(RouteOrderState.PartsDays, "G").Add(" DÍAS");
                else t.Begin().Add("PALÉS DE LA ORDEN RÁPIDA");
                r.LoadText = t.Text(r.LoadText);
                ItemId critical;
                r.Fill = RouteOrderSystem.Gauge.Measure(convoys, depots, dock, fleet, o.Target, o.Kind, out critical, outposts);
                r.Threshold = o.Threshold;
                t.Begin();
                if (r.IsInterval)
                {
                    AddReading(t, state, o, r.Fill, critical).Add(" · ");
                    if (!o.Active) t.Add("SIN SERVICIO");
                    else if (state.Minute >= o.NextDue) t.Add("SERVICIO VENCIDO");
                    else FleetSystem.AddHours(t.Add("PRÓXIMO SERVICIO EN "), o.NextDue - state.Minute);
                }
                else if (r.IsCombat && double.IsNaN(o.Endurance))
                {
                    RouteOrders.AddPercent(AddReading(t, state, o, r.Fill, critical).Add(" · TIEMPO DE COMBATE SIN SEGUIMIENTO: DISPARA POR EXISTENCIAS BAJO EL "), o.Threshold);
                }
                else if (r.IsCombat)
                {
                    RouteOrders.AddHours(t.Add("TIEMPO RESTANTE DE COMBATE DE ").Add(o.Target.Sector.Callsign).Add(" CON LO QUE VA EN CAMINO: "), o.Endurance).Add(" · MÍNIMO ");
                    AddReading(RouteOrders.AddHours(t, o.CombatHours).Add(" · "), state, o, r.Fill, critical);
                }
                else RouteOrders.AddPercent(AddReading(t, state, o, r.Fill, critical).Add(" · MÍNIMO "), o.Threshold);
                r.GaugeText = t.Text(r.GaugeText);
                RouteOrders.AddHoldText(t.Begin(), o);
                if (o.DueSince >= 0 && RouteOrderState.IsBlocking(o.Hold)) FleetSystem.AddHours(t.Add(" · VENCIDA HACE "), Math.Max(0, state.Minute - o.DueSince));
                r.HoldText = t.Text(r.HoldText);
                t.Begin().Add(o.Dispatched).Add(o.Dispatched == 1 ? " CONVOY DESPACHADO" : " CONVOYES DESPACHADOS");
                if (o.Refusals > 0) t.Add(" · ").Add(o.Refusals).Add(o.Refusals == 1 ? " NEGATIVA" : " NEGATIVAS");
                if (o.LastDispatch >= 0) FleetSystem.AddHours(t.Add(" · ÚLTIMO HACE "), Math.Max(0, state.Minute - o.LastDispatch));
                r.RecordText = t.Text(r.RecordText);
                r.PriorityText = t.Begin().Add("PRIORIDAD ").Add(i + 1).Add(" DE ").Add(state.Orders.Count).Text(r.PriorityText);
                r.Active = o.Active;
                r.Blocked = o.Active && RouteOrderState.IsBlocking(o.Hold);
                r.Escalated = o.Escalated;
                r.CanRaise = i > 0;
                r.CanLower = i < state.Orders.Count - 1;
                if (r.Blocked) waiting++;
                alert |= r.Escalated;
            }

            t.Begin().Add("ÓRDENES PERMANENTES: ").Add(state.Orders.Count).Add('/').Add(RouteOrderState.MaxOrders).Add(" · ").Add(state.ActiveCount)
                .Add(state.ActiveCount == 1 ? " ACTIVA" : " ACTIVAS");
            if (waiting > 0) t.Add(" · ").Add(waiting).Add(" EN ESPERA");
            t.Add(" · ").Add(state.TotalDispatched).Add(state.TotalDispatched == 1 ? " CONVOY DESPACHADO" : " CONVOYES DESPACHADOS");
            OrdersStatusText = t.Text(OrdersStatusText);
            return alert;
        }

        /// <summary>"EXISTENCIA CON LO QUE VA EN CAMINO: 34 % (7.62MM)": la lectura del destino de una orden.</summary>
        private static TextComposer AddReading(TextComposer t, RouteOrderState state, StandingRouteOrder o, double fill, ItemId critical)
        {
            FleetSystem.AddPercent(t.Add("EXISTENCIA CON LO QUE VA EN CAMINO: "), fill);
            if (o.Kind == ConvoyKind.Pallets && o.Target.Kind == RouteNodeKind.Outpost && critical.IsValid) t.Add(" (").Add(state.Catalog.Items[critical].Name).Add(')');
            return t;
        }

        private void BuildNodes(GameCatalog catalog)
        {
            _all.Clear();
            foreach (RouteNodeDefinition n in catalog.RouteNodes) _all.Add(n);
            _origins.Clear();
            RouteNodeDefinition b = catalog.BaseNode;
            if (b != null) _origins.Add(b);
            for (int i = 0; i < _all.Count; i++)
            {
                if (_all[i] != b && RouteOrderState.ValidOrigin(_all[i])) _origins.Add(_all[i]);
            }

            _originIndex = 0;
            BuildTargets(DraftOrigin);
            _targetIndex = 0;
        }

        /// <summary>Destinos admitidos desde el origen en el orden del catálogo: primero los puestos, después los depósitos.</summary>
        private void BuildTargets(RouteNodeDefinition origin)
        {
            _targets.Clear();
            if (origin == null) return;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < _all.Count; i++)
                {
                    RouteNodeDefinition n = _all[i];
                    if ((pass == 0) != (n.Kind == RouteNodeKind.Outpost)) continue;
                    if (n != origin && RouteOrderState.ValidTarget(n)) _targets.Add(n);
                }
            }
        }

        private void BindDraft(RouteOrderState state, FleetState fleet)
        {
            TextComposer t = _text;
            RouteNodeDefinition origin = DraftOrigin;
            RouteNodeDefinition target = DraftTarget;
            DraftOriginText = AddNode(t.Begin().Add("ORIGEN: "), origin).Text(DraftOriginText);
            DraftTargetText = AddNode(t.Begin().Add("DESTINO: "), target).Text(DraftTargetText);
            DraftKindText = DraftKind == ConvoyKind.Fuel ? "CARGA: GASÓLEO" : "CARGA: PALÉS";
            bool combatCapable = DraftKind == ConvoyKind.Pallets && target != null && target.Kind == RouteNodeKind.Outpost && target.Sector != null;
            t.Begin().Add("DISPARO: ");
            if (DraftTrigger == RouteOrderTrigger.Interval) t.Add("SERVICIO CADA ").Add(RouteOrderState.DefaultInterval).Add(" H");
            else if (DraftTrigger == RouteOrderTrigger.Endurance && combatCapable)
                RouteOrders.AddHours(t.Add("TIEMPO RESTANTE DE COMBATE BAJO "), RouteOrderState.DefaultCombatHours);
            else if (DraftTrigger == RouteOrderTrigger.Endurance)
                RouteOrders.AddPercent(t.Add("TIEMPO DE COMBATE SOLO CON PALÉS A UN PUESTO: SE REGISTRA POR EXISTENCIAS BAJO EL "), RouteOrderState.DefaultThreshold);
            else RouteOrders.AddPercent(t.Add("EXISTENCIAS BAJO EL "), RouteOrderState.DefaultThreshold);
            DraftTriggerText = t.Text(DraftTriggerText);
            StandingRouteOrder same = origin != null && target != null ? state.Same(origin, target, DraftKind) : null;
            CreateBlock = !OrdersUnlocked ? "ÓRDENES PERMANENTES SIN AUTORIZAR"
                : origin == null || target == null ? "SIN ORIGEN O DESTINO VÁLIDO"
                : state.Orders.Count >= RouteOrderState.MaxOrders ? t.Begin().Add("TOPE DE ").Add(RouteOrderState.MaxOrders).Add(" ÓRDENES PERMANENTES").Text(CreateBlock)
                : same != null ? t.Begin().Add("YA EXISTE LA ORDEN ").Add(same.Id).Add(" (").Add(same.Origin.Callsign).Add(" › ").Add(same.Target.Callsign).Add(" · ")
                    .Add(same.KindText).Add(')').Text(CreateBlock)
                : DraftKind == ConvoyKind.Fuel && !fleet.HasFuelItem ? "SIN COMBUSTIBLE EN CATÁLOGO"
                : string.Empty;
        }

        private static TextComposer AddNode(TextComposer t, RouteNodeDefinition node)
        {
            if (node == null) return t.Add("—");
            return t.Add(node.Callsign).Add(" · ").Add(node.Sector != null ? node.Sector.Name : node.Name);
        }

        /// <summary>Registra la orden en preparación.</summary>
        public static CreateRouteOrderCommand Create(GameManager game, RouteOrderModel model)
        {
            if (game == null || model == null || game.State != GameState.Running || !model.CanCreate) return null;
            RouteNodeDefinition origin = model.DraftOrigin;
            RouteNodeDefinition target = model.DraftTarget;
            if (origin == null || target == null) return null;
            var cmd = new CreateRouteOrderCommand(origin.Id, target.Id, model.DraftKind, model.DraftTrigger);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Ajusta la orden de la fila (alterna o mueve pasos según el parámetro).</summary>
        public static ConfigureRouteOrderCommand Configure(GameManager game, RouteOrderRow row, RouteOrderSetting setting, int steps = 1)
        {
            if (game == null || row == null || game.State != GameState.Running) return null;
            var cmd = new ConfigureRouteOrderCommand(row.Id, setting, steps);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Anula la orden de la fila.</summary>
        public static DeleteRouteOrderCommand Delete(GameManager game, RouteOrderRow row)
        {
            if (game == null || row == null || game.State != GameState.Running) return null;
            var cmd = new DeleteRouteOrderCommand(row.Id);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>"SOSTENIMIENTO: AUTONOMÍA MÍNIMA 1.2 DÍAS (AD) · 1 BAJO MÍNIMO · ÓRDENES 3/4 ACTIVAS · 1 EN ESPERA".</summary>
        public static string DashboardText(GameManager game) => AddDashboardText(new TextComposer(), game).ToString();

        /// <summary>El mismo texto que <see cref="DashboardText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.92).</summary>
        public static TextComposer AddDashboardText(TextComposer into, GameManager game)
        {
            OutpostState outposts;
            RouteOrderState orders;
            if (game == null || !game.Context.Services.TryGet(out outposts) || !game.Context.Services.TryGet(out orders) || !outposts.HasUpkeep
                || !OutpostSystem.IsActive(game.Context)) return into;
            double factor = OutpostSystem.Factor(game.Context);
            double min = double.PositiveInfinity;
            string at = string.Empty;
            int low = 0;
            for (int i = 0; i < outposts.Outposts.Count; i++)
            {
                Outpost o = outposts.Outposts[i];
                if (o.Lines.Count == 0) continue;
                double days = o.Autonomy(factor);
                if (days < OutpostState.LowDays) low++;
                if (days >= min) continue;
                min = days;
                at = o.Callsign;
            }

            OutpostSystem.AddDays(into.Add("SOSTENIMIENTO: AUTONOMÍA MÍNIMA "), min);
            if (at.Length > 0) into.Add(" (").Add(at).Add(')');
            if (low > 0) into.Add(" · ").Add(low).Add(" BAJO MÍNIMO");
            if (RouteOrderSystem.IsUnlocked(game.Context) && orders.Orders.Count > 0)
            {
                into.Add(" · ÓRDENES ").Add(orders.ActiveCount).Add('/').Add(orders.Orders.Count).Add(orders.ActiveCount == 1 ? " ACTIVA" : " ACTIVAS");
                int blocked = orders.Blocked;
                if (blocked > 0) into.Add(" · ").Add(blocked).Add(" EN ESPERA");
            }

            return into;
        }

        public static bool DashboardAlert(GameManager game)
        {
            OutpostState outposts;
            RouteOrderState orders;
            if (game == null || !game.Context.Services.TryGet(out outposts) || !game.Context.Services.TryGet(out orders)) return false;
            double factor = OutpostSystem.Factor(game.Context);
            for (int i = 0; i < outposts.Outposts.Count; i++)
            {
                Outpost o = outposts.Outposts[i];
                if (o.Lines.Count > 0 && o.Autonomy(factor) < OutpostState.LowDays) return true;
            }

            for (int i = 0; i < orders.Orders.Count; i++)
            {
                if (orders.Orders[i].Escalated) return true;
            }

            return false;
        }

        private static int Wrap(int index, int count) => count <= 0 ? 0 : ((index % count) + count) % count;
    }
}
