using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Industry.Lines
{
    /// <summary>Líneas automáticas construidas en Base Central, en orden de construcción.</summary>
    public sealed class LineState : ISaveParticipant, IStateHashContributor
    {
        private readonly List<ProductionLine> _lines = new List<ProductionLine>();

        public LineState(DefinitionTable<LineDefinition> definitions, DefinitionTable<RecipeDefinition> recipes)
        {
            Definitions = definitions ?? throw new ArgumentNullException(nameof(definitions));
            Recipes = recipes ?? throw new ArgumentNullException(nameof(recipes));
        }

        public DefinitionTable<LineDefinition> Definitions { get; }

        public DefinitionTable<RecipeDefinition> Recipes { get; }

        public IReadOnlyList<ProductionLine> Lines => _lines;

        /// <summary>Se incrementa al construir, ampliar o reconfigurar: la presentación recompone tarjetas.</summary>
        public long Revision { get; private set; }

        public int CountOf(string lineTypeId)
        {
            int n = 0;
            for (int i = 0; i < _lines.Count; i++)
            {
                if (_lines[i].Definition.Id == lineTypeId) n++;
            }

            return n;
        }

        public bool TryGet(string key, out ProductionLine line)
        {
            for (int i = 0; i < _lines.Count; i++)
            {
                if (_lines[i].Key == key)
                {
                    line = _lines[i];
                    return true;
                }
            }

            line = null;
            return false;
        }

        /// <summary>Máquinas instaladas en todas las líneas.</summary>
        public int TotalMachines
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _lines.Count; i++) n += _lines[i].Machines;
                return n;
            }
        }

        /// <summary>Recetas que admite un tipo de línea, en orden de catálogo.</summary>
        public void RecipesFor(LineDefinition definition, List<RecipeDefinition> results)
        {
            results.Clear();
            foreach (RecipeDefinition r in Recipes)
            {
                if (r.Station == definition.Station) results.Add(r);
            }
        }

        internal ProductionLine Add(LineDefinition definition, RecipeDefinition recipe)
        {
            int serial = 1;
            for (int i = 0; i < _lines.Count; i++)
            {
                if (_lines[i].Definition.Id == definition.Id && _lines[i].Serial >= serial) serial = _lines[i].Serial + 1;
            }

            var line = new ProductionLine(definition, serial, recipe);
            _lines.Add(line);
            Touch();
            return line;
        }

        internal void Touch() => Revision++;

        public string SaveKey => "ind.lines";

        public JsonObject CaptureState()
        {
            var lines = new JsonArray();
            foreach (ProductionLine l in _lines)
            {
                var o = new JsonObject();
                o.Set("type", l.Definition.Id);
                o.Set("serial", l.Serial);
                o.Set("recipe", l.Recipe.Id);
                o.Set("machines", l.Machines);
                o.Set("enabled", l.Enabled);
                o.Set("target", l.HasTarget ? l.TargetStock : -1);
                if (l.DirectedTarget) o.Set("directed", l.HasTarget ? l.TargetStock : -1);
                o.Set("running", l.Running);
                o.Set("active", l.ActiveMachines);
                o.Set("progress", l.ProgressSeconds);
                o.Set("retool", l.RetoolRemaining);
                o.Set("cycles", l.CyclesCompleted);
                o.Set("produced", l.Produced);
                o.Set("stalled", l.StalledSeconds);
                o.Set("reported", l.StallReported);
                o.Set("heat", l.Heat);
                o.Set("machineCycles", l.MachineCycles);
                o.Set("rejected", l.Rejected);
                o.Set("rejectCarry", l.RejectCarry);
                o.Set("spilled", l.Spilled);
                o.Set("lost", l.Lost);
                o.Set("incidents", l.Incidents);
                o.Set("safety", l.SafetyRemaining);
                o.Set("priority", (int)l.Priority);
                o.Set("wear", l.Wear);
                o.Set("policy", l.MaintenancePolicy);
                o.Set("ordered", l.MaintenanceOrdered);
                o.Set("broken", l.Broken);
                o.Set("service", l.ServiceRemaining);
                o.Set("serviceTotal", l.ServiceTotal);
                o.Set("breakdowns", l.Breakdowns);
                o.Set("maintenances", l.Maintenances);
                o.Set("partsUsed", l.PartsUsed);
                o.Set("partsShort", l.PartsShortReported);
                o.Set("limit", (int)l.LoadLimit);
                o.Set("limitInput", l.LimitInput);
                if (l.HasQueue || l.StandingRecipe != null || l.QueueSwitches > 0 || l.LotsCompleted > 0)
                {
                    var queue = new JsonArray();
                    foreach (QueueEntry e in l.QueueEntries)
                    {
                        var qe = new JsonObject();
                        qe.Set("recipe", e.Recipe.Id);
                        qe.Set("mode", (int)e.Mode);
                        qe.Set("amount", e.Amount);
                        qe.Set("delivered", e.Delivered);
                        queue.Add(qe);
                    }

                    o.Set("queue", queue);
                    o.Set("queueActive", l.QueueActive);
                    if (l.StandingRecipe != null) o.Set("standing", l.StandingRecipe.Id);
                    o.Set("queueSwitches", l.QueueSwitches);
                    o.Set("lots", l.LotsCompleted);
                }

                lines.Add(o);
            }

            var root = new JsonObject();
            root.Set("lines", lines);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            _lines.Clear();
            JsonArray lines = state.GetArray("lines", true);
            for (int i = 0; i < lines.Count; i++)
            {
                JsonObject o = lines[i].AsObject();
                LineDefinition def;
                string type = o.GetString("type", string.Empty);
                if (!Definitions.TryGet(type, out def))
                {
                    context.Warn("TIPO DE LÍNEA RETIRADO DEL CATÁLOGO: " + type + ". LÍNEA DESMANTELADA");
                    continue;
                }

                RecipeDefinition recipe;
                string recipeId = o.GetString("recipe", def.DefaultRecipe);
                bool recipeOk = Recipes.TryGet(recipeId, out recipe) && recipe.Station == def.Station;
                if (!recipeOk)
                {
                    context.Warn("UTILLAJE RETIRADO DEL CATÁLOGO: " + recipeId + ". LÍNEA REEQUIPADA CON " + def.DefaultRecipe);
                    recipe = Recipes.Require(def.DefaultRecipe);
                }

                var line = new ProductionLine(def, Math.Max(1, o.GetInt("serial", i + 1)), recipe);
                line.Machines = Math.Max(1, Math.Min(def.MaxMachines + LineDefinition.MaxExtraMachines, o.GetInt("machines", 1)));
                line.Enabled = o.GetBool("enabled", true);
                double target = o.GetDouble("target", -1);
                line.TargetStock = target >= 0 ? target : double.PositiveInfinity;
                if (o.Has("directed")) line.DirectedTargetValue = line.TargetStock;
                if (recipeOk)
                {
                    line.Running = o.GetBool("running", false);
                    line.ActiveMachines = line.Running ? Math.Max(1, Math.Min(line.Machines, o.GetInt("active", 1))) : 0;
                    line.ProgressSeconds = line.Running ? Math.Max(0, Math.Min(recipe.Seconds, o.GetDouble("progress", 0))) : 0;
                }

                line.RetoolRemaining = Math.Max(0, Math.Min(def.RetoolSeconds, o.GetDouble("retool", 0)));
                line.CyclesCompleted = Math.Max(0, o.GetLong("cycles", 0));
                line.Produced = Math.Max(0, o.GetDouble("produced", 0));
                line.StalledSeconds = Math.Max(0, o.GetDouble("stalled", 0));
                line.StallReported = o.GetBool("reported", false);
                line.Heat = def.HasHeat ? Math.Max(0, Math.Min(1, o.GetDouble("heat", 0))) : 1;
                line.MachineCycles = Math.Max(0, o.GetLong("machineCycles", line.CyclesCompleted));
                line.Rejected = Math.Max(0, o.GetDouble("rejected", 0));
                line.RejectCarry = Math.Max(0, Math.Min(1, o.GetDouble("rejectCarry", 0)));
                line.Spilled = Math.Max(0, o.GetDouble("spilled", 0));
                line.Lost = Math.Max(0, o.GetDouble("lost", 0));
                line.Incidents = Math.Max(0, o.GetInt("incidents", 0));
                line.SafetyRemaining = Math.Max(0, Math.Min(def.SafetyHoldSeconds, o.GetDouble("safety", 0)));
                int priority = o.GetInt("priority", (int)PowerPriority.Normal);
                line.Priority = priority < (int)PowerPriority.Low || priority > (int)PowerPriority.High ? PowerPriority.Normal : (PowerPriority)priority;
                if (def.HasWear)
                {
                    line.Wear = Math.Max(0, Math.Min(1, o.GetDouble("wear", 0)));
                    double policy = o.GetDouble("policy", LineDefinition.DefaultMaintenancePolicy);
                    line.MaintenancePolicy = LineDefinition.IsPolicy(policy) ? policy : LineDefinition.DefaultMaintenancePolicy;
                    line.MaintenanceOrdered = o.GetBool("ordered", false);
                    line.Broken = o.GetBool("broken", false);
                    double total = Math.Max(0, o.GetDouble("serviceTotal", 0));
                    line.ServiceRemaining = Math.Max(0, Math.Min(total, o.GetDouble("service", 0)));
                    line.ServiceTotal = line.ServiceRemaining > 0 ? total : 0;
                    line.Breakdowns = Math.Max(0, o.GetInt("breakdowns", 0));
                    line.Maintenances = Math.Max(0, o.GetInt("maintenances", 0));
                    line.PartsUsed = Math.Max(0, o.GetDouble("partsUsed", 0));
                    line.PartsShortReported = o.GetBool("partsShort", false);
                }

                int limit = o.GetInt("limit", 0);
                line.LoadLimit = limit == (int)Diagnostics.LineBrake.Material || limit == (int)Diagnostics.LineBrake.Storage || limit == (int)Diagnostics.LineBrake.Target
                    ? (Diagnostics.LineBrake)limit
                    : Diagnostics.LineBrake.None;
                int limitInput = o.GetInt("limitInput", -1);
                line.LimitInput = line.LoadLimit == Diagnostics.LineBrake.Material && limitInput >= 0 && limitInput < line.Recipe.Inputs.Count ? limitInput : -1;
                RestoreQueue(line, o, context);
                _lines.Add(line);
            }

            Touch();
        }

        private void RestoreQueue(ProductionLine line, JsonObject o, RestoreContext context)
        {
            JsonArray queue = o.GetArray("queue", true);
            int active = o.GetInt("queueActive", -1);
            if (queue != null)
            {
                for (int k = 0; k < queue.Count && line.QueueEntries.Count < LineQueue.MaxEntries; k++)
                {
                    JsonObject qe = queue[k].AsObject();
                    string id = qe.GetString("recipe", string.Empty);
                    RecipeDefinition recipe;
                    int mode = qe.GetInt("mode", (int)QueueMode.Lot);
                    if (!Recipes.TryGet(id, out recipe) || recipe.Station != line.Definition.Station || mode < (int)QueueMode.Lot || mode > (int)QueueMode.Continuous)
                    {
                        context.Warn("ORDEN DE FABRICACIÓN DE " + line.Callsign + " RETIRADA: UTILLAJE " + id + " NO ADMITIDO");
                        if (active == k) active = -1;
                        else if (active > k) active--;
                        continue;
                    }

                    var entry = new QueueEntry(recipe, (QueueMode)mode, Math.Max(1, Math.Min(LineQueue.MaxAmount, qe.GetDouble("amount", 1))));
                    entry.Delivered = entry.Mode == QueueMode.Lot ? Math.Max(0, qe.GetDouble("delivered", 0)) : 0;
                    line.QueueEntries.Add(entry);
                }
            }

            line.QueueActive = active >= 0 && active < line.QueueEntries.Count ? active : -1;
            RecipeDefinition standing;
            string standingId = o.GetString("standing", null);
            line.StandingRecipe = standingId != null && Recipes.TryGet(standingId, out standing) && standing.Station == line.Definition.Station ? standing
                : line.HasQueue ? line.Recipe : null;
            line.QueueSwitches = Math.Max(0, o.GetLong("queueSwitches", 0));
            line.LotsCompleted = Math.Max(0, o.GetInt("lots", 0));
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(_lines.Count);
            foreach (ProductionLine l in _lines)
            {
                hasher.Add(l.Key).Add(l.Recipe.Id).Add(l.Machines).Add(l.Enabled).Add(l.HasTarget ? l.TargetStock : -1).Add(l.DirectedTarget)
                    .Add(l.Running).Add(l.ActiveMachines).Add(l.ProgressSeconds).Add(l.RetoolRemaining)
                    .Add(l.CyclesCompleted).Add(l.Produced).Add(l.StalledSeconds).Add(l.StallReported).Add(l.Heat)
                    .Add(l.MachineCycles).Add(l.Rejected).Add(l.RejectCarry).Add(l.Spilled)
                    .Add(l.Lost).Add(l.Incidents).Add(l.SafetyRemaining).Add((int)l.Priority)
                    .Add(l.Wear).Add(l.MaintenancePolicy).Add(l.MaintenanceOrdered).Add(l.Broken).Add(l.ServiceRemaining).Add(l.ServiceTotal)
                    .Add(l.Breakdowns).Add(l.Maintenances).Add(l.PartsUsed).Add(l.PartsShortReported)
                    .Add(l.QueueEntries.Count).Add(l.QueueActive).Add(l.StandingRecipe != null ? l.StandingRecipe.Id : string.Empty)
                    .Add(l.QueueSwitches).Add(l.LotsCompleted).Add((int)l.LoadLimit).Add(l.LimitInput);
                foreach (QueueEntry e in l.QueueEntries)
                {
                    hasher.Add(e.Recipe.Id).Add((int)e.Mode).Add(e.Amount).Add(e.Delivered);
                }
            }
        }
    }
}
