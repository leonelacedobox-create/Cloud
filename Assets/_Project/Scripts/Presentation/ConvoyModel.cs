using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Text;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Fuel;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Presentation
{
    /// <summary>Puesto avanzado como destino de despacho.</summary>
    public sealed class ConvoySectorRow
    {
        public string SectorId { get; internal set; } = string.Empty;

        /// <summary>"PN · PUENTE NORTE".</summary>
        public string Name { get; internal set; } = string.Empty;

        /// <summary>"BC › DIN › PN · 18 KM · 25 MIN" o "SIN RUTA TERRESTRE".</summary>
        public string RouteText { get; internal set; } = string.Empty;

        /// <summary>"DEPÓSITO: 288 CAJAS · 1500 L" y los convoyes en camino.</summary>
        public string DepotText { get; internal set; } = string.Empty;

        public bool Reachable { get; internal set; }

        public bool CanPallets { get; internal set; }

        public bool CanFuel { get; internal set; }

        /// <summary>Motivo por el que no sale un convoy de palés (vacío si sale).</summary>
        public string PalletBlock { get; internal set; } = string.Empty;

        public string FuelBlock { get; internal set; } = string.Empty;

        public bool CanManifest { get; internal set; }

        /// <summary>"RIESGO DE CONTACTO 18 % IDA Y VUELTA · NOCHE" (0.0.30; vacío sin ruta).</summary>
        public string RiskText { get; internal set; } = string.Empty;

        /// <summary>Probabilidad de al menos un contacto en ida y vuelta por el itinerario vigente.</summary>
        public double Risk { get; internal set; }

        /// <summary>Riesgo alto: un convoy sin escolta tiene más de una posibilidad entre cuatro de ser emboscado.</summary>
        public bool RiskHigh { get; internal set; }

        /// <summary>La política de escolta asigna escolta automática a los convoyes de este destino (0.0.31).</summary>
        public bool EscortAuto { get; internal set; }

        /// <summary>La política asigna escolta y hay alguna lista: el próximo convoy sale escoltado.</summary>
        public bool EscortCovered { get; internal set; }

        /// <summary>Motivo por el que no sale el manifiesto (vacío si sale).</summary>
        public string ManifestBlock { get; internal set; } = string.Empty;
    }

    /// <summary>Artículo transportable en el editor del manifiesto de carga (0.0.29).</summary>
    public sealed class ManifestRow
    {
        /// <summary>Clave del artículo.</summary>
        public string Item { get; internal set; } = string.Empty;

        /// <summary>"CAJAS 7.62MM".</summary>
        public string Name { get; internal set; } = string.Empty;

        /// <summary>"CAJAS SUELTAS · 20 POR POSICIÓN · 15 S/U".</summary>
        public string PackingText { get; internal set; } = string.Empty;

        public double Amount { get; internal set; }

        /// <summary>Unidades enteras que hay en Base Central, las de «EN BASE» (0.0.96; antes, la cantidad exacta).</summary>
        public double Stock { get; internal set; }

        /// <summary>Paso de los botones ± (palé 1, cajas 10, repuestos 10, gasóleo 100 L).</summary>
        public double Step { get; internal set; }

        /// <summary>"40 CAJAS 9MM · 540 KG · 2 POS" o "—".</summary>
        public string AmountText { get; internal set; } = string.Empty;

        /// <summary>"EN BASE: 120".</summary>
        public string StockText { get; internal set; } = string.Empty;

        public bool InManifest { get; internal set; }

        /// <summary>La línea pide más de lo que hay en Base Central.</summary>
        public bool Short { get; internal set; }
    }

    /// <summary>Vehículo del reparto del manifiesto de carga.</summary>
    public sealed class ManifestUnitRow
    {
        /// <summary>"TTE-01 · CAMIÓN 6X6".</summary>
        public string Title { get; internal set; } = string.Empty;

        /// <summary>"3 PALÉS 7.62MM · 40 CAJAS 9MM".</summary>
        public string LoadText { get; internal set; } = string.Empty;

        /// <summary>"4.8 / 5 T · 11/12 POS · 22 MIN" o "1500 / 7000 L · 15 MIN".</summary>
        public string FillText { get; internal set; } = string.Empty;

        /// <summary>Carga útil usada [0, 1].</summary>
        public double Mass { get; internal set; }

        /// <summary>Posiciones usadas [0, 1] (litros sobre capacidad en cisternas).</summary>
        public double Positions { get; internal set; }

        public bool Tanker { get; internal set; }
    }

    /// <summary>Convoy en marcha.</summary>
    public sealed class ConvoyRow
    {
        public int Number { get; internal set; }

        /// <summary>"CONVOY 3 · PN".</summary>
        public string Title { get; internal set; } = string.Empty;

        /// <summary>"EN RUTA A PN · N1 · 6/18 KM · LLEGADA EN 15 MIN".</summary>
        public string PhaseText { get; internal set; } = string.Empty;

        /// <summary>"TTE-01, LIG-02 · 12 PALÉS (3.5 T)".</summary>
        public string LoadText { get; internal set; } = string.Empty;

        /// <summary>"24 KM · 9 L".</summary>
        public string RecordText { get; internal set; } = string.Empty;

        public double Progress { get; internal set; }

        public ConvoyPhase Phase { get; internal set; }

        public bool Halted { get; internal set; }

        public bool Towing { get; internal set; }

        /// <summary>"ESCOLTA: ESC-01 6/8 CAJAS · RIESGO RESTANTE 6 %" o "SIN ESCOLTA · RIESGO RESTANTE 6 %".</summary>
        public string RiskText { get; internal set; } = string.Empty;

        /// <summary>"1 EMBOSCADA, 1 AVERÍA, 640 KG PERDIDOS" (vacío sin incidencias).</summary>
        public string IncidentText { get; internal set; } = string.Empty;

        public bool Escorted { get; internal set; }

        /// <summary>Detenido por contacto con infectados.</summary>
        public bool Contact { get; internal set; }

        /// <summary>Sufrió alguna emboscada o avería en el viaje.</summary>
        public bool Hit { get; internal set; }
    }

    /// <summary>
    /// Panel CENTRO DE CONVOYES de la pestaña LOGÍSTICA (0.0.28): carga de las órdenes rápidas,
    /// existencias en el muelle y gasóleo disponible; puestos avanzados con itinerario, depósito y
    /// orden de despacho de palés o de combustible (o el motivo del bloqueo); convoyes en marcha
    /// con fase, avance, llegada estimada y detenciones.
    /// </summary>
    public sealed class ConvoyModel
    {
        private readonly List<ConvoySectorRow> _sectors = new List<ConvoySectorRow>();
        private readonly List<ConvoyRow> _convoys = new List<ConvoyRow>();
        // 0.0.96: las filas del refresco anterior, mientras cada convoy recupera la suya, y las que dejaron los que terminaron.
        private readonly List<ConvoyRow> _convoysBefore = new List<ConvoyRow>();
        private readonly List<ConvoyRow> _spareConvoys = new List<ConvoyRow>();
        private readonly List<int> _serials = new List<int>();
        private readonly List<ConvoyLoad> _cargo = new List<ConvoyLoad>();
        private RoutePlan[] _plans = new RoutePlan[0];
        private int _planRevision = -1;
        private RouteCriterion _planCriterion;
        private int _shape = -1;
        private readonly List<ManifestRow> _manifest = new List<ManifestRow>();
        private readonly List<ManifestUnitRow> _manifestUnits = new List<ManifestUnitRow>();
        private readonly List<FleetUnit> _units = new List<FleetUnit>();
        private List<ItemId> _cargoItems;
        // 0.0.96: la fila de cada artículo transportable, en el orden de _cargoItems (null hasta que sale por primera vez).
        private ManifestRow[] _cargoRows;
        private GameCatalog _cargoCatalog;
        private (int State, long Stock, int Fleet, long Ready) _manifestKey = (-1, -1, -1, -1);
        private string _manifestBlock = string.Empty;
        private readonly RefreshGate _gate = new RefreshGate();
        private readonly TextComposer _text = new TextComposer(256);
        private readonly List<FleetUnit> _ready = new List<FleetUnit>();
        private readonly List<int> _unitSerials = new List<int>();
        private readonly List<ManifestUnitRow> _unitRows = new List<ManifestUnitRow>();
        private string _shortText = string.Empty;

        public bool Visible { get; private set; }

        /// <summary>Convoy detenido o marchando a remolque.</summary>
        public bool Alert { get; private set; }

        /// <summary>"CENTRO DE CONVOYES: 2 EN MARCHA · 1 CARGANDO · 0 DETENIDOS · MÁXIMO 12".</summary>
        public string StatusText { get; private set; } = string.Empty;

        /// <summary>"ORDEN RÁPIDA: 12 PALÉS POR CONVOY · 2000 L POR CISTERNA".</summary>
        public string LoadText { get; private set; } = string.Empty;

        /// <summary>"EN MUELLE: 18 PALÉS · PRÓXIMO CONVOY: 12 PALÉS EN TTE-01".</summary>
        public string StockText { get; private set; } = string.Empty;

        /// <summary>"GASÓLEO DISPONIBLE PARA CISTERNAS: 1200 L (RESERVA 40 L)".</summary>
        public string FuelText { get; private set; } = string.Empty;

        public string SummaryText { get; private set; } = string.Empty;

        /// <summary>"INCIDENCIAS EN RUTA: 3 EMBOSCADAS (1 RECHAZADA POR LA ESCOLTA) · 2 AVERÍAS · 1.2 T DE CARGA PERDIDA" (0.0.30).</summary>
        public string IncidentText { get; private set; } = string.Empty;

        /// <summary>
        /// "ESCOLTAS LISTAS: ESC-01 (8/8 CAJAS), ESC-02 (6/8 CAJAS) · POTENCIA DE FUEGO 2.0" o el
        /// aviso de que los convoyes salen sin escolta (0.0.31).
        /// </summary>
        public string EscortText { get; private set; } = string.Empty;

        /// <summary>Hay al menos una escolta lista para salir.</summary>
        public bool EscortReady { get; private set; }

        /// <summary>Escoltas listas para salir.</summary>
        public int EscortsReady { get; private set; }

        /// <summary>"POLÍTICA DE ESCOLTA: CON RIESGO ALTO (≥ 25 %), 1 ESCOLTA POR CONVOY".</summary>
        public string PolicyText { get; private set; } = string.Empty;

        public EscortPolicy Policy { get; private set; }

        public int EscortsPerConvoy { get; private set; }

        /// <summary>"EN CAMPAÑA: 12 EMBOSCADAS CON ESCOLTA · 9 RECHAZADAS · 3 CONTENIDAS · 31 CAJAS DE MUNICIÓN GASTADAS" (vacío sin combates de escolta).</summary>
        public string EscortRecordText { get; private set; } = string.Empty;

        public int PalletsPerConvoy { get; private set; }

        public double LitersPerTanker { get; private set; }

        /// <summary>Litros que el despacho de combustible deja en Base Central (reserva del parque).</summary>
        public double KeepLiters { get; private set; }

        public IReadOnlyList<ConvoySectorRow> Sectors => _sectors;

        public IReadOnlyList<ConvoyRow> Convoys => _convoys;

        /// <summary>Artículos transportables con existencias o en el manifiesto.</summary>
        public IReadOnlyList<ManifestRow> Manifest => _manifest;

        /// <summary>Reparto del manifiesto entre los vehículos listos que lo llevarían.</summary>
        public IReadOnlyList<ManifestUnitRow> ManifestUnits => _manifestUnits;

        /// <summary>"MANIFIESTO: 3 LÍNEAS · 4.2 T · 14 POSICIONES · CARGA EN 25 MIN" o "MANIFIESTO EN BLANCO".</summary>
        public string ManifestText { get; private set; } = string.Empty;

        /// <summary>"CABE EN 2 VEHÍCULOS LISTOS: TTE-01, TTE-02" o el motivo por el que no sale.</summary>
        public string ManifestFitText { get; private set; } = string.Empty;

        /// <summary>El manifiesto sale con la flota lista y las existencias del momento.</summary>
        public bool ManifestReady { get; private set; }

        /// <summary>El manifiesto tiene líneas pero no sale (falta carga o no cabe).</summary>
        public bool ManifestAlert { get; private set; }

        /// <summary>Líneas del manifiesto.</summary>
        public int ManifestLines { get; private set; }

        /// <summary>Cambia cuando cambia el número de filas (la vista reconstruye sus líneas).</summary>
        public int StructureRevision { get; private set; }

        public void Refresh(GameManager game)
        {
            ConvoyState state;
            FleetState fleet;
            RouteNetworkState network;
            EconomyState economy;
            if (game == null || !game.Context.Services.TryGet(out state) || !game.Context.Services.TryGet(out fleet)
                || !game.Context.Services.TryGet(out network) || !game.Context.Services.TryGet(out economy))
            {
                Visible = false;
                _gate.Reset();
                return;
            }

            Visible = ConvoySystem.IsUnlocked(game.Context, fleet);
            if (!Visible)
            {
                _gate.Reset();
                return;
            }

            // Puerta de refresco (0.0.96): la firma común de la logística.
            _gate.Begin(game);
            LogisticsSignature.Add(_gate, game.Context);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            DockState dock;
            game.Context.Services.TryGet(out dock);
            KeepLiters = ReserveOf(game);
            PalletsPerConvoy = state.PalletsPerConvoy;
            LitersPerTanker = state.LitersPerTanker;
            ItemCatalog items = economy.Catalog;
            Stockpile stock = economy.Base;

            // Composición de la próxima orden rápida (igual para todos los destinos).
            int pallets = ConvoyPlanner.ComposePallets(state.Catalog, fleet, stock, dock, state.PalletsPerConvoy, _serials, _cargo);
            // Al recomponer, los textos se componen en un búfer y conservan la cadena que dice lo mismo (0.0.96). El avance de
            // la próxima orden de palés se escribe ya en su texto, antes de que la cisterna rehaga la lista de unidades.
            TextComposer t = _text;
            int stocked = 0;
            if (dock != null)
            {
                for (int r = 0; r < dock.Rules.Count; r++) stocked += (int)Math.Floor(stock.Get(dock.Rules[r].Pallet) + 1e-9);
            }

            t.Begin().Add("EN MUELLE: ").Add(stocked).Add(stocked == 1 ? " PALÉ" : " PALÉS");
            if (pallets > 0) AddCallsigns(t.Add(" · PRÓXIMO CONVOY: ").Add(pallets).Add(pallets == 1 ? " PALÉ EN " : " PALÉS EN "), fleet, _serials);
            StockText = t.Text(StockText);
            bool generalReady = AnyReady(fleet, CargoRestriction.General);
            // Del gasóleo de Base Central, el panel lee la carga de la próxima cisterna y los litros enteros que escribe
            // (0.0.96): no recompone por cada litro que se gaste.
            double load = fleet.HasFuelItem ? stock.View(fleet.FuelItem, ConvoyPlanner.TankerLoad, KeepLiters, state.LitersPerTanker) : 0;
            double liters = fleet.HasFuelItem ? ConvoyPlanner.ComposeFuel(fleet, load, fleet.FuelItem, state.LitersPerTanker, _serials, _cargo) : 0;
            double spare = fleet.HasFuelItem ? stock.View(fleet.FuelItem, SpareShown, KeepLiters) : 0;
            if (fleet.HasFuelItem)
            {
                FleetSystem.AddL(t.Begin().Add("GASÓLEO PARA CISTERNAS: "), spare).Add(" L (RESERVA DEL PARQUE ");
                FleetSystem.AddL(t, KeepLiters).Add(" L)");
                if (liters > 0) AddCallsigns(FleetSystem.AddL(t.Add(" · PRÓXIMA CISTERNA: "), liters).Add(" L EN "), fleet, _serials);
                FuelText = t.Text(FuelText);
            }
            else
            {
                FuelText = string.Empty;
            }

            bool tankerReady = AnyReady(fleet, CargoRestriction.LiquidOnly);
            bool tankerOwned = AnyOwned(fleet, CargoRestriction.LiquidOnly);
            bool full = state.Convoys.Count >= ConvoyState.MaxConvoys;
            FleetSystem.AddL(t.Begin().Add("ORDEN RÁPIDA: ").Add(state.PalletsPerConvoy).Add(" PALÉS POR CONVOY · "), state.LitersPerTanker).Add(" L POR CISTERNA");
            LoadText = t.Text(LoadText);

            BindPlans(network, state);
            double fire = Math.Max(0, game.Context.Modifiers.Factor(StatKeys.EscortFirepower));
            BindEscorts(state, fleet, fire);
            string manifestBlock = BindManifest(state, fleet, stock);
            BindSectors(state, items, dock, fleet, full, pallets, generalReady, liters, tankerReady, tankerOwned, manifestBlock);
            BindRisk(network, state);
            BindConvoys(state, fleet, network);
            int shape = ((_sectors.Count * 31 + _convoys.Count) * 31 + _manifest.Count) * 31 + _manifestUnits.Count;
            if (shape != _shape)
            {
                _shape = shape;
                StructureRevision++;
            }

            int moving = state.Count(ConvoyPhase.Outbound) + state.Count(ConvoyPhase.Return);
            int halted = state.HaltedCount;
            bool towing = false;
            for (int i = 0; i < state.Convoys.Count; i++) towing |= state.Convoys[i].Towing;
            Alert = halted > 0 || towing;
            t.Begin().Add("CENTRO DE CONVOYES: ").Add(state.Convoys.Count).Add('/').Add(ConvoyState.MaxConvoys).Add(" EN SERVICIO · ").Add(state.Count(ConvoyPhase.Loading))
                .Add(" CARGANDO · ").Add(moving).Add(" EN RUTA · ").Add(state.Count(ConvoyPhase.Unloading)).Add(" DESCARGANDO");
            if (halted > 0) t.Add(" · ").Add(halted).Add(" DETENIDOS");
            StatusText = t.Text(StatusText);
            t.Begin().Add("EN CAMPAÑA: ").Add(state.TotalDispatched).Add(" DESPACHADOS · ").Add(state.TotalCompleted).Add(" DE REGRESO · ");
            AddF0(AddF0(AddF0(t, state.TotalBoxes).Add(" CAJAS, "), state.TotalLiters).Add(" L Y "), state.TotalParts).Add(" LOTES DE REPUESTOS ENTREGADOS (");
            FleetSystem.AddTonnes(t, state.TotalKg).Add(") · ");
            AddF0(AddF0(t, state.TotalKm).Add(" KM · "), state.TotalFuel).Add(" L CONSUMIDOS EN RUTA");
            SummaryText = t.Text(SummaryText);
            IncidentText = AddIncidentsOf(t.Begin(), state).Text(IncidentText);
        }

        /// <summary>"3 EMBOSCADAS (1 RECHAZADA POR LA ESCOLTA) · 2 AVERÍAS · 1.2 T DE CARGA PERDIDA · 4 LOTES DE REPUESTOS EN REPARACIONES".</summary>
        /// <summary>El mismo texto que <see cref="IncidentsOf"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddIncidentsOf(TextComposer into, ConvoyState state)
        {
            if (state == null || state.TotalAmbushes == 0 && state.TotalBreakdowns == 0) return into.Add("SIN INCIDENCIAS EN RUTA");
            into.Add("INCIDENCIAS EN RUTA: ").Add(state.TotalAmbushes).Add(state.TotalAmbushes == 1 ? " EMBOSCADA" : " EMBOSCADAS");
            if (state.TotalRepelled + state.TotalContained > 0)
            {
                into.Add(" (");
                if (state.TotalRepelled > 0) into.Add(state.TotalRepelled).Add(state.TotalRepelled == 1 ? " RECHAZADA" : " RECHAZADAS");
                if (state.TotalRepelled > 0 && state.TotalContained > 0) into.Add(", ");
                if (state.TotalContained > 0) into.Add(state.TotalContained).Add(state.TotalContained == 1 ? " CONTENIDA" : " CONTENIDAS");
                into.Add(" POR LA ESCOLTA)");
            }

            into.Add(" · ").Add(state.TotalBreakdowns).Add(state.TotalBreakdowns == 1 ? " AVERÍA" : " AVERÍAS");
            if (state.TotalLostKg > 1e-6) FleetSystem.AddTonnes(into.Add(" · "), state.TotalLostKg).Add(" DE CARGA PERDIDA");
            if (state.TotalPartsUsed > 1e-6) AddF0(into.Add(" · "), state.TotalPartsUsed).Add(" LOTES DE REPUESTOS EN REPARACIONES");
            return into;
        }

        public static string IncidentsOf(ConvoyState state)
        {
            if (state == null || state.TotalAmbushes == 0 && state.TotalBreakdowns == 0) return "SIN INCIDENCIAS EN RUTA";
            var sb = new StringBuilder("INCIDENCIAS EN RUTA: ").Append(state.TotalAmbushes).Append(state.TotalAmbushes == 1 ? " EMBOSCADA" : " EMBOSCADAS");
            if (state.TotalRepelled + state.TotalContained > 0)
            {
                sb.Append(" (");
                if (state.TotalRepelled > 0) sb.Append(state.TotalRepelled).Append(state.TotalRepelled == 1 ? " RECHAZADA" : " RECHAZADAS");
                if (state.TotalRepelled > 0 && state.TotalContained > 0) sb.Append(", ");
                if (state.TotalContained > 0) sb.Append(state.TotalContained).Append(state.TotalContained == 1 ? " CONTENIDA" : " CONTENIDAS");
                sb.Append(" POR LA ESCOLTA)");
            }

            sb.Append(" · ").Append(state.TotalBreakdowns).Append(state.TotalBreakdowns == 1 ? " AVERÍA" : " AVERÍAS");
            if (state.TotalLostKg > 1e-6) sb.Append(" · ").Append(FleetSystem.Tonnes(state.TotalLostKg)).Append(" DE CARGA PERDIDA");
            if (state.TotalPartsUsed > 1e-6) sb.Append(" · ").Append(F0(state.TotalPartsUsed)).Append(" LOTES DE REPUESTOS EN REPARACIONES");
            return sb.ToString();
        }

        /// <summary>
        /// Escoltas listas, política de escolta automática y balance de combates de escolta
        /// (0.0.31).
        /// </summary>
        private void BindEscorts(ConvoyState state, FleetState fleet, double fire)
        {
            List<FleetUnit> ready = ConvoyHazards.ReadyEscorts(fleet, 0, fire, null, _ready);
            EscortsReady = ready.Count;
            EscortReady = ready.Count > 0;
            Policy = state.EscortPolicy;
            EscortsPerConvoy = state.EscortsPerConvoy;
            TextComposer t = _text;
            PolicyText = ConvoySystem.AddPolicyText(t.Begin().Add("POLÍTICA DE ESCOLTA: "), state.EscortPolicy, state.EscortsPerConvoy).Text(PolicyText);
            if (ready.Count > 0)
            {
                t.Begin().Add("ESCOLTAS LISTAS: ");
                double power = 0;
                for (int i = 0; i < ready.Count; i++)
                {
                    if (i > 0) t.Add(", ");
                    AddAmmoOf(t.Add(ready[i].Callsign).Add(" ("), ready[i]).Add(')');
                    power += ConvoyHazards.UnitFirepower(ready[i], 1, fire);
                }

                EscortText = t.Add(" · POTENCIA DE FUEGO ").Add(power, "0.0").Text(EscortText);
            }
            else
            {
                int owned = 0;
                int busy = 0;
                int dry = 0;
                for (int i = 0; i < fleet.Units.Count; i++)
                {
                    FleetUnit u = fleet.Units[i];
                    if (!u.Definition.EscortOnly) continue;
                    owned++;
                    if (u.Status == FleetUnitStatus.Assigned) busy++;
                    else if (u.AmmoFraction + 1e-9 < FleetState.ReadyAmmoFraction) dry++;
                }

                if (owned == 0)
                {
                    EscortText = "SIN VEHÍCULOS DE ESCOLTA: LOS CONVOYES SALEN SIN ESCOLTA Y PIERDEN CARGA SI SON EMBOSCADOS";
                }
                else
                {
                    t.Begin().Add("SIN ESCOLTAS LISTAS (").Add(owned).Add(" EN PLANTILLA");
                    if (busy > 0) t.Add(", ").Add(busy).Add(" EN SERVICIO");
                    if (dry > 0) t.Add(", ").Add(dry).Add(" SIN DOTACIÓN DE MUNICIÓN");
                    EscortText = t.Add("): LOS CONVOYES SALEN SIN ESCOLTA").Text(EscortText);
                }
            }

            int fights = state.TotalRepelled + state.TotalContained;
            if (fights == 0 && state.TotalEscortBoxes <= 1e-9)
            {
                EscortRecordText = string.Empty;
                return;
            }

            t.Begin().Add("COMBATES DE ESCOLTA: ").Add(fights).Add(fights == 1 ? " EMBOSCADA" : " EMBOSCADAS").Add(" · ").Add(state.TotalRepelled)
                .Add(state.TotalRepelled == 1 ? " RECHAZADA" : " RECHAZADAS").Add(" · ").Add(state.TotalContained).Add(state.TotalContained == 1 ? " CONTENIDA" : " CONTENIDAS").Add(" · ");
            AddF0(t, state.TotalEscortBoxes).Add(Math.Round(state.TotalEscortBoxes) == 1 ? " CAJA DE MUNICIÓN GASTADA" : " CAJAS DE MUNICIÓN GASTADAS");
            EscortRecordText = t.Text(EscortRecordText);
        }

        /// <summary>"6/8 CAJAS": dotación de munición a bordo de una unidad con perfil de escolta.</summary>
        public static string AmmoOf(FleetUnit unit)
        {
            if (unit == null || unit.Loadout <= 0) return string.Empty;
            return F0(Math.Floor(unit.Ammo + 1e-9)) + "/" + unit.Loadout + " CAJAS";
        }

        /// <summary>El mismo texto que <see cref="AmmoOf"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddAmmoOf(TextComposer into, FleetUnit unit)
        {
            if (unit == null || unit.Loadout <= 0) return into;
            return AddF0(into, Math.Floor(unit.Ammo + 1e-9)).Add('/').Add(unit.Loadout).Add(" CAJAS");
        }

        /// <summary>Siguiente política de escolta del botón de ciclo: nunca → riesgo alto → siempre.</summary>
        public static EscortPolicy NextPolicy(EscortPolicy policy) => (EscortPolicy)(((int)policy + 1) % 3);

        /// <summary>"NUNCA", "RIESGO ALTO" o "SIEMPRE".</summary>
        public static string PolicyLabel(EscortPolicy policy)
        {
            switch (policy)
            {
                case EscortPolicy.Never: return "NUNCA";
                case EscortPolicy.Always: return "SIEMPRE";
                default: return "RIESGO ALTO";
            }
        }

        /// <summary>La política asigna escolta a un convoy con este riesgo de ida y vuelta.</summary>
        public static bool PolicyApplies(EscortPolicy policy, double risk)
            => policy == EscortPolicy.Always || (policy == EscortPolicy.HighRisk && ConvoyHazards.HighRiskTrip(risk));

        /// <summary>Riesgo de contacto de ida y vuelta por el itinerario de cada puesto con la fase del día y la actividad hostil actuales.</summary>
        private void BindRisk(RouteNetworkState network, ConvoyState state)
        {
            string phase = network.Phase.ToLabel();
            for (int s = 0; s < _sectors.Count && s < _plans.Length; s++)
            {
                ConvoySectorRow row = _sectors[s];
                RoutePlan plan = _plans[s];
                if (plan == null || !plan.Reachable)
                {
                    row.Risk = 0;
                    row.RiskHigh = false;
                    row.EscortAuto = false;
                    row.EscortCovered = false;
                    row.RiskText = string.Empty;
                    continue;
                }

                row.Risk = ConvoyHazards.RoundTrip(ConvoyHazards.PathRisk(network, plan.Legs));
                row.RiskHigh = ConvoyHazards.HighRiskTrip(row.Risk);
                row.EscortAuto = PolicyApplies(state.EscortPolicy, row.Risk);
                row.EscortCovered = row.EscortAuto && EscortReady;
                string escort = row.EscortAuto
                    ? (EscortReady ? " · SALE CON ESCOLTA" : " · SIN ESCOLTA LISTA")
                    : row.RiskHigh ? " · ESCOLTA RECOMENDADA" : string.Empty;
                RouteNetworkSystem.AddPercent(_text.Begin().Add("RIESGO DE CONTACTO "), row.Risk).Add(" IDA Y VUELTA · ").Add(phase).Add(escort);
                row.RiskText = _text.Text(row.RiskText);
            }
        }

        /// <summary>
        /// Probabilidad de algún contacto en lo que le queda al convoy: el resto del tramo y del
        /// itinerario en marcha (más la vuelta por el itinerario del puesto si aún no ha regresado). Un
        /// traslado no regresa; un convoy de depósito avanzado vuelve por el itinerario a su origen.
        /// </summary>
        private double RemainingRisk(ConvoyState state, RouteNetworkState network, Convoy c)
        {
            double back;
            if (c.Relocate)
            {
                back = 0;
            }
            else if (c.Origin.Kind == RouteNodeKind.Base && c.Sector != null)
            {
                int s = state.Catalog.Sectors.IndexOf(c.Sector.Id);
                RoutePlan plan = s >= 0 && s < _plans.Length ? _plans[s] : null;
                back = plan != null && plan.Reachable ? ConvoyHazards.PathRisk(network, plan.Legs) : 0;
            }
            else
            {
                // La vuelta de un convoy de depósito: el riesgo del itinerario, sin componerlo (0.0.96).
                back = ConvoyHazards.PlannedRisk(network, c.Target, c.Origin, c.SpeedKmh);
            }

            if (c.Phase == ConvoyPhase.Loading) return c.Relocate ? ConvoyHazards.PathRisk(network, c.Path) : ConvoyHazards.RoundTrip(back);
            if (c.Phase == ConvoyPhase.Unloading) return back;
            double clear = 1;
            if (c.Leg != null && c.Leg.Definition.DistanceKm > 0)
            {
                double left = Math.Max(0, c.Leg.Definition.DistanceKm - c.LegKm);
                clear *= 1 - ConvoyHazards.ContactChance(network.Risk(c.Leg), c.Leg.Definition.DistanceKm, left);
            }

            for (int i = 0; i < c.Path.Count; i++) clear *= 1 - network.Risk(c.Path[i]);
            if (c.Phase == ConvoyPhase.Outbound) clear *= 1 - back;
            return Math.Max(0, Math.Min(1, 1 - clear));
        }

        /// <summary>Riesgo de ida y vuelta a partir del cual se recomienda escolta.</summary>
        public const double HighRisk = ConvoyHazards.HighRisk;

        private void BindPlans(RouteNetworkState network, ConvoyState state)
        {
            int n = state.Catalog.Sectors.Count;
            if (_plans.Length != n)
            {
                _plans = new RoutePlan[n];
                _planRevision = -1;
            }

            if (_planRevision == network.Revision && _planCriterion == network.Criterion) return;
            _planRevision = network.Revision;
            _planCriterion = network.Criterion;
            double speed = RouteNetworkSystem.ReferenceSpeed(network);
            for (int s = 0; s < n; s++)
            {
                RouteNodeDefinition outpost = state.Catalog.OutpostOf(state.Catalog.Sectors[s]);
                _plans[s] = outpost != null && network.HasNetwork ? RoutePlanner.Plan(network, network.Base, outpost, speed) : null;
            }
        }

        /// <summary>
        /// Editor y reparto del manifiesto: filas de los artículos transportables con existencias o
        /// en el manifiesto, totales de masa, posiciones y tiempo de carga, y composición con la
        /// flota lista. Devuelve el motivo por el que no sale (vacío si sale).
        /// </summary>
        /// <summary>
        /// Lo que la fila del manifiesto de un artículo muestra de lo que hay en Base Central, con <c>a</c> la cantidad del
        /// manifiesto (0.0.96): <see cref="Unlisted"/> si la fila no sale (nada pedido y menos de una unidad),
        /// <see cref="Lacking"/> si pide más de lo que hay y, si no, las unidades enteras de «EN BASE». Las unidades
        /// enteras nunca son negativas cuando la fila sale y no falta nada, así que no se confunden con las otras dos.
        /// </summary>
        private static readonly StockView ManifestShown = (have, amount, unused) =>
            amount <= 0 && have < 1 ? Unlisted : amount > have + 1e-9 ? Lacking : Math.Floor(have + 1e-9);

        private const double Unlisted = -1;

        private const double Lacking = -2;

        /// <summary>Litros enteros que escribe «GASÓLEO PARA CISTERNAS»: lo que hay sobre la reserva <c>a</c> (0.0.96).</summary>
        private static readonly StockView SpareShown = (have, keep, unused) => TextComposer.PrintedWhole(Math.Max(0, have - keep));

        private string BindManifest(ConvoyState state, FleetState fleet, Stockpile stock)
        {
            GameCatalog catalog = state.Catalog;
            ItemCatalog items = catalog.Items;
            if (_cargoItems == null || _cargoCatalog != catalog)
            {
                _cargoCatalog = catalog;
                _cargoItems = new List<ItemId>();
                foreach (CargoDefinition rule in catalog.Cargo)
                {
                    for (int i = 0; i < items.DisplayOrder.Count; i++)
                    {
                        ItemId id = items.DisplayOrder[i];
                        if (catalog.CargoOf(id) == rule) _cargoItems.Add(id);
                    }
                }

                _cargoRows = new ManifestRow[_cargoItems.Count];
            }

            int n = 0;
            bool shortSeen = false;
            TextComposer t = _text;
            for (int i = 0; i < _cargoItems.Count; i++)
            {
                ItemId id = _cargoItems[i];
                double amount = state.ManifestAmount(id);
                double shown = stock.View(id, ManifestShown, amount);
                if (shown == Unlisted) continue;
                bool lacking = shown == Lacking;
                // Solo el primer artículo que falta dice cuánto falta, y para eso lee lo que hay exacto (0.0.96).
                double have = lacking && !shortSeen ? stock.Get(id) : 0;
                double whole = !lacking ? shown : !shortSeen ? Math.Floor(have + 1e-9) : stock.View(id, Stockpile.Whole);
                CargoDefinition rule = catalog.CargoOf(id);
                // Cada artículo conserva su fila aunque otro entre en la lista o salga de ella (0.0.96): no se crean filas
                // y sus textos se comparan con los del mismo artículo, no con los del que ocupaba antes su puesto.
                ManifestRow row = _cargoRows[i] ?? (_cargoRows[i] = new ManifestRow());
                if (_manifest.Count <= n) _manifest.Add(row);
                else _manifest[n] = row;
                n++;
                ItemDefinition def = items[id];
                row.Item = def.Id;
                row.Name = def.Name;
                row.Amount = amount;
                row.Stock = whole;
                row.Step = rule.Step;
                row.InManifest = amount > 0;
                row.Short = lacking;
                row.StockText = AddF0(t.Begin().Add("EN BASE: "), whole).Text(row.StockText);
                AddF0(t.Begin().Add(rule.Name).Add(" · ").Add(rule.Liquid ? "CISTERNA O " : string.Empty), rule.PerPosition).Add(" POR POSICIÓN");
                if (rule.TareKgPerUnit > 0) t.Add(" · TARA ").Add(rule.TareKgPerUnit, "0.##").Add(" KG/U");
                row.PackingText = t.Text(row.PackingText);
                if (amount > 0)
                {
                    FleetSystem.AddTonnes(ConvoyPlanner.AddAmountText(t.Begin(), catalog, id, amount).Add(" · "), amount * (def.UnitMassKg + rule.TareKgPerUnit))
                        .Add(" · ").Add(rule.PositionsFor(amount)).Add(" POS");
                    row.AmountText = t.Text(row.AmountText);
                }
                else
                {
                    row.AmountText = "—";
                }

                if (row.Short && !shortSeen)
                {
                    shortSeen = true;
                    _shortText = ConvoyPlanner.AddAmountText(t.Begin().Add("FALTAN "), catalog, id, amount - have).Text(_shortText);
                }
            }

            string shortText = shortSeen ? _shortText : string.Empty;

            if (_manifest.Count > n) _manifest.RemoveRange(n, _manifest.Count - n);
            ManifestLines = state.Manifest.Count;

            // La composición solo se rehace si cambian el manifiesto, las existencias o la flota lista.
            long ready = 0;
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                if (fleet.Units[i].Ready) ready = ready * 31 + fleet.Units[i].Serial;
            }

            var key = (state.Revision, stock.Revision, fleet.Revision, ready);
            if (key == _manifestKey) return _manifestBlock;
            _manifestKey = key;
            _manifestBlock = ComposeManifest(state, fleet, catalog, items, shortText);
            return _manifestBlock;
        }

        private string ComposeManifest(ConvoyState state, FleetState fleet, GameCatalog catalog, ItemCatalog items, string shortText)
        {
            _manifestUnits.Clear();
            ManifestReady = false;
            ManifestAlert = false;
            if (state.Manifest.Count == 0)
            {
                ManifestText = "MANIFIESTO EN BLANCO: AÑADA CARGA CON LOS BOTONES DE CADA ARTÍCULO";
                ManifestFitText = string.Empty;
                return "MANIFIESTO EN BLANCO";
            }

            LoadPlan plan = ConvoyPlanner.ComposeManifest(catalog, fleet, state.Manifest, _units);
            double kg = 0;
            int positions = 0;
            for (int i = 0; i < state.Manifest.Count; i++)
            {
                CargoDefinition rule = catalog.CargoOf(state.Manifest[i].Item);
                if (rule == null) continue;
                kg += state.Manifest[i].Amount * (items[state.Manifest[i].Item].UnitMassKg + rule.TareKgPerUnit);
                positions += rule.PositionsFor(state.Manifest[i].Amount);
            }

            TextComposer t = _text;
            FleetSystem.AddTonnes(t.Begin().Add("MANIFIESTO: ").Add(state.Manifest.Count).Add(state.Manifest.Count == 1 ? " LÍNEA · " : " LÍNEAS · "), kg).Add(" · ")
                .Add(positions).Add(" POSICIONES EMBALADO");
            if (plan != null && plan.Fits) FleetSystem.AddHours(t.Add(" · CARGA EN "), Math.Max(ConvoyState.MinHandlingMinutes, plan.HandlingMinutes));
            ManifestText = t.Text(ManifestText);
            string block;
            if (plan == null)
            {
                block = "SIN VEHÍCULOS DE CARGA LISTOS";
                ManifestFitText = block;
            }
            else if (!plan.Fits)
            {
                block = "LA CARGA NO CABE EN LA FLOTA LISTA";
                ManifestFitText = ConvoyPlanner.AddShortfallText(t.Begin().Add(block).Add(": "), catalog, plan, state.Manifest).Text(ManifestFitText);
            }
            else
            {
                AddNames(t.Begin().Add("CABE EN ").Add(_units.Count).Add(_units.Count == 1 ? " VEHÍCULO LISTO: " : " VEHÍCULOS LISTOS: "), _units);
                _unitSerials.Clear();
                for (int u = 0; u < _units.Count; u++) _unitSerials.Add(_units[u].Serial);
                FleetUnit guard = ConvoyHazards.Escort(fleet, _unitSerials);
                if (guard != null) t.Add(" · ESCOLTA: ").Add(guard.Callsign);
                else t.Add(state.EscortPolicy != EscortPolicy.Never && EscortReady ? " · ESCOLTA SEGÚN POLÍTICA" : " · SIN ESCOLTA");
                block = shortText;
                if (shortText.Length > 0) t.Add(" · ").Add(shortText).Add(" EN BASE CENTRAL");
                ManifestFitText = t.Text(ManifestFitText);
            }

            if (plan != null) BindUnits(catalog, state.Manifest, plan);
            ManifestReady = block.Length == 0;
            ManifestAlert = !ManifestReady;
            return block;
        }

        private void BindUnits(GameCatalog catalog, IReadOnlyList<ConvoyLoad> manifest, LoadPlan plan)
        {
            // Las filas se reutilizan: cada una se rehace entera (0.0.96).
            TextComposer t = _text;
            for (int u = 0; u < _units.Count && u < plan.Units; u++)
            {
                VehicleDefinition def = _units[u].Definition;
                if (_unitRows.Count <= u) _unitRows.Add(new ManifestUnitRow());
                ManifestUnitRow row = _unitRows[u];
                bool tanker = ConvoyPlanner.CarriesBulk(def);
                row.Tanker = tanker;
                row.Title = t.Begin().Add(_units[u].Callsign).Add(" · ").Add(def.Name).Text(row.Title);
                t.Begin();
                for (int c = 0; c < manifest.Count; c++)
                {
                    double a = plan.AmountOn(u, c);
                    if (a <= 1e-9) continue;
                    if (t.Length > 0) t.Add(" · ");
                    ConvoyPlanner.AddAmountText(t, catalog, manifest[c].Item, a);
                }

                row.LoadText = t.Length > 0 ? t.Text(row.LoadText) : "SIN CARGA";
                if (tanker)
                {
                    row.Mass = def.PayloadKg > 0 ? Math.Min(1, plan.LitersOn[u] / def.PayloadKg) : 0;
                    row.Positions = row.Mass;
                    FleetSystem.AddL(FleetSystem.AddL(t.Begin(), plan.LitersOn[u]).Add(" / "), def.PayloadKg).Add(" L A GRANEL · ");
                }
                else
                {
                    row.Mass = def.PayloadKg > 0 ? Math.Min(1, plan.LoadKg[u] / def.PayloadKg) : 0;
                    row.Positions = def.CargoSlots > 0 ? Math.Min(1, plan.PositionsOn[u] / (double)def.CargoSlots) : 0;
                    FleetSystem.AddTonnes(FleetSystem.AddTonnes(t.Begin(), plan.LoadKg[u]).Add(" / "), def.PayloadKg).Add(" · ").Add(plan.PositionsOn[u]).Add('/')
                        .Add(def.CargoSlots).Add(" POS · ");
                }

                row.FillText = FleetSystem.AddHours(t, plan.HandlingOn[u]).Text(row.FillText);
                _manifestUnits.Add(row);
            }
        }

        private static TextComposer AddNames(TextComposer into, List<FleetUnit> units)
        {
            int start = into.Length;
            for (int i = 0; i < units.Count; i++)
            {
                if (into.Length > start) into.Add(", ");
                into.Add(units[i].Callsign);
            }

            return into;
        }

        private void BindSectors(ConvoyState state, ItemCatalog items, DockState dock, FleetState fleet, bool full, int pallets, bool generalReady,
            double liters, bool tankerReady, bool tankerOwned, string manifestBlock)
        {
            int n = state.Catalog.Sectors.Count;
            while (_sectors.Count < n) _sectors.Add(new ConvoySectorRow());
            if (_sectors.Count > n) _sectors.RemoveRange(n, _sectors.Count - n);
            for (int s = 0; s < n; s++)
            {
                SectorDefinition sector = state.Catalog.Sectors[s];
                ConvoySectorRow row = _sectors[s];
                RoutePlan plan = _plans[s];
                row.SectorId = sector.Id;
                row.Name = _text.Begin().Add(sector.Callsign).Add(" · ").Add(sector.Name).Text(row.Name);
                row.Reachable = plan != null && plan.Reachable;
                if (row.Reachable)
                {
                    FleetSystem.AddHours(AddF0(plan.AddPath(_text.Begin()).Add(" · "), plan.DistanceKm).Add(" KM · "), plan.Hours * 60).Add(" DE MARCHA");
                    row.RouteText = _text.Text(row.RouteText);
                }
                else
                {
                    row.RouteText = "SIN RUTA TERRESTRE DESDE BASE CENTRAL";
                }

                row.DepotText = AddDepotOf(_text.Begin(), state, items, dock, fleet, sector).Text(row.DepotText);
                string common = full ? "DEMASIADOS CONVOYES EN MARCHA" : !row.Reachable ? "SIN RUTA TERRESTRE" : string.Empty;
                row.PalletBlock = common.Length > 0 ? common : !generalReady ? "SIN VEHÍCULOS DE CARGA LISTOS" : pallets <= 0 ? "SIN PALÉS EN EL MUELLE" : string.Empty;
                row.FuelBlock = !fleet.HasFuelItem ? "SIN COMBUSTIBLE EN CATÁLOGO"
                    : common.Length > 0 ? common
                    : !tankerOwned ? "SIN CISTERNAS EN EL PARQUE"
                    : !tankerReady ? "SIN CISTERNAS LISTAS"
                    : liters <= 0 ? "GASÓLEO POR DEBAJO DE LA RESERVA" : string.Empty;
                row.ManifestBlock = common.Length > 0 ? common : manifestBlock;
                row.CanManifest = row.ManifestBlock.Length == 0;
                row.CanPallets = row.PalletBlock.Length == 0;
                row.CanFuel = row.FuelBlock.Length == 0;
            }
        }

        private static TextComposer AddDepotOf(TextComposer into, ConvoyState state, ItemCatalog items, DockState dock, FleetState fleet, SectorDefinition sector)
        {
            Stockpile depot = state.Depot(sector);
            into.Add("DEPÓSITO: ");
            double boxes = 0;
            if (depot != null && dock != null)
            {
                for (int r = 0; r < dock.Rules.Count; r++) boxes += depot.Get(dock.Rules[r].Box);
            }

            AddF0(into, boxes).Add(" CAJAS");
            if (depot != null && fleet.HasFuelItem) FleetSystem.AddL(into.Add(" · "), depot.Get(fleet.FuelItem)).Add(" L");
            ItemId parts;
            if (depot != null && items.TryGet(ItemKeys.SpareParts, out parts) && depot.Get(parts) >= 1) AddF0(into.Add(" · "), depot.Get(parts)).Add(" LOTES DE REPUESTOS");
            int coming = 0;
            for (int i = 0; i < state.Convoys.Count; i++)
            {
                Convoy c = state.Convoys[i];
                if (c.Sector == sector && (c.Phase == ConvoyPhase.Loading || c.Phase == ConvoyPhase.Outbound || c.Phase == ConvoyPhase.Unloading)) coming++;
            }

            if (coming > 0) into.Add(" · ").Add(coming).Add(coming == 1 ? " CONVOY EN CAMINO" : " CONVOYES EN CAMINO");
            return into;
        }

        private void BindConvoys(ConvoyState state, FleetState fleet, RouteNetworkState network)
        {
            int n = state.Convoys.Count;
            // Cada convoy conserva su fila aunque termine uno de los de delante (0.0.96): sus textos se comparan con los suyos.
            // Las filas de los que terminaron quedan de reserva para los nuevos, y solo se crea otra si no queda ninguna.
            _convoysBefore.Clear();
            for (int i = 0; i < _convoys.Count; i++) _convoysBefore.Add(_convoys[i]);
            _convoys.Clear();
            for (int i = 0; i < n; i++) _convoys.Add(TakeRow(state.Convoys[i].Number));
            for (int i = 0; i < _convoysBefore.Count; i++) _spareConvoys.Add(_convoysBefore[i]);
            _convoysBefore.Clear();
            for (int i = 0; i < n; i++)
            {
                if (_convoys[i] != null) continue;
                int last = _spareConvoys.Count - 1;
                if (last < 0)
                {
                    _convoys[i] = new ConvoyRow();
                    continue;
                }

                _convoys[i] = _spareConvoys[last];
                _spareConvoys.RemoveAt(last);
            }

            for (int i = 0; i < n; i++)
            {
                Convoy c = state.Convoys[i];
                ConvoyRow row = _convoys[i];
                TextComposer t = _text;
                row.Number = c.Number;
                row.Title = AddTitleOf(t.Begin(), c).Text(row.Title);
                row.Phase = c.Phase;
                row.Halted = c.Halt != ConvoyHalt.None;
                row.Towing = c.Towing;
                row.Progress = ConvoySystem.Progress(c);
                row.PhaseText = AddPhaseOf(t.Begin(), network, c).Text(row.PhaseText);
                row.LoadText = ConvoySystem.AddCargoText(ConvoySystem.AddUnitsText(t.Begin(), fleet, c).Add(" · "), state.Catalog, c).Text(row.LoadText);
                FleetSystem.AddL(AddF0(t.Begin(), c.Km).Add(" KM · "), c.Fuel).Add(" L · ");
                row.RecordText = FleetSystem.AddHours(t, state.Minute - c.Dispatched).Add(" DESDE EL DESPACHO").Text(row.RecordText);
                FleetUnit escort = ConvoyHazards.Escort(fleet, c.Serials);
                row.Escorted = escort != null;
                bool guarded = false;
                for (int k = 0; k < c.Serials.Length && !guarded; k++)
                {
                    FleetUnit u = fleet.Unit(c.Serials[k]);
                    guarded = u != null && u.Definition.Escort != null;
                }

                row.Contact = c.Halt == ConvoyHalt.Contact;
                row.Hit = c.Ambushes > 0 || c.Breakdowns > 0;
                row.IncidentText = ConvoySystem.AddIncidentsText(t.Begin(), c).Text(row.IncidentText);
                t.Begin();
                if (escort != null || guarded)
                {
                    t.Add(escort != null ? "ESCOLTA: " : "ESCOLTA SIN MUNICIÓN: ");
                    bool first = true;
                    for (int k = 0; k < c.Serials.Length; k++)
                    {
                        FleetUnit u = fleet.Unit(c.Serials[k]);
                        if (u == null || u.Definition.Escort == null) continue;
                        if (!first) t.Add(", ");
                        first = false;
                        AddAmmoOf(t.Add(u.Callsign).Add(' '), u);
                    }
                }
                else
                {
                    t.Add("SIN ESCOLTA");
                }

                row.RiskText = RouteNetworkSystem.AddPercent(t.Add(" · RIESGO RESTANTE "), RemainingRisk(state, network, c)).Text(row.RiskText);
            }
        }

        /// <summary>La fila que tenía en el refresco anterior el convoy <paramref name="number"/>, que deja de estar libre; null si no tenía (0.0.96).</summary>
        private ConvoyRow TakeRow(int number)
        {
            for (int i = 0; i < _convoysBefore.Count; i++)
            {
                ConvoyRow row = _convoysBefore[i];
                if (row.Number != number) continue;
                _convoysBefore.RemoveAt(i);
                return row;
            }

            return null;
        }

        /// <summary>"CONVOY 3 · PN", "CONVOY 4 · DIE › ZI", "CONVOY 5 · TRASLADO A DIN" (0.0.32).</summary>
        public static string TitleOf(Convoy c)
        {
            if (c.Relocate) return c.Label + " · " + (c.Target.Kind == RouteNodeKind.Base ? "REPLIEGUE A " : "TRASLADO A ") + c.Target.Callsign;
            return c.Label + " · " + (c.Origin.Kind == RouteNodeKind.Base ? string.Empty : c.Origin.Callsign + " › ") + c.Target.Callsign;
        }

        /// <summary>El mismo texto que <see cref="TitleOf"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddTitleOf(TextComposer into, Convoy c)
        {
            into.Add(ConvoyState.ConvoyPrefix).Add(c.Number).Add(" · ");
            if (c.Relocate) return into.Add(c.Target.Kind == RouteNodeKind.Base ? "REPLIEGUE A " : "TRASLADO A ").Add(c.Target.Callsign);
            if (c.Origin.Kind != RouteNodeKind.Base) into.Add(c.Origin.Callsign).Add(" › ");
            return into.Add(c.Target.Callsign);
        }

        /// <summary>El mismo texto que <see cref="PhaseOf"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddPhaseOf(TextComposer into, RouteNetworkState network, Convoy c)
        {
            double eta = ConvoySystem.EtaMinutes(network, c);
            string to = c.Destination.Callsign;
            switch (c.Phase)
            {
                case ConvoyPhase.Loading:
                    if (c.Origin.Kind == RouteNodeKind.Base) into.Add("CARGANDO EN EL MUELLE");
                    else into.Add("CARGANDO EN ").Add(c.Origin.Callsign);
                    return FleetSystem.AddHours(into.Add(" · SALIDA EN "), eta);
                case ConvoyPhase.Unloading:
                    into.Add(c.Relocate ? "RELEVO DE UNIDADES EN " : c.Transfer ? "TRANSBORDO EN " : "DESCARGANDO EN ").Add(c.Target.Callsign).Add(" · ");
                    return FleetSystem.AddHours(into, eta);
            }

            if (c.Halt == ConvoyHalt.NoRoute) return into.Add("RETENIDO EN ").Add(c.At.Callsign).Add(": SIN RUTA HASTA ").Add(to);
            if (c.Halt == ConvoyHalt.LegBlocked && c.Leg != null) return into.Add("DETENIDO EN ").Add(c.Leg.Definition.Name).Add(": VÍA CORTADA");
            string where = c.Leg != null ? c.Leg.Definition.Name : c.At.Callsign;
            if (c.Halt == ConvoyHalt.Contact) return FleetSystem.AddHours(into.Add("CONTACTO EN ").Add(where).Add(": REAGRUPANDO · REANUDA EN "), c.HaltMinutes);
            if (c.Halt == ConvoyHalt.Repair)
            {
                FleetSystem.AddHours(into.Add("AVERÍA EN ").Add(where).Add(": REPARACIÓN EN RUTA · REANUDA EN "), c.HaltMinutes);
                return c.Towing ? into.Add(" · A REMOLQUE") : into;
            }

            into.Add(c.Phase == ConvoyPhase.Return ? "REGRESO A " : "EN RUTA A ").Add(to);
            if (c.Leg != null)
            {
                AddF0(AddF0(into.Add(" · ").Add(c.Leg.Definition.Name).Add(' '), c.LegKm).Add('/'), c.Leg.Definition.DistanceKm).Add(" KM");
            }

            FleetSystem.AddHours(into.Add(" · LLEGADA EN "), eta);
            return c.Towing ? into.Add(" · A REMOLQUE") : into;
        }

        /// <summary>Texto de fase de un convoy con su llegada estimada o el motivo de la detención.</summary>
        public static string PhaseOf(RouteNetworkState network, Convoy c)
        {
            string eta = FleetSystem.Hours(ConvoySystem.EtaMinutes(network, c));
            string to = c.Destination.Callsign;
            switch (c.Phase)
            {
                case ConvoyPhase.Loading:
                    return (c.Origin.Kind == RouteNodeKind.Base ? "CARGANDO EN EL MUELLE" : "CARGANDO EN " + c.Origin.Callsign) + " · SALIDA EN " + eta;
                case ConvoyPhase.Unloading:
                    return (c.Relocate ? "RELEVO DE UNIDADES EN " : c.Transfer ? "TRANSBORDO EN " : "DESCARGANDO EN ") + c.Target.Callsign + " · " + eta;
            }

            string verb = c.Phase == ConvoyPhase.Return ? "REGRESO A " : "EN RUTA A ";
            if (c.Halt == ConvoyHalt.NoRoute) return "RETENIDO EN " + c.At.Callsign + ": SIN RUTA HASTA " + to;
            if (c.Halt == ConvoyHalt.LegBlocked && c.Leg != null) return "DETENIDO EN " + c.Leg.Definition.Name + ": VÍA CORTADA";
            string where = c.Leg != null ? c.Leg.Definition.Name : c.At.Callsign;
            if (c.Halt == ConvoyHalt.Contact) return "CONTACTO EN " + where + ": REAGRUPANDO · REANUDA EN " + FleetSystem.Hours(c.HaltMinutes);
            if (c.Halt == ConvoyHalt.Repair) return "AVERÍA EN " + where + ": REPARACIÓN EN RUTA · REANUDA EN " + FleetSystem.Hours(c.HaltMinutes)
                + (c.Towing ? " · A REMOLQUE" : string.Empty);
            var sb = new StringBuilder(verb).Append(to);
            if (c.Leg != null)
            {
                sb.Append(" · ").Append(c.Leg.Definition.Name).Append(' ').Append(F0(c.LegKm)).Append('/').Append(F0(c.Leg.Definition.DistanceKm)).Append(" KM");
            }

            sb.Append(" · LLEGADA EN ").Append(eta);
            if (c.Towing) sb.Append(" · A REMOLQUE");
            return sb.ToString();
        }

        /// <summary>Litros que deja la orden rápida de combustible: la reserva del parque del departamento de combustibles.</summary>
        public static double ReserveOf(GameManager game)
        {
            FuelState fuel;
            return game != null && game.Context.Services.TryGet(out fuel) ? Math.Max(0, fuel.FleetReserve) : 0;
        }

        private static bool AnyReady(FleetState fleet, CargoRestriction cargo)
        {
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                FleetUnit u = fleet.Units[i];
                if (u.Ready && !u.Stationed && !u.Definition.Airborne && u.Definition.Cargo == cargo) return true;
            }

            return false;
        }

        private static bool AnyOwned(FleetState fleet, CargoRestriction cargo)
        {
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                if (!fleet.Units[i].Definition.Airborne && fleet.Units[i].Definition.Cargo == cargo) return true;
            }

            return false;
        }

        private static TextComposer AddCallsigns(TextComposer into, FleetState fleet, List<int> serials)
        {
            int start = into.Length;
            for (int i = 0; i < serials.Count; i++)
            {
                FleetUnit u = fleet.Unit(serials[i]);
                if (into.Length > start) into.Add(", ");
                if (u != null) into.Add(u.Callsign);
                else into.Add('#').Add(serials[i]);
            }

            return into;
        }

        /// <summary>Despacha un convoy de palés al puesto de la fila.</summary>
        public static QuickConvoyCommand DispatchPallets(GameManager game, ConvoySectorRow sector)
        {
            if (game == null || sector == null || game.State != GameState.Running) return null;
            var cmd = new QuickConvoyCommand(sector.SectorId, ConvoyKind.Pallets);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Despacha una cisterna al puesto de la fila sin bajar de la reserva del parque.</summary>
        public static QuickConvoyCommand DispatchFuel(GameManager game, ConvoySectorRow sector)
        {
            if (game == null || sector == null || game.State != GameState.Running) return null;
            var cmd = new QuickConvoyCommand(sector.SectorId, ConvoyKind.Fuel, ReserveOf(game));
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Ajusta la carga de las órdenes rápidas: ±<paramref name="pallets"/> palés y ±<paramref name="steps"/> pasos de 500 L.</summary>
        public static SetConvoyLoadCommand StepLoad(GameManager game, ConvoyModel model, int pallets, int steps)
        {
            if (game == null || model == null || game.State != GameState.Running) return null;
            var cmd = new SetConvoyLoadCommand(model.PalletsPerConvoy + pallets, model.LitersPerTanker + steps * ConvoyState.LitersStep);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Pasa a la siguiente política de escolta (nunca → riesgo alto → siempre) con las mismas escoltas por convoy.</summary>
        public static SetEscortPolicyCommand CyclePolicy(GameManager game, ConvoyModel model)
        {
            if (game == null || model == null || game.State != GameState.Running) return null;
            var cmd = new SetEscortPolicyCommand(NextPolicy(model.Policy), model.EscortsPerConvoy);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Suma (o resta) escoltas por convoy a la política vigente.</summary>
        public static SetEscortPolicyCommand StepEscorts(GameManager game, ConvoyModel model, int step)
        {
            if (game == null || model == null || game.State != GameState.Running) return null;
            var cmd = new SetEscortPolicyCommand(model.Policy, model.EscortsPerConvoy + step);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Suma (o resta) <paramref name="steps"/> pasos de la fila al manifiesto.</summary>
        public static SetManifestLineCommand StepManifest(GameManager game, ManifestRow row, int steps)
        {
            if (game == null || row == null || game.State != GameState.Running) return null;
            var cmd = new SetManifestLineCommand(row.Item, Math.Max(0, row.Amount + steps * row.Step));
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Pone en el manifiesto todas las existencias del artículo de la fila.</summary>
        public static SetManifestLineCommand ManifestAll(GameManager game, ManifestRow row)
        {
            if (game == null || row == null || game.State != GameState.Running) return null;
            var cmd = new SetManifestLineCommand(row.Item, Math.Floor(row.Stock + 1e-9));
            game.Enqueue(cmd);
            return cmd;
        }

        public static ClearManifestCommand ClearManifest(GameManager game)
        {
            if (game == null || game.State != GameState.Running) return null;
            var cmd = new ClearManifestCommand();
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Despacha el manifiesto al puesto de la fila.</summary>
        public static ManifestConvoyCommand DispatchManifest(GameManager game, ConvoySectorRow sector)
        {
            if (game == null || sector == null || game.State != GameState.Running) return null;
            var cmd = new ManifestConvoyCommand(sector.SectorId);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>"CONVOYES: 2 EN SERVICIO · 1 DETENIDO · 576 CAJAS ENTREGADAS".</summary>
        public static string DashboardText(GameManager game) => AddDashboardText(new TextComposer(), game).ToString();

        /// <summary>El mismo texto que <see cref="DashboardText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddDashboardText(TextComposer into, GameManager game)
        {
            ConvoyState state;
            FleetState fleet;
            if (game == null || !game.Context.Services.TryGet(out state) || !game.Context.Services.TryGet(out fleet) || !ConvoySystem.IsUnlocked(game.Context, fleet))
            {
                return into;
            }

            if (state.Convoys.Count == 0 && state.TotalDispatched == 0) return into;
            into.Add("CONVOYES: ").Add(state.Convoys.Count).Add(" EN SERVICIO");
            int halted = state.HaltedCount;
            if (halted > 0) into.Add(" · ").Add(halted).Add(halted == 1 ? " DETENIDO" : " DETENIDOS");
            return into.Add(" · ").Add(state.TotalBoxes, "0").Add(" CAJAS Y ").Add(state.TotalLiters, "0").Add(" L ENTREGADOS");
        }

        public static bool DashboardAlert(GameManager game)
        {
            ConvoyState state;
            if (game == null || !game.Context.Services.TryGet(out state)) return false;
            if (state.HaltedCount > 0) return true;
            for (int i = 0; i < state.Convoys.Count; i++)
            {
                if (state.Convoys[i].Towing) return true;
            }

            return false;
        }

        private static string F0(double v) => Math.Max(0, v).ToString("0", CultureInfo.InvariantCulture);

        private static TextComposer AddF0(TextComposer into, double v) => into.Add(Math.Max(0, v), "0");
    }
}
