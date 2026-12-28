using System;
using System.Collections.Generic;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;

namespace Retaguardia.Combat.Recovery
{
    /// <summary>Resultado de una orden de recaptura (0.0.47).</summary>
    public enum RecoveryResult : byte
    {
        Invalid = 0,
        Locked = 1,
        NotFallen = 2,
        Busy = 3,
        TooFew = 4,
        TooMany = 5,
        NoSlot = 6,
        NoMen = 7,
        NoMaterial = 8,
        Assaulting = 9,
        NoOperation = 10,
        Done = 11,
    }

    public static class RecoveryResults
    {
        public static string Label(RecoveryResult result)
        {
            switch (result)
            {
                case RecoveryResult.Locked: return "SIN ENLACE CON LOS SECTORES";
                case RecoveryResult.NotFallen: return "EL SECTOR NO HA CAÍDO";
                case RecoveryResult.Busy: return "YA HAY UNA OPERACIÓN DE RECAPTURA EN EL SECTOR";
                case RecoveryResult.TooFew: return "FUERZA INSUFICIENTE PARA EL PLAN";
                case RecoveryResult.TooMany: return "FUERZA MAYOR QUE LA QUE ADMITE EL PLAN";
                case RecoveryResult.NoSlot: return "SIN PLAZAS DE ESCUADRA EN EL SECTOR";
                case RecoveryResult.NoMen: return "RESERVA INSUFICIENTE EN BASE CENTRAL";
                case RecoveryResult.NoMaterial: return "MATERIAL INSUFICIENTE EN BASE CENTRAL";
                case RecoveryResult.Assaulting: return "ASALTO EN CURSO: NO SE PUEDE SUSPENDER";
                case RecoveryResult.NoOperation: return "SIN OPERACIÓN DE RECAPTURA EN EL SECTOR";
                case RecoveryResult.Done: return "ORDEN CURSADA";
                default: return "ORDEN NO VÁLIDA";
            }
        }

        internal static bool Ready(SimulationContext context, out RecoveryState state, out RecoveryResult result)
        {
            if (!context.Services.TryGet(out state) || !state.Configured)
            {
                result = RecoveryResult.Invalid;
                return false;
            }

            bool active = state.Perimeter.Active && state.Integrity.Active;
            result = active ? RecoveryResult.Done : RecoveryResult.Locked;
            return active;
        }

        /// <summary>Material de la operación: el de cada escuadra y el del plan.</summary>
        public static ItemBundle CostOf(RecoveryPlanDefinition plan, IReadOnlyList<SquadDefinition> squads)
        {
            var all = new List<ItemAmount>();
            for (int i = 0; i < plan.Cost.Count; i++) all.Add(plan.Cost[i]);
            for (int k = 0; k < squads.Count; k++)
            {
                for (int i = 0; i < squads[k].FormCost.Count; i++) all.Add(squads[k].FormCost[i]);
            }

            return new ItemBundle(all);
        }
    }

    /// <summary>
    /// Ordena la recaptura de un sector caído (0.0.47) con el plan <see cref="PlanId"/> y una fuerza de
    /// escuadras de tiro directo (<see cref="SquadIds"/>, por escuadra tipo, se pueden repetir). Exige
    /// que el sector esté caído y sin otra operación, el número de escuadras del plan dentro de las
    /// plazas del sector, hombres en la reserva para todas y el material de las escuadras y del plan en
    /// Base Central. Las escuadras se forman con su sector de destino y quedan a cargo de la operación.
    /// </summary>
    public sealed class OrderRecaptureCommand : ISimCommand
    {
        private readonly string[] _squads;

        public OrderRecaptureCommand(string sectorId, string planId, IReadOnlyList<string> squadIds)
        {
            SectorId = sectorId ?? string.Empty;
            PlanId = planId ?? string.Empty;
            var list = new List<string>();
            if (squadIds != null) for (int i = 0; i < squadIds.Count; i++) list.Add(squadIds[i] ?? string.Empty);
            _squads = list.ToArray();
        }

        public string SectorId { get; }

        public string PlanId { get; }

        public IReadOnlyList<string> SquadIds => _squads;

        public string Name => "ORDEN DE RECAPTURA";

        public RecoveryResult Result { get; private set; }

        /// <summary>Operación abierta (null si no se cursó).</summary>
        public RecaptureOperation Operation { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            RecoveryState state;
            RecoveryResult result;
            EconomyState economy;
            if (!RecoveryResults.Ready(context, out state, out result))
            {
                Result = result;
                return;
            }

            FrontSector sector = state.Perimeter.Find(SectorId);
            RecoveryPlanDefinition plan;
            if (sector == null || !state.Catalog.RecoveryPlans.TryGet(PlanId, out plan) || !context.Services.TryGet(out economy))
            {
                Result = RecoveryResult.Invalid;
                return;
            }

            IUnlockQuery unlocks;
            bool hasUnlocks = context.Services.TryGet(out unlocks);
            if (plan.Unlock.Length > 0 && (!hasUnlocks || !unlocks.IsUnlocked(plan.Unlock)))
            {
                Result = RecoveryResult.Locked;
                return;
            }

            if (!sector.Fallen)
            {
                Result = RecoveryResult.NotFallen;
                return;
            }

            if (state.OperationIn(sector) != null)
            {
                Result = RecoveryResult.Busy;
                return;
            }

            var defs = new List<SquadDefinition>(_squads.Length);
            int men = 0;
            for (int i = 0; i < _squads.Length; i++)
            {
                SquadDefinition def;
                if (!state.Catalog.Squads.TryGet(_squads[i], out def) || def.Indirect)
                {
                    Result = RecoveryResult.Invalid;
                    return;
                }

                if (def.Unlock.Length > 0 && (!hasUnlocks || !unlocks.IsUnlocked(def.Unlock)))
                {
                    Result = RecoveryResult.Locked;
                    return;
                }

                defs.Add(def);
                men += def.Men;
            }

            if (defs.Count < plan.MinSquads)
            {
                Result = RecoveryResult.TooFew;
                return;
            }

            if (defs.Count > plan.MaxSquads)
            {
                Result = RecoveryResult.TooMany;
                return;
            }

            if (sector.SquadList.Count + defs.Count > sector.Definition.GarrisonSlots)
            {
                Result = RecoveryResult.NoSlot;
                return;
            }

            GarrisonState garrison = state.Garrison;
            if (garrison.ReserveCount < men)
            {
                Result = RecoveryResult.NoMen;
                return;
            }

            ItemBundle cost = RecoveryResults.CostOf(plan, defs);
            if (!economy.Base.TrySpend(cost))
            {
                Result = RecoveryResult.NoMaterial;
                return;
            }

            long minute = state.Perimeter.Minute;
            RecaptureOperation op = state.Open(sector, plan, minute);
            double power = 0;
            for (int i = 0; i < defs.Count; i++)
            {
                SquadDefinition def = defs[i];
                Squad q = garrison.Create(def, sector, GarrisonState.DefaultPost(sector), SquadStatus.Forming, op.Remaining);
                for (int k = 0; k < def.Men; k++) garrison.Place(garrison.TakeReserve(def.Slots[k]), q, k, SoldierStatus.Fit, 0);
                q.Operation = op.Id;
                q.Evaluate();
                op.SquadList.Add(q);
                power += RecoveryState.PowerOf(q);
                garrison.TotalFormed++;
            }

            SectorInfestation inf = state.Of(sector);
            double lead = RecoveryState.LeadMinutes(plan, sector);
            double expected = state.Projected(inf, lead);
            op.Men = men;
            op.Power = power;
            op.Ratio = RecoveryState.RatioOf(power, plan, expected);
            op.Chance = RecoveryState.ChanceOf(op.Ratio, plan);
            garrison.Touch();
            state.Perimeter.Evaluate();
            state.Touch();
            context.Counters.Increment(CombatCounters.RecapturesOrdered);
            context.Counters.Add(CombatCounters.SquadsFormed, defs.Count);
            Operation = op;
            context.Log.Priority(LogChannel.Combat, RecoveryState.Callsign, "ORDEN DE RECAPTURA DE " + sector.Callsign + ": " + plan.Name + " CON " + defs.Count + " ESCUADRAS ("
                + RecoverySystem.Callsigns(op) + "), " + men + " HOMBRES DE LA RESERVA Y " + cost.Describe(state.Catalog.Items) + ". ALISTAMIENTO " + GarrisonState.Minutes(plan.PrepHours * 60)
                + ", MARCHA " + GarrisonState.Minutes(GarrisonState.TransitMinutes(sector)) + ", ASALTO " + GarrisonState.Minutes(plan.AssaultHours * 60) + ". INFESTACIÓN ESTIMADA AL ASALTO: "
                + RecoveryState.Count(expected) + " INFECTADOS; RELACIÓN DE FUERZAS " + RecoveryState.Ratio(op.Ratio) + ", PROBABILIDAD DE ÉXITO " + SectorIntegrityState.Percent(op.Chance)
                + ". RESERVA: " + garrison.ReserveCount + " HOMBRES");
            Result = RecoveryResult.Done;
        }
    }

    /// <summary>
    /// Suspende la operación de recaptura de un sector (0.0.47). En alistamiento, la fuerza se
    /// disuelve: hombres a la reserva y todo el material de vuelta al parque. En marcha, da la vuelta
    /// con sus armas; el material del plan ya se consumió. Un asalto en curso no se puede suspender.
    /// </summary>
    public sealed class CancelRecaptureCommand : ISimCommand
    {
        public CancelRecaptureCommand(string sectorId)
        {
            SectorId = sectorId ?? string.Empty;
        }

        public string SectorId { get; }

        public string Name => "SUSPENSIÓN DE LA RECAPTURA";

        public RecoveryResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            RecoveryState state;
            RecoveryResult result;
            if (!RecoveryResults.Ready(context, out state, out result))
            {
                Result = result;
                return;
            }

            FrontSector sector = state.Perimeter.Find(SectorId);
            if (sector == null)
            {
                Result = RecoveryResult.Invalid;
                return;
            }

            RecaptureOperation op = state.OperationIn(sector);
            if (op == null)
            {
                Result = RecoveryResult.NoOperation;
                return;
            }

            if (op.Phase == RecapturePhase.Assault)
            {
                Result = RecoveryResult.Assaulting;
                return;
            }

            GarrisonState garrison = state.Garrison;
            EconomyState economy;
            context.Services.TryGet(out economy);
            string text;
            if (op.Phase == RecapturePhase.Staging)
            {
                var defs = new List<SquadDefinition>();
                for (int k = 0; k < op.SquadList.Count; k++)
                {
                    Squad q = op.SquadList[k];
                    defs.Add(q.Definition);
                    garrison.Disband(q);
                    garrison.TotalWithdrawn++;
                }

                ItemBundle cost = RecoveryResults.CostOf(op.Plan, defs);
                economy?.Base.AddAll(cost);
                text = "FUERZA DISUELTA EN BASE CENTRAL: " + op.Men + " HOMBRES A LA RESERVA Y " + cost.Describe(state.Catalog.Items) + " DE VUELTA AL PARQUE";
            }
            else
            {
                double back = Math.Max(1, GarrisonState.TransitMinutes(sector) - op.Remaining);
                int men = 0;
                for (int k = 0; k < op.SquadList.Count; k++)
                {
                    garrison.BeginWithdrawal(op.SquadList[k], back);
                    men += op.SquadList[k].Present;
                }

                text = "LA FUERZA DA LA VUELTA CON " + men + " HOMBRES, LLEGADA A BASE CENTRAL EN " + GarrisonState.Minutes(back) + ". EL MATERIAL DEL PLAN SE DA POR CONSUMIDO";
            }

            SectorInfestation inf = state.Of(sector);
            state.Close(op, RecaptureOutcome.Cancelled, state.Perimeter.Minute, 0, 0, 0, 0, inf != null ? inf.Infected : 0);
            garrison.Touch();
            state.Perimeter.Evaluate();
            context.Log.Priority(LogChannel.Combat, RecoveryState.Callsign, sector.Callsign + ": OPERACIÓN DE RECAPTURA SUSPENDIDA (" + op.Plan.Name + "). " + text);
            Result = RecoveryResult.Done;
        }
    }
}
