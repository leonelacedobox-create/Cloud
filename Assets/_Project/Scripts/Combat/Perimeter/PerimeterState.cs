using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Combat.Garrison;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Combat.Perimeter
{
    /// <summary>Postura de la guarnición de un sector (0.0.41).</summary>
    public enum SectorPosture : byte
    {
        /// <summary>Vigilancia por turnos; obras a ritmo normal.</summary>
        Normal = 0,

        /// <summary>Doble turno en las posiciones de tiro y fuego a mayor distancia.</summary>
        Reinforced = 1,

        /// <summary>Toda la guarnición en posiciones de tiro; las obras quedan a medio ritmo.</summary>
        Maximum = 2,
    }

    /// <summary>Clase de obra de fortificación.</summary>
    public enum FortificationJobKind : byte
    {
        Repair = 0,
        Build = 1,
    }

    /// <summary>Posición de fortificación de un sector con su integridad.</summary>
    public sealed class FieldPosition
    {
        internal FieldPosition(FieldPositionDefinition definition, FrontSector sector, FrontApproach approach)
        {
            Definition = definition;
            Sector = sector;
            Approach = approach;
            Built = definition.Built;
            Integrity = definition.Built ? definition.Integrity : 0;
        }

        public FieldPositionDefinition Definition { get; }

        public FrontSector Sector { get; }

        public FrontApproach Approach { get; }

        public string Name => Definition.Name;

        public bool Built { get; internal set; }

        /// <summary>Puntos de integridad actuales (0 sin construir).</summary>
        public double Integrity { get; internal set; }

        public double MaxIntegrity => Definition.Integrity;

        /// <summary>Estado (0–1) de una posición construida; 0 sin construir.</summary>
        public double Condition => Built ? Math.Max(0, Math.Min(1, Integrity / Definition.Integrity)) : 0;

        /// <summary>Construida pero con la integridad a cero: no aporta nada hasta repararla.</summary>
        public bool Disabled => Built && Integrity <= 1e-9;

        /// <summary>Valor táctico efectivo: el de catálogo por el estado.</summary>
        public double Effective => Definition.Rating * Condition;

        /// <summary>Aviso de integridad por debajo de la mitad emitido (se rearma al 75 %).</summary>
        public bool Warned { get; internal set; }

        /// <summary>Obra en curso o en cola sobre la posición (null sin obra).</summary>
        public FortificationJob Job { get; internal set; }

        /// <summary>Puntos perdidos en la campaña.</summary>
        public double TotalWear { get; internal set; }

        public FieldPositionRole Role => Definition.Role;
    }

    /// <summary>Acceso al perímetro de un sector con sus valores calculados.</summary>
    public sealed class FrontApproach
    {
        private readonly List<FieldPosition> _positions = new List<FieldPosition>();
        private readonly List<Squad> _squads = new List<Squad>();

        internal FrontApproach(ApproachDefinition definition, FrontSector sector)
        {
            Definition = definition;
            Sector = sector;
        }

        public ApproachDefinition Definition { get; }

        public FrontSector Sector { get; }

        public string Name => Definition.Name;

        public IReadOnlyList<FieldPosition> Positions => _positions;

        internal List<FieldPosition> PositionList => _positions;

        /// <summary>Escuadras de tiro directo con puesto en el acceso (en posición o en camino; 0.0.42).</summary>
        public IReadOnlyList<Squad> Squads => _squads;

        internal List<Squad> SquadList => _squads;

        /// <summary>Protección y campo de tiro de las posiciones de tiro (0–1).</summary>
        public double Defense { get; internal set; }

        /// <summary>Fuego de las escuadras en posición y del apoyo indirecto del sector contra grupos corrientes (0–1; 0.0.42).</summary>
        public double SquadFire { get; internal set; }

        /// <summary>Fuego de las escuadras y del apoyo indirecto contra masas (0–1; 0.0.42).</summary>
        public double SquadMassFire { get; internal set; }

        /// <summary>Fuego efectivo del acceso: el de las escuadras, mejor desde posiciones (0–1; 0.0.42).</summary>
        public double Fire { get; internal set; }

        /// <summary>Fuego efectivo del acceso contra masas (0–1; 0.0.42).</summary>
        public double MassFire { get; internal set; }

        /// <summary>Fuego de las escuadras contra acorazados, sin la protección de las posiciones (0.0.44).</summary>
        public double SquadArmorFire { get; internal set; }

        /// <summary>Fuego efectivo contra acorazados (0.0.44).</summary>
        public double ArmorFire { get; internal set; }

        /// <summary>
        /// Fuego efectivo de las escuadras del acceso sin el apoyo indirecto del sector (0.0.91): el que recibe un
        /// grupo disperso que llega sin detectar a corta distancia, al que los morteros no tiran.
        /// </summary>
        public double DirectFire { get; internal set; }

        /// <summary>Fuego directo del acceso contra acorazados, sin el apoyo indirecto (0.0.91).</summary>
        public double DirectArmorFire { get; internal set; }

        /// <summary>Grupos de la oleada en curso que ya han llegado a este acceso: saturan su fuego (0.0.44, no se guarda).</summary>
        internal int WaveHits { get; set; }

        /// <summary>Hombres en posición en el acceso.</summary>
        public int Manned { get; internal set; }

        /// <summary>Retención de los obstáculos (0–1).</summary>
        public double Obstacle { get; internal set; }

        /// <summary>Probabilidad de detectar a distancia un grupo de día (0–1).</summary>
        public double Watch { get; internal set; }

        /// <summary>Probabilidad de detectarlo de noche, con la iluminación del acceso (0–1).</summary>
        public double NightWatch { get; internal set; }

        /// <summary>Iluminación de los proyectores del acceso (0–1).</summary>
        public double Lighting { get; internal set; }

        /// <summary>Solidez del acceso: 60 % fuego efectivo y 40 % obstáculos.</summary>
        public double Strength { get; internal set; }

        /// <summary>El acceso da a un flanco cuyo sector está débil.</summary>
        public bool FlankExposed { get; internal set; }

        /// <summary>El sector del flanco al que da el acceso ha caído (0.0.46): presión mucho mayor.</summary>
        public bool FlankFallen { get; internal set; }

        /// <summary>Multiplicador del peso del acceso en el reparto de los contactos por su flanco (1 sin exposición).</summary>
        public double FlankFactor { get; internal set; } = 1;

        public int Contacts { get; internal set; }

        public int CloseContacts { get; internal set; }
    }

    /// <summary>Obra de fortificación en un sector: construcción con material de Base Central o reparación.</summary>
    public sealed class FortificationJob
    {
        internal FortificationJob(int id, FortificationJobKind kind, FieldPosition position, bool auto)
        {
            Id = id;
            Kind = kind;
            Position = position;
            Auto = auto;
        }

        public int Id { get; }

        public FortificationJobKind Kind { get; }

        public FieldPosition Position { get; }

        public FrontSector Sector => Position.Sector;

        /// <summary>Reparación abierta por el mantenimiento automático del sector.</summary>
        public bool Auto { get; }

        /// <summary>Minutos de traslado del material desde Base Central que faltan (construcción).</summary>
        public double TransitMinutes { get; internal set; }

        /// <summary>Minutos de trabajo hechos (construcción) o puntos repuestos (reparación).</summary>
        public double Progress { get; internal set; }

        /// <summary>Minutos de trabajo totales (construcción) o puntos a reponer (reparación).</summary>
        public double Total { get; internal set; }

        /// <summary>Una sección de zapadores trabaja en ella en este ciclo.</summary>
        public bool Working { get; internal set; }

        public bool InTransit => TransitMinutes > 1e-9;

        public double Fraction => Total > 1e-9 ? Math.Max(0, Math.Min(1, Progress / Total)) : 1;
    }

    /// <summary>Contacto reciente en el perímetro, para el panel.</summary>
    public sealed class PerimeterContact
    {
        public PerimeterContact(long minute, string sector, string approach, int size, bool close, string damage, string losses = null, string what = null, int wave = 0)
        {
            What = what ?? string.Empty;
            Wave = wave;
            Minute = minute;
            Sector = sector ?? string.Empty;
            Approach = approach ?? string.Empty;
            Size = size;
            Close = close;
            Damage = damage ?? string.Empty;
            Losses = losses ?? string.Empty;
        }

        public long Minute { get; }

        public string Sector { get; }

        public string Approach { get; }

        public int Size { get; }

        public bool Close { get; }

        public string Damage { get; }

        /// <summary>Bajas de la guarnición en el contacto (vacío sin bajas; 0.0.42).</summary>
        public string Losses { get; }

        /// <summary>El grupo: "GRUPO DE 6 CORREDORES", "MASA DE 30 INFECTADOS" (0.0.44; vacío en partidas anteriores).</summary>
        public string What { get; }

        /// <summary>Oleada de horda del contacto (0 si es un contacto ordinario; 0.0.44).</summary>
        public int Wave { get; }
    }

    /// <summary>Sector del perímetro con sus accesos, posiciones, obras y postura.</summary>
    public sealed class FrontSector
    {
        private readonly List<Squad> _squads = new List<Squad>();
        private readonly List<FrontApproach> _approaches = new List<FrontApproach>();
        private readonly List<FieldPosition> _positions = new List<FieldPosition>();
        private readonly List<FortificationJob> _jobs = new List<FortificationJob>();

        internal FrontSector(PerimeterDefinition definition)
        {
            Definition = definition;
            Sector = definition.Sector;
            PostureSource = "cmb.posture." + definition.Sector.Id;
            WatchStat = StatKeys.SectorWatch(definition.Sector.Id);
            WarningStat = StatKeys.SectorWarning(definition.Sector.Id);
            for (int i = 0; i < definition.Approaches.Count; i++) _approaches.Add(new FrontApproach(definition.Approaches[i], this));
            for (int i = 0; i < definition.Positions.Count; i++)
            {
                FieldPositionDefinition p = definition.Positions[i];
                FrontApproach approach = _approaches[p.Approach.Index];
                var position = new FieldPosition(p, this, approach);
                _positions.Add(position);
                approach.PositionList.Add(position);
            }
        }

        public PerimeterDefinition Definition { get; }

        public SectorDefinition Sector { get; }

        public string Callsign => Sector.Callsign;

        public IReadOnlyList<FrontApproach> Approaches => _approaches;

        public IReadOnlyList<FieldPosition> Positions => _positions;

        /// <summary>Obras del sector en orden de prioridad.</summary>
        public IReadOnlyList<FortificationJob> Jobs => _jobs;

        /// <summary>Escuadras de la guarnición del sector, por número (0.0.42).</summary>
        public IReadOnlyList<Squad> Squads => _squads;

        internal List<Squad> SquadList => _squads;

        /// <summary>Hombres de la guarnición en posición en el sector.</summary>
        public int Manned { get; internal set; }

        /// <summary>Plazas de hombre de las escuadras del sector (plantillas completas).</summary>
        public int Establishment { get; internal set; }

        /// <summary>Apoyo del fuego indirecto del sector sobre cada acceso (0–1).</summary>
        public double IndirectFire { get; internal set; }

        internal List<FortificationJob> JobList => _jobs;

        internal string PostureSource { get; }

        /// <summary>Vigilancia propia del sector en el registro de modificadores (0.0.67, reconocimiento).</summary>
        public string WatchStat { get; }

        /// <summary>Horas de preaviso de horda propias del sector en el registro de modificadores (0.0.67, reconocimiento).</summary>
        public string WarningStat { get; }

        public SectorPosture Posture { get; internal set; }

        /// <summary>Los zapadores reparan solos las posiciones por debajo del 70 %.</summary>
        public bool AutoRepair { get; internal set; } = true;

        /// <summary>Solidez del sector: media de la solidez de sus accesos ponderada por su exposición.</summary>
        public double Solidity { get; internal set; }

        /// <summary>Integridad de las posiciones construidas (0–1).</summary>
        public double Integrity { get; internal set; }

        /// <summary>Acceso de menor solidez.</summary>
        public FrontApproach Weakest { get; internal set; }

        /// <summary>Algún sector vecino está débil: más presión sobre los accesos de ese lado.</summary>
        public bool FlankExposed { get; internal set; }

        /// <summary>
        /// Sector débil: deja expuestos los flancos de sus vecinos. Entra por debajo de
        /// <see cref="PerimeterState.WeakSolidity"/> y sale al recuperar <see cref="PerimeterState.WeakRecovery"/>.
        /// </summary>
        public bool Weak { get; internal set; }

        /// <summary>Estado del sector (0.0.46): lo fija el estado de integridad de los sectores.</summary>
        public SectorStatus Status { get; internal set; }

        /// <summary>Sector caído: sin guarnición, sin contactos propios y con los flancos de sus vecinos expuestos.</summary>
        public bool Fallen => Status == SectorStatus.Fallen;

        /// <summary>Multiplicador de los contactos del sector por la presión de sus vecinos caídos (1 sin ninguno).</summary>
        public double Pressure { get; internal set; } = 1;

        /// <summary>
        /// Atracción de infectados por la explotación del sector sostenido (0.0.51; 1 la ordinaria): multiplica
        /// los contactos del sector y su peso en el sorteo de picos y hordas.
        /// </summary>
        public double Attraction { get; internal set; } = 1;

        /// <summary>Sectores vecinos (izquierdo y derecho mirando hacia fuera).</summary>
        public FrontSector Left { get; internal set; }

        /// <summary>Posición del sector en el perímetro (0.0.44).</summary>
        public int Index { get; internal set; }

        public FrontSector Right { get; internal set; }

        /// <summary>Secciones de zapadores disponibles (catálogo más mejoras).</summary>
        public int Engineers { get; internal set; }

        public int Contacts { get; internal set; }

        public int CloseContacts { get; internal set; }

        public long Infected { get; internal set; }

        /// <summary>Contactos desde el último parte de situación.</summary>
        public int ShiftContacts { get; internal set; }

        public int ShiftClose { get; internal set; }

        public long ShiftInfected { get; internal set; }

        public long LastContact { get; internal set; } = -1;

        public int BuiltCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _positions.Count; i++) if (_positions[i].Built) n++;
                return n;
            }
        }

        public FieldPosition Find(string positionId)
        {
            for (int i = 0; i < _positions.Count; i++)
            {
                if (_positions[i].Definition.Id == positionId) return _positions[i];
            }

            return null;
        }
    }

    /// <summary>
    /// Estructura del perímetro (0.0.41): los seis sectores con sus accesos, posiciones de
    /// fortificación, obras de los zapadores, postura de la guarnición, contactos y totales. La
    /// postura se publica como intensidad de consumo del sector (<c>sector.upkeep.&lt;sector&gt;</c>).
    /// </summary>
    public sealed class PerimeterState : ISaveParticipant, IStateHashContributor
    {
        public const string Callsign = "MANDO DEL PERÍMETRO";

        /// <summary>Autorización que abre el enlace con los sectores (pestaña FRENTE).</summary>
        public const string Unlock = "unl.tab.front";

        /// <summary>Flujo de azar de los contactos en los accesos.</summary>
        public const string RandomStream = "cmb.perimeter";

        /// <summary>Contactos por hora de un sector con amenaza 1 de día.</summary>
        public const double ContactsPerHour = 0.12;

        /// <summary>Solidez por debajo de la cual un sector deja expuestos los flancos de sus vecinos.</summary>
        public const double WeakSolidity = 0.2;

        /// <summary>Solidez con la que un sector débil vuelve a cubrir los flancos de sus vecinos.</summary>
        public const double WeakRecovery = 0.24;

        /// <summary>Multiplicador del peso de un acceso que da al flanco de un sector débil.</summary>
        public const double WeakFlank = 1.5;

        /// <summary>Los zapadores reparan solos las posiciones por debajo de este estado.</summary>
        public const double AutoRepairBelow = 0.7;

        /// <summary>Puntos de integridad que repone una sección de zapadores por hora.</summary>
        public const double RepairPerHour = 25;

        /// <summary>Velocidad del traslado del material desde Base Central (km/h).</summary>
        public const double TransitKmh = 30;

        /// <summary>Contactos recientes que se conservan.</summary>
        public const int MaxContacts = 24;

        /// <summary>Horas del parte de situación del perímetro.</summary>
        public const int SitrepMorning = 6;

        public const int SitrepEvening = 18;

        /// <summary>Parte del fuego de las escuadras que depende de tirar desde posiciones (0.0.42).</summary>
        public const double PositionShare = 0.5;

        /// <summary>Parte del fuego indirecto de un mortero que llega a cada acceso del sector (0.0.42).</summary>
        public const double IndirectShare = 0.6;

        private readonly List<FrontSector> _sectors = new List<FrontSector>();
        private readonly List<PerimeterContact> _contacts = new List<PerimeterContact>();
        private readonly ModifierRegistry _modifiers;

        public PerimeterState(GameCatalog catalog, ModifierRegistry modifiers = null)
        {
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _modifiers = modifiers;
            foreach (PerimeterDefinition p in catalog.Perimeters) _sectors.Add(new FrontSector(p));
            for (int i = 0; i < _sectors.Count; i++)
            {
                _sectors[i].Index = i;
                _sectors[i].Left = Of(_sectors[i].Definition.Left);
                _sectors[i].Right = Of(_sectors[i].Definition.Right);
            }

            Evaluate();
            for (int i = 0; i < _sectors.Count; i++) _sectors[i].Weak = _sectors[i].Solidity < WeakSolidity;
            EvaluateFlanks();
        }

        public GameCatalog Catalog { get; }

        public IReadOnlyList<FrontSector> Sectors => _sectors;

        /// <summary>Contactos recientes, del más reciente al más antiguo.</summary>
        public IReadOnlyList<PerimeterContact> RecentContacts => _contacts;

        /// <summary>Enlace con las guarniciones establecido: el perímetro está en la simulación.</summary>
        public bool Active { get; internal set; }

        /// <summary>Minutos desde el enlace.</summary>
        public long Minute { get; internal set; }

        public int NextJobId { get; internal set; } = 1;

        public int TotalContacts { get; internal set; }

        public int TotalClose { get; internal set; }

        public long TotalInfected { get; internal set; }

        public double TotalWear { get; internal set; }

        public double TotalRepaired { get; internal set; }

        public int TotalBuilt { get; internal set; }

        public int TotalDisabled { get; internal set; }

        public int TotalSitreps { get; internal set; }

        /// <summary>Último parte de situación del perímetro.</summary>
        public string LastSitrep { get; internal set; } = string.Empty;

        /// <summary>Se incrementa con cada cambio de estructura (obras, construcción, postura).</summary>
        public int Revision { get; private set; }

        internal void Touch() => Revision++;

        public FrontSector Of(SectorDefinition sector)
        {
            for (int i = 0; i < _sectors.Count; i++)
            {
                if (_sectors[i].Sector == sector) return _sectors[i];
            }

            return null;
        }

        public FrontSector Find(string sectorId)
        {
            for (int i = 0; i < _sectors.Count; i++)
            {
                if (_sectors[i].Sector.Id == sectorId || _sectors[i].Definition.Id == sectorId) return _sectors[i];
            }

            return null;
        }

        public FieldPosition FindPosition(string positionId)
        {
            for (int i = 0; i < _sectors.Count; i++)
            {
                FieldPosition p = _sectors[i].Find(positionId);
                if (p != null) return p;
            }

            return null;
        }

        public FortificationJob FindJob(int id)
        {
            for (int i = 0; i < _sectors.Count; i++)
            {
                List<FortificationJob> jobs = _sectors[i].JobList;
                for (int k = 0; k < jobs.Count; k++) if (jobs[k].Id == id) return jobs[k];
            }

            return null;
        }

        public int PositionCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _sectors.Count; i++) n += _sectors[i].Positions.Count;
                return n;
            }
        }

        public int BuiltCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _sectors.Count; i++) n += _sectors[i].BuiltCount;
                return n;
            }
        }

        public double FrontageM
        {
            get
            {
                double m = 0;
                for (int i = 0; i < _sectors.Count; i++) m += _sectors[i].Definition.FrontageM;
                return m;
            }
        }

        /// <summary>Sector de menor solidez (null sin sectores).</summary>
        public FrontSector Weakest
        {
            get
            {
                FrontSector best = null;
                for (int i = 0; i < _sectors.Count; i++)
                {
                    if (best == null || _sectors[i].Solidity < best.Solidity - 1e-12) best = _sectors[i];
                }

                return best;
            }
        }

        public int ActiveJobs
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _sectors.Count; i++) n += _sectors[i].Jobs.Count;
                return n;
            }
        }

        // ---------------------------------------------------------------- Postura

        /// <summary>Consumo de munición y suministros del sector según la postura.</summary>
        public static double UpkeepFactor(SectorPosture posture)
        {
            switch (posture)
            {
                case SectorPosture.Reinforced: return 1.25;
                case SectorPosture.Maximum: return 1.6;
                default: return 1;
            }
        }

        /// <summary>Desgaste de las posiciones en un contacto según la postura.</summary>
        public static double WearFactor(SectorPosture posture)
        {
            switch (posture)
            {
                case SectorPosture.Reinforced: return 0.75;
                case SectorPosture.Maximum: return 0.5;
                default: return 1;
            }
        }

        /// <summary>Mejora de la vigilancia según la postura.</summary>
        public static double WatchBonus(SectorPosture posture)
        {
            switch (posture)
            {
                case SectorPosture.Reinforced: return 0.08;
                case SectorPosture.Maximum: return 0.16;
                default: return 0;
            }
        }

        /// <summary>Ritmo de las obras del sector según la postura.</summary>
        public static double WorksFactor(SectorPosture posture)
        {
            switch (posture)
            {
                case SectorPosture.Reinforced: return 0.85;
                case SectorPosture.Maximum: return 0.5;
                default: return 1;
            }
        }

        public static string Label(SectorPosture posture)
        {
            switch (posture)
            {
                case SectorPosture.Reinforced: return "ALERTA REFORZADA";
                case SectorPosture.Maximum: return "MÁXIMA ALERTA";
                default: return "VIGILANCIA NORMAL";
            }
        }

        /// <summary>Publica la postura del sector como intensidad de consumo.</summary>
        internal void ApplyPosture(FrontSector sector)
        {
            if (_modifiers == null) return;
            if (sector.Posture == SectorPosture.Normal)
            {
                _modifiers.ClearSource(sector.PostureSource);
                return;
            }

            _modifiers.SetSource(sector.PostureSource, new[] { new StatModifier(StatKeys.SectorUpkeep(sector.Sector.Id), ModifierKind.Multiply, UpkeepFactor(sector.Posture)) });
        }

        // ---------------------------------------------------------------- Valores calculados

        /// <summary>
        /// Recalcula fuego protegido, retención, vigilancia, iluminación y solidez de cada acceso;
        /// solidez, integridad, acceso más débil, secciones de zapadores y flancos de cada sector.
        /// Sin asignaciones.
        /// </summary>
        public void Evaluate()
        {
            double watchFactor = _modifiers != null ? Math.Max(0, _modifiers.Factor(StatKeys.CombatWatch)) : 1;
            int extraCrews = ExtraCrews;
            for (int i = 0; i < _sectors.Count; i++)
            {
                FrontSector s = _sectors[i];
                double solidity = 0, integrity = 0, max = 0;
                double sectorWatch = _modifiers != null ? Math.Max(0, _modifiers.Factor(s.WatchStat)) : 1;
                FrontApproach weakest = null;
                double indirectGap = 1, indirectMassGap = 1, indirectArmorGap = 1;
                int manned = 0, establishment = 0;
                for (int k = 0; k < s.SquadList.Count; k++)
                {
                    Squad q = s.SquadList[k];
                    q.Evaluate();
                    manned += q.InPosition;
                    establishment += q.Definition.Men;
                    if (!q.Definition.Indirect) continue;
                    indirectGap *= 1 - q.Effective * IndirectShare;
                    indirectMassGap *= 1 - q.MassEffective * IndirectShare;
                    indirectArmorGap *= 1 - q.ArmorEffective * IndirectShare;
                }

                s.Manned = manned;
                s.Establishment = establishment;
                s.IndirectFire = 1 - indirectGap;
                for (int k = 0; k < s.Approaches.Count; k++)
                {
                    FrontApproach a = s.Approaches[k];
                    double fireGap = 1, obstacleGap = 1, watchGap = 1, lighting = 0;
                    double squadGap = indirectGap, massGap = indirectMassGap, armorGap = indirectArmorGap;
                    double directGap = 1, directArmorGap = 1;
                    int men = 0;
                    for (int m = 0; m < a.SquadList.Count; m++)
                    {
                        Squad q = a.SquadList[m];
                        squadGap *= 1 - q.Effective;
                        massGap *= 1 - q.MassEffective;
                        armorGap *= 1 - q.ArmorEffective;
                        directGap *= 1 - q.Effective;
                        directArmorGap *= 1 - q.ArmorEffective;
                        men += q.InPosition;
                    }

                    a.Manned = men;
                    a.SquadFire = 1 - squadGap;
                    a.SquadMassFire = 1 - massGap;
                    a.SquadArmorFire = 1 - armorGap;
                    for (int m = 0; m < a.Positions.Count; m++)
                    {
                        FieldPosition p = a.Positions[m];
                        if (!p.Built) continue;
                        integrity += p.Integrity;
                        max += p.MaxIntegrity;
                        double e = p.Effective;
                        switch (p.Role)
                        {
                            case FieldPositionRole.Fire: fireGap *= 1 - e; break;
                            case FieldPositionRole.Obstacle: obstacleGap *= 1 - e; break;
                            default:
                                if (p.Definition.Kind == FieldPositionKind.Searchlight) lighting = Math.Max(lighting, e);
                                else watchGap *= 1 - e;
                                break;
                        }
                    }

                    a.Defense = 1 - fireGap;
                    a.Obstacle = 1 - obstacleGap;
                    a.Lighting = lighting;
                    a.Fire = a.SquadFire * (1 - PositionShare + PositionShare * a.Defense);
                    a.MassFire = a.SquadMassFire * (1 - PositionShare + PositionShare * a.Defense);
                    a.ArmorFire = a.SquadArmorFire * (1 - PositionShare + PositionShare * a.Defense);
                    a.DirectFire = (1 - directGap) * (1 - PositionShare + PositionShare * a.Defense);
                    a.DirectArmorFire = (1 - directArmorGap) * (1 - PositionShare + PositionShare * a.Defense);
                    double watch = (0.7 - a.Definition.Cover * 0.4 + (1 - watchGap) * 0.35 + WatchBonus(s.Posture)) * watchFactor * sectorWatch;
                    a.Watch = Math.Max(0.05, Math.Min(0.95, watch));
                    a.NightWatch = Math.Max(0.03, Math.Min(0.95, a.Watch * (0.45 + 0.55 * lighting)));
                    a.Strength = 0.6 * a.Fire + 0.4 * a.Obstacle;
                    solidity += a.Definition.Exposure * a.Strength;
                    if (weakest == null || a.Strength < weakest.Strength - 1e-12) weakest = a;
                }

                s.Solidity = solidity;
                s.Integrity = max > 1e-9 ? integrity / max : 0;
                s.Weakest = weakest;
                s.Engineers = s.Definition.Engineers + extraCrews;
            }

            EvaluateFlanks();
        }

        /// <summary>
        /// Evaluación completa con la debilidad recalculada sin histéresis: solo al montar la
        /// guarnición inicial, antes del enlace (0.0.42).
        /// </summary>
        internal void Reassess()
        {
            Evaluate();
            for (int i = 0; i < _sectors.Count; i++) _sectors[i].Weak = _sectors[i].Solidity < WeakSolidity;
            EvaluateFlanks();
        }

        /// <summary>
        /// Caída del sector (0.0.46): los infectados arrasan sus posiciones (integridad a cero, siguen
        /// construidas para la reconstrucción) y las obras en curso se pierden con su material.
        /// Devuelve las posiciones arrasadas.
        /// </summary>
        internal int Overrun(FrontSector s)
        {
            for (int k = 0; k < s.JobList.Count; k++) s.JobList[k].Position.Job = null;
            s.JobList.Clear();
            int lost = 0;
            for (int k = 0; k < s.Positions.Count; k++)
            {
                FieldPosition p = s.Positions[k];
                if (!p.Built || p.Integrity <= 0) continue;
                p.TotalWear += p.Integrity;
                p.Integrity = 0;
                p.Warned = true;
                lost++;
            }

            s.Weak = true;
            Evaluate();
            Touch();
            return lost;
        }

        /// <summary>
        /// Cesión del sector tras su evacuación (0.0.54): las obras se suspenden, pero las posiciones
        /// quedan como estaban, sin arrasar. Devuelve las posiciones construidas que siguen en servicio.
        /// </summary>
        internal int Cede(FrontSector s)
        {
            for (int k = 0; k < s.JobList.Count; k++) s.JobList[k].Position.Job = null;
            s.JobList.Clear();
            int intact = 0;
            for (int k = 0; k < s.Positions.Count; k++)
            {
                FieldPosition p = s.Positions[k];
                if (p.Built && p.Integrity > 0) intact++;
            }

            s.Weak = true;
            Evaluate();
            Touch();
            return intact;
        }

        /// <summary>
        /// Recaptura (0.0.47): la fuerza acondiciona las ruinas y deja cada posición construida al menos con
        /// <paramref name="fraction"/> de su integridad máxima. Devuelve las posiciones acondicionadas.
        /// </summary>
        internal int Restore(FrontSector s, double fraction)
        {
            fraction = Math.Max(0, Math.Min(1, fraction));
            if (fraction <= 0) return 0;
            int restored = 0;
            for (int k = 0; k < s.Positions.Count; k++)
            {
                FieldPosition p = s.Positions[k];
                double floor = p.MaxIntegrity * fraction;
                if (!p.Built || p.Integrity >= floor - 1e-9) continue;
                p.Integrity = floor;
                p.Warned = p.Condition < 0.5;
                restored++;
            }

            if (restored > 0)
            {
                Evaluate();
                Touch();
            }

            return restored;
        }

        /// <summary>Secciones de zapadores añadidas por las mejoras a cada sector.</summary>
        public int ExtraCrews => _modifiers != null ? (int)Math.Round(Math.Max(0, _modifiers.Apply(StatKeys.CombatEngineers, 0))) : 0;

        /// <summary>Exposición de los flancos según la debilidad de los sectores vecinos.</summary>
        internal void EvaluateFlanks()
        {
            SectorStatusDefinition fallen = Catalog != null ? Catalog.StatusOf(SectorStatus.Fallen) : null;
            double pressure = fallen != null ? fallen.Pressure : 0;
            double flank = fallen != null ? fallen.Flank : WeakFlank;
            for (int i = 0; i < _sectors.Count; i++)
            {
                FrontSector s = _sectors[i];
                // Un sector caído (0.0.46) deja los flancos de sus vecinos expuestos sea cual sea su solidez.
                bool leftFallen = s.Left != null && s.Left.Fallen;
                bool rightFallen = s.Right != null && s.Right.Fallen;
                bool leftWeak = s.Left != null && (s.Left.Weak || leftFallen);
                bool rightWeak = s.Right != null && (s.Right.Weak || rightFallen);
                s.FlankExposed = leftWeak || rightWeak;
                s.Pressure = 1 + pressure * ((leftFallen ? 1 : 0) + (rightFallen ? 1 : 0));
                for (int k = 0; k < s.Approaches.Count; k++)
                {
                    FrontApproach a = s.Approaches[k];
                    a.FlankExposed = (a.Definition.Flank < 0 && leftWeak) || (a.Definition.Flank > 0 && rightWeak);
                    a.FlankFallen = (a.Definition.Flank < 0 && leftFallen) || (a.Definition.Flank > 0 && rightFallen);
                    a.FlankFactor = a.FlankFallen ? flank : a.FlankExposed ? WeakFlank : 1;
                }
            }
        }

        /// <summary>Vigilancia de un acceso en la fase del día.</summary>
        public static double WatchAt(FrontApproach a, Core.Timing.DayPhase phase)
        {
            switch (phase)
            {
                case Core.Timing.DayPhase.Night: return a.NightWatch;
                case Core.Timing.DayPhase.Dawn:
                case Core.Timing.DayPhase.Dusk: return (a.Watch + a.NightWatch) / 2;
                default: return a.Watch;
            }
        }

        // ---------------------------------------------------------------- Contactos

        internal void Record(PerimeterContact contact)
        {
            _contacts.Insert(0, contact);
            if (_contacts.Count > MaxContacts) _contacts.RemoveAt(_contacts.Count - 1);
        }

        // ---------------------------------------------------------------- Persistencia

        public string SaveKey => "cmb.perimeter";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            root.Set("active", Active);
            root.Set("minute", Minute);
            root.Set("nextJob", NextJobId);
            root.Set("contacts", TotalContacts);
            root.Set("close", TotalClose);
            root.Set("infected", TotalInfected);
            root.Set("wear", TotalWear);
            root.Set("repaired", TotalRepaired);
            root.Set("built", TotalBuilt);
            root.Set("disabled", TotalDisabled);
            root.Set("sitreps", TotalSitreps);
            root.Set("sitrep", LastSitrep);
            var sectors = new JsonArray();
            foreach (FrontSector s in _sectors)
            {
                var o = new JsonObject();
                o.Set("id", s.Sector.Id);
                o.Set("posture", (int)s.Posture);
                o.Set("auto", s.AutoRepair);
                o.Set("contacts", s.Contacts);
                o.Set("close", s.CloseContacts);
                o.Set("infected", s.Infected);
                o.Set("shiftContacts", s.ShiftContacts);
                o.Set("shiftClose", s.ShiftClose);
                o.Set("shiftInfected", s.ShiftInfected);
                o.Set("last", s.LastContact);
                o.Set("weak", s.Weak);
                var approaches = new JsonArray();
                foreach (FrontApproach a in s.Approaches) approaches.Add(new JsonObject().Set("c", a.Contacts).Set("x", a.CloseContacts));
                o.Set("approaches", approaches);
                var positions = new JsonArray();
                foreach (FieldPosition p in s.Positions)
                {
                    positions.Add(new JsonObject().Set("id", p.Definition.Id).Set("built", p.Built).Set("integrity", p.Integrity).Set("warned", p.Warned).Set("wear", p.TotalWear));
                }

                o.Set("positions", positions);
                var jobs = new JsonArray();
                foreach (FortificationJob j in s.Jobs)
                {
                    jobs.Add(new JsonObject().Set("id", j.Id).Set("kind", (int)j.Kind).Set("pos", j.Position.Definition.Id).Set("auto", j.Auto)
                        .Set("transit", j.TransitMinutes).Set("progress", j.Progress).Set("total", j.Total));
                }

                o.Set("jobs", jobs);
                sectors.Add(o);
            }

            root.Set("sectors", sectors);
            var contacts = new JsonArray();
            foreach (PerimeterContact c in _contacts)
            {
                contacts.Add(new JsonObject().Set("m", c.Minute).Set("s", c.Sector).Set("a", c.Approach).Set("n", c.Size).Set("x", c.Close).Set("d", c.Damage).Set("l", c.Losses).Set("w", c.What).Set("h", c.Wave));
            }

            root.Set("recent", contacts);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            Active = state.GetBool("active", false);
            Minute = Math.Max(0, state.GetLong("minute", 0));
            NextJobId = Math.Max(1, state.GetInt("nextJob", 1));
            TotalContacts = Math.Max(0, state.GetInt("contacts", 0));
            TotalClose = Math.Max(0, state.GetInt("close", 0));
            TotalInfected = Math.Max(0, state.GetLong("infected", 0));
            TotalWear = Math.Max(0, state.GetDouble("wear", 0));
            TotalRepaired = Math.Max(0, state.GetDouble("repaired", 0));
            TotalBuilt = Math.Max(0, state.GetInt("built", 0));
            TotalDisabled = Math.Max(0, state.GetInt("disabled", 0));
            TotalSitreps = Math.Max(0, state.GetInt("sitreps", 0));
            LastSitrep = state.GetString("sitrep", string.Empty);
            JsonArray sectors = state.GetArray("sectors", true);
            for (int i = 0; i < sectors.Count; i++)
            {
                JsonObject o = sectors[i].AsObject();
                FrontSector s = Find(o.GetString("id", string.Empty));
                if (s == null)
                {
                    context?.Warn("SECTOR DEL PERÍMETRO RETIRADO DEL CATÁLOGO DESCARTADO: " + o.GetString("id", string.Empty));
                    continue;
                }

                int posture = o.GetInt("posture", 0);
                s.Posture = posture >= 0 && posture <= (int)SectorPosture.Maximum ? (SectorPosture)posture : SectorPosture.Normal;
                s.AutoRepair = o.GetBool("auto", true);
                s.Contacts = Math.Max(0, o.GetInt("contacts", 0));
                s.CloseContacts = Math.Max(0, o.GetInt("close", 0));
                s.Infected = Math.Max(0, o.GetLong("infected", 0));
                s.ShiftContacts = Math.Max(0, o.GetInt("shiftContacts", 0));
                s.ShiftClose = Math.Max(0, o.GetInt("shiftClose", 0));
                s.ShiftInfected = Math.Max(0, o.GetLong("shiftInfected", 0));
                s.LastContact = o.GetLong("last", -1);
                s.Weak = o.GetBool("weak", false);
                JsonArray approaches = o.GetArray("approaches", true);
                for (int k = 0; k < s.Approaches.Count && k < approaches.Count; k++)
                {
                    JsonObject a = approaches[k].AsObject();
                    s.Approaches[k].Contacts = Math.Max(0, a.GetInt("c", 0));
                    s.Approaches[k].CloseContacts = Math.Max(0, a.GetInt("x", 0));
                }

                JsonArray positions = o.GetArray("positions", true);
                for (int k = 0; k < positions.Count; k++)
                {
                    JsonObject po = positions[k].AsObject();
                    FieldPosition p = s.Find(po.GetString("id", string.Empty));
                    if (p == null) continue;
                    p.Built = po.GetBool("built", p.Definition.Built);
                    p.Integrity = p.Built ? Math.Max(0, Math.Min(p.MaxIntegrity, po.GetDouble("integrity", p.MaxIntegrity))) : 0;
                    p.Warned = po.GetBool("warned", false);
                    p.TotalWear = Math.Max(0, po.GetDouble("wear", 0));
                    p.Job = null;
                }

                s.JobList.Clear();
                JsonArray jobs = o.GetArray("jobs", true);
                for (int k = 0; k < jobs.Count; k++)
                {
                    JsonObject jo = jobs[k].AsObject();
                    FieldPosition p = s.Find(jo.GetString("pos", string.Empty));
                    int kind = jo.GetInt("kind", 0);
                    if (p == null || p.Job != null || kind < 0 || kind > (int)FortificationJobKind.Build) continue;
                    var job = new FortificationJob(Math.Max(1, jo.GetInt("id", 1)), (FortificationJobKind)kind, p, jo.GetBool("auto", false))
                    {
                        TransitMinutes = Math.Max(0, jo.GetDouble("transit", 0)),
                        Progress = Math.Max(0, jo.GetDouble("progress", 0)),
                        Total = Math.Max(0, jo.GetDouble("total", 0)),
                    };
                    p.Job = job;
                    s.JobList.Add(job);
                }

                ApplyPosture(s);
            }

            _contacts.Clear();
            JsonArray recent = state.GetArray("recent", true);
            for (int i = 0; i < recent.Count && _contacts.Count < MaxContacts; i++)
            {
                JsonObject c = recent[i].AsObject();
                _contacts.Add(new PerimeterContact(c.GetLong("m", 0), c.GetString("s", string.Empty), c.GetString("a", string.Empty), Math.Max(0, c.GetInt("n", 0)), c.GetBool("x", false),
                    c.GetString("d", string.Empty), c.GetString("l", string.Empty), c.GetString("w", string.Empty), Math.Max(0, c.GetInt("h", 0))));
            }

            Evaluate();
            Touch();
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Active).Add(Minute).Add(NextJobId).Add(TotalContacts).Add(TotalClose).Add(TotalInfected).Add(TotalWear).Add(TotalRepaired)
                .Add(TotalBuilt).Add(TotalDisabled).Add(TotalSitreps).Add(LastSitrep);
            for (int i = 0; i < _sectors.Count; i++)
            {
                FrontSector s = _sectors[i];
                hasher.Add((int)s.Posture).Add(s.AutoRepair).Add(s.Contacts).Add(s.CloseContacts).Add(s.Infected).Add(s.ShiftContacts).Add(s.ShiftClose).Add(s.ShiftInfected)
                    .Add(s.LastContact).Add(s.Weak);
                for (int k = 0; k < s.Approaches.Count; k++) hasher.Add(s.Approaches[k].Contacts).Add(s.Approaches[k].CloseContacts);
                for (int k = 0; k < s.Positions.Count; k++)
                {
                    FieldPosition p = s.Positions[k];
                    hasher.Add(p.Built).Add(p.Integrity).Add(p.Warned).Add(p.TotalWear);
                }

                hasher.Add(s.Jobs.Count);
                for (int k = 0; k < s.Jobs.Count; k++)
                {
                    FortificationJob j = s.Jobs[k];
                    hasher.Add(j.Id).Add((int)j.Kind).Add(j.Position.Definition.Id).Add(j.Auto).Add(j.TransitMinutes).Add(j.Progress).Add(j.Total);
                }
            }

            hasher.Add(_contacts.Count);
            for (int i = 0; i < _contacts.Count; i++)
            {
                PerimeterContact c = _contacts[i];
                hasher.Add(c.Minute).Add(c.Sector).Add(c.Approach).Add(c.Size).Add(c.Close).Add(c.Damage).Add(c.Losses).Add(c.What).Add(c.Wave);
            }
        }

        public static string Percent(double fraction) => Math.Round(Math.Max(0, Math.Min(1, fraction)) * 100).ToString("0", CultureInfo.InvariantCulture) + " %";

        /// <summary>El mismo texto que <see cref="Percent"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.94).</summary>
        public static TextComposer AddPercent(TextComposer into, double fraction) => into.Add(Math.Round(Math.Max(0, Math.Min(1, fraction)) * 100), "0").Add(" %");
    }
}
