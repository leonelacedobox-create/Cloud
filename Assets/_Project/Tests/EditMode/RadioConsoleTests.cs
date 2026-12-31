using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;
using Retaguardia.SaveSystem.Settings;

namespace Retaguardia.Tests.EditMode
{
    /// <summary>0.0.73: consola de radio avanzada (búsqueda, redes, origen, selección, sin leer) y libro de guardia.</summary>
    public sealed class RadioConsoleTests
    {
        private static GameCatalog _catalog;

        private static GameCatalog Catalog => _catalog ?? (_catalog = GameCatalog.Load(new DirectoryCatalogSource(CatalogLocator.FindDirectory())));

        private GameManager _game;

        [TearDown]
        public void TearDown()
        {
            _game?.Dispose();
            _game = null;
        }

        private GameManager Game(int logCapacity = 0)
        {
            GameConfig cfg = TestGames.Config();
            if (logCapacity > 0) cfg.LogCapacity = logCapacity;
            _game = GameComposition.CreateGame(cfg, null, Catalog);
            _game.Start();
            return _game;
        }

        private static MilitaryLog Traffic()
        {
            var log = new MilitaryLog(256, 0);
            log.Routine(LogChannel.Logistics, "CONVOY 3", "SALIDA HACIA EL DEPÓSITO DE LAS DUNAS");
            log.Priority(LogChannel.Logistics, "CONVOY 3", "AVERÍA EN RUTA, KM 14");
            log.Routine(LogChannel.Industry, "LÍNEA 2", "LOTE DE MUNICIÓN 9 MM TERMINADO");
            log.Immediate(LogChannel.Combat, "SECTOR NORTE", "CONTACTO EN EL PERÍMETRO EXTERIOR");
            log.Routine(LogChannel.Combat, "SECTOR SUR", "SIN NOVEDAD EN EL PERÍMETRO");
            log.Routine(LogChannel.Intel, "RECONOCIMIENTO", "MOVIMIENTO HACIA EL SECTOR NORTE");
            log.Flash(LogChannel.Combat, "SECTOR NORTE", "BRECHA EN LA LÍNEA DE CONTENCIÓN");
            return log;
        }

        // ---------------------------------------------------------------- Búsqueda

        [Test]
        public void SearchIgnoresCaseAndAccentsAndTakesPhrasesExclusionsAndNumbers()
        {
            Assert.AreEqual('A', RadioSearch.Fold('á'));
            Assert.AreEqual('N', RadioSearch.Fold('ñ'));
            Assert.AreEqual('U', RadioSearch.Fold('ü'));
            Assert.AreEqual("LOGISTICA", RadioSearch.FoldText("logística"));
            Assert.IsTrue(RadioSearch.None.IsEmpty);
            Assert.AreSame(RadioSearch.None, RadioSearch.Parse("   "));

            RadioSearch s = RadioSearch.Parse("convoy  averia -dunas");
            CollectionAssert.AreEqual(new[] { "CONVOY", "AVERIA" }, s.Include);
            CollectionAssert.AreEqual(new[] { "DUNAS" }, s.Exclude);
            Assert.IsTrue(s.Matches(1, "CONVOY 3", "AVERÍA EN RUTA, KM 14"), "El origen y el texto cuentan.");
            Assert.IsFalse(s.Matches(1, "CONVOY 3", "SALIDA HACIA EL DEPÓSITO DE LAS DUNAS"));
            Assert.IsFalse(RadioSearch.Parse("convoy -averia").Matches(1, "CONVOY 3", "AVERÍA EN RUTA"), "Excluido.");

            RadioSearch phrase = RadioSearch.Parse("\"linea de contencion\"");
            Assert.AreEqual(1, phrase.Include.Count);
            Assert.IsTrue(phrase.Matches(9, "SECTOR NORTE", "BRECHA EN LA LÍNEA DE CONTENCIÓN"));
            Assert.IsFalse(phrase.Matches(9, "SECTOR NORTE", "LÍNEA SIN CONTENCIÓN"), "La frase va entera.");

            RadioSearch number = RadioSearch.Parse("#4");
            Assert.AreEqual(4, number.Sequence);
            Assert.IsTrue(number.Matches(4, "X", "Y"));
            Assert.IsFalse(number.Matches(5, "X", "Y"));

            Assert.AreEqual("BRECHA EN LA [LÍNEA] DE [CONTENCIÓN]",
                RadioSearch.Parse("linea contencion").Mark("BRECHA EN LA LÍNEA DE CONTENCIÓN", "[", "]"));
            Assert.AreEqual("[NORTE] Y [NORTE]", RadioSearch.Parse("nor norte").Mark("NORTE Y NORTE", "[", "]"), "Los tramos se funden.");
            Assert.AreEqual(RadioSearch.MaxTerms, RadioSearch.Parse("a b c d e f g h i j k").Include.Count);
        }

        [Test]
        public void TheConsoleFiltersBySearchNetworkAndOriginAndCountsEachNetwork()
        {
            MilitaryLog log = Traffic();
            var radio = new RadioConsoleModel();
            radio.Refresh(log);
            Assert.AreEqual(7, radio.Matched);
            Assert.IsFalse(radio.Filtered);
            Assert.AreEqual(3, radio.ChannelHits(LogChannel.Combat));

            radio.Search = "perimetro";
            radio.Refresh(log);
            Assert.AreEqual(2, radio.Lines.Count, "Sin acentos: PERÍMETRO.");
            StringAssert.Contains(RadioConsoleModel.MarkOpen + "PERÍMETRO" + RadioConsoleModel.MarkClose, radio.Lines[0].Display);
            StringAssert.DoesNotContain("<mark", radio.Lines[0].Text, "La transcripción queda limpia.");
            radio.Highlight = false;
            radio.Refresh(log);
            Assert.AreEqual(radio.Lines[0].Text, radio.Lines[0].Display);
            radio.Highlight = true;

            radio.Search = "norte";
            radio.Refresh(log);
            Assert.AreEqual(3, radio.Matched, "Origen SECTOR NORTE dos veces y el texto del reconocimiento.");
            Assert.AreEqual(2, radio.ChannelHits(LogChannel.Combat));
            Assert.AreEqual(1, radio.ChannelHits(LogChannel.Intel));
            radio.SoloChannel(LogChannel.Combat);
            radio.Refresh(log);
            Assert.AreEqual(2, radio.Matched);
            Assert.AreEqual(1, radio.ChannelHits(LogChannel.Intel), "La cuenta de cada red no depende de las redes visibles.");
            StringAssert.Contains("REDES: COMBATE", radio.FilterSummary);
            StringAssert.Contains("BUSCAR: NORTE", radio.FilterSummary);
            radio.SoloChannel(LogChannel.Combat);
            Assert.AreEqual(LogChannelMask.All, radio.Channels, "Solo esa red dos veces: todas.");

            radio.ClearFilters();
            radio.Channels = LogChannel.Combat.ToMask();
            Assert.AreEqual(LogChannel.Combat.ToMask(), radio.ToggleChannel(LogChannel.Combat), "La última red visible no se oculta.");
            radio.Channels = LogChannelMask.None;
            Assert.AreEqual(LogChannelMask.All, radio.Channels);

            radio.Origin = "SECTOR NORTE";
            radio.Filter = RadioFilter.Critical;
            radio.Refresh(log);
            Assert.AreEqual(2, radio.Lines.Count);
            Assert.IsTrue(radio.Lines.All(l => l.Origin == "SECTOR NORTE" && l.Precedence >= Precedence.Immediate));
            Assert.AreEqual("INMEDIATO Y FLASH · ORIGEN: SECTOR NORTE", radio.FilterSummary);
            Assert.AreEqual(7, radio.Retained);
        }

        [Test]
        public void AlertsAndUnreadPartsIgnoreWhatTheFilterHides()
        {
            MilitaryLog log = Traffic();
            var radio = new RadioConsoleModel();
            radio.Channels = LogChannel.Industry.ToMask();
            radio.Refresh(log);
            Assert.IsTrue(radio.HasPendingAlert, "El FLASH alerta aunque la consola muestre solo industria.");
            Assert.AreEqual(Precedence.Flash, radio.PendingAlert);
            radio.AcknowledgeAlert();
            radio.MarkAllRead();
            radio.Channels = LogChannelMask.All;
            radio.Refresh(log);
            Assert.AreEqual(4, radio.Unread, "Lo oculto posterior al último parte leído queda sin leer.");
            radio.MarkAllRead();
            Assert.AreEqual(0, radio.Unread);
            log.Routine(LogChannel.Logistics, "CONVOY 4", "LLEGADA A BASE CENTRAL");
            log.Routine(LogChannel.Logistics, "CONVOY 5", "LLEGADA A BASE CENTRAL");
            radio.Refresh(log);
            Assert.AreEqual(2, radio.Unread, "Partes llegados mientras el operador revisa atrás.");
            Assert.IsFalse(radio.HasPendingAlert, "La rutina no alerta.");
            radio.MarkAllRead();
            Assert.AreEqual(0, radio.Unread);

            var other = new MilitaryLog(64, 0);
            other.Routine(LogChannel.Command, "MANDO", "CAMPAÑA NUEVA");
            radio.Select(3);
            radio.Refresh(other);
            Assert.IsFalse(radio.HasSelection, "Otro registro: la selección de antes no vale.");
            Assert.AreEqual(1, radio.Unread);
        }

        [Test]
        public void TheSelectedPartShowsItsDetailAndItsOriginCanBeIsolated()
        {
            MilitaryLog log = Traffic();
            var radio = new RadioConsoleModel();
            radio.Refresh(log);
            long breach = radio.Lines.Last().Sequence;
            radio.Select(breach);
            Assert.IsTrue(radio.HasSelection);
            StringAssert.StartsWith("PARTE " + breach + " · ", radio.SelectedDetail);
            StringAssert.Contains("RED DE COMBATE · FLASH · ORIGEN SECTOR NORTE", radio.SelectedDetail);
            Assert.IsTrue(radio.SelectedInLog);
            Assert.AreEqual(WatchResult.Unknown, radio.SelectedNote, "Sin libro enlazado no se anota.");
            radio.FilterSelectedOrigin();
            radio.Refresh(log);
            Assert.AreEqual(2, radio.Lines.Count);
            radio.FilterSelectedOrigin();
            Assert.AreEqual(string.Empty, radio.Origin, "Dos veces: todos los orígenes.");
            radio.Select(9999);
            Assert.IsFalse(radio.HasSelection, "Un parte que no existe no queda seleccionado.");
        }

        [Test]
        public void TheIncrementalConsoleMatchesAFreshOneWhilePartsLeaveTheLog()
        {
            var log = new MilitaryLog(32, 0);
            var live = new RadioConsoleModel(10) { Search = "convoy -averia", Filter = RadioFilter.All };
            live.Channels = LogChannel.Logistics.ToMask() | LogChannel.Combat.ToMask();
            string[] origins = { "CONVOY 1", "CONVOY 2", "SECTOR NORTE", "LÍNEA 3" };
            for (int i = 0; i < 150; i++)
            {
                LogChannel channel = i % 3 == 0 ? LogChannel.Combat : i % 3 == 1 ? LogChannel.Logistics : LogChannel.Industry;
                string message = i % 5 == 0 ? "AVERÍA EN RUTA " + i : "PARTE DE CONVOY " + i;
                if (i % 7 == 0) log.Priority(channel, origins[i % 4], message);
                else log.Routine(channel, origins[i % 4], message);
                if (i == 60) live.MarkAllRead();
                live.Refresh(log);
                var fresh = new RadioConsoleModel(10) { Search = "convoy -averia", Filter = RadioFilter.All };
                fresh.Channels = live.Channels;
                fresh.Refresh(log);
                Assert.AreEqual(fresh.Matched, live.Matched, "Parte " + i);
                for (int c = 0; c < LogLabels.ChannelCount; c++)
                    Assert.AreEqual(fresh.ChannelHits((LogChannel)c), live.ChannelHits((LogChannel)c), "Parte " + i + ", red " + c);
                CollectionAssert.AreEqual(fresh.Lines.Select(l => l.Sequence), live.Lines.Select(l => l.Sequence), "Parte " + i);
                if (i > 60) Assert.AreEqual(fresh.Lines.Count(l => l.Sequence > 61) > 0, live.Unread > 0);
            }

            Assert.AreEqual(32, log.Count);
            Assert.Greater(log.TotalEvicted, 100);
            live.Channels = LogChannelMask.All;
            live.Refresh(log);
            var all = new RadioConsoleModel(10) { Search = "convoy -averia" };
            all.Refresh(log);
            Assert.AreEqual(all.Matched, live.Matched, "Cambiar las redes no rehace el índice y sigue cuadrando.");
        }

        // ---------------------------------------------------------------- Libro de guardia

        [Test]
        public void TheWatchBookNotesStrikesAndClearsThroughOrders()
        {
            GameManager g = Game();
            WatchBook book = g.Context.WatchBook;
            LogEntry part = g.Log.Immediate(LogChannel.Combat, "SECTOR NORTE", "CONTACTO EN EL PERÍMETRO");
            Assert.AreEqual(WatchResult.Ok, book.CanNote(part.Sequence));
            var note = new NoteLogEntryCommand(part.Sequence);
            g.Enqueue(note);
            g.Step(1);
            Assert.AreEqual(WatchResult.Ok, note.Result);
            Assert.IsTrue(book.Contains(part.Sequence));
            Assert.IsTrue(book.TryGet(part.Sequence, out WatchNote n));
            Assert.AreEqual("CONTACTO EN EL PERÍMETRO.", n.Message);
            Assert.AreEqual(Precedence.Immediate, n.Precedence);
            long posted = g.Log.TotalPosted;

            var again = new NoteLogEntryCommand(part.Sequence);
            g.Enqueue(again);
            g.Step(1);
            Assert.AreEqual(WatchResult.AlreadyNoted, again.Result);
            Assert.AreEqual(posted + 1, g.Log.TotalPosted, "El rechazo se informa por la red de mando.");
            StringAssert.Contains("YA ANOTADO", g.Log.Latest.Message);
            Assert.AreEqual(WatchBook.Callsign, g.Log.Latest.Origin);

            var unknown = new NoteLogEntryCommand(999999);
            g.Enqueue(unknown);
            g.Step(1);
            Assert.AreEqual(WatchResult.Unknown, unknown.Result);

            for (int i = 0; i < WatchBook.Capacity + 3; i++)
            {
                LogEntry e = g.Log.Routine(LogChannel.Logistics, "CONVOY " + i, "LLEGADA " + i);
                g.Enqueue(new NoteLogEntryCommand(e.Sequence));
            }

            g.Step(1);
            Assert.AreEqual(WatchBook.Capacity, book.Count);
            StringAssert.Contains("LIBRO COMPLETO", g.Log.Latest.Message);

            var strike = new StrikeWatchNoteCommand(part.Sequence);
            g.Enqueue(strike);
            g.Step(1);
            Assert.AreEqual(WatchResult.Ok, strike.Result);
            Assert.IsFalse(book.Contains(part.Sequence));
            Assert.AreEqual(WatchBook.Capacity - 1, book.Count);

            var clear = new ClearWatchBookCommand();
            g.Enqueue(clear);
            g.Step(1);
            Assert.AreEqual(WatchBook.Capacity - 1, clear.Cleared);
            Assert.AreEqual(0, book.Count);
            StringAssert.StartsWith("LIBRO DE GUARDIA CERRADO A LAS", g.Log.Latest.Message);
            Assert.AreEqual(WatchBook.Capacity, book.TotalNoted, "El primero y los que cupieron.");
            Assert.AreEqual(WatchBook.Capacity, book.TotalStruck, "Uno retirado y el resto al cerrar.");
        }

        [Test]
        public void NotesOutliveThePartsLeavingTheLogAndTravelWithTheCampaign()
        {
            GameManager g = Game(64);
            LogEntry part = g.Log.Flash(LogChannel.Combat, "SECTOR ESTE", "BRECHA EN EL PUESTO 4");
            g.Enqueue(new NoteLogEntryCommand(part.Sequence));
            g.Step(1);
            for (int i = 0; i < 200; i++) g.Log.Routine(LogChannel.Logistics, "CONVOY " + i, "PARTE DE RUTINA " + i);
            Assert.IsFalse(g.Log.TryFind(part.Sequence, out LogEntry _), "El parte salió del registro circular.");
            Assert.IsTrue(g.Context.WatchBook.Contains(part.Sequence), "La anotación sigue.");

            var radio = new RadioConsoleModel();
            radio.Refresh(g.Log, g.Context.WatchBook);
            Assert.AreEqual(1, radio.BookCount);
            radio.Select(part.Sequence);
            Assert.IsTrue(radio.HasSelection);
            Assert.IsFalse(radio.SelectedInLog);
            StringAssert.Contains("FUERA DEL REGISTRO DE RADIO", radio.SelectedDetail);
            StringAssert.Contains("ANOTADO A LAS", radio.SelectedDetail);
            Assert.AreEqual(WatchResult.AlreadyNoted, radio.SelectedNote);
            radio.BookMode = true;
            radio.Refresh(g.Log, g.Context.WatchBook);
            Assert.AreEqual(1, radio.Lines.Count);
            Assert.IsTrue(radio.Lines[0].Noted);
            StringAssert.EndsWith("SECTOR ESTE: BRECHA EN EL PUESTO 4.", radio.Lines[0].Text);
            radio.Search = "convoy";
            radio.Refresh(g.Log, g.Context.WatchBook);
            Assert.AreEqual(0, radio.Lines.Count, "El libro también se filtra.");

            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(g, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg, null, Catalog), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                WatchBook copy = load.Game.Context.WatchBook;
                Assert.AreEqual(1, copy.Count);
                Assert.IsTrue(copy.TryGet(part.Sequence, out WatchNote n));
                Assert.AreEqual("BRECHA EN EL PUESTO 4.", n.Message);
                Assert.AreEqual(Precedence.Flash, n.Precedence);
                Assert.AreEqual(g.ComputeStateHash(), load.Game.ComputeStateHash());
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void TheConsoleOrdersTheBookFromTheSelection()
        {
            GameManager g = Game();
            var radio = new RadioConsoleModel();
            LogEntry part = g.Log.Priority(LogChannel.Industry, "LÍNEA 1", "AVERÍA EN LA PRENSA");
            radio.Refresh(g.Log, g.Context.WatchBook);
            Assert.IsNull(radio.NoteSelected(g), "Sin selección no hay orden.");
            radio.Select(part.Sequence);
            Assert.AreEqual(WatchResult.Ok, radio.SelectedNote);
            Assert.IsNotNull(radio.NoteSelected(g));
            g.Step(1);
            radio.Refresh(g.Log, g.Context.WatchBook);
            Assert.AreEqual(WatchResult.AlreadyNoted, radio.SelectedNote);
            Assert.IsTrue(radio.Lines.Single(l => l.Sequence == part.Sequence).Noted, "La línea queda marcada como anotada.");
            Assert.IsNull(radio.NoteSelected(g));
            Assert.IsNotNull(radio.StrikeSelected(g));
            g.Step(1);
            radio.Refresh(g.Log, g.Context.WatchBook);
            Assert.AreEqual(WatchResult.Ok, radio.SelectedNote);
            Assert.AreEqual(0, radio.BookCount);
            Assert.IsNull(RadioConsoleModel.ClearBook(g), "Libro vacío: nada que cerrar.");
        }

        // ---------------------------------------------------------------- Ajustes y coste

        [Test]
        public void NetworkSettingsAndShortcutsReachTheConsole()
        {
            var s = new CommandSettings(Catalog.Settings);
            var m = new CommandCenterModel();
            SettingsBridge.Apply(s, m);
            Assert.AreEqual(LogChannelMask.All, m.Radio.Channels);
            Assert.IsTrue(m.Radio.Highlight);
            Assert.AreEqual(2, SettingsBridge.SetChannels(s, LogChannel.Combat.ToMask() | LogChannel.Intel.ToMask() | LogChannel.Command.ToMask()
                | LogChannel.Logistics.ToMask() | LogChannel.System.ToMask()));
            Assert.IsFalse(s.GetBool("set.radio.net.industry"));
            Assert.IsFalse(s.GetBool("set.radio.net.doctrine"));
            s.SetBool(SettingIds.Highlight, false);
            SettingsBridge.Apply(s, m);
            Assert.IsFalse(m.Radio.Shows(LogChannel.Industry));
            Assert.IsTrue(m.Radio.Shows(LogChannel.Combat));
            Assert.IsFalse(m.Radio.Highlight);
            foreach (string net in SettingIds.RadioNets) s.SetBool(SettingIds.RadioNetPrefix + net, false);
            Assert.AreEqual(LogChannelMask.All, SettingsBridge.ChannelsOf(s), "Sin ninguna red marcada, todas.");

            var map = new ShortcutMap();
            map.Refresh(s);
            Assert.IsTrue(map.TryGet("B", out Shortcut search));
            Assert.AreEqual(ShortcutAction.Search, search.Action);
            Assert.IsTrue(map.TryGet("L", out Shortcut book));
            Assert.AreEqual(ShortcutAction.Book, book.Action);
        }

        [Test]
        public void RebuildingReusesFormattedLinesAndASteadyConsoleCostsNothing()
        {
            GameManager g = Game();
            for (int i = 0; i < 400; i++) g.Log.Routine(LogChannel.Logistics, "CONVOY " + (i % 9), "PARTE DE RUTINA NÚMERO " + i);
            var radio = new RadioConsoleModel();
            radio.Refresh(g.Log, g.Context.WatchBook);
            radio.Search = "convoy rutina";
            radio.Refresh(g.Log, g.Context.WatchBook);
            Assert.AreEqual(RadioConsoleModel.DefaultMaxLines, radio.Lines.Count);
            string kept = radio.Lines[radio.Lines.Count - 2].Display;
            g.Log.Routine(LogChannel.Logistics, "CONVOY 1", "PARTE DE RUTINA FINAL");
            radio.Refresh(g.Log, g.Context.WatchBook);
            Assert.AreSame(kept, radio.Lines[radio.Lines.Count - 3].Display, "La línea ya marcada se reutiliza tal cual.");

            for (int i = 0; i < 50; i++) radio.Refresh(g.Log, g.Context.WatchBook);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 20000; i++) radio.Refresh(g.Log, g.Context.WatchBook);
            Assert.Less(GC.GetAllocatedBytesForCurrentThread() - before, 64, "Sin partes nuevos, la consola no asigna memoria (20 000 refrescos).");

            for (int i = 0; i < 20; i++)
            {
                g.Log.Routine(LogChannel.Logistics, "CONVOY 2", "PARTE DE RUTINA EXTRA " + i);
                radio.Refresh(g.Log, g.Context.WatchBook);
            }

            before = GC.GetAllocatedBytesForCurrentThread();
            const int parts = 50;
            for (int i = 0; i < parts; i++)
            {
                g.Log.Routine(LogChannel.Logistics, "CONVOY 2", "PARTE DE RUTINA EXTRA");
                radio.Refresh(g.Log, g.Context.WatchBook);
            }

            long perPart = (GC.GetAllocatedBytesForCurrentThread() - before) / parts;
            Assert.Less(perPart, 4096, "Un parte nuevo cuesta su propia línea, no las 160: " + perPart + " B.");
        }
    }
}
