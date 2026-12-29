using System.Globalization;
using System.Text;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Economy.Personnel;
using Retaguardia.Progression.Unlocks;

namespace Retaguardia.Progression.Doctrine
{
    /// <summary>
    /// OFICINA DE DOCTRINA (0.0.61, Environment, orden 75: tras el Alto Mando, que ya ha abierto la campaña). Cada
    /// minuto de campaña:
    /// <list type="bullet">
    /// <item>Al arrancar una campaña con doctrina codificada en campañas anteriores, constituye la oficina desde el
    /// primer minuto y da parte de las normas en vigor.</item>
    /// <item>Cuando la oficina queda constituida da parte de sus oficiales, su ritmo y los expedientes que ya tienen
    /// sus pruebas reunidas.</item>
    /// <item>A cada hora en punto dedica la hora de redacción al expediente en la mesa; el que se completa queda
    /// codificado, pone en vigor sus normas en todas las campañas e ingresa sus expedientes de doctrina en el
    /// archivo. Después avisa de cada expediente que reúne sus pruebas en la campaña.</item>
    /// <item>A la hora del parte, con la oficina constituida, da el parte diario.</item>
    /// </list>
    /// </summary>
    public sealed class DoctrineSystem : SimulationSystemBase
    {
        public const string SystemId = "prog.doctrine";

        public const string CodifiedCounter = "prog.doctrine.codified";

        public const string HoursCounter = "prog.doctrine.hours";

        private DoctrineState _state;
        private UnlockState _unlocks;

        public override string Id => SystemId;

        public override string DisplayName => "OFICINA DE DOCTRINA";

        public override SimulationPhase Phase => SimulationPhase.Environment;

        public override int Order => 75;

        protected override string Callsign => DoctrineState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<DoctrineState>();
            Context.Services.TryGet(out _unlocks);
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!_state.Configured) return;
            long now = tick.CampaignTime.TotalSeconds / 60;
            if (now == _state.Now) return;
            _state.Now = now;
            if (!_state.Started) Start(now);
            if (!_state.Open) return;
            if (!_state.Constituted) Constitute(now);
            if (now % 60 == 0) Hourly(now);
            if (now % 1440 == _state.Office.ReportMinute) Daily(now);
        }

        private void Start(long now)
        {
            _state.Started = true;
            _state.Touch();
            if (_state.CodifiedCount() == 0) return;
            if (_unlocks != null && _unlocks.Definitions.Contains(DoctrineState.UnlockId)) _unlocks.GrantSilently(DoctrineState.UnlockId);
            Report(LogChannel.Command, Precedence.Routine, "DOCTRINA CODIFICADA EN VIGOR DESDE EL PRIMER MINUTO DE LA CAMPAÑA " + _state.Campaign + ": "
                + _state.CodifiedCount() + " DE " + _state.Documents.Count + " EXPEDIENTES. " + _state.InForce() + ".");
        }

        private void Constitute(long now)
        {
            _state.Constituted = true;
            var ready = new StringBuilder();
            for (int i = 0; i < _state.Documents.Count; i++)
            {
                DoctrineDocument d = _state.Documents[i];
                if (_state.StatusOf(d) != DoctrineStatus.Available) continue;
                d.Announced = true;
                ready.Append(ready.Length == 0 ? string.Empty : ", ").Append(d.Code);
            }

            Report(LogChannel.Command, Precedence.Routine, "OFICINA DE DOCTRINA CONSTITUIDA: " + _state.Officers + " OFICIALES, " + DoctrineState.Number(_state.Rate)
                + " H DE REDACCIÓN POR HORA. " + _state.CodifiedCount() + " DE " + _state.Documents.Count + " EXPEDIENTES CODIFICADOS. "
                + (ready.Length > 0 ? "CON PRUEBAS REUNIDAS: " + ready + ". " : "NINGÚN EXPEDIENTE TIENE AÚN SUS PRUEBAS REUNIDAS. ")
                + "PARTE DIARIO A LAS " + RearPersonnelState.Clock(_state.Office.ReportMinute) + ".");
            _state.Note(now, "OFICINA CONSTITUIDA EN LA CAMPAÑA " + _state.Campaign + ".");
            _state.Touch();
        }

        private void Hourly(long now)
        {
            double before = _state.CampaignHours;
            double reward;
            DoctrineDocument done = _state.Advance(_state.Rate, now, out reward);
            if (_state.CampaignHours > before) Context.Counters.Add(HoursCounter, _state.CampaignHours - before);
            if (done != null)
            {
                Context.Counters.Increment(CodifiedCounter);
                string text = "EXPEDIENTE DE DOCTRINA " + done.Title + " CODIFICADO. " + done.Definition.Thesis + ". EN VIGOR EN TODAS LAS CAMPAÑAS: "
                    + done.Definition.Measures + "." + (reward > 0 ? " INGRESAN " + DoctrineState.Number(reward) + " EXPEDIENTES DE DOCTRINA EN EL ARCHIVO." : string.Empty)
                    + " " + _state.CodifiedCount() + " DE " + _state.Documents.Count + " CODIFICADOS; MESA DE REDACCIÓN LIBRE.";
                Report(LogChannel.Command, Precedence.Priority, text);
                _state.Note(now, "CODIFICADO " + done.Title + ": " + done.Definition.Measures + ".");
            }

            for (int i = 0; i < _state.Documents.Count; i++)
            {
                DoctrineDocument d = _state.Documents[i];
                if (d.Announced || _state.StatusOf(d) != DoctrineStatus.Available) continue;
                d.Announced = true;
                Report(LogChannel.Command, Precedence.Routine, "PRUEBAS REUNIDAS PARA EL EXPEDIENTE " + d.Title + ": " + DoctrineState.Number(_state.Evidence(d)) + " "
                    + d.Definition.Evidence.Label + ". " + DoctrineState.Number(d.Definition.Hours) + " H DE REDACCIÓN ("
                    + DoctrineState.Hours(_state.HoursToCodify(d)) + " CON LA OFICINA). NORMAS: " + d.Definition.Measures + ".");
                _state.Note(now, "PRUEBAS REUNIDAS " + d.Title + ".");
                _state.Touch();
            }
        }

        private void Daily(long now)
        {
            var sb = new StringBuilder(320);
            sb.Append("PARTE DE LA OFICINA DE DOCTRINA ").Append(RearPersonnelState.When(now)).Append(": ").Append(_state.Officers).Append(" OFICIALES, ")
                .Append(DoctrineState.Number(_state.Rate)).Append(" H DE REDACCIÓN POR HORA. ").Append(DoctrineState.Number(_state.DayDrafted)).Append(" H EN 24 H");
            if (_state.DayCodified > 0) sb.Append(", ").Append(_state.DayCodified).Append(_state.DayCodified == 1 ? " EXPEDIENTE CODIFICADO" : " EXPEDIENTES CODIFICADOS");
            sb.Append(". ");
            DoctrineDocument d = _state.Drafting;
            if (d != null)
            {
                sb.Append("EN REDACCIÓN: ").Append(d.Title).Append(' ').Append(((int)(d.Fraction * 100)).ToString(CultureInfo.InvariantCulture)).Append(" %, CODIFICACIÓN EN ")
                    .Append(DoctrineState.Hours(_state.HoursToCodify(d))).Append('.');
            }
            else
            {
                sb.Append("MESA DE REDACCIÓN LIBRE.");
            }

            int ready = _state.CountOf(DoctrineStatus.Available) + _state.CountOf(DoctrineStatus.Suspended);
            sb.Append(" CODIFICADOS ").Append(_state.CodifiedCount()).Append(" DE ").Append(_state.Documents.Count).Append(" (")
                .Append(_state.CampaignCodified).Append(" EN ESTA CAMPAÑA) · CON PRUEBAS ").Append(ready).Append(" · PENDIENTES DE PRUEBAS ")
                .Append(_state.CountOf(DoctrineStatus.Gathering)).Append('.');
            var report = new DoctrineReport
            {
                Day = now / 1440, Minute = now, Rate = _state.Rate, Drafted = _state.DayDrafted, Codified = _state.DayCodified, Text = sb.ToString(),
            };
            _state.DayDrafted = 0;
            _state.DayCodified = 0;
            _state.AddReport(report);
            Report(LogChannel.Command, d == null && ready > 0 ? Precedence.Priority : Precedence.Routine, report.Text);
        }
    }
}
