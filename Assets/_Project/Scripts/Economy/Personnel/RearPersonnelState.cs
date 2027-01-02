using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Economy.Personnel
{
    /// <summary>Cómo llegó un efectivo a su oficio.</summary>
    public enum RearOrigin : byte
    {
        /// <summary>Dotación con la que se abrió la base.</summary>
        Initial = 0,

        /// <summary>Incorporado por petición al Alto Mando.</summary>
        Request = 1,

        /// <summary>Reconvertido desde otro oficio.</summary>
        Retrained = 2,

        /// <summary>Titular trasladado de otra unidad por el Alto Mando (0.0.57).</summary>
        Transfer = 3,

        /// <summary>Maestro del cuadro de veteranos que pasó con el repliegue (0.0.63).</summary>
        Cadre = 4,
    }

    /// <summary>Un efectivo del personal de retaguardia, con nombre y antigüedad en su oficio.</summary>
    public sealed class RearStaffMember
    {
        internal RearStaffMember(int serial, string given, string surname, RearTrade trade, RearOrigin origin, long joined)
        {
            Serial = serial;
            Given = given ?? string.Empty;
            Surname = surname ?? string.Empty;
            Name = Given + " " + Surname;
            Trade = trade;
            Origin = origin;
            Joined = joined;
            Since = joined;
        }

        public int Serial { get; }

        public string Given { get; }

        public string Surname { get; }

        /// <summary>Nombre y apellido, que no cambian: se componen una vez, al darlo de alta (0.0.92).</summary>
        public string Name { get; }

        public RearTrade Trade { get; internal set; }

        public RearOrigin Origin { get; internal set; }

        /// <summary>Minuto de campaña en que se incorporó a la base (negativo: antigüedad previa de la dotación inicial).</summary>
        public long Joined { get; }

        /// <summary>Minuto desde el que sirve en su oficio actual.</summary>
        public long Since { get; internal set; }

        /// <summary>Minuto en que termina su instrucción en el oficio; −1 si no está en instrucción.</summary>
        public long TrainingUntil { get; internal set; } = -1;

        public bool InTraining(long now) => TrainingUntil > now;

        /// <summary>Experiencia en el oficio actual, en minutos de servicio (0.0.57); crece más deprisa con instrucción intensiva.</summary>
        public double Experience { get; internal set; }

        public double ExperienceDays => Experience / 1440.0;

        /// <summary>Escalón de veteranía en vigor (0 bisoño … 3 decano), recalculado cada hora.</summary>
        public int Grade { get; internal set; } = 1;

        /// <summary>Minuto del alta de enfermería tras un accidente de servicio; −1 si no está herido.</summary>
        public long InjuredUntil { get; internal set; } = -1;

        public bool Injured(long now) => InjuredUntil > now;

        /// <summary>En su puesto: ni en instrucción de reconversión ni en enfermería.</summary>
        public bool OnDuty(long now) => !InTraining(now) && !Injured(now);
    }

    /// <summary>Petición de personal en curso ante el Alto Mando.</summary>
    public sealed class RearRequest
    {
        public int Number { get; internal set; }

        public RearTrade Trade { get; internal set; }

        public int Count { get; internal set; }

        public long RequestedAt { get; internal set; }

        public long ArrivesAt { get; internal set; }

        /// <summary>Titulares trasladados de otra unidad (0.0.57): llegan con experiencia y tardan más.</summary>
        public bool Seasoned { get; internal set; }
    }

    public enum RearEntryKind : byte
    {
        Arrival = 0,
        Discharge = 1,
        Retrain = 2,
        Trained = 3,
        Allotment = 4,
        Shortage = 5,
        Ration = 6,
        Withdrawal = 7,
        Order = 8,
        Request = 9,
        Report = 10,
        Promotion = 11,
        Accident = 12,
        Recovered = 13,
        Instruction = 14,
    }

    public sealed class RearEntry
    {
        public long Minute { get; internal set; }

        public RearEntryKind Kind { get; internal set; }

        public string Text { get; internal set; } = string.Empty;
    }

    /// <summary>Parte diario de personal de retaguardia (0600).</summary>
    public sealed class RearReport
    {
        public long Day { get; internal set; }

        public long Minute { get; internal set; }

        public int Heads { get; internal set; }

        public int Training { get; internal set; }

        public int Inbound { get; internal set; }

        public double Consumed { get; internal set; }

        public double Received { get; internal set; }

        public double Lost { get; internal set; }

        public double Short { get; internal set; }

        public double Stock { get; internal set; }

        /// <summary>Días de raciones a consumo actual.</summary>
        public double Days { get; internal set; }

        public int State { get; internal set; }

        /// <summary>Accidentes de servicio en las 24 h del parte (0.0.57).</summary>
        public int Accidents { get; internal set; }

        /// <summary>Ascensos de grado de veteranía en las 24 h del parte.</summary>
        public int Promotions { get; internal set; }

        /// <summary>Efectivos en enfermería al dar el parte.</summary>
        public int Injured { get; internal set; }

        /// <summary>Efectivos por grado de veteranía al dar el parte (bisoños … decanos).</summary>
        public int[] Grades { get; internal set; } = new int[4];

        /// <summary>Raciones enviadas al frente en el rancho caliente en las 24 h del parte (0.0.58; incluidas en las consumidas).</summary>
        public double Field { get; internal set; }

        /// <summary>Nivel de moral de la retaguardia al dar el parte (0.0.58).</summary>
        public MoraleLevel Morale { get; internal set; } = MoraleLevel.Steady;

        public string Text { get; internal set; } = string.Empty;
    }

    /// <summary>Plantilla de un oficio y su situación de ración.</summary>
    public sealed class TradeRoster
    {
        public const int MealRing = 3;

        internal TradeRoster(TradeDefinition definition)
        {
            Definition = definition;
            Source = "per." + (definition.Id.StartsWith("trd.", StringComparison.Ordinal) ? definition.Id.Substring(4) : definition.Id);
            Values = new double[definition.Effects.Count];
            ProficiencyValues = new double[definition.Proficiency.Count];
            Reset();
        }

        public TradeDefinition Definition { get; }

        public RearTrade Trade => Definition.Trade;

        /// <summary>Fuente de modificadores del oficio ("per.armorers").</summary>
        public string Source { get; }

        /// <summary>Efectivos en la base, en servicio o en instrucción (comen todos).</summary>
        public int Present { get; internal set; }

        public int Training { get; internal set; }

        /// <summary>Efectivos en enfermería por accidente de servicio (0.0.57).</summary>
        public int Injured { get; internal set; }

        public int OnDuty => Present - Training - Injured;

        /// <summary>Efectivos de cada grado de veteranía en la plantilla (bisoños … decanos), en servicio o no.</summary>
        public readonly int[] Grades = new int[4];

        /// <summary>Bisoños en su puesto.</summary>
        public int Greens { get; internal set; }

        /// <summary>Titulares o más en su puesto: los que pueden instruir.</summary>
        public int Tutors { get; internal set; }

        /// <summary>Suma del rendimiento por grado de los bisoños en su puesto.</summary>
        public double GreenSkill { get; internal set; }

        /// <summary>Suma del rendimiento por grado de los titulares o más en su puesto.</summary>
        public double TutorSkill { get; internal set; }

        /// <summary>Pericia del oficio: rendimiento medio por grado de quien está en su puesto (1 = todos titulares).</summary>
        public double Proficiency => OnDuty > 0 ? (GreenSkill + TutorSkill) / OnDuty : 1;

        /// <summary>Orden del mando de instrucción intensiva de los bisoños del oficio.</summary>
        public bool Instruction { get; internal set; }

        /// <summary>Instrucción en curso: hay orden, bisoños en su puesto y titulares que los instruyan.</summary>
        public bool Instructing => Instruction && Greens > 0 && Tutors > 0;

        /// <summary>Parte de los bisoños con instructor suficiente (0–1).</summary>
        public double Coverage { get; internal set; }

        /// <summary>Efectivos pedidos al Alto Mando y aún en camino.</summary>
        public int Inbound { get; internal set; }

        /// <summary>Se sirve antes que a los demás cuando no alcanzan las raciones.</summary>
        public bool Priority { get; internal set; }

        /// <summary>Fracción de ración recibida en las últimas comidas (1 = completa).</summary>
        internal readonly double[] Ring = new double[MealRing];

        internal int RingNext;

        /// <summary>Fracción de ración media de las tres últimas comidas.</summary>
        public double Fraction { get; internal set; } = 1;

        /// <summary>Escalón de estado de ración (0 completa … 3 sin ración).</summary>
        public int State { get; internal set; }

        /// <summary>Rendimiento por ración (1 = pleno).</summary>
        public double Efficiency { get; internal set; } = 1;

        /// <summary>
        /// Fuerza efectiva: rendimiento por grado de quien está en su puesto (menos lo que cuesta la instrucción
        /// a los instructores) por el rendimiento por ración.
        /// </summary>
        public double Effective { get; internal set; }

        /// <summary>Primer minuto de la racha sin ración; −1 si come.</summary>
        public long HungrySince { get; internal set; } = -1;

        /// <summary>Valor de cada efecto en vigor (factor o puestos), en el orden del catálogo.</summary>
        public double[] Values { get; }

        /// <summary>Valor de cada efecto de pericia en vigor (factor), en el orden del catálogo.</summary>
        public double[] ProficiencyValues { get; }

        public int TotalAccidents { get; internal set; }

        public int TotalEvacuated { get; internal set; }

        public int TotalPromotions { get; internal set; }


        public double DayRations { get; internal set; }

        public int TotalReceived { get; internal set; }

        public int TotalDischarged { get; internal set; }

        public int TotalRetrainedIn { get; internal set; }

        public int TotalRetrainedOut { get; internal set; }

        public int TotalWithdrawn { get; internal set; }

        internal void Reset()
        {
            Present = 0;
            Training = 0;
            Injured = 0;
            Inbound = 0;
            Priority = false;
            Instruction = false;
            Greens = 0;
            Tutors = 0;
            GreenSkill = 0;
            TutorSkill = 0;
            Coverage = 0;
            Effective = 0;
            for (int i = 0; i < Grades.Length; i++) Grades[i] = 0;
            for (int i = 0; i < Ring.Length; i++) Ring[i] = 1;
            RingNext = 0;
            Fraction = 1;
            State = 0;
            Efficiency = 1;
            HungrySince = -1;
            for (int i = 0; i < Values.Length; i++) Values[i] = Definition.Effects[i].Kind == TradeEffectKind.Factor ? 1 : 0;
            for (int i = 0; i < ProficiencyValues.Length; i++) ProficiencyValues[i] = 1;
            TotalAccidents = 0;
            TotalEvacuated = 0;
            TotalPromotions = 0;
            DayRations = 0;
            TotalReceived = 0;
            TotalDischarged = 0;
            TotalRetrainedIn = 0;
            TotalRetrainedOut = 0;
            TotalWithdrawn = 0;
        }
    }

    /// <summary>
    /// Personal de retaguardia (0.0.56): armeros, ingenieros, conductores, operadores de radio y equipos de
    /// salvamento con nombre, antigüedad en el oficio y su haber en raciones. La plantilla de cada oficio
    /// actúa sobre las estadísticas del juego (fuente "per.&lt;oficio&gt;"): con la plantilla justa y ración
    /// completa el efecto es neutro; por debajo se pierde cadencia, alcance o capacidad; por encima del
    /// tope se gana un poco más o se abren puestos. Las raciones llegan como cupo diario del Alto Mando a la
    /// cámara de víveres y se reparten en tres comidas; si no alcanzan, rinden menos y, tras 48 h sin
    /// comer, el Alto Mando retira cada día un efectivo de cada oficio sin ración.
    /// </summary>
    public sealed class RearPersonnelState : ISaveParticipant, IStateHashContributor, IRearMorale
    {
        public const string RandomStream = "eco.rear";
        public const int MaxJournal = 80;
        public const int MaxReports = 7;
        public const int MaxRequestHeads = 4;

        /// <summary>Antigüedad previa máxima de la dotación inicial (60 días).</summary>
        public const int InitialSeniorityMinutes = 60 * 1440;

        private readonly List<TradeRoster> _rosters = new List<TradeRoster>();
        private readonly TradeRoster[] _byTrade = new TradeRoster[5];
        private readonly List<RearStaffMember> _staff = new List<RearStaffMember>();
        private readonly List<RearRequest> _requests = new List<RearRequest>();
        private readonly List<RearEntry> _journal = new List<RearEntry>();
        private readonly List<RearReport> _reports = new List<RearReport>();
        private readonly ModifierRegistry _modifiers;
        private readonly DeterministicRandom _rng;
        private readonly List<StatModifier> _scratch = new List<StatModifier>();

        public RearPersonnelState(GameCatalog catalog, EconomyState economy, ModifierRegistry modifiers = null, DeterministicRandom rng = null)
        {
            Catalog = Guard.NotNull(catalog, nameof(catalog));
            Economy = Guard.NotNull(economy, nameof(economy));
            _modifiers = modifiers;
            _rng = rng ?? DeterministicRandom.CreateStream(0x5EED, RandomStream);
            ItemId rations;
            HasRations = catalog.Items.TryGet(ItemKeys.Rations, out rations);
            Rations = rations;
            foreach (TradeDefinition t in catalog.Trades)
            {
                var roster = new TradeRoster(t);
                _rosters.Add(roster);
                _byTrade[(int)t.Trade] = roster;
            }

            Configured = _rosters.Count > 0 && catalog.Commissary != null && HasRations && catalog.RationOrderOf(0) != null && catalog.RationStateOf(0) != null;
            if (Configured) Seed();
        }

        public GameCatalog Catalog { get; }

        public EconomyState Economy { get; }

        /// <summary>Hay oficios, intendencia y artículo de raciones en el catálogo.</summary>
        public bool Configured { get; }

        public bool HasRations { get; }

        public ItemId Rations { get; }

        public IReadOnlyList<TradeRoster> Rosters => _rosters;

        public IReadOnlyList<RearStaffMember> Staff => _staff;

        public IReadOnlyList<RearRequest> Requests => _requests;

        public IReadOnlyList<RearEntry> Journal => _journal;

        public IReadOnlyList<RearReport> Reports => _reports;

        public RationingDefinition Commissary => Catalog.Commissary;

        /// <summary>Último minuto de campaña procesado; −1 antes del primero.</summary>
        public long Now { get; internal set; } = -1;

        /// <summary>Orden de racionamiento en vigor (0 normal, 1 reducida, 2 mínima).</summary>
        public int RationOrder { get; internal set; }

        public RationingDefinition RationOrderDefinition => Catalog.RationOrderOf(RationOrder);

        public double Share => RationOrderDefinition != null ? RationOrderDefinition.Share : 1;

        public int NextSerial { get; internal set; } = 1;

        public int NextRequest { get; internal set; } = 1;

        /// <summary>Efectivos pedidos desde el último cupo de las 0600.</summary>
        public int DayRequested { get; internal set; }

        public double DayConsumed { get; internal set; }

        public double DayReceived { get; internal set; }

        public double DayLost { get; internal set; }

        public double DayShort { get; internal set; }

        public double TotalConsumed { get; internal set; }

        public double TotalReceived { get; internal set; }

        public double TotalLost { get; internal set; }

        public double TotalShort { get; internal set; }

        public int TotalArrivals { get; internal set; }

        public int TotalDischarges { get; internal set; }

        public int TotalRetrained { get; internal set; }

        public int TotalWithdrawn { get; internal set; }

        public int TotalMeals { get; internal set; }

        public int TotalShortMeals { get; internal set; }

        /// <summary>Aviso de raciones para menos de 24 h ya dado (se rearma al recuperarse).</summary>
        public bool LowWarned { get; internal set; }

        /// <summary>Hay grados de veteranía, instrucción, accidentes y servicio en el catálogo (0.0.57).</summary>
        public bool HasExperience => Catalog.HasExperience;

        public int DayAccidents { get; internal set; }

        public int DayPromotions { get; internal set; }

        public int TotalAccidents { get; internal set; }

        public int TotalEvacuated { get; internal set; }

        public int TotalPromotions { get; internal set; }

        // ---------------------------------------------------------------- Moral (0.0.58)

        /// <summary>Nivel de moral de la retaguardia en vigor (lo pone la moral operativa).</summary>
        public MoraleLevel MoraleLevel { get; internal set; } = MoraleLevel.Steady;

        /// <summary>Efectos del nivel de moral en vigor (null sin catálogo de moral).</summary>
        public MoraleDefinition MoraleEffects => Catalog.MoraleOf(MoraleLevel);

        /// <summary>Factor de la moral sobre el rendimiento de los oficios.</summary>
        public double MoraleEfficiency => MoraleEffects != null ? MoraleEffects.Efficiency : 1;

        /// <summary>Factor de la moral sobre el riesgo de accidente de servicio.</summary>
        public double MoraleAccidents => MoraleEffects != null ? MoraleEffects.Accidents : 1;

        /// <summary>Factor de la moral sobre el aprendizaje en el oficio.</summary>
        public double MoraleLearning => MoraleEffects != null ? MoraleEffects.Learning : 1;

        /// <summary>Raciones enviadas al frente en el rancho caliente en el día en curso (incluidas en las consumidas).</summary>
        public double DayField { get; internal set; }

        /// <summary>Raciones enviadas al frente desde el principio de la campaña.</summary>
        public double TotalField { get; internal set; }

        double IRearMorale.DrawFieldRations(double rations)
        {
            if (!Configured || !HasRations || rations <= 0) return 0;
            double drawn = Economy.Base.Remove(Rations, Math.Min(rations, Stock));
            DayConsumed += drawn;
            TotalConsumed += drawn;
            DayField += drawn;
            TotalField += drawn;
            Touch();
            return drawn;
        }

        void IRearMorale.SetMorale(MoraleLevel level)
        {
            if (level == MoraleLevel) return;
            MoraleLevel = level;
            Apply();
            Touch();
        }

        public int InInfirmary
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _rosters.Count; i++) n += _rosters[i].Injured;
                return n;
            }
        }

        /// <summary>Efectivos de un grado de veteranía en toda la base.</summary>
        public int HeadsOfGrade(int level)
        {
            int n = 0;
            if (level < 0 || level >= 4) return 0;
            for (int i = 0; i < _rosters.Count; i++) n += _rosters[i].Grades[level];
            return n;
        }

        /// <summary>Pericia media de la base: rendimiento medio por grado de quien está en su puesto.</summary>
        public double OverallProficiency
        {
            get
            {
                double sum = 0;
                int n = 0;
                for (int i = 0; i < _rosters.Count; i++)
                {
                    sum += _rosters[i].GreenSkill + _rosters[i].TutorSkill;
                    n += _rosters[i].OnDuty;
                }

                return n > 0 ? sum / n : 1;
            }
        }

        public string GradeName(int level)
        {
            ExperienceDefinition g = Catalog.GradeOf(level);
            return g != null ? g.Name : "TITULAR";
        }

        public string GradePlural(int level)
        {
            ExperienceDefinition g = Catalog.GradeOf(level);
            return g != null ? g.Plural : "TITULARES";
        }

        public string GradeAbbr(int level)
        {
            ExperienceDefinition g = Catalog.GradeOf(level);
            return g != null ? g.Abbr : "TIT";
        }

        /// <summary>Días de experiencia que faltan para el grado siguiente a ritmo normal (−1 en el último grado).</summary>
        public double DaysToNextGrade(RearStaffMember m)
        {
            ExperienceDefinition next = Catalog.GradeOf(m.Grade + 1);
            return next != null ? Math.Max(0, next.FromDays - m.ExperienceDays) : -1;
        }

        public long Revision { get; private set; }

        internal void Touch() => Revision++;

        public TradeRoster Of(RearTrade trade) => (int)trade >= 0 && (int)trade < _byTrade.Length ? _byTrade[(int)trade] : null;

        public int Heads
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _rosters.Count; i++) n += _rosters[i].Present;
                return n;
            }
        }

        public int InTraining
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _rosters.Count; i++) n += _rosters[i].Training;
                return n;
            }
        }

        public int Inbound
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _rosters.Count; i++) n += _rosters[i].Inbound;
                return n;
            }
        }

        /// <summary>Raciones en la cámara de víveres.</summary>
        public double Stock => HasRations ? Economy.Base.Get(Rations) : 0;

        /// <summary>Raciones al día con la plantilla y la orden en vigor.</summary>
        public double DailyNeed
        {
            get
            {
                double n = 0;
                for (int i = 0; i < _rosters.Count; i++) n += NeedOf(_rosters[i]);
                return n;
            }
        }

        public double NeedOf(TradeRoster r) => r.Present * r.Definition.Rations * Share;

        /// <summary>Cupo diario del Alto Mando con las mejoras de la base.</summary>
        public int Allotment
        {
            get
            {
                int b = Commissary != null ? Commissary.Allotment : 0;
                return _modifiers != null ? Math.Max(0, (int)Math.Floor(_modifiers.Apply(StatKeys.RearAllotment, b) + 1e-9)) : b;
            }
        }

        /// <summary>Días de raciones en la cámara al consumo actual (∞ sin consumo).</summary>
        public double DaysLeft
        {
            get
            {
                double need = DailyNeed;
                return need > 1e-9 ? Stock / need : double.PositiveInfinity;
            }
        }

        /// <summary>Balance diario: cupo menos consumo.</summary>
        public double DailyBalance => Allotment - DailyNeed;

        /// <summary>Peor estado de ración de los oficios con gente.</summary>
        public int WorstState
        {
            get
            {
                int w = 0;
                for (int i = 0; i < _rosters.Count; i++) if (_rosters[i].Present > 0 && _rosters[i].State > w) w = _rosters[i].State;
                return w;
            }
        }

        /// <summary>Estado de ración del conjunto, por la fracción media ponderada por cabezas.</summary>
        public int OverallState => Catalog.RationStateFor(OverallFraction);

        public double OverallFraction
        {
            get
            {
                double sum = 0;
                int heads = 0;
                for (int i = 0; i < _rosters.Count; i++)
                {
                    sum += _rosters[i].Fraction * _rosters[i].Present;
                    heads += _rosters[i].Present;
                }

                return heads > 0 ? sum / heads : 1;
            }
        }

        public string StateName(int level)
        {
            RationingDefinition d = Catalog.RationStateOf(level);
            return d != null ? d.Name : "—";
        }

        public string OrderName(int level)
        {
            RationingDefinition d = Catalog.RationOrderOf(level);
            return d != null ? d.Name : "—";
        }

        public RearStaffMember Find(int serial)
        {
            for (int i = 0; i < _staff.Count; i++) if (_staff[i].Serial == serial) return _staff[i];
            return null;
        }

        /// <summary>Días completos en el oficio actual.</summary>
        public long DaysInTrade(RearStaffMember m) => Math.Max(0, (Math.Max(0, Now) - m.Since) / 1440);

        // ---------------------------------------------------------------- Efectos

        /// <summary>Factor de un efecto para una fuerza efectiva: AtZero sin nadie, 1 con la plantilla, AtMax en el tope.</summary>
        public static double FactorValue(TradeEffect e, TradeDefinition d, double effective)
        {
            effective = Math.Max(0, effective);
            if (effective <= d.Establishment) return e.AtZero + (1 - e.AtZero) * (effective / d.Establishment);
            int span = d.Max - d.Establishment;
            if (span <= 0) return 1;
            double y = Math.Min(1, (effective - d.Establishment) / span);
            return 1 + (e.AtMax - 1) * y;
        }

        /// <summary>Puestos que añade un efecto de excedente para una fuerza efectiva.</summary>
        public static int SurplusValue(TradeEffect e, TradeDefinition d, double effective)
        {
            return (int)Math.Floor(Math.Max(0, effective - d.Establishment) / Math.Max(1, e.Per) + 1e-9);
        }

        public static double EffectValue(TradeEffect e, TradeDefinition d, double effective)
        {
            return e.Kind == TradeEffectKind.Factor ? FactorValue(e, d, effective) : SurplusValue(e, d, effective);
        }

        public static bool IsNeutral(TradeEffect e, double value) => e.Kind == TradeEffectKind.Factor ? Math.Abs(value - 1) < 1e-9 : value < 0.5;

        public static StatModifier ModifierOf(TradeEffect e, double value)
        {
            return new StatModifier(e.Stat, e.Kind == TradeEffectKind.Factor ? ModifierKind.Multiply : ModifierKind.Add, value);
        }

        /// <summary>
        /// Factor de un efecto de pericia (0.0.57): AtZero con todos bisoños, 1 con todos titulares, AtMax con
        /// todos decanos; lineal entre medias según el rendimiento medio por grado.
        /// </summary>
        public static double ProficiencyValue(TradeEffect e, double proficiency, double min, double max)
        {
            if (proficiency <= 1)
            {
                if (min >= 1 - 1e-9) return 1;
                double t = Math.Max(0, Math.Min(1, (1 - proficiency) / (1 - min)));
                return 1 + (e.AtZero - 1) * t;
            }

            if (max <= 1 + 1e-9) return 1;
            double u = Math.Max(0, Math.Min(1, (proficiency - 1) / (max - 1)));
            return 1 + (e.AtMax - 1) * u;
        }

        /// <summary>Rendimiento por grado del grado más bajo y del más alto (1 y 1 sin catálogo de veteranía).</summary>
        public double MinGradeEfficiency => Catalog.GradeOf(0) != null ? Catalog.GradeOf(0).Efficiency : 1;

        public double MaxGradeEfficiency => Catalog.GradeOf(3) != null ? Catalog.GradeOf(3).Efficiency : 1;

        /// <summary>Instructores necesarios para un número de bisoños.</summary>
        public int TutorsNeeded(int greens)
        {
            ExperienceDefinition ins = Catalog.Instruction;
            int per = ins != null ? ins.TutorsPerThree : 1;
            return greens <= 0 ? 0 : (greens * per + 2) / 3;
        }

        /// <summary>Recalcula estados de ración, rendimientos y efectos y los pone en el registro de modificadores.</summary>
        internal void Apply()
        {
            ExperienceDefinition ins = Catalog.Instruction;
            double min = MinGradeEfficiency, max = MaxGradeEfficiency;
            for (int i = 0; i < _rosters.Count; i++)
            {
                TradeRoster r = _rosters[i];
                RationingDefinition state = Catalog.RationStateOf(r.State);
                r.Efficiency = state != null ? state.Efficiency : 1;
                int needed = TutorsNeeded(r.Greens);
                r.Coverage = r.Instructing && needed > 0 ? Math.Min(1, (double)r.Tutors / needed) : 0;
                double tutors = r.TutorSkill;
                if (r.Instructing && ins != null && r.Tutors > 0)
                {
                    int engaged = Math.Min(r.Tutors, needed);
                    tutors -= ins.TutorCost * engaged * (r.TutorSkill / r.Tutors);
                }

                r.Effective = r.Efficiency * MoraleEfficiency * (tutors + r.GreenSkill);
                _scratch.Clear();
                for (int k = 0; k < r.Definition.Effects.Count; k++)
                {
                    TradeEffect e = r.Definition.Effects[k];
                    double v = EffectValue(e, r.Definition, r.Effective);
                    r.Values[k] = v;
                    if (!IsNeutral(e, v)) _scratch.Add(ModifierOf(e, v));
                }

                double p = r.Proficiency;
                for (int k = 0; k < r.Definition.Proficiency.Count; k++)
                {
                    TradeEffect e = r.Definition.Proficiency[k];
                    double v = ProficiencyValue(e, p, min, max);
                    r.ProficiencyValues[k] = v;
                    if (!IsNeutral(e, v)) _scratch.Add(ModifierOf(e, v));
                }

                if (_modifiers == null) continue;
                if (_scratch.Count == 0) _modifiers.ClearSource(r.Source);
                else _modifiers.SetSource(r.Source, _scratch);
            }
        }

        /// <summary>Recuenta presentes, en instrucción, en enfermería y por grado a partir de la filiación.</summary>
        internal void Recount(long now)
        {
            for (int i = 0; i < _rosters.Count; i++)
            {
                TradeRoster r = _rosters[i];
                r.Present = 0;
                r.Training = 0;
                r.Injured = 0;
                r.Greens = 0;
                r.Tutors = 0;
                r.GreenSkill = 0;
                r.TutorSkill = 0;
                for (int k = 0; k < r.Grades.Length; k++) r.Grades[k] = 0;
            }

            for (int i = 0; i < _staff.Count; i++)
            {
                RearStaffMember m = _staff[i];
                TradeRoster r = Of(m.Trade);
                if (r == null) continue;
                r.Present++;
                if (m.Grade >= 0 && m.Grade < r.Grades.Length) r.Grades[m.Grade]++;
                if (m.InTraining(now))
                {
                    r.Training++;
                    continue;
                }

                if (m.Injured(now))
                {
                    r.Injured++;
                    continue;
                }

                ExperienceDefinition g = Catalog.GradeOf(m.Grade);
                double skill = g != null ? g.Efficiency : 1;
                if (m.Grade == 0 && g != null)
                {
                    r.Greens++;
                    r.GreenSkill += skill;
                }
                else
                {
                    r.Tutors++;
                    r.TutorSkill += skill;
                }
            }

            for (int i = 0; i < _rosters.Count; i++) _rosters[i].Inbound = 0;
            for (int i = 0; i < _requests.Count; i++)
            {
                TradeRoster r = Of(_requests[i].Trade);
                if (r != null) r.Inbound += _requests[i].Count;
            }
        }

        // ---------------------------------------------------------------- Mutaciones

        private void Seed()
        {
            ExperienceDefinition service = Catalog.Service;
            for (int i = 0; i < _rosters.Count; i++)
            {
                TradeRoster r = _rosters[i];
                for (int k = 0; k < r.Definition.Initial; k++)
                {
                    long since;
                    double experience;
                    if (service != null && HasExperience)
                    {
                        // 0.0.57: la dotación inicial lleva en su oficio entre los días mínimo y máximo del servicio,
                        // todos titulares; una sola tirada por efectivo, como antes.
                        int lo = (int)Math.Round(service.InitialMinDays * 1440), span = Math.Max(1, (int)Math.Round((service.InitialMaxDays - service.InitialMinDays) * 1440));
                        experience = lo + _rng.NextInt(span);
                        since = -(long)experience;
                    }
                    else
                    {
                        since = -_rng.NextInt(InitialSeniorityMinutes);
                        experience = -since;
                    }

                    RearStaffMember m = NewMember(r.Trade, RearOrigin.Initial, since);
                    SetExperience(m, experience);
                    _staff.Add(m);
                }
            }

            Recount(0);
        }

        /// <summary>Fija la experiencia de un efectivo y su grado. Devuelve si el grado cambió.</summary>
        internal bool SetExperience(RearStaffMember m, double minutes)
        {
            m.Experience = Math.Max(0, minutes);
            int g = HasExperience ? Catalog.GradeFor(m.ExperienceDays) : GameCatalog.NeutralGrade;
            bool changed = g != m.Grade;
            m.Grade = g;
            return changed;
        }

        internal RearStaffMember NewMember(RearTrade trade, RearOrigin origin, long joined)
        {
            IReadOnlyList<string> given = Catalog.GivenNames, surnames = Catalog.Surnames;
            string g = given.Count > 0 ? given[_rng.NextInt(given.Count)] : string.Empty;
            string s = surnames.Count > 0 ? surnames[_rng.NextInt(surnames.Count)] : string.Empty;
            return new RearStaffMember(NextSerial++, g, s, trade, origin, joined);
        }

        internal void AddMember(RearStaffMember m) => _staff.Add(m);

        /// <summary>
        /// Relevo en el sitio (0.0.63, cuadro de veteranos): un maestro que pasa con el repliegue toma la
        /// filiación, el oficio y la situación de un efectivo de la dotación inicial, que no llega a
        /// incorporarse, con su experiencia en minutos de oficio. No tira dados. Devuelve el maestro, o null
        /// si el efectivo ya no está en la plantilla.
        /// </summary>
        public RearStaffMember Relieve(RearStaffMember displaced, string given, string surname, double experience)
        {
            int index = displaced != null ? _staff.IndexOf(displaced) : -1;
            if (index < 0) return null;
            double minutes = Math.Max(0, experience);
            long since = Math.Min(displaced.Since, -(long)Math.Round(minutes));
            var m = new RearStaffMember(displaced.Serial, given, surname, displaced.Trade, RearOrigin.Cadre, since)
            {
                TrainingUntil = displaced.TrainingUntil,
                InjuredUntil = displaced.InjuredUntil,
            };
            SetExperience(m, minutes);
            _staff[index] = m;
            Recount(Math.Max(0, Now));
            Touch();
            return m;
        }

        /// <summary>Efectivo de la plantilla por número, o null.</summary>
        public RearStaffMember BySerial(int serial)
        {
            for (int i = 0; i < _staff.Count; i++) if (_staff[i].Serial == serial) return _staff[i];
            return null;
        }

        /// <summary>
        /// Incidente táctico (0.0.66): pasan a enfermería hasta <paramref name="count"/> hombres en servicio (ni en
        /// instrucción ni ya en enfermería), elegidos con el flujo aleatorio <paramref name="rng"/> del incidente, durante
        /// <paramref name="minutes"/> minutos. Asienta cada baja en el diario de personal con <paramref name="cause"/> y
        /// recalcula presentes y rendimientos en el acto. Devuelve los hombres afectados.
        /// </summary>
        public IReadOnlyList<RearStaffMember> Hospitalize(int count, long now, long minutes, string cause, DeterministicRandom rng)
        {
            var hit = new List<RearStaffMember>();
            if (count <= 0 || minutes <= 0) return hit;
            var pool = new List<RearStaffMember>();
            for (int i = 0; i < _staff.Count; i++)
            {
                if (_staff[i].OnDuty(now)) pool.Add(_staff[i]);
            }

            while (hit.Count < count && pool.Count > 0)
            {
                int k = pool.Count <= 1 || rng == null ? 0 : rng.NextInt(pool.Count);
                RearStaffMember m = pool[k];
                pool.RemoveAt(k);
                m.InjuredUntil = now + minutes;
                hit.Add(m);
                TradeRoster r = Of(m.Trade);
                Record(now, RearEntryKind.Accident, (cause ?? "INCIDENTE") + ": " + m.Name + ", " + (r != null ? r.Definition.Singular : m.Trade.ToString())
                    + ", A ENFERMERÍA " + (minutes / 60).ToString(CultureInfo.InvariantCulture) + " H. ALTA PREVISTA " + When(m.InjuredUntil) + ".");
            }

            if (hit.Count > 0)
            {
                Recount(now);
                Apply();
                Touch();
            }

            return hit;
        }

        /// <summary>Tirada uniforme en [0, 1) del flujo aleatorio de la jefatura.</summary>
        internal double Roll() => _rng.NextDouble();

        internal int RollInt(int n) => n <= 1 ? 0 : _rng.NextInt(n);

        internal void RemoveMember(RearStaffMember m) => _staff.Remove(m);

        /// <summary>
        /// El de menos experiencia del oficio (el más moderno a igualdad), en su puesto si se pide: es quien
        /// causa baja, se reconvierte o retira el Alto Mando, para no perder veteranos.
        /// </summary>
        internal RearStaffMember Newest(RearTrade trade, bool onDutyOnly, long now)
        {
            RearStaffMember best = null;
            for (int i = 0; i < _staff.Count; i++)
            {
                RearStaffMember m = _staff[i];
                if (m.Trade != trade) continue;
                if (onDutyOnly && !m.OnDuty(now)) continue;
                if (best == null || m.Experience < best.Experience - 1e-9
                    || (Math.Abs(m.Experience - best.Experience) <= 1e-9 && (m.Since > best.Since || (m.Since == best.Since && m.Serial > best.Serial)))) best = m;
            }

            return best;
        }

        internal RearRequest AddRequest(RearTrade trade, int count, long now, long arrives, bool seasoned = false)
        {
            var r = new RearRequest { Number = NextRequest++, Trade = trade, Count = count, RequestedAt = now, ArrivesAt = arrives, Seasoned = seasoned };
            _requests.Add(r);
            return r;
        }

        internal void RemoveRequestAt(int index) => _requests.RemoveAt(index);

        internal void Record(long minute, RearEntryKind kind, string text)
        {
            _journal.Insert(0, new RearEntry { Minute = minute, Kind = kind, Text = text ?? string.Empty });
            if (_journal.Count > MaxJournal) _journal.RemoveAt(_journal.Count - 1);
            Touch();
        }

        internal void AddReport(RearReport r)
        {
            _reports.Insert(0, r);
            if (_reports.Count > MaxReports) _reports.RemoveAt(_reports.Count - 1);
            Touch();
        }

        /// <summary>Anota la fracción de ración de una comida y recalcula el estado del oficio. Devuelve si cambió.</summary>
        internal bool PushMeal(TradeRoster r, double fraction, long now)
        {
            r.Ring[r.RingNext] = Math.Max(0, Math.Min(1, fraction));
            r.RingNext = (r.RingNext + 1) % r.Ring.Length;
            double sum = 0;
            for (int i = 0; i < r.Ring.Length; i++) sum += r.Ring[i];
            r.Fraction = sum / r.Ring.Length;
            int before = r.State;
            r.State = Catalog.RationStateFor(r.Fraction);
            bool hungry = r.State >= 3 && r.Present > 0;
            if (hungry && r.HungrySince < 0) r.HungrySince = now;
            else if (!hungry) r.HungrySince = -1;
            return r.State != before;
        }

        internal void ResetDay()
        {
            DayConsumed = 0;
            DayReceived = 0;
            DayLost = 0;
            DayShort = 0;
            DayRequested = 0;
            DayAccidents = 0;
            DayPromotions = 0;
            DayField = 0;
            for (int i = 0; i < _rosters.Count; i++) _rosters[i].DayRations = 0;
        }

        // ---------------------------------------------------------------- Textos

        public static string When(long minute)
        {
            long day = Math.Max(0, minute) / 1440;
            long m = Math.Max(0, minute) % 1440;
            return "D+" + day.ToString(CultureInfo.InvariantCulture) + " " + (m / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (m % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        public static string Clock(int minuteOfDay) => (minuteOfDay / 60).ToString("00", CultureInfo.InvariantCulture) + (minuteOfDay % 60).ToString("00", CultureInfo.InvariantCulture);

        public static string Amount(double rations)
        {
            double r = Math.Round(rations, 1);
            return Math.Abs(r - Math.Round(r)) < 1e-9 ? r.ToString("0", CultureInfo.InvariantCulture) : r.ToString("0.0", CultureInfo.InvariantCulture);
        }

        public static string Days(double days)
        {
            if (double.IsInfinity(days)) return "SIN CONSUMO";
            if (days >= 99) return "MÁS DE 99 DÍAS";
            return days.ToString("0.0", CultureInfo.InvariantCulture) + (Math.Abs(days - 1) < 0.05 ? " DÍA" : " DÍAS");
        }

        /// <summary>"2 CONDUCTORES" o "1 CONDUCTOR".</summary>
        public static string HeadsText(TradeDefinition d, int n) => n.ToString(CultureInfo.InvariantCulture) + " " + (n == 1 ? d.Singular : d.Name);

        /// <summary>El mismo texto que <see cref="When"/>, compuesto en <paramref name="into"/> (0.0.92).</summary>
        public static TextComposer AddWhen(TextComposer into, long minute)
        {
            long day = Math.Max(0, minute) / 1440;
            long m = Math.Max(0, minute) % 1440;
            return into.Add("D+").Add(day).Add(' ').Add(m / 60, "00").Add(':').Add(m % 60, "00");
        }

        /// <summary>El mismo texto que <see cref="Clock"/>, compuesto en <paramref name="into"/> (0.0.92).</summary>
        public static TextComposer AddClock(TextComposer into, int minuteOfDay) => into.Add(minuteOfDay / 60, "00").Add(minuteOfDay % 60, "00");

        /// <summary>El mismo texto que <see cref="Amount"/>, compuesto en <paramref name="into"/> (0.0.92).</summary>
        public static TextComposer AddAmount(TextComposer into, double rations)
        {
            double r = Math.Round(rations, 1);
            return into.Add(r, Math.Abs(r - Math.Round(r)) < 1e-9 ? "0" : "0.0");
        }

        /// <summary>El mismo texto que <see cref="Days"/>, compuesto en <paramref name="into"/> (0.0.92).</summary>
        public static TextComposer AddDays(TextComposer into, double days)
        {
            if (double.IsInfinity(days)) return into.Add("SIN CONSUMO");
            if (days >= 99) return into.Add("MÁS DE 99 DÍAS");
            return into.Add(days, "0.0").Add(Math.Abs(days - 1) < 0.05 ? " DÍA" : " DÍAS");
        }

        /// <summary>El mismo texto que <see cref="HeadsText"/>, compuesto en <paramref name="into"/> (0.0.92).</summary>
        public static TextComposer AddHeadsText(TextComposer into, TradeDefinition d, int n) => into.Add(n).Add(' ').Add(n == 1 ? d.Singular : d.Name);

        public string OriginName(RearOrigin o)
        {
            switch (o)
            {
                case RearOrigin.Request: return "INCORPORADO POR PETICIÓN";
                case RearOrigin.Retrained: return "RECONVERTIDO";
                case RearOrigin.Transfer: return "TRASLADADO DE OTRA UNIDAD";
                case RearOrigin.Cadre: return "MAESTRO DEL CUADRO DE VETERANOS";
                default: return "DOTACIÓN INICIAL";
            }
        }

        // ---------------------------------------------------------------- Persistencia

        public string SaveKey => "eco.rear";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            if (!Configured) return root;
            root.Set("now", Now).Set("order", RationOrder).Set("serial", NextSerial).Set("request", NextRequest).Set("dayRequested", DayRequested)
                .Set("dayConsumed", DayConsumed).Set("dayReceived", DayReceived).Set("dayLost", DayLost).Set("dayShort", DayShort)
                .Set("consumed", TotalConsumed).Set("received", TotalReceived).Set("lost", TotalLost).Set("short", TotalShort)
                .Set("arrivals", TotalArrivals).Set("discharges", TotalDischarges).Set("retrained", TotalRetrained).Set("withdrawn", TotalWithdrawn)
                .Set("meals", TotalMeals).Set("shortMeals", TotalShortMeals).Set("lowWarned", LowWarned)
                .Set("dayAcc", DayAccidents).Set("dayProm", DayPromotions).Set("acc", TotalAccidents).Set("evac", TotalEvacuated).Set("prom", TotalPromotions);
            if (MoraleLevel != MoraleLevel.Steady) root.Set("mor", (int)MoraleLevel);
            if (DayField > 0) root.Set("dayField", DayField);
            if (TotalField > 0) root.Set("field", TotalField);
            var rosters = new JsonArray();
            for (int i = 0; i < _rosters.Count; i++)
            {
                TradeRoster r = _rosters[i];
                var ring = new JsonArray();
                for (int k = 0; k < r.Ring.Length; k++) ring.Add(r.Ring[k]);
                rosters.Add(new JsonObject().Set("id", r.Definition.Id).Set("priority", r.Priority).Set("ring", ring).Set("next", r.RingNext).Set("state", r.State)
                    .Set("hungry", r.HungrySince).Set("day", r.DayRations).Set("in", r.TotalReceived).Set("out", r.TotalDischarged).Set("rin", r.TotalRetrainedIn)
                    .Set("rout", r.TotalRetrainedOut).Set("wd", r.TotalWithdrawn).Set("ins", r.Instruction).Set("acc", r.TotalAccidents).Set("evac", r.TotalEvacuated)
                    .Set("prom", r.TotalPromotions));
            }

            root.Set("rosters", rosters);
            var staff = new JsonArray();
            for (int i = 0; i < _staff.Count; i++)
            {
                RearStaffMember m = _staff[i];
                staff.Add(new JsonObject().Set("n", m.Serial).Set("g", m.Given).Set("s", m.Surname).Set("t", (int)m.Trade).Set("o", (int)m.Origin).Set("j", m.Joined)
                    .Set("since", m.Since).Set("tr", m.TrainingUntil).Set("x", m.Experience).Set("inj", m.InjuredUntil));
            }

            root.Set("staff", staff);
            var requests = new JsonArray();
            for (int i = 0; i < _requests.Count; i++)
            {
                RearRequest r = _requests[i];
                requests.Add(new JsonObject().Set("n", r.Number).Set("t", (int)r.Trade).Set("c", r.Count).Set("at", r.RequestedAt).Set("eta", r.ArrivesAt).Set("sea", r.Seasoned));
            }

            root.Set("requests", requests);
            var journal = new JsonArray();
            for (int i = 0; i < _journal.Count; i++) journal.Add(new JsonObject().Set("m", _journal[i].Minute).Set("k", (int)_journal[i].Kind).Set("x", _journal[i].Text));
            root.Set("journal", journal);
            var reports = new JsonArray();
            for (int i = 0; i < _reports.Count; i++)
            {
                RearReport r = _reports[i];
                reports.Add(new JsonObject().Set("d", r.Day).Set("m", r.Minute).Set("h", r.Heads).Set("tr", r.Training).Set("in", r.Inbound).Set("c", r.Consumed)
                    .Set("r", r.Received).Set("l", r.Lost).Set("sh", r.Short).Set("st", r.Stock).Set("days", double.IsInfinity(r.Days) ? -1 : r.Days).Set("s", r.State)
                    .Set("acc", r.Accidents).Set("prom", r.Promotions).Set("inj", r.Injured).Set("g", GradesArray(r.Grades)).Set("f", r.Field).Set("mor", (int)r.Morale).Set("x", r.Text));
            }

            root.Set("reports", reports);
            return root;
        }

        private static JsonArray GradesArray(int[] grades)
        {
            var a = new JsonArray();
            for (int i = 0; i < grades.Length; i++) a.Add(grades[i]);
            return a;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            if (!Configured) return;
            _staff.Clear();
            _requests.Clear();
            _journal.Clear();
            _reports.Clear();
            for (int i = 0; i < _rosters.Count; i++) _rosters[i].Reset();
            if (!state.Has("staff"))
            {
                // Partida anterior a la 0.0.56: la base conserva la dotación inicial con la que se abrió.
                NextSerial = 1;
                Seed();
                Now = -1;
                Apply();
                Touch();
                return;
            }

            Now = state.GetLong("now", -1);
            RationOrder = Math.Max(0, Math.Min(3, state.GetInt("order", 0)));
            if (Catalog.RationOrderOf(RationOrder) == null) RationOrder = 0;
            MoraleLevel = (MoraleLevel)Math.Max(0, Math.Min((int)MoraleLevel.Excellent, state.GetInt("mor", (int)MoraleLevel.Steady)));
            DayField = Math.Max(0, state.GetDouble("dayField", 0));
            TotalField = Math.Max(0, state.GetDouble("field", 0));
            NextSerial = Math.Max(1, state.GetInt("serial", 1));
            NextRequest = Math.Max(1, state.GetInt("request", 1));
            DayRequested = Math.Max(0, state.GetInt("dayRequested", 0));
            DayConsumed = Math.Max(0, state.GetDouble("dayConsumed", 0));
            DayReceived = Math.Max(0, state.GetDouble("dayReceived", 0));
            DayLost = Math.Max(0, state.GetDouble("dayLost", 0));
            DayShort = Math.Max(0, state.GetDouble("dayShort", 0));
            TotalConsumed = Math.Max(0, state.GetDouble("consumed", 0));
            TotalReceived = Math.Max(0, state.GetDouble("received", 0));
            TotalLost = Math.Max(0, state.GetDouble("lost", 0));
            TotalShort = Math.Max(0, state.GetDouble("short", 0));
            TotalArrivals = Math.Max(0, state.GetInt("arrivals", 0));
            TotalDischarges = Math.Max(0, state.GetInt("discharges", 0));
            TotalRetrained = Math.Max(0, state.GetInt("retrained", 0));
            TotalWithdrawn = Math.Max(0, state.GetInt("withdrawn", 0));
            TotalMeals = Math.Max(0, state.GetInt("meals", 0));
            TotalShortMeals = Math.Max(0, state.GetInt("shortMeals", 0));
            LowWarned = state.GetBool("lowWarned", false);
            DayAccidents = Math.Max(0, state.GetInt("dayAcc", 0));
            DayPromotions = Math.Max(0, state.GetInt("dayProm", 0));
            TotalAccidents = Math.Max(0, state.GetInt("acc", 0));
            TotalEvacuated = Math.Max(0, state.GetInt("evac", 0));
            TotalPromotions = Math.Max(0, state.GetInt("prom", 0));

            JsonArray rosters = state.GetArray("rosters", true);
            for (int i = 0; rosters != null && i < rosters.Count; i++)
            {
                JsonObject o = rosters[i].AsObject();
                TradeRoster r = null;
                string id = o.GetString("id", string.Empty);
                for (int k = 0; k < _rosters.Count; k++) if (_rosters[k].Definition.Id == id) r = _rosters[k];
                if (r == null) continue;
                r.Priority = o.GetBool("priority", false);
                JsonArray ring = o.GetArray("ring", true);
                for (int k = 0; ring != null && k < ring.Count && k < r.Ring.Length; k++) r.Ring[k] = Math.Max(0, Math.Min(1, ring[k].AsDouble()));
                r.RingNext = Math.Max(0, Math.Min(r.Ring.Length - 1, o.GetInt("next", 0)));
                double sum = 0;
                for (int k = 0; k < r.Ring.Length; k++) sum += r.Ring[k];
                r.Fraction = sum / r.Ring.Length;
                r.State = Math.Max(0, Math.Min(3, o.GetInt("state", 0)));
                r.HungrySince = o.GetLong("hungry", -1);
                r.DayRations = Math.Max(0, o.GetDouble("day", 0));
                r.TotalReceived = Math.Max(0, o.GetInt("in", 0));
                r.TotalDischarged = Math.Max(0, o.GetInt("out", 0));
                r.TotalRetrainedIn = Math.Max(0, o.GetInt("rin", 0));
                r.TotalRetrainedOut = Math.Max(0, o.GetInt("rout", 0));
                r.TotalWithdrawn = Math.Max(0, o.GetInt("wd", 0));
                r.Instruction = o.GetBool("ins", false);
                r.TotalAccidents = Math.Max(0, o.GetInt("acc", 0));
                r.TotalEvacuated = Math.Max(0, o.GetInt("evac", 0));
                r.TotalPromotions = Math.Max(0, o.GetInt("prom", 0));
            }

            JsonArray staff = state.GetArray("staff", true);
            for (int i = 0; staff != null && i < staff.Count; i++)
            {
                JsonObject o = staff[i].AsObject();
                int t = o.GetInt("t", 0);
                if (t < 0 || t >= _byTrade.Length || _byTrade[t] == null) continue;
                var m = new RearStaffMember(o.GetInt("n", 0), o.GetString("g", string.Empty), o.GetString("s", string.Empty), (RearTrade)t,
                    (RearOrigin)Math.Max(0, Math.Min((int)RearOrigin.Cadre, o.GetInt("o", 0))), o.GetLong("j", 0))
                {
                    Since = o.GetLong("since", 0),
                    TrainingUntil = o.GetLong("tr", -1),
                    InjuredUntil = o.GetLong("inj", -1),
                };

                // Partida de la 0.0.56: la experiencia es el tiempo en el oficio (fuera de la instrucción de reconversión).
                long start = m.TrainingUntil >= 0 ? Math.Max(m.Since, m.TrainingUntil) : m.Since;
                double experience = o.Has("x") ? o.GetDouble("x", 0) : Math.Max(0, Math.Max(0, Now) - start);
                SetExperience(m, experience);
                _staff.Add(m);
            }

            JsonArray requests = state.GetArray("requests", true);
            for (int i = 0; requests != null && i < requests.Count; i++)
            {
                JsonObject o = requests[i].AsObject();
                int t = o.GetInt("t", 0);
                if (t < 0 || t >= _byTrade.Length || _byTrade[t] == null) continue;
                _requests.Add(new RearRequest
                {
                    Number = o.GetInt("n", 0), Trade = (RearTrade)t, Count = Math.Max(1, o.GetInt("c", 1)), RequestedAt = o.GetLong("at", 0), ArrivesAt = o.GetLong("eta", 0),
                    Seasoned = o.GetBool("sea", false),
                });
            }

            JsonArray journal = state.GetArray("journal", true);
            for (int i = 0; journal != null && i < journal.Count && i < MaxJournal; i++)
            {
                JsonObject o = journal[i].AsObject();
                _journal.Add(new RearEntry { Minute = o.GetLong("m", 0), Kind = (RearEntryKind)o.GetInt("k", 0), Text = o.GetString("x", string.Empty) });
            }

            JsonArray reports = state.GetArray("reports", true);
            for (int i = 0; reports != null && i < reports.Count && i < MaxReports; i++)
            {
                JsonObject o = reports[i].AsObject();
                double days = o.GetDouble("days", -1);
                var grades = new int[4];
                JsonArray g = o.GetArray("g", true);
                for (int k = 0; g != null && k < g.Count && k < grades.Length; k++) grades[k] = Math.Max(0, g[k].AsInt());
                _reports.Add(new RearReport
                {
                    Accidents = Math.Max(0, o.GetInt("acc", 0)), Promotions = Math.Max(0, o.GetInt("prom", 0)), Injured = Math.Max(0, o.GetInt("inj", 0)), Grades = grades,
                    Field = Math.Max(0, o.GetDouble("f", 0)), Morale = (MoraleLevel)Math.Max(0, Math.Min((int)MoraleLevel.Excellent, o.GetInt("mor", (int)MoraleLevel.Steady))),
                    Day = o.GetLong("d", 0), Minute = o.GetLong("m", 0), Heads = o.GetInt("h", 0), Training = o.GetInt("tr", 0), Inbound = o.GetInt("in", 0),
                    Consumed = o.GetDouble("c", 0), Received = o.GetDouble("r", 0), Lost = o.GetDouble("l", 0), Short = o.GetDouble("sh", 0), Stock = o.GetDouble("st", 0),
                    Days = days < 0 ? double.PositiveInfinity : days, State = o.GetInt("s", 0), Text = o.GetString("x", string.Empty),
                });
            }

            Recount(Math.Max(0, Now));
            Apply();
            Touch();
        }

        public void WriteStateHash(StateHasher hasher)
        {
            if (!Configured) return;
            hasher.Add(Now).Add(RationOrder).Add(NextSerial).Add(NextRequest).Add(DayRequested).Add(DayConsumed).Add(DayReceived).Add(DayLost).Add(DayShort)
                .Add(TotalConsumed).Add(TotalReceived).Add(TotalLost).Add(TotalShort).Add(TotalArrivals).Add(TotalDischarges).Add(TotalRetrained).Add(TotalWithdrawn)
                .Add(TotalMeals).Add(TotalShortMeals).Add(LowWarned).Add(DayAccidents).Add(DayPromotions).Add(TotalAccidents).Add(TotalEvacuated).Add(TotalPromotions)
                .Add((int)MoraleLevel).Add(DayField).Add(TotalField);
            for (int i = 0; i < _rosters.Count; i++)
            {
                TradeRoster r = _rosters[i];
                hasher.Add(r.Definition.Id).Add(r.Present).Add(r.Training).Add(r.Inbound).Add(r.Priority).Add(r.RingNext).Add(r.State).Add(r.HungrySince).Add(r.DayRations)
                    .Add(r.TotalReceived).Add(r.TotalDischarged).Add(r.TotalRetrainedIn).Add(r.TotalRetrainedOut).Add(r.TotalWithdrawn).Add(r.Injured).Add(r.Instruction)
                    .Add(r.TotalAccidents).Add(r.TotalEvacuated).Add(r.TotalPromotions);
                for (int k = 0; k < r.Grades.Length; k++) hasher.Add(r.Grades[k]);
                for (int k = 0; k < r.Ring.Length; k++) hasher.Add(r.Ring[k]);
            }

            hasher.Add(_staff.Count);
            for (int i = 0; i < _staff.Count; i++)
            {
                RearStaffMember m = _staff[i];
                hasher.Add(m.Serial).Add(m.Given).Add(m.Surname).Add((int)m.Trade).Add((int)m.Origin).Add(m.Joined).Add(m.Since).Add(m.TrainingUntil).Add(m.Experience)
                    .Add(m.Grade).Add(m.InjuredUntil);
            }

            hasher.Add(_requests.Count);
            for (int i = 0; i < _requests.Count; i++)
            {
                hasher.Add(_requests[i].Number).Add((int)_requests[i].Trade).Add(_requests[i].Count).Add(_requests[i].RequestedAt).Add(_requests[i].ArrivesAt)
                    .Add(_requests[i].Seasoned);
            }

            hasher.Add(_journal.Count).Add(_reports.Count);
        }
    }
}
