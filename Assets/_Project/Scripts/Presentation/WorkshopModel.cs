using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Power;
using Retaguardia.Industry.Workshop;

namespace Retaguardia.Presentation
{
    /// <summary>Ficha de taller de un grupo electrógeno o de un vehículo del parque móvil.</summary>
    public sealed class ServiceRow
    {
        public string Key { get; internal set; }

        /// <summary>"GE-1" o "CAMIONETA 4X4".</summary>
        public string Callsign { get; internal set; }

        /// <summary>"GRUPO ELECTRÓGENO 60 KW" o "ENLACE CON EL ALTO MANDO".</summary>
        public string Name { get; internal set; }

        /// <summary>"84/120 H DE MARCHA · TOTAL 312 H · 2 REVISIONES".</summary>
        public string UsageText { get; internal set; }

        /// <summary>Uso hasta la avería (0–1): la barra; la revisión vence a 2/3.</summary>
        public double Wear { get; internal set; }

        public ServiceCondition Condition { get; internal set; }

        /// <summary>"EN SERVICIO", "REVISIÓN VENCIDA: CONSUMO +15 %", "EN REVISIÓN: 18 MIN"…</summary>
        public string StateText { get; internal set; }

        /// <summary>"REVISIÓN: 1 REP · 2 ROD · 1 FLT · 30 MIN".</summary>
        public string CostText { get; internal set; }

        /// <summary>Hay algo que revisar y no está ya en taller.</summary>
        public bool CanService { get; internal set; }

        /// <summary>El material de la próxima intervención está en almacén.</summary>
        public bool Affordable { get; internal set; }

        /// <summary>"REVISAR" o "REPARAR".</summary>
        public string ActionText { get; internal set; }

        /// <summary>Revisión vencida o avería.</summary>
        public bool Alert { get; internal set; }
    }

    /// <summary>
    /// TALLER Y SERVICIO TÉCNICO (0.0.23) en la pestaña INDUSTRIA: existencias de repuestos,
    /// rodamientos y filtros, producción del taller de fabricación, demanda de las revisiones,
    /// programación automática y ficha de cada grupo electrógeno y vehículo.
    /// </summary>
    public sealed class WorkshopModel
    {
        private const double DutyIntervalHours = 8;

        /// <summary>Días de revisiones por debajo de los cuales la falta de fabricación es déficit.</summary>
        public const double CoverageDays = 3;

        private readonly List<ServiceRow> _rows = new List<ServiceRow>();
        private double[] _signature = new double[64];
        private readonly double[] _demand = new double[3];
        private readonly double[] _made = new double[3];
        private readonly ItemId[] _items = new ItemId[3];
        private int _slot;
        private bool _signed;
        private bool _changed;

        // 0.0.95: los textos se componen aquí y solo se crea la cadena cuando dice otra cosa.
        private readonly TextComposer _text = new TextComposer(160);

        /// <summary>Veces que el taller ha recompuesto sus textos (0.0.95): solo cuando su firma cambia.</summary>
        public int Compositions { get; private set; }

        public bool Visible { get; private set; }

        /// <summary>Base Central lleva las revisiones (autorización del taller concedida).</summary>
        public bool Active { get; private set; }

        /// <summary>"REPUESTOS 34/100 · RODAMIENTOS 120/300 · FILTROS 18/120".</summary>
        public string StockText { get; private set; } = string.Empty;

        /// <summary>"TALLER DE FABRICACIÓN: 1 LÍNEA, 2 MÁQUINAS · REP +7.5/H · ROD +30.0/H · FLT +8.0/H".</summary>
        public string LinesText { get; private set; } = string.Empty;

        /// <summary>"DEMANDA DE REVISIONES: REP 0.5/DÍA · ROD 1.6/DÍA · FLT 0.8/DÍA".</summary>
        public string DemandText { get; private set; } = string.Empty;

        /// <summary>Quedan menos de 3 días de rodamientos o filtros y el taller no los fabrica al ritmo de la demanda.</summary>
        public bool Deficit { get; private set; }

        /// <summary>"6 ACTIVOS · 1 EN REVISIÓN · 1 VENCIDA · 0 AVERIADOS · 14 REVISIONES".</summary>
        public string SummaryText { get; private set; } = string.Empty;

        public bool Auto { get; private set; }

        public string AutoText { get; private set; } = string.Empty;

        public int Overdue { get; private set; }

        public int Broken { get; private set; }

        public int InService { get; private set; }

        /// <summary>Revisión vencida, avería o revisiones sin material.</summary>
        public bool Alert { get; private set; }

        public IReadOnlyList<ServiceRow> Rows => _rows;

        public void Refresh(GameManager game)
        {
            ServiceState state;
            EconomyState economy;
            LineState lines;
            if (game == null || !game.Context.Services.TryGet(out state) || !game.Context.Services.TryGet(out economy) || !game.Context.Services.TryGet(out lines))
            {
                Visible = false;
                _signed = false;
                return;
            }

            SimulationContext context = game.Context;
            Active = ServiceState.IsActive(context);
            ItemCatalog catalog = economy.Catalog;
            bool items = catalog.TryGet(ItemKeys.SpareParts, out _items[0]) & catalog.TryGet(ItemKeys.Bearings, out _items[1]) & catalog.TryGet(ItemKeys.Filters, out _items[2]);
            int workshopLines = 0, machines = 0;
            Array.Clear(_made, 0, _made.Length);
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                ProductionLine l = lines.Lines[i];
                if (l.Definition.Station != RecipeStation.Workshop) continue;
                workshopLines++;
                machines += l.Machines;
                if (!l.Enabled || !items) continue;
                double cycle = l.EffectiveCycleSeconds;
                double perHour = cycle > 0 && !double.IsInfinity(cycle) ? 60.0 / cycle * l.Machines : 0;
                RecipeDefinition r = l.Recipe;
                for (int k = 0; k < r.Outputs.Count; k++)
                {
                    int slot = Slot(r.Outputs[k].Item);
                    if (slot >= 0) _made[slot] += r.Outputs[k].Amount * l.YieldFactor * perHour;
                }
            }

            Visible = items && (Active || workshopLines > 0);
            if (!Visible)
            {
                _signed = false;
                return;
            }

            Stockpile stock = economy.Base;
            Array.Clear(_demand, 0, _demand.Length);
            for (int i = 0; i < state.Records.Count; i++) Demand(state.Records[i]);
            bool deficit = false;
            for (int k = 1; k < 3; k++)
            {
                // Rodamientos y filtros solo salen del taller (los repuestos también los hace la mano de obra):
                // déficit si quedan menos de 3 días de revisiones y el taller no los está fabricando al ritmo de la demanda.
                double daily = _demand[k] * 24;
                if (daily > 1e-9 && stock.Get(_items[k]) / daily < CoverageDays && _made[k] + 1e-9 < _demand[k]) deficit = true;
            }

            // Las cifras tal como se escriben (0.0.95). Antes se anotaba Math.Floor de las existencias (el texto suma 1e-9),
            // Math.Round de la capacidad y de lo fabricado (el "0" y el "0.0" del texto se alejan de cero en los puntos medios),
            // y ni la demanda diaria, ni los días de cobertura ni el déficit: con las mismas existencias redondeadas, la
            // cobertura podía pasar de 2 a 3 días sin que el texto cambiara. Las revisiones ya no se dejan de anotar a partir
            // de la vigésimo quinta: la firma crece con ellas.
            _changed = !_signed;
            _slot = 0;
            Sig(Active ? 1 : 0);
            Sig(state.Revision);
            Sig(workshopLines * 100 + machines);
            for (int k = 0; k < 3; k++)
            {
                double daily = _demand[k] * 24;
                Sig(Math.Floor(stock.Get(_items[k]) + 1e-9));
                Sig(TextComposer.Printed(stock.Capacity(_items[k]), "0"));
                Sig(TextComposer.Printed(_made[k], "0.0"));
                Sig(TextComposer.Printed(daily, "0.0"));
                Sig(daily > 1e-9 ? Math.Floor(stock.Get(_items[k]) / daily + 1e-9) : -1);
            }

            Sig(deficit ? 1 : 0);
            Sig(state.Records.Count);
            for (int i = 0; i < state.Records.Count; i++)
            {
                // Cada activo, con los mismos redondeos que su texto (0.0.95): antes se anotaba Math.Floor del uso sin el 1e-9
                // del texto (17,999… escribe 18), ni el uso total, que tras una revisión cruza las horas enteras a otro ritmo,
                // ni si ya tiene uso (habilita REVISAR desde el primer minuto), ni su estado ni si alcanzan las existencias.
                ServiceRecord r = state.Records[i];
                Sig(Math.Floor(r.Usage + 1e-9) + (r.Generator != null && r.Generator.OutputKw > 1e-9 ? 1e7 : 0));
                Sig(Math.Floor(r.TotalUsage + 1e-9));
                Sig(Math.Ceiling(r.Remaining - 1e-9));
                Sig((int)r.Condition * 4 + (r.Usage > 1e-9 ? 2 : 0) + (stock.CanAfford(r.NextCost) ? 1 : 0));
                Sig(r.Services * 1000.0 + r.Breakdowns);
            }

            _signed = true;
            if (!_changed) return;

            // 0.0.95: cada texto se compone en el búfer y conserva su cadena mientras dice lo mismo.
            Compositions++;
            TextComposer t = _text;
            AddStock(AddStock(AddStock(t.Begin(), stock, 0).Add(" · "), stock, 1).Add(" · "), stock, 2);
            StockText = t.Text(StockText);
            if (workshopLines == 0)
            {
                LinesText = "SIN TALLER DE FABRICACIÓN · CONSTRUIR EN LÍNEAS AUTOMÁTICAS";
            }
            else
            {
                t.Begin().Add("TALLER DE FABRICACIÓN: ").Add(workshopLines).Add(workshopLines == 1 ? " LÍNEA, " : " LÍNEAS, ").Add(machines).Add(machines == 1 ? " MÁQUINA" : " MÁQUINAS");
                for (int k = 0; k < 3; k++) AddRate(t.Add(" · "), catalog, k, _made[k], "+");
                LinesText = t.Text(LinesText);
            }

            int overdue = 0, broken = 0, inService = 0, n = 0;
            bool shortage = false;
            for (int i = 0; i < state.Records.Count; i++)
            {
                ServiceRecord r = state.Records[i];
                if (n == _rows.Count) _rows.Add(new ServiceRow());
                ServiceRow row = _rows[n++];
                Bind(t, row, r, stock, catalog, Active);
                if (row.Condition == ServiceCondition.Overdue) overdue++;
                else if (row.Condition == ServiceCondition.Broken) broken++;
                else if (row.Condition == ServiceCondition.InService) inService++;
                if (Active && row.CanService && !row.Affordable && row.Condition != ServiceCondition.Serviceable) shortage = true;
            }

            if (_rows.Count > n) _rows.RemoveRange(n, _rows.Count - n);
            Overdue = overdue;
            Broken = broken;
            InService = inService;
            Deficit = deficit;

            if (!Active)
            {
                DemandText = "REVISIONES A CARGO DEL TALLER DIVISIONAL · SIN CONSUMO PROPIO";
            }
            else
            {
                t.Begin().Add("DEMANDA DE REVISIONES: ");
                for (int k = 0; k < 3; k++) AddDaily(k == 0 ? t : t.Add(" · "), catalog, k);
                AddCoverage(t, stock, catalog);
                if (Deficit) t.Add(" · EL TALLER NO LA CUBRE");
                DemandText = t.Text(DemandText);
            }

            t.Begin().Add(n).Add(n == 1 ? " ACTIVO" : " ACTIVOS").Add(" · ").Add(inService).Add(" EN REVISIÓN · ").Add(overdue).Add(overdue == 1 ? " VENCIDA" : " VENCIDAS")
                .Add(" · ").Add(broken).Add(broken == 1 ? " AVERIADO" : " AVERIADOS").Add(" · ").Add(state.ServicesDone).Add(state.ServicesDone == 1 ? " REVISIÓN" : " REVISIONES");
            if (state.Repairs > 0) t.Add(" (").Add(state.Repairs).Add(state.Repairs == 1 ? " REPARACIÓN)" : " REPARACIONES)");
            SummaryText = t.Text(SummaryText);
            Auto = state.Auto;
            if (!Active) AutoText = "PROGRAMACIÓN: TALLER DIVISIONAL";
            else if (!state.Auto) AutoText = "PROGRAMACIÓN SUSPENDIDA: SOLO REVISIONES POR ORDEN DEL MANDO";
            else
            {
                t.Begin().Add("PROGRAMACIÓN AUTOMÁTICA: ENTRADA EN TALLER AL ").Add(ServiceState.DueFraction * 100, "0").Add(" % DEL INTERVALO · UN GRUPO CADA VEZ");
                AutoText = t.Text(AutoText);
            }
            Alert = Active && (overdue > 0 || broken > 0 || shortage);
        }

        private void Bind(TextComposer t, ServiceRow row, ServiceRecord r, Stockpile stock, ItemCatalog catalog, bool active)
        {
            ServiceCondition condition = active ? r.Condition : ServiceCondition.Serviceable;
            row.Key = r.Key;
            row.Callsign = r.Callsign;
            row.Name = r.Name;
            row.Condition = condition;
            row.Wear = r.BreakdownAt > 0 ? Math.Min(1, r.Usage / r.BreakdownAt) : 0;
            if (!active)
            {
                ServiceState.AddUsage(t.Begin().Add("REVISIÓN CADA "), r, r.Interval);
                if (r.IsGenerator) t.Add(" DE MARCHA");
                t.Add(" · A CARGO DEL TALLER DIVISIONAL");
            }
            else
            {
                ServiceState.AddUsage(t.Begin().Add(Math.Floor(r.Usage + 1e-9), "0").Add('/'), r, r.Interval);
                if (r.IsGenerator) t.Add(" DE MARCHA");
                ServiceState.AddUsage(t.Add(" · TOTAL "), r, r.TotalUsage).Add(" · ").Add(r.Services).Add(r.Services == 1 ? " REVISIÓN" : " REVISIONES");
                if (r.Breakdowns > 0) t.Add(" · ").Add(r.Breakdowns).Add(r.Breakdowns == 1 ? " AVERÍA" : " AVERÍAS");
            }

            row.UsageText = t.Text(row.UsageText);
            row.StateText = AddState(t.Begin(), r, condition) ?? t.Text(row.StateText);
            ItemBundle cost = r.NextCost;
            cost.AddDescribe(t.Begin().Add(r.Broken ? "REPARACIÓN: " : "REVISIÓN: "), catalog);
            if (r.NextMinutes > 0) t.Add(" · ").Add(r.NextMinutes, "0").Add(" MIN EN TALLER");
            else t.Add(" · ENTRE SALIDAS");
            row.CostText = t.Text(row.CostText);
            row.CanService = active && !r.InService && (r.Broken || r.Usage > 1e-9);
            row.Affordable = stock.CanAfford(cost);
            row.ActionText = r.Broken ? "REPARAR" : "REVISAR";
            row.Alert = condition == ServiceCondition.Overdue || condition == ServiceCondition.Broken;
        }

        /// <summary>
        /// El estado de un activo: compone en <paramref name="t"/> el que lleva cifras (en taller, vencida y próxima) y devuelve
        /// null, o devuelve el fijo (averiado y en servicio) sin componer nada (0.0.95).
        /// </summary>
        private static string AddState(TextComposer t, ServiceRecord r, ServiceCondition condition)
        {
            switch (condition)
            {
                case ServiceCondition.InService:
                    t.Add(r.Repair ? "EN REPARACIÓN: " : "EN REVISIÓN: ").Add(Math.Ceiling(r.Remaining - 1e-9), "0").Add(" MIN");
                    return null;
                case ServiceCondition.Broken:
                    return r.IsGenerator ? "AVERIADO: GRUPO FUERA DE SERVICIO" : "AVERIADO: SALIDAS CANCELADAS";
                case ServiceCondition.Overdue:
                    double extra = (r.IsGenerator ? ServiceState.GeneratorOverdueFuel : ServiceState.VehicleOverdueFuel) - 1;
                    ServiceState.AddUsage(t.Add("REVISIÓN VENCIDA: CONSUMO +").Add(extra * 100, "0").Add(" % · AVERÍA A "), r, r.BreakdownAt);
                    return null;
                case ServiceCondition.Due:
                    ServiceState.AddUsage(t.Add("REVISIÓN PRÓXIMA: VENCE A "), r, r.Interval);
                    return null;
                default:
                    Generator g = r.Generator;
                    if (r.IsGenerator) return g != null && g.OutputKw > 1e-9 ? "EN SERVICIO · EN CARGA" : "EN SERVICIO · PARADO";
                    return "EN SERVICIO";
            }
        }

        /// <summary>Consumo previsto de material por hora: grupos en carga y salidas de flota cada 8 h.</summary>
        private void Demand(ServiceRecord r)
        {
            if (!Active || r.Interval <= 0) return;
            double usagePerHour;
            if (r.IsGenerator) usagePerHour = r.Generator != null && r.Generator.Runnable ? 1 : 0;
            else usagePerHour = r.Duty.DistanceKm / DutyIntervalHours;
            if (usagePerHour <= 0) return;
            double servicesPerHour = usagePerHour / r.Interval;
            for (int k = 0; k < r.Cost.Count; k++)
            {
                int slot = Slot(r.Cost[k].Item);
                if (slot >= 0) _demand[slot] += r.Cost[k].Amount * servicesPerHour;
            }
        }

        private int Slot(ItemId item)
        {
            for (int k = 0; k < _items.Length; k++)
            {
                if (_items[k] == item) return k;
            }

            return -1;
        }

        private TextComposer AddStock(TextComposer t, Stockpile stock, int k)
        {
            ItemId item = _items[k];
            return t.Add(stock.Catalog[item].Name).Add(' ').Add(Math.Floor(stock.Get(item) + 1e-9), "0").Add('/').Add(stock.Capacity(item), "0");
        }

        private TextComposer AddRate(TextComposer t, ItemCatalog catalog, int k, double perHour, string sign) =>
            t.Add(catalog[_items[k]].Abbreviation).Add(' ').Add(sign).Add(perHour, "0.0").Add("/H");

        /// <summary>" · COBERTURA ROD 21 D · FLT 16 D": días de revisiones con las existencias de componentes del taller.</summary>
        private TextComposer AddCoverage(TextComposer t, Stockpile stock, ItemCatalog catalog)
        {
            if (_demand[1] <= 1e-9 && _demand[2] <= 1e-9) return t;
            return AddDays(AddDays(t.Add(" · COBERTURA "), stock, catalog, 1).Add(" · "), stock, catalog, 2);
        }

        private TextComposer AddDays(TextComposer t, Stockpile stock, ItemCatalog catalog, int k)
        {
            double daily = _demand[k] * 24;
            t.Add(catalog[_items[k]].Abbreviation).Add(' ');
            return daily > 1e-9 ? t.Add(Math.Floor(stock.Get(_items[k]) / daily + 1e-9), "0").Add(" D") : t.Add("SIN DEMANDA");
        }

        private TextComposer AddDaily(TextComposer t, ItemCatalog catalog, int k) => t.Add(catalog[_items[k]].Abbreviation).Add(' ').Add(_demand[k] * 24, "0.0").Add("/DÍA");

        private void Sig(double value)
        {
            if (_slot == _signature.Length) Array.Resize(ref _signature, _signature.Length * 2);
            if (!_signature[_slot].Equals(value))
            {
                _signature[_slot] = value;
                _changed = true;
            }

            _slot++;
        }

        private static string Num(double v) => v.ToString("0", CultureInfo.InvariantCulture);

        /// <summary>"TALLER: 1 EN REVISIÓN · 1 VENCIDA · ROD 120 · FLT 18" para el cuadro de mando.</summary>
        public string DashboardText(Stockpile stock)
        {
            if (!Visible || !Active) return string.Empty;
            return "TALLER: " + InService + " EN REVISIÓN · " + Overdue + (Overdue == 1 ? " VENCIDA" : " VENCIDAS") + " · " + Broken + (Broken == 1 ? " AVERIADO" : " AVERIADOS")
                + " · " + Short(stock, 0) + " · " + Short(stock, 1) + " · " + Short(stock, 2) + (Deficit ? " · FABRICACIÓN INSUFICIENTE" : string.Empty);
        }

        private string Short(Stockpile stock, int k) => stock.Catalog[_items[k]].Abbreviation + " " + Num(Math.Floor(stock.Get(_items[k]) + 1e-9));

        /// <summary>
        /// El mismo texto que <see cref="DashboardText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.95):
        /// el tablero lo pide en cada refresco y solo crea la cadena cuando dice otra cosa.
        /// </summary>
        public TextComposer AddDashboardText(TextComposer into, Stockpile stock)
        {
            if (!Visible || !Active) return into;
            into.Add("TALLER: ").Add(InService).Add(" EN REVISIÓN · ").Add(Overdue).Add(Overdue == 1 ? " VENCIDA" : " VENCIDAS")
                .Add(" · ").Add(Broken).Add(Broken == 1 ? " AVERIADO" : " AVERIADOS");
            for (int k = 0; k < 3; k++) into.Add(" · ").Add(stock.Catalog[_items[k]].Abbreviation).Add(' ').Add(Math.Floor(stock.Get(_items[k]) + 1e-9), "0");
            return Deficit ? into.Add(" · FABRICACIÓN INSUFICIENTE") : into;
        }

        /// <summary>Revisión (o reparación) por orden del mando.</summary>
        public static ServiceAssetCommand Service(GameManager game, string key)
        {
            if (game == null || game.State != GameState.Running || string.IsNullOrEmpty(key)) return null;
            var cmd = new ServiceAssetCommand(key);
            game.Enqueue(cmd);
            return cmd;
        }

        public static SetServiceAutoCommand SetAuto(GameManager game, bool auto)
        {
            if (game == null || game.State != GameState.Running) return null;
            var cmd = new SetServiceAutoCommand(auto);
            game.Enqueue(cmd);
            return cmd;
        }
    }
}
