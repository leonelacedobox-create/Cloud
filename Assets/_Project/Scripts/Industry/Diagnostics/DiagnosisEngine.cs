using System;
using System.Collections.Generic;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Systems;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Planning;
using Retaguardia.Industry.Power;

namespace Retaguardia.Industry.Diagnostics
{
    /// <summary>
    /// Análisis del diagnóstico (0.0.24), una vez por minuto de campaña y bajo demanda. Sin
    /// asignaciones tras el arranque:
    /// 1. balance nominal por artículo: capacidad de las líneas en servicio que lo fabrican,
    ///    consumo de las que lo usan, material que les falta a las frenadas por él y producción
    ///    perdida por falta de hueco;
    /// 2. freno dominante de cada línea (el mayor por encima del 5 % de la capacidad) y el
    ///    artículo que lo explica;
    /// 3. causa raíz: si falta material se sigue al proveedor que más suministro pierde (o, si
    ///    todos trabajan, al mayor, que no da abasto); si no hay hueco, al consumidor; y así hasta
    ///    seis escalones o un ciclo. De la causa sale la recomendación (ampliar, construir,
    ///    reequipar, poner en marcha, elevar tope, mantenimiento, prioridad eléctrica);
    /// 4. líneas que son el cuello de botella de otras y clasificación de recursos por capacidad perdida.
    /// </summary>
    internal static class DiagnosisEngine
    {
        private const int MaxDepth = 6;

        public static void Analyze(DiagnosticsState state, SimulationContext context)
        {
            LineState lines;
            if (!context.Services.TryGet(out lines)) return;
            EconomyState economy = context.Services.Get<EconomyState>();
            ProductionPlanning planning;
            context.Services.TryGet(out planning);
            RecipeGraph graph = planning != null ? planning.Graph : null;
            state.Sync(lines);
            ItemCatalog catalog = economy.Catalog;
            state.EnsureItems(catalog.Count);
            Array.Clear(state.SupplyRate, 0, state.SupplyRate.Length);
            Array.Clear(state.DemandRate, 0, state.DemandRate.Length);
            Array.Clear(state.ShortRate, 0, state.ShortRate.Length);
            Array.Clear(state.ExcessRate, 0, state.ExcessRate.Length);
            IReadOnlyList<LineDiagnosis> list = state.Lines;
            for (int i = 0; i < list.Count; i++) Balance(state, list[i]);

            ItemId parts;
            if (!catalog.TryGet(ItemKeys.SpareParts, out parts)) parts = ItemId.None;
            double utilization = 0;
            int running = 0, braked = 0;
            for (int i = 0; i < list.Count; i++)
            {
                LineDiagnosis d = list[i];
                d.ClearAnalysis();
                Classify(d, parts);
                if (d.Line.Enabled)
                {
                    utilization += d.Working;
                    running++;
                }

                if (d.Severity >= DiagnosisSeverity.Warning) braked++;
            }

            for (int i = 0; i < list.Count; i++)
            {
                LineDiagnosis d = list[i];
                if (d.Brake == LineBrake.None) continue;
                state.Stamp++;
                if (state.Stamp == int.MaxValue)
                {
                    Array.Clear(state.Visit, 0, state.Visit.Length);
                    state.Stamp = 1;
                }

                Explain(state, context, lines, graph, d, d, 0);
            }

            for (int i = 0; i < list.Count; i++)
            {
                LineDiagnosis d = list[i];
                if (d.Root != RootCause.Capacity || d.RootLine == null || ReferenceEquals(d.RootLine, d.Line)) continue;
                LineDiagnosis root = state.Of(d.RootLine);
                if (root != null) root.Constrains++;
            }

            Rank(state, graph);
            state.Utilization = running > 0 ? utilization / running : 0;
            state.Braked = braked;
            state.Revision++;
        }

        /// <summary>Ciclos de toda la línea por hora de campaña con la cadencia vigente (0 si no avanza).</summary>
        public static double CyclesPerHour(ProductionLine line)
        {
            double seconds = line.EffectiveCycleSeconds;
            return seconds > 0 && !double.IsInfinity(seconds) ? line.Machines * 60.0 / seconds : 0;
        }

        /// <summary>Salida por hora del artículo con todas las máquinas.</summary>
        public static double OutRate(ProductionLine line, ItemId item)
        {
            ItemBundle outputs = line.Recipe.Outputs;
            double amount = 0;
            for (int j = 0; j < outputs.Count; j++)
            {
                if (outputs[j].Item.Index == item.Index) amount += outputs[j].Amount;
            }

            return amount > 0 ? amount * line.YieldFactor * CyclesPerHour(line) : 0;
        }

        /// <summary>Consumo por hora del artículo con todas las máquinas.</summary>
        public static double InRate(ProductionLine line, ItemId item)
        {
            ItemBundle inputs = line.Recipe.Inputs;
            double amount = 0;
            for (int j = 0; j < inputs.Count; j++)
            {
                if (inputs[j].Item.Index == item.Index) amount += inputs[j].Amount;
            }

            return amount > 0 ? amount * CyclesPerHour(line) : 0;
        }

        private static void Balance(DiagnosticsState state, LineDiagnosis d)
        {
            ProductionLine line = d.Line;
            RecipeDefinition r = line.Recipe;
            double perHour = CyclesPerHour(line);
            if (perHour <= 0) return;
            bool inService = line.Enabled && line.RecipeUnlocked;
            ItemBundle outputs = r.Outputs;
            ItemBundle inputs = r.Inputs;
            if (inService)
            {
                for (int j = 0; j < outputs.Count; j++) state.SupplyRate[outputs[j].Item.Index] += outputs[j].Amount * line.YieldFactor * perHour;
                for (int j = 0; j < inputs.Count; j++) state.DemandRate[inputs[j].Item.Index] += inputs[j].Amount * perHour;
            }

            if (ReferenceEquals(d.Recipe, r))
            {
                for (int k = 0; k < inputs.Count && k < LineDiagnosis.MaxInputs; k++)
                {
                    if (d.InputShares[k] > 1e-12) state.ShortRate[inputs[k].Item.Index] += inputs[k].Amount * perHour * d.InputShares[k];
                }
            }

            double blocked = d.Shares[(int)LineBrake.Storage];
            if (blocked > 1e-12) state.ExcessRate[outputs[0].Item.Index] += outputs[0].Amount * line.YieldFactor * perHour * blocked;
        }

        private static void Classify(LineDiagnosis d, ItemId parts)
        {
            LineBrake best = LineBrake.None;
            double share = 0;
            for (int c = 1; c < LineDiagnosis.BrakeCount; c++)
            {
                if (d.Shares[c] > share + 1e-12)
                {
                    share = d.Shares[c];
                    best = (LineBrake)c;
                }
            }

            if (share < DiagnosticsState.MinShare) return;
            d.Brake = best;
            d.BrakeShare = share;
            RecipeDefinition r = d.Line.Recipe;
            switch (best)
            {
                case LineBrake.Material:
                {
                    int k = -1;
                    double top = 0;
                    if (ReferenceEquals(d.Recipe, r))
                    {
                        for (int i = 0; i < r.Inputs.Count && i < LineDiagnosis.MaxInputs; i++)
                        {
                            if (d.InputShares[i] > top + 1e-12)
                            {
                                top = d.InputShares[i];
                                k = i;
                            }
                        }
                    }

                    d.BrakeItem = k >= 0 ? r.Inputs[k].Item : ItemId.None;
                    break;
                }

                case LineBrake.Storage:
                case LineBrake.Target:
                    d.BrakeItem = r.Outputs[0].Item;
                    break;
                case LineBrake.Parts:
                    d.BrakeItem = parts;
                    break;
            }

            switch (best)
            {
                case LineBrake.Target:
                case LineBrake.Off:
                case LineBrake.Retool:
                case LineBrake.Refit:
                case LineBrake.Heat:
                    d.Severity = DiagnosisSeverity.Info;
                    break;
                default:
                    d.Severity = share + 1e-9 >= DiagnosticsState.CriticalShare ? DiagnosisSeverity.Critical
                        : share + 1e-9 >= DiagnosticsState.WarningShare ? DiagnosisSeverity.Warning
                        : DiagnosisSeverity.Info;
                    break;
            }
        }

        /// <summary>Explica el freno de <paramref name="subject"/> y deja la causa raíz y la recomendación en <paramref name="target"/>.</summary>
        private static void Explain(DiagnosticsState state, SimulationContext context, LineState lines, RecipeGraph graph,
            LineDiagnosis target, LineDiagnosis subject, int depth)
        {
            ProductionLine line = subject.Line;
            switch (subject.Brake)
            {
                case LineBrake.None:
                    return;
                case LineBrake.Material:
                case LineBrake.Parts:
                    if (!subject.BrakeItem.IsValid)
                    {
                        SetRoot(target, RootCause.Capacity, subject);
                        return;
                    }

                    TraceSupply(state, context, lines, graph, target, subject, subject.BrakeItem, depth);
                    return;
                case LineBrake.Storage:
                    TraceOutlet(state, context, lines, graph, target, subject, subject.BrakeItem, depth);
                    return;
                case LineBrake.Power:
                    SetRoot(target, RootCause.Power, subject);
                    target.RootCut = subject.LastCut;
                    PowerRemedy(state, context, lines, graph, target, line, subject.LastCut);
                    return;
                case LineBrake.Repair:
                case LineBrake.Maintenance:
                    SetRoot(target, RootCause.Maintenance, subject);
                    SetRemedy(target, RemedyKind.Wait, line);
                    return;
                case LineBrake.Wear:
                    SetRoot(target, RootCause.Maintenance, subject);
                    if (line.Definition.HasWear && !line.InService && !line.Broken && !line.MaintenanceOrdered) SetRemedy(target, RemedyKind.Maintain, line);
                    else SetRemedy(target, RemedyKind.Wait, line);
                    return;
                case LineBrake.Heat:
                case LineBrake.Retool:
                case LineBrake.Refit:
                case LineBrake.Safety:
                    SetRoot(target, RootCause.Transient, subject);
                    SetRemedy(target, RemedyKind.Wait, line);
                    return;
                case LineBrake.Off:
                    SetRoot(target, RootCause.Order, subject);
                    SetRemedy(target, RemedyKind.Start, line);
                    return;
                case LineBrake.Locked:
                {
                    SetRoot(target, RootCause.Authorization, subject);
                    RecipeDefinition alternative = Alternative(context, graph, line, ItemId.None);
                    if (alternative != null)
                    {
                        SetRemedy(target, RemedyKind.Retool, line);
                        target.RemedyRecipe = alternative;
                    }

                    return;
                }

                case LineBrake.Target:
                    SetRoot(target, RootCause.Target, subject);
                    if (!ReferenceEquals(subject, target) && line.HasTarget && !line.HasQueue)
                    {
                        SetRemedy(target, RemedyKind.RaiseTarget, line);
                        target.RemedyAmount = RaisedTarget(line);
                    }

                    return;
            }
        }

        /// <summary>Por qué falta <paramref name="item"/>: proveedor parado o frenado, proveedor a plena carga o ninguno.</summary>
        private static void TraceSupply(DiagnosticsState state, SimulationContext context, LineState lines, RecipeGraph graph,
            LineDiagnosis target, LineDiagnosis subject, ItemId item, int depth)
        {
            bool revisit = state.Visit[item.Index] == state.Stamp;
            state.Visit[item.Index] = state.Stamp;
            LineDiagnosis blame = null, biggest = null;
            double blameWeight = 0, biggestRate = 0;
            IReadOnlyList<LineDiagnosis> list = state.Lines;
            for (int i = 0; i < list.Count; i++)
            {
                LineDiagnosis p = list[i];
                if (ReferenceEquals(p, subject)) continue;
                double rate = OutRate(p.Line, item);
                if (rate <= 0) continue;
                if (rate > biggestRate + 1e-12)
                {
                    biggestRate = rate;
                    biggest = p;
                }

                if (p.Brake == LineBrake.None || p.BrakeShare + 1e-9 < DiagnosticsState.SupplierShare) continue;
                double weight = rate * p.BrakeShare;
                if (weight > blameWeight + 1e-12)
                {
                    blameWeight = weight;
                    blame = p;
                }
            }

            if (biggest == null)
            {
                NoProducer(state, context, lines, graph, target, subject, item);
                return;
            }

            if (blame == null || revisit || depth + 1 >= MaxDepth)
            {
                Capacity(state, context, lines, target, biggest, item, false);
                return;
            }

            Explain(state, context, lines, graph, target, blame, depth + 1);
            if (target.Root == RootCause.None) Capacity(state, context, lines, target, biggest, item, false);
        }

        /// <summary>Por qué no hay hueco para <paramref name="item"/>: consumidor parado o frenado, consumidor a plena carga o ninguno.</summary>
        private static void TraceOutlet(DiagnosticsState state, SimulationContext context, LineState lines, RecipeGraph graph,
            LineDiagnosis target, LineDiagnosis subject, ItemId item, int depth)
        {
            if (!item.IsValid)
            {
                SetRoot(target, RootCause.Storage, subject);
                SetRemedy(target, RemedyKind.Storage, subject.Line);
                return;
            }

            // Sin hueco por un límite de stock del mando o por la instalación compartida llena de otras
            // existencias: ningún consumidor lo arregla (pueden estar sin el propio artículo).
            Stockpile stock = context.Services.Get<EconomyState>().Base;
            RoomLimit room = stock.NoRoomReason(item);
            if (room == RoomLimit.StockLimit || room == RoomLimit.Facility)
            {
                SetRoot(target, RootCause.Storage, subject);
                target.RootItem = item;
                target.RootGap = state.Excess(item);
                target.RootRoom = room;
                Economy.Storage.Facility place = room == RoomLimit.Facility && stock.Layout != null ? stock.Layout.FacilityOf(item) : null;
                if (place != null)
                {
                    // Por debajo de prioridad ALTA el artículo aún puede ganar el tramo final del depósito.
                    target.RootPlace = place.Name;
                    target.RootFill = place.Fill;
                    target.RootPriority = stock.Layout.PriorityOf(item);
                    SetRemedy(target, target.RootPriority != Economy.Storage.FillPriority.High ? RemedyKind.FillPriority : RemedyKind.Storage, subject.Line);
                    return;
                }

                SetRemedy(target, RemedyKind.Storage, subject.Line);
                return;
            }

            bool revisit = state.Visit[item.Index] == state.Stamp;
            state.Visit[item.Index] = state.Stamp;
            LineDiagnosis blame = null, biggest = null;
            double blameWeight = 0, biggestRate = 0;
            IReadOnlyList<LineDiagnosis> list = state.Lines;
            for (int i = 0; i < list.Count; i++)
            {
                LineDiagnosis c = list[i];
                if (ReferenceEquals(c, subject)) continue;
                double rate = InRate(c.Line, item);
                if (rate <= 0) continue;
                if (rate > biggestRate + 1e-12)
                {
                    biggestRate = rate;
                    biggest = c;
                }

                if (c.Brake == LineBrake.None || c.BrakeShare + 1e-9 < DiagnosticsState.SupplierShare) continue;
                if (c.Brake == LineBrake.Material && c.BrakeItem.Index == item.Index) continue;
                double weight = rate * c.BrakeShare;
                if (weight > blameWeight + 1e-12)
                {
                    blameWeight = weight;
                    blame = c;
                }
            }

            // Sin consumidor, en ciclo o con el mayor consumidor sin el propio artículo: el depósito
            // lleno es la causa (no la capacidad de quien no tiene material).
            if (biggest == null || revisit || depth + 1 >= MaxDepth
                || (biggest.Brake == LineBrake.Material && biggest.BrakeItem.Index == item.Index && biggest.BrakeShare + 1e-9 >= DiagnosticsState.SupplierShare))
            {
                SetRoot(target, RootCause.Storage, subject);
                target.RootItem = item;
                target.RootGap = state.Excess(item);
                target.RootRoom = RoomLimit.Capacity;
                SetRemedy(target, RemedyKind.Storage, subject.Line);
                return;
            }

            if (blame == null)
            {
                Capacity(state, context, lines, target, biggest, item, true);
                return;
            }

            Explain(state, context, lines, graph, target, blame, depth + 1);
            if (target.Root == RootCause.None) Capacity(state, context, lines, target, biggest, item, true);
        }

        /// <summary>La línea raíz trabaja y no da abasto (o no absorbe): se recomienda crecer lo justo para cubrir el hueco.</summary>
        private static void Capacity(DiagnosticsState state, SimulationContext context, LineState lines, LineDiagnosis target,
            LineDiagnosis root, ItemId item, bool outlet)
        {
            target.ClearRoot();
            target.Root = RootCause.Capacity;
            target.RootLine = root.Line;
            target.RootBrake = root.Brake;
            target.RootItem = item;
            target.RootOutlet = outlet;
            target.RootGap = outlet ? state.Excess(item) : state.Shortfall(item);
            ProductionLine line = root.Line;
            double perMachine = (outlet ? InRate(line, item) : OutRate(line, item)) / Math.Max(1, line.Machines);
            int needed = perMachine > 1e-12 ? (int)Math.Max(1, Math.Ceiling(target.RootGap / perMachine - 1e-9)) : 1;
            Grow(context, lines, target, line, needed);
        }

        /// <summary>
        /// Ampliar la línea raíz con las máquinas cuyo coste cabe en depósito; si la siguiente ya no
        /// cabe (o la línea está completa), construir otra igual; si tampoco, sin orden directa y con
        /// el almacén que la impide.
        /// </summary>
        private static void Grow(SimulationContext context, LineState lines, LineDiagnosis target, ProductionLine line, int needed)
        {
            Stockpile stock = context.Services.Get<EconomyState>().Base;
            LineDefinition def = line.Definition;
            ItemId blocking = ItemId.None;
            int fits = 0;
            int wanted = Math.Min(needed, line.MaxMachines - line.Machines);
            while (fits < wanted)
            {
                ItemId over = Oversized(stock, def.MachineCost, Math.Pow(def.MachineGrowth, Math.Max(0, line.Machines + fits - 1)));
                if (over.IsValid)
                {
                    blocking = over;
                    break;
                }

                fits++;
            }

            if (fits > 0)
            {
                SetRemedy(target, RemedyKind.Expand, line);
                target.RemedyAmount = fits;
                return;
            }

            if (LineOrders.IsUnlocked(context, def.RequiredUnlock) && lines.CountOf(def.Id) < def.MaxInstances)
            {
                ItemId over = Oversized(stock, def.BuildCost, 1);
                if (!over.IsValid)
                {
                    SetRemedy(target, RemedyKind.Build, null);
                    target.RemedyType = def;
                    target.RemedyRecipe = line.Recipe;
                    return;
                }

                if (!blocking.IsValid) blocking = over;
            }

            target.RemedyItem = blocking;
            if (blocking.IsValid) StorageWork(context, stock, target, blocking);
        }

        // Clave de capacidad de cada clase de almacén ("storage.cap.bulk"), sin asignar en el análisis.
        private static readonly string[] StorageStats = BuildStorageStats();

        private static string[] BuildStorageStats()
        {
            Array values = Enum.GetValues(typeof(StorageClass));
            int max = 0;
            foreach (object v in values) max = Math.Max(max, (int)v);
            var stats = new string[max + 1];
            foreach (object v in values) stats[(int)v] = StatKeys.StorageCapacity((StorageClass)v);
            return stats;
        }

        /// <summary>
        /// La ampliación no cabe en el depósito de <paramref name="item"/>: la primera obra de almacén
        /// autorizada que eleva la capacidad de su clase y cuyo siguiente nivel cabe a su vez en depósito.
        /// </summary>
        private static void StorageWork(SimulationContext context, Stockpile stock, LineDiagnosis target, ItemId item)
        {
            IUpgradeWorks works;
            GameCatalog catalog;
            if (!context.Services.TryGet(out works) || !context.Services.TryGet(out catalog)) return;
            int cls = (int)stock.Catalog[item].StorageClass;
            string stat = cls >= 0 && cls < StorageStats.Length ? StorageStats[cls] : null;
            if (stat == null) return;
            DefinitionTable<UpgradeDefinition> upgrades = catalog.Upgrades;
            for (int i = 0; i < upgrades.Count; i++)
            {
                UpgradeDefinition def = upgrades[i];
                if (def.Category != UpgradeCategory.Storage || !Raises(def, stat) || !works.CanOrder(def.Id)) continue;
                int level = works.LevelOf(def.Id);
                if (Oversized(stock, def.BaseCost, Math.Pow(def.CostGrowth, level)).IsValid) continue;
                SetRemedy(target, RemedyKind.StorageWork, null);
                target.RemedyUpgrade = def;
                target.RemedyAmount = level + 1;
                return;
            }
        }

        private static bool Raises(UpgradeDefinition def, string stat)
        {
            for (int i = 0; i < def.EffectsPerLevel.Count; i++)
            {
                StatModifier m = def.EffectsPerLevel[i];
                if (m.Value > 0 && string.Equals(m.Stat, stat, StringComparison.Ordinal)) return true;
            }

            return false;
        }

        /// <summary>
        /// Línea sin energía: con la demanda a plena carga por encima de la red, un grupo electrógeno
        /// (red autorizada, bancada libre, obra que cabe en depósito y gasóleo en base o en
        /// fabricación); si no, prioridad ALTA cuando la barra protegida la sostiene (o en deslastre);
        /// con el gasóleo racionado o los grupos secos, la obra que repone su fabricación (0.0.25);
        /// si no, ampliar generación sin orden directa.
        /// </summary>
        private static void PowerRemedy(DiagnosticsState state, SimulationContext context, LineState lines, RecipeGraph graph,
            LineDiagnosis target, ProductionLine line, PowerCut cut)
        {
            PowerGridState grid;
            context.Services.TryGet(out grid);
            double demand = 0, high = 0;
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                ProductionLine l = lines.Lines[i];
                if (!l.Enabled) continue;
                double kw = l.Machines * l.KwPerMachine;
                demand += kw;
                if (l.Priority == PowerPriority.High) high += kw;
            }

            if (grid != null && cut != PowerCut.Rationed && demand > grid.CapacityKw + 1e-9)
            {
                GeneratorDefinition gen = GeneratorFor(context, grid, lines, demand - grid.CapacityKw);
                if (gen != null)
                {
                    SetRemedy(target, RemedyKind.Generator, null);
                    target.RemedyGenerator = gen;
                    return;
                }
            }

            if (line.Priority != PowerPriority.High
                && (cut == PowerCut.Shed || (cut == PowerCut.Blackout && grid != null && high + line.Machines * line.KwPerMachine <= grid.CapacityKw + 1e-9)))
            {
                SetRemedy(target, RemedyKind.Priority, line);
                return;
            }

            if (FuelShort(context, cut) && FuelWork(state, context, lines, graph, target)) return;
            SetRemedy(target, RemedyKind.Generation, null);
        }

        /// <summary>Corte por gasóleo: régimen de racionamiento, o grupos sin capacidad con el depósito de gasóleo vacío.</summary>
        private static bool FuelShort(SimulationContext context, PowerCut cut)
        {
            if (cut == PowerCut.Rationed) return true;
            if (cut != PowerCut.NoCapacity) return false;
            EconomyState economy = context.Services.Get<EconomyState>();
            ItemId fuel;
            return economy.Catalog.TryGet(ItemKeys.Fuel, out fuel) && economy.Base.Get(fuel) <= 1e-9;
        }

        /// <summary>
        /// Obra que repone el gasóleo. Se sigue la cadena desde el gasóleo: el proveedor principal que
        /// trabaja sin freno crece una máquina (u otra línea igual); el que espera un material lleva al
        /// proveedor de ese material (el crudo de la destilación); el que se queda sin energía por el
        /// racionamiento o el deslastre pasa a prioridad ALTA; sin proveedor se construye la línea del
        /// utillaje automático autorizado. Proveedor frenado por otra causa: sin obra (su propio
        /// diagnóstico lo explica).
        /// </summary>
        private static bool FuelWork(DiagnosticsState state, SimulationContext context, LineState lines, RecipeGraph graph, LineDiagnosis target)
        {
            EconomyState economy = context.Services.Get<EconomyState>();
            ItemId item;
            if (!economy.Catalog.TryGet(ItemKeys.Fuel, out item)) return false;
            IReadOnlyList<LineDiagnosis> list = state.Lines;
            for (int depth = 0; depth < MaxDepth; depth++)
            {
                LineDiagnosis biggest = null;
                double best = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    double rate = OutRate(list[i].Line, item);
                    if (rate <= best + 1e-12) continue;
                    best = rate;
                    biggest = list[i];
                }

                if (biggest == null) return BuildFor(context, lines, graph, target, item);
                if (biggest.Brake == LineBrake.Material && biggest.BrakeItem.IsValid && biggest.BrakeItem.Index != item.Index)
                {
                    item = biggest.BrakeItem;
                    continue;
                }

                // Cadena del gasóleo cortada por el propio racionamiento: a la barra protegida.
                if (biggest.Brake == LineBrake.Power && biggest.Line.Priority != PowerPriority.High
                    && (biggest.LastCut == PowerCut.Rationed || biggest.LastCut == PowerCut.Shed || biggest.LastCut == PowerCut.NoCapacity))
                {
                    SetRemedy(target, RemedyKind.Priority, biggest.Line);
                    return true;
                }

                if (biggest.Brake != LineBrake.None) return false;
                Grow(context, lines, target, biggest.Line, 1);
                if (target.Remedy != RemedyKind.None) return true;
                target.RemedyItem = ItemId.None;
                return false;
            }

            return false;
        }

        /// <summary>Construir la primera línea autorizada con bancada libre y obra que cabe en depósito que fabrique <paramref name="item"/> con utillaje automático.</summary>
        private static bool BuildFor(SimulationContext context, LineState lines, RecipeGraph graph, LineDiagnosis target, ItemId item)
        {
            if (graph == null) return false;
            Stockpile stock = context.Services.Get<EconomyState>().Base;
            IReadOnlyList<RecipeDefinition> producers = graph.ProducersOf(item);
            for (int i = 0; i < producers.Count; i++)
            {
                RecipeDefinition r = producers[i];
                if (r.Station == RecipeStation.Manual || r.Station == RecipeStation.Dock || !LineOrders.IsAvailable(context, r)) continue;
                LineDefinition type = TypeFor(lines, r.Station);
                if (type == null || !LineOrders.IsUnlocked(context, type.RequiredUnlock) || lines.CountOf(type.Id) >= type.MaxInstances) continue;
                if (Oversized(stock, type.BuildCost, 1).IsValid) continue;
                SetRemedy(target, RemedyKind.Build, null);
                target.RemedyType = type;
                target.RemedyRecipe = r;
                return true;
            }

            return false;
        }

        /// <summary>El grupo construible más pequeño que cubre el déficit (o el mayor si ninguno lo cubre).</summary>
        internal static GeneratorDefinition GeneratorFor(SimulationContext context, PowerGridState grid, LineState lines, double deficit)
        {
            EconomyState economy = context.Services.Get<EconomyState>();
            ItemId fuel;
            if (!economy.Catalog.TryGet(ItemKeys.Fuel, out fuel)) return null;
            bool fueled = economy.Base.Get(fuel) > 1e-9;
            for (int i = 0; i < lines.Lines.Count && !fueled; i++)
            {
                ItemBundle outputs = lines.Lines[i].Recipe.Outputs;
                for (int j = 0; j < outputs.Count; j++)
                {
                    if (outputs[j].Item.Index == fuel.Index) fueled = true;
                }
            }

            if (!fueled) return null;
            GeneratorDefinition best = null;
            for (int i = 0; i < grid.Definitions.Count; i++)
            {
                GeneratorDefinition def = grid.Definitions[i];
                if (def.Fixed || !LineOrders.IsUnlocked(context, def.RequiredUnlock) || grid.CountOf(def.Id) >= def.MaxInstances) continue;
                if (Oversized(economy.Base, def.BuildCost, 1).IsValid) continue;
                bool covers = def.CapacityKw + 1e-9 >= deficit;
                if (best == null) best = def;
                else if (covers && (best.CapacityKw + 1e-9 < deficit || def.CapacityKw < best.CapacityKw)) best = def;
                else if (!covers && best.CapacityKw + 1e-9 < deficit && def.CapacityKw > best.CapacityKw) best = def;
            }

            return best;
        }

        /// <summary>Primer artículo del coste que supera la capacidad de su almacén (nunca se podría pagar).</summary>
        private static ItemId Oversized(Stockpile stock, ItemBundle cost, double factor)
        {
            for (int i = 0; i < cost.Count; i++)
            {
                if (Math.Ceiling(cost[i].Amount * factor - 1e-9) > stock.Capacity(cost[i].Item) + 1e-9) return cost[i].Item;
            }

            return ItemId.None;
        }

        /// <summary>Ninguna línea fabrica el artículo: construir o reequipar si hay utillaje; si no, manual o externo.</summary>
        private static void NoProducer(DiagnosticsState state, SimulationContext context, LineState lines, RecipeGraph graph,
            LineDiagnosis target, LineDiagnosis subject, ItemId item)
        {
            target.ClearRoot();
            target.RootItem = item;
            target.RootGap = state.Shortfall(item);
            target.RootBrake = subject.Brake;
            RecipeDefinition automatic = null;
            bool anyRecipe = false;
            if (graph != null)
            {
                IReadOnlyList<RecipeDefinition> producers = graph.ProducersOf(item);
                for (int i = 0; i < producers.Count; i++)
                {
                    RecipeDefinition r = producers[i];
                    anyRecipe = true;
                    if (r.Station == RecipeStation.Manual || r.Station == RecipeStation.Dock) continue;
                    if (!LineOrders.IsAvailable(context, r) || TypeFor(lines, r.Station) == null) continue;
                    automatic = r;
                    break;
                }
            }

            if (automatic != null)
            {
                target.Root = RootCause.NoProducer;
                LineDefinition type = TypeFor(lines, automatic.Station);
                if (LineOrders.IsUnlocked(context, type.RequiredUnlock) && lines.CountOf(type.Id) < type.MaxInstances)
                {
                    SetRemedy(target, RemedyKind.Build, null);
                    target.RemedyType = type;
                    target.RemedyRecipe = automatic;
                    return;
                }

                ProductionLine idle = MostIdle(state, automatic.Station, subject.Line, target.Line);
                if (idle != null)
                {
                    SetRemedy(target, RemedyKind.Retool, idle);
                    target.RemedyRecipe = automatic;
                }

                return;
            }

            target.Root = anyRecipe ? RootCause.ManualOnly : RootCause.External;
            RecipeDefinition alternative = Alternative(context, graph, target.Line, item);
            if (alternative != null)
            {
                SetRemedy(target, RemedyKind.Retool, target.Line);
                target.RemedyRecipe = alternative;
            }
        }

        private static LineDefinition TypeFor(LineState lines, RecipeStation station)
        {
            DefinitionTable<LineDefinition> defs = lines.Definitions;
            for (int i = 0; i < defs.Count; i++)
            {
                if (defs[i].Station == station) return defs[i];
            }

            return null;
        }

        /// <summary>Línea de ese puesto con menos utilización (sin contar las dos en estudio).</summary>
        private static ProductionLine MostIdle(DiagnosticsState state, RecipeStation station, ProductionLine skipA, ProductionLine skipB)
        {
            ProductionLine best = null;
            double working = double.PositiveInfinity;
            IReadOnlyList<LineDiagnosis> list = state.Lines;
            for (int i = 0; i < list.Count; i++)
            {
                ProductionLine l = list[i].Line;
                if (l.Definition.Station != station || ReferenceEquals(l, skipA) || ReferenceEquals(l, skipB)) continue;
                if (list[i].Working < working - 1e-12)
                {
                    working = list[i].Working;
                    best = l;
                }
            }

            return best;
        }

        /// <summary>Otro utillaje disponible del mismo puesto con la misma salida principal que no use <paramref name="avoid"/>.</summary>
        private static RecipeDefinition Alternative(SimulationContext context, RecipeGraph graph, ProductionLine line, ItemId avoid)
        {
            if (graph == null) return null;
            ItemId primary = line.Recipe.Outputs[0].Item;
            IReadOnlyList<RecipeDefinition> producers = graph.ProducersOf(primary);
            for (int i = 0; i < producers.Count; i++)
            {
                RecipeDefinition r = producers[i];
                if (ReferenceEquals(r, line.Recipe) || r.Station != line.Definition.Station) continue;
                if (r.Outputs[0].Item.Index != primary.Index || !LineOrders.IsAvailable(context, r)) continue;
                if (avoid.IsValid && Uses(r, avoid)) continue;
                return r;
            }

            return null;
        }

        private static bool Uses(RecipeDefinition r, ItemId item)
        {
            for (int i = 0; i < r.Inputs.Count; i++)
            {
                if (r.Inputs[i].Item.Index == item.Index) return true;
            }

            return false;
        }

        /// <summary>Nuevo tope propuesto: el doble, y al menos cuatro ciclos de la línea completa.</summary>
        public static double RaisedTarget(ProductionLine line)
        {
            return Math.Ceiling(Math.Max(line.TargetStock * 2, line.OutputPerCycle * 4) - 1e-9);
        }

        private static void SetRoot(LineDiagnosis target, RootCause cause, LineDiagnosis subject)
        {
            target.ClearRoot();
            target.Root = cause;
            target.RootLine = subject.Line;
            target.RootBrake = subject.Brake;
            target.RootItem = subject.BrakeItem;
        }

        private static void SetRemedy(LineDiagnosis target, RemedyKind kind, ProductionLine line)
        {
            target.Remedy = kind;
            target.RemedyLine = line;
        }

        /// <summary>Agrupa las líneas por el recurso de su freno dominante y ordena por capacidad perdida.</summary>
        private static void Rank(DiagnosticsState state, RecipeGraph graph)
        {
            List<ResourceBrake> ranking = state.RankingList;
            ranking.Clear();
            int used = 0;
            IReadOnlyList<LineDiagnosis> list = state.Lines;
            for (int i = 0; i < list.Count; i++)
            {
                LineDiagnosis d = list[i];
                if (ResourceBrake.IsBenign(d.Brake)) continue;
                LineBrake group = ResourceBrake.GroupOf(d.Brake);
                ItemId item = group == LineBrake.Material || group == LineBrake.Storage ? d.BrakeItem : ItemId.None;
                int key = ResourceBrake.KeyOf(group, item);
                ResourceBrake rb = null;
                for (int k = 0; k < ranking.Count; k++)
                {
                    if (ranking[k].Key == key)
                    {
                        rb = ranking[k];
                        break;
                    }
                }

                if (rb == null)
                {
                    if (used == state.RankingPool.Count) state.RankingPool.Add(new ResourceBrake());
                    rb = state.RankingPool[used++];
                    rb.Brake = group;
                    rb.Item = item;
                    rb.Lines = 0;
                    rb.Lost = 0;
                    rb.Worst = null;
                    ranking.Add(rb);
                }

                rb.Lines++;
                rb.Lost += d.BrakeShare;
                if (rb.Worst == null || d.BrakeShare > rb.Worst.BrakeShare + 1e-12) rb.Worst = d;
            }

            // Inserción: pocas entradas y sin basura.
            for (int i = 1; i < ranking.Count; i++)
            {
                ResourceBrake x = ranking[i];
                int j = i - 1;
                while (j >= 0 && Before(x, ranking[j], graph))
                {
                    ranking[j + 1] = ranking[j];
                    j--;
                }

                ranking[j + 1] = x;
            }
        }

        private static bool Before(ResourceBrake a, ResourceBrake b, RecipeGraph graph)
        {
            if (Math.Abs(a.Lost - b.Lost) > 1e-9) return a.Lost > b.Lost;
            if (a.Lines != b.Lines) return a.Lines > b.Lines;
            int ta = graph != null && a.Item.IsValid ? graph.TierOf(a.Item) : 0;
            int tb = graph != null && b.Item.IsValid ? graph.TierOf(b.Item) : 0;
            if (ta != tb) return ta < tb;
            return a.Key < b.Key;
        }
    }
}
