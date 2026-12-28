using System;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;

namespace Retaguardia.Combat.Evacuation
{
    /// <summary>Resultado de una orden de evacuación (0.0.54).</summary>
    public enum EvacuationResult : byte
    {
        Invalid = 0,
        Locked = 1,
        Unauthorized = 2,
        Fallen = 3,
        TooEarly = 4,
        Busy = 5,
        Recapture = 6,
        Nothing = 7,
        NoMaterial = 8,
        NoOperation = 9,
        Ceding = 10,
        Done = 11,
    }

    public static class EvacuationResults
    {
        public static string Label(EvacuationResult result)
        {
            switch (result)
            {
                case EvacuationResult.Locked: return "SIN ENLACE CON LOS SECTORES";
                case EvacuationResult.Unauthorized: return "PLAN SIN AUTORIZAR";
                case EvacuationResult.Fallen: return "EL SECTOR YA HA CAÍDO";
                case EvacuationResult.TooEarly: return "EL ESTADO DEL SECTOR NO JUSTIFICA EL PLAN";
                case EvacuationResult.Busy: return "YA HAY UNA EVACUACIÓN EN EL SECTOR";
                case EvacuationResult.Recapture: return "FUERZA DE RECAPTURA CONSOLIDANDO EL SECTOR";
                case EvacuationResult.Nothing: return "NADA QUE EVACUAR CON ESE PLAN";
                case EvacuationResult.NoMaterial: return "COMBUSTIBLE INSUFICIENTE EN BASE CENTRAL";
                case EvacuationResult.NoOperation: return "SIN EVACUACIÓN EN EL SECTOR";
                case EvacuationResult.Ceding: return "RETAGUARDIA FUERA: EL SECTOR SE ESTÁ CEDIENDO";
                case EvacuationResult.Done: return "ORDEN CURSADA";
                default: return "ORDEN NO VÁLIDA";
            }
        }

        /// <summary>"VERDE", "ÁMBAR", "ROJO" (estado mínimo de un plan).</summary>
        public static string StatusText(SectorStatus status)
        {
            switch (status)
            {
                case SectorStatus.Green: return "VERDE";
                case SectorStatus.Amber: return "ÁMBAR";
                case SectorStatus.Red: return "ROJO";
                default: return "CAÍDO";
            }
        }

        internal static bool Ready(SimulationContext context, out EvacuationState state, out EvacuationResult result)
        {
            if (!context.Services.TryGet(out state) || !state.Configured)
            {
                result = EvacuationResult.Invalid;
                return false;
            }

            bool active = state.Perimeter.Active && state.Integrity.Active;
            result = active ? EvacuationResult.Done : EvacuationResult.Locked;
            return active;
        }

        /// <summary>
        /// Comprobación de la orden sin cursarla (para el panel): el mismo resultado que daría la orden,
        /// salvo el material de Base Central.
        /// </summary>
        public static EvacuationResult Check(SimulationContext context, EvacuationState state, FrontSector sector, EvacuationPlanDefinition plan)
        {
            if (state == null || !state.Configured || sector == null || plan == null) return EvacuationResult.Invalid;
            if (!state.Perimeter.Active || !state.Integrity.Active) return EvacuationResult.Locked;
            if (plan.Unlock.Length > 0)
            {
                IUnlockQuery unlocks;
                if (!context.Services.TryGet(out unlocks) || !unlocks.IsUnlocked(plan.Unlock)) return EvacuationResult.Unauthorized;
            }

            if (sector.Fallen) return EvacuationResult.Fallen;
            if (state.OperationIn(sector) != null) return EvacuationResult.Busy;
            if (state.StatusOf(sector) < plan.MinStatus) return EvacuationResult.TooEarly;
            for (int i = 0; i < sector.Squads.Count; i++)
            {
                if (sector.Squads[i].InOperation && plan.Withdraw != EvacuationScope.None) return EvacuationResult.Recapture;
            }

            if (plan.Withdraw == EvacuationScope.None && state.Forecast(plan, sector).Nothing) return EvacuationResult.Nothing;
            return EvacuationResult.Done;
        }
    }

    /// <summary>
    /// Ordena la evacuación de un sector (0.0.54) con el plan <see cref="PlanId"/>. Exige el enlace, el
    /// sector en pie, en el estado mínimo del plan, sin otra evacuación ni fuerza de recaptura que lo
    /// consolide, algo que evacuar y el combustible del plan en Base Central. Fija la reserva de combate
    /// del depósito; con toda la guarnición en el alcance, disuelve en Base Central las escuadras que se
    /// formaban para el sector, con su material de vuelta al parque.
    /// </summary>
    public sealed class OrderEvacuationCommand : ISimCommand
    {
        public OrderEvacuationCommand(string sectorId, string planId)
        {
            SectorId = sectorId ?? string.Empty;
            PlanId = planId ?? string.Empty;
        }

        public string SectorId { get; }

        public string PlanId { get; }

        public string Name => "ORDEN DE EVACUACIÓN";

        public EvacuationResult Result { get; private set; }

        /// <summary>Operación abierta (null si no se cursó).</summary>
        public EvacuationOperation Operation { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            EvacuationState state;
            EvacuationResult result;
            if (!EvacuationResults.Ready(context, out state, out result))
            {
                Result = result;
                return;
            }

            FrontSector sector = state.Perimeter.Find(SectorId);
            EvacuationPlanDefinition plan;
            EconomyState economy;
            if (sector == null || !state.Catalog.EvacuationPlans.TryGet(PlanId, out plan) || !context.Services.TryGet(out economy))
            {
                Result = EvacuationResult.Invalid;
                return;
            }

            if (state.Supply == null)
            {
                ISectorSupply supply;
                if (context.Services.TryGet(out supply)) state.Supply = supply;
            }

            if (state.Base == null) state.Base = economy.Base;
            result = EvacuationResults.Check(context, state, sector, plan);
            if (result != EvacuationResult.Done)
            {
                Result = result;
                return;
            }

            EvacuationForecast forecast = state.Forecast(plan, sector);
            GarrisonState garrison = state.Garrison;
            int forming = 0;
            if (plan.Withdraw != EvacuationScope.None)
            {
                for (int i = 0; i < garrison.Squads.Count; i++)
                {
                    Squad q = garrison.Squads[i];
                    if (q.Sector == sector && q.Status == SquadStatus.Forming && !q.InOperation && EvacuationState.InScope(plan.Withdraw, q.Definition)) forming++;
                }
            }

            if (forecast.Nothing && forming == 0)
            {
                Result = EvacuationResult.Nothing;
                return;
            }

            if (!economy.Base.TrySpend(plan.Cost))
            {
                Result = EvacuationResult.NoMaterial;
                return;
            }

            long minute = ThreatState.MinuteOf(tick.CampaignTime);
            EvacuationOperation op = state.Open(sector, plan, minute);
            if (plan.Depot)
            {
                Stockpile depot = state.Supply != null ? state.Supply.DepotOf(sector.Sector) : null;
                ItemCatalog items = state.Catalog.Items;
                for (int i = 0; i < items.Count && depot != null; i++) op.Keep[i] = EvacuationState.KeepOf(plan, items[i], depot.Get(new ItemId(i)));
                op.StartKg = forecast.DepotKg;
                op.DepotDone = forecast.DepotKg <= 1e-6;
            }

            if (plan.Withdraw != EvacuationScope.None)
            {
                // Las escuadras que se formaban para el sector no llegan a salir de Base Central.
                for (int i = garrison.Squads.Count - 1; i >= 0; i--)
                {
                    if (i >= garrison.Squads.Count) continue;
                    Squad q = garrison.Squads[i];
                    if (q.Sector != sector || q.Status != SquadStatus.Forming || q.InOperation || !EvacuationState.InScope(plan.Withdraw, q.Definition)) continue;
                    garrison.Disband(q);
                    garrison.TotalWithdrawn++;
                    economy.Base.AddAll(q.Definition.FormCost);
                    op.Disbanded++;
                }

                op.SquadsDone = forecast.Squads == 0;
                if (op.Disbanded > 0)
                {
                    garrison.Touch();
                    state.Perimeter.Evaluate();
                }
            }

            state.Touch();
            context.Counters.Increment(CombatCounters.EvacuationsOrdered);
            Operation = op;
            var text = new System.Text.StringBuilder("ORDEN DE ").Append(plan.Name).Append(" DE ").Append(sector.Callsign).Append(" CON EL SECTOR EN ")
                .Append(EvacuationResults.StatusText(state.StatusOf(sector))).Append('.');
            if (plan.Depot)
            {
                text.Append(" DEPÓSITO: ").Append(EvacuationState.Kg(forecast.DepotKg)).Append(" A SACAR A ").Append(EvacuationState.Kg(plan.LiftKgPerHour)).Append(" POR HORA, ")
                    .Append(GarrisonState.Minutes(forecast.LiftMinutes));
                if (plan.AmmoReserve > 0) text.Append(", CON LA RESERVA DE COMBATE PARA LA GUARNICIÓN");
                text.Append(". ÓRDENES PERMANENTES AL PUESTO EN ESPERA.");
            }

            if (plan.Withdraw != EvacuationScope.None)
            {
                text.Append(' ').Append(forecast.Squads).Append(forecast.Squads == 1 ? " ESCUADRA" : " ESCUADRAS").Append(" (").Append(forecast.Men).Append(" HOMBRES) POR ESCALONES CADA ")
                    .Append(GarrisonState.Minutes(plan.EchelonMinutes)).Append(", LAS ARMAS PESADAS PRIMERO");
                if (plan.Rearguard > 0) text.Append("; RETAGUARDIA DE FUSILEROS AL FINAL");
                if (op.Disbanded > 0) text.Append("; ").Append(op.Disbanded).Append(op.Disbanded == 1 ? " ESCUADRA EN FORMACIÓN DISUELTA" : " ESCUADRAS EN FORMACIÓN DISUELTAS");
                if (forecast.Loss > 0) text.Append(". BAJO PRESIÓN: ").Append(SectorIntegrityState.Percent(forecast.Loss)).Append(" DE BAJAS POR HOMBRE EN CADA ESCALÓN");
                text.Append('.');
            }

            if (plan.Cede) text.Append(" CON LA RETAGUARDIA FUERA, EL SECTOR SE CEDE.");
            text.Append(" DURACIÓN PREVISTA ").Append(GarrisonState.Minutes(forecast.TotalMinutes)).Append(". COSTE ").Append(plan.Cost.Describe(state.Catalog.Items));
            context.Log.Priority(LogChannel.Combat, EvacuationState.Callsign, text.ToString());
            Result = EvacuationResult.Done;
        }
    }

    /// <summary>
    /// Suspende la evacuación de un sector (0.0.54): no salen más escalones ni más carga del depósito; lo
    /// que ya va en marcha sigue hasta Base Central y el combustible del plan se da por consumido. Con la
    /// retaguardia fuera y la cesión ordenada ya no se puede suspender.
    /// </summary>
    public sealed class SuspendEvacuationCommand : ISimCommand
    {
        public SuspendEvacuationCommand(string sectorId)
        {
            SectorId = sectorId ?? string.Empty;
        }

        public string SectorId { get; }

        public string Name => "SUSPENSIÓN DE LA EVACUACIÓN";

        public EvacuationResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            EvacuationState state;
            EvacuationResult result;
            if (!EvacuationResults.Ready(context, out state, out result))
            {
                Result = result;
                return;
            }

            FrontSector sector = state.Perimeter.Find(SectorId);
            if (sector == null)
            {
                Result = EvacuationResult.Invalid;
                return;
            }

            EvacuationOperation op = state.OperationIn(sector);
            if (op == null)
            {
                Result = EvacuationResult.NoOperation;
                return;
            }

            if (op.CedeOrdered)
            {
                Result = EvacuationResult.Ceding;
                return;
            }

            long minute = ThreatState.MinuteOf(tick.CampaignTime);
            state.Close(op, EvacuationOutcome.Suspended, minute);
            context.Log.Priority(LogChannel.Combat, EvacuationState.Callsign, sector.Callsign + ": " + op.Plan.Name + " SUSPENDIDA A LOS " + GarrisonState.Minutes(Math.Max(0, minute - op.OrderedAt))
                + ". EN MARCHA HACIA BASE CENTRAL: " + op.Squads + (op.Squads == 1 ? " ESCUADRA, " : " ESCUADRAS, ") + op.Men + " HOMBRES"
                + (op.Plan.Depot ? ". DEPÓSITO: " + EvacuationState.Kg(op.LiftedKg) + " SACADOS; EL RESTO SIGUE EN EL PUESTO" : string.Empty) + ". LA GUARNICIÓN QUEDA COMO ESTÁ");
            Result = EvacuationResult.Done;
        }
    }
}
