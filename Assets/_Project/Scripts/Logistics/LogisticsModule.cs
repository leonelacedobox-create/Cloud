using Retaguardia.Core;
using Retaguardia.Data;
using Retaguardia.Economy;
using Retaguardia.Logistics.Air;
using Retaguardia.Logistics.Chain;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Depots;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Orders;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Logistics.Map;
using Retaguardia.Logistics.Repair;
using Retaguardia.Logistics.Radio;
using Retaguardia.Logistics.Salvage;
using Retaguardia.Logistics.Works;

namespace Retaguardia.Logistics
{
    /// <summary>
    /// Logística de retaguardia: muelle de expedición y paletización de cargas (0.0.19) y red de
    /// rutas del perímetro con su centro de control (0.0.26), parque móvil (0.0.27) y centro de
    /// convoyes con los depósitos de los puestos avanzados (0.0.28) y depósitos avanzados de
    /// transbordo en los nudos intermedios (0.0.32); sostenimiento diario de los puestos avanzados y
    /// órdenes permanentes de ruta que despachan convoyes solos según condiciones del mando (0.0.33);
    /// puente aéreo de helicópteros con aterrizaje o lanzamiento en paracaídas (0.0.34); taller del
    /// parque con reparación de chasis y revisiones periódicas (0.0.35).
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
            ConvoyState convoyState = game.Context.Services.Register(new ConvoyState(catalog, game.Context.Services.Get<EconomyState>()));
            // Convoyes en curso para el registrador de tendencias (0.0.74).
            game.Context.Gauges.Register("log.convoys.active", () => convoyState.Convoys.Count);
            game.RegisterSystem(new ConvoySystem());
            game.Context.Services.Register(new DepotState(catalog, game.Context.Services.Get<EconomyState>()));
            game.RegisterSystem(new DepotSystem());
            ConvoyState convoys = game.Context.Services.Get<ConvoyState>();
            OutpostState outposts = game.Context.Services.Register(new OutpostState(catalog, convoys, game.Context.Modifiers));
            game.Context.Services.Alias<ISectorSupply>(outposts);
            game.RegisterSystem(new OutpostSystem());
            game.Context.Services.Register(new RouteOrderState(catalog));
            game.RegisterSystem(new RouteOrderSystem());
            AirliftState air = game.Context.Services.Register(new AirliftState(catalog));
            game.RegisterSystem(new AirliftSystem());
            game.Context.Services.Register<ISectorInbound>(new OutpostInbound(convoys, air, game.Context.Services.Get<RouteNetworkState>(), game.Context.Services.Get<DockState>(),
                game.Context.Services.Get<FleetState>()));
            game.Context.Services.Register(new RepairState(catalog));
            game.Context.Services.Register(new MapIncidentLog());
            game.RegisterSystem(new RepairSystem());
            game.Context.Services.Register(new RoadWorksState(catalog));
            game.RegisterSystem(new RoadWorksSystem());
            game.Context.Services.Register(new SalvageState(catalog, game.Context.Services.Get<RouteNetworkState>()));
            game.RegisterSystem(new SalvageSystem());
            game.Context.Services.Register(new TransitRadioState(catalog, game.Context.Services.Get<RouteNetworkState>()));
            game.RegisterSystem(new TransitRadioSystem());
            game.Context.Services.Register(new SupplyChainState(catalog, game.Context.Services.Get<OutpostState>(), game.Context.Services.Get<DockState>()));
            game.RegisterSystem(new SupplyChainSystem());
            game.Context.Services.Register(new LogisticsStaffState(catalog));
            game.RegisterSystem(new LogisticsStaffSystem());
        }
    }
}
