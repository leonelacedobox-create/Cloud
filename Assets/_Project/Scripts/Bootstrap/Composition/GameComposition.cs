using System.Collections.Generic;
using Retaguardia.Combat;
using Retaguardia.Core;
using Retaguardia.Data;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Logistics;
using Retaguardia.Progression;
using Retaguardia.Simulation;
using Retaguardia.Simulation.Integrity;
using Retaguardia.Simulation.Records;
using Retaguardia.Simulation.Trends;
using Retaguardia.Simulation.Weather;

namespace Retaguardia.Composition
{
    /// <summary>
    /// Raíz de composición en C# puro: única pieza que conoce todos los módulos de juego.
    /// La comparten el host de Unity, la consola sin cabeza y las pruebas, de modo que
    /// los tres ejecutan exactamente el mismo juego.
    /// </summary>
    public static class GameComposition
    {
        /// <summary>Módulos de la partida estándar, en orden de instalación.</summary>
        public static IReadOnlyList<IGameModule> CreateDefaultModules(GameCatalog catalog)
        {
            return new IGameModule[]
            {
                new SimulationModule(),
                new EconomyModule(catalog),
                new WeatherModule(),
                new ProgressionModule(),
                new IndustryModule(),
                new LogisticsModule(),
                new CombatModule(),
                new TrendModule(),
                new RecordModule(),
                new IntegrityModule(),
            };
        }

        /// <summary>
        /// Crea un núcleo con los módulos estándar y, opcionalmente, módulos adicionales
        /// (diagnóstico, pruebas). No lo arranca: el host añade sus destinos de radio y
        /// después llama a <see cref="GameManager.Start"/>.
        /// </summary>
        public static GameManager CreateGame(GameConfig config = null, IEnumerable<IGameModule> extraModules = null,
            GameCatalog catalog = null)
        {
            var game = new GameManager(config ?? new GameConfig());
            IReadOnlyList<IGameModule> modules = CreateDefaultModules(catalog ?? GameCatalog.LoadDefault());
            for (int i = 0; i < modules.Count; i++)
            {
                game.Install(modules[i]);
            }

            if (extraModules != null)
            {
                foreach (IGameModule module in extraModules)
                {
                    game.Install(module);
                }
            }

            return game;
        }
    }
}
