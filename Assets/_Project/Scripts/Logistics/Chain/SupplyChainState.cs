using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Outposts;

namespace Retaguardia.Logistics.Chain
{
    /// <summary>Eslabón de la cadena de suministro Base → Fábrica → Paletización → Convoy → Sector.</summary>
    public enum ChainStage : byte
    {
        /// <summary>Entradas del artículo en Base Central (producción de las líneas y puestos manuales).</summary>
        Factory = 0,

        /// <summary>Cajas paletizadas en el muelle de carga.</summary>
        Dock = 1,

        /// <summary>Entregas en los puestos avanzados (convoy y puente aéreo).</summary>
        Convoy = 2,

        /// <summary>Consumo atendido en los puestos avanzados frente a la demanda.</summary>
        Sector = 3,
    }

    /// <summary>Estado logístico de conjunto.</summary>
    public enum LogisticsReadiness : byte
    {
        Green = 0,
        Amber = 1,
        Red = 2,
    }

    /// <summary>Lectura acumulada de un eslabón de la cadena.</summary>
    public enum ChainProbe : byte
    {
        /// <summary>Entradas del artículo en Base Central.</summary>
        Made = 0,

        /// <summary>Unidades paletizadas en el muelle.</summary>
        Palletized = 1,

        /// <summary>Entradas en los depósitos de los puestos avanzados (dotación inicial incluida).</summary>
        Delivered = 2,

        /// <summary>Consumo atendido en los puestos.</summary>
        Consumed = 3,

        /// <summary>Demanda desatendida en los puestos.</summary>
        Unmet = 4,
    }

    /// <summary>
    /// Artículo de sostenimiento seguido por la cadena (0.0.40): uno por artículo que consume al
    /// menos un puesto avanzado. Guarda las lecturas acumuladas de cada eslabón, una muestra por
    /// hora durante 24 h para los caudales diarios y el análisis vigente.
    /// </summary>
    public sealed class ChainItem
    {
        /// <summary>Lecturas por eslabón: entradas en base, paletizado, entregado, consumido, desatendido.</summary>
        public const int Probes = 5;

        internal const int Made = 0;
        internal const int PalletProbe = 1;
        internal const int Delivered = 2;
        internal const int Consumed = 3;
        internal const int Unmet = 4;

        internal ChainItem(ItemId item, string label, bool liquid, bool discrete, ItemId pallet, double perPallet)
        {
            Item = item;
            Label = label ?? string.Empty;
            Liquid = liquid;
            Discrete = discrete;
            Pallet = pallet;
            PerPallet = perPallet;
            Raw = new double[Probes];
            DayStart = new double[Probes];
            Hourly = new double[SupplyChainState.HourlySlots * Probes];
        }

        public ItemId Item { get; }

        public string Label { get; }

        public bool Liquid { get; }

        public bool Discrete { get; }

        /// <summary>Palé cargado del artículo (vacío si no se paletiza).</summary>
        public ItemId Pallet { get; }

        /// <summary>Unidades por palé (0 si no se paletiza).</summary>
        public double PerPallet { get; }

        public bool Palletized => PerPallet > 0;

        /// <summary>Lectura acumulada vigente de un eslabón.</summary>
        public double Reading(ChainProbe probe) => Raw[(int)probe];

        /// <summary>Lectura acumulada de un eslabón al abrir el día de cadena en curso.</summary>
        public double DayReading(ChainProbe probe) => DayStart[(int)probe];

        internal double[] Raw { get; }

        internal double[] DayStart { get; }

        internal double[] Hourly { get; }

        /// <summary>Demanda diaria de todos los puestos avanzados.</summary>
        public double Demand { get; internal set; }

        /// <summary>Corre a cargo de Base Central en algún puesto (el combustible, solo con gasóleo propio autorizado).</summary>
        public bool Charged { get; internal set; } = true;

        /// <summary>Entradas en Base Central por día (últimas 24 h).</summary>
        public double MadePerDay { get; internal set; }

        public double PalletizedPerDay { get; internal set; }

        public double DeliveredPerDay { get; internal set; }

        public double ConsumedPerDay { get; internal set; }

        public double UnmetPerDay { get; internal set; }

        /// <summary>Minutos de la ventana de los caudales (hasta 1440).</summary>
        public long WindowMinutes { get; internal set; }

        /// <summary>Existencias en Base Central (sueltas más palés).</summary>
        public double AtBase { get; internal set; }

        public double AtDepots { get; internal set; }

        /// <summary>A bordo de convoyes y vuelos camino de un puesto o depósito.</summary>
        public double InTransit { get; internal set; }

        public double AtOutposts { get; internal set; }

        /// <summary>Eslabón de menor cobertura (Fábrica, Muelle o Convoy).</summary>
        public ChainStage Weakest { get; internal set; }

        /// <summary>El eslabón más débil no cubre la demanda y lo que hay por delante no llega a dos días.</summary>
        public bool Critical { get; internal set; }

        public double Inventory => AtBase + AtDepots + InTransit + AtOutposts;

        /// <summary>Días de consumo en toda la cadena (≈ tiempo medio de un artículo en ella).</summary>
        public double PipelineDays => Demand > 1e-9 ? Inventory / Demand : 0;

        /// <summary>Días de consumo ya en los puestos o en camino.</summary>
        public double ForwardDays => Demand > 1e-9 ? (InTransit + AtOutposts) / Demand : 0;

        /// <summary>Cobertura de un eslabón: caudal diario frente a la demanda (Sector: consumo atendido).</summary>
        public double Coverage(ChainStage stage)
        {
            switch (stage)
            {
                case ChainStage.Factory: return Ratio(MadePerDay);
                case ChainStage.Dock: return Palletized ? Ratio(PalletizedPerDay) : 1;
                case ChainStage.Convoy: return Ratio(DeliveredPerDay);
                default:
                    double want = ConsumedPerDay + UnmetPerDay;
                    return want > 1e-9 ? ConsumedPerDay / want : 1;
            }
        }

        /// <summary>Caudal diario de un eslabón.</summary>
        public double Flow(ChainStage stage)
        {
            switch (stage)
            {
                case ChainStage.Factory: return MadePerDay;
                case ChainStage.Dock: return PalletizedPerDay;
                case ChainStage.Convoy: return DeliveredPerDay;
                default: return ConsumedPerDay;
            }
        }

        private double Ratio(double flow) => Demand > 1e-9 ? flow / Demand : 1;
    }

    /// <summary>Línea por artículo del parte logístico diario.</summary>
    public sealed class DailyItemLine
    {
        public DailyItemLine(ItemId item, string label, double made, double palletized, double delivered, double consumed, double unmet)
        {
            Item = item;
            Label = label ?? string.Empty;
            Made = made;
            Palletized = palletized;
            Delivered = delivered;
            Consumed = consumed;
            Unmet = unmet;
        }

        public ItemId Item { get; }

        public string Label { get; }

        public double Made { get; }

        public double Palletized { get; }

        public double Delivered { get; }

        public double Consumed { get; }

        public double Unmet { get; }

        public double Service => Consumed + Unmet > 1e-9 ? Consumed / (Consumed + Unmet) : 1;
    }

    /// <summary>Parte logístico diario (0.0.40): balance de las últimas 24 h de la cadena.</summary>
    public sealed class DailyLogisticsReport
    {
        public DailyLogisticsReport(int day, long minute, bool immediate, LogisticsReadiness readiness, double greenShare, int convoys, int breakdowns, int ambushes,
            double deliveredKg, double lostKg, int airlifts, string worstOutpost, double worstDays, string weakLink, IReadOnlyList<DailyItemLine> lines, string text)
        {
            Day = day;
            Minute = minute;
            Immediate = immediate;
            Readiness = readiness;
            GreenShare = greenShare;
            Convoys = convoys;
            Breakdowns = breakdowns;
            Ambushes = ambushes;
            DeliveredKg = deliveredKg;
            LostKg = lostKg;
            Airlifts = airlifts;
            WorstOutpost = worstOutpost ?? string.Empty;
            WorstDays = worstDays;
            WeakLink = weakLink ?? string.Empty;
            Lines = lines ?? Array.Empty<DailyItemLine>();
            Text = text ?? string.Empty;
        }

        /// <summary>Número del parte (día de campaña de la cadena).</summary>
        public int Day { get; }

        /// <summary>Minuto de la cadena en que se emitió.</summary>
        public long Minute { get; }

        /// <summary>Parte pedido por el mando fuera de la hora (no cierra el día).</summary>
        public bool Immediate { get; }

        /// <summary>Peor estado del periodo.</summary>
        public LogisticsReadiness Readiness { get; }

        /// <summary>Fracción del periodo en VERDE.</summary>
        public double GreenShare { get; }

        public int Convoys { get; }

        /// <summary>Averías de convoy en el periodo.</summary>
        public int Breakdowns { get; }

        public int Ambushes { get; }

        public double DeliveredKg { get; }

        public double LostKg { get; }

        public int Airlifts { get; }

        public string WorstOutpost { get; }

        public double WorstDays { get; }

        public string WeakLink { get; }

        public IReadOnlyList<DailyItemLine> Lines { get; }

        public string Text { get; }
    }

    /// <summary>
    /// Cadena de suministro (0.0.40, cierre de la fase 3): sigue cada artículo que consumen los
    /// puestos avanzados por todo el ciclo Base → Fábrica → Paletización → Convoy → Sector en tiempo
    /// real: caudal diario de cada eslabón frente a la demanda, existencias en cada tramo (base,
    /// depósitos, en ruta, puestos), eslabón más débil, estado logístico VERDE / ÁMBAR / ROJO y parte
    /// logístico diario. Todo se guarda (<c>log.chain</c>) y entra en la huella.
    /// </summary>
    public sealed class SupplyChainState : ISaveParticipant, IStateHashContributor
    {
        public const string Callsign = "CENTRO LOGÍSTICO";

        /// <summary>Muestras horarias retenidas (24 h más la de referencia).</summary>
        public const int HourlySlots = 25;

        /// <summary>Minutos entre análisis de la cadena.</summary>
        public const int AnalysisMinutes = 10;

        /// <summary>Minutos entre partes logísticos diarios.</summary>
        public const int DayMinutes = 1440;

        /// <summary>Partes diarios retenidos.</summary>
        public const int MaxReports = 7;

        /// <summary>Cobertura por debajo de la cual un eslabón no sostiene la demanda.</summary>
        public const double WeakCoverage = 0.9;

        /// <summary>Días de consumo por delante del eslabón débil para no darlo por crítico.</summary>
        public const double ForwardSafeDays = 2;

        /// <summary>ROJO con un puesto por debajo de esta autonomía (días) o desabastecido.</summary>
        public const double RedDays = 0.5;

        private readonly List<ChainItem> _items = new List<ChainItem>();
        private readonly List<DailyLogisticsReport> _reports = new List<DailyLogisticsReport>();

        public SupplyChainState(GameCatalog catalog, OutpostState outposts, DockState dock)
        {
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));

            // Un artículo por cada uno que consume algún puesto avanzado, en orden de catálogo.
            var seen = new SortedDictionary<int, OutpostUpkeepLine>();
            if (outposts != null)
            {
                foreach (Outpost o in outposts.Outposts)
                {
                    foreach (OutpostUpkeepLine line in o.Lines)
                    {
                        if (!seen.ContainsKey(line.Item.Index)) seen.Add(line.Item.Index, line);
                    }
                }
            }

            foreach (KeyValuePair<int, OutpostUpkeepLine> kv in seen)
            {
                ItemId id = kv.Value.Item;
                ItemDefinition def = catalog.Items[id];
                PalletRule rule = dock != null ? dock.RuleForBox(id) : null;
                bool palletized = rule != null && rule.BoxesPerPallet > 0;
                _items.Add(new ChainItem(id, def.Name, def.StorageClass == StorageClass.Fuel, kv.Value.Discrete, palletized ? rule.Pallet : default(ItemId),
                    palletized ? rule.BoxesPerPallet : 0));
            }
        }

        public GameCatalog Catalog { get; }

        public IReadOnlyList<ChainItem> Items => _items;

        /// <summary>Partes diarios, del más reciente al más antiguo.</summary>
        public IReadOnlyList<DailyLogisticsReport> Reports => _reports;

        /// <summary>La cadena se constituyó (puestos avanzados en servicio).</summary>
        public bool Started { get; internal set; }

        /// <summary>Minutos de cadena desde su constitución.</summary>
        public long Minute { get; internal set; }

        /// <summary>Muestras horarias tomadas.</summary>
        public int Samples { get; internal set; }

        public LogisticsReadiness Readiness { get; internal set; }

        /// <summary>Motivo del estado vigente.</summary>
        public string ReadinessText { get; internal set; } = string.Empty;

        /// <summary>Puesto con menos autonomía y sus días.</summary>
        public string WorstOutpost { get; internal set; } = string.Empty;

        public double WorstDays { get; internal set; }

        /// <summary>Puestos sin ruta terrestre.</summary>
        public int Isolated { get; internal set; }

        /// <summary>Minutos acumulados en cada estado.</summary>
        public long GreenMinutes { get; internal set; }

        public long AmberMinutes { get; internal set; }

        public long RedMinutes { get; internal set; }

        /// <summary>Peor estado y minutos en VERDE del día en curso.</summary>
        public LogisticsReadiness DayWorst { get; internal set; }

        public long DayGreen { get; internal set; }

        public long DayMinutesRun { get; internal set; }

        /// <summary>Totales de la campaña al abrir el día (convoyes, averías, emboscadas, kg, kg perdidos, vuelos).</summary>
        internal int DayConvoys { get; set; }

        internal int DayBreakdowns { get; set; }

        internal int DayAmbushes { get; set; }

        internal double DayKg { get; set; }

        internal double DayLostKg { get; set; }

        internal int DayAirlifts { get; set; }

        public int TotalReports { get; internal set; }

        /// <summary>Parte inmediato pedido por el mando, pendiente de emitir al minuto siguiente.</summary>
        public bool ReportRequested { get; internal set; }

        public int Revision { get; private set; }

        internal void Touch() => Revision++;

        public ChainItem Find(ItemId item)
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].Item == item) return _items[i];
            }

            return null;
        }

        /// <summary>Artículo con el eslabón crítico de menor cobertura (o null).</summary>
        public ChainItem CriticalItem
        {
            get
            {
                ChainItem worst = null;
                for (int i = 0; i < _items.Count; i++)
                {
                    ChainItem c = _items[i];
                    if (!c.Critical) continue;
                    if (worst == null || c.Coverage(c.Weakest) < worst.Coverage(worst.Weakest) - 1e-12) worst = c;
                }

                return worst;
            }
        }

        /// <summary>Fracción del tiempo de cadena en VERDE.</summary>
        public double GreenShare
        {
            get
            {
                long all = GreenMinutes + AmberMinutes + RedMinutes;
                return all > 0 ? (double)GreenMinutes / all : 1;
            }
        }

        internal void AddReport(DailyLogisticsReport report)
        {
            _reports.Insert(0, report);
            if (_reports.Count > MaxReports) _reports.RemoveAt(_reports.Count - 1);
            TotalReports++;
            Touch();
        }

        public static string Label(LogisticsReadiness readiness)
        {
            switch (readiness)
            {
                case LogisticsReadiness.Red: return "ROJO";
                case LogisticsReadiness.Amber: return "ÁMBAR";
                default: return "VERDE";
            }
        }

        public static string Label(ChainStage stage)
        {
            switch (stage)
            {
                case ChainStage.Factory: return "FÁBRICA";
                case ChainStage.Dock: return "MUELLE";
                case ChainStage.Convoy: return "CONVOY";
                default: return "SECTOR";
            }
        }

        public string SaveKey => "log.chain";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            root.Set("started", Started);
            root.Set("minute", Minute);
            root.Set("samples", Samples);
            root.Set("readiness", (int)Readiness);
            root.Set("why", ReadinessText);
            root.Set("worst", WorstOutpost);
            root.Set("worstDays", WorstDays);
            root.Set("isolated", Isolated);
            root.Set("green", GreenMinutes);
            root.Set("amber", AmberMinutes);
            root.Set("red", RedMinutes);
            root.Set("dayWorst", (int)DayWorst);
            root.Set("dayGreen", DayGreen);
            root.Set("dayRun", DayMinutesRun);
            root.Set("dayConvoys", DayConvoys);
            root.Set("dayBreakdowns", DayBreakdowns);
            root.Set("dayAmbushes", DayAmbushes);
            root.Set("dayKg", DayKg);
            root.Set("dayLostKg", DayLostKg);
            root.Set("dayAir", DayAirlifts);
            root.Set("reports", TotalReports);
            root.Set("requested", ReportRequested);
            var items = new JsonArray();
            foreach (ChainItem c in _items)
            {
                var raw = new JsonArray();
                foreach (double v in c.Raw) raw.Add(v);
                var day = new JsonArray();
                foreach (double v in c.DayStart) day.Add(v);
                var hourly = new JsonArray();
                foreach (double v in c.Hourly) hourly.Add(v);
                items.Add(new JsonObject().Set("item", Catalog.Items.KeyOf(c.Item)).Set("raw", raw).Set("day", day).Set("hourly", hourly));
            }

            root.Set("items", items);
            var reports = new JsonArray();
            foreach (DailyLogisticsReport r in _reports)
            {
                var lines = new JsonArray();
                foreach (DailyItemLine l in r.Lines)
                {
                    lines.Add(new JsonObject().Set("item", Catalog.Items.KeyOf(l.Item)).Set("made", l.Made).Set("pal", l.Palletized).Set("del", l.Delivered)
                        .Set("con", l.Consumed).Set("unmet", l.Unmet));
                }

                reports.Add(new JsonObject().Set("day", r.Day).Set("minute", r.Minute).Set("now", r.Immediate).Set("state", (int)r.Readiness).Set("greenShare", r.GreenShare)
                    .Set("convoys", r.Convoys).Set("breakdowns", r.Breakdowns).Set("ambushes", r.Ambushes).Set("kg", r.DeliveredKg).Set("lostKg", r.LostKg)
                    .Set("air", r.Airlifts).Set("worst", r.WorstOutpost).Set("worstDays", r.WorstDays).Set("weak", r.WeakLink).Set("lines", lines).Set("text", r.Text));
            }

            root.Set("dailies", reports);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            Started = state.GetBool("started", false);
            Minute = Math.Max(0, state.GetLong("minute", 0));
            Samples = Math.Max(0, state.GetInt("samples", 0));
            Readiness = ReadinessOf(state.GetInt("readiness", 0));
            ReadinessText = state.GetString("why", string.Empty);
            WorstOutpost = state.GetString("worst", string.Empty);
            WorstDays = Positive(state.GetDouble("worstDays", 0));
            Isolated = Math.Max(0, state.GetInt("isolated", 0));
            GreenMinutes = Math.Max(0, state.GetLong("green", 0));
            AmberMinutes = Math.Max(0, state.GetLong("amber", 0));
            RedMinutes = Math.Max(0, state.GetLong("red", 0));
            DayWorst = ReadinessOf(state.GetInt("dayWorst", 0));
            DayGreen = Math.Max(0, state.GetLong("dayGreen", 0));
            DayMinutesRun = Math.Max(0, state.GetLong("dayRun", 0));
            DayConvoys = Math.Max(0, state.GetInt("dayConvoys", 0));
            DayBreakdowns = Math.Max(0, state.GetInt("dayBreakdowns", 0));
            DayAmbushes = Math.Max(0, state.GetInt("dayAmbushes", 0));
            DayKg = Positive(state.GetDouble("dayKg", 0));
            DayLostKg = Positive(state.GetDouble("dayLostKg", 0));
            DayAirlifts = Math.Max(0, state.GetInt("dayAir", 0));
            TotalReports = Math.Max(0, state.GetInt("reports", 0));
            ReportRequested = state.GetBool("requested", false);

            foreach (ChainItem c in _items)
            {
                Array.Clear(c.Raw, 0, c.Raw.Length);
                Array.Clear(c.DayStart, 0, c.DayStart.Length);
                Array.Clear(c.Hourly, 0, c.Hourly.Length);
            }

            JsonArray items = state.GetArray("items", true);
            for (int i = 0; i < items.Count; i++)
            {
                JsonObject o = items[i].AsObject();
                ItemId id;
                ChainItem c = Catalog.Items.TryGet(o.GetString("item", string.Empty), out id) ? Find(id) : null;
                if (c == null)
                {
                    context.Warn("ARTÍCULO RETIRADO DE LA CADENA DE SUMINISTRO: " + o.GetString("item", "?"));
                    continue;
                }

                Fill(c.Raw, o.GetArray("raw", true));
                Fill(c.DayStart, o.GetArray("day", true));
                Fill(c.Hourly, o.GetArray("hourly", true));
            }

            _reports.Clear();
            JsonArray reports = state.GetArray("dailies", true);
            for (int i = 0; i < reports.Count && _reports.Count < MaxReports; i++)
            {
                JsonObject o = reports[i].AsObject();
                var lines = new List<DailyItemLine>();
                JsonArray ls = o.GetArray("lines", true);
                for (int k = 0; k < ls.Count; k++)
                {
                    JsonObject l = ls[k].AsObject();
                    ItemId id;
                    if (!Catalog.Items.TryGet(l.GetString("item", string.Empty), out id)) continue;
                    lines.Add(new DailyItemLine(id, Catalog.Items[id].Name, Positive(l.GetDouble("made", 0)), Positive(l.GetDouble("pal", 0)), Positive(l.GetDouble("del", 0)),
                        Positive(l.GetDouble("con", 0)), Positive(l.GetDouble("unmet", 0))));
                }

                _reports.Add(new DailyLogisticsReport(Math.Max(0, o.GetInt("day", 0)), Math.Max(0, o.GetLong("minute", 0)), o.GetBool("now", false),
                    ReadinessOf(o.GetInt("state", 0)), Math.Max(0, Math.Min(1, Finite(o.GetDouble("greenShare", 1)))), Math.Max(0, o.GetInt("convoys", 0)),
                    Math.Max(0, o.GetInt("breakdowns", 0)), Math.Max(0, o.GetInt("ambushes", 0)), Positive(o.GetDouble("kg", 0)), Positive(o.GetDouble("lostKg", 0)),
                    Math.Max(0, o.GetInt("air", 0)), o.GetString("worst", string.Empty), Positive(o.GetDouble("worstDays", 0)), o.GetString("weak", string.Empty),
                    lines, o.GetString("text", string.Empty)));
            }

            Touch();
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Started).Add(Minute).Add(Samples).Add((int)Readiness).Add(ReadinessText).Add(WorstOutpost).Add(WorstDays).Add(Isolated)
                .Add(GreenMinutes).Add(AmberMinutes).Add(RedMinutes).Add((int)DayWorst).Add(DayGreen).Add(DayMinutesRun).Add(DayConvoys).Add(DayBreakdowns)
                .Add(DayAmbushes).Add(DayKg).Add(DayLostKg).Add(DayAirlifts).Add(TotalReports).Add(ReportRequested);
            hasher.Add(_items.Count);
            foreach (ChainItem c in _items)
            {
                hasher.Add(c.Item.Index);
                foreach (double v in c.Raw) hasher.Add(v);
                foreach (double v in c.DayStart) hasher.Add(v);
                foreach (double v in c.Hourly) hasher.Add(v);
            }

            hasher.Add(_reports.Count);
            foreach (DailyLogisticsReport r in _reports)
            {
                hasher.Add(r.Day).Add(r.Minute).Add(r.Immediate).Add((int)r.Readiness).Add(r.GreenShare).Add(r.Convoys).Add(r.Breakdowns).Add(r.Ambushes)
                    .Add(r.DeliveredKg).Add(r.LostKg).Add(r.Airlifts).Add(r.WorstOutpost).Add(r.WorstDays).Add(r.WeakLink).Add(r.Text).Add(r.Lines.Count);
                foreach (DailyItemLine l in r.Lines) hasher.Add(l.Item.Index).Add(l.Made).Add(l.Palletized).Add(l.Delivered).Add(l.Consumed).Add(l.Unmet);
            }
        }

        private static void Fill(double[] target, JsonArray a)
        {
            for (int i = 0; i < target.Length && i < a.Count; i++) target[i] = Finite(a[i].AsDouble());
        }

        private static LogisticsReadiness ReadinessOf(int v) => v >= 0 && v <= (int)LogisticsReadiness.Red ? (LogisticsReadiness)v : LogisticsReadiness.Green;

        private static double Finite(double v) => double.IsNaN(v) || double.IsInfinity(v) ? 0 : v;

        private static double Positive(double v) => Math.Max(0, Finite(v));
    }
}
