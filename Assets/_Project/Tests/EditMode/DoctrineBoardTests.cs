using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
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
            Assert.AreEqual("PRS", _board.OriginOf("prs:archive").Abbr);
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
            Assert.AreEqual(100 * 1.5 * 0.25 / 6, _board.FindArea("dbd.area.fre").Score, 1e-9);
            BoardArea fre = _board.FindArea("dbd.area.fre"), ret = _board.FindArea("dbd.area.ret");
            Assert.Greater(_board.FindIndicator("research.speed").ByOrigin[OriginAt("PRS")], 0, "El archivo bonifica la investigación del Alto Mando.");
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
            Assert.AreEqual(100 * 1.5 * 0.25 / 6, _board.FindArea("dbd.area.fre").Score, 1e-9, "La norma heredada puntúa desde el primer corte.");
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

            Minutes(1);
            model.Refresh(_game);
            Assert.AreNotSame(header, model.HeaderText, "Con el minuto, el panel recompone.");

            // Un cambio en un indicador se anota con el corte: la forma lo sigue.
            Source("doc:test", "ind.speed", ModifierKind.Percent, 0.06);
            NextHour();
            model.Refresh(_game);
            Assert.AreNotEqual(shape, model.Shape());

            // Sin partida, el panel se oculta y su forma lo dice.
            model.Refresh(null);
            StringAssert.StartsWith("False:", model.Shape());
        }
    }
}
