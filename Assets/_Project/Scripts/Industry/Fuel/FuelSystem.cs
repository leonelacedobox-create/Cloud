using System;
using System.Globalization;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Power;

namespace Retaguardia.Industry.Fuel
{
    /// <summary>
    /// Jefe de combustibles (0.0.22). Después de la red (5), con la demanda del ciclo ya conocida:
    /// calcula la autonomía de los grupos con el gasóleo por encima de la reserva de flota al
    /// consumo sin racionar, fija el régimen del ciclo siguiente (automático con histéresis o el
    /// ordenado) y avisa de autonomía baja y de reserva comprometida. Sin la autorización de la
    /// refinería de diésel el régimen queda LIBRE.
    /// </summary>
    public sealed class FuelSystem : SimulationSystemBase
    {
        public const string SystemId = "ind.fuel";

        private FuelState _state;
        private PowerGridState _grid;
        private EconomyState _economy;
        private ItemId _fuel;
        private bool _hasFuel;

        public override string Id => SystemId;

        public override string DisplayName => "COMBUSTIBLE Y RACIONAMIENTO";

        public override SimulationPhase Phase => SimulationPhase.Production;

        /// <summary>Tras la red (5), antes de plantas (8) y líneas (10).</summary>
        public override int Order => 6;

        protected override string Callsign => FuelState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<FuelState>();
            _grid = Context.Services.Get<PowerGridState>();
            _economy = Context.Services.Get<EconomyState>();
            _hasFuel = _economy.Catalog.TryGet(ItemKeys.Fuel, out _fuel);
        }

        public override void Tick(in TickContext tick)
        {
            if (!_hasFuel || !FuelState.IsActive(Context))
            {
                _state.AutonomyHours = double.PositiveInfinity;
                _state.SetEffective(FuelRegime.Free);
                return;
            }

            double stock = _economy.Base.Get(_fuel);
            double reserve = _state.FleetReserve;
            double perHour = _grid.ProjectedFuelPerHour;
            double autonomy = perHour > 1e-9 ? Math.Max(0, stock - reserve) / perHour : double.PositiveInfinity;
            _state.AutonomyHours = autonomy;

            FuelRegime next = _state.Auto ? Decide(_state.Effective, autonomy) : _state.Regime;
            if (next != _state.Effective)
            {
                FuelRegime before = _state.Effective;
                _state.SetEffective(next);
                if (_state.Auto)
                {
                    string text = "RACIONAMIENTO AUTOMÁTICO: RÉGIMEN " + FuelState.Label(next) + ". " + FuelState.Scope(next) + " (AUTONOMÍA "
                        + Hours(autonomy) + " AL CONSUMO SIN RACIONAR)";
                    if (next > before) Context.Log.Priority(LogChannel.Industry, FuelState.Callsign, text);
                    else Context.Log.Routine(LogChannel.Industry, FuelState.Callsign, text);
                }
            }

            if (!_state.LowAutonomy && autonomy < FuelState.LowAutonomyHours)
            {
                _state.LowAutonomy = true;
                _state.Touch();
                Context.Log.Priority(LogChannel.Industry, FuelState.Callsign, "AUTONOMÍA DE GRUPOS ELECTRÓGENOS: " + Hours(autonomy) + " CON "
                    + FuelState.Liters(Math.Max(0, stock - reserve)) + " DISPONIBLES SOBRE LA RESERVA DE FLOTA. CONSUMO "
                    + FuelState.Liters(perHour) + "/H");
            }
            else if (_state.LowAutonomy && autonomy > 2 * FuelState.LowAutonomyHours)
            {
                _state.LowAutonomy = false;
                _state.Touch();
            }

            if (!_state.ReserveBreached && reserve > 0 && stock + 1e-9 < reserve)
            {
                _state.ReserveBreached = true;
                _state.Touch();
                Context.Log.Priority(LogChannel.Logistics, FuelState.Callsign, "GASÓLEO POR DEBAJO DE LA RESERVA DE FLOTA: " + FuelState.Liters(stock) + " DE "
                    + FuelState.Liters(reserve) + ". GRUPOS ELECTRÓGENOS SIN SUMINISTRO");
            }
            else if (_state.ReserveBreached && stock + 1e-9 >= reserve)
            {
                _state.ReserveBreached = false;
                _state.Touch();
                Context.Log.Routine(LogChannel.Logistics, FuelState.Callsign, "RESERVA DE FLOTA RESTABLECIDA: " + FuelState.Liters(stock) + " EN EL PARQUE DE COMBUSTIBLES");
            }
        }

        /// <summary>Un escalón por ciclo, con histéresis entre la entrada y la salida de cada régimen.</summary>
        public static FuelRegime Decide(FuelRegime current, double autonomyHours)
        {
            switch (current)
            {
                case FuelRegime.Free:
                    return autonomyHours < FuelState.RationEnterHours ? FuelRegime.Rationed : FuelRegime.Free;
                case FuelRegime.Rationed:
                    if (autonomyHours < FuelState.MinimumEnterHours) return FuelRegime.Minimum;
                    return autonomyHours > FuelState.RationExitHours ? FuelRegime.Free : FuelRegime.Rationed;
                default:
                    return autonomyHours > FuelState.MinimumExitHours ? FuelRegime.Rationed : FuelRegime.Minimum;
            }
        }

        public static string Hours(double hours)
        {
            if (double.IsPositiveInfinity(hours) || hours > 999) return "SIN LÍMITE";
            return hours.ToString("0.0", CultureInfo.InvariantCulture) + " H";
        }

        /// <summary>El mismo texto que <see cref="Hours"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.82).</summary>
        public static TextComposer AddHours(TextComposer into, double hours)
        {
            if (double.IsPositiveInfinity(hours) || hours > 999) return into.Add("SIN LÍMITE");
            return into.Add(hours, "0.0").Add(" H");
        }
    }
}
