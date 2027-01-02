using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Text;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;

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
    /// evalúa <see cref="PerimeterState"/>; las bajas las causan los contactos del perímetro. Desde
    /// 0.0.43 cada hombre tiene nombre, empleo y experiencia (flujo <c>cmb.personnel</c>), la
    /// relación de bajas guarda cada baja con su filiación, y la junta diaria asciende en campaña a
    /// quien tiene la experiencia y una plaza de más empleo.
    /// </summary>
    public sealed class GarrisonState : ISaveParticipant, IStateHashContributor, IIntegrityParticipant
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

        /// <summary>Flujo de azar de la filiación (nombres y experiencia inicial).</summary>
        public const string PersonnelStream = "cmb.personnel";

        /// <summary>Experiencia por combate a corta distancia o infiltración en posición.</summary>
        public const double CloseGain = 1.0;

        /// <summary>Experiencia por contacto detectado a distancia en el acceso.</summary>
        public const double DistantGain = 0.25;

        /// <summary>Experiencia de los morteros por contacto en su sector.</summary>
        public const double SupportGain = 0.25;

        /// <summary>Experiencia por jornada en línea (06:00).</summary>
        public const double DailyGain = 0.5;

        /// <summary>Hora de la junta de ascensos en campaña.</summary>
        public const int PromotionHour = 18;

        /// <summary>Asientos de la relación de bajas que se conservan (los heridos leves más antiguos salen primero).</summary>
        public const int RegisterCap = 500;

        /// <summary>Cabos en cada remesa diaria sin mejoras.</summary>
        public const double BaseNcos = 1;

        /// <summary>Lugar de las bajas de una infiltración.</summary>
        public const string InsideSector = "INTERIOR DEL SECTOR";

        private readonly List<Squad> _squads = new List<Squad>();
        private readonly List<Soldier> _soldiers = new List<Soldier>();
        private readonly int[] _dispatch;
        private readonly double[] _dispatchEta;
        private readonly ModifierRegistry _modifiers;
        private readonly List<CasualtyRecord> _register = new List<CasualtyRecord>();
        private readonly DeterministicRandom _rng;

        public GarrisonState(GameCatalog catalog, PerimeterState perimeter, ModifierRegistry modifiers = null, DeterministicRandom personnel = null)
        {
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            Perimeter = perimeter ?? throw new ArgumentNullException(nameof(perimeter));
            _modifiers = modifiers;
            _rng = personnel ?? DeterministicRandom.CreateStream(0x5EED, PersonnelStream);
            _dispatch = new int[perimeter.Sectors.Count];
            _dispatchEta = new double[perimeter.Sectors.Count];
            Muster();
        }

        public GameCatalog Catalog { get; }

        public PerimeterState Perimeter { get; }

        /// <summary>Escuadras por identificador, incluidas las que se repliegan.</summary>
        public IReadOnlyList<Squad> Squads => _squads;

        public string IntegrityKey => "cbt.garrison";

        /// <summary>
        /// Inspección (0.0.89): munición de dotación y de reserva no negativa, fatiga y moral en su escala, plazos no negativos,
        /// experiencia de cada hombre no negativa y ningún hombre en dos escuadras.
        /// </summary>
        public void Inspect(IntegrityInspection inspection)
        {
            _inspected.Clear();
            for (int i = 0; i < _squads.Count; i++)
            {
                Squad q = _squads[i];
                string what = q.Callsign;
                inspection.NonNegative(new IntegrityLabel(what, "CARTUCHOS"), q.Rounds);
                inspection.NonNegative(new IntegrityLabel(what, "CARTUCHOS DE ARMA AUXILIAR"), q.SideRounds);
                inspection.Within(new IntegrityLabel(what, "FATIGA"), q.Fatigue, 0, MaxFatigue);
                inspection.Within(new IntegrityLabel(what, "MORAL"), q.Morale, 0, 100);
                inspection.NonNegative(new IntegrityLabel(what, "PLAZO"), q.Remaining);
                inspection.Finite(new IntegrityLabel(what, "DEUDA DE GUARDIA"), q.WatchDebt);
                for (int k = 0; k < q.Members.Length; k++)
                {
                    Soldier s = q.Members[k];
                    if (s == null) continue;
                    inspection.That(new IntegrityLabel(what, "PUESTO", k + 1), _inspected.Add(s), "HOMBRE EN DOS ESCUADRAS");
                    inspection.NonNegative(new IntegrityLabel(what, "EXPERIENCIA DEL PUESTO", k + 1), s.Experience);
                }
            }
        }

        private readonly HashSet<Soldier> _inspected = new HashSet<Soldier>();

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

        /// <summary>
        /// Bajas que habrían muerto y salvó la atención sanitaria (0.0.51: la letalidad rebajada por el
        /// hospital de campaña sostenido); cuentan también como evacuadas.
        /// </summary>
        public int TotalSaved { get; internal set; }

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

        /// <summary>Ascensos en campaña concedidos por la junta diaria.</summary>
        public int TotalPromoted { get; internal set; }

        /// <summary>Veces que un hombre asumió el mando de su escuadra al caer su jefe.</summary>
        public int TotalSuccessions { get; internal set; }

        /// <summary>Hombres caídos por agotamiento al puesto de socorro desde el enlace (0.0.50).</summary>
        public int TotalCollapsed { get; internal set; }

        /// <summary>Relación de bajas, de la más antigua a la más reciente.</summary>
        public IReadOnlyList<CasualtyRecord> Register => _register;

        /// <summary>
        /// Algún hombre ha cambiado de veteranía en un contacto: el perímetro debe reevaluarse en el
        /// acto. Quien lo consume lo deja a false; no se guarda porque nunca queda activo entre ciclos.
        /// </summary>
        internal bool VeterancyChanged { get; set; }

        /// <summary>Cabos en cada remesa diaria de reemplazos.</summary>
        public int DailyNcos => (int)Math.Round(Math.Max(0, _modifiers != null ? _modifiers.Apply(StatKeys.ReplacementNcos, BaseNcos) : BaseNcos));

        /// <summary>Experiencia con la que se incorporan los reemplazos del Alto Mando.</summary>
        public double ReplacementExperience => Math.Max(0, _modifiers != null ? _modifiers.Apply(StatKeys.ReplacementTraining, 0) : 0);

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

        /// <summary>Multiplicador de la parte de muertos de las bajas (0.0.51; 1 sin hospital sostenido).</summary>
        public double Lethality => Math.Max(0, Math.Min(2, _modifiers != null ? _modifiers.Factor(StatKeys.CombatLethality) : 1));

        /// <summary>
        /// Clase de una baja por la tirada <paramref name="roll"/> con la parte de muertos <paramref name="kia"/>
        /// (0.0.51): la letalidad rebaja la parte de muertos y los que se salvan quedan evacuados; el resto
        /// de la tirada no cambia (mismas tiradas, mismo reparto sin hospital).
        /// </summary>
        public CasualtyKind Split(double roll, double kia, out bool saved)
        {
            saved = false;
            if (roll < kia * Lethality) return CasualtyKind.Killed;
            if (roll < kia)
            {
                saved = true;
                return CasualtyKind.Evacuated;
            }

            return roll < kia + EvacuatedShare ? CasualtyKind.Evacuated : CasualtyKind.Wounded;
        }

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
                    for (int k = 0; k < q.Members.Length; k++)
                    {
                        CrewSlotDefinition slot = q.Definition.Slots[k];
                        bool key = slot.Role == CrewRole.Leader || slot.Role == CrewRole.Gunner;
                        double experience = Math.Round(key ? _rng.Range(12, 34) : _rng.Range(2, 26), 1);
                        Place(NewSoldier(RankFor(slot.Rank, experience), experience), q, k, SoldierStatus.Fit, 0);
                    }

                    q.Evaluate();
                }
            }

            RankDefinition ncos = Catalog.FirstCommandRank;
            for (int i = 0; i < InitialReserve; i++)
            {
                double experience = Math.Round(i == 0 ? _rng.Range(10, 14) : _rng.Range(0, 3), 1);
                NewSoldier(i == 0 ? ncos : LowestRank, experience);
            }

            Perimeter.Reassess();
        }

        private RankDefinition LowestRank => Catalog.Ranks.Count > 0 ? Catalog.Ranks[0] : null;

        /// <summary>Empleo más alto que permite la experiencia sin pasar del de plantilla de la plaza.</summary>
        public RankDefinition RankFor(RankDefinition cap, double experience)
        {
            RankDefinition best = LowestRank;
            for (int i = 0; i < Catalog.Ranks.Count; i++)
            {
                RankDefinition r = Catalog.Ranks[i];
                if (cap != null && r.Grade > cap.Grade) break;
                if (r.Experience <= experience + 1e-9) best = r;
            }

            return best;
        }

        private static FrontApproach Approach(FrontSector s, string id)
        {
            for (int i = 0; i < s.Approaches.Count; i++) if (s.Approaches[i].Definition.Id == id) return s.Approaches[i];
            return null;
        }

        // ---------------------------------------------------------------- Mutaciones

        internal Soldier NewSoldier(RankDefinition rank, double experience)
        {
            IReadOnlyList<string> given = Catalog.GivenNames, surnames = Catalog.Surnames;
            string g = given.Count > 0 ? given[_rng.NextInt(given.Count)] : string.Empty;
            string a = surnames.Count > 0 ? surnames[_rng.NextInt(surnames.Count)] : string.Empty;
            string b = surnames.Count > 1 ? surnames[_rng.NextInt(surnames.Count)] : string.Empty;
            if (b == a && surnames.Count > 1) b = surnames[(IndexOf(surnames, a) + 1) % surnames.Count];
            var s = new Soldier(NextSerial++, g, a, b, rank ?? LowestRank) { Status = SoldierStatus.Reserve, Experience = Math.Max(0, experience) };
            _soldiers.Add(s);
            return s;
        }

        /// <summary>
        /// Relevo en el sitio (0.0.63, cuadro de veteranos): un veterano que pasa con el repliegue toma la
        /// filiación, la plaza y la situación de un hombre de la guarnición inicial, que no llega a
        /// incorporarse. No tira dados, así que el resto de la campaña conserva su secuencia. Devuelve el
        /// veterano, o null si el hombre ya no está en la relación.
        /// </summary>
        internal Soldier Relieve(Soldier displaced, string given, string surname, string surname2, RankDefinition rank, double experience, int engagements)
        {
            int index = displaced != null ? _soldiers.IndexOf(displaced) : -1;
            if (index < 0) return null;
            var s = new Soldier(displaced.Serial, given, surname, surname2, rank ?? LowestRank)
            {
                Status = displaced.Status,
                Experience = Math.Max(0, experience),
                Engagements = Math.Max(0, engagements),
                Due = displaced.Due,
                Returning = displaced.Returning,
            };
            _soldiers[index] = s;
            Squad q = displaced.Squad;
            if (q != null && displaced.Slot >= 0 && displaced.Slot < q.Members.Length && q.Members[displaced.Slot] == displaced)
            {
                q.Members[displaced.Slot] = s;
                s.Squad = q;
                s.Slot = displaced.Slot;
                q.Evaluate();
            }

            displaced.Squad = null;
            displaced.Slot = -1;
            Perimeter.Reassess();
            Touch();
            return s;
        }

        /// <summary>Hombre de la relación por número de filiación, o null.</summary>
        public Soldier BySerial(int serial)
        {
            int lo = 0, hi = _soldiers.Count - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                int n = _soldiers[mid].Serial;
                if (n == serial) return _soldiers[mid];
                if (n < serial) lo = mid + 1;
                else hi = mid - 1;
            }

            return null;
        }

        private static int IndexOf(IReadOnlyList<string> list, string value)
        {
            for (int i = 0; i < list.Count; i++) if (list[i] == value) return i;
            return 0;
        }

        /// <summary>Primer hombre de la reserva por filiación, o null.</summary>
        internal Soldier TakeReserve()
        {
            for (int i = 0; i < _soldiers.Count; i++) if (_soldiers[i].Status == SoldierStatus.Reserve) return _soldiers[i];
            return null;
        }

        /// <summary>
        /// Hombre de la reserva para una plaza: a las de jefe, tirador o empleo de mando, el de más
        /// empleo y experiencia; al resto, el de menos empleo (los cabos se guardan para mandar). A
        /// igualdad, el de menor filiación.
        /// </summary>
        internal Soldier TakeReserve(CrewSlotDefinition slot)
        {
            bool senior = slot.Role == CrewRole.Leader || slot.Role == CrewRole.Gunner || (slot.Rank != null && slot.Rank.Command);
            Soldier best = null;
            for (int i = 0; i < _soldiers.Count; i++)
            {
                Soldier s = _soldiers[i];
                if (s.Status != SoldierStatus.Reserve) continue;
                if (best == null) best = s;
                else if (senior ? Squad.Senior(s, best) : Grade(s) < Grade(best)) best = s;
            }

            return best;
        }

        private static int Grade(Soldier s) => s.Rank != null ? s.Rank.Grade : 0;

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
            if (Catalog.FrontMorale != null)
            {
                q.Morale = Catalog.FrontMorale.Start;
                q.MoraleTarget = q.Morale;
                q.MoraleLevel = Catalog.MoraleLevelFor(q.Morale, MoraleLevel.Steady);
                ApplyMorale(q);
            }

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

        /// <summary>Asigna el puesto. Las escuadras de un acceso van siempre por identificador, para que una partida cargada evolucione igual.</summary>
        internal void SetPost(Squad q, FrontApproach post)
        {
            if (q.Post != null) q.Post.SquadList.Remove(q);
            q.Post = post;
            if (post == null) return;
            int at = 0;
            while (at < post.SquadList.Count && post.SquadList[at].Id < q.Id) at++;
            post.SquadList.Insert(at, q);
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

        /// <summary>Lugar de las bajas del repliegue bajo presión en la relación de bajas (0.0.46).</summary>
        public const string RoutPlace = "REPLIEGUE BAJO PRESIÓN";

        /// <summary>
        /// Caída del sector (0.0.46): toda su guarnición se repliega a Base Central bajo presión. Cada
        /// hombre en posición se pierde con la probabilidad <paramref name="loss"/> (muerto o evacuado a
        /// partes iguales); las escuadras posadas abandonan su arma de dotación; las que iban de camino
        /// dan la vuelta con su material; las que se formaban se disuelven y su material vuelve al
        /// parque (<paramref name="park"/>). Los reemplazos en camino vuelven a la reserva y los heridos
        /// reciben el alta en ella. Devuelve las escuadras que se repliegan.
        /// </summary>
        internal int Rout(FrontSector s, double loss, DeterministicRandom rng, long minute, long when, Stockpile park, out int killed, out int evacuated, out int abandoned, StringBuilder names)
        {
            killed = evacuated = abandoned = 0;
            int routed = 0;
            var squads = new List<Squad>();
            for (int i = 0; i < _squads.Count; i++) if (_squads[i].Sector == s) squads.Add(_squads[i]);
            for (int i = 0; i < squads.Count; i++)
            {
                Squad q = squads[i];
                switch (q.Status)
                {
                    case SquadStatus.Withdrawing:
                        continue;
                    case SquadStatus.Forming:
                        Disband(q);
                        TotalWithdrawn++;
                        park?.AddAll(q.Definition.FormCost);
                        continue;
                    case SquadStatus.Moving:
                        // Aún de camino: da la vuelta con su material.
                        Detach(q);
                        q.Status = SquadStatus.Withdrawing;
                        q.Remaining = Math.Max(1, TransitMinutes(s) - q.Remaining);
                        q.Evaluate();
                        routed++;
                        continue;
                }

                for (int k = 0; k < q.Members.Length; k++)
                {
                    Soldier m = q.Members[k];
                    if (m == null || m.Status != SoldierStatus.Fit || loss <= 0 || rng.NextDouble() >= loss) continue;
                    CasualtyKind kind = rng.NextDouble() < 0.5 ? CasualtyKind.Killed : CasualtyKind.Evacuated;
                    Record(m, m.Post != null ? m.Post.Name : "TIRADOR", q, RoutPlace, when, kind);
                    if (names != null)
                    {
                        if (names.Length > 0) names.Append(", ");
                        names.Append(m.Name).Append(" (").Append(q.Callsign).Append(") ").Append(KindText(kind));
                    }

                    Casualty(m, kind, minute);
                    if (kind == CasualtyKind.Killed) killed++;
                    else evacuated++;
                }

                for (int k = 0; k < q.Definition.Men; k++)
                {
                    Soldier m = q.MemberAt(k);
                    if (m == null) continue;
                    if (m.Status == SoldierStatus.InTransit) ToReserve(m);
                    else if (m.Status == SoldierStatus.Wounded)
                    {
                        m.Squad = null;
                        m.Slot = -1;
                        ClearSlot(q, k);
                    }
                }

                FrontApproach post = q.Post;
                Detach(q);
                q.Post = post;
                q.Status = SquadStatus.Withdrawing;
                q.Remaining = TransitMinutes(s);
                q.Abandoned = true;
                q.Evaluate();
                abandoned++;
                routed++;
            }

            Touch();
            return routed;
        }

        /// <summary>Lugar de las bajas del asalto de recaptura en la relación de bajas (0.0.47).</summary>
        public const string AssaultPlace = "ASALTO DE RECAPTURA";

        /// <summary>
        /// Asalto de recaptura (0.0.47): cada hombre apto de la escuadra cae con la probabilidad
        /// <paramref name="loss"/> (muerto, evacuado o herido leve en las proporciones del contacto a corta
        /// distancia) y los que siguen en pie ganan la experiencia <paramref name="gain"/> y un combate.
        /// Suma las bajas en los contadores y las describe en <paramref name="names"/>.
        /// </summary>
        internal void Assault(Squad q, double loss, double gain, DeterministicRandom rng, long minute, long when, StringBuilder names, ref int killed, ref int evacuated, ref int wounded)
            => UnderFire(q, loss, gain, true, AssaultPlace, rng, minute, when, names, ref killed, ref evacuated, ref wounded);

        /// <summary>Lugar de las bajas de un escalón de evacuación en la relación de bajas (0.0.54).</summary>
        public const string EchelonPlace = "REPLIEGUE ESCALONADO";

        /// <summary>
        /// Escalón de una evacuación que sale bajo la presión del sector (0.0.54): cada hombre apto cae con
        /// la probabilidad <paramref name="loss"/>, en las proporciones del contacto a corta distancia.
        /// </summary>
        internal void Echelon(Squad q, double loss, DeterministicRandom rng, long minute, long when, StringBuilder names, ref int killed, ref int evacuated, ref int wounded)
            => UnderFire(q, loss, 0, false, EchelonPlace, rng, minute, when, names, ref killed, ref evacuated, ref wounded);

        private void UnderFire(Squad q, double loss, double gain, bool engage, string place, DeterministicRandom rng, long minute, long when, StringBuilder names, ref int killed, ref int evacuated, ref int wounded)
        {
            for (int k = 0; k < q.Members.Length; k++)
            {
                Soldier m = q.Members[k];
                if (m == null || m.Status != SoldierStatus.Fit) continue;
                if (loss > 0 && rng.NextDouble() < loss)
                {
                    CasualtyKind kind = Split(rng.NextDouble(), KilledShare, out bool saved);
                    if (saved) TotalSaved++;
                    Record(m, m.Post != null ? m.Post.Name : "TIRADOR", q, place, when, kind);
                    if (names != null)
                    {
                        if (names.Length > 0) names.Append(", ");
                        names.Append(m.Name).Append(" (").Append(q.Callsign).Append(") ").Append(KindText(kind));
                    }

                    Casualty(m, kind, minute);
                    if (kind == CasualtyKind.Killed) killed++;
                    else if (kind == CasualtyKind.Evacuated) evacuated++;
                    else wounded++;
                    continue;
                }

                if (!engage) continue;
                m.Experience += gain;
                m.Engagements++;
            }

            q.Evaluate();
            Touch();
        }

        /// <summary>
        /// Inicia el repliegue de una escuadra a Base Central con los hombres que tiene en pie: los
        /// reemplazos en camino vuelven a la reserva y los heridos reciben el alta en ella. Conserva el
        /// acceso que deja para los partes. Devuelve los reemplazos devueltos a la reserva.
        /// </summary>
        internal int BeginWithdrawal(Squad q, double minutes)
        {
            int recalled = 0;
            for (int k = 0; k < q.Definition.Men; k++)
            {
                Soldier m = q.MemberAt(k);
                if (m == null) continue;
                if (m.Status == SoldierStatus.InTransit)
                {
                    ToReserve(m);
                    recalled++;
                }
                else if (m.Status == SoldierStatus.Wounded)
                {
                    m.Squad = null;
                    m.Slot = -1;
                    ClearSlot(q, k);
                }
            }

            FrontApproach post = q.Post;
            Detach(q);
            q.Post = post;
            q.Status = SquadStatus.Withdrawing;
            q.Remaining = Math.Max(1, minutes);
            q.Evaluate();
            Touch();
            return recalled;
        }

        /// <summary>Media del factor de veteranía de los hombres de la reserva (0.9 si no queda nadie).</summary>
        public double ReserveFactor
        {
            get
            {
                double sum = 0;
                int n = 0;
                for (int i = 0; i < _soldiers.Count; i++)
                {
                    Soldier m = _soldiers[i];
                    if (m.Status != SoldierStatus.Reserve) continue;
                    sum += Soldier.Factor(m.Veterancy);
                    n++;
                }

                return n > 0 ? sum / n : Soldier.Factor(Veterancy.Novice);
            }
        }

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
            StringBuilder losses, StringBuilder alerts, out int killed, long when = 0, double lethality = 1)
        {
            killed = 0;
            Engage(s, a, close, breach);
            double exposure = breach ? BreachExposure : close ? 1 : DistantExposure;
            double expected = size * CasualtyRate * exposure * (1 - a.Defense * 0.6) * (1 - fire * 0.5) * CasualtyFactor * lethality * FatigueRisk(s, a, breach);
            if (expected <= 0 || Targets(s, a, breach) == 0) return 0;
            int n = (int)expected;
            if (rng.NextDouble() < expected - n) n++;
            int done = 0;
            for (int c = 0; c < n; c++)
            {
                int pool = Targets(s, a, breach);
                if (pool == 0) break;
                Soldier victim = Target(s, a, breach, rng.NextInt(pool));
                CasualtyKind kind = Split(rng.NextDouble(), breach ? BreachKilledShare : KilledShare, out bool saved);
                if (saved) TotalSaved++;
                Squad q = victim.Squad;
                string role = victim.Post.Name;
                Record(victim, role, q, breach ? InsideSector : a.Name, when, kind);
                if (losses.Length > 0) losses.Append(", ");
                losses.Append(victim.Name).Append(" (").Append(role).Append(" DE ").Append(q.Callsign).Append(") ").Append(KindText(kind));
                Casualty(victim, kind, minute, alerts);
                if (kind == CasualtyKind.Killed) killed++;
                done++;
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

        /// <summary>Riesgo de bajas por la fatiga (0.0.50) y la moral (0.0.58): media de las escuadras en posición expuestas, por sus hombres presentes.</summary>
        public static double FatigueRisk(FrontSector s, FrontApproach a, bool breach)
        {
            IReadOnlyList<Squad> pool = breach || a == null ? (IReadOnlyList<Squad>)s.SquadList : a.SquadList;
            double men = 0, risk = 0;
            for (int i = 0; i < pool.Count; i++)
            {
                Squad q = pool[i];
                if (q.Status != SquadStatus.Posted || q.Present == 0) continue;
                men += q.Present;
                risk += q.Present * q.FatigueRisk * q.MoraleRisk;
            }

            return men > 0 ? risk / men : 1;
        }

        /// <summary>Fatiga máxima de una escuadra (0.0.50).</summary>
        public const double MaxFatigue = 100;

        /// <summary>Aplica a la escuadra los efectos de su nivel de fatiga según el catálogo (sin recalcular su fuego).</summary>
        internal void ApplyFatigue(Squad q)
        {
            FatigueLevelDefinition def = Catalog.FatigueOf(q.FatigueLevel);
            q.FatigueFire = def != null ? def.Fire : 1;
            q.FatigueAmmo = def != null ? def.Ammo : 1;
            q.FatigueRisk = def != null ? def.Risk : 1;
        }

        /// <summary>Aplica a la escuadra los efectos de su nivel de moral según el catálogo (0.0.58; sin recalcular su fuego).</summary>
        internal void ApplyMorale(Squad q)
        {
            MoraleDefinition def = Catalog.MoraleOf(q.MoraleLevel);
            q.MoraleFire = def != null ? def.Fire : 1;
            q.MoraleRisk = def != null ? def.Risk : 1;
        }

        /// <summary>
        /// Golpe de una baja en la moral (0.0.58): a la escuadra del caído o herido y, si es muerto, a las demás
        /// escuadras de su sector.
        /// </summary>
        private void MoraleShock(Squad q, CasualtyKind kind)
        {
            MoraleDefinition f = Catalog.FrontMorale;
            if (f == null || q == null) return;
            q.Shock = Math.Min(f.ShockCap, q.Shock + (kind == CasualtyKind.Killed ? f.Killed : f.Wounded));
            if (kind != CasualtyKind.Killed || f.Comrade <= 0) return;
            IReadOnlyList<Squad> mates = q.Sector.Squads;
            for (int i = 0; i < mates.Count; i++)
            {
                Squad o = mates[i];
                if (o != q) o.Shock = Math.Min(f.ShockCap, o.Shock + f.Comrade);
            }
        }

        /// <summary>
        /// Un hombre cae por agotamiento (0.0.50): pasa al puesto de socorro como herido leve sin asiento
        /// en la relación de bajas y vuelve a su escuadra con el alta, a las <paramref name="minutes"/>.
        /// </summary>
        internal void Collapse(Soldier m, long minute, double minutes)
        {
            Squad q = m.Squad;
            m.Status = SoldierStatus.Wounded;
            m.Due = minute + (long)Math.Ceiling(minutes);
            if (q != null)
            {
                q.Collapsed++;
                q.Evaluate();
            }

            TotalCollapsed++;
            Touch();
        }

        internal void Casualty(Soldier victim, CasualtyKind kind, long minute, StringBuilder alerts = null)
        {
            Squad q = victim.Squad;
            int slot = victim.Slot;
            MoraleShock(q, kind);
            switch (kind)
            {
                case CasualtyKind.Killed:
                    q.Killed++;
                    TotalKilled++;
                    Remove(victim);
                    Succeed(q, slot, alerts);
                    break;
                case CasualtyKind.Evacuated:
                    q.Wounded++;
                    TotalEvacuated++;
                    Remove(victim);
                    Succeed(q, slot, alerts);
                    break;
                default:
                    q.Wounded++;
                    TotalWounded++;
                    victim.Status = SoldierStatus.Wounded;
                    victim.Due = minute + (long)Math.Ceiling(RecoveryMinutes);
                    break;
            }
        }

        /// <summary>
        /// Sucesión en el mando: si la plaza que queda vacante es la del jefe, la ocupa el hombre apto
        /// de más empleo con mando accidental que no sirve el arma; su plaza queda para un reemplazo.
        /// </summary>
        private void Succeed(Squad q, int slot, StringBuilder alerts)
        {
            if (slot < 0 || slot >= q.Members.Length || q.Definition.Slots[slot].Role != CrewRole.Leader || q.Members[slot] != null) return;
            Soldier heir = null;
            for (int k = 0; k < q.Members.Length; k++)
            {
                Soldier m = q.Members[k];
                CrewRole role = q.Definition.Slots[k].Role;
                if (m == null || m.Status != SoldierStatus.Fit || role == CrewRole.Gunner || role == CrewRole.Loader || role == CrewRole.Leader) continue;
                if (m.Rank == null || !m.Rank.Command) continue;
                if (heir == null || Squad.Senior(m, heir)) heir = m;
            }

            if (heir == null)
            {
                if (alerts == null) return;
                Soldier acting = null;
                for (int k = 0; k < q.Members.Length; k++)
                {
                    Soldier m = q.Members[k];
                    if (m == null || m.Status != SoldierStatus.Fit || m.Rank == null || !m.Rank.Command) continue;
                    if (acting == null || Squad.Senior(m, acting)) acting = m;
                }

                if (alerts.Length > 0) alerts.Append(". ");
                alerts.Append(q.Callsign).Append(": ");
                if (acting != null) alerts.Append(acting.Name).Append(" ASUME EL MANDO ACCIDENTAL SIN DEJAR SU PUESTO");
                else alerts.Append("SIN MANDO: NINGÚN CABO EN PIE EN LA ESCUADRA");
                return;
            }

            q.Members[heir.Slot] = null;
            q.Members[slot] = heir;
            heir.Slot = slot;
            TotalSuccessions++;
            if (alerts == null) return;
            if (alerts.Length > 0) alerts.Append(". ");
            alerts.Append(q.Callsign).Append(": ").Append(heir.Name).Append(" ASUME EL MANDO DE LA ESCUADRA");
        }

        /// <summary>Experiencia de los hombres en posición que reciben el contacto (y de los morteros del sector).</summary>
        private void Engage(FrontSector s, FrontApproach a, bool close, bool breach)
        {
            double gain = close || breach ? CloseGain : DistantGain;
            IReadOnlyList<Squad> pool = breach ? (IReadOnlyList<Squad>)s.SquadList : a.SquadList;
            for (int i = 0; i < pool.Count; i++) Gain(pool[i], gain, close || breach);
            if (breach) return;
            for (int i = 0; i < s.SquadList.Count; i++)
            {
                Squad q = s.SquadList[i];
                if (q.IsIndirect) Gain(q, SupportGain, false);
            }
        }

        private void Gain(Squad q, double gain, bool engaged)
        {
            if (q.Status != SquadStatus.Posted) return;
            bool changed = false;
            for (int k = 0; k < q.Members.Length; k++)
            {
                Soldier m = q.Members[k];
                if (m == null || m.Status != SoldierStatus.Fit) continue;
                Veterancy before = m.Veterancy;
                m.Experience += gain;
                if (engaged) m.Engagements++;
                changed |= m.Veterancy != before;
            }

            if (!changed) return;
            q.Evaluate();
            VeterancyChanged = true;
        }

        /// <summary>Jornada en línea (06:00): experiencia de todos los hombres aptos en posición. Devuelve si cambió alguna veteranía.</summary>
        internal bool Daily()
        {
            VeterancyChanged = false;
            for (int i = 0; i < _squads.Count; i++) Gain(_squads[i], DailyGain, false);
            bool changed = VeterancyChanged;
            VeterancyChanged = false;
            return changed;
        }

        private void Record(Soldier victim, string role, Squad q, string place, long when, CasualtyKind kind)
        {
            _register.Add(new CasualtyRecord(victim.Serial, victim.Name, role, q.Callsign, q.Sector.Callsign, place, when, kind, victim.Veterancy));
            if (_register.Count <= RegisterCap) return;
            int drop = 0;
            for (int i = 0; i < _register.Count; i++)
            {
                if (_register[i].Kind != CasualtyKind.Wounded) continue;
                drop = i;
                break;
            }

            _register.RemoveAt(drop);
        }

        /// <summary>Anota el alta de un herido leve en su asiento de la relación de bajas.</summary>
        internal void MarkRecovered(Soldier soldier)
        {
            for (int i = _register.Count - 1; i >= 0; i--)
            {
                CasualtyRecord r = _register[i];
                if (r.Serial != soldier.Serial || r.Kind != CasualtyKind.Wounded || r.Returned) continue;
                r.Returned = true;
                return;
            }
        }

        /// <summary>
        /// Junta de ascensos en campaña: cada hombre apto en una escuadra asciende un empleo si tiene
        /// la experiencia que exige y su plaza es de ese empleo o superior. Devuelve los ascensos y, si
        /// hay alguno, escribe en <paramref name="text"/> el parte con los doce primeros (0.0.96: los
        /// cuenta antes, porque un ascenso no cambia si otro hombre puede ascender, y así compone el
        /// parte entero en el búfer).
        /// </summary>
        internal int Promote(TextComposer text)
        {
            int due = 0;
            for (int i = 0; i < _soldiers.Count; i++) if (Promotion(_soldiers[i]) != null) due++;
            if (due == 0) return 0;
            text.Add("ASCENSOS EN CAMPAÑA (").Add(due).Add("): ");
            int promoted = 0;
            for (int i = 0; i < _soldiers.Count; i++)
            {
                Soldier m = _soldiers[i];
                RankDefinition next = Promotion(m);
                if (next == null) continue;
                string before = m.Name;
                m.Rank = next;
                promoted++;
                if (promoted <= 12)
                {
                    if (promoted > 1) text.Add("; ");
                    text.Add(before).Add(" (").Add(m.Squad.Callsign).Add(") A ").Add(next.Name);
                }
            }

            if (promoted > 12) text.Add("; Y ").Add(promoted - 12).Add(" MÁS");
            if (promoted > 0)
            {
                TotalPromoted += promoted;
                for (int i = 0; i < _squads.Count; i++) _squads[i].Evaluate();
                Touch();
            }

            return promoted;
        }

        /// <summary>El empleo al que asciende <paramref name="m"/> en la junta, o null si no asciende.</summary>
        private RankDefinition Promotion(Soldier m)
        {
            if (m.Status != SoldierStatus.Fit || m.Squad == null) return null;
            CrewSlotDefinition slot = m.Post;
            RankDefinition next = Catalog.NextRank(m.Rank);
            if (slot == null || next == null || slot.Rank == null || next.Grade > slot.Rank.Grade || m.Experience + 1e-9 < next.Experience) return null;
            return next;
        }

        /// <summary>
        /// Relación de bajas de las últimas 24 h hasta <paramref name="now"/> (segundos de campaña):
        /// muertos y evacuados con su filiación, heridos leves en número. Devuelve los muertos.
        /// </summary>
        internal int DailyCasualties(long now, TextComposer text)
        {
            long from = now - CampaignTime.SecondsPerDay;
            int killed = 0, evacuated = 0, wounded = 0;
            for (int i = 0; i < _register.Count; i++)
            {
                CasualtyRecord r = _register[i];
                if (r.Time <= from || r.Time > now) continue;
                if (r.Kind == CasualtyKind.Killed) killed++;
                else if (r.Kind == CasualtyKind.Evacuated) evacuated++;
                else wounded++;
            }

            text.Add("RELACIÓN DE BAJAS DE LAS ÚLTIMAS 24 H: ");
            if (killed + evacuated + wounded == 0)
            {
                text.Add("SIN BAJAS");
                return 0;
            }

            AppendKind(text, from, now, CasualtyKind.Killed, killed, killed == 1 ? " MUERTO" : " MUERTOS");
            if (evacuated > 0)
            {
                if (killed > 0) text.Add(". ");
                AppendKind(text, from, now, CasualtyKind.Evacuated, evacuated, evacuated == 1 ? " HERIDO GRAVE EVACUADO" : " HERIDOS GRAVES EVACUADOS");
            }

            if (wounded > 0)
            {
                if (killed + evacuated > 0) text.Add(". ");
                text.Add(wounded).Add(wounded == 1 ? " HERIDO LEVE EN EL PUESTO DE SOCORRO" : " HERIDOS LEVES EN EL PUESTO DE SOCORRO");
            }

            return killed;
        }

        private void AppendKind(TextComposer text, long from, long now, CasualtyKind kind, int count, string label)
        {
            if (count == 0) return;
            text.Add(count).Add(label).Add(": ");
            bool lead = true;
            for (int i = 0; i < _register.Count; i++)
            {
                CasualtyRecord r = _register[i];
                if (r.Kind != kind || r.Time <= from || r.Time > now) continue;
                if (!lead) text.Add("; ");
                lead = false;
                text.Add(r.Name).Add(", ").Add(r.Squad);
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
        internal int Allocate(FrontSector only, long minute, TextComposer text)
        {
            if (TakeReserve() == null) return 0;
            for (int i = 0; i < _dispatch.Length; i++)
            {
                _dispatch[i] = 0;
                _dispatchEta[i] = 0;
            }

            int sent = 0;
            int available = ReserveCount;
            FrontSector first = only ?? Priority;
            for (int level = 0; level <= 5 && available > 0; level++)
            {
                for (int order = -1; order < Perimeter.Sectors.Count && available > 0; order++)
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
                    for (int k = 0; k < s.SquadList.Count && available > 0; k++)
                    {
                        Squad q = s.SquadList[k];
                        if (q.Status == SquadStatus.Forming || q.Status == SquadStatus.Withdrawing || q.InOperation) continue;
                        for (int m = 0; m < q.Members.Length && available > 0; m++)
                        {
                            if (Criticality(q.Definition.Slots[m].Role) != level) continue;
                            Soldier held = q.Members[m];
                            if (held != null && held.Status != SoldierStatus.Wounded) continue;
                            Soldier next = TakeReserve(q.Definition.Slots[m]);
                            if (next == null)
                            {
                                available = 0;
                                break;
                            }

                            available--;
                            Place(next, q, m, SoldierStatus.InTransit, minute + (long)transit);
                            q.Evaluate();
                            sent++;
                            _dispatch[s.Definition.Index]++;
                            _dispatchEta[s.Definition.Index] = transit;
                        }
                    }
                }
            }

            if (sent == 0) return 0;
            TotalDispatched += sent;
            text.Add("REEMPLAZOS EN MARCHA: ");
            bool lead = true;
            for (int i = 0; i < _dispatch.Length; i++)
            {
                if (_dispatch[i] == 0) continue;
                if (!lead) text.Add(", ");
                lead = false;
                AddMinutes(text.Add(_dispatch[i]).Add(" A ").Add(Perimeter.Sectors[i].Callsign).Add(" (LLEGADA EN "), _dispatchEta[i]).Add(')');
            }

            int reserve = ReserveCount;
            text.Add(". RESERVA: ").Add(reserve).Add(reserve == 1 ? " HOMBRE" : " HOMBRES");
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
            int ncos = DailyNcos;
            double training = ReplacementExperience;
            RankDefinition corporal = Catalog.FirstCommandRank;
            for (int i = 0; i < received; i++)
            {
                if (i < ncos) NewSoldier(corporal, Math.Round((corporal != null ? corporal.Experience : 0) + training + _rng.Range(0, 2), 1));
                else NewSoldier(LowestRank, Math.Round(training + _rng.Range(0, 2), 1));
            }
            TotalReceived += received;
            TotalTurnedAway += turnedAway;
            if (incoming > 0) Touch();
            return received;
        }

        /// <summary>El mismo texto que <see cref="Minutes"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddMinutes(TextComposer into, double minutes)
        {
            double m = Math.Max(0, Math.Ceiling(minutes));
            if (m < 120) return into.Add(m, "0").Add(" MIN");
            double h = m / 60;
            return (h < 10 ? into.Add(h, "0.#") : into.Add(Math.Round(h), "0")).Add(" H");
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
            if (TotalSaved > 0) root.Set("saved", TotalSaved);
            root.Set("recovered", TotalRecovered);
            root.Set("received", TotalReceived);
            root.Set("turnedAway", TotalTurnedAway);
            root.Set("dispatched", TotalDispatched);
            root.Set("formed", TotalFormed);
            root.Set("withdrawn", TotalWithdrawn);
            root.Set("promoted", TotalPromoted);
            root.Set("successions", TotalSuccessions);
            if (TotalCollapsed != 0) root.Set("collapsed", TotalCollapsed);
            var squads = new JsonArray();
            foreach (Squad q in _squads)
            {
                JsonObject so = new JsonObject().Set("id", q.Id).Set("def", q.Definition.Id).Set("sector", q.Sector.Sector.Id).Set("number", q.Number)
                    .Set("post", q.Post != null ? q.Post.Definition.Id : string.Empty).Set("status", (int)q.Status).Set("remaining", q.Remaining)
                    .Set("killed", q.Killed).Set("wounded", q.Wounded).Set("silenced", q.Silenced).Set("emptied", q.Emptied);
                // Munición (0.0.45): solo lo que se aparta de la dotación completa; la carga repone el resto por defecto.
                if (q.Rounds != q.Definition.AmmoLoad) so.Set("rounds", q.Rounds);
                if (q.SideRounds != q.Definition.SideLoad) so.Set("side", q.SideRounds);
                if (q.WatchDebt != 0) so.Set("debt", q.WatchDebt);
                if (q.AmmoReported != AmmoStatus.Normal) so.Set("ammo", (int)q.AmmoReported);
                if (q.Owed != 0) so.Set("owed", q.Owed);
                if (q.SideOwed != 0) so.Set("sideOwed", q.SideOwed);
                if (q.Abandoned) so.Set("abandoned", true);
                if (q.Operation != 0) so.Set("op", q.Operation);
                // Fatiga (0.0.50).
                if (q.Fatigue != 0) so.Set("fat", q.Fatigue);
                if (q.FatigueLevel != FatigueLevel.Rested) so.Set("fl", (int)q.FatigueLevel);
                if (q.LineSince != -1) so.Set("ls", q.LineSince);
                if (q.LineContacts != 0) so.Set("lc", q.LineContacts);
                if (q.RestSince != -1) so.Set("rs", q.RestSince);
                if (q.Relieving != 0) so.Set("rl", q.Relieving);
                if (q.Collapsed != 0) so.Set("cl", q.Collapsed);
                // Moral (0.0.58).
                if (q.Morale != Squad.DefaultMorale) so.Set("mor", q.Morale);
                if (q.MoraleLevel != MoraleLevel.Steady) so.Set("ml", (int)q.MoraleLevel);
                if (q.MoraleTarget != Squad.DefaultMorale) so.Set("mt", q.MoraleTarget);
                if (q.Shock != 0) so.Set("shk", q.Shock);
                if (q.Lift != 0) so.Set("lift", q.Lift);
                if (q.MealUntil != -1) so.Set("meal", q.MealUntil);
                if (q.MealShare != 0) so.Set("ms", q.MealShare);
                squads.Add(so);
            }

            root.Set("squads", squads);
            var soldiers = new JsonArray();
            foreach (Soldier s in _soldiers)
            {
                soldiers.Add(new JsonObject().Set("n", s.Serial).Set("s", (int)s.Status).Set("q", s.Squad != null ? s.Squad.Id : 0).Set("k", s.Slot).Set("d", s.Due)
                    .Set("r", s.Returning).Set("g", s.Given).Set("a", s.Surname).Set("b", s.Surname2).Set("rk", s.Rank != null ? s.Rank.Id : string.Empty)
                    .Set("x", s.Experience).Set("e", s.Engagements));
            }

            root.Set("soldiers", soldiers);
            var register = new JsonArray();
            foreach (CasualtyRecord r in _register)
            {
                register.Add(new JsonObject().Set("n", r.Serial).Set("w", r.Name).Set("f", r.Role).Set("q", r.Squad).Set("s", r.Sector).Set("p", r.Place).Set("t", r.Time)
                    .Set("k", (int)r.Kind).Set("v", (int)r.Veterancy).Set("r", r.Returned));
            }

            root.Set("register", register);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            foreach (Squad q in _squads) Detach(q);
            _squads.Clear();
            _soldiers.Clear();
            _register.Clear();
            VeterancyChanged = false;
            AutoReplace = state.GetBool("auto", true);
            Priority = Perimeter.Find(state.GetString("priority", string.Empty));
            NextSerial = Math.Max(1, state.GetInt("nextSerial", 1));
            NextSquadId = Math.Max(1, state.GetInt("nextSquad", 1));
            TotalKilled = Math.Max(0, state.GetInt("killed", 0));
            TotalWounded = Math.Max(0, state.GetInt("wounded", 0));
            TotalEvacuated = Math.Max(0, state.GetInt("evacuated", 0));
            TotalSaved = Math.Max(0, state.GetInt("saved", 0));
            TotalRecovered = Math.Max(0, state.GetInt("recovered", 0));
            TotalReceived = Math.Max(0, state.GetInt("received", 0));
            TotalTurnedAway = Math.Max(0, state.GetInt("turnedAway", 0));
            TotalDispatched = Math.Max(0, state.GetInt("dispatched", 0));
            TotalFormed = Math.Max(0, state.GetInt("formed", 0));
            TotalWithdrawn = Math.Max(0, state.GetInt("withdrawn", 0));
            TotalPromoted = Math.Max(0, state.GetInt("promoted", 0));
            TotalSuccessions = Math.Max(0, state.GetInt("successions", 0));
            TotalCollapsed = Math.Max(0, state.GetInt("collapsed", 0));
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
                if (status < 0 || status > (int)SquadStatus.Resting) status = (int)SquadStatus.Posted;
                var q = new Squad(id, def, sector, Math.Max(1, o.GetInt("number", 1)))
                {
                    Status = (SquadStatus)status,
                    Remaining = Math.Max(0, o.GetDouble("remaining", 0)),
                    Killed = Math.Max(0, o.GetInt("killed", 0)),
                    Wounded = Math.Max(0, o.GetInt("wounded", 0)),
                    Silenced = o.GetBool("silenced", false),
                    Emptied = o.GetBool("emptied", false),
                    Rounds = Math.Max(0, o.GetInt("rounds", def.AmmoLoad)),
                    SideRounds = Math.Max(0, o.GetInt("side", def.SideLoad)),
                    WatchDebt = Math.Max(0, Math.Min(1, o.GetDouble("debt", 0))),
                    AmmoReported = (AmmoStatus)Math.Max(0, Math.Min((int)AmmoStatus.Dry, o.GetInt("ammo", 0))),
                    Owed = Math.Max(0, o.GetInt("owed", 0)),
                    SideOwed = Math.Max(0, o.GetInt("sideOwed", 0)),
                    Abandoned = o.GetBool("abandoned", false),
                    Operation = Math.Max(0, o.GetInt("op", 0)),
                    Fatigue = Math.Max(0, Math.Min(MaxFatigue, o.GetDouble("fat", 0))),
                    FatigueLevel = (FatigueLevel)Math.Max(0, Math.Min((int)FatigueLevel.Spent, o.GetInt("fl", 0))),
                    LineSince = Math.Max(-1, o.GetLong("ls", -1)),
                    LineContacts = Math.Max(0, o.GetInt("lc", 0)),
                    RestSince = Math.Max(-1, o.GetLong("rs", -1)),
                    Relieving = Math.Max(0, o.GetInt("rl", 0)),
                    Collapsed = Math.Max(0, o.GetInt("cl", 0)),
                    Morale = Math.Max(0, Math.Min(100, o.GetDouble("mor", Squad.DefaultMorale))),
                    MoraleLevel = (MoraleLevel)Math.Max(0, Math.Min((int)MoraleLevel.Excellent, o.GetInt("ml", (int)MoraleLevel.Steady))),
                    MoraleTarget = Math.Max(0, Math.Min(100, o.GetDouble("mt", Squad.DefaultMorale))),
                    Shock = Math.Max(0, o.GetDouble("shk", 0)),
                    Lift = Math.Max(0, o.GetDouble("lift", 0)),
                    MealUntil = Math.Max(-1, o.GetLong("meal", -1)),
                    MealShare = Math.Max(0, Math.Min(1, o.GetDouble("ms", 0))),
                };
                ApplyFatigue(q);
                ApplyMorale(q);
                NextSquadId = Math.Max(NextSquadId, id + 1);
                _squads.Add(q);
                if (q.Status == SquadStatus.Withdrawing)
                {
                    // De camino a Base Central: fuera de las listas del sector, conserva el acceso que dejó (partes y huella).
                    q.Post = def.Indirect ? null : Approach(sector, o.GetString("post", string.Empty));
                    continue;
                }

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
                string given = o.GetString("g", string.Empty), surname = o.GetString("a", string.Empty), surname2 = o.GetString("b", string.Empty);
                if (surname.Length == 0) Filiate(serial, out given, out surname, out surname2);
                string rankId = o.GetString("rk", string.Empty);
                RankDefinition rank;
                if (!Catalog.Ranks.TryGet(rankId, out rank)) rank = LowestRank;
                var s = new Soldier(serial, given, surname, surname2, rank)
                {
                    Experience = Math.Max(0, o.GetDouble("x", 0)),
                    Engagements = Math.Max(0, o.GetInt("e", 0)),
                };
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
            JsonArray register = state.GetArray("register", true);
            for (int i = 0; i < register.Count; i++)
            {
                JsonObject o = register[i].AsObject();
                int kind = o.GetInt("k", (int)CasualtyKind.Wounded);
                if (kind < 0 || kind > (int)CasualtyKind.Wounded) kind = (int)CasualtyKind.Wounded;
                int vet = o.GetInt("v", 0);
                if (vet < 0 || vet > (int)Veterancy.Veteran) vet = 0;
                _register.Add(new CasualtyRecord(o.GetInt("n", 0), o.GetString("w", string.Empty), o.GetString("f", string.Empty), o.GetString("q", string.Empty),
                    o.GetString("s", string.Empty), o.GetString("p", string.Empty), Math.Max(0, o.GetLong("t", 0)), (CasualtyKind)kind, (Veterancy)vet)
                { Returned = o.GetBool("r", false) });
            }

            Perimeter.Evaluate();
            Touch();
        }

        /// <summary>Filiación para un hombre guardado sin ella (partidas anteriores a 0.0.43), derivada de su número sin tocar el flujo de azar.</summary>
        private void Filiate(int serial, out string given, out string surname, out string surname2)
        {
            var rng = new DeterministicRandom((ulong)serial * 0x9E3779B97F4A7C15UL + 0x43);
            IReadOnlyList<string> g = Catalog.GivenNames, s = Catalog.Surnames;
            given = g.Count > 0 ? g[rng.NextInt(g.Count)] : string.Empty;
            surname = s.Count > 0 ? s[rng.NextInt(s.Count)] : "SIN FILIACIÓN";
            surname2 = s.Count > 1 ? s[rng.NextInt(s.Count)] : string.Empty;
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(AutoReplace).Add(Priority != null ? Priority.Sector.Id : string.Empty).Add(NextSerial).Add(NextSquadId).Add(TotalKilled).Add(TotalWounded)
                .Add(TotalEvacuated).Add(TotalSaved).Add(TotalRecovered).Add(TotalReceived).Add(TotalTurnedAway).Add(TotalDispatched).Add(TotalFormed).Add(TotalWithdrawn)
                .Add(TotalPromoted).Add(TotalSuccessions).Add(TotalCollapsed);
            hasher.Add(_squads.Count);
            for (int i = 0; i < _squads.Count; i++)
            {
                Squad q = _squads[i];
                hasher.Add(q.Id).Add(q.Definition.Id).Add(q.Sector.Sector.Id).Add(q.Number).Add(q.Post != null ? q.Post.Definition.Id : string.Empty).Add((int)q.Status)
                    .Add(q.Remaining).Add(q.Killed).Add(q.Wounded).Add(q.Silenced).Add(q.Emptied).Add(q.Rounds).Add(q.SideRounds).Add(q.WatchDebt).Add((int)q.AmmoReported).Add(q.Owed).Add(q.SideOwed).Add(q.Abandoned).Add(q.Operation)
                    .Add(q.Fatigue).Add((int)q.FatigueLevel).Add(q.LineSince).Add(q.LineContacts).Add(q.RestSince).Add(q.Relieving).Add(q.Collapsed)
                    .Add(q.Morale).Add((int)q.MoraleLevel).Add(q.MoraleTarget).Add(q.Shock).Add(q.Lift).Add(q.MealUntil).Add(q.MealShare);
            }

            hasher.Add(_soldiers.Count);
            for (int i = 0; i < _soldiers.Count; i++)
            {
                Soldier s = _soldiers[i];
                hasher.Add(s.Serial).Add((int)s.Status).Add(s.Squad != null ? s.Squad.Id : 0).Add(s.Slot).Add(s.Due).Add(s.Returning)
                    .Add(s.Rank != null ? s.Rank.Index : -1).Add(s.Experience).Add(s.Engagements).Add(s.Surname).Add(s.Surname2).Add(s.Given);
            }

            hasher.Add(_register.Count);
            for (int i = 0; i < _register.Count; i++)
            {
                CasualtyRecord r = _register[i];
                hasher.Add(r.Serial).Add(r.Name).Add(r.Squad).Add(r.Time).Add((int)r.Kind).Add((int)r.Veterancy).Add(r.Returned);
            }
        }
    }
}
