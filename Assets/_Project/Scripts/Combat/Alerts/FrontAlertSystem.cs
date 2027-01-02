using System;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Endurance;
using Retaguardia.Combat.FireSupport;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Combat.Alerts
{
    /// <summary>
    /// Oficial de guardia (0.0.53, Frontline, orden 36: tras el tiempo de combate, con el estado del minuto
    /// ya resuelto). Cada minuto mide en cada sector las cinco magnitudes de alerta, abre, agrava, remite y
    /// cierra las alertas según las reglas del catálogo, eleva las que siguen sin acuse de recibo y repite
    /// las que lo piden. A las 0600 da el parte diario de alertas. Solo compone texto cuando da un parte.
    /// </summary>
    public sealed class FrontAlertSystem : SimulationSystemBase
    {
        public const string SystemId = "cmb.alerts";

        private FrontAlertState _state;
        private PerimeterState _perimeter;
        private EnduranceState _endurance;
        private SectorIntegrityState _integrity;
        private ThreatState _threat;
        private FireSupportState _fires;
        private Evacuation.EvacuationState _evacuation;
        private readonly StringBuilder _text = new StringBuilder(256);

        public override string Id => SystemId;

        public override string DisplayName => "OFICIAL DE GUARDIA";

        public override SimulationPhase Phase => SimulationPhase.Frontline;

        public override int Order => 36;

        protected override string Callsign => FrontAlertState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<FrontAlertState>();
            _perimeter = _state.Perimeter;
            Context.Services.TryGet(out _endurance);
            Context.Services.TryGet(out _integrity);
            Context.Services.TryGet(out _threat);
            Context.Services.TryGet(out _fires);
            Context.Services.TryGet(out _evacuation);
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!_state.Configured || !_perimeter.Active) return;
            long now = ThreatState.MinuteOf(tick.CampaignTime);
            _state.Now = now;
            if (!_state.Active)
            {
                _state.Active = true;
                Report(LogChannel.Combat, Precedence.Routine, "OFICIAL DE GUARDIA EN SERVICIO: VIGILANCIA DE ALERTAS EN LOS " + _perimeter.Sectors.Count
                    + " SECTORES (TIEMPO DE COMBATE, ESTADO, AMENAZA, MUNICIÓN Y FATIGA DE ESCUADRAS). TODA ALERTA EXIGE ACUSE DE RECIBO DEL PUESTO DE MANDO.");
            }

            for (int i = 0; i < _perimeter.Sectors.Count; i++)
            {
                FrontSector s = _perimeter.Sectors[i];
                for (int k = 0; k < FrontAlertState.KindCount; k++) Watch(s, (AlertKind)k, tick.DayPhase, now);
            }

            if (now % 1440 == FrontAlertState.ReportHour * 60) Daily();
        }

        private void Watch(FrontSector s, AlertKind kind, DayPhase phase, long now)
        {
            int value = Measure(s, kind, phase);
            AlertRuleDefinition rule = _state.RuleFor(kind, value);
            FrontAlert a = _state.Of(s, kind);
            if (a == null)
            {
                if (rule == null) return;
                a = _state.Open(s, kind, rule, now);
                Context.Counters.Increment(CombatCounters.AlertsRaised);
                if (a.Precedence == Precedence.Flash) Context.Counters.Increment(CombatCounters.AlertsFlash);
                a.Value = value;
                a.Detail = Detail(s, kind, phase);
                Call(a, a.Precedence, "ALERTA " + a.Number + " · " + a.Title + ": " + a.Detail + Ack(a, s, now));
                return;
            }

            a.Value = value;
            // Un sector perdido solo lleva su alerta de estado: las demás se cierran con él.
            if (s.Fallen && kind != AlertKind.Integrity)
            {
                Close(a, now, "SECTOR PERDIDO");
                return;
            }

            if (rule != null && rule.Threshold > a.Rule.Threshold)
            {
                bool belowFlash = a.Precedence < Precedence.Flash;
                _state.Worsen(a, rule, now);
                if (belowFlash && a.Precedence == Precedence.Flash) Context.Counters.Increment(CombatCounters.AlertsFlash);
                a.Detail = Detail(s, kind, phase);
                Call(a, a.Precedence, "ALERTA " + a.Number + " AGRAVADA · " + a.Title + ": " + a.Detail + Ack(a, s, now));
                return;
            }

            if (rule == null || rule.Threshold < a.Rule.Threshold)
            {
                if (a.EaseSince < 0) a.EaseSince = now;
                if (now - a.EaseSince >= a.Rule.HoldMinutes)
                {
                    if (rule == null)
                    {
                        Close(a, now, Detail(s, kind, phase));
                        return;
                    }

                    a.Rule = rule;
                    a.Precedence = rule.Precedence;
                    a.PrecedenceSince = now;
                    a.EaseSince = -1;
                    a.Detail = Detail(s, kind, phase);
                    Report(LogChannel.Combat, Precedence.Routine, "ALERTA " + a.Number + " REMITE · " + a.Title + ": " + a.Detail + ".");
                    return;
                }
            }
            else
            {
                a.EaseSince = -1;
            }

            if (a.Acknowledged) return;
            if (a.Rule.EscalateMinutes > 0 && a.Precedence < Precedence.Flash && now - a.PrecedenceSince >= a.Rule.EscalateMinutes)
            {
                long waited = now - a.LastCall;
                _state.Escalate(a, now);
                if (a.Precedence == Precedence.Flash) Context.Counters.Increment(CombatCounters.AlertsFlash);
                a.Detail = Detail(s, kind, phase);
                Call(a, a.Precedence, "ALERTA " + a.Number + " SIN ACUSE DE RECIBO EN " + FrontAlertState.Minutes(waited) + " · " + a.Title + ": " + a.Detail
                    + ". ELEVADA A " + a.Precedence.ToLabel() + ".");
                return;
            }

            long due = FrontAlertState.RepeatDue(a);
            if (due >= 0 && now >= due)
            {
                _state.Repeat(a, now);
                a.Detail = Detail(s, kind, phase);
                Call(a, a.Precedence, "REPETICIÓN ALERTA " + a.Number + " · " + a.Title + ": " + a.Detail + ". SIN ACUSE DESDE HACE " + FrontAlertState.Minutes(now - a.PrecedenceSince) + ".");
            }
        }

        private void Close(FrontAlert a, long now, string detail)
        {
            a.Detail = detail;
            string text = "ALERTA " + a.Number + " CERRADA · " + a.Title + ": " + detail + ". ABIERTA " + FrontAlertState.Minutes(now - a.RaisedAt) + ".";
            _state.Close(a, now, text);
            Report(LogChannel.Combat, Precedence.Routine, text);
        }

        private void Call(FrontAlert a, Precedence p, string message) => Report(LogChannel.Combat, p, message);

        /// <summary>
        /// Cierre del parte de alta o agravamiento: un sector cedido tras su evacuación (0.0.54) lo cedió el
        /// propio puesto de mando, que no tiene que acusar su pérdida; cualquier otra alerta exige acuse.
        /// </summary>
        private string Ack(FrontAlert a, FrontSector s, long now)
        {
            if (a.Kind != AlertKind.Integrity || !s.Fallen || _evacuation == null || !_evacuation.IsCeded(s)) return ". ACUSE DE RECIBO REQUERIDO.";
            _state.Standing(a, now);
            return ". ACUSE AUTOMÁTICO: CESIÓN ORDENADA POR EL PUESTO DE MANDO.";
        }

        /// <summary>Valor de la magnitud en el sector (sin texto ni asignaciones).</summary>
        private int Measure(FrontSector s, AlertKind kind, DayPhase phase)
        {
            switch (kind)
            {
                case AlertKind.Endurance:
                {
                    // Durante el asentamiento tras el enlace el nivel aún no es fiable: no da alerta. Con el
                    // depósito en evacuación (0.0.54) el tiempo baja por orden del mando: tampoco.
                    if (s.Fallen || _endurance == null || !_endurance.EnduranceActive) return 0;
                    if (_evacuation != null && _evacuation.IsLiftingDepot(s.Sector)) return 0;
                    SectorEndurance e = _endurance.Find(s.Sector.Id);
                    return e != null && e.Tracked ? (int)e.Level : 0;
                }

                case AlertKind.Integrity:
                {
                    if (s.Fallen) return (int)SectorStatus.Fallen;
                    SectorIntegrity si = _integrity != null && _integrity.Active ? _integrity.Of(s) : null;
                    return si != null ? (int)si.Status : (int)s.Status;
                }

                case AlertKind.Threat:
                    if (s.Fallen || _threat == null) return 0;
                    return (int)_threat.BandOf(s, ContactsPerHour(s, phase));
                case AlertKind.DrySquads:
                {
                    if (s.Fallen) return 0;
                    int n = 0;
                    for (int i = 0; i < s.Squads.Count; i++)
                    {
                        Squad q = s.Squads[i];
                        if (q.Status == SquadStatus.Posted && q.Ammo == AmmoStatus.Dry) n++;
                    }

                    return n;
                }

                case AlertKind.ExhaustedSquads:
                {
                    if (s.Fallen) return 0;
                    int n = 0;
                    for (int i = 0; i < s.Squads.Count; i++)
                    {
                        Squad q = s.Squads[i];
                        if (OnLine(q) && q.FatigueLevel >= FatigueLevel.Exhausted) n++;
                    }

                    return n;
                }

                default:
                    return 0;
            }
        }

        /// <summary>Escuadra en la línea o camino de ella (no la que se repliega ni la que descansa).</summary>
        private static bool OnLine(Squad q) => q.Status == SquadStatus.Posted || q.Status == SquadStatus.Moving || q.Status == SquadStatus.Assaulting;

        private double ContactsPerHour(FrontSector s, DayPhase phase)
            => _threat.ContactsPerHour(s, phase, _fires != null && _fires.Active ? _fires.ContactFactor(s) : 1);

        /// <summary>Lectura de la magnitud para el parte.</summary>
        private string Detail(FrontSector s, AlertKind kind, DayPhase phase)
        {
            _text.Clear();
            switch (kind)
            {
                case AlertKind.Endurance:
                {
                    SectorEndurance e = _endurance != null ? _endurance.Find(s.Sector.Id) : null;
                    if (e == null || !e.Tracked || s.Fallen)
                    {
                        _text.Append("SIN SEGUIMIENTO DEL TIEMPO DE COMBATE");
                        break;
                    }

                    _text.Append("TRC ").Append(double.IsNaN(e.Hours) ? "SIN DATO" : EnduranceState.Duration(e.Hours)).Append(' ').Append(_endurance.Label(e.Level));
                    if (e.Limiting != null) _text.Append(" · LIMITA ").Append(EnduranceState.CaliberText(e.Limiting.Definition));
                    break;
                }

                case AlertKind.Integrity:
                {
                    if (s.Fallen)
                    {
                        _text.Append(_evacuation != null && _evacuation.IsCeded(s) ? "SECTOR CEDIDO TRAS SU EVACUACIÓN" : "GUARNICIÓN PERDIDA").Append(" · FLANCOS DE LOS VECINOS EXPUESTOS");
                        break;
                    }

                    SectorIntegrity si = _integrity != null ? _integrity.Of(s) : null;
                    if (si == null)
                    {
                        _text.Append("SOLIDEZ ").Append(Math.Round(s.Solidity * 100).ToString("0", CultureInfo.InvariantCulture)).Append(" %");
                        break;
                    }

                    _text.Append(_integrity.Label(si.Status)).Append(" · INTEGRIDAD ").Append(SectorIntegrityState.IndexPercent(si.Index));
                    break;
                }

                case AlertKind.Threat:
                    if (_threat != null && _threat.HordeOn(s)) _text.Append("HORDA ANUNCIADA SOBRE EL SECTOR · ");
                    else if (_threat != null && _threat.PeakOn(s)) _text.Append("PICO DE ACTIVIDAD · ");
                    _text.Append(_threat != null ? ContactsPerHour(s, phase).ToString("0.00", CultureInfo.InvariantCulture) : "0.00").Append(" CONTACTOS/H PREVISTOS");
                    break;
                case AlertKind.DrySquads:
                case AlertKind.ExhaustedSquads:
                {
                    bool dry = kind == AlertKind.DrySquads;
                    int n = 0;
                    var names = new StringBuilder();
                    for (int i = 0; i < s.Squads.Count; i++)
                    {
                        Squad q = s.Squads[i];
                        bool hit = dry ? q.Status == SquadStatus.Posted && q.Ammo == AmmoStatus.Dry : OnLine(q) && q.FatigueLevel >= FatigueLevel.Exhausted;
                        if (!hit) continue;
                        names.Append(n > 0 ? ", " : string.Empty).Append(q.Callsign);
                        n++;
                    }

                    if (n == 0) _text.Append(dry ? "TODAS LAS ESCUADRAS CON MUNICIÓN" : "SIN ESCUADRAS AGOTADAS");
                    else _text.Append(n).Append(dry ? (n == 1 ? " ESCUADRA SIN MUNICIÓN: " : " ESCUADRAS SIN MUNICIÓN: ") : (n == 1 ? " ESCUADRA AGOTADA: " : " ESCUADRAS AGOTADAS: ")).Append(names);
                    break;
                }
            }

            return _text.ToString();
        }

        private void Daily()
        {
            _text.Clear();
            _text.Append("PARTE DIARIO DE ALERTAS: ").Append(_state.DayRaised).Append(_state.DayRaised == 1 ? " ALERTA" : " ALERTAS").Append(" EN 24 H");
            int[] day = _state.DayBy;
            if (_state.DayRaised > 0)
            {
                _text.Append(" (");
                bool first = true;
                for (int p = (int)Precedence.Flash; p >= (int)Precedence.Priority; p--)
                {
                    if (day[p] == 0) continue;
                    _text.Append(first ? string.Empty : ", ").Append(FrontAlertState.Prosign((Precedence)p)).Append(' ').Append(day[p]);
                    first = false;
                }

                _text.Append(')');
            }

            if (_state.DayEscalated > 0) _text.Append(" · ").Append(_state.DayEscalated).Append(_state.DayEscalated == 1 ? " ELEVADA" : " ELEVADAS").Append(" POR FALTA DE ACUSE");
            if (_state.DayAcknowledged > 0)
            {
                _text.Append(" · ACUSE MEDIO ").Append(FrontAlertState.Minutes((long)Math.Round((double)_state.DayAckMinutes / _state.DayAcknowledged)));
            }

            _text.Append(" · ").Append(_state.SitrepClause()).Append('.');
            Report(LogChannel.Combat, Precedence.Routine, _text.ToString());
            _state.ResetDay();
        }
    }
}
