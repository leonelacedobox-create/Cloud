using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;
using Retaguardia.Simulation.Weather;

namespace Retaguardia.Tests.EditMode
{
    /// <summary>
    /// 0.0.81: estados del tiempo (catálogo weather.json), sección meteorológica (cambios, previsión, avisos, efectos y
    /// persistencia), saturación de rutas por congestión, capas de color del plano y transiciones suaves.
    /// </summary>
    public sealed class WeatherTests
    {
        private static GameCatalog _catalog;

        private static GameCatalog Catalog => _catalog ?? (_catalog = GameCatalog.Load(new DirectoryCatalogSource(CatalogLocator.FindDirectory())));

        private static WeatherCatalog Weather => Catalog.Weather;

        private static WeatherDefinition Get(string id) => Weather.Get(id);

        /// <summary>Fase del día fija de las pruebas de estado: noche hasta las 06:00, alba a las 08:00, día a las 18:00, ocaso a las 20:00.</summary>
        private static DayPhase PhaseAt(long minute)
        {
            long h = ((minute % 1440) + 1440) % 1440 / 60;
            if (h < 6) return DayPhase.Night;
            if (h < 8) return DayPhase.Dawn;
            if (h < 18) return DayPhase.Day;
            if (h < 20) return DayPhase.Dusk;
            return DayPhase.Night;
        }

        private sealed class Bench
        {
            public readonly ModifierRegistry Modifiers = new ModifierRegistry();
            public readonly DeterministicRandom Rng;
            public readonly WeatherState State;
            public readonly List<string> Reports = new List<string>();
            public long Minute = 360;

            public Bench(bool dynamic = true, ulong seed = 81)
            {
                Rng = new DeterministicRandom(seed);
                State = new WeatherState(Weather, Modifiers, dynamic);
            }

            public void RunTo(long until)
            {
                while (Minute <= until)
                {
                    string r = State.Advance(Minute, PhaseAt(Minute), Rng, PhaseAt);
                    if (r.Length > 0) Reports.Add(r);
                    Minute++;
                }
            }
        }

        private static RestoreContext Context()
        {
            GameConfig config = new GameConfig().Freeze();
            var calendar = new CampaignCalendar(10, 60, config.CampaignStart, 6, 19);
            return new RestoreContext(new SimulationContext(config, new MilitaryLog(64, 0), calendar, new ManualClock(), new SystemScheduler()));
        }

        private static int CountLog(GameManager game, string fragment)
        {
            int n = 0;
            for (int i = 0; i < game.Log.Count; i++)
            {
                string m = game.Log[i].Message;
                if (m != null && m.Contains(fragment)) n++;
            }

            return n;
        }

        private static ulong Hash(WeatherState s)
        {
            var h = new StateHasher();
            s.WriteStateHash(h);
            return h.Value;
        }

        /// <summary>Pone el estado en curso por la vía de la partida guardada (sin atajos internos).</summary>
        private static void Force(WeatherState s, string current, long since, long until, string next)
        {
            JsonObject o = s.CaptureState();
            o.Set("started", true).Set("current", current).Set("since", since).Set("until", until).Set("next", next).Set("warned", false);
            s.RestoreState(JsonReader.ParseObject(JsonWriter.Write(o)), Context());
        }

        // ------------------------------------------------------------ Catálogo

        [Test]
        public void TheCatalogHoldsSevenStatesOpeningClearWithAGroundingStorm()
        {
            Assert.IsTrue(Catalog.HasWeather);
            Assert.AreEqual(7, Weather.Count);
            Assert.AreEqual("wx.clear", Weather.Initial.Id);
            Assert.AreEqual(0, Weather.Initial.Severity);
            Assert.AreEqual(0, Weather.Initial.Effects.Count, "Despejado no actúa sobre nada.");
            Assert.IsTrue(Weather.All.Count(d => d.Initial) == 1);
            WeatherDefinition storm = Get("wx.storm");
            Assert.IsTrue(storm.Grounded);
            Assert.AreEqual(3, storm.Severity);
            Assert.AreEqual(WeatherVisual.Storm, storm.Visual);
            Assert.AreEqual(-0.2, storm.Effect(StatKeys.LogisticsSpeed), 1e-12);
            Assert.AreEqual(1.5, storm.Effect(StatKeys.FortificationDecay), 1e-12);
            Assert.AreEqual(0, storm.Effect(StatKeys.AirThreat), 1e-12, "Sin efecto declarado, cero.");
            Assert.IsFalse(Weather.All.Where(d => d != storm).Any(d => d.Grounded), "Solo el temporal suspende vuelos.");
            CollectionAssert.AreEquivalent(new[] { DayPhase.Night, DayPhase.Dawn }, Get("wx.fog").Onset.ToArray());
            CollectionAssert.AreEquivalent(new[] { DayPhase.Dusk, DayPhase.Night }, Get("wx.frost").Onset.ToArray());
            Assert.IsTrue(Get("wx.fog").AllowsOnset(DayPhase.Dawn));
            Assert.IsFalse(Get("wx.fog").AllowsOnset(DayPhase.Day));
            Assert.IsTrue(Get("wx.rain").AllowsOnset(DayPhase.Day), "Sin fases de comienzo, cualquiera.");
            foreach (WeatherDefinition d in Weather.All)
            {
                Assert.LessOrEqual(d.MinHours, d.MaxHours, d.Id);
                Assert.IsTrue(d.Next.All(t => t.Target != null && t.Target != d), d.Id);
                Assert.That(d.Abbreviation.Length, Is.InRange(1, 5), d.Id);
            }

            Assert.AreEqual("+30 %", WeatherEffects.Percent(0.3));
            Assert.AreEqual("−15 %", WeatherEffects.Percent(-0.15));
            StringAssert.StartsWith("VELOCIDAD EN RUTA −20 %, VELOCIDAD EN PISTAS −45 %", WeatherEffects.Text(storm));
            Assert.AreEqual(string.Empty, WeatherEffects.Text(Weather.Initial));
            Assert.AreEqual("log.speed.track", StatKeys.TrackSpeed);
            Assert.AreEqual("log.air.grounded", StatKeys.AirGrounded);
            Assert.AreEqual("log.air.scatter", StatKeys.AirScatter);
            Assert.AreEqual("combat.fort.decay", StatKeys.FortificationDecay);
            Assert.IsTrue(StatKeys.IsKnown(StatKeys.FortificationDecay) && StatKeys.IsKnown(StatKeys.AirScatter));
        }

        [Test]
        public void ComposedClocksSpansPercentsLabelsAndEffectsSayWhatTheirStringsSay()
        {
            // 0.0.96: el plano compone la hora, la duración, los porcentajes y los efectos del tiempo. Dicen lo mismo
            // que las cadenas de siempre, también detrás de lo que ya haya en el compositor.
            var into = new Core.Text.TextComposer();
            for (long minute = -3000; minute <= 12000; minute++)
            {
                Assert.AreEqual(WeatherState.Clock(minute), WeatherState.AddClock(into.Begin(), minute).ToString(), "Hora " + minute);
                Assert.AreEqual(WeatherState.Stamp(minute), WeatherState.AddStamp(into.Begin(), minute).ToString(), "Sello " + minute);
                Assert.AreEqual(WeatherState.Span(minute), WeatherState.AddSpan(into.Begin(), minute).ToString(), "Duración " + minute);
            }

            foreach (long minute in new[] { 1L << 40, long.MaxValue / 2, 99 * 1440L + 1439 })
            {
                Assert.AreEqual(WeatherState.Stamp(minute), WeatherState.AddStamp(into.Begin(), minute).ToString(), "Sello " + minute);
                Assert.AreEqual(WeatherState.Span(minute), WeatherState.AddSpan(into.Begin(), minute).ToString(), "Duración " + minute);
            }

            Assert.AreEqual("PREVISTO 07:05 (EN 2 H)", WeatherState.AddSpan(WeatherState.AddClock(into.Begin().Add("PREVISTO "), 425).Add(" (EN "), 120).Add(')').ToString());
            for (int i = -25000; i <= 25000; i++)
            {
                double value = i / 10000.0;
                Assert.AreEqual(WeatherEffects.Percent(value), WeatherEffects.AddPercent(into.Begin(), value).ToString(), "Porcentaje " + value);
            }

            foreach (double value in new[] { 0.005, -0.005, 0.0049999, -0.0049999, 0.015, -0.015, 1e-12, -1e-12, -0.0 })
            {
                Assert.AreEqual(WeatherEffects.Percent(value), WeatherEffects.AddPercent(into.Begin(), value).ToString(), "Porcentaje " + value);
            }

            var stats = new List<string> { "stat.desconocida", "x", string.Empty };
            foreach (WeatherDefinition d in Weather.All)
            {
                foreach (StatModifier m in d.Effects) stats.Add(m.Stat);
            }

            foreach (System.Reflection.FieldInfo f in typeof(StatKeys).GetFields())
            {
                if (f.IsLiteral && f.FieldType == typeof(string)) stats.Add((string)f.GetRawConstantValue());
            }

            int known = 0;
            foreach (string stat in stats)
            {
                Assert.AreEqual("» " + WeatherEffects.Label(stat), WeatherEffects.AddLabel(into.Begin().Add("» "), stat).ToString(), stat);
                if (WeatherEffects.Label(stat) != stat.ToUpperInvariant()) known++;
            }

            Assert.Greater(known, 8, "Los rótulos conocidos y los que no.");
            int withEffects = 0;
            foreach (WeatherDefinition d in Weather.All)
            {
                Assert.AreEqual(WeatherEffects.Text(d), WeatherEffects.AddText(into.Begin(), d).ToString(), d.Id);
                Assert.AreEqual("» " + WeatherEffects.Text(d), WeatherEffects.AddText(into.Begin().Add("» "), d).ToString(), d.Id);
                if (WeatherEffects.Text(d).Contains(", ")) withEffects++;
            }

            Assert.AreEqual(string.Empty, WeatherEffects.AddText(into.Begin(), null).ToString());
            Assert.Greater(withEffects, 0, "Algún estado con varios efectos.");
            Assert.IsTrue(Weather.All.Any(d => WeatherEffects.Text(d).Length == 0), "Y alguno sin efectos.");
        }

        [Test]
        public void TheValidatorRejectsMalformedStates()
        {
            void Expect(string fragment, Action<List<JsonObject>> mutate)
            {
                var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
                JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Weather));
                List<JsonObject> entries = doc.GetArray("entries").Items.Select(v => v.AsObject()).ToList();
                mutate(entries);
                src.Set(CatalogDocuments.Weather, JsonWriter.Write(doc));
                var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
                StringAssert.Contains(fragment, ex.Message);
            }

            JsonObject ById(List<JsonObject> e, string id) => e.First(o => o.GetString("id") == id);
            JsonArray Next(params string[] targets)
            {
                var a = new JsonArray();
                foreach (string t in targets) a.Add(new JsonObject().Set("to", t).Set("weight", 1));
                return a;
            }

            JsonObject Effect(string stat, string kind, double value) => new JsonObject().Set("stat", stat).Set("kind", kind).Set("value", value);

            Expect("un cielo despejado no lleva gravedad", e => ById(e, "wx.clear").Set("severity", 1));
            Expect("solo un estado serio o grave suspende los vuelos", e => ById(e, "wx.rain").Set("grounded", true));
            Expect("el tiempo no actúa sobre 'ind.power'", e => ById(e, "wx.rain").GetArray("effects").Add(Effect("ind.power", "Percent", 0.1)));
            Expect("los efectos del tiempo son porcentajes", e => ById(e, "wx.fog").Set("effects", new JsonArray().Add(Effect("log.speed", "Multiply", 0.8))));
            Expect("fuera de reglamento (de −60 % a +200 %)", e => ById(e, "wx.fog").Set("effects", new JsonArray().Add(Effect("log.speed", "Percent", -0.9))));
            Expect("efecto repetido sobre 'log.speed'", e => ById(e, "wx.fog").GetArray("effects").Add(Effect("log.speed", "Percent", -0.1)));
            Expect("un estado con gravedad debe tener algún efecto", e => ById(e, "wx.wind").Set("effects", new JsonArray()));
            Expect("un estado no se sigue a sí mismo", e => ById(e, "wx.rain").Set("next", Next("wx.rain", "wx.clear")));
            Expect("estado siguiente desconocido 'wx.hail'", e => ById(e, "wx.rain").Set("next", Next("wx.hail", "wx.clear")));
            Expect("un estado inicial y solo uno", e => ById(e, "wx.overcast").Set("initial", true));
            Expect("el estado inicial no lleva fases de comienzo", e => ById(e, "wx.clear").Set("onset", new JsonArray().Add("Day")));
            Expect("duración fuera de reglamento", e => ById(e, "wx.storm").Set("hours", new JsonArray().Add(6).Add(3)));
            Expect("sin estado siguiente posible en la fase", e => ById(e, "wx.frost").Set("next", Next("wx.fog")));
            Expect("[wx.frost]: no se alcanza desde el estado inicial", e => ById(e, "wx.clear").Set("next", Next("wx.overcast", "wx.fog", "wx.wind")));
            Expect("[wx.storm]: no vuelve nunca al estado inicial", e =>
            {
                ById(e, "wx.storm").Set("next", Next("wx.rain"));
                ById(e, "wx.rain").Set("next", Next("wx.storm"));
            });
            Expect("abreviatura repetida 'LLUV'", e => ById(e, "wx.storm").Set("abbr", "LLUV"));
            Expect("falta la consecuencia principal", e => ById(e, "wx.fog").Set("summary", string.Empty));
        }

        // ------------------------------------------------------------ Sección meteorológica

        [Test]
        public void PickWeighsTheTransitionsAndHonoursTheOnsetPhases()
        {
            WeatherDefinition clear = Get("wx.clear");
            Assert.AreEqual("wx.overcast", WeatherState.Pick(clear, DayPhase.Day, 0).Id, "Primer peso, primera tirada.");
            Assert.AreEqual("wx.wind", WeatherState.Pick(clear, DayPhase.Day, 0.999).Id);
            var day = new HashSet<string>();
            var night = new HashSet<string>();
            for (int i = 0; i < 1000; i++)
            {
                day.Add(WeatherState.Pick(clear, DayPhase.Day, i / 1000.0).Id);
                night.Add(WeatherState.Pick(clear, DayPhase.Night, i / 1000.0).Id);
            }

            CollectionAssert.AreEquivalent(new[] { "wx.overcast", "wx.wind" }, day.ToArray(), "De día no hay niebla ni helada.");
            CollectionAssert.AreEquivalent(new[] { "wx.overcast", "wx.fog", "wx.frost", "wx.wind" }, night.ToArray());
            int overcast = Enumerable.Range(0, 1200).Count(i => WeatherState.Pick(clear, DayPhase.Night, i / 1200.0).Id == "wx.overcast");
            Assert.AreEqual(600, overcast, 1, "6 de 12 en peso de noche.");
            Assert.IsNull(WeatherState.Pick(null, DayPhase.Day, 0.5));
        }

        [Test]
        public void TheSectionOpensClearPlansChangesAndWarnsBeforeSevereWeather()
        {
            var b = new Bench();
            b.RunTo(360);
            Assert.AreEqual(1, b.Reports.Count);
            StringAssert.StartsWith("PARTE METEOROLÓGICO: DESPEJADO EN EL TEATRO DE OPERACIONES.", b.Reports[0]);
            Assert.IsTrue(b.State.Started && b.State.HasForecast);
            Assert.AreEqual(360, b.State.Since);
            Assert.That(b.State.Until - 360, Is.InRange(6 * 60L, 16 * 60L));
            StringAssert.Contains("PREVISTO HASTA LAS " + WeatherState.Clock(b.State.Until) + "; DESPUÉS, " + b.State.Next.Name, b.Reports[0]);
            Assert.IsTrue(b.State.Next.AllowsOnset(PhaseAt(b.State.Until)), "El siguiente puede empezar en la fase del cambio.");
            WeatherDefinition next = b.State.Next;
            long until = b.State.Until;
            b.RunTo(until - 1);
            Assert.AreSame(Weather.Initial, b.State.Current, "Sin cambio antes de la hora prevista.");
            b.RunTo(until);
            Assert.AreSame(next, b.State.Current, "Llega lo previsto, a la hora prevista.");
            Assert.AreEqual(until, b.State.Since);
            Assert.AreEqual(1, b.State.Changes);
            Assert.AreEqual(1, b.State.History.Count);
            Assert.AreEqual(until - 360, b.State.History[0].Minutes);

            // Diez jornadas: duraciones de catálogo, comienzos en su fase y un aviso por cada estado serio.
            b.RunTo(360 + 10 * 1440);
            Assert.Greater(b.State.Changes, 10);
            var spells = b.State.History.Reverse().ToList();
            for (int i = 0; i < spells.Count; i++)
            {
                WeatherSpell s = spells[i];
                Assert.That(s.Minutes, Is.InRange((long)Math.Max(30, Math.Round(s.Definition.MinHours * 60)), (long)Math.Round(s.Definition.MaxHours * 60)), s.Definition.Id);
                if (i > 0) Assert.IsTrue(s.Definition.AllowsOnset(PhaseAt(s.From)), s.Definition.Id + " en " + PhaseAt(s.From));
                if (i > 0) Assert.AreEqual(spells[i - 1].To, s.From, "Estados encadenados sin hueco.");
                if (i > 0) Assert.IsTrue(spells[i - 1].Definition.Next.Any(t => t.Target == s.Definition), "Solo transiciones del catálogo.");
            }

            int severe = b.Reports.Count(r => r.StartsWith("PARTE", StringComparison.Ordinal) && Weather.All.Any(d => d.Severity >= 2 && r.StartsWith("PARTE METEOROLÓGICO: " + d.Name + ".", StringComparison.Ordinal)));
            Assert.Greater(severe, 0, "En diez jornadas llega algún estado serio.");
            Assert.AreEqual(severe + (b.State.Warned ? 1 : 0), b.State.Warnings, "Un aviso por cada estado serio (y el del que está por llegar).");
            Assert.AreEqual(b.State.Warnings, b.Reports.Count(r => r.StartsWith("AVISO METEOROLÓGICO: ", StringComparison.Ordinal)));
            Assert.AreEqual(b.Reports.Count, b.State.Reports + b.State.Warnings);
            Assert.AreEqual(b.Minute - 360, Weather.All.Sum(d => b.State.MinutesIn(d)), "Cada minuto contado en un estado.");
            Assert.LessOrEqual(b.State.History.Count, WeatherState.HistorySpells);
        }

        [Test]
        public void TheEffectsOfTheCurrentStateRuleTheModifiersAndTheStormGroundsTheAirlift()
        {
            var b = new Bench();
            b.RunTo(360);
            Assert.IsFalse(b.Modifiers.HasSource(WeatherState.Source), "Despejado: ninguna fuente.");
            Force(b.State, "wx.storm", 400, 600, "wx.rain");
            Assert.AreSame(Get("wx.storm"), b.State.Current);
            Assert.IsTrue(b.State.Grounded);
            Assert.AreEqual(0.8, b.Modifiers.Factor(StatKeys.LogisticsSpeed), 1e-12);
            Assert.AreEqual(0.55, b.Modifiers.Factor(StatKeys.TrackSpeed), 1e-12);
            Assert.AreEqual(2.5, b.Modifiers.Factor(StatKeys.FortificationDecay), 1e-12);
            Assert.AreEqual(1, b.Modifiers.AdditiveOf(StatKeys.AirGrounded), 1e-12);
            b.Minute = 540;
            b.RunTo(599);
            Assert.AreEqual(0, b.State.Warnings, "La lluvia no es seria: sin aviso.");
            Assert.AreSame(Get("wx.storm"), b.State.Current);
            b.RunTo(600);
            Assert.AreSame(Get("wx.rain"), b.State.Current);
            Assert.IsFalse(b.State.Grounded);
            Assert.AreEqual(0, b.Modifiers.AdditiveOf(StatKeys.AirGrounded), 1e-12);
            Assert.AreEqual(1.3, b.Modifiers.Factor(StatKeys.AirScatter), 1e-12);
            StringAssert.Contains("SE REANUDAN LOS DESPEGUES DEL PUENTE AÉREO", b.Reports.Last());
            Force(b.State, "wx.clear", 700, 900, "wx.wind");
            Assert.IsFalse(b.Modifiers.HasSource(WeatherState.Source), "De vuelta a despejado, la fuente se retira.");
        }

        [Test]
        public void WithoutDynamicWeatherTheOpeningStateRulesInSilence()
        {
            var b = new Bench(false);
            b.RunTo(360 + 5 * 1440);
            Assert.IsTrue(b.State.Started);
            Assert.AreSame(Weather.Initial, b.State.Current);
            Assert.AreEqual(0, b.State.Changes);
            Assert.AreEqual(0, b.Reports.Count, "Sin tiempo cambiante, ni parte de apertura.");
            Assert.IsFalse(b.State.HasForecast);
            Assert.AreEqual(long.MaxValue, b.State.Until);
            Assert.IsFalse(b.Modifiers.HasSource(WeatherState.Source));
            Assert.AreEqual(5 * 1440 + 1, b.State.MinutesIn(Weather.Initial));
        }

        [Test]
        public void TheStateSurvivesSaveAndRestoreWithTheSameHashAndRecoversFromDamage()
        {
            var b = new Bench();
            b.RunTo(360 + 3 * 1440);
            JsonObject saved = JsonReader.ParseObject(JsonWriter.Write(b.State.CaptureState()));
            var copy = new Bench(false);
            RestoreContext context = Context();
            copy.State.RestoreState(saved, context);
            Assert.AreEqual(0, context.Warnings.Count, string.Join(" | ", context.Warnings));
            Assert.IsTrue(copy.State.Dynamic, "El régimen viaja con la partida, sea cual sea la configuración.");
            Assert.AreEqual(Hash(b.State), Hash(copy.State));
            Assert.AreSame(b.State.Current, copy.State.Current);
            Assert.AreEqual(b.State.History.Count, copy.State.History.Count);
            Assert.AreEqual(b.Modifiers.Factor(StatKeys.LogisticsSpeed), copy.Modifiers.Factor(StatKeys.LogisticsSpeed), 1e-12, "Efectos repuestos al cargar.");

            JsonObject damaged = JsonReader.ParseObject(JsonWriter.Write(b.State.CaptureState()));
            damaged.Set("current", "wx.hail").Set("next", "wx.sleet");
            var third = new Bench();
            var warn = Context();
            third.State.RestoreState(damaged, warn);
            Assert.AreSame(Weather.Initial, third.State.Current);
            Assert.AreEqual(2, warn.Warnings.Count);
            StringAssert.Contains("'wx.hail' RETIRADO DEL CATÁLOGO", warn.Warnings[0]);

            JsonObject noForecast = JsonReader.ParseObject(JsonWriter.Write(b.State.CaptureState()));
            noForecast.Remove("until");
            var fourth = new Bench();
            fourth.State.RestoreState(noForecast, Context());
            Assert.IsTrue(fourth.State.HasForecast, "Sin hora de cambio legible, se reprograma.");
            Assert.AreEqual(b.State.Minute + (long)Math.Round(b.State.Current.MaxHours * 60), fourth.State.Until);

            var fresh = new Bench();
            fresh.State.RestoreState(new JsonObject(), Context());
            Assert.IsFalse(fresh.State.Started, "Partida anterior a la 0.0.81: el tiempo abre en el primer ciclo.");
            fresh.RunTo(360);
            Assert.IsTrue(fresh.State.Started);
        }

        [Test]
        public void TheComposedGameKeepsWeatherAcrossALoadAndPinsItInTestConfigs()
        {
            GameConfig config = TestGames.Config();
            config.DynamicWeather = true;
            GameManager g = GameComposition.CreateGame(config, null, Catalog);
            GameManager pinned = GameComposition.CreateGame(TestGames.Config(), null, Catalog);
            try
            {
                g.Start();
                pinned.Start();
                int tps = g.Config.TicksPerSecond;
                WeatherState wx = g.Context.Services.Get<WeatherState>();
                Assert.IsFalse(wx.Started, "Abre en su primer ciclo.");
                g.Step(tps);
                Assert.IsTrue(wx.Started);
                StringAssert.StartsWith("PARTE METEOROLÓGICO: DESPEJADO", g.Log.FindLatestContaining("PARTE METEOROLÓGICO").Message);
                Assert.IsTrue(g.Context.Gauges.Has(WeatherState.SeverityGauge) && g.Context.Gauges.Has(WeatherState.HoursGauge));
                g.Step(2L * 1440 * tps + 37);
                Assert.Greater(wx.Changes, 1);
                RouteNetworkState network = g.Context.Services.Get<RouteNetworkState>();

                var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                Assert.IsTrue(saves.Save(g, SaveReason.Manual));
                LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg, null, Catalog), TestGames.Config());
                try
                {
                    Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                    Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                    Assert.AreEqual(g.ComputeStateHash(), load.Game.ComputeStateHash());
                    g.Step(1440L * tps);
                    load.Game.Step(1440L * tps);
                    Assert.AreEqual(g.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución del tiempo tras la carga.");
                    Assert.AreEqual(wx.Current.Id, load.Game.Context.Services.Get<WeatherState>().Current.Id);
                }
                finally
                {
                    load.Game?.Dispose();
                }

                pinned.Step(3L * 1440 * tps);
                WeatherState still = pinned.Context.Services.Get<WeatherState>();
                Assert.IsTrue(still.Started);
                Assert.AreEqual(0, still.Changes, "Las pruebas fijan el tiempo: ninguna existente cambia de resultado.");
                Assert.AreEqual(0, CountLog(pinned, "PARTE METEOROLÓGICO"));
                Assert.IsTrue(network != null);
            }
            finally
            {
                g.Dispose();
                pinned.Dispose();
            }
        }

        // ------------------------------------------------------------ Saturación de rutas

        [Test]
        public void RoutesSlowOnlyAboveTheirCapacityAndTrafficSurvivesALoad()
        {
            Assert.AreEqual(8, RoadClasses.Capacity(RoadClass.Highway));
            Assert.AreEqual(5, RoadClasses.Capacity(RoadClass.Road));
            Assert.AreEqual(3, RoadClasses.Capacity(RoadClass.Track));
            Assert.AreEqual(1, RoadClasses.CongestionFactor(RoadClass.Track, 3), 1e-12, "A plena capacidad, sin pérdida.");
            Assert.AreEqual(1 / (1 + 0.5 * (6 / 3.0 - 1)), RoadClasses.CongestionFactor(RoadClass.Track, 6), 1e-12);
            Assert.AreEqual(1, RoadClasses.CongestionFactor(RoadClass.Highway, 8), 1e-12);
            Assert.Less(RoadClasses.CongestionFactor(RoadClass.Road, 6), 1);
            Assert.AreEqual(0, RoadClasses.Load(RoadClass.Road, -2), 1e-12);
            Assert.AreEqual(MapLoadBand.Free, LogisticsMapModel.LoadBandOf(0.4));
            Assert.AreEqual(MapLoadBand.Dense, LogisticsMapModel.LoadBandOf(0.5));
            Assert.AreEqual(MapLoadBand.Dense, LogisticsMapModel.LoadBandOf(1.0));
            Assert.AreEqual(MapLoadBand.Saturated, LogisticsMapModel.LoadBandOf(1.2));

            GameManager g = GameComposition.CreateGame(TestGames.Config(), null, Catalog);
            try
            {
                g.Start();
                g.Context.Services.Get<Progression.Unlocks.UnlockState>().GrantSilently(RouteNetworkState.Unlock);
                g.Step(g.Config.TicksPerSecond);
                RouteNetworkState network = g.Context.Services.Get<RouteNetworkState>();
                Assert.IsTrue(Logistics.Convoys.ConvoySystem.IsUnlocked(g.Context, g.Context.Services.Get<Logistics.Fleet.FleetState>()));
                RouteEdgeState edge = network.Edges.First(e => e.Road == RoadClass.Road);
                double free = network.SpeedOn(edge, 60);
                JsonObject o = network.CaptureState();
                JsonObject e0 = o.GetArray("edges").Items.Select(v => v.AsObject()).First(x => x.GetString("id") == edge.Definition.Id);
                e0.Set("traffic", 10);
                network.RestoreState(JsonReader.ParseObject(JsonWriter.Write(o)), new RestoreContext(g.Context));
                Assert.AreEqual(10, edge.Traffic);
                Assert.AreEqual(2.0, edge.Load, 1e-12);
                Assert.AreEqual(free * RoadClasses.CongestionFactor(RoadClass.Road, 10), network.SpeedOn(edge, 60), 1e-9, "Diez convoyes en una carretera de cinco: marcha ×0,67.");
                Assert.AreEqual(10, JsonReader.ParseObject(JsonWriter.Write(network.CaptureState())).GetArray("edges").Items
                    .Select(v => v.AsObject()).First(x => x.GetString("id") == edge.Definition.Id).GetInt("traffic", 0));

                g.Context.Modifiers.SetSource("test.wx", new[] { new StatModifier(StatKeys.TrackSpeed, ModifierKind.Percent, -0.5) });
                g.Step(g.Config.TicksPerSecond);
                Assert.AreEqual(0.5, network.TrackFactor, 1e-12, "El firme de tierra lee su propia estadística cada minuto.");
                RouteEdgeState track = network.Edges.FirstOrDefault(e => e.Road == RoadClass.Track);
                if (track != null)
                {
                    double paved = network.SpeedOn(track, 60, RoadClass.Road);
                    Assert.Less(network.SpeedOn(track, 60) / RoadClasses.SpeedFactor(RoadClass.Track), paved / RoadClasses.SpeedFactor(RoadClass.Road) + 1e-9);
                }

                Assert.AreEqual(0, edge.Traffic, "Sin convoyes en marcha, el recuento del minuto la vacía.");
            }
            finally
            {
                g.Dispose();
            }
        }

        // ------------------------------------------------------------ Plano

        [Test]
        public void TheMapShadesRoutesByRiskLoadOrWeatherAndCarriesTheBulletin()
        {
            Assert.AreEqual(0, LogisticsMapModel.WeatherLevelOf(0, 0));
            Assert.AreEqual(1, LogisticsMapModel.WeatherLevelOf(0.08, 0));
            Assert.AreEqual(1, LogisticsMapModel.WeatherLevelOf(0, 0.1));
            Assert.AreEqual(2, LogisticsMapModel.WeatherLevelOf(0.3, 0));
            Assert.AreEqual(2, LogisticsMapModel.WeatherLevelOf(0.1, 0.3));
            Assert.AreEqual(0.2, LogisticsMapModel.WeatherSlowOf(Get("wx.storm"), false), 1e-12);
            Assert.AreEqual(1 - 0.8 * 0.55, LogisticsMapModel.WeatherSlowOf(Get("wx.storm"), true), 1e-12);
            Assert.AreEqual(0, LogisticsMapModel.WeatherSlowOf(Get("wx.clear"), true), 1e-12);
            Assert.AreEqual("SATURACIÓN", LogisticsMapModel.ShadeLabel(MapRouteShade.Load));
            Assert.AreEqual("CLIMA", LogisticsMapModel.ShadeLabel(MapRouteShade.Weather));

            GameConfig config = TestGames.Config();
            config.DynamicWeather = true;
            GameManager g = GameComposition.CreateGame(config, null, Catalog);
            try
            {
                g.Start();
                g.Context.Services.Get<Progression.Unlocks.UnlockState>().GrantSilently(RouteNetworkState.Unlock);
                g.Step(g.Config.TicksPerSecond);
                WeatherState wx = g.Context.Services.Get<WeatherState>();
                RouteNetworkState network = g.Context.Services.Get<RouteNetworkState>();
                var model = new LogisticsMapModel();
                model.Refresh(g);
                Assert.IsTrue(model.Visible && model.HasWeather);
                Assert.AreEqual("DESPEJADO", model.WeatherName);
                StringAssert.EndsWith(" · DESPEJADO", model.ClockText);
                Assert.AreEqual("SIN EFECTO SOBRE LAS OPERACIONES", model.WeatherEffectsText);
                StringAssert.StartsWith("PREVISTO " + wx.Next.Name + " HACIA LAS " + WeatherState.Clock(wx.Until), model.ForecastText);
                Assert.AreEqual("RED FLUIDA", model.LoadText);
                Assert.IsTrue(model.Edges.All(e => e.Shade == (int)e.Band), "Por omisión, color por riesgo.");
                int paint = model.PaintRevision;
                model.SetRouteShade(MapRouteShade.Weather);
                Assert.Greater(model.PaintRevision, paint);
                Assert.IsTrue(model.Edges.All(e => e.Shade == 0), "Despejado: todas verdes por clima.");

                Force(wx, "wx.storm", wx.Minute, wx.Minute + 180, "wx.rain");
                model.Refresh(g);
                Assert.AreEqual(3, model.WeatherSeverity);
                Assert.AreEqual(WeatherVisual.Storm, model.WeatherVisual);
                Assert.IsTrue(model.Grounded);
                StringAssert.Contains("DESPEGUES DEL PUENTE AÉREO SUSPENDIDOS", model.WeatherEffectsText);
                Assert.IsTrue(model.Edges.Where(e => !e.Unopened).All(e => e.WeatherLevel >= 1));
                Assert.IsTrue(model.Edges.Where(e => e.Track).All(e => e.WeatherLevel == 2), "Las pistas pierden más de un 30 %.");
                Assert.IsTrue(model.Edges.All(e => e.Shade == e.WeatherLevel));
                MapEdgeMark first = model.Edges.First();
                StringAssert.Contains(" · TEMP MARCHA −", first.Hint);
                model.Select(MapSelectionKind.Edge, first.Id);
                model.Refresh(g);
                Assert.IsTrue(model.SelectionLines.Any(l => l.StartsWith("CARGA 0/", StringComparison.Ordinal) && l.Contains("FLUIDA")));
                Assert.IsTrue(model.SelectionLines.Any(l => l.StartsWith("TIEMPO: TEMPORAL · MARCHA −", StringComparison.Ordinal)));

                model.SetRouteShade(MapRouteShade.Load);
                Assert.IsTrue(model.Edges.All(e => e.Shade == (int)e.LoadBand));
                RouteEdgeState edge = network.Edge(first.Id);
                JsonObject o = network.CaptureState();
                o.GetArray("edges").Items.Select(v => v.AsObject()).First(x => x.GetString("id") == first.Id).Set("traffic", edge.Capacity + 2);
                network.RestoreState(JsonReader.ParseObject(JsonWriter.Write(o)), new RestoreContext(g.Context));
                model.Refresh(g);
                MapEdgeMark busy = model.Edges.First(e => e.Id == first.Id);
                Assert.AreEqual(MapLoadBand.Saturated, busy.LoadBand);
                Assert.AreEqual(2, busy.Shade);
                Assert.Less(busy.Congestion, 1);
                Assert.AreEqual(1, model.SaturatedRoutes);
                Assert.AreEqual("1 RUTA SATURADA", model.LoadText);
                StringAssert.Contains("SATURADA (" + (edge.Capacity + 2) + "/" + edge.Capacity + ")", busy.Hint);
                Assert.IsTrue(model.SelectionLines.Any(l => l.Contains("POR CONGESTIÓN")));
            }
            finally
            {
                g.Dispose();
            }
        }

        [Test]
        public void MarksGlideFadeInAndOutAndSnapOnLongJumpsOrWithMotionOff()
        {
            var m = new MapMotion();
            m.BeginPass();
            m.Target(1, 0.10, 0.10);
            m.EndPass();
            double x, y, a;
            Assert.IsTrue(m.TryGet(1, out x, out y, out a));
            Assert.AreEqual(0.10, x, 1e-12, "Aparece en su sitio.");
            Assert.AreEqual(0, a, 1e-12, "Desde transparente.");
            Assert.IsTrue(m.Active);
            for (int i = 0; i < 60; i++) m.Step(1 / 60.0);
            m.TryGet(1, out x, out y, out a);
            Assert.AreEqual(1, a, 1e-12, "Opaca en un segundo.");
            Assert.IsFalse(m.Active, "En reposo no pide repintar.");

            m.BeginPass();
            m.Target(1, 0.15, 0.10);
            m.EndPass();
            Assert.IsTrue(m.Active);
            m.Step(MapMotion.PositionSeconds / 2);
            m.Step(MapMotion.PositionSeconds / 2);
            m.TryGet(1, out x, out y, out a);
            Assert.AreEqual(0.10 + 0.05 * (1 - Math.Exp(-1)), x, 1e-6, "Aproximación exponencial: el 63 % en una constante.");
            for (int i = 0; i < 120; i++) m.Step(1 / 60.0);
            m.TryGet(1, out x, out y, out a);
            Assert.AreEqual(0.15, x, 1e-12);
            Assert.IsFalse(m.Active);

            m.BeginPass();
            m.Target(1, 0.90, 0.80);
            m.EndPass();
            m.TryGet(1, out x, out y, out a);
            Assert.AreEqual(0.90, x, 1e-12, "Salto lejano: se coloca sin deslizar.");

            m.BeginPass();
            m.EndPass();
            Assert.AreEqual(1, m.Ghosts.Count, "Sale del plano: se desvanece.");
            Assert.AreEqual(1, m.Ghosts[0].Key);
            for (int i = 0; i < 60; i++) m.Step(1 / 60.0);
            Assert.AreEqual(0, m.Ghosts.Count);
            Assert.IsFalse(m.TryGet(1, out x, out y, out a));
            Assert.AreEqual(0, m.PointCount);

            Assert.AreEqual(0, m.Shade(7, 0), 1e-12, "Un tono nuevo empieza en su valor.");
            Assert.AreEqual(0, m.Shade(7, 2), 1e-12, "El cambio de tono no es instantáneo.");
            Assert.IsTrue(m.Active);
            for (int i = 0; i < 120; i++) m.Step(1 / 60.0);
            Assert.AreEqual(2, m.Shade(7, 2), 1e-12);
            Assert.IsFalse(m.Step(double.NaN));

            m.SetEnabled(false);
            m.BeginPass();
            m.Target(2, 0.2, 0.2);
            m.EndPass();
            m.TryGet(2, out x, out y, out a);
            Assert.AreEqual(1, a, 1e-12, "Sin transiciones, opaca al instante.");
            m.BeginPass();
            m.Target(2, 0.25, 0.2);
            m.EndPass();
            m.TryGet(2, out x, out y, out a);
            Assert.AreEqual(0.25, x, 1e-12);
            Assert.AreEqual(1, m.Shade(7, 1), 1e-12);
            m.BeginPass();
            m.EndPass();
            Assert.AreEqual(0, m.PointCount, "Sin transiciones, desaparece al instante.");
            Assert.IsFalse(m.Active);
            m.Clear();
            Assert.AreEqual(0, m.Ghosts.Count);
        }
    }
}
