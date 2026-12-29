using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;

namespace Retaguardia.Progression.Doctrine
{
    /// <summary>Etiquetas comunes de las órdenes a la Oficina de Doctrina (0.0.61).</summary>
    public static class DoctrineCommands
    {
        public static string Describe(DoctrineResult r)
        {
            switch (r)
            {
                case DoctrineResult.Ok: return "CURSADA";
                case DoctrineResult.NotReady: return "SIN OFICINA DE DOCTRINA";
                case DoctrineResult.OfficeClosed: return "OFICINA SIN CONSTITUIR";
                case DoctrineResult.Unknown: return "EXPEDIENTE NO CATALOGADO";
                case DoctrineResult.Codified: return "EXPEDIENTE CODIFICADO";
                case DoctrineResult.RequirementMissing: return "REQUISITOS SIN CODIFICAR";
                case DoctrineResult.EvidenceMissing: return "FALTAN PRUEBAS";
                case DoctrineResult.Unchanged: return "SIN CAMBIOS";
                case DoctrineResult.NotDrafting: return "MESA DE REDACCIÓN LIBRE";
                default: return "ORDEN NO VÁLIDA";
            }
        }
    }

    /// <summary>
    /// Pone un expediente de doctrina en la mesa de redacción (0.0.61). Exige la oficina constituida, los requisitos
    /// codificados y las pruebas reunidas en la campaña; un expediente suspendido se reanuda con su avance sin volver a
    /// pedir pruebas. Si había otro en redacción, queda suspendido con el suyo.
    /// </summary>
    public sealed class DraftDoctrineCommand : ISimCommand
    {
        public DraftDoctrineCommand(string documentId)
        {
            DocumentId = documentId;
        }

        public string Name => "doctrine.draft";

        public string DocumentId { get; }

        public DoctrineResult Result { get; private set; } = DoctrineResult.NotReady;

        public string Detail { get; private set; } = string.Empty;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            DoctrineState s;
            if (!context.Services.TryGet(out s) || !s.Configured)
            {
                Result = DoctrineResult.NotReady;
                return;
            }

            DoctrineDocument d = s.Find(DocumentId);
            string detail;
            Result = s.CanDraft(d, out detail);
            Detail = detail;
            long now = tick.CampaignTime.TotalSeconds / 60;
            if (Result != DoctrineResult.Ok)
            {
                if (d != null) context.Log.Routine(LogChannel.Command, DoctrineState.Callsign, "REDACCIÓN DENEGADA: " + d.Title + ". " + detail + ".");
                return;
            }

            bool resumed = d.Progress > 1e-9;
            DoctrineDocument previous = s.Draft(d);
            string text = "REDACCIÓN DEL EXPEDIENTE " + d.Title + (resumed ? " REANUDADA AL " + (int)(d.Fraction * 100) + " %" : " INICIADA") + ": CODIFICACIÓN EN "
                + DoctrineState.Hours(s.HoursToCodify(d)) + ".";
            if (previous != null) text += " SUSPENDIDA LA REDACCIÓN DE " + previous.Code + " AL " + (int)(previous.Fraction * 100) + " %; CONSERVA SU AVANCE EN ESTA CAMPAÑA.";
            context.Log.Routine(LogChannel.Command, DoctrineState.Callsign, text);
            s.Note(now, (resumed ? "REANUDADO " : "EN REDACCIÓN ") + d.Title + ".");
        }
    }

    /// <summary>Retira de la mesa el expediente en redacción (0.0.61): conserva su avance hasta el fin de la campaña.</summary>
    public sealed class SuspendDoctrineCommand : ISimCommand
    {
        public string Name => "doctrine.suspend";

        public DoctrineResult Result { get; private set; } = DoctrineResult.NotReady;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            DoctrineState s;
            if (!context.Services.TryGet(out s) || !s.Configured)
            {
                Result = DoctrineResult.NotReady;
                return;
            }

            if (s.Drafting == null)
            {
                Result = DoctrineResult.NotDrafting;
                return;
            }

            DoctrineDocument d = s.Suspend();
            Result = DoctrineResult.Ok;
            context.Log.Routine(LogChannel.Command, DoctrineState.Callsign, "REDACCIÓN DEL EXPEDIENTE " + d.Title + " SUSPENDIDA AL " + (int)(d.Fraction * 100)
                + " %. EL AVANCE SE CONSERVA EN ESTA CAMPAÑA Y SE PIERDE CON EL REPLIEGUE.");
            s.Note(tick.CampaignTime.TotalSeconds / 60, "SUSPENDIDO " + d.Title + ".");
        }
    }
}
