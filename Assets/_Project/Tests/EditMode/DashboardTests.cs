using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Storage;
using Retaguardia.Industry;
using Retaguardia.Industry.Manual;
using Retaguardia.Industry.Planning;
using Retaguardia.Industry.Telemetry;
using Retaguardia.Presentation;

namespace Retaguardia.Tests
{
    /// <summary>0.0.10: telemetría de producción, diagnóstico de cuellos de botella y panel de producción.</summary>
    public sealed class DashboardTests
    {
        private GameManager _game;
        private EconomyState _eco;
        private ManualProductionState _manual;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _eco = _game.Context.Services.Get<EconomyState>();
            _manual = _game.Context.Services.Get<ManualProductionState>();
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private ItemId Id(string key) => _eco.Catalog.Require(key);

        private void Seconds(double s) => _game.Step((long)System.Math.Round(s * _game.Config.TicksPerSecond));

        [Test]
        public void TelemetryGivesHourlyRatesAndExtrapolatesShortWindows()
        {
            ProductionTelemetry t = _game.Context.Services.Get<ProductionTelemetry>();
            _game.Enqueue(new ManualOrderCommand("rec.manual.scrap", 10));
            Seconds(30);
            Assert.AreEqual(30, t.WindowMinutes);
            Assert.AreEqual(80, t.CounterPerHour(ProductionCounters.ScrapCollected), 1e-9, "5 ciclos de 8 kg en 30 min → 80 kg/h.");
            Seconds(30);
            Assert.AreEqual(60, t.WindowMinutes);
            Assert.AreEqual(80, t.CounterPerHour(ProductionCounters.ScrapCollected), 1e-9);
            Assert.AreEqual(80, t.InflowPerHour(Id(ItemKeys.Scrap)), 1e-9);
            Assert.AreEqual(2.5, t.InflowPerHour(Id(ItemKeys.Brass)), 1e-9, "Vainas recuperadas.");
            Assert.AreEqual(0, t.CounterPerHour(ProductionCounters.Rounds));
            Seconds(60);
            Assert.AreEqual(60, t.WindowMinutes, "La ventana no crece más de una hora.");
            Assert.AreEqual(0, t.CounterPerHour(ProductionCounters.ScrapCollected), 1e-9, "Sin órdenes en la última hora.");
        }

        [Test]
        public void BottleneckPointsAtTheMissingSubcomponentAndFullStorage()
        {
            _eco.Base.SetAmount(Id("cmp.primer"), 0);
            _game.Enqueue(new ManualOrderCommand("rec.manual.press.9mm", 2));
            _eco.Base.SetAmount(Id(ItemKeys.Scrap), 500);
            _game.Enqueue(new ManualOrderCommand("rec.manual.scrap", 1));
            Seconds(1);
            var results = new List<Bottleneck>();
            BottleneckAnalysis.Analyze(_manual, _eco.Base, _game.Context.Services.Get<ProductionPlanning>().Graph, results);
            Assert.AreEqual(2, results.Count);
            Bottleneck primer = results.Single(b => b.Shortage);
            Assert.AreEqual(Id("cmp.primer").Index, primer.Item.Index);
            Assert.AreEqual(100, primer.Missing, 1e-9);
            Bottleneck scrap = results.Single(b => !b.Shortage);
            Assert.AreEqual(Id(ItemKeys.Scrap).Index, scrap.Item.Index);
            Assert.AreEqual(Id(ItemKeys.Scrap).Index, results[0].Item.Index, "A igualdad de puestos, primero el escalón más bajo.");
        }

        [Test]
        public void TwoBottlenecksAreSortedByStations()
        {
            // La pólvora, cuyo puesto va antes que los de cajas y puntas, se para por los reactivos; cajas y puntas, por la
            // chatarra. Se encuentran en ese orden y se muestran al revés: primero el artículo que para más puestos.
            _eco.Base.SetAmount(Id(ItemKeys.Scrap), 0);
            _eco.Base.SetAmount(Id("res.chemicals"), 0);
            _game.Enqueue(new ManualOrderCommand("rec.manual.powder", 1));
            _game.Enqueue(new ManualOrderCommand("rec.manual.crate", 1));
            _game.Enqueue(new ManualOrderCommand("rec.manual.bullet.light", 1));
            Seconds(1);
            var results = new List<Bottleneck>();
            BottleneckAnalysis.Analyze(_manual, _eco.Base, _game.Context.Services.Get<ProductionPlanning>().Graph, results);
            string found = string.Join(", ", results.Select(r => _eco.Catalog[r.Item].Id + " " + r.Stations));
            Assert.AreEqual(2, results.Count, found);
            Assert.AreEqual(Id(ItemKeys.Scrap).Index, results[0].Item.Index, found);
            Assert.AreEqual(2, results[0].Stations, found);
            Assert.AreEqual(2.9, results[0].Missing, 1e-9);
            Assert.AreEqual(Id("res.chemicals").Index, results[1].Item.Index, found);
            Assert.AreEqual(1, results[1].Stations, found);
            Assert.AreEqual(1.5, results[1].Missing, 1e-9);
        }

        [Test]
        public void EqualBottlenecksPutTheLowerTierFirst()
        {
            // La prensa, cuyo puesto va antes, se para por las vainas (escalón 1); el reacondicionado, por las vainas gastadas
            // (materia prima), que van detrás en el catálogo. A igualdad de puestos, primero el escalón más bajo.
            ManualStation recondition = _manual.Stations.First(s => s.Recipe.Id == "rec.manual.recondition.light");
            _game.Context.Services.Get<Progression.Unlocks.UnlockState>().GrantSilently(recondition.Recipe.RequiredUnlock);
            foreach (string key in new[] { "cmp.bullet.light", "cmp.primer", "res.powder", "res.chemicals" }) _eco.Base.SetAmount(Id(key), 2000);
            _eco.Base.SetAmount(Id("cmp.casing.light"), 0);
            _eco.Base.SetAmount(Id("res.spent.light"), 0);
            _game.Enqueue(new ManualOrderCommand("rec.manual.press.9mm", 1));
            _game.Enqueue(new ManualOrderCommand("rec.manual.recondition.light", 1));
            Seconds(1);
            RecipeGraph graph = _game.Context.Services.Get<ProductionPlanning>().Graph;
            ItemId casing = Id("cmp.casing.light"), spent = Id("res.spent.light");
            Assert.Less(graph.TierOf(spent), graph.TierOf(casing));
            Assert.Greater(spent.Index, casing.Index, "En el catálogo, las vainas gastadas van detrás.");
            var results = new List<Bottleneck>();
            BottleneckAnalysis.Analyze(_manual, _eco.Base, graph, results);
            string found = string.Join(", ", results.Select(r => _eco.Catalog[r.Item].Id + " " + r.Stations));
            Assert.AreEqual(2, results.Count, found);
            Assert.AreEqual(spent.Index, results[0].Item.Index, found);
            Assert.AreEqual(casing.Index, results[1].Item.Index, found);
        }

        [Test]
        public void DashboardShowsRatesSupplyBottleneckStorageAndChains()
        {
            var model = new CommandCenterModel();
            model.RefreshSlow(_game, null, null);
            ProductionDashboardModel d = model.Dashboard;
            Assert.AreEqual(4, d.Kpis.Count);
            Assert.AreEqual("0", d.Kpis[0].ValueText);
            Assert.AreEqual(6, d.Supply.Count, "Una celda por calibre del catálogo.");
            SupplyRow nine = d.Supply[0];
            Assert.AreEqual("9MM", nine.Label);
            Assert.AreEqual("4", nine.StockText);
            Assert.IsTrue(nine.CanOrder);
            Assert.IsFalse(d.Supply.Single(s => s.BoxKey == "box.762").CanOrder, "Sin línea de 7.62 no hay orden rápida.");
            Assert.AreEqual("CAJAS LISTAS PARA EXPEDICIÓN: 13 · 158 KG", d.ReadinessText);
            Assert.AreEqual("SIN CUELLOS DE BOTELLA", d.BottleneckText);
            Assert.AreEqual("ALMACENES SIN ALERTAS", d.StorageText);
            Assert.AreEqual("SIN CADENAS ABIERTAS", d.ChainsText);
            StringAssert.StartsWith("PUESTOS: 0 EN CURSO · 0 DETENIDOS · ", d.StationsText);

            Assert.IsNotNull(ProductionDashboardModel.OrderBox(_game, nine.BoxKey));
            _eco.Base.SetAmount(Id(ItemKeys.Powder), 0);
            Seconds(10);
            model.RefreshSlow(_game, null, null);
            StringAssert.StartsWith("CUELLO DE BOTELLA: PÓLVORA · FALTAN 0.04 KG PÓLVORA · DETIENE 1 PUESTO", d.BottleneckText);
            Assert.IsTrue(d.HasBottleneck);
            StringAssert.Contains("EN CURSO", d.StationsText);
            Assert.Greater(d.Kpis[3].Value, 0, "Ciclos por hora.");

            _eco.Base.SetAmount(Id(ItemKeys.Scrap), 500);
            Seconds(1);
            model.RefreshSlow(_game, null, null);
            Assert.IsTrue(d.StorageAlert);
            StringAssert.StartsWith("ALMACENES: PATIO DE ACOPIO AL 8", d.StorageText);
            Assert.AreEqual(OldStorageText(), d.StorageText);

            // Un segundo depósito en alerta (la cámara de víveres, que las raciones llenan solas): los dos, separados.
            _eco.Base.SetAmount(Id(ItemKeys.Rations), _eco.Base.Capacity(Id(ItemKeys.Rations)));
            Seconds(1);
            model.RefreshSlow(_game, null, null);
            Assert.AreEqual(OldStorageText(), d.StorageText);
            StringAssert.Contains("% · ", d.StorageText, "Dos depósitos en alerta.");
        }

        /// <summary>La línea de almacenes del tablero tal como se escribía antes de 0.0.95.</summary>
        private string OldStorageText()
        {
            StorageState storage = _game.Context.Services.Get<StorageState>();
            var sb = new StringBuilder();
            foreach (StorageLayout layout in storage.Layouts)
            {
                foreach (Facility f in layout.Facilities)
                {
                    FillAlert alert = storage.AlertOf(StorageState.FacilityKey(f));
                    if (alert == FillAlert.Clear) continue;
                    if (sb.Length > 0) sb.Append(" · ");
                    sb.Append(f.Name).Append(alert == FillAlert.Full ? " COMPLETO" : " AL ")
                        .Append(alert == FillAlert.Full ? string.Empty : (f.Fill * 100).ToString("0", CultureInfo.InvariantCulture) + " %");
                }
            }

            return sb.Length > 0 ? "ALMACENES: " + sb : "ALMACENES SIN ALERTAS";
        }

        [Test]
        public void DashboardKeepsWhatItComposedUntilACyclePassesOrTheStockChanges()
        {
            var d = new ProductionDashboardModel();
            d.Refresh(_game);
            string stations = d.StationsText, readiness = d.ReadinessText;
            Assert.AreEqual("CAJAS LISTAS PARA EXPEDICIÓN: 13 · 158 KG", readiness);
            d.Refresh(_game);
            Assert.AreSame(stations, d.StationsText, "Sin un ciclo de por medio se conserva lo compuesto.");
            Assert.AreSame(readiness, d.ReadinessText);

            // Las existencias de Base cambian fuera de un ciclo: el tablero las sigue.
            ItemId nine = Id(d.Supply[0].BoxKey);
            _eco.Base.SetAmount(nine, _eco.Base.Get(nine) + 3);
            d.Refresh(_game);
            StringAssert.StartsWith("CAJAS LISTAS PARA EXPEDICIÓN: 16 · ", d.ReadinessText);
            Assert.AreEqual("7", d.Supply[0].StockText);

            // Un ciclo recompone (0.0.95): lo que dice lo mismo sigue siendo la misma cadena; lo que cambia, otra.
            stations = d.StationsText;
            _game.Step(1);
            d.Refresh(_game);
            Assert.AreSame(stations, d.StationsText, "Los mismos puestos en espera.");
            _game.Enqueue(new ManualOrderCommand("rec.manual.scrap", 1));
            _game.Step(1);
            d.Refresh(_game);
            Assert.AreNotEqual(stations, d.StationsText);
            StringAssert.StartsWith("PUESTOS: 1 EN CURSO · ", d.StationsText);
            var fresh = new ProductionDashboardModel();
            fresh.Refresh(_game);
            PanelTexts.AreEqual(PanelTexts.Of(fresh), PanelTexts.Of(d), "Tras la orden");
        }
    }
}
