using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;

namespace Retaguardia.Progression.Executive
{
    /// <summary>Orden del mando al Gabinete: cursar o revocar una orden ejecutiva.</summary>
    public enum ExecutiveAction
    {
        Issue = 0,
        Revoke = 1,
    }

    /// <summary>
    /// Cursa o revoca una orden ejecutiva (0.0.65). Cursarla exige la autorización del Alto Mando que la habilita, que no
    /// esté en vigor ni en enfriamiento, que no haya otra de su grupo en vigor, plaza libre en el gabinete y el coste en
    /// Base Central; sus medidas rigen en el acto. Revocarla la cesa en el acto con su secuela y su enfriamiento completos.
    /// </summary>
    public sealed class ExecutiveOrderCommand : ISimCommand
    {
        public ExecutiveOrderCommand(string orderId, ExecutiveAction action)
        {
            OrderId = orderId;
            Action = action;
        }

        public string Name => "executive.order";

        public string OrderId { get; }

        public ExecutiveAction Action { get; }

        public ExecutiveResult Result { get; private set; } = ExecutiveResult.NotReady;

        public string Detail { get; private set; } = string.Empty;

        public static string Describe(ExecutiveResult r)
        {
            switch (r)
            {
                case ExecutiveResult.Ok: return "CURSADA";
                case ExecutiveResult.NotReady: return "SIN GABINETE DEL MANDO";
                case ExecutiveResult.Unknown: return "ORDEN NO CATALOGADA";
                case ExecutiveResult.Locked: return "SIN AUTORIZACIÓN DEL ALTO MANDO";
                case ExecutiveResult.AlreadyActive: return "YA EN VIGOR";
                case ExecutiveResult.Cooling: return "EN ENFRIAMIENTO";
                case ExecutiveResult.NoSlot: return "SIN PLAZA EN EL GABINETE";
                case ExecutiveResult.Exclusive: return "EXCLUYENTE CON OTRA EN VIGOR";
                case ExecutiveResult.Insufficient: return "BASE CENTRAL NO CUBRE EL COSTE";
                case ExecutiveResult.NotActive: return "NO ESTÁ EN VIGOR";
                default: return "ORDEN NO VÁLIDA";
            }
        }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ExecutiveState s;
            if (!context.Services.TryGet(out s) || !s.Configured)
            {
                Result = ExecutiveResult.NotReady;
                Detail = "SIN GABINETE DEL MANDO";
                return;
            }

            long now = tick.CampaignTime.TotalSeconds / 60;
            ExecutiveOrder o = s.Find(OrderId);
            if (Action == ExecutiveAction.Revoke)
            {
                if (o == null)
                {
                    Result = ExecutiveResult.Unknown;
                    Detail = "ORDEN NO CATALOGADA";
                    return;
                }

                if (!o.Active)
                {
                    Result = ExecutiveResult.NotActive;
                    Detail = o.Abbr + " NO ESTÁ EN VIGOR";
                    context.Log.Routine(LogChannel.Command, ExecutiveState.Callsign, "REVOCACIÓN DENEGADA: " + Detail + ".");
                    return;
                }

                Result = ExecutiveResult.Ok;
                Detail = "REVOCADA";
                context.Counters.Increment(ExecutiveSystem.RevokedCounter);
                context.Log.Priority(LogChannel.Command, ExecutiveState.Callsign, ExecutiveSystem.Close(s, o, now, ExecutiveEnd.Revoked));
                s.Note(now, "REVOCADA " + o.Abbr + ".");
                return;
            }

            string detail;
            Result = s.CanIssue(o, out detail);
            Detail = detail;
            if (Result != ExecutiveResult.Ok)
            {
                if (o != null) context.Log.Routine(LogChannel.Command, ExecutiveState.Callsign, "ORDEN EJECUTIVA " + o.Abbr + " DENEGADA: " + detail + ".");
                return;
            }

            s.Issue(o, now);
            context.Counters.Increment(ExecutiveSystem.IssuedCounter);
            ExecutiveOrderDefinitionView d = new ExecutiveOrderDefinitionView(s, o);
            context.Log.Priority(LogChannel.Command, ExecutiveState.Callsign, d.IssueText());
            s.Note(now, "CURSADA " + o.Abbr + " HASTA " + ExecutiveState.When(o.Until) + ".");
        }
    }

    /// <summary>Texto del parte de una orden ejecutiva cursada.</summary>
    internal readonly struct ExecutiveOrderDefinitionView
    {
        private readonly ExecutiveState _s;
        private readonly ExecutiveOrder _o;

        public ExecutiveOrderDefinitionView(ExecutiveState s, ExecutiveOrder o)
        {
            _s = s;
            _o = o;
        }

        public string IssueText()
        {
            var d = _o.Definition;
            return "ORDEN EJECUTIVA " + _o.Abbr + " CURSADA: " + d.Name + " EN VIGOR HASTA " + ExecutiveState.When(_o.Until) + " (" + ExecutiveState.Span(d.Duration) + "). MEDIDAS: "
                + d.Legend + "." + (d.Cost.IsEmpty ? string.Empty : " COSTE: " + _s.Describe(d.Cost) + ".")
                + (d.Upkeep.IsEmpty ? string.Empty : " MANTENIMIENTO POR HORA: " + _s.Describe(d.Upkeep) + ".")
                + (d.Aftermath > 0 ? " SECUELA AL CESAR: " + d.AfterLegend + " DURANTE " + ExecutiveState.Span(d.Aftermath) + "." : string.Empty)
                + " ENFRIAMIENTO: " + ExecutiveState.Span(_s.CooldownMinutes(_o)) + ". PLAZAS EN USO: " + _s.ActiveCount + " DE " + _s.Slots + ".";
        }
    }
}
