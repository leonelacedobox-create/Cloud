using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Personnel;
using Retaguardia.Industry;
using Retaguardia.Industry.Manual;
using Retaguardia.Industry.Planning;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        /// <summary>
        /// 0.0.9: 24 h de cadena completa pedida solo por el planificador (con la recolección de
        /// chatarra y reactivos dentro del propio plan). Al final se deja vaciar las colas y se
        /// audita el balance de cada artículo: variación de existencias + merma = Σ ciclos ×
        /// (salida × rendimiento − entrada). Cualquier desviación delata una proporción inexacta.
        /// </summary>
        private static void RecipeChain(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            game.Start();
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            ManualProductionState manual = game.Context.Services.Get<ManualProductionState>();
            ProductionPlanning planning = game.Context.Services.Get<ProductionPlanning>();
            Stockpile b = eco.Base;
            int n = eco.Catalog.Count;
            var initial = new double[n];
            var wastedBefore = new double[n];
            for (int i = 0; i < n; i++)
            {
                initial[i] = b.Get(new ItemId(i));
                wastedBefore[i] = b.LifetimeWasted(new ItemId(i));
            }

            // Desde 0.0.56 las raciones entran por el cupo de intendencia y salen por las comidas de la retaguardia.
            RearPersonnelState rear = game.Context.Services.Get<RearPersonnelState>();
            double rearIn = rear.TotalReceived + rear.TotalLost, rearOut = rear.TotalConsumed;
            var cyclesBefore = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (ManualStation s in manual.Stations) cyclesBefore[s.Id] = s.CyclesCompleted;

            ProductionPlan firstPlan = planning.PlanManual(game.Context, eco.Catalog.Require(ItemKeys.Box9), 1);
            int chains = 0, infeasible = 0;
            const int OrderingMinutes = 21 * 60;
            for (int minute = 0; minute < 24 * 60; minute++)
            {
                if (minute < OrderingMinutes && Station(manual, "rec.manual.casing.light").Pending == 0
                    && Station(manual, "rec.manual.primer").Pending == 0 && Station(manual, "rec.manual.bullet.light").Pending == 0)
                {
                    var cmd = new PlanOrderCommand(ItemKeys.Box9, 1);
                    game.Enqueue(cmd);
                    game.Step(1);
                    if (cmd.Status == PlanOrderStatus.Ordered || cmd.Status == PlanOrderStatus.Backlogged) chains++;
                    else if (cmd.Status == PlanOrderStatus.Infeasible) infeasible++;
                    game.Step(game.Config.TicksPerSecond - 1);
                    continue;
                }

                game.Step(game.Config.TicksPerSecond);
            }

            int pending = 0;
            foreach (ManualStation s in manual.Stations)
            {
                pending += s.Pending;
                if (s.Pending > 0) Line("  PENDIENTE AL CIERRE: " + s.Recipe.Name + " " + s.Pending + " · " + s.BlockDetail);
            }

            double worst = 0;
            string worstItem = "-";
            for (int i = 0; i < n; i++)
            {
                var id = new ItemId(i);
                double expected = 0;
                foreach (ManualStation s in manual.Stations)
                {
                    long cycles = s.CyclesCompleted - cyclesBefore[s.Id];
                    if (cycles == 0) continue;
                    RecipeDefinition r = s.Recipe;
                    expected += cycles * (r.Outputs.AmountOf(id) * s.YieldFactor - r.Inputs.AmountOf(id));
                }

                if (id == rear.Rations) expected += rear.TotalReceived + rear.TotalLost - rearIn - (rear.TotalConsumed - rearOut);
                double actual = b.Get(id) - initial[i] + (b.LifetimeWasted(id) - wastedBefore[i]);
                double error = Math.Abs(actual - expected);
                if (error > worst)
                {
                    worst = error;
                    worstItem = eco.Catalog.KeyOf(id);
                }
            }

            double boxes = game.Context.Counters.Get(ProductionCounters.Boxes);
            Line(string.Format(CultureInfo.InvariantCulture,
                "PRIMER PLAN (1 CAJA 9MM DESDE LA SITUACIÓN INICIAL): {0} PUESTOS, {1} CICLOS, PLAZO MÁXIMO {2} MIN",
                firstPlan.Stations, firstPlan.TotalCycles, F(firstPlan.LeadSeconds)));
            foreach (PlanStep step in firstPlan.Steps)
            {
                Line(string.Format(CultureInfo.InvariantCulture, "  {0}{1,-22} NECESARIO {2,7}  EN BASE {3,7}  CICLOS {4,3}  {5}",
                    new string(' ', step.Depth * 2), eco.Catalog[step.Item].Name, F(step.Required), F(step.FromStock), step.Cycles,
                    step.Recipe != null ? step.Recipe.Name : "-"));
            }

            Line(string.Format(CultureInfo.InvariantCulture,
                "24 H DE PLANIFICADOR: {0} CADENAS ORDENADAS, {1} INVIABLES, {2} CAJAS 9MM CERRADAS, {3} CICLOS PENDIENTES AL CIERRE. DESVIACIÓN MÁXIMA DEL BALANCE {4:E2} ({5})",
                chains, infeasible, boxes, pending, worst, worstItem));
            Line("  EXISTENCIAS FINALES: " + F(b.Get(eco.Catalog.Require(ItemKeys.Scrap))) + " KG CHATARRA, "
                + F(b.Get(eco.Catalog.Require(ItemKeys.Brass))) + " KG LATÓN, " + F(b.Get(eco.Catalog.Require(ItemKeys.Powder))) + " KG PÓLVORA, "
                + F(b.Get(eco.Catalog.Require(ItemKeys.Chemicals))) + " L QUÍMICOS");

            report.Check("Cadena: plan de 1 caja 9mm viable y con ciclos exactos desde la situación inicial",
                firstPlan.Feasible && firstPlan.StepFor(eco.Catalog.Require(ItemKeys.Ammo9)).Cycles == 10);
            report.Check("Cadena: el planificador sostiene la producción (≥ 6 cajas en 24 h, sin cadenas inviables)",
                boxes >= 6 && infeasible == 0);
            report.Check("Cadena: balance exacto de todos los artículos (proporciones sin desviación)",
                pending == 0 && worst < 1e-6);
            game.Dispose();
        }
    }
}
