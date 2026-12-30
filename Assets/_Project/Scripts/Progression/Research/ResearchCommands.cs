using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;

namespace Retaguardia.Progression.Research
{
    /// <summary>Etiquetas y comprobaciones comunes de las órdenes a la Sección Técnica de Investigación (0.0.59).</summary>
    public static class ResearchCommands
    {
        public static string Describe(ResearchResult r)
        {
            switch (r)
            {
                case ResearchResult.Ok: return "CURSADA";
                case ResearchResult.NotReady: return "SIN SECCIÓN TÉCNICA";
                case ResearchResult.Unknown: return "EXPEDIENTE NO CATALOGADO";
                case ResearchResult.Closed: return "EXPEDIENTE CERRADO";
                case ResearchResult.AlreadyOpen: return "EXPEDIENTE YA ABIERTO";
                case ResearchResult.QueueFull: return "COLA COMPLETA";
                case ResearchResult.RequirementMissing: return "REQUISITOS SIN CERRAR";
                case ResearchResult.EvidenceMissing: return "FALTAN PRUEBAS";
                case ResearchResult.InsufficientResources: return "MATERIAL INSUFICIENTE";
                case ResearchResult.NotOpen: return "EXPEDIENTE NO ABIERTO";
                case ResearchResult.Unchanged: return "SIN CAMBIOS";
                default: return "ORDEN NO VÁLIDA";
            }
        }

        internal static bool Ready(SimulationContext context, string fileId, out ResearchState state, out ResearchFile file, out ResearchResult result)
        {
            file = null;
            if (!context.Services.TryGet(out state) || !state.Configured)
            {
                result = ResearchResult.NotReady;
                return false;
            }

            file = state.Find(fileId);
            if (file == null)
            {
                result = ResearchResult.Unknown;
                return false;
            }

            result = ResearchResult.Ok;
            return true;
        }
    }

    /// <summary>
    /// Abre un expediente (0.0.59): retira su material de Base Central y lo pone al final de la cola de
    /// estudio. Exige sus requisitos cerrados, sus pruebas reunidas y sitio en la cola.
    /// </summary>
    public sealed class OpenResearchCommand : ISimCommand
    {
        public OpenResearchCommand(string fileId)
        {
            FileId = fileId;
        }

        public string FileId { get; }

        public string Name => "APERTURA DE EXPEDIENTE";

        public ResearchResult Result { get; private set; } = ResearchResult.Unknown;

        public string Detail { get; private set; } = string.Empty;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ResearchState s;
            ResearchFile f;
            ResearchResult result;
            if (!ResearchCommands.Ready(context, FileId, out s, out f, out result))
            {
                Result = result;
                return;
            }

            string detail;
            Result = s.CanOpen(f, out detail);
            Detail = detail;
            long now = tick.CampaignTime.TotalSeconds / 60;
            if (Result != ResearchResult.Ok)
            {
                context.Log.Routine(LogChannel.Command, ResearchState.Callsign, "APERTURA DENEGADA: " + f.Title + ". " + detail + ".");
                return;
            }

            s.Open(f, now);
            bool first = s.Studying == f;
            string cost = f.Definition.Cost.IsEmpty ? "SIN MATERIAL" : "MATERIAL " + f.Definition.Cost.Describe(s.Economy.Catalog);
            string text = "EXPEDIENTE " + f.Title + " ABIERTO: " + ResearchState.Number(f.Definition.Hours) + " H DE ESTUDIO, " + cost + ". "
                + (first ? "EN ESTUDIO" : "EN COLA, PUESTO " + s.Queue.Count) + "; CIERRE PREVISTO EN " + ResearchState.Hours(s.HoursToClose(f)) + ".";
            context.Log.Routine(LogChannel.Command, ResearchState.Callsign, text);
            s.Note(now, "ABIERTO " + f.Title + (first ? " (EN ESTUDIO)." : " (EN COLA)."));
        }
    }

    /// <summary>
    /// Anula un expediente abierto (0.0.59): sale de la cola y pierde su avance. Devuelve todo su material si
    /// no se había empezado y la parte de reembolso de la sección si ya tenía horas de estudio.
    /// </summary>
    public sealed class CancelResearchCommand : ISimCommand
    {
        public CancelResearchCommand(string fileId)
        {
            FileId = fileId;
        }

        public string FileId { get; }

        public string Name => "ANULACIÓN DE EXPEDIENTE";

        public ResearchResult Result { get; private set; } = ResearchResult.Unknown;

        /// <summary>Parte del material devuelta.</summary>
        public double Refunded { get; private set; }

        /// <summary>Material devuelto que no cupo en Base Central.</summary>
        public double Lost { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ResearchState s;
            ResearchFile f;
            ResearchResult result;
            if (!ResearchCommands.Ready(context, FileId, out s, out f, out result))
            {
                Result = result;
                return;
            }

            if (!f.Open)
            {
                Result = f.Closed ? ResearchResult.Closed : ResearchResult.NotOpen;
                return;
            }

            double hours = f.Progress;
            double lost;
            Refunded = s.Cancel(f, out lost);
            Lost = lost;
            Result = ResearchResult.Ok;
            long now = tick.CampaignTime.TotalSeconds / 60;
            string back = f.Definition.Cost.IsEmpty ? "SIN MATERIAL QUE DEVOLVER" : "SE DEVUELVE EL " + ResearchState.Number(Refunded * 100) + " % DEL MATERIAL"
                + (lost > 1e-9 ? " (" + ResearchState.Number(lost) + " SIN CABIDA EN BASE CENTRAL)" : string.Empty);
            string next = s.Studying != null ? " EN ESTUDIO: " + s.Studying.Title + "." : " COLA DE ESTUDIO VACÍA.";
            context.Log.Routine(LogChannel.Command, ResearchState.Callsign, "EXPEDIENTE " + f.Title + " ANULADO CON " + ResearchState.Number(hours) + " H DE ESTUDIO PERDIDAS; " + back + "." + next);
            s.Note(now, "ANULADO " + f.Title + ".");
        }
    }

    /// <summary>
    /// Pasa a estudio un expediente en cola (0.0.59). El que estaba en estudio queda el siguiente y conserva
    /// sus horas.
    /// </summary>
    public sealed class PrioritizeResearchCommand : ISimCommand
    {
        public PrioritizeResearchCommand(string fileId)
        {
            FileId = fileId;
        }

        public string FileId { get; }

        public string Name => "PRIORIDAD DE EXPEDIENTE";

        public ResearchResult Result { get; private set; } = ResearchResult.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ResearchState s;
            ResearchFile f;
            ResearchResult result;
            if (!ResearchCommands.Ready(context, FileId, out s, out f, out result))
            {
                Result = result;
                return;
            }

            if (!f.Open)
            {
                Result = f.Closed ? ResearchResult.Closed : ResearchResult.NotOpen;
                return;
            }

            ResearchFile before = s.Studying;
            if (before == f)
            {
                Result = ResearchResult.Unchanged;
                return;
            }

            s.Prioritize(f);
            Result = ResearchResult.Ok;
            long now = tick.CampaignTime.TotalSeconds / 60;
            context.Log.Routine(LogChannel.Command, ResearchState.Callsign, "PRIORIDAD AL EXPEDIENTE " + f.Title + ": PASA A ESTUDIO, CIERRE EN " + ResearchState.Hours(s.HoursToClose(f))
                + ". " + before.Title + " QUEDA EN COLA CON " + ResearchState.Number(before.Progress) + " H DE ESTUDIO.");
            s.Note(now, "PRIORIDAD " + f.Title + ".");
        }
    }
}
