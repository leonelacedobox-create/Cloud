using System;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Industry.Lines;

namespace Retaguardia.Industry.Power
{
    /// <summary>Instala un grupo electrógeno en la red de retaguardia.</summary>
    public sealed class BuildGeneratorCommand : ISimCommand
    {
        public BuildGeneratorCommand(string generatorTypeId)
        {
            GeneratorTypeId = Guard.NotNullOrWhiteSpace(generatorTypeId, nameof(generatorTypeId));
        }

        public string GeneratorTypeId { get; }

        public string Name => "OBRA DE GRUPO ELECTRÓGENO";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        public string GeneratorKey { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            PowerGridState grid = context.Services.Get<PowerGridState>();
            GeneratorDefinition def;
            if (!grid.Definitions.TryGet(GeneratorTypeId, out def) || def.Fixed)
            {
                Status = LineOrderStatus.Invalid;
                context.Log.Routine(LogChannel.Industry, LineOrders.EngineerCallsign, "OBRA DENEGADA: FUENTE DE ENERGÍA NO CONSTRUIBLE " + GeneratorTypeId.ToUpperInvariant());
                return;
            }

            if (!LineOrders.IsUnlocked(context, def.RequiredUnlock))
            {
                Status = LineOrderStatus.Locked;
                context.Log.Routine(LogChannel.Industry, LineOrders.EngineerCallsign, "OBRA DENEGADA: " + def.Name + ". PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO");
                return;
            }

            if (grid.CountOf(def.Id) >= def.MaxInstances)
            {
                Status = LineOrderStatus.LimitReached;
                context.Log.Routine(LogChannel.Industry, LineOrders.EngineerCallsign, "OBRA DENEGADA: " + def.Name + ". SIN BANCADA LIBRE (" + def.MaxInstances + " GRUPOS)");
                return;
            }

            if (!LineOrders.Pay(context, def.BuildCost, def.Name))
            {
                Status = LineOrderStatus.InsufficientResources;
                return;
            }

            Generator g = grid.Add(def);
            GeneratorKey = g.Key;
            Status = LineOrderStatus.Done;
            context.Counters.Increment(ProductionCounters.GeneratorsBuilt);
            context.Log.Priority(LogChannel.Industry, LineOrders.EngineerCallsign, def.Name + " " + g.Callsign + " INSTALADO. RED: "
                + PowerSystem.Kw(grid.InstalledKw) + " INSTALADOS. CONSUMO: " + LineOrders.Describe(context, def.BuildCost));
        }
    }

    /// <summary>Arranca o para un grupo electrógeno (la acometida no se para).</summary>
    public sealed class ToggleGeneratorCommand : ISimCommand
    {
        public ToggleGeneratorCommand(string generatorKey, bool enabled)
        {
            GeneratorKey = Guard.NotNullOrWhiteSpace(generatorKey, nameof(generatorKey));
            Enabled = enabled;
        }

        public string GeneratorKey { get; }

        public bool Enabled { get; }

        public string Name => Enabled ? "ARRANQUE DE GRUPO" : "PARADA DE GRUPO";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            PowerGridState grid = context.Services.Get<PowerGridState>();
            Generator g;
            if (!grid.TryGet(GeneratorKey, out g) || g.Fixed)
            {
                Status = LineOrderStatus.Invalid;
                context.Log.Routine(LogChannel.Industry, PowerSystem.GridCallsign, "ORDEN DENEGADA: GRUPO DESCONOCIDO O NO MANIOBRABLE " + GeneratorKey.ToUpperInvariant());
                return;
            }

            if (g.Enabled == Enabled)
            {
                Status = LineOrderStatus.NoChange;
                return;
            }

            g.Enabled = Enabled;
            grid.Touch();
            Status = LineOrderStatus.Done;
            context.Log.Routine(LogChannel.Industry, PowerSystem.GridCallsign, g.Callsign + (Enabled ? " ARRANCADO POR ORDEN DEL MANDO" : " PARADO POR ORDEN DEL MANDO"));
        }
    }

    /// <summary>Fija la prioridad eléctrica de una línea (orden de corte ante sobrecarga).</summary>
    public sealed class SetLinePriorityCommand : ISimCommand
    {
        public SetLinePriorityCommand(string lineKey, PowerPriority priority)
        {
            LineKey = Guard.NotNullOrWhiteSpace(lineKey, nameof(lineKey));
            Priority = priority;
        }

        public string LineKey { get; }

        public PowerPriority Priority { get; }

        public string Name => "PRIORIDAD ELÉCTRICA";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ProductionLine line;
            if (!LineOrders.Find(context, LineKey, "PRIORIDAD ELÉCTRICA", out line))
            {
                Status = LineOrderStatus.Invalid;
                return;
            }

            if (line.Priority == Priority)
            {
                Status = LineOrderStatus.NoChange;
                return;
            }

            line.Priority = Priority;
            context.Services.Get<LineState>().Touch();
            Status = LineOrderStatus.Done;
            context.Log.Routine(LogChannel.Industry, PowerSystem.GridCallsign, line.Callsign + ": PRIORIDAD ELÉCTRICA " + Label(Priority));
        }

        public static string Label(PowerPriority priority)
        {
            switch (priority)
            {
                case PowerPriority.High: return "ALTA";
                case PowerPriority.Low: return "BAJA";
                default: return "NORMAL";
            }
        }
    }
}
