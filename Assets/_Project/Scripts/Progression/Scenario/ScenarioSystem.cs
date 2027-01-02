using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Progression.Scenario
{
    /// <summary>
    /// ESCENARIO DE CAMPAÑA (0.0.95, Reporting, orden -10). Al inicializar abre la campaña con el escenario de la
    /// configuración. En su primer ciclo fija el escenario pendiente (el de referencia si el mando no eligió otro) y el
    /// Alto Mando transmite la orden de operaciones. Un archivo anterior a 0.0.95 se restaura con el de referencia, sin
    /// orden de operaciones.
    /// </summary>
    public sealed class ScenarioSystem : SimulationSystemBase, IRestoreFinalizer
    {
        public const string SystemId = "prog.scenario";

        private ScenarioState _state;

        public override string Id => SystemId;

        public override string DisplayName => "ALTO MANDO: ESCENARIO DE CAMPAÑA";

        public override SimulationPhase Phase => SimulationPhase.Reporting;

        public override int Order => -10;

        protected override string Callsign => ScenarioState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<ScenarioState>();
            _state.Begin(Context.Config.Scenario);
        }

        public void OnRestoreCompleted(RestoreContext context)
        {
            if (_state == null || !_state.Configured) return;
            if (!_state.Restored) _state.AdoptReference();
            else _state.Apply();
        }

        public override void Tick(in TickContext tick)
        {
            if (!_state.Configured || _state.Announced && _state.Underway) return;
            long now = tick.CampaignTime.TotalSeconds / 60;
            if (!_state.Underway) _state.Open(now);
            if (_state.Announced) return;
            _state.Announced = true;
            _state.Touch();
            Log.Immediate(LogChannel.Command, Callsign, _state.OrderText());
        }
    }

    /// <summary>
    /// Elige el escenario de una campaña recién abierta (0.0.95). Solo se admite con el escenario pendiente y antes del
    /// primer ciclo: la consola mantiene la campaña en pausa hasta que el mando confirma. Rehace las existencias iniciales
    /// de la Base Central con la fracción del escenario y aplica sus ajustes.
    /// </summary>
    public sealed class SelectScenarioCommand : ISimCommand
    {
        public SelectScenarioCommand(string scenarioId)
        {
            ScenarioId = scenarioId ?? string.Empty;
        }

        public string ScenarioId { get; }

        public string Name => "ELECCIÓN DE ESCENARIO DE CAMPAÑA";

        public ScenarioResult Result { get; private set; } = ScenarioResult.NotConfigured;

        public string Detail { get; private set; } = string.Empty;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ScenarioState s;
            if (!context.Services.TryGet(out s))
            {
                Detail = "SIN ESCENARIOS EN EL CATÁLOGO";
                return;
            }

            ScenarioDefinition scenario;
            string detail;
            Result = s.CanSelect(ScenarioId, out scenario, out detail);
            Detail = detail;
            if (Result != ScenarioResult.Ok)
            {
                context.Log.Routine(LogChannel.Command, ScenarioState.Callsign, "ELECCIÓN DE ESCENARIO DENEGADA: " + detail);
                return;
            }

            s.Select(scenario, tick.CampaignTime.TotalSeconds / 60);
            Detail = scenario.Name;
        }
    }
}
