using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Recon;
using Retaguardia.Combat.Threat;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>
    /// Inteligencia y reconocimiento (0.0.67): catálogo y validador; entrada en servicio con el enlace; misiones con su
    /// coste, su información y su caída con las horas; efectos sobre el preaviso de horda y la vigilancia del sector;
    /// denegaciones; contactos con bajas, repliegue, heridos y vacantes; descubrimiento de una horda en formación;
    /// preaviso adelantado por la información del sector; plan de reconocimiento; repliegue por orden; mejora de equipos;
    /// parte diario; guardado y partidas anteriores; panel de la pestaña FRENTE.
    /// </summary>
    public sealed class ReconTests
    {
        private GameManager _game;
        private ReconState _recon;
        private PerimeterState _perimeter;
        private ThreatState _threat;
        private EconomyState _eco;
        private UnlockState _unlocks;
        private int _tps;

        [SetUp]
        public void SetUp() => Bind(GameComposition.CreateGame(TestGames.Config()));

        [TearDown]
        public void TearDown() => _game?.Dispose();

        private void Bind(GameManager game)
        {
            _game?.Dispose();
            _game = game;
            _recon = game.Context.Services.Get<ReconState>();
            _perimeter = game.Context.Services.Get<PerimeterState>();
            _threat = game.Context.Services.Get<ThreatState>();
            _eco = game.Context.Services.Get<EconomyState>();
            _unlocks = game.Context.Services.Get<UnlockState>();
            _tps = game.Config.TicksPerSecond;
            _game.Start();
        }

        // ---------------------------------------------------------------- Utilidades

        /// <summary>Catálogo con las misiones sin riesgo, para medir la información sin contactos.</summary>
        private static GameCatalog Safe(Action<JsonArray> more = null) => GameCatalog.Load(Source(e =>
        {
            for (int i = 0; i < e.Count; i++) if (e[i].AsObject().GetString("kind", string.Empty) == "Mission") e[i].AsObject().Set("risk", 0.0);
            more?.Invoke(e);
        }));

        private void Link()
        {
            TestGames.NoUpkeep(_game);
            _unlocks.GrantSilently(RouteNetworkState.Unlock);
            _unlocks.GrantSilently(PerimeterState.Unlock);
            for (int i = 0; i < 5 && !_recon.Active; i++) Minutes(1);
            Assert.IsTrue(_recon.Active, "La sección entra en servicio con el enlace.");
        }

        private void Minutes(long minutes) => _game.Step(minutes * _tps);

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private ReconMissionCommand Order(string mission, FrontSector s) => Run(new ReconMissionCommand(mission, s != null ? s.Sector.Id : string.Empty));

        private void Stock(string item, double amount) => _eco.Base.SetAmount(_eco.Catalog.Require(item), amount);

        private double Held(string item) => _eco.Base.Get(_eco.Catalog.Require(item));

        private FrontSector Sector(int i) => _perimeter.Sectors[i];

        private void Until(Func<bool> condition, int maxMinutes, string what)
        {
            for (int i = 0; i < maxMinutes && !condition(); i++) Minutes(1);
            Assert.IsTrue(condition(), what);
        }

        /// <summary>Lleva la campaña a la hora indicada del día siguiente si ya ha pasado hoy.</summary>
        private void ToHour(int hour)
        {
            long now = _recon.Now;
            long target = now - now % 1440 + hour * 60L;
            if (target <= now) target += 1440;
            Minutes(target - now);
        }

        private int CountLog(string fragment)
        {
            int n = 0;
            for (int i = 0; i < _game.Log.Count; i++)
            {
                string m = _game.Log[i].Message;
                if (m != null && m.Contains(fragment)) n++;
            }

            return n;
        }

        private static InMemoryCatalogSource Source(Action<JsonArray> change)
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Recon));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.Recon, JsonWriter.Write(doc));
            return src;
        }

        private static string Rejects(Action<JsonArray> change)
        {
            var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(Source(change)));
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
        public void TheCatalogDefinesTheSectionAndFiveMissions()
        {
            GameCatalog c = _game.Context.Services.Get<GameCatalog>();
            Assert.IsTrue(c.HasRecon);
            ReconDefinition s = c.ReconSection;
            Assert.AreEqual("SECCIÓN DE RECONOCIMIENTO", s.Name);
            Assert.AreEqual(PerimeterState.Unlock, s.Unlock);
            Assert.AreEqual(2, s.Teams);
            Assert.AreEqual(4, s.Men);
            Assert.AreEqual(3, s.MinMen);
            Assert.AreEqual(24, s.Validity);
            Assert.AreEqual(3, s.HordeHours, 1e-12);
            Assert.AreEqual(0.15, s.Watch, 1e-12);
            Assert.AreEqual(17, s.ReportHour);
            CollectionAssert.AreEqual(new[] { "rcn.foot", "rcn.motor", "rcn.listen", "rcn.post", "rcn.air" }, c.ReconMissions.Select(m => m.Id).ToArray());
            CollectionAssert.AreEqual(new[] { "PAP", "PTM", "PNE", "OBA", "VRC" }, c.ReconMissions.Select(m => m.Abbr).ToArray());
            ReconDefinition pne = c.Recon.Require("rcn.listen"), air = c.Recon.Require("rcn.air"), pmo = c.Recon.Require("rcn.motor"), oba = c.Recon.Require("rcn.post");
            Assert.IsTrue(pne.Detect);
            Assert.AreEqual(ReconWindow.Night, pne.Window);
            Assert.IsTrue(pne.Allows(18) && pne.Allows(3) && !pne.Allows(4) && !pne.Allows(12));
            Assert.AreEqual("unl.night.watch", pne.Unlock);
            Assert.AreEqual(ReconCoverage.All, air.Coverage);
            Assert.IsFalse(air.Team);
            Assert.AreEqual(12, air.Cooldown);
            Assert.AreEqual(ReconCoverage.Wide, pmo.Coverage);
            Assert.AreEqual(0.5, pmo.Spill, 1e-12);
            Assert.IsTrue(oba.Continuous && oba.Detect);
            Assert.IsTrue(c.ReconMissions.Where(m => m.Team).All(m => m.Risk > 0 && m.WoundsMax > 0), "Toda misión de equipo tiene riesgo.");
            Assert.IsTrue(c.ReconMissions.Where(m => m.Team).All(m => !m.Cost.IsEmpty));
            UpgradeDefinition up = c.Upgrades.Require("upg.front.recon");
            Assert.AreEqual(2, up.MaxLevel);
            Assert.AreEqual(StatKeys.ReconTeams, up.EffectsPerLevel.Single().Stat);
            Assert.IsTrue(ReconState.Plannable(pne));
            Assert.IsFalse(ReconState.Plannable(air), "El vuelo cubre todo el frente: no admite plan por sector.");
        }

        [Test]
        public void TheValidatorRejectsBrokenReconData()
        {
            StringAssert.Contains("abreviatura repetida", Rejects(e => Entry(e, "rcn.motor").Set("abbr", "PAP")));
            StringAssert.Contains("una misión sobre todo el frente no lleva equipo", Rejects(e => Entry(e, "rcn.air").Set("team", true)));
            StringAssert.Contains("el mínimo para salir va de 1 a los hombres del equipo", Rejects(e => Entry(e, "rcn.section").Set("minMen", 5)));
            StringAssert.Contains("autorización desconocida", Rejects(e => Entry(e, "rcn.foot").Set("unlock", "unl.nope")));
            StringAssert.Contains("el riesgo de contacto necesita bajas posibles", Rejects(e => Entry(e, "rcn.foot").Set("woundsMax", 0)));
            StringAssert.Contains("el alcance amplio necesita parte para los vecinos", Rejects(e => Entry(e, "rcn.motor").Set("spill", 0.0)));
            StringAssert.Contains("una misión sin equipo necesita enfriamiento", Rejects(e => Entry(e, "rcn.air").Set("cooldown", 0)));
        }

        // ---------------------------------------------------------------- Servicio y misiones

        [Test]
        public void TheSectionEntersServiceWithTheLinkAndTwoTeams()
        {
            Minutes(30);
            Assert.IsFalse(_recon.Active, "Sin enlace del perímetro no hay sección.");
            Link();
            Assert.AreEqual(2, _recon.Teams.Count);
            Assert.IsTrue(_recon.Teams.All(t => t.Fit == 4 && t.Mission == null));
            Assert.AreEqual(1, CountLog("SECCIÓN DE RECONOCIMIENTO EN SERVICIO: 2 EQUIPOS DE 4 HOMBRES"));
            Assert.IsTrue(_recon.Intel.All(i => i.ObservedAt < 0 && i.Applied == 0));
            Minutes(1440);
            Assert.AreEqual(0, CountLog("PARTE DE INTELIGENCIA"), "Sin actividad de la sección no hay parte diario.");
        }

        [Test]
        public void AFootPatrolChargesItsCostAndBringsIntelThatDecaysWithTheHours()
        {
            Bind(GameComposition.CreateGame(TestGames.Config(), null, Safe()));
            Link();
            FrontSector s = Sector(0);
            Stock("res.rations", 100);
            double watchBefore = s.Approaches[0].Watch;
            ReconMissionCommand c = Order("rcn.foot", s);
            Assert.AreEqual(ReconResult.Ok, c.Result, c.Detail);
            Assert.AreEqual(94, Held("res.rations"), 1e-9, "Seis raciones de la patrulla.");
            ReconMission m = c.Mission;
            Assert.AreEqual("PAP-1", m.Code);
            Assert.AreEqual(4, m.Men);
            Assert.AreSame(m, m.Team.Mission);
            Assert.AreEqual(m.StartAt + 180, m.EndAt);
            Assert.AreEqual(1, CountLog("PAP-1 (PATRULLA A PIE) SALE SOBRE " + s.Callsign + " CON EL EQUIPO 1 (4 HOMBRES): 3 H"));

            Until(() => _recon.Underway.Count == 0, 200, "La patrulla regresa a su hora.");
            SectorIntel i = _recon.IntelOf(s);
            Assert.AreEqual(m.EndAt, i.ObservedAt);
            Assert.AreEqual(0.6, i.Quality, 1e-12);
            Assert.AreEqual("PAP-1", i.By);
            Assert.Greater(i.Contacts, 0);
            Assert.AreEqual(0.6, i.Applied, 1e-9);
            Assert.AreEqual(1.8, _game.Context.Modifiers.Apply(s.WarningStat, 0), 1e-9, "0,6 × 3 h de preaviso de horda.");
            Assert.AreEqual(1.09, _game.Context.Modifiers.Factor(s.WatchStat), 1e-9, "0,6 × 15 % de vigilancia.");
            Assert.AreEqual(1.8, _threat.SectorWarning(s), 1e-9);
            Minutes(1);
            Assert.Greater(s.Approaches[0].Watch, watchBefore, "La vigilancia de los accesos sube con la información.");
            Assert.AreEqual(0, _threat.SectorWarning(Sector(1)), 1e-12, "Los demás sectores no cambian.");
            Assert.AreEqual(1, CountLog("PAP-1 SOBRE " + s.Callsign + " CUMPLIDA: " + s.Callsign + " AL DÍA HASTA"));
            Assert.AreEqual("AL DÍA", ReconState.LevelText(_recon.ValueOf(s)));
            Assert.AreEqual(1, _recon.TotalCompleted);
            Assert.IsNull(m.Team.Mission);

            Minutes(12 * 60);
            Assert.AreEqual("RECIENTE", ReconState.LevelText(_recon.ValueOf(s)));
            Assert.Less(i.Applied, 0.6);
            Assert.Greater(i.Applied, 0.25);
            Minutes(13 * 60);
            Assert.AreEqual("SIN DATOS", ReconState.LevelText(_recon.ValueOf(s)));
            Assert.AreEqual(0, i.Applied, 1e-12);
            Assert.IsFalse(_game.Context.Modifiers.HasSource("rcn:" + s.Sector.Id), "Sin información se retira la fuente.");
            Assert.AreEqual(1, _game.Context.Modifiers.Factor(s.WatchStat), 1e-12);
        }

        [Test]
        public void DenialsExplainWhyAMissionCannotLeave()
        {
            Link();
            Stock("res.rations", 100);
            Stock("res.fuel", 300);
            Stock("res.parts", 10);
            ReconMissionCommand night = Order("rcn.listen", Sector(0));
            Assert.AreEqual(ReconResult.Unauthorized, night.Result, "Sin la guardia nocturna no hay patrullas de escucha.");
            _unlocks.GrantSilently("unl.night.watch");
            night = Order("rcn.listen", Sector(0));
            Assert.AreEqual(ReconResult.OutOfWindow, night.Result);
            Assert.AreEqual("SALIDA DE 1800 A 0400", night.Detail);
            Assert.AreEqual(ReconResult.Unauthorized, Order("rcn.air", null).Result);
            _unlocks.GrantSilently("unl.fleet.air");
            Assert.AreEqual(ReconResult.BadSector, Order("rcn.air", Sector(0)).Result);
            Assert.AreEqual(ReconResult.BadSector, Order("rcn.foot", null).Result);
            Assert.AreEqual(ReconResult.Ok, Order("rcn.foot", Sector(0)).Result);
            ReconMissionCommand twice = Order("rcn.post", Sector(0));
            Assert.AreEqual(ReconResult.Covered, twice.Result);
            StringAssert.StartsWith("SECTOR " + Sector(0).Callsign + " CUBIERTO POR PAP-1", twice.Detail);
            Assert.AreEqual(ReconResult.Ok, Order("rcn.post", Sector(1)).Result);
            ReconMissionCommand third = Order("rcn.foot", Sector(2));
            Assert.AreEqual(ReconResult.NoTeam, third.Result);
            Assert.AreEqual("TODOS LOS EQUIPOS EN MISIÓN", third.Detail);
            Assert.AreEqual(ReconResult.Ok, Order("rcn.air", null).Result, "El vuelo no lleva equipo.");
            ReconMissionCommand again = Order("rcn.air", null);
            Assert.AreEqual(ReconResult.Cooldown, again.Result);
            StringAssert.StartsWith("DISPONIBLE DE NUEVO A LAS", again.Detail);
            Assert.AreEqual(235, Held("res.fuel"), 1e-9, "60 L del vuelo y 5 L del observatorio.");
            Run(new RecallReconCommand(1));
            Stock("res.rations", 2);
            ReconMissionCommand poor = Order("rcn.foot", Sector(2));
            Assert.AreEqual(ReconResult.Insufficient, poor.Result);
            Assert.AreEqual("BASE CENTRAL NO CUBRE EL COSTE: 2 DE 6 U DE RACIONES", poor.Detail);
            Assert.AreEqual(1, CountLog("MISIÓN PAP SOBRE " + Sector(2).Callsign + " DENEGADA, BASE CENTRAL NO CUBRE EL COSTE"));
        }

        [Test]
        public void AContactWithCasualtiesWithdrawsThePatrolWithPartOfTheIntel()
        {
            Bind(GameComposition.CreateGame(TestGames.Config(), null, GameCatalog.Load(Source(e => Entry(e, "rcn.foot").Set("risk", 1.0).Set("hours", 12)
                .Set("woundsMin", 1).Set("woundsMax", 1).Set("lethality", 0.0)))));
            Link();
            _game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, 6) });
            Stock("res.rations", 100);
            FrontSector s = Sector(0);
            ReconMission m = Order("rcn.foot", s).Mission;
            ReconTeam team = m.Team;
            Until(() => _recon.Underway.Count == 0, 12 * 60, "El contacto llega antes del final.");
            Assert.AreEqual(1, _recon.TotalContacts);
            Assert.AreEqual(1, _recon.TotalWithdrawn);
            Assert.AreEqual(1, _recon.TotalWounded);
            Assert.AreEqual(0, _recon.TotalDead);
            Assert.AreEqual(1, team.Wounded);
            Assert.AreEqual(3, team.Fit);
            SectorIntel i = _recon.IntelOf(s);
            double progress = (i.ObservedAt - m.StartAt) / (double)(m.EndAt - m.StartAt);
            Assert.AreEqual(0.6 * Math.Max(0.25, progress), i.Quality, 1e-9, "Parte de la información de lo recorrido.");
            Assert.AreEqual(1, CountLog("PAP-1 SOBRE " + s.Callsign + ": CONTACTO CON UN GRUPO DE INFECTADOS DELANTE DE LOS ACCESOS. BAJAS: 1 HERIDO. LA PATRULLA ROMPE EL CONTACTO Y SE REPLIEGA. REGRESO DE PAP-1 CON EL"));
            Assert.AreEqual(ReconResult.Ok, Order("rcn.foot", Sector(1)).Result, "Con tres aptos el equipo puede salir.");
            Assert.AreEqual(ReconResult.Covered, Order("rcn.foot", Sector(1)).Result);
            Run(new RecallReconCommand(2));
            Minutes(36 * 60);
            Assert.AreEqual(4, team.Fit, "El herido se reincorpora con el alta.");
            Assert.GreaterOrEqual(CountLog("SE REINCORPORA UN HERIDO DEL PUESTO DE SOCORRO"), 1);
        }

        [Test]
        public void TheDeadLeaveVacanciesThatTheReserveFills()
        {
            Bind(GameComposition.CreateGame(TestGames.Config(), null, GameCatalog.Load(Source(e => Entry(e, "rcn.foot").Set("risk", 1.0).Set("hours", 12)
                .Set("woundsMin", 2).Set("woundsMax", 2).Set("lethality", 1.0)))));
            Link();
            _game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, 6) });
            _game.Context.Modifiers.SetSource("test.lethality", new[] { new StatModifier(StatKeys.CombatLethality, ModifierKind.Multiply, 2) });
            Stock("res.rations", 100);
            ReconTeam team = Order("rcn.foot", Sector(0)).Mission.Team;
            Until(() => _recon.Underway.Count == 0, 12 * 60, "Contacto con bajas.");
            Assert.AreEqual(2, _recon.TotalDead);
            Assert.AreEqual(2, team.Vacancies);
            Assert.AreEqual(2, team.Fit);
            Assert.AreEqual(1, CountLog("BAJAS: 2 MUERTOS."));
            Assert.AreEqual(ReconResult.Ok, Order("rcn.foot", Sector(1)).Result, "El otro equipo sigue disponible.");
            Run(new RecallReconCommand(2));
            ReconMissionCommand none = Order("rcn.foot", Sector(2));
            Assert.AreEqual(ReconResult.Ok, none.Result, "El segundo equipo vuelve a salir.");
            Assert.AreSame(_recon.Teams[1], none.Mission.Team, "El equipo con dos aptos no sale.");
            Run(new RecallReconCommand(3));
            Minutes(48 * 60);
            Assert.AreEqual(4, team.Fit, "La reserva cubre las vacantes.");
            Assert.AreEqual(1, CountLog("LA RESERVA CUBRE 2 VACANTES"));
        }

        [Test]
        public void ANightListeningPatrolDiscoversAHordeInFormation()
        {
            Bind(GameComposition.CreateGame(TestGames.Config(), null, Safe()));
            Link();
            _unlocks.GrantSilently("unl.night.watch");
            Until(() => _threat.NextHordeDay >= 0, 4 * 1440, "La fase de grupos trae hordas.");
            long eve = (_threat.LinkDay + _threat.NextHordeDay) * 1440L + 18 * 60;
            Minutes(eve - _recon.Now + 1);
            Horde h = _threat.Horde;
            Assert.IsNotNull(h, "La horda se decide a las 1800.");
            Assert.IsFalse(h.Warned);
            long natural = h.WarnAt;
            Assert.Greater(natural, _recon.Now + 60, "Sin reconocimiento el preaviso llega al menos dos horas antes del primer contacto.");
            Stock("res.rations", 50);
            ReconMissionCommand c = Order("rcn.listen", h.Sector);
            Assert.AreEqual(ReconResult.Ok, c.Result, c.Detail);
            Minutes(ReconState.DetectAfter - 2);
            Assert.IsFalse(h.Warned, "La patrulla necesita una hora en posición.");
            Minutes(3);
            Assert.IsTrue(h.Warned, "La Sección de Inteligencia anuncia la horda descubierta.");
            Assert.LessOrEqual(h.WarnAt, _recon.Now);
            Assert.IsTrue(c.Mission.Detected);
            Assert.AreEqual(1, _recon.TotalDetected);
            Assert.AreEqual(1, CountLog(c.Mission.Code + " SOBRE " + h.Sector.Callsign + ": MOVIMIENTO DE GRAN ENTIDAD FRENTE AL SECTOR. HORDA EN FORMACIÓN, " + h.Total + " INFECTADOS"));
            Assert.AreEqual(1, CountLog("HORDA EN APROXIMACIÓN AL SECTOR " + h.Sector.Callsign));
            Minutes(1);
            Assert.AreEqual(1, _recon.TotalForewarned);
            Assert.AreEqual(natural - h.WarnAt, _recon.TotalLeadMinutes, "El preaviso ganado es el adelanto sobre el anuncio sin reconocimiento.");
            Assert.AreEqual(1, CountLog("HORDA SOBRE " + h.Sector.Callsign + ": PREAVISO ADELANTADO"));
        }

        [Test]
        public void CurrentIntelAdvancesTheHordeWarningOverItsSector()
        {
            Bind(GameComposition.CreateGame(TestGames.Config(), null, Safe()));
            Link();
            _unlocks.GrantSilently("unl.fleet.air");
            Until(() => _threat.NextHordeDay >= 0, 4 * 1440, "La fase de grupos trae hordas.");
            long eve = (_threat.LinkDay + _threat.NextHordeDay) * 1440L + 16 * 60;
            Minutes(eve - _recon.Now);
            Stock("res.fuel", 200);
            Stock("res.parts", 5);
            ReconMissionCommand c = Order("rcn.air", null);
            Assert.AreEqual(ReconResult.Ok, c.Result, c.Detail);
            Minutes(61);
            Assert.IsTrue(_recon.Intel.All(i => Math.Abs(i.Quality - 0.5) < 1e-9), "El vuelo observa todo el frente.");
            Assert.AreEqual(1, CountLog("VRC-1 SOBRE TODO EL FRENTE CUMPLIDA: "));
            Until(() => _threat.Horde != null, 120, "La horda se decide a las 1800.");
            Horde h = _threat.Horde;
            double extra = _threat.SectorWarning(h.Sector);
            Assert.Greater(extra, 1.3, "Unas 1,4 h de preaviso con el valor de la información a las 1800.");
            long created = h.Night * 1440L + ThreatState.HordeHour * 60L;
            long plain = Math.Max(created, h.StartAt - (long)Math.Round(_threat.HordeWarning * 60));
            Assert.AreEqual(Math.Max(created, h.StartAt - (long)Math.Round((_threat.HordeWarning + extra) * 60)), h.WarnAt);
            Assert.Less(h.WarnAt, plain, "El preaviso se adelanta.");
            Until(() => h.Warned, 8 * 60, "La horda se anuncia.");
            Minutes(1);
            Assert.AreEqual(1, _recon.TotalForewarned);
            Assert.AreEqual(plain - h.WarnAt, _recon.TotalLeadMinutes);
            Assert.AreEqual(0, _recon.TotalDetected);
            Assert.AreEqual(1, CountLog("POR EL RECONOCIMIENTO DEL SECTOR (VRC-1). RECUENTO DE LA SECCIÓN: " + h.Total + " INFECTADOS"));
        }

        [Test]
        public void ThePlanSendsAPatrolEachTimeTheIntelRunsLow()
        {
            Bind(GameComposition.CreateGame(TestGames.Config(), null, Safe()));
            Link();
            Stock("res.rations", 200);
            FrontSector s = Sector(2);
            Assert.AreEqual(ReconResult.NotPlannable, Run(new ReconPlanCommand(s.Sector.Id, "rcn.air")).Result);
            Assert.AreEqual(ReconResult.Ok, Run(new ReconPlanCommand(s.Sector.Id, "rcn.foot")).Result);
            Assert.AreSame(_recon.Catalog.Recon.Require("rcn.foot"), _recon.IntelOf(s).Plan);
            Until(() => _recon.Underway.Count == 1, 61, "El plan saca la patrulla a la hora en punto.");
            ReconMission first = _recon.Underway[0];
            Assert.IsTrue(first.Auto);
            Assert.AreEqual(0, first.StartAt % 60);
            Assert.AreEqual(1, CountLog("PLAN DE RECONOCIMIENTO: PAP-1 (PATRULLA A PIE) SALE SOBRE " + s.Callsign));
            Minutes(4 * 60);
            Assert.AreEqual(0, _recon.Underway.Count, "Con la información al día no vuelve a salir.");
            Until(() => _recon.Underway.Count == 1, 2 * 1440, "Vuelve a salir cuando la información baja del 30 %.");
            ReconMission second = _recon.Underway[0];
            Assert.IsTrue(second.Auto);
            Assert.Less(_recon.IntelOf(s).Value(second.StartAt, 24), 0.3 + 1e-9);
            Assert.IsTrue(_recon.Catalog.Recon.Require("rcn.foot").Allows((int)(second.StartAt % 1440 / 60)), "Sale dentro de sus horas.");
            Assert.AreEqual(2, _recon.TotalAuto);
            Run(new ReconPlanCommand(s.Sector.Id, string.Empty));
            Assert.IsNull(_recon.IntelOf(s).Plan);
            Assert.AreEqual(1, CountLog("PLAN DE RECONOCIMIENTO SOBRE " + s.Callsign + " RETIRADO."));
        }

        [Test]
        public void RecallBringsThePatrolBackWithPartOfTheIntel()
        {
            Bind(GameComposition.CreateGame(TestGames.Config(), null, Safe()));
            Link();
            Stock("res.rations", 100);
            FrontSector s = Sector(3);
            ReconMission m = Order("rcn.foot", s).Mission;
            Minutes(60);
            RecallReconCommand r = Run(new RecallReconCommand(m.Serial));
            Assert.AreEqual(ReconResult.Ok, r.Result);
            Assert.AreEqual(1, _recon.TotalRecalled);
            Assert.IsNull(m.Team.Mission);
            SectorIntel i = _recon.IntelOf(s);
            double progress = (i.ObservedAt - m.StartAt) / 180.0;
            Assert.AreEqual(0.6 * Math.Max(0.25, progress), i.Quality, 1e-9);
            Assert.AreEqual("ANTIGUA", ReconState.LevelText(_recon.ValueOf(s)));
            Assert.AreEqual(1, CountLog("PAP-1 SOBRE " + s.Callsign + " REPLEGADA POR ORDEN DEL MANDO CON EL 33 % DE LA INFORMACIÓN"));
            Assert.AreEqual(ReconResult.Unknown, Run(new RecallReconCommand(m.Serial)).Result);
        }

        [Test]
        public void TheUpgradeAddsTeamsAndTheDailyReportSumsUpTheFront()
        {
            Bind(GameComposition.CreateGame(TestGames.Config(), null, Safe()));
            Link();
            UpgradeState upgrades = _game.Context.Services.Get<UpgradeState>();
            Stock("res.rations", 300);
            Stock("res.parts", 40);
            Stock("res.fuel", 300);
            Assert.IsTrue(upgrades.Evaluate("upg.front.recon", _eco.Base).CanPurchase);
            Run(new PurchaseUpgradeCommand("upg.front.recon"));
            Minutes(1);
            Assert.AreEqual(3, _recon.Teams.Count);
            Assert.AreEqual(1, CountLog("SE INCORPORA UN EQUIPO A LA SECCIÓN: 3 EQUIPOS DE 4 HOMBRES."));
            Assert.AreEqual(ReconResult.Ok, Order("rcn.foot", Sector(0)).Result);
            ToHour(17);
            Minutes(1);
            Assert.AreEqual(1, CountLog("PARTE DE INTELIGENCIA DE LAS 1700: "));
            string report = string.Empty;
            for (int i = 0; i < _game.Log.Count; i++)
            {
                string m = _game.Log[i].Message;
                if (m != null && m.StartsWith("PARTE DE INTELIGENCIA", StringComparison.Ordinal)) report = m;
            }

            StringAssert.Contains(Sector(0).Callsign + " RECIENTE (PAP-1, ", report);
            StringAssert.Contains(Sector(1).Callsign + " SIN DATOS", report);
            StringAssert.EndsWith("EQUIPOS: 3 DISPONIBLES, 0 EN MISIÓN DE 3; 0 HERIDOS, 0 VACANTES.", report);
        }

        // ---------------------------------------------------------------- Guardado

        [Test]
        public void SaveAndLoadKeepTeamsMissionsIntelPlansAndEffects()
        {
            Bind(GameComposition.CreateGame(TestGames.Config(), null, Safe()));
            Link();
            Stock("res.rations", 200);
            Stock("res.fuel", 200);
            Order("rcn.foot", Sector(0));
            Minutes(200);
            Order("rcn.post", Sector(1));
            Run(new ReconPlanCommand(Sector(4).Sector.Id, "rcn.foot"));
            Minutes(150);
            Assert.AreEqual(1, _recon.Underway.Count(m => m.Definition.Id == "rcn.post"));
            double warning = _game.Context.Modifiers.Apply(Sector(0).WarningStat, 0);
            Assert.Greater(warning, 0);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            GameCatalog catalog = _game.Context.Services.Get<GameCatalog>();
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg, null, catalog), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                TestGames.NoUpkeep(load.Game);
                ReconState copy = load.Game.Context.Services.Get<ReconState>();
                Assert.IsTrue(copy.Active);
                Assert.AreEqual(_recon.Teams.Count, copy.Teams.Count);
                CollectionAssert.AreEqual(_recon.Underway.Select(m => m.Code).ToArray(), copy.Underway.Select(m => m.Code).ToArray());
                ReconMission post = copy.Underway.Single(m => m.Definition.Id == "rcn.post");
                Assert.AreSame(post, post.Team.Mission);
                CollectionAssert.Contains(copy.Teams.ToArray(), post.Team);
                Assert.AreEqual("rcn.foot", copy.Intel[4].Plan.Id);
                Assert.AreEqual(warning, load.Game.Context.Modifiers.Apply(Sector(0).WarningStat, 0), 1e-12, "Los efectos rigen tras la carga.");
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(1440);
                load.Game.Step((_recon.Now - copy.Now) * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Mismas misiones, observaciones y plan tras la carga.");
                Assert.AreEqual(_recon.TotalMissions, copy.TotalMissions);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void ASaveFromBeforeTheSectionOpensItAfresh()
        {
            Bind(GameComposition.CreateGame(TestGames.Config(), null, Safe()));
            Link();
            Stock("res.rations", 100);
            Order("rcn.foot", Sector(0));
            Minutes(200);
            Assert.IsTrue(_game.Context.Modifiers.HasSource("rcn:" + Sector(0).Sector.Id));
            _recon.RestoreState(new JsonObject(), null);
            Assert.IsFalse(_recon.Active);
            Assert.AreEqual(0, _recon.Teams.Count);
            Assert.AreEqual(0, _recon.TotalMissions);
            Assert.IsFalse(_game.Context.Modifiers.HasSource("rcn:" + Sector(0).Sector.Id), "Se retiran los efectos.");
            Minutes(1);
            Assert.IsTrue(_recon.Active, "La sección vuelve a entrar en servicio.");
            Assert.AreEqual(2, _recon.Teams.Count);
        }

        // ---------------------------------------------------------------- Presentación

        [Test]
        public void TheFrontTabShowsTheSectionAndOrdersFromItWithoutTouchingTheGame()
        {
            Bind(GameComposition.CreateGame(TestGames.Config(), null, Safe()));
            Link();
            Stock("res.rations", 100);
            Stock("res.fuel", 0);
            Order("rcn.foot", Sector(1));
            var cc = new CommandCenterModel();
            cc.Tabs.Refresh(_unlocks);
            Assert.IsTrue(cc.Tabs.Select(CommandTab.Front));
            cc.Front.Select(Sector(0).Sector.Id);
            ulong hash = _game.ComputeStateHash();
            cc.RefreshSlow(_game, null, null);
            Assert.AreEqual(hash, _game.ComputeStateHash(), "La pestaña solo lee.");
            ReconPanel p = cc.Front.Recon;
            Assert.IsTrue(p.Visible);
            Assert.AreEqual("SECCIÓN DE RECONOCIMIENTO · 2 EQUIPOS · 1 EN MISIÓN · 1 DISPONIBLE", p.HeaderText);
            StringAssert.StartsWith("LA INFORMACIÓN VALE 24 H · AL MÁXIMO: PREAVISO DE HORDA +3 H, VIGILANCIA +15 %", p.RuleText);
            Assert.AreEqual(6, p.Sectors.Count);
            Assert.IsTrue(p.Sectors[0].Selected);
            Assert.AreEqual("SIN DATOS", p.Sectors[0].LevelText);
            StringAssert.StartsWith("PAP-1 EN CURSO, REGRESO A LAS ", p.Sectors[1].MissionText);
            StringAssert.Contains("EN MISIÓN PAP-1 SOBRE " + Sector(1).Callsign, p.Teams[0]);
            StringAssert.Contains("EN BASE", p.Teams[1]);
            CollectionAssert.AreEqual(new[] { "rcn.foot", "rcn.motor", "rcn.post" }, p.Choices.Select(c => c.Id).ToArray(), "Solo las misiones autorizadas.");
            Assert.IsFalse(p.Choices[1].CanOrder, "Sin combustible no sale la motorizada.");
            StringAssert.StartsWith("BASE CENTRAL NO CUBRE EL COSTE: 0 DE 20 L DE ", p.Choices[1].Reason);
            ReconChoiceRow foot = p.Choices[0];
            Assert.AreEqual("PATRULLA A PIE (PAP)", foot.Label);
            Assert.AreEqual("3 H · 6 U RACIONES · CALIDAD 60 % · SIN RIESGO PARA LOS HOMBRES", foot.TermsText);
            Assert.IsTrue(foot.CanOrder, foot.Reason);
            Assert.IsTrue(foot.Plannable);
            Assert.AreEqual(1, p.Missions.Count);
            StringAssert.StartsWith("PAP-1 SOBRE " + Sector(1).Callsign + " · EQUIPO 1 · 4 HOMBRES", p.Missions[0].Title);
            StringAssert.Contains("SIN CONTACTOS", p.Missions[0].StatusText);

            Assert.IsNotNull(ReconPanel.Order(_game, p, foot));
            _game.Step(1);
            Assert.AreEqual(2, _recon.Underway.Count);
            Assert.IsNotNull(ReconPanel.TogglePlan(_game, p, foot));
            _game.Step(1);
            Assert.IsNotNull(_recon.IntelOf(Sector(0)).Plan);
            cc.RefreshSlow(_game, null, null);
            Assert.AreEqual("SECCIÓN DE RECONOCIMIENTO · 2 EQUIPOS · 2 EN MISIÓN · 0 DISPONIBLES", p.HeaderText);
            Assert.IsFalse(p.Choices[0].CanOrder);
            Assert.AreEqual("SECTOR " + Sector(0).Callsign + " CUBIERTO POR PAP-2", p.Choices[0].Reason);
            Assert.IsTrue(p.Choices[0].IsPlan);
            Assert.AreEqual("PLAN: PATRULLA A PIE", p.Sectors[0].PlanText);
            Assert.IsNotNull(ReconPanel.TogglePlan(_game, p, p.Choices[0]));
            _game.Step(1);
            Assert.IsNull(_recon.IntelOf(Sector(0)).Plan, "Pulsado de nuevo, el plan se retira.");
            Assert.IsNotNull(ReconPanel.Recall(_game, p, p.Missions[1]));
            _game.Step(1);
            Assert.AreEqual(1, _recon.Underway.Count);
            Minutes(200);
            cc.RefreshSlow(_game, null, null);
            Assert.AreEqual("AL DÍA", p.Sectors[1].LevelText);
            StringAssert.StartsWith("PAP-1 · ", p.Sectors[1].DetailText);
            Assert.AreEqual("PREAVISO DE HORDA +1.8 H · VIGILANCIA +9 %", p.Sectors[1].EffectText);
            StringAssert.StartsWith("MISIONES 2 · CUMPLIDAS 1 · REPLEGADAS 1 · CONTACTOS 0", p.TotalsText);
            Assert.Greater(p.Journal.Count, 0);
        }
    }
}
