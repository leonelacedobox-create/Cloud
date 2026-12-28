using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;

namespace Retaguardia.Combat.Evacuation
{
    /// <summary>
    /// Evacuación de los sectores (0.0.54, fase Frontline, orden 26: tras la integridad del minuto, que
    /// ya ha resuelto una caída o una cesión). Cada minuto de campaña, para cada operación en curso: saca
    /// del depósito del puesto a Base Central lo que da la capacidad de transporte del plan, en el orden
    /// munición, repuestos, combustible y resto, sin tocar la reserva de combate; hace salir el escalón
    /// que toca con su escuadra; con todo fuera, cierra la operación o, en la evacuación total, cede el
    /// sector. Si el sector cae antes, cierra la operación como interrumpida: lo que salió queda salvado.
    /// Sin operaciones no hace nada; con ellas, sin asignaciones salvo los partes.
    /// </summary>
    public sealed class EvacuationSystem : SimulationSystemBase
    {
        public const string SystemId = "cmb.evacuation";

        private EvacuationState _state;
        private GarrisonState _garrison;
        private SectorIntegrityState _integrity;
        private readonly List<Squad> _rear = new List<Squad>();

        public override string Id => SystemId;

        public override string DisplayName => "EVACUACIÓN DE SECTORES";

        public override SimulationPhase Phase => SimulationPhase.Frontline;

        public override int Order => 26;

        protected override string Callsign => EvacuationState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<EvacuationState>();
            _garrison = _state.Garrison;
            _integrity = _state.Integrity;
            ISectorSupply supply;
            if (Context.Services.TryGet(out supply)) _state.Supply = supply;
            EconomyState economy;
            if (Context.Services.TryGet(out economy)) _state.Base = economy.Base;
        }

        public override void Tick(in TickContext tick)
        {
            if (_state.Operations.Count == 0 || tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!_state.Configured || !_state.Perimeter.Active) return;
            long now = ThreatState.MinuteOf(tick.CampaignTime);
            long when = tick.CampaignTime.TotalSeconds;
            for (int i = _state.Operations.Count - 1; i >= 0; i--)
            {
                if (i >= _state.Operations.Count) continue;
                Advance(_state.Operations[i], now, when);
            }
        }

        private void Advance(EvacuationOperation op, long now, long when)
        {
            FrontSector f = op.Sector;
            if (f.Fallen)
            {
                Resolve(op, now);
                return;
            }

            // Cesión ordenada: la integridad tumba el sector en el minuto siguiente.
            if (op.CedeOrdered) return;
            if (op.LiftingDepot) Lift(op);
            if (op.Plan.Withdraw != EvacuationScope.None && !op.SquadsDone && now >= op.NextEchelon) Echelon(op, now, when);
            bool depotDone = !op.Plan.Depot || op.DepotDone;
            bool squadsDone = op.Plan.Withdraw == EvacuationScope.None || op.SquadsDone;
            if (!depotDone || !squadsDone) return;
            if (op.Plan.Cede)
            {
                SectorIntegrity si = _integrity.Of(f);
                if (si != null)
                {
                    si.CedePending = true;
                    op.CedeOrdered = true;
                    _integrity.Touch();
                    _state.Touch();
                    return;
                }
            }

            Finish(op, now);
        }

        // ---------------------------------------------------------------- Depósito

        private void Lift(EvacuationOperation op)
        {
            Stockpile depot = _state.Supply != null ? _state.Supply.DepotOf(op.Sector.Sector) : null;
            if (depot == null || _state.Base == null)
            {
                op.DepotDone = true;
                _state.Touch();
                return;
            }

            ItemCatalog items = _state.Catalog.Items;
            int[] order = _state.LiftOrder;
            op.Credit = Math.Min(op.Plan.LiftKgPerHour, op.Credit + op.Plan.LiftKgPerHour / 60.0);
            bool pending = false, blocked = false;
            for (int n = 0; n < order.Length; n++)
            {
                int i = order[n];
                var id = new ItemId(i);
                double above = depot.Get(id) - op.Keep[i];
                if (above <= 1e-9) continue;
                ItemDefinition item = items[i];
                double room = _state.Base.Free(id);
                // Sin sitio para una unidad entera de lo que se carga por unidades: no cabe.
                if (EvacuationState.Whole(item) && above >= 1 && room < 1) room = 0;
                if (room <= 1e-9)
                {
                    blocked = true;
                    continue;
                }

                pending = true;
                double mass = EvacuationState.MassOf(item);
                double units = Math.Min(above, Math.Min(room, op.Credit / mass));
                // Por unidades enteras; el resto suelto de un artículo sale de una vez.
                if (EvacuationState.Whole(item) && above >= 1) units = Math.Floor(units + 1e-9);
                if (units <= 1e-9) break;
                double taken = _state.Supply.Evacuate(op.Sector.Sector, id, units);
                if (taken <= 1e-12) continue;
                double accepted = _state.Base.Add(id, taken);
                double kg = taken * mass;
                op.Credit = Math.Max(0, op.Credit - kg);
                op.LiftedKg += kg;
                op.LiftedUnits += accepted;
                if (EvacuationState.IsAmmo(item)) op.LiftedBoxes += accepted;
                _state.TotalKg += kg;
                if (EvacuationState.IsAmmo(item)) _state.TotalBoxes += accepted;
                Context.Counters.Add(CombatCounters.EvacuatedKg, kg);
                if (op.Credit < 0.05) break;
            }

            op.Blocked = blocked;
            if (pending) return;
            op.DepotDone = true;
            op.Credit = 0;
            _state.Touch();
            Report(LogChannel.Combat, Precedence.Routine, op.Sector.Callsign + ": DEPÓSITO DEL PUESTO EN BASE CENTRAL: " + EvacuationState.Kg(op.LiftedKg) + " SACADOS, "
                + EvacuationState.Count(op.LiftedBoxes) + " CAJAS DE MUNICIÓN" + (op.Plan.AmmoReserve > 0 ? ". QUEDA LA RESERVA DE COMBATE DE LA GUARNICIÓN" : string.Empty)
                + (blocked ? ". BASE CENTRAL SIN CAPACIDAD PARA EL RESTO: QUEDA EN EL DEPÓSITO" : string.Empty));
        }

        // ---------------------------------------------------------------- Escalones

        private void Echelon(EvacuationOperation op, long now, long when)
        {
            FrontSector f = op.Sector;
            EvacuationPlanDefinition plan = op.Plan;
            int rifles;
            Squad next = EvacuationState.NextOut(f, plan.Withdraw, out rifles);
            if (next == null)
            {
                op.SquadsDone = true;
                _state.Touch();
                return;
            }

            if (EvacuationState.RearguardOnly(plan, next, rifles))
            {
                // Solo queda la retaguardia: cubre la salida hasta que el depósito esté fuera.
                if (op.LiftingDepot)
                {
                    op.NextEchelon = now + 1;
                    return;
                }

                _rear.Clear();
                for (int i = 0; i < f.Squads.Count; i++)
                {
                    Squad q = f.Squads[i];
                    if (EvacuationState.Leaves(q) && EvacuationState.InScope(plan.Withdraw, q.Definition)) _rear.Add(q);
                }

                var names = new StringBuilder();
                var sb = new StringBuilder(f.Callsign).Append(": RETAGUARDIA EN MARCHA (");
                int men = 0, lossKilled = 0, lossEvac = 0, lossWounded = 0;
                for (int i = 0; i < _rear.Count; i++)
                {
                    if (i > 0) sb.Append(", ");
                    sb.Append(_rear[i].Callsign);
                    men += Depart(op, _rear[i], now, when, names, ref lossKilled, ref lossEvac, ref lossWounded);
                }

                op.Echelons++;
                op.RearguardOut = true;
                op.SquadsDone = true;
                _state.Touch();
                sb.Append(") CON ").Append(men).Append(men == 1 ? " HOMBRE" : " HOMBRES").Append(": ÚLTIMOS EN SALIR DEL SECTOR");
                if (plan.Cede) sb.Append(". EL SECTOR SE CEDE");
                Casualties(sb, names, lossKilled, lossEvac, lossWounded);
                Report(LogChannel.Combat, lossKilled + lossEvac + lossWounded > 0 ? Precedence.Priority : Precedence.Routine, sb.ToString());
                return;
            }

            var text = new StringBuilder();
            int k = 0, e = 0, w = 0;
            bool moving = next.Status == SquadStatus.Moving;
            string callsign = next.Callsign, kind = next.Definition.Name, weapon = next.Definition.Weapon;
            int left = Depart(op, next, now, when, text, ref k, ref e, ref w);
            op.Echelons++;
            op.NextEchelon = now + (long)Math.Ceiling(plan.EchelonMinutes);
            _state.Touch();
            var report = new StringBuilder(f.Callsign).Append(": ESCALÓN ").Append(op.Echelons).Append(moving ? " · DA LA VUELTA EN MARCHA: " : " EN MARCHA: ").Append(callsign).Append(" (").Append(kind)
                .Append(") CON ").Append(left).Append(left == 1 ? " HOMBRE" : " HOMBRES").Append(" Y SU ").Append(weapon).Append(", LLEGADA A BASE CENTRAL EN ")
                .Append(GarrisonState.Minutes(next.Remaining));
            Casualties(report, text, k, e, w);
            Report(LogChannel.Combat, k + e + w > 0 ? Precedence.Priority : Precedence.Routine, report.ToString());
        }

        /// <summary>Saca una escuadra: bajas bajo presión si estaba en el sector y repliegue a Base Central. Devuelve los hombres en marcha.</summary>
        private int Depart(EvacuationOperation op, Squad q, long now, long when, StringBuilder names, ref int killed, ref int evacuated, ref int wounded)
        {
            FrontSector f = op.Sector;
            bool moving = q.Status == SquadStatus.Moving;
            if (!moving)
            {
                double loss = EvacuationState.LossOf(op.Plan, _state.StatusOf(f));
                if (loss > 0)
                {
                    int k = 0, e = 0, w = 0;
                    DeterministicRandom rng = Context.GetRandomStream(EvacuationState.RandomStream);
                    _garrison.Echelon(q, loss, rng, now, when, names, ref k, ref e, ref w);
                    op.Killed += k;
                    op.Evacuated += e;
                    op.Wounded += w;
                    _state.TotalKilled += k;
                    _state.TotalEvacuated += e;
                    _state.TotalWounded += w;
                    if (k > 0) Context.Counters.Add(CombatCounters.Killed, k);
                    if (e > 0) Context.Counters.Add(CombatCounters.Evacuated, e);
                    if (w > 0) Context.Counters.Add(CombatCounters.Wounded, w);
                    killed += k;
                    evacuated += e;
                    wounded += w;
                }
            }

            double transit = GarrisonState.TransitMinutes(f);
            double minutes = moving ? Math.Max(1, transit - q.Remaining) : transit;
            _garrison.BeginWithdrawal(q, minutes);
            int men = q.Present;
            op.Squads++;
            op.Men += men;
            _state.TotalSquads++;
            _state.TotalMen += men;
            if (EvacuationState.IsHeavy(q.Definition))
            {
                op.Heavy++;
                _state.TotalHeavy++;
            }

            Context.Counters.Add(CombatCounters.EvacuatedMen, men);
            _state.Perimeter.Evaluate();
            return men;
        }

        private static void Casualties(StringBuilder sb, StringBuilder names, int killed, int evacuated, int wounded)
        {
            if (killed + evacuated + wounded == 0) return;
            sb.Append(". BAJAS AL SALIR BAJO PRESIÓN: ").Append(killed).Append(killed == 1 ? " MUERTO, " : " MUERTOS, ").Append(evacuated).Append(evacuated == 1 ? " EVACUADO, " : " EVACUADOS, ")
                .Append(wounded).Append(wounded == 1 ? " HERIDO" : " HERIDOS");
            if (names.Length > 0) sb.Append(" (").Append(names).Append(')');
        }

        // ---------------------------------------------------------------- Cierre

        private void Finish(EvacuationOperation op, long now)
        {
            _state.Close(op, EvacuationOutcome.Completed, now);
            Report(LogChannel.Combat, Precedence.Priority, op.Sector.Callsign + ": " + op.Plan.Name + " TERMINADA EN " + GarrisonState.Minutes(now - op.OrderedAt) + ". " + Summary(op)
                + ". EL SECTOR SIGUE EN MANOS DE SU GUARNICIÓN" + (op.Plan.Depot ? "; LAS ÓRDENES PERMANENTES VUELVEN A REPONER EL PUESTO" : string.Empty));
        }

        private void Resolve(EvacuationOperation op, long now)
        {
            SectorIntegrity si = _integrity.Of(op.Sector);
            bool ceded = op.CedeOrdered && si != null && si.Ceded;
            _state.Close(op, ceded ? EvacuationOutcome.Ceded : EvacuationOutcome.Interrupted, now);
            if (ceded)
            {
                Context.Counters.Increment(CombatCounters.SectorsCeded);
                Report(LogChannel.Combat, Precedence.Immediate, op.Sector.Callsign + ": " + op.Plan.Name + " TERMINADA Y SECTOR CEDIDO EN " + GarrisonState.Minutes(now - op.OrderedAt)
                    + ". " + Summary(op) + ". SIN REPLIEGUE BAJO PRESIÓN NI ARMAS ABANDONADAS");
                return;
            }

            Report(LogChannel.Combat, Precedence.Priority, op.Sector.Callsign + ": " + op.Plan.Name + " INTERRUMPIDA POR LA CAÍDA DEL SECTOR A LOS " + GarrisonState.Minutes(now - op.OrderedAt)
                + ". SALVADO LO QUE YA HABÍA SALIDO: " + Summary(op));
        }

        private static string Summary(EvacuationOperation op)
        {
            var sb = new StringBuilder();
            if (op.Plan.Withdraw != EvacuationScope.None)
            {
                sb.Append(op.Squads).Append(op.Squads == 1 ? " ESCUADRA Y " : " ESCUADRAS Y ").Append(op.Men).Append(op.Men == 1 ? " HOMBRE" : " HOMBRES").Append(" EN REPLIEGUE");
                if (op.Heavy > 0) sb.Append(", ").Append(op.Heavy).Append(op.Heavy == 1 ? " ARMA DE DOTACIÓN" : " ARMAS DE DOTACIÓN").Append(" DE VUELTA AL PARQUE");
                if (op.Disbanded > 0) sb.Append(", ").Append(op.Disbanded).Append(op.Disbanded == 1 ? " ESCUADRA DISUELTA EN FORMACIÓN" : " ESCUADRAS DISUELTAS EN FORMACIÓN");
                int lost = op.Killed + op.Evacuated + op.Wounded;
                if (lost > 0) sb.Append(", ").Append(lost).Append(lost == 1 ? " BAJA AL SALIR" : " BAJAS AL SALIR");
            }

            if (op.Plan.Depot)
            {
                if (sb.Length > 0) sb.Append(". ");
                sb.Append("DEPÓSITO: ").Append(EvacuationState.Kg(op.LiftedKg)).Append(" EN BASE CENTRAL, ").Append(EvacuationState.Count(op.LiftedBoxes)).Append(" CAJAS DE MUNICIÓN");
            }

            return sb.ToString();
        }
    }
}
