using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Storage;
using Retaguardia.Industry;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Manual;
using Retaguardia.Industry.Planning;
using Retaguardia.Industry.Power;
using Retaguardia.Industry.Recycling;
using Retaguardia.Industry.Telemetry;

namespace Retaguardia.Presentation
{
    /// <summary>Indicador numérico del panel de producción.</summary>
    public sealed class KpiTile
    {
        public string Label { get; internal set; }

        public string ValueText { get; internal set; }

        public string UnitText { get; internal set; }

        public double Value { get; internal set; }
    }

    /// <summary>Caja de un calibre: existencias listas para expedición y orden rápida.</summary>
    public sealed class SupplyRow
    {
        public string BoxKey { get; internal set; }

        public string Label { get; internal set; }

        public string StockText { get; internal set; }

        public double Stock { get; internal set; }

        public bool CanOrder { get; internal set; }
    }

    /// <summary>
    /// PANEL DE PRODUCCIÓN (0.0.10) en la pestaña MANDO: ritmos de la última hora de campaña,
    /// cajas listas por calibre con orden rápida de cadena, estado de los puestos, cuello de
    /// botella principal, alertas de almacén y cadenas abiertas.
    /// </summary>
    public sealed class ProductionDashboardModel
    {
        private readonly List<KpiTile> _kpis = new List<KpiTile>
        {
            new KpiTile { Label = "CARTUCHOS", UnitText = "/H" },
            new KpiTile { Label = "CAJAS CERRADAS", UnitText = "/H" },
            new KpiTile { Label = "CHATARRA", UnitText = "KG/H" },
            new KpiTile { Label = "CICLOS DE PUESTO", UnitText = "/H" },
        };

        private readonly List<SupplyRow> _supply = new List<SupplyRow>();
        private readonly List<Bottleneck> _bottlenecks = new List<Bottleneck>();
        // 0.0.96: los textos se componen aquí y solo se crea la cadena cuando dice otra cosa.
        private readonly TextComposer _text = new TextComposer();
        private readonly RefreshGate _gate = new RefreshGate();

        public IReadOnlyList<KpiTile> Kpis => _kpis;

        public IReadOnlyList<SupplyRow> Supply => _supply;

        public string WindowText { get; private set; } = string.Empty;

        public string StationsText { get; private set; } = string.Empty;

        /// <summary>"RED: 74/140 KW · DISYUNTOR CERRADO · GASÓLEO 210 L (16.9 H)"; vacío sin líneas.</summary>
        public string PowerText { get; private set; } = string.Empty;

        /// <summary>Apagón, sobrecarga, deslastre o grupos sin gasóleo.</summary>
        public bool PowerAlert { get; private set; }

        /// <summary>"RECICLAJE: PRÓXIMA REMESA EN 3 H 20 MIN · VSL 4200 · VSF 1200 · VSP 80"; vacío sin programa.</summary>
        public string RecyclingText { get; private set; } = string.Empty;

        /// <summary>La última remesa perdió vainas por falta de espacio.</summary>
        public bool RecyclingAlert { get; private set; }

        /// <summary>"MUELLE: 7 PALÉS (2.3 T) · 7.4/16 POS. · PALETIZANDO"; vacío sin autorización (0.0.19).</summary>
        public string DockText { get; private set; } = string.Empty;

        /// <summary>Muelle sin posiciones libres o sin palés vacíos.</summary>
        public bool DockAlert { get; private set; }

        /// <summary>"RUTAS: 16/17 TRANSITABLES · 1 BLOQUEO · CRITERIO EQUILIBRADA"; vacío sin centro de control (0.0.26).</summary>
        public string RoutesText { get; private set; } = string.Empty;

        /// <summary>Alguna ruta bloqueada o algún sector sin ruta terrestre.</summary>
        public bool RoutesAlert { get; private set; }

        /// <summary>"FLOTA: 3 VEHÍCULOS (2 LIG, 1 TTE) · 3 LISTOS"; vacío sin parque móvil (0.0.27).</summary>
        public string FleetText { get; private set; } = string.Empty;

        /// <summary>Ninguna unidad lista o depósito sin gasóleo para repostar.</summary>
        public bool FleetAlert { get; private set; }

        /// <summary>"CONVOYES: 2 EN SERVICIO · 576 CAJAS Y 0 L ENTREGADOS" (0.0.28).</summary>
        public string ConvoyText { get; private set; } = string.Empty;

        /// <summary>Convoy detenido o a remolque.</summary>
        public bool ConvoyAlert { get; private set; }

        /// <summary>"DEPÓSITOS AVANZADOS: 1/3 OPERATIVO (DIN) · 3 DESTACADOS" (0.0.32); vacío sin autorización.</summary>
        public string DepotText { get; private set; } = string.Empty;

        /// <summary>Guarnición de un depósito avanzado sin gasóleo o escoltas sin munición.</summary>
        public bool DepotAlert { get; private set; }

        /// <summary>Línea de sostenimiento de puestos y órdenes permanentes (0.0.33).</summary>
        public string OrdersText { get; private set; } = string.Empty;

        public bool OrdersAlert { get; private set; }

        /// <summary>Línea del puente aéreo (0.0.34).</summary>
        public string AirText { get; private set; } = string.Empty;

        public bool AirAlert { get; private set; }

        /// <summary>Línea del taller del parque (0.0.35).</summary>
        public string RepairText { get; private set; } = string.Empty;

        public bool RepairAlert { get; private set; }

        /// <summary>"PLANO: 11 EN SERVICIO · 2 CON AVISO · 3 DETENIDOS · LIMITANTE PRS-1" (0.0.20); vacío sin unidades.</summary>
        public string FactoryText { get; private set; } = string.Empty;

        /// <summary>Hay unidades detenidas o limitantes en el plano.</summary>
        public bool FactoryAlert { get; private set; }

        // Solo el resumen (0.0.96): el cuadro de mando lee la línea corta, los detenidos y los limitantes.
        private readonly FactoryFlowModel _factory = new FactoryFlowModel(true);

        /// <summary>"PLANTAS: NIVEL MEDIO 12 · REFORMAS DISPONIBLES 2 · EN REFORMA 1" (0.0.21); vacío sin plantas visibles.</summary>
        public string PlantsText { get; private set; } = string.Empty;

        /// <summary>Hay un hito alcanzado sin reformar.</summary>
        public bool PlantsAlert { get; private set; }

        private readonly FuelModel _fuel = new FuelModel();

        /// <summary>"COMBUSTIBLE: RÉGIMEN … · AUTONOMÍA … · RESERVA …" (0.0.22); vacío sin combustible gestionado.</summary>
        public string FuelText { get; private set; } = string.Empty;

        /// <summary>Autonomía baja, reserva comprometida, grupos sin gasóleo o servicio de flota en riesgo.</summary>
        public bool FuelAlert { get; private set; }

        private readonly WorkshopModel _workshop = new WorkshopModel();

        /// <summary>"TALLER: 1 EN REVISIÓN · 1 VENCIDA · 0 AVERIADOS · REP 34 · ROD 120 · FLT 18" (0.0.23); vacío antes del taller.</summary>
        public string WorkshopText { get; private set; } = string.Empty;

        /// <summary>Revisión vencida, avería o revisiones sin material.</summary>
        public bool WorkshopAlert { get; private set; }

        /// <summary>"DIAGNÓSTICO: UTILIZACIÓN 78% · LATÓN FRENA 3 LÍNEAS · AMPLIAR FUN-1 EN 2 MÁQUINAS" (0.0.24); vacío sin líneas.</summary>
        public string DiagnosisText { get; private set; } = string.Empty;

        /// <summary>Hay un cuello de botella principal en las líneas.</summary>
        public bool DiagnosisAlert { get; private set; }

        /// <summary>"DIRECCIÓN: ÓRDENES · OBRAS · EQUILIBRIO · 12 ÓRDENES · 4 OBRAS" (0.0.25); vacío antes de constituirse.</summary>
        public string DirectorateText { get; private set; } = string.Empty;

        /// <summary>Acopio en curso: hay líneas paradas por la dirección.</summary>
        public bool DirectorateAlert { get; private set; }

        /// <summary>Estado de las líneas automáticas; vacío si no hay ninguna construida.</summary>
        public string LinesText { get; private set; } = string.Empty;

        public string BottleneckText { get; private set; } = string.Empty;

        /// <summary>Hay un cuello de botella activo (la vista lo resalta).</summary>
        public bool HasBottleneck { get; private set; }

        public string StorageText { get; private set; } = string.Empty;

        public bool StorageAlert { get; private set; }

        public string ChainsText { get; private set; } = string.Empty;

        public string ReadinessText { get; private set; } = string.Empty;

        private static TextComposer AddFuelSummary(TextComposer into, FuelModel fuel)
        {
            int missed = 0;
            for (int i = 0; i < fuel.Duties.Count; i++)
            {
                if (fuel.Duties[i].Alert) missed++;
            }

            into.Add("COMBUSTIBLE: ").Add(FirstPart(fuel.RegimeText)).Add(" · ").Add(FirstPart(fuel.AutonomyText));
            if (missed > 0) into.Add(" · ").Add(missed).Add(missed == 1 ? " SERVICIO DE FLOTA EN RIESGO" : " SERVICIOS DE FLOTA EN RIESGO");
            return into;
        }

        /// <summary>Lo que <c>text.Split('·')[0].Trim()</c> deja, sin crear el arreglo ni las cadenas.</summary>
        private static ReadOnlySpan<char> FirstPart(string text)
        {
            int cut = text.IndexOf('·');
            return (cut < 0 ? text.AsSpan() : text.AsSpan(0, cut)).Trim();
        }

        public void Refresh(GameManager game)
        {
            EconomyState economy;
            if (!game.Context.Services.TryGet(out economy)) return;
            ItemCatalog items = economy.Catalog;
            Stockpile stock = economy.Base;

            // Puerta de refresco (0.0.96): el tablero resume la industria, que cambia en cada ciclo; sin un ciclo de
            // por medio (en pausa, o con la pestaña refrescando más deprisa que la simulación) no recompone. Entran
            // también las existencias de Base y los contadores, por si cambian fuera de un ciclo.
            _gate.Begin(game);
            _gate.Add(game.CurrentTick);
            _gate.Add(stock.Revision);
            _gate.Add(game.Context.Counters.Revision);
            if (!_gate.End()) return;

            ProductionTelemetry telemetry;
            if (game.Context.Services.TryGet(out telemetry))
            {
                SetKpi(0, telemetry.CounterPerHour(ProductionCounters.Rounds));
                SetKpi(1, telemetry.CounterPerHour(ProductionCounters.Boxes));
                SetKpi(2, telemetry.CounterPerHour(ProductionCounters.ScrapCollected));
                SetKpi(3, telemetry.CounterPerHour(ProductionCounters.ManualCycles));
                WindowText = telemetry.WindowMinutes >= 60
                    ? "RITMO DE LA ÚLTIMA HORA DE CAMPAÑA"
                    : _text.Begin().Add("RITMO EXTRAPOLADO DE ").Add(telemetry.WindowMinutes).Add(" MIN DE CAMPAÑA").Text(WindowText);
            }

            RefreshSupply(game, items, stock);

            ManualProductionState manual;
            if (game.Context.Services.TryGet(out manual))
            {
                int running = 0, blocked = 0, idle = 0;
                IReadOnlyList<ManualStation> stations = manual.Stations;
                for (int i = 0; i < stations.Count; i++)
                {
                    switch (stations[i].Status)
                    {
                        case StationStatus.Running: running++; break;
                        case StationStatus.Blocked: blocked++; break;
                        case StationStatus.Idle: idle++; break;
                    }
                }

                StationsText = _text.Begin().Add("PUESTOS: ").Add(running).Add(" EN CURSO · ").Add(blocked).Add(" DETENIDOS · ").Add(idle)
                    .Add(" EN ESPERA DE ÓRDENES").Text(StationsText);
                ProductionPlanning planning;
                game.Context.Services.TryGet(out planning);
                LineState lines;
                game.Context.Services.TryGet(out lines);
                LinesText = AddLinesSummary(_text.Begin(), lines).Text(LinesText);
                PowerGridState grid;
                game.Context.Services.TryGet(out grid);
                PowerSummary(grid, lines, economy);
                RecyclingSummary(game, economy);
                DockText = DockModel.AddDashboardText(_text.Begin(), game).Text(DockText);
                DockAlert = DockText.Length > 0 && DockModel.DashboardAlert(game);
                RoutesText = RouteMapModel.AddDashboardText(_text.Begin(), game).Text(RoutesText);
                RoutesAlert = RoutesText.Length > 0 && RouteMapModel.DashboardAlert(game);
                FleetText = FleetModel.AddDashboardText(_text.Begin(), game).Text(FleetText);
                FleetAlert = FleetText.Length > 0 && FleetModel.DashboardAlert(game);
                ConvoyText = ConvoyModel.AddDashboardText(_text.Begin(), game).Text(ConvoyText);
                ConvoyAlert = ConvoyText.Length > 0 && ConvoyModel.DashboardAlert(game);
                DepotText = DepotModel.AddDashboardText(_text.Begin(), game).Text(DepotText);
                DepotAlert = DepotText.Length > 0 && DepotModel.DashboardAlert(game);
                OrdersText = RouteOrderModel.AddDashboardText(_text.Begin(), game).Text(OrdersText);
                OrdersAlert = OrdersText.Length > 0 && RouteOrderModel.DashboardAlert(game);
                AirText = AirliftModel.AddDashboardText(_text.Begin(), game).Text(AirText);
                AirAlert = AirText.Length > 0 && AirliftModel.DashboardAlert(game);
                RepairText = RepairModel.AddDashboardText(_text.Begin(), game).Text(RepairText);
                RepairAlert = RepairText.Length > 0 && RepairModel.DashboardAlert(game);
                _factory.Refresh(game);
                FactoryText = _factory.ShortText;
                FactoryAlert = _factory.Stopped > 0 || _factory.LimitingCount > 0;
                // 0.0.96: compuesto desde el estado, sin un panel de plantas entero con sus tarjetas.
                PlantsText = PlantsModel.AddDashboardText(_text.Begin(), game).Text(PlantsText);
                PlantsAlert = PlantsModel.DashboardAlert(game);
                _fuel.Refresh(game);
                FuelText = _fuel.Visible ? AddFuelSummary(_text.Begin(), _fuel).Text(FuelText) : string.Empty;
                FuelAlert = _fuel.Visible && _fuel.Alert;
                _workshop.Refresh(game);
                WorkshopText = _workshop.AddDashboardText(_text.Begin(), stock).Text(WorkshopText);
                WorkshopAlert = WorkshopText.Length > 0 && _workshop.Alert;
                // 0.0.96: compuesto desde el estado, como las demás líneas; antes guardaba un panel de diagnóstico entero y lo
                // refrescaba, con sus fichas de línea y su clasificación, para leer esta línea.
                DiagnosisText = DiagnosticsModel.AddDashboardText(_text.Begin(), game).Text(DiagnosisText);
                DiagnosisAlert = DiagnosisText.Length > 0 && DiagnosticsModel.DashboardAlert(game);
                // 0.0.96: compuesto desde el estado, sin un panel de dirección entero con su diario.
                DirectorateText = DirectorateModel.AddDashboardText(_text.Begin(), game).Text(DirectorateText);
                DirectorateAlert = DirectorateText.Length > 0 && DirectorateModel.DashboardAlert(game);
                BottleneckAnalysis.Analyze(manual, lines, stock, planning != null ? planning.Graph : null, _bottlenecks);
                HasBottleneck = _bottlenecks.Count > 0;
                if (!HasBottleneck)
                {
                    BottleneckText = "SIN CUELLOS DE BOTELLA";
                }
                else
                {
                    Bottleneck b = _bottlenecks[0];
                    ItemDefinition def = items[b.Item];
                    _text.Begin().Add("CUELLO DE BOTELLA: ").Add(def.Name);
                    if (b.Shortage) ItemBundle.AddDescribeSingle(_text.Add(" · FALTAN "), items, b.Item, b.Missing);
                    else _text.Add(" · SIN HUECO EN ALMACÉN");
                    BottleneckText = _text.Add(" · DETIENE ").Add(b.Stations).Add(b.Stations == 1 ? " PUESTO" : " PUESTOS").Text(BottleneckText);
                }
            }

            RefreshStorage(game);

            ChainOrderBook book;
            if (game.Context.Services.TryGet(out book))
            {
                int backlog = 0;
                for (int i = 0; i < book.Orders.Count; i++) backlog += book.Orders[i].Backlog;
                ChainsText = book.Orders.Count == 0
                    ? "SIN CADENAS ABIERTAS"
                    : _text.Begin().Add("CADENAS ABIERTAS ").Add(book.Orders.Count).Add(" · ").Add(backlog).Add(" CICLOS EN ESPERA DE TURNO").Text(ChainsText);
            }
        }

        /// <summary>Orden rápida: una caja del calibre por el planificador de cadena.</summary>
        public static PlanOrderCommand OrderBox(GameManager game, string boxKey) => PlannerModel.Order(game, boxKey, 1);

        private void SetKpi(int index, double perHour)
        {
            KpiTile tile = _kpis[index];
            tile.Value = perHour;
            tile.ValueText = (perHour < 1000 ? _text.Begin().Add(perHour, perHour < 10 ? "0.#" : "0")
                : NumberFormatter.AddFormat(_text.Begin(), perHour, NotationStyle.SiPrefix)).Text(tile.ValueText);
        }

        private void RefreshSupply(GameManager game, ItemCatalog items, Stockpile stock)
        {
            GameCatalog catalog;
            ProductionPlanning planning;
            game.Context.Services.TryGet(out catalog);
            game.Context.Services.TryGet(out planning);
            if (catalog == null) return;
            while (_supply.Count < catalog.Calibers.Count) _supply.Add(new SupplyRow());
            double kg = 0, boxes = 0;
            int index = 0;
            foreach (CaliberDefinition c in catalog.Calibers)
            {
                ItemId box = c.BoxItem;
                SupplyRow row = _supply[index++];
                double amount = stock.Get(box);
                row.BoxKey = items.KeyOf(box);
                row.Label = c.ShortName;
                row.Stock = amount;
                row.StockText = _text.Begin().Add(amount, "0").Text(row.StockText);
                RecipeDefinition recipe = null;
                row.CanOrder = planning != null && game.State == GameState.Running && planning.PerCycle(game.Context, box, out recipe) > 0;
                kg += amount * items[box].UnitMassKg;
                boxes += amount;
            }

            ReadinessText = _text.Begin().Add("CAJAS LISTAS PARA EXPEDICIÓN: ").Add(boxes, "0").Add(" · ").Add(kg, "0").Add(" KG").Text(ReadinessText);
        }

        private void RefreshStorage(GameManager game)
        {
            StorageState storage;
            if (!game.Context.Services.TryGet(out storage))
            {
                StorageText = string.Empty;
                StorageAlert = false;
                return;
            }

            StorageAlert = false;
            _text.Begin().Add("ALMACENES: ");
            int start = _text.Length;
            IReadOnlyList<StorageLayout> layouts = storage.Layouts;
            for (int l = 0; l < layouts.Count; l++)
            {
                IReadOnlyList<Facility> facilities = layouts[l].Facilities;
                for (int i = 0; i < facilities.Count; i++)
                {
                    Facility f = facilities[i];
                    FillAlert alert = storage.AlertOf(StorageState.FacilityKey(f));
                    if (alert == FillAlert.Clear) continue;
                    StorageAlert = true;
                    if (_text.Length > start) _text.Add(" · ");
                    _text.Add(f.Name);
                    if (alert == FillAlert.Full) _text.Add(" COMPLETO");
                    else _text.Add(" AL ").Add(f.Fill * 100, "0").Add(" %");
                }
            }

            StorageText = StorageAlert ? _text.Text(StorageText) : "ALMACENES SIN ALERTAS";
        }

        private void RecyclingSummary(GameManager game, EconomyState economy)
        {
            RecyclingState state;
            IUnlockQuery unlocks;
            if (!game.Context.Services.TryGet(out state) || state.SpentCount == 0 || !game.Context.Services.TryGet(out unlocks)
                || !unlocks.IsUnlocked(RecyclingState.Unlock))
            {
                RecyclingText = string.Empty;
                RecyclingAlert = false;
                return;
            }

            _text.Begin().Add("RECICLAJE: ");
            if (state.Accepting) SetCasingReturnCommand.AddMinutes(_text.Add("PRÓXIMA REMESA EN "), state.NextRemesaIn);
            else _text.Add("REMESAS SUSPENDIDAS · ").Add("EL FRENTE RETIENE LA RECOGIDA");
            bool lost = false;
            for (int i = 0; i < state.SpentCount; i++)
            {
                ItemId item = state.SpentItem(i);
                CasingReturnSystem.AddCount(_text.Add(" · ").Add(economy.Catalog[item].Abbreviation).Add(' '), economy.Base.Get(item));
                lost |= state.LastLost(i) > 1e-9;
            }

            RecyclingText = _text.Text(RecyclingText);
            RecyclingAlert = lost;
        }

        private void PowerSummary(PowerGridState grid, LineState lines, EconomyState economy)
        {
            if (grid == null || lines == null || lines.Lines.Count == 0)
            {
                PowerText = string.Empty;
                PowerAlert = false;
                return;
            }

            PowerAlert = grid.Tripped || grid.Overloaded || grid.ShedLines > 0 || grid.FuelOut;
            PowerSystem.AddKw(_text.Begin().Add("RED: ").Add(grid.DemandKw, "0").Add('/'), grid.CapacityKw).Add(" · ");
            if (grid.Tripped) _text.Add("APAGÓN · DISYUNTOR ABIERTO");
            else if (grid.ShedLines > 0) _text.Add("DESLASTRE · ").Add(grid.ShedLines).Add(" LÍNEA(S) DESCONECTADA(S)");
            else _text.Add(grid.Overloaded ? "SOBRECARGA" : "DISYUNTOR CERRADO");
            ItemId fuel;
            if (economy.Catalog.TryGet(ItemKeys.Fuel, out fuel))
            {
                double liters = economy.Base.Get(fuel);
                _text.Add(" · GASÓLEO ").Add(liters, "0").Add(" L");
                if (grid.FuelPerHour > 1e-9) _text.Add(" (").Add(liters / grid.FuelPerHour, "0.0").Add(" H)");
            }

            PowerText = _text.Text(PowerText);
        }

        /// <summary>"LÍNEAS: 2 EN MARCHA · 1 DETENIDA · 0 EN TOPE · 5 MÁQUINAS"; vacío sin líneas.</summary>
        private static TextComposer AddLinesSummary(TextComposer into, LineState lines)
        {
            if (lines == null || lines.Lines.Count == 0) return into;
            int producing = 0, stalled = 0, held = 0, off = 0, unpowered = 0, broken = 0;
            double wear = 0;
            int worn = 0, queued = 0, orders = 0;
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                ProductionLine l = lines.Lines[i];
                if (l.HasQueue)
                {
                    queued++;
                    orders += l.Queue.Count;
                }

                if (l.Definition.HasWear)
                {
                    wear += l.Wear;
                    worn++;
                }

                if (l.IsProducing) producing++;
                else if (l.Status == LineStatus.AtTarget) held++;
                else if (l.Status == LineStatus.Off || l.Status == LineStatus.Retooling || l.Status == LineStatus.SafetyHold || l.Status == LineStatus.Maintenance || l.Status == LineStatus.Refit) off++;
                else if (l.Status == LineStatus.NoPower) unpowered++;
                else if (l.Status == LineStatus.Broken) broken++;
                else stalled++;
            }

            into.Add("LÍNEAS: ").Add(producing).Add(" EN MARCHA · ").Add(stalled).Add(stalled == 1 ? " DETENIDA" : " DETENIDAS").Add(" · ").Add(held).Add(" EN TOPE");
            if (off > 0) into.Add(" · ").Add(off).Add(" FUERA DE SERVICIO");
            if (unpowered > 0) into.Add(" · ").Add(unpowered).Add(" SIN ENERGÍA");
            if (broken > 0) into.Add(" · ").Add(broken).Add(broken == 1 ? " AVERIADA" : " AVERIADAS");
            into.Add(" · ").Add(lines.TotalMachines).Add(" MÁQUINAS");
            if (worn > 0) NumberFormatter.AddPercent(into.Add(" · DESGASTE MEDIO "), wear / worn);
            if (queued > 0) into.Add(" · COLAS EN ").Add(queued).Add(queued == 1 ? " LÍNEA (" : " LÍNEAS (").Add(orders).Add(orders == 1 ? " ORDEN)" : " ÓRDENES)");
            return into;
        }
    }
}
