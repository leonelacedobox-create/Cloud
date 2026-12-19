using Retaguardia.Core.Commands;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Events;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;

namespace Retaguardia.Progression.Upgrades
{
    /// <summary>Orden de obra: adquiere el siguiente nivel de una mejora pagando desde Base Central.</summary>
    public sealed class PurchaseUpgradeCommand : ISimCommand
    {
        public const string EngineerCallsign = "JEFATURA DE INGENIEROS";

        public PurchaseUpgradeCommand(string upgradeId)
        {
            UpgradeId = Guard.NotNullOrWhiteSpace(upgradeId, nameof(upgradeId));
        }

        public string UpgradeId { get; }

        public string Name => "OBRA DE MEJORA";

        public bool Executed { get; private set; }

        public bool Succeeded { get; private set; }

        public PurchaseStatus Status { get; private set; } = PurchaseStatus.Unknown;

        public int NewLevel { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            Executed = true;
            UpgradeState upgrades = context.Services.Get<UpgradeState>();
            EconomyState economy = context.Services.Get<EconomyState>();
            Unlocks.UnlockState unlocks;
            if (context.Services.TryGet(out unlocks))
            {
                unlocks.Sweep(context);
            }

            PurchaseCheck check = upgrades.Evaluate(UpgradeId, economy.Base);
            Status = check.Status;
            UpgradeDefinition def;
            if (!upgrades.Definitions.TryGet(UpgradeId, out def))
            {
                context.Log.Priority(LogChannel.Command, EngineerCallsign, "OBRA DENEGADA: " + check.Detail);
                return;
            }

            LogChannel channel = ChannelFor(def.Category);
            if (!check.CanPurchase)
            {
                string detail = check.Status == PurchaseStatus.InsufficientResources
                    ? check.Detail + ". FALTAN: " + check.Shortfall.Describe(economy.Catalog)
                    : check.Detail;
                context.Log.Routine(channel, EngineerCallsign, "OBRA DENEGADA: " + def.Name + ". " + detail);
                return;
            }

            if (!economy.Base.TrySpend(check.Cost))
            {
                context.Log.Routine(channel, EngineerCallsign, "OBRA DENEGADA: " + def.Name + ". RECURSOS INSUFICIENTES");
                Status = PurchaseStatus.InsufficientResources;
                return;
            }

            upgrades.Increment(def, context.Modifiers);
            NewLevel = upgrades.GetLevel(def.Id);
            Succeeded = true;
            context.Counters.Increment("prog.upgrades.bought");
            context.Events.Publish(new UpgradeCompleted(def.Id, NewLevel));
            context.Log.Routine(channel, EngineerCallsign, "OBRA COMPLETADA: " + def.Name + ", NIVEL " + NewLevel + "/" + def.MaxLevel
                + ". CONSUMO: " + check.Cost.Describe(economy.Catalog));
        }

        public static LogChannel ChannelFor(UpgradeCategory category)
        {
            switch (category)
            {
                case UpgradeCategory.Storage:
                case UpgradeCategory.Logistics:
                    return LogChannel.Logistics;
                case UpgradeCategory.Production:
                case UpgradeCategory.Power:
                    return LogChannel.Industry;
                case UpgradeCategory.Defense:
                    return LogChannel.Combat;
                default:
                    return LogChannel.Command;
            }
        }
    }
}
