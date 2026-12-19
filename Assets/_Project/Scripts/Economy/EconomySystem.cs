using System.Globalization;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using System.Text;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Items;

namespace Retaguardia.Economy
{
    /// <summary>
    /// Contabilidad económica: cierra cada segundo de simulación la ventana de flujos de
    /// todas las ubicaciones (tasas por segundo) y emite el parte diario de existencias al
    /// amanecer.
    /// </summary>
    public sealed class EconomySystem : SimulationSystemBase, IStateHashContributor, ISaveParticipant
    {
        public const string SystemId = "eco.ledger";
        public const string QuartermasterCallsign = "INTENDENCIA";

        private EconomyState _state;
        private DayPhase _lastPhase;
        private int _ticksInSecond;
        private long _appliedModifierRevision = -1;

        public override string Id => SystemId;

        public override string DisplayName => "CONTABILIDAD DE INTENDENCIA";

        public override SimulationPhase Phase => SimulationPhase.Reporting;

        protected override string Callsign => QuartermasterCallsign;

        public long DailyReports { get; private set; }

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<EconomyState>();
            _lastPhase = Context.Clock.CurrentPhase;
            RefreshCapacities();
        }

        /// <summary>Aplica cambios de modificadores de almacenamiento (mejoras, doctrina) a las capacidades.</summary>
        public void RefreshCapacities()
        {
            if (_appliedModifierRevision == Context.Modifiers.Revision)
            {
                return;
            }

            _appliedModifierRevision = Context.Modifiers.Revision;
            double wasted = _state.ApplyBaseCapacities(Context.Modifiers);
            if (wasted > 0)
            {
                Report(LogChannel.Logistics, Precedence.Priority,
                    "REDUCCIÓN DE CAPACIDAD EN BASE CENTRAL. EXCEDENTE PERDIDO: " + NumberFormatter.Format(wasted) + " UNIDADES");
            }
        }

        public override void Tick(in TickContext tick)
        {
            RefreshCapacities();
            _ticksInSecond++;
            if (_ticksInSecond >= Context.Clock.TicksPerSecond)
            {
                _ticksInSecond = 0;
                for (int i = 0; i < _state.Locations.Count; i++)
                {
                    _state.Locations[i].CloseFlowSecond();
                }
            }

            if (tick.DayPhase == DayPhase.Dawn && _lastPhase != DayPhase.Dawn)
            {
                PostDailyReport(tick);
            }

            _lastPhase = tick.DayPhase;
        }

        /// <summary>Texto del parte de existencias de la Base Central.</summary>
        public static string BuildStockReport(EconomyState state)
        {
            var sb = new StringBuilder("PARTE DE EXISTENCIAS BASE CENTRAL: ");
            ItemCatalog catalog = state.Catalog;
            bool first = true;
            for (int i = 0; i < catalog.DisplayOrder.Count; i++)
            {
                ItemId item = catalog.DisplayOrder[i];
                ItemDefinition def = catalog[item];
                if (!def.ShowInTopBar)
                {
                    continue;
                }

                if (!first) sb.Append("; ");
                first = false;
                sb.Append(def.Abbreviation).Append(' ')
                  .Append(NumberFormatter.Format(state.Base.Get(item)));
                if (def.Category != ItemCategory.Strategic)
                {
                    sb.Append('/').Append(NumberFormatter.Format(state.Base.Capacity(item)));
                }

                sb.Append(' ').Append(NumberFormatter.FormatRate(state.Base.Rate(item).Net));
            }

            return sb.ToString();
        }

        public string SaveKey => Id;

        public JsonObject CaptureState()
        {
            return new JsonObject()
                .Set("ticksInSecond", _ticksInSecond)
                .Set("lastPhase", (int)_lastPhase)
                .Set("dailyReports", DailyReports);
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            _ticksInSecond = state.GetInt("ticksInSecond") % System.Math.Max(1, Context.Clock.TicksPerSecond);
            int phase = state.GetInt("lastPhase");
            _lastPhase = System.Enum.IsDefined(typeof(DayPhase), phase) ? (DayPhase)phase : Context.Clock.CurrentPhase;
            DailyReports = state.GetLong("dailyReports");
        }

        public void WriteStateHash(StateHasher hasher)
        {
            // El estado de existencias (EconomyState) se incluye como servicio del contexto.
            hasher.Add(_ticksInSecond).Add((int)_lastPhase).Add(DailyReports);
        }

        private void PostDailyReport(in TickContext tick)
        {
            DailyReports++;
            Report(LogChannel.Logistics, Precedence.Routine, string.Format(CultureInfo.InvariantCulture,
                "D+{0}. {1}", tick.CampaignTime.Day, BuildStockReport(_state)));
        }
    }
}
