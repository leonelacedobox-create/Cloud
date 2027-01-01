using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;

namespace Retaguardia.Combat.Recon
{
    /// <summary>Resultado de una orden a la Sección de Reconocimiento (0.0.67).</summary>
    public enum ReconResult
    {
        Ok = 0,

        /// <summary>La sección no está en servicio.</summary>
        Inactive = 1,

        /// <summary>Misión o misión en curso desconocida.</summary>
        Unknown = 2,

        /// <summary>Sin la autorización del Alto Mando de la misión.</summary>
        Unauthorized = 3,

        /// <summary>Sector inexistente, o sector indicado para una misión sobre todo el frente.</summary>
        BadSector = 4,

        Fallen = 5,

        /// <summary>Fuera de las horas de salida de la misión.</summary>
        OutOfWindow = 6,

        /// <summary>Ningún equipo libre con hombres aptos para salir.</summary>
        NoTeam = 7,

        Cooldown = 8,

        Insufficient = 9,

        /// <summary>El sector ya tiene una misión de la sección.</summary>
        Covered = 10,

        /// <summary>El plan solo admite misiones de equipo sobre un sector.</summary>
        NotPlannable = 11,
    }

    /// <summary>Cómo termina una misión.</summary>
    public enum ReconEnd
    {
        Completed = 0,

        /// <summary>Repliegue tras un contacto con bajas.</summary>
        Withdrawn = 1,

        /// <summary>Replegada por orden del mando.</summary>
        Recalled = 2,

        /// <summary>El sector de la misión ha caído.</summary>
        Lost = 3,
    }

    /// <summary>Equipo de reconocimiento: plantilla, heridos en el puesto de socorro y vacantes por cubrir.</summary>
    public sealed class ReconTeam
    {
        private readonly List<long> _wounded = new List<long>();
        private readonly List<long> _vacant = new List<long>();

        internal ReconTeam(int index, int men)
        {
            Index = index;
            Men = men;
            Name = "EQUIPO " + (index + 1).ToString(CultureInfo.InvariantCulture);
        }

        public int Index { get; }

        public string Name { get; }

        /// <summary>Plantilla del equipo.</summary>
        public int Men { get; }

        /// <summary>Minutos de alta de los heridos.</summary>
        public IReadOnlyList<long> WoundedUntil => _wounded;

        /// <summary>Minutos en que la reserva cubre cada vacante.</summary>
        public IReadOnlyList<long> VacantUntil => _vacant;

        internal List<long> WoundedList => _wounded;

        internal List<long> VacantList => _vacant;

        public int Wounded => _wounded.Count;

        public int Vacancies => _vacant.Count;

        /// <summary>Hombres aptos (en la base o en misión).</summary>
        public int Fit => Math.Max(0, Men - _wounded.Count - _vacant.Count);

        public ReconMission Mission { get; internal set; }

        public int Missions { get; internal set; }

        public int Casualties { get; internal set; }
    }

    /// <summary>Misión de reconocimiento en curso.</summary>
    public sealed class ReconMission
    {
        internal ReconMission(int serial, ReconDefinition definition, FrontSector sector, ReconTeam team, int men, long start)
        {
            Serial = serial;
            Definition = definition;
            Sector = sector;
            Team = team;
            Men = men;
            StartAt = start;
            EndAt = start + definition.Hours * 60L;
            Code = definition.Abbr + "-" + serial.ToString(CultureInfo.InvariantCulture);
        }

        public int Serial { get; }

        public ReconDefinition Definition { get; }

        /// <summary>Sector de la misión (null: todo el frente).</summary>
        public FrontSector Sector { get; }

        /// <summary>Equipo que la cumple (null: sin equipo).</summary>
        public ReconTeam Team { get; }

        /// <summary>Hombres de la patrulla que siguen aptos.</summary>
        public int Men { get; internal set; }

        public long StartAt { get; }

        public long EndAt { get; internal set; }

        /// <summary>"PAP-4".</summary>
        public string Code { get; }

        /// <summary>"PN" o "TODO EL FRENTE".</summary>
        public string Target => Sector != null ? Sector.Callsign : "TODO EL FRENTE";

        public int Contacts { get; internal set; }

        public int Wounded { get; internal set; }

        public int Dead { get; internal set; }

        /// <summary>La sacó el plan de reconocimiento.</summary>
        public bool Auto { get; internal set; }

        /// <summary>Descubrió una horda en formación.</summary>
        public bool Detected { get; internal set; }

        /// <summary>Último minuto con novedades de la observación continua.</summary>
        public long LastObserved { get; internal set; } = -1;

        public double Progress(long now) => EndAt > StartAt ? Math.Max(0, Math.Min(1, (now - StartAt) / (double)(EndAt - StartAt))) : 1;
    }

    /// <summary>Información de reconocimiento de un sector y su plan.</summary>
    public sealed class SectorIntel
    {
        internal SectorIntel(FrontSector sector)
        {
            Sector = sector;
            Source = "rcn:" + sector.Sector.Id;
        }

        public FrontSector Sector { get; }

        internal string Source { get; }

        /// <summary>Calidad de la última observación (0–1).</summary>
        public double Quality { get; internal set; }

        /// <summary>Minuto de la última observación (−1: sin datos).</summary>
        public long ObservedAt { get; internal set; } = -1;

        /// <summary>Misión de la última observación ("PAP-4").</summary>
        public string By { get; internal set; } = string.Empty;

        /// <summary>Contactos por hora previstos de noche según la observación.</summary>
        public double Contacts { get; internal set; }

        /// <summary>Composición observada.</summary>
        public string Composition { get; internal set; } = string.Empty;

        /// <summary>Valor de la información en vigor en el registro de modificadores.</summary>
        public double Applied { get; internal set; }

        /// <summary>Misión del plan de reconocimiento sobre el sector (null: sin plan).</summary>
        public ReconDefinition Plan { get; internal set; }

        public int Observations { get; internal set; }

        /// <summary>Valor de la información: la calidad, que cae en línea recta hasta cero en la vigencia.</summary>
        public double Value(long now, int validityHours)
        {
            if (ObservedAt < 0 || validityHours <= 0) return 0;
            double left = 1 - (now - ObservedAt) / (validityHours * 60.0);
            return Quality * Math.Max(0, Math.Min(1, left));
        }
    }

    /// <summary>Asiento del diario de la sección.</summary>
    public sealed class ReconEntry
    {
        public long Minute { get; internal set; }

        public string Text { get; internal set; } = string.Empty;

        public bool Adverse { get; internal set; }
    }

    /// <summary>
    /// Sección de Reconocimiento del perímetro (0.0.67): equipos de reconocimiento con sus hombres, heridos
    /// y vacantes; misiones en curso sobre un sector, con sus vecinos o sobre todo el frente; información de
    /// cada sector, que pierde valor con las horas y, mientras vale, adelanta el preaviso de horda sobre el
    /// sector (<c>combat.warning.&lt;sector&gt;</c>) y mejora la vigilancia de sus accesos
    /// (<c>combat.watch.&lt;sector&gt;</c>), como fuente <c>rcn:&lt;sector&gt;</c>; plan de reconocimiento por
    /// sector; diario y totales.
    /// </summary>
    public sealed class ReconState : ISaveParticipant, IStateHashContributor
    {
        public const string Callsign = "SECCIÓN DE RECONOCIMIENTO";

        public const string RandomStream = "cmb.recon";

        public const string SourcePrefix = "rcn:";

        public const int MaxTeams = 6;

        public const int MaxJournal = 16;

        /// <summary>Valor de la información desde el que está AL DÍA.</summary>
        public const double CurrentAt = 0.5;

        /// <summary>Valor de la información desde el que es RECIENTE.</summary>
        public const double RecentAt = 0.25;

        /// <summary>Riesgo de contacto: escala de la amenaza del sector, entre ×0,25 y ×4 de la básica.</summary>
        public const double MinThreatScale = 0.25;

        public const double MaxThreatScale = 4;

        /// <summary>Parte mínima de la calidad que trae una misión interrumpida.</summary>
        public const double PartialFloor = 0.25;


        /// <summary>Minutos en posición antes de que una patrulla de escucha u observatorio pueda descubrir una horda en formación.</summary>

        public const int DetectAfter = 60;

        private readonly GameCatalog _catalog;
        private readonly ModifierRegistry _modifiers;
        private readonly List<ReconTeam> _teams = new List<ReconTeam>();
        private readonly List<ReconMission> _missions = new List<ReconMission>();
        private readonly List<SectorIntel> _intel = new List<SectorIntel>();
        private readonly List<ReconEntry> _journal = new List<ReconEntry>();
        private readonly long[] _lastLaunch;

        public ReconState(GameCatalog catalog, PerimeterState perimeter, ThreatState threat, EconomyState economy, ModifierRegistry modifiers)
        {
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            Perimeter = perimeter ?? throw new ArgumentNullException(nameof(perimeter));
            Threat = threat;
            Economy = economy;
            _modifiers = modifiers;
            Section = catalog.ReconSection;
            _lastLaunch = new long[catalog.ReconMissions.Count];
            for (int i = 0; i < _lastLaunch.Length; i++) _lastLaunch[i] = -1;
            for (int i = 0; i < perimeter.Sectors.Count; i++) _intel.Add(new SectorIntel(perimeter.Sectors[i]));
            LastHordeNight = -1;
            LastReportDay = -1;
        }

        public PerimeterState Perimeter { get; }

        public ThreatState Threat { get; }

        public EconomyState Economy { get; }

        public GameCatalog Catalog => _catalog;

        public ReconDefinition Section { get; }

        public bool Configured => Section != null && _catalog.HasRecon && Economy != null && Perimeter.Sectors.Count > 0;

        public IReadOnlyList<ReconDefinition> Missions => _catalog.ReconMissions;

        /// <summary>La sección ha entrado en servicio.</summary>
        public bool Active { get; internal set; }

        public long Now { get; internal set; } = -1;

        public IReadOnlyList<ReconTeam> Teams => _teams;

        public IReadOnlyList<ReconMission> Underway => _missions;

        public IReadOnlyList<SectorIntel> Intel => _intel;

        public IReadOnlyList<ReconEntry> Journal => _journal;

        public int NextSerial { get; internal set; } = 1;

        /// <summary>Noche de la última horda cuyo preaviso ya se ha contado.</summary>
        public int LastHordeNight { get; internal set; }

        /// <summary>Día del último parte de inteligencia.</summary>
        public int LastReportDay { get; internal set; }

        public int TotalMissions { get; internal set; }

        public int TotalCompleted { get; internal set; }

        public int TotalWithdrawn { get; internal set; }

        public int TotalRecalled { get; internal set; }

        public int TotalAuto { get; internal set; }

        public int TotalContacts { get; internal set; }

        public int TotalWounded { get; internal set; }

        public int TotalDead { get; internal set; }

        /// <summary>Hordas descubiertas en formación por una patrulla.</summary>
        public int TotalDetected { get; internal set; }

        /// <summary>Hordas con el preaviso adelantado por la información del sector.</summary>
        public int TotalForewarned { get; internal set; }

        /// <summary>Minutos de preaviso de horda ganados, por descubrimiento o por información.</summary>
        public long TotalLeadMinutes { get; internal set; }

        public int Revision { get; private set; }

        /// <summary>Equipos de la sección: la plantilla más los de las mejoras.</summary>
        public int TeamTarget
        {
            get
            {
                if (Section == null) return 0;
                double extra = _modifiers != null ? _modifiers.Apply(StatKeys.ReconTeams, 0) : 0;
                return Math.Max(1, Math.Min(MaxTeams, Section.Teams + (int)Math.Round(Math.Max(0, extra))));
            }
        }

        // ---------------------------------------------------------------- Consultas

        public SectorIntel IntelOf(FrontSector s) => s != null && s.Index >= 0 && s.Index < _intel.Count ? _intel[s.Index] : null;

        /// <summary>Valor de la información del sector ahora.</summary>
        public double ValueOf(FrontSector s)
        {
            SectorIntel i = IntelOf(s);
            return i != null && Section != null ? i.Value(Now, Section.Validity) : 0;
        }

        public static string LevelText(double value) => value >= CurrentAt - 1e-9 ? "AL DÍA" : value >= RecentAt - 1e-9 ? "RECIENTE" : value > 1e-9 ? "ANTIGUA" : "SIN DATOS";

        public ReconDefinition MissionOf(string id)
        {
            for (int i = 0; i < Missions.Count; i++) if (string.Equals(Missions[i].Id, id, StringComparison.Ordinal)) return Missions[i];
            return null;
        }

        public ReconMission Find(int serial)
        {
            for (int i = 0; i < _missions.Count; i++) if (_missions[i].Serial == serial) return _missions[i];
            return null;
        }

        /// <summary>Misión de la sección sobre el sector (las de todo el frente no cuentan).</summary>
        public ReconMission On(FrontSector s)
        {
            for (int i = 0; i < _missions.Count; i++) if (_missions[i].Sector == s) return _missions[i];
            return null;
        }

        /// <summary>Equipo libre con más hombres aptos (a igualdad, el de menor número); null si ninguno puede salir.</summary>
        public ReconTeam FreeTeam()
        {
            ReconTeam best = null;
            for (int i = 0; i < _teams.Count; i++)
            {
                ReconTeam t = _teams[i];
                if (t.Mission != null || t.Fit < Section.MinMen) continue;
                if (best == null || t.Fit > best.Fit) best = t;
            }

            return best;
        }

        public int FreeTeams
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _teams.Count; i++) if (_teams[i].Mission == null && _teams[i].Fit >= Section.MinMen) n++;
                return n;
            }
        }

        public int TeamsOut
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _teams.Count; i++) if (_teams[i].Mission != null) n++;
                return n;
            }
        }

        /// <summary>Minuto en que la misión sale de su enfriamiento (−1: sin enfriamiento).</summary>
        public long ReadyAt(ReconDefinition d)
        {
            int k = IndexOf(d);
            if (k < 0 || d.Cooldown <= 0 || _lastLaunch[k] < 0) return -1;
            return _lastLaunch[k] + d.Cooldown * 60L;
        }

        public long LastLaunch(ReconDefinition d)
        {
            int k = IndexOf(d);
            return k >= 0 ? _lastLaunch[k] : -1;
        }

        private int IndexOf(ReconDefinition d)
        {
            for (int i = 0; i < Missions.Count; i++) if (Missions[i] == d) return i;
            return -1;
        }

        /// <summary>
        /// Comprueba una misión: sección en servicio, autorización, sector (ninguno para todo el frente),
        /// sector no caído y sin otra misión, horas de salida, enfriamiento, equipo libre y coste en Base
        /// Central. El detalle explica la denegación.
        /// </summary>
        public ReconResult Check(ReconDefinition d, FrontSector s, IUnlockQuery unlocks, long now, out string detail, out ReconTeam team)
        {
            team = null;
            detail = string.Empty;
            if (!Configured || !Active)
            {
                detail = "SECCIÓN DE RECONOCIMIENTO FUERA DE SERVICIO";
                return ReconResult.Inactive;
            }

            if (d == null || d.Kind != ReconKind.Mission)
            {
                detail = "MISIÓN NO PREVISTA";
                return ReconResult.Unknown;
            }

            if (d.Unlock.Length > 0 && (unlocks == null || !unlocks.IsUnlocked(d.Unlock)))
            {
                detail = "SIN AUTORIZACIÓN DEL ALTO MANDO";
                return ReconResult.Unauthorized;
            }

            if ((d.Coverage == ReconCoverage.All) != (s == null))
            {
                detail = d.Coverage == ReconCoverage.All ? "LA MISIÓN CUBRE TODO EL FRENTE" : "SIN SECTOR DESIGNADO";
                return ReconResult.BadSector;
            }

            if (s != null && s.Fallen)
            {
                detail = "SECTOR " + s.Callsign + " CAÍDO";
                return ReconResult.Fallen;
            }

            ReconMission busy = s != null ? On(s) : null;
            if (busy != null)
            {
                detail = "SECTOR " + s.Callsign + " CUBIERTO POR " + busy.Code;
                return ReconResult.Covered;
            }

            int hour = (int)(now % 1440 / 60);
            if (!d.Allows(hour))
            {
                detail = d.WindowText;
                return ReconResult.OutOfWindow;
            }

            long ready = ReadyAt(d);
            if (ready > now)
            {
                detail = "DISPONIBLE DE NUEVO A LAS " + ThreatState.Clock(ready);
                return ReconResult.Cooldown;
            }

            if (d.Team)
            {
                team = FreeTeam();
                if (team == null)
                {
                    detail = TeamsOut >= _teams.Count ? "TODOS LOS EQUIPOS EN MISIÓN" : "SIN EQUIPO CON " + Section.MinMen + " HOMBRES APTOS";
                    return ReconResult.NoTeam;
                }
            }

            if (!d.Cost.IsEmpty && !Economy.Base.CanAfford(d.Cost))
            {
                team = null;
                detail = "BASE CENTRAL NO CUBRE EL COSTE: " + Shortfall(d.Cost);
                return ReconResult.Insufficient;
            }

            return ReconResult.Ok;
        }

        // ---------------------------------------------------------------- Mutaciones

        /// <summary>Completa la plantilla de equipos hasta la de las mejoras. Devuelve los equipos nuevos.</summary>
        internal int EnsureTeams()
        {
            int target = TeamTarget, added = 0;
            while (_teams.Count < target)
            {
                _teams.Add(new ReconTeam(_teams.Count, Section.Men));
                added++;
            }

            if (added > 0) Touch();
            return added;
        }

        internal ReconMission Launch(ReconDefinition d, FrontSector s, ReconTeam team, long now, bool auto)
        {
            if (!d.Cost.IsEmpty) Economy.Base.TrySpend(d.Cost);
            var m = new ReconMission(NextSerial++, d, s, team, team != null ? team.Fit : 0, now) { Auto = auto };
            _missions.Add(m);
            if (team != null)
            {
                team.Mission = m;
                team.Missions++;
            }

            int k = IndexOf(d);
            if (k >= 0) _lastLaunch[k] = now;
            TotalMissions++;
            if (auto) TotalAuto++;
            Touch();
            return m;
        }

        internal void Finish(ReconMission m, ReconEnd end)
        {
            _missions.Remove(m);
            if (m.Team != null && m.Team.Mission == m) m.Team.Mission = null;
            switch (end)
            {
                case ReconEnd.Completed: TotalCompleted++; break;
                case ReconEnd.Withdrawn: TotalWithdrawn++; break;
                case ReconEnd.Recalled: TotalRecalled++; break;
            }

            Touch();
        }

        /// <summary>Asienta una observación del sector si mejora la información en vigor.</summary>
        internal bool Observe(FrontSector s, double quality, long now, string by, double contacts, string composition)
        {
            SectorIntel i = IntelOf(s);
            if (i == null || s.Fallen || quality <= 1e-9) return false;
            if (i.Value(now, Section.Validity) > quality + 1e-9) return false;
            i.Quality = Math.Min(1, quality);
            i.ObservedAt = now;
            i.By = by ?? string.Empty;
            i.Contacts = Math.Max(0, contacts);
            i.Composition = composition ?? string.Empty;
            i.Observations++;
            Apply(i, now);
            Touch();
            return true;
        }

        /// <summary>Pone en vigor el valor de la información del sector (redondeado a centésimas).</summary>
        internal bool Apply(SectorIntel i, long now)
        {
            double v = Math.Round(i.Value(now, Section.Validity), 2);
            if (Math.Abs(v - i.Applied) < 1e-9) return false;
            i.Applied = v;
            SetSource(i);
            return true;
        }

        private void SetSource(SectorIntel i)
        {
            if (_modifiers == null) return;
            if (i.Applied <= 1e-9)
            {
                _modifiers.ClearSource(i.Source);
                return;
            }

            _modifiers.SetSource(i.Source, new[]
            {
                new StatModifier(i.Sector.WarningStat, ModifierKind.Add, i.Applied * Section.HordeHours),
                new StatModifier(i.Sector.WatchStat, ModifierKind.Multiply, 1 + i.Applied * Section.Watch),
            });
        }

        /// <summary>Pone en vigor los valores guardados (tras cargar).</summary>
        internal void ApplyAll()
        {
            if (_modifiers == null) return;
            _modifiers.ClearSourcesWithPrefix(SourcePrefix);
            for (int i = 0; i < _intel.Count; i++) SetSource(_intel[i]);
        }

        internal void SetPlan(FrontSector s, ReconDefinition d)
        {
            SectorIntel i = IntelOf(s);
            if (i == null) return;
            i.Plan = d;
            Touch();
        }

        internal void Note(long minute, string text, bool adverse)
        {
            _journal.Insert(0, new ReconEntry { Minute = minute, Text = text, Adverse = adverse });
            while (_journal.Count > MaxJournal) _journal.RemoveAt(_journal.Count - 1);
            Touch();
        }

        internal void Touch() => Revision++;

        // ---------------------------------------------------------------- Textos

        public static string When(long minute) => ThreatState.When(minute);

        /// <summary>"3 H", "1 H 40 MIN", "35 MIN".</summary>
        public static string Span(long minutes)
        {
            if (minutes < 0) minutes = 0;
            long h = minutes / 60, m = minutes % 60;
            if (h == 0) return m.ToString(CultureInfo.InvariantCulture) + " MIN";
            return h.ToString(CultureInfo.InvariantCulture) + " H" + (m > 0 ? " " + m.ToString(CultureInfo.InvariantCulture) + " MIN" : string.Empty);
        }

        public static string Number(double v) => Math.Abs(v - Math.Round(v)) < 1e-9 ? Math.Round(v).ToString("0", CultureInfo.InvariantCulture) : v.ToString("0.#", CultureInfo.InvariantCulture);

        public static string Percent(double v) => Math.Round(v * 100).ToString("0", CultureInfo.InvariantCulture) + " %";

        public static string Rate(double perHour) => perHour.ToString("0.0", CultureInfo.InvariantCulture);

        public static string Men(int n) => n + (n == 1 ? " HOMBRE" : " HOMBRES");

        public string Describe(ItemBundle bundle) => bundle.IsEmpty ? "SIN COSTE" : bundle.Describe(Economy.Catalog);

        public string Shortfall(ItemBundle bundle)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < bundle.Count; i++)
            {
                ItemAmount a = bundle[i];
                double have = Economy.Base.Get(a.Item);
                if (have + 1e-9 >= a.Amount) continue;
                ItemDefinition item = Economy.Catalog[a.Item];
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(Number(have)).Append(" DE ").Append(Number(a.Amount)).Append(item.Unit.Length > 0 ? " " + item.Unit.ToUpperInvariant() + " DE " : " ").Append(item.Name);
            }

            return sb.ToString();
        }

        /// <summary>Hasta cuándo sigue la información del sector en su escalón actual ("AL DÍA HASTA D+2 02:00").</summary>
        public string UntilText(SectorIntel i) => Until(i, out double v, out long until) ? LevelText(v) + " HASTA " + When(until) : string.Empty;

        /// <summary>El mismo texto que <see cref="UntilText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.91).</summary>
        public TextComposer AddUntilText(TextComposer into, SectorIntel i)
            => Until(i, out double v, out long until) ? ThreatState.AddWhen(into.Add(LevelText(v)).Add(" HASTA "), until) : into;

        /// <summary>El valor de la información del sector y el minuto en que baja de escalón; falso si no hay nada que contar.</summary>
        private bool Until(SectorIntel i, out double v, out long until)
        {
            v = 0;
            until = 0;
            if (i == null || i.ObservedAt < 0 || Section == null) return false;
            v = i.Value(Now, Section.Validity);
            if (v <= 1e-9) return false;
            double floor = v >= CurrentAt - 1e-9 ? CurrentAt : v >= RecentAt - 1e-9 ? RecentAt : 0;
            until = i.ObservedAt + (long)Math.Floor(Section.Validity * 60.0 * (1 - floor / Math.Max(1e-9, i.Quality)));
            return true;
        }

        // ---------------------------------------------------------------- Persistencia

        public string SaveKey => "cmb.recon";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            if (!Configured) return root;
            root.Set("active", Active).Set("now", Now).Set("serial", NextSerial).Set("night", LastHordeNight).Set("report", LastReportDay)
                .Set("missions", TotalMissions).Set("completed", TotalCompleted).Set("withdrawn", TotalWithdrawn).Set("recalled", TotalRecalled).Set("auto", TotalAuto)
                .Set("contacts", TotalContacts).Set("wounded", TotalWounded).Set("dead", TotalDead).Set("detected", TotalDetected).Set("forewarned", TotalForewarned)
                .Set("lead", TotalLeadMinutes);
            var teams = new JsonArray();
            for (int i = 0; i < _teams.Count; i++)
            {
                ReconTeam t = _teams[i];
                var w = new JsonArray();
                for (int k = 0; k < t.WoundedList.Count; k++) w.Add(t.WoundedList[k]);
                var v = new JsonArray();
                for (int k = 0; k < t.VacantList.Count; k++) v.Add(t.VacantList[k]);
                teams.Add(new JsonObject().Set("w", w).Set("v", v).Set("n", t.Missions).Set("c", t.Casualties));
            }

            root.Set("teams", teams);
            var missions = new JsonArray();
            for (int i = 0; i < _missions.Count; i++)
            {
                ReconMission m = _missions[i];
                missions.Add(new JsonObject().Set("s", m.Serial).Set("id", m.Definition.Id).Set("sec", m.Sector != null ? m.Sector.Sector.Id : string.Empty)
                    .Set("t", m.Team != null ? m.Team.Index : -1).Set("m", m.Men).Set("a", m.StartAt).Set("b", m.EndAt).Set("c", m.Contacts).Set("w", m.Wounded)
                    .Set("d", m.Dead).Set("auto", m.Auto).Set("det", m.Detected).Set("lo", m.LastObserved));
            }

            root.Set("underway", missions);
            var intel = new JsonArray();
            for (int i = 0; i < _intel.Count; i++)
            {
                SectorIntel x = _intel[i];
                intel.Add(new JsonObject().Set("id", x.Sector.Sector.Id).Set("q", x.Quality).Set("at", x.ObservedAt).Set("by", x.By).Set("c", x.Contacts)
                    .Set("mix", x.Composition).Set("ap", x.Applied).Set("plan", x.Plan != null ? x.Plan.Id : string.Empty).Set("n", x.Observations));
            }

            root.Set("intel", intel);
            var launches = new JsonArray();
            for (int i = 0; i < Missions.Count; i++)
            {
                if (_lastLaunch[i] >= 0) launches.Add(new JsonObject().Set("id", Missions[i].Id).Set("at", _lastLaunch[i]));
            }

            root.Set("launches", launches);
            var journal = new JsonArray();
            for (int i = 0; i < _journal.Count; i++) journal.Add(new JsonObject().Set("m", _journal[i].Minute).Set("x", _journal[i].Text).Set("a", _journal[i].Adverse));
            root.Set("log", journal);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            _modifiers?.ClearSourcesWithPrefix(SourcePrefix);
            _teams.Clear();
            _missions.Clear();
            _journal.Clear();
            for (int i = 0; i < _lastLaunch.Length; i++) _lastLaunch[i] = -1;
            for (int i = 0; i < _intel.Count; i++)
            {
                SectorIntel x = _intel[i];
                x.Quality = 0;
                x.ObservedAt = -1;
                x.By = string.Empty;
                x.Contacts = 0;
                x.Composition = string.Empty;
                x.Applied = 0;
                x.Plan = null;
                x.Observations = 0;
            }

            if (!Configured) return;
            Active = state.GetBool("active", false);
            Now = state.GetLong("now", -1);
            NextSerial = Math.Max(1, state.GetInt("serial", 1));
            LastHordeNight = state.GetInt("night", -1);
            LastReportDay = state.GetInt("report", -1);
            TotalMissions = Math.Max(0, state.GetInt("missions", 0));
            TotalCompleted = Math.Max(0, state.GetInt("completed", 0));
            TotalWithdrawn = Math.Max(0, state.GetInt("withdrawn", 0));
            TotalRecalled = Math.Max(0, state.GetInt("recalled", 0));
            TotalAuto = Math.Max(0, state.GetInt("auto", 0));
            TotalContacts = Math.Max(0, state.GetInt("contacts", 0));
            TotalWounded = Math.Max(0, state.GetInt("wounded", 0));
            TotalDead = Math.Max(0, state.GetInt("dead", 0));
            TotalDetected = Math.Max(0, state.GetInt("detected", 0));
            TotalForewarned = Math.Max(0, state.GetInt("forewarned", 0));
            TotalLeadMinutes = Math.Max(0, state.GetLong("lead", 0));
            JsonArray teams = state.GetArray("teams", true);
            for (int i = 0; teams != null && i < teams.Count && i < MaxTeams; i++)
            {
                JsonObject j = teams[i].AsObject();
                var t = new ReconTeam(i, Section.Men) { Missions = Math.Max(0, j.GetInt("n", 0)), Casualties = Math.Max(0, j.GetInt("c", 0)) };
                JsonArray w = j.GetArray("w", true);
                for (int k = 0; w != null && k < w.Count && t.Fit > 0; k++) t.WoundedList.Add(w[k].AsLong());
                JsonArray v = j.GetArray("v", true);
                for (int k = 0; v != null && k < v.Count && t.Fit > 0; k++) t.VacantList.Add(v[k].AsLong());
                _teams.Add(t);
            }

            JsonArray missions = state.GetArray("underway", true);
            for (int i = 0; missions != null && i < missions.Count; i++)
            {
                JsonObject j = missions[i].AsObject();
                ReconDefinition d = MissionOf(j.GetString("id", string.Empty));
                string sid = j.GetString("sec", string.Empty);
                FrontSector s = sid.Length > 0 ? Perimeter.Find(sid) : null;
                int ti = j.GetInt("t", -1);
                ReconTeam team = ti >= 0 && ti < _teams.Count ? _teams[ti] : null;
                if (d == null || (sid.Length > 0 && s == null) || (d.Team && (team == null || team.Mission != null)))
                {
                    context?.Warn("SECCIÓN DE RECONOCIMIENTO: MISIÓN EN CURSO QUE YA NO ESTÁ EN EL CATÁLOGO " + j.GetString("id", string.Empty) + ".");
                    continue;
                }

                var m = new ReconMission(j.GetInt("s", 0), d, s, d.Team ? team : null, Math.Max(0, j.GetInt("m", 0)), j.GetLong("a", 0))
                {
                    EndAt = j.GetLong("b", 0), Contacts = Math.Max(0, j.GetInt("c", 0)), Wounded = Math.Max(0, j.GetInt("w", 0)), Dead = Math.Max(0, j.GetInt("d", 0)),
                    Auto = j.GetBool("auto", false), Detected = j.GetBool("det", false), LastObserved = j.GetLong("lo", -1),
                };
                _missions.Add(m);
                if (m.Team != null) m.Team.Mission = m;
            }

            JsonArray intel = state.GetArray("intel", true);
            for (int i = 0; intel != null && i < intel.Count; i++)
            {
                JsonObject j = intel[i].AsObject();
                FrontSector s = Perimeter.Find(j.GetString("id", string.Empty));
                SectorIntel x = IntelOf(s);
                if (x == null) continue;
                x.Quality = Math.Max(0, Math.Min(1, j.GetDouble("q", 0)));
                x.ObservedAt = j.GetLong("at", -1);
                x.By = j.GetString("by", string.Empty);
                x.Contacts = Math.Max(0, j.GetDouble("c", 0));
                x.Composition = j.GetString("mix", string.Empty);
                x.Applied = Math.Max(0, Math.Min(1, j.GetDouble("ap", 0)));
                ReconDefinition plan = MissionOf(j.GetString("plan", string.Empty));
                x.Plan = plan != null && Plannable(plan) ? plan : null;
                x.Observations = Math.Max(0, j.GetInt("n", 0));
            }

            JsonArray launches = state.GetArray("launches", true);
            for (int i = 0; launches != null && i < launches.Count; i++)
            {
                JsonObject j = launches[i].AsObject();
                int k = IndexOf(MissionOf(j.GetString("id", string.Empty)));
                if (k >= 0) _lastLaunch[k] = j.GetLong("at", -1);
            }

            JsonArray journal = state.GetArray("log", true);
            for (int i = 0; journal != null && i < journal.Count && i < MaxJournal; i++)
            {
                JsonObject j = journal[i].AsObject();
                _journal.Add(new ReconEntry { Minute = j.GetLong("m", 0), Text = j.GetString("x", string.Empty), Adverse = j.GetBool("a", false) });
            }

            ApplyAll();
            Touch();
        }

        /// <summary>El plan de reconocimiento admite la misión: con equipo y sobre un sector.</summary>
        public static bool Plannable(ReconDefinition d) => d != null && d.Kind == ReconKind.Mission && d.Team && d.Coverage != ReconCoverage.All;

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Active).Add(Now).Add(NextSerial).Add(LastHordeNight).Add(LastReportDay).Add(TotalMissions).Add(TotalCompleted).Add(TotalWithdrawn).Add(TotalRecalled)
                .Add(TotalAuto).Add(TotalContacts).Add(TotalWounded).Add(TotalDead).Add(TotalDetected).Add(TotalForewarned).Add(TotalLeadMinutes).Add(_teams.Count);
            for (int i = 0; i < _teams.Count; i++)
            {
                ReconTeam t = _teams[i];
                hasher.Add(t.Missions).Add(t.Casualties).Add(t.WoundedList.Count);
                for (int k = 0; k < t.WoundedList.Count; k++) hasher.Add(t.WoundedList[k]);
                hasher.Add(t.VacantList.Count);
                for (int k = 0; k < t.VacantList.Count; k++) hasher.Add(t.VacantList[k]);
            }

            hasher.Add(_missions.Count);
            for (int i = 0; i < _missions.Count; i++)
            {
                ReconMission m = _missions[i];
                hasher.Add(m.Serial).Add(m.Definition.Id).Add(m.Sector != null ? m.Sector.Index : -1).Add(m.Team != null ? m.Team.Index : -1).Add(m.Men).Add(m.StartAt)
                    .Add(m.EndAt).Add(m.Contacts).Add(m.Wounded).Add(m.Dead).Add(m.Auto).Add(m.Detected).Add(m.LastObserved);
            }

            for (int i = 0; i < _intel.Count; i++)
            {
                SectorIntel x = _intel[i];
                hasher.Add(x.Quality).Add(x.ObservedAt).Add(x.By).Add(x.Contacts).Add(x.Applied).Add(x.Plan != null ? x.Plan.Id : string.Empty).Add(x.Observations);
            }

            for (int i = 0; i < _lastLaunch.Length; i++) hasher.Add(_lastLaunch[i]);
            hasher.Add(_journal.Count);
        }
    }
}
