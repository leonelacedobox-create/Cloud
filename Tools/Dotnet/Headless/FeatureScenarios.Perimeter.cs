using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Combat;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int PerimeterDays = 5;

        private static readonly string[] FrontUpgrades = { "upg.front.engineers", "upg.front.tools", "upg.front.tools", "upg.front.optics", "upg.front.optics" };

        /// <summary>Material que el Alto Mando entrega al perímetro fortificado y lo que se ha ordenado con él.</summary>
        private sealed class PerimeterLedger
        {
            public readonly Dictionary<string, double> Delivered = new Dictionary<string, double>();
            public readonly List<string> Orders = new List<string>();
            public int Upgrades;
            public int PostureChanges;
            public double MaxIntensity = 1;
            public double MinSolidity = 1;
            public string MinSolidityAt = string.Empty;
            public int WeakMinutes;
            public int NightMinutes;
            public int DayMinutes;
            public int NightContacts;
            public int DayContacts;
            public int LastContacts;
        }

        /// <summary>
        /// 0.0.41: estructura del perímetro en flujo real. Tres campañas de cinco días con la misma
        /// semilla y amenaza ×2. El enlace con los sectores se establece en el minuto 1. La columna
        /// DESATENDIDA no da órdenes y suspende el mantenimiento automático del Aeródromo. La columna
        /// FORTIFICADA recibe del Alto Mando el material de las doce posiciones sin construir y de las
        /// mejoras del frente (una sección más de zapadores, herramienta y visores), las ordena una por
        /// minuto y pone en MÁXIMA ALERTA cada noche el sector más débil. La gemela sigue a la
        /// fortificada y se guarda y carga a mitad de campaña con obras en curso. Compara solidez,
        /// integridad, contactos a corta distancia, posiciones inutilizadas y flancos expuestos;
        /// comprueba contadores, partes de situación, postura sobre el consumo de los puestos, panel
        /// FRENTE, gemela y coste por ciclo.
        /// </summary>
        private static void Perimeter(Report report, ulong seed)
        {
            GameManager loose = Program.NoUpkeep(Program.CreateGame(seed));
            loose.Start();
            GameManager strong = Program.NoUpkeep(Program.CreateGame(seed));
            strong.Start();
            GameManager twin = Program.NoUpkeep(Program.CreateGame(seed));
            twin.Start();
            var threat = new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, 2.0) };
            foreach (GameManager g in new[] { loose, strong, twin })
            {
                g.Context.Modifiers.SetSource("scenario.threat", threat);
                g.Step(1);
            }

            var fortified = new Dictionary<GameManager, bool> { [loose] = false, [strong] = true, [twin] = true };
            var ledgers = new Dictionary<GameManager, PerimeterLedger> { [loose] = new PerimeterLedger(), [strong] = new PerimeterLedger(), [twin] = new PerimeterLedger() };
            int tps = strong.Config.TicksPerSecond;
            int linkMinute = -1;
            string linkReport = string.Empty;
            bool reloaded = false, reloadMatches = false;
            int reloadMinute = -1;
            string reloadState = string.Empty;
            int builtAtLink = 0;

            for (int minute = 1; minute <= PerimeterDays * 1440; minute++)
            {
                foreach (GameManager g in new[] { loose, strong, twin }) PerimeterActionsOf(g, minute, fortified[g], ledgers[g]);
                loose.Step(tps);
                strong.Step(tps);
                twin.Step(tps);
                foreach (GameManager g in new[] { loose, strong })
                {
                    PerimeterState p = g.Context.Services.Get<PerimeterState>();
                    PerimeterLedger l = ledgers[g];
                    if (!p.Active) continue;
                    FrontSector weakest = p.Weakest;
                    if (weakest.Solidity < l.MinSolidity)
                    {
                        l.MinSolidity = weakest.Solidity;
                        l.MinSolidityAt = weakest.Callsign + " (MIN " + minute + ")";
                    }

                    if (p.Sectors.Any(s => s.Weak)) l.WeakMinutes++;
                    int fresh = p.TotalContacts - l.LastContacts;
                    l.LastContacts = p.TotalContacts;
                    if (g.CurrentPhase == DayPhase.Night)
                    {
                        l.NightMinutes++;
                        l.NightContacts += fresh;
                    }
                    else if (g.CurrentPhase == DayPhase.Day)
                    {
                        l.DayMinutes++;
                        l.DayContacts += fresh;
                    }
                    OutpostState outposts = g.Context.Services.Get<OutpostState>();
                    foreach (FrontSector s in p.Sectors) l.MaxIntensity = Math.Max(l.MaxIntensity, outposts.Of(s.Sector).Intensity);
                }

                if (linkMinute < 0 && strong.Context.Services.Get<PerimeterState>().Active)
                {
                    linkMinute = minute;
                    linkReport = strong.Log.FindLatestContaining("ENLACE ESTABLECIDO CON LAS GUARNICIONES").Message ?? string.Empty;
                    builtAtLink = strong.Context.Services.Get<PerimeterState>().BuiltCount;
                }

                if (!reloaded && minute >= 2 * 1440 + 600)
                {
                    PerimeterState tp = twin.Context.Services.Get<PerimeterState>();
                    if (tp.ActiveJobs > 0 || minute >= (PerimeterDays - 1) * 1440)
                    {
                        reloaded = true;
                        reloadMinute = minute;
                        reloadState = tp.ActiveJobs + " OBRAS EN CURSO · " + tp.TotalContacts + " CONTACTOS · " + tp.BuiltCount + " POSICIONES CONSTRUIDAS · "
                            + tp.Sectors.Count(s => s.Posture != SectorPosture.Normal) + " SECTORES EN ALERTA";
                        var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                        saves.Save(twin, SaveReason.Manual);
                        LoadOutcome load = saves.Load(cfg =>
                        {
                            GameManager fresh = Program.NoUpkeep(Program.CreateGameUnstarted(cfg));
                            fresh.Context.Modifiers.SetSource("scenario.threat", threat);
                            return fresh;
                        }, twin.Config);
                        PerimeterState restored = load.Game != null ? load.Game.Context.Services.Get<PerimeterState>() : null;
                        bool loaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0;
                        bool sameHash = loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                        bool sameState = restored != null && restored.ActiveJobs == tp.ActiveJobs && restored.TotalContacts == tp.TotalContacts
                            && Math.Abs(restored.Weakest.Solidity - tp.Weakest.Solidity) < 1e-12;
                        reloadMatches = loaded && sameHash && sameState;
                        if (!reloadMatches) reloadState += " · CARGA " + load.Status + " " + string.Join(" | ", load.Warnings) + (sameHash ? string.Empty : " · HUELLA DISTINTA") + (sameState ? string.Empty : " · ESTADO DISTINTO");
                        PerimeterLedger twinLedger = ledgers[twin];
                        twin.Dispose();
                        twin = load.Game;
                        fortified[twin] = true;
                        ledgers[twin] = twinLedger;
                    }
                }
            }

            PerimeterState pl = loose.Context.Services.Get<PerimeterState>();
            PerimeterState ps = strong.Context.Services.Get<PerimeterState>();
            PerimeterLedger ll = ledgers[loose];
            PerimeterLedger ls = ledgers[strong];
            double closeL = pl.TotalContacts > 0 ? pl.TotalClose / (double)pl.TotalContacts : 0;
            double closeS = ps.TotalContacts > 0 ? ps.TotalClose / (double)ps.TotalContacts : 0;
            double integrityL = pl.Sectors.Average(s => s.Integrity);
            double integrityS = ps.Sectors.Average(s => s.Integrity);
            int disabledL = pl.Sectors.Sum(s => s.Positions.Count(p => p.Disabled));
            int disabledS = ps.Sectors.Sum(s => s.Positions.Count(p => p.Disabled));
            int unbuilt = strong.Context.Services.Get<GameCatalog>().Perimeters.Sum(p => p.Positions.Count(x => !x.Built));

            Line("ENLACE EN EL MIN " + linkMinute + ": " + linkReport);
            foreach (var pair in new[] { ("DESATENDIDA", pl, ll, closeL, integrityL, disabledL), ("FORTIFICADA", ps, ls, closeS, integrityS, disabledS) })
            {
                PerimeterState p = pair.Item2;
                Line(pair.Item1 + ": " + p.TotalContacts + " CONTACTOS (" + p.TotalClose + " A CORTA DISTANCIA, " + PerimeterState.Percent(pair.Item4) + ") · " + p.TotalInfected
                    + " INFECTADOS · DESGASTE " + F(Math.Round(p.TotalWear)) + " · REPUESTO " + F(Math.Round(p.TotalRepaired)) + " · " + p.BuiltCount + " DE " + p.PositionCount
                    + " POSICIONES · " + pair.Item6 + " INUTILIZADAS AL CIERRE (" + p.TotalDisabled + " EN CAMPAÑA) · INTEGRIDAD MEDIA " + PerimeterState.Percent(pair.Item5)
                    + " · SOLIDEZ MÍNIMA " + PerimeterState.Percent(pair.Item3.MinSolidity) + " EN " + pair.Item3.MinSolidityAt + " · " + pair.Item3.WeakMinutes + " MIN CON ALGÚN SECTOR DÉBIL");
                Line("   " + string.Join(" · ", p.Sectors.Select(s => s.Callsign + " " + PerimeterState.Percent(s.Solidity) + "/" + PerimeterState.Percent(s.Integrity) + " " + s.Contacts + "C")));
            }

            double nightRate = (ll.NightContacts + ls.NightContacts) / Math.Max(1.0, (ll.NightMinutes + ls.NightMinutes) / 60.0);
            double dayRate = (ll.DayContacts + ls.DayContacts) / Math.Max(1.0, (ll.DayMinutes + ls.DayMinutes) / 60.0);
            Line("CONTACTOS POR HORA EN EL PERÍMETRO: DE NOCHE " + nightRate.ToString("0.00", CultureInfo.InvariantCulture) + " · DE DÍA " + dayRate.ToString("0.00", CultureInfo.InvariantCulture));
            Line("MATERIAL DEL ALTO MANDO PARA EL PERÍMETRO FORTIFICADO: " + string.Join(" · ", ls.Delivered.Select(kv => kv.Key + " " + F(Math.Round(kv.Value)))) + " · " + ls.Upgrades
                + " MEJORAS · " + ls.Orders.Count + " OBRAS ORDENADAS · " + ls.PostureChanges + " CAMBIOS DE POSTURA · CONSUMO MÁXIMO DE UN PUESTO ×" + ls.MaxIntensity.ToString("0.##", CultureInfo.InvariantCulture));
            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + ": " + reloadState);
            Line(ps.LastSitrep);
            foreach (string fragment in new[] { "POSICIÓN CONSTRUIDA", "POR DEBAJO DEL MÍNIMO", "POSICIÓN INUTILIZADA", "INFILTRACIÓN POR ", "CONTACTO A CORTA DISTANCIA", "MÁXIMA ALERTA" })
            {
                string msg = strong.Log.FindLatestContaining(fragment).Message ?? loose.Log.FindLatestContaining(fragment).Message;
                Line(msg ?? "SIN MENSAJE: " + fragment);
            }

            var model = new PerimeterModel();
            model.Select("sec.central_hospital");
            model.Refresh(strong);
            Line(model.StatusText);
            PerimeterSectorRow hc = model.Selected;
            if (hc != null)
            {
                Line(hc.Title + " · " + hc.SolidityText + " · " + hc.FlankText + " · " + hc.PostureText + " · " + hc.SupplyText);
                Line("   " + hc.ThreatText + " · " + hc.ContactsText + " · " + hc.JobsText);
            }

            foreach (PerimeterApproachRow a in model.Approaches) Line("   " + a.Title + ": " + a.ValuesText + " · " + a.StrengthText);
            foreach (string c in model.Contacts.Take(3)) Line("   " + c);
            Line(model.SummaryText);
            var tabs = new TabsModel();
            tabs.Refresh(strong.Context.Services.Get<UnlockState>());

            bool countersL = loose.Context.Counters.Get(CombatCounters.Contacts) == pl.TotalContacts && loose.Context.Counters.Get(CombatCounters.Infected) == pl.TotalInfected
                && loose.Context.Counters.Get(CombatCounters.PositionsDisabled) == pl.TotalDisabled && loose.Context.Counters.Get(CombatCounters.Sitreps) == pl.TotalSitreps;
            bool countersS = strong.Context.Counters.Get(CombatCounters.Contacts) == ps.TotalContacts && strong.Context.Counters.Get(CombatCounters.CloseContacts) == ps.TotalClose
                && strong.Context.Counters.Get(CombatCounters.PositionsBuilt) == ps.TotalBuilt && Math.Abs(strong.Context.Counters.Get(CombatCounters.Wear) - ps.TotalWear) < 1e-6
                && Math.Abs(strong.Context.Counters.Get(CombatCounters.Repaired) - ps.TotalRepaired) < 1e-6;

            report.Check("PERÍMETRO: enlace con los seis sectores en el minuto 1, 44 posiciones y " + builtAtLink + " construidas, parte con el frente y el sector más débil",
                linkMinute > 0 && linkMinute <= 2 && ps.Sectors.Count == 6 && ps.PositionCount == 44 && builtAtLink == 44 - unbuilt
                && linkReport.Contains("6 SECTORES") && linkReport.Contains("SECTOR MÁS DÉBIL"));
            report.Check("PERÍMETRO: contactos en flujo real en todos los sectores, más de noche, con partes de situación a las 0600 y 1800",
                pl.TotalContacts >= 60 && ps.TotalContacts >= 60 && nightRate > dayRate * 1.4 && pl.Sectors.All(s => s.Contacts > 0) && ps.Sectors.All(s => s.Contacts > 0)
                && pl.TotalSitreps == PerimeterDays * 2 && ps.TotalSitreps == PerimeterDays * 2 && ps.LastSitrep.StartsWith("PARTE DE SITUACIÓN DEL PERÍMETRO", StringComparison.Ordinal));
            report.Check("PERÍMETRO: contadores coherentes con el estado (contactos, corta distancia, infectados, desgaste, reparación, construidas, inutilizadas, partes)",
                countersL && countersS);
            report.Check("FORTIFICADA: las doce posiciones construidas con el material entregado y las mejoras compradas",
                ps.BuiltCount == 44 && ps.TotalBuilt == unbuilt && ls.Orders.Count == unbuilt && ls.Upgrades == FrontUpgrades.Length && ps.ExtraCrews == 1
                && strong.Context.Services.Get<EconomyState>().Base.Get(strong.Context.Services.Get<EconomyState>().Catalog.Require(ItemKeys.Scrap)) >= 0);
            report.Check("FORTIFICADA: más sólida e íntegra que la desatendida, con menos contactos a corta distancia y menos posiciones inutilizadas",
                ps.Weakest.Solidity > pl.Weakest.Solidity + 0.05 && integrityS > integrityL && closeS < closeL && ps.TotalDisabled <= pl.TotalDisabled && ls.MinSolidity >= ll.MinSolidity);
            report.Check("DESATENDIDA: sin mantenimiento el Aeródromo se debilita y expone los flancos de sus vecinos con parte prioritario",
                ll.WeakMinutes > 0 && pl.TotalDisabled > 0 && loose.Log.FindLatestContaining("POR DEBAJO DEL MÍNIMO").IsValid);
            report.Check("POSTURA: máxima alerta nocturna en el sector más débil, consumo del puesto ×1.6 y vuelta a vigilancia normal al amanecer",
                ls.PostureChanges >= 2 * (PerimeterDays - 1) && Math.Abs(ls.MaxIntensity - 1.6) < 1e-9 && Math.Abs(ll.MaxIntensity - 1) < 1e-9);
            report.Check("PESTAÑA FRENTE: disponible con el enlace; tarjetas de los seis sectores, accesos y posiciones del sector seleccionado y contactos recientes",
                tabs.Get(CommandTab.Front).Available && model.Visible && model.Sectors.Count == 6 && hc != null && model.Approaches.Count == ps.Find("sec.central_hospital").Approaches.Count
                && model.Positions.Count == ps.Find("sec.central_hospital").Positions.Count && model.Contacts.Count > 0 && model.StatusText.StartsWith("PERÍMETRO: 6 SECTORES", StringComparison.Ordinal));
            report.Check("PERÍMETRO: gemela guardada con obras en curso y postura de alerta, idéntica hasta el final",
                reloadMatches && strong.ComputeStateHash() == twin.ComputeStateHash());

            long measured = tps * 1440L;
            var watchModel = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) new PerimeterModel().Refresh(twin);
            watchModel.Stop();
            double msRefresh = watchModel.Elapsed.TotalMilliseconds / 20;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            twin.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE CON EL PERÍMETRO FORTIFICADO Y AMENAZA ×2: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · "
                + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO · REFRESCO COMPLETO DE LA PESTAÑA " + msRefresh.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
            report.Check("PERÍMETRO: coste estable (< 40 µs y < 64 B por ciclo; refresco completo de la pestaña < 10 ms)", usPerTick < 40 && bytesPerTick < 64 && msRefresh < 10);
            loose.Dispose();
            strong.Dispose();
            twin.Dispose();
        }

        /// <summary>
        /// Minuto 1: centro de rutas y enlace con los sectores; la desatendida suspende el
        /// mantenimiento del Aeródromo. La fortificada recibe en el minuto 2 el material de las
        /// mejoras del frente y las compra una por minuto; después recibe el material de cada
        /// posición sin construir y la ordena, una por minuto. Cada día a las 2000 pone en MÁXIMA
        /// ALERTA el sector más débil y a las 0600 lo devuelve a VIGILANCIA NORMAL.
        /// </summary>
        private static void PerimeterActionsOf(GameManager g, int minute, bool fortified, PerimeterLedger ledger)
        {
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            GameCatalog catalog = g.Context.Services.Get<GameCatalog>();
            PerimeterState perimeter = g.Context.Services.Get<PerimeterState>();
            if (minute == 1)
            {
                UnlockState unlocks = g.Context.Services.Get<UnlockState>();
                unlocks.GrantSilently(RouteNetworkState.Unlock);
                unlocks.GrantSilently(PerimeterState.Unlock);
                return;
            }

            if (!perimeter.Active) return;
            if (!fortified)
            {
                if (minute == 3) g.Enqueue(new SetAutoRepairCommand("sec.airfield", false));
                return;
            }

            int step = minute - 2;
            if (step >= 0 && step < FrontUpgrades.Length)
            {
                UpgradeDefinition def = catalog.Upgrades.Require(FrontUpgrades[step]);
                UpgradeState upgrades = g.Context.Services.Get<UpgradeState>();
                ItemBundle cost = upgrades.Evaluate(def.Id, eco.Base).Cost;
                Deliver(eco, ledger, cost);
                var buy = new PurchaseUpgradeCommand(def.Id);
                g.Enqueue(buy);
                ledger.Upgrades++;
                return;
            }

            int index = step - FrontUpgrades.Length;
            if (index >= 0)
            {
                int k = 0;
                foreach (PerimeterDefinition p in catalog.Perimeters)
                {
                    foreach (FieldPositionDefinition pos in p.Positions)
                    {
                        if (pos.Built) continue;
                        if (k++ != index) continue;
                        Deliver(eco, ledger, pos.Cost);
                        g.Enqueue(new OrderFortificationCommand(pos.Id));
                        ledger.Orders.Add(pos.Id);
                        return;
                    }
                }
            }

            CampaignTime now = g.CurrentTime;
            if (now.Minute != 0) return;
            if (now.Hour == 20)
            {
                FrontSector weakest = perimeter.Weakest;
                g.Enqueue(new SetSectorPostureCommand(weakest.Sector.Id, SectorPosture.Maximum));
                ledger.PostureChanges++;
            }
            else if (now.Hour == 6)
            {
                foreach (FrontSector s in perimeter.Sectors)
                {
                    if (s.Posture == SectorPosture.Normal) continue;
                    g.Enqueue(new SetSectorPostureCommand(s.Sector.Id, SectorPosture.Normal));
                    ledger.PostureChanges++;
                }
            }
        }

        private static void Deliver(EconomyState eco, PerimeterLedger ledger, ItemBundle cost)
        {
            for (int i = 0; i < cost.Count; i++)
            {
                eco.Base.Add(cost[i].Item, cost[i].Amount);
                string name = eco.Catalog[cost[i].Item].Name;
                ledger.Delivered.TryGetValue(name, out double had);
                ledger.Delivered[name] = had + cost[i].Amount;
            }
        }
    }
}
