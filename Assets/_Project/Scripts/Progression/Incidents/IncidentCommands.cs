using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;

namespace Retaguardia.Progression.Incidents
{
    /// <summary>
    /// Orden del mando sobre un incidente abierto (0.0.66): elige la opción por su número (0, 1, …). Exige que el
    /// incidente siga abierto y que Base Central cubra el coste de la opción; cobra el coste, tira el riesgo y aplica las
    /// consecuencias en el acto.
    /// </summary>
    public sealed class ResolveIncidentCommand : ISimCommand
    {
        public ResolveIncidentCommand(int serial, int option)
        {
            Serial = serial;
            Option = option;
        }

        public string Name => "incident.resolve";

        public int Serial { get; }

        public int Option { get; }

        public IncidentResult Result { get; private set; } = IncidentResult.NotReady;

        public string Detail { get; private set; } = string.Empty;

        /// <summary>Resultado de la opción con riesgo (true si no lo tiene).</summary>
        public bool Success { get; private set; }

        public static string Describe(IncidentResult r)
        {
            switch (r)
            {
                case IncidentResult.Ok: return "ORDENADA";
                case IncidentResult.NotReady: return "SIN CENTRO DE OPERACIONES TÁCTICAS";
                case IncidentResult.Closed: return "INCIDENTE CERRADO";
                case IncidentResult.BadOption: return "OPCIÓN NO PREVISTA";
                case IncidentResult.Insufficient: return "BASE CENTRAL NO CUBRE EL COSTE";
                case IncidentResult.Unknown: return "INCIDENTE NO CATALOGADO";
                case IncidentResult.AlreadyOpen: return "YA ABIERTO";
                default: return "ORDEN NO VÁLIDA";
            }
        }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            IncidentState s;
            if (!context.Services.TryGet(out s) || !s.Configured)
            {
                Result = IncidentResult.NotReady;
                Detail = "SIN CENTRO DE OPERACIONES TÁCTICAS";
                return;
            }

            long now = tick.CampaignTime.TotalSeconds / 60;
            OpenIncident inc = s.FindOpen(Serial);
            string detail;
            Result = s.CanChoose(inc, Option, out detail);
            Detail = detail;
            if (Result != IncidentResult.Ok)
            {
                context.Log.Routine(LogChannel.Command, IncidentState.Callsign, "ORDEN SOBRE EL INCIDENTE " + (inc != null ? inc.Code : "N.º " + Serial) + " DENEGADA, " + detail + ".");
                return;
            }

            IncidentClosure c = s.Resolve(inc, Option, now, context.GetRandomStream(IncidentState.OutcomeStream), true);
            Success = c.Success;
            context.Counters.Increment(IncidentSystem.OrderedCounter);
            if (!c.Success) context.Counters.Increment(IncidentSystem.FailedCounter);
            if (c.Success) context.Log.Routine(LogChannel.Command, IncidentState.Callsign, c.Text);
            else context.Log.Priority(LogChannel.Command, IncidentState.Callsign, c.Text);
        }
    }

    /// <summary>
    /// Abre un incidente concreto fuera del sorteo (0.0.66): parte que un guion de campaña o el Alto Mando hace llegar al
    /// Centro de Operaciones Tácticas. No mira la calma, la separación, el tope de abiertos, el enfriamiento ni la
    /// suspensión de los incidentes aleatorios; solo que la clase exista y no esté ya abierta. Da el mismo parte inmediato
    /// que un incidente sorteado y cuenta para el enfriamiento de su clase.
    /// </summary>
    public sealed class RaiseIncidentCommand : ISimCommand
    {
        public RaiseIncidentCommand(string incidentId)
        {
            IncidentId = incidentId;
        }

        public string Name => "incident.raise";

        public string IncidentId { get; }

        public IncidentResult Result { get; private set; } = IncidentResult.NotReady;

        /// <summary>Incidente abierto (null si no se abrió).</summary>
        public OpenIncident Opened { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            IncidentState s;
            if (!context.Services.TryGet(out s) || !s.Configured)
            {
                Result = IncidentResult.NotReady;
                return;
            }

            IncidentRecord r = s.RecordOf(IncidentId);
            if (r == null)
            {
                Result = IncidentResult.Unknown;
                return;
            }

            if (s.IsOpen(r.Definition))
            {
                Result = IncidentResult.AlreadyOpen;
                return;
            }

            long now = tick.CampaignTime.TotalSeconds / 60;
            Opened = s.OpenNew(r.Definition, now);
            Result = IncidentResult.Ok;
            context.Counters.Increment(IncidentSystem.OpenedCounter);
            context.Log.Immediate(LogChannel.Command, IncidentState.Callsign, IncidentSystem.OnsetText(s, Opened));
        }
    }
}
