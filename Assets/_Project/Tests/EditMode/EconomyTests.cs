using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Items;
using Retaguardia.Economy;

namespace Retaguardia.Tests
{
    public sealed class SafeNumberAndFormatTests
    {
        [Test]
        public void SanitizeRemovesNaNAndInfinity()
        {
            Assert.AreEqual(0, SafeNumber.Sanitize(double.NaN));
            Assert.AreEqual(SafeNumber.MaxAmount, SafeNumber.Sanitize(double.PositiveInfinity));
            Assert.AreEqual(-SafeNumber.MaxAmount, SafeNumber.Sanitize(double.NegativeInfinity));
            Assert.AreEqual(0, SafeNumber.SanitizeNonNegative(-5));
            Assert.AreEqual(SafeNumber.MaxAmount, SafeNumber.SaturatingAdd(1e300, 1e300));
            Assert.AreEqual(SafeNumber.MaxAmount, SafeNumber.SaturatingMultiply(1e200, 1e200));
        }

        [Test]
        public void SafeDivideHandlesZero()
        {
            Assert.AreEqual(7, SafeNumber.SafeDivide(1, 0, 7));
            Assert.AreEqual(0.5, SafeNumber.SafeDivide(1, 2));
            Assert.AreEqual(0, SafeNumber.Clamp01(double.NaN));
        }

        [TestCase(0, "0")]
        [TestCase(7, "7")]
        [TestCase(7.25, "7.25")]
        [TestCase(12.5, "12.5")]
        [TestCase(999, "999")]
        [TestCase(1000, "1.00 k")]
        [TestCase(1250, "1.25 k")]
        [TestCase(999999, "1.00 M")]
        [TestCase(3.4e6, "3.40 M")]
        [TestCase(7.1e9, "7.10 G")]
        [TestCase(2.5e18, "2.50 E")]
        [TestCase(1.5e21, "1.50E21")]
        [TestCase(-1250, "-1.25 k")]
        public void SiPrefixFormatting(double value, string expected)
        {
            Assert.AreEqual(expected, NumberFormatter.Format(value));
        }

        [Test]
        public void ScientificAndFullNotation()
        {
            Assert.AreEqual("1.25E4", NumberFormatter.Format(12500, NotationStyle.Scientific));
            Assert.AreEqual("9999", NumberFormatter.Format(9999, NotationStyle.Scientific));
            Assert.AreEqual("1 234 567", NumberFormatter.Format(1234567.9, NotationStyle.Full));
            Assert.AreEqual("1.00E300", NumberFormatter.Format(SafeNumber.MaxAmount, NotationStyle.Full));
            Assert.AreEqual("---", NumberFormatter.Format(double.NaN));
            Assert.AreEqual("MÁX.", NumberFormatter.Format(double.PositiveInfinity));
        }

        [Test]
        public void RatesPercentsDurations()
        {
            Assert.AreEqual("+1.50/s", NumberFormatter.FormatRate(1.5));
            Assert.AreEqual("-0.20/s", NumberFormatter.FormatRate(-0.2));
            Assert.AreEqual("0/s", NumberFormatter.FormatRate(0.001));
            Assert.AreEqual("35 %", NumberFormatter.FormatPercent(0.35));
            Assert.AreEqual("2H 05M", NumberFormatter.FormatDuration(7500));
            Assert.AreEqual("4M 30S", NumberFormatter.FormatDuration(270));
            Assert.AreEqual("12S", NumberFormatter.FormatDuration(12.9));
            Assert.AreEqual(">99H", NumberFormatter.FormatDuration(double.PositiveInfinity));
        }
    }

    public sealed class ItemCatalogTests
    {
        [Test]
        public void ProjectCatalogResolvesKeysAndDisplayOrder()
        {
            ItemCatalog items = GameCatalog.LoadDefault().Items;
            Assert.AreEqual(46, items.Count, "Incluye las raciones de campaña (0.0.56).");
            ItemId scrap = items.Require(ItemKeys.Scrap);
            Assert.AreEqual("CHATARRA", items[scrap].Name);
            Assert.AreEqual(ItemKeys.Scrap, items.KeyOf(scrap));
            Assert.AreEqual(ItemKeys.Scrap, items[items.DisplayOrder[0]].Id);
            Assert.AreEqual(ItemKeys.Rations, items[items.DisplayOrder[8]].Id, "Tras los repuestos (0.0.56).");
            Assert.AreEqual(ItemKeys.Dossiers, items[items.DisplayOrder[9]].Id, "Con el crudo de recuperación (0.0.22) y las raciones (0.0.56).");
            Assert.AreEqual(ItemKeys.PalletMortar, items[items.DisplayOrder[items.Count - 1]].Id);
            Assert.IsFalse(items.TryGet("res.unobtainium", out ItemId missing));
            Assert.IsFalse(missing.IsValid);
            Assert.Throws<KeyNotFoundException>(() => items.Require("res.unobtainium"));
        }

        [Test]
        public void DuplicateKeysAreRejected()
        {
            ItemDefinition a = GameCatalog.LoadDefault().Items[0];
            Assert.Throws<ArgumentException>(() => new ItemCatalog(new[] { a, a }));
        }

        [Test]
        public void BundleMergesAndDescribes()
        {
            ItemCatalog items = GameCatalog.LoadDefault().Items;
            ItemBundle bundle = ItemBundle.Of(items, (ItemKeys.Chemicals, 5), (ItemKeys.Scrap, 10), (ItemKeys.Scrap, 2.5));
            Assert.AreEqual(2, bundle.Count);
            Assert.AreEqual(12.5, bundle.AmountOf(items.Require(ItemKeys.Scrap)));
            Assert.AreEqual("12.5 KG CHATARRA, 5 L QUÍMICOS", bundle.Describe(items));
            Assert.AreEqual(12.5 + 5 * 1.1, bundle.TotalMassKg(items), 1e-9);
            Assert.AreEqual(25, bundle.Scale(2).AmountOf(items.Require(ItemKeys.Scrap)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ItemAmount(items.Require(ItemKeys.Scrap), -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ItemAmount(items.Require(ItemKeys.Scrap), double.NaN));
        }
    }

    public sealed class StockpileTests
    {
        private ItemCatalog _items;
        private ItemId _scrap;
        private ItemId _brass;
        private Stockpile _stock;

        [SetUp]
        public void SetUp()
        {
            _items = GameCatalog.LoadDefault().Items;
            _scrap = _items.Require(ItemKeys.Scrap);
            _brass = _items.Require(ItemKeys.Brass);
            _stock = new Stockpile("loc.test", "PRUEBA", _items);
            _stock.SetCapacity(_scrap, 100);
            _stock.SetCapacity(_brass, 50);
        }

        [Test]
        public void AddClampsToCapacityAndCountsWaste()
        {
            Assert.AreEqual(80, _stock.Add(_scrap, 80));
            Assert.AreEqual(20, _stock.Add(_scrap, 50));
            Assert.AreEqual(100, _stock.Get(_scrap));
            Assert.AreEqual(30, _stock.LifetimeWasted(_scrap));
            Assert.AreEqual(100, _stock.LifetimeIn(_scrap));
            Assert.AreEqual(1.0, _stock.FillRatio(_scrap));
        }

        [Test]
        public void InvalidAmountsAreNeutralised()
        {
            Assert.AreEqual(0, _stock.Add(_scrap, double.NaN));
            Assert.AreEqual(0, _stock.Add(_scrap, -10));
            Assert.AreEqual(100, _stock.Add(_scrap, double.PositiveInfinity));
            Assert.AreEqual(0, _stock.Remove(_brass, 10));
            Assert.AreEqual(0, _stock.Get(_brass));
        }

        [Test]
        public void TrySpendIsAtomic()
        {
            _stock.Add(_scrap, 10);
            _stock.Add(_brass, 1);
            ItemBundle cost = ItemBundle.Of(_items, (ItemKeys.Scrap, 5), (ItemKeys.Brass, 2));
            Assert.IsFalse(_stock.TrySpend(cost));
            Assert.AreEqual(10, _stock.Get(_scrap));
            _stock.Add(_brass, 1);
            Assert.IsTrue(_stock.TrySpend(cost));
            Assert.AreEqual(5, _stock.Get(_scrap));
            Assert.AreEqual(0, _stock.Get(_brass));
        }

        [Test]
        public void TransferRespectsStockAndDestinationSpace()
        {
            var forward = new Stockpile("loc.fwd", "AVANZADO", _items);
            forward.SetCapacity(_scrap, 15);
            _stock.Add(_scrap, 40);
            Assert.AreEqual(15, _stock.TransferTo(forward, _scrap, 30));
            Assert.AreEqual(25, _stock.Get(_scrap));
            Assert.AreEqual(15, forward.Get(_scrap));
            Assert.AreEqual(0, _stock.TransferTo(_stock, _scrap, 5));
        }

        [Test]
        public void ShrinkingCapacityDiscardsExcess()
        {
            _stock.Add(_scrap, 90);
            _stock.SetCapacity(_scrap, 60);
            Assert.AreEqual(60, _stock.Get(_scrap));
            Assert.AreEqual(30, _stock.LifetimeWasted(_scrap));
        }

        [Test]
        public void RatesAverageOverWindow()
        {
            for (int second = 0; second < 5; second++)
            {
                _stock.Add(_scrap, 3);
                _stock.Remove(_scrap, 1);
                _stock.CloseFlowSecond();
            }

            FlowRate rate = _stock.Rate(_scrap);
            Assert.AreEqual(3, rate.Inflow, 1e-9);
            Assert.AreEqual(1, rate.Outflow, 1e-9);
            Assert.AreEqual(2, rate.Net, 1e-9);

            for (int second = 0; second < Stockpile.RateWindowSeconds; second++)
            {
                _stock.CloseFlowSecond();
            }

            Assert.AreEqual(0, _stock.Rate(_scrap).Net, 1e-9);
        }

        [Test]
        public void RevisionTracksChanges()
        {
            long before = _stock.Revision;
            _stock.Add(_scrap, 1);
            Assert.Greater(_stock.Revision, before);
        }

        [Test]
        public void EachItemKeepsTheRevisionOfItsLastChange()
        {
            long brass = _stock.RevisionOf(_brass);
            _stock.Add(_scrap, 10);
            Assert.AreEqual(_stock.Revision, _stock.RevisionOf(_scrap));
            Assert.AreEqual(brass, _stock.RevisionOf(_brass), "Lo que no cambia conserva su revisión.");

            var changes = new List<Action>
            {
                () => _stock.Remove(_scrap, 1),
                () => _stock.SetCapacity(_scrap, 90),
                () => _stock.SetLimit(_scrap, 40),
                () => _stock.SetAmount(_scrap, 5),
                () => _stock.Add(_scrap, 1000), // Lo que no cabe se pierde: también cuenta.
                () => _stock.Add(_scrap, 1000), // Todo perdido: no entra nada, pero cambia el desperdicio.
            };
            foreach (Action change in changes)
            {
                long before = _stock.RevisionOf(_scrap);
                change();
                Assert.Greater(_stock.RevisionOf(_scrap), before);
                Assert.AreEqual(_stock.Revision, _stock.RevisionOf(_scrap));
                Assert.AreEqual(brass, _stock.RevisionOf(_brass));
            }

            long limit = _stock.RevisionOf(_scrap);
            _stock.SetLimit(_scrap, 40);
            _stock.SetCapacity(_scrap, 90);
            Assert.AreEqual(limit, _stock.RevisionOf(_scrap), "Fijar lo mismo no es un cambio.");

            var copy = new Stockpile("loc.test", "PRUEBA", _items);
            copy.RestoreState(_stock.CaptureState(), null);
            Assert.AreEqual(copy.Revision, copy.RevisionOf(_brass), "Restaurar cambia todos los artículos.");
        }

        [Test]
        public void AReadingNotesEveryItemItConsults()
        {
            ItemId powder = _items.Require(ItemKeys.Powder);
            var reads = new StockReads();
            _stock.BeginReads(reads);
            Assert.IsTrue(_stock.Reading);
            _stock.Get(_scrap);
            _stock.Has(_brass, 1);
            _stock.Get(_scrap);
            _stock.Rate(powder);
            _stock.EndReads(reads);
            Assert.IsFalse(_stock.Reading);
            CollectionAssert.AreEquivalent(new[] { _scrap.Index, powder.Index }, Enumerable.Range(0, reads.Count).Select(i => reads[i]));
            Assert.AreEqual(1, reads.CheckCount, "Has anota la comprobación, no el artículo.");
            Assert.AreEqual(_brass.Index, reads.CheckAt(0));
            Assert.AreEqual(1, reads.Below(_brass.Index), "Faltaba 1.");
            Assert.AreEqual(double.NegativeInfinity, reads.AtLeast(_brass.Index));
            Assert.IsFalse(_stock.ChangedSince(reads));

            _stock.Add(_items.Require(ItemKeys.Chemicals), 1);
            _stock.Get(_items.Require(ItemKeys.Chemicals));
            Assert.IsFalse(_stock.ChangedSince(reads), "Lo que no se leyó no cuenta, ni lo que se consulta sin lectura abierta.");
            _stock.Add(_brass, 1);
            Assert.IsTrue(_stock.ChangedSince(reads));
            Assert.IsTrue(new Stockpile("loc.otra", "OTRA", _items).ChangedSince(reads), "Otras existencias: no es la misma lectura.");

            // Cada consulta anota: capacidad, límite, tope, hueco, ocupación, motivo, totales de vida y cabida.
            var all = new List<Action>
            {
                () => _stock.Capacity(_scrap), () => _stock.Limit(_scrap), () => _stock.HasLimit(_scrap), () => _stock.Ceiling(_scrap),
                () => _stock.BinFree(_scrap), () => _stock.Free(_scrap), () => _stock.EffectiveCapacity(_scrap), () => _stock.FillRatio(_scrap),
                () => _stock.NoRoomReason(_scrap), () => _stock.LifetimeIn(_scrap), () => _stock.LifetimeOut(_scrap),
                () => _stock.LifetimeWasted(_scrap), () => _stock.CanStore(ItemBundle.Of(_items, (ItemKeys.Scrap, 1))),
            };
            foreach (Action read in all)
            {
                _stock.BeginReads(reads);
                read();
                _stock.EndReads(reads);
                Assert.AreEqual(1, reads.Count);
                Assert.AreEqual(_scrap.Index, reads[0]);
                Assert.AreEqual(0, reads.CheckCount);
            }

            // El coste, por sus comprobaciones.
            _stock.BeginReads(reads);
            _stock.CanAfford(ItemBundle.Of(_items, (ItemKeys.Scrap, 1)));
            _stock.EndReads(reads);
            Assert.AreEqual(0, reads.Count);
            Assert.AreEqual(1, reads.CheckCount);
            Assert.AreEqual(_scrap.Index, reads.CheckAt(0));
        }

        [Test]
        public void AQuestionOfWhetherThereIsEnoughCountsOnlyWhenItsAnswerChanges()
        {
            _stock.Add(_scrap, 30);
            var reads = new StockReads();
            _stock.BeginReads(reads);
            Assert.IsTrue(_stock.Has(_scrap, 10));
            Assert.IsTrue(_stock.Has(_scrap, 20));
            Assert.IsFalse(_stock.Has(_scrap, 60));
            Assert.IsFalse(_stock.Has(_scrap, 50));
            _stock.EndReads(reads);
            Assert.AreEqual(0, reads.Count);
            Assert.AreEqual(1, reads.CheckCount);
            Assert.AreEqual(20, reads.AtLeast(_scrap.Index), "La mayor que había.");
            Assert.AreEqual(50, reads.Below(_scrap.Index), "La menor que faltaba.");

            // Mientras las respuestas sean las mismas, no cuenta: ni la cantidad ni la capacidad.
            _stock.Add(_scrap, 15);
            _stock.SetCapacity(_scrap, 90);
            _stock.Remove(_scrap, 25);
            Assert.AreEqual(20, _stock.Get(_scrap));
            Assert.IsFalse(_stock.ChangedSince(reads), "Con 20 sigue habiendo 20.");
            _stock.Remove(_scrap, 1);
            Assert.IsTrue(_stock.ChangedSince(reads), "Con 19 ya no hay 20.");
            _stock.Add(_scrap, 30);
            Assert.IsFalse(_stock.ChangedSince(reads), "Con 49 sigue faltando para 50.");
            _stock.Add(_scrap, 1);
            Assert.IsTrue(_stock.ChangedSince(reads), "Con 50 ya hay 50.");

            // Si además se lee la cantidad, cuenta cualquier cambio.
            _stock.BeginReads(reads);
            _stock.Has(_scrap, 10);
            _stock.Get(_scrap);
            _stock.EndReads(reads);
            Assert.IsTrue(reads.IsMarked(_scrap.Index));
            _stock.Add(_scrap, 1);
            Assert.IsTrue(_stock.ChangedSince(reads));

            // Un coste deja de comprobar tras lo primero que falta: lo de después no se leyó.
            ItemBundle cost = ItemBundle.Of(_items, (ItemKeys.Brass, 5), (ItemKeys.Scrap, 10));
            ItemId first = cost[0].Item, second = cost[1].Item;
            _stock.Remove(_scrap, _stock.Get(_scrap));
            _stock.BeginReads(reads);
            Assert.IsFalse(_stock.CanAfford(cost));
            _stock.EndReads(reads);
            Assert.AreEqual(1, reads.CheckCount);
            Assert.AreEqual(first.Index, reads.CheckAt(0));
            _stock.Add(second, 20);
            Assert.IsFalse(_stock.ChangedSince(reads), "Lo de después no se comprobó.");
            _stock.Add(first, 10);
            Assert.IsTrue(_stock.ChangedSince(reads), "Lo primero ya alcanza: el coste puede cambiar de respuesta.");

            // Una cantidad pedida que no es un número no tiene umbral: cuenta como leída.
            _stock.BeginReads(reads);
            Assert.IsFalse(_stock.Has(_scrap, double.NaN));
            _stock.EndReads(reads);
            Assert.AreEqual(1, reads.Count);
            Assert.AreEqual(0, reads.CheckCount);
        }

        [Test]
        public void ANestedReadingPassesItsChecksOutAndAReplayKeepsTheirThresholds()
        {
            _stock.Add(_scrap, 30);
            var outer = new StockReads();
            var inner = new StockReads();
            _stock.BeginReads(outer);
            _stock.Has(_scrap, 40);
            _stock.BeginReads(inner);
            _stock.Has(_scrap, 10);
            _stock.Has(_brass, 1);
            _stock.EndReads(inner);
            _stock.EndReads(outer);
            Assert.AreEqual(2, inner.CheckCount);
            Assert.AreEqual(2, outer.CheckCount, "Lo que comprueba el de dentro también lo comprueba el de fuera.");
            Assert.AreEqual(10, outer.AtLeast(_scrap.Index));
            Assert.AreEqual(40, outer.Below(_scrap.Index));
            Assert.AreEqual(1, outer.Below(_brass.Index));

            // El de dentro no recompone: el de fuera hereda sus umbrales.
            _stock.BeginReads(outer);
            _stock.Replay(inner);
            _stock.EndReads(outer);
            Assert.AreEqual(2, outer.CheckCount);
            Assert.AreEqual(10, outer.AtLeast(_scrap.Index));
            Assert.AreEqual(double.PositiveInfinity, outer.Below(_scrap.Index), "La de 40 era solo del de fuera, que no volvió a comprobarla.");
            _stock.Remove(_scrap, 25);
            Assert.IsTrue(_stock.ChangedSince(outer), "Con 5 ya no hay 10.");
        }

        private static readonly StockView OverReserve = (have, reserve, cap) => Math.Floor(Math.Min(cap, have - reserve));

        [Test]
        public void AViewCountsOnlyWhenWhatItShowsChanges()
        {
            _stock.Add(_scrap, 30.4);
            var reads = new StockReads();
            _stock.BeginReads(reads);
            Assert.AreEqual(30, _stock.View(_scrap, Stockpile.Whole));
            Assert.AreEqual(30, _stock.View(_scrap, Stockpile.Whole));
            Assert.AreEqual(25, _stock.View(_scrap, OverReserve, 5, 100));
            Assert.AreEqual(24, _stock.View(_scrap, OverReserve, 6, 100));
            _stock.EndReads(reads);
            Assert.AreEqual(0, reads.Count, "Una vista no anota el artículo.");
            Assert.AreEqual(0, reads.CheckCount);
            Assert.AreEqual(3, reads.ViewCount, "La misma vista con los mismos parámetros se anota una vez.");
            Assert.AreEqual(_scrap.Index, reads.ViewItem(0));
            Assert.AreSame(Stockpile.Whole, reads.ViewOf(0));
            Assert.AreEqual(30, reads.ViewResult(0));
            Assert.AreEqual(5, reads.ViewA(1));
            Assert.AreEqual(100, reads.ViewB(1));
            Assert.AreEqual(6, reads.ViewA(2));

            // Mientras dé lo mismo, no cuenta: ni la cantidad ni la capacidad.
            _stock.Remove(_scrap, 0.3);
            _stock.SetCapacity(_scrap, 90);
            Assert.IsFalse(_stock.ChangedSince(reads), "Con 30,1 siguen siendo 30, 25 y 24.");
            _stock.Remove(_scrap, 0.2);
            Assert.IsTrue(_stock.ChangedSince(reads), "Con 29,9 son 29.");
            _stock.Add(_scrap, 0.2);
            Assert.IsFalse(_stock.ChangedSince(reads), "Vuelve a dar lo mismo: no cuenta.");
            _stock.Add(_scrap, 1e4);
            Assert.IsTrue(_stock.ChangedSince(reads), "La vista con tope sigue en 100, pero la de las unidades enteras no.");

            // Si además se lee la cantidad, cuenta cualquier cambio.
            _stock.BeginReads(reads);
            _stock.View(_scrap, Stockpile.Whole);
            _stock.Get(_scrap);
            _stock.EndReads(reads);
            Assert.IsTrue(reads.IsMarked(_scrap.Index));
            _stock.Add(_scrap, 0.01);
            Assert.IsTrue(_stock.ChangedSince(reads));

            // Volver a abrir la lectura la deja sin vistas; otras existencias cuentan siempre.
            _stock.BeginReads(reads);
            _stock.EndReads(reads);
            Assert.AreEqual(0, reads.ViewCount);
            Assert.Throws<ArgumentNullException>(() => _stock.View(_scrap, null));
            Assert.AreEqual(Math.Floor(_stock.Get(_scrap) + SafeNumber.Epsilon), _stock.View(_scrap, Stockpile.Whole), "Sin lectura abierta también responde.");
        }

        [Test]
        public void ANestedReadingPassesItsViewsOutAndAReplayKeepsTheirResults()
        {
            _stock.Add(_scrap, 30.4);
            var outer = new StockReads();
            var inner = new StockReads();
            _stock.BeginReads(outer);
            _stock.View(_scrap, OverReserve, 5, 100);
            _stock.BeginReads(inner);
            _stock.View(_scrap, Stockpile.Whole);
            _stock.View(_brass, Stockpile.Whole);
            _stock.EndReads(inner);
            _stock.EndReads(outer);
            Assert.AreEqual(2, inner.ViewCount);
            Assert.AreEqual(3, outer.ViewCount, "Lo que ve el de dentro también lo ve el de fuera.");

            // El de dentro no recompone: el de fuera hereda sus vistas con lo que dieron.
            _stock.BeginReads(outer);
            _stock.Replay(inner);
            _stock.EndReads(outer);
            Assert.AreEqual(2, outer.ViewCount, "La de la reserva era solo del de fuera, que no volvió a verla.");
            Assert.AreSame(Stockpile.Whole, outer.ViewOf(0));
            Assert.AreEqual(30, outer.ViewResult(0));
            Assert.AreEqual(0, outer.ViewResult(1));
            _stock.Remove(_scrap, 0.3);
            Assert.IsFalse(_stock.ChangedSince(outer));
            _stock.Add(_brass, 1);
            Assert.IsTrue(_stock.ChangedSince(outer), "Ya hay un latón entero.");
        }

        [Test]
        public void ANestedReadingNotesInBothAndAReplayPassesItsItemsOut()
        {
            var outer = new StockReads();
            var inner = new StockReads();
            _stock.BeginReads(outer);
            _stock.BeginReads(inner);
            Assert.Throws<InvalidOperationException>(() => _stock.EndReads(outer), "Se cierran en orden inverso.");
            Assert.Throws<InvalidOperationException>(() => _stock.BeginReads(inner), "Ya está abierta.");
            _stock.Get(_scrap);
            _stock.EndReads(inner);
            _stock.Get(_brass);
            _stock.EndReads(outer);
            Assert.AreEqual(1, inner.Count);
            Assert.AreEqual(2, outer.Count, "Lo que lee el de dentro también lo lee el de fuera.");

            // El de dentro no recompone: el de fuera hereda lo que leyó la vez anterior.
            _stock.BeginReads(outer);
            _stock.Replay(inner);
            _stock.EndReads(outer);
            Assert.AreEqual(1, outer.Count);
            Assert.AreEqual(_scrap.Index, outer[0]);
            _stock.Replay(inner);
            Assert.IsFalse(_stock.Reading, "Sin lectura abierta no hay a quién pasarlo.");
        }

        [Test]
        public void TheFreeRoomOfASharedFacilityNotesTheItemsThatShareIt()
        {
            GameManager game = GameComposition.CreateGame(TestGames.Config());
            game.Start();
            EconomyState economy = game.Context.Services.Get<EconomyState>();
            Stockpile stock = economy.Base;
            Assert.IsNotNull(stock.Layout);
            ItemId scrap = economy.Catalog.Require(ItemKeys.Scrap), brass = economy.Catalog.Require(ItemKeys.Brass);
            var reads = new StockReads();
            stock.BeginReads(reads);
            stock.Free(scrap);
            stock.EndReads(reads);
            CollectionAssert.Contains(Enumerable.Range(0, reads.Count).Select(i => reads[i]).ToList(), brass.Index,
                "Chatarra y latón comparten el patio de acopio: el hueco de una depende de la otra.");
            stock.Add(brass, 1);
            Assert.IsTrue(stock.ChangedSince(reads));
            game.Dispose();
        }
    }

    public sealed class EconomyIntegrationTests
    {
        private static GameManager StartGame(out EconomyState economy)
        {
            GameManager game = GameComposition.CreateGame(TestGames.Config());
            game.Start();
            game.SetSpeed(SimSpeed.Paused);
            economy = game.Context.Services.Get<EconomyState>();
            return game;
        }

        [Test]
        public void BaseStartsWithCatalogAllotment()
        {
            StartGame(out EconomyState economy);
            ItemId scrap = economy.Catalog.Require(ItemKeys.Scrap);
            Assert.AreEqual(40, economy.Base.Get(scrap));
            Assert.AreEqual(500, economy.Base.Capacity(scrap));
            Assert.AreSame(economy.Base, economy.GetLocation(EconomyState.BaseLocationId));
            Assert.Throws<KeyNotFoundException>(() => economy.GetLocation("loc.none"));
        }

        [Test]
        public void GrantCommandAddsAndReportsOverflow()
        {
            GameManager game = StartGame(out EconomyState economy);
            ItemId powder = economy.Catalog.Require(ItemKeys.Powder);
            var grant = new GrantItemsCommand(EconomyState.BaseLocationId,
                ItemBundle.Single(powder, 200), "ASIGNACIÓN DEL ALTO MANDO");
            game.Enqueue(grant);
            game.Step(1);

            Assert.AreEqual(150, economy.Base.Get(powder));
            Assert.AreEqual(55, grant.Wasted, 1e-9);
            // El primer ciclo cierra con la orden de operaciones del escenario (0.0.95): el parte se busca por su texto.
            LogEntry overflow = game.Log.FindLatestContaining("EXCEDENTE PERDIDO");
            Assert.IsTrue(overflow.IsValid);
            Assert.AreEqual(Precedence.Priority, overflow.Precedence);

            game.Enqueue(new GrantItemsCommand("loc.none", ItemBundle.Single(powder, 1), null));
            game.Step(1);
            StringAssert.Contains("UBICACIÓN DESCONOCIDA", game.Log.Latest.Message);
        }

        [Test]
        public void RatesAreComputedPerSimulationSecond()
        {
            GameManager game = StartGame(out EconomyState economy);
            ItemId scrap = economy.Catalog.Require(ItemKeys.Scrap);
            for (int i = 0; i < 30; i++)
            {
                game.Enqueue(new GrantItemsCommand(EconomyState.BaseLocationId, ItemBundle.Single(scrap, 0.5), "PRUEBA"));
                game.Step(1);
            }

            // 30 ciclos = 3 s con 5 kg/s.
            Assert.AreEqual(5, economy.Base.Rate(scrap).Inflow, 1e-9);
        }

        [Test]
        public void DailyStockReportAtDawn()
        {
            GameManager game = StartGame(out EconomyState economy);
            game.Step(14400);
            var reports = new List<LogEntry>();
            game.Log.Query(LogFilter.ForChannel(LogChannel.Logistics), reports);
            LogEntry report = reports.Find(e => e.Origin == EconomySystem.QuartermasterCallsign);
            Assert.IsTrue(report.IsValid);
            StringAssert.StartsWith("D+1. PARTE DE EXISTENCIAS BASE CENTRAL: CHT 40/500 0/S; QUI 20/300", report.Message);
            StringAssert.Contains("EXD 0 0/S", report.Message);
            Assert.AreEqual(1, game.Context.GetSystem<EconomySystem>().DailyReports);
        }

        [Test]
        public void EconomyStateParticipatesInHash()
        {
            GameManager a = StartGame(out EconomyState ea);
            GameManager b = StartGame(out EconomyState eb);
            Assert.AreEqual(a.ComputeStateHash(), b.ComputeStateHash());
            ea.Base.Add(ea.Catalog.Require(ItemKeys.Scrap), 1);
            Assert.AreNotEqual(a.ComputeStateHash(), b.ComputeStateHash());
        }

        [Test]
        public void ServicesRegistryRejectsDuplicates()
        {
            var registry = new ServiceRegistry();
            registry.Register(new object());
            Assert.Throws<InvalidOperationException>(() => registry.Register(new object()));
            Assert.IsFalse(registry.TryGet(out string missing));
            Assert.Throws<KeyNotFoundException>(() => registry.Get<string>());
        }
    }
}
