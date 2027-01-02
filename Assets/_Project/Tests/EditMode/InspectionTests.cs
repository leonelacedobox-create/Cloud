using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Lines;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;

namespace Retaguardia.Tests
{
    /// <summary>0.0.85: ficha técnica de línea, convoy y sector (catálogo, umbrales, historial, recorrido y baja).</summary>
    public sealed class InspectionTests
    {
        private static readonly GameCatalog Catalog = GameCatalog.LoadDefault();

        private GameManager _game;
        private EconomyState _eco;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _eco = _game.Context.Services.Get<EconomyState>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private void Grant(string unlock) => _game.Context.Services.Get<UnlockState>().GrantSilently(unlock);

        private void Minutes(int minutes) => _game.Step((long)minutes * _tps);

        private void SetStock(string key, double amount) => _eco.Base.SetAmount(_eco.Catalog.Require(key), amount);

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private void Until(Func<bool> condition, int maxMinutes, string what)
        {
            for (int i = 0; i < maxMinutes && !condition(); i++) Minutes(1);
            Assert.IsTrue(condition(), what);
        }

        private ProductionLine BuildPress()
        {
            Grant("unl.lines.press");
            SetStock(ItemKeys.Brass, 150);
            SetStock(ItemKeys.Scrap, 400);
            SetStock("cmp.primer", 20000);
            SetStock(ItemKeys.Powder, 20);
            BuildLineCommand cmd = Run(new BuildLineCommand("line.press", null));
            Assert.AreEqual(LineOrderStatus.Done, cmd.Status);
            Assert.IsTrue(_game.Context.Services.Get<LineState>().TryGet(cmd.LineKey, out ProductionLine line));
            return line;
        }

        private void Form()
        {
            Grant(RouteNetworkState.Unlock);
            Minutes(1);
            Assert.IsTrue(_game.Context.Services.Get<FleetState>().Issued);
        }

        private PerimeterState Link()
        {
            Form();
            Grant(PerimeterState.Unlock);
            PerimeterState perimeter = _game.Context.Services.Get<PerimeterState>();
            Until(() => perimeter.Active, 5, "Perímetro enlazado.");
            Minutes(90);
            return perimeter;
        }

        private static IEnumerable<string> Titles(InspectionModel m) => m.Sections.Select(s => s.Title);

        private static InspectionRow Row(InspectionModel m, string label) => m.Sections.SelectMany(s => s.Rows).FirstOrDefault(r => r.Label == label);

        private static void AssertClean(InspectionModel m)
        {
            foreach (InspectionRow r in m.Sections.SelectMany(s => s.Rows))
            {
                Assert.IsFalse(string.IsNullOrWhiteSpace(r.Label), "Fila sin rótulo.");
                Assert.IsFalse(string.IsNullOrWhiteSpace(r.Value), r.Label + " sin valor.");
                foreach (string bad in new[] { "NaN", "NAN", "Infinity", "∞", "-0 ", "{0}" })
                {
                    StringAssert.DoesNotContain(bad, r.Value, r.Label);
                }
            }
        }

        [Test]
        public void TheCatalogHasOneSheetPerTargetAndOneThresholdPerMetric()
        {
            Assert.IsTrue(Catalog.HasInspection);
            InspectionCatalog c = Catalog.Inspection;
            Assert.AreEqual(16, c.All.Count);
            foreach (InspectionTarget t in new[] { InspectionTarget.Line, InspectionTarget.Convoy, InspectionTarget.Sector })
            {
                InspectionDefinition sheet = c.Sheet(t);
                Assert.IsNotNull(sheet, t.ToString());
                Assert.GreaterOrEqual(sheet.Scan, sheet.History);
            }

            foreach (InspectionMetric m in InspectionMetrics.All) Assert.IsNotNull(c.Threshold(m), m.ToString());
            Assert.AreEqual(13, InspectionMetrics.All.Length);
        }

        [Test]
        public void LevelsFollowTheDirectionOfEachMetric()
        {
            InspectionCatalog c = Catalog.Inspection;
            // Desgaste: empeora al subir (aviso 0.6, alarma 0.85).
            Assert.AreEqual(InspectionLevel.Normal, c.Level(InspectionMetric.LineWear, 0.3));
            Assert.AreEqual(InspectionLevel.Warning, c.Level(InspectionMetric.LineWear, 0.7));
            Assert.AreEqual(InspectionLevel.Critical, c.Level(InspectionMetric.LineWear, 0.9));
            // Combustible: empeora al bajar (aviso 0.35, alarma 0.15).
            Assert.AreEqual(InspectionLevel.Normal, c.Level(InspectionMetric.ConvoyFuel, 0.8));
            Assert.AreEqual(InspectionLevel.Warning, c.Level(InspectionMetric.ConvoyFuel, 0.3));
            Assert.AreEqual(InspectionLevel.Critical, c.Level(InspectionMetric.ConvoyFuel, 0.1));
            // Tiempo de fuego en horas (aviso 24, alarma 8).
            Assert.AreEqual(InspectionLevel.Warning, c.Level(InspectionMetric.SectorEndurance, 12));
            Assert.AreEqual(InspectionLevel.Critical, c.Level(InspectionMetric.SectorEndurance, 4));
            // Sin dato no hay nivel; un catálogo vacío no clasifica.
            Assert.AreEqual(InspectionLevel.Info, c.Level(InspectionMetric.LineWear, double.NaN));
            Assert.AreEqual(InspectionLevel.Info, InspectionCatalog.Empty.Level(InspectionMetric.LineWear, 0.99));
        }

        [Test]
        public void TheValidatorRejectsBrokenInspectionCatalogs()
        {
            StringAssert.Contains("ya tiene ficha", Broken(e =>
            {
                JsonObject copy = JsonReader.ParseObject(JsonWriter.Write(Entry(e, "ins.line")));
                copy.Set("id", "ins.line2");
                copy.Set("abbr", "LÍNEA2");
                e.Add(copy);
            }));
            StringAssert.Contains("partes del diario fuera de", Broken(e => Entry(e, "ins.convoy").Set("history", 0)));
            StringAssert.Contains("alcance de búsqueda fuera de", Broken(e => Entry(e, "ins.sector").Set("scan", 50)));
            StringAssert.Contains("es de Line, no de Convoy", Broken(e => Entry(e, "ins.line.wear").Set("target", "Convoy")));
            StringAssert.Contains("umbrales fuera de 0-1", Broken(e => Entry(e, "ins.line.reject").Set("critical", 1.5)));
            StringAssert.Contains("la alarma debe ir por encima del aviso", Broken(e => Entry(e, "ins.line.wear").Set("critical", 0.5)));
            StringAssert.Contains("la alarma debe ir por debajo del aviso", Broken(e => Entry(e, "ins.convoy.fuel").Set("critical", 0.5)));
            StringAssert.Contains("falta el umbral de la magnitud ConvoyHalt", BrokenDoc(d => Drop(d, "ins.convoy.halt")));
            StringAssert.Contains("falta la ficha de la clase Sector", BrokenDoc(d => Drop(d, "ins.sector")));
            StringAssert.Contains("ya tiene umbral", Broken(e =>
            {
                JsonObject copy = JsonReader.ParseObject(JsonWriter.Write(Entry(e, "ins.sector.pressure")));
                copy.Set("id", "ins.sector.pressure2");
                copy.Set("abbr", "PRES2");
                e.Add(copy);
            }));
        }

        [Test]
        public void TheLineSheetShowsEverySectionAndTheLogEntriesThatNameIt()
        {
            ProductionLine line = BuildPress();
            Minutes(3);
            var m = new InspectionModel();
            m.Show(InspectionTarget.Line, line.Key);
            m.Refresh(_game);
            Assert.IsTrue(m.Open);
            StringAssert.StartsWith("FICHA TÉCNICA DE LÍNEA · " + line.Callsign, m.Title);
            CollectionAssert.IsSubsetOf(new[] { "IDENTIFICACIÓN", "ESTADO", "CADENCIA", "CALIDAD", "ENERGÍA" }, Titles(m).ToList());
            Assert.AreEqual("LÍNEA 1 DE 1", m.PositionText);
            Assert.AreEqual(InspectionLevel.Normal, Row(m, "ESTADO").Level, Row(m, "ESTADO").Value);
            Assert.IsNotNull(Row(m, "RECHAZO EN BANCO"));
            AssertClean(m);

            Assert.Greater(m.History.Count, 0, "El diario nombra la línea construida.");
            Assert.IsTrue(m.History.Any(n => n.Text.Contains(line.Callsign + " CONSTRUIDA")));
            Assert.IsTrue(m.History.All(n => InspectionModel.Mentions(n.Text, new[] { line.Callsign }) || InspectionModel.Mentions(n.Origin, new[] { line.Callsign })));

            // Sin cambios no se repinta; un ciclo más sí.
            int revision = m.Revision;
            m.Refresh(_game);
            Assert.AreEqual(revision, m.Revision);
            m.Close();
            Assert.IsFalse(m.Open);
            Assert.Greater(m.Revision, revision);
        }

        [Test]
        public void TheConvoySheetFollowsTheMarchAndKeepsItsLastDataWhenTheConvoyIsDisbanded()
        {
            Form();
            SetStock("plt.762", 6);
            SetStock(ItemKeys.EmptyPallet, 0);
            ConvoyState convoys = _game.Context.Services.Get<ConvoyState>();
            FleetUnit truck = _game.Context.Services.Get<FleetState>().Find("TTE-01");
            var cmd = Run(new DispatchConvoyCommand("sec.north_bridge", new[] { truck.Serial }, new[] { ("plt.762", 6.0) }));
            Assert.AreEqual(ConvoyOrderResult.Done, cmd.Result);
            Minutes(30);

            var m = new InspectionModel();
            m.Show(InspectionTarget.Convoy, "1");
            m.Refresh(_game);
            StringAssert.Contains("CONVOY 1", m.Title);
            CollectionAssert.IsSubsetOf(new[] { "MISIÓN", "MARCHA", "VEHÍCULOS", "INCIDENCIAS" }, Titles(m).ToList());
            Assert.IsTrue(m.Sections.SelectMany(s => s.Rows).Any(r => r.Label.StartsWith("TTE-01")), "Fila del vehículo.");
            Assert.AreEqual(InspectionLevel.Normal, Row(m, "COMBUSTIBLE MÍNIMO").Level);
            Assert.IsTrue(m.History.Any(n => n.Text.Contains("CONVOY 1 EN FORMACIÓN")));
            Assert.IsFalse(m.Gone);
            AssertClean(m);
            int sections = m.Sections.Count;

            Until(() => convoys.Convoys.Count == 0, 240, "El convoy regresa a Base Central y se disuelve.");
            m.Refresh(_game);
            Assert.IsTrue(m.Gone);
            StringAssert.StartsWith("SIN DATOS EN VIVO", m.Subtitle);
            Assert.AreEqual(sections, m.Sections.Count, "Se conservan los últimos datos.");
            Assert.IsTrue(m.History.Any(n => n.Text.Contains("CONVOY 1 DE REGRESO")), "El historial sigue los partes del convoy disuelto.");
            Assert.IsFalse(m.Step(_game, 1), "Sin convoyes en la relación no hay a dónde pasar.");
        }

        [Test]
        public void TheSectorSheetCyclesThroughThePerimeterAndClassifiesItsMagnitudes()
        {
            PerimeterState perimeter = Link();
            int count = perimeter.Sectors.Count;
            Assert.Greater(count, 2);
            var m = new InspectionModel();
            Assert.IsTrue(m.ShowFirst(_game, InspectionTarget.Sector));
            Assert.AreEqual(perimeter.Sectors[0].Sector.Id, m.Key);
            Assert.AreEqual("SECTOR 1 DE " + count, m.PositionText);
            CollectionAssert.IsSubsetOf(new[] { "ESTADO", "FORTIFICACIÓN", "AMENAZA", "GUARNICIÓN", "MUNICIÓN" }, Titles(m).ToList());
            Assert.AreNotEqual(InspectionLevel.Info, Row(m, "INTEGRIDAD").Level);
            Assert.AreNotEqual(InspectionLevel.Info, Row(m, "PLANTILLA EN POSICIÓN").Level);
            AssertClean(m);

            Assert.IsTrue(m.Step(_game, 1));
            Assert.AreEqual(perimeter.Sectors[1].Sector.Id, m.Key);
            Assert.IsTrue(m.Step(_game, -1));
            Assert.IsTrue(m.Step(_game, -1));
            Assert.AreEqual(perimeter.Sectors[count - 1].Sector.Id, m.Key, "Da la vuelta.");
            Assert.AreEqual("SECTOR " + count + " DE " + count, m.PositionText);
            Assert.AreEqual(4, m.Opens);
        }

        [Test]
        public void TheShortcutOpensTheUnitOfTheCurrentTabAndClosesTheSheet()
        {
            var m = new InspectionModel();
            Assert.IsFalse(m.Toggle(_game, CommandTab.Industry, null, null), "Nada que inspeccionar al empezar.");
            Assert.IsFalse(m.Open);

            PerimeterState perimeter = Link();
            ProductionLine line = BuildPress();
            string second = perimeter.Sectors[1].Sector.Id;
            Assert.IsTrue(m.Toggle(_game, CommandTab.Front, null, second));
            Assert.AreEqual(InspectionTarget.Sector, m.Target);
            Assert.AreEqual(second, m.Key);
            Assert.IsTrue(m.Toggle(_game, CommandTab.Front, null, second));
            Assert.IsFalse(m.Open, "La misma tecla la cierra.");

            Assert.IsTrue(m.Toggle(_game, CommandTab.Industry, null, null));
            Assert.AreEqual(InspectionTarget.Line, m.Target);
            Assert.AreEqual(line.Key, m.Key);
            m.Close();

            // Sin convoyes en marcha, LOGÍSTICA cae en la primera línea; un convoy elegido en el mapa que ya no existe, igual.
            Assert.IsTrue(m.Toggle(_game, CommandTab.Map, "99", null));
            Assert.AreEqual(InspectionTarget.Line, m.Target);
        }

        [Test]
        public void MentionsMatchWholeCallsignsOnly()
        {
            string[] c1 = { "CONVOY 1" };
            Assert.IsTrue(InspectionModel.Mentions("CONVOY 1 EN FORMACIÓN PARA PUENTE NORTE", c1));
            Assert.IsTrue(InspectionModel.Mentions("CONTACTO SOBRE CONVOY 1.", c1));
            Assert.IsFalse(InspectionModel.Mentions("CONVOY 12 EN FORMACIÓN", c1));
            Assert.IsFalse(InspectionModel.Mentions("CONVOY 10 Y CONVOY 11", c1));
            Assert.IsTrue(InspectionModel.Mentions("CONVOY 10 Y CONVOY 1", c1));
            string[] pn = { "PN" };
            Assert.IsTrue(InspectionModel.Mentions("PN: INTEGRIDAD 80 %", pn));
            Assert.IsFalse(InspectionModel.Mentions("PNX SIN NOVEDAD", pn));
            Assert.IsFalse(InspectionModel.Mentions(null, pn));
        }

        private static InMemoryCatalogSource ProjectCopy() => new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));

        private static JsonObject Entry(JsonArray entries, string id) => entries.Items.Select(v => v.AsObject()).First(o => o.GetString("id") == id);

        private static void Drop(JsonObject doc, string id)
        {
            var kept = new JsonArray();
            foreach (JsonValue v in doc.GetArray("entries").Items)
            {
                if (v.AsObject().GetString("id") != id) kept.Add(v);
            }

            doc.Set("entries", kept);
        }

        private static string Broken(Action<JsonArray> change) => BrokenDoc(d => change(d.GetArray("entries")));

        private static string BrokenDoc(Action<JsonObject> change)
        {
            InMemoryCatalogSource src = ProjectCopy();
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Inspection));
            change(doc);
            src.Set(CatalogDocuments.Inspection, JsonWriter.Write(doc));
            var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            return ex.Message;
        }
    }
}
