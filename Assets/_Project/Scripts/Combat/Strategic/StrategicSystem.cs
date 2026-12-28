using System;
using System.Text;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;

namespace Retaguardia.Combat.Strategic
{
    /// <summary>
    /// SECTORES SOSTENIDOS (0.0.51, Frontline, orden 27: tras la integridad, que ya ha fijado el estado de
    /// cada sector en el minuto, y antes de la recuperación), cada minuto con el enlace: cuenta las horas
    /// sostenido de cada sector (no cuentan en ROJO; vuelven a cero con la caída), fija su grado, su
    /// bonificación en vigor (grado × estado × explotación) y la atracción de infectados de su explotación,
    /// pone sus modificadores en el registro solo cuando cambian, acumula su producción y la entrega cada
    /// hora a Base Central. Da parte de la entrada en servicio, de cada grado alcanzado, de la pérdida y de
    /// la recuperación de cada bonificación, de la explotación intensiva suspendida y reanudada, y un parte
    /// diario a las 06:00.
    /// </summary>
    public sealed class StrategicSystem : SimulationSystemBase, IRestoreFinalizer
    {
        public const string SystemId = "cmb.strategic";

        private StrategicState _state;
        private PerimeterState _perimeter;
        private EconomyState _economy;
        private readonly StringBuilder _text = new StringBuilder(256);

        public override string Id => SystemId;

        public override string DisplayName => "SECTORES SOSTENIDOS";

        public override SimulationPhase Phase => SimulationPhase.Frontline;

        public override int Order => 27;

        protected override string Callsign => StrategicState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<StrategicState>();
            _perimeter = _state.Perimeter;
            Context.Services.TryGet(out _economy);
        }

        /// <summary>Las fuentes de modificadores y la atracción no se guardan: se reponen con lo restaurado.</summary>
        public void OnRestoreCompleted(RestoreContext context)
        {
            if (!_state.Active) return;
            for (int i = 0; i < _state.Sectors.Count; i++) _state.Apply(_state.Sectors[i]);
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!_state.Configured || !_perimeter.Active) return;
            long now = ThreatState.MinuteOf(tick.CampaignTime);
            _state.Now = now;
            if (!_state.Active)
            {
                Activate(now);
                return;
            }

            for (int i = 0; i < _state.Sectors.Count; i++) Advance(_state.Sectors[i], now);
            if (now % 60 == 0)
            {
                Deliver();
                _state.Hourly(now / 60);
            }

            if (now % 1440 == StrategicState.ReportHour * 60) Daily(now);
            _state.Touch();
        }

        // ---------------------------------------------------------------- Enlace

        /// <summary>Al enlazar, los sectores en nuestras manos llevan ya las horas de crédito sostenidos.</summary>
        private void Activate(long now)
        {
            _state.Active = true;
            for (int i = 0; i < _state.Sectors.Count; i++)
            {
                SectorHold h = _state.Sectors[i];
                h.Held = !h.Front.Fallen;
                h.HeldMinutes = h.Held ? StrategicState.InitialHeldHours * 60 : 0;
                h.HeldSince = now - (long)h.HeldMinutes;
                _state.Measure(h);
                _state.Apply(h);
            }

            _perimeter.Evaluate();
            HoldGradeDefinition established = _state.Def(HoldGrade.Established), consolidated = _state.Def(HoldGrade.Consolidated);
            _text.Clear();
            _text.Append("SECTORES SOSTENIDOS EN SERVICIO: CADA SECTOR EN NUESTRAS MANOS DA SU BONIFICACIÓN A LA RETAGUARDIA SEGÚN LAS HORAS SOSTENIDO");
            if (established != null && consolidated != null)
            {
                _text.Append(" (").Append(established.Name).Append(" DESDE ").Append(StrategicState.Hours(established.Hours)).Append(", ")
                    .Append(consolidated.Name).Append(" DESDE ").Append(StrategicState.Hours(consolidated.Hours)).Append(')');
            }

            _text.Append(" Y SU ESTADO; LA CAÍDA LA PIERDE. ").Append(_state.FrontText()).Append('.');
            Report(LogChannel.Combat, Precedence.Routine, _text.ToString());
            _state.Touch();
        }

        // ---------------------------------------------------------------- Minuto

        private void Advance(SectorHold h, long now)
        {
            FrontSector s = h.Front;
            if (s.Fallen && h.Held) Lose(h, now);
            else if (!s.Fallen && !h.Held) Regain(h, now);
            if (!s.Fallen && s.Status != SectorStatus.Red) h.HeldMinutes += 1;
            HoldGrade grade = h.Grade;
            ExploitationLevel effective = h.Effective;
            bool changed = _state.Measure(h);
            if (h.Held && h.Grade > grade) Promoted(h);
            if (h.Held && effective != h.Effective && h.Exploitation != ExploitationLevel.Normal) Suspension(h, effective);
            if (changed)
            {
                _state.Apply(h);
                _perimeter.Evaluate();
            }

            h.FactorMinutes += h.Factor;
            if (h.Factor <= 0) return;
            for (int k = 0; k < h.Pending.Length; k++) h.Pending[k] += _state.OutputPerHour(h, k) / 60.0;
        }

        private void Lose(SectorHold h, long now)
        {
            HoldGradeDefinition was = _state.Def(h.Grade);
            double hours = h.HeldHours;
            h.Held = false;
            h.HeldMinutes = 0;
            h.Losses++;
            h.LostAt = now;
            _state.TotalLosses++;
            double lost = 0;
            for (int k = 0; k < h.Pending.Length; k++)
            {
                lost += h.Pending[k];
                h.Pending[k] = 0;
            }

            _text.Clear();
            _text.Append(h.Callsign).Append(" CAÍDO: SE PIERDE LA BONIFICACIÓN DEL SECTOR (").Append(h.Sector.BonusText).Append(')');
            if (was != null) _text.Append(" TRAS ").Append(StrategicState.Hours(hours)).Append(" SOSTENIDO EN GRADO ").Append(was.Name);
            if (lost >= 1) _text.Append("; SE PIERDE LA PRODUCCIÓN PENDIENTE DE ENTREGA");
            _text.Append(". AL RECUPERARLO VOLVERÁ EN GRADO INICIAL.");
            string text = _text.ToString();
            _state.Record(HoldRecordKind.Lost, h, ThreatState.When(now), text);
            Report(LogChannel.Combat, Precedence.Priority, text);
        }

        private void Regain(SectorHold h, long now)
        {
            h.Held = true;
            h.HeldMinutes = 0;
            h.HeldSince = now;
            h.Regains++;
            _state.TotalRegains++;
            HoldGradeDefinition initial = _state.Def(HoldGrade.Initial);
            _text.Clear();
            _text.Append(h.Callsign).Append(" DE NUEVO EN NUESTRAS MANOS: SE RECUPERA LA BONIFICACIÓN DEL SECTOR EN GRADO ").Append(initial != null ? initial.Name : "INICIAL");
            HoldGradeDefinition next = _state.Def(HoldGrade.Established);
            if (next != null) _text.Append("; ").Append(next.Name).Append(" EN ").Append(StrategicState.Hours(next.Hours)).Append(" SIN CAER");
            _text.Append('.');
            string text = _text.ToString();
            _state.Record(HoldRecordKind.Regained, h, ThreatState.When(now), text);
            Report(LogChannel.Combat, Precedence.Routine, text);
        }

        private void Promoted(SectorHold h)
        {
            HoldGradeDefinition d = _state.Def(h.Grade);
            if (d == null) return;
            _state.TotalGrades++;
            _text.Clear();
            _text.Append(h.Callsign).Append(' ').Append(d.Name).Append(": ").Append(StrategicState.Hours(h.HeldHours)).Append(" SOSTENIDO; BONIFICACIÓN DEL SECTOR AL ")
                .Append(StrategicState.Percent(h.Factor));
            if (h.Sector.HeldOutput.Count > 0) _text.Append(" (").Append(_state.OutputText(h, h.Factor)).Append(')');
            _text.Append('.');
            string text = _text.ToString();
            _state.Record(HoldRecordKind.Grade, h, ThreatState.When(_state.Now), text);
            Report(LogChannel.Combat, (Precedence)Math.Max(0, Math.Min(3, d.Precedence)), text);
        }

        private void Suspension(SectorHold h, ExploitationLevel was)
        {
            ExploitationDefinition ordered = _state.Def(h.Exploitation);
            if (ordered == null) return;
            bool suspended = h.Effective != h.Exploitation;
            _text.Clear();
            if (suspended)
            {
                SectorStatusDefinition status = _state.Catalog.StatusOf(h.Front.Status);
                _text.Append(h.Callsign).Append(" EN ").Append(status != null ? status.Name : h.Front.Status.ToString()).Append(": EXPLOTACIÓN ").Append(ordered.Name)
                    .Append(" SUSPENDIDA; RIGE LA ORDINARIA HASTA QUE EL SECTOR SE RECUPERE.");
            }
            else
            {
                _text.Append(h.Callsign).Append(": SE REANUDA LA EXPLOTACIÓN ").Append(ordered.Name).Append("; BONIFICACIÓN AL ").Append(StrategicState.Percent(h.Factor)).Append('.');
            }

            string text = _text.ToString();
            _state.Record(HoldRecordKind.Suspended, h, ThreatState.When(_state.Now), text);
            Report(LogChannel.Combat, suspended ? Precedence.Priority : Precedence.Routine, text);
        }

        // ---------------------------------------------------------------- Entregas

        /// <summary>Cada hora, la producción entera acumulada de cada sector pasa a Base Central.</summary>
        private void Deliver()
        {
            Stockpile base0 = _economy != null ? _economy.Base : null;
            for (int i = 0; i < _state.Sectors.Count; i++)
            {
                SectorHold h = _state.Sectors[i];
                for (int k = 0; k < h.Pending.Length; k++)
                {
                    double whole = Math.Floor(h.Pending[k] + 1e-9);
                    if (whole < 1) continue;
                    h.Pending[k] = Math.Max(0, h.Pending[k] - whole);
                    ItemId item = h.Sector.HeldOutput[k].Item;
                    double accepted = base0 != null ? base0.Add(item, whole) : 0;
                    h.Delivered[k] += accepted;
                    h.Day[k] += accepted;
                    h.Wasted[k] += whole - accepted;
                }
            }
        }

        // ---------------------------------------------------------------- Parte diario

        private void Daily(long now)
        {
            _text.Clear();
            _text.Append("PARTE DIARIO DE SECTORES SOSTENIDOS: ").Append(_state.FrontText()).Append(". BONIFICACIÓN MEDIA ").Append(StrategicState.Percent(_state.MeanFactor()));
            bool any = false;
            for (int i = 0; i < _state.Sectors.Count; i++)
            {
                SectorHold h = _state.Sectors[i];
                for (int k = 0; k < h.Day.Length; k++)
                {
                    if (h.Day[k] <= 0 && h.Wasted[k] <= 0) continue;
                    ItemDefinition d = _state.Catalog.Items[h.Sector.HeldOutput[k].Item];
                    _text.Append(any ? ", " : ". EN 24 H: ").Append(StrategicState.Amount(h.Day[k])).Append(' ').Append(StrategicState.Unit(d)).Append(" DE ").Append(d.Name)
                        .Append(" DE ").Append(h.Callsign).Append(" A BASE CENTRAL");
                    any = true;
                    h.Day[k] = 0;
                }
            }

            int saved = _state.Saved - _state.SavedMark;
            if (saved > 0) _text.Append(". ").Append(saved).Append(saved == 1 ? " BAJA SALVADA" : " BAJAS SALVADAS").Append(" POR LA ATENCIÓN SANITARIA");
            _state.SavedMark = _state.Saved;
            _text.Append('.');
            Report(LogChannel.Combat, Precedence.Routine, _text.ToString());
        }
    }
}
