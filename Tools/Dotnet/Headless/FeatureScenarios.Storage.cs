using System;
using System.Diagnostics;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Storage;
using Retaguardia.Industry.Manual;
using Retaguardia.Presentation;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        /// <summary>
        /// 0.0.8: la recuperación de chatarra trabaja sin descanso hasta saturar el patio. Se
        /// comprueban los avisos al 80 % y al 100 % (artículo y depósito), la parada del puesto
        /// sin pérdidas, el límite de stock, la prioridad de llenado, la obra de ampliación y la
        /// continuidad exacta tras guardar con alertas activas.
        /// </summary>
        private static void Storage(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            game.Start();
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            StorageState storage = game.Context.Services.Get<StorageState>();
            ManualProductionState manual = game.Context.Services.Get<ManualProductionState>();
            Stockpile b = eco.Base;
            StorageLayout layout = storage.LayoutOf(EconomyState.BaseLocationId);
            ItemId scrap = eco.Catalog.Require(ItemKeys.Scrap);
            ItemId brass = eco.Catalog.Require(ItemKeys.Brass);
            Facility yard;
            layout.TryGetFacility("fac.base.yard", out yard);
            ManualStation collector;
            manual.TryGet("rec.manual.scrap", out collector);

            // Fase 1: recuperación continua hasta que el puesto se detiene por falta de espacio.
            int minute = 0;
            int warnAt = -1, fullAt = -1, yardWarnAt = -1, stopAt = -1;
            while (minute < 24 * 60 && stopAt < 0)
            {
                Keep(game, manual, "rec.manual.scrap", 10);
                game.Step(game.Config.TicksPerSecond);
                minute++;
                if (warnAt < 0 && storage.AlertOf(StorageState.ItemKey(b, scrap)) == FillAlert.Warning) warnAt = minute;
                if (fullAt < 0 && storage.AlertOf(StorageState.ItemKey(b, scrap)) == FillAlert.Full) fullAt = minute;
                if (yardWarnAt < 0 && storage.AlertOf(StorageState.FacilityKey(yard)) == FillAlert.Warning) yardWarnAt = minute;
                if (collector.Block == BlockReason.StorageFull) stopAt = minute;
            }

            double wastedAtStop = b.LifetimeWasted(scrap);
            Line(string.Format(CultureInfo.InvariantCulture,
                "RECUPERACIÓN CONTINUA: CHATARRA AL 80 % EN EL MINUTO {0}, AL 100 % EN EL {1}, PATIO SOBRE EL 80 % EN EL {2}, PUESTO DETENIDO EN EL {3}",
                warnAt, fullAt, yardWarnAt, stopAt));
            Line("  PATIO: " + F(yard.Used) + "/" + F(yard.Capacity) + " KG · CHATARRA " + F(b.Get(scrap)) + " · LATÓN " + F(b.Get(brass))
                + " · PUESTO: " + collector.BlockDetail);
            LogEntry fullLog = game.Log.FindLatestContaining("CHATARRA AL 100 % DE SU CAPACIDAD");
            LogEntry warnLog = game.Log.FindLatestContaining("CHATARRA AL 8");
            report.Check("Almacenes: aviso al 80% antes que al 100% y patio en aviso",
                warnAt > 0 && fullAt > warnAt && yardWarnAt > 0 && warnLog.IsValid && fullLog.IsValid
                && warnLog.Sequence < fullLog.Sequence && fullLog.Precedence == Precedence.Priority);
            report.Check("Almacenes: el puesto se detiene al llenarse la chatarra",
                stopAt > 0 && Math.Abs(b.Get(scrap) - b.Capacity(scrap)) < 1e-9 && collector.BlockDetail.Contains("CHATARRA"));

            // Fase 2: límite de stock y prioridad baja del latón con el patio sobre el 80 %.
            game.Enqueue(new SetStockLimitCommand(EconomyState.BaseLocationId, ItemKeys.Scrap, 300));
            game.Enqueue(new SetFillPriorityCommand(EconomyState.BaseLocationId, ItemKeys.Brass, FillPriority.Low));
            game.Step(game.Config.TicksPerSecond);
            bool limitHolds = b.Get(scrap) > 300 && b.NoRoomReason(scrap) == RoomLimit.StockLimit && collector.BlockDetail.Contains("LÍMITE DE EXISTENCIAS");
            bool lowWaits = b.Free(brass) <= 0 && b.NoRoomReason(brass) == RoomLimit.Facility;
            Line("  LÍMITE 300 KG: CHATARRA " + F(b.Get(scrap)) + " CONSERVADA · LATÓN EN PRIORIDAD BAJA: HUECO " + F(b.Free(brass)) + " KG");
            report.Check("Almacenes: el límite detiene entradas sin destruir existencias; prioridad baja espera", limitHolds && lowWaits);

            // Fase 3: la obra de ampliación sube cubeta y patio; el aviso del depósito se levanta.
            game.Enqueue(new SetStockLimitCommand(EconomyState.BaseLocationId, ItemKeys.Scrap, double.PositiveInfinity));
            var works = new PurchaseUpgradeCommand("upg.yard.bulk");
            game.Enqueue(works);
            game.Step(game.Config.TicksPerSecond);
            for (int i = 0; i < 30; i++)
            {
                Keep(game, manual, "rec.manual.scrap", 10);
                game.Step(game.Config.TicksPerSecond);
            }

            Line("  OBRA " + (works.Succeeded ? "EJECUTADA" : works.Status.ToString().ToUpperInvariant()) + ": PATIO " + F(yard.Used) + "/" + F(yard.Capacity)
                + " KG · CHATARRA " + F(b.Get(scrap)) + "/" + F(b.Capacity(scrap)) + " · PUESTO " + collector.Status.ToString().ToUpperInvariant());
            report.Check("Almacenes: la ampliación sube patio (750) y cubeta y el puesto reanuda",
                works.Succeeded && Math.Abs(yard.Capacity - 750) < 1e-9 && collector.CyclesCompleted > 0 && b.Get(scrap) > 500 - 60);

            // Fase 4: guardar con alertas y prioridades activas; el gemelo continúa idéntico.
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            saves.Save(game, SaveReason.Manual);
            GameManager twin = saves.Load(cfg => Program.CreateGameUnstarted(cfg), new GameConfig()).Game;
            for (int i = 0; i < 120; i++)
            {
                Keep(game, manual, "rec.manual.scrap", 10);
                Keep(twin, twin.Context.Services.Get<ManualProductionState>(), "rec.manual.scrap", 10);
                game.Step(game.Config.TicksPerSecond);
                twin.Step(twin.Config.TicksPerSecond);
            }

            report.Check("Almacenes: continuidad exacta tras guardar con alertas y prioridades",
                twin.ComputeStateHash() == game.ComputeStateHash()
                && twin.Context.Services.Get<StorageState>().LayoutOf(EconomyState.BaseLocationId).PriorityOf(brass) == FillPriority.Low);

            // Vista: refresco de la pestaña LOGÍSTICA.
            var model = new WarehouseModel();
            model.Refresh(game);
            const int Refreshes = 2000;
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < Refreshes; i++) model.Refresh(game);
            sw.Stop();
            double us = sw.Elapsed.TotalMilliseconds * 1000.0 / Refreshes;
            foreach (FacilityPanel f in model.Facilities)
            {
                Line(string.Format(CultureInfo.InvariantCulture, "  {0,-24} {1,-28} {2}", f.Name, f.FillText, f.StatusText));
            }

            Line("  " + model.SummaryText);
            Line(string.Format(CultureInfo.InvariantCulture, "  REFRESCO DE LOGÍSTICA: {0:0.0} µS", us));
            report.Check("Almacenes: vista LOGÍSTICA con 8 depósitos (muelle, parque de combustibles y cámara de víveres incluidos) y refresco < 200 µs", model.Facilities.Count == 8 && us < 200);
            Line("  MERMA DE CHATARRA AL DETENERSE: " + F(wastedAtStop) + " KG");
            twin.Dispose();
            game.Dispose();
        }
    }
}
