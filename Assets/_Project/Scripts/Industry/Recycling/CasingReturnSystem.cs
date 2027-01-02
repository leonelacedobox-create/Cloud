using System;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Fuel;
using Retaguardia.Industry.Lines;
using Retaguardia.Core.Text;

namespace Retaguardia.Industry.Recycling
{
    /// <summary>
    /// Remesas de vainas servidas del frente (0.0.18). Con el programa autorizado, cada 8 h de
    /// campaña la intendencia del frente entrega en el patio de acopio las vainas recogidas por
    /// calibre; lo que no cabe se pierde. Si Base Central suspende la recepción, la remesa queda
    /// retenida en el frente y no se acumula.
    /// </summary>
    public sealed class CasingReturnSystem : SimulationSystemBase
    {
        public const string SystemId = "ind.recycling.return";

        public const string RecoveryCallsign = "OFICIAL DE RECUPERACIÓN";

        private readonly StringBuilder _text = new StringBuilder(160);
        private RecyclingState _state;
        private EconomyState _economy;
        private GameCatalog _catalog;

        public override string Id => SystemId;

        public override string DisplayName => "RECUPERACIÓN DE VAINAS";

        public override SimulationPhase Phase => SimulationPhase.Production;

        /// <summary>Antes de la red (5) y de las líneas (10): la remesa está en almacén en el mismo ciclo.</summary>
        public override int Order => 3;

        protected override string Callsign => RecoveryCallsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<RecyclingState>();
            _economy = Context.Services.Get<EconomyState>();
            _catalog = Context.Services.Get<GameCatalog>();
        }

        public override void Tick(in TickContext tick)
        {
            if (_state.SpentCount == 0 || !LineOrders.IsUnlocked(Context, RecyclingState.Unlock)) return;
            _state.RemesaSeconds += tick.DeltaSeconds;
            if (_state.RemesaSeconds + 1e-9 < RecyclingState.RemesaIntervalSeconds) return;
            _state.RemesaSeconds = Math.Max(0, _state.RemesaSeconds - RecyclingState.RemesaIntervalSeconds);
            if (!_state.Accepting)
            {
                _state.Withheld++;
                Context.Counters.Increment(ProductionCounters.RemesasWithheld);
                Context.Log.Routine(LogChannel.Logistics, RecoveryCallsign, "REMESA DE VAINAS SERVIDAS RETENIDA EN EL FRENTE POR ORDEN DE BASE CENTRAL");
                return;
            }

            // Desde 0.0.22 el camión de recogida sale con gasóleo del depósito propio.
            FuelState fuel;
            double trip;
            if (Context.Services.TryGet(out fuel) && !fuel.Dispatch(DutyService.Casings, Context, out trip))
            {
                _state.Withheld++;
                Context.Counters.Increment(ProductionCounters.RemesasWithheld);
                return;
            }

            Deliver();
        }

        private void Deliver()
        {
            double factor = Context.Modifiers.Factor(StatKeys.RecyclingReturn);
            double accepted = 0, lost = 0;
            _text.Clear();
            for (int i = 0; i < _state.SpentCount; i++)
            {
                double amount = _state.Planned(i, factor);
                if (amount <= 0)
                {
                    _state.Record(i, 0, 0);
                    continue;
                }

                ItemId item = _state.SpentItem(i);
                double got = ProductionDelivery.Deliver(Context, _economy, _catalog, SystemId, item, amount, false);
                double miss = Math.Max(0, amount - got);
                _state.Record(i, got, miss);
                accepted += got;
                lost += miss;
                if (_text.Length > 0) _text.Append(", ");
                _text.Append(Count(got)).Append(' ').Append(_economy.Catalog[item].Abbreviation);
            }

            _state.Remesas++;
            Context.Counters.Increment(ProductionCounters.Remesas);
            Context.Counters.Add(ProductionCounters.SpentReceived, accepted);
            if (lost > 1e-9) Context.Counters.Add(ProductionCounters.SpentLost, lost);
            string message = "REMESA DE VAINAS SERVIDAS DEL FRENTE RECIBIDA (N.º " + _state.Remesas + "): " + _text
                + (lost > 1e-9 ? ". " + Count(lost) + " PERDIDAS: PATIO DE ACOPIO LLENO" : string.Empty);
            if (lost > 1e-9) Context.Log.Priority(LogChannel.Logistics, RecoveryCallsign, message);
            else Context.Log.Routine(LogChannel.Logistics, RecoveryCallsign, message);
        }

        public static string Count(double amount) => Math.Floor(amount + 1e-9).ToString("0", CultureInfo.InvariantCulture);

        /// <summary>El mismo texto que <see cref="Count"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.93).</summary>
        public static TextComposer AddCount(TextComposer into, double amount) => into.Add(Math.Floor(amount + 1e-9), "0");
    }
}
