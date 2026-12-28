using System.Text;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;
using Retaguardia.Economy;

namespace Retaguardia.Combat.Garrison
{
    /// <summary>
    /// Jefatura de personal del perímetro (0.0.42, fase Frontline, orden 20, tras el mando del
    /// perímetro). Con el enlace establecido, cada minuto de campaña: instrucción de las escuadras en
    /// formación, marchas hacia el sector y entre accesos, repliegues a Base Central (los hombres pasan
    /// a la reserva y el armamento vuelve al parque); llegada de reemplazos y heridos recuperados a su
    /// escuadra; altas del puesto de socorro; cada 15 min, con la cobertura automática, envío de la
    /// reserva a las plazas sin cubrir por orden de criticidad; a las 06:00, reemplazos del Alto
    /// Mando, jornada en línea y relación de bajas de las últimas 24 h; a las 18:00, junta de
    /// ascensos en campaña (0.0.43). Sin asignaciones en el ciclo salvo los partes.
    /// </summary>
    public sealed class GarrisonSystem : SimulationSystemBase
    {
        public const string SystemId = "cmb.garrison";

        private GarrisonState _state;
        private PerimeterState _perimeter;
        private EconomyState _economy;

        public override string Id => SystemId;

        public override string DisplayName => "JEFATURA DE PERSONAL DEL PERÍMETRO";

        public override SimulationPhase Phase => SimulationPhase.Frontline;

        public override int Order => 20;

        protected override string Callsign => GarrisonState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<GarrisonState>();
            _perimeter = _state.Perimeter;
            Context.Services.TryGet(out _economy);
        }

        public override void Tick(in TickContext tick)
        {
            if (!_perimeter.Active || tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            long minute = _perimeter.Minute;
            if (minute == 1) Announce();
            bool changed = Squads(minute);
            changed |= Arrivals(minute);
            changed |= Recoveries(minute);
            if (_state.AutoReplace && minute % GarrisonState.AllocateEvery == 0) changed |= Replace(minute);
            CampaignTime t = tick.CampaignTime;
            if (t.Hour == GarrisonState.ReplacementHour && t.Minute == 0 && t.Second == 0)
            {
                changed |= _state.Daily();
                Casualties(t);
                changed |= Reinforce();
            }

            if (t.Hour == GarrisonState.PromotionHour && t.Minute == 0 && t.Second == 0) changed |= Promote();
            if (!changed) return;
            _state.Touch();
            _perimeter.Evaluate();
        }

        // ---------------------------------------------------------------- Enlace

        private void Announce()
        {
            int squads = 0, men = 0, ncos = 0, veterans = 0, novices = 0;
            for (int i = 0; i < _perimeter.Sectors.Count; i++)
            {
                FrontSector s = _perimeter.Sectors[i];
                squads += s.Squads.Count;
                men += s.Manned;
            }

            for (int i = 0; i < _state.Soldiers.Count; i++)
            {
                Soldier m = _state.Soldiers[i];
                if (m.Status != SoldierStatus.Fit) continue;
                if (m.Rank != null && m.Rank.Command) ncos++;
                if (m.Veterancy == Veterancy.Veteran) veterans++;
                else if (m.Veterancy == Veterancy.Novice) novices++;
            }

            Report(LogChannel.Combat, Precedence.Routine, "ESTADILLO DE LA GUARNICIÓN DEL PERÍMETRO: " + squads + " ESCUADRAS, " + men + " HOMBRES EN POSICIÓN, " + ncos
                + " DE ELLOS CABOS Y SUBOFICIALES; " + veterans + " VETERANOS Y " + novices + " NOVATOS. RESERVA DE REEMPLAZOS EN BASE CENTRAL: "
                + _state.ReserveCount + " HOMBRES. EL ALTO MANDO ENVÍA " + _state.DailyReplacements + " REEMPLAZOS DIARIOS A LAS 06:00");
        }

        // ---------------------------------------------------------------- Escuadras

        private bool Squads(long minute)
        {
            bool changed = false;
            for (int i = _state.Squads.Count - 1; i >= 0; i--)
            {
                if (i >= _state.Squads.Count) continue;
                Squad q = _state.Squads[i];
                // Las escuadras de una fuerza de recaptura (0.0.47) las mueve su operación.
                // En descanso (0.0.50) la escuadra sigue en el sector: lleva su descanso la jefatura de personal.
                if (q.Status == SquadStatus.Posted || q.Status == SquadStatus.Resting || q.InOperation) continue;
                q.Remaining -= 1;
                if (q.Remaining > 1e-9) continue;
                changed = true;
                switch (q.Status)
                {
                    case SquadStatus.Forming:
                        q.Status = SquadStatus.Moving;
                        q.Remaining = GarrisonState.TransitMinutes(q.Sector);
                        Report(LogChannel.Combat, Precedence.Routine, q.Callsign + " (" + q.Definition.Name + ") FORMADA E INSTRUIDA EN BASE CENTRAL. EN MARCHA HACIA " + q.Sector.Callsign
                            + ", LLEGADA EN " + GarrisonState.Minutes(q.Remaining));
                        break;
                    case SquadStatus.Moving:
                        q.Status = SquadStatus.Posted;
                        q.Remaining = 0;
                        q.Evaluate();
                        Report(LogChannel.Combat, Precedence.Routine, q.Sector.Callsign + ": " + q.Callsign + " EN POSICIÓN " + PostText(q) + ". " + q.Present + " DE " + q.Definition.Men + " HOMBRES");
                        break;
                    case SquadStatus.Withdrawing:
                        int men = q.Present;
                        bool abandoned = q.Abandoned;
                        _state.Disband(q);
                        _state.TotalWithdrawn++;
                        // Tras la caída del sector (0.0.46) el arma de dotación y el material quedaron atrás.
                        if (_economy != null && !abandoned) _economy.Base.AddAll(q.Definition.FormCost);
                        Report(LogChannel.Combat, Precedence.Routine, q.Callsign + " REPLEGADA EN BASE CENTRAL Y DISUELTA: " + men + (men == 1 ? " HOMBRE PASA" : " HOMBRES PASAN")
                            + " A LA RESERVA; " + q.Definition.Weapon + (abandoned ? " ABANDONADA EN EL SECTOR CAÍDO" : " DE VUELTA AL PARQUE"));
                        break;
                }
            }

            return changed;
        }

        public static string PostText(Squad q)
        {
            return q.Post != null ? "EN " + q.Post.Name : "EN EL ASENTAMIENTO DE MORTEROS DEL SECTOR";
        }

        // ---------------------------------------------------------------- Llegadas y altas

        private bool Arrivals(long minute)
        {
            bool changed = false;
            for (int i = 0; i < _state.Squads.Count; i++)
            {
                Squad q = _state.Squads[i];
                StringBuilder text = null;
                int replacements = 0, returned = 0;
                for (int k = 0; k < q.Definition.Men; k++)
                {
                    Soldier m = q.MemberAt(k);
                    if (m == null || m.Status != SoldierStatus.InTransit || m.Due > minute) continue;
                    bool back = m.Returning;
                    m.Status = SoldierStatus.Fit;
                    m.Returning = false;
                    m.Due = 0;
                    if (back) returned++;
                    else replacements++;
                    if (text == null) text = new StringBuilder();
                    else text.Append("; ");
                    text.Append(m.Name).Append(", ").Append(q.Definition.Slots[k].Name);
                }

                if (text == null) continue;
                changed = true;
                q.Evaluate();
                string who = replacements > 0 && returned > 0
                    ? replacements + (replacements == 1 ? " REEMPLAZO" : " REEMPLAZOS") + " Y " + returned + (returned == 1 ? " HERIDO RECUPERADO" : " HERIDOS RECUPERADOS")
                    : replacements > 0 ? replacements + (replacements == 1 ? " REEMPLAZO" : " REEMPLAZOS")
                    : returned + (returned == 1 ? " HERIDO RECUPERADO" : " HERIDOS RECUPERADOS");
                Report(LogChannel.Combat, Precedence.Routine, q.Sector.Callsign + ": INCORPORADOS A " + q.Callsign + " " + who + " (" + text + "). " + q.Present + " DE " + q.Definition.Men
                    + " HOMBRES" + (q.IsComplete ? ", PLANTILLA COMPLETA" : string.Empty));
            }

            return changed;
        }

        private bool Recoveries(long minute)
        {
            bool changed = false;
            int toReserve = 0;
            for (int i = 0; i < _state.Soldiers.Count; i++)
            {
                Soldier m = _state.Soldiers[i];
                if (m.Status != SoldierStatus.Wounded || m.Due > minute) continue;
                changed = true;
                _state.TotalRecovered++;
                _state.MarkRecovered(m);
                Squad q = m.Squad;
                if (q != null && q.Status != SquadStatus.Withdrawing && q.MemberAt(m.Slot) == m)
                {
                    m.Status = SoldierStatus.InTransit;
                    m.Returning = true;
                    m.Due = minute + (long)GarrisonState.TransitMinutes(q.Sector);
                    q.Evaluate();
                    Report(LogChannel.Combat, Precedence.Routine, "ALTA EN EL PUESTO DE SOCORRO: " + m.Name + " (" + m.Post.Name + " DE " + q.Callsign + ") VUELVE A SU ESCUADRA, LLEGADA EN "
                        + GarrisonState.Minutes(m.Due - minute));
                }
                else
                {
                    _state.ToReserve(m);
                    toReserve++;
                }
            }

            if (toReserve > 0)
            {
                Report(LogChannel.Combat, Precedence.Routine, "ALTA EN EL PUESTO DE SOCORRO: " + toReserve + (toReserve == 1 ? " HERIDO RECUPERADO PASA" : " HERIDOS RECUPERADOS PASAN")
                    + " A LA RESERVA; SU PLAZA YA ESTABA CUBIERTA. RESERVA: " + _state.ReserveCount + " HOMBRES");
            }

            return changed;
        }

        // ---------------------------------------------------------------- Reemplazos

        private bool Replace(long minute)
        {
            var text = _scratch;
            text.Length = 0;
            int sent = _state.Allocate(null, minute, text);
            if (sent == 0) return false;
            Context.Counters.Add(CombatCounters.Dispatched, sent);
            Report(LogChannel.Combat, Precedence.Routine, text.ToString());
            return true;
        }

        private readonly StringBuilder _scratch = new StringBuilder(256);

        private void Casualties(CampaignTime now)
        {
            var text = _scratch;
            text.Length = 0;
            int killed = _state.DailyCasualties(now.TotalSeconds, text);
            Report(LogChannel.Combat, killed > 0 ? Precedence.Priority : Precedence.Routine, text.ToString());
        }

        private bool Promote()
        {
            var text = _scratch;
            text.Length = 0;
            int promoted = _state.Promote(text);
            if (promoted == 0) return false;
            Context.Counters.Add(CombatCounters.Promotions, promoted);
            Report(LogChannel.Combat, Precedence.Routine, "ASCENSOS EN CAMPAÑA (" + promoted + "): " + text);
            return true;
        }

        private bool Reinforce()
        {
            int turned;
            int received = _state.Receive(out turned);
            if (received == 0 && turned == 0) return false;
            Context.Counters.Add(CombatCounters.Replacements, received);
            int vacancies = 0;
            for (int i = 0; i < _perimeter.Sectors.Count; i++) vacancies += GarrisonState.Vacancies(_perimeter.Sectors[i]);
            int ncos = 0;
            for (int i = _state.Soldiers.Count - received; i < _state.Soldiers.Count; i++)
            {
                if (i >= 0 && _state.Soldiers[i].Rank != null && _state.Soldiers[i].Rank.Command) ncos++;
            }

            Report(LogChannel.Combat, Precedence.Routine, "LLEGAN " + received + (received == 1 ? " REEMPLAZO" : " REEMPLAZOS") + " DEL ALTO MANDO A BASE CENTRAL"
                + (ncos > 0 ? " (" + ncos + (ncos == 1 ? " CABO" : " CABOS") + ")" : string.Empty)
                + (turned > 0 ? "; " + turned + " DESVIADOS A OTRAS UNIDADES POR TENER LA RESERVA COMPLETA" : string.Empty) + ". RESERVA: " + _state.ReserveCount + " DE "
                + _state.ReserveCap + " HOMBRES. PLAZAS SIN CUBRIR EN EL PERÍMETRO: " + vacancies);
            return true;
        }
    }
}
