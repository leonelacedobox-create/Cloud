using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;

namespace Retaguardia.Combat.Honours
{
    /// <summary>
    /// Orden del mando sobre una propuesta de recompensa (0.0.64): conceder en el acto (exige cupo en la campaña),
    /// reservar o levantar la reserva (la junta no concede las reservadas) o desestimar (no se vuelve a proponer en la
    /// campaña).
    /// </summary>
    public sealed class HonourOrderCommand : ISimCommand
    {
        public HonourOrderCommand(int proposal, HonourAction action)
        {
            Proposal = proposal;
            Action = action;
        }

        public string Name => "honours.order";

        public int Proposal { get; }

        public HonourAction Action { get; }

        public HonourResult Result { get; private set; } = HonourResult.NotConfigured;

        public string Detail { get; private set; } = string.Empty;

        /// <summary>Condecoración concedida por la orden.</summary>
        public Decoration Granted { get; private set; }

        public static string Describe(HonourResult r)
        {
            switch (r)
            {
                case HonourResult.Ok: return "CURSADA";
                case HonourResult.NotConfigured: return "JUNTA NO CONSTITUIDA";
                case HonourResult.Unknown: return "PROPUESTA DESCONOCIDA";
                case HonourResult.QuotaSpent: return "SIN CUPO EN LA CAMPAÑA";
                default: return "ORDEN NO VÁLIDA";
            }
        }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            HonoursState s;
            if (!context.Services.TryGet(out s))
            {
                Result = HonourResult.NotConfigured;
                Detail = "JUNTA DE RECOMPENSAS NO CONSTITUIDA";
                return;
            }

            HonourProposal p;
            string detail;
            Result = s.CanAct(Proposal, Action, out p, out detail);
            Detail = detail;
            long now = tick.CampaignTime.TotalSeconds / 60;
            if (Result != HonourResult.Ok)
            {
                if (p != null) context.Log.Routine(LogChannel.Command, HonoursState.Callsign, "ORDEN DENEGADA SOBRE LA PROPUESTA DE " + p.Medal.Abbr + " PARA " + p.Name + ": " + detail + ".");
                return;
            }

            switch (Action)
            {
                case HonourAction.Award:
                    Granted = s.Award(p, now);
                    context.Counters.Add(HonoursSystem.AwardedCounter, 1);
                    context.Log.Priority(LogChannel.Command, HonoursState.Callsign, "CONCEDIDA POR EL MANDO LA " + p.Medal.Name + " A " + Granted.Name
                        + (Granted.Posthumous ? " A TÍTULO PÓSTUMO" : string.Empty) + ": " + p.Citation + ". CUPO DE LA CAMPAÑA: " + s.QuotaLeft(p.Medal) + " DE " + p.Medal.Quota + ".");
                    s.Note(now, p.Medal.Abbr + " CONCEDIDA POR EL MANDO A " + Granted.Name + ".");
                    break;
                case HonourAction.Hold:
                    s.ToggleHold(p);
                    context.Log.Routine(LogChannel.Command, HonoursState.Callsign, (p.Held ? "RESERVADA LA PROPUESTA DE " : "LEVANTADA LA RESERVA DE LA PROPUESTA DE ") + p.Medal.Abbr
                        + " PARA " + p.Name + (p.Held ? ": LA JUNTA NO LA RESOLVERÁ HASTA NUEVA ORDEN." : ": VUELVE AL ORDEN DE LA JUNTA."));
                    s.Note(now, (p.Held ? "RESERVADA " : "SIN RESERVA ") + p.Medal.Abbr + " DE " + p.Name + ".");
                    break;
                case HonourAction.Dismiss:
                    s.Dismiss(p);
                    context.Log.Routine(LogChannel.Command, HonoursState.Callsign, "DESESTIMADA LA PROPUESTA DE " + p.Medal.Abbr + " PARA " + p.Name + ": NO SE VOLVERÁ A PROPONER EN LA CAMPAÑA.");
                    s.Note(now, "DESESTIMADA " + p.Medal.Abbr + " DE " + p.Name + ".");
                    break;
            }
        }
    }
}
