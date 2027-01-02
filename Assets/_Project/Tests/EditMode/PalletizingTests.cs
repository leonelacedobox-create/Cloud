using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Events;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Storage;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Dock;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Tests
{
    /// <summary>0.0.19: secciones de depósito (almacén fraccionado) y muelle de expedición con paletizado.</summary>
    public sealed class PalletizingTests
    {
        private const string Base = "loc.base";

        private GameManager _game;
        private EconomyState _eco;
        private StorageState _storage;
        private DockState _dock;
        private int _tps;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config());
            _game.Start();
            _eco = _game.Context.Services.Get<EconomyState>();
            _storage = _game.Context.Services.Get<StorageState>();
            _dock = _game.Context.Services.Get<DockState>();
            _tps = _game.Config.TicksPerSecond;
        }

        [TearDown]
        public void TearDown() => _game.Dispose();

        private ItemId Id(string key) => _eco.Catalog.Require(key);

        private double Amount(string key) => _eco.Base.Get(Id(key));

        private void SetAmount(string key, double amount) => _eco.Base.SetAmount(Id(key), amount);

        private void Seconds(double seconds) => _game.Step((long)System.Math.Round(seconds * _tps));

        private double Counter(string key) => _game.Context.Counters.Get(key);

        private T Run<T>(T cmd) where T : Core.Commands.ISimCommand
        {
            _game.Enqueue(cmd);
            _game.Step(1);
            return cmd;
        }

        private bool Logged(string text) => _game.Log.FindLatestContaining(text).IsValid;

        private void Grant() => _game.Context.Services.Get<UnlockState>().GrantSilently(DockState.Unlock);

        private Facility Magazine => _storage.LayoutOf(Base).Facilities.Single(f => f.Id == "fac.base.magazine");

        private Facility DockFacility => _storage.LayoutOf(Base).Facilities.Single(f => f.Id == "fac.base.dock");

        private void ClearMagazine()
        {
            foreach (ItemId item in Magazine.Items) _eco.Base.SetAmount(item, 0);
        }

        [Test]
        public void CatalogDefinesDockPalletsAndDockRecipes()
        {
            GameCatalog catalog = _game.Context.Services.Get<GameCatalog>();
            FacilityDefinition dock = catalog.Facilities.Require("fac.base.dock");
            Assert.AreEqual(StorageMeasure.Positions, dock.Measure);
            Assert.AreEqual(StorageClass.Dock, dock.StorageClass);
            Assert.AreEqual(16, dock.BaseCapacity);
            Assert.AreEqual("POS", dock.MeasureUnit);
            ItemDefinition pallet = catalog.Items[Id(ItemKeys.Pallet9)];
            Assert.AreEqual(ItemCategory.Cargo, pallet.Category);
            Assert.AreEqual(1, pallet.Positions);
            Assert.AreEqual(24 * 13.5 + 12, pallet.UnitMassKg, 1e-9);
            Assert.AreEqual(0.1, catalog.Items[Id(ItemKeys.EmptyPallet)].Positions, 1e-12, "Diez palés vacíos por posición.");
            Assert.AreEqual(7, catalog.Recipes.Count(r => r.Station == RecipeStation.Dock));

            Assert.AreEqual(6, _dock.Rules.Count);
            Assert.AreEqual("rec.dock.pallet", _dock.FrameRecipe.Id);
            Assert.AreEqual(24, _dock.RuleForBox(Id(ItemKeys.Box9)).BoxesPerPallet);
            Assert.AreEqual(18, _dock.RuleForBox(Id(ItemKeys.BoxMortar)).BoxesPerPallet);
            Assert.AreSame(DockFacility, _eco.Base.Layout.FacilityOf(Id(ItemKeys.Pallet9)));
            Assert.AreEqual(1, _dock.Crews.Count);
            Assert.AreEqual(DockState.DefaultEmptyTarget, _dock.EmptyTarget);
        }

        [Test]
        public void LoaderRejectsCargoOutsideTheDockAndMixedPallets()
        {
            var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            JsonObject recipes = JsonReader.ParseObject(src.Get(CatalogDocuments.Recipes));
            JsonArray entries = recipes.GetArray("entries");
            for (int i = 0; i < entries.Count; i++)
            {
                var r = (JsonObject)entries[i];
                if (r.GetString("id") == "rec.dock.palletize.556")
                {
                    r.GetArray("inputs").Add(new JsonObject().Set("item", "box.762").Set("amount", 2));
                }
                else if (r.GetString("id") == "rec.auto.pack.9mm")
                {
                    r.GetArray("outputs").Add(new JsonObject().Set("item", "plt.9mm").Set("amount", 0.001));
                }
            }

            src.Set(CatalogDocuments.Recipes, JsonWriter.Write(recipes));
            var ex = Assert.Throws<CatalogException>(() => CatalogLoader.Load(src));
            StringAssert.Contains("la carga paletizada solo sale del muelle de expedición", ex.Message);
            StringAssert.Contains("un paletizado monta una sola clase de caja", ex.Message);
        }

        [Test]
        public void SectionReservesRoomThatTheCommonZoneCannotTake()
        {
            ClearMagazine();
            SetStorageSectionCommand cmd = Run(new SetStorageSectionCommand(Base, ItemKeys.Box9, 0.30));
            Assert.AreEqual(SectionResult.Done, cmd.Result);
            Assert.AreEqual(0.30, Magazine.SectionOf(Id(ItemKeys.Box9)), 1e-12);
            Assert.AreEqual(840, Magazine.CommonCapacity, 1e-9, "1200 kg − 30 % reservado.");
            Assert.IsTrue(Logged("POLVORÍN: SECCIÓN RESERVADA PARA CAJAS 9MM AL 30 % (360 KG). ZONA COMÚN 70 %"));

            // Munición suelta hasta llenar la zona común (840 kg).
            SetAmount(ItemKeys.Ammo9, 30000);
            SetAmount(ItemKeys.Ammo556, 30000);
            SetAmount(ItemKeys.Ammo762, 4800);
            Assert.AreEqual(840, Magazine.Used, 1e-9);
            Assert.AreEqual(1, Magazine.CommonFill, 1e-9);
            Assert.AreEqual(0, _eco.Base.Free(Id(ItemKeys.Ammo762)), 1e-9, "Sin sección: la zona común está llena.");
            Assert.AreEqual(RoomLimit.Facility, _eco.Base.NoRoomReason(Id(ItemKeys.Ammo762)));
            Assert.AreEqual("ZONA COMÚN DE POLVORÍN SIN ESPACIO PARA PRIORIDAD NORMAL", _eco.Base.Layout.FacilityBlockText(Id(ItemKeys.Ammo762)));
            Assert.AreEqual(360 / 13.5, _eco.Base.Free(Id(ItemKeys.Box9)), 1e-9, "La sección de 360 kg sigue libre para cajas 9 mm.");
            Assert.AreEqual(0, _eco.Base.Add(Id(ItemKeys.Ammo762), 1000), 1e-9);
            Assert.AreEqual(20, _eco.Base.Add(Id(ItemKeys.Box9), 20), 1e-9);
            Seconds(1.1);
            Assert.IsTrue(Logged("ZONA COMÚN DE POLVORÍN COMPLETA"), "Parte PRIORITARIO de zona común completa.");

            // Las cajas que exceden su sección ocupan zona común.
            Assert.AreEqual(360 / 13.5 - 20, _eco.Base.Free(Id(ItemKeys.Box9)), 1e-9);

            var model = new WarehouseModel();
            model.Refresh(_game);
            FacilityPanel panel = model.Facilities.Single(f => f.Id == "fac.base.magazine");
            Assert.AreEqual(0.30, panel.Reserved, 1e-12);
            StringAssert.StartsWith("SECCIONES 30 % · ZONA COMÚN 840 KG, 100 % OCUPADA", panel.SectionsText);
            Assert.AreEqual(FillState.Full, panel.CommonState);
            StoredItemRow box = panel.Items.Single(r => r.ItemKey == ItemKeys.Box9);
            Assert.AreEqual("SECCIÓN 30 % · 360 KG", box.SectionText);
            Assert.AreEqual(270 / 360.0, box.SectionFill, 1e-9);
            Assert.AreEqual(0.35, WarehouseModel.SteppedSection(box, +1), 1e-12);
            StoredItemRow ammo = panel.Items.Single(r => r.ItemKey == ItemKeys.Ammo762);
            Assert.AreEqual("SIN SECCIÓN", ammo.SectionText);
            Assert.AreEqual("ZONA COMÚN DE POLVORÍN SIN ESPACIO PARA PRIORIDAD NORMAL", ammo.BlockText);
            StringAssert.Contains("SECCIONES 1", model.SummaryText);
        }

        [Test]
        public void SectionsStopAtNinetyPercentAndCanBeRemoved()
        {
            Assert.AreEqual(SectionResult.Done, Run(new SetStorageSectionCommand(Base, ItemKeys.Box9, 0.32)).Result);
            Assert.AreEqual(0.30, Magazine.SectionOf(Id(ItemKeys.Box9)), 1e-12, "Pasos del 5 %.");
            SetStorageSectionCommand clipped = Run(new SetStorageSectionCommand(Base, ItemKeys.Powder, 0.75));
            Assert.AreEqual(SectionResult.Clipped, clipped.Result);
            Assert.AreEqual(0.60, clipped.Granted, 1e-12);
            Assert.AreEqual(0.90, Magazine.TotalReserved, 1e-12);
            Assert.IsTrue(Logged("RECORTADA: EL 10 % DEL DEPÓSITO QUEDA COMO ZONA COMÚN"));
            Assert.AreEqual(0, Magazine.MaxSectionFor(Id(ItemKeys.Primer)), 1e-12);
            Assert.AreEqual(SectionResult.NoChange, Run(new SetStorageSectionCommand(Base, ItemKeys.Box9, 0.30)).Result);
            Assert.AreEqual(SectionResult.Invalid, Run(new SetStorageSectionCommand(Base, ItemKeys.Dossiers, 0.2)).Result, "El archivo no tiene capacidad compartida.");
            Assert.AreEqual(SectionResult.Done, Run(new SetStorageSectionCommand(Base, ItemKeys.Box9, 0)).Result);
            Assert.IsTrue(Logged("POLVORÍN: SECCIÓN DE CAJAS 9MM SUPRIMIDA. ZONA COMÚN 40 %"));
            Assert.AreEqual(0.60, Magazine.TotalReserved, 1e-12);
        }

        [Test]
        public void SectionsSurviveSaveAndLoad()
        {
            Run(new SetStorageSectionCommand(Base, ItemKeys.Box9, 0.25));
            Run(new SetStorageSectionCommand(Base, ItemKeys.Scrap, 0.5));
            Seconds(2);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                StorageLayout layout = load.Game.Context.Services.Get<StorageState>().LayoutOf(Base);
                Assert.AreEqual(0.25, layout.SectionOf(Id(ItemKeys.Box9)), 1e-12);
                Assert.AreEqual(0.5, layout.SectionOf(Id(ItemKeys.Scrap)), 1e-12);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
            }
            finally
            {
                load.Game?.Dispose();
            }
        }

        [Test]
        public void DockIsLockedUntilOneHundredBoxes()
        {
            Assert.AreEqual(DockOrderResult.Locked, Run(new SetDockActiveCommand(false)).Result);
            SetAmount(ItemKeys.Scrap, 200);
            Seconds(30);
            Assert.AreEqual(0, Amount(ItemKeys.EmptyPallet), "Sin autorización no se arman palés.");
            var model = new DockModel();
            model.Refresh(_game);
            Assert.IsFalse(model.Visible);
            Assert.AreEqual(string.Empty, DockModel.DashboardText(_game));

            _game.Context.Counters.Add("prod.boxes", 100);
            Seconds(2);
            Assert.IsTrue(DockSystem.IsUnlocked(_game.Context));
            Assert.IsTrue(Logged("INTENDENCIA HABILITA EL MUELLE DE EXPEDICIÓN"));
        }

        [Test]
        public void CrewArmsPalletsThenPalletizesBoxesOutOfTheMagazine()
        {
            Grant();
            SetAmount(ItemKeys.Scrap, 200);
            SetAmount(ItemKeys.Box9, 30);
            double palletized = 0;
            _game.Context.Events.Subscribe<ProductionCompleted>(e =>
            {
                if (e.SourceId == "rec.dock.palletize.9mm") palletized += e.Amount;
            });
            double magazineBefore = Magazine.Used;

            Seconds(15.2);
            Assert.AreEqual(1, Counter(LogisticsCounters.Frames), 1e-9, "Sin palés vacíos, el equipo arma uno primero.");
            Assert.AreEqual(188, Amount(ItemKeys.Scrap), 1e-9);
            Assert.AreEqual("rec.dock.palletize.9mm", _dock.Crews[0].Recipe.Id, "Con un vacío y 30 cajas, paletiza.");
            Assert.AreEqual(6, Amount(ItemKeys.Box9), 1e-9, "Las 24 cajas salen del polvorín al empezar.");
            Assert.AreEqual(0, Amount(ItemKeys.EmptyPallet), 1e-9);
            Assert.AreEqual(magazineBefore - 24 * 13.5, Magazine.Used, 1e-9);

            Seconds(20);
            Assert.AreEqual(1, Amount(ItemKeys.Pallet9), 1e-9);
            Assert.AreEqual(1, palletized, 1e-9);
            Assert.AreEqual(1, Counter(LogisticsCounters.Pallets), 1e-9);
            Assert.AreEqual(24, Counter(LogisticsCounters.PalletizedBoxes), 1e-9);
            Assert.AreEqual(1, _dock.RuleForBox(Id(ItemKeys.Box9)).Built);
            Assert.IsTrue(Logged("PRIMER PALÉ DE CAJAS 9MM LISTO EN MUELLE DE EXPEDICIÓN (24 CAJAS, 336 KG)"));

            Seconds(61);
            Assert.AreEqual(4, Amount(ItemKeys.EmptyPallet), 1e-9, "Después arma vacíos hasta el objetivo.");
            // Más la chatarra que la Zona Industrial sostenida entrega cada hora a Base Central (0.0.51).
            Assert.AreEqual(200 - 5 * 12 + _game.Context.Services.Get<Retaguardia.Combat.Strategic.StrategicState>().DeliveredOf(Id(ItemKeys.Scrap)), Amount(ItemKeys.Scrap), 1e-9);
            Assert.AreEqual(1.4, DockFacility.Used, 1e-9, "Un palé cargado y cuatro vacíos (0,1 posiciones cada uno).");
            Seconds(30);
            Assert.AreEqual(DockStatus.Idle, _dock.Status);
            Assert.AreEqual(4, Amount(ItemKeys.EmptyPallet), 1e-9);
        }

        [Test]
        public void ReserveRulesAndMassChooseWhatIsPalletized()
        {
            Grant();
            Run(new SetEmptyPalletTargetCommand(0));
            SetAmount(ItemKeys.EmptyPallet, 6);
            SetAmount(ItemKeys.Box9, 30);
            SetAmount(ItemKeys.BoxMortar, 18);
            SetAmount(ItemKeys.Box556, 30);
            Assert.AreEqual(DockOrderResult.Done, Run(new SetLooseReserveCommand(ItemKeys.Box556, 12)).Result);
            Assert.IsTrue(Logged("RESERVA SUELTA DE CAJAS 5.56MM: 12 CAJAS EN POLVORÍN; SE PALETIZA EL EXCEDENTE"));
            Assert.AreEqual("rec.dock.palletize.9mm", _dock.Crews[0].Recipe.Id, "30 × 13,5 kg pesa más que 18 × 18,3 kg.");
            Seconds(20.1);
            Assert.AreEqual("rec.dock.palletize.mortar", _dock.Crews[0].Recipe.Id);
            Seconds(20.1);
            Assert.AreEqual(1, Amount(ItemKeys.PalletMortar), 1e-9);
            Assert.AreEqual(30, Amount(ItemKeys.Box556), 1e-9, "30 − 12 de reserva = 18: no llega a un palé de 24.");
            Assert.IsFalse(_dock.Crews[0].Busy);

            Assert.AreEqual(DockOrderResult.Done, Run(new SetPalletRuleCommand(ItemKeys.Box556, false)).Result);
            Assert.AreEqual(DockOrderResult.Done, Run(new SetLooseReserveCommand(ItemKeys.Box556, 0)).Result);
            Assert.IsTrue(Logged("PALETIZADO DE CAJAS 5.56MM: SUSPENDIDO. LAS CAJAS QUEDAN SUELTAS EN EL POLVORÍN"));
            Seconds(30);
            Assert.AreEqual(30, Amount(ItemKeys.Box556), 1e-9);
            Assert.AreEqual(DockOrderResult.NoChange, Run(new SetPalletRuleCommand(ItemKeys.Box556, false)).Result);
            Assert.AreEqual(DockOrderResult.Invalid, Run(new SetPalletRuleCommand(ItemKeys.Scrap, true)).Result);
            Run(new SetPalletRuleCommand(ItemKeys.Pallet556, true));
            Seconds(20.2);
            Assert.AreEqual(1, Amount(ItemKeys.Pallet556), 1e-9, "La regla también se ordena por la clave del palé.");
        }

        [Test]
        public void FullDockHoldsTheFinishedPalletWithoutLosingCargo()
        {
            Grant();
            Run(new SetEmptyPalletTargetCommand(0));
            SetAmount(ItemKeys.Pallet9, 13);
            SetAmount(ItemKeys.EmptyPallet, 2);
            SetAmount(ItemKeys.Box9, 48);
            Seconds(5);
            Assert.AreEqual("rec.dock.palletize.9mm", _dock.Crews[0].Recipe.Id);
            SetAmount(ItemKeys.Pallet762, 3);
            Seconds(16);
            Assert.IsTrue(_dock.Crews[0].Holding, "16,1 posiciones ocupadas: el palé terminado espera.");
            Assert.AreEqual(DockStatus.DockFull, _dock.Status);
            Assert.IsTrue(Logged("MUELLE DE EXPEDICIÓN SIN POSICIONES LIBRES: 16 PALÉS EN ESPERA DE CONVOY. PALETIZADO DETENIDO"));
            Assert.AreEqual(13, Amount(ItemKeys.Pallet9), 1e-9);
            Assert.AreEqual(24, Amount(ItemKeys.Box9), 1e-9);
            Assert.Greater(Counter(LogisticsCounters.HeldSeconds), 0);

            var model = new DockModel();
            model.Refresh(_game);
            Assert.IsTrue(model.Alert);
            StringAssert.Contains("TERMINADO, SIN POSICIÓN LIBRE", model.Crews[0].Text);
            StringAssert.Contains("SIN POSICIONES LIBRES", DockModel.DashboardText(_game));
            string positions = model.PositionsText;
            model.Refresh(_game);
            Assert.AreSame(positions, model.PositionsText, "Sin ciclo ni orden de por medio, el panel conserva lo que compuso.");

            // Los palés en muelle cambian fuera del ciclo: el panel cuenta las posiciones.
            SetAmount(ItemKeys.Pallet762, 0);
            model.Refresh(_game);
            Assert.AreNotEqual(positions, model.PositionsText);
            Seconds(0.2);
            Assert.AreEqual(14, Amount(ItemKeys.Pallet9), 1e-9, "Con hueco entrega el palé retenido.");
            Assert.AreEqual(0, Amount(ItemKeys.Box9), 1e-9, "Y empieza el siguiente.");
            Assert.AreEqual(DockStatus.Working, _dock.Status);
            Assert.IsTrue(Logged("MUELLE DE EXPEDICIÓN: PALETIZADO REANUDADO"));
        }

        [Test]
        public void SuspensionCrewsAndForkliftsChangeThroughput()
        {
            Grant();
            SetAmount(ItemKeys.EmptyPallet, 4);
            Run(new SetEmptyPalletTargetCommand(0));
            Assert.AreEqual(DockOrderResult.Done, Run(new SetDockActiveCommand(false)).Result);
            Assert.IsTrue(Logged("BASE CENTRAL SUSPENDE EL PALETIZADO. LAS CAJAS CERRADAS QUEDAN EN EL POLVORÍN"));
            SetAmount(ItemKeys.Box9, 48);
            SetAmount(ItemKeys.Box762, 24);
            Seconds(30);
            Assert.AreEqual(48, Amount(ItemKeys.Box9), 1e-9);
            Assert.AreEqual(DockStatus.Suspended, _dock.Status);

            _game.Context.Modifiers.SetSource("test.crews", new[] { new StatModifier(StatKeys.DockCrews, ModifierKind.Add, 1) });
            _game.Context.Modifiers.SetSource("test.forklifts", new[] { new StatModifier(StatKeys.DockSpeed, ModifierKind.Percent, 1.0) });
            Run(new SetDockActiveCommand(true));
            Assert.AreEqual(2, _dock.Crews.Count);
            Assert.IsTrue(_dock.Crews.All(c => c.Busy), "Dos equipos trabajan a la vez.");
            Seconds(10.1);
            Assert.AreEqual(2, Amount(ItemKeys.Pallet9), 1e-9, "Carretillas: el ciclo de 20 min se hace en 10; las cajas 9 mm pesan más que las 7.62.");
            Assert.AreEqual(0, Amount(ItemKeys.Pallet762), 1e-9);
            Seconds(10.1);
            Assert.AreEqual(1, Amount(ItemKeys.Pallet762), 1e-9);
            Assert.AreEqual(3, Counter(LogisticsCounters.Pallets), 1e-9);
        }

        [Test]
        public void ManifestCountsVehicleLoadsAndPanelsShowTheDock()
        {
            Grant();
            Run(new SetEmptyPalletTargetCommand(0));
            SetAmount(ItemKeys.Pallet9, 13);
            Seconds(0.5);
            DockManifest m = DockManifest.Of(_eco.Base, _dock);
            Assert.AreEqual(13, m.Pallets);
            Assert.AreEqual(13 * 336, m.MassKg, 1e-9);
            Assert.AreEqual(312, m.Boxes, 1e-9);
            GameCatalog catalog = _game.Context.Services.Get<GameCatalog>();
            VehicleDefinition truck = catalog.Vehicles.Require("veh.truck6x6");
            VehicleDefinition pickup = catalog.Vehicles.Require("veh.pickup");
            Assert.AreEqual(2, m.LoadsFor(truck), "13 palés en 12 posiciones.");
            Assert.AreEqual(12, m.PalletsPerVehicle(truck));
            Assert.AreEqual(2, m.PalletsPerVehicle(pickup), "800 kg de carga útil: 2 palés de 336 kg.");
            Assert.AreEqual(6, m.LoadsFor(pickup), "4368 kg / 800 kg.");

            var model = new DockModel();
            model.Refresh(_game);
            Assert.IsTrue(model.Visible);
            Assert.AreEqual("CARGA LISTA: 13 PALÉS · 4.4 T · 312 CAJAS", model.ManifestText);
            Assert.AreEqual("EXPEDICIÓN: CAMIÓN 6X6 ×2 (12 PALÉS POR VEHÍCULO) O CAMIONETA 4X4 ×6 (2 PALÉS POR VEHÍCULO)", model.VehiclesText);
            Assert.AreEqual("MUELLE 13 / 16 POSICIONES (81 %)", model.PositionsText);
            Assert.AreEqual("EN ESPERA DE CARGA · 0/1 EQUIPOS OCUPADOS", model.StatusText);
            Assert.AreEqual(6, model.Rules.Count);
            PalletRuleRow nine = model.Rules[0];
            Assert.AreEqual("CAJAS 9MM", nine.Name);
            StringAssert.Contains("EN MUELLE 13 PALÉS (312 CAJAS, 4368 KG)", nine.StockText);
            Assert.AreEqual("SIN RESERVA SUELTA · PALÉ DE 24", nine.ReserveText);
            Assert.IsNotNull(DockModel.StepReserve(_game, nine, +1));
            _game.Step(1);
            model.Refresh(_game);
            Assert.AreEqual("RESERVA SUELTA 12 CAJAS · PALÉ DE 24", model.Rules[0].ReserveText, "Paso de medio palé.");
            Assert.AreEqual("MUELLE: 13 PALÉS (4.4 T) · 13/16 POS. · EN ESPERA DE CARGA", DockModel.DashboardText(_game));

            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(_game);
            Assert.AreEqual(DockModel.DashboardText(_game), dashboard.DockText);
            Assert.IsFalse(dashboard.DockAlert);
        }

        [Test]
        public void PanelWritesEachCycleOnlyTheTextsThatSayOtherThings()
        {
            Grant();
            Run(new SetEmptyPalletTargetCommand(3));
            SetAmount(ItemKeys.Pallet9, 5);
            SetAmount(ItemKeys.EmptyPallet, 2);
            SetAmount(ItemKeys.Box9, 120);
            SetAmount(ItemKeys.Scrap, 200);
            Seconds(1.3);
            var model = new DockModel();
            Dictionary<string, string> before = null;
            int kept = 0, changed = 0;
            for (int c = 0; c < 3 * _tps; c++)
            {
                _game.Step(1);
                if (c == _tps + 3) SetAmount(ItemKeys.Pallet762, 2);
                model.Refresh(_game);
                Dictionary<string, string> now = PanelTexts.Of(model);
                var fresh = new DockModel();
                fresh.Refresh(_game);
                PanelTexts.AreEqual(PanelTexts.Of(fresh), now, "Ciclo " + c);
                PanelTexts.Kept(before, now, "Ciclo " + c, ref kept, ref changed);
                before = now;

                // Lo mismo que la concatenación de siempre, con los formatos que devuelven cadena.
                DockManifest m = DockManifest.Of(_eco.Base, _dock);
                double fill = m.Capacity > 0 ? Math.Min(1, m.Positions / m.Capacity) : 0;
                Assert.AreEqual("MUELLE " + m.Positions.ToString("0.#", CultureInfo.InvariantCulture) + " / " + m.Capacity.ToString("0", CultureInfo.InvariantCulture)
                    + " POSICIONES (" + (fill * 100).ToString("0", CultureInfo.InvariantCulture) + " %)", model.PositionsText, "Ciclo " + c);
                Assert.AreEqual("CARGA LISTA: " + m.Pallets + " PALÉS · " + DockManifest.Tonnes(m.MassKg) + " T · " + m.Boxes.ToString("0", CultureInfo.InvariantCulture) + " CAJAS",
                    model.ManifestText, "Ciclo " + c);
                Assert.AreEqual(DockModel.StatusOf(_dock.Status) + " · " + _dock.BusyCrews + "/" + _dock.Crews.Count + " EQUIPOS OCUPADOS", model.StatusText, "Ciclo " + c);
                RecipeDefinition frame = _dock.FrameRecipe;
                ItemDefinition input = _eco.Catalog[frame.Inputs[0].Item];
                Assert.AreEqual("PALÉS VACÍOS " + _eco.Base.Get(_dock.EmptyPallet).ToString("0", CultureInfo.InvariantCulture) + " / OBJETIVO " + _dock.EmptyTarget + " · "
                    + frame.Inputs[0].Amount.ToString("0", CultureInfo.InvariantCulture) + " " + input.Unit.ToUpperInvariant() + " DE " + input.Name + " POR PALÉ", model.EmptyText, "Ciclo " + c);
            }

            TestContext.WriteLine("conservados " + kept + " · cambiados " + changed);
            Assert.IsTrue(model.Crews.Any(r => r.Busy), "Un equipo trabaja durante el barrido.");
            Assert.Greater(kept, 4 * 3 * _tps, "Los textos que dicen lo mismo siguen siendo la misma cadena ciclo tras ciclo.");
            Assert.GreaterOrEqual(changed, 3, "Los minutos que faltan al equipo y los palés en muelle cambian lo escrito.");
        }

        [Test]
        public void SaveMidCycleContinuesIdentically()
        {
            Grant();
            SetAmount(ItemKeys.Scrap, 300);
            SetAmount(ItemKeys.Box9, 50);
            SetAmount(ItemKeys.Box127, 30);
            Run(new SetLooseReserveCommand(ItemKeys.Box127, 4));
            Seconds(27.3);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            Assert.IsTrue(saves.Save(_game, SaveReason.Manual));
            LoadOutcome load = saves.Load(cfg => GameComposition.CreateGame(cfg), TestGames.Config());
            try
            {
                Assert.AreEqual(LoadStatus.Loaded, load.Status, load.Error);
                DockState restored = load.Game.Context.Services.Get<DockState>();
                Assert.AreEqual(_dock.Crews[0].Recipe.Id, restored.Crews[0].Recipe.Id);
                Assert.AreEqual(_dock.Crews[0].Progress, restored.Crews[0].Progress, 1e-12);
                Assert.AreEqual(4, restored.RuleForBox(Id(ItemKeys.Box127)).LooseReserve);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash());
                Seconds(200);
                load.Game.Step(200 * _tps);
                Assert.AreEqual(_game.ComputeStateHash(), load.Game.ComputeStateHash(), "El muelle sigue igual en las dos partidas.");
                Assert.AreEqual(Amount(ItemKeys.Pallet127), load.Game.Context.Services.Get<EconomyState>().Base.Get(Id(ItemKeys.Pallet127)), 1e-12);
            }
            finally
            {
                load.Game?.Dispose();
            }
        }
    }
}
