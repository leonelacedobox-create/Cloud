using Retaguardia.Core;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Data;

namespace Retaguardia.Simulation.Weather
{
    /// <summary>
    /// Módulo del tiempo (0.0.81). Sin weather.json no instala nada; con <c>GameConfig.DynamicWeather</c> desactivado el
    /// tiempo se queda en el estado inicial del catálogo, sin efectos ni cambios.
    /// </summary>
    public sealed class WeatherModule : IGameModule
    {
        public const string ModuleName = "SECCIÓN METEOROLÓGICA";

        public string Name => ModuleName;

        public void Install(GameManager game)
        {
            Guard.NotNull(game, nameof(game));
            if (!game.Context.Services.TryGet(out GameCatalog catalog) || !catalog.HasWeather) return;
            var state = new WeatherState(catalog.Weather, game.Context.Modifiers, game.Config.DynamicWeather);
            state.RegisterGauges(game.Context.Gauges);
            game.Context.Services.Register(state);
            game.RegisterSystem(new WeatherSystem());
        }
    }
}
