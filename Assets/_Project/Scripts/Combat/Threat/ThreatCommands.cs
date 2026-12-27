using Retaguardia.Combat.Perimeter;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;

namespace Retaguardia.Combat.Threat
{
    /// <summary>
    /// Plan de alerta del perímetro (0.0.44): con un pico de actividad o una horda anunciados, el
    /// mando eleva el sector amenazado a la postura del plan al recibir el preaviso y la restituye al
    /// cesar la amenaza, salvo que se haya cambiado a mano entretanto.
    /// </summary>
    public sealed class SetAlertPlanCommand : ISimCommand
    {
        public SetAlertPlanCommand(AlertPlan plan)
        {
            Plan = plan;
        }

        public AlertPlan Plan { get; }

        public string Name => "PLAN DE ALERTA";

        public PerimeterResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ThreatState state;
            if (!context.Services.TryGet(out state) || Plan > AlertPlan.Maximum)
            {
                Result = PerimeterResult.Invalid;
                return;
            }

            if (!state.Perimeter.Active)
            {
                Result = PerimeterResult.Locked;
                return;
            }

            if (state.Plan == Plan)
            {
                Result = PerimeterResult.NoChange;
                return;
            }

            state.Plan = Plan;
            state.Perimeter.Touch();
            context.Log.Routine(LogChannel.Combat, PerimeterState.Callsign, Plan == AlertPlan.Off
                ? "PLAN DE ALERTA SUSPENDIDO: LOS SECTORES AMENAZADOS CONSERVAN SU POSTURA."
                : "PLAN DE ALERTA EN VIGOR: ANTE UN PICO DE ACTIVIDAD O UNA HORDA ANUNCIADOS, EL SECTOR AMENAZADO PASA A " + ThreatState.Label(Plan) + " HASTA QUE CESE LA AMENAZA.");
            Result = PerimeterResult.Done;
        }
    }
}
