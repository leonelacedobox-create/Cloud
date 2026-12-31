using Retaguardia.Core;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Data;

namespace Retaguardia.Simulation.Trends
{
    /// <summary>
    /// Módulo del registrador de tendencias (0.0.74). Se instala el último, con los indicadores de los demás módulos ya
    /// registrados; sin trends.json no instala nada.
    /// </summary>
    public sealed class TrendModule : IGameModule
    {
        public const string ModuleName = "TENDENCIAS";

        public string Name => ModuleName;

        public void Install(GameManager game)
        {
            Guard.NotNull(game, nameof(game));
            if (!game.Context.Services.TryGet(out GameCatalog catalog) || !catalog.HasTrends) return;
            game.Context.Services.Register(new TrendState(catalog.Trends, game.Context.Gauges));
            game.RegisterSystem(new TrendSystem());
        }
    }
}
