using System;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;

namespace Retaguardia.Industry.Lines
{
    public enum LineOrderStatus
    {
        Unknown = 0,
        Done = 1,
        Locked = 2,
        LimitReached = 3,
        InsufficientResources = 4,
        Invalid = 5,
        NoChange = 6,
    }

    /// <summary>Comprobaciones comunes de las órdenes sobre líneas.</summary>
    internal static class LineOrders
    {
        public const string EngineerCallsign = "JEFATURA DE INGENIEROS";

        public static bool IsUnlocked(SimulationContext context, string unlockId)
        {
            if (unlockId == null) return true;
            IUnlockQuery unlocks;
            return context.Services.TryGet(out unlocks) && unlocks.IsUnlocked(unlockId);
        }

        /// <summary>Utillaje autorizado por el Alto Mando y, si depende de una reforma de planta, reformado (0.0.21).</summary>
        public static bool IsAvailable(SimulationContext context, RecipeDefinition recipe)
        {
            if (!IsUnlocked(context, recipe.RequiredUnlock)) return false;
            if (recipe.RequiredPlant == null) return true;
            Plants.PlantState plants;
            return context.Services.TryGet(out plants) && plants.IsAvailable(recipe);
        }

        /// <summary>Motivo por el que un utillaje no está disponible.</summary>
        public static string LockedText(SimulationContext context, RecipeDefinition recipe)
        {
            if (!IsUnlocked(context, recipe.RequiredUnlock) || recipe.RequiredPlant == null) return "PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO";
            PlantMilestone m = recipe.RequiredPlant.MilestoneAt(recipe.RequiredPlantLevel);
            return "PENDIENTE DE REFORMA " + (m != null ? m.Name : string.Empty) + " (" + recipe.RequiredPlant.Name + " NIVEL "
                + recipe.RequiredPlantLevel.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";
        }

        public static bool Find(SimulationContext context, string key, string action, out ProductionLine line)
        {
            if (context.Services.Get<LineState>().TryGet(key, out line)) return true;
            context.Log.Routine(LogChannel.Industry, LineOperations.Callsign, action + " DENEGADA: LÍNEA DESCONOCIDA " + (key ?? "?").ToUpperInvariant());
            return false;
        }

        /// <summary>Paga <paramref name="cost"/> desde Base Central o informa de lo que falta.</summary>
        public static bool Pay(SimulationContext context, ItemBundle cost, string what)
        {
            EconomyState economy = context.Services.Get<EconomyState>();
            if (economy.Base.TrySpend(cost)) return true;
            context.Log.Routine(LogChannel.Industry, EngineerCallsign, "OBRA DENEGADA: " + what + ". FALTAN: "
                + ProductionDelivery.Shortfall(economy.Base, cost, 1).Describe(economy.Catalog));
            return false;
        }

        public static string Describe(SimulationContext context, ItemBundle cost)
        {
            return cost.Describe(context.Services.Get<EconomyState>().Catalog);
        }
    }

    /// <summary>Obra de construcción de una línea automática en Base Central (sale con una máquina).</summary>
    public sealed class BuildLineCommand : ISimCommand
    {
        public BuildLineCommand(string lineTypeId, string recipeId = null)
        {
            LineTypeId = Guard.NotNullOrWhiteSpace(lineTypeId, nameof(lineTypeId));
            RecipeId = recipeId;
        }

        public string LineTypeId { get; }

        /// <summary>Utillaje inicial; null = el de catálogo.</summary>
        public string RecipeId { get; }

        public string Name => "OBRA DE LÍNEA AUTOMÁTICA";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        /// <summary>Clave de la línea construida.</summary>
        public string LineKey { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            LineState state = context.Services.Get<LineState>();
            LineDefinition def;
            if (!state.Definitions.TryGet(LineTypeId, out def))
            {
                Status = LineOrderStatus.Invalid;
                context.Log.Routine(LogChannel.Industry, LineOrders.EngineerCallsign, "OBRA DENEGADA: TIPO DE LÍNEA DESCONOCIDO " + LineTypeId.ToUpperInvariant());
                return;
            }

            if (!LineOrders.IsUnlocked(context, def.RequiredUnlock))
            {
                Status = LineOrderStatus.Locked;
                context.Log.Routine(LogChannel.Industry, LineOrders.EngineerCallsign, "OBRA DENEGADA: " + def.Name + ". PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO");
                return;
            }

            if (state.CountOf(def.Id) >= def.MaxInstances)
            {
                Status = LineOrderStatus.LimitReached;
                context.Log.Routine(LogChannel.Industry, LineOrders.EngineerCallsign, "OBRA DENEGADA: " + def.Name + ". SIN EMPLAZAMIENTO LIBRE EN NAVE ("
                    + def.MaxInstances + " LÍNEAS)");
                return;
            }

            RecipeDefinition recipe;
            string recipeId = RecipeId ?? def.DefaultRecipe;
            if (!state.Recipes.TryGet(recipeId, out recipe) || recipe.Station != def.Station || !LineOrders.IsAvailable(context, recipe))
            {
                recipe = state.Recipes.Require(def.DefaultRecipe);
            }

            if (!LineOrders.Pay(context, def.BuildCost, def.Name))
            {
                Status = LineOrderStatus.InsufficientResources;
                return;
            }

            ProductionLine line = state.Add(def, recipe);
            LineOperations.RefreshFactors(line, context);
            LineKey = line.Key;
            Status = LineOrderStatus.Done;
            context.Counters.Increment(ProductionCounters.LinesBuilt);
            context.Counters.Increment(ProductionCounters.MachinesInstalled);
            context.Log.Priority(LogChannel.Industry, LineOrders.EngineerCallsign, def.Name + " " + line.Callsign + " CONSTRUIDA. UTILLAJE: "
                + recipe.Name + ". 1 MÁQUINA. CONSUMO: " + LineOrders.Describe(context, def.BuildCost));
        }
    }

    /// <summary>Instala una máquina más en una línea (multiplica el lote por ciclo).</summary>
    public sealed class ExpandLineCommand : ISimCommand
    {
        public ExpandLineCommand(string lineKey)
        {
            LineKey = Guard.NotNullOrWhiteSpace(lineKey, nameof(lineKey));
        }

        public string LineKey { get; }

        public string Name => "AMPLIACIÓN DE LÍNEA";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ProductionLine line;
            if (!LineOrders.Find(context, LineKey, "AMPLIACIÓN", out line))
            {
                Status = LineOrderStatus.Invalid;
                return;
            }

            if (!line.CanExpand)
            {
                Status = LineOrderStatus.LimitReached;
                context.Log.Routine(LogChannel.Industry, LineOrders.EngineerCallsign, "AMPLIACIÓN DENEGADA: " + line.Callsign + " AL MÁXIMO DE "
                    + line.MaxMachines + " MÁQUINAS");
                return;
            }

            ItemBundle cost = line.Definition.CostForMachine(line.Machines);
            if (!LineOrders.Pay(context, cost, "AMPLIACIÓN DE " + line.Callsign))
            {
                Status = LineOrderStatus.InsufficientResources;
                return;
            }

            line.Machines++;
            context.Services.Get<LineState>().Touch();
            Status = LineOrderStatus.Done;
            context.Counters.Increment(ProductionCounters.MachinesInstalled);
            context.Log.Routine(LogChannel.Industry, LineOrders.EngineerCallsign, line.Callsign + ": MÁQUINA " + line.Machines + "/" + line.MaxMachines
                + " INSTALADA. CONSUMO: " + LineOrders.Describe(context, cost));
        }
    }

    /// <summary>Cambio de utillaje: la línea para el tiempo de montaje; el ciclo cargado se devuelve a almacén.</summary>
    public sealed class RetoolLineCommand : ISimCommand
    {
        public RetoolLineCommand(string lineKey, string recipeId)
        {
            LineKey = Guard.NotNullOrWhiteSpace(lineKey, nameof(lineKey));
            RecipeId = Guard.NotNullOrWhiteSpace(recipeId, nameof(recipeId));
        }

        public string LineKey { get; }

        public string RecipeId { get; }

        public string Name => "CAMBIO DE UTILLAJE";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ProductionLine line;
            if (!LineOrders.Find(context, LineKey, "CAMBIO DE UTILLAJE", out line))
            {
                Status = LineOrderStatus.Invalid;
                return;
            }

            LineState state = context.Services.Get<LineState>();
            RecipeDefinition recipe;
            if (!state.Recipes.TryGet(RecipeId, out recipe) || recipe.Station != line.Definition.Station)
            {
                Status = LineOrderStatus.Invalid;
                context.Log.Routine(LogChannel.Industry, LineOperations.Callsign, "CAMBIO DE UTILLAJE DENEGADO: " + line.Callsign + " NO ADMITE " + RecipeId.ToUpperInvariant());
                return;
            }

            if (!LineOrders.IsAvailable(context, recipe))
            {
                Status = LineOrderStatus.Locked;
                context.Log.Routine(LogChannel.Industry, LineOperations.Callsign, "CAMBIO DE UTILLAJE DENEGADO: " + recipe.Name + ". " + LineOrders.LockedText(context, recipe));
                return;
            }

            if (line.HasQueue)
            {
                // Con cola, la orden fija el utillaje permanente al que vuelve la línea al agotarla.
                if (ReferenceEquals(recipe, line.StandingRecipe))
                {
                    Status = LineOrderStatus.NoChange;
                    return;
                }

                line.StandingRecipe = recipe;
                line.TargetStock = double.PositiveInfinity;
                state.Touch();
                Status = LineOrderStatus.Done;
                context.Log.Routine(LogChannel.Industry, LineOperations.Callsign, line.Callsign + ": UTILLAJE PERMANENTE " + recipe.Name
                    + ". SE MONTA AL AGOTAR LA COLA DE FABRICACIÓN. TOPE ANULADO");
                return;
            }

            if (ReferenceEquals(recipe, line.Recipe))
            {
                Status = LineOrderStatus.NoChange;
                return;
            }

            LineOperations.Mount(line, recipe, context);
            line.TargetStock = double.PositiveInfinity;
            Status = LineOrderStatus.Done;
            context.Log.Routine(LogChannel.Industry, LineOperations.Callsign, line.Callsign + ": CAMBIO DE UTILLAJE A " + recipe.Name + ". LÍNEA PARADA "
                + LineOperations.FormatAmount(Math.Ceiling(line.Definition.RetoolSeconds)) + " MIN. TOPE ANULADO");
        }
    }

    /// <summary>Parada o puesta en marcha de una línea por orden del mando (el ciclo cargado queda en pausa).</summary>
    public sealed class ToggleLineCommand : ISimCommand
    {
        public ToggleLineCommand(string lineKey, bool enabled)
        {
            LineKey = Guard.NotNullOrWhiteSpace(lineKey, nameof(lineKey));
            Enabled = enabled;
        }

        public string LineKey { get; }

        public bool Enabled { get; }

        public string Name => Enabled ? "PUESTA EN MARCHA DE LÍNEA" : "PARADA DE LÍNEA";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ProductionLine line;
            if (!LineOrders.Find(context, LineKey, Enabled ? "PUESTA EN MARCHA" : "PARADA", out line))
            {
                Status = LineOrderStatus.Invalid;
                return;
            }

            if (line.Enabled == Enabled)
            {
                Status = LineOrderStatus.NoChange;
                return;
            }

            line.Enabled = Enabled;
            line.StalledSeconds = 0;
            line.StallReported = false;
            context.Services.Get<LineState>().Touch();
            Status = LineOrderStatus.Done;
            context.Log.Routine(LogChannel.Industry, LineOperations.Callsign, line.Callsign + " (" + line.Recipe.Name + ") "
                + (Enabled ? "EN MARCHA POR ORDEN DEL MANDO" : "PARADA POR ORDEN DEL MANDO" + (line.Running ? ". CICLO CARGADO EN PAUSA" : string.Empty)));
        }
    }

    /// <summary>Fija el tope de existencias de la salida principal (la línea espera al alcanzarlo).</summary>
    public sealed class SetLineTargetCommand : ISimCommand
    {
        /// <param name="target">Tope en unidades; infinito o negativo = sin tope.</param>
        public SetLineTargetCommand(string lineKey, double target)
        {
            LineKey = Guard.NotNullOrWhiteSpace(lineKey, nameof(lineKey));
            Target = double.IsNaN(target) || target < 0 ? double.PositiveInfinity : target;
        }

        public string LineKey { get; }

        public double Target { get; }

        public string Name => "TOPE DE LÍNEA";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ProductionLine line;
            if (!LineOrders.Find(context, LineKey, "TOPE", out line))
            {
                Status = LineOrderStatus.Invalid;
                return;
            }

            if (line.TargetStock.Equals(Target))
            {
                Status = LineOrderStatus.NoChange;
                return;
            }

            line.TargetStock = Target;
            line.ResetText();
            context.Services.Get<LineState>().Touch();
            Status = LineOrderStatus.Done;
            // Con cola de fabricación el tope es el del utillaje permanente (vuelve a regir al agotarla).
            RecipeDefinition basis = line.HasQueue && line.StandingRecipe != null ? line.StandingRecipe : line.Recipe;
            string item = context.Services.Get<EconomyState>().Catalog[basis.Outputs[0].Item].Name;
            string kind = line.HasQueue ? "TOPE PERMANENTE DE " : "TOPE DE ";
            context.Log.Routine(LogChannel.Industry, LineOperations.Callsign, line.Callsign + ": "
                + (line.HasTarget ? kind + item + " FIJADO EN " + LineOperations.FormatAmount(Target) : kind + item + " ANULADO"));
        }
    }

    /// <summary>Ordena un mantenimiento preventivo al término del ciclo en curso (o de inmediato si la línea espera).</summary>
    public sealed class MaintainLineCommand : ISimCommand
    {
        public MaintainLineCommand(string lineKey)
        {
            LineKey = Guard.NotNullOrWhiteSpace(lineKey, nameof(lineKey));
        }

        public string LineKey { get; }

        public string Name => "MANTENIMIENTO PREVENTIVO";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ProductionLine line;
            if (!LineOrders.Find(context, LineKey, "MANTENIMIENTO", out line) || !line.Definition.HasWear)
            {
                Status = LineOrderStatus.Invalid;
                return;
            }

            if (line.MaintenanceOrdered || line.InService || line.Broken)
            {
                Status = LineOrderStatus.NoChange;
                return;
            }

            line.MaintenanceOrdered = true;
            line.PartsShortReported = false;
            context.Services.Get<LineState>().Touch();
            Status = LineOrderStatus.Done;
            context.Log.Routine(LogChannel.Industry, LineOperations.Callsign, line.Callsign + ": MANTENIMIENTO PREVENTIVO ORDENADO CON DESGASTE "
                + LineOperations.Percent(line.Wear) + (line.Running ? ". SE INICIA AL TÉRMINO DEL CICLO" : string.Empty));
        }
    }

    /// <summary>Fija el umbral de mantenimiento automático de una línea (0 = solo por orden del mando).</summary>
    public sealed class SetMaintenancePolicyCommand : ISimCommand
    {
        public SetMaintenancePolicyCommand(string lineKey, double threshold)
        {
            LineKey = Guard.NotNullOrWhiteSpace(lineKey, nameof(lineKey));
            Threshold = threshold;
        }

        public string LineKey { get; }

        public double Threshold { get; }

        public string Name => "POLÍTICA DE MANTENIMIENTO";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ProductionLine line;
            if (!LineOrders.Find(context, LineKey, "POLÍTICA DE MANTENIMIENTO", out line) || !line.Definition.HasWear || !LineDefinition.IsPolicy(Threshold))
            {
                Status = LineOrderStatus.Invalid;
                return;
            }

            if (Math.Abs(line.MaintenancePolicy - Threshold) < 1e-9)
            {
                Status = LineOrderStatus.NoChange;
                return;
            }

            line.MaintenancePolicy = Threshold;
            context.Services.Get<LineState>().Touch();
            Status = LineOrderStatus.Done;
            context.Log.Routine(LogChannel.Industry, LineOperations.Callsign, line.Callsign + ": " + Label(Threshold));
        }

        /// <summary>"MANTENIMIENTO AUTOMÁTICO AL 70% DE DESGASTE" o "MANTENIMIENTO SOLO POR ORDEN DEL MANDO".</summary>
        public static string Label(double threshold)
        {
            return threshold > 0
                ? "MANTENIMIENTO AUTOMÁTICO AL " + LineOperations.Percent(threshold) + " DE DESGASTE"
                : "MANTENIMIENTO SOLO POR ORDEN DEL MANDO";
        }

        /// <summary>Siguiente umbral del ciclo NUNCA → 50 % → 70 % → 90 % → NUNCA.</summary>
        public static double Next(double threshold)
        {
            double[] p = LineDefinition.MaintenancePolicies;
            for (int i = 0; i < p.Length; i++)
            {
                if (Math.Abs(p[i] - threshold) < 1e-9) return p[(i + 1) % p.Length];
            }

            return LineDefinition.DefaultMaintenancePolicy;
        }
    }
}
