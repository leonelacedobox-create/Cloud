using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Recon;
using Retaguardia.Combat.Threat;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Systems;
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
            CollectionAssert.AreEqual(new[] { "PAP", "PMO", "PNE", "OBA", "VRA" }, c.ReconMissions.Select(m => m.Abbr).ToArray());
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
            Assert.AreEqual(1, CountLog("VRA-1 SOBRE TODO EL FRENTE CUMPLIDA: "));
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
            Assert.AreEqual(1, CountLog("POR EL RECONOCIMIENTO DEL SECTOR (VRA-1). RECUENTO DE LA SECCIÓN: " + h.Total + " INFECTADOS"));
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

        /// <summary>Catálogo con patrullas a pie largas que siempre tienen contacto, con heridos y muertos.</summary>
        private static GameCatalog Bloody() => GameCatalog.Load(Source(e => Entry(e, "rcn.foot").Set("risk", 1.0).Set("hours", 9)
            .Set("woundsMin", 1).Set("woundsMax", 2).Set("lethality", 0.5)));

        /// <summary>
        /// El reconocimiento (0.0.92: compuesto en un búfer, con sus filas reutilizadas) dice lo que decía la concatenación de
        /// antes, con el sector seleccionado, otro y ninguno: equipos en base, en misión, con heridos, vacantes y sin hombres;
        /// la información en cada escalón, con su efecto y su plan; cada motivo por el que una misión no sale; misiones con y
        /// sin equipo, con contactos y del plan; el diario y los totales. Lo que dice lo mismo conserva su cadena.
        /// </summary>
        [Test]
        public void TheReconPanelComposesWhatItShowedAndKeepsTheStringsThatSayTheSame()
        {
            Bind(GameComposition.CreateGame(TestGames.Config(), null, Bloody()));
            var seen = new HashSet<string>();
            var checks = new[] { new ReconPanelCheck(seen), new ReconPanelCheck(seen), new ReconPanelCheck(seen) };
            void Look(string where)
            {
                FrontSector[] picks = { _perimeter.Sectors.Count > 0 ? Sector(0) : null, _perimeter.Sectors.Count > 2 ? Sector(2) : null, null };
                for (int k = 0; k < checks.Length; k++) checks[k].Check(_game, picks[k], where + " [" + k + "]");
            }

            Look("sin enlace");
            Link();
            Stock("res.rations", 100);
            Stock("res.fuel", 0);
            Stock("res.parts", 10);
            Look("en servicio");
            _unlocks.GrantSilently("unl.night.watch");
            _unlocks.GrantSilently("unl.fleet.air");
            Minutes(1);
            Look("con escucha y vuelo");
            ToHour(8);
            Look("de día");
            Order("rcn.foot", Sector(0));
            Look("patrulla a pie");
            // Lo que la partida cambia con su revisión (bajas, contactos, hordas, preaviso), cambiado a mano.
            ReconMission first = _recon.Underway[0];
            MethodInfo touch = typeof(ReconState).GetMethod("Touch", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(touch);
            int men = Swap(first, "Men", 1), contacts = Swap(first, "Contacts", 3);
            bool detected = Swap(first, "Detected", true);
            long lead = Swap(_recon, "TotalLeadMinutes", 95L);
            touch.Invoke(_recon, null);
            Look("un hombre, tres contactos, horda descubierta, preaviso de hora y media");
            Swap(_recon, "TotalLeadMinutes", 40L);
            touch.Invoke(_recon, null);
            Look("preaviso de minutos");
            Swap(_recon, "TotalLeadMinutes", lead);
            Swap(first, "Men", men);
            Swap(first, "Contacts", contacts);
            Swap(first, "Detected", detected);
            touch.Invoke(_recon, null);
            Stock("res.fuel", 300);
            Order("rcn.post", Sector(1));
            Look("dos equipos fuera");
            Order("rcn.air", null);
            Look("vuelo");
            Run(new ReconPlanCommand(Sector(2).Sector.Id, "rcn.foot"));
            _game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, 6) });
            for (int hour = 0; hour < 72; hour++)
            {
                for (int q = 0; q < 2; q++)
                {
                    Minutes(30);
                    Look("hora " + hour + (q == 0 ? "" : " y media"));
                }

                if (hour % 7 == 3 && _recon.FreeTeams > 0) Order("rcn.foot", Sector(hour % _perimeter.Sectors.Count));
                if (hour % 11 == 5 && _recon.FreeTeams > 0) Order("rcn.listen", Sector((hour + 1) % _perimeter.Sectors.Count));
                if (hour % 13 == 8 && _recon.Underway.Count > 0) Run(new RecallReconCommand(_recon.Underway[0].Serial));
                Stock("res.rations", hour % 9 == 4 ? 2 : 100);
            }

            // Con la campaña cerrada, lo que podría salir dice por qué no sale (la pausa es una cadencia, no la detiene).
            Bind(GameComposition.CreateGame(TestGames.Config(), null, Bloody()));
            Link();
            Stock("res.rations", 100);
            ToHour(8);
            _game.Shutdown();
            foreach (ReconPanelCheck c in checks) c.Forget(); // otra partida: otros sectores, aunque se llamen igual
            Look("campaña cerrada");

            string[] required =
            {
                "oculto", "un disponible", "disponibles", "equipo en base", "equipo en misión", "equipo sin hombres", "un herido", "heridos", "una vacante", "vacantes",
                "información SIN DATOS", "información AL DÍA", "información RECIENTE", "información ANTIGUA", "información CAÍDO", "efecto", "sector con misión", "plan",
                "sale", "campaña detenida", "motivo Cooldown", "motivo Covered", "motivo Fallen", "motivo Insufficient", "motivo NoTeam", "motivo OutOfWindow",
                "nota All", "nota Sector", "nota Wide", "nota Sector que descubre", "nota Sector que descubre continua", "un hombre", "hombres", "sin equipo",
                "misión del plan", "sin contactos", "un contacto", "contactos", "horda descubierta", "quedan horas", "quedan horas y minutos", "quedan minutos",
                "diario", "sin muertos", "un muerto", "muertos", "sin preaviso", "preaviso en horas", "preaviso en minutos",
            };
            foreach (string r in required) Assert.IsTrue(seen.Contains(r), "Sin pasar por «" + r + "»: " + string.Join(", ", seen.OrderBy(x => x)));
            int kept = checks.Sum(c => c.Kept), changed = checks.Sum(c => c.Changed), held = checks.Sum(c => c.Held), n = checks.Sum(c => c.Checks);
            string counts = " (" + n + " comprobaciones, " + kept + " conservadas, " + changed + " cambiadas, " + held + " iguales)";
            Assert.Greater(n, 400, counts);
            Assert.Greater(kept, 15000, "Lo que dice lo mismo conserva su cadena" + counts);
            Assert.Greater(changed, 1000, counts);
            Assert.Greater(held, 30000, counts);
        }

        /// <summary>Cambia una propiedad de solo lectura pública (con su asignación interna) y devuelve lo que tenía.</summary>
        private static T Swap<T>(object o, string name, T value)
        {
            PropertyInfo prop = o.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
            Assert.IsNotNull(prop, name);
            var old = (T)prop.GetValue(o);
            prop.SetValue(o, value);
            return old;
        }

        /// <summary>
        /// Recompuesto sin que cambie lo que dice (0.0.92), el reconocimiento no asigna más que los motivos que compone la
        /// comprobación de cada misión (la que dice por qué no sale), y sus textos siguen siendo las mismas cadenas.
        /// </summary>
        [Test]
        public void TheReconPanelRecomposesWithoutAllocatingWhenWhatItSaysHoldsStill()
        {
            Bind(GameComposition.CreateGame(TestGames.Config(), null, Bloody()));
            var check = new ReconPanelCheck(new HashSet<string>());
            ReconPanel p = check.Panel;
            var unlocks = (IUnlockQuery)_unlocks;
            int measured = 0;
            void Hold(string where, FrontSector selected)
            {
                check.Refresh(_game, selected);
                Dictionary<string, string> before = PanelTexts.Of(p);
                long now = ThreatState.MinuteOf(_game.CurrentTime);

                // Lo que asignan las comprobaciones que hace el panel, una por misión que muestra.
                void Checks()
                {
                    for (int i = 0; i < _recon.Missions.Count; i++)
                    {
                        ReconDefinition d = _recon.Missions[i];
                        bool front = d.Coverage == ReconCoverage.All;
                        if (!front && selected == null) continue;
                        if (d.Unlock.Length > 0 && !unlocks.IsUnlocked(d.Unlock)) continue;
                        _recon.Check(d, front ? null : selected, unlocks, now, out string _, out ReconTeam _);
                    }
                }

                Checks();
                long start = GC.GetAllocatedBytesForCurrentThread();
                Checks();
                long allowed = GC.GetAllocatedBytesForCurrentThread() - start;
                long bytes = 0;
                for (int i = 0; i < 200; i++)
                {
                    start = GC.GetAllocatedBytesForCurrentThread();
                    check.Reset();
                    check.Refresh(_game, selected);
                    bytes += GC.GetAllocatedBytesForCurrentThread() - start;
                }

                Dictionary<string, string> after = PanelTexts.Of(p);
                Assert.AreEqual(before.Count, after.Count, where);
                foreach (KeyValuePair<string, string> kv in before) Assert.AreSame(kv.Value, after[kv.Key], where + " " + kv.Key);
                Assert.LessOrEqual(bytes, 200 * allowed + 64, where + ": " + bytes + " B en 200 recomposiciones; las comprobaciones, " + allowed + " B cada vez.");
                measured++;
            }

            Link();
            Stock("res.rations", 100);
            Stock("res.fuel", 0);
            Hold("en servicio", Sector(0));
            Hold("sin sector", null);
            _unlocks.GrantSilently("unl.night.watch");
            _unlocks.GrantSilently("unl.fleet.air");
            ToHour(8);
            Stock("res.fuel", 300);
            Order("rcn.foot", Sector(0));
            Hold("patrulla a pie", Sector(0));
            Hold("patrulla a pie, otro sector", Sector(1));
            Order("rcn.post", Sector(1));
            Run(new ReconPlanCommand(Sector(2).Sector.Id, "rcn.foot"));
            _game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, 6) });
            for (int hour = 0; hour < 30; hour++)
            {
                Minutes(60);
                Hold("hora " + hour, Sector(hour % 3));
            }

            Assert.AreEqual(34, measured);
        }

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

    /// <summary>
    /// El reconocimiento frente a uno recién creado y a la concatenación de siempre (0.0.92): cada texto dice lo mismo, lo
    /// que no cambia es la misma cadena y, recompuesto sin que pase nada, devuelve las mismas.
    /// </summary>
    internal sealed class ReconPanelCheck
    {
        private static readonly MethodInfo RefreshMethod = typeof(ReconPanel).GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic);
        private Dictionary<string, string> _last;
        public int Checks;
        public int Kept;
        public int Changed;
        public int Held;
        public readonly HashSet<string> Seen;
        public readonly ReconPanel Panel = new ReconPanel();
        public readonly Action<GameManager, FrontSector> Refresh;

        /// <summary>Olvida la firma del panel: el siguiente refresco recompone.</summary>
        public readonly Action Reset;

        public ReconPanelCheck(HashSet<string> seen)
        {
            Seen = seen;
            Refresh = RefreshOf(Panel);
            object gate = typeof(ReconPanel).GetField("_gate", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(Panel);
            Reset = (Action)Delegate.CreateDelegate(typeof(Action), gate, gate.GetType().GetMethod("Reset"));
        }

        public static Action<GameManager, FrontSector> RefreshOf(ReconPanel panel)
        {
            Assert.IsNotNull(RefreshMethod);
            return (Action<GameManager, FrontSector>)Delegate.CreateDelegate(typeof(Action<GameManager, FrontSector>), panel, RefreshMethod);
        }

        /// <summary>Olvida los textos del refresco anterior (al pasar a otra partida).</summary>
        public void Forget() => _last = null;

        public void Check(GameManager game, FrontSector selected, string where)
        {
            ReconPanel p = Panel;
            Refresh(game, selected);
            Dictionary<string, string> now = PanelTexts.Of(p);
            var fresh = new ReconPanel();
            RefreshOf(fresh)(game, selected);
            PanelTexts.AreEqual(PanelTexts.Of(fresh), now, where + " (recién creado) ");
            Assert.AreEqual(fresh.Visible, p.Visible, where);
            for (int i = 0; i < fresh.Choices.Count; i++)
            {
                ReconChoiceRow a = fresh.Choices[i], b = p.Choices[i];
                Assert.AreEqual(a.Front + "|" + a.CanOrder + "|" + a.Plannable + "|" + a.IsPlan, b.Front + "|" + b.CanOrder + "|" + b.Plannable + "|" + b.IsPlan, where + " opción " + a.Id);
            }

            for (int i = 0; i < fresh.Missions.Count; i++)
            {
                ReconMissionRow a = fresh.Missions[i], b = p.Missions[i];
                Assert.AreEqual(a.Serial + "|" + a.Progress + "|" + a.Auto + "|" + a.CanRecall, b.Serial + "|" + b.Progress + "|" + b.Auto + "|" + b.CanRecall, where + " misión " + a.Code);
            }

            AsBefore(game, selected, where);
            PanelTexts.Kept(_last, now, where + " ", ref Kept, ref Changed);
            _last = now;
            Checks++;

            // Recompuesto sin que pase nada, devuelve las mismas cadenas.
            Reset();
            Refresh(game, selected);
            foreach (KeyValuePair<string, string> kv in PanelTexts.Of(p))
            {
                Assert.AreSame(now[kv.Key], kv.Value, where + " (otra vez) " + kv.Key);
                Held++;
            }
        }

        // ---------------------------------------------------------------- Los textos de antes (0.0.62–0.0.90), tal cual

        private static long Min(IReadOnlyList<long> list)
        {
            long m = long.MaxValue;
            for (int i = 0; i < list.Count; i++) if (list[i] < m) m = list[i];
            return m == long.MaxValue ? 0 : m;
        }

        private static string Note(ReconDefinition d, FrontSector s)
        {
            var sb = new StringBuilder();
            if (d.Coverage == ReconCoverage.All) sb.Append("TODO EL FRENTE");
            else
            {
                sb.Append("SOBRE ").Append(s != null ? s.Callsign : "EL SECTOR");
                if (d.Coverage == ReconCoverage.Wide) sb.Append(" Y SUS VECINOS (").Append(ReconState.Percent(d.Spill)).Append(" DE LA CALIDAD)");
            }

            if (d.WindowText.Length > 0) sb.Append(" · ").Append(d.WindowText);
            if (d.Detect) sb.Append(" · DESCUBRE HORDAS EN FORMACIÓN TRAS ").Append(ReconState.Span(ReconState.DetectAfter)).Append(" EN POSICIÓN");
            if (d.Continuous) sb.Append(" · NOVEDADES CADA HORA");
            return sb.ToString();
        }

        private void AsBefore(GameManager game, FrontSector selected, string where)
        {
            ReconPanel p = Panel;
            ReconState state;
            if (game == null || !game.Context.Services.TryGet(out state) || !state.Configured || !state.Active)
            {
                Assert.IsFalse(p.Visible, where);
                Assert.AreEqual(0, p.Sectors.Count + p.Choices.Count + p.Missions.Count + p.Teams.Count + p.Journal.Count, where);
                Seen.Add("oculto");
                return;
            }

            Assert.IsTrue(p.Visible, where);
            bool running = game.State == GameState.Running;
            long now = ThreatState.MinuteOf(game.CurrentTime);
            ReconDefinition sec = state.Section;
            Assert.AreEqual(ReconState.Callsign + " · " + state.Teams.Count + (state.Teams.Count == 1 ? " EQUIPO" : " EQUIPOS") + " · " + state.TeamsOut + " EN MISIÓN · " + state.FreeTeams
                            + (state.FreeTeams == 1 ? " DISPONIBLE" : " DISPONIBLES"), p.HeaderText, where + " · cabecera");
            Seen.Add(state.FreeTeams == 1 ? "un disponible" : "disponibles");
            Assert.AreEqual("LA INFORMACIÓN VALE " + sec.Validity + " H · AL MÁXIMO: PREAVISO DE HORDA +" + ReconState.Number(sec.HordeHours) + " H, VIGILANCIA +" + ReconState.Percent(sec.Watch)
                            + " · EL PLAN SALE POR DEBAJO DEL " + ReconState.Percent(sec.AutoBelow), p.RuleText, where + " · regla");

            Assert.AreEqual(state.Teams.Count, p.Teams.Count, where + " · equipos");
            for (int i = 0; i < state.Teams.Count; i++)
            {
                ReconTeam t = state.Teams[i];
                var sb = new StringBuilder(t.Name).Append(" · ").Append(t.Fit).Append(" DE ").Append(t.Men).Append(" APTOS · ");
                if (t.Mission != null) sb.Append("EN MISIÓN ").Append(t.Mission.Code).Append(" SOBRE ").Append(t.Mission.Target);
                else if (t.Fit < state.Section.MinMen) sb.Append("SIN HOMBRES PARA SALIR");
                else sb.Append("EN BASE");
                if (t.Wounded > 0) sb.Append(" · ").Append(t.Wounded).Append(t.Wounded == 1 ? " HERIDO, ALTA " : " HERIDOS, PRIMERA ALTA ").Append(ReconState.When(Min(t.WoundedUntil)));
                if (t.Vacancies > 0) sb.Append(" · ").Append(t.Vacancies).Append(t.Vacancies == 1 ? " VACANTE, RELEVO " : " VACANTES, PRIMER RELEVO ").Append(ReconState.When(Min(t.VacantUntil)));
                Assert.AreEqual(sb.ToString(), p.Teams[i], where + " · equipo " + i);
                Seen.Add(t.Mission != null ? "equipo en misión" : t.Fit < state.Section.MinMen ? "equipo sin hombres" : "equipo en base");
                if (t.Wounded > 0) Seen.Add(t.Wounded == 1 ? "un herido" : "heridos");
                if (t.Vacancies > 0) Seen.Add(t.Vacancies == 1 ? "una vacante" : "vacantes");
            }

            Assert.AreEqual(state.Intel.Count, p.Sectors.Count, where + " · sectores");
            for (int i = 0; i < state.Intel.Count; i++)
            {
                SectorIntel x = state.Intel[i];
                ReconSectorRow r = p.Sectors[i];
                FrontSector s = x.Sector;
                double v = x.Value(now, state.Section.Validity);
                string w = where + " · sector " + s.Callsign;
                Assert.AreEqual(s.Sector.Id, r.Id, w);
                Assert.AreEqual(s.Callsign, r.Callsign, w);
                Assert.AreEqual(s.Fallen ? "CAÍDO" : ReconState.LevelText(v), r.LevelText, w);
                Assert.AreEqual(v > 1e-9 && !s.Fallen ? x.By + " · " + ReconState.Rate(x.Contacts) + " CONTACTOS/H DE NOCHE · " + state.UntilText(x) : string.Empty, r.DetailText, w + " · detalle");
                Assert.AreEqual(x.Applied > 1e-9 ? "PREAVISO DE HORDA +" + (x.Applied * state.Section.HordeHours).ToString("0.0", CultureInfo.InvariantCulture) + " H · VIGILANCIA +"
                                + ReconState.Percent(x.Applied * state.Section.Watch) : string.Empty, r.EffectText, w + " · efecto");
                ReconMission m = state.On(s);
                Assert.AreEqual(m != null ? m.Code + " EN CURSO, REGRESO A LAS " + ThreatState.Clock(m.EndAt) : string.Empty, r.MissionText, w + " · misión");
                Assert.AreEqual(x.Plan != null ? "PLAN: " + x.Plan.Name : string.Empty, r.PlanText, w + " · plan");
                Assert.AreEqual(selected != null && s == selected, r.Selected, w);
                Seen.Add("información " + r.LevelText);
                if (r.EffectText.Length > 0) Seen.Add("efecto");
                if (m != null) Seen.Add("sector con misión");
                if (x.Plan != null) Seen.Add("plan");
            }

            Assert.AreEqual(selected != null ? selected.Sector.Id : string.Empty, p.SelectedId, where);
            Assert.AreEqual(selected != null ? selected.Callsign : string.Empty, p.SelectedCallsign, where);

            game.Context.Services.TryGet(out IUnlockQuery unlocks);
            SectorIntel intel = state.IntelOf(selected);
            int n = 0;
            for (int i = 0; i < state.Missions.Count; i++)
            {
                ReconDefinition d = state.Missions[i];
                bool front = d.Coverage == ReconCoverage.All;
                if (!front && selected == null) continue;
                if (d.Unlock.Length > 0 && (unlocks == null || !unlocks.IsUnlocked(d.Unlock))) continue;
                ReconResult res = state.Check(d, front ? null : selected, unlocks, now, out string detail, out ReconTeam _);
                Assert.Less(n, p.Choices.Count, where + " · opciones");
                ReconChoiceRow row = p.Choices[n++];
                string w = where + " · opción " + d.Id;
                Assert.AreEqual(d.Id, row.Id, w);
                Assert.AreEqual(d.Name + " (" + d.Abbr + ")", row.Label, w);
                Assert.AreEqual(ReconPanel.Terms(state, d), row.TermsText, w);
                Assert.AreEqual(Note(d, front ? null : selected), row.NoteText, w + " · nota");
                Assert.AreEqual(front, row.Front, w);
                Assert.AreEqual(running && res == ReconResult.Ok, row.CanOrder, w);
                Assert.AreEqual(res == ReconResult.Ok ? (running ? string.Empty : "CAMPAÑA DETENIDA") : detail, row.Reason, w + " · motivo");
                Assert.AreEqual(!front && ReconState.Plannable(d), row.Plannable, w);
                Assert.AreEqual(!front && intel != null && intel.Plan == d, row.IsPlan, w);
                Assert.AreEqual(d.Description, row.Description, w);
                Seen.Add(res == ReconResult.Ok ? (running ? "sale" : "campaña detenida") : "motivo " + res);
                Seen.Add("nota " + d.Coverage + (d.Detect ? " que descubre" : string.Empty) + (d.Continuous ? " continua" : string.Empty));
            }

            Assert.AreEqual(n, p.Choices.Count, where + " · opciones");
            Assert.AreEqual(state.Underway.Count, p.Missions.Count, where + " · misiones");
            for (int i = 0; i < state.Underway.Count; i++)
            {
                ReconMission m = state.Underway[i];
                var title = new StringBuilder(m.Code).Append(" SOBRE ").Append(m.Target);
                if (m.Team != null) title.Append(" · ").Append(m.Team.Name).Append(" · ").Append(ReconState.Men(m.Men));
                if (m.Auto) title.Append(" · PLAN");
                var status = new StringBuilder("REGRESO A LAS ").Append(ThreatState.Clock(m.EndAt)).Append(" · QUEDAN ").Append(ReconState.Span(Math.Max(0, m.EndAt - now)));
                status.Append(m.Contacts == 0 ? " · SIN CONTACTOS" : " · " + m.Contacts + (m.Contacts == 1 ? " CONTACTO" : " CONTACTOS"));
                if (m.Detected) status.Append(" · HORDA DESCUBIERTA");
                ReconMissionRow row = p.Missions[i];
                Assert.AreEqual(title.ToString(), row.Title, where + " · misión " + m.Code);
                Assert.AreEqual(status.ToString(), row.StatusText, where + " · misión " + m.Code);
                Assert.AreEqual(m.Serial, row.Serial, where);
                Assert.AreEqual(m.Code, row.Code, where);
                Seen.Add(m.Team != null ? (m.Men == 1 ? "un hombre" : "hombres") : "sin equipo");
                if (m.Auto) Seen.Add("misión del plan");
                Seen.Add(m.Contacts == 0 ? "sin contactos" : m.Contacts == 1 ? "un contacto" : "contactos");
                if (m.Detected) Seen.Add("horda descubierta");
                long left = Math.Max(0, m.EndAt - now);
                Seen.Add(left >= 60 ? (left % 60 > 0 ? "quedan horas y minutos" : "quedan horas") : "quedan minutos");
            }

            int lines = Math.Min(state.Journal.Count, ReconPanel.JournalLines);
            Assert.AreEqual(lines, p.Journal.Count, where + " · diario");
            for (int i = 0; i < lines; i++) Assert.AreEqual(ThreatState.Clock(state.Journal[i].Minute) + " " + state.Journal[i].Text, p.Journal[i], where + " · diario " + i);
            if (lines > 0) Seen.Add("diario");
            int dead = state.TotalDead, wounded = state.TotalWounded;
            Assert.AreEqual("MISIONES " + state.TotalMissions + " · CUMPLIDAS " + state.TotalCompleted + " · REPLEGADAS " + (state.TotalWithdrawn + state.TotalRecalled) + " · CONTACTOS "
                            + state.TotalContacts + " · BAJAS " + dead + (dead == 1 ? " MUERTO, " : " MUERTOS, ") + wounded + (wounded == 1 ? " HERIDO" : " HERIDOS") + " · HORDAS DESCUBIERTAS "
                            + state.TotalDetected + " · PREAVISO GANADO " + ReconState.Span(state.TotalLeadMinutes), p.TotalsText, where + " · totales");
            Seen.Add(dead == 1 ? "un muerto" : dead > 1 ? "muertos" : "sin muertos");
            Seen.Add(state.TotalLeadMinutes >= 60 ? "preaviso en horas" : state.TotalLeadMinutes > 0 ? "preaviso en minutos" : "sin preaviso");
        }
    }
}
