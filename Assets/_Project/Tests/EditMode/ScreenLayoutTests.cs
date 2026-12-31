using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Core.Json;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem.Settings;

namespace Retaguardia.Tests.EditMode
{
    /// <summary>0.0.84: display.json, disposición de la consola por pantalla y modos de ventana.</summary>
    public sealed class ScreenLayoutTests
    {
        private static GameCatalog _catalog;

        private static GameCatalog Catalog => _catalog ?? (_catalog = GameCatalog.Load(new DirectoryCatalogSource(CatalogLocator.FindDirectory())));

        private static DisplayCatalog Display => Catalog.Display;

        private static InMemoryCatalogSource ProjectCopy() => new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));

        private const int Tabs = 11;

        private static ScreenArrangement Solve(int w, int h, int percent = 100) => ScreenLayout.Solve(Display, w, h, percent, Tabs, null);

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void TheCatalogDefinesTheFrameContiguousBandsAndTheWindowModes()
        {
            Assert.IsTrue(Catalog.HasDisplay);
            DisplayDefinition f = Display.Frame;
            Assert.AreEqual(1920, f.ReferenceWidth);
            Assert.AreEqual(1080, f.ReferenceHeight);
            Assert.AreEqual(1024, f.MinWidth);
            Assert.AreEqual(640, f.MinHeight);
            Assert.AreEqual(0.9, ScreenLayout.FloorScale(f), 1e-9, "9 px de pantalla para el cuerpo de 10 px.");

            Assert.AreEqual(6, Display.Aspects.Count);
            Assert.AreEqual(0, Display.Aspects[0].MinAspect);
            for (int i = 1; i < Display.Aspects.Count; i++) Assert.AreEqual(Display.Aspects[i - 1].MaxAspect, Display.Aspects[i].MinAspect);
            Assert.GreaterOrEqual(Display.Aspects[Display.Aspects.Count - 1].MaxAspect, 10);

            Assert.AreEqual(new[] { "full", "window", "compact" }, Display.Windows.Select(w => w.SettingValue).ToArray());
            SettingDefinition setting = Catalog.Settings.First(s => s.Id == SettingIds.Window);
            Assert.AreEqual(SettingKind.Choice, setting.Kind);
            Assert.AreEqual("full", setting.DefaultValue);
            CollectionAssert.AreEquivalent(Display.Windows.Select(w => w.SettingValue), setting.Options.Select(o => o.Value));
        }

        [TestCase(1080, 1920, "scr.vertical")]
        [TestCase(1024, 768, "scr.43")]
        [TestCase(1280, 1024, "scr.43")]
        [TestCase(1440, 900, "scr.1610")]
        [TestCase(2880, 1920, "scr.1610")]
        [TestCase(1366, 768, "scr.169")]
        [TestCase(1920, 1080, "scr.169")]
        [TestCase(2560, 1080, "scr.219")]
        [TestCase(3440, 1440, "scr.219")]
        [TestCase(3840, 1600, "scr.219")]
        [TestCase(3840, 1080, "scr.329")]
        [TestCase(5120, 1440, "scr.329")]
        public void EveryCommonScreenFallsInItsBand(int w, int h, string band)
        {
            Assert.AreEqual(band, Solve(w, h).Aspect.Id);
        }

        [Test]
        public void TheValidatorRejectsBrokenDisplayCatalogs()
        {
            StringAssert.Contains("no empieza donde acaba", Broken(e => Entry(e, "scr.169").Set("aspect", Pair(1.72, 1.95))));
            StringAssert.Contains("más de un marco", Broken(e =>
            {
                JsonObject copy = JsonReader.ParseObject(JsonWriter.Write(Entry(e, "scr.frame")));
                copy.Set("id", "scr.frame2");
                copy.Set("abbr", "MARCO2");
                e.Add(copy);
            }));
            StringAssert.Contains("solo para panorámicas", Broken(e => Entry(e, "scr.169").Set("radio", "Side")));
            StringAssert.Contains("por debajo del mínimo admitido", Broken(e => Entry(e, "win.compact").Set("size", Pair(800, 600))));
            StringAssert.Contains("medida fija o fracción", Broken(e => Entry(e, "win.window").Set("size", Pair(1280, 800))));
            StringAssert.Contains("suba el cuerpo de letra", Broken(e => Entry(e, "scr.frame").Set("textFloor", 16)));
            StringAssert.Contains("lienzo mínimo", Broken(e => Entry(e, "scr.frame").Set("frameReserve", 200)));

            // Un modo de ventana sin opción en el ajuste, y al revés.
            InMemoryCatalogSource src = ProjectCopy();
            JsonObject settings = JsonReader.ParseObject(src.Get(CatalogDocuments.Settings));
            JsonObject window = Entry(settings.GetArray("entries"), SettingIds.Window);
            JsonArray options = window.GetArray("options");
            var kept = new JsonArray();
            for (int i = 0; i < options.Count - 1; i++) kept.Add(options[i]);
            window.Set("options", kept);
            src.Set(CatalogDocuments.Settings, JsonWriter.Write(settings));
            var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            StringAssert.Contains("no ofrece la opción 'compact'", ex.Message);
        }

        // ---------------------------------------------------------------- Disposición

        [Test]
        public void TheReferenceScreenGetsTheReferenceLayout()
        {
            ScreenArrangement a = Solve(1920, 1080);
            Assert.AreEqual(1.0, a.Scale, 1e-9);
            Assert.AreEqual(1920, a.LogicalWidth, 1e-9);
            Assert.AreEqual(1080, a.LogicalHeight, 1e-9);
            Assert.AreEqual(RadioDock.Bottom, a.Radio);
            Assert.IsFalse(a.CompactTabs);
            Assert.AreEqual(0, a.Step);
            Assert.IsTrue(a.Fits);
            Assert.IsFalse(a.Floored || a.Limited || a.BelowMinimum);
            Assert.AreEqual(Math.Floor((1080 - 60 - 36) * 0.30), a.RadioSize);
            Assert.AreEqual(10.0, a.SmallestText, 1e-9);
            StringAssert.StartsWith("PANTALLA 1920×1080 · 16:9 · ESCALA 1.00 · LIENZO 1920×1080 · RADIO INFERIOR · SECCIONES COMPLETAS", a.Summary);

            // 4K: el mismo lienzo al doble de densidad.
            ScreenArrangement k = Solve(3840, 2160);
            Assert.AreEqual(2.0, k.Scale, 1e-9);
            Assert.AreEqual(1920, k.LogicalWidth, 1e-9);
            Assert.AreEqual(20.0, k.SmallestText, 1e-9);
        }

        [Test]
        public void SmallScreensAndLowScalesKeepTheTextLegible()
        {
            foreach (int[] r in new[] { new[] { 1280, 720 }, new[] { 1366, 768 }, new[] { 1280, 800 }, new[] { 1024, 768 } })
            {
                ScreenArrangement a = Solve(r[0], r[1]);
                Assert.IsTrue(a.Floored, r[0] + "×" + r[1]);
                Assert.AreEqual(0.9, a.Scale, 1e-9);
                Assert.AreEqual(9.0, a.SmallestText, 1e-9);
                Assert.IsTrue(a.Fits);
                StringAssert.Contains("ESCALA ELEVADA AL MÍNIMO LEGIBLE (PEDIDA 100 %)", a.Detail);
            }

            ScreenArrangement low = Solve(1920, 1080, 80);
            Assert.AreEqual(0.9, low.Scale, 1e-9, "ESCALA DE LA CONSOLA al 80 % en 1080p no deja texto por debajo de 9 px.");
            StringAssert.Contains("PEDIDA 80 %", low.Detail);
            ScreenArrangement big = Solve(2560, 1440, 140);
            Assert.AreEqual(1.333333 * 1.4, big.Scale, 1e-5);
        }

        [Test]
        public void UltrawideScreensMoveTheRadioToASideColumn()
        {
            ScreenArrangement a = Solve(2560, 1080);
            Assert.AreEqual("scr.219", a.Aspect.Id);
            Assert.AreEqual(1.0, a.Scale, 1e-9, "En panorámica manda el alto.");
            Assert.AreEqual(RadioDock.Side, a.Radio);
            Assert.AreEqual(Math.Floor(2560 * 0.26), a.RadioSize);
            Assert.IsFalse(a.CompactTabs);
            Assert.Greater(a.PageWidth, 1600);
            StringAssert.Contains("RADIO LATERAL", a.Summary);

            ScreenArrangement s = Solve(5120, 1440);
            Assert.AreEqual("scr.329", s.Aspect.Id);
            Assert.AreEqual(1440 / 1080.0, s.Scale, 1e-9);
            Assert.AreEqual(3840, s.LogicalWidth, 1e-6);
            Assert.AreEqual(3200, s.ContentWidth, 1e-9, "Consola centrada a 3200 de ancho.");
            Assert.AreEqual(RadioDock.Side, s.Radio);
            StringAssert.Contains("CONSOLA CENTRADA A 3200", s.Detail);

            // Una ventana panorámica pequeña: primero compacta las secciones y, si no basta, la radio baja; la escala no se toca.
            ScreenArrangement narrow = Solve(1400, 700);
            Assert.AreEqual("scr.219", narrow.Aspect.Id);
            Assert.AreEqual(RadioDock.Side, narrow.Radio);
            Assert.IsTrue(narrow.CompactTabs);
            Assert.AreEqual(1, narrow.Step);
            ScreenArrangement low = Solve(1300, 660);
            Assert.AreEqual("scr.219", low.Aspect.Id);
            Assert.AreEqual(RadioDock.Bottom, low.Radio);
            Assert.AreEqual(2, low.Step);
            Assert.IsTrue(low.Fits);
            Assert.AreEqual(0.9, low.Scale, 1e-9);
        }

        [Test]
        public void TheMinimumWindowFitsWithCompactSectionsAndBelowItThePagesScroll()
        {
            ScreenArrangement a = Solve(1024, 640);
            Assert.IsTrue(a.Fits);
            Assert.IsFalse(a.BelowMinimum);
            Assert.IsTrue(a.CompactTabs, "A 1024×640 la columna de secciones va compacta.");
            Assert.AreEqual(0.9, a.Scale, 1e-9);
            Assert.GreaterOrEqual(a.PageWidth, Display.Frame.PageWidth);
            Assert.GreaterOrEqual(a.PageHeight, Display.Frame.PageHeight);
            Assert.GreaterOrEqual(a.FrameHeight, Display.Frame.FrameMin);

            foreach (int[] r in new[] { new[] { 960, 640 }, new[] { 1024, 600 }, new[] { 800, 600 } })
            {
                ScreenArrangement b = Solve(r[0], r[1]);
                Assert.IsTrue(b.BelowMinimum, r[0] + "×" + r[1]);
                Assert.AreEqual(0.9, b.Scale, 1e-9, "Por debajo del mínimo no se sacrifica la legibilidad.");
                StringAssert.Contains("VENTANA POR DEBAJO DEL MÍNIMO ADMITIDO (1024×640)", b.Detail);
            }
        }

        [Test]
        public void EverySupportedScreenAndScaleFits()
        {
            int[][] screens =
            {
                new[] { 1024, 640 }, new[] { 1024, 768 }, new[] { 1280, 720 }, new[] { 1280, 800 }, new[] { 1280, 1024 }, new[] { 1366, 768 },
                new[] { 1440, 900 }, new[] { 1600, 900 }, new[] { 1680, 1050 }, new[] { 1920, 1080 }, new[] { 1920, 1200 }, new[] { 2560, 1080 },
                new[] { 2560, 1440 }, new[] { 2560, 1600 }, new[] { 3440, 1440 }, new[] { 3840, 1080 }, new[] { 3840, 1600 }, new[] { 3840, 2160 },
                new[] { 5120, 1440 }, new[] { 7680, 4320 }, new[] { 1200, 1920 },
            };
            foreach (int[] r in screens)
            {
                for (int p = 80; p <= 140; p += 10)
                {
                    ScreenArrangement a = Solve(r[0], r[1], p);
                    string at = r[0] + "×" + r[1] + " al " + p + " %";
                    Assert.IsTrue(a.Fits, at + ": " + a.Detail);
                    Assert.GreaterOrEqual(a.SmallestText, Display.Frame.TextFloor - 1e-9, at);
                    Assert.GreaterOrEqual(a.RadioLines, Display.Frame.RadioLines, at);
                    Assert.LessOrEqual(a.TabNeed, a.TabSpace, at);
                }
            }
        }

        [Test]
        public void DraggingTheWindowAcrossABandEdgeDoesNotFlap()
        {
            var layout = new ScreenLayout(Display);
            Assert.IsTrue(layout.Update(1600, 1000, 100, Tabs));
            Assert.AreEqual("scr.1610", layout.Current.Aspect.Id);
            layout.Update(1720, 1000, 100, Tabs);
            Assert.AreEqual("scr.1610", layout.Current.Aspect.Id, "1.72 cae en la histéresis de 16:10.");
            layout.Update(1760, 1000, 100, Tabs);
            Assert.AreEqual("scr.169", layout.Current.Aspect.Id);
            layout.Update(1680, 1000, 100, Tabs);
            Assert.AreEqual("scr.169", layout.Current.Aspect.Id, "Y al volver, 1.68 sigue en 16:9.");
            layout.Update(1620, 1000, 100, Tabs);
            Assert.AreEqual("scr.1610", layout.Current.Aspect.Id);

            // Barrido de ida y vuelta píxel a píxel: cada estado aparece en un solo tramo por sentido.
            foreach (int height in new[] { 640, 720, 1080 })
            {
                var sweep = new ScreenLayout(Display);
                var down = new List<string>();
                var up = new List<string>();
                for (int w = 2400; w >= 1024; w--) Note(sweep, w, height, down);
                for (int w = 1024; w <= 2400; w++) Note(sweep, w, height, up);
                Assert.AreEqual(down.Count, down.Distinct().Count(), "Ida a " + height + ": " + string.Join(" > ", down));
                Assert.AreEqual(up.Count, up.Distinct().Count(), "Vuelta a " + height + ": " + string.Join(" > ", up));
            }
        }

        [Test]
        public void AnUnchangedWindowCostsNothing()
        {
            var layout = new ScreenLayout(Display);
            layout.Update(1920, 1080, 100, Tabs);
            int revision = layout.Revision;
            int solves = layout.Solves;
            ScreenArrangement current = layout.Current;
            int changes = 0;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10000; i++)
            {
                if (layout.Update(1920, 1080, 100, Tabs)) changes++;
            }

            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.AreEqual(0, after - before);
            Assert.AreEqual(0, changes);
            Assert.AreEqual(revision, layout.Revision);
            Assert.AreEqual(solves, layout.Solves);
            Assert.AreSame(current, layout.Current);

            // Otro tamaño recalcula una vez.
            layout.Update(1920, 1081, 100, Tabs);
            layout.Update(1920, 1081, 100, Tabs);
            Assert.AreEqual(solves + 1, layout.Solves);
        }

        // ---------------------------------------------------------------- Ventana

        [Test]
        public void EveryWindowModeGetsItsMeasureOnEveryDesktop()
        {
            DisplayDefinition f = Display.Frame;
            WindowPlan full = WindowPlan.For(Display.Window("full"), f, 1920, 1080);
            Assert.IsTrue(full.FullScreen);
            Assert.AreEqual(1920, full.Width);
            Assert.AreEqual(1080, full.Height);

            WindowPlan window = WindowPlan.For(Display.Window("window"), f, 3840, 2160);
            Assert.IsFalse(window.FullScreen);
            Assert.AreEqual(3072, window.Width);
            Assert.AreEqual(1728, window.Height);

            WindowPlan compact = WindowPlan.For(Display.Window("compact"), f, 2560, 1440);
            Assert.AreEqual(1024, compact.Width);
            Assert.AreEqual(640, compact.Height);
            StringAssert.Contains("VENTANA COMPACTA 1024×640 SOBRE ESCRITORIO 2560×1440", compact.Text);

            // En un escritorio pequeño la ventana no baja del mínimo ni se sale del escritorio.
            WindowPlan small = WindowPlan.For(Display.Window("window"), f, 1280, 720);
            Assert.AreEqual(1024, small.Width);
            Assert.AreEqual(640, small.Height);
            WindowPlan netbook = WindowPlan.For(Display.Window("compact"), f, 1024, 600);
            Assert.LessOrEqual(netbook.Width, 1024);
            Assert.LessOrEqual(netbook.Height, 600);
            foreach (DisplayDefinition w in Display.Windows)
            {
                foreach (int[] d in new[] { new[] { 1366, 768 }, new[] { 1920, 1200 }, new[] { 3440, 1440 }, new[] { 5120, 1440 } })
                {
                    WindowPlan p = WindowPlan.For(w, f, d[0], d[1]);
                    Assert.AreEqual(0, p.Width % 2);
                    Assert.AreEqual(0, p.Height % 2);
                    Assert.IsFalse(Solve(p.Width, p.Height).BelowMinimum, w.Id + " sobre " + d[0] + "×" + d[1]);
                }
            }
        }

        [Test]
        public void TheWindowShortcutCyclesTheModes()
        {
            var s = new CommandSettings(Catalog.Settings);
            Assert.AreEqual("full", s.GetText(SettingIds.Window));
            Assert.AreEqual(SettingResult.Ok, s.Step(SettingIds.Window, 1));
            Assert.AreEqual("window", s.GetText(SettingIds.Window));
            s.Step(SettingIds.Window, 1);
            Assert.AreEqual("compact", s.GetText(SettingIds.Window));
            s.Step(SettingIds.Window, 1);
            Assert.AreEqual("full", s.GetText(SettingIds.Window));

            var map = new ShortcutMap();
            map.Refresh(s);
            Assert.IsTrue(map.TryGet("V", out Shortcut shortcut));
            Assert.AreEqual(ShortcutAction.Window, shortcut.Action);
            Assert.IsTrue(Catalog.Palette.Console.Any(d => d.Action == "Window" && d.ShortcutId == SettingIds.WindowKey));
        }

        // ---------------------------------------------------------------- Auxiliares

        private static void Note(ScreenLayout layout, int w, int h, List<string> states)
        {
            layout.Update(w, h, 100, Tabs);
            ScreenArrangement a = layout.Current;
            string state = a.Aspect.Id + "|" + a.Radio + "|" + a.CompactTabs + "|" + a.BelowMinimum;
            if (states.Count == 0 || states[states.Count - 1] != state) states.Add(state);
        }

        private static JsonArray Pair(double a, double b)
        {
            var array = new JsonArray();
            array.Add(a);
            array.Add(b);
            return array;
        }

        private static JsonObject Entry(JsonArray entries, string id) => entries.Items.Select(v => v.AsObject()).First(o => o.GetString("id") == id);

        private static string Broken(Action<JsonArray> change)
        {
            InMemoryCatalogSource src = ProjectCopy();
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Display));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.Display, JsonWriter.Write(doc));
            var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            return ex.Message;
        }
    }
}
