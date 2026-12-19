using System.Globalization;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Events;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;

namespace Retaguardia.Simulation.Calendar
{
    /// <summary>
    /// Calendario de campaña. Detecta el cambio de jornada y las transiciones del ciclo
    /// diario (amanecer, día, crepúsculo, noche), las notifica por radio y mantiene el
    /// cómputo de jornadas y noches cumplidas. Es la referencia horaria para los módulos
    /// posteriores (riesgo en ruta nocturno, hordas nocturnas, partes diarios).
    /// </summary>
    public sealed class CampaignCalendarSystem : SimulationSystemBase, IStateHashContributor, ISaveParticipant
    {
        public const string SystemId = "sim.calendar";

        public const string CounterDays = "cal.days";
        public const string CounterNights = "cal.nights";

        private DayPhase _phase;
        private int _day;
        private int _daysCompleted;
        private int _nightsEndured;
        private long _lastTransitionTick;

        public override string Id => SystemId;

        public override string DisplayName => "CALENDARIO DE CAMPAÑA";

        public override SimulationPhase Phase => SimulationPhase.Environment;

        protected override string Callsign => Callsigns.Operations;

        /// <summary>Fase del día vigente al cierre del último ciclo.</summary>
        public DayPhase CurrentPhase => _phase;

        /// <summary>Día de campaña vigente (D+n).</summary>
        public int CurrentDay => _day;

        /// <summary>Jornadas completas cerradas desde el inicio de operaciones.</summary>
        public int DaysCompleted => _daysCompleted;

        /// <summary>Noches completas resistidas (de crepúsculo a amanecer).</summary>
        public int NightsEndured => _nightsEndured;

        /// <summary>Ciclo de la última transición de fase.</summary>
        public long LastTransitionTick => _lastTransitionTick;

        public bool IsLowVisibility => _phase.IsLowVisibility();

        protected override void OnInitialize()
        {
            CampaignTime now = Context.Clock.CurrentTime;
            _phase = Context.Calendar.PhaseAt(now);
            _day = now.Day;
            _lastTransitionTick = Context.Clock.CurrentTick;
        }

        public override void Tick(in TickContext tick)
        {
            int day = tick.CampaignTime.Day;
            if (day != _day)
            {
                Context.Counters.Add(CounterDays, day - _day);
                _daysCompleted += day - _day;
                _day = day;
                Report(LogChannel.Command, Precedence.Routine, string.Format(CultureInfo.InvariantCulture,
                    "D+{0}. CIERRE DE JORNADA {1}. INICIO DE JORNADA OPERATIVA {0}", day, day - 1));
            }

            DayPhase phase = tick.DayPhase;
            if (phase == _phase)
            {
                return;
            }

            DayPhase previous = _phase;
            _phase = phase;
            _lastTransitionTick = tick.Tick;

            if (previous == DayPhase.Night && phase == DayPhase.Dawn)
            {
                _nightsEndured++;
                Context.Counters.Increment(CounterNights);
            }

            ReportTransition(phase);
            Context.Events.Publish(new DayPhaseChanged(phase, day));
        }

        public string SaveKey => Id;

        public JsonObject CaptureState()
        {
            return new JsonObject()
                .Set("phase", (int)_phase)
                .Set("day", _day)
                .Set("daysCompleted", _daysCompleted)
                .Set("nightsEndured", _nightsEndured)
                .Set("lastTransitionTick", _lastTransitionTick);
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            int phase = state.GetInt("phase");
            _phase = System.Enum.IsDefined(typeof(DayPhase), phase) ? (DayPhase)phase : Context.Calendar.PhaseAt(Context.Clock.CurrentTime);
            _day = state.GetInt("day");
            _daysCompleted = state.GetInt("daysCompleted");
            _nightsEndured = state.GetInt("nightsEndured");
            _lastTransitionTick = state.GetLong("lastTransitionTick");
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add((int)_phase).Add(_day).Add(_daysCompleted).Add(_nightsEndured).Add(_lastTransitionTick);
        }

        private void ReportTransition(DayPhase phase)
        {
            switch (phase)
            {
                case DayPhase.Dawn:
                    Report(LogChannel.Command, Precedence.Routine, string.Format(CultureInfo.InvariantCulture,
                        "AMANECER. VISIBILIDAD EN RECUPERACIÓN. NOCHES RESISTIDAS: {0}", _nightsEndured));
                    break;
                case DayPhase.Day:
                    Report(LogChannel.Command, Precedence.Routine, "CONDICIONES DIURNAS ESTABLECIDAS. VENTANA LOGÍSTICA ABIERTA");
                    break;
                case DayPhase.Dusk:
                    Report(LogChannel.Command, Precedence.Routine, "CREPÚSCULO. VISIBILIDAD EN DESCENSO. PREPARAR RELEVO NOCTURNO");
                    break;
                case DayPhase.Night:
                    Report(LogChannel.Command, Precedence.Priority, "NOCHE CERRADA. ACTIVIDAD HOSTIL ESPERADA AL ALZA. RIESGO ELEVADO EN RUTAS");
                    break;
            }
        }
    }
}
