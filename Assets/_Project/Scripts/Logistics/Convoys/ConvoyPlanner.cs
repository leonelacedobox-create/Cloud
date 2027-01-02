using System;
using System.Collections.Generic;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Fleet;

namespace Retaguardia.Logistics.Convoys
{
    /// <summary>Motivo por el que una carga no cabe en los vehículos del convoy.</summary>
    public enum CargoShortfall
    {
        None = 0,

        /// <summary>El artículo no tiene embalaje de convoy.</summary>
        NotCargo = 1,

        /// <summary>Cantidad fraccionaria de un artículo por unidades enteras.</summary>
        Fractional = 2,

        /// <summary>Ningún vehículo del convoy admite el artículo.</summary>
        NoVehicle = 3,

        /// <summary>Carga útil agotada.</summary>
        Weight = 4,

        /// <summary>Posiciones de carga agotadas.</summary>
        Positions = 5,
    }

    /// <summary>Reparto de la carga de un convoy entre sus vehículos (por vehículo y línea de carga).</summary>
    public sealed class LoadPlan
    {
        private double[] _amounts;

        internal LoadPlan(int units, int lines)
        {
            Units = units;
            Lines = lines;
            _amounts = new double[units * Math.Max(1, lines)];
            LoadKg = new double[units];
            PositionsOn = new int[units];
            LitersOn = new double[units];
            HandlingOn = new double[units];
            ShortLine = -1;
        }

        public int Units { get; private set; }

        public int Lines { get; private set; }

        /// <summary>Masa cargada por vehículo (con la tara de los embalajes).</summary>
        public double[] LoadKg { get; private set; }

        /// <summary>Posiciones de carga ocupadas por vehículo (las cisternas no usan posiciones).</summary>
        public int[] PositionsOn { get; private set; }

        /// <summary>Litros a granel por cisterna.</summary>
        public double[] LitersOn { get; private set; }

        /// <summary>Minutos de carga (o descarga) por vehículo.</summary>
        public double[] HandlingOn { get; private set; }

        /// <summary>
        /// Deja el plan como recién creado para <paramref name="units"/> vehículos y <paramref name="lines"/> líneas,
        /// reutilizando sus vectores si caben (0.0.93). Solo para el plan de trabajo con el que la composición mira si
        /// la carga cabe: sus vectores pueden ser más largos que <see cref="Units"/>, así que no se entrega a nadie.
        /// </summary>
        internal void Reuse(int units, int lines)
        {
            int cells = units * Math.Max(1, lines);
            if (_amounts.Length < cells) _amounts = new double[cells];
            else Array.Clear(_amounts, 0, cells);
            if (LoadKg.Length < units)
            {
                LoadKg = new double[units];
                PositionsOn = new int[units];
                LitersOn = new double[units];
                HandlingOn = new double[units];
            }
            else
            {
                Array.Clear(LoadKg, 0, units);
                Array.Clear(PositionsOn, 0, units);
                Array.Clear(LitersOn, 0, units);
                Array.Clear(HandlingOn, 0, units);
            }

            Units = units;
            Lines = lines;
            Fits = false;
            Pallets = 0;
            Liters = 0;
            MassKg = 0;
            TareKg = 0;
            Positions = 0;
            Shortfall = CargoShortfall.None;
            ShortLine = -1;
            ShortAmount = 0;
        }

        public bool Fits { get; internal set; }

        public double Pallets { get; internal set; }

        public double Liters { get; internal set; }

        public double MassKg { get; internal set; }

        /// <summary>Tara de los embalajes (bidones) que vuelve con el convoy.</summary>
        public double TareKg { get; internal set; }

        public int Positions { get; internal set; }

        public CargoShortfall Shortfall { get; internal set; }

        /// <summary>Línea de carga que no cupo (−1 si cabe todo).</summary>
        public int ShortLine { get; internal set; }

        /// <summary>Cantidad de la línea que no cupo.</summary>
        public double ShortAmount { get; internal set; }

        /// <summary>Cantidad de la línea <paramref name="line"/> en el vehículo <paramref name="unit"/>.</summary>
        public double AmountOn(int unit, int line) => _amounts[unit * Lines + line];

        internal void AddAmount(int unit, int line, double amount) => _amounts[unit * Lines + line] += amount;

        /// <summary>Minutos de carga (o descarga) del vehículo más lento: cargan en paralelo.</summary>
        public double HandlingMinutes
        {
            get
            {
                double max = 0;
                for (int i = 0; i < HandlingOn.Length; i++) max = Math.Max(max, HandlingOn[i]);
                return Math.Ceiling(max - 1e-9);
            }
        }

        internal void Short(CargoShortfall reason, int line, double amount)
        {
            Fits = false;
            if (Shortfall != CargoShortfall.None) return;
            Shortfall = reason;
            ShortLine = line;
            ShortAmount = amount;
        }
    }

    /// <summary>
    /// Carga de convoyes (0.0.28, carga mixta 0.0.29): reparte cada línea de carga según su embalaje
    /// del catálogo entre los vehículos del convoy por primer hueco, respetando la carga útil y las
    /// posiciones de cada vehículo (una posición lleva un solo artículo). Los líquidos van primero a
    /// las cisternas a granel y lo que sobre, embalado en vehículos de carga general. Compone además
    /// los convoyes de las órdenes rápidas y de manifiesto con la flota lista. Cálculo puro y determinista.
    /// </summary>
    public static class ConvoyPlanner
    {
        /// <summary>Densidad del gasóleo (kg/L) para la masa de la carga de las cisternas.</summary>
        public const double FuelDensity = 0.85;

        /// <summary>Regla de paletizado del palé (null si el artículo no es un palé cargado).</summary>
        public static PalletRule RuleOf(DockState dock, ItemId item) => dock?.RuleForPallet(item);

        /// <summary>El vehículo admite carga embalada (carga general terrestre).</summary>
        public static bool CarriesPacked(VehicleDefinition def) => def.Cargo == CargoRestriction.General && !def.Airborne;

        /// <summary>El vehículo admite líquidos a granel.</summary>
        public static bool CarriesBulk(VehicleDefinition def) => def.Cargo == CargoRestriction.LiquidOnly && !def.Airborne;

        /// <summary>
        /// Reparte la carga entre los vehículos. Primero los líquidos a granel en cisternas (litros =
        /// carga útil); después cada línea, en orden, por primer hueco en los vehículos de carga
        /// general: tantas unidades como admitan las posiciones libres (las de la propia línea ya
        /// empezadas cuentan) y la carga útil restante con la tara del embalaje. Si algo no cabe,
        /// el plan registra la primera línea afectada, la cantidad y el motivo.
        /// </summary>
        public static LoadPlan Allocate(GameCatalog catalog, IReadOnlyList<FleetUnit> units, IReadOnlyList<ConvoyLoad> cargo) => Allocate(catalog, units, cargo, false);

        /// <summary>
        /// Reparto de la carga; con <paramref name="airborne"/> (puente aéreo, 0.0.34) solo cargan las
        /// aeronaves de carga general, con las mismas reglas de embalaje (los líquidos van en bidones).
        /// </summary>
        public static LoadPlan Allocate(GameCatalog catalog, IReadOnlyList<FleetUnit> units, IReadOnlyList<ConvoyLoad> cargo, bool airborne)
            => Fill(new LoadPlan(units.Count, cargo.Count), new double[cargo.Count], catalog, units, cargo, airborne);

        // 0.0.93: el plan de trabajo y lo que queda por cargar de cada línea con los que la composición mira si la carga
        // cabe; uno por hilo, rehecho en cada consulta.
        [ThreadStatic] private static LoadPlan _fitPlan;
        [ThreadStatic] private static double[] _fitLeft;

        /// <summary>
        /// Si la carga cabe en los vehículos, como <c>Allocate(catalog, units, cargo).Fits</c>, sin crear un plan (0.0.93):
        /// reparte sobre el plan de trabajo de este hilo.
        /// </summary>
        private static bool Fits(GameCatalog catalog, IReadOnlyList<FleetUnit> units, IReadOnlyList<ConvoyLoad> cargo)
        {
            LoadPlan plan = _fitPlan ?? (_fitPlan = new LoadPlan(0, 0));
            plan.Reuse(units.Count, cargo.Count);
            if (_fitLeft == null || _fitLeft.Length < cargo.Count) _fitLeft = new double[Math.Max(4, cargo.Count)];
            return Fill(plan, _fitLeft, catalog, units, cargo, false).Fits;
        }

        /// <summary>
        /// El reparto de <see cref="Allocate(GameCatalog, IReadOnlyList{FleetUnit}, IReadOnlyList{ConvoyLoad}, bool)"/> sobre
        /// <paramref name="plan"/>, recién creado o reiniciado, con <paramref name="left"/> para lo que queda de cada línea:
        /// cada línea lo escribe antes de leerlo, así que lo que tuviera de otro reparto no cuenta.
        /// </summary>
        private static LoadPlan Fill(LoadPlan plan, double[] left, GameCatalog catalog, IReadOnlyList<FleetUnit> units, IReadOnlyList<ConvoyLoad> cargo, bool airborne)
        {
            plan.Fits = true;
            ItemCatalog items = catalog.Items;
            for (int c = 0; c < cargo.Count; c++)
            {
                ConvoyLoad line = cargo[c];
                CargoDefinition rule = catalog.CargoOf(line.Item);
                if (rule == null)
                {
                    plan.Short(CargoShortfall.NotCargo, c, line.Amount);
                    return plan;
                }

                if (rule.Discrete && Math.Abs(line.Amount - Math.Round(line.Amount)) > 1e-9)
                {
                    plan.Short(CargoShortfall.Fractional, c, line.Amount);
                    return plan;
                }

                left[c] = line.Amount;
                if (!rule.Liquid) continue;
                double mass = items[line.Item].UnitMassKg;
                for (int u = 0; u < units.Count && left[c] > 1e-9; u++)
                {
                    VehicleDefinition def = units[u].Definition;
                    if (def.Cargo != CargoRestriction.LiquidOnly || def.Airborne != airborne) continue;
                    double room = def.PayloadKg - plan.LitersOn[u];
                    if (room <= 1e-9) continue;
                    double put = Math.Min(room, left[c]);
                    plan.LitersOn[u] += put;
                    plan.AddAmount(u, c, put);
                    plan.LoadKg[u] += put * mass;
                    plan.HandlingOn[u] += put / ConvoyState.PumpLitersPerMinute;
                    left[c] -= put;
                }
            }

            for (int c = 0; c < cargo.Count; c++)
            {
                if (left[c] <= 1e-9) continue;
                ItemId item = cargo[c].Item;
                CargoDefinition rule = catalog.CargoOf(item);
                double unitKg = items[item].UnitMassKg + rule.TareKgPerUnit;
                bool eligible = false;
                double freeKg = 0;
                for (int u = 0; u < units.Count && left[c] > 1e-9; u++)
                {
                    VehicleDefinition def = units[u].Definition;
                    if (def.Cargo != CargoRestriction.General || def.Airborne != airborne) continue;
                    eligible = true;
                    double have = plan.AmountOn(u, c);
                    int others = plan.PositionsOn[u] - rule.PositionsFor(have);
                    double byPositions = Math.Max(0, def.CargoSlots - others) * rule.PerPosition;
                    double byWeight = unitKg > 1e-12 ? have + Math.Max(0, def.PayloadKg - plan.LoadKg[u]) / unitKg : double.PositiveInfinity;
                    double cap = Math.Min(byPositions, byWeight);
                    if (rule.Discrete) cap = Math.Floor(cap + 1e-9);
                    double put = Math.Min(left[c], cap - have);
                    if (put <= 1e-9) continue;
                    plan.AddAmount(u, c, put);
                    plan.PositionsOn[u] = others + rule.PositionsFor(have + put);
                    plan.LoadKg[u] += put * unitKg;
                    plan.HandlingOn[u] += put * rule.MinutesPerUnit;
                    plan.TareKg += put * rule.TareKgPerUnit;
                    left[c] -= put;
                }

                if (left[c] <= 1e-9) continue;
                if (!eligible)
                {
                    plan.Short(CargoShortfall.NoVehicle, c, left[c]);
                    continue;
                }

                for (int u = 0; u < units.Count; u++)
                {
                    if (units[u].Definition.Cargo == CargoRestriction.General && units[u].Definition.Airborne == airborne) freeKg += Math.Max(0, units[u].Definition.PayloadKg - plan.LoadKg[u]);
                }

                plan.Short(freeKg + 1e-9 < left[c] * unitKg ? CargoShortfall.Weight : CargoShortfall.Positions, c, left[c]);
            }

            for (int u = 0; u < units.Count; u++)
            {
                plan.MassKg += plan.LoadKg[u];
                plan.Positions += plan.PositionsOn[u];
            }

            for (int c = 0; c < cargo.Count; c++)
            {
                double placed = cargo[c].Amount - Math.Max(0, left[c]);
                CargoDefinition rule = catalog.CargoOf(cargo[c].Item);
                if (rule.Liquid) plan.Liters += placed;
                else if (items[cargo[c].Item].Category == ItemCategory.Cargo) plan.Pallets += placed;
            }

            return plan;
        }

        /// <summary>El mismo texto que <see cref="ShortfallText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.93).</summary>
        public static TextComposer AddShortfallText(TextComposer into, GameCatalog catalog, LoadPlan plan, IReadOnlyList<ConvoyLoad> cargo)
        {
            if (plan == null || plan.Fits || plan.ShortLine < 0 || plan.ShortLine >= cargo.Count) return into;
            ConvoyLoad line = cargo[plan.ShortLine];
            switch (plan.Shortfall)
            {
                case CargoShortfall.NotCargo: return into.Add("SIN EMBALAJE DE CONVOY: ").Add(catalog.Items[line.Item].Name);
                case CargoShortfall.Fractional: return into.Add("CANTIDAD NO ENTERA: ").Add(catalog.Items[line.Item].Name);
                case CargoShortfall.NoVehicle: return AddAmountText(into.Add("SIN VEHÍCULO ADECUADO PARA "), catalog, line.Item, plan.ShortAmount);
                case CargoShortfall.Weight: return AddAmountText(into.Add("CARGA ÚTIL AGOTADA: NO CABEN "), catalog, line.Item, plan.ShortAmount);
                default: return AddAmountText(into.Add("POSICIONES DE CARGA AGOTADAS: NO CABEN "), catalog, line.Item, plan.ShortAmount);
            }
        }

        /// <summary>
        /// Texto del motivo por el que no cabe la carga: "EXCESO DE PESO: NO CABEN 1200 L DE COMBUSTIBLE".
        /// </summary>
        public static string ShortfallText(GameCatalog catalog, LoadPlan plan, IReadOnlyList<ConvoyLoad> cargo)
        {
            if (plan == null || plan.Fits || plan.ShortLine < 0 || plan.ShortLine >= cargo.Count) return string.Empty;
            ConvoyLoad line = cargo[plan.ShortLine];
            string what = AmountText(catalog, line.Item, plan.ShortAmount);
            switch (plan.Shortfall)
            {
                case CargoShortfall.NotCargo: return "SIN EMBALAJE DE CONVOY: " + catalog.Items[line.Item].Name;
                case CargoShortfall.Fractional: return "CANTIDAD NO ENTERA: " + catalog.Items[line.Item].Name;
                case CargoShortfall.NoVehicle: return "SIN VEHÍCULO ADECUADO PARA " + what;
                case CargoShortfall.Weight: return "CARGA ÚTIL AGOTADA: NO CABEN " + what;
                default: return "POSICIONES DE CARGA AGOTADAS: NO CABEN " + what;
            }
        }

        /// <summary>El mismo texto que <see cref="AmountText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.93).</summary>
        public static TextComposer AddAmountText(TextComposer into, GameCatalog catalog, ItemId item, double amount)
        {
            CargoDefinition rule = catalog.CargoOf(item);
            double n = Math.Max(0, amount);
            into.Add(n, "0");
            if (rule == null) return into.Add(" × ").Add(catalog.Items[item].Name);
            if (rule.HasItem) return into.Add(' ').Add(rule.UnitFor(amount));
            string name = catalog.Items[item].Name;
            bool one = TextComposer.Printed(n, "0") == 1;
            string unit = rule.Unit;
            if (one && unit.Length > 0 && name.Length > unit.Length && name[unit.Length] == ' ' && name.StartsWith(unit, StringComparison.Ordinal))
                return into.Add(' ').Add(rule.UnitOne).Add(name.AsSpan(unit.Length));
            return into.Add(' ').Add(name);
        }

        /// <summary>"3 PALÉS 7.62MM" / "40 CAJAS 9MM" / "800 L DE COMBUSTIBLE" según el embalaje.</summary>
        public static string AmountText(GameCatalog catalog, ItemId item, double amount)
        {
            CargoDefinition rule = catalog.CargoOf(item);
            string n = ConvoySystem.Count(amount);
            if (rule == null) return n + " × " + catalog.Items[item].Name;
            if (rule.HasItem) return n + " " + rule.UnitFor(amount);
            string name = catalog.Items[item].Name;
            // Una sola unidad: "1 PALÉ 7.62MM" en lugar de "1 PALÉS 7.62MM".
            if (n == "1" && rule.Unit.Length > 0 && name.StartsWith(rule.Unit + " ", StringComparison.Ordinal)) name = rule.UnitOne + name.Substring(rule.Unit.Length);
            return n + " " + name;
        }

        /// <summary>
        /// Compone un convoy de palés: hasta <paramref name="wanted"/> palés del muelle repartidos
        /// por turno entre los tipos con existencias, y los vehículos de carga general listos (de
        /// más a menos posiciones) que hagan falta. Si la flota lista no basta, lleva lo que quepa.
        /// Devuelve los palés compuestos (0 sin carga o sin vehículos). Solo vehículos con su parque en
        /// <paramref name="home"/> (Base Central con null; 0.0.32). Con <paramref name="quota"/> (palés
        /// por regla del muelle; 0.0.33) cada tipo no pasa de su cupo: reparto según la necesidad del destino.
        /// </summary>
        public static int ComposePallets(GameCatalog catalog, FleetState fleet, Stockpile stock, DockState dock, int wanted, List<int> serials, List<ConvoyLoad> cargo,
            RouteNodeDefinition home = null, int[] quota = null, IReadOnlyList<ConvoyLoad> extras = null)
        {
            serials.Clear();
            cargo.Clear();
            if (catalog == null || fleet == null || stock == null || dock == null || wanted <= 0) return 0;
            // 0.0.93: las listas y los vectores son los de trabajo de este hilo (ver Work), vacíos al empezar.
            Work work = Scratch();
            List<ConvoyLoad> loose = work.Loose;
            if (extras != null)
            {
                for (int i = 0; i < extras.Count; i++)
                {
                    double have = Math.Floor(stock.Get(extras[i].Item) + 1e-9);
                    double amount = Math.Min(Math.Floor(extras[i].Amount + 1e-9), have);
                    if (amount < 1) continue;
                    loose.Add(new ConvoyLoad(extras[i].Item, amount));
                }
            }

            // Sin carga suelta hace falta al menos un palé y una posición de carga: si no, no hay convoy y
            // se sale sin buscar vehículos (las órdenes permanentes reintentan con el muelle vacío; 0.0.93).
            if (loose.Count == 0 && (TotalAvailable(stock, dock, quota) < 1 || Lift(fleet, home) < 1)) return 0;

            List<FleetUnit> candidates = work.Candidates;
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                FleetUnit u = fleet.Units[i];
                if (u.Ready && u.StationedAt(home) && CarriesPacked(u.Definition)) candidates.Add(u);
            }

            candidates.Sort((a, b) => a.Definition.CargoSlots != b.Definition.CargoSlots ? b.Definition.CargoSlots.CompareTo(a.Definition.CargoSlots) : a.Serial.CompareTo(b.Serial));
            int lift = 0;
            for (int i = 0; i < candidates.Count; i++) lift += candidates[i].Definition.CargoSlots;
            int[] available = Room(ref work.Available, dock.Rules.Count);
            int total = 0;
            for (int r = 0; r < dock.Rules.Count; r++)
            {
                available[r] = Available(stock, dock, quota, r);
                total += available[r];
            }

            int target = Math.Min(wanted, Math.Min(total, lift));
            List<FleetUnit> units = work.Units;
            int floor = loose.Count > 0 ? 0 : 1;
            for (; target >= floor; target--)
            {
                int[] take = Zeroed(ref work.Take, dock.Rules.Count);
                int picked = 0;
                while (picked < target)
                {
                    bool any = false;
                    for (int r = 0; r < dock.Rules.Count && picked < target; r++)
                    {
                        if (take[r] >= available[r]) continue;
                        take[r]++;
                        picked++;
                        any = true;
                    }

                    if (!any) break;
                }

                // Con carga suelta (repuestos; 0.0.33) se prueba primero con ella y después sin ella.
                for (int withLoose = loose.Count > 0 ? 1 : 0; withLoose >= 0; withLoose--)
                {
                    if (target == 0 && withLoose == 0) break;
                    cargo.Clear();
                    for (int r = 0; r < dock.Rules.Count; r++)
                    {
                        if (take[r] > 0) cargo.Add(new ConvoyLoad(dock.Rules[r].Pallet, take[r]));
                    }

                    if (withLoose == 1) AddAll(cargo, loose);
                    if (!Fit(catalog, candidates, units, cargo, target == 0)) continue;
                    for (int i = 0; i < units.Count; i++) serials.Add(units[i].Serial);
                    return target;
                }
            }

            cargo.Clear();
            return 0;
        }

        /// <summary>
        /// Listas y vectores de trabajo de la composición de palés y de cajas sueltas (0.0.93): uno por hilo, en vez de
        /// crearlos en cada composición (los depósitos y los convoyes componen al recomponer). Ninguna composición llama
        /// a otra, y lo que devuelve se copia a las listas de quien llama. Las existencias de cada regla o artículo se
        /// escriben antes de leerse, y la lista de vehículos la vacía <see cref="Fit"/> antes de llenarla.
        /// </summary>
        private sealed class Work
        {
            public readonly List<FleetUnit> Candidates = new List<FleetUnit>();
            public readonly List<FleetUnit> Units = new List<FleetUnit>();
            public readonly List<ConvoyLoad> Loose = new List<ConvoyLoad>();
            public int[] Available = new int[8];
            public int[] Take = new int[8];
        }

        [ThreadStatic] private static Work _work;

        private static Work Scratch()
        {
            Work work = _work ?? (_work = new Work());
            work.Candidates.Clear();
            work.Loose.Clear();
            return work;
        }

        /// <summary><paramref name="array"/> con al menos <paramref name="n"/> puestos, agrandándolo si no caben.</summary>
        private static int[] Room(ref int[] array, int n) => array.Length < n ? array = new int[n] : array;

        /// <summary>Los <paramref name="n"/> primeros puestos de <paramref name="array"/> a cero, agrandándolo si no caben.</summary>
        private static int[] Zeroed(ref int[] array, int n)
        {
            int[] room = Room(ref array, n);
            Array.Clear(room, 0, n);
            return room;
        }

        /// <summary>Añade a <paramref name="into"/> las líneas de <paramref name="lines"/>, una a una (sin vector temporal).</summary>
        private static void AddAll(List<ConvoyLoad> into, List<ConvoyLoad> lines)
        {
            for (int i = 0; i < lines.Count; i++) into.Add(lines[i]);
        }

        /// <summary>Palés enteros de la regla <paramref name="r"/> que puede llevar el convoy: existencias, sin pasar del cupo.</summary>
        private static int Available(Stockpile stock, DockState dock, int[] quota, int r)
        {
            int have = (int)Math.Floor(stock.Get(dock.Rules[r].Pallet) + 1e-9);
            if (quota == null) return have;
            return r < quota.Length ? Math.Max(0, Math.Min(have, quota[r])) : 0;
        }

        private static int TotalAvailable(Stockpile stock, DockState dock, int[] quota)
        {
            int total = 0;
            for (int r = 0; r < dock.Rules.Count; r++) total += Available(stock, dock, quota, r);
            return total;
        }

        /// <summary>Posiciones de carga de los vehículos de carga general listos en su parque, como suma la composición.</summary>
        private static int Lift(FleetState fleet, RouteNodeDefinition home)
        {
            int lift = 0;
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                FleetUnit u = fleet.Units[i];
                if (u.Ready && u.StationedAt(home) && CarriesPacked(u.Definition)) lift += u.Definition.CargoSlots;
            }

            return lift;
        }

        /// <summary>Cajas sueltas que sustituyen a un palé en el despacho rápido sin muelle (0.0.86): las de un palé de calibre ligero.</summary>
        public const int LooseBoxesPerPallet = 24;

        /// <summary>
        /// Cajas que pide el destino de un despacho rápido sin muelle (0.0.86): las de suministro que consume el puesto avanzado
        /// (asignación diaria o gasto de combate), en el orden de sus líneas; para cualquier otro nudo, todas las de suministro.
        /// </summary>
        public static List<ItemId> LooseDemand(EconomyState economy, Outposts.OutpostState outposts, RouteNodeDefinition destination)
        {
            var items = new List<ItemId>();
            if (economy == null) return items;
            Outposts.Outpost outpost = destination != null && destination.Sector != null && outposts != null ? outposts.Of(destination.Sector) : null;
            if (outpost != null)
            {
                for (int i = 0; i < outpost.Lines.Count; i++)
                {
                    Outposts.OutpostUpkeepLine line = outpost.Lines[i];
                    if (economy.Catalog[line.Item].Category != ItemCategory.Supply) continue;
                    if (line.CatalogPerDay <= 0 && line.CombatPerDay <= 0) continue;
                    if (!items.Contains(line.Item)) items.Add(line.Item);
                }

                return items;
            }

            for (int i = 0; i < economy.Catalog.Count; i++)
            {
                if (economy.Catalog[i].Category == ItemCategory.Supply) items.Add(economy.Catalog.Require(economy.Catalog[i].Id));
            }

            return items;
        }

        /// <summary>
        /// Convoy de cajas sueltas (0.0.86, antes del muelle de expedición): hasta <paramref name="maxBoxes"/> cajas enteras de los artículos
        /// pedidos, repartidas por turno entre los que hay en existencias, más la carga suelta adicional si cabe; el vehículo más pequeño
        /// que lo lleve y, si no basta uno, los de más posiciones. Devuelve las cajas cargadas (0: nada que enviar o sin vehículo).
        /// </summary>
        public static int ComposeLoose(GameCatalog catalog, FleetState fleet, Stockpile stock, IReadOnlyList<ItemId> items, int maxBoxes, List<int> serials,
            List<ConvoyLoad> cargo, RouteNodeDefinition home = null, IReadOnlyList<ConvoyLoad> extras = null, IReadOnlyList<int> caps = null)
        {
            serials.Clear();
            cargo.Clear();
            if (catalog == null || fleet == null || stock == null || items == null || items.Count == 0 || maxBoxes <= 0) return 0;
            Work work = Scratch();
            List<FleetUnit> candidates = work.Candidates;
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                FleetUnit u = fleet.Units[i];
                if (u.Ready && u.StationedAt(home) && CarriesPacked(u.Definition)) candidates.Add(u);
            }

            if (candidates.Count == 0) return 0;
            candidates.Sort((a, b) => a.Definition.CargoSlots != b.Definition.CargoSlots ? b.Definition.CargoSlots.CompareTo(a.Definition.CargoSlots) : a.Serial.CompareTo(b.Serial));
            int[] available = Room(ref work.Available, items.Count);
            int total = 0;
            for (int i = 0; i < items.Count; i++)
            {
                available[i] = (int)Math.Max(0, Math.Floor(stock.Get(items[i]) + 1e-9));
                if (caps != null && i < caps.Count) available[i] = Math.Min(available[i], Math.Max(0, caps[i]));
                total += available[i];
            }

            List<ConvoyLoad> loose = work.Loose;
            if (extras != null)
            {
                for (int i = 0; i < extras.Count; i++)
                {
                    double amount = Math.Min(Math.Floor(extras[i].Amount + 1e-9), Math.Floor(stock.Get(extras[i].Item) + 1e-9));
                    if (amount >= 1) loose.Add(new ConvoyLoad(extras[i].Item, amount));
                }
            }

            List<FleetUnit> units = work.Units;
            for (int target = Math.Min(total, maxBoxes); target >= 1; target--)
            {
                int[] take = Zeroed(ref work.Take, items.Count);
                int picked = 0;
                while (picked < target)
                {
                    bool any = false;
                    for (int i = 0; i < items.Count && picked < target; i++)
                    {
                        if (take[i] >= available[i]) continue;
                        take[i]++;
                        picked++;
                        any = true;
                    }

                    if (!any) break;
                }

                for (int withLoose = loose.Count > 0 ? 1 : 0; withLoose >= 0; withLoose--)
                {
                    cargo.Clear();
                    for (int i = 0; i < items.Count; i++)
                    {
                        if (take[i] > 0) cargo.Add(new ConvoyLoad(items[i], take[i]));
                    }

                    if (withLoose == 1) AddAll(cargo, loose);
                    if (!Fit(catalog, candidates, units, cargo, true)) continue;
                    for (int i = 0; i < units.Count; i++) serials.Add(units[i].Serial);
                    return picked;
                }
            }

            cargo.Clear();
            return 0;
        }

        /// <summary>
        /// Vehículos para la carga: sin palés, el vehículo más pequeño que la lleve; con palés, los de
        /// más posiciones hasta que cabe, retirando después los que sobran (empezando por el último).
        /// </summary>
        private static bool Fit(GameCatalog catalog, List<FleetUnit> candidates, List<FleetUnit> units, List<ConvoyLoad> cargo, bool smallest)
        {
            units.Clear();
            if (smallest)
            {
                for (int i = candidates.Count - 1; i >= 0; i--)
                {
                    units.Clear();
                    units.Add(candidates[i]);
                    if (Fits(catalog, units, cargo)) return true;
                }

                units.Clear();
            }

            for (int i = 0; i < candidates.Count; i++)
            {
                units.Add(candidates[i]);
                if (Fits(catalog, units, cargo)) break;
            }

            if (!Fits(catalog, units, cargo)) return false;

            // Sobra un vehículo si sin él también cabe (empezando por el último añadido).
            for (int i = units.Count - 1; i >= 0 && units.Count > 1; i--)
            {
                FleetUnit removed = units[i];
                units.RemoveAt(i);
                if (!Fits(catalog, units, cargo)) units.Insert(i, removed);
            }

            return true;
        }

        /// <summary>
        /// Compone los vehículos de un convoy de manifiesto con la flota lista: si basta un vehículo,
        /// el menor que lo lleve todo; si no, cisternas primero si hay carga líquida y luego los de
        /// carga general de más a menos posiciones, añadiendo hasta que todo cabe y retirando después
        /// los que sobran (empezando por el último). Devuelve el reparto con toda la flota candidata
        /// si no cabe ni así (o null sin vehículos adecuados). Solo vehículos con su parque en
        /// <paramref name="home"/> (Base Central con null; 0.0.32).
        /// </summary>
        public static LoadPlan ComposeManifest(GameCatalog catalog, FleetState fleet, IReadOnlyList<ConvoyLoad> cargo, List<FleetUnit> units, RouteNodeDefinition home = null)
        {
            units.Clear();
            if (catalog == null || fleet == null || cargo == null || cargo.Count == 0) return null;
            bool liquid = false;
            for (int c = 0; c < cargo.Count; c++)
            {
                CargoDefinition rule = catalog.CargoOf(cargo[c].Item);
                if (rule != null && rule.Liquid) liquid = true;
            }

            var candidates = new List<FleetUnit>();
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                FleetUnit u = fleet.Units[i];
                if (!u.Ready || !u.StationedAt(home)) continue;
                if (CarriesPacked(u.Definition) || (liquid && CarriesBulk(u.Definition))) candidates.Add(u);
            }

            if (candidates.Count == 0) return null;
            candidates.Sort((a, b) =>
            {
                bool ta = CarriesBulk(a.Definition);
                bool tb = CarriesBulk(b.Definition);
                if (ta != tb) return ta ? -1 : 1;
                if (a.Definition.CargoSlots != b.Definition.CargoSlots) return b.Definition.CargoSlots.CompareTo(a.Definition.CargoSlots);
                if (Math.Abs(a.Definition.PayloadKg - b.Definition.PayloadKg) > 1e-9) return b.Definition.PayloadKg.CompareTo(a.Definition.PayloadKg);
                return a.Serial.CompareTo(b.Serial);
            });
            // Si basta un vehículo, el más pequeño que lo lleve todo.
            FleetUnit single = null;
            LoadPlan plan = null;
            for (int i = 0; i < candidates.Count; i++)
            {
                FleetUnit u = candidates[i];
                if (single != null && Capacity(u.Definition) >= Capacity(single.Definition)) continue;
                units.Clear();
                units.Add(u);
                LoadPlan one = Allocate(catalog, units, cargo);
                if (one.Shortfall == CargoShortfall.NotCargo || one.Shortfall == CargoShortfall.Fractional) return one;
                if (!one.Fits) continue;
                single = u;
                plan = one;
            }

            units.Clear();
            if (single != null)
            {
                units.Add(single);
                return plan;
            }

            for (int i = 0; i < candidates.Count; i++)
            {
                units.Add(candidates[i]);
                plan = Allocate(catalog, units, cargo);
                if (plan.Fits || plan.Shortfall == CargoShortfall.NotCargo || plan.Shortfall == CargoShortfall.Fractional) break;
            }

            if (!plan.Fits) return plan;
            for (int i = units.Count - 1; i >= 0 && units.Count > 1; i--)
            {
                FleetUnit removed = units[i];
                units.RemoveAt(i);
                LoadPlan without = Allocate(catalog, units, cargo);
                if (without.Fits) plan = without;
                else units.Insert(i, removed);
            }

            return plan;
        }

        /// <summary>Orden de tamaño de un vehículo para elegir el menor que basta: carga útil y posiciones.</summary>
        private static double Capacity(VehicleDefinition def) => def.PayloadKg * 1000 + def.CargoSlots;

        /// <summary>
        /// Compone un convoy de cisternas listas para llevar hasta <paramref name="liters"/> litros
        /// (limitados por las existencias y la capacidad de las cisternas). Devuelve los litros. Solo
        /// cisternas con su parque en <paramref name="home"/> (Base Central con null; 0.0.32).
        /// </summary>
        /// <summary>
        /// Litros enteros que <see cref="ComposeFuel"/> pediría para una cisterna de <c>b</c> litros, con <c>a</c> litros de
        /// reserva: <c>⌊mín(b, máx(0, hay − a))⌋</c> (0.0.93). Lo que se carga solo depende de lo disponible por esta
        /// cuenta, así que <c>ComposeFuel</c> con ella como disponible compone lo mismo, y un panel que la lee como
        /// vista de Base Central no recompone por cada litro que se gaste por encima de una cisterna.
        /// </summary>
        public static readonly StockView TankerLoad = (have, reserve, liters) => Math.Floor(Math.Min(liters, Math.Max(0, have - reserve)));

        public static double ComposeFuel(FleetState fleet, double available, ItemId fuel, double liters, List<int> serials, List<ConvoyLoad> cargo,
            RouteNodeDefinition home = null)
        {
            serials.Clear();
            cargo.Clear();
            if (fleet == null || liters <= 0 || available <= 0) return 0;
            double want = Math.Floor(Math.Min(liters, available));
            double room = 0;
            for (int i = 0; i < fleet.Units.Count && room < want; i++)
            {
                FleetUnit u = fleet.Units[i];
                if (!u.Ready || !u.StationedAt(home) || u.Definition.Cargo != CargoRestriction.LiquidOnly) continue;
                serials.Add(u.Serial);
                room += u.Definition.PayloadKg;
            }

            double load = Math.Floor(Math.Min(want, room));
            if (load <= 0)
            {
                serials.Clear();
                return 0;
            }

            cargo.Add(new ConvoyLoad(fuel, load));
            return load;
        }
    }
}
