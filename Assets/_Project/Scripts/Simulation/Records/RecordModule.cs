using Retaguardia.Core;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Data;

namespace Retaguardia.Simulation.Records
{
    /// <summary>
    /// Módulo del registro de campaña (0.0.80). Se instala tras el registrador de tendencias, con los indicadores de los
    /// demás módulos ya registrados; sin records.json no instala nada.
    /// </summary>
    public sealed class RecordModule : IGameModule
    {
        public const string ModuleName = "REGISTRO DE CAMPAÑA";

        public string Name => ModuleName;

        public void Install(GameManager game)
        {
            Guard.NotNull(game, nameof(game));
            if (!game.Context.Services.TryGet(out GameCatalog catalog) || !catalog.HasRecords) return;
            game.Context.Services.Register(new RecordState(catalog.Records, game.Context.Gauges, game.Config.CampaignStart.TotalSeconds / 60));
            game.RegisterSystem(new RecordSystem());
        }
    }
}
