using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Fleet;

namespace Retaguardia.Logistics.Depots
{
    /// <summary>
    /// Intendencia avanzada (0.0.32). Con los depósitos avanzados autorizados, cada minuto de campaña:
    /// <list type="number">
    /// <item>avanza las obras ordenadas y pone en servicio cada depósito terminado;</item>
    /// <item>el surtidor de cada depósito operativo reposta a los vehículos destacados en él, primero
    /// los de depósito más bajo, con el gasóleo del propio depósito (el que no llega por tronco no se
    /// reposta) y con el caudal del depósito escalado por las mejoras del surtidor del parque;</item>
    /// <item>el armero del depósito completa la dotación de las escoltas destacadas con cajas del depósito;</item>
    /// <item>avisa una vez por depósito si falta gasóleo o munición y al reanudarse el servicio;</item>
    /// <item>cada 6 h emite el PARTE DE DEPÓSITOS AVANZADOS.</item>
    /// </list>
    /// Los troncos, el transbordo y los traslados de unidades los mueve el centro de convoyes.
    /// </summary>
    public sealed class DepotSystem : SimulationSystemBase
    {
        public const string SystemId = "log.depots";

        private DepotState _state;
        private FleetState _fleet;
        private ConvoyState _convoys;
        private readonly List<FleetUnit> _pending = new List<FleetUnit>(FleetState.MaxCapacity);

        public override string Id => SystemId;

        public override string DisplayName => "INTENDENCIA AVANZADA";

        public override SimulationPhase Phase => SimulationPhase.Logistics;

        public override int Order => 8;

        protected override string Callsign => DepotState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<DepotState>();
            _fleet = Context.Services.Get<FleetState>();
            Context.Services.TryGet(out _convoys);
        }

        /// <summary>Obras de depósitos avanzados autorizadas.</summary>
        public static bool IsUnlocked(SimulationContext context)
        {
            IUnlockQuery unlocks;
            return context.Services.TryGet(out unlocks) && unlocks.IsUnlocked(DepotState.Unlock);
        }

        /// <summary>La obra del depósito se puede ordenar: autorización general y la propia del depósito.</summary>
        public static bool Authorized(SimulationContext context, DepotDefinition definition)
        {
            if (definition == null || !IsUnlocked(context)) return false;
            if (string.IsNullOrEmpty(definition.Unlock)) return true;
            IUnlockQuery unlocks;
            return context.Services.TryGet(out unlocks) && unlocks.IsUnlocked(definition.Unlock);
        }

        public override void Tick(in TickContext tick)
        {
            if (!_state.HasDepots) return;
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!IsUnlocked(Context)) return;
            _state.Minute++;
            Works();
            if (_state.OperationalCount == 0) return;
            double pumpScale = Math.Max(0, _fleet.PumpRate / FleetState.BasePumpRate);
            for (int i = 0; i < _state.Depots.Count; i++)
            {
                ForwardDepot depot = _state.Depots[i];
                if (!depot.Operational) continue;
                Refuel(depot, depot.Definition.PumpRate * pumpScale);
                Rearm(depot);
            }

            if (_state.Minute % DepotState.ReportMinutes == 0) PeriodicReport();
        }

        private void Works()
        {
            for (int i = 0; i < _state.Depots.Count; i++)
            {
                ForwardDepot depot = _state.Depots[i];
                if (depot.Status != DepotStatus.Building) continue;
                depot.Remaining = Math.Max(0, depot.Remaining - 1);
                if (depot.Remaining > 1e-9) continue;
                depot.Status = DepotStatus.Operational;
                depot.Remaining = 0;
                depot.Since = _state.Minute;
                _state.TotalBuilt++;
                _state.Touch();
                Context.Counters.Increment(LogisticsCounters.DepotsBuilt);
                DepotDefinition def = depot.Definition;
                Report(LogChannel.Logistics, Precedence.Priority, depot.Name + " OPERATIVO EN " + depot.Callsign + " TRAS " + FleetSystem.Hours(depot.TotalMinutes)
                    + " DE OBRA. GUARNICIÓN " + def.Garrison + " VEHÍCULOS, SURTIDOR " + FleetSystem.L(def.PumpRate) + " L/MIN, "
                    + CapacityText(depot) + ". SIRVE A " + DepotState.ServedText(_state.Catalog, depot.Node)
                    + ". ABASTEZCA EL DEPÓSITO DESDE BASE CENTRAL Y DESTAQUE VEHÍCULOS");
            }
        }

        /// <summary>"72 PALÉS POR TIPO, 6000 L DE GASÓLEO": capacidad del depósito para la carga de convoy.</summary>
        public static string CapacityText(ForwardDepot depot)
        {
            ItemCatalog items = depot.Stock.Catalog;
            double pallets = 0;
            double fuel = 0;
            for (int i = 0; i < items.Count; i++)
            {
                ItemDefinition def = items[i];
                double cap = depot.Stock.Capacity(new ItemId(i));
                if (def.Category == ItemCategory.Cargo) pallets = Math.Max(pallets, cap);
                else if (def.Category == ItemCategory.Fuel) fuel = Math.Max(fuel, cap);
            }

            return Count(pallets) + " PALÉS POR TIPO, " + FleetSystem.L(fuel) + " L DE GASÓLEO";
        }

        /// <summary>El mismo texto que <see cref="CapacityText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.95).</summary>
        public static TextComposer AddCapacityText(TextComposer into, ForwardDepot depot)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            ItemCatalog items = depot.Stock.Catalog;
            double pallets = 0;
            double fuel = 0;
            for (int i = 0; i < items.Count; i++)
            {
                ItemDefinition def = items[i];
                double cap = depot.Stock.Capacity(new ItemId(i));
                if (def.Category == ItemCategory.Cargo) pallets = Math.Max(pallets, cap);
                else if (def.Category == ItemCategory.Fuel) fuel = Math.Max(fuel, cap);
            }

            return FleetSystem.AddL(AddCount(into, pallets).Add(" PALÉS POR TIPO, "), fuel).Add(" L DE GASÓLEO");
        }

        /// <summary>Surtidor del depósito: reposta a la guarnición con el gasóleo del depósito.</summary>
        private void Refuel(ForwardDepot depot, double budget)
        {
            depot.LastPumped = 0;
            depot.LastShort = 0;
            List<FleetUnit> pending = _pending;
            pending.Clear();
            for (int i = 0; i < _fleet.Units.Count; i++)
            {
                FleetUnit u = _fleet.Units[i];
                if (u.Refueling && u.Home == depot.Node) pending.Add(u);
            }

            if (pending.Count == 0 || !_fleet.HasFuelItem)
            {
                Resumed(depot);
                return;
            }

            FleetState.SortForRefuel(pending);
            Stockpile stock = depot.Stock;
            double pumped = 0;
            for (int i = 0; i < pending.Count && budget > 1e-9; i++)
            {
                FleetUnit u = pending[i];
                double want = Math.Min(u.FuelDeficit, budget);
                double got = stock.Remove(_fleet.FuelItem, want);
                u.Fuel = Math.Min(u.TankLiters, u.Fuel + got);
                budget -= got;
                pumped += got;
                if (got + 1e-9 < want) break;
            }

            depot.LastPumped = pumped;
            if (pumped > 0)
            {
                depot.FuelPumped += pumped;
                Context.Counters.Add(LogisticsCounters.DepotFuel, pumped);
            }

            double deficit = 0;
            int incomplete = 0;
            for (int i = 0; i < pending.Count; i++)
            {
                if (pending[i].FuelDeficit <= 1e-6) continue;
                deficit += pending[i].FuelDeficit;
                incomplete++;
            }

            if (budget <= 1e-9 || deficit <= 1e-6)
            {
                Resumed(depot);
                return;
            }

            depot.LastShort = Math.Min(budget, deficit);
            if (depot.DryAlerted) return;
            depot.DryAlerted = true;
            _state.Touch();
            Report(LogChannel.Logistics, Precedence.Priority, depot.Name + " (" + depot.Callsign + ") SIN GASÓLEO PARA LA GUARNICIÓN: " + incomplete
                + (incomplete == 1 ? " VEHÍCULO" : " VEHÍCULOS") + " CON DEPÓSITO INCOMPLETO, FALTAN " + FleetSystem.L(deficit)
                + " L. ENVÍE CISTERNAS DESDE BASE CENTRAL");
        }

        private void Resumed(ForwardDepot depot)
        {
            if (!depot.DryAlerted) return;
            depot.DryAlerted = false;
            _state.Touch();
            Report(LogChannel.Logistics, Precedence.Routine, "SE REANUDA EL REPOSTAJE DE LA GUARNICIÓN EN " + depot.Name + " (" + depot.Callsign + ")");
        }

        /// <summary>Armero del depósito: cajas enteras del depósito a las escoltas destacadas.</summary>
        private void Rearm(ForwardDepot depot)
        {
            Stockpile stock = depot.Stock;
            string shortText = null;
            for (int i = 0; i < _fleet.Units.Count; i++)
            {
                FleetUnit u = _fleet.Units[i];
                if (u.Definition.Escort == null || !u.Rearming || u.Home != depot.Node) continue;
                ItemId ammo = u.Definition.Escort.Ammo;
                double want = Math.Min(Math.Floor(u.AmmoDeficit + 1e-9), FleetState.RearmBoxesPerMinute);
                double take = Math.Min(want, Math.Floor(stock.Get(ammo) + 1e-9));
                if (take > 0)
                {
                    double got = stock.Remove(ammo, take);
                    u.Ammo = Math.Min(u.Loadout, u.Ammo + got);
                    _fleet.AmmoLoaded += got;
                    depot.AmmoLoaded += got;
                    Context.Counters.Add(LogisticsCounters.EscortRearmed, got);
                    _fleet.Touch();
                }

                if (take + 1e-9 < want && shortText == null)
                {
                    shortText = _state.Catalog.Items[ammo].Name + " PARA " + u.Callsign + " (" + Count(u.Ammo) + "/" + u.Loadout + ")";
                }
            }

            if (shortText != null && !depot.AmmoAlerted)
            {
                depot.AmmoAlerted = true;
                _state.Touch();
                Report(LogChannel.Logistics, Precedence.Priority, depot.Name + " (" + depot.Callsign + ") SIN MUNICIÓN PARA LAS ESCOLTAS DESTACADAS: FALTAN "
                    + shortText + ". ENVÍE CAJAS O PALÉS DEL CALIBRE DESDE BASE CENTRAL");
            }
            else if (shortText == null && depot.AmmoAlerted)
            {
                depot.AmmoAlerted = false;
                _state.Touch();
                Report(LogChannel.Logistics, Precedence.Routine, "SE REANUDA EL REARME DE LAS ESCOLTAS EN " + depot.Name + " (" + depot.Callsign + ")");
            }
        }

        private void PeriodicReport()
        {
            var sb = new StringBuilder("PARTE DE DEPÓSITOS AVANZADOS: ");
            bool alarm = false;
            bool first = true;
            for (int i = 0; i < _state.Depots.Count; i++)
            {
                ForwardDepot depot = _state.Depots[i];
                if (depot.Status == DepotStatus.Planned) continue;
                if (!first) sb.Append("; ");
                first = false;
                sb.Append(depot.Callsign).Append(' ');
                if (depot.Status == DepotStatus.Building)
                {
                    sb.Append("EN OBRA ").Append(FleetSystem.Percent(depot.Progress));
                    continue;
                }

                sb.Append(StockSummary(depot)).Append(", ").Append(_fleet.StationedCount(depot.Node)).Append('/').Append(depot.Definition.Garrison)
                    .Append(" DESTACADOS (").Append(ReadyAt(_fleet, depot.Node)).Append(" LISTOS)");
                if (depot.DryAlerted) sb.Append(", SIN GASÓLEO");
                if (depot.AmmoAlerted) sb.Append(", SIN MUNICIÓN DE ESCOLTA");
                alarm |= depot.DryAlerted || depot.AmmoAlerted;
            }

            if (first) return;
            if (_convoys != null)
            {
                int trunks = 0;
                for (int i = 0; i < _convoys.Convoys.Count; i++)
                {
                    Convoy c = _convoys.Convoys[i];
                    if (c.Transfer || c.Origin.Kind == RouteNodeKind.Depot) trunks++;
                }

                if (trunks > 0) sb.Append(". CONVOYES DE DEPÓSITO EN MARCHA: ").Append(trunks);
            }

            Report(LogChannel.Logistics, alarm ? Precedence.Priority : Precedence.Routine, sb.ToString());
        }

        /// <summary>"36 PALÉS, 40 CAJAS, 2400 L": existencias de carga de convoy del depósito.</summary>
        public static string StockSummary(ForwardDepot depot)
        {
            ItemCatalog items = depot.Stock.Catalog;
            double pallets = 0;
            double frames = 0;
            double boxes = 0;
            double fuel = 0;
            double parts = 0;
            for (int i = 0; i < items.Count; i++)
            {
                ItemDefinition def = items[i];
                double n = depot.Stock.Get(new ItemId(i));
                if (n <= 1e-9) continue;
                if (def.Category == ItemCategory.Cargo) pallets += n;
                else if (def.StorageClass == StorageClass.Dock) frames += n;
                else if (def.Category == ItemCategory.Supply) boxes += n;
                else if (def.Category == ItemCategory.Fuel) fuel += n;
                else if (def.Category == ItemCategory.Parts) parts += n;
            }

            var sb = new StringBuilder();
            if (pallets > 0) sb.Append(Count(pallets)).Append(pallets == 1 ? " PALÉ" : " PALÉS");
            if (boxes > 0) sb.Append(sb.Length > 0 ? ", " : string.Empty).Append(Count(boxes)).Append(" CAJAS");
            if (parts > 0) sb.Append(sb.Length > 0 ? ", " : string.Empty).Append(Count(parts)).Append(" LOTES DE REPUESTOS");
            sb.Append(sb.Length > 0 ? ", " : string.Empty).Append(FleetSystem.L(fuel)).Append(" L");
            if (frames > 0) sb.Append(", ").Append(Count(frames)).Append(frames == 1 ? " PALÉ VACÍO" : " PALÉS VACÍOS");
            return sb.ToString();
        }

        /// <summary>El mismo texto que <see cref="StockSummary"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.95).</summary>
        public static TextComposer AddStockSummary(TextComposer into, ForwardDepot depot)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            ItemCatalog items = depot.Stock.Catalog;
            double pallets = 0;
            double frames = 0;
            double boxes = 0;
            double fuel = 0;
            double parts = 0;
            for (int i = 0; i < items.Count; i++)
            {
                ItemDefinition def = items[i];
                double n = depot.Stock.Get(new ItemId(i));
                if (n <= 1e-9) continue;
                if (def.Category == ItemCategory.Cargo) pallets += n;
                else if (def.StorageClass == StorageClass.Dock) frames += n;
                else if (def.Category == ItemCategory.Supply) boxes += n;
                else if (def.Category == ItemCategory.Fuel) fuel += n;
                else if (def.Category == ItemCategory.Parts) parts += n;
            }

            int start = into.Length;
            if (pallets > 0) AddCount(into, pallets).Add(pallets == 1 ? " PALÉ" : " PALÉS");
            if (boxes > 0) AddCount(into.Add(into.Length > start ? ", " : string.Empty), boxes).Add(" CAJAS");
            if (parts > 0) AddCount(into.Add(into.Length > start ? ", " : string.Empty), parts).Add(" LOTES DE REPUESTOS");
            FleetSystem.AddL(into.Add(into.Length > start ? ", " : string.Empty), fuel).Add(" L");
            if (frames > 0) AddCount(into.Add(", "), frames).Add(frames == 1 ? " PALÉ VACÍO" : " PALÉS VACÍOS");
            return into;
        }

        /// <summary>
        /// Litros que un depósito avanzado no despacha en cisternas: el depósito completo de cada
        /// unidad de su guarnición, para que pueda repostar al volver (0.0.33).
        /// </summary>
        public static double GarrisonReserve(FleetState fleet, RouteNodeDefinition node)
        {
            if (fleet == null || node == null) return 0;
            double liters = 0;
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                if (fleet.Units[i].Stationed && fleet.Units[i].Home == node) liters += fleet.Units[i].TankLiters;
            }

            return liters;
        }

        /// <summary>Unidades listas con su parque en el nudo.</summary>
        public static int ReadyAt(FleetState fleet, RouteNodeDefinition node)
        {
            int n = 0;
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                if (fleet.Units[i].Ready && fleet.Units[i].StationedAt(node)) n++;
            }

            return n;
        }

        private static string Count(double n) => Math.Max(0, n).ToString("0", CultureInfo.InvariantCulture);

        private static TextComposer AddCount(TextComposer into, double n) => into.Add(Math.Max(0, n), "0");
    }
}
