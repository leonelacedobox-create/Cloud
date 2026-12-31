using System;
using System.Collections.Generic;
using Retaguardia.Core;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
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

        // 0.0.86: cuando la firma cambia (la telemetría avanza cada minuto) los textos se componen aquí y solo se crea la
        // cadena del que dice otra cosa; los demás conservan la suya.
        private readonly TextComposer _text = new TextComposer();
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
            // Las cifras tal como se escriben (0.0.86). Antes se anotaba Math.Round, que va al par, y el "0" de los textos se
            // aleja de cero: con 244,5 L la firma decía 244 y el texto 245. El porcentaje del parque no se anotaba: con los
            // mismos litros redondeados podía pasar del 31 % al 30 % sin que el texto cambiara.
            Sig(TextComposer.Printed(crudePerHour, "0.0"));
            Sig(TextComposer.Printed(fuelPerHour, "0.0"));
            Sig(TextComposer.Printed(liters, "0"));
            Sig(TextComposer.Printed(cap, "0"));
            Sig(hasCrude ? TextComposer.Printed(stock.Get(crude), "0") : -1);
            Sig(hasCrude ? TextComposer.Printed(stock.Capacity(crude), "0") : -1);
            Sig(TextComposer.Printed(depot.Used, "0"));
            Sig(TextComposer.Printed(depot.Capacity, "0"));
            Sig(TextComposer.Printed(depot.Fill * 100, "F0"));
            Sig(telemetry != null ? telemetry.LastTick : -1);
            Sig(state.Revision);
            Sig(state.FleetReserve);
            Sig((int)state.Effective + (state.Auto ? 10 : 0) + (state.LowAutonomy ? 100 : 0) + (state.ReserveBreached ? 1000 : 0));
            Sig(PrintedHours(Active ? state.AutonomyHours : Autonomy(liters, grid.ProjectedFuelPerHour)));
            Sig(TextComposer.Printed(grid.ProjectedFuelPerHour, "0.0"));
            Sig(TextComposer.Printed(grid.FuelPerHour, "0.0"));
            Sig(grid.RationedLines + (grid.FuelOut ? 1000 : 0));
            Sig(Math.Floor(grid.RationSeconds / 6));
            Sig(recycling != null ? Math.Floor(recycling.NextRemesaIn / 6) + (recycling.Accepting ? 0 : 1e6) : -1);
            Sig((Unlocked(context, PowerGridState.GridUnlock) ? 1 : 0) + (Unlocked(context, RecyclingState.Unlock) ? 2 : 0));
            Sig(context.Modifiers.Factor(StatKeys.FleetFuel));
            Sig(TextComposer.Printed(state.Siphoned, "0"));
            double yield = state.PerimeterYield;
            Sig(TextComposer.Printed(yield * 100, "0") * 4 + (yield <= FuelState.PerimeterFloor ? 2 : yield < 1 ? 1 : 0));
            _signed = true;
            if (!_changed) return;

            DepotFill = depot.Fill;
            FuelFill = cap > 0 ? Math.Min(1, liters / cap) : 0;
            ReserveFill = cap > 0 ? Math.Min(1, state.FleetReserve / cap) : 0;
            TextComposer t = _text.Begin().Add("GASÓLEO ").Add(liters, "0").Add('/').Add(cap, "0").Add(" L");
            if (hasCrude) t.Add(" · CRUDO ").Add(stock.Get(crude), "0").Add('/').Add(stock.Capacity(crude), "0").Add(" L");
            t.Add(" · ").Add(depot.Definition.Name).Add(' ').Add(depot.Used, "0").Add('/').Add(depot.Capacity, "0").Add(" L (");
            StockText = NumberFormatter.AddPercent(t, depot.Fill).Add(')').Text(StockText);

            if (telemetry != null && telemetry.Samples >= 2)
            {
                double inflow = telemetry.InflowPerHour(fuel);
                double outflow = telemetry.OutflowPerHour(fuel);
                double ration = telemetry.CounterPerHour(ProductionCounters.RationLiters);
                double burned = telemetry.CounterPerHour(ProductionCounters.FuelBurned);
                double fleet = telemetry.CounterPerHour(ProductionCounters.FleetFuel);
                double net = inflow - outflow;
                Draining = net < -1e-6;
                BalanceText = _text.Begin().Add("ÚLTIMA HORA: ENTRADAS +").Add(inflow, "0.0").Add(" L/H (CUPO +").Add(ration, "0.0")
                    .Add(" · PRODUCCIÓN Y TRASVASE +").Add(Math.Max(0, inflow - ration), "0.0")
                    .Add(") · SALIDAS −").Add(outflow, "0.0").Add(" L/H (GRUPOS −").Add(Math.Min(burned, outflow), "0.0").Add(" · FLOTA −").Add(fleet, "0.0")
                    .Add(") · NETO ").Add(net >= 0 ? "+" : "−").Add(Math.Abs(net), "0.0").Add(" L/H").Text(BalanceText);
            }
            else
            {
                Draining = false;
                BalanceText = "ÚLTIMA HORA: SIN MUESTRAS";
            }

            FuelSystem.AddHours(_text.Begin().Add("AUTONOMÍA DE GRUPOS "), Active ? state.AutonomyHours : Autonomy(liters, grid.ProjectedFuelPerHour));
            if (Active) _text.Add(" SOBRE LA RESERVA");
            AutonomyText = _text.Add(" · CONSUMO SIN RACIONAR ").Add(grid.ProjectedFuelPerHour, "0.0").Add(" L/H · EN CURSO ").Add(grid.FuelPerHour, "0.0").Add(" L/H")
                .Text(AutonomyText);

            DutyRecord liaison = state.Of(DutyService.Ration);
            double perLiaison = liaison != null ? FuelState.LitersFor(liaison.Definition, context.Modifiers) : 0;
            if (Active)
            {
                _text.Begin().Add("RESERVA DE FLOTA ").Add(state.FleetReserve, "0").Add(" L");
                if (perLiaison > 0) _text.Add(" · ").Add(Math.Floor(state.FleetReserve / perLiaison + 1e-9), "0").Add(" SALIDAS DE ENLACE");
                if (state.ReserveBreached) _text.Add(" · COMPROMETIDA: GASÓLEO POR DEBAJO");
                ReserveText = _text.Text(ReserveText);
            }
            else
            {
                ReserveText = "FLOTA ABASTECIDA POR EL ALTO MANDO · SIN RESERVA PROPIA";
            }

            Regime = state.Effective;
            Auto = state.Auto;
            if (!Active)
            {
                RegimeText = "RÉGIMEN LIBRE · RACIONAMIENTO PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO";
            }
            else
            {
                _text.Begin().Add("RÉGIMEN ").Add(FuelState.Label(state.Effective)).Add(state.Auto ? " (AUTOMÁTICO)" : " (POR ORDEN)").Add(" · ").Add(FuelState.Scope(state.Effective));
                if (grid.RationedLines > 0) _text.Add(" · ").Add(grid.RationedLines).Add(grid.RationedLines == 1 ? " LÍNEA SIN GRUPOS" : " LÍNEAS SIN GRUPOS");
                RegimeText = _text.Text(RegimeText);
            }

            RefineryText = dieselLines == 0
                ? "SIN REFINERÍA DE DIÉSEL · CONSTRUIR EN LÍNEAS AUTOMÁTICAS"
                : _text.Begin().Add("REFINERÍA DE DIÉSEL: ").Add(dieselLines).Add(dieselLines == 1 ? " LÍNEA, " : " LÍNEAS, ").Add(dieselMachines).Add(dieselMachines == 1 ? " MÁQUINA" : " MÁQUINAS")
                    .Add(" · BOMBEO ").Add(crudePerHour, "0.0").Add(" L/H DE CRUDO · DESTILACIÓN ").Add(fuelPerHour, "0.0").Add(" L/H DE GASÓLEO").Text(RefineryText);

            double perimeter = state.PerimeterYield;
            PerimeterLow = perimeter < 0.5;
            PerimeterText = _text.Begin().Add("TRASVASE DEL PERÍMETRO: ").Add(state.Siphoned, "0").Add(" L RECUPERADOS · RENDIMIENTO ").Add(perimeter * 100, "0").Add(" %")
                .Add(perimeter <= FuelState.PerimeterFloor ? " · PERÍMETRO AGOTADO" : perimeter < 1 ? " · VEHÍCULOS AGOTÁNDOSE" : string.Empty).Text(PerimeterText);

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
                row.VehicleText = _text.Begin().Add(d.Definition.Vehicle.Name).Add(" · ").Add(d.Definition.DistanceKm, "0").Add(" KM · ").Add(need, "0.0").Add(" L POR SALIDA")
                    .Text(row.VehicleText);
                AddNext(_text.Begin(), context, d.Definition.Service, grid);
                if (!selfSupplied) _text.Add(" · GASÓLEO DEL ALTO MANDO");
                row.NextText = _text.Text(row.NextText);
                row.StatsText = _text.Begin().Add(d.Runs).Add(d.Runs == 1 ? " SALIDA" : " SALIDAS").Add(" · ").Add(d.Missed).Add(d.Missed == 1 ? " CANCELADA" : " CANCELADAS")
                    .Add(" · ").Add(d.Liters, "0.0").Add(" L").Text(row.StatsText);
                row.Alert = selfSupplied && (d.LastMissed || liters + 1e-9 < need);
                dutyAlert |= row.Alert;
            }

            if (_duties.Count > n) _duties.RemoveRange(n, _duties.Count - n);
            Alert = Active && (state.LowAutonomy || state.ReserveBreached || dutyAlert) || grid.FuelOut;
        }

        /// <summary>"PRÓXIMA SALIDA EN 0.4 H · TRAE EL CUPO DE GASÓLEO", o por qué no hay salidas (compuesto en 0.0.86).</summary>
        private static TextComposer AddNext(TextComposer into, SimulationContext context, DutyService service, PowerGridState grid)
        {
            switch (service)
            {
                case DutyService.Ration:
                    if (!Unlocked(context, PowerGridState.GridUnlock)) return into.Add("SIN CUPO ASIGNADO");
                    return AddH(into.Add("PRÓXIMA SALIDA EN "), PowerGridState.RationIntervalSeconds - grid.RationSeconds).Add(" · TRAE EL CUPO DE GASÓLEO");
                case DutyService.Casings:
                    RecyclingState recycling;
                    if (!context.Services.TryGet(out recycling) || !Unlocked(context, RecyclingState.Unlock)) return into.Add("PROGRAMA DE VAINAS NO AUTORIZADO");
                    if (!recycling.Accepting) return into.Add("REMESAS SUSPENDIDAS · SIN SALIDAS");
                    return AddH(into.Add("PRÓXIMA SALIDA EN "), recycling.NextRemesaIn).Add(" · TRAE LA REMESA DE VAINAS");
                default:
                    return into;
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

        /// <summary>Las horas tal como las escribe <see cref="FuelSystem.AddHours"/>: «SIN LÍMITE» o la décima.</summary>
        private static double PrintedHours(double hours) => double.IsPositiveInfinity(hours) || hours > 999 ? -1 : TextComposer.Printed(hours, "0.0");

        private static TextComposer AddH(TextComposer into, double minutes) => into.Add(Math.Max(0, minutes) / 60.0, "0.0").Add(" H");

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
