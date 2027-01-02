using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Numerics;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Storage;
using Retaguardia.Industry;
using Retaguardia.Industry.Diagnostics;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Power;
using Retaguardia.Industry.Telemetry;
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
            Step(1);
            return cmd;
        }

        /// <summary>Repone lo que no se estudia cada 2 minutos de campaña: el freno lo deciden las banderas.</summary>
        /// <summary>Avanza el juego y comprueba que la causa raíz y la recomendación compuestas dicen lo mismo que sus cadenas (0.0.96).</summary>
        private void Step(long ticks)
        {
            _game.Step(ticks);
            LinePanelTexts.Diagnoses(_game);
        }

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
                Step(step);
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
            Step(1);
            Assert.AreEqual(LineStatus.Partial, press.Status);
            Assert.AreEqual(LineBrake.Material, press.LoadLimit);
            Assert.AreEqual(InputIndex(press, Item(ItemKeys.Brass)), press.LimitInput, "El latón limitó la carga a una máquina.");

            Step(80);
            SetAmount(ItemKeys.Brass, 200);
            SetAmount(ItemKeys.Primer, 0);
            Step(80);
            Assert.AreEqual(LineStatus.Starved, press.Status);
            Assert.AreEqual(LineBrake.Material, press.LoadLimit);
            Assert.AreEqual(InputIndex(press, Item(ItemKeys.Primer)), press.LimitInput, "Sin fulminantes: la entrada más escasa.");

            SetAmount(ItemKeys.Primer, 40000);
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetLineTargetCommand(press.Key, 150)).Status);
            SetAmount(ItemKeys.Ammo9, 0);
            Step(80);
            Assert.AreEqual(LineBrake.Target, press.LoadLimit, "El tope de 150 cartuchos solo pide una máquina.");
            Assert.AreEqual(-1, press.LimitInput);
        }

        [Test]
        public void ALineAtItsTargetNamesTheOutputItCovers()
        {
            ProductionLine press = Build(Press, null, 1);
            ItemId output = press.Recipe.Outputs[0].Item;
            Assert.AreEqual(Item(ItemKeys.Ammo9), output);
            Assert.AreEqual(LineOrderStatus.Done, Run(new SetLineTargetCommand(press.Key, 150)).Status);
            _fullAmmo = true; // Los cartuchos en depósito pasan del tope.
            Minutes(5);
            Assert.AreEqual(LineStatus.AtTarget, press.Status);
            LineDiagnosis d = _diag.Of(press);
            Assert.AreEqual(LineBrake.Target, d.Brake);
            Assert.AreEqual(output, d.BrakeItem);
            string text = "TOPE CUBIERTO DE " + _eco.Catalog[output].Name;
            Assert.AreEqual(text, DiagnosisText.Brake(d, _eco.Catalog));
            Assert.AreEqual(text, DiagnosisText.AddBrake(new Core.Text.TextComposer(), d, _eco.Catalog).ToString());
            Assert.AreEqual(DiagnosisText.BrakeWithShare(d, _eco.Catalog), DiagnosisText.AddBrakeWithShare(new Core.Text.TextComposer(), d, _eco.Catalog).ToString());
            StringAssert.StartsWith(text, DiagnosisText.BrakeWithShare(d, _eco.Catalog));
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
            StringAssert.StartsWith("NINGUNA LÍNEA FABRICA FULMINANTES (FALTAN", LinePanelTexts.Root(d, _eco.Catalog));
            StringAssert.StartsWith("CONSTRUIR ", LinePanelTexts.Remedy(d, _eco.Catalog));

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
            StringAssert.StartsWith("FUN-1 A PLENA CARGA: NO CUBRE LATÓN (FALTAN", LinePanelTexts.Root(d, _eco.Catalog));
            Assert.AreEqual("AMPLIAR FUN-1 EN 1 MÁQUINA", LinePanelTexts.Remedy(d, _eco.Catalog));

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
                Assert.AreEqual("OBRA DE ALMACÉN: PATIO DE ACOPIO AMPLIADO (NIVEL 1) PARA QUE QUEPA LA OBRA DE CHATARRA", LinePanelTexts.Remedy(d, _eco.Catalog));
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
        public void AnExpansionNoStorageWorkCanHouseNamesOnlyTheDepot()
        {
            // Tres prensas (el máximo) y el patio en el nivel 8 (1 500 de chatarra): la octava máquina de fulminantes
            // cuesta 1 941, y la obra siguiente del patio, 1 992. No caben ni la ampliación, ni otra prensa, ni la obra.
            _game.Context.Services.Get<UpgradeState>().SetLevel("upg.yard.bulk", 8, _game.Context.Modifiers);
            // Con 16 máquinas de 6 KW la red saltaría: las prensas consumen aquí la décima parte.
            _game.Context.Modifiers.SetSource("test.power", new[] { new Retaguardia.Core.Modifiers.StatModifier(_lines.Definitions.Require(Press).PowerStat, Retaguardia.Core.Modifiers.ModifierKind.Multiply, 0.1) });
            ProductionLine Grown(string recipe, int machines)
            {
                ProductionLine line = Build(Press, recipe, 1);
                while (line.Machines < machines)
                {
                    SetAmount(ItemKeys.Scrap, _eco.Base.Capacity(Item(ItemKeys.Scrap)));
                    SetAmount(ItemKeys.Brass, 200);
                    SetAmount(ItemKeys.Primer, 0);
                    Assert.AreEqual(LineOrderStatus.Done, Run(new ExpandLineCommand(line.Key)).Status, recipe + " " + line.Machines);
                }

                return line;
            }

            ProductionLine pistol = Grown(null, 5);
            ProductionLine rifle = Grown(Press556, 4);
            ProductionLine primer = Grown("rec.auto.primer", 7);
            _primer = false;
            Minutes(120);
            int braked = 0;
            foreach (ProductionLine p in new[] { rifle, pistol })
            {
                LineDiagnosis d = _diag.Of(p);
                if (d.Brake != LineBrake.Material) continue;
                braked++;
                Assert.AreEqual(RootCause.Capacity, d.Root);
                Assert.AreSame(primer, d.RootLine);
                Assert.AreEqual(RemedyKind.None, d.Remedy, "Sin orden directa.");
                Assert.AreEqual(Item(ItemKeys.Scrap), d.RemedyItem);
                Assert.AreEqual("AMPLIAR EL DEPÓSITO DE CHATARRA: LA OBRA NO CABE EN ALMACÉN", LinePanelTexts.Remedy(d, _eco.Catalog));
            }

            Assert.Greater(braked, 0);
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
            Assert.AreEqual("FUN-1 PARADA POR ORDEN DEL MANDO", LinePanelTexts.Root(d, _eco.Catalog));

            var model = new DiagnosticsModel();
            model.Refresh(_game);
            Assert.IsTrue(model.PrimaryCanApply);
            Assert.AreEqual(press.Key, model.PrimaryLineKey);
            ApplyRemedyCommand cmd = DiagnosticsModel.Apply(_game, model.PrimaryLineKey);
            Step(1);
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
                Step(20);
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
                StringAssert.StartsWith("PATIO DE ACOPIO AL 100 % (TOPE DE PRIORIDAD NORMAL): SIN ESPACIO PARA LATÓN", LinePanelTexts.Root(d, _eco.Catalog));
                Assert.AreEqual(RemedyKind.FillPriority, d.Remedy, "Con prioridad ALTA el latón gana el tramo final del patio.");
                Assert.AreEqual("PRIORIDAD DE LLENADO ALTA PARA LATÓN EN PATIO DE ACOPIO", LinePanelTexts.Remedy(d, _eco.Catalog));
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
                Step(20);
            }

            Assert.Greater(_diag.Of(press).Working, 0.4, "La prensa recupera el latón de FUN-1.");
            Assert.Greater(_eco.Base.Get(brass), 0);
            if (_eco.Base.NoRoomReason(brass) == RoomLimit.Facility)
            {
                // FUN-1 (45 LAT/H) llena el tramo final que le deja una prensa de 10 LAT/H: ya con
                // prioridad ALTA, solo queda despejar o ampliar.
                Assert.AreEqual(RemedyKind.Storage, _diag.Of(foundry).Remedy);
                Assert.AreEqual("DESPEJAR O AMPLIAR PATIO DE ACOPIO", LinePanelTexts.Remedy(_diag.Of(foundry), _eco.Catalog));
            }

            // Con un límite de stock del mando a cero, la causa es el límite.
            _eco.Base.SetLimit(brass, 0);
            Minutes(2);
            Assert.AreEqual(RoomLimit.StockLimit, _eco.Base.NoRoomReason(brass));
            Assert.AreEqual(RoomLimit.StockLimit, _diag.Of(press).RootRoom);
            Assert.AreEqual("LÍMITE DE EXISTENCIAS DE LATÓN ALCANZADO", LinePanelTexts.Root(_diag.Of(press), _eco.Catalog));
            Assert.AreEqual("ELEVAR O RETIRAR EL LÍMITE DE EXISTENCIAS DE LATÓN", LinePanelTexts.Remedy(_diag.Of(foundry), _eco.Catalog));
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
            Assert.AreEqual("PRIORIDAD ELÉCTRICA ALTA PARA PRN-1", LinePanelTexts.Remedy(d, _eco.Catalog));

            // Con gasóleo en base, la orden es el grupo de 60 KW que cubre los 12 KW de exceso.
            fuel = 300;
            run(2);
            d = _diag.Of(press);
            Assert.AreEqual(RemedyKind.Generator, d.Remedy);
            Assert.AreEqual("gen.diesel.60", d.RemedyGenerator.Id);
            Assert.AreEqual("CONSTRUIR GRUPO ELECTRÓGENO 60 KW", LinePanelTexts.Remedy(d, _eco.Catalog));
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
            Step(3);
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

                    Step(17);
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
        public void TheComposedRootAndRemedyCoverTargetsAuthorizationsAndDeliveries()
        {
            // Un tope de fulminantes por debajo de una carga de la prensa de 5.56: la de fulminantes espera en su tope,
            // y elevarlo es la orden.
            _primer = false;
            ProductionLine primer = Build(Press, "rec.auto.primer", 1);
            ProductionLine rifle = Build(Press, Press556, 2);
            Run(new SetLineTargetCommand(primer.Key, 150));
            Minutes(60);
            LineDiagnosis d = _diag.Of(rifle);
            Assert.AreEqual(LineBrake.Material, d.Brake);
            Assert.AreEqual(RootCause.Target, d.Root);
            Assert.AreSame(primer, d.RootLine);
            Assert.AreEqual(RemedyKind.RaiseTarget, d.Remedy);
            Assert.AreEqual(primer.Callsign + " RETENIDA POR SU TOPE DE FULMINANTES", LinePanelTexts.Root(d, _eco.Catalog));
            StringAssert.StartsWith("ELEVAR EL TOPE DE " + primer.Callsign + " A ", LinePanelTexts.Remedy(d, _eco.Catalog));

            // Guardada con un utillaje que esta partida no ha autorizado, la prensa de 5.56 queda pendiente de
            // autorización, y la orden es montar otro.
            var storage = new MemorySaveStorage();
            var saves = new SaveGameService(storage, new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            string text;
            Assert.IsTrue(storage.TryRead("save", out text));
            JsonObject doc = JsonReader.ParseObject(text);
            JsonObject g = doc.GetObject("game");
            JsonArray saved = g.GetObject("participants").GetObject("ind.lines").GetArray("lines");
            int edited = 0;
            for (int i = 0; i < saved.Count; i++)
            {
                JsonObject o = saved[i].AsObject();
                if (o.GetString("recipe", null) != Press556) continue;
                o.Set("recipe", "rec.auto.press.9mm.rc");
                edited++;
            }

            Assert.AreEqual(1, edited);
            doc.Set("checksum", SaveDocument.Checksum(g));
            storage.Overwrite("save", JsonWriter.Write(doc));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
            _game.Dispose();
            _game = load.Game;
            _eco = _game.Context.Services.Get<EconomyState>();
            _lines = _game.Context.Services.Get<LineState>();
            _diag = _game.Context.Services.Get<DiagnosticsState>();
            Assert.IsTrue(_lines.TryGet(rifle.Key, out rifle));
            Minutes(90); // Hasta que el freno por autorización pesa más que la falta de fulminantes de antes.
            Assert.AreEqual(LineStatus.Locked, rifle.Status);
            d = _diag.Of(rifle);
            Assert.AreEqual(RootCause.Authorization, d.Root);
            Assert.AreEqual(RemedyKind.Retool, d.Remedy);
            Assert.AreEqual(rifle.Callsign + ": UTILLAJE PENDIENTE DE AUTORIZACIÓN", LinePanelTexts.Root(d, _eco.Catalog));
            Assert.AreEqual("MONTAR " + d.RemedyRecipe.Name + " EN " + rifle.Callsign, LinePanelTexts.Remedy(d, _eco.Catalog));

            // Una fundición de vainas servidas sin vainas: nada las fabrica en Base Central, y la orden es otro utillaje.
            _game.Context.Services.Get<UnlockState>().GrantSilently("unl.recycling");
            ProductionLine melt = Build(Foundry, "rec.auto.melt.spent", 1);
            SetAmount("res.spent.light", 0);
            _brass = false; // Con el latón repuesto, la salida de la fundición no tendría hueco.
            SetAmount(ItemKeys.Brass, 0);
            Minutes(20);
            d = _diag.Of(melt);
            Assert.AreEqual(LineBrake.Material, d.Brake);
            Assert.AreEqual(RootCause.External, d.Root);
            Assert.AreEqual(RemedyKind.Retool, d.Remedy);
            Assert.AreEqual(_eco.Catalog[Item("res.spent.light")].Name + " NO SE FABRICA EN BASE CENTRAL: DEPENDE DE ENTREGAS", LinePanelTexts.Root(d, _eco.Catalog));
            Assert.AreEqual("MONTAR " + d.RemedyRecipe.Name + " EN " + melt.Callsign, LinePanelTexts.Remedy(d, _eco.Catalog));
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
            LinePanelTexts.Refresh(lines, _game);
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

        [Test]
        public void TheDashboardComposesItsDiagnosisLineFromTheStateAsThePanelSaysIt()
        {
            // El cuadro de mando compone su línea desde el estado (0.0.96), sin refrescar un panel de diagnóstico entero: dice lo que
            // diría un panel recién creado, conserva la cadena que dice lo mismo y, al componerla, solo asigna la cadena nueva. El
            // búfer empieza con sitio de sobra: el de un panel crece una vez y se queda así, y desde que la 0.0.94 de la base
            // separa el signo de porcentaje, alguna línea pasa de los 128 caracteres con que empieza.
            var t = new Core.Text.TextComposer(512);
            var dashboard = new ProductionDashboardModel();
            Assert.AreEqual(0, DiagnosticsModel.AddDashboardText(t.Begin(), null).Length);
            Assert.IsFalse(DiagnosticsModel.DashboardAlert(null));
            Assert.AreEqual(0, DiagnosticsModel.AddDashboardText(t.Begin(), _game).Length, "Sin líneas no hay diagnóstico.");
            Assert.IsFalse(DiagnosticsModel.DashboardAlert(_game));
            dashboard.Refresh(_game);
            Assert.AreEqual(string.Empty, dashboard.DiagnosisText);
            Assert.IsFalse(dashboard.DiagnosisAlert);

            ProductionLine foundry = Build(Foundry, SmeltBrass, 1);
            string line = string.Empty;
            int unobserved = 0, clear = 0, primaries = 0, kept = 0, composed = 0;
            for (int minute = 0; minute < 420; minute++)
            {
                if (minute == 0) Build(Press, Press556, 3);
                if (minute == 5)
                {
                    _brass = false;
                    SetAmount(ItemKeys.Brass, 0);
                }

                if (minute == 250)
                {
                    // Sin fulminantes la prensa entera se para, y el cuello de botella principal es otro recurso.
                    _primer = false;
                    SetAmount(ItemKeys.Primer, 0);
                }

                if (minute == 330) _primer = true;
                if (minute > 0) Minutes(1);

                var panel = new DiagnosticsModel();
                panel.Refresh(_game);
                string expected = panel.Visible ? panel.DashboardText : string.Empty;
                bool expectedAlert = expected.Length > 0 && panel.PrimaryAlert;
                if (_diag.Lines.Count > 0 && _diag.MinutesObserved == 0) unobserved++;
                long before = GC.GetAllocatedBytesForCurrentThread();
                string now = DiagnosticsModel.AddDashboardText(t.Begin(), _game).Text(line);
                bool alert = DiagnosticsModel.DashboardAlert(_game);
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                string what = "Minuto " + minute + ": ";
                Assert.AreEqual(expected, now, what + "la línea del cuadro de mando");
                Assert.AreEqual(panel.Visible && panel.PrimaryAlert, alert, what + "la alerta");
                if (ReferenceEquals(now, line))
                {
                    Assert.AreEqual(0, bytes, what + "sin cambios no asigna");
                    kept++;
                }
                else
                {
                    Assert.LessOrEqual(bytes, Math.Max(24, (22 + 2 * now.Length + 7) / 8 * 8), what + "solo la cadena nueva");
                    composed++;
                }

                line = now;
                string shown = dashboard.DiagnosisText;
                dashboard.Refresh(_game);
                Assert.AreEqual(expected, dashboard.DiagnosisText, what + "el cuadro de mando");
                Assert.AreEqual(expectedAlert, dashboard.DiagnosisAlert, what + "la alerta del cuadro de mando");
                if (shown == expected) Assert.AreSame(shown, dashboard.DiagnosisText, what + "conserva la cadena");
                if (expected.Length > 0 && !alert) clear++;
                if (alert) primaries++;
            }

            Assert.IsNotNull(foundry);
            Assert.Greater(unobserved, 0, "Con líneas y sin ningún minuto observado, el cuadro de mando no dice nada.");
            Assert.Greater(clear, 120, "Sin cuello de botella principal.");
            Assert.Greater(primaries, 200, "Con cuello de botella principal.");
            Assert.Greater(kept, 250);
            Assert.Greater(composed, 100);
        }

        /// <summary>Los textos del diagnóstico con las concatenaciones de antes de la 0.0.96, leídos del análisis.</summary>
        private Dictionary<string, string> DiagnosisAsBefore()
        {
            var x = new Dictionary<string, string>();
            ItemCatalog catalog = _eco.Catalog;
            if (_diag.Lines.Count == 0) return x;
            for (int i = 0; i < _diag.Lines.Count; i++)
            {
                LineDiagnosis d = _diag.Lines[i];
                string row = ".Rows[" + i + "].";
                x[row + "UtilizationText"] = d.Minutes > 0 ? "UTILIZACIÓN " + DiagnosisText.Percent(d.Working) : "UTILIZACIÓN: SIN MUESTRAS";
                x[row + "BrakeText"] = DiagnosisText.BrakeWithShare(d, catalog);
                x[row + "RootText"] = d.Brake == LineBrake.None && !d.Constraint ? string.Empty : "CAUSA RAÍZ: " + LinePanelTexts.Root(d, catalog);
                x[row + "RemedyText"] = d.Brake == LineBrake.None ? string.Empty : "RECOMENDACIÓN: " + LinePanelTexts.Remedy(d, catalog);
                x[row + "ConstraintText"] = d.Constraint ? "CUELLO DE BOTELLA DE " + DiagnosisText.Count(d.Constrains, "LÍNEA", "LÍNEAS") : string.Empty;
            }

            int critical = 0;
            for (int i = 0; i < _diag.Ranking.Count; i++)
            {
                ResourceBrake rb = _diag.Ranking[i];
                LineDiagnosis worst = rb.Worst;
                if (worst != null && worst.Severity == DiagnosisSeverity.Critical) critical++;
                if (i >= DiagnosticsModel.MaxResources) continue;
                bool material = rb.Brake == LineBrake.Material && rb.Item.IsValid;
                bool storage = rb.Brake == LineBrake.Storage && rb.Item.IsValid;
                string row = ".Resources[" + i + "].";
                x[row + "Name"] = DiagnosisText.Resource(rb, catalog);
                x[row + "LinesText"] = "FRENA " + DiagnosisText.Count(rb.Lines, "LÍNEA", "LÍNEAS") + ": " + DiagnosisText.LinesOf(_diag, rb, 4);
                x[row + "LostText"] = DiagnosisText.Amount(rb.Lost) + " LÍNEAS EQUIVALENTES PERDIDAS";
                double shortfall = material ? _diag.Shortfall(rb.Item) : 0;
                x[row + "BalanceText"] = material
                    ? "FABRICACIÓN " + DiagnosisText.Rate(_diag.Supply(rb.Item)) + " · CONSUMO " + DiagnosisText.Rate(_diag.Demand(rb.Item))
                      + (shortfall > 1e-9 ? " · FALTAN " + DiagnosisText.Rate(shortfall) : string.Empty)
                    : storage ? "PRODUCCIÓN PERDIDA POR FALTA DE HUECO " + DiagnosisText.Rate(_diag.Excess(rb.Item)) : string.Empty;
                x[row + "RootText"] = worst != null ? "CAUSA RAÍZ: " + LinePanelTexts.Root(worst, catalog) : string.Empty;
                x[row + "RemedyText"] = worst != null ? "RECOMENDACIÓN: " + LinePanelTexts.Remedy(worst, catalog) : string.Empty;
            }

            x[".SummaryText"] = _diag.MinutesObserved == 0
                ? "DIAGNÓSTICO: SIN MUESTRAS TODAVÍA"
                : "DIAGNÓSTICO DE LA ÚLTIMA HORA: " + DiagnosisText.Count(_diag.Lines.Count, "LÍNEA", "LÍNEAS") + " · UTILIZACIÓN MEDIA " + DiagnosisText.Percent(_diag.Utilization)
                  + " · " + _diag.Braked + (_diag.Braked == 1 ? " FRENADA" : " FRENADAS")
                  + (critical > 0 ? " · " + critical + (critical == 1 ? " RECURSO CRÍTICO" : " RECURSOS CRÍTICOS") : string.Empty);
            ResourceBrake primary = _diag.Primary;
            if (primary == null)
            {
                x[".PrimaryText"] = "SIN CUELLOS DE BOTELLA: NINGÚN RECURSO CUESTA UN CUARTO DE LÍNEA";
                x[".DashboardText"] = _diag.MinutesObserved == 0 ? string.Empty : "DIAGNÓSTICO: UTILIZACIÓN " + DiagnosisText.Percent(_diag.Utilization) + " · SIN CUELLOS DE BOTELLA";
            }
            else
            {
                string name = DiagnosisText.Resource(primary, catalog);
                x[".PrimaryText"] = "CUELLO DE BOTELLA PRINCIPAL: " + name + " FRENA " + DiagnosisText.Count(primary.Lines, "LÍNEA", "LÍNEAS") + " · "
                    + DiagnosisText.Amount(primary.Lost) + " LÍNEAS EQUIVALENTES PERDIDAS · CAUSA RAÍZ: " + LinePanelTexts.Root(primary.Worst, catalog)
                    + " · RECOMENDACIÓN: " + LinePanelTexts.Remedy(primary.Worst, catalog);
                x[".DashboardText"] = "DIAGNÓSTICO: UTILIZACIÓN " + DiagnosisText.Percent(_diag.Utilization) + " · " + name + " FRENA "
                    + DiagnosisText.Count(primary.Lines, "LÍNEA", "LÍNEAS") + " · " + LinePanelTexts.Remedy(primary.Worst, catalog);
            }

            string parts = _diag.Alerts + (_diag.Alerts == 1 ? " PARTE" : " PARTES") + " · " + _diag.Resolved + (_diag.Resolved == 1 ? " RESUELTO" : " RESUELTOS")
                + (_diag.Remedies > 0 ? " · " + _diag.Remedies + (_diag.Remedies == 1 ? " ORDEN EJECUTADA" : " ÓRDENES EJECUTADAS") : string.Empty);
            x[".AlertText"] = _diag.ReportedKey >= 0
                ? "PARTE DE RADIO VIGENTE: " + DiagnosisText.ResourceOfKey(_diag.ReportedKey, catalog) + ", HACE " + _diag.ReportedMinutes + " MIN · " + parts
                : _diag.Alerts > 0 ? "SIN PARTE VIGENTE · " + parts : "SIN PARTES DE CUELLO DE BOTELLA";
            return x;
        }

        /// <summary>Los textos de los materiales y las líneas del plano con las concatenaciones de antes de la 0.0.96.</summary>
        private Dictionary<string, string> FactoryAsBefore(FactoryFlowModel fresh)
        {
            var x = new Dictionary<string, string>();
            ItemCatalog catalog = _eco.Catalog;
            Stockpile stock = _eco.Base;
            for (int i = 0; i < fresh.Materials.Count; i++)
            {
                FlowMaterialRow m = fresh.Materials[i];
                ItemId item = Item(m.ItemKey);
                double ceiling = stock.Ceiling(item), room = stock.Free(item), net = m.InPerHour - m.OutPerHour;
                double hours = net < -1e-9 ? m.Stock / -net : double.PositiveInfinity;
                string row = ".Materials[" + i + "].";
                x[row + "StockText"] = NumberFormatter.Format(Math.Floor(m.Stock + 1e-9)) + (double.IsPositiveInfinity(ceiling) ? string.Empty : " / " + NumberFormatter.Format(m.Stock + room));
                x[row + "InText"] = "+" + NumberFormatter.Format(m.InPerHour) + "/H";
                x[row + "OutText"] = "−" + NumberFormatter.Format(m.OutPerHour) + "/H";
                x[row + "CoverageText"] = m.OutPerHour <= 1e-9 && m.InPerHour <= 1e-9 ? "SIN FLUJO"
                    : m.OutPerHour <= 1e-9 ? "SIN CONSUMO"
                    : net >= -1e-9 ? "BALANCE POSITIVO"
                    : "COBERTURA " + FactoryFlowModel.Hours(hours);
            }

            ProductionTelemetry telemetry = _game.Context.Services.Get<ProductionTelemetry>();
            for (int i = 0; i < fresh.Nodes.Count; i++)
            {
                FlowNode n = fresh.Nodes[i];
                if (n.Kind != FlowNodeKind.Line) continue;
                int slot = -1;
                for (int l = 0; l < _lines.Lines.Count; l++)
                {
                    if (_lines.Lines[l].Key == n.Id) slot = l;
                }

                ProductionLine line = _lines.Lines[slot];
                string node = ".Nodes[" + i + "].";
                x[node + "MetricText"] = line.Machines + "/" + line.MaxMachines + " MÁQ. · " + NumberFormatter.Format(line.NominalPerHour) + "/H · CARGA "
                    + (telemetry.LineSamples(slot) >= 2 ? NumberFormatter.FormatPercent(telemetry.LineLoad(slot)) : "—");
                if (n.Limiting)
                {
                    x[node + "StatusText"] = "A PLENA CARGA · LIMITANTE";
                    continue;
                }

                bool worn = line.Definition.HasWear && line.Wear + 1e-9 >= LineDefinition.BreakdownWearStart + 0.3;
                string missing = null;
                for (int k = 0; k < line.Recipe.Inputs.Count; k++)
                {
                    if (stock.Get(line.Recipe.Inputs[k].Item) + 1e-9 >= line.Recipe.Inputs[k].Amount) continue;
                    string abbr = catalog[line.Recipe.Inputs[k].Item].Abbreviation;
                    missing = missing == null ? abbr : missing + ", " + abbr;
                }

                string text;
                switch (line.Status)
                {
                    case LineStatus.Running: text = line.WarmingUp ? "PRECALENTANDO" : worn ? "EN MARCHA · DESGASTE " + NumberFormatter.FormatPercent(line.Wear) : "EN MARCHA"; break;
                    case LineStatus.Partial: text = "MARCHA PARCIAL · " + line.ActiveMachines + "/" + line.Machines + " MÁQ."; break;
                    case LineStatus.Retooling: text = "CAMBIO DE UTILLAJE"; break;
                    case LineStatus.Maintenance: text = "MANTENIMIENTO"; break;
                    case LineStatus.Refit: text = "REFORMA DE PLANTA"; break;
                    case LineStatus.Starved: text = "SIN MATERIAL · " + (missing ?? "EN ESPERA DE CARGA"); break;
                    case LineStatus.OutputBlocked: text = "SIN ESPACIO · " + catalog[line.Recipe.Outputs[0].Item].Abbreviation; break;
                    case LineStatus.NoPower: text = "SIN ENERGÍA"; break;
                    case LineStatus.Broken: text = "AVERIADA"; break;
                    case LineStatus.SafetyHold: text = "PARADA DE SEGURIDAD"; break;
                    case LineStatus.Locked: text = "SIN AUTORIZACIÓN"; break;
                    case LineStatus.AtTarget: text = "EN TOPE"; break;
                    default: text = "PARADA POR ORDEN"; break;
                }

                x[node + "StatusText"] = text;
            }

            return x;
        }

        /// <summary>
        /// 0.0.96: el diagnóstico, el plano de fábrica y el tablero componen sus textos y solo crean la cadena del que dice
        /// otra cosa. En cada minuto dicen lo mismo que unos recién creados y lo que no cambia es la misma cadena; los frenos,
        /// recursos, porcentajes, cuentas y ritmos compuestos dicen lo mismo que sus funciones de cadena.
        /// </summary>
        [Test]
        public void TheDiagnosisFactoryAndDashboardKeepWhatSaysTheSame()
        {
            ProductionLine press, foundry;
            CapacityScenario(out press, out foundry);
            ItemCatalog catalog = _eco.Catalog;
            var diagnosis = new DiagnosticsModel();
            var factory = new FactoryFlowModel();
            var dashboard = new ProductionDashboardModel();
            var before = new System.Collections.Generic.Dictionary<string, string>[3];
            var seen = new System.Collections.Generic.HashSet<LineBrake>();
            var t = new Core.Text.TextComposer();
            int kept = 0, changed = 0, resources = 0, layout = -1, layouts = 0;
            bool twoMissing = false, waiting = false;
            for (int minute = 0; minute < 180; minute++)
            {
                if (minute == 40)
                {
                    // Las prensas se paran sin fulminantes.
                    _primer = false;
                    SetAmount(ItemKeys.Primer, 0);
                }
                if (minute == 80) _primer = true;
                if (minute == 100) Build(Press, null, 1); // Una prensa de 9 MM…
                if (minute == 110) _fullAmmo = true; // …sin hueco para su salida.
                if (minute == 140)
                {
                    _fullAmmo = false;
                    Assert.AreEqual(LineOrderStatus.Done, Run(new ToggleLineCommand(foundry.Key, false)).Status); // El proveedor, parado por orden.
                }

                if (minute == 150)
                {
                    // Sin latón del proveedor y sin fulminantes: a las prensas les faltan dos entradas a la vez.
                    _primer = false;
                    SetAmount(ItemKeys.Primer, 0);
                    SetAmount(ItemKeys.Brass, 0);
                }

                Minutes(1);

                if (minute == 179)
                {
                    // La carga llega entre dos ciclos: las prensas siguen sin material, pero ya no les falta nada.
                    SetAmount(ItemKeys.Primer, 40000);
                    SetAmount(ItemKeys.Brass, 200);
                }
                var freshDiagnosis = new DiagnosticsModel();
                var freshFactory = new FactoryFlowModel();
                var freshDashboard = new ProductionDashboardModel();
                diagnosis.Refresh(_game);
                factory.Refresh(_game);
                dashboard.Refresh(_game);
                freshDiagnosis.Refresh(_game);
                freshFactory.Refresh(_game);
                freshDashboard.Refresh(_game);
                if (factory.Revision != layout)
                {
                    // Otra estructura: las filas cambian de sitio y por su posición ya no se comparan con las de antes.
                    layout = factory.Revision;
                    layouts++;
                    before[1] = null;
                }

                foreach (FlowNode n in freshFactory.Nodes)
                {
                    twoMissing |= n.StatusText.StartsWith("SIN MATERIAL · ", StringComparison.Ordinal) && n.StatusText.Contains(", ");
                    waiting |= n.StatusText == "SIN MATERIAL · EN ESPERA DE CARGA";
                }

                object[] models = { diagnosis, factory, dashboard };
                object[] fresh = { freshDiagnosis, freshFactory, freshDashboard };
                Dictionary<string, string>[] asBefore = { DiagnosisAsBefore(), FactoryAsBefore(freshFactory), null };
                for (int k = 0; k < models.Length; k++)
                {
                    string what = models[k].GetType().Name + ", minuto " + minute + ": ";
                    var now = PanelTexts.Of(models[k]);
                    var freshTexts = PanelTexts.Of(fresh[k]);
                    PanelTexts.AreEqual(freshTexts, now, what);
                    if (asBefore[k] != null)
                    {
                        foreach (var kv in asBefore[k]) Assert.AreEqual(kv.Value, freshTexts[kv.Key], what + kv.Key + " como antes");
                    }
                    PanelTexts.Kept(before[k], now, what, ref kept, ref changed);
                    before[k] = now;
                }

                for (int i = 0; i < _diag.Lines.Count; i++)
                {
                    // Los tramos de la barra, más hondos que lo que recorre PanelTexts. El panel que conserva sus textos firma
                    // los tramos que muestra y en qué orden (0.0.96): un tramo que baja del 2 % deja de verse en el mismo
                    // minuto, sin esperar a que cambie otra cifra, y sus etiquetas son las del panel recién creado.
                    LineDiagnosis d = _diag.Lines[i];
                    IReadOnlyList<BrakeSegment> segments = freshDiagnosis.Rows[i].SegmentList;
                    IReadOnlyList<BrakeSegment> shown = diagnosis.Rows[i].SegmentList;
                    Assert.AreEqual("TRABAJO " + DiagnosisText.Percent(d.Working), segments[0].Label);
                    Assert.AreEqual(segments.Count, shown.Count, "Tramos de la fila " + i + ", minuto " + minute);
                    for (int k = 1; k < segments.Count; k++)
                    {
                        if (segments[k].Share > 0) StringAssert.EndsWith(" " + DiagnosisText.Percent(segments[k].Share), segments[k].Label);
                        else Assert.AreEqual(string.Empty, segments[k].Label);
                    }
                    for (int k = 0; k < segments.Count; k++)
                    {
                        Assert.AreEqual(segments[k].Label, shown[k].Label, "Tramo " + k + " de la fila " + i + ", minuto " + minute);
                    }
                }

                foreach (LineDiagnosis d in _diag.Lines)
                {
                    seen.Add(d.Brake);
                    Assert.AreEqual(DiagnosisText.Brake(d, catalog), DiagnosisText.AddBrake(t.Begin(), d, catalog).ToString(), d.Line.Key);
                    Assert.AreEqual(DiagnosisText.BrakeWithShare(d, catalog), DiagnosisText.AddBrakeWithShare(t.Begin(), d, catalog).ToString(), d.Line.Key);
                }

                foreach (ResourceBrake rb in _diag.Ranking)
                {
                    resources++;
                    Assert.AreEqual(DiagnosisText.Resource(rb, catalog), DiagnosisText.AddResource(t.Begin(), rb.Brake, rb.Item, catalog).ToString());
                    Assert.AreEqual(DiagnosisText.ResourceOfKey(rb.Key, catalog), DiagnosisText.AddResourceOfKey(t.Begin(), rb.Key, catalog).ToString());
                    for (int max = 0; max <= 4; max++) Assert.AreEqual(DiagnosisText.LinesOf(_diag, rb, max), DiagnosisText.AddLinesOf(t.Begin(), _diag, rb, max).ToString());
                }
            }

            Assert.IsTrue(seen.Contains(LineBrake.Material) && seen.Contains(LineBrake.Storage) && seen.Contains(LineBrake.Off), "Frenos vistos: " + string.Join(", ", seen));
            Assert.Greater(resources, 0);
            Assert.IsTrue(twoMissing, "Una línea a la que le faltan dos entradas las nombra separadas por una coma.");
            Assert.IsTrue(waiting, "Una línea sin material a la que ya no le falta nada espera la carga.");
            Assert.AreEqual(2, layouts, "El plano se redispone al principio y con la prensa nueva, nada más.");
            Assert.Greater(kept, 15000, "Textos compuestos que se conservaron (21.145 al escribir la prueba).");
            Assert.Greater(changed, 1500, "Textos que cambiaron (2.479 al escribir la prueba).");

            // Las piezas sueltas, con todos los frenos, artículos dentro y fuera del catálogo y valores en los bordes.
            ItemId[] items = { Item(ItemKeys.Brass), Item(ItemKeys.Ammo9), ItemId.None, new ItemId(catalog.Count + 3) };
            foreach (LineBrake brake in Enum.GetValues(typeof(LineBrake)))
            {
                foreach (ItemId item in items)
                {
                    Assert.AreEqual(DiagnosisText.Resource(brake, item, catalog), DiagnosisText.AddResource(t.Begin(), brake, item, catalog).ToString(), brake + " " + item.Index);
                    Assert.AreEqual(DiagnosisText.Resource(brake, item, null), DiagnosisText.AddResource(t.Begin(), brake, item, null).ToString(), brake + " sin catálogo");
                    int key = (int)brake * 4096 + item.Index + 1;
                    if (item.Index >= 0 && item.Index < 4095) Assert.AreEqual(DiagnosisText.ResourceOfKey(key, catalog), DiagnosisText.AddResourceOfKey(t.Begin(), key, catalog).ToString());
                }
            }

            Assert.AreEqual(DiagnosisText.ResourceOfKey(-1, catalog), DiagnosisText.AddResourceOfKey(t.Begin(), -1, catalog).ToString());
            foreach (double v in new[] { double.NaN, double.NegativeInfinity, -0.5, 0, 0.004, 0.005, 0.3149, 0.315, 0.5, 0.995, 1, 1.5, 12.345, 999.95, 1234.5, 1e6, double.PositiveInfinity })
            {
                Assert.AreEqual(DiagnosisText.Percent(v), DiagnosisText.AddPercent(t.Begin(), v).ToString(), "porcentaje " + v);
                Assert.AreEqual(DiagnosisText.Rate(v), DiagnosisText.AddRate(t.Begin(), v).ToString(), "ritmo " + v);
                Assert.AreEqual(DiagnosisText.Amount(v), DiagnosisText.AddAmount(t.Begin(), v).ToString(), "cantidad " + v);
            }

            foreach (int n in new[] { -1, 0, 1, 2, 17 }) Assert.AreEqual(DiagnosisText.Count(n, "LÍNEA", "LÍNEAS"), DiagnosisText.AddCount(t.Begin(), n, "LÍNEA", "LÍNEAS").ToString());
        }
    }
}
