using System;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Progression.Upgrades;

namespace Retaguardia.Headless
{
    /// <summary>
    /// Escenarios funcionales de extremo a extremo por módulo. Cada versión añade el suyo;
    /// todos usan partidas nuevas creadas con la composición de producción.
    /// </summary>
    internal static partial class FeatureScenarios
    {
        public static void RunAll(Report report, ulong seed)
        {
            CatalogAndUpgrades(report, seed);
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

            report.Check("Catálogo: 6 calibres, 5 vehículos, 6 sectores", catalog.Calibers.Count == 6 && catalog.Vehicles.Count == 5 && catalog.Sectors.Count == 6);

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
                F(eco.Base.Get(scrap)), F(eco.Base.Capacity(scrap)), denied.Status));
            report.Check("Mejoras: dos niveles pagados y capacidad a granel x1.5",
                first.Succeeded && second.Succeeded && Math.Abs(eco.Base.Capacity(scrap) - 750) < 1e-9
                && Math.Abs(eco.Base.Get(scrap) - (340 - expectedSpent)) < 1e-9);
            report.Check("Mejoras: requisito previo bloquea la obra", !denied.Succeeded && denied.Status == PurchaseStatus.RequirementMissing);
            game.Shutdown();
        }
    }
}
