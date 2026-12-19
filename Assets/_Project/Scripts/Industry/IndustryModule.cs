using Retaguardia.Core;
using Retaguardia.Data;
using Retaguardia.Industry.Manual;

namespace Retaguardia.Industry
{
    /// <summary>Industria de retaguardia: puestos manuales (0.0.7); líneas automáticas en la fase 2.</summary>
    public sealed class IndustryModule : IGameModule
    {
        public const string ModuleName = "INDUSTRIA";

        public string Name => ModuleName;

        public void Install(GameManager game)
        {
            GameCatalog catalog = game.Context.Services.Get<GameCatalog>();
            game.Context.Services.Register(new ManualProductionState(catalog.Recipes));
            game.RegisterSystem(new ManualProductionSystem());
        }
    }
}
