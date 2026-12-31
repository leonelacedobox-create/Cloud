using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Combat.Fatigue
{
    /// <summary>Resultado de una orden de descanso o relevo (0.0.50).</summary>
    public enum RotationResult : byte
    {
        Invalid = 0,

        /// <summary>Sin enlace con los sectores o sin control de fatiga.</summary>
        Locked = 1,

        Fallen = 2,

        /// <summary>La escuadra va con una fuerza de recaptura.</summary>
        Operation = 3,

        /// <summary>La escuadra no está en su puesto.</summary>
        NotPosted = 4,

        /// <summary>La escuadra no está en descanso.</summary>
        NotResting = 5,

        /// <summary>La escuadra ya releva o la relevan.</summary>
        Busy = 6,

        /// <summary>Sin escuadra en descanso del sector que pueda relevarla.</summary>
        NoReliever = 7,

        NoChange = 8,

        Done = 9,
    }

    /// <summary>Clase de un asiento del registro de rotación.</summary>
    public enum RotationKind : byte
    {
        /// <summary>Relevo en el puesto completado.</summary>
        Relief = 0,

        /// <summary>Pasa a descanso sin relevo.</summary>
        Rest = 1,

        /// <summary>Vuelve a su puesto tras el descanso.</summary>
        Return = 2,

        /// <summary>Hombres caídos por agotamiento.</summary>
        Collapse = 3,
    }

    /// <summary>Relevo en curso: una escuadra en descanso marcha al puesto de otra para ocuparlo (0.0.50).</summary>
    public sealed class ReliefOperation
    {
        public int Number { get; internal set; }

        public Squad Reliever { get; internal set; }

        public Squad Relieved { get; internal set; }

        public FrontSector Sector { get; internal set; }

        /// <summary>Acceso del relevo (null en el asentamiento de morteros).</summary>
        public FrontApproach Post { get; internal set; }

        public long StartAt { get; internal set; }

        public long DueAt { get; internal set; }

        /// <summary>Ordenado por la rotación automática.</summary>
        public bool Auto { get; internal set; }

        public string PostName => Post != null ? Post.Name : "EL ASENTAMIENTO DE MORTEROS";
    }

    /// <summary>Asiento del registro de rotación (12 últimos).</summary>
    public sealed class RotationRecord
    {
        public long Minute { get; internal set; }

        public string When { get; internal set; } = string.Empty;

        public RotationKind Kind { get; internal set; }

        public string Sector { get; internal set; } = string.Empty;

        public string Text { get; internal set; } = string.Empty;

        public bool Auto { get; internal set; }
    }

    /// <summary>Rotación de un sector: política automática, cuentas y fatiga media de las últimas 24 h.</summary>
    public sealed class SectorRotation
    {
        internal SectorRotation(FrontSector front)
        {
            Front = front;
        }

        public FrontSector Front { get; }

        /// <summary>Rotación automática de las escuadras del sector.</summary>
        public bool Auto { get; internal set; }

        public int Reliefs { get; internal set; }

        public int Rests { get; internal set; }

        public int Returns { get; internal set; }

        public int Collapses { get; internal set; }

        internal readonly double[] Ring = new double[24];

        /// <summary>Horas anotadas en el anillo (hasta 24).</summary>
        public int RingHours { get; internal set; }

        /// <summary>Fatiga media de las escuadras en posición hace <paramref name="hoursAgo"/> horas (0 la última hora cerrada); −1 sin dato.</summary>
        public double MeanAt(int hoursAgo, long hour)
        {
            if (hoursAgo < 0 || hoursAgo >= RingHours) return -1;
            long h = hour - 1 - hoursAgo;
            return Ring[(int)(((h % 24) + 24) % 24)];
        }
    }

    /// <summary>
    /// Fatiga y rotación de las escuadras del frente (0.0.50, servicio, guardado <c>cmb.fatigue</c>). La
    /// fatiga de cada escuadra (0–100) vive en la propia escuadra y se guarda con la guarnición; aquí está
    /// la dinámica: en su puesto tiende al equilibrio de la postura del sector (los turnos de descanso),
    /// los contactos la cargan, el descanso fuera del puesto la recupera; los efectos de cada nivel
    /// (fatigue.json) en el fuego, la munición, las bajas y las caídas por agotamiento; los relevos en el
    /// puesto, la rotación automática por sector, el registro y las cuentas.
    /// </summary>
    public sealed class FatigueState : ISaveParticipant, IStateHashContributor
    {
        public const string Callsign = "JEFATURA DE PERSONAL DEL PERÍMETRO";

        public const string RandomStream = "cmb.fatigue";

        /// <summary>Equilibrio de fatiga en su puesto por postura: turnos de guardia y descanso en la posición.</summary>
        public const double NormalEquilibrium = 30;

        public const double ReinforcedEquilibrium = 48;

        public const double MaximumEquilibrium = 66;

        /// <summary>Lo que añade la noche al equilibrio.</summary>
        public const double NightEquilibrium = 8;

        /// <summary>Puntos por hora con los que sube hacia el equilibrio.</summary>
        public const double RisePerHour = 2.5;

        /// <summary>Puntos por hora que recupera en su puesto por encima del equilibrio.</summary>
        public const double LineRecoveryPerHour = 1.2;

        /// <summary>Puntos por hora que recupera en descanso (de día; de noche 7).</summary>
        public const double RestPerHour = 9;

        public const double NightRestPerHour = 7;

        /// <summary>Descanso interrumpido: con un contacto en el sector en los últimos 30 min recupera la mitad.</summary>
        public const double DisturbedRest = 0.5;

        public const int DisturbMinutes = 30;

        /// <summary>Marcha (al puesto, en relevo o con una fuerza de recaptura).</summary>
        public const double MarchPerHour = 2;

        /// <summary>Asalto de recaptura.</summary>
        public const double AssaultPerHour = 8;

        /// <summary>Carga de un contacto a distancia: 0.8 + 0.06 por infectado.</summary>
        public const double DistantLoad = 0.8;

        public const double DistantPerInfected = 0.06;

        /// <summary>Carga de un contacto a corta distancia: 2.5 + 0.22 por infectado.</summary>
        public const double CloseLoad = 2.5;

        public const double ClosePerInfected = 0.22;

        /// <summary>Carga de una infiltración: 4 + 0.3 por infectado.</summary>
        public const double BreachLoad = 4;

        public const double BreachPerInfected = 0.3;

        /// <summary>Apoyo de los morteros del sector: 0.4 + 0.03 por infectado.</summary>
        public const double SupportLoad = 0.4;

        public const double SupportPerInfected = 0.03;

        /// <summary>La noche pesa más en cada contacto.</summary>
        public const double NightLoad = 1.25;

        /// <summary>Carga máxima de un contacto.</summary>
        public const double MaxLoad = 14;

        /// <summary>Minutos que tarda un relevo en el puesto.</summary>
        public const double ReliefMinutes = 15;

        /// <summary>Minutos que tarda una escuadra en descanso en volver a su puesto.</summary>
        public const double ReturnMinutes = 10;

        /// <summary>Minutos en el puesto de socorro de un hombre caído por agotamiento.</summary>
        public const double CollapseMinutes = 480;

        /// <summary>Cada cuántos minutos revisa la rotación automática.</summary>
        public const int AutoEvery = 10;

        /// <summary>Un relevo automático exige que el relevo tenga al menos 25 puntos menos.</summary>
        public const double FreshGap = 25;

        /// <summary>Sin contactos en este tiempo el sector admite descansos sin relevo.</summary>
        public const int QuietMinutes = 60;

        public const int MaxHistory = 12;

        public const int MaxReliefs = 12;

        private readonly List<SectorRotation> _sectors = new List<SectorRotation>();
        private readonly List<ReliefOperation> _reliefs = new List<ReliefOperation>();
        private readonly List<RotationRecord> _history = new List<RotationRecord>();

        public FatigueState(GameCatalog catalog, PerimeterState perimeter, GarrisonState garrison, ThreatState threat)
        {
            Catalog = catalog;
            Perimeter = perimeter;
            Garrison = garrison;
            Threat = threat;
            for (int i = 0; i < perimeter.Sectors.Count; i++) _sectors.Add(new SectorRotation(perimeter.Sectors[i]));
        }

        public GameCatalog Catalog { get; }

        public PerimeterState Perimeter { get; }

        public GarrisonState Garrison { get; }

        public ThreatState Threat { get; }

        public bool Configured => Catalog.FatigueLevels.Count == 5 && _sectors.Count > 0;

        public bool Active { get; internal set; }

        /// <summary>Minuto de campaña del último ciclo.</summary>
        public long Now { get; internal set; }

        /// <summary>De noche en el último ciclo.</summary>
        public bool Night { get; internal set; }

        public int NextNumber { get; internal set; } = 1;

        public int TotalReliefs { get; internal set; }

        public int TotalRests { get; internal set; }

        public int TotalReturns { get; internal set; }

        /// <summary>Órdenes de la rotación automática (relevos, descansos y vueltas).</summary>
        public int TotalAuto { get; internal set; }

        /// <summary>Hombres caídos por agotamiento (lo lleva la guarnición).</summary>
        public int TotalCollapses => Garrison.TotalCollapsed;

        /// <summary>Minutos-escuadra en posición cansada o peor desde el enlace (medida del desgaste del frente).</summary>
        public long TiredMinutes { get; internal set; }

        /// <summary>Minutos-escuadra en posición agotada o extenuada desde el enlace.</summary>
        public long ExhaustedMinutes { get; internal set; }

        public IReadOnlyList<SectorRotation> Sectors => _sectors;

        public IReadOnlyList<ReliefOperation> Reliefs => _reliefs;

        /// <summary>Registro de rotación, el más reciente primero.</summary>
        public IReadOnlyList<RotationRecord> History => _history;

        public int Revision { get; private set; }

        internal void Touch() => Revision++;

        public SectorRotation Of(FrontSector s)
        {
            for (int i = 0; i < _sectors.Count; i++) if (_sectors[i].Front == s) return _sectors[i];
            return null;
        }

        public SectorRotation Find(string sectorId)
        {
            FrontSector s = Perimeter.Find(sectorId);
            return s != null ? Of(s) : null;
        }

        // ---------------------------------------------------------------- Niveles

        public FatigueLevelDefinition Def(FatigueLevel level) => Catalog.FatigueOf(level);

        /// <summary>Nivel que corresponde a la fatiga sin histéresis.</summary>
        public FatigueLevel RawLevel(double fatigue)
        {
            FatigueLevel level = FatigueLevel.Rested;
            for (int i = 0; i <= (int)FatigueLevel.Spent; i++)
            {
                FatigueLevelDefinition d = Def((FatigueLevel)i);
                if (d != null && fatigue >= d.Floor - 1e-9) level = (FatigueLevel)i;
            }

            return level;
        }

        /// <summary>Nivel con histéresis: empeora al alcanzar el suelo; mejora al bajar del suelo menos el margen.</summary>
        public FatigueLevel LevelFor(double fatigue, FatigueLevel current)
        {
            FatigueLevel raw = RawLevel(fatigue);
            if (raw >= current) return raw;
            FatigueLevel level = current;
            while (level > raw)
            {
                FatigueLevelDefinition d = Def(level);
                if (d == null || fatigue < d.Floor - d.Margin - 1e-9) level--;
                else break;
            }

            return level;
        }

        /// <summary>Suelo de fatiga de un nivel (100 por encima del peor).</summary>
        public double FloorOf(FatigueLevel level)
        {
            if ((int)level > (int)FatigueLevel.Spent) return GarrisonState.MaxFatigue;
            FatigueLevelDefinition d = Def(level);
            return d != null ? d.Floor : GarrisonState.MaxFatigue;
        }

        /// <summary>Fatiga por debajo de la cual una escuadra vuelve a estar descansada.</summary>
        public double RestedBelow
        {
            get
            {
                FatigueLevelDefinition d = Def(FatigueLevel.Fit);
                return d != null ? d.Floor - d.Margin : 20;
            }
        }

        // ---------------------------------------------------------------- Dinámica

        /// <summary>Equilibrio de fatiga en su puesto con la postura del sector: el desgaste que absorben los turnos.</summary>
        public static double Equilibrium(FrontSector s, bool night)
        {
            double e = s.Posture == SectorPosture.Maximum ? MaximumEquilibrium : s.Posture == SectorPosture.Reinforced ? ReinforcedEquilibrium : NormalEquilibrium;
            return e + (night ? NightEquilibrium : 0);
        }

        /// <summary>El descanso en el sector se interrumpe con un contacto en los últimos 30 min.</summary>
        public bool Disturbed(FrontSector s) => s.LastContact >= 0 && Perimeter.Minute - s.LastContact < DisturbMinutes;

        /// <summary>Ritmo de la fatiga de la escuadra en puntos por hora, sin los contactos (positivo: se cansa).</summary>
        public double RatePerHour(Squad q, bool night)
        {
            switch (q.Status)
            {
                case SquadStatus.Posted:
                    {
                        double e = Equilibrium(q.Sector, night);
                        if (q.Fatigue < e - 1e-9) return RisePerHour;
                        return q.Fatigue > e + 1e-9 ? -LineRecoveryPerHour : 0;
                    }

                case SquadStatus.Resting:
                    return -(night ? NightRestPerHour : RestPerHour) * (Disturbed(q.Sector) ? DisturbedRest : 1);
                case SquadStatus.Moving:
                    return MarchPerHour;
                case SquadStatus.Assaulting:
                    return AssaultPerHour;
                default:
                    // En formación o de vuelta a Base Central: descansa.
                    return -RestPerHour;
            }
        }

        /// <summary>Avanza un minuto la fatiga de la escuadra. Devuelve el ritmo aplicado (puntos por hora).</summary>
        internal double Advance(Squad q, bool night)
        {
            double rate = RatePerHour(q, night);
            if (rate == 0) return 0;
            double f = q.Fatigue + rate / 60;
            if (q.Status == SquadStatus.Posted)
            {
                double e = Equilibrium(q.Sector, night);
                f = rate > 0 ? Math.Min(f, Math.Max(e, q.Fatigue)) : Math.Max(f, Math.Min(e, q.Fatigue));
            }

            q.Fatigue = Math.Max(0, Math.Min(GarrisonState.MaxFatigue, f));
            return rate;
        }

        /// <summary>
        /// Horas hasta el siguiente cambio de nivel al ritmo actual: en su puesto, hasta el siguiente nivel
        /// peor (infinito si no lo alcanza el equilibrio); en descanso, hasta quedar descansada.
        /// </summary>
        public double HoursToNext(Squad q, bool night)
        {
            double rate = RatePerHour(q, night);
            if (q.Status == SquadStatus.Resting)
            {
                double target = RestedBelow;
                if (q.Fatigue < target) return 0;
                return rate < -1e-9 ? (q.Fatigue - target) / -rate : double.PositiveInfinity;
            }

            if (rate <= 1e-9 || q.FatigueLevel >= FatigueLevel.Spent) return double.PositiveInfinity;
            double floor = FloorOf(q.FatigueLevel + 1);
            double cap = q.Status == SquadStatus.Posted ? Equilibrium(q.Sector, night) : GarrisonState.MaxFatigue;
            if (floor > cap + 1e-9) return double.PositiveInfinity;
            return Math.Max(0, (floor - q.Fatigue) / rate);
        }

        /// <summary>
        /// Esfuerzo que carga la fatiga de una escuadra (un contacto, un asalto, una orden del mando para
        /// el ejercicio). El nivel se revisa en el siguiente minuto.
        /// </summary>
        public void Strain(Squad q, double points)
        {
            if (q == null || points <= 0) return;
            q.Fatigue = Math.Min(GarrisonState.MaxFatigue, q.Fatigue + points);
            Touch();
        }

        /// <summary>Carga de un contacto para una escuadra en el acceso que lo recibe.</summary>
        public static double ContactLoad(int size, bool close, bool breach, bool night)
        {
            double load = breach ? BreachLoad + BreachPerInfected * size : close ? CloseLoad + ClosePerInfected * size : DistantLoad + DistantPerInfected * size;
            return Math.Min(MaxLoad, load * (night ? NightLoad : 1));
        }

        /// <summary>Carga para los morteros del sector que apoyan el contacto.</summary>
        public static double SupportLoadFor(int size, bool night) => Math.Min(MaxLoad, (SupportLoad + SupportPerInfected * size) * (night ? NightLoad : 1));

        /// <summary>
        /// Contacto resuelto por el mando del perímetro: carga la fatiga de las escuadras en posición del
        /// acceso (de todo el sector en una infiltración) y, a distancia o contra una masa, la de los
        /// morteros del sector.
        /// </summary>
        internal void Contact(FrontSector s, FrontApproach a, int size, bool close, bool breach, bool mass)
        {
            if (!Active || size <= 0) return;
            double load = ContactLoad(size, close, breach, Night);
            IReadOnlyList<Squad> pool = breach || a == null ? (IReadOnlyList<Squad>)s.SquadList : a.SquadList;
            for (int i = 0; i < pool.Count; i++)
            {
                Squad q = pool[i];
                if (q.Status != SquadStatus.Posted || q.IsIndirect) continue;
                q.Fatigue = Math.Min(GarrisonState.MaxFatigue, q.Fatigue + load);
                q.LineContacts++;
            }

            if (breach || (close && !mass)) return;
            double support = SupportLoadFor(size, Night);
            for (int i = 0; i < s.SquadList.Count; i++)
            {
                Squad q = s.SquadList[i];
                if (!q.IsIndirect || q.Status != SquadStatus.Posted) continue;
                q.Fatigue = Math.Min(GarrisonState.MaxFatigue, q.Fatigue + support);
                q.LineContacts++;
            }
        }

        // ---------------------------------------------------------------- Relevos y descansos

        /// <summary>Relevo en curso que releva a la escuadra, o null.</summary>
        public ReliefOperation ReliefOf(Squad relieved)
        {
            for (int i = 0; i < _reliefs.Count; i++) if (_reliefs[i].Relieved == relieved) return _reliefs[i];
            return null;
        }

        /// <summary>Relevo en curso que hace la escuadra, o null.</summary>
        public ReliefOperation ReliefBy(Squad reliever)
        {
            for (int i = 0; i < _reliefs.Count; i++) if (_reliefs[i].Reliever == reliever) return _reliefs[i];
            return null;
        }

        /// <summary>Puede relevar: misma clase de fuego (tiro directo o mortero).</summary>
        public static bool Compatible(Squad reliever, Squad relieved) => reliever != null && relieved != null && reliever.IsIndirect == relieved.IsIndirect;

        /// <summary>La escuadra en descanso del mismo sector más descansada que puede relevar a la indicada, o null.</summary>
        public Squad BestReliever(Squad relieved)
        {
            if (relieved == null) return null;
            Squad best = null;
            FrontSector s = relieved.Sector;
            for (int i = 0; i < s.SquadList.Count; i++)
            {
                Squad q = s.SquadList[i];
                if (q == relieved || q.Status != SquadStatus.Resting || q.InOperation || !Compatible(q, relieved) || ReliefBy(q) != null) continue;
                if (q.Fatigue >= relieved.Fatigue - 1e-9 || q.Present == 0) continue;
                if (best == null || q.Fatigue < best.Fatigue - 1e-9) best = q;
            }

            return best;
        }

        /// <summary>Otra escuadra en posición con fuego guarnece el mismo puesto (o, en morteros, el sector).</summary>
        public static bool PostKept(Squad q)
        {
            IReadOnlyList<Squad> pool = q.IsIndirect ? (IReadOnlyList<Squad>)q.Sector.SquadList : q.Post != null ? q.Post.SquadList : null;
            if (pool == null) return false;
            for (int i = 0; i < pool.Count; i++)
            {
                Squad o = pool[i];
                if (o != q && o.Status == SquadStatus.Posted && o.Manning > 0 && o.IsIndirect == q.IsIndirect) return true;
            }

            return false;
        }

        public RotationResult CheckRest(Squad q)
        {
            if (q == null) return RotationResult.Invalid;
            if (q.Sector.Fallen) return RotationResult.Fallen;
            if (q.InOperation) return RotationResult.Operation;
            if (q.Status == SquadStatus.Resting) return RotationResult.NoChange;
            if (q.Status != SquadStatus.Posted) return RotationResult.NotPosted;
            if (ReliefOf(q) != null) return RotationResult.Busy;
            return RotationResult.Done;
        }

        public RotationResult CheckReturn(Squad q)
        {
            if (q == null) return RotationResult.Invalid;
            if (q.Sector.Fallen) return RotationResult.Fallen;
            if (q.InOperation) return RotationResult.Operation;
            if (q.Status != SquadStatus.Resting) return q.Status == SquadStatus.Posted ? RotationResult.NoChange : RotationResult.NotResting;
            return RotationResult.Done;
        }

        public RotationResult CheckRelief(Squad relieved, Squad reliever)
        {
            if (relieved == null) return RotationResult.Invalid;
            if (relieved.Sector.Fallen) return RotationResult.Fallen;
            if (relieved.InOperation) return RotationResult.Operation;
            if (relieved.Status != SquadStatus.Posted) return RotationResult.NotPosted;
            if (ReliefOf(relieved) != null || ReliefBy(relieved) != null) return RotationResult.Busy;
            if (_reliefs.Count >= MaxReliefs) return RotationResult.Busy;
            if (reliever == null) return RotationResult.NoReliever;
            if (reliever == relieved || reliever.Sector != relieved.Sector || !Compatible(reliever, relieved)) return RotationResult.Invalid;
            if (reliever.InOperation) return RotationResult.Operation;
            if (reliever.Status != SquadStatus.Resting) return RotationResult.NotResting;
            if (ReliefBy(reliever) != null) return RotationResult.Busy;
            if (reliever.Present == 0) return RotationResult.NoReliever;
            return RotationResult.Done;
        }

        /// <summary>Pasa la escuadra a descanso. Devuelve el texto del parte.</summary>
        internal string Rest(Squad q, bool auto)
        {
            FrontApproach post = q.Post;
            double fatigue = q.Fatigue;
            q.Status = SquadStatus.Resting;
            q.RestSince = Now;
            q.LineSince = -1;
            q.LineContacts = 0;
            q.Evaluate();
            Perimeter.Evaluate();
            TotalRests++;
            if (auto) TotalAuto++;
            SectorRotation r = Of(q.Sector);
            if (r != null) r.Rests++;
            string where = post != null ? post.Name : "EL ASENTAMIENTO DE MORTEROS";
            string text = q.Sector.Callsign + ": " + q.Callsign + " (" + LevelName(q) + ", FATIGA " + Points(fatigue) + ") PASA A DESCANSO EN LA RETAGUARDIA DEL SECTOR"
                + (auto ? " POR LA ROTACIÓN AUTOMÁTICA" : string.Empty) + ". " + Kept(q, post);
            Record(RotationKind.Rest, q.Sector, q.Callsign + " A DESCANSO DESDE " + where + " CON FATIGA " + Points(fatigue), auto);
            Touch();
            return text;
        }

        private static string Kept(Squad q, FrontApproach post)
        {
            if (q.IsIndirect) return PostKept(q) ? "EL APOYO DE MORTERO SIGUE CON LAS DEMÁS PIEZAS" : "EL SECTOR QUEDA SIN APOYO DE MORTERO";
            if (post == null) return string.Empty;
            return "FUEGO EN " + post.Name + ": " + PerimeterState.Percent(post.Fire) + (post.Fire < PerimeterSystem.Unmanned ? ". ACCESO SIN GUARNECER" : string.Empty);
        }

        /// <summary>Devuelve la escuadra en descanso a su puesto. Devuelve el texto del parte.</summary>
        internal string Return(Squad q, bool auto, string why = null)
        {
            if (q.Post == null && !q.IsIndirect) Garrison.SetPost(q, GarrisonState.DefaultPost(q.Sector));
            double rested = q.RestSince >= 0 ? (Now - q.RestSince) / 60.0 : 0;
            q.Status = SquadStatus.Moving;
            q.Remaining = ReturnMinutes;
            q.RestSince = -1;
            q.Evaluate();
            TotalReturns++;
            if (auto) TotalAuto++;
            SectorRotation r = Of(q.Sector);
            if (r != null) r.Returns++;
            string where = q.Post != null ? q.Post.Name : "EL ASENTAMIENTO DE MORTEROS";
            Record(RotationKind.Return, q.Sector, q.Callsign + " VUELVE A " + where + " TRAS " + Hours(rested) + " DE DESCANSO, FATIGA " + Points(q.Fatigue), auto);
            Touch();
            return q.Sector.Callsign + ": " + q.Callsign + " (" + LevelName(q) + ", FATIGA " + Points(q.Fatigue) + ") VUELVE A SU PUESTO EN " + where + " TRAS "
                + Hours(rested) + " DE DESCANSO" + (why != null ? " " + why : auto ? " POR LA ROTACIÓN AUTOMÁTICA" : string.Empty) + ". EN POSICIÓN EN " + GarrisonState.Minutes(ReturnMinutes);
        }

        /// <summary>Ordena el relevo en el puesto. Devuelve el relevo.</summary>
        internal ReliefOperation Relieve(Squad relieved, Squad reliever, bool auto)
        {
            FrontApproach post = relieved.IsIndirect ? null : relieved.Post;
            if (!reliever.IsIndirect) Garrison.SetPost(reliever, post);
            reliever.Status = SquadStatus.Moving;
            reliever.Remaining = ReliefMinutes;
            reliever.RestSince = -1;
            reliever.Relieving = relieved.Id;
            reliever.Evaluate();
            var op = new ReliefOperation
            {
                Number = NextNumber++, Reliever = reliever, Relieved = relieved, Sector = relieved.Sector, Post = post, StartAt = Now, DueAt = Now + (long)ReliefMinutes, Auto = auto,
            };
            _reliefs.Add(op);
            if (auto) TotalAuto++;
            Touch();
            return op;
        }

        internal string OrderText(ReliefOperation op)
        {
            return op.Sector.Callsign + ": RELEVO EN " + op.PostName + (op.Auto ? " POR LA ROTACIÓN AUTOMÁTICA" : string.Empty) + ". " + op.Reliever.Callsign + " ("
                + LevelName(op.Reliever) + ", FATIGA " + Points(op.Reliever.Fatigue) + ") RELEVA A " + op.Relieved.Callsign + " (" + LevelName(op.Relieved) + ", FATIGA "
                + Points(op.Relieved.Fatigue) + "). EN POSICIÓN EN " + GarrisonState.Minutes(ReliefMinutes);
        }

        /// <summary>Completa el relevo: la escuadra relevada pasa a descanso. Devuelve el texto del parte.</summary>
        internal string Complete(ReliefOperation op)
        {
            _reliefs.Remove(op);
            Squad q = op.Relieved, by = op.Reliever;
            by.Relieving = 0;
            TotalReliefs++;
            SectorRotation r = Of(op.Sector);
            if (r != null) r.Reliefs++;
            string relieved;
            if (q.Status == SquadStatus.Posted && Garrison.Find(q.Id) == q)
            {
                double fatigue = q.Fatigue;
                double hours = q.LineSince >= 0 ? (Now - q.LineSince) / 60.0 : 0;
                int contacts = q.LineContacts;
                q.Status = SquadStatus.Resting;
                q.RestSince = Now;
                q.LineSince = -1;
                q.LineContacts = 0;
                q.Evaluate();
                Perimeter.Evaluate();
                relieved = q.Callsign + " (FATIGA " + Points(fatigue) + ", " + Hours(hours) + " EN POSICIÓN, " + contacts + (contacts == 1 ? " CONTACTO" : " CONTACTOS") + ") PASA A DESCANSO";
                Record(RotationKind.Relief, op.Sector, by.Callsign + " RELEVA A " + q.Callsign + " EN " + op.PostName + "; " + q.Callsign + " A DESCANSO CON FATIGA " + Points(fatigue), op.Auto);
            }
            else
            {
                relieved = q.Callsign + " YA NO ESTABA EN SU PUESTO";
                Record(RotationKind.Relief, op.Sector, by.Callsign + " OCUPA " + op.PostName + "; " + q.Callsign + " YA NO ESTABA EN SU PUESTO", op.Auto);
            }

            Touch();
            return op.Sector.Callsign + ": RELEVO COMPLETADO EN " + op.PostName + ". " + by.Callsign + " EN POSICIÓN (FATIGA " + Points(by.Fatigue) + "); " + relieved;
        }

        /// <summary>Anula un relevo sin completar.</summary>
        internal string Cancel(ReliefOperation op, string reason)
        {
            _reliefs.Remove(op);
            if (op.Reliever.Relieving == op.Relieved.Id) op.Reliever.Relieving = 0;
            Touch();
            return op.Sector.Callsign + ": RELEVO EN " + op.PostName + " ANULADO (" + op.Reliever.Callsign + " A " + op.Relieved.Callsign + "): " + reason;
        }

        internal void Record(RotationKind kind, FrontSector s, string text, bool auto)
        {
            _history.Insert(0, new RotationRecord { Minute = Now, When = ThreatState.When(Now), Kind = kind, Sector = s.Callsign, Text = text, Auto = auto });
            while (_history.Count > MaxHistory) _history.RemoveAt(_history.Count - 1);
        }

        // ---------------------------------------------------------------- Lecturas

        public string LevelName(Squad q)
        {
            FatigueLevelDefinition d = Def(q.FatigueLevel);
            return d != null ? d.Name : q.FatigueLevel.ToString().ToUpperInvariant();
        }

        /// <summary>Escuadras de todo el perímetro en su puesto con el nivel indicado.</summary>
        public int CountPosted(FatigueLevel level)
        {
            int n = 0;
            for (int i = 0; i < Garrison.Squads.Count; i++)
            {
                Squad q = Garrison.Squads[i];
                if (q.Status == SquadStatus.Posted && q.FatigueLevel == level) n++;
            }

            return n;
        }

        public int CountResting()
        {
            int n = 0;
            for (int i = 0; i < Garrison.Squads.Count; i++) if (Garrison.Squads[i].Status == SquadStatus.Resting) n++;
            return n;
        }

        /// <summary>La escuadra en posición más fatigada del sector (null sin escuadras en posición).</summary>
        public static Squad Worst(FrontSector s)
        {
            Squad worst = null;
            for (int i = 0; i < s.SquadList.Count; i++)
            {
                Squad q = s.SquadList[i];
                if (q.Status != SquadStatus.Posted) continue;
                if (worst == null || q.FatigueLevel > worst.FatigueLevel || (q.FatigueLevel == worst.FatigueLevel && q.Fatigue > worst.Fatigue + 1e-9)) worst = q;
            }

            return worst;
        }

        /// <summary>Fatiga media de las escuadras en posición del sector (0 sin ninguna).</summary>
        public static double Mean(FrontSector s)
        {
            double sum = 0;
            int n = 0;
            for (int i = 0; i < s.SquadList.Count; i++)
            {
                Squad q = s.SquadList[i];
                if (q.Status != SquadStatus.Posted) continue;
                sum += q.Fatigue;
                n++;
            }

            return n > 0 ? sum / n : 0;
        }

        /// <summary>Anota en el anillo de 24 h la fatiga media de cada sector (cada hora en punto).</summary>
        internal void Hourly(long hour)
        {
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorRotation r = _sectors[i];
                r.Ring[(int)(((hour - 1) % 24 + 24) % 24)] = Math.Round(Mean(r.Front) * 10) / 10;
                if (r.RingHours < 24) r.RingHours++;
            }
        }

        /// <summary>"FATIGA DE LA GUARNICIÓN: 18 OPERATIVAS O MEJOR, 3 CANSADAS, 1 AGOTADA, 0 EXTENUADAS; 2 EN DESCANSO, 1 RELEVO EN CURSO…".</summary>
        public string SitrepClause()
        {
            if (!Active) return string.Empty;
            int good = CountPosted(FatigueLevel.Rested) + CountPosted(FatigueLevel.Fit), tired = CountPosted(FatigueLevel.Tired), exhausted = CountPosted(FatigueLevel.Exhausted),
                spent = CountPosted(FatigueLevel.Spent), resting = CountResting();
            var sb = new StringBuilder("FATIGA DE LA GUARNICIÓN: ", 200);
            sb.Append(good).Append(" EN POSICIÓN OPERATIVAS O MEJOR, ").Append(tired).Append(tired == 1 ? " CANSADA, " : " CANSADAS, ").Append(exhausted)
                .Append(exhausted == 1 ? " AGOTADA, " : " AGOTADAS, ").Append(spent).Append(spent == 1 ? " EXTENUADA; " : " EXTENUADAS; ").Append(resting).Append(" EN DESCANSO");
            if (_reliefs.Count > 0) sb.Append(", ").Append(_reliefs.Count).Append(_reliefs.Count == 1 ? " RELEVO EN CURSO" : " RELEVOS EN CURSO");
            if (TotalReliefs + TotalRests + TotalCollapses > 0)
            {
                sb.Append(". DESDE EL ENLACE ").Append(TotalReliefs).Append(TotalReliefs == 1 ? " RELEVO, " : " RELEVOS, ").Append(TotalRests).Append(TotalRests == 1 ? " DESCANSO" : " DESCANSOS")
                    .Append(" Y ").Append(TotalCollapses).Append(TotalCollapses == 1 ? " BAJA POR AGOTAMIENTO" : " BAJAS POR AGOTAMIENTO");
            }

            int auto = 0;
            for (int i = 0; i < _sectors.Count; i++) if (_sectors[i].Auto) auto++;
            sb.Append(". ROTACIÓN AUTOMÁTICA EN ").Append(auto).Append(auto == 1 ? " SECTOR" : " SECTORES");
            return sb.ToString();
        }

        public static string Points(double fatigue) => Math.Round(fatigue).ToString("0", CultureInfo.InvariantCulture);

        /// <summary>El mismo texto que <see cref="Points"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.85).</summary>
        public static TextComposer AddPoints(TextComposer into, double fatigue) => into.Add(Math.Round(fatigue), "0");

        /// <summary>El mismo texto que <see cref="Hours"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.85).</summary>
        public static TextComposer AddHours(TextComposer into, double hours)
        {
            if (hours < 1) return into.Add(Math.Max(0, Math.Round(hours * 60)), "0").Add(" MIN");
            return (hours < 10 ? into.Add(Math.Round(hours, 1), "0.#") : into.Add(Math.Round(hours), "0")).Add(" H");
        }

        public static string Hours(double hours)
        {
            if (hours < 1) return Math.Max(0, Math.Round(hours * 60)).ToString("0", CultureInfo.InvariantCulture) + " MIN";
            return (hours < 10 ? Math.Round(hours, 1).ToString("0.#", CultureInfo.InvariantCulture) : Math.Round(hours).ToString("0", CultureInfo.InvariantCulture)) + " H";
        }

        // ---------------------------------------------------------------- Persistencia

        public string SaveKey => "cmb.fatigue";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            root.Set("active", Active).Set("now", Now).Set("night", Night).Set("next", NextNumber);
            if (TotalReliefs + TotalRests + TotalReturns > 0) root.Set("relieved", TotalReliefs).Set("rests", TotalRests).Set("returns", TotalReturns).Set("auto", TotalAuto);
            if (TiredMinutes > 0) root.Set("tired", TiredMinutes).Set("exhausted", ExhaustedMinutes);
            var sectors = new JsonArray();
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorRotation r = _sectors[i];
                var ring = new JsonArray();
                for (int k = 0; k < r.Ring.Length; k++) ring.Add(r.Ring[k]);
                sectors.Add(new JsonObject().Set("s", r.Front.Sector.Id).Set("auto", r.Auto).Set("r", r.Reliefs).Set("d", r.Rests).Set("v", r.Returns).Set("c", r.Collapses)
                    .Set("h", r.RingHours).Set("ring", ring));
            }

            root.Set("sectors", sectors);
            var reliefs = new JsonArray();
            for (int i = 0; i < _reliefs.Count; i++)
            {
                ReliefOperation op = _reliefs[i];
                reliefs.Add(new JsonObject().Set("n", op.Number).Set("by", op.Reliever.Id).Set("q", op.Relieved.Id).Set("a", op.StartAt).Set("d", op.DueAt).Set("auto", op.Auto));
            }

            root.Set("reliefs", reliefs);
            var history = new JsonArray();
            for (int i = 0; i < _history.Count; i++)
            {
                RotationRecord h = _history[i];
                history.Add(new JsonObject().Set("m", h.Minute).Set("w", h.When).Set("k", (int)h.Kind).Set("s", h.Sector).Set("t", h.Text).Set("auto", h.Auto));
            }

            root.Set("history", history);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            _reliefs.Clear();
            _history.Clear();
            Active = state.GetBool("active", false);
            Now = state.GetLong("now", 0);
            Night = state.GetBool("night", false);
            NextNumber = Math.Max(1, state.GetInt("next", 1));
            TotalReliefs = Math.Max(0, state.GetInt("relieved", 0));
            TotalRests = Math.Max(0, state.GetInt("rests", 0));
            TotalReturns = Math.Max(0, state.GetInt("returns", 0));
            TotalAuto = Math.Max(0, state.GetInt("auto", 0));
            TiredMinutes = Math.Max(0, state.GetLong("tired", 0));
            ExhaustedMinutes = Math.Max(0, state.GetLong("exhausted", 0));
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorRotation r = _sectors[i];
                r.Auto = false;
                r.Reliefs = r.Rests = r.Returns = r.Collapses = r.RingHours = 0;
                Array.Clear(r.Ring, 0, r.Ring.Length);
            }

            JsonArray sectors = state.GetArray("sectors", true);
            for (int i = 0; i < sectors.Count; i++)
            {
                JsonObject o = sectors[i].AsObject();
                SectorRotation r = Find(o.GetString("s", string.Empty));
                if (r == null)
                {
                    context?.Warn("SECTOR DESCARTADO DE LA ROTACIÓN: " + o.GetString("s", string.Empty));
                    continue;
                }

                r.Auto = o.GetBool("auto", false);
                r.Reliefs = Math.Max(0, o.GetInt("r", 0));
                r.Rests = Math.Max(0, o.GetInt("d", 0));
                r.Returns = Math.Max(0, o.GetInt("v", 0));
                r.Collapses = Math.Max(0, o.GetInt("c", 0));
                r.RingHours = Math.Max(0, Math.Min(24, o.GetInt("h", 0)));
                JsonArray ring = o.GetArray("ring", true);
                for (int k = 0; k < ring.Count && k < r.Ring.Length; k++) r.Ring[k] = ring[k].AsDouble();
            }

            JsonArray reliefs = state.GetArray("reliefs", true);
            for (int i = 0; i < reliefs.Count; i++)
            {
                JsonObject o = reliefs[i].AsObject();
                Squad by = Garrison.Find(o.GetInt("by", 0)), q = Garrison.Find(o.GetInt("q", 0));
                if (by == null || q == null || by.Sector != q.Sector)
                {
                    context?.Warn("RELEVO DESCARTADO AL CARGAR: " + o.GetInt("n", 0));
                    if (by != null) by.Relieving = 0;
                    continue;
                }

                _reliefs.Add(new ReliefOperation
                {
                    Number = o.GetInt("n", 0), Reliever = by, Relieved = q, Sector = q.Sector, Post = q.IsIndirect ? null : by.Post, StartAt = o.GetLong("a", 0),
                    DueAt = o.GetLong("d", 0), Auto = o.GetBool("auto", false),
                });
            }

            JsonArray history = state.GetArray("history", true);
            for (int i = 0; i < history.Count && _history.Count < MaxHistory; i++)
            {
                JsonObject o = history[i].AsObject();
                int kind = o.GetInt("k", 0);
                _history.Add(new RotationRecord
                {
                    Minute = o.GetLong("m", 0), When = o.GetString("w", string.Empty), Kind = (RotationKind)Math.Max(0, Math.Min((int)RotationKind.Collapse, kind)),
                    Sector = o.GetString("s", string.Empty), Text = o.GetString("t", string.Empty), Auto = o.GetBool("auto", false),
                });
            }

            Touch();
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Active).Add(Now).Add(Night).Add(NextNumber).Add(TotalReliefs).Add(TotalRests).Add(TotalReturns).Add(TotalAuto).Add(TiredMinutes).Add(ExhaustedMinutes);
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorRotation r = _sectors[i];
                hasher.Add(r.Auto).Add(r.Reliefs).Add(r.Rests).Add(r.Returns).Add(r.Collapses).Add(r.RingHours);
                for (int k = 0; k < r.Ring.Length; k++) hasher.Add(r.Ring[k]);
            }

            hasher.Add(_reliefs.Count);
            for (int i = 0; i < _reliefs.Count; i++)
            {
                ReliefOperation op = _reliefs[i];
                hasher.Add(op.Number).Add(op.Reliever.Id).Add(op.Relieved.Id).Add(op.StartAt).Add(op.DueAt).Add(op.Auto);
            }

            hasher.Add(_history.Count);
            for (int i = 0; i < _history.Count; i++) hasher.Add(_history[i].Minute).Add((int)_history[i].Kind).Add(_history[i].Text);
        }
    }
}
