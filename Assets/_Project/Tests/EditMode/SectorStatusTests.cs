using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Combat;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.46: índice de integridad, estado de sector (verde, ámbar, rojo, caído), control del interior y caída del sector.</summary>
    public sealed class SectorStatusTests
    {
        private const string Pn = "sec.north_bridge";

        private GameManager _game;
        private PerimeterState _perimeter;
        private SectorIntegrityState _integrity;
        private OutpostState _outposts;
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
            Until(() => _integrity.Active && _outposts.Initialized && _outposts.CombatSeeded, 5, "Enlace, puestos dotados e integridad en seguimiento.");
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

        private void Threat(double factor) => _game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, factor) });

        private FrontSector Sector(string id) => _perimeter.Find(id);

        private SectorIntegrity Of(string id) => _integrity.Of(Sector(id));

        private LogEntry Latest(string text) => _game.Log.FindLatestContaining(text);

        /// <summary>Infiltraciones directas hasta dejar el interior sin control; la caída llega en el minuto siguiente.</summary>
        private void Overwhelm(string id)
        {
            FrontSector f = Sector(id);
            for (int i = 0; i < 20 && Of(id).Control > 1e-9; i++) _integrity.Breach(f, 200);
            Assert.AreEqual(0, Of(id).Control, 1e-9);
            Until(() => Of(id).Fallen, 2, "El sector cae con el control del interior a cero.");
        }

        private double StockTotal(Outpost o)
        {
            double total = 0;
            for (int i = 0; i < _catalog.Items.Count; i++) total += o.Stock.Get(new ItemId(i));
            return total;
        }

        private static string Rejects(string document, Action<JsonArray> change)
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject doc = JsonReader.ParseObject(src.Get(document));
            change(doc.GetArray("entries"));
            src.Set(document, JsonWriter.Write(doc));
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
        public void CatalogWeighsFiveFactorsAndOrdersTheFourStates()
        {
            Assert.AreEqual(5, _catalog.IntegrityFactors.Count);
            Assert.AreEqual(1, _catalog.IntegrityFactors.Sum(f => f.Weight), 1e-9);
            CollectionAssert.AreEquivalent(Enum.GetValues(typeof(IntegrityFactor)).Cast<IntegrityFactor>().ToArray(), _catalog.IntegrityFactors.Select(f => f.Factor).ToArray());
            SectorStatusDefinition green = _catalog.StatusOf(SectorStatus.Green), amber = _catalog.StatusOf(SectorStatus.Amber), red = _catalog.StatusOf(SectorStatus.Red);
            SectorStatusDefinition fallen = _catalog.StatusOf(SectorStatus.Fallen);
            Assert.AreEqual("VERDE", green.Name);
            Assert.AreEqual("CAÍDO", fallen.Name);
            Assert.Greater(green.Floor, amber.Floor);
            Assert.Greater(green.ControlPerHour, red.ControlPerHour);
            Assert.Less(green.BreachLoss, red.BreachLoss);
            Assert.Less(red.BreachCap, SectorIntegrityState.FullControl, "Ninguna infiltración sola tumba un sector con el control completo.");
            Assert.GreaterOrEqual(fallen.Precedence, (int)Precedence.Immediate);

            StringAssert.Contains("los suelos del índice", Rejects(CatalogDocuments.SectorStatus, e => Entry(e, "sts.amber").Set("floor", 0.8)));
            StringAssert.Contains("suman", Rejects(CatalogDocuments.Integrity, e => Entry(e, "int.solidity").Set("weight", 0.5)));
            StringAssert.Contains("tope por infiltración", Rejects(CatalogDocuments.SectorStatus, e => Entry(e, "sts.green").Set("breachCap", 40)));
        }

        // ---------------------------------------------------------------- Índice y estado

        [Test]
        public void TheLinkTracksEverySectorWithFullControlAndItsIndex()
        {
            Threat(0);
            Assert.IsFalse(_integrity.Active);
            Link();
            Assert.AreEqual(_perimeter.Sectors.Count, _integrity.Sectors.Count);
            StringAssert.StartsWith("INTEGRIDAD DE LOS SECTORES EN SEGUIMIENTO: ", Latest("INTEGRIDAD DE LOS SECTORES EN SEGUIMIENTO").Message);
            Minutes(2);
            foreach (SectorIntegrity s in _integrity.Sectors)
            {
                Assert.AreEqual(SectorIntegrityState.FullControl, s.Control, 1e-9, s.Callsign);
                double index = _catalog.IntegrityFactors.Sum(f => f.Weight * s.FactorOf(f.Factor));
                Assert.AreEqual(index, s.Index, 1e-9, "Índice = suma ponderada de los factores (" + s.Callsign + ").");
                Assert.AreEqual(s.Status, s.Front.Status);
                Assert.Greater(s.PlannedMen, 0);
                Assert.Greater(s.FactorOf(IntegrityFactor.Ammunition), 0.95, "Dotaciones casi completas al enlace.");
            }

            Assert.AreEqual(_integrity.Sectors.Count, _integrity.CountOf(SectorStatus.Green) + _integrity.CountOf(SectorStatus.Amber) + _integrity.CountOf(SectorStatus.Red));
            StringAssert.StartsWith("ESTADO DE LOS SECTORES: PN ", _integrity.SitrepClause());
        }

        [Test]
        public void TheStateNeedsTheMarginToReturnToABetterOne()
        {
            Assert.AreEqual(SectorStatus.Amber, _integrity.StatusFor(0.69, SectorStatus.Green));
            Assert.AreEqual(SectorStatus.Green, _integrity.StatusFor(0.70, SectorStatus.Green));
            Assert.AreEqual(SectorStatus.Amber, _integrity.StatusFor(0.72, SectorStatus.Amber), "Sin el margen no vuelve al verde.");
            Assert.AreEqual(SectorStatus.Green, _integrity.StatusFor(0.75, SectorStatus.Amber));
            Assert.AreEqual(SectorStatus.Red, _integrity.StatusFor(0.44, SectorStatus.Amber));
            Assert.AreEqual(SectorStatus.Red, _integrity.StatusFor(0.49, SectorStatus.Red));
            Assert.AreEqual(SectorStatus.Amber, _integrity.StatusFor(0.50, SectorStatus.Red));
            Assert.AreEqual(SectorStatus.Red, _integrity.StatusFor(0.2, SectorStatus.Green), "Una caída brusca baja dos estados de golpe.");
            Assert.AreEqual(SectorStatus.Green, _integrity.StatusFor(0.9, SectorStatus.Red));
            Assert.AreEqual(SectorStatus.Fallen, _integrity.StatusFor(1, SectorStatus.Fallen), "Un sector caído no vuelve por el índice.");
            Assert.AreEqual(SectorStatus.Green, _integrity.StatusOf(0.72), "Al enlace, sin historia, rige el suelo.");
            Assert.AreEqual(SectorStatus.Amber, _integrity.StatusOf(0.69));
            Assert.AreEqual(SectorStatus.Red, _integrity.StatusOf(0.3));
        }

        [Test]
        public void AnUnmannedSectorTurnsRedNamesTheLimitingFactorAndLosesControlByTheHour()
        {
            Threat(0);
            Link();
            Minutes(1);
            foreach (Squad q in Sector(Pn).Squads.ToArray()) Assert.AreEqual(GarrisonResult.Done, Run(new WithdrawSquadCommand(q.Id)).Result);
            Until(() => Of(Pn).Status == SectorStatus.Red, 3, "Sin nadie en posición el índice pierde dotación y munición.");
            SectorIntegrity s = Of(Pn);
            Assert.AreEqual(0, s.FactorOf(IntegrityFactor.Manning), 1e-9);
            Assert.AreEqual(0, s.FactorOf(IntegrityFactor.Ammunition), 1e-9);
            IntegrityFactorDefinition limiting = _catalog.IntegrityFactors.First(d => d.Factor == s.Limiting);
            double gap = limiting.Weight * (1 - s.FactorOf(limiting.Factor));
            Assert.IsTrue(_catalog.IntegrityFactors.All(d => d.Weight * (1 - s.FactorOf(d.Factor)) <= gap + 1e-12), "El limitante es el factor que más resta.");
            Assert.AreEqual("DOTACIÓN EN POSICIÓN 0 DE " + s.PlannedMen + " HOMBRES", SectorIntegritySystem.FactorText(_catalog.IntegrityFactors.First(d => d.Factor == IntegrityFactor.Manning), s));
            LogEntry change = Latest("PN: ESTADO ROJO");
            Assert.IsNotNull(change);
            StringAssert.Contains(". LIMITA: ", change.Message);
            StringAssert.Contains("CADA INFECTADO INFILTRADO CUESTA", change.Message);
            Assert.GreaterOrEqual((int)change.Precedence, (int)Precedence.Priority);
            Assert.GreaterOrEqual(_game.Context.Counters.Get(CombatCounters.StatusChanges), 1);

            double before = s.Control;
            Minutes(60);
            Assert.AreEqual(before - _catalog.StatusOf(SectorStatus.Fallen).AbandonPerHour, s.Control, 0.05, "Sin nadie en posición pierde el control por horas.");
            StringAssert.StartsWith("SIN NADIE EN POSICIÓN: CAE EN ", s.RiskText);
        }

        // ---------------------------------------------------------------- Control del interior

        [Test]
        public void EachBreachCostsControlByTheStateWithACapAndAQuietHourBringsItBack()
        {
            Threat(0);
            Link();
            Minutes(1);
            SectorIntegrity s = Of(Pn);
            SectorStatusDefinition d = _integrity.Definition(s.Status);
            Assert.AreEqual(5 * d.BreachLoss, _integrity.Breach(s.Front, 5), 1e-9);
            Assert.AreEqual(d.BreachCap, _integrity.Breach(s.Front, 500), 1e-9, "Tope por infiltración.");
            double control = SectorIntegrityState.FullControl - 5 * d.BreachLoss - d.BreachCap;
            Assert.AreEqual(control, s.Control, 1e-9);
            Assert.AreEqual(2, s.Breaches);
            Assert.AreEqual(505, s.BreachedInfected);
            Assert.AreEqual(2, _integrity.TotalBreaches);

            Minutes(30);
            Assert.AreEqual(control, s.Control, 1e-9, "Sin recuperación antes de una hora sin infiltraciones.");
            StringAssert.StartsWith("PUEDE CAER CON ", s.RiskText);
            Minutes(60);
            Assert.Greater(s.Control, control, "Tras una hora tranquila el interior se recupera.");
            Assert.LessOrEqual(s.Control - control, _integrity.Definition(s.Status).ControlPerHour * 31 / 60.0 + 1e-9);
            Minutes(24 * 60);
            Assert.AreEqual(SectorIntegrityState.FullControl, s.Control, 1e-9);
            Assert.AreEqual(string.Empty, s.RiskText);
        }

        [Test]
        public void InfiltrationsInTheFightCostControlAndAreReported()
        {
            Threat(4);
            Link();
            Until(() => _integrity.TotalBreaches > 0, 6 * 24 * 60, "Alguna infiltración en el frente.");
            LogEntry breach = Latest(". CONTROL DEL INTERIOR ");
            Assert.IsNotNull(breach, "El parte de infiltración lleva el control del interior.");
            StringAssert.Contains("%)", breach.Message);
            Assert.Greater(_integrity.TotalControlLost, 0);
            Assert.AreEqual(_integrity.TotalControlLost, _game.Context.Counters.Get(CombatCounters.ControlLost), 1.0);
        }

        /// <summary>
        /// 0.0.96: el parte de una infiltración dice palabra por palabra el control del interior que decía su concatenación:
        /// con la amenaza multiplicada por 4 hasta la primera y después por 12 durante 36 h, la primera infiltración con bajas
        /// y sin ellas que deja el control sin aviso, la que lo deja en riesgo de caída y la que lo pierde.
        /// </summary>
        [Test]
        public void TheInfiltrationsSayTheirInteriorControlWordForWord()
        {
            var sink = new ListLogSink();
            _game.Log.AddSink(sink);
            Threat(4);
            Link();
            Until(() => _integrity.TotalBreaches > 0, 6 * 24 * 60, "Alguna infiltración en el frente.");
            Threat(12);
            Minutes(36 * 60);
            var seen = new System.Collections.Generic.HashSet<string>();
            var said = new System.Collections.Generic.List<string>();
            foreach (LogEntry e in sink.Entries.Where(e => e.Origin == PerimeterState.Callsign && e.Message.Contains(": INFILTRACIÓN POR ")))
            {
                string m = e.Message;
                string kind = (m.EndsWith(": RIESGO DE CAÍDA DEL SECTOR.", StringComparison.Ordinal) ? "riesgo" : m.EndsWith(": EL SECTOR NO SOSTIENE EL INTERIOR.", StringComparison.Ordinal) ? "perdido" : "control")
                    + (m.Contains(". BAJAS: ") ? " con bajas" : " sin bajas");
                if (seen.Add(kind)) said.Add(e.Precedence + " · " + m);
            }

            CollectionAssert.AreEqual(new[]
            {
                "Priority · HC: INFILTRACIÓN POR PARQUE DEL PABELLÓN ESTE, ACCESO SIN GUARNECER. MASA DE 21 CAMINANTES ABATIDO EN EL INTERIOR DEL SECTOR. DAÑOS: "
                    + "PARAPETO DE URGENCIAS 80 %, NIDO DEL PABELLÓN A 73 %. BAJAS: SGTO. SOLER GIMÉNEZ, L. (JEFE DE ESCUADRA DE FUS-1/HC) HERIDO. CONTROL DEL INTERIOR 80 % "
                    + "(−20 %).",
                "Priority · AD: INFILTRACIÓN POR HANGARES DEL ESTE, ACCESO SIN GUARNECER. GRUPO DE 14 CAMINANTES ABATIDO EN EL INTERIOR DEL SECTOR. DAÑOS: NIDO DE LA "
                    + "TORRE DE CONTROL 65 %, TRINCHERA DE LA CABECERA 64 %, PARAPETO DE LOS HANGARES 15 %. BAJAS: SDO. 1.º REDONDO SANTOS, D. (FUSILERO DE FUS-4/AD) HERIDO "
                    + "GRAVE, EVACUADO A RETAGUARDIA. CONTROL DEL INTERIOR 5 % (−35 %): RIESGO DE CAÍDA DEL SECTOR.",
                "Priority · AD: INFILTRACIÓN POR HANGARES DEL ESTE, ACCESO SIN GUARNECER. GRUPO DE 9 CAMINANTES ABATIDO EN EL INTERIOR DEL SECTOR. DAÑOS: NIDO DE LA "
                    + "TORRE DE CONTROL 64 %, TRINCHERA DE LA CABECERA 64 %, PARAPETO DE LOS HANGARES 16 %. BAJAS: SGTO. VARGAS NÚÑEZ, E. (JEFE DE ESCUADRA DE FUS-2/AD) "
                    + "HERIDO GRAVE, EVACUADO A RETAGUARDIA. CONTROL DEL INTERIOR 0 % (−5 %): EL SECTOR NO SOSTIENE EL INTERIOR.",
                "Priority · CE: INFILTRACIÓN POR PUERTA DE LA ESCLUSA, ACCESO SIN GUARNECER. GRUPO DE 12 CAMINANTES ABATIDO EN EL INTERIOR DEL SECTOR. DAÑOS: "
                    + "TRINCHERA DEL CAMINO DE RONDA 62 %, BÚNKER DE LA ESCLUSA 65 %, PARAPETO DE LA ESCOMBRERA 11 %. CONTROL DEL INTERIOR 1 % (−30 %).",
            }, said);
        }

        // ---------------------------------------------------------------- Caída

        [Test]
        public void AFallenSectorRoutsItsGarrisonAndLosesPositionsAndDepot()
        {
            Threat(0);
            Link();
            Minutes(1);
            FrontSector f = Sector(Pn);
            GarrisonState garrison = _game.Context.Services.Get<GarrisonState>();
            Squad[] squads = f.Squads.ToArray();
            int posted = squads.Count(q => q.Status == SquadStatus.Posted);
            int built = f.Positions.Count(p => p.Built && p.Integrity > 0);
            Assert.Greater(posted, 0);
            Assert.Greater(built, 0);
            Outpost outpost = _outposts.Of(f.Sector);
            Assert.Greater(StockTotal(outpost), 0);

            Overwhelm(Pn);
            SectorIntegrity s = Of(Pn);
            Assert.IsTrue(f.Fallen);
            Assert.AreEqual(1, _integrity.TotalFalls);
            Assert.AreEqual(1, _game.Context.Counters.Get(CombatCounters.SectorFalls));
            LogEntry fall = Latest("PN: SECTOR CAÍDO");
            Assert.IsNotNull(fall);
            Assert.AreEqual(Precedence.Flash, fall.Precedence);
            StringAssert.Contains("A BASE CENTRAL BAJO PRESIÓN", fall.Message);
            StringAssert.Contains("POSICIONES ARRASADAS: " + built, fall.Message);
            StringAssert.Contains("EXPUESTOS EL FLANCO DERECHO DE " + f.Left.Callsign + " Y EL IZQUIERDO DE " + f.Right.Callsign, fall.Message);
            StringAssert.StartsWith("CAÍDO EL DÍA ", s.FallText);

            Assert.AreEqual(0, f.Squads.Count, "Ninguna escuadra queda en el sector.");
            Assert.IsTrue(squads.All(q => q.Status == SquadStatus.Withdrawing && q.Abandoned), "Toda la guarnición se repliega y deja atrás el material.");
            Assert.IsTrue(f.Positions.Where(p => p.Built).All(p => p.Integrity <= 1e-9), "Posiciones arrasadas.");
            Assert.IsTrue(outpost.Fallen);
            Assert.AreEqual(0, StockTotal(outpost), 1e-9, "Depósito del puesto perdido.");
            Assert.IsTrue(_outposts.IsAbandoned(f.Sector));
            Assert.Greater(_integrity.TotalDepotLost, 0);
            Assert.AreEqual(0, _outposts.AutonomyOf(f.Sector), 1e-9);

            Until(() => garrison.Squads.All(q => q.Sector != f), 6 * 60, "Las escuadras llegan a base central.");
            StringAssert.Contains("ABANDONADA EN EL SECTOR CAÍDO", Latest("REPLEGADA EN BASE CENTRAL").Message);
            Minutes(60);
            Assert.AreEqual(SectorStatus.Fallen, s.Status, "Un sector caído sigue caído.");
            Assert.AreEqual((int)SectorStatus.Fallen, _integrity.HourStatus(s, 0));
        }

        [Test]
        public void TheNeighboursOfAFallenSectorCarryItsPressure()
        {
            Threat(1);
            Link();
            Minutes(1);
            FrontSector f = Sector(Pn);
            FrontSector left = f.Left, right = f.Right;
            double before = PerimeterSystem.ContactChance(left, Core.Timing.DayPhase.Day, 1);
            Overwhelm(Pn);
            SectorStatusDefinition fallen = _catalog.StatusOf(SectorStatus.Fallen);
            Assert.AreEqual(1 + fallen.Pressure, left.Pressure, 1e-9);
            Assert.AreEqual(1 + fallen.Pressure, right.Pressure, 1e-9);
            Assert.GreaterOrEqual(PerimeterSystem.ContactChance(left, Core.Timing.DayPhase.Day, 1), before * left.Pressure - 1e-12, "Más contactos en el vecino (presión y flanco expuesto).");
            Assert.AreEqual(0, PerimeterSystem.ContactChance(f, Core.Timing.DayPhase.Day, 1), 1e-12, "Sin contactos propios en un sector caído.");
            Assert.AreEqual(0, ThreatSystem.SectorWeight(f, false), 1e-12);
            Assert.AreEqual(0, ThreatSystem.SectorWeight(f, true), 1e-12);
            FrontApproach flank = left.Approaches.FirstOrDefault(a => a.Definition.Flank > 0);
            if (flank != null)
            {
                Assert.IsTrue(flank.FlankFallen, "El acceso de flanco que da al sector caído.");
                Assert.AreEqual(fallen.Flank, flank.FlankFactor, 1e-9);
            }

            Assert.IsTrue(left.FlankExposed || right.FlankExposed);
        }

        [Test]
        public void AFallenSectorRefusesGarrisonWorksPostureConvoysAndFlights()
        {
            Threat(0);
            Link();
            Minutes(1);
            FrontSector f = Sector(Pn);
            FieldPosition position = f.Positions.First(p => !p.Built);
            Overwhelm(Pn);
            Assert.AreEqual(GarrisonResult.Fallen, Run(new FormSquadCommand(Pn, "sqd.rifle")).Result);
            Assert.AreEqual(PerimeterResult.Fallen, Run(new SetSectorPostureCommand(Pn, SectorPosture.Reinforced)).Result);
            Assert.AreEqual(PerimeterResult.Fallen, Run(new OrderFortificationCommand(position.Definition.Id)).Result);
            Assert.AreEqual(ConvoyOrderResult.SectorLost, Run(new DispatchConvoyCommand(Pn, new int[0], new (string Item, double Amount)[0])).Result);
            Assert.AreEqual("SECTOR CAÍDO", GarrisonResults.Label(GarrisonResult.Fallen));
            Assert.AreEqual("SECTOR CAÍDO", ConvoyOrderResults.Label(ConvoyOrderResult.SectorLost));
        }

        // ---------------------------------------------------------------- Persistencia

        [Test]
        public void SaveAndLoadKeepTheStatusControlAndFallWithIdenticalEvolution()
        {
            Threat(3);
            Link();
            Minutes(600);
            _integrity.Breach(Sector("sec.central_hospital"), 12);
            Overwhelm(Pn);
            Minutes(90);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(0, load.Warnings.Count, string.Join(" | ", load.Warnings));
                load.Game.Context.Modifiers.SetSource("test.threat", new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, 3) });
                SectorIntegrityState twin = load.Game.Context.Services.Get<SectorIntegrityState>();
                Func<SectorIntegrityState, string[]> view = st => st.Sectors.Select(s => s.Callsign + " " + s.Status + " " + s.Control.ToString("R") + " " + s.Breaches + " " + s.Since
                    + " " + s.FallText + " " + string.Join(",", Enumerable.Range(0, SectorIntegrityState.Window).Select(h => st.HourStatus(s, h)))).ToArray();
                CollectionAssert.AreEqual(view(_integrity), view(twin));
                for (int i = 0; i < twin.Sectors.Count; i++)
                {
                    if (twin.Sectors[i].Fallen) continue;
                    Assert.Greater(twin.Sectors[i].Index, 0, "Índice medido al cargar, sin esperar al primer minuto.");
                    // Medido con el estado al cierre del ciclo (el vivo, a mitad de ciclo): solo difiere lo consumido después.
                    Assert.AreEqual(_integrity.Sectors[i].Index, twin.Sectors[i].Index, 0.02, twin.Sectors[i].Callsign);
                }

                Assert.IsTrue(load.Game.Context.Services.Get<PerimeterState>().Find(Pn).Fallen);
                Assert.IsTrue(load.Game.Context.Services.Get<OutpostState>().IsAbandoned(_catalog.Sectors.Require(Pn)));
                Assert.AreEqual(Sector(Pn).Left.Pressure, load.Game.Context.Services.Get<PerimeterState>().Find(Pn).Left.Pressure, 1e-9);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Minutes(900);
                load.Game.Step(900L * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Misma evolución tras la carga.");
                CollectionAssert.AreEqual(view(_integrity), view(twin));
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        // ---------------------------------------------------------------- Presentación

        [Test]
        public void FrontTabShowsTheStatusTheFactorsTheControlAndTheFall()
        {
            Threat(0);
            Link();
            Minutes(2);
            var model = new PerimeterModel();
            model.Select(Pn);
            model.Refresh(_game);
            SectorStatusPanel panel = model.SectorStatus;
            SectorIntegrity s = Of(Pn);
            Assert.IsTrue(panel.Visible);
            Assert.AreEqual(s.Status, panel.Status);
            Assert.AreEqual(_integrity.Label(s.Status), panel.StatusLabel);
            StringAssert.StartsWith(panel.StatusLabel + " DESDE EL ENLACE · INTEGRIDAD ", panel.StatusText);
            StringAssert.StartsWith("VERDE DESDE 70 % (VUELVE AL 75 %) · ÁMBAR DESDE 45 % (VUELVE AL 50 %) · ROJO POR DEBAJO", panel.ThresholdText);
            Assert.AreEqual(5, panel.Factors.Count);
            StringAssert.StartsWith("SOLIDEZ", panel.Factors[0].Title);
            StringAssert.Contains(" · APORTA ", panel.Factors[0].ValueText);
            StringAssert.StartsWith("CONTROL DEL INTERIOR 100 % · COMPLETO", panel.ControlText);
            Assert.AreEqual("SIN INFILTRACIONES DESDE EL ENLACE", panel.HistoryText);
            StringAssert.StartsWith("ÚLTIMAS 24 H: 1 H " + panel.StatusLabel, panel.HoursText);
            Assert.AreEqual(s.Status, (SectorStatus)panel.Hours[SectorIntegrityState.Window - 1]);
            Assert.AreEqual(-1, panel.Hours[0]);
            StringAssert.StartsWith("SI CAE: REPLIEGUE BAJO PRESIÓN (15 % DE BAJAS)", panel.FallText);
            StringAssert.StartsWith("ESTADO DE LOS SECTORES: ", model.StatusSummary);
            PerimeterSectorRow row = model.Sectors.First(r => r.Id == Pn);
            Assert.AreEqual(panel.StatusLabel, row.StatusLabel);
            StringAssert.StartsWith("INTEGRIDAD ", row.StatusLine);
            StringAssert.Contains(" · CONTROL 100 %", row.StatusLine);

            _integrity.Breach(s.Front, 8);
            model.Refresh(_game);
            StringAssert.Contains("TRAS 1 H SIN INFILTRACIONES (FALTAN ", panel.ControlText);
            StringAssert.StartsWith("INFILTRACIONES 1 (8 INFECTADOS)", panel.HistoryText);
            StringAssert.Contains("CADA INFECTADO INFILTRADO: ", panel.BreachText);

            int revision = model.StructureRevision;
            Overwhelm(Pn);
            model.Refresh(_game);
            Assert.IsTrue(panel.Fallen);
            Assert.IsTrue(panel.Alert);
            Assert.IsTrue(model.Alert);
            Assert.AreNotEqual(revision, model.StructureRevision, "La caída cambia la forma del panel.");
            Assert.AreEqual(s.FallText, panel.FallText);
            Assert.AreEqual("CONTROL DEL INTERIOR PERDIDO", panel.ControlText);
            Assert.IsTrue(panel.Factors.All(f => f.ValueText == "SIN MEDIDA: SECTOR CAÍDO"));
            row = model.Sectors.First(r => r.Id == Pn);
            Assert.IsTrue(row.Fallen);
            Assert.AreEqual("CAÍDO", row.StatusLabel);
            StringAssert.StartsWith("CAÍDO EL DÍA ", row.StatusLine);
            StringAssert.StartsWith("SECTOR CAÍDO: FLANCOS DE ", row.FlankText);
            StringAssert.Contains("1 CAÍDO", model.StatusSummary);
            StringAssert.Contains("1 SECTOR CAÍDO", panel.TotalsText);
        }

        [Test]
        public void SitrepCarriesTheStatusOfEverySector()
        {
            Link();
            Until(() => _perimeter.LastSitrep.Length > 0, 26 * 60, "Parte de situación.");
            StringAssert.Contains("ESTADO DE LOS SECTORES: PN ", _perimeter.LastSitrep);
        }
    }
}
