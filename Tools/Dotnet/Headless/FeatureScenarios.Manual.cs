using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Manual;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        /// <summary>
        /// 0.0.7: un operador disciplinado mantiene los puestos manuales con órdenes cada
        /// minuto de campaña durante 8 h: recolección continua, cajas vacías bajo demanda,
        /// prensa 9 mm mientras haya latón y empaquetado al completar 1000 cartuchos.
        /// Se comprueba la cadena completa y la continuidad exacta tras guardar a mitad.
        /// </summary>
        private static void ManualProduction(Report report, ulong seed)
        {
            const int Minutes = 8 * 60;
            GameManager game = Program.CreateGame(seed);
            game.Start();
            GameManager twin = null;
            long rifleAt = -1;
            int ordersIssued = 0;
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            for (int minute = 0; minute < Minutes; minute++)
            {
                ordersIssued += Operate(game);
                if (twin != null) Operate(twin);
                game.Step(game.Config.TicksPerSecond);
                if (twin != null) twin.Step(twin.Config.TicksPerSecond);
                if (rifleAt < 0 && Unlocked(game, "unl.press.rifle")) rifleAt = minute + 1;
                if (minute == Minutes / 2)
                {
                    saves.Save(game, SaveReason.Manual);
                    twin = saves.Load(cfg => Program.CreateGameUnstarted(cfg), new GameConfig()).Game;
                }
            }

            EconomyState eco = game.Context.Services.Get<EconomyState>();
            ManualProductionState manual = game.Context.Services.Get<ManualProductionState>();
            foreach (ManualStation s in manual.Stations)
            {
                Line(string.Format(CultureInfo.InvariantCulture, "PUESTO {0,-26} CICLOS {1,4}  ESTADO {2,-8} {3}",
                    s.Recipe.Name, s.CyclesCompleted, s.Status, s.BlockDetail));
            }

            double boxes = game.Context.Counters.Get(ProductionCounters.Boxes);
            double rounds = game.Context.Counters.Get(ProductionCounters.Rounds);
            Line(string.Format(CultureInfo.InvariantCulture,
                "8 H DE TALLER: {0} ÓRDENES, {1} CARTUCHOS, {2} CAJAS CERRADAS, PRENSA 5.56 AUTORIZADA EN EL MINUTO {3}. EXISTENCIAS: {4} KG CHATARRA, {5} KG LATÓN, {6} KG PÓLVORA",
                ordersIssued, rounds, boxes, rifleAt,
                F(eco.Base.Get(eco.Catalog.Require(ItemKeys.Scrap))), F(eco.Base.Get(eco.Catalog.Require(ItemKeys.Brass))),
                F(eco.Base.Get(eco.Catalog.Require(ItemKeys.Powder)))));

            report.Check("Producción manual: cadena chatarra → cartuchos → cajas (≥ 3 cajas en 8 h)", boxes >= 3);
            report.Check("Producción manual: prensa 5.56 autorizada tras 2 cajas", rifleAt > 0 && manual.Stations[3].CyclesCompleted > 0);
            report.Check("Producción manual: sin pérdidas por almacén lleno", game.Context.Counters.Get(ProductionCounters.Wasted) <= 0);
            report.Check("Producción manual: continuidad exacta tras guardar a mitad de ciclo",
                twin != null && twin.ComputeStateHash() == game.ComputeStateHash());
            twin?.Dispose();
            game.Dispose();
        }

        /// <summary>Política del operador: devuelve cuántas órdenes emitió.</summary>
        private static int Operate(GameManager game)
        {
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            ManualProductionState manual = game.Context.Services.Get<ManualProductionState>();
            Stockpile b = eco.Base;
            int orders = 0;
            orders += Keep(game, manual, "rec.manual.scrap", b.FillRatio(eco.Catalog.Require(ItemKeys.Scrap)) < 0.7 ? 10 : 0);
            orders += Keep(game, manual, "rec.manual.crate", b.Get(eco.Catalog.Require(ItemKeys.EmptyCrate)) < 2 ? 2 : 0);
            bool rifle = Unlocked(game, "unl.press.rifle");
            orders += Keep(game, manual, "rec.manual.press.9mm", b.Get(eco.Catalog.Require(ItemKeys.Brass)) >= 2 ? 3 : 0);
            orders += Keep(game, manual, "rec.manual.press.556", rifle && b.Get(eco.Catalog.Require(ItemKeys.Brass)) >= 4 ? 1 : 0);
            orders += Keep(game, manual, "rec.manual.pack.9mm", b.Get(eco.Catalog.Require(ItemKeys.Ammo9)) >= 1000 ? 1 : 0);
            orders += Keep(game, manual, "rec.manual.pack.556", rifle && b.Get(eco.Catalog.Require(ItemKeys.Ammo556)) >= 840 ? 1 : 0);
            return orders;
        }

        private static int Keep(GameManager game, ManualProductionState manual, string id, int target)
        {
            ManualStation s;
            if (target <= 0 || !manual.TryGet(id, out s) || s.Pending >= target) return 0;
            game.Enqueue(new ManualOrderCommand(id, target - s.Pending));
            return 1;
        }

        private static bool Unlocked(GameManager game, string id)
        {
            IUnlockQuery q;
            return game.Context.Services.TryGet(out q) && q.IsUnlocked(id);
        }
    }
}
