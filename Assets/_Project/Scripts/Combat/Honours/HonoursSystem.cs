using System.Collections.Generic;
using System.Text;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Combat.Honours
{
    /// <summary>
    /// JUNTA DE RECOMPENSAS (0.0.64, Frontline, orden 29: tras las bajas, la moral y el cuadro de veteranos). Cada minuto
    /// de campaña:
    /// <list type="bullet">
    /// <item>En el primer minuto de una campaña con libro heredado: parte de los grados de servicio en vigor y de los
    /// condecorados que pasaron con el cuadro.</item>
    /// <item>Hordas recién rechazadas sin perder el sector: cuentan para su hito y se propone la CRUZ DE GUERRA al jefe de
    /// cada escuadra en posición.</item>
    /// <item>Suerte de los condecorados que ya no figuran en la guarnición o la retaguardia.</item>
    /// <item>Cada hora en punto: propuestas por combates en línea y por días en el oficio, y la medalla por derecho de los
    /// heridos que volvieron al servicio.</item>
    /// <item>A la hora de la junta: concesiones por precedencia y mérito mientras quede cupo, salvo las reservadas.</item>
    /// <item>Grados de los hitos de servicio y menciones de campaña, con su ingreso de expedientes en el archivo.</item>
    /// </list>
    /// Las órdenes del mando las cursa <see cref="HonourOrderCommand"/>.
    /// </summary>
    public sealed class HonoursSystem : SimulationSystemBase
    {
        public const string SystemId = "cmb.honours";

        public const string AwardedCounter = "cmb.honours.awarded";

        public const string TiersCounter = "cmb.honours.tiers";

        private readonly List<HonourProposal> _raised = new List<HonourProposal>();
        private readonly List<Decoration> _granted = new List<Decoration>();
        private readonly List<Decoration> _lost = new List<Decoration>();
        private readonly List<MilestoneReached> _reached = new List<MilestoneReached>();
        private readonly StringBuilder _text = new StringBuilder(256);
        private HonoursState _state;

        public override string Id => SystemId;

        public override string DisplayName => "JUNTA DE RECOMPENSAS";

        public override SimulationPhase Phase => SimulationPhase.Frontline;

        public override int Order => 29;

        protected override string Callsign => HonoursState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<HonoursState>();
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!_state.Configured) return;
            long now = tick.CampaignTime.TotalSeconds / 60;
            if (now == _state.Now) return;
            _state.Now = now;
            _raised.Clear();
            _granted.Clear();
            _state.CheckHordes(now, _raised);
            _state.CheckFates(now, _lost);
            for (int i = 0; i < _lost.Count; i++) Lost(_lost[i]);
            if (now % 60 == 0)
            {
                _state.ScanDeeds(now, _raised);
                _state.CheckReturned(now, _granted);
                for (int i = 0; i < _granted.Count; i++) ByRight(_granted[i], now);
                _granted.Clear();
            }

            if (_raised.Count > 0) Raised(now);
            if (_state.Junta(now, _granted)) JuntaReport(now);
            _state.CheckMilestones(now, _reached);
            for (int i = 0; i < _reached.Count; i++) Reached(_reached[i], now);
            if (!_state.Announced) Announce(now);
        }

        private void Announce(long now)
        {
            _state.Announced = true;
            _state.Touch();
            int tiers = _state.TiersReached(), heirs = _state.Inherited;
            if (_state.Campaign <= 1 || (tiers == 0 && heirs == 0 && _state.Roll.Count == 0)) return;
            _text.Clear();
            _text.Append("LIBRO DE HITOS DEL MANDO EN LA CAMPAÑA ").Append(_state.Campaign).Append(": ").Append(tiers).Append(" DE ").Append(_state.TiersTotal())
                .Append(" GRADOS DE SERVICIO EN VIGOR");
            bool first = true;
            IReadOnlyList<MilestoneProgress> ms = _state.Milestones;
            for (int i = 0; i < ms.Count; i++)
            {
                MilestoneProgress m = ms[i];
                if (m.Tier <= 0 || m.Definition.Legend.Length == 0) continue;
                _text.Append(first ? " (" : "; ").Append(m.Definition.Legend).Append(" × ").Append(m.Tier);
                first = false;
            }

            if (!first) _text.Append(')');
            _text.Append(". ").Append(heirs).Append(heirs == 1 ? " CONDECORACIÓN" : " CONDECORACIONES").Append(" DEL CUADRO DE VETERANOS EN SERVICIO · ")
                .Append(_state.TotalAwarded).Append(" CONCEDIDAS EN TODAS LAS CAMPAÑAS.");
            Report(LogChannel.Command, Precedence.Priority, _text.ToString());
            _state.Note(now, "CAMPAÑA " + _state.Campaign + " ABIERTA CON " + tiers + " GRADOS DE SERVICIO Y " + heirs + " CONDECORACIONES HEREDADAS.");
        }

        private void Raised(long now)
        {
            _text.Clear();
            _text.Append("PROPUESTAS DE RECOMPENSA: ");
            IReadOnlyList<HonourDefinition> medals = _state.Medals;
            bool firstMedal = true;
            for (int m = 0; m < medals.Count; m++)
            {
                HonourDefinition medal = medals[m];
                int count = 0;
                for (int i = 0; i < _raised.Count; i++)
                {
                    HonourProposal p = _raised[i];
                    if (p.Medal != medal) continue;
                    if (count == 0) _text.Append(firstMedal ? string.Empty : "; ").Append(medal.Name).Append(" PARA ");
                    else _text.Append(", ");
                    if (count < 6) _text.Append(p.Name).Append(" (").Append(p.Citation).Append(')');
                    count++;
                    firstMedal = false;
                }

                if (count > 6) _text.Append(" Y ").Append(count - 6).Append(" MÁS");
                if (count > 0) _text.Append(" · CUPO ").Append(_state.QuotaLeft(medal)).Append(" DE ").Append(medal.Quota);
            }

            _text.Append(". RESUELVE LA JUNTA DE LAS ").Append(Clock(_state.Board.Minute)).Append('.');
            Report(LogChannel.Command, Precedence.Routine, _text.ToString());
            _state.Note(now, _raised.Count + (_raised.Count == 1 ? " PROPUESTA NUEVA." : " PROPUESTAS NUEVAS."));
        }

        private void ByRight(Decoration d, long now)
        {
            Context.Counters.Add(AwardedCounter, 1);
            Report(LogChannel.Command, Precedence.Routine, "CONCEDIDA POR DERECHO LA " + d.Medal.Name + " A " + d.Name + ", " + d.Detail + ": " + d.Citation + ".");
            _state.Note(now, d.Medal.Abbr + " POR DERECHO A " + d.Name + ".");
        }

        private void JuntaReport(long now)
        {
            int pending = _state.Proposals.Count, held = _state.HeldCount();
            if (_granted.Count == 0 && pending == 0) return;
            for (int i = 0; i < _granted.Count; i++) Context.Counters.Add(AwardedCounter, 1);
            _text.Clear();
            if (_granted.Count == 0)
            {
                _text.Append("JUNTA DE RECOMPENSAS: SIN CONCESIONES. ");
            }
            else
            {
                _text.Append("JUNTA DE RECOMPENSAS: CONCEDIDAS ").Append(_granted.Count).Append(_granted.Count == 1 ? " CONDECORACIÓN. " : " CONDECORACIONES. ");
                string abbr = null;
                for (int i = 0; i < _granted.Count; i++)
                {
                    Decoration d = _granted[i];
                    if (d.Medal.Abbr != abbr)
                    {
                        if (abbr != null) _text.Append("; ");
                        abbr = d.Medal.Abbr;
                        _text.Append(abbr).Append(": ");
                    }
                    else
                    {
                        _text.Append(", ");
                    }

                    _text.Append(d.Name);
                    if (d.Posthumous) _text.Append(" (A TÍTULO PÓSTUMO)");
                    else if (!d.Serving) _text.Append(" (").Append(HonoursState.FateText(d.Fate)).Append(')');
                }

                _text.Append(". ");
            }

            _text.Append(pending).Append(pending == 1 ? " PROPUESTA PENDIENTE" : " PROPUESTAS PENDIENTES");
            if (held > 0) _text.Append(" (").Append(held).Append(held == 1 ? " RESERVADA)" : " RESERVADAS)");
            _text.Append('.');
            Report(LogChannel.Command, _granted.Count > 0 ? Precedence.Priority : Precedence.Routine, _text.ToString());
            if (_granted.Count > 0) _state.Note(now, "JUNTA: " + _granted.Count + " CONCEDIDAS, " + pending + " PENDIENTES.");
        }

        private void Lost(Decoration d)
        {
            if (d.Fate == HonourFate.Fallen)
            {
                string place = _state.PlaceOf(d.Serial);
                Report(LogChannel.Combat, Precedence.Routine, "CAE UN CONDECORADO: " + d.Name + ", " + d.Detail + ", " + d.Medal.Name + ". MUERTO EN COMBATE"
                    + (place.Length > 0 ? " EN " + place : string.Empty) + ". FIGURA EN EL LIBRO DE HONOR.");
            }
            else
            {
                Report(LogChannel.Command, Precedence.Routine, "CAUSA BAJA UN CONDECORADO: " + d.Name + ", " + d.Medal.Abbr + ", " + HonoursState.FateText(d.Fate) + ".");
            }
        }

        private void Reached(MilestoneReached r, long now)
        {
            HonourDefinition d = r.Progress.Definition;
            Context.Counters.Add(TiersCounter, 1);
            _text.Clear();
            if (d.Scope == MilestoneScope.Service)
            {
                _text.Append("HITO DEL MANDO: ").Append(d.Name).Append(", GRADO ").Append(HonoursState.Roman(r.Tier)).Append(": ")
                    .Append(HonoursState.Number(d.Tiers[r.Tier - 1].At)).Append(' ').Append(d.Label).Append(" EN EL SERVICIO.");
                if (d.Legend.Length > 0) _text.Append(' ').Append(d.Legend).Append(": ").Append(r.Tier).Append(r.Tier == 1 ? " GRADO EN VIGOR." : " GRADOS EN VIGOR.");
            }
            else
            {
                _text.Append("MENCIÓN DEL ALTO MANDO EN LA CAMPAÑA ").Append(_state.Campaign).Append(": ").Append(d.Name).Append(", ")
                    .Append(HonoursState.Number(d.Tiers[0].At)).Append(' ').Append(d.Label);
                if (d.GuardLabel.Length > 0) _text.Append(' ').Append(d.GuardLabel);
                _text.Append('.');
            }

            if (r.Reward > 0) _text.Append(" INGRESAN ").Append(HonoursState.Number(r.Reward)).Append(r.Reward == 1 ? " EXPEDIENTE" : " EXPEDIENTES").Append(" DE DOCTRINA EN EL ARCHIVO.");
            Report(LogChannel.Command, Precedence.Priority, _text.ToString());
            _state.Note(now, d.Scope == MilestoneScope.Service ? d.Name + " GRADO " + HonoursState.Roman(r.Tier) + "." : "MENCIÓN: " + d.Name + ".");
        }

        private static string Clock(int minute) => (minute / 60).ToString("00") + (minute % 60).ToString("00");
    }
}
