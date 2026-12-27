using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Combat.Garrison
{
    /// <summary>Desenlace de una baja en combate.</summary>
    public enum CasualtyKind : byte
    {
        Killed = 0,

        /// <summary>Herido grave evacuado a retaguardia: no vuelve a la guarnición.</summary>
        Evacuated = 1,

        /// <summary>Herido leve: vuelve a su escuadra o a la reserva al recibir el alta.</summary>
        Wounded = 2,
    }

    /// <summary>
    /// Guarniciones del perímetro (0.0.42): escuadras de cada sector con su puesto, los hombres de
    /// la guarnición por plaza, los heridos en el puesto de socorro y la reserva de reemplazos de Base
    /// Central que alimenta el Alto Mando. Las escuadras en posición dan el fuego de los accesos que
    /// evalúa <see cref="PerimeterState"/>; las bajas las causan los contactos del perímetro.
    /// </summary>
    public sealed class GarrisonState : ISaveParticipant, IStateHashContributor
    {
        public const string Callsign = "JEFATURA DE PERSONAL DEL PERÍMETRO";

        /// <summary>Hombres en la reserva de Base Central al establecer el enlace.</summary>
        public const int InitialReserve = 12;

        /// <summary>Reemplazos diarios del Alto Mando sin mejoras.</summary>
        public const double BaseReplacements = 4;

        /// <summary>Tope de la reserva sin mejoras.</summary>
        public const double BaseReserveCap = 40;

        /// <summary>Hora de llegada de los reemplazos del Alto Mando.</summary>
        public const int ReplacementHour = 6;

        /// <summary>Minutos de un cambio de puesto dentro del sector.</summary>
        public const double RedeployMinutes = 20;

        /// <summary>Horas de convalecencia de un herido leve sin mejoras.</summary>
        public const double RecoveryHours = 72;

        /// <summary>Bajas por infectado en un contacto a corta distancia contra un acceso sin protección ni fuego.</summary>
        public const double CasualtyRate = 0.03;

        /// <summary>Exposición de la guarnición a un grupo detectado a distancia.</summary>
        public const double DistantExposure = 0.06;

        /// <summary>Exposición de la guarnición del sector a un grupo infiltrado.</summary>
        public const double BreachExposure = 1.6;

        /// <summary>Fracción de muertos entre las bajas; y en una infiltración.</summary>
        public const double KilledShare = 0.25;

        public const double BreachKilledShare = 0.4;

        /// <summary>Fracción de heridos graves evacuados a retaguardia.</summary>
        public const double EvacuatedShare = 0.2;

        /// <summary>Minutos entre asignaciones automáticas de reemplazos.</summary>
        public const int AllocateEvery = 15;

        private readonly List<Squad> _squads = new List<Squad>();
        private readonly List<Soldier> _soldiers = new List<Soldier>();
        private readonly int[] _dispatch;
        private readonly double[] _dispatchEta;
        private readonly ModifierRegistry _modifiers;

        public GarrisonState(GameCatalog catalog, PerimeterState perimeter, ModifierRegistry modifiers = null)
        {
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            Perimeter = perimeter ?? throw new ArgumentNullException(nameof(perimeter));
            _modifiers = modifiers;
            _dispatch = new int[perimeter.Sectors.Count];
            _dispatchEta = new double[perimeter.Sectors.Count];
            Muster();
        }

        public GameCatalog Catalog { get; }

        public PerimeterState Perimeter { get; }

        /// <summary>Escuadras por identificador, incluidas las que se repliegan.</summary>
        public IReadOnlyList<Squad> Squads => _squads;

        /// <summary>Hombres vivos de la guarnición y de la reserva, por filiación.</summary>
        public IReadOnlyList<Soldier> Soldiers => _soldiers;

        /// <summary>Cubrir las bajas con la reserva cada 15 min sin esperar orden.</summary>
        public bool AutoReplace { get; internal set; } = true;

        /// <summary>Sector que recibe primero los reemplazos (null: por orden del perímetro).</summary>
        public FrontSector Priority { get; internal set; }

        public int NextSerial { get; private set; } = 1;

        public int NextSquadId { get; private set; } = 1;

        public int TotalKilled { get; internal set; }

        public int TotalWounded { get; internal set; }

        public int TotalEvacuated { get; internal set; }

        /// <summary>Heridos leves que recibieron el alta.</summary>
        public int TotalRecovered { get; internal set; }

        /// <summary>Reemplazos recibidos del Alto Mando.</summary>
        public int TotalReceived { get; internal set; }

        /// <summary>Reemplazos desviados por tener la reserva completa.</summary>
        public int TotalTurnedAway { get; internal set; }

        /// <summary>Hombres enviados de la reserva a cubrir bajas.</summary>
        public int TotalDispatched { get; internal set; }

        public int TotalFormed { get; internal set; }

        public int TotalWithdrawn { get; internal set; }

        public int Revision { get; private set; }

        internal void Touch() => Revision++;

        // ---------------------------------------------------------------- Consultas

        public int ReserveCount => Count(SoldierStatus.Reserve);

        /// <summary>Heridos leves en el puesto de socorro.</summary>
        public int WoundedCount => Count(SoldierStatus.Wounded);

        /// <summary>Hombres en camino a su escuadra.</summary>
        public int InTransitCount => Count(SoldierStatus.InTransit);

        /// <summary>Hombres aptos con su escuadra.</summary>
        public int FitCount => Count(SoldierStatus.Fit);

        public int Count(SoldierStatus status)
        {
            int n = 0;
            for (int i = 0; i < _soldiers.Count; i++) if (_soldiers[i].Status == status) n++;
            return n;
        }

        /// <summary>Reemplazos que llegan cada día a las 06:00.</summary>
        public int DailyReplacements => (int)Math.Round(Math.Max(0, _modifiers != null ? _modifiers.Apply(StatKeys.Replacements, BaseReplacements) : BaseReplacements));

        /// <summary>Tope de la reserva de Base Central.</summary>
        public int ReserveCap => (int)Math.Round(Math.Max(0, _modifiers != null ? _modifiers.Apply(StatKeys.ReplacementPool, BaseReserveCap) : BaseReserveCap));

        /// <summary>Minutos de convalecencia de un herido leve.</summary>
        public double RecoveryMinutes => RecoveryHours * 60 / Math.Max(0.1, _modifiers != null ? _modifiers.Factor(StatKeys.CasualtyRecovery) : 1);

        /// <summary>Multiplicador de bajas de las mejoras.</summary>
        public double CasualtyFactor => Math.Max(0, _modifiers != null ? _modifiers.Factor(StatKeys.CombatCasualties) : 1);

        /// <summary>Minutos de marcha entre Base Central y el sector.</summary>
        public static double TransitMinutes(FrontSector sector) => Math.Ceiling(sector.Sector.DistanceKm / PerimeterState.TransitKmh * 60);

        public Squad Find(int id)
        {
            for (int i = 0; i < _squads.Count; i++) if (_squads[i].Id == id) return _squads[i];
            return null;
        }

        /// <summary>Plazas de escuadra ocupadas en el sector (las que se repliegan ya no cuentan).</summary>
        public static int SlotsUsed(FrontSector sector) => sector.SquadList.Count;

        public static bool HasFreeSlot(FrontSector sector) => sector.SquadList.Count < sector.Definition.GarrisonSlots;

        /// <summary>Plazas sin cubrir en las escuadras del sector.</summary>
        public static int Vacancies(FrontSector sector)
        {
            int n = 0;
            for (int i = 0; i < sector.SquadList.Count; i++)
            {
                Squad q = sector.SquadList[i];
                if (q.Status != SquadStatus.Forming) n += q.Absent;
            }

            return n;
        }

        /// <summary>Acceso de destino por defecto: el de menos fuego de escuadras, y entre iguales el más expuesto.</summary>
        public static FrontApproach DefaultPost(FrontSector sector)
        {
            FrontApproach best = null;
            double bestFire = double.MaxValue;
            for (int i = 0; i < sector.Approaches.Count; i++)
            {
                FrontApproach a = sector.Approaches[i];
                double fire = 1 - Gap(a);
                if (best == null || fire < bestFire - 1e-9 || (Math.Abs(fire - bestFire) <= 1e-9 && a.Definition.Exposure > best.Definition.Exposure + 1e-9))
                {
                    best = a;
                    bestFire = fire;
                }
            }

            return best;
        }

        /// <summary>Hueco de fuego de las escuadras con puesto en el acceso, contando las que van en camino con plantilla completa.</summary>
        private static double Gap(FrontApproach a)
        {
            double gap = 1;
            for (int i = 0; i < a.SquadList.Count; i++)
            {
                Squad q = a.SquadList[i];
                gap *= 1 - (q.Status == SquadStatus.Posted ? q.Effective : q.Definition.Firepower);
            }

            return gap;
        }

        // ---------------------------------------------------------------- Guarnición inicial

        private void Muster()
        {
            for (int i = 0; i < Perimeter.Sectors.Count; i++)
            {
                FrontSector s = Perimeter.Sectors[i];
                foreach (GarrisonPostDefinition g in s.Definition.Garrison)
                {
                    FrontApproach post = g.Approach != null ? Approach(s, g.Approach.Id) : null;
                    Squad q = Create(g.Squad, s, post, SquadStatus.Posted, 0);
                    for (int k = 0; k < q.Members.Length; k++) Place(NewSoldier(), q, k, SoldierStatus.Fit, 0);
                }
            }

            for (int i = 0; i < InitialReserve; i++) NewSoldier();
            Perimeter.Reassess();
        }

        private static FrontApproach Approach(FrontSector s, string id)
        {
            for (int i = 0; i < s.Approaches.Count; i++) if (s.Approaches[i].Definition.Id == id) return s.Approaches[i];
            return null;
        }

        // ---------------------------------------------------------------- Mutaciones

        internal Soldier NewSoldier()
        {
            var s = new Soldier(NextSerial++) { Status = SoldierStatus.Reserve };
            _soldiers.Add(s);
            return s;
        }

        /// <summary>Primer hombre de la reserva por filiación, o null.</summary>
        internal Soldier TakeReserve()
        {
            for (int i = 0; i < _soldiers.Count; i++) if (_soldiers[i].Status == SoldierStatus.Reserve) return _soldiers[i];
            return null;
        }

        internal void Place(Soldier soldier, Squad squad, int slot, SoldierStatus status, long due)
        {
            Soldier held = squad.Members[slot];
            if (held != null && held != soldier)
            {
                // La plaza de un herido se cubre: al recibir el alta pasa a la reserva.
                held.Squad = null;
                held.Slot = -1;
            }

            squad.Members[slot] = soldier;
            soldier.Squad = squad;
            soldier.Slot = slot;
            soldier.Status = status;
            soldier.Due = due;
            soldier.Returning = false;
        }

        internal void ToReserve(Soldier soldier)
        {
            if (soldier.Squad != null && soldier.Slot >= 0 && soldier.Squad.Members[soldier.Slot] == soldier) soldier.Squad.Members[soldier.Slot] = null;
            soldier.Squad = null;
            soldier.Slot = -1;
            soldier.Status = SoldierStatus.Reserve;
            soldier.Due = 0;
            soldier.Returning = false;
        }

        internal Squad Create(SquadDefinition definition, FrontSector sector, FrontApproach post, SquadStatus status, double remaining)
        {
            var q = new Squad(NextSquadId++, definition, sector, FreeNumber(sector)) { Status = status, Remaining = remaining };
            _squads.Add(q);
            int at = 0;
            while (at < sector.SquadList.Count && sector.SquadList[at].Number < q.Number) at++;
            sector.SquadList.Insert(at, q);
            SetPost(q, definition.Indirect ? null : post);
            return q;
        }

        private int FreeNumber(FrontSector sector)
        {
            for (int n = 1; ; n++)
            {
                bool used = false;
                for (int i = 0; i < _squads.Count && !used; i++) used = _squads[i].Sector == sector && _squads[i].Number == n;
                if (!used) return n;
            }
        }

        internal void SetPost(Squad q, FrontApproach post)
        {
            if (q.Post != null) q.Post.SquadList.Remove(q);
            q.Post = post;
            if (post != null) post.SquadList.Add(q);
        }

        /// <summary>Saca la escuadra del sector: deja de ocupar plaza y puesto.</summary>
        internal void Detach(Squad q)
        {
            if (q.Post != null) q.Post.SquadList.Remove(q);
            q.Sector.SquadList.Remove(q);
        }

        internal void Disband(Squad q)
        {
            Detach(q);
            for (int i = 0; i < q.Members.Length; i++)
            {
                Soldier m = q.Members[i];
                if (m == null) continue;
                if (m.Status == SoldierStatus.Wounded)
                {
                    m.Squad = null;
                    m.Slot = -1;
                    q.Members[i] = null;
                }
                else ToReserve(m);
            }

            _squads.Remove(q);
        }

        internal void ClearSlot(Squad q, int slot) => q.Members[slot] = null;

        private void Remove(Soldier soldier)
        {
            if (soldier.Squad != null && soldier.Slot >= 0 && soldier.Squad.Members[soldier.Slot] == soldier) soldier.Squad.Members[soldier.Slot] = null;
            soldier.Squad = null;
            soldier.Slot = -1;
            _soldiers.Remove(soldier);
        }

        // ---------------------------------------------------------------- Bajas

        /// <summary>
        /// Bajas de la guarnición en un contacto. Esperadas = infectados × tasa × exposición × (1 −
        /// protección × 0.6) × (1 − fuego × 0.5) × mejoras; la exposición es 1 a corta distancia, 0.06
        /// a distancia y 1.6 en una infiltración, que alcanza a todo el sector. Cada baja cae sobre un
        /// hombre en posición al azar: muerto (25 %, 40 % en infiltración), herido grave evacuado
        /// (20 %) o herido leve. Devuelve el número de bajas; describe cada una en
        /// <paramref name="losses"/> y los avisos de armas sin servidores en <paramref name="alerts"/>.
        /// </summary>
        internal int Inflict(FrontSector s, FrontApproach a, int size, bool close, bool breach, double fire, DeterministicRandom rng, long minute,
            StringBuilder losses, StringBuilder alerts, out int killed)
        {
            killed = 0;
            double exposure = breach ? BreachExposure : close ? 1 : DistantExposure;
            double expected = size * CasualtyRate * exposure * (1 - a.Defense * 0.6) * (1 - fire * 0.5) * CasualtyFactor;
            if (expected <= 0 || Targets(s, a, breach) == 0) return 0;
            int n = (int)expected;
            if (rng.NextDouble() < expected - n) n++;
            int done = 0;
            for (int c = 0; c < n; c++)
            {
                int pool = Targets(s, a, breach);
                if (pool == 0) break;
                Soldier victim = Target(s, a, breach, rng.NextInt(pool));
                double roll = rng.NextDouble();
                double kia = breach ? BreachKilledShare : KilledShare;
                CasualtyKind kind = roll < kia ? CasualtyKind.Killed : roll < kia + EvacuatedShare ? CasualtyKind.Evacuated : CasualtyKind.Wounded;
                Squad q = victim.Squad;
                string role = victim.Post.Name;
                Casualty(victim, kind, minute);
                if (kind == CasualtyKind.Killed) killed++;
                done++;
                if (losses.Length > 0) losses.Append(", ");
                losses.Append(role).Append(" DE ").Append(q.Callsign).Append(' ').Append(KindText(kind));
                q.Evaluate();
                if (q.Present == 0 && !q.Emptied)
                {
                    q.Emptied = true;
                    q.Silenced = q.Definition.WeaponTeam;
                    if (alerts.Length > 0) alerts.Append(". ");
                    alerts.Append(q.Callsign).Append(": SIN EFECTIVOS EN POSICIÓN. ").Append(q.Post != null ? q.Post.Name : "EL APOYO DE MORTERO DEL SECTOR").Append(" PIERDE SU FUEGO");
                }
                else if (q.Definition.WeaponTeam && !q.HasGunner && !q.HasLoader && !q.Silenced)
                {
                    q.Silenced = true;
                    if (alerts.Length > 0) alerts.Append(". ");
                    alerts.Append(q.Callsign).Append(": SIN TIRADOR NI CARGADOR. ").Append(q.Definition.Weapon).Append(" A FUEGO DISCONTINUO");
                }
            }

            if (done > 0) Touch();
            return done;
        }

        internal void Casualty(Soldier victim, CasualtyKind kind, long minute)
        {
            Squad q = victim.Squad;
            switch (kind)
            {
                case CasualtyKind.Killed:
                    q.Killed++;
                    TotalKilled++;
                    Remove(victim);
                    break;
                case CasualtyKind.Evacuated:
                    q.Wounded++;
                    TotalEvacuated++;
                    Remove(victim);
                    break;
                default:
                    q.Wounded++;
                    TotalWounded++;
                    victim.Status = SoldierStatus.Wounded;
                    victim.Due = minute + (long)Math.Ceiling(RecoveryMinutes);
                    break;
            }
        }

        public static string KindText(CasualtyKind kind)
        {
            switch (kind)
            {
                case CasualtyKind.Killed: return "MUERTO";
                case CasualtyKind.Evacuated: return "HERIDO GRAVE, EVACUADO A RETAGUARDIA";
                default: return "HERIDO";
            }
        }

        private static int Targets(FrontSector s, FrontApproach a, bool breach)
        {
            int n = 0;
            IReadOnlyList<Squad> pool = breach ? (IReadOnlyList<Squad>)s.SquadList : a.SquadList;
            for (int i = 0; i < pool.Count; i++) n += pool[i].InPosition;
            return n;
        }

        private static Soldier Target(FrontSector s, FrontApproach a, bool breach, int index)
        {
            IReadOnlyList<Squad> pool = breach ? (IReadOnlyList<Squad>)s.SquadList : a.SquadList;
            for (int i = 0; i < pool.Count; i++)
            {
                Squad q = pool[i];
                if (q.Status != SquadStatus.Posted) continue;
                for (int k = 0; k < q.Members.Length; k++)
                {
                    Soldier m = q.Members[k];
                    if (m == null || m.Status != SoldierStatus.Fit) continue;
                    if (index-- == 0) return m;
                }
            }

            throw new InvalidOperationException("Índice de baja fuera de la guarnición en posición.");
        }

        // ---------------------------------------------------------------- Reemplazos

        /// <summary>Prioridad de cobertura de una plaza: tirador, cargador, jefe, tirador selecto, fusilero, proveedor.</summary>
        public static int Criticality(CrewRole role)
        {
            switch (role)
            {
                case CrewRole.Gunner: return 0;
                case CrewRole.Loader: return 1;
                case CrewRole.Leader: return 2;
                case CrewRole.Marksman: return 3;
                case CrewRole.Rifleman: return 4;
                default: return 5;
            }
        }

        /// <summary>
        /// Envía hombres de la reserva a las plazas sin cubrir: primero las de más criticidad en todo
        /// el perímetro, empezando por el sector prioritario; con <paramref name="only"/>, solo a ese
        /// sector. Devuelve los hombres enviados y describe el envío en <paramref name="text"/>.
        /// </summary>
        internal int Allocate(FrontSector only, long minute, StringBuilder text)
        {
            if (TakeReserve() == null) return 0;
            for (int i = 0; i < _dispatch.Length; i++)
            {
                _dispatch[i] = 0;
                _dispatchEta[i] = 0;
            }

            int sent = 0;
            Soldier next = TakeReserve();
            FrontSector first = only ?? Priority;
            for (int level = 0; level <= 5 && next != null; level++)
            {
                for (int order = -1; order < Perimeter.Sectors.Count && next != null; order++)
                {
                    FrontSector s;
                    if (order < 0)
                    {
                        if (first == null) continue;
                        s = first;
                    }
                    else
                    {
                        if (only != null) break;
                        s = Perimeter.Sectors[order];
                        if (s == first) continue;
                    }

                    double transit = TransitMinutes(s);
                    for (int k = 0; k < s.SquadList.Count && next != null; k++)
                    {
                        Squad q = s.SquadList[k];
                        if (q.Status == SquadStatus.Forming || q.Status == SquadStatus.Withdrawing) continue;
                        for (int m = 0; m < q.Members.Length && next != null; m++)
                        {
                            if (Criticality(q.Definition.Slots[m].Role) != level) continue;
                            Soldier held = q.Members[m];
                            if (held != null && held.Status != SoldierStatus.Wounded) continue;
                            Place(next, q, m, SoldierStatus.InTransit, minute + (long)transit);
                            q.Evaluate();
                            sent++;
                            _dispatch[s.Definition.Index]++;
                            _dispatchEta[s.Definition.Index] = transit;

                            next = TakeReserve();
                        }
                    }
                }
            }

            if (sent == 0) return 0;
            TotalDispatched += sent;
            text.Append("REEMPLAZOS EN MARCHA: ");
            bool lead = true;
            for (int i = 0; i < _dispatch.Length; i++)
            {
                if (_dispatch[i] == 0) continue;
                if (!lead) text.Append(", ");
                lead = false;
                text.Append(_dispatch[i]).Append(" A ").Append(Perimeter.Sectors[i].Callsign).Append(" (LLEGADA EN ").Append(Minutes(_dispatchEta[i])).Append(')');
            }

            int reserve = ReserveCount;
            text.Append(". RESERVA: ").Append(reserve).Append(reserve == 1 ? " HOMBRE" : " HOMBRES");
            Touch();
            return sent;
        }

        /// <summary>Llegada diaria de los reemplazos del Alto Mando, hasta el tope de la reserva.</summary>
        internal int Receive(out int turnedAway)
        {
            int incoming = DailyReplacements;
            int room = Math.Max(0, ReserveCap - ReserveCount);
            int received = Math.Min(incoming, room);
            turnedAway = incoming - received;
            for (int i = 0; i < received; i++) NewSoldier();
            TotalReceived += received;
            TotalTurnedAway += turnedAway;
            if (incoming > 0) Touch();
            return received;
        }

        public static string Minutes(double minutes)
        {
            double m = Math.Max(0, Math.Ceiling(minutes));
            if (m < 120) return m.ToString("0", CultureInfo.InvariantCulture) + " MIN";
            double h = m / 60;
            return (h < 10 ? h.ToString("0.#", CultureInfo.InvariantCulture) : Math.Round(h).ToString("0", CultureInfo.InvariantCulture)) + " H";
        }

        // ---------------------------------------------------------------- Persistencia

        public string SaveKey => "cmb.garrison";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            root.Set("auto", AutoReplace);
            root.Set("priority", Priority != null ? Priority.Sector.Id : string.Empty);
            root.Set("nextSerial", NextSerial);
            root.Set("nextSquad", NextSquadId);
            root.Set("killed", TotalKilled);
            root.Set("wounded", TotalWounded);
            root.Set("evacuated", TotalEvacuated);
            root.Set("recovered", TotalRecovered);
            root.Set("received", TotalReceived);
            root.Set("turnedAway", TotalTurnedAway);
            root.Set("dispatched", TotalDispatched);
            root.Set("formed", TotalFormed);
            root.Set("withdrawn", TotalWithdrawn);
            var squads = new JsonArray();
            foreach (Squad q in _squads)
            {
                squads.Add(new JsonObject().Set("id", q.Id).Set("def", q.Definition.Id).Set("sector", q.Sector.Sector.Id).Set("number", q.Number)
                    .Set("post", q.Post != null ? q.Post.Definition.Id : string.Empty).Set("status", (int)q.Status).Set("remaining", q.Remaining)
                    .Set("killed", q.Killed).Set("wounded", q.Wounded).Set("silenced", q.Silenced).Set("emptied", q.Emptied));
            }

            root.Set("squads", squads);
            var soldiers = new JsonArray();
            foreach (Soldier s in _soldiers)
            {
                soldiers.Add(new JsonObject().Set("n", s.Serial).Set("s", (int)s.Status).Set("q", s.Squad != null ? s.Squad.Id : 0).Set("k", s.Slot).Set("d", s.Due)
                    .Set("r", s.Returning));
            }

            root.Set("soldiers", soldiers);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            foreach (Squad q in _squads) Detach(q);
            _squads.Clear();
            _soldiers.Clear();
            AutoReplace = state.GetBool("auto", true);
            Priority = Perimeter.Find(state.GetString("priority", string.Empty));
            NextSerial = Math.Max(1, state.GetInt("nextSerial", 1));
            NextSquadId = Math.Max(1, state.GetInt("nextSquad", 1));
            TotalKilled = Math.Max(0, state.GetInt("killed", 0));
            TotalWounded = Math.Max(0, state.GetInt("wounded", 0));
            TotalEvacuated = Math.Max(0, state.GetInt("evacuated", 0));
            TotalRecovered = Math.Max(0, state.GetInt("recovered", 0));
            TotalReceived = Math.Max(0, state.GetInt("received", 0));
            TotalTurnedAway = Math.Max(0, state.GetInt("turnedAway", 0));
            TotalDispatched = Math.Max(0, state.GetInt("dispatched", 0));
            TotalFormed = Math.Max(0, state.GetInt("formed", 0));
            TotalWithdrawn = Math.Max(0, state.GetInt("withdrawn", 0));
            JsonArray squads = state.GetArray("squads", true);
            for (int i = 0; i < squads.Count; i++)
            {
                JsonObject o = squads[i].AsObject();
                FrontSector sector = Perimeter.Find(o.GetString("sector", string.Empty));
                string defId = o.GetString("def", string.Empty);
                int id = o.GetInt("id", 0);
                if (sector == null || !Catalog.Squads.Contains(defId) || id <= 0 || Find(id) != null)
                {
                    context?.Warn("ESCUADRA DESCARTADA AL CARGAR: " + defId + " EN " + o.GetString("sector", string.Empty));
                    continue;
                }

                SquadDefinition def = Catalog.Squads.Require(defId);
                int status = o.GetInt("status", (int)SquadStatus.Posted);
                if (status < 0 || status > (int)SquadStatus.Withdrawing) status = (int)SquadStatus.Posted;
                var q = new Squad(id, def, sector, Math.Max(1, o.GetInt("number", 1)))
                {
                    Status = (SquadStatus)status,
                    Remaining = Math.Max(0, o.GetDouble("remaining", 0)),
                    Killed = Math.Max(0, o.GetInt("killed", 0)),
                    Wounded = Math.Max(0, o.GetInt("wounded", 0)),
                    Silenced = o.GetBool("silenced", false),
                    Emptied = o.GetBool("emptied", false),
                };
                NextSquadId = Math.Max(NextSquadId, id + 1);
                _squads.Add(q);
                if (q.Status == SquadStatus.Withdrawing) continue;
                int at = 0;
                while (at < sector.SquadList.Count && sector.SquadList[at].Number < q.Number) at++;
                sector.SquadList.Insert(at, q);
                FrontApproach post = def.Indirect ? null : Approach(sector, o.GetString("post", string.Empty));
                if (!def.Indirect && post == null) post = DefaultPost(sector);
                SetPost(q, post);
            }

            JsonArray soldiers = state.GetArray("soldiers", true);
            for (int i = 0; i < soldiers.Count; i++)
            {
                JsonObject o = soldiers[i].AsObject();
                int serial = o.GetInt("n", 0);
                if (serial <= 0) continue;
                var s = new Soldier(serial);
                NextSerial = Math.Max(NextSerial, serial + 1);
                int status = o.GetInt("s", 0);
                s.Status = status >= 0 && status <= (int)SoldierStatus.Wounded ? (SoldierStatus)status : SoldierStatus.Reserve;
                s.Due = Math.Max(0, o.GetLong("d", 0));
                s.Returning = o.GetBool("r", false);
                Squad q = Find(o.GetInt("q", 0));
                int slot = o.GetInt("k", -1);
                if (q != null && slot >= 0 && slot < q.Members.Length && q.Members[slot] == null)
                {
                    q.Members[slot] = s;
                    s.Squad = q;
                    s.Slot = slot;
                }
                else if (s.Status == SoldierStatus.Fit || s.Status == SoldierStatus.InTransit)
                {
                    s.Status = SoldierStatus.Reserve;
                    s.Due = 0;
                    s.Returning = false;
                }

                _soldiers.Add(s);
            }

            _soldiers.Sort((x, y) => x.Serial.CompareTo(y.Serial));
            Perimeter.Evaluate();
            Touch();
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(AutoReplace).Add(Priority != null ? Priority.Sector.Id : string.Empty).Add(NextSerial).Add(NextSquadId).Add(TotalKilled).Add(TotalWounded)
                .Add(TotalEvacuated).Add(TotalRecovered).Add(TotalReceived).Add(TotalTurnedAway).Add(TotalDispatched).Add(TotalFormed).Add(TotalWithdrawn);
            hasher.Add(_squads.Count);
            for (int i = 0; i < _squads.Count; i++)
            {
                Squad q = _squads[i];
                hasher.Add(q.Id).Add(q.Definition.Id).Add(q.Sector.Sector.Id).Add(q.Number).Add(q.Post != null ? q.Post.Definition.Id : string.Empty).Add((int)q.Status)
                    .Add(q.Remaining).Add(q.Killed).Add(q.Wounded).Add(q.Silenced).Add(q.Emptied);
            }

            hasher.Add(_soldiers.Count);
            for (int i = 0; i < _soldiers.Count; i++)
            {
                Soldier s = _soldiers[i];
                hasher.Add(s.Serial).Add((int)s.Status).Add(s.Squad != null ? s.Squad.Id : 0).Add(s.Slot).Add(s.Due).Add(s.Returning);
            }
        }
    }
}
