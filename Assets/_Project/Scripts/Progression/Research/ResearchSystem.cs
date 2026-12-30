using System.Collections.Generic;
using System.Text;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Economy.Personnel;

namespace Retaguardia.Progression.Research
{
    /// <summary>
    /// SECCIÓN TÉCNICA DE INVESTIGACIÓN (0.0.59, Environment, orden 60: tras el personal de retaguardia, que
    /// ya ha fijado su moral en el minuto). Cada minuto de campaña:
    /// <list type="bullet">
    /// <item>Al arrancar da parte de constitución con sus analistas, su ritmo y los expedientes que ya se
    /// pueden abrir.</item>
    /// <item>A cada hora en punto dedica a la cola las horas de estudio de la hora; el expediente que se
    /// completa se cierra, pone en vigor sus medidas y da sus conclusiones por radio, y las horas que sobran
    /// pasan al siguiente. Después avisa de cada expediente que reúne sus pruebas y sus requisitos.</item>
    /// <item>A la hora del parte da el parte diario de la sección.</item>
    /// </list>
    /// </summary>
    public sealed class ResearchSystem : SimulationSystemBase
    {
        public const string SystemId = "prog.research";

        public const string ClosedCounter = "prog.research.closed";

        public const string StudiedCounter = "prog.research.hours";

        private ResearchState _state;
        private readonly List<ResearchFile> _closed = new List<ResearchFile>();

        public override string Id => SystemId;

        public override string DisplayName => "SECCIÓN TÉCNICA DE INVESTIGACIÓN";

        public override SimulationPhase Phase => SimulationPhase.Environment;

        public override int Order => 60;

        protected override string Callsign => ResearchState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<ResearchState>();
            RearPersonnelState rear;
            if (Context.Services.TryGet(out rear) && rear.Configured) _state.Rear = rear;
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!_state.Configured) return;
            long now = tick.CampaignTime.TotalSeconds / 60;
            if (now == _state.Now) return;
            _state.Now = now;
            if (!_state.Started)
            {
                Start(now);
                return;
            }

            if (now % 60 == 0) Hourly(now);
            if (now % 1440 == _state.Office.ReportMinute) Daily(now);
        }

        private void Start(long now)
        {
            _state.Started = true;
            var open = new StringBuilder();
            for (int i = 0; i < _state.Files.Count; i++)
            {
                ResearchFile f = _state.Files[i];
                ResearchStatus st = _state.StatusOf(f);
                if (st == ResearchStatus.Available) f.Announced = true;
                if (f.Definition.Tier != 1) continue;
                open.Append(open.Length == 0 ? string.Empty : ", ").Append(f.Code);
                if (st == ResearchStatus.Gathering) open.Append(" (PRUEBAS PENDIENTES)");
            }

            Report(LogChannel.Command, Precedence.Routine, "SECCIÓN TÉCNICA DE INVESTIGACIÓN CONSTITUIDA: " + _state.Analysts + " ANALISTAS, "
                + ResearchState.Number(_state.Rate) + " H DE ESTUDIO POR HORA. " + _state.Files.Count + " EXPEDIENTES EN " + _state.Branches.Count
                + " RAMAS. PRIMER ESCALÓN: " + open + ". PARTE DIARIO A LAS " + RearPersonnelState.Clock(_state.Office.ReportMinute) + ".");
            _state.Touch();
        }

        private void Hourly(long now)
        {
            _closed.Clear();
            double rate = _state.Rate;
            _state.Advance(rate, now, _closed);
            Context.Counters.Add(StudiedCounter, rate);
            for (int i = 0; i < _closed.Count; i++)
            {
                ResearchFile f = _closed[i];
                Context.Counters.Increment(ClosedCounter);
                string next = _state.Studying != null ? " PASA A ESTUDIO " + _state.Studying.Title + " (" + ResearchState.Hours(_state.HoursToClose(_state.Studying)) + ")." : " COLA DE ESTUDIO VACÍA.";
                string text = "EXPEDIENTE " + f.Title + " CERRADO. CONCLUSIONES: " + f.Definition.Findings + " MEDIDAS EN VIGOR: " + f.Definition.Measures + "." + next;
                Report(LogChannel.Command, Precedence.Priority, text);
                _state.Note(now, "CERRADO " + f.Title + ": " + f.Definition.Measures + ".");
            }

            for (int i = 0; i < _state.Files.Count; i++)
            {
                ResearchFile f = _state.Files[i];
                if (f.Announced || _state.StatusOf(f) != ResearchStatus.Available) continue;
                f.Announced = true;
                string why = f.Definition.Evidence != null
                    ? "PRUEBAS REUNIDAS (" + ResearchState.Number(_state.Evidence(f)) + " " + f.Definition.Evidence.Label + ")"
                    : "REQUISITOS CERRADOS";
                Report(LogChannel.Command, Precedence.Routine, "EXPEDIENTE " + f.Title + " DISPONIBLE: " + why + ". " + ResearchState.Number(f.Definition.Hours)
                    + " H DE ESTUDIO" + (f.Definition.Cost.IsEmpty ? string.Empty : "; MATERIAL " + f.Definition.Cost.Describe(_state.Economy.Catalog)) + ".");
                _state.Note(now, "DISPONIBLE " + f.Title + ".");
                _state.Touch();
            }
        }

        private void Daily(long now)
        {
            var sb = new StringBuilder(320);
            sb.Append("PARTE DE LA SECCIÓN TÉCNICA ").Append(RearPersonnelState.When(now)).Append(": ").Append(_state.Analysts).Append(" ANALISTAS, ")
                .Append(ResearchState.Number(_state.Rate)).Append(" H DE ESTUDIO POR HORA");
            if (_state.Learning < 0.999 || _state.Learning > 1.001)
            {
                sb.Append(" (MORAL DE LA RETAGUARDIA ×").Append(_state.Learning.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)).Append(')');
            }

            sb.Append(". ").Append(ResearchState.Number(_state.DayStudied)).Append(" H EN 24 H");
            if (_state.DayClosed > 0) sb.Append(", ").Append(_state.DayClosed).Append(_state.DayClosed == 1 ? " EXPEDIENTE CERRADO" : " EXPEDIENTES CERRADOS");
            sb.Append(". ");
            ResearchFile s = _state.Studying;
            if (s != null)
            {
                sb.Append("EN ESTUDIO: ").Append(s.Title).Append(' ').Append((int)(s.Fraction * 100)).Append(" %, CIERRE EN ").Append(ResearchState.Hours(_state.HoursToClose(s))).Append('.');
                if (_state.Queue.Count > 1)
                {
                    sb.Append(" EN COLA:");
                    for (int i = 1; i < _state.Queue.Count; i++) sb.Append(i == 1 ? " " : ", ").Append(_state.Queue[i].Code);
                    sb.Append('.');
                }
            }
            else
            {
                sb.Append("SIN EXPEDIENTE EN ESTUDIO.");
            }

            int available = _state.CountOf(ResearchStatus.Available);
            sb.Append(" CERRADOS ").Append(_state.TotalClosed).Append(" DE ").Append(_state.Files.Count).Append(" · DISPONIBLES ").Append(available)
                .Append(" · PENDIENTES DE PRUEBAS ").Append(_state.CountOf(ResearchStatus.Gathering)).Append('.');
            var report = new ResearchReport
            {
                Day = now / 1440, Minute = now, Rate = _state.Rate, Studied = _state.DayStudied, Closed = _state.DayClosed, Text = sb.ToString(),
            };
            _state.DayStudied = 0;
            _state.DayClosed = 0;
            _state.AddReport(report);
            Report(LogChannel.Command, s == null && available > 0 ? Precedence.Priority : Precedence.Routine, report.Text);
        }
    }
}
