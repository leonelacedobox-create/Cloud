using System;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Events;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Lines;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        /// <summary>
        /// 0.0.14: 120 h con el plan de la planta de explosivos (TNT, ojivas, motores, ensamblaje
        /// AT/81 mm, embalaje y colada de cuerpos de granada) frente al plan de 0.0.13. Mide la
        /// autorización y la obra, cohetes y granadas embalados, los accidentes (contabilidad de
        /// lotes perdidos y paradas de seguridad), la continuidad tras guardar a las 84 h y el coste.
        /// Desde 0.0.15 el operador prioriza el polvorín en zona de riesgo y la dotación de planta
        /// trabaja con riesgo ×3 para que la auditoría de accidentes no dependa de un solo suceso.
        /// </summary>
        private static void ExplosivesPlant(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            game.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            GameManager control = Program.CreateGame(seed);
            control.Start();
            // El jefe de planta mantiene el polvorín por debajo del umbral de riesgo: amplía desde el 50 %.
            var ops = new IndustryOperator(IndustryOperator.PlanUpTo(14)) { MagazineThreshold = 0.5, SaveForMagazine = true };
            var twinOps = new IndustryOperator(IndustryOperator.PlanUpTo(14)) { MagazineThreshold = 0.5, SaveForMagazine = true };
            var controlOps = new IndustryOperator(IndustryOperator.PlanUpTo(13));
            // Dotación de planta sin instrucción previa (riesgo ×3): garantiza accidentes que auditar en 120 h.
            var crew = new[] { new StatModifier(StatKeys.ExplosivesRisk, ModifierKind.Multiply, 3) };
            game.Context.Modifiers.SetSource("scenario.crew", crew);
            twin.Context.Modifiers.SetSource("scenario.crew", crew);
            int tps = game.Config.TicksPerSecond;
            int unlockMinute = -1, plantMinute = -1, firstAtMinute = -1, mortarMinute = -1, holdMinutes = 0;
            bool reloadMatches = false, idleDuringHold = true;
            long ticksMeasured = 0, allocated = 0;
            double elapsedUs = 0;
            double boxAt = 0, boxMortar = 0;
            UnlockState unlocks = game.Context.Services.Get<UnlockState>();
            game.Context.Events.Subscribe<ProductionCompleted>(e =>
            {
                if (e.ItemKey == ItemKeys.BoxAT) boxAt += e.Amount;
                else if (e.ItemKey == ItemKeys.BoxMortar) boxMortar += e.Amount;
            });

            for (int minute = 1; minute <= 120 * 60; minute++)
            {
                ops.Decide(game);
                twinOps.Decide(twin);
                controlOps.Decide(control);
                // Seis horas medidas (0.0.91): una ráfaga de partes del frente no decide el coste por ciclo.
                if (minute > 105 * 60 && minute <= 111 * 60)
                {
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    game.Step(tps);
                    sw.Stop();
                    elapsedUs += sw.Elapsed.TotalMilliseconds * 1000.0;
                    allocated += GC.GetAllocatedBytesForCurrentThread() - before;
                    ticksMeasured += tps;
                }
                else
                {
                    game.Step(tps);
                }

                twin.Step(tps);
                control.Step(tps);

                LineState lines = game.Context.Services.Get<LineState>();
                if (unlockMinute < 0 && unlocks.IsUnlocked("unl.lines.explosives")) unlockMinute = minute;
                if (plantMinute < 0 && lines.CountOf("line.explosives") > 0) plantMinute = minute;
                if (firstAtMinute < 0 && game.Context.Counters.Get(ProductionCounters.Ordnance) > 0) firstAtMinute = minute;
                if (mortarMinute < 0 && unlocks.IsUnlocked("unl.ordnance.mortar")) mortarMinute = minute;
                foreach (ProductionLine l in lines.Lines)
                {
                    if (l.Status != LineStatus.SafetyHold) continue;
                    holdMinutes++;
                    if (l.Running) idleDuringHold = false;
                }

                if (minute == 84 * 60)
                {
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                    // Las condiciones del escenario no forman parte de la partida guardada: se reponen al cargar.
                    if (load.Game != null) load.Game.Context.Modifiers.SetSource("scenario.crew", crew);
                    reloadMatches = load.Status == LoadStatus.Loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    twin.Dispose();
                    twin = load.Game;
                }
            }

            LineState final = game.Context.Services.Get<LineState>();
            bool exact = true;
            int incidents = 0;
            double lost = 0;
            foreach (ProductionLine l in final.Lines)
            {
                Line(l.Callsign + " · " + l.Recipe.Name + " · " + l.Machines + " MÁQ. · " + l.CyclesCompleted + " CICLOS · ENTREGADO " + F(l.Produced)
                    + " · " + LinesModel.StatusText(l));
                if (!l.Definition.HasHazard) continue;
                Line("   " + LinesModel.SafetyText(l));
                incidents += l.Incidents;
                lost += l.Lost;
                // Utillaje único por línea en la planta salvo la de ensamblaje: la cuenta exacta se exige al resto.
                if (l.Recipe.Id == "rec.auto.at" || l.Recipe.Id == "rec.auto.mortar") continue;
                if (Math.Abs(l.Produced + l.Lost + l.Spilled - l.MachineCycles * l.Recipe.Outputs[0].Amount * l.YieldFactor) > 1e-6) exact = false;
            }

            double counted = game.Context.Counters.Get(ProductionCounters.Incidents);
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            double magazineFill = eco.Base.Layout.FacilityOf(eco.Catalog.Require(ItemKeys.Explosive)).Fill;
            double rounds = game.Context.Counters.Get(ProductionCounters.Rounds);
            double controlRounds = control.Context.Counters.Get(ProductionCounters.Rounds);
            Line("AUTORIZACIÓN MIN " + unlockMinute + " · PLANTA MIN " + plantMinute + " · PRIMER COHETE MIN " + firstAtMinute + " · 81MM AUTORIZADO MIN " + mortarMinute);
            Line("CAJAS: COHETES AT " + F(boxAt) + " · GRANADAS 81MM " + F(boxMortar) + " · MUNICIÓN PESADA " + F(game.Context.Counters.Get(ProductionCounters.Ordnance))
                + " · CAMBIOS DE UTILLAJE " + ops.Retools);
            Line("SEGURIDAD: " + incidents + " ACCIDENTES · " + F(game.Context.Counters.Get(ProductionCounters.MachinesLost)) + " MÁQUINAS DESTRUIDAS · PERDIDO " + F(lost)
                + " · " + holdMinutes + " MINUTOS-LÍNEA EN PARADA DE SEGURIDAD");
            Line("CARTUCHOS " + F(rounds) + " FRENTE A " + F(controlRounds) + " · OBRAS " + ops.Builds + " · MÁQUINAS " + ops.Expansions + " · OBRAS DE PRODUCCIÓN " + ops.Upgrades
                + " · OBRAS DE ALMACÉN " + ops.StorageWorks + " · POLVORÍN AL " + (100 * magazineFill).ToString("0", CultureInfo.InvariantCulture) + "%");
            double usPerTick = ticksMeasured > 0 ? elapsedUs / ticksMeasured : 0;
            double bytesPerTick = ticksMeasured > 0 ? (double)allocated / ticksMeasured : 0;
            Line("COSTE CON " + final.Lines.Count + " LÍNEAS: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · "
                + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO");

            report.Check("EXPLOSIVOS: planta construida tras la autorización", unlockMinute > 0 && plantMinute >= unlockMinute);
            report.Check("EXPLOSIVOS: cohetes AT ensamblados y embalados", firstAtMinute >= plantMinute && boxAt >= 3);
            report.Check("EXPLOSIVOS: carga de 81 mm autorizada y granadas embaladas", mortarMinute > firstAtMinute && boxMortar >= 1);
            report.Check("EXPLOSIVOS: accidentes registrados y contados (línea = contador)", incidents > 0 && Math.Abs(counted - incidents) < 1e-9);
            report.Check("EXPLOSIVOS: lote exacto (entregado + perdido + merma = lote)", exact);
            report.Check("EXPLOSIVOS: sin cargas durante la parada de seguridad", holdMinutes > 0 && idleDuringHold);
            double hazard = Retaguardia.Data.Definitions.LineDefinition.HazardFactor(magazineFill);
            report.Check("EXPLOSIVOS: polvorín gestionado (riesgo ≤ ×1,5 al cierre) sin detener la producción (> 50 000 cartuchos)",
                hazard <= 1.5 && rounds > 50000);
            report.Check("EXPLOSIVOS: guardado a las 84 h idéntico a la partida gemela al cierre", reloadMatches && twin.ComputeStateHash() == game.ComputeStateHash());
            report.Check("EXPLOSIVOS: coste estable (< 50 µs y < 64 B por ciclo)", usPerTick < 50 && bytesPerTick < 64);
            game.Dispose();
            twin.Dispose();
            control.Dispose();
        }
    }
}
