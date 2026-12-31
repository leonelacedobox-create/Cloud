using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Systems;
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
        private readonly StringBuilder _sb = new StringBuilder();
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

        private readonly FactoryFlowModel _factory = new FactoryFlowModel();

        private readonly PlantsModel _plants = new PlantsModel();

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

        private readonly DiagnosticsModel _diagnostics = new DiagnosticsModel();

        /// <summary>"DIAGNÓSTICO: UTILIZACIÓN 78% · LATÓN FRENA 3 LÍNEAS · AMPLIAR FUN-1 EN 2 MÁQUINAS" (0.0.24); vacío sin líneas.</summary>
        public string DiagnosisText { get; private set; } = string.Empty;

        /// <summary>Hay un cuello de botella principal en las líneas.</summary>
        public bool DiagnosisAlert { get; private set; }

        private readonly DirectorateModel _directorate = new DirectorateModel();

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

        private static string FuelSummary(FuelModel fuel)
        {
            int missed = 0;
            for (int i = 0; i < fuel.Duties.Count; i++)
            {
                if (fuel.Duties[i].Alert) missed++;
            }

            return "COMBUSTIBLE: " + fuel.RegimeText.Split('·')[0].Trim() + " · " + fuel.AutonomyText.Split('·')[0].Trim()
                + (missed > 0 ? " · " + missed + (missed == 1 ? " SERVICIO DE FLOTA EN RIESGO" : " SERVICIOS DE FLOTA EN RIESGO") : string.Empty);
        }

        public void Refresh(GameManager game)
        {
            EconomyState economy;
            if (!game.Context.Services.TryGet(out economy)) return;
            ItemCatalog items = economy.Catalog;
            Stockpile stock = economy.Base;

            // Puerta de refresco (0.0.74): el tablero resume la industria, que cambia en cada ciclo; sin un ciclo de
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
                    : "RITMO EXTRAPOLADO DE " + telemetry.WindowMinutes + " MIN DE CAMPAÑA";
            }

            RefreshSupply(game, items, stock);

            ManualProductionState manual;
            if (game.Context.Services.TryGet(out manual))
            {
                int running = 0, blocked = 0, idle = 0;
                foreach (ManualStation s in manual.Stations)
                {
                    switch (s.Status)
                    {
                        case StationStatus.Running: running++; break;
                        case StationStatus.Blocked: blocked++; break;
                        case StationStatus.Idle: idle++; break;
                    }
                }

                StationsText = "PUESTOS: " + running + " EN CURSO · " + blocked + " DETENIDOS · " + idle + " EN ESPERA DE ÓRDENES";
                ProductionPlanning planning;
                game.Context.Services.TryGet(out planning);
                LineState lines;
                game.Context.Services.TryGet(out lines);
                LinesText = LinesSummary(lines);
                PowerGridState grid;
                game.Context.Services.TryGet(out grid);
                PowerSummary(grid, lines, economy);
                RecyclingSummary(game, economy);
                DockText = DockModel.DashboardText(game);
                DockAlert = DockText.Length > 0 && DockModel.DashboardAlert(game);
                RoutesText = RouteMapModel.DashboardText(game);
                RoutesAlert = RoutesText.Length > 0 && RouteMapModel.DashboardAlert(game);
                FleetText = FleetModel.DashboardText(game);
                FleetAlert = FleetText.Length > 0 && FleetModel.DashboardAlert(game);
                ConvoyText = ConvoyModel.DashboardText(game);
                ConvoyAlert = ConvoyText.Length > 0 && ConvoyModel.DashboardAlert(game);
                DepotText = DepotModel.DashboardText(game);
                DepotAlert = DepotText.Length > 0 && DepotModel.DashboardAlert(game);
                OrdersText = RouteOrderModel.DashboardText(game);
                OrdersAlert = OrdersText.Length > 0 && RouteOrderModel.DashboardAlert(game);
                AirText = AirliftModel.DashboardText(game);
                AirAlert = AirText.Length > 0 && AirliftModel.DashboardAlert(game);
                RepairText = RepairModel.DashboardText(game);
                RepairAlert = RepairText.Length > 0 && RepairModel.DashboardAlert(game);
                _factory.Refresh(game);
                FactoryText = _factory.ShortText;
                FactoryAlert = _factory.Stopped > 0 || _factory.LimitingCount > 0;
                _plants.Refresh(game);
                PlantsText = _plants.Visible ? _plants.SummaryText : string.Empty;
                PlantsAlert = _plants.DueCount > 0;
                _fuel.Refresh(game);
                FuelText = _fuel.Visible ? FuelSummary(_fuel) : string.Empty;
                FuelAlert = _fuel.Visible && _fuel.Alert;
                _workshop.Refresh(game);
                WorkshopText = _workshop.DashboardText(stock);
                WorkshopAlert = WorkshopText.Length > 0 && _workshop.Alert;
                _diagnostics.Refresh(game);
                DiagnosisText = _diagnostics.Visible ? _diagnostics.DashboardText : string.Empty;
                DiagnosisAlert = DiagnosisText.Length > 0 && _diagnostics.PrimaryAlert;
                _directorate.Refresh(game);
                DirectorateText = _directorate.Visible ? _directorate.DashboardText : string.Empty;
                DirectorateAlert = DirectorateText.Length > 0 && _directorate.AcopioActive;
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
                    BottleneckText = "CUELLO DE BOTELLA: " + def.Name
                        + (b.Shortage ? " · FALTAN " + ItemBundle.Single(b.Item, b.Missing).Describe(items) : " · SIN HUECO EN ALMACÉN")
                        + " · DETIENE " + b.Stations + (b.Stations == 1 ? " PUESTO" : " PUESTOS");
                }
            }

            RefreshStorage(game);

            ChainOrderBook book;
            if (game.Context.Services.TryGet(out book))
            {
                int backlog = 0;
                foreach (ChainOrder order in book.Orders) backlog += order.Backlog;
                ChainsText = book.Orders.Count == 0
                    ? "SIN CADENAS ABIERTAS"
                    : "CADENAS ABIERTAS " + book.Orders.Count + " · " + backlog + " CICLOS EN ESPERA DE TURNO";
            }
        }

        /// <summary>Orden rápida: una caja del calibre por el planificador de cadena.</summary>
        public static PlanOrderCommand OrderBox(GameManager game, string boxKey) => PlannerModel.Order(game, boxKey, 1);

        private void SetKpi(int index, double perHour)
        {
            KpiTile tile = _kpis[index];
            tile.Value = perHour;
            tile.ValueText = perHour < 1000 ? perHour.ToString(perHour < 10 ? "0.#" : "0", CultureInfo.InvariantCulture)
                : NumberFormatter.Format(perHour, NotationStyle.SiPrefix);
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
                row.StockText = amount.ToString("0", CultureInfo.InvariantCulture);
                RecipeDefinition recipe = null;
                row.CanOrder = planning != null && game.State == GameState.Running && planning.PerCycle(game.Context, box, out recipe) > 0;
                kg += amount * items[box].UnitMassKg;
                boxes += amount;
            }

            ReadinessText = "CAJAS LISTAS PARA EXPEDICIÓN: " + boxes.ToString("0", CultureInfo.InvariantCulture)
                + " · " + kg.ToString("0", CultureInfo.InvariantCulture) + " KG";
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

            _sb.Clear();
            StorageAlert = false;
            foreach (StorageLayout layout in storage.Layouts)
            {
                foreach (Facility f in layout.Facilities)
                {
                    FillAlert alert = storage.AlertOf(StorageState.FacilityKey(f));
                    if (alert == FillAlert.Clear) continue;
                    StorageAlert = true;
                    if (_sb.Length > 0) _sb.Append(" · ");
                    _sb.Append(f.Name).Append(alert == FillAlert.Full ? " COMPLETO" : " AL ")
                       .Append(alert == FillAlert.Full ? string.Empty : (f.Fill * 100).ToString("0", CultureInfo.InvariantCulture) + "%");
                }
            }

            StorageText = StorageAlert ? "ALMACENES: " + _sb : "ALMACENES SIN ALERTAS";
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

            _sb.Clear();
            _sb.Append("RECICLAJE: ").Append(state.Accepting ? "PRÓXIMA REMESA EN " : "REMESAS SUSPENDIDAS · ")
               .Append(state.Accepting ? SetCasingReturnCommand.Minutes(state.NextRemesaIn) : "EL FRENTE RETIENE LA RECOGIDA");
            bool lost = false;
            for (int i = 0; i < state.SpentCount; i++)
            {
                ItemId item = state.SpentItem(i);
                _sb.Append(" · ").Append(economy.Catalog[item].Abbreviation).Append(' ').Append(CasingReturnSystem.Count(economy.Base.Get(item)));
                lost |= state.LastLost(i) > 1e-9;
            }

            RecyclingText = _sb.ToString();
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
            string state = grid.Tripped ? "APAGÓN · DISYUNTOR ABIERTO"
                : grid.ShedLines > 0 ? "DESLASTRE · " + grid.ShedLines + " LÍNEA(S) DESCONECTADA(S)"
                : grid.Overloaded ? "SOBRECARGA"
                : "DISYUNTOR CERRADO";
            ItemId fuel;
            string fuelText = string.Empty;
            if (economy.Catalog.TryGet(ItemKeys.Fuel, out fuel))
            {
                double liters = economy.Base.Get(fuel);
                fuelText = " · GASÓLEO " + liters.ToString("0", CultureInfo.InvariantCulture) + " L"
                    + (grid.FuelPerHour > 1e-9 ? " (" + (liters / grid.FuelPerHour).ToString("0.0", CultureInfo.InvariantCulture) + " H)" : string.Empty);
            }

            PowerText = "RED: " + grid.DemandKw.ToString("0", CultureInfo.InvariantCulture) + "/" + PowerSystem.Kw(grid.CapacityKw) + " · " + state + fuelText;
        }

        /// <summary>"LÍNEAS: 2 EN MARCHA · 1 DETENIDA · 0 EN TOPE · 5 MÁQUINAS"; vacío sin líneas.</summary>
        private static string LinesSummary(LineState lines)
        {
            if (lines == null || lines.Lines.Count == 0) return string.Empty;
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

            return "LÍNEAS: " + producing + " EN MARCHA · " + stalled + (stalled == 1 ? " DETENIDA" : " DETENIDAS") + " · " + held + " EN TOPE"
                + (off > 0 ? " · " + off + " FUERA DE SERVICIO" : string.Empty)
                + (unpowered > 0 ? " · " + unpowered + " SIN ENERGÍA" : string.Empty)
                + (broken > 0 ? " · " + broken + (broken == 1 ? " AVERIADA" : " AVERIADAS") : string.Empty) + " · " + lines.TotalMachines + " MÁQUINAS"
                + (worn > 0 ? " · DESGASTE MEDIO " + NumberFormatter.FormatPercent(wear / worn) : string.Empty)
                + (queued > 0 ? " · COLAS EN " + queued + (queued == 1 ? " LÍNEA (" : " LÍNEAS (") + orders + (orders == 1 ? " ORDEN)" : " ÓRDENES)") : string.Empty);
        }
    }
}
