using Retaguardia.Core;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Data;
using Retaguardia.Data.Items;
using Retaguardia.Economy.Storage;

namespace Retaguardia.Economy
{
    /// <summary>Módulo económico: registra el catálogo, el estado de existencias y su contabilidad.</summary>
    public sealed class EconomyModule : IGameModule
    {
        public const string ModuleName = "ECONOMÍA";

        private readonly GameCatalog _catalog;

        public EconomyModule(GameCatalog catalog)
        {
            _catalog = Guard.NotNull(catalog, nameof(catalog));
        }

        public string Name => ModuleName;

        public void Install(GameManager game)
        {
            if (!game.Context.Services.Contains<GameCatalog>())
            {
                game.Context.Services.Register(_catalog);
            }

            EconomyState economy = game.Context.Services.Register(new EconomyState(_catalog.Items));
            game.Context.Services.Register(new StorageState(economy, _catalog.Facilities, game.Context.Modifiers));
            game.RegisterSystem(new EconomySystem());
            game.RegisterSystem(new StorageMonitorSystem());
        }
    }
}
