using Retaguardia.Core;
using Retaguardia.Data;
using Retaguardia.Logistics.Dock;

namespace Retaguardia.Logistics
{
    /// <summary>Logística de retaguardia: muelle de expedición y paletización de cargas (0.0.19).</summary>
    public sealed class LogisticsModule : IGameModule
    {
        public const string ModuleName = "LOGÍSTICA";

        public string Name => ModuleName;

        public void Install(GameManager game)
        {
            GameCatalog catalog = game.Context.Services.Get<GameCatalog>();
            game.Context.Services.Register(new DockState(catalog));
            game.RegisterSystem(new DockSystem());
        }
    }
}
