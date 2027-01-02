using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Diagnostics;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Manual;
using Retaguardia.Industry.Power;

namespace Retaguardia.Industry.Directorate
{
    /// <summary>
    /// Ejercicio de las competencias delegadas en la dirección de producción (0.0.25). Lo llaman
    /// el sistema (cada minuto de campaña) y las órdenes del mando (retirar una delegación, anular
    /// un acopio). Sin asignaciones salvo al dar una orden o anotar en el diario.
    /// </summary>
    internal static class DirectorateOperations
    {
        private static readonly List<LineDiagnosis> Candidates = new List<LineDiagnosis>(3);
        private static readonly List<string> CandidateTexts = new List<string>(3);
        private static readonly List<string> CandidateKeys = new List<string>(3);

        public static string DelegationName(Delegation d)
        {
            switch (d)
            {
                case Delegation.Orders: return "ÓRDENES DEL DIAGNÓSTICO";
                case Delegation.Works: return "OBRAS Y ACOPIOS";
                default: return "EQUILIBRIO DE EXISTENCIAS";
            }
        }

        /// <summary>Artículos que gestionan el taller y el racionamiento: fuera de los topes de equilibrio.</summary>
        public static bool Excluded(ItemCatalog catalog, ItemId item)
        {
            string key = catalog.KeyOf(item);
            return key == ItemKeys.Fuel || key == ItemKeys.SpareParts || key == ItemKeys.Bearings || key == ItemKeys.Filters;
        }

        /// <summary>Línea que transforma un producto intermedio: tiene entradas y su salida principal no es de taller ni combustible.</summary>
        public static bool Balanceable(ItemCatalog catalog, ProductionLine line)
        {
            return line.Recipe.Inputs.Count > 0 && line.Recipe.Outputs.Count > 0 && !Excluded(catalog, line.Recipe.Outputs[0].Item);
        }

        // ---------------------------------------------------------------- ÓRDENES

        /// <summary>Recomendaciones sin obra que la dirección ejecuta por delegación (no pone en marcha lo que paró el mando).</summary>
        public static bool IsOrder(RemedyKind kind) => kind == RemedyKind.Retool || kind == RemedyKind.Maintain || kind == RemedyKind.Priority || kind == RemedyKind.FillPriority;

        public static void Orders(SimulationContext context, in TickContext tick, DirectorateState state, DiagnosticsState diag, ItemCatalog catalog)
        {
            Candidates.Clear();
            CandidateTexts.Clear();
            CandidateKeys.Clear();
            IReadOnlyList<ResourceBrake> ranking = diag.Ranking;
            for (int k = 0; k < ranking.Count && k < 3; k++)
            {
                ResourceBrake rb = ranking[k];
                if (rb.Lost + 1e-9 < DiagnosticsState.PrimaryLost) break;
                LineDiagnosis d = rb.Worst;
                if (d == null || !IsOrder(d.Remedy)) continue;
                if (d.Remedy == RemedyKind.Retool)
                {
                    // Solo se reequipa una línea que pasa al menos la mitad del tiempo frenada.
                    LineDiagnosis own = d.RemedyLine != null ? diag.Of(d.RemedyLine) : null;
                    if (own == null || own.Brake == LineBrake.None || own.BrakeShare < 0.5) continue;
                }

                string key = OrderKey(d);
                int cooldown = d.Remedy == RemedyKind.Retool ? DirectorateState.RetoolCooldownMinutes : DirectorateState.OrderCooldownMinutes;
                if (state.OrderCooling(key, cooldown) || CandidateKeys.Contains(key)) continue;
                Candidates.Add(d);
                CandidateKeys.Add(key);
                CandidateTexts.Add(DiagnosisText.Remedy(d, catalog));
            }

            // El análisis se rehace con cada orden: primero se eligen, luego se ordenan.
            for (int i = 0; i < Candidates.Count; i++)
            {
                var cmd = new ApplyRemedyCommand(Candidates[i].Line.Key, DirectorateState.Callsign);
                cmd.Execute(context, tick);
                state.MarkOrder(CandidateKeys[i]);
                if (cmd.Status == LineOrderStatus.Done)
                {
                    state.OrdersApplied++;
                    context.Counters.Increment(ProductionCounters.DirectorateOrders);
                    state.Note(DirectorateEntryKind.Order, "ORDEN: " + CandidateTexts[i]);
                }
                else if (cmd.Status != LineOrderStatus.NoChange)
                {
                    state.Note(DirectorateEntryKind.Refused, "ORDEN NO CUMPLIDA: " + CandidateTexts[i]);
                }
            }

            Candidates.Clear();
        }

        private static string OrderKey(LineDiagnosis d)
        {
            // La prioridad de llenado es del artículo en su depósito, la pida quien la pida.
            int item = d.RootItem.IsValid ? d.RootItem.Index : -1;
            ProductionLine subject = d.Remedy == RemedyKind.FillPriority ? null : d.RemedyLine ?? d.Line;
            // Mientras la orden se enfría se pide en cada evaluación: se compone solo si cambia (0.0.96).
            if (d.OrderKey != null && d.OrderKeyRemedy == d.Remedy && ReferenceEquals(d.OrderKeyLine, subject) && d.OrderKeyItem == item) return d.OrderKey;
            d.OrderKey = subject == null
                ? "fill|" + item.ToString(CultureInfo.InvariantCulture)
                : subject.Key + "|" + ((int)d.Remedy).ToString(CultureInfo.InvariantCulture) + "|" + item.ToString(CultureInfo.InvariantCulture);
            d.OrderKeyRemedy = d.Remedy;
            d.OrderKeyLine = subject;
            d.OrderKeyItem = item;
            return d.OrderKey;
        }

        // ---------------------------------------------------------------- RESERVA DE REPUESTOS

        /// <summary>Plazo entre dos anotaciones de la reserva de repuestos en el diario.</summary>
        public const int CrewNoteMinutes = 120;

        /// <summary>
        /// Repuestos que piden las líneas averiadas que aún no están en reparación y las que han
        /// llegado a su umbral de mantenimiento, con la mayor reparación de la planta (la reserva
        /// que cubre la próxima avería).
        /// </summary>
        public static int SparesNeeded(LineState lines, out int broken, out int largestRepair)
        {
            broken = 0;
            largestRepair = 0;
            int need = 0;
            IReadOnlyList<ProductionLine> list = lines.Lines;
            for (int i = 0; i < list.Count; i++)
            {
                ProductionLine line = list[i];
                if (line.Machines <= 0 || !line.Definition.HasWear) continue;
                int repair = line.Definition.MaintenancePartsFor(line.Machines) * LineDefinition.RepairPartsFactor;
                if (repair > largestRepair) largestRepair = repair;
                if (line.ServiceRemaining > 0) continue;
                if (line.Broken)
                {
                    broken++;
                    need += line.PartsForService;
                }
                else if (line.MaintenanceOrdered || (line.MaintenancePolicy > 0 && line.Wear + 1e-9 >= line.MaintenancePolicy))
                {
                    need += line.PartsForService;
                }
            }

            return need;
        }

        /// <summary>
        /// Reserva de repuestos (0.0.95), con las órdenes delegadas: una línea averiada sin repuestos
        /// no vuelve sola, y la planta no los fabrica hasta tener taller. La dirección cubre las
        /// reparaciones pendientes, los mantenimientos en su umbral y la próxima avería poniendo
        /// cuadrillas en la fabricación manual de repuestos y, si le faltan insumos, en la
        /// recolección. Va antes que el acopio: la reparación no espera a la obra.
        /// </summary>
        public static void SpareParts(SimulationContext context, DirectorateState state, EconomyState economy, LineState lines)
        {
            ManualProductionState manual;
            ItemId parts;
            if (!context.Services.TryGet(out manual) || !economy.Catalog.TryGet(ItemKeys.SpareParts, out parts)) return;
            int broken;
            int largest;
            int need = SparesNeeded(lines, out broken, out largest);
            double target = Math.Max(need, largest);
            double have = economy.Base.Get(parts);
            if (target - have <= 1e-9) return;
            TextComposer crews = state.CrewNames.Begin();
            if (!Supply(context, manual, economy.Base, parts, target - have, ManualProductionState.QueueLimit(context.Modifiers), crews)) return;

            // Anota las cuadrillas como mucho una vez por plazo y artículo; la nota se compone solo si se anota (0.0.96).
            state.OrdersApplied++;
            context.Counters.Increment(ProductionCounters.DirectorateCrews);
            string key = state.CrewKey(parts);
            if (state.OrderCooling(key, CrewNoteMinutes)) return;
            state.MarkOrder(key);
            TextComposer t = AddWhole(state.CrewText.Begin().Add("ORDEN: RESERVA DE REPUESTOS: "), have).Add(" DE ");
            AddWhole(t, target);
            if (broken > 0) t.Add(" CON ").Add(broken).Add(broken == 1 ? " LÍNEA AVERIADA" : " LÍNEAS AVERIADAS");
            state.Note(DirectorateEntryKind.Order, t.Add(". CUADRILLAS A ").Add(crews).ToString());
        }

        /// <summary>
        /// Carga en los puestos manuales que fabrican el artículo los ciclos que cubren la falta (hasta
        /// el límite de la cola) y, si al puesto le faltan insumos, la recolección que los da.
        /// Compone en <paramref name="crews"/> los puestos a los que se han mandado cuadrillas nuevas, y dice si hay alguno.
        /// </summary>
        private static bool Supply(SimulationContext context, ManualProductionState manual, Stockpile stock, ItemId item, double shortfall, int limit,
            TextComposer crews)
        {
            bool started = false;
            for (int i = 0; i < manual.Stations.Count && shortfall > 1e-9; i++)
            {
                ManualStation s = manual.Stations[i];
                if (!s.Unlocked) continue;
                double yield = s.Recipe.Outputs.AmountOf(item) * s.YieldFactor;
                if (yield <= 1e-9 || s.Recipe.Inputs.AmountOf(item) > 0) continue;
                int cycles = (int)Math.Min(limit, Math.Ceiling(shortfall / yield - 1e-9));
                int pending = s.Pending;
                shortfall -= Math.Max(cycles, pending) * yield;
                if (cycles <= pending) continue;
                int accepted;
                ManualOperations.Order(s, cycles - pending, context, out accepted);
                if (accepted <= 0) continue;
                Append(crews, ref started, s.Recipe.Name);
                if (s.Recipe.Inputs.Count == 0) continue;

                // Lo que gastará el puesto con toda su cola: si no está en almacén, a recolección (sin escalar la receta).
                double queue = s.Pending;
                for (int j = 0; j < manual.Stations.Count; j++)
                {
                    ManualStation feeder = manual.Stations[j];
                    if (j == i || !CrewFor(feeder, s.Recipe.Inputs, queue, stock) || feeder.Pending >= DirectorateState.CrewCycles) continue;
                    ManualOperations.Order(feeder, DirectorateState.CrewCycles - feeder.Pending, context, out accepted);
                    if (accepted > 0) Append(crews, ref started, feeder.Recipe.Name);
                }
            }

            return crews.Length > 0;
        }

        /// <summary>Añade un puesto a la lista, salvo que su nombre ya esté en ella (como parte de la lista).</summary>
        private static void Append(TextComposer crews, ref bool started, string name)
        {
            if (!started) started = true;
            else if (crews.AsSpan().IndexOf(name.AsSpan(), StringComparison.Ordinal) >= 0) return;
            else crews.Add(", ");
            crews.Add(name);
        }

        private static TextComposer AddWhole(TextComposer into, double value) => into.Add(Math.Floor(value + 1e-9), "0");

        // ---------------------------------------------------------------- OBRAS

        /// <summary>Coste de la obra recomendada (la primera máquina en una ampliación).</summary>
        public static ItemBundle CostOf(SimulationContext context, LineDiagnosis d)
        {
            switch (d.Remedy)
            {
                case RemedyKind.Expand:
                    return d.RemedyLine != null ? d.RemedyLine.Definition.CostForMachine(d.RemedyLine.Machines) : null;
                case RemedyKind.Build:
                    return d.RemedyType != null ? d.RemedyType.BuildCost : null;
                case RemedyKind.Generator:
                    return d.RemedyGenerator != null ? d.RemedyGenerator.BuildCost : null;
                case RemedyKind.StorageWork:
                {
                    IUpgradeWorks works;
                    if (d.RemedyUpgrade == null || !context.Services.TryGet(out works)) return null;
                    return d.RemedyUpgrade.CostForNextLevel(works.LevelOf(d.RemedyUpgrade.Id));
                }

                default:
                    return null;
            }
        }

        /// <summary>Obra que ordena la dirección: la del diagnóstico o el grupo electrógeno que la precede.</summary>
        private struct Work
        {
            public RemedyKind Kind;
            public string Target;
            public string Recipe;
            public string Id;
            public ItemBundle Cost;
            public string Text;

            // De qué se compone el texto (0.0.96): sin material y con el acopio en enfriamiento la obra
            // se evalúa sin usarlo, y solo se compone (Describe) cuando se cursa, se acopia o se aplaza.
            public LineDiagnosis Diagnosis;
            public LineDefinition Line;
            public RecipeDefinition LineRecipe;
            public GeneratorDefinition Before;
            public bool Grid;
            public double LoadKw;
            public double InstalledKw;
        }

        /// <summary>
        /// Compone el texto de la obra (los mismos textos de siempre). Antes de cursar ninguna orden:
        /// cada orden rehace el análisis y cambia el diagnóstico del que sale el texto.
        /// </summary>
        private static void Describe(ref Work work, ItemCatalog catalog)
        {
            if (work.Text != null) return;
            if (work.Grid)
            {
                work.Text = "CONSTRUIR " + work.Before.Name + ": CARGA A PLENA MARCHA DE " + LineOperations.FormatAmount(Math.Ceiling(work.LoadKw - 1e-9)) + " KW SOBRE "
                            + LineOperations.FormatAmount(work.InstalledKw) + " KW INSTALADOS";
                return;
            }

            string text = work.Diagnosis != null
                ? DiagnosisText.Remedy(work.Diagnosis, catalog)
                : DirectorateState.CommissionText(work.Line, work.LineRecipe) + " (ENCARGO DEL MANDO)";
            work.Text = work.Before != null ? "CONSTRUIR " + work.Before.Name + " ANTES DE " + text : text;
        }

        public static void Works(SimulationContext context, in TickContext tick, DirectorateState state, DiagnosticsState diag,
            EconomyState economy, LineState lines)
        {
            if (state.Minute - state.LastWorkMinute < DirectorateState.WorkIntervalMinutes) return;
            if (state.HasCommission && Commission(context, tick, state, economy, lines)) return;
            Work work;
            LineDiagnosis d = null;
            bool powerFirst = GridAhead(context, lines, out work);
            if (!powerFirst)
            {
                ResourceBrake primary = diag.Primary;
                if (primary == null || diag.SustainedMinutes(primary) < DirectorateState.SustainMinutes) return;
                d = primary.Worst;
                if (d == null || !LineDiagnosis.IsWork(d.Remedy)) return;
                if (!Plan(context, d, economy, lines, out work)) return;
                powerFirst = work.Kind == RemedyKind.Generator && d.Remedy != RemedyKind.Generator;
            }

            if (economy.Base.CanAfford(work.Cost))
            {
                Describe(ref work, economy.Catalog);
                LineOrderStatus status;
                if (powerFirst)
                {
                    var cmd = new BuildGeneratorCommand(work.Id);
                    cmd.Execute(context, tick);
                    status = cmd.Status;
                }
                else
                {
                    var cmd = new ApplyRemedyCommand(d.Line.Key, DirectorateState.Callsign);
                    cmd.Execute(context, tick);
                    status = cmd.Status;
                }

                state.LastWorkMinute = state.Minute;
                if (status == LineOrderStatus.Done)
                {
                    state.WorksDone++;
                    if (powerFirst) state.PowerFirst++;
                    context.Counters.Increment(ProductionCounters.DirectorateWorks);
                    state.Note(DirectorateEntryKind.Work, "OBRA: " + work.Text);
                    if (powerFirst) context.Log.Routine(LogChannel.Industry, DirectorateState.Callsign, "OBRA: " + work.Text);
                }
                else
                {
                    state.Note(DirectorateEntryKind.Refused, "OBRA NO EJECUTADA: " + work.Text);
                }

                return;
            }

            if (state.Minute - state.AcopioEndedMinute < DirectorateState.AcopioCooldownMinutes) return;
            if (powerFirst) state.PowerFirst++;
            Describe(ref work, economy.Catalog);
            StartAcopio(context, state, work, economy, lines, DirectorateState.MaxAcopioMinutes, false);
        }

        /// <summary>
        /// Obra encargada por el mando: va antes que las obras propias, que esperan mientras esté
        /// pendiente. Precedida de su grupo electrógeno si la red no la soporta; sin material, acopio
        /// con plazo de hasta 12 h. Si ya no procede (autorización, nave completa, utillaje) se anula
        /// y la dirección vuelve a sus obras.
        /// </summary>
        private static bool Commission(SimulationContext context, in TickContext tick, DirectorateState state, EconomyState economy, LineState lines)
        {
            LineDefinition def;
            RecipeDefinition recipe = null;
            string reason = null;
            if (!lines.Definitions.TryGet(state.CommissionType, out def)) reason = "TIPO DE LÍNEA DESCONOCIDO";
            else if (!LineOrders.IsUnlocked(context, def.RequiredUnlock)) reason = "SIN AUTORIZACIÓN DEL ALTO MANDO";
            else if (lines.CountOf(def.Id) >= def.MaxInstances) reason = "NAVE COMPLETA";
            else if (state.CommissionRecipe != null && (!lines.Recipes.TryGet(state.CommissionRecipe, out recipe) || !LineOrders.IsAvailable(context, recipe))) reason = "UTILLAJE NO DISPONIBLE";
            if (reason != null)
            {
                string note = "ENCARGO ANULADO: " + (def != null ? DirectorateState.CommissionText(def, recipe) : state.CommissionType) + ". " + reason;
                state.ClearCommission();
                state.Note(DirectorateEntryKind.Refused, note);
                context.Log.Routine(LogChannel.Industry, DirectorateState.Callsign, note);
                return false;
            }

            var work = new Work
            {
                Kind = RemedyKind.Build,
                Target = def.Id,
                Recipe = state.CommissionRecipe,
                Cost = def.BuildCost,
                Line = def,
                LineRecipe = recipe,
            };
            GeneratorDefinition generator = GeneratorBefore(context, lines, def.PowerKw * context.Modifiers.Factor(def.PowerStat));
            bool powerFirst = generator != null;
            if (powerFirst)
            {
                work.Kind = RemedyKind.Generator;
                work.Target = null;
                work.Recipe = null;
                work.Id = generator.Id;
                work.Cost = generator.BuildCost;
                work.Before = generator;
            }

            if (economy.Base.CanAfford(work.Cost))
            {
                Describe(ref work, economy.Catalog);
                LineOrderStatus status;
                if (powerFirst)
                {
                    var cmd = new BuildGeneratorCommand(work.Id);
                    cmd.Execute(context, tick);
                    status = cmd.Status;
                }
                else
                {
                    var cmd = new BuildLineCommand(def.Id, state.CommissionRecipe);
                    cmd.Execute(context, tick);
                    status = cmd.Status;
                }

                state.LastWorkMinute = state.Minute;
                if (status == LineOrderStatus.Done)
                {
                    state.WorksDone++;
                    context.Counters.Increment(ProductionCounters.DirectorateWorks);
                    if (powerFirst)
                    {
                        state.PowerFirst++;
                    }
                    else
                    {
                        state.CommissionsBuilt++;
                        state.ClearCommission();
                    }

                    state.Note(DirectorateEntryKind.Work, "OBRA: " + work.Text);
                    context.Log.Routine(LogChannel.Industry, DirectorateState.Callsign, "OBRA: " + work.Text);
                }
                else
                {
                    state.Note(DirectorateEntryKind.Refused, "OBRA NO EJECUTADA: " + work.Text);
                }

                return true;
            }

            if (state.Minute - state.AcopioEndedMinute < DirectorateState.AcopioCooldownMinutes) return true;
            if (powerFirst) state.PowerFirst++;
            Describe(ref work, economy.Catalog);
            StartAcopio(context, state, work, economy, lines, DirectorateState.MaxCommissionAcopioMinutes, !powerFirst);
            return true;
        }

        /// <summary>
        /// La obra a ordenar. Una ampliación o una línea nueva que deja la carga de las líneas en
        /// servicio, a plena marcha, por encima de la potencia instalada va precedida de su grupo
        /// electrógeno (si la red lo admite): ampliar sin potencia solo dispara el disyuntor.
        /// </summary>
        private static bool Plan(SimulationContext context, LineDiagnosis d, EconomyState economy, LineState lines, out Work work)
        {
            work = new Work { Kind = d.Remedy, Diagnosis = d };
            GeneratorDefinition generator = PowerFirst(context, d, lines);
            if (generator != null)
            {
                work.Kind = RemedyKind.Generator;
                work.Id = generator.Id;
                work.Cost = generator.BuildCost;
                work.Before = generator;
                return true;
            }

            switch (d.Remedy)
            {
                case RemedyKind.Expand:
                    if (d.RemedyLine == null) return false;
                    work.Target = d.RemedyLine.Key;
                    break;
                case RemedyKind.Build:
                    if (d.RemedyType == null) return false;
                    work.Target = d.RemedyType.Id;
                    work.Recipe = d.RemedyRecipe != null ? d.RemedyRecipe.Id : null;
                    break;
                case RemedyKind.Generator:
                    if (d.RemedyGenerator == null) return false;
                    work.Id = d.RemedyGenerator.Id;
                    break;
                default:
                    if (d.RemedyUpgrade == null) return false;
                    work.Id = d.RemedyUpgrade.Id;
                    break;
            }

            work.Cost = CostOf(context, d);
            return work.Cost != null;
        }

        /// <summary>
        /// Red por delante de la carga: si las líneas en servicio, a plena marcha, piden más de la
        /// potencia instalada (obras del mando, ampliaciones, reformas), la obra es el grupo que cubre
        /// el déficit, sin esperar a que el apagón sea el cuello de botella.
        /// </summary>
        private static bool GridAhead(SimulationContext context, LineState lines, out Work work)
        {
            work = default(Work);
            PowerGridState grid;
            if (!context.Services.TryGet(out grid)) return false;
            double load = Load(lines);
            double installed = grid.InstalledKw;
            if (load <= installed + 1e-9) return false;
            GeneratorDefinition generator = DiagnosisEngine.GeneratorFor(context, grid, lines, load - installed);
            if (generator == null) return false;
            work.Kind = RemedyKind.Generator;
            work.Id = generator.Id;
            work.Cost = generator.BuildCost;
            work.Before = generator;
            work.Grid = true;
            work.LoadKw = load;
            work.InstalledKw = installed;
            return true;
        }

        /// <summary>Carga a plena marcha de las líneas en servicio (kW).</summary>
        private static double Load(LineState lines)
        {
            double load = 0;
            IReadOnlyList<ProductionLine> list = lines.Lines;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Enabled) load += list[i].Machines * list[i].KwPerMachine;
            }

            return load;
        }

        /// <summary>Grupo que debe preceder a la ampliación o línea nueva (null si la potencia instalada la soporta).</summary>
        private static GeneratorDefinition PowerFirst(SimulationContext context, LineDiagnosis d, LineState lines)
        {
            double added;
            if (d.Remedy == RemedyKind.Expand && d.RemedyLine != null) added = Math.Max(1, d.RemedyAmount) * d.RemedyLine.KwPerMachine;
            else if (d.Remedy == RemedyKind.Build && d.RemedyType != null) added = d.RemedyType.PowerKw * context.Modifiers.Factor(d.RemedyType.PowerStat);
            else return null;
            return GeneratorBefore(context, lines, added);
        }

        /// <summary>Grupo que cubre la carga a plena marcha más <paramref name="added"/> kW sobre la potencia instalada (null si cabe).</summary>
        private static GeneratorDefinition GeneratorBefore(SimulationContext context, LineState lines, double added)
        {
            PowerGridState grid;
            if (added <= 1e-9 || !context.Services.TryGet(out grid)) return null;
            double deficit = Load(lines) + added - grid.InstalledKw;
            return deficit > 1e-9 ? DiagnosisEngine.GeneratorFor(context, grid, lines, deficit) : null;
        }

        /// <summary>
        /// Abre el acopio de la obra si el material se puede reunir en el plazo máximo: para las
        /// líneas que gastan lo que falta sin fabricarlo, abre los topes de equilibrio de quien lo
        /// fabrica y pone las cuadrillas manuales a producirlo. Si no se puede reunir, la obra se
        /// aplaza sin parar nada.
        /// </summary>
        private static void StartAcopio(SimulationContext context, DirectorateState state, Work work, EconomyState economy, LineState lines,
            int maxMinutes, bool commission)
        {
            ItemBundle cost = work.Cost;
            ItemId slowest;
            double hours = GatherHours(context, economy, lines, cost, out slowest);
            double minutes = hours * 60 * DirectorateState.AcopioMargin;
            if (minutes > maxMinutes)
            {
                string reason = double.IsPositiveInfinity(hours)
                    ? "SIN EXCEDENTE DE " + economy.Catalog[slowest].Name + " PARA ACOPIAR"
                    : "REUNIR " + Shortfall(economy, cost) + " LLEVARÍA " + Hours(Math.Ceiling(hours * 2) / 2);
                Defer(context, state, "OBRA APLAZADA: " + work.Text + ". " + reason);
                return;
            }

            state.AcopioKind = work.Kind;
            state.AcopioTarget = work.Target;
            state.AcopioRecipe = work.Recipe;
            state.AcopioWork = work.Id;
            state.AcopioText = work.Text;
            state.AcopioSince = state.Minute;
            state.AcopioDeadline = state.Minute + (long)Math.Max(DirectorateState.AcopioMinutes, Math.Ceiling(minutes / 10) * 10);
            state.AcopioCommission = commission;
            state.AcopioCost = cost;
            state.Acopios++;
            context.Counters.Increment(ProductionCounters.DirectorateAcopios);
            var paused = new StringBuilder();
            IReadOnlyList<ProductionLine> list = lines.Lines;
            for (int i = 0; i < list.Count; i++)
            {
                ProductionLine line = list[i];
                bool produces;
                bool consumes = Touches(line, cost, economy.Base, out produces);

                // El tope de equilibrio de quien fabrica lo que falta se abre mientras dura el acopio.
                if (produces && line.DirectedTarget && line.HasTarget)
                {
                    line.TargetStock = double.PositiveInfinity;
                    line.DirectedTargetValue = double.PositiveInfinity;
                    line.ResetText();
                }

                if (!line.Enabled || !consumes || produces) continue;
                line.Enabled = false;
                line.StalledSeconds = 0;
                line.StallReported = false;
                state.PausedList.Add(line.Key);
                if (paused.Length > 0) paused.Append(", ");
                paused.Append(line.Callsign);
            }

            string crews = Crews(context, state, economy, true);
            lines.Touch();
            string note = "ACOPIO PARA " + work.Text + ". FALTAN " + Shortfall(economy, cost) + " EN UN PLAZO DE " + Hours(state.AcopioMinutesAllowed / 60.0)
                + (crews.Length > 0 ? ". CUADRILLAS A " + crews : string.Empty)
                + (paused.Length > 0 ? ". PARADAS HASTA REUNIRLO: " + paused : ". SIN LÍNEAS QUE PARAR");
            state.Note(DirectorateEntryKind.Acopio, note);
            context.Log.Routine(LogChannel.Industry, DirectorateState.Callsign, note);
        }

        /// <summary>Obra aplazada: se anota (sin repetir la misma nota) y se espera el plazo entre acopios.</summary>
        private static void Defer(SimulationContext context, DirectorateState state, string note)
        {
            state.WorksDeferred++;
            state.AcopioEndedMinute = state.Minute;
            state.LastWorkMinute = state.Minute;
            IReadOnlyList<DirectorateEntry> journal = state.Journal;
            if (journal.Count > 0 && journal[journal.Count - 1].Text == note) return;
            state.Note(DirectorateEntryKind.Refused, note);
            context.Log.Routine(LogChannel.Industry, DirectorateState.Callsign, note);
        }

        /// <summary>Lo que falta de la obra: "146 CHT, 25 LAT".</summary>
        private static string Shortfall(EconomyState economy, ItemBundle cost)
        {
            var text = new StringBuilder();
            for (int c = 0; c < cost.Count; c++)
            {
                double missing = cost[c].Amount - economy.Base.Get(cost[c].Item);
                if (missing <= 1e-9) continue;
                if (text.Length > 0) text.Append(", ");
                text.Append(LineOperations.FormatAmount(Math.Ceiling(missing - 1e-9))).Append(' ').Append(economy.Catalog[cost[c].Item].Abbreviation);
            }

            return text.ToString();
        }

        /// <summary>La línea gasta algo que falta para la obra (y si fabrica algo que falta).</summary>
        private static bool Touches(ProductionLine line, ItemBundle cost, Stockpile stock, out bool produces)
        {
            bool consumes = false;
            produces = false;
            for (int c = 0; c < cost.Count; c++)
            {
                if (stock.Get(cost[c].Item) + 1e-9 >= cost[c].Amount) continue;
                if (line.Recipe.Inputs.AmountOf(cost[c].Item) > 0) consumes = true;
                if (line.Recipe.Outputs.AmountOf(cost[c].Item) > 0) produces = true;
            }

            return consumes;
        }

        /// <summary>
        /// <see cref="CrewFor(ManualStation, ItemBundle, Stockpile)"/> con el coste multiplicado por <paramref name="scale"/>, como
        /// <see cref="ItemBundle.Scale"/>, pero sin crear el lote (0.0.96): lo que gasta un puesto con toda su cola.
        /// </summary>
        private static bool CrewFor(ManualStation station, ItemBundle cost, double scale, Stockpile stock)
        {
            if (!station.Unlocked) return false;
            bool useful = false;
            for (int c = 0; c < cost.Count; c++)
            {
                double amount = SafeNumber.SanitizeNonNegative(cost[c].Amount * scale);
                if (amount <= 0 || stock.Get(cost[c].Item) + 1e-9 >= amount) continue;
                if (station.Recipe.Inputs.AmountOf(cost[c].Item) > 0) return false;
                if (station.Recipe.Outputs.AmountOf(cost[c].Item) > 0) useful = true;
            }

            return useful;
        }

        /// <summary>Puesto manual que la dirección pone a acopiar: fabrica algo que falta y no gasta nada que falte.</summary>
        private static bool CrewFor(ManualStation station, ItemBundle cost, Stockpile stock)
        {
            if (!station.Unlocked) return false;
            bool useful = false;
            for (int c = 0; c < cost.Count; c++)
            {
                if (stock.Get(cost[c].Item) + 1e-9 >= cost[c].Amount) continue;
                if (station.Recipe.Inputs.AmountOf(cost[c].Item) > 0) return false;
                if (station.Recipe.Outputs.AmountOf(cost[c].Item) > 0) useful = true;
            }

            return useful;
        }

        /// <summary>Horas para reunir lo que falta al ritmo nominal de quien lo fabrica, menos lo que gastan las líneas que siguen en marcha (+∞ si no llega).</summary>
        private static double GatherHours(SimulationContext context, EconomyState economy, LineState lines, ItemBundle cost, out ItemId slowest)
        {
            slowest = ItemId.None;
            double worst = 0;
            ManualProductionState manual;
            context.Services.TryGet(out manual);
            IReadOnlyList<ProductionLine> list = lines.Lines;
            for (int c = 0; c < cost.Count; c++)
            {
                ItemId item = cost[c].Item;
                double missing = cost[c].Amount - economy.Base.Get(item);
                if (missing <= 1e-9) continue;
                double rate = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    ProductionLine line = list[i];
                    if (!line.Enabled || !line.RecipeUnlocked) continue;
                    rate += DiagnosisEngine.OutRate(line, item);
                    bool produces;
                    bool consumes = Touches(line, cost, economy.Base, out produces);
                    if (!consumes || produces) rate -= DiagnosisEngine.InRate(line, item);
                }

                if (manual != null)
                {
                    for (int i = 0; i < manual.Stations.Count; i++)
                    {
                        ManualStation s = manual.Stations[i];
                        double amount = s.Recipe.Outputs.AmountOf(item);
                        if (amount <= 0 || !CrewFor(s, cost, economy.Base)) continue;
                        double seconds = s.EffectiveCycleSeconds;
                        if (seconds > 0 && !double.IsInfinity(seconds)) rate += amount * s.YieldFactor * 60.0 / seconds;
                    }
                }

                if (rate <= 1e-9)
                {
                    slowest = item;
                    return double.PositiveInfinity;
                }

                double hours = missing / rate;
                if (hours > worst)
                {
                    worst = hours;
                    slowest = item;
                }
            }

            return worst;
        }

        /// <summary>Mantiene en cola los puestos manuales que acopian lo que falta; devuelve sus nombres si se pide.</summary>
        private static string Crews(SimulationContext context, DirectorateState state, EconomyState economy, bool names)
        {
            ManualProductionState manual;
            if (state.AcopioCost == null || !context.Services.TryGet(out manual)) return string.Empty;
            StringBuilder text = null;
            for (int i = 0; i < manual.Stations.Count; i++)
            {
                ManualStation s = manual.Stations[i];
                if (!CrewFor(s, state.AcopioCost, economy.Base)) continue;
                if (s.Pending < DirectorateState.CrewCycles)
                {
                    int accepted;
                    ManualOperations.Order(s, DirectorateState.CrewCycles - s.Pending, context, out accepted);
                }

                if (!names) continue;
                if (text == null) text = new StringBuilder();
                else text.Append(", ");
                text.Append(s.Recipe.Name);
            }

            return text != null ? text.ToString() : string.Empty;
        }

        /// <summary>Acopio en curso: con el material reunido se ejecuta la obra; vencido el plazo se abandona.</summary>
        public static void StepAcopio(SimulationContext context, in TickContext tick, DirectorateState state, EconomyState economy, LineState lines)
        {
            if (state.AcopioCost == null) state.AcopioCost = RecomputeCost(context, state, lines);
            if (state.AcopioCost == null)
            {
                state.AcopiosAbandoned++;
                EndAcopio(context, state, lines, "ACOPIO ANULADO: LA OBRA YA NO PROCEDE (" + state.AcopioText + ")");
                return;
            }

            if (economy.Base.CanAfford(state.AcopioCost))
            {
                LineOrderStatus status = ExecuteAcopio(context, tick, state);
                string text = state.AcopioText;
                if (status == LineOrderStatus.Done)
                {
                    state.WorksDone++;
                    state.AcopiosCompleted++;
                    if (state.AcopioCommission)
                    {
                        state.CommissionsBuilt++;
                        state.ClearCommission();
                    }

                    context.Counters.Increment(ProductionCounters.DirectorateWorks);
                    state.Note(DirectorateEntryKind.Work, "OBRA CON MATERIAL ACOPIADO: " + text);
                    EndAcopio(context, state, lines, "ACOPIO COMPLETADO: " + text + ". LÍNEAS EN MARCHA");
                }
                else
                {
                    state.AcopiosAbandoned++;
                    EndAcopio(context, state, lines, "OBRA NO EJECUTADA TRAS EL ACOPIO: " + text + ". LÍNEAS EN MARCHA");
                }

                return;
            }

            if (state.Minute >= state.AcopioDeadline)
            {
                state.AcopiosAbandoned++;
                EndAcopio(context, state, lines, "ACOPIO SIN COMPLETAR EN " + Hours(state.AcopioMinutesAllowed / 60.0) + ": " + state.AcopioText + ". LÍNEAS EN MARCHA");
                return;
            }

            Crews(context, state, economy, false);
        }

        private static LineOrderStatus ExecuteAcopio(SimulationContext context, in TickContext tick, DirectorateState state)
        {
            switch (state.AcopioKind)
            {
                case RemedyKind.Expand:
                {
                    var cmd = new ExpandLineCommand(state.AcopioTarget);
                    cmd.Execute(context, tick);
                    return cmd.Status;
                }

                case RemedyKind.Build:
                {
                    var cmd = new BuildLineCommand(state.AcopioTarget, state.AcopioRecipe);
                    cmd.Execute(context, tick);
                    return cmd.Status;
                }

                case RemedyKind.Generator:
                {
                    var cmd = new BuildGeneratorCommand(state.AcopioWork);
                    cmd.Execute(context, tick);
                    return cmd.Status;
                }

                default:
                {
                    IUpgradeWorks works;
                    if (!context.Services.TryGet(out works)) return LineOrderStatus.Invalid;
                    WorksOrderResult result = works.Order(context, tick, state.AcopioWork);
                    return result == WorksOrderResult.Done ? LineOrderStatus.Done
                        : result == WorksOrderResult.InsufficientResources ? LineOrderStatus.InsufficientResources : LineOrderStatus.Invalid;
                }
            }
        }

        /// <summary>Coste de la obra acopiada tras cargar la partida (null si ya no procede).</summary>
        private static ItemBundle RecomputeCost(SimulationContext context, DirectorateState state, LineState lines)
        {
            GameCatalog catalog;
            if (!context.Services.TryGet(out catalog)) return null;
            switch (state.AcopioKind)
            {
                case RemedyKind.Expand:
                {
                    ProductionLine line;
                    return state.AcopioTarget != null && lines.TryGet(state.AcopioTarget, out line) && line.Machines < line.MaxMachines
                        ? line.Definition.CostForMachine(line.Machines) : null;
                }

                case RemedyKind.Build:
                {
                    LineDefinition def;
                    return state.AcopioTarget != null && catalog.Lines.TryGet(state.AcopioTarget, out def) ? def.BuildCost : null;
                }

                case RemedyKind.Generator:
                {
                    GeneratorDefinition def;
                    return state.AcopioWork != null && catalog.Generators.TryGet(state.AcopioWork, out def) ? def.BuildCost : null;
                }

                case RemedyKind.StorageWork:
                {
                    UpgradeDefinition def;
                    IUpgradeWorks works;
                    if (state.AcopioWork == null || !catalog.Upgrades.TryGet(state.AcopioWork, out def) || !context.Services.TryGet(out works)) return null;
                    return works.CanOrder(def.Id) ? def.CostForNextLevel(works.LevelOf(def.Id)) : null;
                }

                default:
                    return null;
            }
        }

        /// <summary>Termina el acopio: reanuda las líneas que paró (si siguen paradas) y anota el motivo.</summary>
        public static void EndAcopio(SimulationContext context, DirectorateState state, LineState lines, string note)
        {
            IReadOnlyList<string> paused = state.Paused;
            for (int i = 0; i < paused.Count; i++)
            {
                ProductionLine line;
                if (!lines.TryGet(paused[i], out line) || line.Enabled) continue;
                line.Enabled = true;
                line.StalledSeconds = 0;
                line.StallReported = false;
            }

            lines.Touch();
            state.AcopioEndedMinute = state.Minute;
            state.LastWorkMinute = state.Minute;
            state.ClearAcopio();
            state.Note(DirectorateEntryKind.Acopio, note);
            context.Log.Routine(LogChannel.Industry, DirectorateState.Callsign, note);
        }

        // ---------------------------------------------------------------- EQUILIBRIO

        public static void Balance(SimulationContext context, DirectorateState state, DiagnosticsState diag, EconomyState economy, LineState lines)
        {
            ItemCatalog catalog = economy.Catalog;
            state.EnsureItems(catalog.Count);

            // 1. Cobertura adaptativa: un tope de equilibrio que frena a un consumidor dobla la del artículo.
            IReadOnlyList<LineDiagnosis> rows = diag.Lines;
            for (int i = 0; i < rows.Count; i++)
            {
                LineDiagnosis d = rows[i];
                if (d.Remedy != RemedyKind.RaiseTarget || d.RemedyLine == null || !d.RemedyLine.DirectedTarget || d.Severity < DiagnosisSeverity.Warning) continue;
                ItemId item = d.RemedyLine.Recipe.Outputs[0].Item;
                if (state.RaiseCoverage(item))
                {
                    string note = "COBERTURA DE " + catalog[item].Name + " ELEVADA A " + Hours(state.CoverageOf(item)) + ": SU TOPE FRENABA A " + d.Line.Callsign;
                    state.Note(DirectorateEntryKind.Coverage, note);
                    context.Log.Routine(LogChannel.Industry, DirectorateState.Callsign, note);
                }
                else
                {
                    state.StillShort(item);
                }
            }

            // 2. Topes: horas de cobertura del consumo nominal, entre dos ciclos y el 90 % del depósito.
            // En el polvorín, además, sin llevarlo por encima del umbral de riesgo de accidente.
            ItemId explosive;
            Economy.Storage.Facility magazine = catalog.TryGet(ItemKeys.Explosive, out explosive) ? economy.Base.Layout.FacilityOf(explosive) : null;
            if (magazine != null && magazine.Unlimited) magazine = null;
            StringBuilder changed = null;
            int count = 0;
            IReadOnlyList<ProductionLine> list = lines.Lines;
            for (int i = 0; i < list.Count; i++)
            {
                ProductionLine line = list[i];
                bool owned = line.DirectedTarget;
                if (line.HasQueue && owned)
                {
                    // Con cola de fabricación mandan los topes de sus órdenes: se retira el de equilibrio.
                    Release(line, lines);
                    continue;
                }

                if (line.HasQueue || (line.HasTarget && !owned)) continue;
                ItemId item = line.Recipe.Outputs.Count > 0 ? line.Recipe.Outputs[0].Item : ItemId.None;
                double demand = item.IsValid && Balanceable(catalog, line) ? diag.Demand(item) : 0;
                if (demand <= 1e-9)
                {
                    if (owned) Release(line, lines);
                    continue;
                }

                double perMachine = line.Recipe.Outputs[0].Amount * line.YieldFactor;
                if (perMachine <= 1e-9) continue;
                // Cargas completas de máquina: hacia arriba si cabe, hacia abajo si lo limita el depósito. Un
                // material de construcción conserva además lo que pide la línea nueva más cara disponible.
                double wanted = Math.Max(state.CoverageOf(item) * demand, DirectorateState.MinCycles * perMachine * line.Machines);
                wanted = Math.Max(wanted, WorkReserve(context, lines, item));
                double cap = DirectorateState.MaxFill * economy.Base.Capacity(item);
                double measure = magazine != null ? magazine.MeasureOf(item) : 0;
                if (measure > 1e-9)
                {
                    double room = LineDefinition.HazardFillThreshold * magazine.Capacity - (magazine.Used - economy.Base.Get(item) * measure);
                    cap = Math.Min(cap, Math.Max(0, room / measure));
                }

                double target = Math.Ceiling(wanted / perMachine - 1e-9) * perMachine;
                if (target > cap + 1e-9) target = Math.Floor(cap / perMachine + 1e-9) * perMachine;
                target = Math.Max(perMachine, target);
                bool had = owned && line.HasTarget;
                if (had && Math.Abs(target - line.TargetStock) <= 0.1 * line.TargetStock && line.TargetStock <= Math.Max(perMachine, cap) + 1e-9) continue;
                bool notable = !had || Math.Abs(target - line.TargetStock) > 0.5 * line.TargetStock;
                line.TargetStock = target;
                line.DirectedTargetValue = target;
                line.ResetText();
                lines.Touch();
                state.TargetsSet++;
                context.Counters.Increment(ProductionCounters.DirectorateTargets);
                if (!notable) continue;
                if (changed == null) changed = new StringBuilder();
                if (count > 0) changed.Append(", ");
                if (count < 6) changed.Append(line.Callsign).Append(' ').Append(LineOperations.FormatAmount(target)).Append(' ').Append(catalog[item].Abbreviation);
                else if (count == 6) changed.Append("…");
                count++;
            }

            if (changed != null)
            {
                string note = "TOPES DE EQUILIBRIO (" + Hours(state.CoverageHours) + " DE CONSUMO): " + changed;
                state.Note(DirectorateEntryKind.Balance, note);
                context.Log.Routine(LogChannel.Industry, DirectorateState.Callsign, note);
            }
        }

        /// <summary>
        /// Reserva de obra: lo que pide del artículo la línea nueva más cara que el mando puede
        /// construir (autorizada y con instalaciones libres). El tope de equilibrio no la impide.
        /// </summary>
        internal static double WorkReserve(SimulationContext context, LineState lines, ItemId item)
        {
            double reserve = 0;
            DefinitionTable<LineDefinition> definitions = lines.Definitions;
            for (int i = 0; i < definitions.Count; i++)
            {
                LineDefinition def = definitions[i];
                double amount = def.BuildCost.AmountOf(item);
                if (amount <= reserve || lines.CountOf(def.Id) >= def.MaxInstances || !LineOrders.IsUnlocked(context, def.RequiredUnlock)) continue;
                reserve = amount;
            }

            return reserve;
        }

        private static void Release(ProductionLine line, LineState lines)
        {
            if (line.HasTarget)
            {
                line.TargetStock = double.PositiveInfinity;
                line.ResetText();
                lines.Touch();
            }

            line.DirectedTargetValue = double.NaN;
        }

        /// <summary>Retira los topes de equilibrio (delegación retirada): las líneas quedan sin tope.</summary>
        public static int ReleaseTargets(DirectorateState state, LineState lines)
        {
            int n = 0;
            IReadOnlyList<ProductionLine> list = lines.Lines;
            for (int i = 0; i < list.Count; i++)
            {
                ProductionLine line = list[i];
                if (!line.DirectedTarget) continue;
                if (line.HasTarget)
                {
                    line.TargetStock = double.PositiveInfinity;
                    line.ResetText();
                    n++;
                }

                line.DirectedTargetValue = double.NaN;
            }

            lines.Touch();
            state.Revision++;
            return n;
        }

        public static string Hours(double hours) => hours.ToString("0.#", CultureInfo.InvariantCulture) + " H";
    }
}
