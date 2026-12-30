using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Progression.Incidents
{
    /// <summary>
    /// CENTRO DE OPERACIONES TÁCTICAS (0.0.66, Environment, orden 85: tras el Gabinete del Mando). Cada minuto de campaña:
    /// <list type="bullet">
    /// <item>Al arrancar da parte de constitución con las horas de calma y la media entre incidentes.</item>
    /// <item>Retira los efectos de cada incidente que cumplen su hora.</item>
    /// <item>Avisa de cada incidente al que le quedan 30 minutos de plazo y aplica la opción sin orden del mando a cada
    /// uno que lo cumple.</item>
    /// <item>A cada hora en punto, pasada la calma y la separación mínima y con plaza entre los abiertos, tira la apertura
    /// de un incidente (1/media) y sortea la clase por peso entre las posibles; da parte inmediato con sus opciones.</item>
    /// </list>
    /// El mando resuelve los incidentes con <see cref="ResolveIncidentCommand"/>.
    /// </summary>
    public sealed class IncidentSystem : SimulationSystemBase, IRestoreFinalizer
    {
        public const string SystemId = "prog.incidents";

        public const string OpenedCounter = "prog.inc.opened";

        public const string OrderedCounter = "prog.inc.ordered";

        public const string DefaultedCounter = "prog.inc.defaulted";

        public const string FailedCounter = "prog.inc.failed";

        private IncidentState _state;

        public override string Id => SystemId;

        public override string DisplayName => IncidentState.Callsign;

        public override SimulationPhase Phase => SimulationPhase.Environment;

        public override int Order => 85;

        protected override string Callsign => IncidentState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<IncidentState>();
            _state.Suspended = !Context.Config.RandomIncidents;
        }

        public void OnRestoreCompleted(RestoreContext context)
        {
            if (_state != null && _state.Configured) _state.ApplyAll();
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!_state.Configured) return;
            long now = tick.CampaignTime.TotalSeconds / 60;
            if (now == _state.Now) return;
            _state.Now = now;
            if (!_state.Started) Start(now);
            Expire(now);
            Deadlines(now);
            if (now % 60 == 0) Roll(now);
        }

        private void Start(long now)
        {
            _state.Started = true;
            _state.FirstMinute = now;
            IncidentDefinition b = _state.Board;
            if (_state.Suspended)
            {
                Report(LogChannel.Command, Precedence.Routine, IncidentState.Callsign + " EN SERVICIO: INCIDENTES ALEATORIOS SUSPENDIDOS POR LA CONFIGURACIÓN DE LA CAMPAÑA.");
                _state.Touch();
                return;
            }

            Report(LogChannel.Command, Precedence.Routine, IncidentState.Callsign + " EN SERVICIO: " + _state.Records.Count + " CLASES DE INCIDENTE EN EL CATÁLOGO. "
                + "SIN INCIDENTES HASTA " + IncidentState.When(_state.QuietUntil) + "; MEDIA DE " + b.Mean.ToString("0.#", CultureInfo.InvariantCulture)
                + " H ENTRE INCIDENTES, SEPARACIÓN MÍNIMA " + b.Gap + " H, HASTA " + b.MaxOpen + " ABIERTOS A LA VEZ.");
            _state.Touch();
        }

        private void Expire(long now)
        {
            for (int i = _state.Effects.Count - 1; i >= 0; i--)
            {
                IncidentEffect e = _state.Effects[i];
                if (now < e.Until) continue;
                _state.Expire(e);
                Report(LogChannel.Command, Precedence.Routine, "INCIDENTE " + e.Code + ": FIN DE LOS EFECTOS (" + e.Outcome.Legend + ").");
            }
        }

        private void Deadlines(long now)
        {
            for (int i = _state.Open.Count - 1; i >= 0; i--)
            {
                OpenIncident inc = _state.Open[i];
                if (now >= inc.Deadline)
                {
                    IncidentClosure c = _state.Resolve(inc, inc.Definition.Default, now, Context.GetRandomStream(IncidentState.OutcomeStream), false);
                    Context.Counters.Increment(DefaultedCounter);
                    if (!c.Success) Context.Counters.Increment(FailedCounter);
                    Report(LogChannel.Command, Precedence.Priority, c.Text);
                    continue;
                }

                if (!inc.Reminded && inc.Deadline - now <= IncidentState.ReminderMinutes)
                {
                    _state.Remind(inc);
                    Report(LogChannel.Command, Precedence.Priority, "INCIDENTE " + inc.Code + " SIN ORDEN DEL MANDO: QUEDAN " + IncidentState.Span(inc.Deadline - now)
                        + ". AL VENCER EL PLAZO: " + inc.Definition.Options[inc.Definition.Default].Label + ".");
                }
            }
        }

        private void Roll(long now)
        {
            IncidentDefinition b = _state.Board;
            if (_state.Suspended || now < _state.QuietUntil) return;
            if (_state.Open.Count >= b.MaxOpen) return;
            if (_state.LastOpened >= 0 && now - _state.LastOpened < b.Gap * 60L) return;
            DeterministicRandom rng = Context.GetRandomStream(IncidentState.OnsetStream);
            if (!rng.Chance(1.0 / b.Mean)) return;
            var pool = new List<IncidentDefinition>();
            int total = 0;
            for (int i = 0; i < _state.Records.Count; i++)
            {
                IncidentDefinition d = _state.Records[i].Definition;
                if (!_state.Eligible(d, now)) continue;
                pool.Add(d);
                total += d.Weight;
            }

            if (total <= 0) return;
            int pick = rng.NextInt(total);
            IncidentDefinition chosen = pool[pool.Count - 1];
            for (int i = 0; i < pool.Count; i++)
            {
                if (pick < pool[i].Weight)
                {
                    chosen = pool[i];
                    break;
                }

                pick -= pool[i].Weight;
            }

            OpenIncident inc = _state.OpenNew(chosen, now);
            Context.Counters.Increment(OpenedCounter);
            Report(LogChannel.Command, Precedence.Immediate, OnsetText(_state, inc));
        }

        /// <summary>Parte de apertura: el parte del puesto, el plazo y las opciones con su coste y su riesgo.</summary>
        public static string OnsetText(IncidentState s, OpenIncident inc)
        {
            IncidentDefinition d = inc.Definition;
            var sb = new System.Text.StringBuilder();
            sb.Append("INCIDENTE ").Append(inc.Title).Append(". ").Append(d.Report).Append(" PLAZO PARA LA ORDEN DEL MANDO: ").Append(IncidentState.Span(d.Deadline))
                .Append(", HASTA ").Append(IncidentState.When(inc.Deadline)).Append(". OPCIONES:");
            for (int i = 0; i < d.Options.Count; i++)
            {
                IncidentOption o = d.Options[i];
                sb.Append(' ').Append(i + 1).Append(") ").Append(o.Label);
                if (!o.Cost.IsEmpty) sb.Append(", ").Append(s.Describe(o.Cost));
                if (o.Risky) sb.Append(", ÉXITO ").Append(IncidentState.Percent(o.Chance));
                if (i == d.Default) sb.Append(", SIN ORDEN");
                sb.Append(i == d.Options.Count - 1 ? "." : ";");
            }

            return sb.ToString();
        }
    }
}
