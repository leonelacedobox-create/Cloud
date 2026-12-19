using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Systems;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Storage;
using Retaguardia.Industry;
using Retaguardia.Industry.Fuel;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Power;
using Retaguardia.Industry.Recycling;
using Retaguardia.Industry.Telemetry;

namespace Retaguardia.Presentation
{
    /// <summary>Fila de un servicio del parque móvil.</summary>
    public sealed class DutyRow
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        /// <summary>"CAMIONETA 4X4 · 120 KM · 16.8 L POR SALIDA".</summary>
        public string VehicleText { get; internal set; }

        /// <summary>"PRÓXIMA SALIDA EN 3.2 H · TRAE EL CUPO DE GASÓLEO".</summary>
        public string NextText { get; internal set; }

        /// <summary>"12 SALIDAS · 1 CANCELADA · 201.6 L".</summary>
        public string StatsText { get; internal set; }

        /// <summary>Última salida cancelada o gasóleo insuficiente para la próxima.</summary>
        public bool Alert { get; internal set; }
    }

    /// <summary>
    /// COMBUSTIBLE Y RACIONAMIENTO (0.0.22) en la pestaña INDUSTRIA: parque de combustibles,
    /// balance de la última hora, autonomía de grupos, reserva de flota, régimen de los grupos,
    /// refinería de diésel y servicios del parque móvil.
    /// </summary>
    public sealed class FuelModel
    {
        private readonly List<DutyRow> _duties = new List<DutyRow>();
        private readonly double[] _signature = new double[32];
        private int _slot;
        private bool _signed;
        private bool _changed;

        public bool Visible { get; private set; }

        /// <summary>Racionamiento autorizado: reserva y régimen se pueden ordenar.</summary>
        public bool Active { get; private set; }

        /// <summary>"GASÓLEO 240/400 L · CRUDO 120/400 L · PARQUE 360/800 L (45%)".</summary>
        public string StockText { get; private set; } = string.Empty;

        /// <summary>Llenado del parque de combustibles (0–1).</summary>
        public double DepotFill { get; private set; }

        /// <summary>Gasóleo / capacidad de gasóleo (0–1).</summary>
        public double FuelFill { get; private set; }

        /// <summary>Reserva de flota / capacidad de gasóleo (0–1): marca sobre la barra.</summary>
        public double ReserveFill { get; private set; }

        /// <summary>"ÚLTIMA HORA: ENTRADAS +x L/H (CUPO +a · PRODUCCIÓN +b) · SALIDAS −y L/H (GRUPOS −c · FLOTA −d) · NETO ±z L/H".</summary>
        public string BalanceText { get; private set; } = string.Empty;

        /// <summary>Balance neto negativo en la última hora.</summary>
        public bool Draining { get; private set; }

        public string AutonomyText { get; private set; } = string.Empty;

        public string ReserveText { get; private set; } = string.Empty;

        public string RegimeText { get; private set; } = string.Empty;

        public FuelRegime Regime { get; private set; }

        public bool Auto { get; private set; }

        public string RefineryText { get; private set; } = string.Empty;

        /// <summary>"TRASVASE DEL PERÍMETRO: 640 L RECUPERADOS · RENDIMIENTO 95 %".</summary>
        public string PerimeterText { get; private set; } = string.Empty;

        /// <summary>El perímetro rinde por debajo del 50 %.</summary>
        public bool PerimeterLow { get; private set; }

        /// <summary>Autonomía baja, reserva comprometida, grupos sin gasóleo o servicio en riesgo.</summary>
        public bool Alert { get; private set; }

        public IReadOnlyList<DutyRow> Duties => _duties;

        public void Refresh(GameManager game)
        {
            FuelState state;
            EconomyState economy;
            PowerGridState grid;
            LineState lines;
            ItemId fuel;
            if (game == null || !game.Context.Services.TryGet(out state) || !game.Context.Services.TryGet(out economy)
                || !game.Context.Services.TryGet(out grid) || !game.Context.Services.TryGet(out lines) || !economy.Catalog.TryGet(ItemKeys.Fuel, out fuel))
            {
                Visible = false;
                _signed = false;
                return;
            }

            SimulationContext context = game.Context;
            Active = FuelState.IsActive(context);
            int dieselLines = 0, dieselMachines = 0;
            double crudePerHour = 0, fuelPerHour = 0;
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                ProductionLine l = lines.Lines[i];
                if (l.Definition.Station != RecipeStation.Distillery) continue;
                dieselLines++;
                dieselMachines += l.Machines;
                if (!l.Enabled) continue;
                RecipeDefinition r = l.Recipe;
                double cycle = l.EffectiveCycleSeconds;
                double cyclesPerHour = cycle > 0 && !double.IsInfinity(cycle) ? 60.0 / cycle * l.Machines : 0;
                for (int k = 0; k < r.Outputs.Count; k++)
                {
                    if (r.Outputs[k].Item == fuel) fuelPerHour += r.Outputs[k].Amount * l.YieldFactor * cyclesPerHour;
                    else if (economy.Catalog[r.Outputs[k].Item].Id == ItemKeys.Crude) crudePerHour += r.Outputs[k].Amount * l.YieldFactor * cyclesPerHour;
                }
            }

            Visible = Active || dieselLines > 0;
            if (!Visible)
            {
                _signed = false;
                return;
            }

            Stockpile stock = economy.Base;
            double liters = stock.Get(fuel);
            double cap = stock.Capacity(fuel);
            ItemId crude;
            bool hasCrude = economy.Catalog.TryGet(ItemKeys.Crude, out crude);
            Facility depot = stock.Layout.FacilityOf(fuel);
            ProductionTelemetry telemetry;
            context.Services.TryGet(out telemetry);
            RecyclingState recycling;
            context.Services.TryGet(out recycling);

            // Firma de lo que se ve: sin cambios, los textos se conservan y el refresco no asigna memoria.
            _changed = !_signed;
            _slot = 0;
            Sig(Active ? 1 : 0);
            Sig(dieselLines);
            Sig(dieselMachines);
            Sig(Math.Round(crudePerHour, 1));
            Sig(Math.Round(fuelPerHour, 1));
            Sig(Math.Round(liters));
            Sig(Math.Round(cap));
            Sig(hasCrude ? Math.Round(stock.Get(crude)) : -1);
            Sig(hasCrude ? Math.Round(stock.Capacity(crude)) : -1);
            Sig(Math.Round(depot.Used));
            Sig(Math.Round(depot.Capacity));
            Sig(telemetry != null ? telemetry.LastTick : -1);
            Sig(state.Revision);
            Sig(state.FleetReserve);
            Sig((int)state.Effective + (state.Auto ? 10 : 0) + (state.LowAutonomy ? 100 : 0) + (state.ReserveBreached ? 1000 : 0));
            Sig(Math.Round(state.AutonomyHours, 1));
            Sig(Math.Round(grid.ProjectedFuelPerHour, 1));
            Sig(Math.Round(grid.FuelPerHour, 1));
            Sig(grid.RationedLines + (grid.FuelOut ? 1000 : 0));
            Sig(Math.Floor(grid.RationSeconds / 6));
            Sig(recycling != null ? Math.Floor(recycling.NextRemesaIn / 6) + (recycling.Accepting ? 0 : 1e6) : -1);
            Sig((Unlocked(context, PowerGridState.GridUnlock) ? 1 : 0) + (Unlocked(context, RecyclingState.Unlock) ? 2 : 0));
            Sig(context.Modifiers.Factor(StatKeys.FleetFuel));
            Sig(Math.Round(state.Siphoned));
            _signed = true;
            if (!_changed) return;

            DepotFill = depot.Fill;
            FuelFill = cap > 0 ? Math.Min(1, liters / cap) : 0;
            ReserveFill = cap > 0 ? Math.Min(1, state.FleetReserve / cap) : 0;
            StockText = "GASÓLEO " + L0(liters) + "/" + L0(cap) + " L"
                + (hasCrude ? " · CRUDO " + L0(stock.Get(crude)) + "/" + L0(stock.Capacity(crude)) + " L" : string.Empty)
                + " · " + depot.Definition.Name + " " + L0(depot.Used) + "/" + L0(depot.Capacity) + " L (" + NumberFormatter.FormatPercent(depot.Fill) + ")";

            if (telemetry != null && telemetry.Samples >= 2)
            {
                double inflow = telemetry.InflowPerHour(fuel);
                double outflow = telemetry.OutflowPerHour(fuel);
                double ration = telemetry.CounterPerHour(ProductionCounters.RationLiters);
                double burned = telemetry.CounterPerHour(ProductionCounters.FuelBurned);
                double fleet = telemetry.CounterPerHour(ProductionCounters.FleetFuel);
                double net = inflow - outflow;
                Draining = net < -1e-6;
                BalanceText = "ÚLTIMA HORA: ENTRADAS +" + L1(inflow) + " L/H (CUPO +" + L1(ration) + " · PRODUCCIÓN Y TRASVASE +" + L1(Math.Max(0, inflow - ration))
                    + ") · SALIDAS −" + L1(outflow) + " L/H (GRUPOS −" + L1(Math.Min(burned, outflow)) + " · FLOTA −" + L1(fleet) + ") · NETO "
                    + (net >= 0 ? "+" : "−") + L1(Math.Abs(net)) + " L/H";
            }
            else
            {
                Draining = false;
                BalanceText = "ÚLTIMA HORA: SIN MUESTRAS";
            }

            AutonomyText = "AUTONOMÍA DE GRUPOS " + FuelSystem.Hours(Active ? state.AutonomyHours : Autonomy(liters, grid.ProjectedFuelPerHour))
                + (Active ? " SOBRE LA RESERVA" : string.Empty) + " · CONSUMO SIN RACIONAR " + L1(grid.ProjectedFuelPerHour) + " L/H · EN CURSO " + L1(grid.FuelPerHour) + " L/H";

            DutyRecord liaison = state.Of(DutyService.Ration);
            double perLiaison = liaison != null ? FuelState.LitersFor(liaison.Definition, context.Modifiers) : 0;
            ReserveText = Active
                ? "RESERVA DE FLOTA " + L0(state.FleetReserve) + " L" + (perLiaison > 0 ? " · " + L0(Math.Floor(state.FleetReserve / perLiaison + 1e-9)) + " SALIDAS DE ENLACE" : string.Empty)
                  + (state.ReserveBreached ? " · COMPROMETIDA: GASÓLEO POR DEBAJO" : string.Empty)
                : "FLOTA ABASTECIDA POR EL ALTO MANDO · SIN RESERVA PROPIA";

            Regime = state.Effective;
            Auto = state.Auto;
            RegimeText = !Active
                ? "RÉGIMEN LIBRE · RACIONAMIENTO PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO"
                : "RÉGIMEN " + FuelState.Label(state.Effective) + (state.Auto ? " (AUTOMÁTICO)" : " (POR ORDEN)") + " · " + FuelState.Scope(state.Effective)
                  + (grid.RationedLines > 0 ? " · " + grid.RationedLines + (grid.RationedLines == 1 ? " LÍNEA SIN GRUPOS" : " LÍNEAS SIN GRUPOS") : string.Empty);

            RefineryText = dieselLines == 0
                ? "SIN REFINERÍA DE DIÉSEL · CONSTRUIR EN LÍNEAS AUTOMÁTICAS"
                : "REFINERÍA DE DIÉSEL: " + dieselLines + (dieselLines == 1 ? " LÍNEA, " : " LÍNEAS, ") + dieselMachines + (dieselMachines == 1 ? " MÁQUINA" : " MÁQUINAS")
                  + " · BOMBEO " + L1(crudePerHour) + " L/H DE CRUDO · DESTILACIÓN " + L1(fuelPerHour) + " L/H DE GASÓLEO";

            double perimeter = state.PerimeterYield;
            PerimeterLow = perimeter < 0.5;
            PerimeterText = "TRASVASE DEL PERÍMETRO: " + L0(state.Siphoned) + " L RECUPERADOS · RENDIMIENTO " + L0(perimeter * 100) + " %"
                + (perimeter <= FuelState.PerimeterFloor ? " · PERÍMETRO AGOTADO" : perimeter < 1 ? " · VEHÍCULOS AGOTÁNDOSE" : string.Empty);

            bool dutyAlert = false;
            int n = 0;
            for (int i = 0; i < state.Duties.Count; i++)
            {
                DutyRecord d = state.Duties[i];
                if (n == _duties.Count) _duties.Add(new DutyRow());
                DutyRow row = _duties[n++];
                double need = FuelState.LitersFor(d.Definition, context.Modifiers);
                bool selfSupplied = Unlocked(context, d.Definition.RequiredUnlock);
                row.Id = d.Definition.Id;
                row.Name = d.Definition.Name;
                row.VehicleText = d.Definition.Vehicle.Name + " · " + L0(d.Definition.DistanceKm) + " KM · " + L1(need) + " L POR SALIDA";
                row.NextText = Next(context, d.Definition.Service, grid) + (selfSupplied ? string.Empty : " · GASÓLEO DEL ALTO MANDO");
                row.StatsText = d.Runs + (d.Runs == 1 ? " SALIDA" : " SALIDAS") + " · " + d.Missed + (d.Missed == 1 ? " CANCELADA" : " CANCELADAS") + " · " + L1(d.Liters) + " L";
                row.Alert = selfSupplied && (d.LastMissed || liters + 1e-9 < need);
                dutyAlert |= row.Alert;
            }

            if (_duties.Count > n) _duties.RemoveRange(n, _duties.Count - n);
            Alert = Active && (state.LowAutonomy || state.ReserveBreached || dutyAlert) || grid.FuelOut;
        }

        private static string Next(SimulationContext context, DutyService service, PowerGridState grid)
        {
            switch (service)
            {
                case DutyService.Ration:
                    if (!Unlocked(context, PowerGridState.GridUnlock)) return "SIN CUPO ASIGNADO";
                    return "PRÓXIMA SALIDA EN " + H(PowerGridState.RationIntervalSeconds - grid.RationSeconds) + " · TRAE EL CUPO DE GASÓLEO";
                case DutyService.Casings:
                    RecyclingState recycling;
                    if (!context.Services.TryGet(out recycling) || !Unlocked(context, RecyclingState.Unlock)) return "PROGRAMA DE VAINAS NO AUTORIZADO";
                    if (!recycling.Accepting) return "REMESAS SUSPENDIDAS · SIN SALIDAS";
                    return "PRÓXIMA SALIDA EN " + H(recycling.NextRemesaIn) + " · TRAE LA REMESA DE VAINAS";
                default:
                    return string.Empty;
            }
        }

        private void Sig(double value)
        {
            if (!_signature[_slot].Equals(value))
            {
                _signature[_slot] = value;
                _changed = true;
            }

            _slot++;
        }

        private static bool Unlocked(SimulationContext context, string unlock)
        {
            IUnlockQuery unlocks;
            return string.IsNullOrEmpty(unlock) || (context.Services.TryGet(out unlocks) && unlocks.IsUnlocked(unlock));
        }

        private static double Autonomy(double liters, double perHour) => perHour > 1e-9 ? liters / perHour : double.PositiveInfinity;

        private static string H(double minutes) => (Math.Max(0, minutes) / 60.0).ToString("0.0", CultureInfo.InvariantCulture) + " H";

        private static string L0(double v) => v.ToString("0", CultureInfo.InvariantCulture);

        private static string L1(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);

        /// <summary>Reserva de flota un paso (±20 L) arriba o abajo.</summary>
        public static SetFleetReserveCommand StepReserve(GameManager game, int direction)
        {
            FuelState state;
            if (game == null || game.State != GameState.Running || direction == 0 || !game.Context.Services.TryGet(out state)) return null;
            var cmd = new SetFleetReserveCommand(state.FleetReserve + Math.Sign(direction) * FuelState.ReserveStep);
            game.Enqueue(cmd);
            return cmd;
        }

        public static SetFuelRegimeCommand SetRegime(GameManager game, FuelRegime regime, bool auto)
        {
            if (game == null || game.State != GameState.Running) return null;
            var cmd = new SetFuelRegimeCommand(regime, auto);
            game.Enqueue(cmd);
            return cmd;
        }
    }
}
