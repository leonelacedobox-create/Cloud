using Retaguardia.Core;
using Retaguardia.Core.Diagnostics;

namespace Retaguardia.Simulation.Integrity
{
    /// <summary>
    /// Módulo de la vigilancia de integridad (0.0.89). Se instala el último, con todos los servicios ya registrados; no
    /// depende de ningún catálogo.
    /// </summary>
    public sealed class IntegrityModule : IGameModule
    {
        public const string ModuleName = "VIGILANCIA DE INTEGRIDAD";

        public string Name => ModuleName;

        public void Install(GameManager game)
        {
            Guard.NotNull(game, nameof(game));
            game.Context.Services.Register(new IntegrityState(game.Context.Modifiers));
            game.RegisterSystem(new IntegritySystem());
        }
    }
}
