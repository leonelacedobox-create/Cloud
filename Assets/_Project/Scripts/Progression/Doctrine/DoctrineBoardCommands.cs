using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;

namespace Retaguardia.Progression.Doctrine
{
    /// <summary>
    /// Atiende la recomendación del Cuadro de Mando Doctrinal (0.0.68): recalcula la recomendación en el acto y, si sigue
    /// siendo la que vio el mando, pone el expediente en la mesa de redacción o adopta el rango de la norma por las órdenes
    /// de la oficina y de la Junta, que dan su propio parte. Tras la medida, el cuadro corta los modificadores en el acto.
    /// </summary>
    public sealed class FollowBoardRecommendationCommand : ISimCommand
    {
        /// <param name="expectedId">Expediente o norma que el mando vio recomendado; vacío para atender la que haya.</param>
        public FollowBoardRecommendationCommand(string expectedId = "")
        {
            ExpectedId = expectedId ?? string.Empty;
        }

        public string Name => "doctrine.board.follow";

        public string ExpectedId { get; }

        public BoardResult Result { get; private set; } = BoardResult.NotReady;

        public string Detail { get; private set; } = string.Empty;

        public string FollowedId { get; private set; } = string.Empty;

        public static string Describe(BoardResult r)
        {
            switch (r)
            {
                case BoardResult.Ok: return "RECOMENDACIÓN ATENDIDA";
                case BoardResult.NotReady: return "SIN CUADRO DE MANDO";
                case BoardResult.Closed: return "OFICINA DE DOCTRINA SIN CONSTITUIR";
                case BoardResult.NoRecommendation: return "SIN MEDIDA RECOMENDADA";
                case BoardResult.Stale: return "LA RECOMENDACIÓN HA CAMBIADO";
                default: return "MEDIDA DENEGADA";
            }
        }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            DoctrineBoardState s;
            if (!context.Services.TryGet(out s) || !s.Configured)
            {
                Result = BoardResult.NotReady;
                Detail = Describe(Result);
                return;
            }

            if (!s.Open)
            {
                Result = BoardResult.Closed;
                Detail = Describe(Result);
                return;
            }

            long now = tick.CampaignTime.TotalSeconds / 60;
            s.Recommend();
            if (s.RecommendationKind == BoardRecommendationKind.None)
            {
                Result = BoardResult.NoRecommendation;
                Detail = Describe(Result);
                context.Log.Routine(LogChannel.Command, DoctrineBoardState.Callsign, "SIN MEDIDA DOCTRINAL AL ALCANCE QUE MEJORE LOS INDICADORES.");
                return;
            }

            if (ExpectedId.Length > 0 && ExpectedId != s.RecommendationId)
            {
                Result = BoardResult.Stale;
                Detail = Describe(Result) + ": " + s.RecommendationTitle();
                context.Log.Routine(LogChannel.Command, DoctrineBoardState.Callsign, "LA RECOMENDACIÓN HA CAMBIADO: AHORA " + s.RecommendationTitle() + ".");
                return;
            }

            string title = s.RecommendationTitle(), reason = s.RecommendationReason(), id = s.RecommendationId;
            bool ok;
            if (s.RecommendationKind == BoardRecommendationKind.Document)
            {
                var c = new DraftDoctrineCommand(id);
                c.Execute(context, tick);
                ok = c.Result == DoctrineResult.Ok;
                Detail = ok ? string.Empty : c.Detail;
            }
            else
            {
                var c = new AdoptDoctrineNodeCommand(id);
                c.Execute(context, tick);
                ok = c.Result == DoctrineTreeResult.Ok;
                Detail = ok ? string.Empty : c.Detail;
            }

            if (!ok)
            {
                Result = BoardResult.Refused;
                return;
            }

            Result = BoardResult.Ok;
            FollowedId = id;
            s.Adopted++;
            context.Counters.Increment(DoctrineBoardSystem.AdoptedCounter);
            context.Log.Routine(LogChannel.Command, DoctrineBoardState.Callsign, "RECOMENDACIÓN DEL CUADRO ATENDIDA: " + title + ". " + reason + ".");
            int changes = s.Cut(now, true);
            if (changes > 0) context.Counters.Add(DoctrineBoardSystem.ChangesCounter, changes);
            s.Recommend();
            s.Touch();
        }
    }
}
