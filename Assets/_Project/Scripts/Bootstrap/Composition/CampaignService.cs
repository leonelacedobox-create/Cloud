using System;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Progression.Prestige;
using Retaguardia.Progression.Scenario;

namespace Retaguardia.Composition
{
    /// <summary>Resultado de la orden de campaña nueva (0.0.95).</summary>
    public sealed class NewCampaignOutcome
    {
        public bool Executed => Game != null;

        /// <summary>Motivo en texto de parte si no se ejecutó.</summary>
        public string Detail { get; internal set; } = string.Empty;

        /// <summary>Campaña nueva, ya arrancada con su escenario fijado (null si no se ejecutó).</summary>
        public GameManager Game { get; internal set; }

        public ScenarioDefinition Scenario { get; internal set; }
    }

    /// <summary>
    /// Campaña nueva por orden del mando (0.0.95), en C# puro: la comparten el anfitrión de Unity, la consola sin cabeza y
    /// las pruebas. A diferencia del repliegue no hay legado: la doctrina, el árbol, el cuadro de veteranos, las
    /// condecoraciones y la hoja de servicios empiezan de cero. La campaña en curso no se detiene aquí; el anfitrión la
    /// aparta en la ranura previa, la retira y archiva la nueva.
    /// </summary>
    public static class CampaignService
    {
        /// <summary>Semilla de una campaña nueva a partir de la de la campaña en curso y su minuto (determinista).</summary>
        public static ulong SeedFor(ulong previous, long minute)
        {
            return RegroupService.SeedFor(previous ^ 0x4E55455641UL, (int)Math.Min(int.MaxValue, Math.Max(1, minute + 1)));
        }

        /// <summary>Comprueba si se puede abrir una campaña nueva con <paramref name="scenarioId"/>, sin abrirla.</summary>
        public static bool Check(GameManager current, string scenarioId, out ScenarioDefinition scenario, out string detail)
        {
            scenario = null;
            GameCatalog catalog;
            if (current == null || current.State != GameState.Running || !current.Context.Services.TryGet(out catalog))
            {
                detail = "SIN CAMPAÑA EN CURSO";
                return false;
            }

            scenario = catalog.Scenarios.Find(scenarioId);
            if (scenario == null)
            {
                detail = "ESCENARIO DESCONOCIDO '" + (scenarioId ?? string.Empty) + "'";
                return false;
            }

            detail = string.Empty;
            return true;
        }

        /// <summary>
        /// Abre una campaña nueva con el escenario elegido: la crea con la fábrica del anfitrión (sus destinos de radio
        /// incluidos), con una semilla nueva y el escenario ya fijado, y la arranca. Llamar fuera del ciclo de simulación.
        /// </summary>
        public static NewCampaignOutcome Execute(GameManager current, Func<GameConfig, GameManager> factory, string scenarioId)
        {
            if (factory == null) throw new ArgumentNullException(nameof(factory));
            var outcome = new NewCampaignOutcome();
            ScenarioDefinition scenario;
            string detail;
            if (!Check(current, scenarioId, out scenario, out detail))
            {
                outcome.Detail = detail;
                return outcome;
            }

            long minute = current.CurrentTime.TotalSeconds / 60;
            PrestigeState prestige;
            int campaign = current.Context.Services.TryGet(out prestige) && prestige.Configured ? prestige.Campaign : 1;
            current.Log.Flash(LogChannel.Command, ScenarioState.Callsign, "CAMPAÑA " + campaign + " CERRADA SIN REPLIEGUE POR ORDEN DEL MANDO A LAS "
                + PrestigeState.Clock(minute) + ". NUEVA CAMPAÑA CON EL ESCENARIO " + scenario.Name + " (GRADO " + scenario.Grade
                + "), SIN LEGADO DE DOCTRINA NI HOJA DE SERVICIOS");

            GameConfig config = current.Config.Clone();
            config.Seed = SeedFor(current.Config.Seed, minute);
            config.InitialSpeed = current.Speed;
            config.Scenario = scenario.Id;
            GameManager next = factory(config);
            if (next == null) throw new InvalidOperationException("La fábrica no devolvió un núcleo.");
            next.Start();
            outcome.Game = next;
            outcome.Scenario = scenario;
            return outcome;
        }
    }
}
