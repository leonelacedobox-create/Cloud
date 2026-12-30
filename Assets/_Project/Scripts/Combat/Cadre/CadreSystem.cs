using System.Collections.Generic;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Combat.Cadre
{
    /// <summary>
    /// SECCIÓN DE PERSONAL: cuadro de veteranos (0.0.63, Frontline, orden 28: tras las bajas de la guarnición, la
    /// moral y la evacuación). Cada minuto de campaña:
    /// <list type="bullet">
    /// <item>En el primer minuto de una campaña abierta con cuadro: parte de los veteranos y maestros que relevaron
    /// a la dotación inicial, con su plaza, su experiencia y sus campañas.</item>
    /// <item>Comprueba la suerte de los incorporados: un veterano caído entra en la relación de caídos del cuadro
    /// (parte de prioridad); uno evacuado o un maestro que causa baja sale del cuadro (parte de rutina).</item>
    /// <item>Cada hora en punto, la primera vez en la campaña que la guarnición cubre las plazas del cuadro del
    /// frente con hombres de experiencia de veterano, da parte de ello.</item>
    /// </list>
    /// La designación la cursa <see cref="DesignateCadreCommand"/>; el paso al repliegue es el legado de
    /// <see cref="CadreState"/>.
    /// </summary>
    public sealed class CadreSystem : SimulationSystemBase
    {
        public const string SystemId = "cmb.cadre";

        public const string InductedCounter = "cmb.cadre.inducted";

        public const string FallenCounter = "cmb.cadre.fallen";

        private readonly List<CadreMember> _lost = new List<CadreMember>();
        private CadreState _state;

        public override string Id => SystemId;

        public override string DisplayName => "CUADRO DE VETERANOS";

        public override SimulationPhase Phase => SimulationPhase.Frontline;

        public override int Order => 28;

        protected override string Callsign => CadreState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<CadreState>();
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!_state.Configured) return;
            long now = tick.CampaignTime.TotalSeconds / 60;
            if (now == _state.Now) return;
            _state.Now = now;
            if (!_state.Announced) Announce(now);
            _state.CheckFates(now, _lost);
            for (int i = 0; i < _lost.Count; i++) Lost(_lost[i], now);
            if (!_state.FullReported && now % 60 == 0) CheckFull(now);
        }

        private void Announce(long now)
        {
            _state.Announced = true;
            _state.Touch();
            int front = _state.InductedFront, rear = _state.InductedRear;
            if (front + rear == 0) return;
            Context.Counters.Add(InductedCounter, front + rear);
            string text = "CUADRO DE VETERANOS INCORPORADO EN EL PRIMER MINUTO DE LA CAMPAÑA " + _state.Campaign + ".";
            if (front > 0)
            {
                text += " " + front + (front == 1 ? " VETERANO DEL FRENTE RELEVA" : " VETERANOS DEL FRENTE RELEVAN") + " EN SU PLAZA A LA DOTACIÓN INICIAL: "
                    + _state.InductedText(CadreKind.Front) + ".";
            }

            if (rear > 0)
            {
                text += " " + rear + (rear == 1 ? " MAESTRO DE RETAGUARDIA RELEVA" : " MAESTROS DE RETAGUARDIA RELEVAN") + " AL TITULAR DE MENOS EXPERIENCIA DE SU OFICIO: "
                    + _state.InductedText(CadreKind.Rear) + ".";
            }

            Report(LogChannel.Command, Precedence.Priority, text);
            _state.Note(now, "CAMPAÑA " + _state.Campaign + " ABIERTA CON " + front + " VETERANOS Y " + rear + " MAESTROS DEL CUADRO.");
        }

        private void Lost(CadreMember m, long now)
        {
            string service = CadreState.ServiceText(m.Campaigns);
            switch (m.Fate)
            {
                case CadreFate.Fallen:
                    Context.Counters.Add(FallenCounter, 1);
                    Report(LogChannel.Combat, Precedence.Priority, "BAJA EN EL CUADRO DE VETERANOS: " + m.Name + ", " + m.Post + ", " + service
                        + ", MUERTO EN COMBATE" + (m.FatePlace.Length > 0 ? " EN " + m.FatePlace : string.Empty) + ". " + _state.TotalFallen
                        + (_state.TotalFallen == 1 ? " CAÍDO" : " CAÍDOS") + " DEL CUADRO EN TODAS LAS CAMPAÑAS.");
                    _state.Note(now, "CAÍDO " + m.Name + " (" + service + ").");
                    break;
                case CadreFate.Evacuated:
                    Report(LogChannel.Combat, Precedence.Routine, "VETERANO DEL CUADRO EVACUADO A RETAGUARDIA CON HERIDAS GRAVES: " + m.Name + ", " + m.Post + ", " + service
                        + ". SALE DEL CUADRO.");
                    _state.Note(now, "EVACUADO " + m.Name + ".");
                    break;
                default:
                    Report(LogChannel.Command, Precedence.Routine, "CAUSA BAJA UN " + (m.Kind == CadreKind.Front ? "VETERANO" : "MAESTRO") + " DEL CUADRO: " + m.Name + ", "
                        + m.Post + ", " + service + ". SALE DEL CUADRO.");
                    _state.Note(now, "BAJA " + m.Name + ".");
                    break;
            }
        }

        private void CheckFull(long now)
        {
            CadreDefinition d = _state.Front;
            int capacity = _state.FrontCapacity;
            if (d == null || capacity <= 0) return;
            int eligible = _state.EligibleFront();
            if (eligible < capacity) return;
            _state.FullReported = true;
            Report(LogChannel.Command, Precedence.Routine, "CUADRO DE VETERANOS DEL FRENTE CUBIERTO: " + eligible + " HOMBRES DE LA GUARNICIÓN ALCANZAN "
                + CadreState.Number(d.Minimum) + " DE EXPERIENCIA. LAS " + capacity + " PLAZAS PASARÍAN CON UN REPLIEGUE; EL MANDO PUEDE DESIGNAR A QUIÉN RETIENE.");
            _state.Note(now, "CUADRO DEL FRENTE CUBIERTO: " + eligible + " CANDIDATOS PARA " + capacity + " PLAZAS.");
        }
    }
}
