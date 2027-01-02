using Retaguardia.Core;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Data;
using Retaguardia.Data.Items;
using Retaguardia.Economy.Costing;
using Retaguardia.Economy.Personnel;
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
            // Coste de fabricación por artículo (0.0.91): del catálogo, sin estado de partida.
            game.Context.Services.Register(new ProductionCost(_catalog));
            game.Context.Services.Register(new StorageState(economy, _catalog.Facilities, game.Context.Modifiers));
            game.RegisterSystem(new EconomySystem());
            game.RegisterSystem(new StorageMonitorSystem());

            // Personal de retaguardia (0.0.56): oficios, raciones y efectos sobre las estadísticas.
            RearPersonnelState rear = game.Context.Services.Register(new RearPersonnelState(_catalog, economy, game.Context.Modifiers, game.Context.GetRandomStream(RearPersonnelState.RandomStream)));
            game.Context.Services.Alias<IRearMorale>(rear);
            game.RegisterSystem(new RearPersonnelSystem());

            // Existencias de Base Central para el registrador de tendencias (0.0.74): stock:<artículo>.
            ItemCatalog items = _catalog.Items;
            game.Context.Gauges.RegisterFamily("stock:", id =>
            {
                if (!items.TryGet(id, out ItemId item)) return null;
                return () => economy.Base.Get(item);
            });
        }
    }
}
