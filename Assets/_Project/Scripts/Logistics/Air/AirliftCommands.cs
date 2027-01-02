using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Orders;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Logistics.Air
{
    /// <summary>Resultado de una orden al puente aéreo.</summary>
    public enum AirliftResult
    {
        Invalid = 0,

        /// <summary>Centro de convoyes sin constituir o lanzamiento sin autorizar.</summary>
        Locked = 1,

        /// <summary>El destino no es un puesto avanzado.</summary>
        WrongNode = 2,

        /// <summary>El puesto no tiene zona de toma: solo admite lanzamiento.</summary>
        NoLanding = 3,

        /// <summary>Sin equipos de lanzamiento en Base Central.</summary>
        NoRigs = 4,

        /// <summary>Tope de vuelos simultáneos.</summary>
        TooMany = 5,

        /// <summary>Ningún helicóptero listo en el parque.</summary>
        NoAircraft = 6,

        /// <summary>El helicóptero indicado no está listo o no está en Base Central.</summary>
        NotReady = 7,

        /// <summary>El helicóptero no tiene autonomía para ida y vuelta con margen.</summary>
        NoRange = 8,

        /// <summary>El puesto tiene cubiertos los días de consumo del vuelo (o no le cabe nada).</summary>
        NoNeed = 9,

        /// <summary>Base Central no tiene lo que necesita el puesto.</summary>
        NoStock = 10,

        NoChange = 11,

        Done = 12,

        /// <summary>El puesto de destino se perdió con la caída de su sector (0.0.46).</summary>
        SectorLost = 13,

        /// <summary>Despegues suspendidos por el tiempo (0.0.81: temporal).</summary>
        Grounded = 14,
    }

    public static class AirliftResults
    {
        public static string Label(AirliftResult result)
        {
            switch (result)
            {
                case AirliftResult.Locked: return "PUENTE AÉREO SIN AUTORIZAR";
                case AirliftResult.WrongNode: return "DESTINO NO ADMITIDO";
                case AirliftResult.NoLanding: return "SIN ZONA DE TOMA";
                case AirliftResult.NoRigs: return "SIN EQUIPOS DE LANZAMIENTO";
                case AirliftResult.TooMany: return "TOPE DE " + AirliftState.MaxSorties + " VUELOS";
                case AirliftResult.NoAircraft: return "SIN HELICÓPTERO LISTO";
                case AirliftResult.NotReady: return "HELICÓPTERO NO LISTO";
                case AirliftResult.NoRange: return "AUTONOMÍA INSUFICIENTE";
                case AirliftResult.NoNeed: return "PUESTO CUBIERTO";
                case AirliftResult.NoStock: return "SIN EXISTENCIAS EN BASE CENTRAL";
                case AirliftResult.NoChange: return "SIN CAMBIOS";
                case AirliftResult.Done: return "CUMPLIDA";
                case AirliftResult.SectorLost: return "SECTOR CAÍDO";
                case AirliftResult.Grounded: return "VUELOS SUSPENDIDOS POR EL TIEMPO";
                default: return "ORDEN NO VÁLIDA";
            }
        }

        public static string ModeLabel(AirMode mode) => mode == AirMode.Drop ? "LANZAMIENTO" : "ATERRIZAJE";

        /// <summary>Fase de un vuelo para partes y paneles.</summary>
        public static string PhaseLabel(AirPhase phase)
        {
            switch (phase)
            {
                case AirPhase.Loading: return "CARGA EN BASE CENTRAL";
                case AirPhase.Outbound: return "VUELO DE IDA";
                case AirPhase.OverTarget: return "SOBRE EL PUESTO";
                default: return "REGRESO";
            }
        }

        public static string LandingLabel(LandingZone zone)
        {
            switch (zone)
            {
                case LandingZone.Helipad: return "HELIPUERTO";
                case LandingZone.Field: return "ZONA DE TOMA IMPROVISADA";
                default: return "SIN ZONA DE TOMA";
            }
        }

        public static string PolicyLabel(AirPolicy policy)
        {
            switch (policy)
            {
                case AirPolicy.Isolated: return "PUESTOS AISLADOS";
                case AirPolicy.Critical: return "AISLADOS Y EN RESERVA CRÍTICA";
                default: return "SOLO POR ORDEN";
            }
        }
    }

    /// <summary>
    /// Cálculo del puente aéreo (0.0.34), puro y determinista: carga según necesidad del puesto,
    /// exposición al fuego antiaéreo, precisión del lanzamiento, tiempos de vuelo y elección del
    /// helicóptero.
    /// </summary>
    public static class AirPlanner
    {
        /// <summary>
        /// Probabilidad de fuego antiaéreo sobre el puesto: amenaza de catálogo del sector por el
        /// factor de estadísticas, la mitad en lanzamiento, ×1.5 al aterrizar en zona improvisada,
        /// ×0.6 de noche y ×0.8 al alba o al anochecer.
        /// </summary>
        public static double Threat(SectorDefinition sector, AirMode mode, DayPhase phase, double factor)
        {
            if (sector == null) return 0;
            double p = sector.AirThreat * Math.Max(0, factor);
            if (mode == AirMode.Drop) p *= AirliftState.DropThreatFactor;
            else if (sector.Landing == LandingZone.Field) p *= AirliftState.FieldFactor;
            if (phase == DayPhase.Night) p *= AirliftState.NightThreatFactor;
            else if (phase == DayPhase.Dawn || phase == DayPhase.Dusk) p *= AirliftState.TwilightThreatFactor;
            return Math.Max(0, Math.Min(0.9, p));
        }

        /// <summary>Factor de amenaza vigente: riesgo logístico y fuego antiaéreo.</summary>
        public static double ThreatFactor(SimulationContext context, RouteNetworkState network)
            => Math.Max(0, (network != null ? network.RiskFactor : 1) * context.Modifiers.Factor(StatKeys.AirThreat));

        /// <summary>Detalle de la orden rechazada con los despegues suspendidos.</summary>
        public const string GroundedDetail = "DESPEGUES SUSPENDIDOS POR LA SECCIÓN METEOROLÓGICA";

        /// <summary>Despegues suspendidos por el tiempo (0.0.81): la estadística log.air.grounded suma algo positivo.</summary>
        public static bool Grounded(SimulationContext context) => context != null && context.Modifiers.AdditiveOf(StatKeys.AirGrounded) > 1e-9;

        /// <summary>Factor de dispersión de los lanzamientos por el tiempo (log.air.scatter, 0.0.81).</summary>
        public static double ScatterFactor(SimulationContext context) => context != null ? Math.Max(0, context.Modifiers.Factor(StatKeys.AirScatter)) : 1;

        /// <summary>Fracción de la carga lanzada que recupera la guarnición: dispersión doble de noche y −25 % bajo fuego.</summary>
        public static double Accuracy(SectorDefinition sector, DayPhase phase, bool hit) => Accuracy(sector, phase, hit, 1);

        /// <summary>Precisión con el factor de dispersión del tiempo sobre la carga perdida (0.0.81).</summary>
        public static double Accuracy(SectorDefinition sector, DayPhase phase, bool hit, double scatter)
        {
            if (sector == null) return 0;
            double miss = (1 - sector.DropAccuracy) * Math.Max(0, scatter);
            if (phase == DayPhase.Night) miss *= AirliftState.NightScatterFactor;
            double acc = 1 - miss - (hit ? AirliftState.HitScatter : 0);
            return Math.Max(0.05, Math.Min(1, acc));
        }

        /// <summary>Distancia en línea recta de Base Central al puesto.</summary>
        public static double DistanceKm(RouteNetworkState network, RouteNodeDefinition target)
            => network != null && network.Base != null && target != null ? network.Base.StraightKm(target) : 0;

        public static double FlightMinutes(VehicleDefinition aircraft, double km)
            => aircraft == null || aircraft.SpeedKmh <= 0 ? 0 : km / aircraft.SpeedKmh * 60;

        /// <summary>Minutos sobre el puesto: descarga en tierra (×1.5 en zona improvisada) o pasada de lanzamiento.</summary>
        public static double OverTargetMinutes(SectorDefinition sector, AirMode mode, double handling)
        {
            if (mode == AirMode.Drop) return AirliftState.DropMinutes;
            double minutes = Math.Max(AirliftState.LandMinutes, handling);
            if (sector != null && sector.Landing == LandingZone.Field) minutes *= AirliftState.FieldFactor;
            return Math.Ceiling(minutes - 1e-9);
        }

        /// <summary>Kilómetros de autonomía que exige un vuelo de ida y vuelta con margen.</summary>
        public static double RangeNeed(double distanceKm) => distanceKm * 2 * ConvoyState.RangeMargin;

        /// <summary>Helicóptero de carga general en el parque (no destacado).</summary>
        public static bool IsAircraft(FleetUnit unit) => unit != null && unit.Definition.Airborne && unit.Definition.Cargo == CargoRestriction.General;

        /// <summary>
        /// Helicóptero listo con autonomía para el vuelo: el indicado (<paramref name="serial"/> &gt; 0)
        /// o el primero del parque. Sin ninguno, <paramref name="detail"/> dice la situación del primero.
        /// </summary>
        public static AirliftResult PickAircraft(FleetState fleet, AirliftState air, int serial, double needKm, out FleetUnit unit, out string detail)
        {
            unit = null;
            detail = string.Empty;
            if (serial > 0)
            {
                FleetUnit u = fleet.Unit(serial);
                if (!IsAircraft(u)) return AirliftResult.Invalid;
                if (!u.Ready || u.Stationed)
                {
                    detail = UnitState(air, u);
                    return AirliftResult.NotReady;
                }

                if (u.RangeKm + 1e-9 < needKm)
                {
                    detail = u.Callsign + ": AUTONOMÍA " + ConvoySystem.Km(u.RangeKm) + " KM DE " + ConvoySystem.Km(needKm);
                    return AirliftResult.NoRange;
                }

                unit = u;
                return AirliftResult.Done;
            }

            FleetUnit first = null;
            FleetUnit shortRange = null;
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                FleetUnit u = fleet.Units[i];
                if (!IsAircraft(u)) continue;
                if (first == null) first = u;
                if (!u.Ready || u.Stationed) continue;
                if (u.RangeKm + 1e-9 < needKm)
                {
                    if (shortRange == null) shortRange = u;
                    continue;
                }

                unit = u;
                return AirliftResult.Done;
            }

            if (shortRange != null)
            {
                detail = shortRange.Callsign + ": AUTONOMÍA " + ConvoySystem.Km(shortRange.RangeKm) + " KM DE " + ConvoySystem.Km(needKm);
                return AirliftResult.NoRange;
            }

            detail = first == null ? "SIN HELICÓPTEROS EN EL PARQUE" : UnitState(air, first);
            return AirliftResult.NoAircraft;
        }

        /// <summary>Situación de un helicóptero: "HEL-01 EN VUELO 3", "HEL-01 REPOSTANDO (40 %)"…</summary>
        public static string UnitState(AirliftState air, FleetUnit u)
        {
            if (u == null) return string.Empty;
            if (u.Status == FleetUnitStatus.Assigned)
            {
                AirSortie s = air != null ? air.Of(u.Serial) : null;
                return u.Callsign + " EN " + (s != null ? s.Label : u.Assignment);
            }

            if (u.Status == FleetUnitStatus.Workshop) return u.Callsign + " EN TALLER";
            if (u.Unserviceable) return u.Callsign + " FUERA DE SERVICIO";
            if (u.Stationed) return u.Callsign + " DESTACADO EN " + u.Home.Callsign;
            if (!u.Ready) return u.Callsign + " REPOSTANDO (" + FleetSystem.Percent(u.FuelFraction) + ")";
            return u.Callsign + " LISTO";
        }

        /// <summary>
        /// Cantidad del artículo que va camino del puesto por el puente aéreo (los palés cuentan
        /// como las cajas en que se despaletizan).
        /// </summary>
        public static double Incoming(AirliftState air, DockState dock, RouteNodeDefinition target, ItemId item)
        {
            if (air == null) return 0;
            double n = 0;
            for (int i = 0; i < air.Sorties.Count; i++)
            {
                AirSortie s = air.Sorties[i];
                if (s.Target != target || !s.Inbound) continue;
                for (int k = 0; k < s.Cargo.Count; k++)
                {
                    ConvoyLoad line = s.Cargo[k];
                    if (line.Item == item)
                    {
                        n += line.Amount;
                        continue;
                    }

                    PalletRule rule = ConvoyPlanner.RuleOf(dock, line.Item);
                    if (rule != null && rule.Box == item) n += line.Amount * rule.BoxesPerPallet;
                }
            }

            return n;
        }

        /// <summary>Lo que va camino del puesto por tierra y por aire.</summary>
        public static double IncomingAll(ConvoyState convoys, AirliftState air, DockState dock, RouteNodeDefinition target, ItemId item)
            => (convoys != null ? RouteOrderSystem.Gauge.Incoming(convoys, dock, target, item) : 0) + Incoming(air, dock, target, item);

        /// <summary>Autonomía del puesto contando lo que va en camino por tierra y por aire (infinito sin consumo).</summary>
        public static double Cover(Outpost outpost, ConvoyState convoys, AirliftState air, DockState dock, double factor)
        {
            double min = double.PositiveInfinity;
            if (outpost == null || outpost.Node == null) return min;
            for (int i = 0; i < outpost.Lines.Count; i++)
            {
                OutpostUpkeepLine line = outpost.Lines[i];
                double rate = outpost.RateOf(line, factor);
                if (rate <= 1e-12) continue;
                min = Math.Min(min, (outpost.Stock.Get(line.Item) + IncomingAll(convoys, air, dock, outpost.Node, line.Item)) / rate);
            }

            return min;
        }

        /// <summary>Hay un convoy terrestre camino del puesto (cargando, en marcha o descargando).</summary>
        public static bool GroundInbound(ConvoyState convoys, RouteNodeDefinition target)
        {
            if (convoys == null) return false;
            for (int i = 0; i < convoys.Convoys.Count; i++)
            {
                Convoy c = convoys.Convoys[i];
                if (c.Target != target || c.Relocate) continue;
                if (c.Phase == ConvoyPhase.Loading || c.Phase == ConvoyPhase.Outbound || c.Phase == ConvoyPhase.Unloading) return true;
            }

            return false;
        }

        /// <summary>
        /// Carga según necesidad para un vuelo al puesto: cada artículo de su sostenimiento hasta
        /// <see cref="AirliftState.TargetDays"/> días de consumo (contando existencias y lo que va en
        /// camino, sin pasar de su capacidad), repartida posición a posición al artículo con menos
        /// días cubiertos. Las cajas van en palés del muelle si caben enteros y hace falta al menos
        /// medio palé; si no, sueltas. El gasóleo va en bidones por pasos de 100 L y nunca baja la
        /// reserva de Base Central. <paramref name="needed"/> dice si al puesto le falta algo.
        /// </summary>
        public static List<ConvoyLoad> Compose(GameCatalog catalog, DockState dock, ConvoyState convoys, AirliftState air, FleetState fleet, Stockpile origin,
            RouteNodeDefinition target, double factor, int maxPositions, double payloadKg, out bool needed, Outpost outpost = null)
        {
            needed = false;
            var result = new List<ConvoyLoad>();
            if (catalog == null || convoys == null || origin == null || target == null || target.Kind != RouteNodeKind.Outpost || target.Sector == null) return result;
            Stockpile post = convoys.Depot(target.Sector);
            if (post == null) return result;
            ItemCatalog items = catalog.Items;
            ItemBundle upkeep = target.Sector.Upkeep;
            // Con el puesto, sus líneas reales a su tasa (asignación o gasto de combate, la mayor; 0.0.45); sin él, el catálogo.
            int count = outpost != null ? outpost.Lines.Count : upkeep.Count;
            var lines = new List<AirLine>(count);
            for (int i = 0; i < count; i++)
            {
                ItemId item = outpost != null ? outpost.Lines[i].Item : upkeep[i].Item;
                double perDay = outpost != null ? outpost.RateOf(outpost.Lines[i], factor) : upkeep[i].Amount * Math.Max(0, factor);
                if (perDay <= 1e-12) continue;
                CargoDefinition packing = catalog.CargoOf(item);
                if (packing == null) continue;
                double have = post.Get(item) + IncomingAll(convoys, air, dock, target, item);
                double cap = post.Capacity(item);
                double step = packing.Liquid ? AirliftState.FuelStep : 1;
                // Objetivo de días de cobertura; un calibre de poco gasto conserva al menos una unidad en el depósito (0.0.45).
                double want = Math.Min(Math.Max(AirliftState.TargetDays * perDay, packing.Liquid ? 0 : 1), cap) - have;
                if (want < step - 1e-9) continue;
                needed = true;
                // El gasóleo del parque no baja la reserva de Base Central, y se lee por FuelSteps (0.0.95).
                bool reserved = packing.Liquid && fleet != null && fleet.HasFuelItem && item == fleet.FuelItem;
                var line = new AirLine
                {
                    Item = item,
                    PerDay = perDay,
                    Have = have,
                    Want = Math.Max(0, want),
                    Room = Math.Max(0, cap - have),
                    Packing = packing,
                    Rule = dock != null ? dock.RuleForBox(item) : null,
                    UnitKg = items[item].UnitMassKg + packing.TareKgPerUnit,
                    Available = reserved ? 0 : origin.Get(item),
                    Origin = reserved ? origin : null,
                };
                if (line.Rule != null)
                {
                    line.Pallets = origin.Get(line.Rule.Pallet);
                    line.PalletKg = items[line.Rule.Pallet].UnitMassKg;
                    CargoDefinition palletPacking = catalog.CargoOf(line.Rule.Pallet);
                    if (palletPacking == null) line.Rule = null;
                    else line.PalletKg += palletPacking.TareKgPerUnit;
                }

                lines.Add(line);
            }

            int freePositions = Math.Max(0, maxPositions);
            double freeKg = Math.Max(0, payloadKg);
            while (freePositions > 0)
            {
                AirLine best = null;
                double bestDays = double.PositiveInfinity;
                for (int i = 0; i < lines.Count; i++)
                {
                    AirLine line = lines[i];
                    if (line.Done) continue;
                    double days = (line.Have + line.Loaded) / line.PerDay;
                    if (best != null && days >= bestDays - 1e-12) continue;
                    best = line;
                    bestDays = days;
                }

                if (best == null) break;
                double kg = AddPosition(best, ref freeKg);
                if (kg < 0) best.Done = true;
                else freePositions--;
            }

            for (int i = 0; i < lines.Count; i++)
            {
                AirLine line = lines[i];
                if (line.LoadedPallets > 0) result.Add(new ConvoyLoad(line.Rule.Pallet, line.LoadedPallets));
                if (line.LoadedLoose > 1e-9) result.Add(new ConvoyLoad(line.Item, line.LoadedLoose));
            }

            result.Sort((a, b) => a.Item.Index.CompareTo(b.Item.Index));
            return result;
        }

        /// <summary>
        /// Litros del gasóleo de Base Central que lleva una posición: los <c>b</c> que pide, sin pasar de los bidones que
        /// quedan sobre la reserva con <c>a</c> litros ya cargados,
        /// <c>mín(b, ⌊(máx(0, hay − reserva) − a) / paso + 1e-9⌋ · paso)</c> (0.0.95). Es la cuenta que hacía la carga con
        /// lo disponible, así que compone lo mismo, y una vista previa que la lee no recompone mientras la carga no cambie.
        /// </summary>
        private static readonly StockView FuelSteps = (have, loaded, liters) =>
            Math.Min(liters, Math.Floor((Math.Max(0, have - AirliftState.BaseFuelReserve) - loaded) / AirliftState.FuelStep + 1e-9) * AirliftState.FuelStep);

        /// <summary>Añade una posición de carga a la línea; devuelve la masa añadida o −1 si no cabe nada más.</summary>
        private static double AddPosition(AirLine line, ref double freeKg)
        {
            double want = line.Want - line.Loaded;
            double room = line.Room - line.Loaded;
            if (line.Packing.Liquid)
            {
                double step = AirliftState.FuelStep;
                double liters = Math.Min(line.Packing.PerPosition, Math.Ceiling(want / step - 1e-9) * step);
                liters = Math.Min(liters, Math.Floor(room / step + 1e-9) * step);
                liters = line.Origin != null
                    ? line.Origin.View(line.Item, FuelSteps, line.LoadedLoose, liters)
                    : Math.Min(liters, Math.Floor((line.Available - line.LoadedLoose) / step + 1e-9) * step);
                liters = Math.Min(liters, line.UnitKg > 1e-12 ? Math.Floor(freeKg / line.UnitKg / step + 1e-9) * step : liters);
                if (liters < step - 1e-9) return -1;
                line.LoadedLoose += liters;
                line.Loaded += liters;
                freeKg -= liters * line.UnitKg;
                return liters * line.UnitKg;
            }

            if (want < 1 - 1e-9) return -1;
            PalletRule rule = line.Rule;
            if (rule != null && rule.BoxesPerPallet > 0)
            {
                double bpp = rule.BoxesPerPallet;
                // Medio palé de falta basta; sin cajas sueltas en Base Central, va el palé entero aunque falte menos (0.0.45: calibres de poco gasto).
                bool loose = line.Available - line.LoadedLoose >= 1 - 1e-9;
                if (line.Pallets - line.LoadedPallets >= 1 - 1e-9 && room + 1e-9 >= bpp && (want + 1e-9 >= bpp / 2 || !loose) && line.PalletKg <= freeKg + 1e-9)
                {
                    line.LoadedPallets += 1;
                    line.Loaded += bpp;
                    freeKg -= line.PalletKg;
                    return line.PalletKg;
                }
            }

            double n = Math.Min(line.Packing.PerPosition, Math.Ceiling(want - 1e-9));
            n = Math.Min(n, Math.Floor(room + 1e-9));
            n = Math.Min(n, Math.Floor(line.Available - line.LoadedLoose + 1e-9));
            if (line.UnitKg > 1e-12) n = Math.Min(n, Math.Floor(freeKg / line.UnitKg + 1e-9));
            if (n < 1) return -1;
            line.LoadedLoose += n;
            line.Loaded += n;
            freeKg -= n * line.UnitKg;
            return n * line.UnitKg;
        }

        /// <summary>"4 PALÉS 7.62MM, 600 L DE COMBUSTIBLE".</summary>
        public static string CargoText(GameCatalog catalog, IReadOnlyList<ConvoyLoad> loads)
        {
            if (loads == null || loads.Count == 0) return "SIN CARGA";
            var sb = new StringBuilder();
            for (int i = 0; i < loads.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(ConvoyPlanner.AmountText(catalog, loads[i].Item, loads[i].Amount));
            }

            return sb.ToString();
        }

        private sealed class AirLine
        {
            public ItemId Item;
            public double PerDay;
            public double Have;
            public double Want;
            public double Room;
            public CargoDefinition Packing;
            public PalletRule Rule;
            public double UnitKg;
            public double Available;

            /// <summary>Base Central, si la línea es el gasóleo del parque, que se lee por <see cref="FuelSteps"/> (0.0.95).</summary>
            public Stockpile Origin;

            public double Pallets;
            public double PalletKg;
            public double Loaded;
            public double LoadedPallets;
            public double LoadedLoose;
            public bool Done;
        }
    }

    /// <summary>Despacho de vuelos del puente aéreo (órdenes del mando y puente automático).</summary>
    public static class AirOps
    {
        /// <summary>El puente aéreo funciona: centro de convoyes en servicio y algún helicóptero de carga en catálogo.</summary>
        public static bool IsActive(SimulationContext context)
        {
            FleetState fleet;
            AirliftState air;
            return context.Services.TryGet(out fleet) && context.Services.TryGet(out air) && air.HasAircraftType && ConvoySystem.IsUnlocked(context, fleet);
        }

        public static bool DropUnlocked(SimulationContext context)
        {
            IUnlockQuery unlocks;
            return context.Services.TryGet(out unlocks) && unlocks.IsUnlocked(AirliftState.DropUnlock);
        }

        /// <summary>
        /// Despacha un vuelo al puesto: comprueba el modo (zona de toma o equipos de lanzamiento),
        /// el tope de vuelos, el helicóptero y su autonomía, compone la carga según necesidad con
        /// las existencias de Base Central, la retira y asigna el aparato.
        /// </summary>
        public static AirliftResult Launch(SimulationContext context, RouteNodeDefinition target, AirMode mode, int serial, string autoReason, out AirSortie sortie, out string detail)
        {
            sortie = null;
            detail = string.Empty;
            AirliftState air;
            FleetState fleet;
            ConvoyState convoys;
            EconomyState economy;
            RouteNetworkState network;
            if (!context.Services.TryGet(out air) || !context.Services.TryGet(out fleet) || !context.Services.TryGet(out convoys)
                || !context.Services.TryGet(out economy) || !context.Services.TryGet(out network))
            {
                return AirliftResult.Invalid;
            }

            if (!IsActive(context)) return AirliftResult.Locked;
            if (target == null) return AirliftResult.Invalid;
            if (target.Kind != RouteNodeKind.Outpost || target.Sector == null || convoys.Depot(target.Sector) == null) return AirliftResult.WrongNode;
            if (ConvoyNodes.Lost(context, target)) return AirliftResult.SectorLost;
            if (AirPlanner.Grounded(context))
            {
                detail = AirPlanner.GroundedDetail;
                return AirliftResult.Grounded;
            }

            SectorDefinition sector = target.Sector;
            if (mode == AirMode.Land && sector.Landing == LandingZone.None)
            {
                detail = "PUESTO " + sector.Callsign + " SIN ZONA DE TOMA: SOLO LANZAMIENTO";
                return AirliftResult.NoLanding;
            }

            if (mode == AirMode.Drop)
            {
                if (!DropUnlocked(context))
                {
                    detail = "LANZAMIENTO DE SUMINISTROS SIN AUTORIZAR";
                    return AirliftResult.Locked;
                }

                if (air.Rigs < 1) return AirliftResult.NoRigs;
            }

            if (air.Sorties.Count >= AirliftState.MaxSorties) return AirliftResult.TooMany;
            double km = AirPlanner.DistanceKm(network, target);
            double need = AirPlanner.RangeNeed(km);
            FleetUnit unit;
            AirliftResult pick = AirPlanner.PickAircraft(fleet, air, serial, need, out unit, out detail);
            if (pick != AirliftResult.Done) return pick;
            DockState dock;
            context.Services.TryGet(out dock);
            Stockpile origin = economy.Base;
            VehicleDefinition def = unit.Definition;
            int maxPositions = mode == AirMode.Drop ? Math.Min(def.CargoSlots, air.Rigs) : def.CargoSlots;
            bool needed;
            OutpostState outposts;
            context.Services.TryGet(out outposts);
            List<ConvoyLoad> loads = AirPlanner.Compose(air.Catalog, dock, convoys, air, fleet, origin, target, OutpostSystem.Factor(context), maxPositions, def.PayloadKg, out needed,
                outposts != null ? outposts.Of(sector) : null);
            if (loads.Count == 0)
            {
                detail = needed
                    ? "BASE CENTRAL SIN EXISTENCIAS DE LO QUE CONSUME EL PUESTO " + sector.Callsign
                    : "PUESTO " + sector.Callsign + " CUBIERTO PARA " + OutpostSystem.Days(AirliftState.TargetDays) + " CON LO QUE VA EN CAMINO";
                return needed ? AirliftResult.NoStock : AirliftResult.NoNeed;
            }

            var units = new List<FleetUnit>(1) { unit };
            LoadPlan plan = ConvoyPlanner.Allocate(air.Catalog, units, loads, true);
            if (!plan.Fits)
            {
                detail = ConvoyPlanner.ShortfallText(air.Catalog, plan, loads);
                return AirliftResult.Invalid;
            }

            for (int i = 0; i < loads.Count; i++)
            {
                if (!origin.Has(loads[i].Item, loads[i].Amount)) return AirliftResult.NoStock;
            }

            for (int i = 0; i < loads.Count; i++) origin.Remove(loads[i].Item, loads[i].Amount);
            sortie = air.Open(unit.Serial, target, mode, autoReason != null);
            fleet.TryAssign(unit, sortie.Label);
            sortie.Cargo.AddRange(loads);
            air.Custody.Load(loads);
            sortie.DistanceKm = km;
            sortie.LoadKg = plan.MassKg;
            sortie.Positions = plan.Positions;
            sortie.HandlingMinutes = AirPlanner.OverTargetMinutes(sector, mode, plan.HandlingMinutes);
            sortie.Phase = AirPhase.Loading;
            sortie.PhaseMinutes = AirliftState.FormMinutes + Math.Max(ConvoyState.MinHandlingMinutes, plan.HandlingMinutes);
            sortie.Threat = AirPlanner.Threat(sector, mode, network.Phase, AirPlanner.ThreatFactor(context, network));
            if (mode == AirMode.Drop)
            {
                sortie.Rigs = plan.Positions;
                air.Rigs = Math.Max(0, air.Rigs - plan.Positions);
            }

            air.TotalSorties++;
            air.PeriodSorties++;
            if (autoReason != null) air.AutoSorties++;
            air.Touch();
            context.Counters.Increment(LogisticsCounters.AirSorties);
            var sb = new StringBuilder();
            if (autoReason != null) sb.Append("PUENTE AÉREO AUTOMÁTICO (").Append(autoReason).Append("): ");
            sb.Append(sortie.Label).Append(" EN PREPARACIÓN PARA ").Append(sector.Name).Append(" (").Append(sector.Callsign).Append("): ").Append(unit.Callsign)
                .Append(" · ").Append(AirPlanner.CargoText(air.Catalog, loads)).Append(" · ");
            if (mode == AirMode.Drop) sb.Append("LANZAMIENTO EN PARACAÍDAS (").Append(sortie.Rigs).Append(sortie.Rigs == 1 ? " EQUIPO)" : " EQUIPOS)");
            else sb.Append("ATERRIZAJE EN ").Append(AirliftResults.LandingLabel(sector.Landing));
            sb.Append(" · ").Append(ConvoySystem.Km(km)).Append(" KM EN LÍNEA RECTA, ").Append(FleetSystem.Hours(AirPlanner.FlightMinutes(def, km)))
                .Append(" DE VUELO · FUEGO ANTIAÉREO ").Append(FleetSystem.Percent(sortie.Threat)).Append(" · DESPEGUE EN ").Append(FleetSystem.Hours(sortie.PhaseMinutes));
            context.Log.Routine(LogChannel.Logistics, AirliftState.Callsign, sb.ToString());
            return AirliftResult.Done;
        }

    }

    /// <summary>
    /// Ordena un vuelo del puente aéreo (0.0.34) al puesto avanzado: aterrizaje en su zona de toma o
    /// lanzamiento en paracaídas, con el helicóptero indicado o el primero listo y la carga que el
    /// puesto necesita para tres días.
    /// </summary>
    public sealed class LaunchAirliftCommand : ISimCommand
    {
        public LaunchAirliftCommand(string target, AirMode mode, int serial = 0)
        {
            Target = target;
            Mode = mode;
            Serial = serial;
        }

        /// <summary>Puesto: sector, nodo o indicativo.</summary>
        public string Target { get; }

        public AirMode Mode { get; }

        /// <summary>Helicóptero (0: el primero listo).</summary>
        public int Serial { get; }

        public string Name => "VUELO DEL PUENTE AÉREO";

        public AirliftResult Result { get; private set; }

        public string Detail { get; private set; } = string.Empty;

        /// <summary>Número del vuelo despachado (0 si se rechazó).</summary>
        public int Number { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            AirliftState air;
            if (!context.Services.TryGet(out air))
            {
                Result = AirliftResult.Invalid;
                return;
            }

            RouteNodeDefinition node = ConvoyNodes.Resolve(air.Catalog, Target, false);
            AirSortie sortie;
            string detail;
            Result = AirOps.Launch(context, node, Mode, Serial, null, out sortie, out detail);
            Detail = detail ?? string.Empty;
            Number = sortie != null ? sortie.Number : 0;
            if (Result != AirliftResult.Done && Result != AirliftResult.Invalid)
            {
                string place = node != null ? node.Callsign : Target;
                context.Log.Routine(LogChannel.Logistics, AirliftState.Callsign, "VUELO A " + place + " NO DESPACHADO: " + AirliftResults.Label(Result) + (Detail.Length > 0 ? " (" + Detail + ")" : string.Empty));
            }
        }
    }

    /// <summary>Fija la política del puente aéreo automático.</summary>
    public sealed class SetAirPolicyCommand : ISimCommand
    {
        public SetAirPolicyCommand(AirPolicy policy)
        {
            Policy = policy;
        }

        public AirPolicy Policy { get; }

        public string Name => "POLÍTICA DEL PUENTE AÉREO";

        public AirliftResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            AirliftState air;
            if (!context.Services.TryGet(out air) || Policy < AirPolicy.Off || Policy > AirPolicy.Critical)
            {
                Result = AirliftResult.Invalid;
                return;
            }

            if (!AirOps.IsActive(context))
            {
                Result = AirliftResult.Locked;
                return;
            }

            if (air.Policy == Policy)
            {
                Result = AirliftResult.NoChange;
                return;
            }

            air.Policy = Policy;
            for (int i = 0; i < air.Catalog.RouteNodes.Count; i++) air.SetAutoHold(air.Catalog.RouteNodes[i], string.Empty);
            air.Touch();
            Result = AirliftResult.Done;
            context.Log.Routine(LogChannel.Logistics, AirliftState.Callsign, "PUENTE AÉREO AUTOMÁTICO: " + AirliftResults.PolicyLabel(Policy)
                + (Policy == AirPolicy.Off ? string.Empty : Policy == AirPolicy.Isolated
                    ? ". VUELA A LOS PUESTOS AISLADOS POR TIERRA CON MENOS DE " + OutpostSystem.Days(AirliftState.AutoDays) + " DE AUTONOMÍA"
                    : ". VUELA A LOS PUESTOS AISLADOS CON MENOS DE " + OutpostSystem.Days(AirliftState.AutoDays) + " Y A LOS QUE BAJAN DE "
                      + OutpostSystem.Days(OutpostState.LowDays) + " SIN CONVOY EN CAMINO"));
        }
    }
}
