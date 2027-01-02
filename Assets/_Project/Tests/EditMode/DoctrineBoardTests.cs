using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Personnel;
using Retaguardia.Presentation;
using Retaguardia.Progression.Doctrine;
using Retaguardia.Progression.Prestige;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>
    /// Cuadro de Mando Doctrinal (0.0.68): catálogo y validador; entrada en servicio con la Oficina de Doctrina; corte de
    /// los modificadores por origen (prefijo más largo, origen de recogida) y por permanencia, notas, índice por área y
    /// doctrinal, partes de la ganancia y lastre; cambios con causa por encima del umbral; recomendación desde el área más
    /// débil (expediente con la mesa libre, norma pagable) y la orden que la atiende; parte diario con su serie;
    /// guardado; legado del índice de cierre; partidas anteriores; modo CUADRO DE MANDO de la pestaña DOCTRINA.
    /// </summary>
    public sealed class DoctrineBoardTests
    {
        private GameManager _game;
        private DoctrineBoardState _board;
        private DoctrineState _doctrine;
        private DoctrineTreeState _tree;
        private EconomyState _eco;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            Bind(_game);
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private void Bind(GameManager game)
        {
            _board = game.Context.Services.Get<DoctrineBoardState>();
            _doctrine = game.Context.Services.Get<DoctrineState>();
            _tree = game.Context.Services.Get<DoctrineTreeState>();
            _eco = game.Context.Services.Get<EconomyState>();
            _tps = game.Config.TicksPerSecond;
            TestGames.NoUpkeep(game);
        }

        // ---------------------------------------------------------------- Utilidades

        private long Now => _game.CurrentTime.TotalSeconds / 60;

        private void Minutes(long minutes) => _game.Step(minutes * _tps);

        /// <summary>Avanza hasta el minuto siguiente a la próxima hora en punto (el corte de esa hora ya hecho).</summary>
        private void NextHour() => Minutes(60 - Now % 60 + 1);

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private void Count(string key, double amount) => _game.Context.Counters.Add(key, amount);

        private void Give(double dossiers) => _eco.Base.Add(_eco.Catalog.Require("res.dossiers"), dossiers);

        private void OpenOffice()
        {
            Count("cal.days", 2);
            Minutes(2);
            Assert.IsTrue(_doctrine.Constituted);
            Assert.IsTrue(_board.Open);
        }

        private void Source(string id, string stat, ModifierKind kind, double value) => _game.Context.Modifiers.SetSource(id, new[] { new StatModifier(stat, kind, value) });

        private int OriginAt(string abbr) => _board.Origins.First(o => o.Abbr == abbr).Index;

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

        private static string LastLog(GameManager game, string fragment)
        {
            for (int i = game.Log.Count - 1; i >= 0; i--)
            {
                string m = game.Log[i].Message;
                if (m != null && m.Contains(fragment)) return m;
            }

            return string.Empty;
        }

        private static string Rejects(Action<JsonArray> change)
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Board));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.Board, JsonWriter.Write(doc));
            var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            return ex.Message;
        }

        private static JsonObject Entry(JsonArray entries, string id)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                JsonObject o = entries[i].AsObject();
                if (o.GetString("id", string.Empty) == id) return o;
            }

            throw new AssertionException("Sin entrada " + id);
        }

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void TheCatalogDefinesAreasOriginsAndIndicators()
        {
            GameCatalog c = _game.Context.Services.Get<EconomyState>() != null ? _board.Catalog : null;
            Assert.IsNotNull(c);
            Assert.IsTrue(c.HasBoard);
            DoctrineBoardDefinition b = c.BoardDefinition;
            Assert.AreEqual("CUADRO DE MANDO DOCTRINAL", b.Name);
            Assert.AreEqual(8, b.ReportHour);
            Assert.AreEqual(7, b.SeriesDays);
            Assert.AreEqual(12, b.Changes);
            Assert.AreEqual(0.05, b.ChangeShare, 1e-12);
            CollectionAssert.AreEqual(new[] { "IND", "LOG", "FRE", "RET" }, c.BoardAreas.Select(a => a.Abbr).ToArray());
            CollectionAssert.AreEqual(new[] { "doc.branch.ret", "tre.branch.cmd" }, c.BoardAreas[3].Branches.ToArray());
            Assert.AreEqual(17, c.BoardOrigins.Count);
            Assert.AreEqual(1, c.BoardOrigins.Count(o => o.Prefix.Length == 0));
            CollectionAssert.AreEquivalent(new[] { "doc:", "tre:", "hon:", "prs:" }, c.BoardOrigins.Where(o => o.Tier == BoardTier.Permanent).Select(o => o.Prefix).ToArray());
            CollectionAssert.AreEquivalent(new[] { "rsc:", "upg:", "plant:", "per." }, c.BoardOrigins.Where(o => o.Tier == BoardTier.Campaign).Select(o => o.Prefix).ToArray());
            Assert.AreEqual(19, c.BoardIndicators.Count);
            Assert.AreEqual(19, c.BoardIndicators.Select(i => i.Stat).Distinct().Count());
            Assert.AreEqual(4, c.BoardIndicators.Count(i => i.Scale == BoardScale.Additive));
            Assert.IsTrue(c.BoardIndicators.Where(i => i.Scale == BoardScale.Additive).All(i => i.Unit.Length > 0));
            DoctrineBoardDefinition wear = c.BoardIndicators.First(i => i.Stat == "ind.wear");
            Assert.AreEqual(BoardBetter.Lower, wear.Better);
            Assert.AreEqual("dbd.area.ind", wear.Area);
            foreach (DoctrineBoardDefinition a in c.BoardAreas) Assert.IsTrue(c.BoardIndicators.Any(i => i.Area == a.Id), a.Id);
            Assert.AreEqual(19, _board.Indicators.Count);
            Assert.AreEqual(4.5, _board.Areas[0].WeightSum, 1e-12);
        }

        [Test]
        public void TheValidatorRejectsBrokenBoardData()
        {
            StringAssert.Contains("exactamente un origen de prefijo vacío", Rejects(e => Entry(e, "dbd.origin.other").Set("prefix", "zz:")));
            StringAssert.Contains("prefijo repetido", Rejects(e => Entry(e, "dbd.origin.exs").Set("prefix", "exo:")));
            StringAssert.Contains("no cuentan como permanentes", Rejects(e => Entry(e, "dbd.origin.other").Set("tier", "Permanent")));
            StringAssert.Contains("área desconocida", Rejects(e => Entry(e, "dbd.ind.log.risk").Set("area", "dbd.area.air")));
            StringAssert.Contains("rama desconocida", Rejects(e => Entry(e, "dbd.area.log").GetArray("branches").Add("doc.branch.air")));
            StringAssert.Contains("ya sirve a otra área", Rejects(e => Entry(e, "dbd.area.fre").GetArray("branches").Add("doc.branch.ind")));
            StringAssert.Contains("magnitud repetida", Rejects(e => Entry(e, "dbd.ind.manual.speed").Set("stat", "ind.speed")));
            StringAssert.Contains("objetivo de ganancia", Rejects(e => Entry(e, "dbd.ind.combat.watch").Set("target", 0)));
            StringAssert.Contains("necesita unidad", Rejects(e => Entry(e, "dbd.ind.personnel.morale").Set("unit", "")));
            StringAssert.Contains("área sin indicadores", Rejects(e =>
            {
                foreach (string id in new[] { "dbd.ind.log.risk", "dbd.ind.log.fuel.use", "dbd.ind.fleet.wear", "dbd.ind.log.breakdown", "dbd.ind.log.speed" }) Entry(e, id).Set("area", "dbd.area.ind");
            }));
        }

        // ---------------------------------------------------------------- Corte

        [Test]
        public void TheBoardEntersServiceWithTheOfficeAndMakesItsFirstCut()
        {
            Minutes(180);
            Assert.IsFalse(_board.Open, "Sin la oficina constituida el cuadro no está en servicio.");
            Assert.IsFalse(_board.Started);
            Assert.AreEqual(-1, _board.CutMinute);
            OpenOffice();
            Assert.IsTrue(_board.Started);
            Assert.AreEqual(Now - 1, _board.CutMinute, 1, "El primer corte, en el minuto en que entra en servicio.");
            Assert.Greater(_board.SourceTotal, 0);
            Assert.AreEqual(_game.Context.Modifiers.SourceCount, _board.SourceTotal);
            Assert.AreEqual(_board.SourceTotal, _board.Origins.Sum(o => o.Sources));
            string log = LastLog(_game, "CUADRO DE MANDO DOCTRINAL EN SERVICIO");
            StringAssert.Contains("19 INDICADORES EN 4 ÁREAS", log);
            StringAssert.Contains(" EN 17 ORÍGENES. ÍNDICE DOCTRINAL ", log);
            StringAssert.Contains("PARTE DOCTRINAL DIARIO A LAS 0800.", log);
            Assert.AreEqual(1, CountLog(_game, "CUADRO DE MANDO DOCTRINAL EN SERVICIO"));
            Assert.AreEqual(0, _board.Changes.Count, "El corte de referencia no anota cambios.");
            Minutes(120);
            Assert.AreEqual(1, CountLog(_game, "CUADRO DE MANDO DOCTRINAL EN SERVICIO"));
            Assert.AreEqual(0, _board.CutMinute % 60, "Después, un corte cada hora en punto.");
        }

        [Test]
        public void TheCutBreaksEachIndicatorDownByOriginAndTier()
        {
            OpenOffice();
            Assert.AreEqual("POS", _board.OriginOf("cmb.posture.sec.north").Abbr, "Gana el prefijo más largo.");
            Assert.AreEqual("SEC", _board.OriginOf("cmb.strategic.sec.north").Abbr);
            Assert.AreEqual("SOE", _board.OriginOf("exs:exo.night").Abbr);
            Assert.AreEqual("OEJ", _board.OriginOf("exo:exo.night").Abbr);
            Assert.AreEqual("PER", _board.OriginOf("per.mechanic").Abbr);
            Assert.AreEqual("CMB", _board.OriginOf("fuel:perimeter").Abbr);
            Assert.AreEqual("AAM", _board.OriginOf("prs:archive").Abbr);
            Assert.AreEqual("OTR", _board.OriginOf("zz.unknown").Abbr, "Sin origen catalogado, a la recogida.");
            BoardIndicator speed = _board.FindIndicator("ind.speed"), watch = _board.FindIndicator("combat.watch");
            BoardIndicator casualties = _board.FindIndicator("combat.casualties"), morale = _board.FindIndicator("personnel.morale");
            double p0 = speed.Permanent, c0 = speed.Campaign, t0 = speed.Transient, w0 = watch.Transient, k0 = casualties.Permanent, m0 = morale.Permanent;
            Source("doc:test", "ind.speed", ModifierKind.Percent, 0.06);
            Source("upg:test", "ind.speed", ModifierKind.Percent, 0.03);
            Source("exo:test", "ind.speed", ModifierKind.Percent, 0.03);
            Source("zz.test", "ind.speed", ModifierKind.Percent, -0.02);
            Source("cmb.posture.test", "combat.watch", ModifierKind.Percent, 0.06);
            Source("cmb.strategic.test", "combat.watch", ModifierKind.Percent, 0.03);
            Source("tre:test", "combat.casualties", ModifierKind.Multiply, 0.9);
            Source("hon:test", "personnel.morale", ModifierKind.Add, 2);
            NextHour();
            Assert.AreEqual(p0 + 0.06, speed.Permanent, 1e-9);
            Assert.AreEqual(c0 + 0.03, speed.Campaign, 1e-9);
            Assert.AreEqual(t0 + 0.01, speed.Transient, 1e-9, "Orden ejecutiva +3 % y fuente sin origen −2 %.");
            Assert.AreEqual(-0.02, speed.ByOrigin[OriginAt("OTR")], 1e-9);
            Assert.AreEqual(_game.Context.Modifiers.Factor("ind.speed") - 1, speed.Total, 1e-12);
            Assert.AreEqual(w0 + 0.09, watch.Transient, 1e-9);
            Assert.AreEqual(0.06, watch.ByOrigin[OriginAt("POS")], 1e-9);
            Assert.AreEqual(0.03, watch.ByOrigin[OriginAt("SEC")], 1e-9);
            Assert.AreEqual(k0 + 0.1, casualties.Permanent, 1e-9, "Las bajas mejoran al bajar: ×0.90 es +10 %.");
            Assert.AreEqual(m0 + 2, morale.Permanent, 1e-9);
            Assert.AreEqual("+2 PUNTOS", DoctrineBoardState.Gain(morale.Definition, 2));
            Assert.AreEqual("−4.0 %", DoctrineBoardState.Gain(speed.Definition, -0.04));
            Assert.AreEqual(DoctrineBoardState.ScoreOf(speed.Definition, speed.Permanent), speed.Score, 1e-12);
            foreach (BoardArea a in _board.Areas)
            {
                double s = a.Indicators.Sum(i => i.Definition.Weight * i.Score) / a.WeightSum * 100;
                Assert.AreEqual(s, a.Score, 1e-9, a.Id);
            }

            Assert.AreEqual(_board.Areas.Average(a => a.Score), _board.Index, 1e-9);
            Assert.AreEqual(1, _board.PermanentShare + _board.CampaignShare + _board.Dependence, 1e-9);
            Assert.Greater(_board.Dependence, 0);
            _game.Context.Modifiers.ClearSource("doc:test");
            _game.Context.Modifiers.ClearSource("upg:test");
            _game.Context.Modifiers.ClearSource("exo:test");
            Source("zz.test", "ind.speed", ModifierKind.Percent, -0.30);
            NextHour();
            Assert.Less(speed.Total, 0);
            Assert.GreaterOrEqual(_board.Burdened, 1, "Un indicador en pérdida cuenta como lastre.");
        }

        [Test]
        public void AChangeAboveTheThresholdIsRecordedWithItsCause()
        {
            OpenOffice();
            NextHour();
            int before = _board.TotalChanges;
            Source("doc:test", "ind.speed", ModifierKind.Percent, 0.06);
            Minutes(10);
            Assert.AreEqual(before, _board.TotalChanges, "Entre cortes no se anota nada.");
            NextHour();
            Assert.AreEqual(before + 1, _board.TotalChanges);
            BoardChange c = _board.Changes[0];
            Assert.AreEqual("dbd.ind.ind.speed", c.Indicator);
            Assert.AreEqual(0.06, c.After - c.Before, 1e-9);
            Assert.AreEqual(0, c.Minute % 60);
            StringAssert.StartsWith("CADENCIA DE LÍNEAS ", c.Text);
            StringAssert.EndsWith(": EXPEDIENTES DE DOCTRINA +6.0 %", c.Text);
            Assert.AreEqual(before + 1, (int)_game.Context.Counters.Get(DoctrineBoardSystem.ChangesCounter));

            Source("doc:test", "ind.speed", ModifierKind.Percent, 0.065);
            NextHour();
            Assert.AreEqual(before + 1, _board.TotalChanges, "Medio punto no llega al 5 % del objetivo (0.6 puntos).");

            _game.Context.Modifiers.ClearSource("doc:test");
            Source("exo:test", "ind.speed", ModifierKind.Percent, 0.02);
            NextHour();
            Assert.AreEqual(before + 2, _board.TotalChanges);
            StringAssert.Contains(": EXPEDIENTES DE DOCTRINA −6.5 %, ÓRDENES EJECUTIVAS +2.0 %", _board.Changes[0].Text, "Dos causas: la mayor primero.");
            Assert.AreEqual(c.Text, _board.Changes[1].Text, "El más reciente primero.");

            for (int i = 0; i < 14; i++)
            {
                Source("exo:test", "ind.speed", ModifierKind.Percent, i % 2 == 0 ? 0.10 : 0.02);
                NextHour();
            }

            Assert.AreEqual(12, _board.Changes.Count, "Se conservan los 12 cambios más recientes.");
            Assert.AreEqual(before + 16, _board.TotalChanges);
        }

        // ---------------------------------------------------------------- Recomendación

        [Test]
        public void TheRecommendationStartsWithTheWeakestAreaAndTheCommandFollowsIt()
        {
            OpenOffice();
            Assert.AreEqual(BoardRecommendationKind.None, _board.RecommendationKind, "Sin pruebas reunidas ni archivo no hay medida al alcance.");
            Count("cal.nights", 3);
            Count("prog.research.closed", 3);
            NextHour();
            Assert.AreEqual(BoardRecommendationKind.Document, _board.RecommendationKind);
            Assert.AreEqual("doc.fre.night", _board.RecommendationId, "Industria y Sostenimiento no tienen medida al alcance: va al Frente, por delante de Retaguardia.");
            Assert.AreEqual("dbd.area.fre", _board.Areas[_board.RecommendationArea].Id);
            Assert.AreEqual(100 * 1.5 * (0.04 / 0.12) / 6, _board.RecommendationGain, 1e-9);
            Assert.AreEqual(_board.RecommendationGain / 4, _board.RecommendationOverall, 1e-9);
            Assert.AreEqual("REDACTAR DOC-FRE-1 INSTRUCCIÓN DE DEFENSA NOCTURNA", _board.RecommendationTitle());
            StringAssert.StartsWith("FRENTE 0 → 8 (+8), ÍNDICE DOCTRINAL +2.1. VIGILANCIA +4 %; CODIFICACIÓN EN ", _board.RecommendationReason());

            FollowBoardRecommendationCommand stale = Run(new FollowBoardRecommendationCommand("doc.ret.method"));
            Assert.AreEqual(BoardResult.Stale, stale.Result);
            Assert.IsNull(_doctrine.Drafting);
            FollowBoardRecommendationCommand follow = Run(new FollowBoardRecommendationCommand("doc.fre.night"));
            Assert.AreEqual(BoardResult.Ok, follow.Result, follow.Detail);
            Assert.AreEqual("doc.fre.night", _doctrine.Drafting.Id);
            Assert.AreEqual(1, _board.Adopted);
            StringAssert.Contains("RECOMENDACIÓN DEL CUADRO ATENDIDA: REDACTAR DOC-FRE-1 INSTRUCCIÓN DE DEFENSA NOCTURNA. FRENTE 0 → 8", LastLog(_game, "RECOMENDACIÓN DEL CUADRO ATENDIDA"));
            Assert.AreEqual(BoardRecommendationKind.None, _board.RecommendationKind, "Con la mesa ocupada no se recomienda otro expediente.");
            Assert.AreEqual(BoardResult.NoRecommendation, Run(new FollowBoardRecommendationCommand()).Result);

            Give(10);
            NextHour();
            Assert.AreEqual(BoardRecommendationKind.Node, _board.RecommendationKind);
            Assert.AreEqual("tre.fre.watch", _board.RecommendationId, "Acopio y combustible no mueven indicadores: la primera norma útil es la de centinelas.");
            Assert.AreEqual("ADOPTAR INSTRUCCIÓN DE CENTINELAS R1 POR 4 EXD", _board.RecommendationTitle());
            StringAssert.EndsWith("; EN VIGOR AL ADOPTARLA", _board.RecommendationReason());
            int changes = _board.TotalChanges;
            follow = Run(new FollowBoardRecommendationCommand(_board.RecommendationId));
            Assert.AreEqual(BoardResult.Ok, follow.Result, follow.Detail);
            Assert.AreEqual(1, _tree.Find("tre.fre.watch").Rank);
            Assert.AreEqual(changes + 1, _board.TotalChanges, "La norma rige en el acto y el cuadro corta en el acto.");
            StringAssert.EndsWith(": ÁRBOL PERMANENTE +3.0 %", _board.Changes[0].Text);
            // El archivo afina el fuego (0.0.95): +0.25 % de daño por expediente, sobre un objetivo del 12 %.
            double archiveGain = _board.FindIndicator("combat.damage").ByOrigin[OriginAt("AAM")];
            Assert.AreEqual(0, archiveGain / 0.0025 - Math.Round(archiveGain / 0.0025), 1e-6, "Un cuarto de punto por expediente en archivo.");
            Assert.Greater(archiveGain, 0);
            double archiveFire = 100 * 1.5 * (archiveGain / 0.12) / 6;
            Assert.AreEqual(100 * 1.5 * 0.25 / 6 + archiveFire, _board.FindArea("dbd.area.fre").Score, 1e-9);
            BoardArea fre = _board.FindArea("dbd.area.fre"), ret = _board.FindArea("dbd.area.ret");
            Assert.Greater(_board.FindIndicator("research.speed").ByOrigin[OriginAt("AAM")], 0, "El archivo bonifica la investigación del Alto Mando.");
            Assert.Greater(ret.Score, fre.Score, "Con esa bonificación permanente, Mando y Retaguardia puntúa por encima del Frente.");
            Assert.AreEqual("tre.fre.watch", _board.RecommendationId, "Sostenimiento no tiene medida útil al alcance: el Frente sigue siendo el más débil que puede corregirse.");
            Assert.AreEqual("ADOPTAR INSTRUCCIÓN DE CENTINELAS R2 POR 6 EXD", _board.RecommendationTitle());
            Assert.AreEqual(100 * 1.5 * 0.25 / 6, _board.RecommendationGain, 1e-9);
            Assert.AreEqual(2, _board.Adopted);
            Assert.AreEqual(2, (int)_game.Context.Counters.Get(DoctrineBoardSystem.AdoptedCounter));
        }

        [Test]
        public void TheFollowOrderIsRefusedWithoutTheOffice()
        {
            FollowBoardRecommendationCommand c = Run(new FollowBoardRecommendationCommand());
            Assert.AreEqual(BoardResult.Closed, c.Result);
            Assert.AreEqual("OFICINA DE DOCTRINA SIN CONSTITUIR", c.Detail);
            Assert.AreEqual(0, _board.Adopted);
        }

        // ---------------------------------------------------------------- Parte y serie

        [Test]
        public void TheDailyReportAddsTheSeriesAndSumsUpTheAreas()
        {
            OpenOffice();
            Count("cal.nights", 3);
            Minutes(480 - Now % 1440 + 1);
            Assert.AreEqual(1, _board.Series.Count);
            Assert.AreEqual(1, _board.Reports);
            string report = LastLog(_game, "PARTE DEL CUADRO DE MANDO DOCTRINAL D+0 08:00: ");
            StringAssert.Contains("ÍNDICE DOCTRINAL " + DoctrineBoardState.Points(_board.Index) + " · IND ", report);
            StringAssert.Contains(". GANANCIA PERMANENTE ", report);
            StringAssert.Contains(" CAMBIOS EN 24 H. ÁREA MÁS DÉBIL: INDUSTRIA DE GUERRA 0.", report);
            StringAssert.Contains(" RECOMENDACIÓN: REDACTAR DOC-FRE-1 INSTRUCCIÓN DE DEFENSA NOCTURNA (FRENTE 0 → 8", report);
            Assert.AreEqual(report, _board.LastReport);
            Assert.AreEqual(1, (int)_game.Context.Counters.Get(DoctrineBoardSystem.ReportsCounter));

            Source("doc:test", "combat.watch", ModifierKind.Percent, 0.12);
            Minutes(1440);
            Assert.AreEqual(2, _board.Series.Count);
            report = LastLog(_game, "PARTE DEL CUADRO DE MANDO DOCTRINAL D+1 08:00: ");
            StringAssert.Contains(" (+" + (_board.Series[1].Index - _board.Series[0].Index).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " EN 24 H)", report);
            StringAssert.Contains(" 1 CAMBIO EN 24 H.", report);
            Assert.AreEqual(100 * 1.5 / 6, _board.Series[1].Areas[2], 1e-9, "Vigilancia al objetivo: nota plena en su peso.");
            Minutes(7 * 1440);
            Assert.AreEqual(7, _board.Series.Count, "La serie guarda 7 días.");
            Assert.AreEqual(9, _board.Reports);
            Assert.AreEqual((int)(Now / 1440), _board.Series[6].Day);
        }

        // ---------------------------------------------------------------- Guardado y legado

        [Test]
        public void SaveAndLoadKeepTheCutTheSeriesTheChangesAndTheRecommendation()
        {
            OpenOffice();
            Count("cal.nights", 3);
            Source("doc:test", "ind.speed", ModifierKind.Percent, 0.06);
            Minutes(480 - Now % 1440 + 30);
            Assert.AreEqual(1, _board.Series.Count);
            Assert.Greater(_board.Changes.Count, 0);
            Assert.AreEqual(BoardRecommendationKind.Document, _board.RecommendationKind);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                TestGames.NoUpkeep(load.Game);
                DoctrineBoardState copy = load.Game.Context.Services.Get<DoctrineBoardState>();
                Assert.IsTrue(copy.Started);
                Assert.AreEqual(_board.CutMinute, copy.CutMinute);
                Assert.AreEqual(_board.Index, copy.Index, 1e-12);
                Assert.AreEqual(_board.Dependence, copy.Dependence, 1e-12);
                Assert.AreEqual(_board.Series.Count, copy.Series.Count);
                Assert.AreEqual(_board.Changes[0].Text, copy.Changes[0].Text);
                Assert.AreEqual(_board.RecommendationId, copy.RecommendationId);
                Assert.AreEqual(_board.LastReport, copy.LastReport);
                Assert.AreEqual(_board.FindIndicator("ind.speed").ByOrigin[OriginAt("DOC")], copy.FindIndicator("ind.speed").ByOrigin[OriginAt("DOC")], 1e-12);
                // La fuente de prueba no tiene dueño que la guarde: se repone en la copia, como haría su sistema al cargar.
                load.Game.Context.Modifiers.SetSource("doc:test", new[] { new StatModifier("ind.speed", ModifierKind.Percent, 0.06) });
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                load.Game.Context.Modifiers.SetSource("doc:test", new[] { new StatModifier("ind.speed", ModifierKind.Percent, 0.10) });
                Source("doc:test", "ind.speed", ModifierKind.Percent, 0.10);
                Minutes(1440);
                load.Game.Step(1440L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                Assert.AreEqual(_board.TotalChanges, copy.TotalChanges);
                Assert.AreEqual(_board.LastReport, copy.LastReport);
                Assert.AreEqual(1, CountLog(_game, "CUADRO DE MANDO DOCTRINAL EN SERVICIO"));
                Assert.AreEqual(1, CountLog(load.Game, "CUADRO DE MANDO DOCTRINAL EN SERVICIO"), "Al cargar no vuelve a entrar en servicio.");
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void TheClosingIndexPassesTheRegroupAndTheBoardOpensAgainWithTheOffice()
        {
            Give(10);
            OpenOffice();
            Assert.AreEqual(DoctrineTreeResult.Ok, Run(new AdoptDoctrineNodeCommand("tre.fre.watch")).Result);
            NextHour();
            double index = _board.Index;
            Assert.Greater(index, 0);
            Count(PrestigeState.DaysCounter, 6);
            Count("prod.rounds", 45000);
            Assert.AreEqual(RegroupResult.Ok, Run(new RequestRegroupCommand()).Result);
            RegroupOutcome outcome = RegroupService.Execute(_game, cfg => GameComposition.CreateGame(cfg));
            Assert.IsTrue(outcome.Executed, outcome.Detail);
            _game.Dispose();
            _game = outcome.Game;
            Bind(_game);
            Assert.AreEqual(1, _board.Closes.Count);
            Assert.AreEqual(1, _board.Closes[0].Campaign);
            Assert.AreEqual(index, _board.Closes[0].Index, 1e-9);
            Assert.AreEqual(0, _board.Series.Count, "La serie es de la campaña.");
            Assert.AreEqual(0, _board.Changes.Count);
            Minutes(2);
            if (!_board.Open)
            {
                Count("cal.days", 2);
                Minutes(2);
            }

            Assert.IsTrue(_board.Started);
            double archiveGain = _board.FindIndicator("combat.damage").ByOrigin[OriginAt("AAM")];
            Assert.Greater(archiveGain, 0, "El archivo afina el fuego desde el primer corte de la campaña nueva.");
            Assert.LessOrEqual(archiveGain, 0.0025 * _game.Context.Services.Get<PrestigeState>().Counted + 1e-9, "Un cuarto de punto por expediente, como mucho.");
            double archiveFire = 100 * 1.5 * (archiveGain / 0.12) / 6;
            Assert.AreEqual(100 * 1.5 * 0.25 / 6 + archiveFire, _board.FindArea("dbd.area.fre").Score, 1e-9,
                "La norma heredada puntúa desde el primer corte, con el fuego que afina el archivo.");
            var m = new DoctrineBoardModel();
            m.Refresh(_game);
            Assert.AreEqual("CIERRE DE CAMPAÑAS ANTERIORES: CAMPAÑA 1 " + DoctrineBoardState.Points(index), m.ClosesText);
        }

        [Test]
        public void ASaveFromBeforeTheBoardOpensItAfresh()
        {
            OpenOffice();
            Source("doc:test", "ind.speed", ModifierKind.Percent, 0.06);
            NextHour();
            _board.RestoreState(new JsonObject(), null);
            Assert.IsFalse(_board.Started);
            Assert.AreEqual(0, _board.Changes.Count);
            Assert.AreEqual(0, _board.Index, 1e-12);
            Minutes(2);
            Assert.IsTrue(_board.Started, "Entra en servicio en el minuto siguiente, con la oficina constituida.");
            Assert.AreEqual(0.06, _board.FindIndicator("ind.speed").ByOrigin[OriginAt("DOC")], 1e-9);
            Assert.AreEqual(0, _board.Changes.Count, "El corte de referencia no anota cambios.");
            Assert.AreEqual(2, CountLog(_game, "CUADRO DE MANDO DOCTRINAL EN SERVICIO"));
        }

        // ---------------------------------------------------------------- Presentación

        [Test]
        public void TheDoctrineTabShowsTheBoardAndQueuesTheRecommendation()
        {
            OpenOffice();
            Count("cal.nights", 3);
            Source("exo:test", "combat.damage", ModifierKind.Percent, 0.10);
            Source("zz.test", "log.risk", ModifierKind.Percent, 0.20);
            Minutes(480 - Now % 1440 + 1);
            var cc = new CommandCenterModel();
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            cc.Tabs.Refresh(unlocks);
            Assert.IsTrue(cc.Tabs.Select(CommandTab.Doctrine));
            ulong hash = _game.ComputeStateHash();
            cc.RefreshSlow(_game, null, null);
            Assert.AreEqual(hash, _game.ComputeStateHash(), "La pestaña solo lee.");
            DoctrineBoardModel m = cc.Board;
            Assert.IsTrue(m.Visible);
            Assert.IsTrue(m.Open);
            StringAssert.StartsWith("CUADRO DE MANDO DOCTRINAL · CORTE D+0 08:00 · 19 INDICADORES · ", m.HeaderText);
            StringAssert.StartsWith("ÍNDICE DOCTRINAL " + DoctrineBoardState.Points(_board.Index) + " / 100", m.IndexText);
            StringAssert.StartsWith("GANANCIA PERMANENTE ", m.SharesText);
            Assert.AreEqual(1, m.Series.Count);
            StringAssert.StartsWith("SERIE 1 DÍA: ", m.SeriesText);
            Assert.AreEqual(4, m.Areas.Count);
            Assert.AreEqual("INDUSTRIA DE GUERRA", m.Areas[0].Name);
            Assert.IsTrue(m.Areas[0].Weakest);
            Assert.IsTrue(m.Areas[2].Recommended);
            Assert.AreEqual(5, m.Areas[2].Indicators.Count);
            BoardIndicatorRow damage = m.Areas[2].Indicators.First(i => i.Id == "dbd.ind.combat.damage");
            StringAssert.Contains("TRANSITORIO +10.0 %", damage.TiersText);
            StringAssert.Contains("OEJ +10.0 %", damage.OriginsText);
            Assert.IsTrue(damage.Dependent);
            Assert.IsFalse(damage.Negative);
            StringAssert.StartsWith("NOTA 0 · OBJETIVO PERMANENTE +12.0 %", damage.ScoreText);
            BoardIndicatorRow risk = m.Areas[1].Indicators.First(i => i.Id == "dbd.ind.log.risk");
            Assert.IsTrue(risk.Negative, "Riesgo en ruta +20 % es una pérdida.");
            StringAssert.Contains("OTR −20.0 %", risk.OriginsText);
            StringAssert.Contains("INDICADOR", m.WarningText);
            Assert.AreEqual(17, m.Origins.Count);
            BoardOriginRow exo = m.Origins.First(o => o.Id == "dbd.origin.exo");
            Assert.AreEqual("ÓRDENES EJECUTIVAS (OEJ)", exo.Name);
            Assert.AreEqual("TRANSITORIO", exo.TierText);
            StringAssert.StartsWith("1 FUENTE · 1 INDICADOR", exo.SourcesText);
            Assert.IsTrue(exo.Active);
            Assert.AreEqual("REDACTAR DOC-FRE-1 INSTRUCCIÓN DE DEFENSA NOCTURNA", m.RecommendationTitle);
            Assert.IsTrue(m.CanFollow);
            Assert.AreEqual("REDACTAR", m.FollowLabel);
            Assert.AreEqual("ÚLTIMO PARTE DOCTRINAL", m.ReportTitle);
            Assert.AreEqual(_board.LastReport, m.ReportText);
            StringAssert.StartsWith("PARTES 1 · CAMBIOS ANOTADOS ", m.Totals);

            FollowBoardRecommendationCommand c = DoctrineBoardModel.Follow(_game, m);
            Assert.IsNotNull(c);
            Assert.AreEqual(hash, _game.ComputeStateHash(), "La orden se encola; no se ejecuta al cursarla.");
            _game.Step(1);
            Assert.AreEqual(BoardResult.Ok, c.Result, c.Detail);
            Assert.AreEqual("doc.fre.night", _doctrine.Drafting.Id);
            cc.RefreshSlow(_game, null, null);
            Assert.IsFalse(m.CanFollow);
            Assert.AreEqual("SIN MEDIDA DOCTRINAL AL ALCANCE QUE MEJORE LOS INDICADORES", m.RecommendationTitle);
            Assert.IsNull(DoctrineBoardModel.Follow(_game, m));
            StringAssert.Contains("RECOMENDACIONES ATENDIDAS 1", m.Totals);
        }

        [Test]
        public void ThePanelKeepsWhatItComposedBetweenMinutesAndFollowsTheMinute()
        {
            OpenOffice();
            var model = new DoctrineBoardModel();
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            string shape = model.Shape(), header = model.HeaderText;
            model.Refresh(_game);
            Assert.AreSame(shape, model.Shape(), "Sin ciclo ni orden de por medio, el panel conserva lo que compuso.");
            Assert.AreSame(header, model.HeaderText);

            int compositions = model.Compositions;
            Minutes(1);
            model.Refresh(_game);
            Assert.AreEqual(compositions + 1, model.Compositions, "Con el minuto, el panel recompone.");
            Assert.AreSame(header, model.HeaderText, "Lo que dice lo mismo sigue siendo la misma cadena (0.0.96).");

            // Un cambio en un indicador se anota con el corte: la forma lo sigue.
            Source("doc:test", "ind.speed", ModifierKind.Percent, 0.06);
            NextHour();
            model.Refresh(_game);
            Assert.AreNotEqual(shape, model.Shape());

            // Sin partida, el panel se oculta y su forma lo dice.
            model.Refresh(null);
            StringAssert.StartsWith("False:", model.Shape());
        }

        // ---------------------------------------------------------------- Textos compuestos (0.0.96)

        private void NextReport() => Minutes((480 - Now % 1440 + 1440) % 1440 + 1);

        /// <summary>
        /// El panel del cuadro (0.0.96) dice en cada paso lo mismo que un panel recién creado y que las concatenaciones de
        /// siempre, y lo que no cambia sigue siendo la misma cadena: oculto; con la oficina sin constituir y constituida; cada
        /// recomendación (ninguna, sin medida al alcance, redactar, reanudar, adoptar); ganancias en porcentaje y en puntos,
        /// enteras y con decimales, negativas; indicadores sin modificadores, con uno y con más de tres orígenes; cada aviso;
        /// la serie vacía, de un día y de varios, con variación positiva, negativa y nula; el parte; y el cierre de una y de dos
        /// campañas.
        /// </summary>
        [Test]
        public void ThePanelWritesAsBeforeAndKeepsWhatItSays()
        {
            var check = new BoardPanelCheck();
            check.Check(null, "sin partida");
            Minutes(1);
            check.Check(_game, "oficina sin constituir");
            Count("cal.days", 2);
            for (int i = 0; i < 3 * _tps && !_board.Started; i++)
            {
                _game.Step(1);
                check.Check(_game, "entrando en servicio, ciclo " + i);
            }

            OpenOffice();
            check.Check(_game, "primer corte");
            Count("cal.nights", 3);
            Count("prog.research.closed", 3);
            NextHour();
            check.Check(_game, "expediente al alcance");
            Source("doc:test", "ind.speed", ModifierKind.Percent, 0.06);
            Source("upg:test", "ind.speed", ModifierKind.Percent, 0.03);
            Source("exo:test", "ind.speed", ModifierKind.Percent, 0.03);
            Source("zz.test", "ind.speed", ModifierKind.Percent, -0.02);
            Source("hon:test", "personnel.morale", ModifierKind.Add, 2);
            Source("tre:test", "combat.casualties", ModifierKind.Multiply, 0.9);
            NextHour();
            check.Check(_game, "con fuentes");
            Source("hon:test", "personnel.morale", ModifierKind.Add, 2.5);
            Source("zz.risk", "log.risk", ModifierKind.Percent, 0.20);
            NextHour();
            check.Check(_game, "una pérdida");
            Source("zz.loss", "ind.speed", ModifierKind.Percent, -0.50);
            NextHour();
            check.Check(_game, "dos pérdidas");
            Source("exo:big", "combat.damage", ModifierKind.Percent, 4.0);
            Source("exs:big", "combat.watch", ModifierKind.Percent, 4.0);
            NextHour();
            check.Check(_game, "dependencia y pérdidas");
            _game.Context.Modifiers.ClearSource("zz.loss");
            _game.Context.Modifiers.ClearSource("zz.risk");
            _game.Context.Modifiers.ClearSource("zz.test");
            NextHour();
            check.Check(_game, "solo dependencia");
            Assert.AreEqual(BoardResult.Ok, Run(new FollowBoardRecommendationCommand(_board.RecommendationId)).Result);
            check.Check(_game, "redactando");
            Minutes(90);
            Run(new SuspendDoctrineCommand());
            NextHour();
            check.Check(_game, "expediente suspendido");
            Assert.AreEqual(BoardResult.Ok, Run(new FollowBoardRecommendationCommand(_board.RecommendationId)).Result);
            Give(10);
            NextHour();
            check.Check(_game, "norma al alcance");
            NextReport();
            check.Check(_game, "primer parte");
            _game.Context.Modifiers.ClearSource("exo:big");
            _game.Context.Modifiers.ClearSource("exs:big");
            Source("doc:test", "ind.speed", ModifierKind.Percent, -0.30);
            Source("doc:neg", "combat.watch", ModifierKind.Percent, -0.30);
            Minutes(1440);
            check.Check(_game, "segundo parte, a la baja");
            Source("doc:test", "ind.speed", ModifierKind.Percent, 0.12);
            _game.Context.Modifiers.ClearSource("doc:neg");
            Minutes(1440);
            check.Check(_game, "tercer parte, al alza");
            Minutes(1440);
            check.Check(_game, "cuarto parte, sin variación");
            for (int campaign = 2; campaign <= 3; campaign++)
            {
                Count(PrestigeState.DaysCounter, 6);
                Count("prod.rounds", 45000);
                Assert.AreEqual(RegroupResult.Ok, Run(new RequestRegroupCommand()).Result);
                RegroupOutcome outcome = RegroupService.Execute(_game, cfg => GameComposition.CreateGame(cfg));
                Assert.IsTrue(outcome.Executed, outcome.Detail);
                _game.Dispose();
                _game = outcome.Game;
                Bind(_game);
                check.Check(_game, "campaña " + campaign);
                Minutes(2);
                if (!_board.Open) OpenOffice();
                check.Check(_game, "campaña " + campaign + ", en servicio");
            }

            check.Check(null, "sin partida otra vez");
            check.Check(_game, "de vuelta");

            var required = new[]
            {
                "oculto", "cerrado", "con corte", "sin cambios", "cambios", "sin parte", "con parte", "cierres 0", "cierres 1",
                "cierres 2", "serie 0", "serie 1", "serie 2", "variación negativa", "variación positiva", "variación nula", "sin aviso", "pérdida 1", "pérdidas varias",
                "dependencia alta", "dependencia y pérdida", "recomendación ninguna", "recomendación sin medida", "recomendación REDACTAR",
                "recomendación REANUDAR", "recomendación ADOPTAR", "ganancia en %", "ganancia en puntos entera", "ganancia en puntos con decimales",
                "ganancia negativa", "sin modificadores", "un origen", "más de tres orígenes", "origen sin fuentes", "una fuente", "varias fuentes",
                "un indicador", "varios indicadores",
            };
            CollectionAssert.IsSubsetOf(required, check.Seen, string.Join(", ", check.Seen.OrderBy(x => x)));
            Assert.Greater(check.Checks, 20);
            Assert.Greater(check.Kept, check.Changed, "Lo que dice lo mismo se conserva: " + check.Kept + " conservados, " + check.Changed + " cambiados.");
        }

        /// <summary>
        /// Las versiones compuestas del cuadro (0.0.96) dicen lo mismo que las de cadena, también detrás de otro texto: puntos,
        /// porcentajes y ganancias en los límites del redondeo y del signo, cifras y horas de la doctrina, y el título y el
        /// motivo de cada recomendación; y rechazan un búfer nulo.
        /// </summary>
        [Test]
        public void TheComposedBoardTextsSayWhatTheStringsSay()
        {
            var t = new TextComposer(4);
            int n = 0;
            void Same(string expected, Func<TextComposer, TextComposer> compose, string what)
            {
                Assert.AreEqual(expected, compose(t.Begin()).ToString(), what);
                Assert.AreEqual("› " + expected, compose(t.Begin().Add("› ")).ToString(), what + " (detrás de otro texto)");
                n++;
            }

            DoctrineBoardDefinition points = _board.FindIndicator("personnel.morale").Definition, percent = _board.FindIndicator("ind.speed").Definition;
            Assert.AreEqual(BoardScale.Additive, points.Scale);
            Assert.AreNotEqual(BoardScale.Additive, percent.Scale);
            double[] values =
            {
                0, -0.0, 1e-13, -1e-13, 1e-11, -1e-11, 0.4, 0.5, 0.4999999999, 0.5000000001, 1.5, 2.5, -0.4, -0.5, -0.6, -1.5, -2.5, 3, 3.0000000001,
                2.9999999999, 3.0000001, 2.9999999, 3.05, 3.15, 0.0005, 0.00049, 0.00051, 0.0015, -0.0005, 0.125, 0.1249999, 12.345, 99.5, 99.95, 100, 1234.5678, -2.05,
                0.994999, 0.995, 47.96, 47.99, 48, 48.01, 119.99, 1e6, -1e-9,
            };
            foreach (double v in values)
            {
                string at = " (" + v.ToString("R", CultureInfo.InvariantCulture) + ")";
                Same(DoctrineBoardState.Points(v), c => DoctrineBoardState.AddPoints(c, v), "puntos" + at);
                Same(DoctrineBoardState.Percent(v), c => DoctrineBoardState.AddPercent(c, v), "parte" + at);
                Same(DoctrineBoardState.Percent(v / 100), c => DoctrineBoardState.AddPercent(c, v / 100), "parte / 100" + at);
                Same(DoctrineBoardState.Gain(points, v), c => DoctrineBoardState.AddGain(c, points, v), "ganancia en puntos" + at);
                Same(DoctrineBoardState.Gain(percent, v), c => DoctrineBoardState.AddGain(c, percent, v), "ganancia en %" + at);
                Same(DoctrineBoardState.Gain(percent, v / 100), c => DoctrineBoardState.AddGain(c, percent, v / 100), "ganancia en % / 100" + at);
                Same(DoctrineState.Number(v), c => DoctrineState.AddNumber(c, v), "cifra" + at);
                Same(DoctrineState.Hours(v), c => DoctrineState.AddHours(c, v), "horas" + at);
            }

            void Recommendation(string where)
            {
                Same(_board.RecommendationTitle(), c => _board.AddRecommendationTitle(c), "título · " + where);
                Same(_board.RecommendationReason(), c => _board.AddRecommendationReason(c), "motivo · " + where);
            }

            Recommendation("oficina sin constituir");
            Assert.AreEqual(string.Empty, _board.AddRecommendationTitle(t.Begin()).ToString());
            OpenOffice();
            Assert.AreEqual(BoardRecommendationKind.None, _board.RecommendationKind);
            Recommendation("sin medida al alcance");
            Count("cal.nights", 3);
            Count("prog.research.closed", 3);
            NextHour();
            Assert.AreEqual(BoardRecommendationKind.Document, _board.RecommendationKind);
            Recommendation("expediente");
            Assert.AreEqual(BoardResult.Ok, Run(new FollowBoardRecommendationCommand(_board.RecommendationId)).Result);
            Minutes(90);
            Run(new SuspendDoctrineCommand());
            NextHour();
            StringAssert.StartsWith("REANUDAR ", _board.RecommendationTitle());
            Recommendation("expediente suspendido");
            Assert.AreEqual(BoardResult.Ok, Run(new FollowBoardRecommendationCommand(_board.RecommendationId)).Result);
            Give(10);
            NextHour();
            Assert.AreEqual(BoardRecommendationKind.Node, _board.RecommendationKind);
            Recommendation("norma");
            // El motivo de una norma dice lo que rige su primer rango, aunque se recomiende el segundo.
            Assert.AreEqual(BoardResult.Ok, Run(new FollowBoardRecommendationCommand(_board.RecommendationId)).Result);
            NextHour();
            StringAssert.Contains(" R2 POR ", _board.RecommendationTitle());
            Recommendation("norma de segundo rango");

            // Un guardado sin medida que conserva un área: sin medida no hay motivo, tampoco compuesto.
            JsonObject saved = JsonReader.ParseObject(JsonWriter.Write(_board.CaptureState()));
            saved.Set("rk", 0).Set("ra", 1).Set("rid", string.Empty);
            _board.RestoreState(saved, null);
            Assert.AreEqual(BoardRecommendationKind.None, _board.RecommendationKind);
            Assert.AreEqual(1, _board.RecommendationArea);
            Assert.AreEqual(string.Empty, _board.RecommendationReason());
            Recommendation("sin medida con un área en el guardado");
            Assert.Greater(n, 350);

            Assert.Throws<ArgumentNullException>(() => DoctrineBoardState.AddPoints(null, 1));
            Assert.Throws<ArgumentNullException>(() => DoctrineBoardState.AddPercent(null, 1));
            Assert.Throws<ArgumentNullException>(() => DoctrineBoardState.AddGain(null, percent, 1));
            Assert.Throws<ArgumentNullException>(() => DoctrineState.AddNumber(null, 1));
            Assert.Throws<ArgumentNullException>(() => DoctrineState.AddHours(null, 1));
            Assert.Throws<ArgumentNullException>(() => _board.AddRecommendationTitle(null));
            Assert.Throws<ArgumentNullException>(() => _board.AddRecommendationReason(null));
        }

        /// <summary>
        /// 0.0.96: con la puerta abierta y lo que dice sin cambiar (una revisión más del cuadro en cada refresco), el panel del cuadro
        /// recompone sin asignar memoria y cada texto sigue siendo la misma cadena: con la oficina sin constituir, con el
        /// primer corte y un expediente al alcance, y con fuentes de cada clase, pérdidas, dependencia, cambios, serie, parte y
        /// una norma al alcance.
        /// </summary>
        [Test]
        public void ThePanelRecomposesWithoutAllocatingWhenWhatItSaysHoldsStill()
        {
            var model = new DoctrineBoardModel();
            void HoldsStill(string where)
            {
                model.Refresh(_game);
                model.Refresh(_game);
                Dictionary<string, string> before = PanelTexts.Of(model, 6);
                string shape = model.Shape();
                int compositions = model.Compositions;
                long bytes = 0;
                for (int i = 0; i < 200; i++)
                {
                    _board.Touch();
                    long start = GC.GetAllocatedBytesForCurrentThread();
                    model.Refresh(_game);
                    bytes += GC.GetAllocatedBytesForCurrentThread() - start;
                }

                Assert.AreEqual(compositions + 200, model.Compositions, where + ": recompone en cada refresco.");
                Dictionary<string, string> now = PanelTexts.Of(model, 6);
                foreach (KeyValuePair<string, string> text in before) Assert.AreSame(text.Value, now[text.Key], where + " · " + text.Key);
                Assert.AreSame(shape, model.Shape(), where);
                Assert.Less(bytes, 64, where + ": sin reservas al recomponer lo que dice lo mismo: " + bytes + " B en 200 recomposiciones.");
            }

            Minutes(1);
            HoldsStill("oficina sin constituir");
            OpenOffice();
            Count("cal.nights", 3);
            Count("prog.research.closed", 3);
            NextHour();
            HoldsStill("primer corte, expediente al alcance");
            Source("doc:test", "ind.speed", ModifierKind.Percent, 0.06);
            Source("upg:test", "ind.speed", ModifierKind.Percent, 0.03);
            Source("exo:test", "ind.speed", ModifierKind.Percent, 0.03);
            Source("zz.test", "ind.speed", ModifierKind.Percent, -0.60);
            Source("zz.risk", "log.risk", ModifierKind.Percent, 0.20);
            Source("hon:test", "personnel.morale", ModifierKind.Add, 2.5);
            Source("exo:big", "combat.damage", ModifierKind.Percent, 4.0);
            NextHour();
            NextReport();
            Minutes(1440);
            Assert.Greater(_board.Series.Count, 1);
            Assert.Greater(_board.Changes.Count, 0);
            Assert.Greater(_board.Burdened, 1);
            Assert.Greater(_board.Dependence, 0.5);
            HoldsStill("con serie, parte, cambios, pérdidas y dependencia");
            StringAssert.Contains(" EN 24 H", model.IndexText);
            Assert.AreEqual(BoardResult.Ok, Run(new FollowBoardRecommendationCommand(_board.RecommendationId)).Result);
            Give(10);
            NextHour();
            Assert.AreEqual(BoardRecommendationKind.Node, _board.RecommendationKind);
            HoldsStill("norma al alcance");
            StringAssert.StartsWith("ADOPTAR ", model.RecommendationTitle);
        }
    }

    /// <summary>
    /// 0.0.96: refresca un panel del cuadro y lo compara con uno recién creado y con lo que escribía antes de componer en el
    /// búfer; lo que dice lo mismo que en el refresco anterior tiene que ser la misma cadena.
    /// </summary>
    internal sealed class BoardPanelCheck
    {
        private Dictionary<string, string> _last;
        public int Checks;
        public int Kept;
        public int Changed;
        public readonly HashSet<string> Seen = new HashSet<string>();

        public DoctrineBoardModel Model { get; } = new DoctrineBoardModel();

        public void Check(GameManager game, string where)
        {
            Model.Refresh(game);
            var fresh = new DoctrineBoardModel();
            fresh.Refresh(game);
            Assert.AreEqual(fresh.Visible, Model.Visible, where);
            Assert.AreEqual(fresh.Shape(), Model.Shape(), where);
            DoctrineBoardModel m = Model;
            Assert.AreEqual(m.Visible + ":" + m.Areas.Count + ":" + m.Areas.Sum(a => a.Indicators.Count) + ":" + m.Origins.Count + ":" + m.Changes.Count + ":" + m.Series.Count, m.Shape(), where + " · forma");
            if (!Model.Visible)
            {
                Seen.Add("oculto");
                _last = null;
                return;
            }

            Dictionary<string, string> now = PanelTexts.Of(Model, 6);
            PanelTexts.AreEqual(PanelTexts.Of(fresh, 6), now, where + " (recién creado) ");
            AsBefore(game, where);
            PanelTexts.Kept(_last, now, where + " ", ref Kept, ref Changed);
            _last = now;
            Checks++;
        }

        private static void Eq(string old, string now, string where) => Assert.AreEqual(old, now, where);

        private static string Signed(double v) => (v < 0 ? "−" : "+") + Math.Abs(v).ToString("0.0", CultureInfo.InvariantCulture);

        private string Gain(DoctrineBoardDefinition d, double g)
        {
            if (g < -1e-12) Seen.Add("ganancia negativa");
            if (d.Scale != BoardScale.Additive) Seen.Add("ganancia en %");
            else Seen.Add(Math.Abs(Math.Abs(g) - Math.Round(Math.Abs(g))) < 1e-9 ? "ganancia en puntos entera" : "ganancia en puntos con decimales");
            return DoctrineBoardState.Gain(d, g);
        }

        /// <summary>Los textos del cuadro como los concatenaba la 0.0.96 antes de componerlos en el búfer.</summary>
        private void AsBefore(GameManager game, string where)
        {
            DoctrineBoardState s = game.Context.Services.Get<DoctrineBoardState>();
            DoctrineBoardModel m = Model;
            Assert.AreEqual(s.Open, m.Open, where);
            Seen.Add(!s.Open ? "cerrado" : s.Started ? "con corte" : "abierto sin corte");
            Eq(s.Board.Name + " · " + (s.CutMinute >= 0 ? "CORTE " + RearPersonnelState.When(s.CutMinute) : "SIN CORTE") + " · " + s.Indicators.Count + " INDICADORES · "
               + s.SourceTotal + " FUENTES", m.HeaderText, where + " · cabecera");
            if (!s.Started)
            {
                Eq(s.Open ? "EL CUADRO HACE SU PRIMER CORTE EN EL MINUTO EN CURSO." : "EL CUADRO ENTRA EN SERVICIO CON LA OFICINA DE DOCTRINA CONSTITUIDA.", m.IndexText, where + " · índice");
            }
            else
            {
                double prev = s.PreviousIndex;
                Eq("ÍNDICE DOCTRINAL " + DoctrineBoardState.Points(s.Index) + " / 100"
                   + (s.Series.Count >= 2 ? " · " + Signed(s.Series[s.Series.Count - 1].Index - prev) + " EN 24 H" : string.Empty), m.IndexText, where + " · índice");
                double delta = s.Series.Count >= 2 ? s.Series[s.Series.Count - 1].Index - prev : double.NaN;
                if (s.Series.Count >= 2) Seen.Add(delta < 0 ? "variación negativa" : delta > 0 ? "variación positiva" : "variación nula");
            }

            Eq("GANANCIA PERMANENTE " + DoctrineBoardState.Percent(s.PermanentShare) + " · DE CAMPAÑA " + DoctrineBoardState.Percent(s.CampaignShare)
               + " · TRANSITORIA " + DoctrineBoardState.Percent(s.Dependence), m.SharesText, where + " · reparto");
            string warning = s.Dependence > 0.5 ? "DEPENDENCIA ALTA DE MEDIDAS TRANSITORIAS: LO GANADO SE PIERDE AL VENCER." : string.Empty;
            if (s.Burdened > 0) warning += (warning.Length > 0 ? " " : string.Empty) + s.Burdened + (s.Burdened == 1 ? " INDICADOR EN PÉRDIDA." : " INDICADORES EN PÉRDIDA.");
            Eq(warning, m.WarningText, where + " · aviso");
            Assert.AreEqual(warning.Length > 0, m.Warning, where);
            Seen.Add(s.Dependence > 0.5 ? s.Burdened > 0 ? "dependencia y pérdida" : "dependencia alta" : s.Burdened > 0 ? "solo pérdida" : "sin aviso");
            if (s.Burdened > 0) Seen.Add(s.Burdened == 1 ? "pérdida 1" : "pérdidas varias");

            var st = new StringBuilder(48);
            for (int i = 0; i < s.Series.Count; i++) st.Append(i == 0 ? string.Empty : " · ").Append(DoctrineBoardState.Points(s.Series[i].Index));
            Eq(s.Series.Count > 0 ? "SERIE " + s.Series.Count + (s.Series.Count == 1 ? " DÍA: " : " DÍAS: ") + st : "SIN SERIE TODAVÍA: PRIMER ASIENTO CON EL PARTE DE LAS " + RearPersonnelState.Clock(s.Board.ReportHour * 60) + ".",
               m.SeriesText, where + " · serie");
            Seen.Add("serie " + Math.Min(s.Series.Count, 2));

            string title = s.RecommendationTitle();
            Eq(title.Length > 0 ? title : s.Open ? "SIN MEDIDA DOCTRINAL AL ALCANCE QUE MEJORE LOS INDICADORES" : "SIN RECOMENDACIÓN", m.RecommendationTitle, where + " · recomendación");
            Eq(s.RecommendationReason(), m.RecommendationReason, where + " · motivo");
            Assert.AreEqual(s.RecommendationId, m.RecommendationId, where);
            Assert.AreEqual(s.Open && title.Length > 0, m.CanFollow, where);
            Eq(s.RecommendationKind == BoardRecommendationKind.Node ? "ADOPTAR" : title.StartsWith("REANUDAR", StringComparison.Ordinal) ? "REANUDAR" : "REDACTAR", m.FollowLabel, where + " · orden");
            Seen.Add("recomendación " + (title.Length > 0 ? title.Substring(0, title.IndexOf(' ')) : s.Open ? "sin medida" : "ninguna"));

            Assert.AreEqual(s.Changes.Count, m.Changes.Count, where);
            for (int i = 0; i < s.Changes.Count; i++) Eq(RearPersonnelState.When(s.Changes[i].Minute) + " · " + s.Changes[i].Text, m.Changes[i], where + " · cambio " + i);
            Seen.Add(s.Changes.Count > 0 ? "cambios" : "sin cambios");
            Eq(s.Reports > 0 ? "ÚLTIMO PARTE DOCTRINAL" : "SIN PARTE TODAVÍA", m.ReportTitle, where);
            Eq(s.LastReport.Length > 0 ? s.LastReport : "PRIMER PARTE A LAS " + RearPersonnelState.Clock(s.Board.ReportHour * 60) + " TRAS LA ENTRADA EN SERVICIO.", m.ReportText, where + " · parte");
            Seen.Add(s.LastReport.Length > 0 ? "con parte" : "sin parte");
            var closes = new StringBuilder(48);
            for (int i = 0; i < s.Closes.Count; i++)
            {
                closes.Append(i == 0 ? "CIERRE DE CAMPAÑAS ANTERIORES: " : " · ").Append("CAMPAÑA ").Append(s.Closes[i].Campaign).Append(' ').Append(DoctrineBoardState.Points(s.Closes[i].Index));
            }

            Eq(closes.ToString(), m.ClosesText, where + " · cierres");
            Seen.Add("cierres " + Math.Min(s.Closes.Count, 2));
            Eq("PARTES " + s.Reports + " · CAMBIOS ANOTADOS " + s.TotalChanges + " · RECOMENDACIONES ATENDIDAS " + s.Adopted, m.Totals, where + " · totales");

            Assert.AreEqual(s.Areas.Count, m.Areas.Count, where);
            for (int a = 0; a < s.Areas.Count; a++)
            {
                BoardArea area = s.Areas[a];
                BoardAreaRow row = m.Areas[a];
                Eq("ÍNDICE " + DoctrineBoardState.Points(area.Score) + " / 100", row.ScoreText, where + " · " + area.Id);
                var sb = new StringBuilder(32);
                for (int i = 0; i < s.Series.Count; i++) sb.Append(i == 0 ? string.Empty : " · ").Append(DoctrineBoardState.Points(a < s.Series[i].Areas.Length ? s.Series[i].Areas[a] : 0));
                Eq(s.Series.Count > 0 ? "SERIE: " + sb : "SIN SERIE TODAVÍA", row.SeriesText, where + " · serie de " + area.Id);
                Assert.AreEqual(area.Indicators.Count, row.Indicators.Count, where);
                for (int i = 0; i < area.Indicators.Count; i++) Indicator(s, area.Indicators[i], row.Indicators[i], where);
            }

            Assert.AreEqual(s.Origins.Count, m.Origins.Count, where);
            for (int o = 0; o < s.Origins.Count; o++)
            {
                BoardOrigin origin = s.Origins[o];
                BoardOriginRow row = m.Origins[o];
                int touched = 0;
                for (int k = 0; k < s.Indicators.Count; k++)
                {
                    if (Math.Abs(s.Indicators[k].ByOrigin[o]) > 1e-9) touched++;
                }

                Eq(origin.Definition.Name + " (" + origin.Abbr + ")", row.Name, where + " · " + origin.Id);
                Eq(origin.Sources + (origin.Sources == 1 ? " FUENTE · " : " FUENTES · ") + touched + (touched == 1 ? " INDICADOR" : " INDICADORES"), row.SourcesText, where + " · fuentes de " + origin.Id);
                Seen.Add(origin.Sources == 0 ? "origen sin fuentes" : origin.Sources == 1 ? "una fuente" : "varias fuentes");
                if (touched > 0) Seen.Add(touched == 1 ? "un indicador" : "varios indicadores");
            }
        }

        private void Indicator(DoctrineBoardState s, BoardIndicator ind, BoardIndicatorRow row, string where)
        {
            DoctrineBoardDefinition d = ind.Definition;
            where += " · " + ind.Id;
            Eq(Gain(d, ind.Total), row.TotalText, where);
            Eq("PERMANENTE " + Gain(d, ind.Permanent) + " · CAMPAÑA " + Gain(d, ind.Campaign) + " · TRANSITORIO " + Gain(d, ind.Transient), row.TiersText, where);
            Eq("NOTA " + DoctrineBoardState.Points(ind.Score * 100) + " · OBJETIVO PERMANENTE " + Gain(d, d.Target), row.ScoreText, where);
            var top = new int[3];
            int found = 0, origins = 0;
            for (int t = 0; t < top.Length; t++) top[t] = -1;
            for (int o = 0; o < s.Origins.Count; o++)
            {
                double g = Math.Abs(ind.ByOrigin[o]);
                if (g <= 1e-9) continue;
                origins++;
                for (int t = 0; t < top.Length; t++)
                {
                    if (top[t] >= 0 && Math.Abs(ind.ByOrigin[top[t]]) >= g) continue;
                    for (int u = top.Length - 1; u > t; u--) top[u] = top[u - 1];
                    top[t] = o;
                    found++;
                    break;
                }
            }

            Seen.Add(origins == 0 ? "sin modificadores" : origins == 1 ? "un origen" : origins <= 3 ? "dos o tres orígenes" : "más de tres orígenes");
            if (found == 0)
            {
                Eq("SIN MODIFICADORES EN VIGOR", row.OriginsText, where);
                return;
            }

            var sb = new StringBuilder(64);
            for (int t = 0; t < top.Length; t++)
            {
                if (top[t] < 0) continue;
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(s.Origins[top[t]].Abbr).Append(' ').Append(Gain(d, ind.ByOrigin[top[t]]));
            }

            Eq(sb.ToString(), row.OriginsText, where + " · orígenes");
        }
    }
}
