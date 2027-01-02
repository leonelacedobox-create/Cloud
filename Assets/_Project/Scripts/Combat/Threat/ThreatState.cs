using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Text;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Combat.Threat
{
    /// <summary>Plan de alerta: postura que el mando del perímetro impone a un sector amenazado (0.0.44).</summary>
    public enum AlertPlan : byte
    {
        Off = 0,
        Reinforced = 1,
        Maximum = 2,
    }

    /// <summary>Grupo de una oleada pendiente de resolver por el mando del perímetro en este minuto.</summary>
    public struct Assault
    {
        public int Sector;
        public int Infected;
        public int Size;
        public int Wave;
    }

    /// <summary>Pico de actividad previsto o en curso sobre un sector.</summary>
    public sealed class ActivityPeak
    {
        public FrontSector Sector { get; internal set; }

        /// <summary>Minuto absoluto de campaña en que se dio el preaviso.</summary>
        public long WarnAt { get; internal set; }

        public long StartAt { get; internal set; }

        public long EndAt { get; internal set; }

        public double Factor { get; internal set; }

        public bool Started { get; internal set; }

        public int Contacts { get; internal set; }

        public int Infected { get; internal set; }
    }

    /// <summary>Horda nocturna prevista, anunciada o en curso sobre un sector.</summary>
    public sealed class Horde
    {
        public FrontSector Sector { get; internal set; }

        /// <summary>Día del enlace de la noche de la horda.</summary>
        public int Night { get; internal set; }

        public long WarnAt { get; internal set; }

        public long StartAt { get; internal set; }

        public int Total { get; internal set; }

        /// <summary>Infectados que aún no han llegado al perímetro.</summary>
        public int Remaining { get; internal set; }

        public int Waves { get; internal set; }

        /// <summary>Oleadas ya lanzadas.</summary>
        public int Wave { get; internal set; }

        public long NextWaveAt { get; internal set; }

        public bool Warned { get; internal set; }

        public int Killed { get; internal set; }

        public int Casualties { get; internal set; }

        public int Dead { get; internal set; }

        public int Breaches { get; internal set; }

        public int Contacts { get; internal set; }

        /// <summary>Infectados batidos por el fuego indirecto antes de alcanzar los accesos (0.0.49).</summary>
        public int Shelled { get; internal set; }

        internal int[] ByKind { get; set; }

        public bool Started => Wave > 0;

        public int KilledOf(int infected) => ByKind != null && infected >= 0 && infected < ByKind.Length ? ByKind[infected] : 0;
    }

    /// <summary>Asiento del historial de hordas.</summary>
    public sealed class HordeRecord
    {
        public string When { get; internal set; } = string.Empty;

        public string Sector { get; internal set; } = string.Empty;

        public int Total { get; internal set; }

        public int Waves { get; internal set; }

        public int Casualties { get; internal set; }

        public int Dead { get; internal set; }

        public int Breaches { get; internal set; }

        /// <summary>Batidos por el fuego indirecto antes de llegar (0.0.49).</summary>
        public int Shelled { get; internal set; }

        /// <summary>Resumen del parte de fin de horda.</summary>
        public string Text { get; internal set; } = string.Empty;
    }

    /// <summary>Informe de la Sección de Inteligencia.</summary>
    public sealed class IntelReport
    {
        public long Minute { get; internal set; }

        public string When { get; internal set; } = string.Empty;

        public string Text { get; internal set; } = string.Empty;

        /// <summary>Preaviso de un pico o de una horda.</summary>
        public bool Warning { get; internal set; }
    }

    /// <summary>
    /// Motor de amenaza (0.0.44, servicio, guardado <c>cmb.threat</c>). Fase de la amenaza según los
    /// días transcurridos desde el enlace con el perímetro (threat.json): frecuencia y composición de
    /// los contactos por clase de infectado (infected.json); picos de actividad sobre un sector con
    /// preaviso; hordas nocturnas en oleadas sobre el sector más expuesto, anunciadas por la Sección de
    /// Inteligencia; plan de alerta que eleva la postura del sector amenazado y la restituye después.
    /// Todo escala con <c>combat.threat</c>: con amenaza nula no hay picos ni hordas.
    /// </summary>
    public sealed class ThreatState : ISaveParticipant, IStateHashContributor
    {
        public const string Callsign = "INTELIGENCIA";

        public const string RandomStream = "cmb.threat";

        /// <summary>Hora de campaña a la que la Sección de Inteligencia evalúa si habrá horda esa noche.</summary>
        public const int HordeHour = 18;

        /// <summary>Primer contacto de una horda: entre las 2200 y las 0100.</summary>
        public const int HordeEarliest = 22 * 60;

        public const int HordeWindowMinutes = 180;

        /// <summary>Intervalo entre oleadas de una horda (min).</summary>
        public const int WaveGapMin = 20;

        public const int WaveGapMax = 45;

        /// <summary>Tamaño de los grupos en que llega cada oleada.</summary>
        public const int GroupMin = 8;

        public const int GroupMax = 25;

        /// <summary>Preaviso base de un pico de actividad y de una horda, en horas.</summary>
        public const double PeakWarningHours = 1;

        public const double HordeWarningHours = 2;

        /// <summary>Contactos en los sectores vecinos del pico: una cuarta parte de su incremento.</summary>
        public const double PeakSpill = 0.25;

        /// <summary>Saturación del fuego de un acceso por cada grupo de la misma oleada que ya lo alcanzó.</summary>
        public const double Saturation = 0.25;

        public const int MaxReports = 10;

        public const int MaxHordes = 6;

        private readonly GameCatalog _catalog;
        private readonly ModifierRegistry _modifiers;
        private readonly List<Assault> _pending = new List<Assault>();
        private readonly List<IntelReport> _reports = new List<IntelReport>();
        private readonly List<HordeRecord> _hordes = new List<HordeRecord>();
        private readonly List<int> _raised = new List<int>();
        private readonly List<SectorPosture> _raisedFrom = new List<SectorPosture>();
        private readonly List<SectorPosture> _raisedTo = new List<SectorPosture>();
        private int[] _killedByKind;
        private int[] _contactsByKind;

        public ThreatState(GameCatalog catalog, PerimeterState perimeter, ModifierRegistry modifiers)
        {
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            Perimeter = perimeter ?? throw new ArgumentNullException(nameof(perimeter));
            _modifiers = modifiers;
            _killedByKind = new int[catalog.Infected.Count];
            _contactsByKind = new int[catalog.Infected.Count];
            NextPeakAt = -1;
            NextHordeDay = -1;
        }

        public PerimeterState Perimeter { get; }

        public GameCatalog Catalog => _catalog;

        /// <summary>La Sección de Inteligencia ha entrado en servicio con el enlace.</summary>
        public bool Active { get; internal set; }

        public ThreatStageDefinition Stage { get; internal set; }

        public AlertPlan Plan { get; internal set; }

        /// <summary>Pico previsto o en curso (null sin indicios).</summary>
        public ActivityPeak Peak { get; internal set; }

        /// <summary>Minuto absoluto de campaña del próximo pico de actividad (−1 sin programar).</summary>
        public long NextPeakAt { get; internal set; }

        /// <summary>Horda prevista (sin anunciar), anunciada o en curso; null si no hay.</summary>
        public Horde Horde { get; internal set; }

        /// <summary>Día del enlace de la próxima noche de horda (−1 sin hordas en la fase).</summary>
        public int NextHordeDay { get; internal set; }

        public int TotalPeaks { get; internal set; }

        public int TotalHordes { get; internal set; }

        public int TotalWaves { get; internal set; }

        public int TotalHordeInfected { get; internal set; }

        public int TotalHordeBreaches { get; internal set; }

        public int TotalStageChanges { get; internal set; }

        public int TotalRaised { get; internal set; }

        public IReadOnlyList<Assault> Pending => _pending;

        public IReadOnlyList<IntelReport> Reports => _reports;

        public IReadOnlyList<HordeRecord> Hordes => _hordes;

        public int KilledOf(InfectedDefinition infected) => infected != null && infected.Index < _killedByKind.Length ? _killedByKind[infected.Index] : 0;

        public int ContactsOf(InfectedDefinition infected) => infected != null && infected.Index < _contactsByKind.Length ? _contactsByKind[infected.Index] : 0;

        /// <summary>Minuto absoluto de campaña del último ciclo de la Sección (los picos y hordas se fechan en él).</summary>
        public long Now { get; internal set; }

        /// <summary>Día de campaña del enlace: la amenaza progresa por días naturales desde él.</summary>
        public int LinkDay { get; internal set; }

        /// <summary>Días naturales desde el enlace (cambian a las 0000).</summary>
        public int Day => Active ? Math.Max(0, (int)(Now / 1440) - LinkDay) : 0;

        /// <summary>
        /// Jornadas de adelanto de las fases sobre su calendario (0.0.95: escenario de campaña, <see cref="StatKeys.ThreatLead"/>;
        /// entero entre 0 y 7).
        /// </summary>
        public int Lead => _modifiers != null ? Math.Max(0, Math.Min(7, (int)Math.Floor(_modifiers.AdditiveOf(StatKeys.ThreatLead) + 1e-9))) : 0;

        /// <summary>Jornada con la que se busca la fase de la amenaza: la del calendario más el adelanto del escenario.</summary>
        public int StageDay => Active ? Day + Lead : 0;

        /// <summary>Horas de preaviso añadidas por los puestos de escucha.</summary>
        public double ExtraWarning => _modifiers != null ? Math.Max(0, _modifiers.Apply(StatKeys.ThreatWarning, 0)) : 0;

        public double PeakWarning => PeakWarningHours + ExtraWarning;

        public double HordeWarning => HordeWarningHours + ExtraWarning;

        /// <summary>Horas de preaviso añadidas sobre un sector por la información de la Sección de Reconocimiento (0.0.67).</summary>
        public double SectorWarning(FrontSector s) => _modifiers != null && s != null ? Math.Max(0, _modifiers.Apply(s.WarningStat, 0)) : 0;

        /// <summary>Preaviso de una horda sobre el sector: el general más el de la información del sector (0.0.67).</summary>
        public double HordeWarningOn(FrontSector s) => HordeWarning + SectorWarning(s);

        public double ThreatFactor => _modifiers != null ? Math.Max(0, _modifiers.Factor(StatKeys.CombatThreat)) : 1;

        /// <summary>Sector bajo un pico de actividad en curso.</summary>
        public bool PeakOn(FrontSector s) => Peak != null && Peak.Started && Peak.Sector == s;

        /// <summary>Sector con una horda anunciada o en curso.</summary>
        public bool HordeOn(FrontSector s) => Horde != null && Horde.Warned && Horde.Sector == s;

        /// <summary>Plan de alerta en vigor sobre el sector (su postura la ha elevado el plan).</summary>
        public bool RaisedOn(FrontSector s) => _raised.IndexOf(s.Index) >= 0;

        /// <summary>Multiplicador de la frecuencia de contactos de un sector: fase y pico de actividad.</summary>
        public double SectorFactor(FrontSector s)
        {
            double f = Stage != null ? Stage.Contacts : 1;
            if (Peak == null || !Peak.Started) return f;
            if (Peak.Sector == s) return f * Peak.Factor;
            if (Peak.Sector.Left == s || Peak.Sector.Right == s) return f * (1 + (Peak.Factor - 1) * PeakSpill);
            return f;
        }

        /// <summary>
        /// Contactos por hora previstos en el sector con la fase del día indicada (0.0.52), con la misma regla
        /// que el perímetro: la frecuencia por la amenaza del sector, la presión enemiga global, el flanco, la
        /// presión de los vecinos caídos, la explotación, la fase de la amenaza y el pico de actividad. El
        /// factor recoge lo que el módulo de amenaza no ve (el hostigamiento de la central de fuegos).
        /// </summary>
        public double ContactsPerHour(FrontSector s, DayPhase phase, double factor = 1)
        {
            if (s == null || s.Fallen) return 0;
            return PerimeterSystem.ContactChance(s, phase, ThreatFactor) * SectorFactor(s) * Math.Max(0, factor) * 60;
        }

        /// <summary>Escalón de amenaza del sector con los contactos por hora previstos (sin otro factor).</summary>
        public ThreatBand BandOf(FrontSector s, DayPhase phase) => BandOf(s, ContactsPerHour(s, phase));

        /// <summary>
        /// Escalón de amenaza del sector (0.0.52): el de horda con una horda anunciada o en curso sobre él;
        /// si no, el más alto cuyos contactos por hora alcanza, un escalón más con un pico de actividad sobre
        /// el sector (sin pasar de MUY ALTA).
        /// </summary>
        public ThreatBand BandOf(FrontSector s, double perHour)
        {
            if (s == null || s.Fallen) return ThreatBand.Low;
            if (HordeOn(s)) return ThreatBand.Horde;
            ThreatBand band = ThreatBand.Low;
            foreach (ThreatBandDefinition d in _catalog.ThreatBands)
            {
                if (d.Band < ThreatBand.Horde && d.Band > band && perHour + 1e-12 >= d.PerHour) band = d.Band;
            }

            if (PeakOn(s) && band < ThreatBand.Severe) band++;
            return band;
        }

        /// <summary>Clase de infectado de un contacto ordinario según la composición de la fase.</summary>
        public InfectedDefinition Pick(DeterministicRandom rng, bool horde = false)
        {
            ThreatStageDefinition stage = Stage;
            if (stage == null || stage.Mix.Count == 0) return _catalog.InfectedOf(InfectedKind.Walker);
            double total = 0;
            for (int i = 0; i < stage.Mix.Count; i++) total += Weight(stage.Mix[i], horde);
            double pick = rng.NextDouble() * total;
            for (int i = 0; i < stage.Mix.Count; i++)
            {
                pick -= Weight(stage.Mix[i], horde);
                if (pick <= 0) return stage.Mix[i].Infected;
            }

            return stage.Mix[stage.Mix.Count - 1].Infected;
        }

        /// <summary>En una horda las masas pesan el doble: el grueso llega concentrado.</summary>
        private static double Weight(ThreatMixEntry m, bool horde) => m.Weight * (horde && m.Infected.Compact ? 2 : 1);

        public static double HordeShare(int wave, int waves)
        {
            double total = 0;
            for (int w = 1; w <= waves; w++) total += 1 + 0.25 * (w - 1);
            return (1 + 0.25 * (wave - 1)) / total;
        }

        // ---------------------------------------------------------------- Cola y cómputo

        internal void Enqueue(Assault a) => _pending.Add(a);

        internal void ClearPending() => _pending.Clear();

        /// <summary>Grupo de la oleada mermado por el fuego indirecto antes de llegar (0.0.49).</summary>
        internal void ReplacePending(int index, Assault a) => _pending[index] = a;

        /// <summary>Grupo de la oleada deshecho por el fuego indirecto antes de llegar (0.0.49).</summary>
        internal void RemovePending(int index) => _pending.RemoveAt(index);

        /// <summary>Infectados batidos por el fuego indirecto en todo el frente (0.0.49).</summary>
        public int TotalShelled { get; internal set; }

        /// <summary>
        /// Infectados batidos por el fuego indirecto antes de alcanzar los accesos (0.0.49): cuentan como
        /// abatidos de su clase y, si eran de la horda, en su balance.
        /// </summary>
        internal void Shelled(InfectedDefinition kind, int killed, bool horde)
        {
            if (killed <= 0) return;
            if (kind != null && kind.Index < _killedByKind.Length) _killedByKind[kind.Index] += killed;
            TotalShelled += killed;
            if (!horde || Horde == null) return;
            Horde h = Horde;
            h.Killed += killed;
            h.Shelled += killed;
            if (kind != null && h.ByKind != null && kind.Index < h.ByKind.Length) h.ByKind[kind.Index] += killed;
        }

        /// <summary>Contacto resuelto por el mando del perímetro (ordinario o de una oleada).</summary>
        internal void Resolved(FrontSector s, InfectedDefinition kind, int size, int wave, int casualties, int killed, bool breach)
        {
            if (kind != null && kind.Index < _killedByKind.Length)
            {
                _killedByKind[kind.Index] += size;
                _contactsByKind[kind.Index]++;
            }

            if (Peak != null && Peak.Started && Peak.Sector == s)
            {
                Peak.Contacts++;
                Peak.Infected += size;
            }

            if (wave <= 0 || Horde == null) return;
            Horde h = Horde;
            h.Killed += size;
            h.Casualties += casualties;
            h.Dead += killed;
            h.Contacts++;
            if (breach) h.Breaches++;
            if (kind != null && h.ByKind != null && kind.Index < h.ByKind.Length) h.ByKind[kind.Index] += size;
            TotalHordeInfected += size;
            if (breach) TotalHordeBreaches++;
        }

        internal void Report(long minute, string text, bool warning)
        {
            _reports.Insert(0, new IntelReport { Minute = minute, When = When(minute), Text = text, Warning = warning });
            if (_reports.Count > MaxReports) _reports.RemoveAt(_reports.Count - 1);
        }

        internal void Archive(HordeRecord record)
        {
            _hordes.Insert(0, record);
            if (_hordes.Count > MaxHordes) _hordes.RemoveAt(_hordes.Count - 1);
        }

        internal int[] NewKindCounts() => new int[_catalog.Infected.Count];

        // ---------------------------------------------------------------- Plan de alerta

        public static SectorPosture PostureOf(AlertPlan plan) => plan == AlertPlan.Maximum ? SectorPosture.Maximum : plan == AlertPlan.Reinforced ? SectorPosture.Reinforced : SectorPosture.Normal;

        /// <summary>Postura que impone el plan ("ALERTA REFORZADA", "MÁXIMA ALERTA") o "SIN PLAN DE ALERTA".</summary>
        public static string Label(AlertPlan plan) => plan == AlertPlan.Off ? "SIN PLAN DE ALERTA" : PerimeterState.Label(PostureOf(plan));

        /// <summary>Eleva la postura del sector según el plan. Devuelve la postura impuesta o null si no cambia.</summary>
        internal SectorPosture? Raise(FrontSector s)
        {
            if (Plan == AlertPlan.Off || s.Fallen) return null;
            SectorPosture target = PostureOf(Plan);
            if (s.Posture >= target) return null;
            int at = _raised.IndexOf(s.Index);
            if (at < 0)
            {
                _raised.Add(s.Index);
                _raisedFrom.Add(s.Posture);
                _raisedTo.Add(target);
            }
            else _raisedTo[at] = target;

            s.Posture = target;
            Perimeter.ApplyPosture(s);
            Perimeter.Touch();
            TotalRaised++;
            return target;
        }

        /// <summary>Restituye la postura previa al plan si nadie la ha cambiado entretanto y no queda amenaza sobre el sector.</summary>
        internal SectorPosture? Restore(FrontSector s)
        {
            int at = _raised.IndexOf(s.Index);
            if (at < 0 || PeakOn(s) || HordeOn(s)) return null;
            SectorPosture from = _raisedFrom[at], to = _raisedTo[at];
            _raised.RemoveAt(at);
            _raisedFrom.RemoveAt(at);
            _raisedTo.RemoveAt(at);
            if (s.Posture != to) return null;
            s.Posture = from;
            Perimeter.ApplyPosture(s);
            Perimeter.Touch();
            return from;
        }

        // ---------------------------------------------------------------- Textos

        /// <summary>El mismo texto que <see cref="When"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddWhen(TextComposer into, long minute)
        {
            long m = minute % 1440;
            return into.Add("D+").Add(minute / 1440, "0").Add(' ').Add(m / 60, "00").Add(':').Add(m % 60, "00");
        }

        public static string When(long minute)
        {
            long day = minute / 1440;
            long m = minute % 1440;
            return "D+" + day.ToString(CultureInfo.InvariantCulture) + " " + (m / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (m % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>El mismo texto que <see cref="Clock"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddClock(TextComposer into, long minute)
        {
            long m = minute % 1440;
            return into.Add(m / 60, "00").Add(m % 60, "00");
        }

        public static string Clock(long minute)
        {
            long m = minute % 1440;
            return (m / 60).ToString("00", CultureInfo.InvariantCulture) + (m % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        public static long MinuteOf(CampaignTime time) => time.TotalSeconds / 60;

        /// <summary>El mismo texto que <see cref="MixText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddMixText(TextComposer into, ThreatStageDefinition stage)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            if (stage == null) return into;
            for (int i = 0; i < stage.Mix.Count; i++)
            {
                if (i > 0) into.Add(", ");
                PerimeterState.AddPercent(into.Add(stage.Mix[i].Infected.Name).Add(' '), stage.Mix[i].Weight / stage.MixTotal);
            }

            return into;
        }

        /// <summary>Composición de una fase: "CAMINANTES 65 %, CORREDORES 22 %, MASA 13 %".</summary>
        public static string MixText(ThreatStageDefinition stage)
        {
            if (stage == null) return string.Empty;
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < stage.Mix.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(stage.Mix[i].Infected.Name).Append(' ').Append(PerimeterState.Percent(stage.Mix[i].Weight / stage.MixTotal));
            }

            return sb.ToString();
        }

        /// <summary>
        /// Cláusula del parte de situación: "FASE 2 DE 5 (GRUPOS EN APROXIMACIÓN); PICO DE ACTIVIDAD EN AD
        /// HASTA LAS 1830; HORDA ANUNCIADA SOBRE CE, PRIMER CONTACTO A LAS 2330".
        /// </summary>
        public string SitrepClause()
        {
            var sb = new System.Text.StringBuilder();
            if (Stage != null) sb.Append("FASE ").Append(Stage.Index + 1).Append(" DE ").Append(_catalog.ThreatStages.Count).Append(" (").Append(Stage.Name).Append(')');
            else sb.Append("SIN VALORACIÓN");
            if (Peak != null)
            {
                sb.Append(Peak.Started ? "; PICO DE ACTIVIDAD EN " : "; PICO DE ACTIVIDAD PREVISTO EN ").Append(Peak.Sector.Callsign)
                    .Append(Peak.Started ? " HASTA LAS " + Clock(Peak.EndAt) : " A LAS " + Clock(Peak.StartAt));
            }

            if (Horde != null && Horde.Warned)
            {
                sb.Append(Horde.Started ? "; HORDA SOBRE " + Horde.Sector.Callsign + ", OLEADA " + Horde.Wave + " DE " + Horde.Waves
                    : "; HORDA ANUNCIADA SOBRE " + Horde.Sector.Callsign + ", PRIMER CONTACTO A LAS " + Clock(Horde.StartAt));
            }
            else if (Stage != null && Stage.HordeEvery > 0 && NextHordeDay >= 0)
            {
                sb.Append("; PRÓXIMA NOCHE DE HORDA ESTIMADA: ").Append(NextHordeDay <= Day ? "ESTA NOCHE" : NextHordeDay - Day == 1 ? "MAÑANA" : "DENTRO DE " + (NextHordeDay - Day) + " DÍAS");
            }

            return sb.ToString();
        }

        // ---------------------------------------------------------------- Persistencia

        public string SaveKey => "cmb.threat";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            root.Set("active", Active);
            root.Set("now", Now);
            root.Set("linkDay", LinkDay);
            root.Set("stage", Stage != null ? Stage.Id : string.Empty);
            root.Set("plan", (int)Plan);
            root.Set("nextPeak", NextPeakAt);
            root.Set("nextHorde", NextHordeDay);
            root.Set("peaks", TotalPeaks);
            root.Set("hordes", TotalHordes);
            root.Set("waves", TotalWaves);
            root.Set("hordeInfected", TotalHordeInfected);
            root.Set("hordeBreaches", TotalHordeBreaches);
            if (TotalShelled > 0) root.Set("shelled", TotalShelled);
            root.Set("stages", TotalStageChanges);
            root.Set("raisedTotal", TotalRaised);
            var killed = new JsonArray();
            var contacts = new JsonArray();
            for (int i = 0; i < _killedByKind.Length; i++)
            {
                killed.Add(new JsonObject().Set("k", _catalog.Infected[i].Id).Set("n", _killedByKind[i]).Set("c", _contactsByKind[i]));
            }

            root.Set("kinds", killed);
            if (Peak != null)
            {
                root.Set("peak", new JsonObject().Set("s", Peak.Sector.Sector.Id).Set("w", Peak.WarnAt).Set("a", Peak.StartAt).Set("b", Peak.EndAt)
                    .Set("f", Peak.Factor).Set("on", Peak.Started).Set("c", Peak.Contacts).Set("n", Peak.Infected));
            }

            if (Horde != null)
            {
                Horde h = Horde;
                var kinds = new JsonArray();
                for (int i = 0; i < h.ByKind.Length; i++) kinds.Add(h.ByKind[i]);
                root.Set("horde", new JsonObject().Set("s", h.Sector.Sector.Id).Set("d", h.Night).Set("w", h.WarnAt).Set("a", h.StartAt).Set("t", h.Total)
                    .Set("r", h.Remaining).Set("v", h.Waves).Set("i", h.Wave).Set("x", h.NextWaveAt).Set("on", h.Warned).Set("k", h.Killed)
                    .Set("q", h.Casualties).Set("m", h.Dead).Set("b", h.Breaches).Set("c", h.Contacts).Set("sh", h.Shelled).Set("by", kinds));
            }

            var pending = new JsonArray();
            for (int i = 0; i < _pending.Count; i++)
            {
                Assault a = _pending[i];
                pending.Add(new JsonObject().Set("s", a.Sector).Set("k", a.Infected).Set("n", a.Size).Set("v", a.Wave));
            }

            root.Set("pending", pending);
            var raised = new JsonArray();
            for (int i = 0; i < _raised.Count; i++)
            {
                raised.Add(new JsonObject().Set("s", Perimeter.Sectors[_raised[i]].Sector.Id).Set("f", (int)_raisedFrom[i]).Set("t", (int)_raisedTo[i]));
            }

            root.Set("raised", raised);
            var reports = new JsonArray();
            for (int i = 0; i < _reports.Count; i++) reports.Add(new JsonObject().Set("m", _reports[i].Minute).Set("t", _reports[i].Text).Set("w", _reports[i].Warning));
            root.Set("reports", reports);
            var hordes = new JsonArray();
            for (int i = 0; i < _hordes.Count; i++)
            {
                HordeRecord r = _hordes[i];
                hordes.Add(new JsonObject().Set("w", r.When).Set("s", r.Sector).Set("t", r.Total).Set("v", r.Waves).Set("q", r.Casualties).Set("m", r.Dead)
                    .Set("b", r.Breaches).Set("sh", r.Shelled).Set("x", r.Text));
            }

            root.Set("history", hordes);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            _pending.Clear();
            _reports.Clear();
            _hordes.Clear();
            _raised.Clear();
            _raisedFrom.Clear();
            _raisedTo.Clear();
            Array.Clear(_killedByKind, 0, _killedByKind.Length);
            Array.Clear(_contactsByKind, 0, _contactsByKind.Length);
            Active = state.GetBool("active", false);
            Now = Math.Max(0, state.GetLong("now", 0));
            LinkDay = Math.Max(0, state.GetInt("linkDay", 0));
            string stage = state.GetString("stage", string.Empty);
            Stage = null;
            for (int i = 0; i < _catalog.ThreatStages.Count; i++) if (_catalog.ThreatStages[i].Id == stage) Stage = _catalog.ThreatStages[i];
            if (Stage == null && stage.Length > 0) context.Warn("Fase de la amenaza desconocida '" + stage + "': se reevalúa.");
            int plan = state.GetInt("plan", 0);
            Plan = plan >= 0 && plan <= (int)AlertPlan.Maximum ? (AlertPlan)plan : AlertPlan.Off;
            NextPeakAt = state.GetLong("nextPeak", -1);
            NextHordeDay = state.GetInt("nextHorde", -1);
            TotalPeaks = Math.Max(0, state.GetInt("peaks", 0));
            TotalHordes = Math.Max(0, state.GetInt("hordes", 0));
            TotalWaves = Math.Max(0, state.GetInt("waves", 0));
            TotalHordeInfected = Math.Max(0, state.GetInt("hordeInfected", 0));
            TotalHordeBreaches = Math.Max(0, state.GetInt("hordeBreaches", 0));
            TotalShelled = Math.Max(0, state.GetInt("shelled", 0));
            TotalStageChanges = Math.Max(0, state.GetInt("stages", 0));
            TotalRaised = Math.Max(0, state.GetInt("raisedTotal", 0));
            JsonArray kinds = state.GetArray("kinds", true);
            for (int i = 0; i < kinds.Count; i++)
            {
                JsonObject o = kinds[i].AsObject();
                int index = _catalog.Infected.IndexOf(o.GetString("k", string.Empty));
                if (index < 0) continue;
                _killedByKind[index] = Math.Max(0, o.GetInt("n", 0));
                _contactsByKind[index] = Math.Max(0, o.GetInt("c", 0));
            }

            Peak = null;
            if (state.Has("peak"))
            {
                JsonObject o = state.GetObject("peak");
                FrontSector s = Perimeter.Find(o.GetString("s", string.Empty));
                if (s == null) context.Warn("Pico de actividad sobre un sector desconocido: se descarta.");
                else
                {
                    Peak = new ActivityPeak
                    {
                        Sector = s, WarnAt = o.GetLong("w", 0), StartAt = o.GetLong("a", 0), EndAt = o.GetLong("b", 0), Factor = Math.Max(1, o.GetDouble("f", 1)),
                        Started = o.GetBool("on", false), Contacts = Math.Max(0, o.GetInt("c", 0)), Infected = Math.Max(0, o.GetInt("n", 0)),
                    };
                }
            }

            Horde = null;
            if (state.Has("horde"))
            {
                JsonObject o = state.GetObject("horde");
                FrontSector s = Perimeter.Find(o.GetString("s", string.Empty));
                if (s == null) context.Warn("Horda sobre un sector desconocido: se descarta.");
                else
                {
                    var h = new Horde
                    {
                        Sector = s, Night = o.GetInt("d", 0), WarnAt = o.GetLong("w", 0), StartAt = o.GetLong("a", 0), Total = Math.Max(0, o.GetInt("t", 0)),
                        Remaining = Math.Max(0, o.GetInt("r", 0)), Waves = Math.Max(1, o.GetInt("v", 1)), Wave = Math.Max(0, o.GetInt("i", 0)),
                        NextWaveAt = o.GetLong("x", 0), Warned = o.GetBool("on", false), Killed = Math.Max(0, o.GetInt("k", 0)),
                        Casualties = Math.Max(0, o.GetInt("q", 0)), Dead = Math.Max(0, o.GetInt("m", 0)), Breaches = Math.Max(0, o.GetInt("b", 0)),
                        Contacts = Math.Max(0, o.GetInt("c", 0)), Shelled = Math.Max(0, o.GetInt("sh", 0)), ByKind = NewKindCounts(),
                    };
                    JsonArray by = o.GetArray("by", true);
                    for (int i = 0; i < by.Count && i < h.ByKind.Length; i++) h.ByKind[i] = Math.Max(0, by[i].AsInt());
                    Horde = h;
                }
            }

            JsonArray pending = state.GetArray("pending", true);
            for (int i = 0; i < pending.Count; i++)
            {
                JsonObject o = pending[i].AsObject();
                var a = new Assault { Sector = o.GetInt("s", -1), Infected = o.GetInt("k", 0), Size = o.GetInt("n", 0), Wave = o.GetInt("v", 0) };
                if (a.Sector >= 0 && a.Sector < Perimeter.Sectors.Count && a.Infected >= 0 && a.Infected < _catalog.Infected.Count && a.Size > 0) _pending.Add(a);
            }

            JsonArray raised = state.GetArray("raised", true);
            for (int i = 0; i < raised.Count; i++)
            {
                JsonObject o = raised[i].AsObject();
                FrontSector s = Perimeter.Find(o.GetString("s", string.Empty));
                if (s == null) continue;
                _raised.Add(s.Index);
                _raisedFrom.Add((SectorPosture)Math.Max(0, Math.Min((int)SectorPosture.Maximum, o.GetInt("f", 0))));
                _raisedTo.Add((SectorPosture)Math.Max(0, Math.Min((int)SectorPosture.Maximum, o.GetInt("t", 0))));
            }

            JsonArray reports = state.GetArray("reports", true);
            for (int i = 0; i < reports.Count && _reports.Count < MaxReports; i++)
            {
                JsonObject o = reports[i].AsObject();
                long m = o.GetLong("m", 0);
                _reports.Add(new IntelReport { Minute = m, When = When(m), Text = o.GetString("t", string.Empty), Warning = o.GetBool("w", false) });
            }

            JsonArray history = state.GetArray("history", true);
            for (int i = 0; i < history.Count && _hordes.Count < MaxHordes; i++)
            {
                JsonObject o = history[i].AsObject();
                _hordes.Add(new HordeRecord
                {
                    When = o.GetString("w", string.Empty), Sector = o.GetString("s", string.Empty), Total = o.GetInt("t", 0), Waves = o.GetInt("v", 0),
                    Casualties = o.GetInt("q", 0), Dead = o.GetInt("m", 0), Breaches = o.GetInt("b", 0), Shelled = Math.Max(0, o.GetInt("sh", 0)), Text = o.GetString("x", string.Empty),
                });
            }
        }

        public void OnRestoreCompleted(RestoreContext context)
        {
            if (Active && Stage == null) Stage = _catalog.StageForDay(StageDay);
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Active).Add(Now).Add(LinkDay).Add(Stage != null ? Stage.Id : string.Empty).Add((int)Plan).Add(NextPeakAt).Add(NextHordeDay).Add(TotalPeaks).Add(TotalHordes)
                .Add(TotalWaves).Add(TotalHordeInfected).Add(TotalHordeBreaches).Add(TotalStageChanges).Add(TotalRaised).Add(TotalShelled);
            for (int i = 0; i < _killedByKind.Length; i++) hasher.Add(_killedByKind[i]).Add(_contactsByKind[i]);
            if (Peak != null) hasher.Add(Peak.Sector.Index).Add(Peak.WarnAt).Add(Peak.StartAt).Add(Peak.EndAt).Add(Peak.Factor).Add(Peak.Started).Add(Peak.Contacts).Add(Peak.Infected);
            else hasher.Add(-1);
            if (Horde != null)
            {
                Horde h = Horde;
                hasher.Add(h.Sector.Index).Add(h.Night).Add(h.WarnAt).Add(h.StartAt).Add(h.Total).Add(h.Remaining).Add(h.Waves).Add(h.Wave).Add(h.NextWaveAt)
                    .Add(h.Warned).Add(h.Killed).Add(h.Casualties).Add(h.Dead).Add(h.Breaches).Add(h.Contacts).Add(h.Shelled);
                for (int i = 0; i < h.ByKind.Length; i++) hasher.Add(h.ByKind[i]);
            }
            else hasher.Add(-1);

            hasher.Add(_pending.Count);
            for (int i = 0; i < _pending.Count; i++) hasher.Add(_pending[i].Sector).Add(_pending[i].Infected).Add(_pending[i].Size).Add(_pending[i].Wave);
            hasher.Add(_raised.Count);
            for (int i = 0; i < _raised.Count; i++) hasher.Add(_raised[i]).Add((int)_raisedFrom[i]).Add((int)_raisedTo[i]);
            hasher.Add(_reports.Count);
            for (int i = 0; i < _reports.Count; i++) hasher.Add(_reports[i].Minute).Add(_reports[i].Text);
            hasher.Add(_hordes.Count);
            for (int i = 0; i < _hordes.Count; i++) hasher.Add(_hordes[i].Text);
        }
    }
}
