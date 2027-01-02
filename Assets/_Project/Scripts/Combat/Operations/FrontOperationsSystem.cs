using System;
using System.Collections.Generic;
using Retaguardia.Combat.Alerts;
using Retaguardia.Combat.Ammunition;
using Retaguardia.Combat.Endurance;
using Retaguardia.Combat.Evacuation;
using Retaguardia.Combat.Fatigue;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Combat.Operations
{
    /// <summary>
    /// Jefatura de Operaciones (0.0.55, fase Frontline, orden 40: tras el oficial de guardia, con todo el
    /// minuto del frente resuelto). Cada minuto valora la tensión de los sectores y del frente y lleva el
    /// libro; cada 30 minutos repasa las propuestas abiertas y decide las medidas de cada sector; a las
    /// 0600 da el parte diario de operaciones. Sin asignaciones en el minuto ordinario salvo los partes.
    /// </summary>
    public sealed class FrontOperationsSystem : SimulationSystemBase
    {
        public const string SystemId = "cmb.operations";

        private FrontOperationsState _state;

        // Texto y motivo de la medida que se cursa o se propone (0.0.96): los compone FrontOperationsActions.Want.
        private TextComposer _text, _reason;

        public override string Id => SystemId;

        public override string DisplayName => "JEFATURA DE OPERACIONES";

        public override SimulationPhase Phase => SimulationPhase.Frontline;

        public override int Order => 40;

        protected override string Callsign => FrontOperationsState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<FrontOperationsState>();
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!_state.Configured || !_state.Perimeter.Active) return;
            long now = ThreatState.MinuteOf(tick.CampaignTime);
            _state.Now = now;
            if (!_state.Active) Activate(now, tick.CampaignTime.TotalSeconds);
            _state.Bind();
            Assess(now, tick.DayPhase);
            Count(tick.CampaignTime.TotalSeconds);
            if (now % 60 == 0) _state.RecordHour(now / 60, _state.Index);
            if (now % FrontOperationsState.ReviewMinutes == 0) Review(now, tick);
            if (now % 1440 == FrontOperationsState.ReportHour * 60) Daily(now, false);
            else if (_state.ReportRequested) Daily(now, true);
            _state.ReportRequested = false;
        }

        private void Activate(long now, long seconds)
        {
            _state.Active = true;
            _state.Bind();
            Cut(true);
            _state.AlertSeen = _state.Alerts != null ? _state.Alerts.NextNumber - 1 : 0;
            _state.CasualtySeen = seconds;
            Assess(now, DayPhase.Day);
            _state.Assessment = _state.Pending;
            _state.PendingSince = now;
            _state.Touch();
            TextComposer t = Draft().Add("JEFATURA DE OPERACIONES EN SERVICIO: VALORACIÓN DE LA TENSIÓN DE LOS ").Add(_state.Sectors.Count)
                .Add(" SECTORES CADA MINUTO, MEDIDAS Y PROPUESTAS AL MANDO CADA 30 MIN Y PARTE DIARIO DE OPERACIONES A LAS 0600. FRENTE ");
            Report(LogChannel.Combat, Precedence.Routine, _state.AddAssessmentName(t, _state.Assessment).Add(" (ÍNDICE ").Add(_state.Index)
                .Add("). COMPETENCIAS DELEGABLES: DISPOSITIVO, FUERZAS, OBRAS Y REPLIEGUE; NINGUNA DELEGADA."));
        }

        // ---------------------------------------------------------------- Tensión

        private void Assess(long now, DayPhase phase)
        {
            int max = 0;
            long sum = 0;
            SectorOperations worst = null;
            IReadOnlyList<SectorOperations> sectors = _state.Sectors;
            for (int i = 0; i < sectors.Count; i++)
            {
                SectorOperations s = sectors[i];
                Measure(s, phase);
                sum += s.Tension;
                if (worst == null || s.Tension > max)
                {
                    max = s.Tension;
                    worst = s;
                }

                SectorStatus status = StatusOf(s.Front);
                s.StatusMinutes[(int)status]++;
                s.TensionSum += s.Tension;
                s.TensionMinutes++;
                if (s.Tension > s.TensionMax) s.TensionMax = s.Tension;
            }

            int index = sectors.Count > 0 ? (int)Math.Round(0.6 * max + 0.4 * sum / (double)sectors.Count) : 0;
            index = Math.Max(0, Math.Min(100, index));
            _state.Index = index;
            _state.Worst = worst;
            FrontAssessment level = _state.Catalog.AssessmentFor(index);
            if (!_state.Active) return;
            if (level != _state.Pending)
            {
                _state.Pending = level;
                _state.PendingSince = now;
            }

            if (level != _state.Assessment && now - _state.PendingSince >= FrontOperationsState.AssessmentHold) Change(level, now);
            _state.CountMinute(_state.Assessment);
        }

        private SectorStatus StatusOf(FrontSector f)
        {
            if (f.Fallen) return SectorStatus.Fallen;
            SectorIntegrity si = _state.Integrity.Active ? _state.Integrity.Of(f) : null;
            return si != null ? si.Status : f.Status;
        }

        private void Measure(SectorOperations s, DayPhase phase)
        {
            FrontSector f = s.Front;
            if (f.Fallen)
            {
                for (int k = 0; k < s.Parts.Length; k++)
                {
                    s.Parts[k] = 0;
                    s.Steps[k] = 0;
                }

                s.Parts[(int)TensionFactor.Status] = 100;
                s.Steps[(int)TensionFactor.Status] = (int)SectorStatus.Fallen;
                s.Tension = 100;
                return;
            }

            s.Steps[(int)TensionFactor.Status] = Math.Min(2, (int)StatusOf(f));
            int endurance = 0;
            if (_state.Endurance != null && _state.Endurance.EnduranceActive)
            {
                SectorEndurance e = _state.Endurance.Of(f);
                if (e != null && e.Tracked) endurance = (int)e.Level;
            }

            s.Steps[(int)TensionFactor.Endurance] = endurance;
            s.Steps[(int)TensionFactor.Threat] = _state.Threat != null ? (int)_state.Threat.BandOf(f, phase) : 0;
            int manning;
            if (f.Establishment <= 0) manning = f.Squads.Count == 0 ? 3 : 0;
            else
            {
                double ratio = f.Manned / (double)f.Establishment;
                manning = ratio >= 0.9 ? 0 : ratio >= 0.75 ? 1 : ratio >= 0.5 ? 2 : 3;
            }

            s.Steps[(int)TensionFactor.Manning] = manning;
            int exhausted = 0;
            for (int i = 0; i < f.Squads.Count; i++)
            {
                Squad q = f.Squads[i];
                if (q.Status == SquadStatus.Posted && q.FatigueLevel >= FatigueLevel.Exhausted) exhausted++;
            }

            s.Steps[(int)TensionFactor.Fatigue] = Math.Min(3, exhausted);
            int total = 0;
            for (int k = 0; k < s.Parts.Length; k++)
            {
                TensionFactorDefinition d = _state.Catalog.FactorOf((TensionFactor)k);
                s.Parts[k] = d != null ? d.WeightOf(s.Steps[k]) : 0;
                total += s.Parts[k];
            }

            s.Tension = Math.Max(0, Math.Min(100, total));
        }

        private void Change(FrontAssessment level, long now)
        {
            FrontAssessment before = _state.Assessment;
            _state.Assessment = level;
            _state.TotalChanges++;
            Context.Counters.Increment(CombatCounters.AssessmentChanges);
            FrontAssessmentDefinition d = _state.Catalog.AssessmentOf(level);
            SectorOperations w = _state.Worst;
            // 0.0.96: el texto se compone en el búfer del sistema; el libro y el registro comparten su única cadena.
            TextComposer t = _state.AddAssessmentName(_state.AddAssessmentName(Draft().Add("VALORACIÓN DEL FRENTE: "), level).Add(" (ANTES "), before).Add("), ÍNDICE ").Add(_state.Index);
            if (w != null) _state.AddBreakdown(t.Add(". SECTOR MÁS COMPROMETIDO: ").Add(w.Callsign).Add(" (").Add(w.Tension).Add(": "), w).Add(')');
            string text = t.Add('.').ToString();
            _state.Record(now, OperationsEntryKind.Assessment, text);
            Precedence p = d != null ? d.Precedence : Precedence.Routine;
            if (level < before && p > Precedence.Routine) p = Precedence.Routine;
            Report(LogChannel.Combat, p, text);
        }

        // ---------------------------------------------------------------- Libro

        /// <summary>Cuenta en el libro las alertas y bajas nuevas del minuto.</summary>
        private void Count(long seconds)
        {
            FrontAlertState alerts = _state.Alerts;
            if (alerts != null && alerts.NextNumber - 1 > _state.AlertSeen)
            {
                for (int i = 0; i < alerts.Alerts.Count; i++)
                {
                    FrontAlert a = alerts.Alerts[i];
                    if (a.Number <= _state.AlertSeen) continue;
                    SectorOperations s = _state.Of(a.Front);
                    if (s != null) s.Alerts++;
                }

                _state.DayAlerts += alerts.NextNumber - 1 - _state.AlertSeen;
                _state.AlertSeen = alerts.NextNumber - 1;
                _state.Touch();
            }

            IReadOnlyList<CasualtyRecord> register = _state.Garrison.Register;
            if (register.Count == 0) return;
            long seen = _state.CasualtySeen;
            if (register[register.Count - 1].Time <= seen) return;
            long latest = seen;
            for (int i = register.Count - 1; i >= 0; i--)
            {
                CasualtyRecord r = register[i];
                if (r.Time <= seen) break;
                if (r.Time > latest) latest = r.Time;
                for (int k = 0; k < _state.Sectors.Count; k++)
                {
                    SectorOperations s = _state.Sectors[k];
                    if (s.Callsign != r.Sector) continue;
                    if (r.Kind == CasualtyKind.Killed) s.Killed++;
                    else s.Wounded++;
                    break;
                }
            }

            _state.CasualtySeen = Math.Max(latest, seconds - 1);
            _state.Touch();
        }

        private long Fired(FrontSector f)
        {
            long n = 0;
            if (_state.Ammo == null) return 0;
            for (int i = 0; i < _state.Ammo.Calibers.Count; i++) n += _state.Ammo.Calibers[i].FiredIn(f);
            return n;
        }

        private long Boxes()
        {
            long n = 0;
            if (_state.Ammo == null) return 0;
            for (int i = 0; i < _state.Ammo.Calibers.Count; i++) n += _state.Ammo.Calibers[i].Drawn;
            return n;
        }

        /// <summary>Pone a cero el libro desde ahora.</summary>
        private void Cut(bool all)
        {
            for (int i = 0; i < _state.Sectors.Count; i++)
            {
                SectorOperations s = _state.Sectors[i];
                Array.Clear(s.StatusMinutes, 0, s.StatusMinutes.Length);
                s.TensionSum = 0;
                s.TensionMinutes = 0;
                s.TensionMax = 0;
                s.FiredBase = Fired(s.Front);
                s.ContactsBase = s.Front.Contacts;
                s.CloseBase = s.Front.CloseContacts;
                s.InfectedBase = s.Front.Infected;
                s.Killed = 0;
                s.Wounded = 0;
                s.Alerts = 0;
            }

            _state.BoxesBase = Boxes();
            _state.FallsBase = _state.Integrity.TotalFalls;
            _state.DayMeasures = 0;
            _state.DayProposals = 0;
            _state.DayAlerts = 0;
            if (all) _state.Touch();
        }

        private void Daily(long now, bool immediate)
        {
            var r = new OperationsReport
            {
                Day = now / 1440, Minute = now, Immediate = immediate, Assessment = _state.Assessment, Index = _state.Index,
                Previous = _state.IndexAgo(24, now / 60), Boxes = Math.Max(0, Boxes() - _state.BoxesBase), Falls = Math.Max(0, _state.Integrity.TotalFalls - _state.FallsBase),
                Measures = _state.DayMeasures, Proposals = _state.DayProposals, Open = _state.OpenCount, Alerts = _state.DayAlerts,
            };
            OperationsReportRow worstRow = null;
            for (int i = 0; i < _state.Sectors.Count; i++)
            {
                SectorOperations s = _state.Sectors[i];
                var row = new OperationsReportRow
                {
                    Callsign = s.Callsign, Status = StatusOf(s.Front), MeanTension = s.MeanTension, MaxTension = s.TensionMinutes > 0 ? s.TensionMax : s.Tension,
                    Fired = Math.Max(0, Fired(s.Front) - s.FiredBase), Contacts = Math.Max(0, s.Front.Contacts - s.ContactsBase), Close = Math.Max(0, s.Front.CloseContacts - s.CloseBase),
                    Infected = Math.Max(0, s.Front.Infected - s.InfectedBase), Killed = s.Killed, Wounded = s.Wounded, Alerts = s.Alerts,
                };
                for (int k = 0; k < 4; k++) row.Minutes[k] = s.StatusMinutes[k];
                r.RowList.Add(row);
                r.Fired += row.Fired;
                r.Contacts += row.Contacts;
                r.Close += row.Close;
                r.Infected += row.Infected;
                r.Killed += row.Killed;
                r.Wounded += row.Wounded;
                if (worstRow == null || row.MeanTension > worstRow.MeanTension) worstRow = row;
            }

            r.Worst = worstRow != null ? worstRow.Callsign : string.Empty;
            // 0.0.96: el parte se compone en el búfer del sistema (los sectores, en una segunda pasada por las filas) y se
            // guarda con una sola cadena, la que se publica; la anotación del libro, igual.
            TextComposer sb = ThreatState.AddWhen(Draft().Add(immediate ? "PARTE INMEDIATO DE OPERACIONES " : "PARTE DIARIO DE OPERACIONES "), now).Add(": FRENTE ");
            _state.AddAssessmentName(sb, r.Assessment).Add(", ÍNDICE ").Add(r.Index);
            if (r.Previous >= 0) sb.Add(" (HACE 24 H ").Add(r.Previous).Add(", ").Add(FrontOperationsState.Trend(r.Index, r.Previous)).Add(')');
            FrontOperationsState.AddCount(FrontOperationsState.AddCount(sb.Add(". CONSUMO: "), r.Fired).Add(" DISPAROS Y "), r.Boxes).Add(" CAJAS DE LOS DEPÓSITOS");
            FrontOperationsState.AddCount(sb.Add(". CONTACTOS ").Add(r.Contacts).Add(" (").Add(r.Close).Add(" A CORTA DISTANCIA), "), r.Infected).Add(" INFECTADOS ABATIDOS");
            sb.Add(". BAJAS: ").Add(r.Killed).Add(r.Killed == 1 ? " MUERTO Y " : " MUERTOS Y ").Add(r.Wounded).Add(r.Wounded == 1 ? " HERIDO" : " HERIDOS");
            sb.Add(". ALERTAS: ").Add(r.Alerts);
            if (r.Falls > 0) sb.Add(". SECTORES PERDIDOS: ").Add(r.Falls);
            AddSectors(sb.Add(". SECTORES: "), r);
            if (worstRow != null && worstRow.MeanTension > 0) sb.Add(". MÁS COMPROMETIDO: ").Add(worstRow.Callsign).Add(" (TENSIÓN MEDIA ").Add(worstRow.MeanTension).Add(", MÁXIMA ").Add(worstRow.MaxTension).Add(')');
            sb.Add(". JEFATURA: ").Add(r.Measures).Add(r.Measures == 1 ? " MEDIDA, " : " MEDIDAS, ").Add(r.Proposals).Add(r.Proposals == 1 ? " PROPUESTA" : " PROPUESTAS");
            if (r.Open > 0) sb.Add(", ").Add(r.Open).Add(r.Open == 1 ? " PENDIENTE DEL MANDO" : " PENDIENTES DEL MANDO");
            r.Text = sb.Add('.').ToString();
            _state.AddReport(r);
            _state.TotalReports++;
            TextComposer entry = ThreatState.AddWhen(Draft().Add(immediate ? "PARTE INMEDIATO " : "PARTE DIARIO "), now).Add(": FRENTE ");
            _state.Record(now, OperationsEntryKind.Report, _state.AddAssessmentName(entry, r.Assessment).Add(", ÍNDICE ").Add(r.Index).Add('.').ToString());
            Context.Counters.Increment(CombatCounters.OperationsReports);
            if (!immediate) Cut(false);
            FrontAssessmentDefinition d = _state.Catalog.AssessmentOf(r.Assessment);
            Report(LogChannel.Combat, d != null ? d.Precedence : Precedence.Routine, r.Text);
        }

        private static string StatusWord(SectorStatus s)
        {
            switch (s)
            {
                case SectorStatus.Green: return "VERDE";
                case SectorStatus.Amber: return "ÁMBAR";
                case SectorStatus.Red: return "ROJO";
                default: return "CAÍDO";
            }
        }

        /// <summary>
        /// "HC ÁMBAR (3.5 H EN ÁMBAR, 40 MIN EN ROJO), ZI CAÍDO (…)" con los sectores que no pasaron el día en verde;
        /// "TODOS EN VERDE" si ninguno (0.0.96: antes en un StringBuilder, con el tiempo de cada uno concatenado).
        /// </summary>
        private static TextComposer AddSectors(TextComposer into, OperationsReport r)
        {
            int start = into.Length;
            for (int i = 0; i < r.RowList.Count; i++)
            {
                OperationsReportRow row = r.RowList[i];
                if (row.Minutes[1] + row.Minutes[2] + row.Minutes[3] <= 0 && row.Status == SectorStatus.Green) continue;
                if (into.Length > start) into.Add(", ");
                into.Add(row.Callsign).Add(' ').Add(StatusWord(row.Status));
                int open = into.Length;
                AddTime(AddTime(AddTime(into.Add(" ("), row.Minutes[1], "ÁMBAR"), row.Minutes[2], "ROJO"), row.Minutes[3], "CAÍDO");
                if (into.Length == open + 2) into.Truncate(open);
                else into.Truncate(into.Length - 2).Add(')');
            }

            return into.Length > start ? into : into.Add("TODOS EN VERDE");
        }

        /// <summary>"3.5 H EN ÁMBAR, " (nada si el sector no pasó tiempo en ese estado).</summary>
        private static TextComposer AddTime(TextComposer into, int minutes, string label)
            => minutes > 0 ? GarrisonState.AddMinutes(into, minutes).Add(" EN ").Add(label).Add(", ") : into;

        // ---------------------------------------------------------------- Medidas

        private void Review(long now, in TickContext tick)
        {
            // Propuestas abiertas que ya no proceden.
            for (int i = 0; i < _state.Proposals.Count; i++)
            {
                OperationsProposal p = _state.Proposals[i];
                if (!p.IsOpen) continue;
                int arg;
                if (FrontOperationsActions.Want(_state, Context, p.Sector, p.Measure, now, out arg) && arg == p.Arg) continue;
                _state.Close(p, ProposalStatus.Lapsed, now, "YA NO PROCEDE");
                _state.Record(now, OperationsEntryKind.Lapsed, Draft().Add("PROPUESTA ").Add(p.Number).Add(" SIN OBJETO: ").Add(p.Text).Add('.').ToString());
            }

            for (int i = 0; i < _state.Sectors.Count; i++)
            {
                SectorOperations s = _state.Sectors[i];
                if (s.Front.Fallen) continue;
                Veto(s, now);
                for (int m = 0; m < FrontOperationsState.MeasureCount; m++) Decide(s, (OperationsMeasure)m, now, tick);
            }
        }

        /// <summary>El mando cambió la postura del sector por su cuenta: la Jefatura no la toca en 24 h.</summary>
        private void Veto(SectorOperations s, long now)
        {
            if (s.Front.Posture == s.Known) return;
            s.Known = s.Front.Posture;
            s.CalmSince = -1;
            if (!_state.IsDelegated(FrontDelegation.Device))
            {
                _state.Touch();
                return;
            }

            s.VetoUntil = now + FrontOperationsState.VetoMinutes;
            _state.TotalVetoes++;
            TextComposer t = Draft().Add("VETO DEL MANDO: POSTURA ").Add(PerimeterState.Label(s.Front.Posture)).Add(" EN ").Add(s.Callsign)
                .Add(" FIJADA POR EL PUESTO DE MANDO; LA JEFATURA NO LA TOCA HASTA ");
            _state.Record(now, OperationsEntryKind.Veto, ThreatState.AddWhen(t, s.VetoUntil).Add('.').ToString());
        }

        private void Decide(SectorOperations s, OperationsMeasure m, long now, in TickContext tick)
        {
            int arg;
            if (!FrontOperationsActions.Want(_state, Context, s, m, now, out arg)) return;
            if (now < s.Next[(int)m]) return;
            OperationsProposal open = _state.OpenOf(s, m);
            bool delegated = _state.Delegates(m);
            // Sin nada que cursar ni que proponer no se compone ningún texto.
            if (!delegated && (open != null || _state.OpenCount >= FrontOperationsState.OpenCap)) return;
            // 0.0.96: el texto y el motivo se componen en los búferes del sistema; cada anotación y cada parte, en el suyo, y el
            // libro y el registro comparten su única cadena.
            TextComposer text = _text ??= new TextComposer(96), reason = _reason ??= new TextComposer(128);
            FrontOperationsActions.Want(_state, Context, s, m, now, out arg, text, reason);
            if (delegated)
            {
                string result;
                bool ok = FrontOperationsActions.Run(_state, Context, tick, s, m, arg, out result);
                s.Next[(int)m] = now + FrontOperationsActions.Cooldown(m, ok);
                if (open != null) _state.Close(open, ok ? ProposalStatus.Lapsed : ProposalStatus.Failed, now, ok ? "CUMPLIDA POR LA JEFATURA" : result);
                if (ok)
                {
                    _state.CountMeasure(m);
                    Context.Counters.Increment(CombatCounters.OperationsMeasures);
                    string line = Draft().Add("MEDIDA DE LA JEFATURA (").Add(FrontOperationsState.DelegationName((FrontDelegation)FrontOperationsState.DelegationOf(m))).Add("): ")
                        .Add(text).Add(". MOTIVO: ").Add(reason).Add('.').ToString();
                    _state.Record(now, OperationsEntryKind.Measure, line);
                    Report(LogChannel.Combat, Precedence.Routine, line);
                }
                else if (result.Length > 0)
                {
                    _state.TotalRefused++;
                    _state.Record(now, OperationsEntryKind.Refused, Draft().Add("MEDIDA NO CURSADA: ").Add(text).Add(": ").Add(result).Add('.').ToString());
                }

                return;
            }

            if (open != null || _state.OpenCount >= FrontOperationsState.OpenCap) return;
            OperationsProposal p = _state.Propose(s, m, arg, text.ToString(), reason.ToString(), now);
            Context.Counters.Increment(CombatCounters.OperationsProposals);
            string say = Draft().Add("PROPUESTA ").Add(p.Number).Add(" AL MANDO: ").Add(text).Add(". MOTIVO: ").Add(reason)
                .Add(". APROBAR O DESESTIMAR EN LA JEFATURA DE OPERACIONES.").ToString();
            _state.Record(now, OperationsEntryKind.Proposal, say);
            Report(LogChannel.Combat, m == OperationsMeasure.Evacuate || m == OperationsMeasure.DepotLift ? Precedence.Priority : Precedence.Routine, say);
        }
    }
}
