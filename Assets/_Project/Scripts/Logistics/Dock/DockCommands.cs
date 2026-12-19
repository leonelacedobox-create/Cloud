using System;
using System.Globalization;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Items;
using Retaguardia.Economy;

namespace Retaguardia.Logistics.Dock
{
    /// <summary>Resultado de una orden al muelle de expedición.</summary>
    public enum DockOrderResult
    {
        /// <summary>Caja o valor no válido.</summary>
        Invalid = 0,

        /// <summary>Muelle sin autorizar.</summary>
        Locked = 1,

        NoChange = 2,

        Done = 3,
    }

    /// <summary>Base común de las órdenes de muelle: autorización y acceso al estado.</summary>
    public abstract class DockOrder : ISimCommand
    {
        public abstract string Name { get; }

        public DockOrderResult Result { get; protected set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            if (!DockSystem.IsUnlocked(context))
            {
                Result = DockOrderResult.Locked;
                return;
            }

            Result = Apply(context, context.Services.Get<DockState>(), context.Services.Get<EconomyState>());
        }

        protected abstract DockOrderResult Apply(SimulationContext context, DockState state, EconomyState economy);

        protected static void Routine(SimulationContext context, string text) => context.Log.Routine(LogChannel.Logistics, DockSystem.DockCallsign, text);

        protected static string F0(double v) => v.ToString("0", CultureInfo.InvariantCulture);

        /// <summary>Regla de la caja por clave (caja o palé).</summary>
        protected static PalletRule Rule(DockState state, EconomyState economy, string key)
        {
            ItemId item;
            if (string.IsNullOrEmpty(key) || !economy.Catalog.TryGet(key, out item)) return null;
            return state.RuleForBox(item) ?? state.RuleForPallet(item);
        }
    }

    /// <summary>Suspende o reanuda el paletizado (los ciclos en curso terminan).</summary>
    public sealed class SetDockActiveCommand : DockOrder
    {
        public SetDockActiveCommand(bool active)
        {
            Active = active;
        }

        public bool Active { get; }

        public override string Name => Active ? "REANUDAR PALETIZADO" : "SUSPENDER PALETIZADO";

        protected override DockOrderResult Apply(SimulationContext context, DockState state, EconomyState economy)
        {
            if (state.Active == Active) return DockOrderResult.NoChange;
            state.Active = Active;
            Routine(context, Active
                ? "BASE CENTRAL REANUDA EL PALETIZADO EN EL MUELLE DE EXPEDICIÓN"
                : "BASE CENTRAL SUSPENDE EL PALETIZADO. LAS CAJAS CERRADAS QUEDAN EN EL POLVORÍN");
            return DockOrderResult.Done;
        }
    }

    /// <summary>Autoriza o retiene el paletizado de una clase de caja.</summary>
    public sealed class SetPalletRuleCommand : DockOrder
    {
        public SetPalletRuleCommand(string boxKey, bool enabled)
        {
            BoxKey = Guard.NotNullOrWhiteSpace(boxKey, nameof(boxKey));
            Enabled = enabled;
        }

        public string BoxKey { get; }

        public bool Enabled { get; }

        public override string Name => "REGLA DE PALETIZADO";

        protected override DockOrderResult Apply(SimulationContext context, DockState state, EconomyState economy)
        {
            PalletRule rule = Rule(state, economy, BoxKey);
            if (rule == null) return DockOrderResult.Invalid;
            if (rule.Enabled == Enabled) return DockOrderResult.NoChange;
            rule.Enabled = Enabled;
            Routine(context, "PALETIZADO DE " + economy.Catalog[rule.Box].Name + (Enabled ? ": AUTORIZADO" : ": SUSPENDIDO. LAS CAJAS QUEDAN SUELTAS EN EL POLVORÍN"));
            return DockOrderResult.Done;
        }
    }

    /// <summary>Fija las cajas que se dejan sueltas en el polvorín (no se paletizan).</summary>
    public sealed class SetLooseReserveCommand : DockOrder
    {
        public SetLooseReserveCommand(string boxKey, double boxes)
        {
            BoxKey = Guard.NotNullOrWhiteSpace(boxKey, nameof(boxKey));
            Boxes = boxes;
        }

        public string BoxKey { get; }

        public double Boxes { get; }

        public override string Name => "RESERVA SUELTA";

        protected override DockOrderResult Apply(SimulationContext context, DockState state, EconomyState economy)
        {
            PalletRule rule = Rule(state, economy, BoxKey);
            if (rule == null || double.IsNaN(Boxes)) return DockOrderResult.Invalid;
            double reserve = Math.Max(0, Math.Min(10000, Math.Floor(Boxes + 1e-9)));
            if (Math.Abs(reserve - rule.LooseReserve) < 1e-9) return DockOrderResult.NoChange;
            rule.LooseReserve = reserve;
            Routine(context, "RESERVA SUELTA DE " + economy.Catalog[rule.Box].Name + ": "
                + (reserve > 0 ? F0(reserve) + " CAJAS EN POLVORÍN; SE PALETIZA EL EXCEDENTE" : "NINGUNA; SE PALETIZA CADA PALÉ COMPLETO"));
            return DockOrderResult.Done;
        }
    }

    /// <summary>Fija cuántos palés vacíos mantiene armados el muelle.</summary>
    public sealed class SetEmptyPalletTargetCommand : DockOrder
    {
        public SetEmptyPalletTargetCommand(int target)
        {
            Target = target;
        }

        public int Target { get; }

        public override string Name => "PALÉS VACÍOS";

        protected override DockOrderResult Apply(SimulationContext context, DockState state, EconomyState economy)
        {
            int target = Math.Max(0, Math.Min(DockState.MaxEmptyTarget, Target));
            if (target == state.EmptyTarget) return DockOrderResult.NoChange;
            state.EmptyTarget = target;
            Routine(context, target > 0
                ? "OBJETIVO DE PALÉS VACÍOS EN MUELLE: " + target + ". SE ARMAN CON CHATARRA DEL PATIO"
                : "ARMADO DE PALÉS VACÍOS SUSPENDIDO. EL PALETIZADO USA LOS QUE QUEDEN");
            return DockOrderResult.Done;
        }
    }
}
