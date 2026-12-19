using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Manual;
using Retaguardia.Industry.Planning;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        /// <summary>
        /// 0.0.7 (operador actualizado en 0.0.9): un operador disciplinado revisa los puestos
        /// manuales cada minuto de campaña durante 8 h: recolección continua y cajas pedidas
        /// por el planificador de cadena. Se comprueba la cadena completa y la continuidad
        /// exacta tras guardar a mitad.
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
            report.Check("Producción manual: prensa 5.56 autorizada tras 2 cajas", rifleAt > 0 && Station(manual, "rec.manual.press.556").CyclesCompleted > 0);
            report.Check("Producción manual: sin pérdidas por almacén lleno", game.Context.Counters.Get(ProductionCounters.Wasted) <= 0);
            report.Check("Producción manual: continuidad exacta tras guardar a mitad de ciclo",
                twin != null && twin.ComputeStateHash() == game.ComputeStateHash());
            twin?.Dispose();
            game.Dispose();
        }

        /// <summary>
        /// Política del operador (0.0.9): mantiene la recolección y pide cadenas completas por
        /// el planificador. Encadena la siguiente caja en cuanto quedan libres los puestos de
        /// subcomponentes, para que trabajen mientras la prensa termina la anterior.
        /// </summary>
        private static int Operate(GameManager game)
        {
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            ManualProductionState manual = game.Context.Services.Get<ManualProductionState>();
            Stockpile b = eco.Base;
            int orders = 0;
            orders += Keep(game, manual, "rec.manual.scrap", b.FillRatio(eco.Catalog.Require(ItemKeys.Scrap)) < 0.5 ? 4 : 0);
            orders += Chain(game, manual, ItemKeys.Box9, "rec.manual.casing.light", "rec.manual.bullet.light", "rec.manual.primer");
            if (Unlocked(game, "unl.press.rifle"))
            {
                orders += Chain(game, manual, ItemKeys.Box556, "rec.manual.casing.rifle", "rec.manual.bullet.rifle", "rec.manual.primer");
            }

            return orders;
        }

        /// <summary>Pide una caja por el planificador si los puestos de cabecera de su cadena están libres.</summary>
        private static int Chain(GameManager game, ManualProductionState manual, string box, params string[] feeders)
        {
            foreach (string id in feeders)
            {
                ManualStation s;
                if (manual.TryGet(id, out s) && s.Pending > 0) return 0;
            }

            game.Enqueue(new PlanOrderCommand(box, 1));
            return 1;
        }

        private static int Keep(GameManager game, ManualProductionState manual, string id, int target)
        {
            ManualStation s;
            if (target <= 0 || !manual.TryGet(id, out s) || s.Pending >= target) return 0;
            game.Enqueue(new ManualOrderCommand(id, target - s.Pending));
            return 1;
        }

        private static ManualStation Station(ManualProductionState manual, string id)
        {
            ManualStation s;
            manual.TryGet(id, out s);
            return s;
        }

        private static bool Unlocked(GameManager game, string id)
        {
            IUnlockQuery q;
            return game.Context.Services.TryGet(out q) && q.IsUnlocked(id);
        }
    }
}
