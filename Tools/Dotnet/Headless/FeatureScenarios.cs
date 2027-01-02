using System;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Events;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    /// <summary>
    /// Escenarios funcionales de extremo a extremo por módulo. Cada versión añade el suyo;
    /// todos usan partidas nuevas creadas con la composición de producción.
    /// </summary>
    internal static partial class FeatureScenarios
    {
        /// <summary>Escenarios en orden de versión; <paramref name="only"/> restringe a uno por nombre (--only).</summary>
        public static void RunAll(Report report, ulong seed, string only = null)
        {
            var scenarios = new (string Name, Action<Report, ulong> Run)[]
            {
                (nameof(CatalogAndUpgrades), CatalogAndUpgrades),
                (nameof(SaveAndOffline), SaveAndOffline),
                (nameof(EventsAndUnlocks), EventsAndUnlocks),
                (nameof(CommandCenter), CommandCenter),
                (nameof(ManualProduction), ManualProduction),
                (nameof(Storage), Storage),
                (nameof(RecipeChain), RecipeChain),
                (nameof(Phase1Campaign), Phase1Campaign),
                (nameof(AutomaticLines), AutomaticLines),
                (nameof(FoundryAndRefinery), FoundryAndRefinery),
                (nameof(HeavyLines), HeavyLines),
                (nameof(ExplosivesPlant), ExplosivesPlant),
                (nameof(PowerGrid), PowerGrid),
                (nameof(Maintenance), Maintenance),
                (nameof(ProductionQueues), ProductionQueues),
                (nameof(CasingRecycling), CasingRecycling),
                (nameof(Palletizing), Palletizing),
                (nameof(FactoryPlan), FactoryPlan),
                (nameof(Plants), Plants),
                (nameof(Fuel), Fuel),
                (nameof(Workshop), Workshop),
                (nameof(Diagnostics), Diagnostics),
                (nameof(Phase2Campaign), Phase2Campaign),
                (nameof(RouteNetwork), RouteNetwork),
                (nameof(Fleet), Fleet),
                (nameof(Convoys), Convoys),
                (nameof(CargoMix), CargoMix),
                (nameof(RouteRisk), RouteRisk),
                (nameof(Escorts), Escorts),
                (nameof(ForwardDepots), ForwardDepots),
                (nameof(StandingOrders), StandingOrders),
                (nameof(Airlift), Airlift),
                (nameof(FleetRepair), FleetRepair),
                (nameof(LogisticsMap), LogisticsMap),
                (nameof(RoadWorks), RoadWorks),
                (nameof(Salvage), Salvage),
                (nameof(TransitRadio), TransitRadio),
                (nameof(Phase3Campaign), Phase3Campaign),
                (nameof(Perimeter), Perimeter),
                (nameof(Garrison), Garrison),
                (nameof(Personnel), Personnel),
                (nameof(Threat), Threat),
                (nameof(Ammunition), Ammunition),
                (nameof(SectorStatus), SectorStatus),
                (nameof(Recovery), Recovery),
                (nameof(Endurance), Endurance),
                (nameof(FireSupport), FireSupport),
                (nameof(Fatigue), Fatigue),
                (nameof(Strategic), Strategic),
                (nameof(FrontMonitor), FrontMonitor),
                (nameof(Alerts), Alerts),
                (nameof(Evacuation), Evacuation),
                (nameof(Phase4Campaign), Phase4Campaign),
                (nameof(RearStaff), RearStaff),
                (nameof(RearVeterancy), RearVeterancy),
                (nameof(Morale), Morale),
                (nameof(Research), Research),
                (nameof(Prestige), Prestige),
                (nameof(Doctrine), Doctrine),
                (nameof(DoctrineTree), DoctrineTree),
                (nameof(Cadre), Cadre),
                (nameof(Honours), Honours),
                (nameof(Executive), Executive),
                (nameof(Incidents), Incidents),
                (nameof(Recon), Recon),
                (nameof(DoctrineBoard), DoctrineBoard),
                (nameof(Contracts), Contracts),
                (nameof(Phase5Campaign), Phase5Campaign),
                (nameof(CommandSettings), CommandSettings),
                (nameof(AudioNetwork), AudioNetwork),
                (nameof(RadioConsole), RadioConsole),
                (nameof(Trends), Trends),
                (nameof(Glossary), Glossary),
                (nameof(Instruction), Instruction),
                (nameof(Notices), Notices),
                (nameof(Palette), Palette),
                (nameof(Performance), Performance),
                (nameof(CampaignRecord), CampaignRecord),
                (nameof(MapWeather), MapWeather),
                (nameof(Emergency), Emergency),
                (nameof(Transfer), Transfer),
                (nameof(Viewports), Viewports),
                (nameof(PhaseSix), PhaseSix),
                (nameof(EarlyPhase), EarlyPhase),
                (nameof(MidPhase), MidPhase),
                (nameof(LatePhase), LatePhase),
                (nameof(Exploits), Exploits),
                (nameof(Stress), Stress),
                (nameof(Calibers), Calibers),
                (nameof(Absence), Absence),
                (nameof(Persistence), Persistence),
                (nameof(Wording), Wording),
                (nameof(Scenarios), Scenarios),
            };
            foreach (var s in scenarios)
            {
                if (only != null && !Array.Exists(only.Split(','), n => string.Equals(n.Trim(), s.Name, StringComparison.OrdinalIgnoreCase))) continue;
                IntegrityWatch.Close();
                IntegrityWatch.Scenario = s.Name;
                s.Run(report, seed);
                IntegrityWatch.Close();
            }
        }

        private static void Line(string text) => Console.WriteLine("   " + text);

        private static string F(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

        /// <summary>0.0.3: catálogo JSON validado y órdenes de obra que alteran capacidades.</summary>
        private static void CatalogAndUpgrades(Report report, ulong seed)
        {
            GameCatalog catalog = GameCatalog.LoadDefault();
            Line("CATÁLOGO (" + catalog.Origin + "): " + catalog.Summary());
            foreach (CaliberDefinition c in catalog.Calibers)
            {
                ItemDefinition box = catalog.Items[c.BoxItem];
                Line(string.Format(CultureInfo.InvariantCulture, "  CALIBRE {0,-26} {1,5} UDS/CAJA {2,6} KG/CAJA  DAÑO {3,5}  PERF {4:0.00}",
                    c.Name, c.RoundsPerBox, F(box.UnitMassKg), F(c.DamagePerRound), c.Penetration));
            }

            foreach (VehicleDefinition v in catalog.Vehicles)
            {
                Line(string.Format(CultureInfo.InvariantCulture, "  VEHÍCULO {0,-24} {1,6} KG {2,4} KM/H {3,5} L/100KM  BLINDAJE {4:0.00}",
                    v.Name, F(v.PayloadKg), F(v.SpeedKmh), F(v.FuelPer100Km), v.Armor));
            }

            foreach (SectorDefinition s in catalog.Sectors)
            {
                Line(string.Format(CultureInfo.InvariantCulture, "  SECTOR {0,-2} {1,-22} {2,4} KM  AMENAZA x{3:0.00}  {4}",
                    s.Callsign, s.Name, F(s.DistanceKm), s.ThreatLevel, s.BonusText));
            }

            report.Check("Catálogo: 6 calibres, 6 vehículos, 6 sectores", catalog.Calibers.Count == 6 && catalog.Vehicles.Count == 6 && catalog.Sectors.Count == 6);

            GameManager game = Program.CreateGame(seed);
            game.Start();
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            ItemId scrap = catalog.Items.Require(ItemKeys.Scrap);
            game.Enqueue(new GrantItemsCommand(EconomyState.BaseLocationId,
                ItemBundle.Single(scrap, 300), "ASIGNACIÓN DEL ALTO MANDO"));
            var first = new PurchaseUpgradeCommand("upg.yard.bulk");
            var second = new PurchaseUpgradeCommand("upg.yard.bulk");
            var denied = new PurchaseUpgradeCommand("upg.manual.press");
            game.Enqueue(first);
            game.Enqueue(second);
            game.Enqueue(denied);
            game.Step(10);
            double expectedSpent = 60 + 60 * 1.55;
            Line(string.Format(CultureInfo.InvariantCulture, "  OBRAS: PATIO NIVEL {0}; CHATARRA {1}/{2}; PRENSA: {3}",
                game.Context.Services.Get<UpgradeState>().GetLevel("upg.yard.bulk"),
                F(eco.Base.Get(scrap)), F(eco.Base.Capacity(scrap)), denied.Status == PurchaseStatus.RequirementMissing ? "DENEGADA, REQUISITO PENDIENTE" : denied.Status.ToString().ToUpperInvariant()));
            report.Check("Mejoras: dos niveles pagados y capacidad a granel x1.5",
                first.Succeeded && second.Succeeded && Math.Abs(eco.Base.Capacity(scrap) - 750) < 1e-9
                && Math.Abs(eco.Base.Get(scrap) - (340 - expectedSpent)) < 1e-9);
            report.Check("Mejoras: requisito previo bloquea la obra", !denied.Succeeded && denied.Status == PurchaseStatus.RequirementMissing);
            game.Shutdown();
        }

        /// <summary>0.0.4: archivo de campaña, restauración exacta y progreso fuera de línea.</summary>
        private static void SaveAndOffline(Report report, ulong seed)
        {
            DateTime now = new DateTime(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc);
            var storage = new MemorySaveStorage();
            var service = new SaveGameService(storage, new SaveOptions(), () => now);

            GameManager played = Program.CreateGame(seed);
            played.Start();
            played.Step(6 * 3600 * 10 / 60);
            service.Save(played, SaveReason.Manual);
            storage.TryRead("save", out string text);
            Line(string.Format(CultureInfo.InvariantCulture, "  ARCHIVO: {0} BYTES, CICLO {1}, {2}",
                text.Length, played.Engine.CompletedTicks, played.CurrentTime));

            LoadOutcome same = service.Load(cfg => Program.CreateGameUnstarted(cfg), new GameConfig());
            bool exact = same.Game != null && same.Game.ComputeStateHash() == played.ComputeStateHash();
            report.Check("Archivo: restauración con huella idéntica", exact);

            now = now.AddHours(8);
            LoadOutcome later = service.Load(cfg => Program.CreateGameUnstarted(cfg), new GameConfig());
            played.Step(later.Offline != null ? later.Offline.Ticks : 0);
            Line("  " + (later.Offline != null ? later.Offline.Summary : "SIN RECUPERACIÓN"));
            report.Check("Ausencia de 8 h: 288000 ciclos y misma huella que jugar a x1",
                later.Offline != null && later.Offline.Ticks == 8 * 3600 * 10 && later.Game.ComputeStateHash() == played.ComputeStateHash());

            storage.Overwrite("save", text.Substring(0, text.Length / 2));
            LoadOutcome corrupt = service.Load(cfg => Program.CreateGameUnstarted(cfg), new GameConfig());
            report.Check("Archivo truncado: rechazado por integridad y apartado", corrupt.Status == LoadStatus.Failed && corrupt.QuarantinedAs != null);
            played.Shutdown();
        }

        /// <summary>0.0.5: bus de eventos, contadores de campaña y autorizaciones por condiciones.</summary>
        private static void EventsAndUnlocks(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            EventBuffer<DayPhaseChanged> phases = game.Context.Events.CreateBuffer<DayPhaseChanged>(64);
            EventBuffer<UnlockGranted> unlocks = game.Context.Events.CreateBuffer<UnlockGranted>(64);
            game.Start();
            game.Step(game.Calendar.TicksForCampaignSeconds(CampaignTime.SecondsPerDay));
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            game.Enqueue(new GrantItemsCommand(EconomyState.BaseLocationId,
                ItemBundle.Single(eco.Catalog.Require(ItemKeys.Scrap), 160), "RECUPERACIÓN EN ZONA INDUSTRIAL"));
            game.Step(20);
            var granted = new System.Collections.Generic.List<UnlockGranted>();
            unlocks.Drain(granted);
            foreach (UnlockGranted g in granted)
            {
                Line("  AUTORIZACIÓN: " + g.Name + " (" + g.UnlockId + ")");
            }

            Line(string.Format(CultureInfo.InvariantCulture, "  EVENTOS PUBLICADOS: {0}; CAMBIOS DE FASE EN COLA: {1}; NOCHES: {2}",
                game.Context.Events.TotalPublished, phases.Count, game.Context.Counters.Get("cal.nights")));
            UnlockState state = game.Context.Services.Get<UnlockState>();
            report.Check("Eventos: 4 cambios de fase por jornada al búfer de presentación", phases.Count == 4);
            report.Check("Autorizaciones: guardia nocturna, obras (con la sección LOGÍSTICA encadenada) y cuadrillas",
                state.IsUnlocked("unl.night.watch") && state.IsUnlocked("unl.storage.works") && state.IsUnlocked("unl.tab.logistics")
                && state.IsUnlocked("unl.salvage.crews") && granted.Count == 4);
            game.Shutdown();
        }
    }
}
