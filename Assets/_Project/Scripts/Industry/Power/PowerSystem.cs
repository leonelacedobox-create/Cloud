using System;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Fuel;
using Retaguardia.Industry.Lines;
using Retaguardia.Core.Text;

namespace Retaguardia.Industry.Power
{
    /// <summary>
    /// Red eléctrica de retaguardia. Antes que las líneas, en cada ciclo: suma la capacidad de la
    /// acometida y de los grupos con gasóleo, suma la demanda de las líneas con ciclo en curso,
    /// decide qué líneas quedan alimentadas (apagón de barras no prioritarias con el disyuntor
    /// abierto; deslastre por prioridad si el cuadro está instalado), abre el disyuntor si la
    /// sobrecarga se sostiene, quema gasóleo según la carga de los grupos y entrega el cupo.
    /// </summary>
    public sealed class PowerSystem : SimulationSystemBase
    {
        public const string SystemId = "ind.power.grid";

        public const string GridCallsign = "JEFE DE RED ELÉCTRICA";

        private PowerGridState _grid;
        private LineState _lines;
        private EconomyState _economy;
        private ItemId _fuel;
        private bool _hasFuel;
        private FuelState _fuelState;

        public override string Id => SystemId;

        public override string DisplayName => "RED ELÉCTRICA DE RETAGUARDIA";

        public override SimulationPhase Phase => SimulationPhase.Production;

        /// <summary>Antes de las líneas (10): la red decide qué líneas trabajan en este ciclo.</summary>
        public override int Order => 5;

        protected override string Callsign => GridCallsign;

        protected override void OnInitialize()
        {
            _grid = Context.Services.Get<PowerGridState>();
            _lines = Context.Services.Get<LineState>();
            _economy = Context.Services.Get<EconomyState>();
            _hasFuel = _economy.Catalog.TryGet(ItemKeys.Fuel, out _fuel);
            Context.Services.TryGet(out _fuelState);
        }

        public override void Tick(in TickContext tick)
        {
            double dt = tick.DeltaSeconds;
            Stockpile stock = _economy.Base;
            double floor = _fuelState != null ? _fuelState.GeneratorFloor(Context) : 0;
            _grid.FuelFloor = floor;
            bool fuelAvailable = _hasFuel && stock.Get(_fuel) > floor + 1e-9;
            _grid.SheddingInstalled = Context.Modifiers.Apply(StatKeys.PowerShedding, 0) >= 1 - 1e-9;

            double capacity = 0, fixedKw = 0, generatorKw = 0, enabledKw = 0, litersPerHourAtFull = 0;
            bool anyGenerator = false;
            for (int i = 0; i < _grid.Generators.Count; i++)
            {
                Generator g = _grid.Generators[i];
                g.OutputKw = 0;
                if (g.Fixed)
                {
                    GeneratorDefinition def = g.Definition;
                    bool restricted = def.HasRestriction && LineOrders.IsUnlocked(Context, def.RestrictedBy);
                    g.CapacityKw = restricted ? def.RestrictedKw : def.CapacityKw;
                    fixedKw += g.CapacityKw;
                    Restriction(g, restricted);
                    continue;
                }

                if (!g.Runnable) continue;
                anyGenerator = true;
                enabledKw += g.Definition.CapacityKw;
                litersPerHourAtFull += g.Definition.CapacityKw * g.Definition.FuelPerKwh * g.FuelFactor;
                if (fuelAvailable) generatorKw += g.Definition.CapacityKw;
            }

            capacity = fixedKw + generatorKw;
            FuelTransitions(anyGenerator, fuelAvailable, floor);
            Breaker(dt);

            double demand = 0, high = 0;
            for (int i = 0; i < _lines.Lines.Count; i++)
            {
                ProductionLine l = _lines.Lines[i];
                double load = l.LoadKw;
                demand += load;
                if (l.Priority == PowerPriority.High) high += load;
                l.Powered = true;
                l.Cut = PowerCut.None;
            }

            // Consumo sin racionar al reparto de la demanda (base de la autonomía) y racionamiento.
            double genWanted = enabledKw > 0 ? Math.Min(enabledKw, Math.Max(0, demand - fixedKw)) : 0;
            _grid.ProjectedFuelPerHour = genWanted > 0 ? genWanted / enabledKw * litersPerHourAtFull * Context.Modifiers.Factor(StatKeys.PowerFuel) : 0;
            int rationed = 0;
            FuelRegime regime = _fuelState != null ? _fuelState.Effective : FuelRegime.Free;
            if (regime != FuelRegime.Free && generatorKw > 0 && demand > fixedKw + 1e-9) demand = Ration(regime, demand, fixedKw, out rationed);
            _grid.RationedLines = rationed;
            _grid.RationRegime = regime;

            double served = demand;
            int shed = 0;
            if (_grid.Tripped)
            {
                served = Blackout(high, capacity);
            }
            else if (demand > capacity + 1e-9)
            {
                if (_grid.SheddingInstalled) served = Shed(demand, capacity, out shed);
                if (served > capacity + 1e-9)
                {
                    _grid.OverloadSeconds += dt;
                    if (_grid.OverloadSeconds + 1e-9 >= PowerGridState.TripGraceSeconds)
                    {
                        Trip(demand, capacity);
                        served = Blackout(high, capacity);
                        shed = 0;
                    }
                }
                else
                {
                    _grid.OverloadSeconds = 0;
                }
            }
            else
            {
                _grid.OverloadSeconds = 0;
            }

            ShedTransitions(shed, demand, capacity, dt);
            int unpowered = 0;
            for (int i = 0; i < _lines.Lines.Count; i++)
            {
                if (!_lines.Lines[i].Powered) unpowered++;
            }

            _grid.CapacityKw = capacity;
            _grid.FixedKw = fixedKw;
            _grid.DemandKw = demand;
            _grid.HighDemandKw = high;
            _grid.ShedLines = shed;
            _grid.UnpoweredLines = unpowered;
            _grid.ServedKw = Math.Min(served, capacity);
            Burn(_grid.ServedKw, fixedKw, generatorKw, dt, floor);
            Ration(dt);
        }

        /// <summary>Informa una vez cuando la subestación civil recorta (o restituye) la acometida.</summary>
        private void Restriction(Generator g, bool restricted)
        {
            if (restricted == _grid.CivilRestricted) return;
            _grid.CivilRestricted = restricted;
            if (restricted)
            {
                Context.Log.Priority(LogChannel.Industry, GridCallsign, "SUBESTACIÓN MUNICIPAL SATURADA: " + g.Definition.Name + " RESTRINGIDA A " + Kw(g.CapacityKw)
                    + ". LA DEMANDA RESTANTE DEBE CUBRIRSE CON GRUPOS ELECTRÓGENOS");
            }
            else
            {
                Context.Log.Routine(LogChannel.Industry, GridCallsign, g.Definition.Name + " RESTITUIDA A " + Kw(g.CapacityKw));
            }
        }

        private void FuelTransitions(bool anyGenerator, bool fuelAvailable, double floor)
        {
            if (anyGenerator && !fuelAvailable && !_grid.FuelOut)
            {
                _grid.FuelOut = true;
                Context.Log.Flash(LogChannel.Industry, GridCallsign, floor > 0 && _economy.Base.Get(_fuel) > 1e-9
                    ? "GRUPOS ELECTRÓGENOS PARADOS: GASÓLEO EN RESERVA DE FLOTA (" + Liters(floor) + "). LA RED QUEDA CON LA ACOMETIDA CIVIL"
                    : "GRUPOS ELECTRÓGENOS PARADOS: SIN GASÓLEO EN BASE CENTRAL. LA RED QUEDA CON LA ACOMETIDA CIVIL");
            }
            else if (fuelAvailable && _grid.FuelOut)
            {
                _grid.FuelOut = false;
                Context.Log.Priority(LogChannel.Industry, GridCallsign, "GASÓLEO REPUESTO. GRUPOS ELECTRÓGENOS EN SERVICIO");
            }
        }

        private void Breaker(double dt)
        {
            if (!_grid.Tripped) return;
            _grid.TripRemaining -= dt;
            if (_grid.TripRemaining > 1e-9) return;
            _grid.Tripped = false;
            _grid.TripRemaining = 0;
            _grid.OverloadSeconds = 0;
            Context.Log.Priority(LogChannel.Industry, GridCallsign, "DISYUNTOR GENERAL REARMADO. RED DE RETAGUARDIA RESTABLECIDA");
        }

        /// <summary>Con el disyuntor abierto solo la barra ALTA sigue en servicio, si la capacidad la sostiene.</summary>
        private double Blackout(double high, double capacity)
        {
            bool highFits = high <= capacity + 1e-9;
            for (int i = 0; i < _lines.Lines.Count; i++)
            {
                ProductionLine l = _lines.Lines[i];
                if (l.Priority == PowerPriority.High && highFits) continue;
                l.Powered = false;
                l.Cut = l.Priority == PowerPriority.High ? PowerCut.NoCapacity : PowerCut.Blackout;
            }

            return highFits ? high : 0;
        }

        /// <summary>
        /// Racionamiento (0.0.22): las líneas de las prioridades que el régimen deja sin grupos se
        /// desconectan (BAJA y, en MÍNIMO, NORMAL; de la última construida a la primera) hasta que
        /// lo que queda cabe en la acometida civil.
        /// </summary>
        private double Ration(FuelRegime regime, double demand, double fixedKw, out int rationed)
        {
            rationed = 0;
            int last = regime == FuelRegime.Minimum ? (int)PowerPriority.Normal : (int)PowerPriority.Low;
            for (int p = (int)PowerPriority.Low; p <= last && demand > fixedKw + 1e-9; p++)
            {
                for (int i = _lines.Lines.Count - 1; i >= 0 && demand > fixedKw + 1e-9; i--)
                {
                    ProductionLine l = _lines.Lines[i];
                    if ((int)l.Priority != p || !l.Powered) continue;
                    double load = l.LoadKw;
                    if (load <= 0) continue;
                    l.Powered = false;
                    l.Cut = PowerCut.Rationed;
                    demand -= load;
                    rationed++;
                }
            }

            return demand;
        }

        /// <summary>Desconecta primero BAJA y después NORMAL, de la última línea construida a la primera.</summary>
        private double Shed(double demand, double capacity, out int shed)
        {
            shed = 0;
            for (int p = (int)PowerPriority.Low; p <= (int)PowerPriority.Normal && demand > capacity + 1e-9; p++)
            {
                for (int i = _lines.Lines.Count - 1; i >= 0 && demand > capacity + 1e-9; i--)
                {
                    ProductionLine l = _lines.Lines[i];
                    if ((int)l.Priority != p) continue;
                    double load = l.LoadKw;
                    if (load <= 0) continue;
                    l.Powered = false;
                    l.Cut = PowerCut.Shed;
                    demand -= load;
                    shed++;
                }
            }

            return demand;
        }

        private void Trip(double demand, double capacity)
        {
            _grid.Tripped = true;
            _grid.TripRemaining = PowerGridState.BlackoutSeconds;
            _grid.OverloadSeconds = 0;
            _grid.Trips++;
            Context.Counters.Increment(ProductionCounters.PowerTrips);
            Context.Log.Flash(LogChannel.Industry, GridCallsign, "SOBRECARGA EN RED DE RETAGUARDIA: DEMANDA " + Kw(demand) + " SOBRE " + Kw(capacity)
                + ". DISYUNTOR GENERAL ABIERTO. APAGÓN DE " + PowerGridState.BlackoutSeconds.ToString("0", CultureInfo.InvariantCulture)
                + " MIN EN LÍNEAS SIN PRIORIDAD ALTA");
        }

        /// <summary>Informa al activarse el deslastre y cuando lleva unos minutos sin cortar.</summary>
        private void ShedTransitions(int shed, double demand, double capacity, double dt)
        {
            if (shed > 0)
            {
                _grid.ShedQuiet = 0;
                if (_grid.ShedActive) return;
                _grid.ShedActive = true;
                var sb = new StringBuilder();
                for (int i = 0; i < _lines.Lines.Count; i++)
                {
                    if (_lines.Lines[i].Cut != PowerCut.Shed) continue;
                    if (sb.Length > 0) sb.Append(", ");
                    sb.Append(_lines.Lines[i].Callsign);
                }

                Context.Log.Priority(LogChannel.Industry, GridCallsign, "DESLASTRE AUTOMÁTICO: DEMANDA " + Kw(demand) + " SOBRE " + Kw(capacity) + ". DESCONECTADAS: " + sb);
                return;
            }

            if (!_grid.ShedActive) return;
            _grid.ShedQuiet += dt;
            if (_grid.ShedQuiet + 1e-9 < PowerGridState.ShedQuietSeconds) return;
            _grid.ShedActive = false;
            _grid.ShedQuiet = 0;
            Context.Log.Routine(LogChannel.Industry, GridCallsign, "DESLASTRE CONCLUIDO: CARGA RESTABLECIDA EN TODAS LAS LÍNEAS");
        }

        /// <summary>La acometida cubre primero; el resto se reparte entre los grupos según su capacidad.</summary>
        private void Burn(double served, double fixedKw, double generatorKw, double dt, double floor)
        {
            double fixedServed = Math.Min(served, fixedKw);
            double genLoad = served - fixedServed;
            double hours = dt / 60.0;
            double factor = Context.Modifiers.Factor(StatKeys.PowerFuel);
            double burned = 0;
            for (int i = 0; i < _grid.Generators.Count; i++)
            {
                Generator g = _grid.Generators[i];
                if (g.Fixed)
                {
                    g.OutputKw = fixedKw > 0 ? fixedServed * g.CapacityKw / fixedKw : 0;
                }
                else if (g.Runnable && generatorKw > 0)
                {
                    g.OutputKw = genLoad * g.CapacityKw / generatorKw;
                }
                else
                {
                    continue;
                }

                g.EnergyKwh += g.OutputKw * hours;
                double liters = g.OutputKw * hours * g.Definition.FuelPerKwh * factor * g.FuelFactor;
                g.FuelUsed += liters;
                burned += liters;
            }

            _grid.FuelPerHour = dt > 0 ? burned / hours : 0;
            if (burned <= 0 || !_hasFuel) return;
            Stockpile stock = _economy.Base;
            stock.Remove(_fuel, Math.Min(burned, Math.Max(0, stock.Get(_fuel) - floor)));
            Context.Counters.Add(ProductionCounters.FuelBurned, burned);
        }

        private void Ration(double dt)
        {
            if (!_hasFuel || !LineOrders.IsUnlocked(Context, PowerGridState.GridUnlock)) return;
            _grid.RationSeconds += dt;
            if (_grid.RationSeconds + 1e-9 < PowerGridState.RationIntervalSeconds) return;
            _grid.RationSeconds = Math.Max(0, _grid.RationSeconds - PowerGridState.RationIntervalSeconds);
            // Desde 0.0.22 el cupo lo recoge la camioneta de enlace con gasóleo del depósito propio.
            double trip = 0;
            if (_fuelState != null && !_fuelState.Dispatch(DutyService.Ration, Context, out trip)) return;
            double liters = PowerGridState.RationLiters * Context.Modifiers.Factor(StatKeys.PowerRation) * (FuelState.IsActive(Context) ? FuelState.QuotaFactor : 1);
            double accepted = ProductionDelivery.Deliver(Context, _economy, null, "ration.fuel", _fuel, liters, false);
            Context.Counters.Increment(ProductionCounters.FuelRations);
            Context.Counters.Add(ProductionCounters.RationLiters, accepted);
            Context.Log.Routine(LogChannel.Logistics, GridCallsign, "CUPO DE GASÓLEO DEL ALTO MANDO RECIBIDO: " + Liters(accepted)
                + (trip > 0 ? " (ENLACE: " + Liters(trip) + ")" : string.Empty)
                + (liters - accepted > 1e-6 ? ". " + Liters(liters - accepted) + " PERDIDOS: TANQUES LLENOS" : string.Empty));
        }

        public static string Kw(double kw) => kw.ToString("0", CultureInfo.InvariantCulture) + " KW";

        /// <summary>El mismo texto que <see cref="Kw"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.90).</summary>
        public static TextComposer AddKw(TextComposer into, double kw) => into.Add(kw, "0").Add(" KW");

        private static string Liters(double l) => l.ToString("0.#", CultureInfo.InvariantCulture) + " L";
    }
}
