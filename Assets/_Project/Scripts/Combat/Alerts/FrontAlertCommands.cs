using System.Collections.Generic;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;

namespace Retaguardia.Combat.Alerts
{
    /// <summary>Resultado del acuse de recibo de alertas.</summary>
    public enum AlertAckResult
    {
        Pending = 0,
        Invalid,
        Locked,
        Already,
        Done,
    }

    /// <summary>
    /// Acuse de recibo del puesto de mando (0.0.53): de una alerta por su número o, con número 0, de todas
    /// las abiertas sin acuse. El acuse detiene la elevación y la repetición; no cierra la alerta.
    /// </summary>
    public sealed class AcknowledgeAlertCommand : ISimCommand
    {
        public const string Origin = "PUESTO DE MANDO";

        public AcknowledgeAlertCommand(int number)
        {
            Number = number;
        }

        /// <summary>Número de la alerta (0: todas las abiertas sin acuse).</summary>
        public int Number { get; }

        public string Name => "ACUSE DE RECIBO DE ALERTAS";

        public AlertAckResult Result { get; private set; }

        /// <summary>Alertas acusadas por esta orden.</summary>
        public int Count { get; private set; }

        public static string Label(AlertAckResult result)
        {
            switch (result)
            {
                case AlertAckResult.Done: return "ACUSE CURSADO";
                case AlertAckResult.Already: return "SIN ALERTAS PENDIENTES DE ACUSE";
                case AlertAckResult.Locked: return "OFICIAL DE GUARDIA SIN SERVICIO";
                default: return "ALERTA DESCONOCIDA";
            }
        }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            if (!context.Services.TryGet(out FrontAlertState state))
            {
                Result = AlertAckResult.Invalid;
                return;
            }

            if (!state.Active)
            {
                Result = AlertAckResult.Locked;
                return;
            }

            long now = state.Now;
            if (Number != 0)
            {
                FrontAlert a = state.Find(Number);
                if (a == null)
                {
                    Result = AlertAckResult.Invalid;
                    return;
                }

                if (a.Acknowledged)
                {
                    Result = AlertAckResult.Already;
                    return;
                }

                long wait = now - a.LastCall;
                state.Acknowledge(a, now);
                Count = 1;
                Result = AlertAckResult.Done;
                context.Log.Routine(LogChannel.Combat, Origin, "ACUSE DE RECIBO DE LA ALERTA " + a.Number + " (" + a.Title + ") A LOS " + FrontAlertState.Minutes(wait) + ".");
                return;
            }

            var numbers = new List<int>();
            for (int i = 0; i < state.Alerts.Count; i++)
            {
                FrontAlert a = state.Alerts[i];
                if (a.Acknowledged) continue;
                state.Acknowledge(a, now);
                numbers.Add(a.Number);
            }

            if (numbers.Count == 0)
            {
                Result = AlertAckResult.Already;
                return;
            }

            Count = numbers.Count;
            Result = AlertAckResult.Done;
            var sb = new StringBuilder("ACUSE DE RECIBO DE ");
            sb.Append(numbers.Count).Append(numbers.Count == 1 ? " ALERTA: " : " ALERTAS: ");
            for (int i = 0; i < numbers.Count; i++) sb.Append(i > 0 ? ", " : string.Empty).Append(numbers[i]);
            context.Log.Routine(LogChannel.Combat, Origin, sb.Append('.').ToString());
        }
    }
}
