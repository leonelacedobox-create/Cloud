using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Data;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;

namespace Retaguardia.Progression
{
    /// <summary>Progresión de la retaguardia: autorizaciones (0.0.5) y mejoras (0.0.3). Investigación, doctrina y repliegue en fases posteriores.</summary>
    public sealed class ProgressionModule : IGameModule
    {
        public const string ModuleName = "PROGRESIÓN";

        public string Name => ModuleName;

        public void Install(GameManager game)
        {
            GameCatalog catalog = game.Context.Services.Get<GameCatalog>();
            UnlockState unlocks = game.Context.Services.Register(new UnlockState(catalog.Unlocks));
            game.Context.Services.Alias<IUnlockQuery>(unlocks);
            UpgradeState upgrades = game.Context.Services.Register(new UpgradeState(catalog.Upgrades, unlocks.IsUnlocked));
            game.Context.Services.Alias<IUpgradeWorks>(upgrades);
            game.RegisterSystem(new UnlockSystem());
        }
    }
}
