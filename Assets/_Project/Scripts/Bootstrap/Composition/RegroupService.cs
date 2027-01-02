using System;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Data.Definitions;
using Retaguardia.Progression.Prestige;
using Retaguardia.Progression.Scenario;

namespace Retaguardia.Composition
{
    /// <summary>Resultado de la confirmación del repliegue estratégico (0.0.60).</summary>
    public sealed class RegroupOutcome
    {
        public RegroupResult Result { get; internal set; } = RegroupResult.NotReady;

        /// <summary>Motivo en texto de parte si no se ejecutó.</summary>
        public string Detail { get; internal set; } = string.Empty;

        /// <summary>Campaña nueva, ya arrancada y con el legado aplicado (null si no se ejecutó).</summary>
        public GameManager Game { get; internal set; }

        /// <summary>Lo que pasó a la campaña nueva.</summary>
        public PrestigeLegacy Legacy { get; internal set; }

        public bool Executed => Result == RegroupResult.Ok && Game != null;
    }

    /// <summary>
    /// Servicio de repliegue estratégico (0.0.60), en C# puro: lo comparten el host de Unity, la consola sin
    /// cabeza y las pruebas. Confirma la solicitud en curso de una campaña, la cierra con su línea en la hoja de
    /// servicios y crea la campaña siguiente con la fábrica del host (sus destinos de radio incluidos), con una
    /// semilla derivada del número de campaña, y le aplica el legado: el de cada <see cref="ILegacyParticipant"/>
    /// (doctrina codificada, 0.0.61) y después la hoja de servicios y los artículos que se conservan. La campaña
    /// cerrada no se detiene aquí: el host la retira y archiva la nueva.
    /// </summary>
    public static class RegroupService
    {
        /// <summary>Semilla de la campaña n a partir de la semilla de la anterior (determinista, SplitMix64).</summary>
        public static ulong SeedFor(ulong previous, int campaign)
        {
            ulong z = previous + 0x9E3779B97F4A7C15UL * (ulong)Math.Max(1, campaign);
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        /// <summary>Comprueba si la campaña puede confirmar ahora el repliegue, sin ejecutarlo.</summary>
        public static RegroupResult Check(GameManager game, out string detail)
        {
            PrestigeState state;
            if (game == null || game.State != GameState.Running || !game.Context.Services.TryGet(out state) || !state.Configured)
            {
                detail = "REPLIEGUE NO DISPONIBLE";
                return RegroupResult.NotReady;
            }

            return state.CanConfirm(MinuteOf(game), out detail);
        }

        /// <summary>
        /// Confirma el repliegue: si la solicitud sigue en plazo y la campaña cumple los mínimos, crea la campaña
        /// siguiente con <paramref name="factory"/>, la arranca y le aplica el legado. Llamar fuera del ciclo de
        /// simulación.
        /// </summary>
        public static RegroupOutcome Execute(GameManager game, Func<GameConfig, GameManager> factory) => Execute(game, factory, null);

        /// <summary>
        /// Como <see cref="Execute(GameManager, Func{GameConfig, GameManager})"/>, con el escenario de la campaña siguiente
        /// (0.0.95): nulo o vacío conserva el de la campaña que se cierra; un escenario que el catálogo no tiene también.
        /// </summary>
        public static RegroupOutcome Execute(GameManager game, Func<GameConfig, GameManager> factory, string nextScenario)
        {
            if (factory == null) throw new ArgumentNullException(nameof(factory));
            var outcome = new RegroupOutcome();
            string detail;
            outcome.Result = Check(game, out detail);
            outcome.Detail = detail;
            if (outcome.Result != RegroupResult.Ok)
            {
                if (game != null && game.State == GameState.Running)
                {
                    game.Log.Routine(LogChannel.Command, PrestigeState.Callsign, "REPLIEGUE NO EJECUTADO: " + detail);
                }

                return outcome;
            }

            PrestigeState state = game.Context.Services.Get<PrestigeState>();
            long now = MinuteOf(game);
            PrestigeLegacy legacy = state.BuildLegacy(now);
            ScenarioState scenario;
            string closing = game.Context.Services.TryGet(out scenario) && scenario.Current != null ? scenario.Current.Id : string.Empty;
            legacy.NoteScenario(closing);
            string opening = closing;
            if (scenario != null && !string.IsNullOrEmpty(nextScenario) && scenario.Catalog.Find(nextScenario) != null) opening = nextScenario;
            legacy.NextScenario = opening;
            var services = game.Context.Services.All;
            for (int i = 0; i < services.Count; i++)
            {
                if (!(services[i] is ILegacyParticipant p)) continue;
                JsonObject carry = p.CaptureLegacy();
                if (carry != null) legacy.SetCarry(p.LegacyKey, carry);
            }

            game.Log.Flash(LogChannel.Command, PrestigeState.Callsign, "REPLIEGUE ESTRATÉGICO EJECUTADO A LAS " + PrestigeState.Clock(now)
                + ". CAMPAÑA " + state.Campaign + " CERRADA TRAS " + state.Days + " JORNADAS CON " + legacy.Earned
                + " EXPEDIENTES DE DOCTRINA. LA RETAGUARDIA SE REPLIEGA A LA LÍNEA DE PARTIDA");
            ScenarioDefinition upcoming = scenario != null ? scenario.Catalog.Find(opening) : null;
            if (upcoming != null)
            {
                game.Log.Routine(LogChannel.Command, PrestigeState.Callsign, "LA CAMPAÑA " + legacy.NextCampaign + " SE ABRE CON EL ESCENARIO " + upcoming.Name
                    + " (GRADO " + upcoming.Grade + (opening == closing ? ", EL MISMO DE LA CAMPAÑA CERRADA)" : ")"));
            }

            GameConfig config = game.Config.Clone();
            config.Seed = SeedFor(game.Config.Seed, legacy.NextCampaign);
            config.InitialSpeed = game.Speed;
            config.Scenario = opening;
            GameManager next = factory(config);
            if (next == null) throw new InvalidOperationException("La fábrica no devolvió un núcleo.");
            next.Start();
            var nextServices = next.Context.Services.All;
            for (int i = 0; i < nextServices.Count; i++)
            {
                JsonObject carry;
                if (nextServices[i] is ILegacyParticipant p && legacy.Carry.TryGetValue(p.LegacyKey, out carry)) p.ApplyLegacy(carry);
            }

            PrestigeState fresh;
            if (next.Context.Services.TryGet(out fresh)) fresh.ApplyLegacy(legacy);
            outcome.Game = next;
            outcome.Legacy = legacy;
            return outcome;
        }

        private static long MinuteOf(GameManager game) => game.CurrentTime.TotalSeconds / 60;
    }
}
