using Retaguardia.Core;
using Retaguardia.Data.Definitions;
using Retaguardia.Progression.Scenario;

namespace Retaguardia.Composition
{
    /// <summary>
    /// Elección del escenario al abrir una campaña nueva (0.0.95), en C# puro: el anfitrión de Unity mantiene la campaña en
    /// pausa mientras el escenario se puede elegir y, al confirmarlo, la orden se ejecuta en un ciclo propio para que la
    /// campaña arranque ya con sus existencias y sus reglas, sea cual sea la velocidad al abrir.
    /// </summary>
    public static class ScenarioService
    {
        /// <summary>La campaña espera la elección del escenario: no ha corrido ningún ciclo y el catálogo ofrece más de uno.</summary>
        public static bool Awaiting(GameManager game)
        {
            ScenarioState s;
            return game != null && game.State == GameState.Running && game.Context.Services.TryGet(out s) && s.Selectable && s.Catalog.Scenarios.Count > 1;
        }

        /// <summary>Escenario en curso de la campaña (null sin catálogo de escenarios).</summary>
        public static ScenarioDefinition CurrentOf(GameManager game)
        {
            ScenarioState s;
            return game != null && game.Context.Services.TryGet(out s) ? s.Current : null;
        }

        /// <summary>
        /// Fija el escenario de la campaña que espera la elección y corre su primer ciclo. Devuelve si quedó fijado; si no, el
        /// motivo en texto de parte y la campaña sigue esperando. Llamar fuera del ciclo de simulación.
        /// </summary>
        public static bool Confirm(GameManager game, string scenarioId, out string detail)
        {
            ScenarioState s;
            if (game == null || game.State != GameState.Running || !game.Context.Services.TryGet(out s))
            {
                detail = "SIN CAMPAÑA EN CURSO";
                return false;
            }

            ScenarioDefinition scenario;
            if (s.CanSelect(scenarioId, out scenario, out detail) != ScenarioResult.Ok) return false;
            var order = new SelectScenarioCommand(scenarioId);
            game.Enqueue(order);
            game.Step(1);
            detail = order.Result == ScenarioResult.Ok ? "ESCENARIO FIJADO: " + scenario.Name : order.Detail;
            return order.Result == ScenarioResult.Ok;
        }
    }
}
