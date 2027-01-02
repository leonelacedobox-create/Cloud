using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Json;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Combat.Strategic
{
    /// <summary>Sostenimiento de un sector y su bonificación estratégica (0.0.51).</summary>
    public sealed class SectorHold
    {
        private readonly StatModifier[] _scaled;

        internal SectorHold(FrontSector front)
        {
            Front = front;
            Source = StrategicState.SourcePrefix + front.Sector.Id;
            int n = front.Sector.HeldOutput.Count;
            Pending = new double[n];
            Delivered = new double[n];
            Day = new double[n];
            Wasted = new double[n];
            _scaled = new StatModifier[front.Sector.HeldBonus != null ? front.Sector.HeldBonus.Count : 0];
        }

        public FrontSector Front { get; }

        public SectorDefinition Sector => Front.Sector;

        public string Callsign => Front.Callsign;

        /// <summary>Fuente de los modificadores del sector en el registro ("cmb.strategic.sec.…").</summary>
        public string Source { get; }

        /// <summary>El sector sigue en nuestras manos (no ha caído).</summary>
        public bool Held { get; internal set; } = true;

        /// <summary>Minutos sostenido que cuentan para el grado (no cuentan los de ROJO).</summary>
        public double HeldMinutes { get; internal set; }

        public double HeldHours => HeldMinutes / 60.0;

        /// <summary>Minuto desde el que se sostiene sin caer (al enlace, con el crédito de las horas previas).</summary>
        public long HeldSince { get; internal set; }

        public HoldGrade Grade { get; internal set; }

        /// <summary>Explotación ordenada por el mando.</summary>
        public ExploitationLevel Exploitation { get; internal set; } = ExploitationLevel.Normal;

        /// <summary>Explotación en vigor: la ordenada, o la ordinaria si el estado del sector la suspende.</summary>
        public ExploitationLevel Effective { get; internal set; } = ExploitationLevel.Normal;

        public double GradeFactor { get; internal set; }

        public double StatusFactor { get; internal set; }

        public double ExploitFactor { get; internal set; } = 1;

        /// <summary>Parte de la bonificación del sector en vigor: grado × estado × explotación (0 si cae).</summary>
        public double Factor { get; internal set; }

        /// <summary>Factor con el que están puestos los modificadores en el registro.</summary>
        public double Applied { get; internal set; }

        /// <summary>Atracción de infectados de la explotación en vigor (1 si cae).</summary>
        public double Attraction { get; internal set; } = 1;

        /// <summary>Producción pendiente de entrega por línea (fracciones de unidad).</summary>
        public double[] Pending { get; }

        /// <summary>Entregado a Base Central desde el enlace por línea.</summary>
        public double[] Delivered { get; }

        /// <summary>Entregado desde el último parte diario por línea.</summary>
        public double[] Day { get; }

        /// <summary>Lo que Base Central no pudo almacenar por línea.</summary>
        public double[] Wasted { get; }

        public int Losses { get; internal set; }

        public long LostAt { get; internal set; } = -1;

        public int Regains { get; internal set; }

        /// <summary>Integral del factor en minutos: minutos a bonificación plena.</summary>
        public double FactorMinutes { get; internal set; }

        /// <summary>Factor de cada una de las últimas 24 horas (anillo).</summary>
        public double[] Ring { get; } = new double[24];

        public int RingHours { get; internal set; }

        /// <summary>Modificadores del sector escalados al factor en vigor.</summary>
        public IReadOnlyList<StatModifier> Scaled(double factor)
        {
            IReadOnlyList<StatModifier> full = Sector.HeldBonus;
            for (int i = 0; i < _scaled.Length; i++) _scaled[i] = full[i].Scaled(factor);
            return _scaled;
        }
    }

    /// <summary>Clase de anotación del registro de sectores sostenidos.</summary>
    public enum HoldRecordKind : byte
    {
        Grade = 0,
        Lost = 1,
        Regained = 2,
        Exploitation = 3,
        Suspended = 4,
    }

    /// <summary>Anotación del registro de sectores sostenidos.</summary>
    public sealed class HoldRecord
    {
        public long Minute { get; internal set; }

        public string When { get; internal set; } = string.Empty;

        public HoldRecordKind Kind { get; internal set; }

        public string Sector { get; internal set; } = string.Empty;

        public string Text { get; internal set; } = string.Empty;
    }

    /// <summary>
    /// Bonificaciones estratégicas de los sectores sostenidos (0.0.51, servicio, guardado
    /// <c>cmb.strategic</c>). Cada sector en nuestras manos da a la retaguardia su bonificación de catálogo
    /// (<see cref="SectorDefinition.HeldBonus"/>: riesgo en rutas, velocidad de convoy, recuperación de
    /// heridos y muertos en combate, rendimiento de salvamento…) y su producción
    /// (<see cref="SectorDefinition.HeldOutput"/>: la chatarra de la Zona Industrial a Base Central),
    /// escaladas por el grado de sostenimiento (horas sostenido sin caer), el estado del sector (VERDE
    /// entera, ÁMBAR y ROJO menos, CAÍDO nada) y la explotación que ordena el mando (restringida,
    /// ordinaria o intensiva, que atrae más infectados al sector). La caída pierde la bonificación y pone
    /// el grado a cero; la recuperación la devuelve en grado inicial.
    /// </summary>
    public sealed class StrategicState : ISaveParticipant, IStateHashContributor
    {
        public const string Callsign = "MANDO DEL PERÍMETRO";

        /// <summary>Prefijo de las fuentes de modificadores de los sectores sostenidos.</summary>
        public const string SourcePrefix = "cmb.strategic.";

        /// <summary>Horas que se acreditan al enlace a los sectores que ya se sostenían.</summary>
        public const double InitialHeldHours = 24;

        /// <summary>Hora del parte diario de sectores sostenidos.</summary>
        public const int ReportHour = 6;

        public const int MaxHistory = 16;

        private readonly List<SectorHold> _sectors = new List<SectorHold>();
        private readonly List<HoldRecord> _history = new List<HoldRecord>();
        private readonly ModifierRegistry _modifiers;

        public StrategicState(GameCatalog catalog, PerimeterState perimeter, GarrisonState garrison, ModifierRegistry modifiers)
        {
            Catalog = catalog;
            Perimeter = perimeter;
            Garrison = garrison;
            _modifiers = modifiers;
            for (int i = 0; i < perimeter.Sectors.Count; i++) _sectors.Add(new SectorHold(perimeter.Sectors[i]));
        }

        public GameCatalog Catalog { get; }

        public PerimeterState Perimeter { get; }

        public GarrisonState Garrison { get; }

        public bool Configured => Catalog.HoldGrades.Count == 3 && Catalog.Exploitations.Count == 3 && _sectors.Count > 0;

        public bool Active { get; internal set; }

        public long Now { get; internal set; }

        public IReadOnlyList<SectorHold> Sectors => _sectors;

        /// <summary>Registro, el más reciente primero.</summary>
        public IReadOnlyList<HoldRecord> History => _history;

        public int TotalLosses { get; internal set; }

        public int TotalRegains { get; internal set; }

        public int TotalGrades { get; internal set; }

        /// <summary>Vidas salvadas contadas en el último parte diario.</summary>
        public int SavedMark { get; internal set; }

        /// <summary>Vidas salvadas por la atención sanitaria (la lleva la guarnición).</summary>
        public int Saved => Garrison.TotalSaved;

        public int Revision { get; private set; }

        internal void Touch() => Revision++;

        public SectorHold Of(FrontSector s)
        {
            for (int i = 0; i < _sectors.Count; i++) if (_sectors[i].Front == s) return _sectors[i];
            return null;
        }

        public SectorHold Find(string sectorId)
        {
            FrontSector s = Perimeter.Find(sectorId);
            return s != null ? Of(s) : null;
        }

        public HoldGradeDefinition Def(HoldGrade grade) => Catalog.GradeOf(grade);

        public ExploitationDefinition Def(ExploitationLevel level) => Catalog.ExploitationOf(level);

        /// <summary>Grado que corresponde a las horas sostenido.</summary>
        public HoldGrade GradeFor(double hours)
        {
            HoldGrade grade = HoldGrade.Initial;
            for (int i = 0; i <= (int)HoldGrade.Consolidated; i++)
            {
                HoldGradeDefinition d = Def((HoldGrade)i);
                if (d != null && hours >= d.Hours - 1e-9) grade = (HoldGrade)i;
            }

            return grade;
        }

        /// <summary>Horas que faltan para el grado siguiente (NaN en el último).</summary>
        public double HoursToNext(SectorHold h)
        {
            if (h.Grade >= HoldGrade.Consolidated) return double.NaN;
            HoldGradeDefinition next = Def(h.Grade + 1);
            return next != null ? Math.Max(0, next.Hours - h.HeldHours) : double.NaN;
        }

        /// <summary>Parte de la bonificación según el estado del sector.</summary>
        public double StatusHold(SectorStatus status)
        {
            SectorStatusDefinition d = Catalog.StatusOf(status);
            return d != null ? d.Hold : status == SectorStatus.Fallen ? 0 : 1;
        }

        /// <summary>Explotación en vigor con el sector en el estado indicado.</summary>
        public ExploitationLevel EffectiveFor(ExploitationLevel ordered, SectorStatus status)
        {
            ExploitationDefinition d = Def(ordered);
            return d != null && status > d.WorstStatus ? ExploitationLevel.Normal : ordered;
        }

        /// <summary>
        /// Recalcula grado, estado, explotación, factor y atracción del sector. Devuelve true si cambió el
        /// factor o la atracción (y con ellos los modificadores o la presión).
        /// </summary>
        internal bool Measure(SectorHold h)
        {
            SectorStatus status = h.Front.Status;
            bool held = !h.Front.Fallen;
            h.Grade = held ? GradeFor(h.HeldHours) : HoldGrade.Initial;
            HoldGradeDefinition g = Def(h.Grade);
            h.GradeFactor = held && g != null ? g.Factor : 0;
            h.StatusFactor = held ? StatusHold(status) : 0;
            h.Effective = held ? EffectiveFor(h.Exploitation, status) : ExploitationLevel.Normal;
            ExploitationDefinition e = Def(h.Effective);
            h.ExploitFactor = e != null ? e.Bonus : 1;
            double factor = held ? h.GradeFactor * h.StatusFactor * h.ExploitFactor : 0;
            double attraction = held && e != null ? e.Attraction : 1;
            bool changed = Math.Abs(factor - h.Factor) > 1e-12 || Math.Abs(attraction - h.Attraction) > 1e-12;
            h.Factor = factor;
            h.Attraction = attraction;
            return changed;
        }

        /// <summary>Pone en el registro los modificadores del sector al factor en vigor y la atracción en el frente.</summary>
        internal void Apply(SectorHold h)
        {
            h.Front.Attraction = h.Attraction;
            h.Applied = h.Factor;
            if (_modifiers == null) return;
            if (h.Factor <= 1e-12 || h.Sector.HeldBonus == null || h.Sector.HeldBonus.Count == 0) _modifiers.ClearSource(h.Source);
            else _modifiers.SetSource(h.Source, h.Scaled(h.Factor));
        }

        /// <summary>Producción por hora del sector en vigor de la línea indicada.</summary>
        public double OutputPerHour(SectorHold h, int line) => h.Sector.HeldOutput[line].Amount * h.Factor;

        internal void Record(HoldRecordKind kind, SectorHold h, string when, string text)
        {
            _history.Insert(0, new HoldRecord { Minute = Now, When = when ?? string.Empty, Kind = kind, Sector = h.Callsign, Text = text ?? string.Empty });
            if (_history.Count > MaxHistory) _history.RemoveAt(_history.Count - 1);
        }

        internal void Hourly(long hour)
        {
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorHold h = _sectors[i];
                h.Ring[(int)(((hour - 1) % 24 + 24) % 24)] = Math.Round(h.Factor * 1000) / 1000;
                if (h.RingHours < 24) h.RingHours++;
            }
        }

        /// <summary>Suma de lo entregado por los sectores de un artículo desde el enlace.</summary>
        public double DeliveredOf(ItemId item)
        {
            double sum = 0;
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorHold h = _sectors[i];
                for (int k = 0; k < h.Delivered.Length; k++) if (h.Sector.HeldOutput[k].Item == item) sum += h.Delivered[k];
            }

            return sum;
        }

        /// <summary>Factor medio de los sectores (bonificación media del frente).</summary>
        public double MeanFactor()
        {
            if (_sectors.Count == 0) return 0;
            double sum = 0;
            for (int i = 0; i < _sectors.Count; i++) sum += _sectors[i].Factor;
            return sum / _sectors.Count;
        }

        public int CountHeld()
        {
            int n = 0;
            for (int i = 0; i < _sectors.Count; i++) if (!_sectors[i].Front.Fallen) n++;
            return n;
        }

        public int CountGrade(HoldGrade grade)
        {
            int n = 0;
            for (int i = 0; i < _sectors.Count; i++) if (!_sectors[i].Front.Fallen && _sectors[i].Grade == grade) n++;
            return n;
        }

        // ---------------------------------------------------------------- Textos

        public static string Percent(double v) => Math.Round(Math.Max(0, v) * 100 + 1e-9, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) + " %";

        /// <summary>El mismo texto que <see cref="Percent"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.95).</summary>
        public static TextComposer AddPercent(TextComposer into, double v) => into.Add(Math.Round(Math.Max(0, v) * 100 + 1e-9, MidpointRounding.AwayFromZero), "0").Add(" %");

        public static string Hours(double hours)
        {
            if (hours < 1) return Math.Max(0, Math.Round(hours * 60)).ToString("0", CultureInfo.InvariantCulture) + " MIN";
            return Math.Floor(hours + 1e-9).ToString("0", CultureInfo.InvariantCulture) + " H";
        }

        public static string Amount(double v) => Math.Round(Math.Max(0, v), MidpointRounding.AwayFromZero).ToString("#,0", CultureInfo.InvariantCulture).Replace(",", " ");

        /// <summary>Unidad del artículo en los partes ("KG", "L").</summary>
        public static string Unit(ItemDefinition d) => (d.Unit ?? string.Empty).ToUpperInvariant();

        /// <summary>"12 KG/H DE CHATARRA A BASE CENTRAL" de cada línea de producción a plena bonificación.</summary>
        public string OutputText(SectorHold h, double factor)
        {
            if (h.Sector.HeldOutput.Count == 0) return string.Empty;
            var sb = new StringBuilder();
            for (int i = 0; i < h.Sector.HeldOutput.Count; i++)
            {
                ItemAmount a = h.Sector.HeldOutput[i];
                ItemDefinition d = Catalog.Items[a.Item];
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(Amount(a.Amount * factor)).Append(' ').Append(Unit(d)).Append("/H DE ").Append(d.Name);
            }

            return sb.Append(" A BASE CENTRAL").ToString();
        }

        /// <summary>El mismo texto que <see cref="OutputText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.95).</summary>
        public TextComposer AddOutputText(TextComposer into, SectorHold h, double factor)
        {
            if (h.Sector.HeldOutput.Count == 0) return into;
            for (int i = 0; i < h.Sector.HeldOutput.Count; i++)
            {
                ItemAmount a = h.Sector.HeldOutput[i];
                ItemDefinition d = Catalog.Items[a.Item];
                if (i > 0) into.Add(", ");
                AddAmount(into, a.Amount * factor).Add(' ').AddUpperInvariant(d.Unit).Add("/H DE ").Add(d.Name);
            }

            return into.Add(" A BASE CENTRAL");
        }

        /// <summary>El mismo texto que <see cref="Hours"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.95).</summary>
        public static TextComposer AddHours(TextComposer into, double hours)
        {
            if (hours < 1) return into.Add(Math.Max(0, Math.Round(hours * 60)), "0").Add(" MIN");
            return into.Add(Math.Floor(hours + 1e-9), "0").Add(" H");
        }

        /// <summary>"PN CONSOLIDADO 100 % · DF ESTABLECIDO 75 % · HC CAÍDO · ZI 113 % (INTENSIVA)".</summary>
        public string FrontText()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorHold h = _sectors[i];
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(h.Callsign).Append(' ');
                if (h.Front.Fallen)
                {
                    sb.Append("CAÍDO");
                    continue;
                }

                HoldGradeDefinition g = Def(h.Grade);
                sb.Append(g != null ? g.Name : h.Grade.ToString()).Append(' ').Append(Percent(h.Factor));
                if (h.Effective != ExploitationLevel.Normal) sb.Append(" (").Append(Def(h.Effective)?.Name).Append(')');
                else if (h.Exploitation != ExploitationLevel.Normal) sb.Append(" (").Append(Def(h.Exploitation)?.Name).Append(" SUSPENDIDA)");
            }

            return sb.ToString();
        }

        /// <summary>Lo entregado desde el enlace: "1.240 KG DE CHATARRA".</summary>
        /// <summary>El mismo texto que <see cref="DeliveredText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.95).</summary>
        public TextComposer AddDeliveredText(TextComposer into)
        {
            int start = into.Length;
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorHold h = _sectors[i];
                for (int k = 0; k < h.Delivered.Length; k++)
                {
                    if (h.Delivered[k] <= 0) continue;
                    ItemDefinition d = Catalog.Items[h.Sector.HeldOutput[k].Item];
                    if (into.Length > start) into.Add(", ");
                    AddAmount(into, h.Delivered[k]).Add(' ').AddUpperInvariant(d.Unit).Add(" DE ").Add(d.Name).Add(" DE ").Add(h.Callsign);
                }
            }

            return into;
        }

        /// <summary>El mismo texto que <see cref="Amount"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.95).</summary>
        public static TextComposer AddAmount(TextComposer into, double v)
        {
            int start = into.Length;
            return into.Add(Math.Round(Math.Max(0, v), MidpointRounding.AwayFromZero), "#,0").Replace(start, ',', ' ');
        }

        public string DeliveredText()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorHold h = _sectors[i];
                for (int k = 0; k < h.Delivered.Length; k++)
                {
                    if (h.Delivered[k] <= 0) continue;
                    ItemDefinition d = Catalog.Items[h.Sector.HeldOutput[k].Item];
                    if (sb.Length > 0) sb.Append(", ");
                    sb.Append(Amount(h.Delivered[k])).Append(' ').Append(Unit(d)).Append(" DE ").Append(d.Name).Append(" DE ").Append(h.Callsign);
                }
            }

            return sb.ToString();
        }

        /// <summary>Cláusula del parte de situación.</summary>
        public string SitrepClause()
        {
            if (!Active) return string.Empty;
            var sb = new StringBuilder("SECTORES SOSTENIDOS: ", 256);
            sb.Append(FrontText()).Append(". BONIFICACIÓN MEDIA ").Append(Percent(MeanFactor()));
            string delivered = DeliveredText();
            if (delivered.Length > 0 || Saved > 0)
            {
                sb.Append("; DESDE EL ENLACE ");
                if (delivered.Length > 0) sb.Append(delivered);
                if (Saved > 0) sb.Append(delivered.Length > 0 ? " Y " : string.Empty).Append(Saved).Append(Saved == 1 ? " VIDA SALVADA" : " VIDAS SALVADAS").Append(" POR LA ATENCIÓN SANITARIA");
            }

            if (TotalLosses > 0) sb.Append("; ").Append(TotalLosses).Append(TotalLosses == 1 ? " BONIFICACIÓN PERDIDA POR CAÍDA" : " BONIFICACIONES PERDIDAS POR CAÍDA");
            return sb.ToString();
        }

        // ---------------------------------------------------------------- Persistencia

        public string SaveKey => "cmb.strategic";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            root.Set("active", Active).Set("now", Now);
            if (TotalLosses + TotalRegains + TotalGrades + SavedMark > 0) root.Set("losses", TotalLosses).Set("regains", TotalRegains).Set("grades", TotalGrades).Set("mark", SavedMark);
            var sectors = new JsonArray();
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorHold h = _sectors[i];
                var o = new JsonObject().Set("s", h.Sector.Id).Set("held", h.Held).Set("min", h.HeldMinutes).Set("since", h.HeldSince).Set("grade", (int)h.Grade)
                    .Set("exp", (int)h.Exploitation).Set("eff", (int)h.Effective).Set("f", h.Factor).Set("a", h.Attraction).Set("l", h.Losses).Set("la", h.LostAt)
                    .Set("r", h.Regains).Set("fm", h.FactorMinutes).Set("h", h.RingHours);
                var ring = new JsonArray();
                for (int k = 0; k < h.Ring.Length; k++) ring.Add(h.Ring[k]);
                o.Set("ring", ring);
                var output = new JsonArray();
                for (int k = 0; k < h.Pending.Length; k++) output.Add(new JsonObject().Set("p", h.Pending[k]).Set("d", h.Delivered[k]).Set("day", h.Day[k]).Set("w", h.Wasted[k]));
                o.Set("out", output);
                sectors.Add(o);
            }

            root.Set("sectors", sectors);
            var history = new JsonArray();
            for (int i = 0; i < _history.Count; i++)
            {
                HoldRecord r = _history[i];
                history.Add(new JsonObject().Set("m", r.Minute).Set("w", r.When).Set("k", (int)r.Kind).Set("s", r.Sector).Set("t", r.Text));
            }

            root.Set("history", history);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            _history.Clear();
            Active = state.GetBool("active", false);
            Now = state.GetLong("now", 0);
            TotalLosses = Math.Max(0, state.GetInt("losses", 0));
            TotalRegains = Math.Max(0, state.GetInt("regains", 0));
            TotalGrades = Math.Max(0, state.GetInt("grades", 0));
            SavedMark = Math.Max(0, state.GetInt("mark", 0));
            JsonArray sectors = state.GetArray("sectors", true);
            for (int i = 0; i < sectors.Count; i++)
            {
                JsonObject o = sectors[i].AsObject();
                SectorHold h = Find(o.GetString("s", string.Empty));
                if (h == null)
                {
                    context?.Warn("SECTOR DESCARTADO DE LOS SECTORES SOSTENIDOS: " + o.GetString("s", string.Empty));
                    continue;
                }

                h.Held = o.GetBool("held", true);
                h.HeldMinutes = Math.Max(0, Finite(o.GetDouble("min", 0)));
                h.HeldSince = o.GetLong("since", 0);
                h.Grade = (HoldGrade)Math.Max(0, Math.Min((int)HoldGrade.Consolidated, o.GetInt("grade", 0)));
                h.Exploitation = (ExploitationLevel)Math.Max(0, Math.Min((int)ExploitationLevel.Intensive, o.GetInt("exp", 1)));
                h.Effective = (ExploitationLevel)Math.Max(0, Math.Min((int)ExploitationLevel.Intensive, o.GetInt("eff", 1)));
                h.Factor = Math.Max(0, Finite(o.GetDouble("f", 0)));
                h.Attraction = Math.Max(0, Finite(o.GetDouble("a", 1)));
                h.Losses = Math.Max(0, o.GetInt("l", 0));
                h.LostAt = o.GetLong("la", -1);
                h.Regains = Math.Max(0, o.GetInt("r", 0));
                h.FactorMinutes = Math.Max(0, Finite(o.GetDouble("fm", 0)));
                h.RingHours = Math.Max(0, Math.Min(24, o.GetInt("h", 0)));
                Array.Clear(h.Ring, 0, h.Ring.Length);
                JsonArray ring = o.GetArray("ring", true);
                for (int k = 0; k < ring.Count && k < h.Ring.Length; k++) h.Ring[k] = Finite(ring[k].AsDouble());
                JsonArray output = o.GetArray("out", true);
                for (int k = 0; k < h.Pending.Length; k++)
                {
                    JsonObject e = k < output.Count ? output[k].AsObject() : null;
                    h.Pending[k] = e != null ? Math.Max(0, Finite(e.GetDouble("p", 0))) : 0;
                    h.Delivered[k] = e != null ? Math.Max(0, Finite(e.GetDouble("d", 0))) : 0;
                    h.Day[k] = e != null ? Math.Max(0, Finite(e.GetDouble("day", 0))) : 0;
                    h.Wasted[k] = e != null ? Math.Max(0, Finite(e.GetDouble("w", 0))) : 0;
                }
            }

            JsonArray history = state.GetArray("history", true);
            for (int i = 0; i < history.Count && _history.Count < MaxHistory; i++)
            {
                JsonObject o = history[i].AsObject();
                _history.Add(new HoldRecord
                {
                    Minute = o.GetLong("m", 0), When = o.GetString("w", string.Empty), Kind = (HoldRecordKind)Math.Max(0, Math.Min((int)HoldRecordKind.Suspended, o.GetInt("k", 0))),
                    Sector = o.GetString("s", string.Empty), Text = o.GetString("t", string.Empty),
                });
            }

            Touch();
        }

        private static double Finite(double v) => double.IsNaN(v) || double.IsInfinity(v) ? 0 : v;

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Active).Add(Now).Add(TotalLosses).Add(TotalRegains).Add(TotalGrades).Add(SavedMark);
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorHold h = _sectors[i];
                hasher.Add(h.Held).Add(h.HeldMinutes).Add(h.HeldSince).Add((int)h.Grade).Add((int)h.Exploitation).Add((int)h.Effective).Add(h.Factor).Add(h.Attraction)
                    .Add(h.Losses).Add(h.LostAt).Add(h.Regains).Add(h.FactorMinutes).Add(h.RingHours);
                for (int k = 0; k < h.Ring.Length; k++) hasher.Add(h.Ring[k]);
                for (int k = 0; k < h.Pending.Length; k++) hasher.Add(h.Pending[k]).Add(h.Delivered[k]).Add(h.Day[k]).Add(h.Wasted[k]);
            }

            hasher.Add(_history.Count);
            for (int i = 0; i < _history.Count; i++) hasher.Add(_history[i].Minute).Add((int)_history[i].Kind).Add(_history[i].Text);
        }
    }
}
