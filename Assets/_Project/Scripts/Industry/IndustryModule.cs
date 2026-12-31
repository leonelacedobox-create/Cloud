using Retaguardia.Core;
using Retaguardia.Data;
using Retaguardia.Industry.Diagnostics;
using Retaguardia.Industry.Directorate;
using Retaguardia.Industry.Fuel;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Manual;
using Retaguardia.Industry.Planning;
using Retaguardia.Industry.Plants;
using Retaguardia.Industry.Power;
using Retaguardia.Industry.Recycling;
using Retaguardia.Industry.Telemetry;
using Retaguardia.Industry.Workshop;

namespace Retaguardia.Industry
{
    /// <summary>Industria de retaguardia: puestos manuales (0.0.7), planificación de cadena (0.0.9), líneas automáticas (0.0.11), red eléctrica de retaguardia (0.0.15), reciclaje de vainas (0.0.18), plantas con niveles y reformas por hitos (0.0.21), combustible y racionamiento (0.0.22), taller de fabricación y servicio técnico (0.0.23), diagnóstico automático de cuellos de botella (0.0.24), dirección de producción con competencias delegadas (0.0.25).</summary>
    public sealed class IndustryModule : IGameModule
    {
        public const string ModuleName = "INDUSTRIA";

        public string Name => ModuleName;

        public void Install(GameManager game)
        {
            GameCatalog catalog = game.Context.Services.Get<GameCatalog>();
            var manual = new ManualProductionState(catalog.Recipes);
            game.Context.Services.Register(manual);
            var book = new ChainOrderBook();
            game.Context.Services.Register(book);
            game.Context.Services.Register(new LineState(catalog.Lines, catalog.Recipes));
            PowerGridState grid = game.Context.Services.Register(new PowerGridState(catalog.Generators));
            // Carga de la red para el registrador de tendencias (0.0.74): demanda sobre potencia instalada.
            game.Context.Gauges.Register("ind.power.load", () => grid.CapacityKw > 0 ? grid.DemandKw / grid.CapacityKw : double.NaN);
            game.Context.Services.Register(new RecyclingState(catalog));
            game.Context.Services.Register(new PlantState(catalog.Plants));
            game.Context.Services.Register(new FuelState(catalog.MotorPool));
            game.Context.Services.Register(new ServiceState(catalog.Generators, catalog.MotorPool));
            game.Context.Services.Register(new ProductionPlanning(new RecipeGraph(catalog.Items, catalog.Recipes), manual, book));
            game.Context.Services.Register(new ProductionTelemetry(game.Context.Services.Get<Economy.EconomyState>().Base));
            game.Context.Services.Register(new DiagnosticsState());
            game.Context.Services.Register(new DirectorateState());
            game.RegisterSystem(new ChainDispatchSystem());
            game.RegisterSystem(new ManualProductionSystem());
            game.RegisterSystem(new CasingReturnSystem());
            game.RegisterSystem(new PowerSystem());
            game.RegisterSystem(new FuelSystem());
            game.RegisterSystem(new ServiceSystem());
            game.RegisterSystem(new PlantSystem());
            game.RegisterSystem(new LineSystem());
            game.RegisterSystem(new ProductionTelemetrySystem());
            game.RegisterSystem(new DiagnosticsSystem());
            game.RegisterSystem(new DirectorateSystem());
        }
    }
}
