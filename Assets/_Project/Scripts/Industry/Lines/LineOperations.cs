using System;
using System.Globalization;
using Retaguardia.Core.Events;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;

namespace Retaguardia.Industry.Lines
{
    /// <summary>
    /// Reglas de las líneas automáticas, compartidas por el subsistema y las órdenes del mando
    /// (que se ejecutan dentro del ciclo, antes de los subsistemas).
    /// </summary>
    internal static class LineOperations
    {
        public const string Callsign = "JEFE DE PLANTA";

        public static void RefreshFactors(ProductionLine line, SimulationContext context)
        {
            RecipeDefinition r = line.Recipe;
            line.SpeedFactor = r.SpeedStat != null ? context.Modifiers.Factor(r.SpeedStat) : 1;
            if (r.Industrial) line.SpeedFactor *= context.Modifiers.Factor(StatKeys.IndustrySpeed);
            line.YieldFactor = r.YieldStat != null ? context.Modifiers.Factor(r.YieldStat) : 1;
            IUnlockQuery unlocks;
            Plants.PlantState plants;
            bool hasPlants = context.Services.TryGet(out plants);
            line.RecipeUnlocked = (r.RequiredUnlock == null || (context.Services.TryGet(out unlocks) && unlocks.IsUnlocked(r.RequiredUnlock)))
                && (r.RequiredPlant == null || (hasPlants && plants.IsAvailable(r)));
            LineDefinition def = line.Definition;
            line.Refitting = hasPlants && plants.IsReforming(def);
            line.PowerFactor = context.Modifiers.Factor(def.PowerStat);
            double extra = context.Modifiers.Apply(def.MachinesStat, 0);
            line.ExtraMachines = extra >= 1 ? Math.Min(LineDefinition.MaxExtraMachines, (int)Math.Floor(extra + 1e-9)) : 0;
            line.BreakdownRisk = def.BreakdownRate > 0
                ? Math.Max(0, Math.Min(1, def.BreakdownRate * context.Modifiers.Factor(StatKeys.BreakdownRisk) * LineDefinition.BreakdownCurve(line.Wear)))
                : 0;
            if (!def.HasHazard) return;
            EconomyState economy = context.Services.Get<EconomyState>();
            ItemId explosive;
            double fill = economy.Catalog.TryGet(ItemKeys.Explosive, out explosive) ? economy.Base.Layout.FacilityOf(explosive).Fill : 0;
            line.HazardFactor = LineDefinition.HazardFactor(fill);
            line.IncidentRisk = Math.Max(0, Math.Min(1, line.Definition.IncidentRate * context.Modifiers.Factor(StatKeys.ExplosivesRisk) * line.HazardFactor));
        }

        /// <summary>Avanza un ciclo de simulación.</summary>
        public static void Advance(ProductionLine line, SimulationContext context, in TickContext tick)
        {
            RefreshFactors(line, context);
            UpdateHeat(line, tick.DeltaSeconds);
            double dt = tick.DeltaSeconds;
            if (line.SafetyRemaining > 0)
            {
                // La investigación corre aunque la línea esté parada por orden.
                line.SafetyRemaining -= dt;
                if (line.SafetyRemaining > 1e-9)
                {
                    if (!line.Enabled)
                    {
                        if (NeedsText(line, LineStatus.Off, 0)) SetText(line, string.Empty);
                    }
                    else if (NeedsText(line, LineStatus.SafetyHold, 0))
                    {
                        SetText(line, "INVESTIGACIÓN DE ACCIDENTE");
                    }

                    return;
                }

                line.SafetyRemaining = 0;
                context.Log.Priority(LogChannel.Industry, Callsign, line.Callsign + ": INVESTIGACIÓN DE ACCIDENTE CONCLUIDA. LÍNEA AUTORIZADA A REANUDAR");
                dt = 0;
            }

            if (line.ServiceRemaining > 0)
            {
                // El taller trabaja aunque la línea esté parada por orden o sin energía.
                line.ServiceRemaining -= dt;
                if (line.ServiceRemaining > 1e-9)
                {
                    if (line.Broken)
                    {
                        if (NeedsText(line, LineStatus.Broken, -1)) SetText(line, "REPARACIÓN EN CURSO");
                    }
                    else if (NeedsText(line, LineStatus.Maintenance, 0))
                    {
                        SetText(line, "MANTENIMIENTO PREVENTIVO");
                    }

                    return;
                }

                EndService(line, context);
                dt = 0;
            }

            if (line.Refitting)
            {
                // Reforma de planta: el ciclo cargado queda congelado hasta que concluya la obra.
                if (!line.Enabled)
                {
                    if (NeedsText(line, LineStatus.Off, 0)) SetText(line, string.Empty);
                }
                else if (NeedsText(line, LineStatus.Refit, 0))
                {
                    SetText(line, "REFORMA DE PLANTA EN CURSO");
                }

                return;
            }

            if (!line.Enabled)
            {
                if (NeedsText(line, LineStatus.Off, 0)) SetText(line, string.Empty);
                return;
            }

            if (line.RetoolRemaining > 0)
            {
                line.RetoolRemaining -= dt;
                if (line.RetoolRemaining > 1e-9)
                {
                    if (NeedsText(line, LineStatus.Retooling, 0)) SetText(line, "MONTAJE DE " + line.Recipe.Name);
                    return;
                }

                line.RetoolRemaining = 0;
                context.Log.Routine(LogChannel.Industry, Callsign, line.Callsign + ": UTILLAJE DE " + line.Recipe.Name + " MONTADO. LÍNEA EN SERVICIO");
                dt = 0;
            }

            if (!line.Powered)
            {
                // El ciclo cargado queda congelado; no se carga otro ni se informa como detención.
                if (NeedsText(line, LineStatus.NoPower, (long)line.Cut)) SetText(line, CutText(line.Cut));
                return;
            }

            if (line.Running)
            {
                if (!line.IsProducing) MarkRunning(line);
                line.ProgressSeconds += dt * line.SpeedFactor * line.HeatFactor * line.WearFactor;
                if (line.ProgressSeconds + 1e-9 < line.Recipe.Seconds) return;
                double carry = line.ProgressSeconds - line.Recipe.Seconds;
                Complete(line, context);
                if (line.SafetyRemaining > 0)
                {
                    if (NeedsText(line, LineStatus.SafetyHold, 0)) SetText(line, "INVESTIGACIÓN DE ACCIDENTE");
                    return;
                }

                if (BeginService(line, context)) return;
                if (LineQueue.Dispatch(line, context)) return;
                TryStart(line, context, carry > 0 ? carry : 0);
                return;
            }

            if (BeginService(line, context)) return;
            if (LineQueue.Dispatch(line, context)) return;
            if (!TryStart(line, context, 0)) Stall(line, context, dt);
        }

        /// <summary>
        /// Hornos y reactores: se calientan mientras hay un ciclo cargado en marcha y se enfrían
        /// en cualquier otra situación (parada, falta de material, tope, cambio de utillaje).
        /// </summary>
        private static void UpdateHeat(ProductionLine line, double dt)
        {
            LineDefinition def = line.Definition;
            if (!def.HasHeat) return;
            bool firing = line.Enabled && line.Running && line.RetoolRemaining <= 0 && line.Powered && !line.Refitting;
            line.Heat = firing
                ? Math.Min(1, line.Heat + dt / def.WarmupSeconds)
                : Math.Max(0, line.Heat - dt / def.CooldownSeconds);
        }

        /// <summary>Carga un ciclo con tantas máquinas como permitan material, espacio y tope.</summary>
        private static bool TryStart(ProductionLine line, SimulationContext context, double carry)
        {
            RecipeDefinition r = line.Recipe;
            if (!line.RecipeUnlocked)
            {
                if (NeedsText(line, LineStatus.Locked, 0)) SetText(line, "UTILLAJE PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO");
                return false;
            }

            EconomyState economy = context.Services.Get<EconomyState>();
            Stockpile stock = economy.Base;
            ItemId primary = r.Outputs[0].Item;
            double perMachine = r.Outputs[0].Amount * line.YieldFactor;
            double have = stock.Get(primary);
            // Con cola, manda la orden vigente: nivel de existencias o resto del lote; el tope permanente espera.
            QueueEntry entry = line.HasQueue ? line.ActiveEntry : null;
            double target = entry == null ? line.TargetStock : entry.Mode == QueueMode.Stock ? entry.Amount : double.PositiveInfinity;
            bool hasTarget = !double.IsPositiveInfinity(target);
            if (hasTarget && have + 1e-9 >= target)
            {
                SetLimit(line, Diagnostics.LineBrake.Target, -1);
                if (NeedsText(line, LineStatus.AtTarget, BitConverter.DoubleToInt64Bits(target)))
                {
                    SetText(line, (entry != null ? "EXISTENCIAS DE " : "TOPE DE ") + FormatAmount(target) + " " + stock.Catalog[primary].Name + (entry != null ? " CUBIERTAS" : " ALCANZADO"));
                }

                return false;
            }

            double free = stock.Free(primary);
            if (free <= 1e-9)
            {
                SetLimit(line, Diagnostics.LineBrake.Storage, -1);
                if (NeedsText(line, LineStatus.OutputBlocked, (long)stock.NoRoomReason(primary))) SetText(line, ProductionDelivery.NoRoomText(stock, primary));
                return false;
            }

            int n = line.Machines;
            long missingMask = 0;
            int scarcest = -1;
            double minRatio = double.PositiveInfinity;
            for (int i = 0; i < r.Inputs.Count; i++)
            {
                double ratio = stock.Get(r.Inputs[i].Item) / r.Inputs[i].Amount;
                double fits = Math.Floor(ratio + 1e-9);
                if (fits < 1) missingMask |= 1L << i;
                if (fits < n) n = (int)Math.Max(0, fits);
                if (ratio < minRatio)
                {
                    minRatio = ratio;
                    scarcest = i;
                }
            }

            Diagnostics.LineBrake limit = n < line.Machines ? Diagnostics.LineBrake.Material : Diagnostics.LineBrake.None;
            if (n <= 0)
            {
                SetLimit(line, limit, scarcest);
                // El texto nombra lo que falta; se recompone solo si cambia qué falta (sin basura por ciclo).
                if (NeedsText(line, LineStatus.Starved, missingMask)) SetText(line, StarvedText(line, economy, r, missingMask));
                return false;
            }

            // No se cargan más máquinas de las que caben en almacén ni de las que pide el tope.
            if (perMachine > 0)
            {
                int byRoom = (int)Math.Max(1, Math.Ceiling(free / perMachine - 1e-9));
                if (byRoom < n)
                {
                    n = byRoom;
                    limit = Diagnostics.LineBrake.Storage;
                }

                if (hasTarget)
                {
                    int byTarget = (int)Math.Max(1, Math.Ceiling((target - have) / perMachine - 1e-9));
                    if (byTarget < n)
                    {
                        n = byTarget;
                        limit = Diagnostics.LineBrake.Target;
                    }
                }

                if (entry != null && entry.Mode == QueueMode.Lot)
                {
                    int byLot = (int)Math.Max(1, Math.Ceiling(entry.LotRemaining / perMachine - 1e-9));
                    if (byLot < n)
                    {
                        n = byLot;
                        limit = Diagnostics.LineBrake.Target;
                    }
                }
            }

            SetLimit(line, limit, limit == Diagnostics.LineBrake.Material ? scarcest : -1);

            for (int i = 0; i < r.Inputs.Count; i++) stock.Remove(r.Inputs[i].Item, r.Inputs[i].Amount * n);
            line.Running = true;
            line.ActiveMachines = n;
            line.ProgressSeconds = carry;
            if (line.StallReported)
            {
                context.Log.Routine(LogChannel.Industry, Callsign, line.Callsign + " (" + r.Name + ") REANUDA LA PRODUCCIÓN");
            }

            line.StallReported = false;
            line.StalledSeconds = 0;
            MarkRunning(line);
            return true;
        }

        private static void SetLimit(ProductionLine line, Diagnostics.LineBrake limit, int input)
        {
            line.LoadLimit = limit;
            line.LimitInput = input;
        }

        /// <summary>Estado de marcha según las máquinas cargadas; también al volver de un corte o de una reforma con el ciclo congelado.</summary>
        private static void MarkRunning(ProductionLine line)
        {
            int n = line.ActiveMachines;
            LineStatus running = n < line.Machines ? LineStatus.Partial : LineStatus.Running;
            if (NeedsText(line, running, n * 1000L + line.Machines))
            {
                SetText(line, running == LineStatus.Partial
                    ? n.ToString(CultureInfo.InvariantCulture) + "/" + line.Machines.ToString(CultureInfo.InvariantCulture) + " MÁQUINAS CARGADAS"
                    : string.Empty);
            }
        }

        private static void Complete(ProductionLine line, SimulationContext context)
        {
            EconomyState economy = context.Services.Get<EconomyState>();
            GameCatalog catalog;
            context.Services.TryGet(out catalog);
            RecipeDefinition r = line.Recipe;
            if (line.Definition.HasHazard && Accident(line, context, economy))
            {
                Finish(line, context);
                return;
            }

            for (int i = 0; i < r.Outputs.Count; i++)
            {
                ItemAmount output = r.Outputs[i];
                double amount = output.Amount * line.YieldFactor * line.ActiveMachines;
                if (i == 0 && line.Definition.RejectRate > 0) amount -= Reject(line, context, economy, catalog, output.Item, amount);
                double accepted = ProductionDelivery.Deliver(context, economy, catalog, r.Id, output.Item, amount, false);
                Recycling.RecyclingLedger.Delivered(context, economy, r, output.Item, accepted);
                if (i != 0) continue;
                line.Produced += accepted;
                QueueEntry entry = line.ActiveEntry;
                if (entry != null && entry.Mode == QueueMode.Lot && ReferenceEquals(entry.Recipe, r)) entry.Delivered += accepted;
                if (amount - accepted > 1e-9) line.Spilled += amount - accepted;
            }

            if (line.BreakdownRisk > 0) Breakdown(line, context, economy);
            Finish(line, context);
        }

        /// <summary>Flujo aleatorio de las averías de maquinaria (guardado con la partida).</summary>
        public const string BreakdownStream = "ind.lines.breakdowns";

        /// <summary>
        /// Tirada de avería al completar el ciclo (el lote ya está entregado): probabilidad
        /// 1 − (1 − riesgo)^máquinas cargadas. La línea queda parada hasta su reparación.
        /// </summary>
        private static void Breakdown(ProductionLine line, SimulationContext context, EconomyState economy)
        {
            double chance = 1 - Math.Pow(1 - line.BreakdownRisk, line.ActiveMachines);
            if (chance <= 0 || !context.GetRandomStream(BreakdownStream).Chance(chance)) return;
            line.Broken = true;
            line.MaintenanceOrdered = false;
            line.PartsShortReported = false;
            line.Breakdowns++;
            context.Counters.Increment(ProductionCounters.Breakdowns);
            context.Log.Priority(LogChannel.Industry, Callsign, "AVERÍA EN " + line.Callsign + " (" + line.Recipe.Name + "): DESGASTE " + Percent(line.Wear)
                + ". LÍNEA PARADA. REPARACIÓN: " + line.PartsForService.ToString(CultureInfo.InvariantCulture) + " REPUESTOS, "
                + ServiceSeconds(line, context).ToString("0", CultureInfo.InvariantCulture) + " MIN");
        }

        /// <summary>Minutos del servicio que toca (preventivo o reparación) con las obras vigentes.</summary>
        public static double ServiceSeconds(ProductionLine line, SimulationContext context)
        {
            return line.Definition.MaintenanceSecondsFor(line.Machines) * (line.Broken ? LineDefinition.RepairTimeFactor : 1)
                * context.Modifiers.Factor(StatKeys.MaintenanceTime);
        }

        /// <summary>
        /// Entre ciclos: una línea averiada inicia su reparación (o espera repuestos sin cargar);
        /// una línea con mantenimiento ordenado o en su umbral lo inicia si hay repuestos, y si no
        /// sigue produciendo. Devuelve true si la línea no debe cargar ciclo.
        /// </summary>
        private static bool BeginService(ProductionLine line, SimulationContext context)
        {
            if (!line.Definition.HasWear) return false;
            bool due = line.MaintenanceOrdered || (line.MaintenancePolicy > 0 && line.Wear + 1e-9 >= line.MaintenancePolicy);
            if (!line.Broken && !due) return false;
            EconomyState economy = context.Services.Get<EconomyState>();
            ItemId parts;
            bool hasParts = economy.Catalog.TryGet(ItemKeys.SpareParts, out parts);
            int need = line.PartsForService;
            double have = hasParts ? economy.Base.Get(parts) : 0;
            if (have + 1e-9 < need)
            {
                int missing = (int)Math.Ceiling(need - have - 1e-9);
                if (!line.PartsShortReported)
                {
                    line.PartsShortReported = true;
                    context.Log.Priority(LogChannel.Industry, Callsign, line.Callsign + (line.Broken ? " AVERIADA SIN REPUESTOS" : ": MANTENIMIENTO APLAZADO POR FALTA DE REPUESTOS")
                        + ". FALTAN " + missing.ToString(CultureInfo.InvariantCulture) + " DE " + need.ToString(CultureInfo.InvariantCulture));
                }

                if (!line.Broken) return false;
                if (NeedsText(line, LineStatus.Broken, missing)) SetText(line, "SIN REPUESTOS: FALTAN " + missing.ToString(CultureInfo.InvariantCulture));
                return true;
            }

            double seconds = ServiceSeconds(line, context);
            economy.Base.Remove(parts, need);
            line.PartsUsed += need;
            line.PartsShortReported = false;
            context.Counters.Add(ProductionCounters.PartsUsed, need);
            line.ServiceTotal = seconds;
            line.ServiceRemaining = seconds;
            string detail = need.ToString(CultureInfo.InvariantCulture) + " REPUESTOS, " + seconds.ToString("0", CultureInfo.InvariantCulture) + " MIN";
            if (line.Broken)
            {
                if (NeedsText(line, LineStatus.Broken, -1)) SetText(line, "REPARACIÓN EN CURSO");
                context.Log.Routine(LogChannel.Industry, Callsign, line.Callsign + ": REPARACIÓN INICIADA: " + detail);
            }
            else
            {
                line.MaintenanceOrdered = false;
                if (NeedsText(line, LineStatus.Maintenance, 0)) SetText(line, "MANTENIMIENTO PREVENTIVO");
                context.Log.Routine(LogChannel.Industry, Callsign, line.Callsign + ": MANTENIMIENTO PREVENTIVO CON DESGASTE " + Percent(line.Wear) + ": " + detail);
            }

            return true;
        }

        private static void EndService(ProductionLine line, SimulationContext context)
        {
            line.ServiceRemaining = 0;
            line.ServiceTotal = 0;
            if (line.Broken)
            {
                line.Broken = false;
                line.Wear = Math.Min(line.Wear, LineDefinition.RepairWear);
                context.Log.Priority(LogChannel.Industry, Callsign, line.Callsign + ": REPARACIÓN CONCLUIDA. LÍNEA EN SERVICIO CON DESGASTE " + Percent(line.Wear));
                return;
            }

            line.Wear = 0;
            line.Maintenances++;
            context.Counters.Increment(ProductionCounters.Maintenances);
            context.Log.Routine(LogChannel.Industry, Callsign, line.Callsign + ": MANTENIMIENTO PREVENTIVO CONCLUIDO. MAQUINARIA A PUNTO");
        }

        public static string Percent(double fraction) => (100 * fraction).ToString("0", CultureInfo.InvariantCulture) + " %";

        private static void Finish(ProductionLine line, SimulationContext context)
        {
            LineDefinition def = line.Definition;
            if (def.HasWear) line.Wear = Math.Min(1, line.Wear + def.WearPerCycle * context.Modifiers.Factor(StatKeys.IndustryWear) * context.Modifiers.Factor(def.WearStat));
            line.MachineCycles += line.ActiveMachines;
            Plants.PlantState plants;
            if (context.Services.TryGet(out plants)) plants.Accrue(def, line.ActiveMachines * line.Recipe.Seconds, context);
            line.Running = false;
            line.ActiveMachines = 0;
            line.ProgressSeconds = 0;
            line.CyclesCompleted++;
            context.Counters.Increment(ProductionCounters.AutoCycles);
        }

        /// <summary>
        /// Tirada de accidente al completar el ciclo: probabilidad 1 − (1 − riesgo)^máquinas
        /// cargadas, del flujo determinista "ind.lines.incidents". Un accidente destruye el lote,
        /// una máquina si la línea tiene más de una, y abre una parada de seguridad.
        /// </summary>
        private static bool Accident(ProductionLine line, SimulationContext context, EconomyState economy)
        {
            double chance = 1 - Math.Pow(1 - line.IncidentRisk, line.ActiveMachines);
            if (chance <= 0 || !context.GetRandomStream(IncidentStream).Chance(chance)) return false;

            RecipeDefinition r = line.Recipe;
            ItemAmount primary = r.Outputs[0];
            double lost = primary.Amount * line.YieldFactor * line.ActiveMachines;
            line.Lost += lost;
            line.Incidents++;
            line.SafetyRemaining = line.Definition.SafetyHoldSeconds;
            context.Counters.Increment(ProductionCounters.Incidents);
            for (int i = 0; i < r.Outputs.Count; i++)
            {
                double amount = r.Outputs[i].Amount * line.YieldFactor * line.ActiveMachines;
                context.Counters.Add(ProductionCounters.Wasted, amount);
                context.Events.Publish(new ResourceWasted(economy.Base.LocationId, economy.Catalog.KeyOf(r.Outputs[i].Item), amount, "ACCIDENTE"));
            }

            string machine = string.Empty;
            if (line.Machines > 1)
            {
                line.Machines--;
                context.Counters.Increment(ProductionCounters.MachinesLost);
                machine = ". MÁQUINA DESTRUIDA, QUEDAN " + line.Machines.ToString(CultureInfo.InvariantCulture) + "/" + line.MaxMachines.ToString(CultureInfo.InvariantCulture);
            }

            context.Log.Flash(LogChannel.Industry, Callsign, "ACCIDENTE EN " + line.Callsign + " (" + r.Name + "): DEFLAGRACIÓN DURANTE EL CICLO. LOTE PERDIDO: "
                + ItemBundle.Single(primary.Item, lost).Describe(economy.Catalog) + machine + ". PARADA DE SEGURIDAD "
                + line.Definition.SafetyHoldSeconds.ToString("0", CultureInfo.InvariantCulture) + " MIN");
            return true;
        }

        public static string CutText(PowerCut cut)
        {
            switch (cut)
            {
                case PowerCut.Blackout:
                    return "APAGÓN: DISYUNTOR GENERAL ABIERTO";
                case PowerCut.Shed:
                    return "DESLASTRADA POR SOBRECARGA";
                case PowerCut.Rationed:
                    return "RACIONAMIENTO DE GASÓLEO: SIN GRUPOS PARA SU PRIORIDAD";
                default:
                    return "RED SIN CAPACIDAD PARA LA BARRA PRIORITARIA";
            }
        }

        /// <summary>Flujo aleatorio de los accidentes de planta (guardado con la partida).</summary>
        public const string IncidentStream = "ind.lines.incidents";

        /// <summary>
        /// Banco de pruebas: rechaza la fracción vigente del lote en unidades enteras (el resto
        /// fraccionario se arrastra al lote siguiente) y devuelve el metal como chatarra.
        /// </summary>
        private static double Reject(ProductionLine line, SimulationContext context, EconomyState economy, GameCatalog catalog, ItemId item, double amount)
        {
            line.RejectFraction = Math.Max(0, Math.Min(1, line.Definition.RejectRate * context.Modifiers.Factor(StatKeys.HeavyReject)));
            line.RejectCarry += amount * line.RejectFraction;
            double whole = Math.Floor(line.RejectCarry + 1e-9);
            if (whole <= 0) return 0;
            whole = Math.Min(whole, Math.Floor(amount));
            line.RejectCarry = Math.Max(0, line.RejectCarry - whole);
            line.Rejected += whole;
            context.Counters.Add(ProductionCounters.Rejected, whole);
            double scrap = Recycling.RecyclingLedger.Rejected(context, economy, catalog, line.Recipe.Id, item, whole, LineDefinition.RejectRecovery);
            if (scrap > 1e-12) ProductionDelivery.Deliver(context, economy, catalog, line.Recipe.Id, economy.Catalog.Require(ItemKeys.Scrap), scrap, false);
            return whole;
        }

        /// <summary>Acumula tiempo de detención real (no el tope) e informa una vez por episodio.</summary>
        private static void Stall(ProductionLine line, SimulationContext context, double dt)
        {
            if (line.Status == LineStatus.AtTarget)
            {
                line.StalledSeconds = 0;
                return;
            }

            line.StalledSeconds += dt;
            if (line.StallReported || line.StalledSeconds + 1e-9 < ProductionLine.StallReportSeconds) return;
            line.StallReported = true;
            context.Counters.Increment(ProductionCounters.LineStalls);
            string detail = line.Detail;
            if (line.Status == LineStatus.Starved)
            {
                EconomyState economy = context.Services.Get<EconomyState>();
                detail = "FALTA " + ProductionDelivery.Shortfall(economy.Base, line.Recipe.Inputs, 1).Describe(economy.Catalog) + " POR MÁQUINA";
            }

            context.Log.Priority(LogChannel.Industry, Callsign, line.Callsign + " (" + line.Recipe.Name + ") DETENIDA: " + detail);
        }

        /// <summary>
        /// Monta otro utillaje: el ciclo cargado vuelve a almacén y la línea para el tiempo de
        /// montaje. Compartido por la orden del mando y la cola de fabricación.
        /// </summary>
        public static void Mount(ProductionLine line, RecipeDefinition recipe, SimulationContext context)
        {
            AbortCycle(line, context);
            line.Recipe = recipe;
            line.RetoolRemaining = line.Definition.RetoolSeconds;
            line.StalledSeconds = 0;
            line.StallReported = false;
            line.ResetText();
            RefreshFactors(line, context);
            context.Services.Get<LineState>().Touch();
            context.Counters.Increment(ProductionCounters.LineRetools);
            if (line.RetoolRemaining > 0 && NeedsText(line, LineStatus.Retooling, 0)) SetText(line, "MONTAJE DE " + recipe.Name);
        }

        /// <summary>Retira el ciclo cargado devolviendo sus entradas a almacén (cambio de utillaje).</summary>
        public static void AbortCycle(ProductionLine line, SimulationContext context)
        {
            if (!line.Running) return;
            EconomyState economy = context.Services.Get<EconomyState>();
            RecipeDefinition r = line.Recipe;
            for (int i = 0; i < r.Inputs.Count; i++)
            {
                ProductionDelivery.Refund(context, economy, r.Inputs[i].Item, r.Inputs[i].Amount * line.ActiveMachines);
            }

            line.Running = false;
            line.ActiveMachines = 0;
            line.ProgressSeconds = 0;
        }

        /// <summary>
        /// Fija el estado. Devuelve true solo si hay que componer un texto nuevo: si el estado no
        /// cambió, o si su texto para ese código ya está en la caché de la línea (una línea que
        /// alterna marcha y tope no genera basura), devuelve false.
        /// </summary>
        internal static bool NeedsText(ProductionLine line, LineStatus status, long code)
        {
            if (line.Status == status && line.StatusCode == code) return false;
            line.Status = status;
            line.StatusCode = code;
            int k = (int)status;
            if (line.TextCodes[k] == code && line.Texts[k] != null)
            {
                line.Detail = line.Texts[k];
                return false;
            }

            line.TextCodes[k] = code;
            return true;
        }

        internal static void SetText(ProductionLine line, string text)
        {
            line.Detail = text;
            line.Texts[(int)line.Status] = text;
        }

        /// <summary>Recetas con más entradas componen el texto sin guardarlo (el catálogo no pasa de cuatro).</summary>
        internal const int MaxCachedInputs = 6;

        /// <summary>
        /// «FALTA …» de la máscara, compuesto una vez por receta y máscara (0.0.96). Antes se
        /// recomponía cada vez que cambiaba lo que faltaba, y tras cada invalidación de textos.
        /// </summary>
        internal static string StarvedText(ProductionLine line, EconomyState economy, RecipeDefinition r, long mask)
        {
            int inputs = r.Inputs.Count;
            if (inputs > MaxCachedInputs) return MissingNames(economy, r, mask);
            if (!ReferenceEquals(line.StarvedRecipe, r))
            {
                int slots = 1 << inputs;
                if (line.StarvedTexts == null || line.StarvedTexts.Length < slots) line.StarvedTexts = new string[slots];
                else Array.Clear(line.StarvedTexts, 0, line.StarvedTexts.Length);
                line.StarvedRecipe = r;
            }

            string text = line.StarvedTexts[mask];
            if (text == null) line.StarvedTexts[mask] = text = MissingNames(economy, r, mask);
            return text;
        }

        internal static string MissingNames(EconomyState economy, RecipeDefinition r, long mask)
        {
            var sb = new System.Text.StringBuilder("FALTA ");
            bool first = true;
            for (int i = 0; i < r.Inputs.Count; i++)
            {
                if ((mask & (1L << i)) == 0) continue;
                if (!first) sb.Append(" · ");
                sb.Append(economy.Catalog[r.Inputs[i].Item].Name);
                first = false;
            }

            return sb.ToString();
        }

        public static string FormatAmount(double value)
        {
            return value >= 1e6 || Math.Abs(value - Math.Round(value)) > 1e-9
                ? value.ToString("0.##", CultureInfo.InvariantCulture)
                : ((long)Math.Round(value)).ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>El mismo texto que <see cref="FormatAmount"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddFormatAmount(TextComposer into, double value)
        {
            return value >= 1e6 || Math.Abs(value - Math.Round(value)) > 1e-9 ? into.Add(value, "0.##") : into.Add((long)Math.Round(value));
        }
    }
}
