using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;
using Retaguardia.Simulation.Calendar;

namespace Retaguardia.Headless
{
    /// <summary>
    /// Simulación sin cabeza: ejecuta el mismo núcleo que Unity (vía GameComposition) con
    /// un reloj de cuadros virtual y verifica el flujo operativo completo de la versión:
    /// cadencias x1/x2/x4, pausa, recorte de cuadros anómalos, ciclo día/noche y
    /// determinismo. Código de salida 0 = todas las verificaciones conformes.
    ///
    /// Uso: dotnet run --project Tools/Dotnet/Headless -- [--seed N] [--hours H] [--quiet] [--transcript ruta]
    /// </summary>
    internal static class Program
    {
        private const double FrameSeconds = 1.0 / 60.0;

        private static int Main(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            Options options;
            try
            {
                options = Options.Parse(args);
            }
            catch (ArgumentException ex)
            {
                Console.Error.WriteLine("ARGUMENTOS INVÁLIDOS: " + ex.Message);
                return 2;
            }

            var report = new Report();
            Console.WriteLine("== " + GameVersion.Label + " // SIMULACIÓN SIN CABEZA ==");

            GameManager game = CreateGame(options.Seed);
            var console = new TextWriterLogSink(Console.Out, ownsWriter: false,
                minimumPrecedence: options.Quiet ? Precedence.Priority : Precedence.Routine);
            game.Log.AddSink(console);
            TextWriterLogSink transcript = null;
            if (!string.IsNullOrEmpty(options.TranscriptPath))
            {
                transcript = TextWriterLogSink.OpenTranscript(options.TranscriptPath, "SIN CABEZA SEMILLA " + options.Seed);
                game.Log.AddSink(transcript);
            }

            game.Start();
            report.Check("Arranque: núcleo en operaciones", game.State == GameState.Running);

            // Fase 1: tiempo real emulado a 60 cuadros/s con cambios de cadencia.
            Console.WriteLine();
            Console.WriteLine("-- FASE 1: RELOJ EN TIEMPO REAL (60 CUADROS/S VIRTUALES) --");
            RunSegment(game, report, SimSpeed.X1, 30.0);
            RunSegment(game, report, SimSpeed.X2, 15.0);
            RunSegment(game, report, SimSpeed.Paused, 10.0);
            RunSegment(game, report, SimSpeed.X4, 15.0);

            long beforeHitch = game.Engine.CompletedTicks;
            game.SetSpeed(SimSpeed.X1);
            int hitchTicks = game.Update(3.0);
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "   CUADRO ANÓMALO DE 3.0 S A x1: {0} CICLOS (RECORTE A {1:0.00} S), {2:0.00} S DESCARTADOS",
                hitchTicks, game.Config.MaxFrameDeltaSeconds, game.Engine.ClampedRealSeconds));
            report.Check("Recorte de cuadro anómalo (<= 3 ciclos)", hitchTicks <= 3 && game.Engine.CompletedTicks - beforeHitch == hitchTicks);

            // Fase 2: avance directo hasta completar el horizonte de campaña.
            Console.WriteLine();
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "-- FASE 2: AVANCE DIRECTO HASTA {0} H DE CAMPAÑA --", options.Hours));
            long targetTicks = game.Calendar.TicksForCampaignSeconds(options.Hours * (long)CampaignTime.SecondsPerHour);
            long remaining = Math.Max(0, targetTicks - game.Engine.CompletedTicks);
            game.Step(remaining);
            report.Check("Horizonte alcanzado sin fallas", game.State == GameState.Running && game.Engine.CompletedTicks >= targetTicks);
            var calendar = game.Context.GetSystem<CampaignCalendarSystem>();
            long expectedDays = (game.CurrentTime.TotalSeconds / CampaignTime.SecondsPerDay) - game.Calendar.Start.Day;
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "   JORNADAS CERRADAS {0}, NOCHES RESISTIDAS {1}, FASE {2}",
                calendar.DaysCompleted, calendar.NightsEndured, calendar.CurrentPhase.ToLabel()));
            report.Check("Calendario: jornadas cerradas = " + expectedDays, calendar.DaysCompleted == expectedDays);
            report.Check("Calendario: fase coherente con la hora", calendar.CurrentPhase == game.CurrentPhase);
            var economySystem = game.Context.GetSystem<EconomySystem>();
            report.Check("Intendencia: un parte de existencias por amanecer", economySystem.DailyReports == calendar.NightsEndured);
            Console.WriteLine("   " + EconomySystem.BuildStockReport(game.Context.Services.Get<EconomyState>()));

            // Fase 3: determinismo.
            Console.WriteLine();
            Console.WriteLine("-- FASE 3: VERIFICACIÓN DE DETERMINISMO --");
            long reached = game.Engine.CompletedTicks;
            ulong hashRealtime = game.ComputeStateHash();
            ulong hashDirect = RunDirect(options.Seed, reached);
            ulong hashOtherSeed = RunDirect(options.Seed + 1, reached);
            Console.WriteLine("   HUELLA TIEMPO REAL : " + Hex(hashRealtime));
            Console.WriteLine("   HUELLA PASO DIRECTO: " + Hex(hashDirect));
            Console.WriteLine("   HUELLA SEMILLA +1  : " + Hex(hashOtherSeed));
            report.Check("Misma semilla, misma huella (tiempo real vs. paso directo)", hashRealtime == hashDirect);
            report.Check("Semilla distinta, huella distinta", hashRealtime != hashOtherSeed);

            // Fase 4: escenarios funcionales por módulo.
            Console.WriteLine();
            Console.WriteLine("-- FASE 4: ESCENARIOS FUNCIONALES --");
            FeatureScenarios.RunAll(report, options.Seed, options.Only);
            IntegrityWatch.Print(report);

            // Cierre.
            Console.WriteLine();
            game.Shutdown();
            report.Check("Cierre ordenado", game.State == GameState.Shutdown);
            transcript?.Dispose();

            PrintSummary(game, reached);
            return report.Print();
        }

        internal static GameManager CreateGame(ulong seed)
        {
            return CreateGameUnstarted(Config(seed));
        }

        /// <summary>
        /// Configuración de los escenarios calibrados: sin incidentes tácticos aleatorios (0.0.66), para que cada escenario
        /// mida solo sus sistemas frente a su CONTROL. El escenario de incidentes los activa.
        /// </summary>
        internal static GameConfig Config(ulong seed)
        {
            return new GameConfig { Seed = seed, RandomIncidents = false, DynamicWeather = false };
        }

        internal static GameManager CreateGameUnstarted(GameConfig config)
        {
            GameManager game = GameComposition.CreateGame(config, new IGameModule[] { new DiagnosticsModule() });
            game.Systems.AllocationProbe = GC.GetAllocatedBytesForCurrentThread;
            IntegrityWatch.Track(game);
            return game;
        }

        /// <summary>
        /// Anula el sostenimiento de los puestos (0.0.33) en escenarios que cuadran las existencias
        /// de los depósitos de los puestos con lo entregado por convoy.
        /// </summary>
        internal static GameManager NoUpkeep(GameManager game)
        {
            game.Context.Modifiers.SetSource("headless.upkeep", new[] { new StatModifier(StatKeys.OutpostUpkeep, ModifierKind.Multiply, 0) });
            return game;
        }

        private static ulong RunDirect(ulong seed, long ticks)
        {
            GameManager game = CreateGame(seed);
            game.Start();
            game.Step(ticks);
            ulong hash = game.ComputeStateHash();
            game.Shutdown();
            return hash;
        }

        private static void RunSegment(GameManager game, Report report, SimSpeed speed, double realSeconds)
        {
            game.SetSpeed(speed);
            long before = game.Engine.CompletedTicks;
            int frames = (int)Math.Round(realSeconds / FrameSeconds);
            for (int i = 0; i < frames; i++)
            {
                game.Update(FrameSeconds);
            }

            long executed = game.Engine.CompletedTicks - before;
            long expected = (long)Math.Round(realSeconds * speed.Multiplier() * game.Config.TicksPerSecond);
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "   SEGMENTO {0,-5} {1,5:0.0} S REALES -> {2,4} CICLOS (ESPERADO {3,4})  RELOJ {4}",
                speed.ToLabel(), realSeconds, executed, expected, game.CurrentTime));
            report.Check("Cadencia " + speed.ToLabel() + ": " + expected + " ciclos exactos", executed == expected);
        }

        private static void PrintSummary(GameManager game, long reached)
        {
            Console.WriteLine();
            Console.WriteLine("-- RESUMEN --");
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "   CICLOS COMPLETADOS : {0}", reached));
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "   RELOJ DE CAMPAÑA   : {0} ({1})", game.CurrentTime, game.CurrentPhase.ToLabel()));
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "   CICLOS DESCARTADOS : {0}", game.Engine.DroppedTicks));
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "   PARTES DE RADIO    : {0} (R {1} / P {2} / O {3} / Z {4}), {5} CONSOLIDADOS",
                game.Log.TotalPosted,
                game.Log.PostedWith(Precedence.Routine), game.Log.PostedWith(Precedence.Priority),
                game.Log.PostedWith(Precedence.Immediate), game.Log.PostedWith(Precedence.Flash),
                game.Log.TotalCoalesced));
            for (int i = 0; i < game.Systems.Count; i++)
            {
                SystemTiming timing = game.Systems.GetTiming(i);
                Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "   COSTE {0,-22} MEDIA {1,8:0.0000} MS  MÁX {2,8:0.0000} MS  MUESTRAS {3}  ASIGNADO {4,7:0.0} B/CICLO",
                    timing.Id, timing.AverageMs, timing.MaxMs, timing.Samples, timing.Samples > 0 ? timing.AllocatedBytes / (double)timing.Samples : 0));
            }
        }

        private static string Hex(ulong value)
        {
            return value.ToString("X16", CultureInfo.InvariantCulture);
        }

        private sealed class Options
        {
            public ulong Seed = GameConfig.DefaultSeed;
            public int Hours = 48;
            public bool Quiet;
            public string TranscriptPath;
            public string Only;

            public static Options Parse(string[] args)
            {
                var options = new Options();
                for (int i = 0; i < args.Length; i++)
                {
                    switch (args[i])
                    {
                        case "--seed":
                            options.Seed = ulong.Parse(Next(args, ref i), CultureInfo.InvariantCulture);
                            break;
                        case "--hours":
                            options.Hours = int.Parse(Next(args, ref i), CultureInfo.InvariantCulture);
                            if (options.Hours < 1 || options.Hours > 24 * 365)
                            {
                                throw new ArgumentException("--hours fuera de rango [1, 8760].");
                            }

                            break;
                        case "--stress-hours":
                            FeatureScenarios.StressHours = int.Parse(Next(args, ref i), CultureInfo.InvariantCulture);
                            if (FeatureScenarios.StressHours < 1 || FeatureScenarios.StressHours > 1000)
                            {
                                throw new ArgumentException("--stress-hours fuera de rango [1, 1000].");
                            }

                            break;
                        case "--only":
                            options.Only = Next(args, ref i);
                            break;
                        case "--quiet":
                            options.Quiet = true;
                            break;
                        case "--transcript":
                            options.TranscriptPath = Path.GetFullPath(Next(args, ref i));
                            break;
                        default:
                            throw new ArgumentException("opción desconocida '" + args[i] + "'.");
                    }
                }

                return options;
            }

            private static string Next(string[] args, ref int i)
            {
                if (i + 1 >= args.Length)
                {
                    throw new ArgumentException("falta valor para " + args[i] + ".");
                }

                return args[++i];
            }
        }
    }

    /// <summary>
    /// Módulo de diagnóstico exclusivo de la simulación sin cabeza: una sonda que consume
    /// azar y acumula estado, para que la verificación de determinismo cubra los flujos
    /// de azar antes de que existan sistemas de juego que los usen.
    /// </summary>
    internal sealed class DiagnosticsModule : IGameModule
    {
        public string Name => "DIAGNÓSTICO";

        public void Install(GameManager game)
        {
            game.RegisterSystem(new DeterminismProbeSystem());
        }
    }

    internal sealed class DeterminismProbeSystem : SimulationSystemBase, IStateHashContributor, ISaveParticipant
    {
        private DeterministicRandom _random;
        private double _accumulator;
        private long _events;

        public override string Id => "diag.probe";

        public override string DisplayName => "SONDA DE DETERMINISMO";

        public override SimulationPhase Phase => SimulationPhase.Reporting;

        protected override void OnInitialize()
        {
            _random = Context.GetRandomStream(Id);
        }

        public override void Tick(in TickContext tick)
        {
            _accumulator += _random.NextDouble() * tick.DeltaSeconds;
            if (_random.Chance(0.01))
            {
                _events++;
            }
        }

        public string SaveKey => Id;

        public JsonObject CaptureState() => new JsonObject().Set("acc", _accumulator).Set("events", _events);

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            _accumulator = state.GetDouble("acc");
            _events = state.GetLong("events");
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(_accumulator).Add(_events);
        }
    }
}
