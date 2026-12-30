using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;

namespace Retaguardia.Progression.Doctrine
{
    /// <summary>
    /// Adopta el siguiente rango de una norma permanente (0.0.62). Exige la pestaña DOCTRINA autorizada, las normas
    /// previas con su rango y el coste en el archivo de Base Central. Lo invertido sale del archivo; los efectos rigen en
    /// el acto, el acopio del rango se entrega en el acto y las autorizaciones se conceden en el acto.
    /// </summary>
    public sealed class AdoptDoctrineNodeCommand : ISimCommand
    {
        public AdoptDoctrineNodeCommand(string nodeId)
        {
            NodeId = nodeId;
        }

        public string Name => "doctrine.adopt";

        public string NodeId { get; }

        public DoctrineTreeResult Result { get; private set; } = DoctrineTreeResult.NotReady;

        public string Detail { get; private set; } = string.Empty;

        public static string Describe(DoctrineTreeResult r)
        {
            switch (r)
            {
                case DoctrineTreeResult.Ok: return "ADOPTADA";
                case DoctrineTreeResult.NotReady: return "SIN JUNTA DE DOCTRINA";
                case DoctrineTreeResult.Closed: return "OFICINA SIN CONSTITUIR";
                case DoctrineTreeResult.Unknown: return "NORMA NO CATALOGADA";
                case DoctrineTreeResult.Maxed: return "RANGOS COMPLETOS";
                case DoctrineTreeResult.RequirementMissing: return "REQUISITOS SIN ADOPTAR";
                case DoctrineTreeResult.Insufficient: return "ARCHIVO INSUFICIENTE";
                default: return "ORDEN NO VÁLIDA";
            }
        }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            DoctrineTreeState s;
            if (!context.Services.TryGet(out s) || !s.Configured)
            {
                Result = DoctrineTreeResult.NotReady;
                Detail = "SIN JUNTA DE DOCTRINA";
                return;
            }

            DoctrineTreeNode n = s.Find(NodeId);
            string detail;
            Result = s.CanAdopt(n, out detail);
            Detail = detail;
            long now = tick.CampaignTime.TotalSeconds / 60;
            if (Result != DoctrineTreeResult.Ok)
            {
                if (n != null) context.Log.Routine(LogChannel.Command, DoctrineTreeState.Callsign, "ADOPCIÓN DENEGADA: " + n.Name + ". " + detail + ".");
                return;
            }

            int cost = s.Adopt(n);
            string delivered = s.Deliver(n.Definition, 1);
            int granted = s.Grant(n.Definition);
            context.Counters.Add(DoctrineTreeSystem.RanksCounter, 1);
            context.Counters.Add(DoctrineTreeSystem.SpentCounter, cost);
            string text = "ADOPTADA LA NORMA PERMANENTE " + n.Title + " POR " + cost + " " + s.ItemAbbr + ". EN VIGOR EN TODAS LAS CAMPAÑAS: " + s.Measures(n.Definition, n.Rank) + "."
                + (delivered.Length > 0 ? " ENTREGA INMEDIATA EN BASE CENTRAL: " + delivered + "." : string.Empty)
                + (granted > 0 ? " " + granted + " AUTORIZACIONES CONCEDIDAS." : string.Empty)
                + " QUEDAN " + DoctrineTreeState.Number(s.Held) + " " + s.ItemAbbr + " EN EL ARCHIVO.";
            context.Log.Priority(LogChannel.Command, DoctrineTreeState.Callsign, text);
            s.Note(now, "ADOPTADA " + n.Title + " (" + cost + " " + s.ItemAbbr + ").");
        }
    }
}
