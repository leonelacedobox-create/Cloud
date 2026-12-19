using Retaguardia.Core;
using Retaguardia.Data;
using Retaguardia.Progression.Upgrades;

namespace Retaguardia.Progression
{
    /// <summary>Progresión de la retaguardia: mejoras (0.0.3). Investigación, doctrina y repliegue se integran en fases posteriores.</summary>
    public sealed class ProgressionModule : IGameModule
    {
        public const string ModuleName = "PROGRESIÓN";

        public string Name => ModuleName;

        public void Install(GameManager game)
        {
            GameCatalog catalog = game.Context.Services.Get<GameCatalog>();
            game.Context.Services.Register(new UpgradeState(catalog.Upgrades));
        }
    }
}
