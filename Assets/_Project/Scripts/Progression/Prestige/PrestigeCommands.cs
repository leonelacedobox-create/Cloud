using System.Globalization;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Progression.Prestige
{
    /// <summary>Etiquetas comunes de las órdenes de repliegue estratégico (0.0.60).</summary>
    public static class PrestigeCommands
    {
        public static string Describe(RegroupResult r)
        {
            switch (r)
            {
                case RegroupResult.Ok: return "CURSADA";
                case RegroupResult.NotReady: return "REPLIEGUE NO DISPONIBLE";
                case RegroupResult.TooEarly: return "JORNADAS INSUFICIENTES";
                case RegroupResult.LowValuation: return "VALORACIÓN INSUFICIENTE";
                case RegroupResult.AlreadyRequested: return "SOLICITUD YA CURSADA";
                case RegroupResult.NotRequested: return "SIN SOLICITUD EN CURSO";
                case RegroupResult.Expired: return "SOLICITUD CADUCADA";
                default: return "ORDEN NO VÁLIDA";
            }
        }

        /// <summary>Efecto de la bonificación en texto de parte: "CADENCIA DE LAS LÍNEAS +3 %".</summary>
        public static string Describe(StatModifier m)
        {
            string label;
            switch (m.Stat)
            {
                case StatKeys.IndustrySpeed: label = "CADENCIA DE LAS LÍNEAS"; break;
                case StatKeys.ManualSpeed: label = "TALLER MANUAL"; break;
                case StatKeys.ResearchSpeed: label = "ESTUDIO"; break;
                default: label = m.Stat.ToUpperInvariant(); break;
            }

            switch (m.Kind)
            {
                case ModifierKind.Percent:
                    return label + " " + (m.Value >= 0 ? "+" : string.Empty) + (m.Value * 100).ToString("0.#", CultureInfo.InvariantCulture) + " %";
                case ModifierKind.Multiply:
                    return label + " ×" + m.Value.ToString("0.###", CultureInfo.InvariantCulture);
                default:
                    return label + " " + (m.Value >= 0 ? "+" : string.Empty) + m.Value.ToString("0.##", CultureInfo.InvariantCulture);
            }
        }

        /// <summary>El mismo texto que <see cref="Describe(StatModifier)"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.91).</summary>
        public static TextComposer AddDescribe(TextComposer into, StatModifier m)
        {
            switch (m.Stat)
            {
                case StatKeys.IndustrySpeed: into.Add("CADENCIA DE LAS LÍNEAS"); break;
                case StatKeys.ManualSpeed: into.Add("TALLER MANUAL"); break;
                case StatKeys.ResearchSpeed: into.Add("ESTUDIO"); break;
                default: into.AddUpperInvariant(m.Stat); break;
            }

            switch (m.Kind)
            {
                case ModifierKind.Percent:
                    into.Add(' ');
                    if (m.Value >= 0) into.Add('+');
                    return into.Add(m.Value * 100, "0.#").Add(" %");
                case ModifierKind.Multiply:
                    return into.Add(" ×").Add(m.Value, "0.###");
                default:
                    into.Add(' ');
                    if (m.Value >= 0) into.Add('+');
                    return into.Add(m.Value, "0.##");
            }
        }
    }

    /// <summary>
    /// Solicita el repliegue estratégico (0.0.60): exige las jornadas y la valoración mínimas del Alto Mando y
    /// abre el plazo de confirmación. La confirmación la ejecuta el servicio de repliegue, que cierra la campaña.
    /// </summary>
    public sealed class RequestRegroupCommand : ISimCommand
    {
        public string Name => "SOLICITUD DE REPLIEGUE ESTRATÉGICO";

        public RegroupResult Result { get; private set; } = RegroupResult.NotReady;

        public string Detail { get; private set; } = string.Empty;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            PrestigeState s;
            if (!context.Services.TryGet(out s) || !s.Configured)
            {
                Result = RegroupResult.NotReady;
                return;
            }

            string detail;
            Result = s.CanRequest(out detail);
            Detail = detail;
            if (Result != RegroupResult.Ok)
            {
                context.Log.Routine(LogChannel.Command, PrestigeState.Callsign, "SOLICITUD DE REPLIEGUE DENEGADA: " + detail);
                return;
            }

            long now = tick.CampaignTime.TotalSeconds / 60;
            s.Request(now, s.Regroup.Window);
            string text = "SOLICITUD DE REPLIEGUE ESTRATÉGICO CURSADA. VALORACIÓN DE LA CAMPAÑA " + s.Campaign + ": " + s.Earned
                + " EXPEDIENTES DE DOCTRINA. CONFIRME ANTES DE " + PrestigeState.Clock(s.Deadline)
                + ". AL CONFIRMAR SE CIERRA LA CAMPAÑA Y SOLO SE CONSERVAN LOS EXPEDIENTES";
            s.Note(now, text);
            context.Log.Priority(LogChannel.Command, PrestigeState.Callsign, text);
        }
    }

    /// <summary>Retira la solicitud de repliegue en curso (0.0.60): la campaña continúa.</summary>
    public sealed class WithdrawRegroupCommand : ISimCommand
    {
        public string Name => "RETIRADA DE LA SOLICITUD DE REPLIEGUE";

        public RegroupResult Result { get; private set; } = RegroupResult.NotReady;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            PrestigeState s;
            if (!context.Services.TryGet(out s) || !s.Configured)
            {
                Result = RegroupResult.NotReady;
                return;
            }

            if (!s.Requested)
            {
                Result = RegroupResult.NotRequested;
                return;
            }

            long now = tick.CampaignTime.TotalSeconds / 60;
            s.Withdraw(false);
            Result = RegroupResult.Ok;
            const string text = "SOLICITUD DE REPLIEGUE ESTRATÉGICO RETIRADA POR EL MANDO. LA CAMPAÑA CONTINÚA";
            s.Note(now, text);
            context.Log.Routine(LogChannel.Command, PrestigeState.Callsign, text);
        }
    }
}
