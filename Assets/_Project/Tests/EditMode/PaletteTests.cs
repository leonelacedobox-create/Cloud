using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Industry.Manual;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem.Settings;

namespace Retaguardia.Tests.EditMode
{
    /// <summary>Paleta de órdenes (0.0.78): palette.json, búsqueda plegada, teclas, órdenes cursadas, recientes y coste.</summary>
    public sealed class PaletteTests
    {
        private static GameCatalog _catalog;

        private static GameCatalog Catalog => _catalog ?? (_catalog = GameCatalog.Load(new DirectoryCatalogSource(CatalogLocator.FindDirectory())));

        private static InMemoryCatalogSource ProjectCopy() => new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));

        private GameManager _game;
        private CommandSettings _settings;
        private CommandPaletteModel _palette;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config(), null, Catalog);
            _game.Start();
            _settings = new CommandSettings(Catalog.Settings);
            _palette = new CommandPaletteModel();
            _palette.Show(_game, _settings);
        }

        [TearDown]
        public void TearDown() => _game?.Dispose();

        private void Minutes(int n)
        {
            long tps = _game.Config.TicksPerSecond;
            for (int i = 0; i < n; i++)
            {
                _game.Step(tps);
                _palette.Refresh(_game, _settings);
            }
        }

        private PaletteRow Top(string query)
        {
            _palette.SetQuery(query);
            return _palette.Results.Count > 0 ? _palette.Results[0] : null;
        }

        [Test]
        public void TheCatalogCoversEveryConsoleShortcutAndEveryOrderFamily()
        {
            PaletteCatalog c = Catalog.Palette;
            Assert.IsTrue(Catalog.HasPalette);
            Assert.AreEqual(33, c.Count);
            Assert.AreEqual(26, c.Console.Count, "24 de 0.0.78, MODO DE VENTANA de 0.0.84 y FICHA TÉCNICA de 0.0.85.");
            Assert.AreEqual(7, c.Orders.Count);
            for (int i = 1; i < c.Count; i++) Assert.Less(c.Entries[i - 1].Order, c.Entries[i].Order);

            // Cada atajo de teclado de la consola, salvo el de la propia paleta, tiene su orden en la paleta.
            var keys = Catalog.Settings.Where(s => s.Kind == SettingKind.Key && s.Id != SettingIds.PaletteKey).Select(s => s.Id).ToList();
            CollectionAssert.AreEquivalent(keys, c.Console.Select(d => d.ShortcutId).ToList());
            foreach (PaletteDefinition d in c.Console)
            {
                Assert.IsTrue(ShortcutMap.TryAction(d.ShortcutId, out ShortcutAction action, out CommandTab tab), d.Id);
                Assert.AreEqual(d.Action, action.ToString(), d.Id);
                if (d.Action == PaletteActions.Tab) Assert.AreEqual(InstructionModel.TabOf(d.Tab), tab, d.Id);
            }

            CollectionAssert.AreEquivalent(PaletteFamilies.All, c.Orders.Select(d => d.Family).Distinct().ToList());
            CollectionAssert.AreEquivalent(new[] { 1, 5, 10 }, c.Orders.Where(d => d.Family == PaletteFamilies.Manual).Select(d => d.Amount).ToList());
            Assert.IsTrue(c.TryGet("pal.tab.research", out PaletteDefinition research));
            Assert.AreEqual("set.key.tab.research", research.ShortcutId);
        }

        [Test]
        public void TheValidatorRejectsBrokenPaletteData()
        {
            void Expect(string fragment, Action<List<JsonObject>> mutate)
            {
                InMemoryCatalogSource src = ProjectCopy();
                JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Palette));
                List<JsonObject> entries = doc.GetArray("entries").Items.Select(v => v.AsObject()).ToList();
                mutate(entries);
                var array = new JsonArray();
                foreach (JsonObject o in entries) array.Add(o);
                doc.Set("entries", array);
                src.Set(CatalogDocuments.Palette, JsonWriter.Write(doc));
                var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
                StringAssert.Contains(fragment, ex.Message);
            }

            JsonObject ById(List<JsonObject> e, string id) => e.First(o => o.GetString("id") == id);

            Expect("el orden 10 ya es de pal.tab.command", e => ById(e, "pal.tab.industry").Set("order", 10));
            Expect("orden de consola desconocida 'Launch'", e => ById(e, "pal.cmd.save").Set("action", "Launch"));
            Expect("pestaña desconocida 'armory'", e => ById(e, "pal.tab.map").Set("tab", "armory"));
            Expect("esa orden de consola ya es de pal.clock.x1", e => ById(e, "pal.clock.x2").Set("action", "Speed1"));
            Expect("solo la orden Tab lleva pestaña", e => ById(e, "pal.cmd.save").Set("tab", "map"));
            Expect("falta la sección", e => ById(e, "pal.cmd.save").Set("section", ""));
            Expect("falta la descripción", e => ById(e, "pal.ord.upgrade").Set("description", ""));
            Expect("familia desconocida 'airlift'", e => ById(e, "pal.ord.contract").Set("family", "airlift"));
            Expect("la producción manual pide de 1 a 100 ciclos", e => ById(e, "pal.ord.manual.5").Set("amount", 0));
            Expect("solo la producción manual lleva cantidad", e => ById(e, "pal.ord.research").Set("amount", 3));
            Expect("esa familia y cantidad ya son de pal.ord.manual.1", e => ById(e, "pal.ord.manual.5").Set("amount", 1));
            Expect("la plantilla ha de nombrar el asunto con {name}", e => ById(e, "pal.ord.upgrade").Set("title", "OBRA · NIVEL {n}"));
            Expect("la marca {when} no es de la familia 'upgrade'", e => ById(e, "pal.ord.upgrade").Set("title", "OBRA {name} {when}"));
            Expect("llave sin cerrar en la plantilla", e => ById(e, "pal.ord.upgrade").Set("title", "OBRA {name"));
            Expect("palabra de búsqueda repetida 'RELOJ'", e =>
            {
                var a = new JsonArray();
                a.Add(JsonValue.From("reloj"));
                a.Add(JsonValue.From("RELOJ"));
                ById(e, "pal.clock.x1").Set("keywords", a);
            });
        }

        [Test]
        public void SearchFoldsAccentsAndMatchesWordBeginnings()
        {
            Assert.AreEqual("pal.tab.research", Top("investigacion").Entry.Id);
            Assert.AreEqual("pal.tab.research", Top("PESTANA INV").Entry.Id);
            Assert.AreEqual("pal.tab.research", Top("pestaña investigación").Entry.Id);
            Assert.AreEqual("pal.clock.x2", Top("x2").Entry.Id);
            Assert.AreEqual("pal.cmd.save", Top("guardar").Entry.Id);
            Assert.AreEqual("pal.cmd.settings", Top("teclas").Entry.Id, "las palabras de búsqueda también encuentran");
            Assert.AreEqual("pal.tab.logistics", Top("  log  ").Entry.Id);
            Assert.IsNull(Top("zzzz"));
            Assert.AreEqual(0, _palette.Results.Count);
            Assert.AreEqual(-1, _palette.Selected);
            Assert.IsNull(Top("STICA"), "solo casa el comienzo de palabra, no el interior");

            // Cada orden de consola sale la primera buscando su propio rótulo.
            foreach (PaletteDefinition d in Catalog.Palette.Console) Assert.AreEqual(d.Id, Top(d.Name).Entry.Id, d.Name);
        }

        [Test]
        public void ConsoleRowsShowTheirCurrentKeyAndFollowRebinding()
        {
            PaletteRow industry = _palette.All.Single(r => r.Entry.Id == "pal.tab.industry");
            Assert.AreEqual("F2", industry.Shortcut);
            Assert.AreEqual("ESPACIO", _palette.All.Single(r => r.Entry.Id == "pal.clock.pause").Shortcut);
            Assert.AreEqual("1", _palette.All.Single(r => r.Entry.Id == "pal.clock.x1").Shortcut);

            Assert.AreEqual(SettingResult.Ok, _settings.SetKey("set.key.tab.industry", "J", out _));
            _palette.Refresh(_game, _settings);
            Assert.AreEqual("J", industry.Shortcut);

            var map = new ShortcutMap();
            map.Refresh(_settings);
            Assert.IsTrue(map.TryGet("O", out Shortcut open));
            Assert.AreEqual(ShortcutAction.Palette, open.Action);
            Assert.AreEqual(SettingIds.PaletteKey, open.SettingId);
        }

        [Test]
        public void AConsoleRowIsHandedBackToTheConsoleAndBecomesRecent()
        {
            PaletteRow trends = Top("tendencias");
            Assert.AreEqual("pal.tab.trends", trends.Entry.Id);
            PaletteOutcome o = _palette.Execute(_game);
            Assert.AreEqual(PaletteOutcomeKind.Console, o.Kind);
            Assert.AreEqual(ShortcutAction.Tab, o.Action);
            Assert.AreEqual(CommandTab.Trends, o.Tab);
            Assert.IsNull(o.Command);
            Assert.IsFalse(_palette.Open, "la orden de consola cierra la paleta");

            _palette.Show(_game, _settings);
            Assert.AreSame(trends, _palette.Results[0], "con la búsqueda vacía, primero las recientes");
            Assert.IsTrue(trends.Recent);
            Assert.AreEqual(1, _palette.Recent.Count);
        }

        [Test]
        public void AManualOrderGoesThroughTheSameCommandAsItsPanelAndReportsItsResult()
        {
            ManualProductionState manual = _game.Context.Services.Get<ManualProductionState>();
            ManualStation station = manual.Stations.First(s => s.Unlocked);
            PaletteRow row = _palette.All.Single(r => r.Entry.Id == "pal.ord.manual.5" && r.Subject == station.Recipe.Id);
            Assert.IsTrue(row.Available, row.Reason);
            StringAssert.StartsWith("PRODUCIR " + station.Recipe.Name, row.Title);
            StringAssert.EndsWith("· 5 CICLOS", row.Title);
            Assert.AreEqual(row, Top(station.Recipe.Name + " 5"));

            int before = station.Pending;
            PaletteOutcome o = _palette.Execute(_game);
            Assert.AreEqual(PaletteOutcomeKind.Order, o.Kind);
            Assert.IsInstanceOf<ManualOrderCommand>(o.Command);
            Assert.IsTrue(_palette.Open, "la orden de partida deja la paleta abierta con el parte");
            Assert.IsTrue(_palette.Waiting);
            StringAssert.StartsWith("ORDEN CURSADA: ", _palette.Feedback);

            _game.Step(1);
            _palette.Refresh(_game, _settings);
            Assert.IsFalse(_palette.Waiting);
            Assert.IsTrue(_palette.FeedbackOk);
            StringAssert.StartsWith("APLICADA: " + row.Title, _palette.Feedback);
            Assert.AreEqual(Math.Min(before + 5, ManualProductionState.QueueLimit(_game.Context.Modifiers)), station.Pending);
            Assert.AreEqual(1, _palette.Issued);
            Assert.AreEqual(1, _palette.Applied);
        }

        [Test]
        public void AFullQueueMakesTheRowUnavailableAndTheOrderIsNotSent()
        {
            ManualProductionState manual = _game.Context.Services.Get<ManualProductionState>();
            ManualStation station = manual.Stations.First(s => s.Unlocked);
            PaletteRow row = _palette.All.Single(r => r.Entry.Id == "pal.ord.manual.10" && r.Subject == station.Recipe.Id);
            for (int i = 0; i < 20 && row.Available; i++)
            {
                _palette.Execute(_game, row);
                _game.Step(1);
                _palette.Refresh(_game, _settings);
            }

            Assert.IsFalse(row.Available, "la cola se llena");
            StringAssert.StartsWith("COLA COMPLETA", row.Reason);
            int pending = _game.Commands.PendingCount;
            long issued = _palette.Issued;
            PaletteOutcome o = _palette.Execute(_game, row);
            Assert.AreEqual(PaletteOutcomeKind.Refused, o.Kind);
            Assert.AreEqual(pending, _game.Commands.PendingCount);
            Assert.AreEqual(issued, _palette.Issued);
            Assert.IsFalse(_palette.FeedbackOk);
            StringAssert.StartsWith("NO DISPONIBLE: COLA COMPLETA", _palette.Feedback);
        }

        [Test]
        public void APausedClockQueuesTheOrderUntilItRuns()
        {
            ManualProductionState manual = _game.Context.Services.Get<ManualProductionState>();
            ManualStation station = manual.Stations.First(s => s.Unlocked);
            PaletteRow row = _palette.All.Single(r => r.Entry.Id == "pal.ord.manual.1" && r.Subject == station.Recipe.Id);
            _game.SetSpeed(SimSpeed.Paused);
            _palette.Execute(_game, row);
            StringAssert.StartsWith("ORDEN EN COLA · SE APLICA AL REANUDAR EL RELOJ", _palette.Feedback);
            _palette.Refresh(_game, _settings);
            Assert.IsTrue(_palette.Waiting, "sin ciclo no hay resultado");
            _game.Step(1);
            _palette.Refresh(_game, _settings);
            Assert.IsFalse(_palette.Waiting);
            StringAssert.StartsWith("APLICADA: ", _palette.Feedback);
        }

        [Test]
        public void SelectionMovesAndWrapsAndSurvivesTheMinuteReview()
        {
            _palette.SetQuery("pestana");
            Assert.AreEqual(11, _palette.Results.Count);
            Assert.AreEqual(0, _palette.Selected);
            _palette.Move(-1);
            Assert.AreEqual(10, _palette.Selected);
            _palette.Move(1);
            Assert.AreEqual(0, _palette.Selected);
            _palette.Move(3);
            PaletteRow chosen = _palette.SelectedRow;
            Minutes(2);
            Assert.AreSame(chosen, _palette.SelectedRow, "la revisión por minuto no mueve la selección");
            _palette.SetQuery("pestana");
            Assert.AreEqual(0, _palette.Selected, "una búsqueda nueva vuelve a la primera");
            _palette.Hide();
            Assert.IsFalse(_palette.Open);
        }

        [Test]
        public void KeystrokesDoNotAllocate()
        {
            Minutes(1);
            string[] queries = { "p", "pe", "pes", "pest", "pesta", "pestan", "pestana", "pestana i", "pestana in", "producir", "obra", "x", "" };
            foreach (string q in queries) _palette.SetQuery(q);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int round = 0; round < 50; round++)
            {
                foreach (string q in queries) _palette.SetQuery(q);
            }

            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0, bytes, "la búsqueda no asigna memoria por pulsación");

            _palette.Hide();
            for (int i = 0; i < 50; i++) _palette.Refresh(_game, _settings);
            before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 2000; i++) _palette.Refresh(_game, _settings);
            long closed = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0, closed, "cerrada, la paleta no asigna memoria");
        }
    }
}
