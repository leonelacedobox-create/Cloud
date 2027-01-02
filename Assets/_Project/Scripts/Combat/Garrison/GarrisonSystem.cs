using Retaguardia.Combat.Perimeter;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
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
    /// ascensos en campaña (0.0.43). Sin asignaciones en el ciclo salvo los partes, que se componen en
    /// el búfer del sistema y crean una sola cadena cada uno (0.0.96).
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

            Report(LogChannel.Combat, Precedence.Routine, Draft().Add("ESTADILLO DE LA GUARNICIÓN DEL PERÍMETRO: ").Add(squads).Add(" ESCUADRAS, ").Add(men).Add(" HOMBRES EN POSICIÓN, ")
                .Add(ncos).Add(" DE ELLOS CABOS Y SUBOFICIALES; ").Add(veterans).Add(" VETERANOS Y ").Add(novices).Add(" NOVATOS. RESERVA DE REEMPLAZOS EN BASE CENTRAL: ")
                .Add(_state.ReserveCount).Add(" HOMBRES. EL ALTO MANDO ENVÍA ").Add(_state.DailyReplacements).Add(" REEMPLAZOS DIARIOS A LAS 06:00"));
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
                        Report(LogChannel.Combat, Precedence.Routine, GarrisonState.AddMinutes(Draft().Add(q.Callsign).Add(" (").Add(q.Definition.Name)
                            .Add(") FORMADA E INSTRUIDA EN BASE CENTRAL. EN MARCHA HACIA ").Add(q.Sector.Callsign).Add(", LLEGADA EN "), q.Remaining));
                        break;
                    case SquadStatus.Moving:
                        q.Status = SquadStatus.Posted;
                        q.Remaining = 0;
                        q.Evaluate();
                        Report(LogChannel.Combat, Precedence.Routine, AddPostText(Draft().Add(q.Sector.Callsign).Add(": ").Add(q.Callsign).Add(" EN POSICIÓN "), q)
                            .Add(". ").Add(q.Present).Add(" DE ").Add(q.Definition.Men).Add(" HOMBRES"));
                        break;
                    case SquadStatus.Withdrawing:
                        int men = q.Present;
                        bool abandoned = q.Abandoned;
                        _state.Disband(q);
                        _state.TotalWithdrawn++;
                        // Tras la caída del sector (0.0.46) el arma de dotación y el material quedaron atrás.
                        if (_economy != null && !abandoned) _economy.Base.AddAll(q.Definition.FormCost);
                        Report(LogChannel.Combat, Precedence.Routine, Draft().Add(q.Callsign).Add(" REPLEGADA EN BASE CENTRAL Y DISUELTA: ").Add(men).Add(men == 1 ? " HOMBRE PASA" : " HOMBRES PASAN")
                            .Add(" A LA RESERVA; ").Add(q.Definition.Weapon).Add(abandoned ? " ABANDONADA EN EL SECTOR CAÍDO" : " DE VUELTA AL PARQUE"));
                        break;
                }
            }

            return changed;
        }

        public static string PostText(Squad q)
        {
            return q.Post != null ? "EN " + q.Post.Name : "EN EL ASENTAMIENTO DE MORTEROS DEL SECTOR";
        }

        /// <summary>El mismo texto que <see cref="PostText"/>, compuesto en <paramref name="into"/> (0.0.96).</summary>
        public static TextComposer AddPostText(TextComposer into, Squad q) =>
            q.Post != null ? into.Add("EN ").Add(q.Post.Name) : into.Add("EN EL ASENTAMIENTO DE MORTEROS DEL SECTOR");

        // ---------------------------------------------------------------- Llegadas y altas

        private bool Arrivals(long minute)
        {
            bool changed = false;
            for (int i = 0; i < _state.Squads.Count; i++)
            {
                Squad q = _state.Squads[i];
                int replacements = 0, returned = 0;
                for (int k = 0; k < q.Definition.Men; k++)
                {
                    Soldier m = q.MemberAt(k);
                    if (m == null || m.Status != SoldierStatus.InTransit || m.Due > minute) continue;
                    if (m.Returning) returned++;
                    else replacements++;
                }

                if (replacements + returned == 0) continue;
                changed = true;
                TextComposer text = Draft().Add(q.Sector.Callsign).Add(": INCORPORADOS A ").Add(q.Callsign).Add(' ');
                if (replacements > 0) text.Add(replacements).Add(replacements == 1 ? " REEMPLAZO" : " REEMPLAZOS");
                if (replacements > 0 && returned > 0) text.Add(" Y ");
                if (returned > 0) text.Add(returned).Add(returned == 1 ? " HERIDO RECUPERADO" : " HERIDOS RECUPERADOS");
                text.Add(" (");
                bool lead = true;
                for (int k = 0; k < q.Definition.Men; k++)
                {
                    Soldier m = q.MemberAt(k);
                    if (m == null || m.Status != SoldierStatus.InTransit || m.Due > minute) continue;
                    m.Status = SoldierStatus.Fit;
                    m.Returning = false;
                    m.Due = 0;
                    if (!lead) text.Add("; ");
                    lead = false;
                    text.Add(m.Name).Add(", ").Add(q.Definition.Slots[k].Name);
                }

                q.Evaluate();
                text.Add("). ").Add(q.Present).Add(" DE ").Add(q.Definition.Men).Add(" HOMBRES");
                if (q.IsComplete) text.Add(", PLANTILLA COMPLETA");
                Report(LogChannel.Combat, Precedence.Routine, text);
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
                    Report(LogChannel.Combat, Precedence.Routine, GarrisonState.AddMinutes(Draft().Add("ALTA EN EL PUESTO DE SOCORRO: ").Add(m.Name).Add(" (").Add(m.Post.Name).Add(" DE ")
                        .Add(q.Callsign).Add(") VUELVE A SU ESCUADRA, LLEGADA EN "), m.Due - minute));
                }
                else
                {
                    _state.ToReserve(m);
                    toReserve++;
                }
            }

            if (toReserve > 0)
            {
                Report(LogChannel.Combat, Precedence.Routine, Draft().Add("ALTA EN EL PUESTO DE SOCORRO: ").Add(toReserve).Add(toReserve == 1 ? " HERIDO RECUPERADO PASA" : " HERIDOS RECUPERADOS PASAN")
                    .Add(" A LA RESERVA; SU PLAZA YA ESTABA CUBIERTA. RESERVA: ").Add(_state.ReserveCount).Add(" HOMBRES"));
            }

            return changed;
        }

        // ---------------------------------------------------------------- Reemplazos

        private bool Replace(long minute)
        {
            TextComposer text = Draft();
            int sent = _state.Allocate(null, minute, text);
            if (sent == 0) return false;
            Context.Counters.Add(CombatCounters.Dispatched, sent);
            Report(LogChannel.Combat, Precedence.Routine, text);
            return true;
        }

        private void Casualties(CampaignTime now)
        {
            TextComposer text = Draft();
            int killed = _state.DailyCasualties(now.TotalSeconds, text);
            Report(LogChannel.Combat, killed > 0 ? Precedence.Priority : Precedence.Routine, text);
        }

        private bool Promote()
        {
            TextComposer text = Draft();
            int promoted = _state.Promote(text);
            if (promoted == 0) return false;
            Context.Counters.Add(CombatCounters.Promotions, promoted);
            Report(LogChannel.Combat, Precedence.Routine, text);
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

            TextComposer text = Draft().Add("LLEGAN ").Add(received).Add(received == 1 ? " REEMPLAZO" : " REEMPLAZOS").Add(" DEL ALTO MANDO A BASE CENTRAL");
            if (ncos > 0) text.Add(" (").Add(ncos).Add(ncos == 1 ? " CABO" : " CABOS").Add(')');
            if (turned > 0) text.Add("; ").Add(turned).Add(" DESVIADOS A OTRAS UNIDADES POR TENER LA RESERVA COMPLETA");
            Report(LogChannel.Combat, Precedence.Routine, text.Add(". RESERVA: ").Add(_state.ReserveCount).Add(" DE ").Add(_state.ReserveCap).Add(" HOMBRES. PLAZAS SIN CUBRIR EN EL PERÍMETRO: ")
                .Add(vacancies));
            return true;
        }
    }
}
