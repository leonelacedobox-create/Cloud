using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Combat.Alerts;
using Retaguardia.Combat.Fatigue;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.53: alertas críticas del oficial de guardia, acuse de recibo, elevación, banda y señales.</summary>
    public sealed class AlertTests
    {
        private const string Pn = "sec.north_bridge";

        private GameManager _game;
        private PerimeterState _perimeter;
        private SectorIntegrityState _integrity;
        private OutpostState _outposts;
        private FrontAlertState _alerts;
        private GameCatalog _catalog;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _perimeter = _game.Context.Services.Get<PerimeterState>();
            _integrity = _game.Context.Services.Get<SectorIntegrityState>();
            _outposts = _game.Context.Services.Get<OutpostState>();
            _alerts = _game.Context.Services.Get<FrontAlertState>();
            _catalog = _game.Context.Services.Get<GameCatalog>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private void Link()
        {
            UnlockState unlocks = _game.Context.Services.Get<UnlockState>();
            unlocks.GrantSilently(RouteNetworkState.Unlock);
            unlocks.GrantSilently(PerimeterState.Unlock);
            Until(() => _integrity.Active && _outposts.Initialized && _outposts.CombatSeeded && _alerts.Active, 5, "Enlace, puestos dotados y oficial de guardia en servicio.");
        }

        private void Minutes(int minutes) => _game.Step((long)minutes * _tps);

        private void Until(Func<bool> condition, int maxMinutes, string what)
        {
            for (int i = 0; i < maxMinutes; i++)
            {
                if (condition()) return;
                Minutes(1);
            }

            Assert.IsTrue(condition(), what);
        }

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private void Threat(double factor) => Threat(_game, factor);

        private static void Threat(GameManager game, double factor)
            => game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, factor) });

        private FrontSector Sector(string id) => _perimeter.Find(id);

        private FrontAlert Of(string id, AlertKind kind) => _alerts.Of(Sector(id), kind);

        private LogEntry Latest(string text) => _game.Log.FindLatestContaining(text);

        /// <summary>Retira toda la guarnición del sector y espera la alerta de estado ROJO.</summary>
        private FrontAlert Strip(string id)
        {
            foreach (Squad q in Sector(id).Squads.ToArray()) Assert.AreEqual(GarrisonResult.Done, Run(new WithdrawSquadCommand(q.Id)).Result);
            Until(() => Of(id, AlertKind.Integrity) != null && Of(id, AlertKind.Integrity).Rule.Id == "alr.status.red", 5, "Sin nadie en posición sale la alerta de sector en rojo.");
            return Of(id, AlertKind.Integrity);
        }

        private static string Rejects(Action<JsonArray> change)
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Alerts));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.Alerts, JsonWriter.Write(doc));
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
        public void CatalogDefinesTenRulesByMagnitudeWithPrecedenceRisingWithTheThreshold()
        {
            Assert.AreEqual(10, _catalog.AlertRules.Count);
            CollectionAssert.AreEqual(
                new[] { "alr.trc.low", "alr.trc.critical", "alr.trc.exhausted", "alr.status.amber", "alr.status.red", "alr.status.fallen", "alr.threat.severe", "alr.threat.horde", "alr.squads.dry", "alr.squads.exhausted" },
                _catalog.AlertRules.Select(r => r.Id).ToArray());
            Assert.IsNull(_alerts.RuleFor(AlertKind.Endurance, (int)EnduranceLevel.Tight), "TRC AJUSTADO no es alerta.");
            Assert.AreEqual("alr.trc.low", _alerts.RuleFor(AlertKind.Endurance, (int)EnduranceLevel.Low).Id);
            Assert.AreEqual("alr.trc.critical", _alerts.RuleFor(AlertKind.Endurance, (int)EnduranceLevel.Critical).Id);
            Assert.AreEqual("alr.trc.exhausted", _alerts.RuleFor(AlertKind.Endurance, (int)EnduranceLevel.Exhausted).Id);
            Assert.IsNull(_alerts.RuleFor(AlertKind.Integrity, (int)SectorStatus.Green));
            Assert.AreEqual("alr.status.fallen", _alerts.RuleFor(AlertKind.Integrity, (int)SectorStatus.Fallen).Id);
            Assert.IsNull(_alerts.RuleFor(AlertKind.Threat, (int)ThreatBand.High), "Amenaza ALTA no es alerta.");
            Assert.AreEqual("alr.threat.horde", _alerts.RuleFor(AlertKind.Threat, (int)ThreatBand.Horde).Id);
            Assert.AreEqual("alr.squads.dry", _alerts.RuleFor(AlertKind.DrySquads, 3).Id, "Una regla de recuento vale desde su umbral.");
            Assert.IsNull(_alerts.RuleFor(AlertKind.ExhaustedSquads, 0));
            foreach (AlertRuleDefinition r in _catalog.AlertRules)
            {
                Assert.GreaterOrEqual((int)r.Precedence, (int)Precedence.Priority, r.Id);
                if (r.Precedence == Precedence.Flash) Assert.AreEqual(0, r.EscalateMinutes, r.Id + ": una Z no se eleva.");
                Assert.Greater(r.Description.Length, 30, r.Id);
            }

            Assert.AreEqual(Precedence.Flash, _catalog.AlertRules.Require("alr.trc.exhausted").Precedence);
            Assert.AreEqual(AlertTone.Triple, _catalog.AlertRules.Require("alr.status.fallen").Tone);
            Assert.AreEqual(15, _catalog.AlertRules.Require("alr.trc.exhausted").RepeatMinutes, "Munición agotándose: se repite cada 15 minutos sin acuse.");
        }

        [Test]
        public void ValidatorRejectsBrokenAlertRules()
        {
            StringAssert.Contains("fuera del recorrido de Integrity (1 a 3)", Rejects(e => Entry(e, "alr.status.amber").Set("threshold", 4)));
            StringAssert.Contains("una alerta sale con precedencia P, O o Z", Rejects(e => Entry(e, "alr.squads.exhausted").Set("precedence", "Routine")));
            StringAssert.Contains("una alerta Z no puede elevarse más", Rejects(e => Entry(e, "alr.status.fallen").Set("escalateMinutes", 10)));
            StringAssert.Contains("la repetición del parte no baja de 5 minutos", Rejects(e => Entry(e, "alr.trc.exhausted").Set("repeatMinutes", 2)));
            StringAssert.Contains("umbral repetido con alr.trc.low", Rejects(e => Entry(e, "alr.trc.critical").Set("threshold", 2)));
            StringAssert.Contains("la precedencia no puede bajar al subir el umbral (alr.status.red)", Rejects(e => Entry(e, "alr.status.fallen").Set("precedence", "Priority")));
        }

        // ---------------------------------------------------------------- Simulación

        [Test]
        public void AQuietFrontRaisesNoAlertAndTheWatchOfficerReportsOnDuty()
        {
            Threat(0);
            Link();
            Minutes(30);
            Assert.AreEqual(0, _alerts.Alerts.Count, string.Join(" | ", _alerts.Alerts.Select(a => a.Title + " " + a.Detail)));
            Assert.AreEqual(0, _alerts.TotalRaised, "Sin alertas durante el asentamiento del tiempo de combate: " + string.Join(" | ", _alerts.History.Select(h => h.Text)));
            LogEntry duty = Latest("OFICIAL DE GUARDIA EN SERVICIO");
            Assert.IsTrue(duty.IsValid);
            StringAssert.Contains("EN LOS " + _perimeter.Sectors.Count + " SECTORES", duty.Message);
            Assert.AreEqual(Precedence.Routine, duty.Precedence);
            Assert.AreEqual("ALERTAS: SIN ALERTAS ABIERTAS", _alerts.SitrepClause());
        }

        [Test]
        public void AnUnmannedSectorRaisesAnImmediateAlertThatClimbsToFlashWithoutAcknowledgement()
        {
            Threat(0);
            Link();
            long signals = _alerts.Signals;
            FrontAlert a = Strip(Pn);
            Assert.AreEqual(Precedence.Immediate, a.Precedence);
            Assert.IsFalse(a.Acknowledged);
            Assert.AreEqual("PN · SECTOR EN ROJO", a.Title);
            StringAssert.StartsWith("ROJO · INTEGRIDAD ", a.Detail);
            Assert.Greater(_alerts.Signals, signals, "Cada alta o agravamiento da señal sonora.");
            Assert.AreEqual(AlertTone.Double, _alerts.SignalTone);
            Assert.AreEqual(a.Number, _alerts.SignalNumber);
            LogEntry call = _game.Log.FindLatestContaining("ALERTA " + a.Number + " ");
            Assert.IsTrue(call.IsValid);
            Assert.AreEqual(Precedence.Immediate, call.Precedence);
            Assert.AreEqual(FrontAlertState.Callsign, call.Origin);
            StringAssert.EndsWith("ACUSE DE RECIBO REQUERIDO.", call.Message);
            StringAssert.Contains("ALERTAS: 1 ABIERTA (O 1), 1 SIN ACUSE DE RECIBO", _alerts.SitrepClause());

            long since = a.PrecedenceSince;
            Until(() => a.Precedence == Precedence.Flash, 31, "Sin acuse en 30 minutos se eleva a FLASH.");
            Assert.AreEqual(30, a.PrecedenceSince - since, "Se eleva justo al cumplir el plazo de la regla.");
            Assert.AreEqual(1, a.Escalations);
            Assert.AreEqual(Precedence.Flash, a.Peak);
            Assert.AreEqual(AlertTone.Triple, _alerts.SignalTone);
            LogEntry raised = Latest("ALERTA " + a.Number + " SIN ACUSE DE RECIBO EN 30 MIN");
            Assert.IsTrue(raised.IsValid);
            Assert.AreEqual(Precedence.Flash, raised.Precedence);
            StringAssert.EndsWith("ELEVADA A FLASH.", raised.Message);
            Assert.AreEqual(1, _alerts.TotalEscalated);

            long count = _alerts.Signals;
            Minutes(90);
            Assert.AreEqual(1, a.Escalations, "Una Z no se eleva más.");
            Assert.AreEqual(count, _alerts.Signals, "La regla de sector en rojo no repite el parte.");
        }

        [Test]
        public void AcknowledgementStopsTheEscalationAndItsDelayIsMeasured()
        {
            Threat(0);
            Link();
            FrontAlert a = Strip(Pn);
            Minutes(7);
            long wait = _alerts.Now - a.LastCall;
            AcknowledgeAlertCommand ack = Run(new AcknowledgeAlertCommand(a.Number));
            Assert.AreEqual(AlertAckResult.Done, ack.Result);
            Assert.AreEqual(1, ack.Count);
            Assert.IsTrue(a.Acknowledged);
            Assert.AreEqual(wait, _alerts.WorstAck);
            Assert.AreEqual(wait, _alerts.MeanAck, 1e-9);
            LogEntry log = Latest("ACUSE DE RECIBO DE LA ALERTA " + a.Number);
            Assert.IsTrue(log.IsValid);
            Assert.AreEqual(AcknowledgeAlertCommand.Origin, log.Origin);
            Assert.AreEqual("ACUSE DE RECIBO DE LA ALERTA " + a.Number + " (PN · SECTOR EN ROJO) A LOS " + FrontAlertState.Minutes(wait) + ".", log.Message);
            StringAssert.Contains("ALERTAS: 1 ABIERTA (O 1)", _alerts.SitrepClause());
            StringAssert.DoesNotContain("SIN ACUSE", _alerts.SitrepClause());

            Minutes(90);
            Assert.AreEqual(Precedence.Immediate, a.Precedence, "Acusada, no se eleva.");
            Assert.AreEqual(0, a.Escalations);
            Assert.AreEqual(AlertAckResult.Already, Run(new AcknowledgeAlertCommand(a.Number)).Result);
            Assert.AreEqual(AlertAckResult.Invalid, Run(new AcknowledgeAlertCommand(9999)).Result);
            Assert.AreEqual(AlertAckResult.Already, Run(new AcknowledgeAlertCommand(0)).Result, "Sin alertas pendientes no hay acuse general.");
        }

        [Test]
        public void TheFallOfTheSectorWorsensTheAlertReopensTheAcknowledgementAndRepeatsAtFlash()
        {
            Threat(0);
            Link();
            FrontAlert a = Strip(Pn);
            Assert.AreEqual(AlertAckResult.Done, Run(new AcknowledgeAlertCommand(a.Number)).Result);
            FrontSector f = Sector(Pn);
            for (int i = 0; i < 20 && _integrity.Of(f).Control > 1e-9; i++) _integrity.Breach(f, 200);
            Until(() => f.Fallen && a.Rule.Id == "alr.status.fallen", 3, "La caída agrava la alerta de estado.");
            Assert.AreEqual(Precedence.Flash, a.Precedence);
            Assert.IsFalse(a.Acknowledged, "El agravamiento exige un acuse nuevo.");
            Assert.AreEqual(-1, a.AcknowledgedAt);
            Assert.AreEqual(AlertTone.Triple, _alerts.SignalTone);
            Assert.AreEqual(1, _alerts.TotalWorsened);
            LogEntry worse = Latest("ALERTA " + a.Number + " AGRAVADA · PN · SECTOR PERDIDO");
            Assert.IsTrue(worse.IsValid);
            Assert.AreEqual(Precedence.Flash, worse.Precedence);
            StringAssert.Contains("GUARNICIÓN PERDIDA", worse.Message);
            Assert.IsTrue(_alerts.Alerts.Where(x => x.Front == f).All(x => x.Kind == AlertKind.Integrity), "Un sector perdido solo lleva su alerta de estado.");

            long call = a.LastCall;
            Until(() => a.Repeats == 1, 31, "Sin acuse, la alerta de sector perdido se repite a los 30 minutos.");
            Assert.AreEqual(30, a.LastCall - call);
            LogEntry repeat = Latest("REPETICIÓN ALERTA " + a.Number);
            Assert.IsTrue(repeat.IsValid);
            Assert.AreEqual(Precedence.Flash, repeat.Precedence);
            StringAssert.Contains("SIN ACUSE DESDE HACE 30 MIN", repeat.Message);
            call = a.LastCall;
            Until(() => a.Repeats == 2, 61, "La segunda repetición llega al doble de plazo.");
            Assert.AreEqual(60, a.LastCall - call);
            call = a.LastCall;
            Until(() => a.Repeats == 3, 121, "La tercera, al doble otra vez.");
            Assert.AreEqual(120, a.LastCall - call);
            Assert.AreEqual(-1, FrontAlertState.RepeatDue(a), "Tras " + FrontAlertState.MaxRepeats + " repeticiones la radio calla; la banda sigue.");
            long signals = _alerts.Signals;
            Minutes(300);
            Assert.AreEqual(FrontAlertState.MaxRepeats, a.Repeats);
            Assert.AreEqual(signals, _alerts.Signals);

            AcknowledgeAlertCommand all = Run(new AcknowledgeAlertCommand(0));
            Assert.AreEqual(AlertAckResult.Done, all.Result);
            Assert.GreaterOrEqual(all.Count, 1);
            Assert.AreEqual(0, _alerts.Count(true));
            StringAssert.StartsWith("ACUSE DE RECIBO DE " + all.Count + (all.Count == 1 ? " ALERTA: " : " ALERTAS: "), Latest("ACUSE DE RECIBO DE ").Message);
            Minutes(60);
            Assert.AreEqual(FrontAlertState.MaxRepeats, a.Repeats, "Acusada, no se repite.");
        }

        [Test]
        public void AnExhaustedSquadAlertRemitsOnlyAfterTheHoldTimeOffTheLine()
        {
            Threat(0);
            Link();
            FatigueState fatigue = _game.Context.Services.Get<FatigueState>();
            Run(new SetRotationCommand(string.Empty, false));
            Squad q = Sector(Pn).Squads.First(x => x.Status == SquadStatus.Posted && !x.IsIndirect);
            fatigue.Strain(q, 80 - q.Fatigue);
            Until(() => Of(Pn, AlertKind.ExhaustedSquads) != null, 3, "Una escuadra AGOTADA en la línea da alerta.");
            FrontAlert a = Of(Pn, AlertKind.ExhaustedSquads);
            Assert.AreEqual(Precedence.Priority, a.Precedence);
            Assert.AreEqual(AlertTone.Single, _alerts.SignalTone);
            Assert.AreEqual("1 ESCUADRA AGOTADA: " + q.Callsign, a.Detail);
            Assert.AreEqual(AlertAckResult.Done, Run(new AcknowledgeAlertCommand(a.Number)).Result);

            Assert.AreEqual(RotationResult.Done, Run(new RestSquadCommand(q.Id)).Result);
            Until(() => a.EaseSince >= 0, 2, "Fuera de la línea la alerta empieza a remitir.");
            long ease = a.EaseSince;
            int closed = _alerts.TotalClosed;
            Minutes((int)(ease + a.Rule.HoldMinutes - 1 - _alerts.Now));
            Assert.AreSame(a, Of(Pn, AlertKind.ExhaustedSquads), "Sigue abierta hasta cumplir la permanencia: sin parpadeo.");
            Until(() => Of(Pn, AlertKind.ExhaustedSquads) == null, 3, "Se cierra al cumplir la permanencia.");
            Assert.AreEqual(closed + 1, _alerts.TotalClosed);
            AlertRecord rec = _alerts.History[0];
            Assert.AreEqual(a.Number, rec.Number);
            Assert.AreEqual("ESCUADRA AGOTADA", rec.Rule);
            Assert.AreEqual(ease + a.Rule.HoldMinutes, rec.ClosedAt);
            StringAssert.StartsWith("ALERTA " + a.Number + " CERRADA · PN · ESCUADRA AGOTADA: SIN ESCUADRAS AGOTADAS. ABIERTA ", rec.Text);
            Assert.AreEqual(rec.Text, Latest("ALERTA " + a.Number + " CERRADA").Message);
        }

        [Test]
        public void AThreatAlertFollowsTheExpectedContactsAndHoldsBeforeClosing()
        {
            Threat(0);
            Link();
            Threat(60);
            Until(() => _alerts.Alerts.Any(x => x.Kind == AlertKind.Threat), 3, "Con amenaza muy alta sale la alerta de amenaza.");
            FrontAlert a = _alerts.Alerts.First(x => x.Kind == AlertKind.Threat);
            Assert.GreaterOrEqual((int)a.Precedence, (int)Precedence.Priority);
            StringAssert.EndsWith(" CONTACTOS/H PREVISTOS", a.Detail);
            Threat(0);
            Minutes(a.Rule.HoldMinutes - 2);
            Assert.IsNotNull(_alerts.Find(a.Number), "La amenaza remite pero la alerta aguanta la permanencia.");
            Until(() => _alerts.Find(a.Number) == null, 4, "Se cierra tras la permanencia.");
        }

        [Test]
        public void SaveAndLoadKeepTheAlertsAndTheirEvolution()
        {
            Threat(0);
            Link();
            FrontAlert a = Strip(Pn);
            Minutes(12);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                Threat(load.Game, 0);
                FrontAlertState twin = load.Game.Context.Services.Get<FrontAlertState>();
                Func<FrontAlertState, string[]> view = st => st.Alerts.Select(x => x.Number + " " + x.Sector + " " + x.Kind + " " + x.Rule.Id + " " + x.Precedence + " " + x.Peak + " " + x.RaisedAt
                    + " " + x.PrecedenceSince + " " + x.LastCall + " " + x.Acknowledged + " " + x.AcknowledgedAt + " " + x.EaseSince + " " + x.Value + " " + x.Detail + " " + x.Escalations + " " + x.Repeats)
                    .Concat(new[] { st.NextNumber + " " + st.Signals + " " + st.TotalRaised + " " + st.TotalEscalated + " " + st.TotalAcknowledged + " " + st.DayRaised + " " + st.Active })
                    .ToArray();
                CollectionAssert.AreEqual(view(_alerts), view(twin));
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(60);
                load.Game.Step(60L * _tps);
                Assert.AreEqual(Precedence.Flash, twin.Find(a.Number).Precedence, "La gemela eleva la alerta al mismo plazo.");
                CollectionAssert.AreEqual(view(_alerts), view(twin));
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void TheDailyReportCountsTheDayAndTheSitrepCarriesTheAlerts()
        {
            Threat(0);
            Link();
            FrontAlert a = Strip(Pn);
            Until(() => Latest("PARTE DIARIO DE ALERTAS").IsValid, 26 * 60, "Parte diario de alertas a las 0600.");
            LogEntry daily = Latest("PARTE DIARIO DE ALERTAS");
            StringAssert.StartsWith("PARTE DIARIO DE ALERTAS: ", daily.Message);
            StringAssert.Contains(" EN 24 H (", daily.Message);
            StringAssert.Contains("ELEVADA", daily.Message);
            StringAssert.Contains("ALERTAS: ", daily.Message);
            Assert.AreEqual(0, _alerts.DayRaised, "El parte abre la cuenta del día siguiente.");
            Assert.Greater(_alerts.TotalRaised, 0);
            Until(() => _perimeter.LastSitrep.Contains("ALERTAS: "), 26 * 60, "El parte de situación lleva la cláusula de alertas.");
            Assert.IsTrue(a.Escalations > 0 || a.Rule.Id == "alr.status.fallen");
        }

        // ---------------------------------------------------------------- Presentación

        [Test]
        public void TheBoardShowsTheBannerTheQueueAndTakesEachCueOnce()
        {
            Threat(0);
            Link();
            var board = new AlertBoardModel();
            ulong hash = _game.ComputeStateHash();
            board.Refresh(_game);
            Assert.AreEqual(hash, _game.ComputeStateHash(), "El tablero solo lee.");
            Assert.IsTrue(board.Visible);
            Assert.IsFalse(board.BannerVisible);
            Assert.AreEqual("SIN ALERTAS ABIERTAS", board.HeaderText);
            AlertCue cue;
            Assert.IsFalse(board.TryTakeCue(out cue), "Sin señal nueva no suena.");

            FrontAlert a = Strip(Pn);
            board.Refresh(_game);
            Assert.IsTrue(board.BannerVisible);
            Assert.AreEqual(a.Number, board.BannerNumber);
            Assert.AreEqual(Precedence.Immediate, board.BannerPrecedence);
            StringAssert.StartsWith("ALERTA INMEDIATO " + a.Number + " · PN · SECTOR EN ROJO · ROJO", board.BannerText);
            Assert.IsTrue(board.BannerFlash, "Una O sin acuse hace parpadear la banda.");
            Assert.IsFalse(board.FlashPending);
            Assert.AreEqual(Precedence.Immediate, board.PendingOn(Pn));
            AlertRow row = board.Rows.First(r => r.Number == a.Number);
            Assert.AreEqual("O", row.Prosign);
            StringAssert.StartsWith("HACE ", row.AgeText);
            StringAssert.StartsWith("ELEVA A Z EN ", row.NextText);
            Assert.IsTrue(board.TryTakeCue(out cue));
            Assert.AreEqual(AlertTone.Double, cue.Tone);
            Assert.AreEqual(a.Number, cue.Number);
            Assert.IsFalse(board.TryTakeCue(out cue), "Cada señal suena una vez.");

            board.Muted = true;
            Until(() => a.Precedence == Precedence.Flash, 31, "Elevación a Z.");
            board.Refresh(_game);
            Assert.IsFalse(board.TryTakeCue(out cue), "Silenciada, la señal se consume sin sonar.");
            Assert.IsTrue(board.FlashPending);
            Assert.AreEqual("SONIDO: SILENCIADO", board.MuteText);

            var perimeter = new PerimeterModel();
            perimeter.Refresh(_game);
            MonitorCard card = perimeter.Monitor.Cards.First(c => c.Id == Pn);
            Assert.AreEqual(Precedence.Flash, card.AlertPending);
            Assert.AreEqual("Z " + a.Number + " · SECTOR EN ROJO", card.AlertText);

            Assert.IsNotNull(AlertBoardModel.Acknowledge(_game, a.Number));
            _game.Step(1);
            board.Refresh(_game);
            Assert.IsFalse(board.BannerVisible);
            Assert.AreEqual(0, board.Pending);
            StringAssert.StartsWith("ACUSADA A LOS ", board.Rows.First(r => r.Number == a.Number).AgeText);
            Assert.AreEqual(Precedence.Routine, board.PendingOn(Pn));
            StringAssert.Contains("ACUSE MEDIO ", board.StatsText);
            perimeter.Refresh(_game);
            Assert.AreEqual(string.Empty, perimeter.Monitor.Cards.First(c => c.Id == Pn).AlertText);
        }

        /// <summary>La edad, lo que sigue y la línea de la fila, como las componía el tablero en cada refresco hasta la 0.0.92.</summary>
        private static string[] RowBefore(FrontAlert a, long now)
        {
            var sb = new System.Text.StringBuilder();
            string age = null, next = null, text = null;
            if (a.Acknowledged) Core.Text.TextCompose.AppendMinutes(sb.Append("ACUSADA A LOS "), a.AcknowledgedAt - a.LastCall);
            else Core.Text.TextCompose.AppendMinutes(sb.Append("HACE "), now - a.LastCall);
            Core.Text.TextCompose.Commit(sb, ref age);
            if (a.EaseSince >= 0)
            {
                Core.Text.TextCompose.AppendMinutes(sb.Append("REMITE EN "), Math.Max(0, a.Rule.HoldMinutes - (now - a.EaseSince)));
            }
            else if (!a.Acknowledged)
            {
                if (a.Rule.EscalateMinutes > 0 && a.Precedence < Precedence.Flash)
                {
                    Core.Text.TextCompose.AppendMinutes(sb.Append("ELEVA A ").Append(FrontAlertState.Prosign(a.Precedence + 1)).Append(" EN "),
                        Math.Max(0, a.Rule.EscalateMinutes - (now - a.PrecedenceSince)));
                }
                else
                {
                    long due = FrontAlertState.RepeatDue(a);
                    if (due >= 0) Core.Text.TextCompose.AppendMinutes(sb.Append("REPITE EN "), Math.Max(0, due - now));
                }
            }

            Core.Text.TextCompose.Commit(sb, ref next);
            string title = a.Front.Callsign + " · " + (a.Rule != null ? a.Rule.Name : "ALERTA"); // el título de siempre
            Core.Text.TextCompose.AppendInt(sb.Append(FrontAlertState.Prosign(a.Precedence)).Append(' '), a.Number).Append(" · ").Append(title).Append(" · ")
                .Append(a.Detail).Append(" · ").Append(age);
            if (next.Length > 0) sb.Append(" · ").Append(next);
            Core.Text.TextCompose.Commit(sb, ref text);
            return new[] { age, next, text };
        }

        /// <summary>Una alerta de sector en rojo en PN y otra de escuadra agotada en otro sector, con la rotación parada.</summary>
        private (FrontAlert Red, FrontAlert Tired, Squad Squad) TwoAlerts()
        {
            Threat(0);
            Link();
            Run(new SetRotationCommand(string.Empty, false));
            FrontAlert red = Strip(Pn);
            FrontSector other = _perimeter.Sectors.First(f => f.Sector.Id != Pn && f.Squads.Any(x => x.Status == SquadStatus.Posted && !x.IsIndirect));
            Squad q = other.Squads.First(x => x.Status == SquadStatus.Posted && !x.IsIndirect);
            _game.Context.Services.Get<FatigueState>().Strain(q, 80 - q.Fatigue);
            Until(() => Of(other.Sector.Id, AlertKind.ExhaustedSquads) != null, 3, "Una escuadra AGOTADA en la línea da alerta.");
            return (red, Of(other.Sector.Id, AlertKind.ExhaustedSquads), q);
        }

        private void Fall(string id)
        {
            FrontSector f = Sector(id);
            for (int i = 0; i < 20 && _integrity.Of(f).Control > 1e-9; i++) _integrity.Breach(f, 200);
        }

        /// <summary>
        /// Las filas de la cola (0.0.92: la edad, lo que sigue y la línea se componen al leerlas) dicen lo que componía el
        /// tablero en su último refresco, leídas al momento o minutos después sin refrescar, en cualquier orden; con
        /// alertas que elevan, se acusan, se repiten, callan, remiten y pasan de la hora, y conservan su cadena si dicen lo
        /// mismo.
        /// </summary>
        [Test]
        public void TheQueueRowsSayWhatTheBoardSawAtItsLastRefreshWhenTheyAreRead()
        {
            (FrontAlert red, FrontAlert tired, Squad q) = TwoAlerts();
            var board = new AlertBoardModel();
            var seen = new System.Collections.Generic.HashSet<string>();
            var rows = new System.Collections.Generic.List<AlertRow>();
            var texts = new System.Collections.Generic.List<string[]>();
            var fallen = new System.Collections.Generic.List<bool>();
            var previous = new System.Collections.Generic.Dictionary<int, string>();
            int compared = 0, late = 0, kept = 0, ranked = 0;
            for (int minute = 0; minute < 420; minute++)
            {
                if (minute == 20) Assert.AreEqual(AlertAckResult.Done, Run(new AcknowledgeAlertCommand(tired.Number)).Result);
                if (minute == 40) Assert.AreEqual(RotationResult.Done, Run(new RestSquadCommand(q.Id)).Result);
                if (minute == 60) Fall(Pn);
                if (minute == 90) Threat(60);
                if (minute == 150) Threat(0);
                Minutes(1);
                board.Refresh(_game);
                if (minute % 3 == 2) continue; // sin leer: el refresco siguiente vuelve a describir las filas
                rows.Clear();
                texts.Clear();
                fallen.Clear();
                long now = _alerts.Now;
                foreach (AlertRow r in board.Rows)
                {
                    rows.Add(r);
                    texts.Add(RowBefore(_alerts.Find(r.Number), now));
                    fallen.Add(_alerts.Find(r.Number).Rule.Id == "alr.status.fallen");
                }

                for (int i = 1; i < rows.Count; i++)
                {
                    FrontAlert up = _alerts.Find(rows[i - 1].Number), down = _alerts.Find(rows[i].Number);
                    bool ordered = up.Acknowledged != down.Acknowledged ? !up.Acknowledged
                        : up.Precedence != down.Precedence ? up.Precedence > down.Precedence
                        : up.Number < down.Number;
                    Assert.IsTrue(ordered, "minuto " + minute + ": sin acuse primero, luego la precedencia más alta y el número más bajo");
                    if (up.Acknowledged == down.Acknowledged && up.Precedence != down.Precedence) ranked++;
                }

                if (minute % 3 == 1)
                {
                    Minutes(2); // se leen después, sin refrescar: dicen lo que vio el tablero
                    late++;
                }

                for (int i = 0; i < rows.Count; i++)
                {
                    AlertRow r = rows[i];
                    string[] t = texts[i];
                    string what = "minuto " + minute + ", alerta " + r.Number;
                    string line = minute % 2 == 0 ? r.Text : null;
                    Assert.AreEqual(t[0], r.AgeText, what + ": edad");
                    Assert.AreEqual(t[1], r.NextText, what + ": lo que sigue");
                    Assert.AreEqual(t[2], line ?? r.Text, what + ": línea");
                    compared++;
                    string old;
                    if (previous.TryGetValue(r.Number, out old) && old == r.AgeText)
                    {
                        Assert.AreSame(old, r.AgeText, what + ": la edad que dice lo mismo conserva su cadena");
                        kept++;
                    }

                    previous[r.Number] = r.AgeText;
                    seen.Add(r.AgeText.Substring(0, 5));
                    if (r.AgeText.Contains(" H ")) seen.Add("horas");
                    seen.Add(r.NextText.Length == 0 ? "nada" : r.NextText.Substring(0, 5));
                    if (fallen[i]) seen.Add("perdido");
                }
            }

            CollectionAssert.IsSubsetOf(new[] { "HACE ", "ACUSA", "ELEVA", "REPIT", "REMIT", "nada", "horas", "perdido" }, seen, string.Join(", ", seen));
            Assert.Greater(compared, 300);
            Assert.Greater(late, 100);
            Assert.Greater(kept, 20, "El acuse no cambia de edad.");
            Assert.Greater(ranked, 5, "Alertas del mismo acuse y distinta precedencia.");
        }

        /// <summary>
        /// Refrescado cada minuto sin que nadie lea la cola, el tablero (0.0.92) solo asigna las cadenas de la banda, la
        /// cabecera y el resumen que cambian: antes rehacía en cada minuto la edad, lo que sigue y la línea de cada fila.
        /// </summary>
        [Test]
        public void TheBoardRefreshesEachMinuteWithoutComposingTheRowsNobodyReads()
        {
            (FrontAlert red, FrontAlert tired, Squad q) = TwoAlerts();
            var board = new AlertBoardModel();
            board.Refresh(_game);
            long bytes = 0, expected = 0;
            int measured = 0;
            for (int minute = 0; minute < 240; minute++)
            {
                if (minute == 30) Run(new AcknowledgeAlertCommand(tired.Number));
                if (minute == 60) Fall(Pn);
                Minutes(1);
                int count = board.Rows.Count;
                string banner = board.BannerText, header = board.HeaderText, stats = board.StatsText;
                long before = GC.GetAllocatedBytesForCurrentThread();
                board.Refresh(_game);
                long spent = GC.GetAllocatedBytesForCurrentThread() - before;
                if (board.Rows.Count > count) continue; // una fila nueva
                bytes += spent;
                measured++;
                if (!ReferenceEquals(banner, board.BannerText)) expected += (22 + 2 * board.BannerText.Length + 7) / 8 * 8;
                if (!ReferenceEquals(header, board.HeaderText)) expected += (22 + 2 * board.HeaderText.Length + 7) / 8 * 8;
                if (!ReferenceEquals(stats, board.StatsText)) expected += (22 + 2 * board.StatsText.Length + 7) / 8 * 8;
            }

            Assert.Greater(measured, 200);
            Assert.GreaterOrEqual(board.Rows.Count, 2);
            Assert.LessOrEqual(bytes, expected, "Solo la banda, la cabecera y el resumen que cambian.");
            long now = _alerts.Now;
            foreach (AlertRow r in board.Rows) CollectionAssert.AreEqual(RowBefore(_alerts.Find(r.Number), now), new[] { r.AgeText, r.NextText, r.Text });
        }

        [Test]
        public void CommandCenterQuietsRoutineRadioTrafficWhileAnImmediateAlertIsPending()
        {
            Threat(0);
            Link();
            var cc = new CommandCenterModel();
            cc.RefreshFast(_game);
            Assert.IsFalse(cc.Radio.QuietRoutine);
            FrontAlert a = Strip(Pn);
            cc.RefreshFast(_game);
            Assert.IsTrue(cc.Alerts.BannerVisible);
            Assert.IsTrue(cc.Radio.QuietRoutine, "Disciplina de radio con una O sin acuse.");
            AlertBoardModel.AcknowledgeAll(_game);
            _game.Step(1);
            cc.RefreshFast(_game);
            Assert.IsFalse(cc.Radio.QuietRoutine);
            Assert.IsTrue(a.Acknowledged);
        }

        [Test]
        public void ToneSynthRendersDryPulsesWithoutClicksOrClipping()
        {
            // 0.0.72: las señales de alerta son señales de audio.json, sintetizadas por la red de audio táctica.
            GameCatalog catalog = GameCatalog.Load(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            foreach (AlertTone tone in new[] { AlertTone.Single, AlertTone.Double, AlertTone.Triple })
            {
                AudioDefinition cue = catalog.Audio.AlertCue(tone);
                Assert.IsNotNull(cue, tone.ToString());
                float[] data = AudioSynth.Render(cue, 22050);
                AudioSegment segment = cue.Segments[0];
                int pulse = (int)Math.Round(segment.Seconds * 22050);
                int gap = (int)Math.Round(segment.Gap * 22050);
                int pulses = segment.Repeat;
                Assert.AreEqual(pulses * pulse + pulses * gap, data.Length, 2, tone.ToString());
                Assert.LessOrEqual(data.Max(v => Math.Abs(v)), 0.5f, "Sin saturar.");
                Assert.Greater(data.Max(v => Math.Abs(v)), 0.2f, "Audible.");
                Assert.Less(Math.Abs(data[0]), 0.05f, "Entra en rampa.");
                Assert.Less(Math.Abs(data[pulse - 1]), 0.05f, "Sale en rampa.");
                Assert.AreEqual(0f, data[data.Length - 1]);
                int bursts = 0;
                bool on = false;
                int silent = 0;
                for (int i = 0; i < data.Length; i++)
                {
                    if (Math.Abs(data[i]) > 1e-4)
                    {
                        if (!on) bursts++;
                        on = true;
                        silent = 0;
                    }
                    else if (++silent > 40)
                    {
                        on = false;
                    }
                }

                Assert.AreEqual(pulses, bursts, tone + ": un pulso por golpe.");
            }

            Assert.Less(catalog.Audio.AlertCue(AlertTone.Single).Segments[0].Frequency, catalog.Audio.AlertCue(AlertTone.Double).Segments[0].Frequency);
            Assert.Less(catalog.Audio.AlertCue(AlertTone.Double).Segments[0].Frequency, catalog.Audio.AlertCue(AlertTone.Triple).Segments[0].Frequency);
        }
    }
}
