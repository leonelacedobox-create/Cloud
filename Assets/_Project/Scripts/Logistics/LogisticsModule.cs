using Retaguardia.Core;
using Retaguardia.Data;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Logistics
{
    /// <summary>
    /// Logística de retaguardia: muelle de expedición y paletización de cargas (0.0.19) y red de
    /// rutas del perímetro con su centro de control (0.0.26) y parque móvil (0.0.27).
    /// </summary>
    public sealed class LogisticsModule : IGameModule
    {
        public const string ModuleName = "LOGÍSTICA";

        public string Name => ModuleName;

        public void Install(GameManager game)
        {
            GameCatalog catalog = game.Context.Services.Get<GameCatalog>();
            game.Context.Services.Register(new DockState(catalog));
            game.RegisterSystem(new DockSystem());
            game.Context.Services.Register(new RouteNetworkState(catalog));
            game.RegisterSystem(new RouteNetworkSystem());
            game.Context.Services.Register(new FleetState(catalog));
            game.RegisterSystem(new FleetSystem());
        }
    }
}
