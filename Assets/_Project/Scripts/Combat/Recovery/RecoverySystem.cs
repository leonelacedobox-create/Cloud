using System;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;

namespace Retaguardia.Combat.Recovery
{
    /// <summary>
    /// Caída y recuperación de los sectores (0.0.47, fase Frontline, orden 30: tras la integridad del
    /// minuto). Con el enlace, cada minuto de campaña: ocupa los sectores que acaban de caer y hace
    /// crecer su infestación mientras nadie la disputa; lleva cada operación de recaptura por su
    /// alistamiento, su marcha y su asalto, y lo resuelve con la relación de fuerzas del momento en que
    /// empezó; tras una recaptura consolida el interior del sector durante las horas del plan. Sin
    /// asignaciones en el ciclo salvo los partes.
    /// </summary>
    public sealed class RecoverySystem : SimulationSystemBase
    {
        public const string SystemId = "cmb.recovery";

        private RecoveryState _state;
        private PerimeterState _perimeter;
        private GarrisonState _garrison;
        private SectorIntegrityState _integrity;
        private ISectorSupply _supply;

        public override string Id => SystemId;

        public override string DisplayName => "RECUPERACIÓN DE SECTORES";

        public override SimulationPhase Phase => SimulationPhase.Frontline;

        public override int Order => 30;

        protected override string Callsign => RecoveryState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<RecoveryState>();
            _perimeter = _state.Perimeter;
            _garrison = _state.Garrison;
            _integrity = _state.Integrity;
            Context.Services.TryGet(out _supply);
            ThreatState threat;
            if (Context.Services.TryGet(out threat)) _state.Threat = threat;
        }

        public override void Tick(in TickContext tick)
        {
            if (_perimeter == null || !_state.Configured || tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!_perimeter.Active || !_integrity.Active) return;
            long minute = _perimeter.Minute;
            double threat = Math.Max(0, Context.Modifiers.Factor(StatKeys.CombatThreat));
            for (int i = 0; i < _state.Sectors.Count; i++) Occupy(_state.Sectors[i], minute, threat, tick.DayPhase);
            for (int i = _state.Operations.Count - 1; i >= 0; i--)
            {
                if (i < _state.Operations.Count) Advance(_state.Operations[i], minute, tick.CampaignTime);
            }
        }

        // ---------------------------------------------------------------- Infestación y consolidación

        private void Occupy(SectorInfestation inf, long minute, double threat, DayPhase phase)
        {
            FrontSector f = inf.Front;
            if (f.Fallen)
            {
                inf.Rate = _state.RateOf(f, threat, phase);
                if (!inf.Active)
                {
                    Begin(inf, minute);
                    return;
                }

                // Durante el asalto el interior está disputado: no entra nadie más.
                RecaptureOperation op = _state.OperationIn(f);
                if (op != null && op.Phase == RecapturePhase.Assault) return;
                if (inf.Infected >= inf.Cap - 1e-9) return;
                double before = inf.Infected;
                inf.Infected = Math.Min(inf.Cap, inf.Infected + inf.Rate / 60.0);
                if (inf.Infected > inf.Peak) inf.Peak = inf.Infected;
                if (inf.Infected >= inf.Cap - 1e-9 && before < inf.Cap - 1e-9)
                {
                    Report(LogChannel.Combat, Precedence.Priority, f.Callsign + ": INFESTACIÓN DEL SECTOR CAÍDO EN SU MÁXIMO, " + RecoveryState.Count(inf.Infected)
                        + " INFECTADOS EN EL INTERIOR. LA RECAPTURA EXIGE AHORA LA MAYOR FUERZA");
                }

                return;
            }

            inf.Rate = 0;
            if (inf.Active)
            {
                // Recuperado sin operación (carga de una partida antigua): la ocupación termina.
                inf.Active = false;
                inf.Infected = 0;
                _state.Touch();
            }

            if (inf.ConsolidateUntil < 0) return;
            SectorIntegrity s = _integrity.Of(f);
            if (inf.ConsolidateUntil > minute)
            {
                if (s == null || s.Control >= SectorIntegrityState.FullControl - 1e-9) return;
                double gain = Math.Min(SectorIntegrityState.FullControl - s.Control, inf.ConsolidateRate / 60.0);
                s.Control += gain;
                inf.Consolidated += gain;
                return;
            }

            inf.ConsolidateUntil = -1;
            inf.ConsolidateRate = 0;
            _state.Touch();
            Report(LogChannel.Combat, Precedence.Routine, f.Callsign + ": CONSOLIDACIÓN DEL INTERIOR TERMINADA, " + RecoveryState.Count(inf.Consolidated) + " PUNTOS DE CONTROL GANADOS"
                + (s != null && s.Shielded > 0 ? " Y " + RecoveryState.Count(s.Shielded) + " CONTENIDOS EN LAS INFILTRACIONES" : string.Empty) + ". CONTROL "
                + (s != null ? SectorIntegrityState.Points(s.Control) : "-") + ", ESTADO " + (s != null ? _integrity.Label(s.Status) : "-"));
        }

        private void Begin(SectorInfestation inf, long minute)
        {
            FrontSector f = inf.Front;
            inf.Active = true;
            inf.Since = minute;
            inf.Cap = _state.CapOf(f);
            inf.Infected = Math.Min(inf.Cap, _state.StartOf(f));
            inf.Peak = inf.Infected;
            inf.Repulses = 0;
            inf.ConsolidateUntil = -1;
            inf.ConsolidateRate = 0;
            _state.Touch();
            Report(LogChannel.Combat, Precedence.Priority, f.Callsign + ": SECTOR OCUPADO. ESTIMACIÓN DE INTELIGENCIA: " + RecoveryState.Count(inf.Infected) + " INFECTADOS EN EL INTERIOR, "
                + RecoveryState.Count(inf.Rate) + " MÁS POR HORA AL RITMO ACTUAL, HASTA " + RecoveryState.Count(inf.Cap) + ". CADA HORA SIN RECAPTURA EXIGE MÁS FUERZA");
        }

        // ---------------------------------------------------------------- Operaciones

        private void Advance(RecaptureOperation op, long minute, CampaignTime now)
        {
            Prune(op);
            if (op.SquadList.Count == 0)
            {
                // La fuerza ya no existe (partida dañada): la operación se suspende sin efectos.
                _state.Close(op, RecaptureOutcome.Cancelled, minute, 0, 0, 0, 0, Infected(op));
                Report(LogChannel.Combat, Precedence.Priority, op.Callsign + ": OPERACIÓN DE RECAPTURA SUSPENDIDA: SIN FUERZA");
                return;
            }

            op.Remaining = Math.Max(0, op.Remaining - 1);
            for (int k = 0; k < op.SquadList.Count; k++) op.SquadList[k].Remaining = op.Remaining;
            if (op.Remaining > 1e-9) return;
            switch (op.Phase)
            {
                case RecapturePhase.Staging:
                    March(op);
                    break;
                case RecapturePhase.March:
                    Assault(op);
                    break;
                default:
                    Resolve(op, minute, now);
                    break;
            }
        }

        private static void Prune(RecaptureOperation op)
        {
            for (int k = op.SquadList.Count - 1; k >= 0; k--)
            {
                Squad q = op.SquadList[k];
                if (q.Operation != op.Id || q.Sector != op.Sector || q.Status == SquadStatus.Withdrawing) op.SquadList.RemoveAt(k);
            }
        }

        private double Infected(RecaptureOperation op)
        {
            SectorInfestation inf = _state.Of(op.Sector);
            return inf != null ? inf.Infected : 0;
        }

        private void March(RecaptureOperation op)
        {
            op.Phase = RecapturePhase.March;
            op.Remaining = Math.Max(1, GarrisonState.TransitMinutes(op.Sector));
            for (int k = 0; k < op.SquadList.Count; k++)
            {
                Squad q = op.SquadList[k];
                q.Status = SquadStatus.Moving;
                q.Remaining = op.Remaining;
                q.Evaluate();
            }

            _garrison.Touch();
            _state.Touch();
            Report(LogChannel.Combat, Precedence.Routine, op.Callsign + ": FUERZA DE RECAPTURA ALISTADA (" + Callsigns(op) + "). EN MARCHA A LA BASE DE PARTIDA, LLEGADA EN "
                + GarrisonState.Minutes(op.Remaining) + ". INFESTACIÓN ESTIMADA AL ASALTO: " + RecoveryState.Count(_state.Projected(_state.Of(op.Sector), op.Remaining)) + " INFECTADOS");
        }

        private void Assault(RecaptureOperation op)
        {
            op.Phase = RecapturePhase.Assault;
            op.Remaining = Math.Max(1, op.Plan.AssaultHours * 60);
            double power = 0;
            int men = 0;
            for (int k = 0; k < op.SquadList.Count; k++)
            {
                Squad q = op.SquadList[k];
                q.Status = SquadStatus.Assaulting;
                q.Remaining = op.Remaining;
                // Gasto del asalto: parte de la dotación del arma principal y del arma personal.
                q.Rounds = Math.Max(0, q.Rounds - (int)Math.Ceiling(q.Definition.AmmoLoad * op.Plan.AmmoShare));
                q.SideRounds = Math.Max(0, q.SideRounds - (int)Math.Ceiling(q.Definition.SideLoad * op.Plan.AmmoShare));
                q.Evaluate();
                power += RecoveryState.PowerOf(q);
                men += q.Present;
            }

            op.Power = power;
            op.Engaged = Infected(op);
            op.Ratio = RecoveryState.RatioOf(power, op.Plan, op.Engaged);
            op.Chance = RecoveryState.ChanceOf(op.Ratio, op.Plan);
            _garrison.Touch();
            _state.Touch();
            Report(LogChannel.Combat, Precedence.Immediate, op.Callsign + ": ASALTO DE RECAPTURA EN CURSO. " + op.Plan.Name + " CON " + op.SquadList.Count + " ESCUADRAS Y " + men + " HOMBRES CONTRA "
                + RecoveryState.Count(op.Engaged) + " INFECTADOS. RELACIÓN DE FUERZAS " + RecoveryState.Ratio(op.Ratio) + ", PROBABILIDAD DE ÉXITO " + SectorIntegrityState.Percent(op.Chance)
                + ". RESOLUCIÓN EN " + GarrisonState.Minutes(op.Remaining));
        }

        private void Resolve(RecaptureOperation op, long minute, CampaignTime now)
        {
            DeterministicRandom rng = Context.GetRandomStream(RecoveryState.RandomStream);
            bool success = rng.NextDouble() < op.Chance;
            double loss = Math.Min(0.9, (success ? op.Plan.SuccessLoss : op.Plan.FailLoss) * RecoveryState.LossFactor(op.Ratio));
            int killed = 0, evacuated = 0, wounded = 0;
            var names = new StringBuilder();
            long when = now.TotalSeconds;
            for (int k = 0; k < op.SquadList.Count; k++) _garrison.Assault(op.SquadList[k], loss, RecoveryState.AssaultGain, rng, minute, when, names, ref killed, ref evacuated, ref wounded);
            if (killed > 0) Context.Counters.Add(CombatCounters.Killed, killed);
            if (evacuated > 0) Context.Counters.Add(CombatCounters.Evacuated, evacuated);
            if (wounded > 0) Context.Counters.Add(CombatCounters.Wounded, wounded);
            if (success) Recapture(op, minute, now, killed, evacuated, wounded, names);
            else Repulse(op, minute, killed, evacuated, wounded, names);
        }

        private void Recapture(RecaptureOperation op, long minute, CampaignTime now, int killed, int evacuated, int wounded, StringBuilder names)
        {
            FrontSector f = op.Sector;
            SectorInfestation inf = _state.Of(f);
            SectorIntegrity s = _integrity.Of(f);
            double cleared = inf.Infected;
            inf.Active = false;
            inf.Infected = 0;
            inf.Since = -1;
            inf.Repulses = 0;
            int men = 0, squads = op.SquadList.Count;
            for (int k = 0; k < op.SquadList.Count; k++)
            {
                Squad q = op.SquadList[k];
                q.Operation = 0;
                q.Status = SquadStatus.Posted;
                q.Remaining = 0;
                q.Evaluate();
                q.Emptied = q.Present == 0;
                men += q.Present;
            }

            bool reopened = _supply != null && _supply.Reopen(f.Sector);
            int restored = _perimeter.Restore(f, op.Plan.Restore);
            int ruined = 0;
            for (int k = 0; k < f.Positions.Count; k++)
            {
                FieldPosition p = f.Positions[k];
                if (p.Built && p.Integrity < p.MaxIntegrity - 1e-9) ruined++;
            }

            string day = "DÍA " + (now.Day + 1) + " A LAS " + now.Hour.ToString("00", CultureInfo.InvariantCulture) + ":" + now.Minute.ToString("00", CultureInfo.InvariantCulture);
            var balance = new StringBuilder();
            balance.Append(RecoveryState.Count(cleared)).Append(" INFECTADOS BATIDOS. ");
            Casualties(balance, killed, evacuated, wounded);
            balance.Append(". ").Append(squads).Append(squads == 1 ? " ESCUADRA QUEDA" : " ESCUADRAS QUEDAN").Append(" DE GUARNICIÓN CON ").Append(men).Append(men == 1 ? " HOMBRE" : " HOMBRES")
                .Append(" EN POSICIÓN");
            long until = op.Plan.ConsolidateHours > 0 ? minute + (long)Math.Ceiling(op.Plan.ConsolidateHours * 60) : -1;
            _integrity.Recover(s, op.Plan.Control, "RECUPERADO EL " + day + " POR " + op.Plan.Name + " (R " + RecoveryState.Ratio(op.Ratio) + "). " + balance, op.Plan.Shield, until);
            // Con el sector de nuevo en pie: flancos de los vecinos, frente del sector e índice.
            _perimeter.EvaluateFlanks();
            _perimeter.Evaluate();
            _perimeter.Touch();
            _garrison.Touch();
            _integrity.Remeasure(s);
            if (op.Plan.ConsolidateHours > 0)
            {
                inf.ConsolidateUntil = until;
                inf.ConsolidateRate = op.Plan.ConsolidatePerHour;
                inf.Consolidated = 0;
            }

            _state.Close(op, RecaptureOutcome.Recaptured, minute, killed, evacuated, wounded, cleared, 0);
            Context.Counters.Increment(CombatCounters.SectorsRecaptured);
            Context.Counters.Add(CombatCounters.InfectedCleared, (long)Math.Round(cleared));
            var sb = new StringBuilder(f.Callsign).Append(": SECTOR RECUPERADO POR ").Append(op.Plan.Name).Append(" (RELACIÓN DE FUERZAS ").Append(RecoveryState.Ratio(op.Ratio))
                .Append(", PROBABILIDAD ").Append(SectorIntegrityState.Percent(op.Chance)).Append("). ").Append(balance)
                .Append(". ESTADO ").Append(_integrity.Label(s.Status)).Append(", CONTROL DEL INTERIOR ").Append(SectorIntegrityState.Points(s.Control));
            if (op.Plan.ConsolidateHours > 0)
            {
                sb.Append(", CONSOLIDACIÓN ").Append(GarrisonState.Minutes(op.Plan.ConsolidateHours * 60));
                if (op.Plan.Shield > 0) sb.Append(" CON LA FUERZA EN EL INTERIOR: CADA INFILTRACIÓN CUESTA UN ").Append(SectorIntegrityState.Percent(op.Plan.Shield)).Append(" MENOS DE CONTROL");
            }

            if (restored > 0) sb.Append(". RUINAS ACONDICIONADAS: ").Append(restored).Append(restored == 1 ? " POSICIÓN EN SERVICIO AL " : " POSICIONES EN SERVICIO AL ").Append(SectorIntegrityState.Percent(op.Plan.Restore));
            sb.Append(". POSICIONES POR REHACER: ").Append(ruined);
            if (ruined > 0) sb.Append(f.AutoRepair ? ", ZAPADORES EN OBRA" : ", REPARACIÓN AUTOMÁTICA SUSPENDIDA");
            if (reopened) sb.Append(". PUESTO REABIERTO CON EL DEPÓSITO VACÍO: CONVOYES Y VUELOS REANUDADOS");
            if (f.Left != null && f.Right != null && !f.Left.Fallen && !f.Right.Fallen) sb.Append(". FLANCOS DE ").Append(f.Left.Callsign).Append(" Y ").Append(f.Right.Callsign).Append(" CUBIERTOS");
            if (names.Length > 0) sb.Append(". BAJAS DEL ASALTO: ").Append(names);
            Report(LogChannel.Combat, Precedence.Flash, sb.ToString());
        }

        private void Repulse(RecaptureOperation op, long minute, int killed, int evacuated, int wounded, StringBuilder names)
        {
            FrontSector f = op.Sector;
            SectorInfestation inf = _state.Of(f);
            double share = Math.Min(op.Plan.MaxRepulse, op.Plan.Repulse * op.Ratio);
            double cleared = inf.Infected * share;
            inf.Infected = Math.Max(0, inf.Infected - cleared);
            inf.Repulses++;
            int men = 0, squads = op.SquadList.Count;
            double transit = GarrisonState.TransitMinutes(f);
            for (int k = 0; k < op.SquadList.Count; k++)
            {
                Squad q = op.SquadList[k];
                _garrison.BeginWithdrawal(q, transit);
                men += q.Present;
            }

            _perimeter.Evaluate();
            _perimeter.Touch();
            _state.Close(op, RecaptureOutcome.Repulsed, minute, killed, evacuated, wounded, cleared, inf.Infected);
            Context.Counters.Increment(CombatCounters.RecapturesRepulsed);
            Context.Counters.Add(CombatCounters.InfectedCleared, (long)Math.Round(cleared));
            var sb = new StringBuilder(f.Callsign).Append(": ASALTO DE RECAPTURA RECHAZADO (RELACIÓN DE FUERZAS ").Append(RecoveryState.Ratio(op.Ratio)).Append(", PROBABILIDAD ")
                .Append(SectorIntegrityState.Percent(op.Chance)).Append("). ").Append(RecoveryState.Count(cleared)).Append(" INFECTADOS BATIDOS, QUEDAN ").Append(RecoveryState.Count(inf.Infected))
                .Append(" EN EL INTERIOR. ");
            Casualties(sb, killed, evacuated, wounded);
            sb.Append(". ").Append(squads).Append(squads == 1 ? " ESCUADRA SE REPLIEGA" : " ESCUADRAS SE REPLIEGAN").Append(" A BASE CENTRAL CON ").Append(men).Append(men == 1 ? " HOMBRE" : " HOMBRES")
                .Append(", LLEGADA EN ").Append(GarrisonState.Minutes(transit)).Append(". EL SECTOR SIGUE CAÍDO");
            if (names.Length > 0) sb.Append(". BAJAS DEL ASALTO: ").Append(names);
            Report(LogChannel.Combat, Precedence.Immediate, sb.ToString());
        }

        private static void Casualties(StringBuilder sb, int killed, int evacuated, int wounded)
        {
            if (killed + evacuated + wounded == 0)
            {
                sb.Append("SIN BAJAS");
                return;
            }

            sb.Append("BAJAS: ").Append(killed).Append(killed == 1 ? " MUERTO, " : " MUERTOS, ").Append(evacuated).Append(evacuated == 1 ? " EVACUADO, " : " EVACUADOS, ")
                .Append(wounded).Append(wounded == 1 ? " HERIDO LEVE" : " HERIDOS LEVES");
        }

        internal static string Callsigns(RecaptureOperation op)
        {
            var sb = new StringBuilder();
            for (int k = 0; k < op.SquadList.Count; k++)
            {
                if (k > 0) sb.Append(", ");
                sb.Append(op.SquadList[k].Callsign);
            }

            return sb.ToString();
        }
    }
}
