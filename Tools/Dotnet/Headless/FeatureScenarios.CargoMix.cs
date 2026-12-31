using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Routes;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int CargoDays = 4;

        private const int CargoReloadMinute = 2 * 1440 + 600;

        /// <summary>
        /// 0.0.29: capacidad y peso de carga en flujo real. Cuatro días con el operador de la fase 2 y
        /// el muelle autorizado en el minuto 30; el Alto Mando entrega cada 6 h cajas sueltas de dos
        /// calibres y repuestos, y el parque de combustibles se repone cada 4 h. Cada 2 h el mando
        /// logístico rehace el manifiesto con lo que hay (palés del muelle, cajas sueltas de los dos
        /// calibres con más existencias, repuestos y gasóleo en bidones sin tocar la reserva del
        /// parque) y lo despacha al puesto de turno. Comprueba en cada convoy que ningún vehículo
        /// supera su carga útil ni sus posiciones, que la carga mixta llega a los depósitos con
        /// contadores coherentes, los rechazos por embalaje, existencias y capacidad, la gemela
        /// guardada con un convoy mixto en ruta y el coste.
        /// </summary>
        private static void CargoMix(Report report, ulong seed)
        {
            GameManager game = Program.NoUpkeep(Program.CreateGame(seed));
            game.Start();
            GameManager twin = Program.NoUpkeep(Program.CreateGame(seed));
            twin.Start();
            var ops = new Dictionary<GameManager, CargoOps>
            {
                [game] = new CargoOps(),
                [twin] = new CargoOps(),
            };
            int tps = game.Config.TicksPerSecond;
            var seen = new HashSet<int>();
            int checkedConvoys = 0, violations = 0, mixed = 0, looseConvoys = 0, jerrycanConvoys = 0, maxUnits = 0;
            double maxFill = 0, maxPositions = 0, looseMinutes = 0, looseBoxes = 0, palletMinutes = 0, palletBoxes = 0;
            string violation = "NINGUNA", mixedExample = string.Empty;
            bool reloaded = false, reloadMatches = false;
            int reloadMinute = -1, reloadMixed = 0;

            for (int minute = 1; minute <= CargoDays * 1440; minute++)
            {
                foreach (GameManager g in new[] { game, twin })
                {
                    CargoOps o = ops[g];
                    o.Industry.Decide(g);
                    CargoActions(g, minute, o);
                }

                game.Step(tps);
                twin.Step(tps);
                ConvoyState state = game.Context.Services.Get<ConvoyState>();
                FleetState fleet = game.Context.Services.Get<FleetState>();
                GameCatalog catalog = state.Catalog;

                // Cada convoy nuevo: el reparto de su carga respeta carga útil y posiciones de cada vehículo.
                foreach (Convoy c in state.Convoys)
                {
                    if (!seen.Add(c.Number)) continue;
                    checkedConvoys++;
                    var units = c.Serials.Select(s => fleet.Unit(s)).ToArray();
                    LoadPlan plan = ConvoyPlanner.Allocate(catalog, units, c.Cargo);
                    bool ok = plan.Fits && Math.Abs(plan.MassKg - c.MassKg) < 1e-6 && plan.Positions == c.Positions;
                    for (int k = 0; k < units.Length; k++)
                    {
                        VehicleDefinition def = units[k].Definition;
                        ok &= c.UnitLoadKg[k] <= def.PayloadKg * (ConvoyPlanner.CarriesBulk(def) ? ConvoyPlanner.FuelDensity : 1) + 1e-6;
                        ok &= Math.Abs(c.UnitLoadKg[k] - plan.LoadKg[k]) < 1e-6;
                        if (ConvoyPlanner.CarriesPacked(def))
                        {
                            ok &= plan.PositionsOn[k] <= def.CargoSlots;
                            maxFill = Math.Max(maxFill, c.UnitLoadKg[k] / def.PayloadKg);
                            maxPositions = Math.Max(maxPositions, plan.PositionsOn[k] / (double)def.CargoSlots);
                        }
                    }

                    if (!ok)
                    {
                        violations++;
                        violation = c.Label + ": " + ConvoySystem.CargoText(catalog, c);
                    }

                    maxUnits = Math.Max(maxUnits, units.Length);
                    var rules = new HashSet<string>(c.Cargo.Select(l => catalog.CargoOf(l.Item).Id));
                    if (rules.Count >= 3)
                    {
                        mixed++;
                        if (mixedExample.Length == 0) mixedExample = c.Label + ": " + ConvoySystem.UnitsText(fleet, c) + " · " + ConvoySystem.CargoText(catalog, c) + " · " + c.Positions + " POS · CARGA " + FleetSystem.Hours(c.HandlingMinutes);
                    }

                    if (rules.Contains("crg.box")) looseConvoys++;
                    if (c.TareKg > 0) jerrycanConvoys++;
                    if (rules.Count == 1 && rules.Contains("crg.box"))
                    {
                        looseMinutes += c.HandlingMinutes;
                        looseBoxes += c.Cargo.Sum(l => l.Amount);
                    }
                    else if (rules.Count == 1 && rules.Contains("crg.pallet"))
                    {
                        palletMinutes += c.HandlingMinutes;
                        palletBoxes += c.Cargo.Sum(l => l.Amount) * 24;
                    }
                }

                if (!reloaded && minute >= CargoReloadMinute)
                {
                    ConvoyState twinState = twin.Context.Services.Get<ConvoyState>();
                    Convoy moving = twinState.Convoys.FirstOrDefault(c => c.Moving && c.Phase == ConvoyPhase.Outbound && c.Cargo.Select(l => twinState.Catalog.CargoOf(l.Item).Id).Distinct().Count() >= 2);
                    if (moving != null || minute >= (CargoDays - 1) * 1440)
                    {
                        reloaded = true;
                        reloadMinute = minute;
                        reloadMixed = moving != null ? 1 : 0;
                        var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                        saves.Save(twin, SaveReason.Manual);
                        LoadOutcome load = saves.Load(cfg => Program.NoUpkeep(Program.CreateGameUnstarted(cfg)), twin.Config);
                        reloadMatches = load.Status == LoadStatus.Loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash() && load.Warnings.Count == 0
                            && load.Game.Context.Services.Get<ConvoyState>().Manifest.Count == twinState.Manifest.Count;
                        CargoOps o = ops[twin];
                        ops.Remove(twin);
                        twin.Dispose();
                        twin = load.Game;
                        ops[twin] = o;
                    }
                }
            }

            ConvoyState final = game.Context.Services.Get<ConvoyState>();
            FleetState finalFleet = game.Context.Services.Get<FleetState>();
            GameCatalog cat = final.Catalog;
            CargoOps main = ops[game];
            double depotBoxes = 0, depotParts = 0, depotFuel = 0;
            int supplied = 0;
            ItemId parts = cat.Items.Require(ItemKeys.SpareParts);
            foreach (SectorDefinition s in cat.Sectors)
            {
                Stockpile depot = final.Depot(s);
                double boxes = 0;
                for (int i = 0; i < cat.Items.Count; i++)
                {
                    if (cat.Items[i].Category == ItemCategory.Supply) boxes += depot.Get(new ItemId(i));
                }

                depotBoxes += boxes;
                depotParts += depot.Get(parts);
                depotFuel += depot.Get(finalFleet.FuelItem);
                if (boxes > 0 || depot.Get(parts) > 0) supplied++;
            }

            Line("EMBALAJES: " + string.Join(" · ", cat.Cargo.Select(r => r.Name + " " + F(r.PerPosition) + "/POS")));
            Line("MANIFIESTOS: " + main.Attempts + " ÓRDENES (" + main.Done + " CURSADAS, " + main.Refused + " RECHAZADAS: "
                + string.Join(", ", main.Reasons.Select(kv => kv.Key + " " + kv.Value)) + ") · " + main.Lines + " LÍNEAS FIJADAS · " + main.QuickDone + " CONVOYES RÁPIDOS DE PALÉS");
            Line("CONVOYES COMPROBADOS: " + checkedConvoys + " · " + mixed + " CON 3 O MÁS EMBALAJES · " + looseConvoys + " CON CAJAS SUELTAS · " + jerrycanConvoys
                + " CON BIDONES · HASTA " + maxUnits + " VEHÍCULOS · CARGA ÚTIL MÁXIMA " + F(maxFill * 100) + " % · POSICIONES MÁXIMAS " + F(maxPositions * 100) + " %");
            Line("EJEMPLO: " + (mixedExample.Length > 0 ? mixedExample : "SIN CONVOY MIXTO"));
            Line("EXCESOS DE CARGA: " + violations + " (" + violation + ")");
            Line("MANIPULACIÓN: " + (looseBoxes > 0 ? F(looseMinutes / looseBoxes * 60) + " S/CAJA SUELTA" : "SIN CONVOYES SOLO DE CAJAS")
                + " · " + (palletBoxes > 0 ? F(palletMinutes / palletBoxes * 60) + " S/CAJA PALETIZADA" : "SIN CONVOYES SOLO DE PALÉS"));
            Line("ENTREGADO: " + F(final.TotalBoxes) + " CAJAS (" + F(final.TotalPallets) + " PALÉS) · " + F(final.TotalParts) + " LOTES DE REPUESTOS · " + F(final.TotalLiters)
                + " L EN BIDONES · " + FleetSystem.Tonnes(final.TotalKg) + " EN " + supplied + " PUESTOS");
            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + (reloadMixed > 0 ? " CON UN CONVOY MIXTO EN RUTA" : " SIN CONVOY MIXTO EN RUTA"));
            var model = new ConvoyModel();
            model.Refresh(game);
            Line(model.ManifestText);
            Line(model.ManifestFitText);
            foreach (ManifestRow row in model.Manifest) Line("  " + row.Name + ": " + row.AmountText + " · " + row.StockText);
            foreach (ManifestUnitRow row in model.ManifestUnits) Line("  " + row.Title + ": " + row.FillText + " · " + row.LoadText);
            Line(model.SummaryText);
            foreach (string fragment in new[] { "LOTES DE REPUESTOS", "BIDONES VACÍOS", "CAJAS 7.62MM", "EN FORMACIÓN PARA" })
            {
                Line(game.Log.FindLatestContaining(fragment).Message ?? "SIN MENSAJE: " + fragment);
            }

            report.Check("CARGA: cuatro embalajes del catálogo (palé, cajas sueltas, repuestos, gasóleo) y artículos sin embalaje fuera de convoy",
                cat.Cargo.Count == 4 && cat.CargoOf(cat.Items.Require(ItemKeys.Scrap)) == null && cat.CargoOf(finalFleet.FuelItem).Liquid);
            report.Check("CARGA: ningún vehículo supera su carga útil ni sus posiciones; el reparto de cada convoy cuadra con su masa",
                checkedConvoys >= 10 && violations == 0 && maxFill <= 1 + 1e-9 && maxPositions <= 1 + 1e-9);
            report.Check("CARGA: manifiestos mixtos en flujo real (palés, cajas sueltas, repuestos y bidones) a varios puestos",
                main.Done >= 10 && mixed >= 3 && looseConvoys >= 3 && jerrycanConvoys >= 3 && supplied >= 3 && maxUnits >= 2);
            report.Check("CARGA: depósitos y contadores coherentes con lo entregado (cajas, repuestos, litros y masa)",
                Math.Abs(depotBoxes - final.TotalBoxes) < 1e-6 && Math.Abs(depotParts - final.TotalParts) < 1e-6 && Math.Abs(depotFuel - final.TotalLiters) < 1e-6
                && Math.Abs(game.Context.Counters.Get(LogisticsCounters.DeliveredParts) - final.TotalParts) < 1e-6
                && Math.Abs(game.Context.Counters.Get(LogisticsCounters.DeliveredKg) - final.TotalKg) < 1e-6
                && final.TotalParts > 0 && final.TotalLiters > 0 && final.TotalKg > 0);
            CargoDefinition palletRule = cat.Cargo.Require("crg.pallet"), boxRule = cat.Cargo.Require("crg.box");
            report.Check("CARGA: la caja suelta se estiba más despacio que la paletizada (catálogo y convoyes de palés medidos)",
                boxRule.MinutesPerUnit > palletRule.MinutesPerUnit / 24 && palletBoxes > 0 && palletMinutes / palletBoxes < boxRule.MinutesPerUnit
                && (looseBoxes <= 0 || looseMinutes / looseBoxes > palletMinutes / palletBoxes));
            report.Check("CARGA: panel con manifiesto, encaje en la flota y reparto por vehículo",
                model.Visible && model.ManifestText.StartsWith("MANIFIESTO", StringComparison.Ordinal) && model.Manifest.Count > 0);
            report.Check("CARGA: gemela guardada con el manifiesto y un convoy mixto en ruta, idéntica hasta el final",
                reloadMatches && reloadMixed > 0 && game.ComputeStateHash() == twin.ComputeStateHash());

            string refusals = CargoRefusals(game, out bool refusalsOk);
            Line(refusals);
            report.Check("CARGA: rechaza artículos sin embalaje, manifiestos sin existencias y cargas que no caben", refusalsOk);

            long measured = tps * 600L;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            twin.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE CON CONVOYES MIXTOS EN MARCHA: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · "
                + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO");
            report.Check("CARGA: coste estable (< 60 µs y < 96 B por ciclo)", usPerTick < 60 && bytesPerTick < 96);
            game.Dispose();
            twin.Dispose();
        }

        /// <summary>Mando logístico del escenario de carga mixta, igual en la gemela.</summary>
        private sealed class CargoOps
        {
            public readonly IndustryOperator Industry = Phase2Operator(true);

            public readonly SortedDictionary<string, int> Reasons = new SortedDictionary<string, int>(StringComparer.Ordinal);
            public ManifestConvoyCommand Pending;
            public QuickConvoyCommand Quick;
            public int QuickDone;
            public int Turn;
            public int Attempts;
            public int Done;
            public int Refused;
            public int Lines;
        }

        /// <summary>
        /// Tanques de gasóleo ampliados y muelle autorizado en el minuto 30; Alto Mando: cajas sueltas
        /// de dos calibres (+30), repuestos (+40) y un palé vacío cada 6 h (una hora antes del manifiesto), gasóleo al máximo cada 4 h;
        /// cada 2 h el manifiesto con lo que hay (hasta 8 palés, 60 cajas sueltas por calibre, 50
        /// lotes de repuestos y 600 L en bidones sobre la reserva) y su despacho al puesto de turno;
        /// 10 min antes del manifiesto de las 2, 8, 14 y 20 h, un convoy rápido de palés.
        /// </summary>
        private static void CargoActions(GameManager g, int minute, CargoOps o)
        {
            if (o.Pending != null)
            {
                o.Attempts++;
                if (o.Pending.Result == ConvoyOrderResult.Done)
                {
                    o.Done++;
                }
                else
                {
                    o.Refused++;
                    string key = ConvoyOrderResults.Label(o.Pending.Result);
                    o.Reasons.TryGetValue(key, out int n);
                    o.Reasons[key] = n + 1;
                }

                o.Pending = null;
            }

            if (o.Quick != null)
            {
                if (o.Quick.Result == ConvoyOrderResult.Done) o.QuickDone++;
                o.Quick = null;
            }

            FleetState fleet = g.Context.Services.Get<FleetState>();
            ConvoyState state = g.Context.Services.Get<ConvoyState>();
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            DockState dock = g.Context.Services.Get<DockState>();
            GameCatalog catalog = state.Catalog;
            Stockpile stock = eco.Base;
            if (minute == 1)
            {
                UpgradeState upgrades = g.Context.Services.Get<UpgradeState>();
                upgrades.SetLevel("upg.tanks.fuel", Math.Max(8, upgrades.GetLevel("upg.tanks.fuel")), g.Context.Modifiers);
            }

            if (minute == 30)
            {
                // 0.0.86: el centro de rutas ya no sigue a la paletización; se conceden los dos.
                g.Context.Services.Get<UnlockState>().GrantSilently(DockState.Unlock);
                g.Context.Services.Get<UnlockState>().GrantSilently(RouteNetworkState.Unlock);
            }
            if (minute % 360 == 60)
            {
                string[] boxes = { ItemKeys.Box762, ItemKeys.Box9, ItemKeys.Box556, ItemKeys.Box127 };
                for (int k = 0; k < 2; k++)
                {
                    ItemId box = catalog.Items.Require(boxes[(minute / 360 * 2 + k) % boxes.Length]);
                    stock.SetAmount(box, stock.Get(box) + 30);
                }

                ItemId parts = catalog.Items.Require(ItemKeys.SpareParts);
                stock.SetAmount(parts, stock.Get(parts) + 40);
                stock.SetAmount(dock.EmptyPallet, stock.Get(dock.EmptyPallet) + 1);
            }

            if (minute % 240 == 0) stock.SetAmount(fleet.FuelItem, stock.Capacity(fleet.FuelItem));
            if (!ConvoySystem.IsUnlocked(g.Context, fleet)) return;

            // Convoy rápido de palés antes del manifiesto de las 2, 8, 14 y 20 h: se lleva el camión
            // y el manifiesto sale en las camionetas que haga falta.
            if (minute % 360 == 110)
            {
                o.Quick = new QuickConvoyCommand(catalog.Sectors[o.Turn++ % catalog.Sectors.Count].Id, ConvoyKind.Pallets);
                g.Enqueue(o.Quick);
                return;
            }

            if (minute % 120 != 0) return;

            g.Enqueue(new ClearManifestCommand());
            int pallets = 0;
            foreach (PalletRule r in dock.Rules)
            {
                int n = Math.Min(8 - pallets, (int)Math.Floor(stock.Get(r.Pallet) + 1e-9));
                if (n <= 0) continue;
                Set(g, o, catalog, r.Pallet, n);
                pallets += n;
            }

            var loose = new List<(ItemId Item, double Amount)>();
            for (int i = 0; i < catalog.Items.Count; i++)
            {
                if (catalog.Items[i].Category != ItemCategory.Supply) continue;
                var id = new ItemId(i);
                double n = Math.Min(60, Math.Floor(stock.Get(id) / 10) * 10);
                if (n >= 10) loose.Add((id, n));
            }

            foreach (var line in loose.OrderByDescending(l => l.Amount).ThenBy(l => l.Item.Index).Take(2)) Set(g, o, catalog, line.Item, line.Amount);
            ItemId spare = catalog.Items.Require(ItemKeys.SpareParts);
            double spareN = Math.Min(50, Math.Floor((stock.Get(spare) - 10) / 10) * 10);
            if (spareN >= 10) Set(g, o, catalog, spare, spareN);
            double fuel = Math.Min(600, Math.Floor((stock.Get(fleet.FuelItem) - ConvoyModel.ReserveOf(g) - 100) / 100) * 100);
            if (fuel >= 100) Set(g, o, catalog, fleet.FuelItem, fuel);
            SectorDefinition sector = catalog.Sectors[o.Turn++ % catalog.Sectors.Count];
            o.Pending = new ManifestConvoyCommand(sector.Id);
            g.Enqueue(o.Pending);
        }

        private static void Set(GameManager g, CargoOps o, GameCatalog catalog, ItemId item, double amount)
        {
            g.Enqueue(new SetManifestLineCommand(catalog.Items.KeyOf(item), amount));
            o.Lines++;
        }

        private static string CargoRefusals(GameManager game, out bool ok)
        {
            FleetState fleet = game.Context.Services.Get<FleetState>();
            ConvoyState state = game.Context.Services.Get<ConvoyState>();
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            GameCatalog catalog = state.Catalog;
            FleetUnit pickup = fleet.Units.First(u => u.Definition.Id == "veh.pickup");
            FleetUnit ready = fleet.Units.FirstOrDefault(u => u.Ready && ConvoyPlanner.CarriesPacked(u.Definition));
            int serial = ready != null ? ready.Serial : pickup.Serial;
            var scrapLine = new SetManifestLineCommand(ItemKeys.Scrap, 10);
            game.Enqueue(scrapLine);
            var scrapConvoy = new DispatchConvoyCommand("sec.north_bridge", new[] { serial }, new[] { (ItemKeys.Scrap, 10.0) });
            game.Enqueue(scrapConvoy);
            ItemId box = catalog.Items.Require(ItemKeys.BoxMortar);
            game.Enqueue(new ClearManifestCommand());
            game.Enqueue(new SetManifestLineCommand(ItemKeys.BoxMortar, Math.Floor(eco.Base.Get(box)) + 20));
            var shortStock = new ManifestConvoyCommand("sec.north_bridge");
            game.Enqueue(shortStock);
            game.Step(1);
            LoadPlan heavy = ConvoyPlanner.Allocate(catalog, new[] { pickup }, new[] { new ConvoyLoad(catalog.Items.Require(ItemKeys.Box9), 60) });
            LoadPlan tall = ConvoyPlanner.Allocate(catalog, new[] { pickup }, new[] { new ConvoyLoad(catalog.Items.Require(ItemKeys.SpareParts), 151), new ConvoyLoad(catalog.Items.Require(ItemKeys.Box762), 1) });
            ok = scrapLine.Result == ConvoyOrderResult.NotCargo && scrapConvoy.Result == (ready != null ? ConvoyOrderResult.NotCargo : ConvoyOrderResult.UnitNotReady)
                && shortStock.Result == ConvoyOrderResult.NoStock && shortStock.Detail.StartsWith("FALTAN 20 ", StringComparison.Ordinal)
                && heavy.Shortfall == CargoShortfall.Weight && tall.Shortfall == CargoShortfall.Positions;
            return "RECHAZOS: CHATARRA AL MANIFIESTO → " + ConvoyOrderResults.Label(scrapLine.Result) + " · CHATARRA EN CONVOY → " + ConvoyOrderResults.Label(scrapConvoy.Result)
                + " · MANIFIESTO SIN EXISTENCIAS → " + ConvoyOrderResults.Label(shortStock.Result) + " (" + shortStock.Detail + ") · 60 CAJAS 9MM EN CAMIONETA → "
                + ConvoyPlanner.ShortfallText(catalog, heavy, new[] { new ConvoyLoad(catalog.Items.Require(ItemKeys.Box9), 60) }) + " · 151 LOTES DE REPUESTOS Y 1 CAJA EN CAMIONETA → "
                + ConvoyPlanner.ShortfallText(catalog, tall, new[] { new ConvoyLoad(catalog.Items.Require(ItemKeys.SpareParts), 151), new ConvoyLoad(catalog.Items.Require(ItemKeys.Box762), 1) });
        }
    }
}
