using System;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Storage;
using Retaguardia.Industry;
using Retaguardia.Industry.Diagnostics;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Power;
using Retaguardia.Presentation;
using Retaguardia.Progression.Upgrades;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>Diagnóstico automático de cuellos de botella (0.0.24).</summary>
    public sealed class DiagnosticsTests
    {
        private const string Press = "line.press";
        private const string Foundry = "line.foundry";
        private const string Press556 = "rec.auto.press.556";
        private const string SmeltBrass = "rec.auto.smelt.brass";

        private GameManager _game;
        private EconomyState _eco;
        private LineState _lines;
        private DiagnosticsState _diag;
        private bool _primer;
        private bool _brass;
        private bool _fullAmmo;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _eco = _game.Context.Services.Get<EconomyState>();
            _lines = _game.Context.Services.Get<LineState>();
            _diag = _game.Context.Services.Get<DiagnosticsState>();
            _primer = true;
            _brass = true;
            _fullAmmo = false;
            UnlockState u = _game.Context.Services.Get<UnlockState>();
            foreach (string id in new[] { "unl.lines.press", "unl.lines.foundry", "unl.press.rifle" }) u.GrantSilently(id);
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private ItemId Item(string key) => _eco.Catalog.Require(key);

        private void SetAmount(string key, double amount) => _eco.Base.SetAmount(Item(key), amount);

        /// <summary>Posición del artículo en las entradas de la receta montada.</summary>
        private static int InputIndex(ProductionLine line, ItemId item)
        {
            for (int i = 0; i < line.Recipe.Inputs.Count; i++)
            {
                if (line.Recipe.Inputs[i].Item.Index == item.Index) return i;
            }

            return -1;
        }

        private double Counter(string key) => _game.Context.Counters.Get(key);

        private bool Logged(string text) => _game.Log.FindLatestContaining(text).IsValid;

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        /// <summary>Repone lo que no se estudia cada 2 minutos de campaña: el freno lo deciden las banderas.</summary>
        private void Minutes(int minutes)
        {
            long ticks = (long)minutes * _game.Config.TicksPerSecond;
            while (ticks > 0)
            {
                SetAmount(ItemKeys.Scrap, 500);
                SetAmount(ItemKeys.Chemicals, 300);
                SetAmount(ItemKeys.Powder, 150);
                if (_primer) SetAmount(ItemKeys.Primer, 40000);
                if (_brass) SetAmount(ItemKeys.Brass, 200);
                SetAmount(ItemKeys.Ammo9, _fullAmmo ? _eco.Base.Capacity(Item(ItemKeys.Ammo9)) : 0);
                SetAmount(ItemKeys.Ammo556, 0);
                long step = System.Math.Min(ticks, 20);
                _game.Step(step);
                ticks -= step;
            }
        }

        /// <summary>Construye sin fulminantes en depósito: las prensas no arrancan ciclo hasta el primer tramo.</summary>
        private ProductionLine Build(string type, string recipe, int machines)
        {
            SetAmount(ItemKeys.Scrap, 500);
            SetAmount(ItemKeys.Brass, 200);
            SetAmount(ItemKeys.Primer, 0);
            BuildLineCommand cmd = Run(new BuildLineCommand(type, recipe));
            Assert.AreEqual(LineOrderStatus.Done, cmd.Status, type);
            ProductionLine line;
            Assert.IsTrue(_lines.TryGet(cmd.LineKey, out line));
            for (int i = 1; i < machines; i++)
            {
                SetAmount(ItemKeys.Scrap, 500);
                SetAmount(ItemKeys.Brass, 200);
                SetAmount(ItemKeys.Primer, 0);
                Assert.AreEqual(LineOrderStatus.Done, Run(new ExpandLineCommand(line.Key)).Status);
            }

            return line;
        }

        /// <summary>Tres prensas de 5.56 (54 LAT/H) frente a una fundición de latón (45 LAT/H).</summary>
        private void CapacityScenario(out ProductionLine press, out ProductionLine foundry)
        {
            foundry = Build(Foundry, SmeltBrass, 1);
            press = Build(Press, Press556, 3);
            _brass = false;
            SetAmount(ItemKeys.Brass, 0);
            Minutes(240);
        }

        [Test]
        public void LinesRecordWhatLimitedTheirLoad()
        {
            _primer = false;
            ProductionLine press = Build(Press, null, 2);
            SetAmount(ItemKeys.Brass, 1.5);
            SetAmount(ItemKeys.Primer, 40000);
            SetAmount(ItemKeys.Scrap, 500);
            SetAmount(ItemKeys.Powder, 150);
            _game.Step(1);
            Assert.AreEqual(LineStatus.Partial, press.Status);
            Assert.AreEqual(LineBrake.Material, press.LoadLimit);
            Assert.AreEqual(InputIndex(press, Item(ItemKeys.Brass)), press.LimitInput, "El latón limitó la carga a una máquina.");

            _game.Step(80);
            SetAmount(ItemKeys.Brass, 200);
            SetAmount(ItemKeys.Primer, 0);
            _game.Step(80);
            Assert.AreEqual(LineStatus.Starved, press.Status);
            Assert.AreEqual(LineBrake.Material, press.LoadLimit);
            Assert.AreEqual(InputIndex(press, Item(ItemKeys.Primer)), press.LimitInput, "Sin fulminantes: la entrada más escasa.");

            SetAmount(ItemKeys.Primer, 40000);
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetLineTargetCommand(press.Key, 150)).Status);
            SetAmount(ItemKeys.Ammo9, 0);
            _game.Step(80);
            Assert.AreEqual(LineBrake.Target, press.LoadLimit, "El tope de 150 cartuchos solo pide una máquina.");
            Assert.AreEqual(-1, press.LimitInput);
        }

        [Test]
        public void MissingMaterialWithoutProducerRecommendsBuildingIt()
        {
            _primer = false;
            ProductionLine press = Build(Press, null, 1);
            Minutes(5);
            LineDiagnosis d = _diag.Of(press);
            Assert.IsNotNull(d);
            Assert.That(d.Minutes, Is.InRange(5, 6));
            double sum = 0;
            for (int c = 0; c < LineDiagnosis.BrakeCount; c++) sum += d.Share((LineBrake)c);
            Assert.AreEqual(1, sum, 1e-9, "Trabajo y frenos reparten toda la capacidad.");
            Assert.AreEqual(LineBrake.Material, d.Brake);
            Assert.AreEqual(Item(ItemKeys.Primer), d.BrakeItem);
            Assert.Greater(d.BrakeShare, 0.95);
            Assert.AreEqual(DiagnosisSeverity.Critical, d.Severity);
            Assert.AreEqual(RootCause.NoProducer, d.Root);
            Assert.AreEqual(RemedyKind.Build, d.Remedy, "Hay emplazamiento para otra prensa con utillaje de fulminantes.");
            Assert.AreEqual(Press, d.RemedyType.Id);
            Assert.AreEqual("rec.auto.primer", d.RemedyRecipe.Id);
            Assert.AreEqual(2000, _diag.Shortfall(Item(ItemKeys.Primer)), 1e-6, "200 por ciclo × 10 ciclos/H con la línea parada.");
            Assert.AreEqual(1, _diag.Ranking.Count);
            Assert.AreSame(_diag.Ranking[0], _diag.Primary);
            StringAssert.StartsWith("NINGUNA LÍNEA FABRICA FULMINANTES (FALTAN", DiagnosisText.Root(d, _eco.Catalog));
            StringAssert.StartsWith("CONSTRUIR ", DiagnosisText.Remedy(d, _eco.Catalog));

            ApplyRemedyCommand cmd = Run(new ApplyRemedyCommand(press.Key));
            Assert.AreEqual(LineOrderStatus.Done, cmd.Status);
            Assert.AreEqual(2, _lines.CountOf(Press));
            Assert.AreEqual("rec.auto.primer", _lines.Lines[1].Recipe.Id, "La obra sale con el utillaje recomendado.");
            Assert.AreEqual(1, Counter(ProductionCounters.DiagnosisRemedies));
            Assert.IsTrue(Logged("SE EJECUTA LA RECOMENDACIÓN DEL DIAGNÓSTICO: CONSTRUIR"));
        }

        [Test]
        public void SupplierAtFullLoadIsTheRootAndExpansionIsRecommended()
        {
            ProductionLine press, foundry;
            CapacityScenario(out press, out foundry);
            LineDiagnosis d = _diag.Of(press);
            LineDiagnosis f = _diag.Of(foundry);
            Assert.AreEqual(LineBrake.Material, d.Brake);
            Assert.AreEqual(Item(ItemKeys.Brass), d.BrakeItem);
            Assert.That(d.BrakeShare, Is.InRange(0.08, 0.3), "54 LAT/H de demanda contra 45 de fundición: en torno a un 17 % sin latón.");
            Assert.AreEqual(LineBrake.None, f.Brake, "La fundición trabaja a plena carga.");
            Assert.Greater(f.Working, 0.9);
            Assert.AreEqual(RootCause.Capacity, d.Root);
            Assert.AreSame(foundry, d.RootLine);
            Assert.IsFalse(d.RootOutlet);
            Assert.AreEqual(RemedyKind.Expand, d.Remedy);
            Assert.AreSame(foundry, d.RemedyLine);
            Assert.AreEqual(1, d.RemedyAmount, "Faltan menos de 45 LAT/H: basta una máquina.");
            Assert.IsTrue(f.Constraint);
            Assert.AreEqual(1, f.Constrains);
            Assert.That(_diag.Supply(Item(ItemKeys.Brass)), Is.InRange(40.0, 45.0 + 1e-9), "6 LAT cada 8 MIN, menos el desgaste.");
            Assert.That(_diag.Demand(Item(ItemKeys.Brass)), Is.InRange(48.0, 54.0 + 1e-9), "3 × 2.4 LAT cada 8 MIN.");
            StringAssert.StartsWith("FUN-1 A PLENA CARGA: NO CUBRE LATÓN (FALTAN", DiagnosisText.Root(d, _eco.Catalog));
            Assert.AreEqual("AMPLIAR FUN-1 EN 1 MÁQUINA", DiagnosisText.Remedy(d, _eco.Catalog));

            SetAmount(ItemKeys.Scrap, 500);
            SetAmount(ItemKeys.Brass, 200);
            ApplyRemedyCommand cmd = Run(new ApplyRemedyCommand(press.Key));
            Assert.AreEqual(LineOrderStatus.Done, cmd.Status);
            Assert.AreEqual(1, cmd.Installed);
            Assert.AreEqual(2, foundry.Machines);
            SetAmount(ItemKeys.Brass, 0);
            Minutes(180);
            Assert.Less(_diag.Of(press).Share(LineBrake.Material), 0.05, "Con dos máquinas de fundición el latón deja de frenar.");
            Assert.IsFalse(_diag.Of(foundry).Constraint);
        }

        [Test]
        public void ExpansionThatDoesNotFitTheDepotRecommendsTheStorageWork()
        {
            // PRN-3 ceba 8 000 FUL/H con cuatro máquinas; las prensas piden 10 500. La quinta máquina
            // cuesta 521 de chatarra y el depósito admite 500: la orden es la obra del patio de acopio.
            ProductionLine rifle = Build(Press, Press556, 3);
            ProductionLine pistol = Build(Press, null, 3);
            ProductionLine primer = Build(Press, "rec.auto.primer", 4);
            _primer = false;
            Minutes(120);
            int braked = 0;
            string brakedKey = null;
            foreach (ProductionLine p in new[] { rifle, pistol })
            {
                LineDiagnosis d = _diag.Of(p);
                if (d.Brake != LineBrake.Material) continue;
                braked++;
                brakedKey = p.Key;
                Assert.AreEqual(Item(ItemKeys.Primer), d.BrakeItem);
                Assert.AreEqual(RootCause.Capacity, d.Root);
                Assert.AreSame(primer, d.RootLine);
                Assert.AreEqual(RemedyKind.StorageWork, d.Remedy, "La siguiente máquina no cabe en depósito.");
                Assert.IsTrue(d.Executable);
                Assert.AreEqual(Item(ItemKeys.Scrap), d.RemedyItem);
                Assert.AreEqual("upg.yard.bulk", d.RemedyUpgrade.Id);
                Assert.AreEqual("OBRA DE ALMACÉN: PATIO DE ACOPIO AMPLIADO (NIVEL 1) PARA QUE QUEPA LA OBRA DE CHATARRA", DiagnosisText.Remedy(d, _eco.Catalog));
            }

            Assert.Greater(braked, 0);
            Assert.IsTrue(_diag.Of(primer).Constraint);

            // La obra se ordena desde el diagnóstico y la quinta máquina vuelve a ser la orden.
            var order = Run(new ApplyRemedyCommand(brakedKey));
            Assert.AreEqual(LineOrderStatus.Done, order.Status);
            Assert.AreEqual(RemedyKind.StorageWork, order.Remedy);
            Assert.AreEqual(1, _game.Context.Services.Get<UpgradeState>().GetLevel("upg.yard.bulk"));
            Assert.GreaterOrEqual(_eco.Base.Capacity(Item(ItemKeys.Scrap)), 521);
            Minutes(1);
            foreach (ProductionLine p in new[] { rifle, pistol })
            {
                LineDiagnosis d = _diag.Of(p);
                if (d.Brake != LineBrake.Material) continue;
                Assert.AreEqual(RemedyKind.Expand, d.Remedy);
                Assert.AreSame(primer, d.RemedyLine);
                Assert.GreaterOrEqual(Math.Ceiling(_diag.Shortfall(Item(ItemKeys.Primer)) / 2000 - 1e-9), 2, "Hacen falta dos máquinas de 2 000 FUL/H.");
                Assert.AreEqual(1, d.RemedyAmount, "Con 625 de patio cabe la quinta (521) y no la sexta (808).");
            }
        }

        [Test]
        public void StoppedSupplierIsTheRootAndStartingItIsTheOrder()
        {
            ProductionLine foundry = Build(Foundry, SmeltBrass, 1);
            ProductionLine press = Build(Press, Press556, 1);
            Assert.AreEqual(LineOrderStatus.Done, Run(new ToggleLineCommand(foundry.Key, false)).Status);
            _brass = false;
            SetAmount(ItemKeys.Brass, 0);
            Minutes(20);
            LineDiagnosis d = _diag.Of(press);
            Assert.AreEqual(LineBrake.Material, d.Brake);
            Assert.AreEqual(RootCause.Order, d.Root);
            Assert.AreSame(foundry, d.RootLine);
            Assert.AreEqual(RemedyKind.Start, d.Remedy);
            Assert.AreEqual(DiagnosisSeverity.Info, _diag.Of(foundry).Severity, "La parada ordenada no es una avería.");
            Assert.AreEqual("FUN-1 PARADA POR ORDEN DEL MANDO", DiagnosisText.Root(d, _eco.Catalog));

            var model = new DiagnosticsModel();
            model.Refresh(_game);
            Assert.IsTrue(model.PrimaryCanApply);
            Assert.AreEqual(press.Key, model.PrimaryLineKey);
            ApplyRemedyCommand cmd = DiagnosticsModel.Apply(_game, model.PrimaryLineKey);
            _game.Step(1);
            Assert.AreEqual(LineOrderStatus.Done, cmd.Status);
            Assert.IsTrue(foundry.Enabled);
        }

        [Test]
        public void FullDepotWithoutConsumerIsAStorageRootWithoutDirectOrder()
        {
            ProductionLine press = Build(Press, null, 1);
            _fullAmmo = true;
            Minutes(5);
            LineDiagnosis d = _diag.Of(press);
            Assert.AreEqual(LineBrake.Storage, d.Brake);
            Assert.AreEqual(Item(ItemKeys.Ammo9), d.BrakeItem);
            Assert.AreEqual(RootCause.Storage, d.Root);
            Assert.AreEqual(RemedyKind.Storage, d.Remedy);
            Assert.IsFalse(d.Executable);
            Assert.AreEqual("HUECO PARA CARTUCHOS 9MM", DiagnosisText.Resource(_diag.Ranking[0], _eco.Catalog));
            ApplyRemedyCommand cmd = Run(new ApplyRemedyCommand(press.Key));
            Assert.AreEqual(LineOrderStatus.NoChange, cmd.Status);
            Assert.IsTrue(Logged("PRN-1: SIN ORDEN EJECUTABLE. DAR SALIDA A CARTUCHOS 9MM"));
        }

        [Test]
        public void BlockedOutputIsTracedToTheSharedYardOrTheStockLimit()
        {
            // El patio de acopio (600 KG) admite prioridad NORMAL hasta el 95 %: con 600 de chatarra
            // el latón de FUN-1 no tiene hueco y PRN-1 se queda sin él. Ningún consumidor lo arregla.
            ProductionLine foundry = Build(Foundry, SmeltBrass, 1);
            ProductionLine press = Build(Press, null, 1);
            ItemId scrap = Item(ItemKeys.Scrap), brass = Item(ItemKeys.Brass);
            _eco.Base.SetCapacity(scrap, 600);
            SetAmount(ItemKeys.Brass, 0);
            for (int i = 0; i < 30; i++)
            {
                SetAmount(ItemKeys.Scrap, 600);
                SetAmount(ItemKeys.Chemicals, 300);
                SetAmount(ItemKeys.Powder, 150);
                SetAmount(ItemKeys.Primer, 40000);
                SetAmount(ItemKeys.Ammo9, 0);
                _game.Step(20);
            }

            Assert.AreEqual(RoomLimit.Facility, _eco.Base.NoRoomReason(brass));
            LineDiagnosis f = _diag.Of(foundry), p = _diag.Of(press);
            Assert.AreEqual(LineBrake.Storage, f.Brake);
            Assert.AreEqual(LineBrake.Material, p.Brake);
            Assert.AreEqual(brass, p.BrakeItem);
            foreach (LineDiagnosis d in new[] { f, p })
            {
                Assert.AreEqual(RootCause.Storage, d.Root, d.Line.Callsign);
                Assert.AreEqual(RoomLimit.Facility, d.RootRoom);
                Assert.AreEqual(FillPriority.Normal, d.RootPriority);
                StringAssert.StartsWith("PATIO DE ACOPIO AL 100 % (TOPE DE PRIORIDAD NORMAL): SIN ESPACIO PARA LATÓN", DiagnosisText.Root(d, _eco.Catalog));
                Assert.AreEqual(RemedyKind.FillPriority, d.Remedy, "Con prioridad ALTA el latón gana el tramo final del patio.");
                Assert.AreEqual("PRIORIDAD DE LLENADO ALTA PARA LATÓN EN PATIO DE ACOPIO", DiagnosisText.Remedy(d, _eco.Catalog));
                Assert.IsTrue(d.Executable);
                Assert.IsFalse(d.Constraint, "Nadie es cuello de botella por capacidad.");
            }

            // La orden derivada sube la prioridad; con la chatarra al 95 % el latón vuelve a entrar.
            Assert.AreEqual(LineOrderStatus.Done, Run(new ApplyRemedyCommand(press.Key)).Status);
            Assert.AreEqual(FillPriority.High, _eco.Base.Layout.PriorityOf(brass));
            for (int i = 0; i < 90; i++)
            {
                SetAmount(ItemKeys.Scrap, 570);
                SetAmount(ItemKeys.Chemicals, 300);
                SetAmount(ItemKeys.Powder, 150);
                SetAmount(ItemKeys.Primer, 40000);
                SetAmount(ItemKeys.Ammo9, 0);
                _game.Step(20);
            }

            Assert.Greater(_diag.Of(press).Working, 0.4, "La prensa recupera el latón de FUN-1.");
            Assert.Greater(_eco.Base.Get(brass), 0);
            if (_eco.Base.NoRoomReason(brass) == RoomLimit.Facility)
            {
                // FUN-1 (45 LAT/H) llena el tramo final que le deja una prensa de 10 LAT/H: ya con
                // prioridad ALTA, solo queda despejar o ampliar.
                Assert.AreEqual(RemedyKind.Storage, _diag.Of(foundry).Remedy);
                Assert.AreEqual("DESPEJAR O AMPLIAR PATIO DE ACOPIO", DiagnosisText.Remedy(_diag.Of(foundry), _eco.Catalog));
            }

            // Con un límite de stock del mando a cero, la causa es el límite.
            _eco.Base.SetLimit(brass, 0);
            Minutes(2);
            Assert.AreEqual(RoomLimit.StockLimit, _eco.Base.NoRoomReason(brass));
            Assert.AreEqual(RoomLimit.StockLimit, _diag.Of(press).RootRoom);
            Assert.AreEqual("LÍMITE DE EXISTENCIAS DE LATÓN ALCANZADO", DiagnosisText.Root(_diag.Of(press), _eco.Catalog));
            Assert.AreEqual("ELEVAR O RETIRAR EL LÍMITE DE EXISTENCIAS DE LATÓN", DiagnosisText.Remedy(_diag.Of(foundry), _eco.Catalog));
        }

        [Test]
        public void BlackoutsRecommendProtectedPriorityOrAGenerator()
        {
            // Red autorizada: la acometida civil queda en 45 KW; tres hornos (45 KW) y dos prensas
            // (12 KW) la sobrecargan y el disyuntor general abre una y otra vez.
            _game.Context.Services.Get<UnlockState>().GrantSilently("unl.power.grid");
            ProductionLine foundry = Build(Foundry, SmeltBrass, 3);
            ProductionLine press = Build(Press, null, 2);
            PowerGridState grid = _game.Context.Services.Get<PowerGridState>();
            _brass = false;

            // El latón se retira a 50 cada dos minutos: los hornos nunca topan y la prensa no se queda sin él.
            // Sin gasóleo hasta la segunda fase.
            double fuel = 0;
            System.Action<int> run = minutes =>
            {
                for (int m = 0; m < minutes; m += 2)
                {
                    SetAmount(ItemKeys.Brass, 50);
                    SetAmount(ItemKeys.Fuel, fuel);
                    Minutes(2);
                }
            };
            run(90);
            Assert.Greater(grid.Trips, 0);
            LineDiagnosis d = _diag.Of(press);
            Assert.AreEqual(LineBrake.Power, d.Brake);
            Assert.AreEqual(RootCause.Power, d.Root);
            Assert.AreEqual(PowerCut.Blackout, d.RootCut);
            Assert.AreEqual(RemedyKind.Priority, d.Remedy, "Sin gasóleo no hay grupo; los 12 KW de la prensa caben en la barra ALTA.");
            Assert.AreEqual("PRIORIDAD ELÉCTRICA ALTA PARA PRN-1", DiagnosisText.Remedy(d, _eco.Catalog));

            // Con gasóleo en base, la orden es el grupo de 60 KW que cubre los 12 KW de exceso.
            fuel = 300;
            run(2);
            d = _diag.Of(press);
            Assert.AreEqual(RemedyKind.Generator, d.Remedy);
            Assert.AreEqual("gen.diesel.60", d.RemedyGenerator.Id);
            Assert.AreEqual("CONSTRUIR GRUPO ELECTRÓGENO 60 KW", DiagnosisText.Remedy(d, _eco.Catalog));
            Assert.AreEqual(RemedyKind.Generator, _diag.Of(foundry).Remedy);
            SetAmount(ItemKeys.Brass, 50);
            ApplyRemedyCommand cmd = Run(new ApplyRemedyCommand(press.Key));
            Assert.AreEqual(LineOrderStatus.Done, cmd.Status);
            Assert.AreEqual(1, grid.CountOf("gen.diesel.60"));

            int trips = grid.Trips;
            run(240);
            Assert.AreEqual(trips, grid.Trips, "Con el grupo la red sostiene los 57 KW.");
            Assert.Less(_diag.Of(press).Share(LineBrake.Power), DiagnosticsState.MinShare, "Cuatro horas después el apagón ya no pesa en la media.");
            Assert.AreNotEqual(LineBrake.Power, _diag.Of(press).Brake);
        }

        [Test]
        public void SustainedBottleneckIsReportedOnceAndThenResolved()
        {
            _primer = false;
            ProductionLine press = Build(Press, null, 1);
            SetAmount(ItemKeys.Primer, 0);
            Minutes(28);
            Assert.AreEqual(0, Counter(ProductionCounters.DiagnosisAlerts), "Media hora de sostén antes del parte.");
            Minutes(4);
            Assert.AreEqual(1, Counter(ProductionCounters.DiagnosisAlerts));
            Assert.IsTrue(Logged("CUELLO DE BOTELLA: FULMINANTES FRENA 1 LÍNEA (PRN-1): 1.0 LÍNEAS EQUIVALENTES PERDIDAS EN LA ÚLTIMA HORA. CAUSA RAÍZ: NINGUNA LÍNEA FABRICA FULMINANTES"));
            Assert.AreEqual(ResourceBrake.KeyOf(LineBrake.Material, Item(ItemKeys.Primer)), _diag.ReportedKey);
            Minutes(60);
            Assert.AreEqual(1, Counter(ProductionCounters.DiagnosisAlerts), "Un parte por episodio.");

            _primer = true;
            Minutes(150);
            Assert.AreEqual(1, Counter(ProductionCounters.DiagnosisResolved));
            Assert.AreEqual(-1, _diag.ReportedKey);
            Assert.IsTrue(Logged("CUELLO DE BOTELLA RESUELTO: FULMINANTES YA NO FRENA LA PRODUCCIÓN"));
            Assert.AreEqual(1, Counter(ProductionCounters.DiagnosisAlerts));
            Assert.Greater(_diag.Of(press).Working, 0.7);
        }

        [Test]
        public void DiagnosticsSurviveSaveLoadWithIdenticalHash()
        {
            ProductionLine foundry = Build(Foundry, SmeltBrass, 1);
            Build(Press, Press556, 3);
            _brass = false;
            SetAmount(ItemKeys.Brass, 0);
            Minutes(36);
            _game.Step(3);
            Assert.Greater(_diag.Of(foundry).Minutes, 30);

            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                DiagnosticsState diag = load.Game.Context.Services.Get<DiagnosticsState>();
                Assert.AreEqual(2, diag.Lines.Count);
                Assert.AreEqual(_diag.Lines[1].Brake, diag.Lines[1].Brake, "El análisis se rehace al cargar.");
                Assert.AreEqual(_diag.Lines[1].Share(LineBrake.Material), diag.Lines[1].Share(LineBrake.Material), 1e-15);
                Assert.AreEqual(_diag.Lines[0].Line.Key, diag.Lines[0].Line.Key);
                EconomyState eco = load.Game.Context.Services.Get<EconomyState>();
                for (int i = 0; i < 20; i++)
                {
                    foreach (EconomyState e in new[] { _eco, eco })
                    {
                        e.Base.SetAmount(e.Catalog.Require(ItemKeys.Scrap), 500);
                        e.Base.SetAmount(e.Catalog.Require(ItemKeys.Chemicals), 300);
                        e.Base.SetAmount(e.Catalog.Require(ItemKeys.Primer), 40000);
                        e.Base.SetAmount(e.Catalog.Require(ItemKeys.Powder), 150);
                    }

                    _game.Step(17);
                    load.Game.Step(17);
                }

                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "Medias, acumuladores del minuto y límites de carga se guardan con la partida.");
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void ModelsHighlightTheBrakeOnPanelCardsPlanAndDashboard()
        {
            var model = new DiagnosticsModel();
            model.Refresh(_game);
            Assert.IsFalse(model.Visible, "Sin líneas no hay diagnóstico.");

            ProductionLine press, foundry;
            CapacityScenario(out press, out foundry);
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            Assert.AreEqual(2, model.Rows.Count);
            StringAssert.StartsWith("DIAGNÓSTICO DE LA ÚLTIMA HORA: 2 LÍNEAS · UTILIZACIÓN MEDIA ", model.SummaryText);
            LineDiagnosisRow row = model.Find(press.Key);
            StringAssert.StartsWith("FALTA LATÓN ", row.BrakeText);
            Assert.AreEqual("LATÓN", row.BrakeItemName);
            StringAssert.StartsWith("CAUSA RAÍZ: FUN-1 A PLENA CARGA: NO CUBRE LATÓN", row.RootText);
            Assert.AreEqual("RECOMENDACIÓN: AMPLIAR FUN-1 EN 1 MÁQUINA", row.RemedyText);
            Assert.IsTrue(row.CanApply);
            Assert.AreEqual("work", row.SegmentList[0].Kind);
            Assert.AreEqual("material", row.SegmentList[1].Kind);
            StringAssert.StartsWith("LATÓN ", row.SegmentList[1].Label);
            LineDiagnosisRow f = model.Find(foundry.Key);
            Assert.IsTrue(f.Constraint);
            Assert.AreEqual("CUELLO DE BOTELLA DE 1 LÍNEA", f.ConstraintText);
            Assert.AreEqual(1, model.Resources.Count);
            Assert.AreEqual("LATÓN", model.Resources[0].Name);
            StringAssert.StartsWith("FABRICACIÓN 45", model.Resources[0].BalanceText);
            Assert.AreEqual("FRENA 1 LÍNEA: PRN-1", model.Resources[0].LinesText);

            // Sin cambios visibles no se recomponen los textos.
            string summary = model.SummaryText, rootText = row.RootText;
            model.Refresh(_game);
            Assert.AreSame(summary, model.SummaryText);
            Assert.AreSame(rootText, model.Find(press.Key).RootText);

            var lines = new LinesModel();
            lines.Refresh(_game);
            LineCard card = lines.Cards[1];
            Assert.AreEqual(press.Key, card.Key);
            StringAssert.Contains("FRENO: FALTA LATÓN", card.DiagnosisText);
            StringAssert.Contains("RECOMENDACIÓN: AMPLIAR FUN-1 EN 1 MÁQUINA", card.DiagnosisText);
            Assert.AreEqual("LATÓN", card.BrakeItemName);
            Assert.IsTrue(lines.Cards[0].Constraint);

            var factory = new FactoryFlowModel();
            factory.Refresh(_game);
            FlowMaterialRow brass = null;
            foreach (FlowMaterialRow m in factory.Materials)
            {
                if (m.ItemKey == ItemKeys.Brass) brass = m;
            }

            Assert.IsNotNull(brass);
            Assert.IsTrue(brass.Brake);
            StringAssert.Contains("FRENA 1 LÍNEA", brass.BrakeText);

            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(_game);
            Assert.AreEqual("DIAGNÓSTICO: UTILIZACIÓN " + DiagnosisText.Percent(_diag.Utilization) + " · SIN CUELLOS DE BOTELLA", dashboard.DiagnosisText,
                "Un 17 % de una prensa no llega al cuarto de línea que pide el cuello de botella principal.");
            Assert.IsNull(_diag.Primary);

            // Sin fulminantes la prensa entera se para: el cuadro de mando nombra el recurso y la orden.
            _primer = false;
            SetAmount(ItemKeys.Primer, 0);
            Minutes(60);
            dashboard.Refresh(_game);
            model.Refresh(_game);
            StringAssert.Contains("· FULMINANTES FRENA 1 LÍNEA · CONSTRUIR ", dashboard.DiagnosisText);
            StringAssert.StartsWith("CUELLO DE BOTELLA PRINCIPAL: FULMINANTES FRENA 1 LÍNEA", model.PrimaryText);
            Assert.AreEqual(press.Key, model.PrimaryLineKey);
            Assert.AreNotSame(rootText, model.Find(press.Key).RootText);
        }
    }
}
