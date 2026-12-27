using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Map;
using Retaguardia.Logistics.Orders;
using Retaguardia.Logistics.Routes;
using Retaguardia.Logistics.Salvage;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int SalvageDays = 6;

        /// <summary>Ledger de chatarra y repuestos que la campaña pone a disposición de la industria.</summary>
        private sealed class SalvageLedger
        {
            public double Scrap;
            public double Parts;
            public double SpentScrap;
            public double SpentParts;
            public double GrantedScrap;
            public double GrantedParts;
            public readonly List<string> Bought = new List<string>();
            public readonly List<int> BoughtAt = new List<int>();
        }

        /// <summary>
        /// 0.0.38: salvamento en ruta en flujo real. Tres campañas de seis días con la misma semilla,
        /// amenaza ×2 sobre toda la red, la misma flota (dotación inicial más una cisterna y un
        /// camión) y el mismo sostenimiento por doce órdenes permanentes. El salvamento se autoriza
        /// solo, tras las dos primeras emboscadas. La columna MANUAL no hace salir a ningún equipo:
        /// los restos se saquean y caducan. La columna AUTOMÁTICA pone la política TODO RESTO
        /// ACCESIBLE en cuanto se autoriza y compra el equipo adicional y la grúa con lo recuperado.
        /// Cada 3 h el Alto Mando requisa la chatarra y los repuestos de Base Central para la
        /// industria: la diferencia entre columnas es lo que aporta el salvamento. Comprueba
        /// orígenes de los restos, salidas, trampas, ataques, saqueo, contadores, panel, plano, la
        /// gemela guardada a mitad de salida y el coste por ciclo.
        /// </summary>
        private static void Salvage(Report report, ulong seed)
        {
            GameManager manual = Program.CreateGame(seed);
            manual.Start();
            GameManager auto = Program.CreateGame(seed);
            auto.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            // Amenaza ×2 en las tres campañas: más emboscadas y más restos en las rutas.
            // Patio de acopio ampliado (+300 % de granel y +100 % de cajas): cabe lo que traen los equipos entre requisas.
            var threat = new[]
            {
                new StatModifier(StatKeys.LogisticsRisk, ModifierKind.Percent, 1.0),
                new StatModifier("storage.cap.bulk", ModifierKind.Percent, 3.0),
                new StatModifier("storage.cap.crate", ModifierKind.Percent, 1.0),
            };
            foreach (GameManager g in new[] { manual, auto, twin })
            {
                g.Context.Modifiers.SetSource("scenario.threat", threat);
                g.Step(1);
            }

            var active = new Dictionary<GameManager, bool> { [manual] = false, [auto] = true, [twin] = true };
            var ledgers = new Dictionary<GameManager, SalvageLedger> { [manual] = new SalvageLedger(), [auto] = new SalvageLedger(), [twin] = new SalvageLedger() };
            int tps = auto.Config.TicksPerSecond;
            int unlockMinute = -1;
            bool reloaded = false, reloadMatches = false;
            int reloadMinute = -1;
            string reloadState = string.Empty;
            int maxAway = 0;

            for (int minute = 1; minute <= SalvageDays * 1440; minute++)
            {
                foreach (GameManager g in new[] { manual, auto, twin }) SalvageActionsOf(g, minute, active[g], ledgers[g]);
                manual.Step(tps);
                auto.Step(tps);
                twin.Step(tps);
                SalvageState sa = auto.Context.Services.Get<SalvageState>();
                if (unlockMinute < 0 && SalvageSystem.IsUnlocked(auto.Context)) unlockMinute = minute;
                maxAway = Math.Max(maxAway, sa.Teams.Count(t => t.Away));

                if (!reloaded && minute >= 2 * 1440)
                {
                    SalvageState ts = twin.Context.Services.Get<SalvageState>();
                    SalvageLedger twinLedger = ledgers[twin];
                    SalvageTeam mid = ts.Teams.FirstOrDefault(t => t.Phase == SalvageTeamPhase.Outbound && t.Leg + t.LegKm > 0);
                    if (mid != null || minute >= (SalvageDays - 1) * 1440)
                    {
                        reloaded = true;
                        reloadMinute = minute;
                        reloadState = mid != null
                            ? mid.Callsign + " EN CAMINO, " + F(Math.Round(mid.RemainingKm, 1)) + " KM RESTANTES · " + ts.Sites.Count + " RESTOS · " + ts.TotalMissions + " SALIDAS"
                            : "SIN EQUIPO EN CAMINO";
                        var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                        saves.Save(twin, SaveReason.Manual);
                        // La amenaza del supuesto no es estado de partida: se reaplica al construir la gemela, antes de restaurar.
                        LoadOutcome load = saves.Load(cfg =>
                        {
                            GameManager fresh = Program.CreateGameUnstarted(cfg);
                            fresh.Context.Modifiers.SetSource("scenario.threat", threat);
                            return fresh;
                        }, twin.Config);
                        SalvageState restored = load.Game != null ? load.Game.Context.Services.Get<SalvageState>() : null;
                        bool loaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0;
                        bool sameHash = loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                        bool sameTeam = mid != null && restored != null && Math.Abs(restored.Team(mid.Index).LegKm - mid.LegKm) < 1e-9
                            && restored.Team(mid.Index).Site == mid.Site && restored.Sites.Count == ts.Sites.Count;
                        reloadMatches = loaded && sameHash && sameTeam;
                        if (!reloadMatches) reloadState += " · CARGA " + load.Status + " " + string.Join(" | ", load.Warnings) + (sameHash ? string.Empty : " · HUELLA DISTINTA") + (sameTeam ? string.Empty : " · EQUIPO DISTINTO");
                        twin.Dispose();
                        twin = load.Game;
                        active[twin] = true;
                        ledgers[twin] = twinLedger;
                    }
                }
            }

            SalvageState ms = manual.Context.Services.Get<SalvageState>();
            SalvageState ss = auto.Context.Services.Get<SalvageState>();
            SalvageLedger ml = ledgers[manual];
            SalvageLedger al = ledgers[auto];
            OrderSummary sm = Summarize(manual);
            OrderSummary sw = Summarize(auto);
            double kgManual = manual.Context.Counters.Get(LogisticsCounters.DeliveredKg);
            double kgAuto = auto.Context.Counters.Get(LogisticsCounters.DeliveredKg);
            MapIncidentLog alog = auto.Context.Services.Get<MapIncidentLog>();
            MapIncidentLog mlog = manual.Context.Services.Get<MapIncidentLog>();
            ConvoyState mc = manual.Context.Services.Get<ConvoyState>();
            ConvoyState ac = auto.Context.Services.Get<ConvoyState>();

            Line("SALVAMENTO AUTORIZADO EN EL MIN " + unlockMinute + " (TRAS " + F(auto.Context.Counters.Get(LogisticsCounters.ConvoyAmbushes)) + " EMBOSCADAS AL CIERRE)");
            foreach (var pair in new[] { ("MANUAL", manual, ms), ("AUTOMÁTICA", auto, ss) })
            {
                SalvageState s = pair.Item3;
                MapIncidentLog log = pair.Item2.Context.Services.Get<MapIncidentLog>();
                Line(pair.Item1 + ": " + s.TotalSites + " RESTOS (" + string.Join(", ", Enum.GetValues(typeof(SalvageSource)).Cast<SalvageSource>().Select(src =>
                        SalvageSources.Label(src) + " " + s.SitesFrom(src)))
                    + ") · " + s.TotalMissions + " SALIDAS · RECUPERADAS " + FleetSystem.Tonnes(s.TotalRecoveredKg) + " · SAQUEADAS " + FleetSystem.Tonnes(s.TotalLootedKg)
                    + " · " + s.TotalExpired + " PERDIDOS · " + s.TotalTraps + " TRAMPAS ESTALLADAS · " + s.TotalDefused + " DESACTIVADAS · " + s.TotalAttacks + " ATAQUES · "
                    + s.Teams.Count + " EQUIPOS · " + s.Sites.Count + " RESTOS AL CIERRE");
            }

            Line("RECUPERADO POR LOS EQUIPOS (AUTOMÁTICA): " + ss.Describe(ss.Recovered) + " · SIN CAPACIDAD EN ALMACÉN " + F(Math.Round(ss.TotalWastedKg, 1)) + " UNIDADES");
            Line("REQUISADO DURANTE LA CAMPAÑA (MANUAL / AUTOMÁTICA): CHATARRA " + F(Math.Round(ml.Scrap)) + " / " + F(Math.Round(al.Scrap)) + " · REPUESTOS "
                + F(Math.Round(ml.Parts)) + " / " + F(Math.Round(al.Parts)) + " · MEJORAS COMPRADAS: " + (al.Bought.Count > 0 ? string.Join(", ", al.Bought.Select((b, i) => b + " (MIN " + al.BoughtAt[i] + ")")) : "NINGUNA"));
            Line("EQUIPOS FUERA A LA VEZ (MÁX): " + maxAway);
            Line("EMBOSCADAS: MANUAL " + mc.TotalAmbushes + " · AUTOMÁTICA " + ac.TotalAmbushes + " · ENTREGADO: MANUAL " + F(Math.Round(kgManual / 1000, 1)) + " T · AUTOMÁTICA "
                + F(Math.Round(kgAuto / 1000, 1)) + " T");
            Line("SOSTENIMIENTO MANUAL: " + sm.Text);
            Line("SOSTENIMIENTO AUTOMÁTICA: " + sw.Text);
            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + ": " + reloadState);
            var model = new SalvageModel();
            model.Refresh(auto);
            Line(model.StatusText);
            Line(model.TeamsText);
            Line(model.PolicyText);
            foreach (SalvageTeamRow row in model.Teams) Line("  " + row.Callsign + ": " + row.PhaseText + " · " + row.DetailText);
            foreach (SalvageSiteRow row in model.Sites.Take(4)) Line("  " + row.Title + ": " + row.ContentsText + " · " + row.StateText + " · " + row.TripText);
            Line(model.SummaryText);
            foreach (string fragment in new[] { "RESTOS EN RUTA Nº", "SALIDA AUTOMÁTICA", "TERMINA DE CARGAR", "EN BASE CENTRAL TRAS", "TRAMPA EXPLOSIVA", "ATAQUE CONTRA RECUPERACIÓN", "SAQUEADOS", "PARTE DE SALVAMENTO" })
            {
                Line(auto.Log.FindLatestContaining(fragment).Message ?? "SIN MENSAJE: " + fragment);
            }

            var map = new LogisticsMapModel();
            map.Refresh(auto);
            var sources = new HashSet<SalvageSource>();
            foreach (SalvageState s in new[] { ms, ss })
            {
                foreach (SalvageSource src in Enum.GetValues(typeof(SalvageSource)))
                {
                    if (s.SitesFrom(src) > 0) sources.Add(src);
                }
            }

            // Lo que queda en Base Central al cierre también está a disposición de la industria.
            foreach (var pair in new[] { (manual, ml), (auto, al) })
            {
                GameCatalog catalog = pair.Item1.Context.Services.Get<GameCatalog>();
                Stockpile stock = pair.Item1.Context.Services.Get<EconomyState>().Base;
                pair.Item2.Scrap += stock.Get(catalog.Items.Require(ItemKeys.Scrap));
                pair.Item2.Parts += stock.Get(catalog.Items.Require(ItemKeys.SpareParts));
            }

            Line("A DISPOSICIÓN DE LA INDUSTRIA CON LO QUE QUEDA EN BASE CENTRAL (MANUAL / AUTOMÁTICA, MÁS LO GASTADO EN MEJORAS): CHATARRA " + F(Math.Round(ml.Scrap)) + " / "
                + F(Math.Round(al.Scrap + al.SpentScrap - al.GrantedScrap)) + " · REPUESTOS " + F(Math.Round(ml.Parts)) + " / " + F(Math.Round(al.Parts + al.SpentParts - al.GrantedParts))
                + " (DESCONTADA LA DOTACIÓN DEL ALTO MANDO PARA EL SEGUNDO EQUIPO: " + F(al.GrantedScrap) + " CHATARRA, " + F(al.GrantedParts) + " REPUESTOS)");
            report.Check("SALVAMENTO: se autoriza solo tras dos emboscadas y registra restos de emboscadas, cortes despejados y patrullas",
                unlockMinute > 0 && ms.TotalSites >= 6 && ss.TotalSites >= 6 && sources.Contains(SalvageSource.Ambush) && sources.Count >= 3);
            report.Check("SALVAMENTO: la columna automática sale a por los restos y recupera; la manual no sale y los restos se saquean",
                ss.TotalMissions >= 6 && ss.TotalRecoveredKg > 1500 && ms.TotalMissions == 0 && ms.TotalRecoveredKg == 0 && ms.TotalLootedKg > ss.TotalLootedKg && ms.TotalExpired > 0);
            report.Check("SALVAMENTO: lo recuperado llega a la industria (más chatarra requisada que sin salidas) y apenas se pierde por capacidad",
                al.Scrap + SpentScrap(al) - al.GrantedScrap > ml.Scrap + 500 && ss.TotalWastedKg <= ss.TotalRecoveredKg * 0.25);
            report.Check("SALVAMENTO: contadores coherentes con el estado (restos, salidas, kg, trampas, ataques e incidencias del plano)",
                auto.Context.Counters.Get(LogisticsCounters.SalvageSites) == ss.TotalSites && auto.Context.Counters.Get(LogisticsCounters.SalvageMissions) == ss.TotalMissions
                && Math.Abs(auto.Context.Counters.Get(LogisticsCounters.SalvageKg) - ss.TotalRecoveredKg) < 1e-6
                && auto.Context.Counters.Get(LogisticsCounters.SalvageTraps) == ss.TotalTraps && auto.Context.Counters.Get(LogisticsCounters.SalvageAttacks) == ss.TotalAttacks
                && alog.Total(MapIncidentKind.Salvage) == ss.TotalSites && alog.Total(MapIncidentKind.Trap) == ss.TotalTraps && alog.Total(MapIncidentKind.SalvageAttack) == ss.TotalAttacks
                && mlog.Total(MapIncidentKind.Salvage) == ms.TotalSites);
            report.Check("SALVAMENTO: el equipo adicional entra en servicio y sale, sin restar entregas al sostenimiento (≥ 90 %, demanda desatendida no peor)",
                ss.Teams.Count >= 2 && (maxAway >= 2 || ss.Teams[1].Missions > 0) && kgAuto >= kgManual * 0.9 && sw.Unmet <= sm.Unmet * 1.05 + 1);
            report.Check("PANEL Y PLANO: panel con equipos, política y restos; el plano marca cada resto y cada equipo fuera",
                model.Visible && model.Sites.Count == ss.Sites.Count && model.Teams.Count == ss.Teams.Count && model.Policy == SalvagePolicy.All
                && map.Salvage.Count == ss.Sites.Count && map.Teams.Count == ss.Teams.Count(t => t.Away) && model.StatusText.StartsWith("SALVAMENTO EN RUTA: ", StringComparison.Ordinal));
            report.Check("SALVAMENTO: gemela guardada a mitad de salida, idéntica hasta el final",
                reloadMatches && auto.ComputeStateHash() == twin.ComputeStateHash());

            long measured = tps * 600L;
            var watchModel = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) new SalvageModel().Refresh(twin);

            watchModel.Stop();
            double msRefresh = watchModel.Elapsed.TotalMilliseconds / 20;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            twin.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE CON SALVAMENTO, 12 ÓRDENES PERMANENTES Y AMENAZA ×2: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · "
                + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO · REFRESCO COMPLETO DEL PANEL (ITINERARIOS RECALCULADOS) "
                + msRefresh.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
            report.Check("SALVAMENTO: coste estable (< 60 µs y < 96 B por ciclo; refresco completo del panel < 25 ms)", usPerTick < 60 && bytesPerTick < 96 && msRefresh < 25);
            manual.Dispose();
            auto.Dispose();
            twin.Dispose();
        }

        /// <summary>Chatarra gastada en mejoras de salvamento (cuenta como chatarra disponible).</summary>
        private static double SpentScrap(SalvageLedger ledger) => ledger.SpentScrap;

        /// <summary>
        /// Minuto 1: centro de rutas, línea de gasóleo, órdenes permanentes y material. Minuto 2: una
        /// cisterna y un camión. Minuto 3: palés y gasóleo de Base Central a cada puesto. Con el
        /// salvamento activo, la política TODO RESTO ACCESIBLE en cuanto se autoriza. Cada 3 h, el
        /// Alto Mando repone palés, cajas y gasóleo; la campaña activa compra mejoras de salvamento
        /// con la chatarra disponible y después se requisa la chatarra y los repuestos de Base Central.
        /// </summary>
        private static void SalvageActionsOf(GameManager g, int minute, bool active, SalvageLedger ledger)
        {
            FleetState fleet = g.Context.Services.Get<FleetState>();
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            GameCatalog catalog = g.Context.Services.Get<GameCatalog>();
            Stockpile stock = eco.Base;
            if (minute == 1)
            {
                UnlockState unlocks = g.Context.Services.Get<UnlockState>();
                unlocks.GrantSilently(RouteNetworkState.Unlock);
                unlocks.GrantSilently("unl.lines.diesel");
                unlocks.GrantSilently(RouteOrderState.Unlock);
                SalvageResupply(catalog, stock, fleet);
                return;
            }

            if (minute == 2)
            {
                g.Enqueue(new OrderVehicleCommand("veh.tanker"));
                g.Enqueue(new OrderVehicleCommand("veh.truck6x6"));
                return;
            }

            if (minute == 3)
            {
                foreach (SectorDefinition sector in catalog.Sectors)
                {
                    g.Enqueue(new CreateRouteOrderCommand(string.Empty, sector.Id, ConvoyKind.Pallets));
                    g.Enqueue(new CreateRouteOrderCommand(string.Empty, sector.Id, ConvoyKind.Fuel));
                }

                return;
            }

            SalvageState salvage = g.Context.Services.Get<SalvageState>();
            if (active && salvage.Policy != SalvagePolicy.All && SalvageSystem.IsUnlocked(g.Context)) g.Enqueue(new SetSalvagePolicyCommand(SalvagePolicy.All));
            if (minute % 180 != 4) return;
            SalvageResupply(catalog, stock, fleet);
            ItemId scrap = catalog.Items.Require(ItemKeys.Scrap);
            ItemId parts = catalog.Items.Require(ItemKeys.SpareParts);
            if (active && SalvageSystem.IsUnlocked(g.Context) && g.Context.Services.Get<UpgradeState>().GetLevel("upg.salvage.team") < 1)
            {
                // Dotación del Alto Mando para el primer equipo adicional: se descuenta de lo requisado al cierre.
                ItemBundle cost = g.Context.Services.Get<UpgradeState>().Evaluate("upg.salvage.team", stock).Cost;
                for (int i = 0; i < cost.Count; i++)
                {
                    double missing = Math.Max(0, cost[i].Amount - stock.Get(cost[i].Item));
                    if (missing <= 0) continue;
                    stock.SetAmount(cost[i].Item, cost[i].Amount);
                    if (cost[i].Item == scrap) ledger.GrantedScrap += missing;
                    if (cost[i].Item == parts) ledger.GrantedParts += missing;
                }
            }

            double scrapLeft = stock.Get(scrap);
            double partsLeft = stock.Get(parts);
            if (active && SalvageSystem.IsUnlocked(g.Context))
            {
                UpgradeState upgrades = g.Context.Services.Get<UpgradeState>();
                foreach (string id in new[] { "upg.salvage.team", "upg.salvage.crane" })
                {
                    if (upgrades.GetLevel(id) >= 1) continue;
                    ItemBundle cost = upgrades.Evaluate(id, stock).Cost;
                    bool afford = true;
                    double costScrap = 0, costParts = 0;
                    for (int i = 0; i < cost.Count; i++)
                    {
                        double have = cost[i].Item == scrap ? scrapLeft : cost[i].Item == parts ? partsLeft : stock.Get(cost[i].Item);
                        if (have + 1e-9 < cost[i].Amount) afford = false;
                        if (cost[i].Item == scrap) costScrap = cost[i].Amount;
                        if (cost[i].Item == parts) costParts = cost[i].Amount;
                    }

                    if (!afford) break;
                    g.Enqueue(new PurchaseUpgradeCommand(id));
                    scrapLeft -= costScrap;
                    partsLeft -= costParts;
                    ledger.Bought.Add(id);
                    ledger.BoughtAt.Add(minute);
                    ledger.SpentScrap += costScrap;
                    ledger.SpentParts += costParts;
                    break;
                }
            }

            // Requisa del Alto Mando para la industria: lo que queda tras las compras del ciclo. La campaña
            // activa reserva la chatarra y los repuestos de la siguiente mejora de salvamento pendiente.
            double keepScrap = 0, keepParts = 0;
            if (active)
            {
                UpgradeState upgrades = g.Context.Services.Get<UpgradeState>();
                foreach (string id in new[] { "upg.salvage.team", "upg.salvage.crane" })
                {
                    if (upgrades.GetLevel(id) >= 1) continue;
                    ItemBundle cost = upgrades.Evaluate(id, stock).Cost;
                    for (int i = 0; i < cost.Count; i++)
                    {
                        if (cost[i].Item == scrap) keepScrap = cost[i].Amount;
                        if (cost[i].Item == parts) keepParts = cost[i].Amount;
                    }

                    break;
                }
            }

            double takeScrap = Math.Max(0, scrapLeft - keepScrap);
            double takeParts = Math.Max(0, partsLeft - keepParts);
            ledger.Scrap += takeScrap;
            ledger.Parts += takeParts;
            stock.SetAmount(scrap, stock.Get(scrap) - takeScrap);
            stock.SetAmount(parts, stock.Get(parts) - takeParts);
        }

        /// <summary>Reposición del Alto Mando para el sostenimiento: palés, cajas de 7,62, componentes y gasóleo (sin chatarra ni repuestos).</summary>
        private static void SalvageResupply(GameCatalog catalog, Stockpile stock, FleetState fleet)
        {
            string[] keys =
            {
                ItemKeys.Pallet762, ItemKeys.Pallet9, ItemKeys.Pallet556, ItemKeys.Pallet127, ItemKeys.PalletAT, ItemKeys.PalletMortar,
                ItemKeys.Explosive, ItemKeys.Box762, "cmp.bearing", "cmp.filter",
            };
            foreach (string key in keys)
            {
                ItemId item = catalog.Items.Require(key);
                stock.SetAmount(item, stock.EffectiveCapacity(item));
            }

            stock.SetAmount(fleet.FuelItem, stock.EffectiveCapacity(fleet.FuelItem));
        }
    }
}
