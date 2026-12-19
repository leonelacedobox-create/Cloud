using Retaguardia.Core;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Simulation.Calendar;

namespace Retaguardia.Simulation
{
    /// <summary>
    /// Módulo de simulación transversal: subsistemas de entorno que el resto de módulos
    /// consultan (calendario de campaña; más adelante clima, eventos globales e
    /// inteligencia).
    /// </summary>
    public sealed class SimulationModule : IGameModule
    {
        public const string ModuleName = "SIMULACIÓN";

        public string Name => ModuleName;

        public void Install(GameManager game)
        {
            Guard.NotNull(game, nameof(game));
            game.RegisterSystem(new CampaignCalendarSystem());
        }
    }
}
