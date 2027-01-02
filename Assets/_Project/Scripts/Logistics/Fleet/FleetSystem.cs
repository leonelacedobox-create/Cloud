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

namespace Retaguardia.Logistics.Fleet
{
    /// <summary>
    /// Jefatura del parque móvil (0.0.27). Con el centro de control de rutas constituido, cada
    /// minuto de campaña:
    /// <list type="number">
    /// <item>recibe una sola vez la dotación inicial del catálogo, con los depósitos llenos;</item>
    /// <item>fija plazas, naves de preparación y caudal del surtidor (fleet.capacity, fleet.bays, fleet.pump);</item>
    /// <item>las naves montan las altas en cola por orden de llegada y dan de alta cada vehículo
    /// terminado con indicativo propio y depósito vacío;</item>
    /// <item>el surtidor reposta a las unidades del parque, primero las de depósito más bajo: del
    /// Alto Mando hasta la autorización de la refinería de diésel, después del depósito propio;</item>
    /// <item>el armero completa la dotación de munición de las escoltas con cajas de Base Central (0.0.31);</item>
    /// <item>las unidades destacadas en depósitos avanzados reponen allí (DepotSystem, 0.0.32);</item>
    /// <item>cada 6 h emite el PARTE DE FLOTA.</item>
    /// </list>
    /// </summary>
    public sealed class FleetSystem : SimulationSystemBase
    {
        public const string SystemId = "log.fleet";

        private FleetState _state;
        private EconomyState _economy;
        private readonly List<FleetUnit> _pending = new List<FleetUnit>(FleetState.MaxCapacity);

        public override string Id => SystemId;

        public override string DisplayName => "JEFATURA DEL PARQUE MÓVIL";

        public override SimulationPhase Phase => SimulationPhase.Logistics;

        public override int Order => 7;

        protected override string Callsign => FleetState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<FleetState>();
            _economy = Context.Services.Get<EconomyState>();
        }

        public static bool IsUnlocked(SimulationContext context) => Unlocked(context, FleetState.Unlock);

        /// <summary>El tipo se puede dar de alta: sin autorización propia o con ella concedida.</summary>
        public static bool Authorized(SimulationContext context, VehicleDefinition definition)
        {
            return definition != null && (string.IsNullOrEmpty(definition.Unlock) || Unlocked(context, definition.Unlock));
        }

        /// <summary>El parque reposta del depósito propio de Base Central.</summary>
        public static bool OwnFuel(SimulationContext context) => Unlocked(context, FleetState.OwnFuelUnlock);

        private static bool Unlocked(SimulationContext context, string id)
        {
            IUnlockQuery unlocks;
            return context.Services.TryGet(out unlocks) && unlocks.IsUnlocked(id);
        }

        public override void Tick(in TickContext tick)
        {
            if (!_state.HasFleet) return;
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!IsUnlocked(Context)) return;
            Conditions();
            if (!_state.Issued) Issue();
            if (_state.OwnFuel && !_state.TankerIssued) IssueTanker();
            _state.Minute++;
            Assembly();
            Refuel();
            Rearm();
            if (_state.Minute % FleetState.ReportMinutes == 0) PeriodicReport();
        }

        private void Conditions()
        {
            _state.Capacity = Math.Max(1, Math.Min(FleetState.MaxCapacity, (int)Math.Round(Context.Modifiers.Apply(StatKeys.FleetCapacity, FleetState.BaseCapacity))));
            _state.Bays = Math.Max(1, Math.Min(FleetState.MaxBays, (int)Math.Round(Context.Modifiers.Apply(StatKeys.FleetBays, FleetState.BaseBays))));
            _state.PumpRate = Math.Max(0, Context.Modifiers.Apply(StatKeys.FleetPump, FleetState.BasePumpRate));
            bool own = OwnFuel(Context) && _state.HasFuelItem;
            if (own == _state.OwnFuel) return;
            _state.OwnFuel = own;
            _state.Touch();
            if (own && _state.Issued)
            {
                double liters, capacity;
                _state.TankTotals(out liters, out capacity);
                Report(LogChannel.Logistics, Precedence.Priority, "EL ALTO MANDO DEJA DE ABASTECER AL PARQUE MÓVIL. REPOSTAJE DESDE EL DEPÓSITO DE BASE CENTRAL: "
                    + L(capacity - liters) + " L PENDIENTES EN DEPÓSITOS DE " + _state.Units.Count + " VEHÍCULOS");
            }
        }

        private void Issue()
        {
            _state.Issued = true;
            var sb = new StringBuilder("EL PARQUE MÓVIL RECIBE SU DOTACIÓN INICIAL: ");
            bool first = true;
            foreach (VehicleDefinition def in _state.Catalog.Vehicles)
            {
                if (def.Issue <= 0) continue;
                if (!first) sb.Append(", ");
                first = false;
                sb.Append(def.Issue).Append(" × ").Append(def.Name).Append(" (");
                for (int i = 0; i < def.Issue; i++)
                {
                    FleetUnit unit = _state.Commission(def, def.TankLiters, false);
                    if (i > 0) sb.Append(", ");
                    sb.Append(unit.Callsign);
                }

                sb.Append(')');
            }

            sb.Append(". DEPÓSITOS LLENOS. PLAZAS OCUPADAS ").Append(_state.Occupied).Append('/').Append(_state.Capacity);
            Report(LogChannel.Logistics, Precedence.Routine, sb.ToString());
        }

        /// <summary>
        /// Con el gasóleo propio el combustible de los puestos pasa a cargo de Base Central (0.0.40): si
        /// el parque no tiene cisterna, el Alto Mando entrega la primera (una sola vez, con plaza libre).
        /// </summary>
        private void IssueTanker()
        {
            VehicleDefinition tanker = null;
            for (int i = 0; i < _state.Catalog.Vehicles.Count; i++)
            {
                VehicleDefinition def = _state.Catalog.Vehicles[i];
                if (def.Cargo != CargoRestriction.LiquidOnly || def.Airborne || !Authorized(Context, def)) continue;
                tanker = def;
                break;
            }

            if (tanker == null) return;
            for (int i = 0; i < _state.Units.Count; i++)
            {
                VehicleDefinition d = _state.Units[i].Definition;
                if (d.Cargo != CargoRestriction.LiquidOnly || d.Airborne) continue;
                _state.TankerIssued = true;
                return;
            }

            for (int i = 0; i < _state.Queue.Count; i++)
            {
                if (_state.Queue[i].Definition != tanker) continue;
                _state.TankerIssued = true;
                return;
            }

            if (_state.Occupied >= _state.Capacity) return;
            _state.TankerIssued = true;
            FleetUnit unit = _state.Commission(tanker, tanker.TankLiters, false);
            _state.Touch();
            Report(LogChannel.Logistics, Precedence.Priority, "EL ALTO MANDO ENTREGA LA PRIMERA " + tanker.Name + " (" + unit.Callsign + ") PARA EL COMBUSTIBLE DE LOS PUESTOS AVANZADOS, "
                + "QUE PASA A CARGO DE BASE CENTRAL. DEPÓSITO LLENO. PLAZAS OCUPADAS " + _state.Occupied + "/" + _state.Capacity);
        }

        private void Assembly()
        {
            int bays = _state.Bays;
            for (int i = 0; i < _state.Queue.Count; i++)
            {
                FleetOrder order = _state.Queue[i];
                bool inBay = i < bays;
                if (inBay && !order.InBay && order.Waited)
                {
                    Report(LogChannel.Logistics, Precedence.Routine, "NAVE DE PREPARACIÓN LIBRE. COMIENZA EL MONTAJE DEL ALTA N.º " + order.Ticket + " ("
                        + order.Definition.Name + "): " + Hours(order.Remaining));
                }

                if (inBay != order.InBay) _state.Touch();
                order.InBay = inBay;
                if (!inBay)
                {
                    order.Waited = true;
                    continue;
                }

                order.Remaining = Math.Max(0, order.Remaining - 1);
            }

            for (int i = 0; i < _state.Queue.Count; i++)
            {
                FleetOrder order = _state.Queue[i];
                if (!order.InBay || order.Remaining > 1e-9) continue;
                _state.Dequeue(order);
                i--;
                FleetUnit unit = _state.Commission(order.Definition, 0, true);
                Context.Counters.Increment(LogisticsCounters.FleetAcquired);
                Report(LogChannel.Logistics, Precedence.Routine, "ALTA EN EL PARQUE MÓVIL: " + order.Definition.Name + " " + unit.Callsign + " TRAS "
                    + Hours(order.TotalMinutes) + " DE PREPARACIÓN. PENDIENTE DE REPOSTAJE (" + L(unit.TankLiters) + " L). PLAZAS OCUPADAS "
                    + _state.Occupied + "/" + _state.Capacity);
            }
        }

        private void Refuel()
        {
            _state.LastPumped = 0;
            _state.LastShort = 0;
            List<FleetUnit> pending = _pending;
            pending.Clear();
            for (int i = 0; i < _state.Units.Count; i++)
            {
                FleetUnit u = _state.Units[i];
                if (u.Refueling && !u.Stationed) pending.Add(u);
            }

            if (pending.Count == 0)
            {
                RefuelResumed();
                return;
            }

            FleetState.SortForRefuel(pending);
            double budget = _state.PumpRate;
            Stockpile stock = _economy.Base;
            bool own = _state.OwnFuel;
            double pumped = 0;
            for (int i = 0; i < pending.Count && budget > 1e-9; i++)
            {
                FleetUnit u = pending[i];
                double want = Math.Min(u.FuelDeficit, budget);
                double got = own ? stock.Remove(_state.FuelItem, want) : want;
                u.Fuel = Math.Min(u.TankLiters, u.Fuel + got);
                budget -= got;
                pumped += got;
                if (got + 1e-9 < want) break;
            }

            _state.LastPumped = pumped;
            _state.PeriodFuel += pumped;
            if (own)
            {
                _state.FuelDrawn += pumped;
                if (pumped > 0) Context.Counters.Add(LogisticsCounters.FleetFuel, pumped);
            }
            else
            {
                _state.FuelSupplied += pumped;
            }

            double deficit = 0;
            for (int i = 0; i < pending.Count; i++) deficit += pending[i].FuelDeficit;
            bool dry = own && budget > 1e-9 && deficit > 1e-6;
            if (!dry)
            {
                RefuelResumed();
                return;
            }

            _state.LastShort = Math.Min(budget, deficit);
            if (_state.DryAlerted) return;
            _state.DryAlerted = true;
            _state.Touch();
            int incomplete = 0;
            for (int i = 0; i < pending.Count; i++)
            {
                if (pending[i].FuelDeficit > 1e-6) incomplete++;
            }

            Report(LogChannel.Logistics, Precedence.Priority, "DEPÓSITO DE BASE CENTRAL SIN GASÓLEO PARA EL PARQUE MÓVIL: " + incomplete
                + " VEHÍCULOS CON DEPÓSITO INCOMPLETO, FALTAN " + L(deficit) + " L. " + _state.ReadyCount + " LISTOS PARA SALIR");
        }

        private void RefuelResumed()
        {
            if (!_state.DryAlerted) return;
            _state.DryAlerted = false;
            _state.Touch();
            Report(LogChannel.Logistics, Precedence.Routine, "SE REANUDA EL REPOSTAJE DEL PARQUE MÓVIL");
        }

        /// <summary>
        /// Dotaciones de escolta (0.0.31): cada unidad del parque con armamento embarca cajas enteras
        /// de su calibre desde Base Central hasta completar su dotación. Avisa una vez si faltan.
        /// </summary>
        private void Rearm()
        {
            Stockpile stock = _economy.Base;
            // Primera escolta a la que no llega la munición: el aviso se da una vez, y su texto solo
            // se compone entonces (0.0.93). Cada unidad se rearma una vez por minuto, así que su
            // dotación al final del bucle es la de ese momento.
            FleetUnit shortUnit = null;
            for (int i = 0; i < _state.Units.Count; i++)
            {
                FleetUnit u = _state.Units[i];
                if (u.Definition.Escort == null || !u.Rearming || u.Stationed) continue;
                ItemId ammo = u.Definition.Escort.Ammo;
                double want = Math.Min(Math.Floor(u.AmmoDeficit + 1e-9), FleetState.RearmBoxesPerMinute);
                double have = Math.Floor(stock.Get(ammo) + 1e-9);
                double take = Math.Min(want, have);
                if (take > 0)
                {
                    double got = stock.Remove(ammo, take);
                    u.Ammo = Math.Min(u.Loadout, u.Ammo + got);
                    _state.AmmoLoaded += got;
                    Context.Counters.Add(LogisticsCounters.EscortRearmed, got);
                    _state.Touch();
                }

                if (take + 1e-9 < want && shortUnit == null) shortUnit = u;
            }

            bool short_ = shortUnit != null;

            if (short_ && !_state.AmmoAlerted)
            {
                _state.AmmoAlerted = true;
                _state.Touch();
                string shortText = _economy.Catalog[shortUnit.Definition.Escort.Ammo].Name + " PARA " + shortUnit.Callsign + " (" + Count(shortUnit.Ammo) + "/" + shortUnit.Loadout + ")";
                Report(LogChannel.Logistics, Precedence.Priority, "SIN MUNICIÓN EN BASE CENTRAL PARA COMPLETAR LAS DOTACIONES DE ESCOLTA: FALTAN " + shortText
                    + ". LA ESCOLTA NO SALE CON MENOS DE LA MITAD DE SU DOTACIÓN");
            }
            else if (!short_ && _state.AmmoAlerted)
            {
                _state.AmmoAlerted = false;
                _state.Touch();
                Report(LogChannel.Logistics, Precedence.Routine, "SE REANUDA EL REARME DE LAS ESCOLTAS DEL PARQUE MÓVIL");
            }
        }

        private static string Count(double n) => Math.Max(0, n).ToString("0", CultureInfo.InvariantCulture);

        private void PeriodicReport()
        {
            var sb = new StringBuilder("PARTE DE FLOTA: ");
            sb.Append(_state.Units.Count).Append(" VEHÍCULOS");
            Composition(sb, _state);
            int ready = _state.ReadyCount;
            int refueling = 0;
            for (int i = 0; i < _state.Units.Count; i++)
            {
                if (_state.Units[i].Refueling) refueling++;
            }

            sb.Append(", ").Append(ready).Append(" LISTOS, ").Append(refueling).Append(" REPOSTANDO, ")
                .Append(_state.Count(FleetUnitStatus.Assigned)).Append(" EN SERVICIO");
            int workshop = _state.Count(FleetUnitStatus.Workshop);
            if (workshop > 0) sb.Append(", ").Append(workshop).Append(" EN TALLER");
            int stationed = _state.StationedTotal;
            if (stationed > 0) sb.Append(", ").Append(stationed).Append(" DESTACADOS EN DEPÓSITOS AVANZADOS");
            if (_state.Queue.Count > 0)
            {
                FleetOrder next = _state.Queue[0];
                sb.Append(". ALTAS EN PREPARACIÓN: ").Append(_state.Queue.Count).Append(" (").Append(next.Definition.Name).Append(' ')
                    .Append(Percent(next.Progress)).Append(')');
            }

            if (_state.PeriodAcquired > 0) sb.Append(". ALTAS EN EL PERIODO: ").Append(_state.PeriodAcquired);
            double payload;
            int slots;
            _state.ReadyLift(out payload, out slots);
            sb.Append(". CAPACIDAD LISTA ").Append(Tonnes(payload)).Append(" / ").Append(slots).Append(" POSICIONES. PLAZAS ")
                .Append(_state.Occupied).Append('/').Append(_state.Capacity).Append(". REPOSTADO ").Append(L(_state.PeriodFuel)).Append(" L")
                .Append(_state.OwnFuel ? " DEL DEPÓSITO PROPIO" : " DEL ALTO MANDO");
            bool alarm = _state.DryAlerted || (ready == 0 && _state.Units.Count > 0);
            Report(LogChannel.Logistics, alarm ? Precedence.Priority : Precedence.Routine, sb.ToString());
            _state.PeriodFuel = 0;
            _state.PeriodAcquired = 0;
        }

        /// <summary>" (2 LIG, 1 TTE)": unidades por tipo en el orden del catálogo.</summary>
        public static void Composition(StringBuilder sb, FleetState state)
        {
            bool first = true;
            foreach (VehicleDefinition def in state.Catalog.Vehicles)
            {
                int n = state.Count(def);
                if (n == 0) continue;
                sb.Append(first ? " (" : ", ").Append(n).Append(' ').Append(def.Code);
                first = false;
            }

            if (!first) sb.Append(')');
        }

        /// <summary>Lo mismo que <see cref="Composition"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.93).</summary>
        public static TextComposer AddComposition(TextComposer into, FleetState state)
        {
            bool first = true;
            foreach (VehicleDefinition def in state.Catalog.Vehicles)
            {
                int n = state.Count(def);
                if (n == 0) continue;
                into.Add(first ? " (" : ", ").Add(n).Add(' ').Add(def.Code);
                first = false;
            }

            return first ? into : into.Add(')');
        }

        /// <summary>"12 H" / "3 H 20 MIN" a partir de minutos.</summary>
        public static string Hours(double minutes)
        {
            long total = (long)Math.Ceiling(Math.Max(0, minutes) - 1e-9);
            long h = total / 60;
            long m = total % 60;
            if (h == 0) return m + " MIN";
            return m == 0 ? h + " H" : h + " H " + m + " MIN";
        }

        public static string L(double liters) => Math.Max(0, liters).ToString("0", CultureInfo.InvariantCulture);

        /// <summary>El mismo texto que <see cref="Hours"/>, compuesto sin crear cadenas (0.0.93).</summary>
        public static TextComposer AddHours(TextComposer into, double minutes)
        {
            long total = (long)Math.Ceiling(Math.Max(0, minutes) - 1e-9);
            long h = total / 60;
            long m = total % 60;
            if (h == 0) return into.Add(m).Add(" MIN");
            return m == 0 ? into.Add(h).Add(" H") : into.Add(h).Add(" H ").Add(m).Add(" MIN");
        }

        /// <summary>El mismo texto que <see cref="L"/>, compuesto sin crear cadenas (0.0.93).</summary>
        public static TextComposer AddL(TextComposer into, double liters) => into.Add(Math.Max(0, liters), "0");

        public static string Percent(double fraction) => (Math.Max(0, Math.Min(1, fraction)) * 100).ToString("0", CultureInfo.InvariantCulture) + " %";

        /// <summary>El mismo texto que <see cref="Percent"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.93).</summary>
        public static TextComposer AddPercent(TextComposer into, double fraction) => into.Add(Math.Max(0, Math.Min(1, fraction)) * 100, "0").Add(" %");

        /// <summary>"6.6 T" / "800 KG".</summary>
        public static string Tonnes(double kg)
        {
            if (kg < 1000) return kg.ToString("0", CultureInfo.InvariantCulture) + " KG";
            return (kg / 1000).ToString("0.#", CultureInfo.InvariantCulture) + " T";
        }

        /// <summary>El mismo texto que <see cref="Tonnes"/>, compuesto sin crear cadenas (0.0.93).</summary>
        public static TextComposer AddTonnes(TextComposer into, double kg) => kg < 1000 ? into.Add(kg, "0").Add(" KG") : into.Add(kg / 1000, "0.#").Add(" T");
    }
}
