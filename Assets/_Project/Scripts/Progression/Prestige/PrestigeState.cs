using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Stats;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;

namespace Retaguardia.Progression.Prestige
{
    /// <summary>Resultado de una orden sobre el repliegue estratégico (0.0.60).</summary>
    public enum RegroupResult : byte
    {
        Ok = 0,

        /// <summary>Sin prestige.json o con la campaña aún sin arrancar.</summary>
        NotReady = 1,

        /// <summary>No se han cerrado las jornadas mínimas.</summary>
        TooEarly = 2,

        /// <summary>La valoración no alcanza el mínimo de expedientes.</summary>
        LowValuation = 3,

        /// <summary>Ya hay una solicitud en curso.</summary>
        AlreadyRequested = 4,

        /// <summary>No hay solicitud que confirmar o retirar.</summary>
        NotRequested = 5,

        /// <summary>La solicitud caducó sin confirmar.</summary>
        Expired = 6,
    }

    /// <summary>Un mérito de la valoración del Alto Mando: cifra del contador y expedientes que aporta.</summary>
    public sealed class MeritScore
    {
        internal MeritScore(PrestigeDefinition definition)
        {
            Definition = definition;
        }

        public PrestigeDefinition Definition { get; }

        public string Id => Definition.Id;

        public string Name => Definition.Name;

        /// <summary>Cifra del contador en la campaña.</summary>
        public double Value { get; internal set; }

        /// <summary>Expedientes que aporta (negativo para los deméritos), ya con su tope.</summary>
        public double Score { get; internal set; }

        /// <summary>El mérito ha llegado a su tope.</summary>
        public bool Capped { get; internal set; }

        public bool Demerit => Definition.Weight < 0;
    }

    /// <summary>Línea de la hoja de servicios: una campaña cerrada con repliegue.</summary>
    public sealed class PrestigeRecord
    {
        private readonly List<KeyValuePair<string, double>> _merits = new List<KeyValuePair<string, double>>();

        /// <summary>Número de la campaña (la primera es la 1).</summary>
        public int Campaign { get; internal set; }

        /// <summary>Jornadas cerradas en la campaña.</summary>
        public int Days { get; internal set; }

        /// <summary>Expedientes de doctrina ganados.</summary>
        public int Earned { get; internal set; }

        /// <summary>Valoración sin redondear.</summary>
        public double Valuation { get; internal set; }

        /// <summary>Minuto de campaña en que se ordenó el repliegue.</summary>
        public long Ended { get; internal set; }

        /// <summary>Escenario de la campaña (0.0.95, identificador de scenarios.json; vacío en campañas anteriores).</summary>
        public string Scenario { get; internal set; } = string.Empty;

        /// <summary>Aportación de cada mérito (id → expedientes).</summary>
        public IReadOnlyList<KeyValuePair<string, double>> Merits => _merits;

        internal void AddMerit(string id, double score) => _merits.Add(new KeyValuePair<string, double>(id, score));

        internal PrestigeRecord Copy()
        {
            var r = new PrestigeRecord { Campaign = Campaign, Days = Days, Earned = Earned, Valuation = Valuation, Ended = Ended, Scenario = Scenario };
            r._merits.AddRange(_merits);
            return r;
        }
    }

    /// <summary>
    /// Lo que pasa de una campaña a la siguiente en el repliegue estratégico: la hoja de servicios con la
    /// campaña que se cierra y los artículos que se conservan (los expedientes ya archivados más los ganados).
    /// </summary>
    public sealed class PrestigeLegacy
    {
        private readonly List<PrestigeRecord> _records = new List<PrestigeRecord>();
        private readonly List<KeyValuePair<string, double>> _items = new List<KeyValuePair<string, double>>();
        private readonly Dictionary<string, JsonObject> _carry = new Dictionary<string, JsonObject>(StringComparer.Ordinal);

        /// <summary>Repliegues ordenados hasta ahora, incluido este.</summary>
        public int Regroups { get; internal set; }

        /// <summary>Expedientes ganados en todas las campañas, incluida esta.</summary>
        public int TotalEarned { get; internal set; }

        /// <summary>Mejor valoración de una campaña.</summary>
        public int Best { get; internal set; }

        /// <summary>Jornadas cerradas en todas las campañas.</summary>
        public int TotalDays { get; internal set; }

        /// <summary>Expedientes ganados en la campaña que se cierra.</summary>
        public int Earned { get; internal set; }

        /// <summary>Número de la campaña que se abre.</summary>
        public int NextCampaign => Regroups + 1;

        /// <summary>Hoja de servicios, de la más reciente a la más antigua.</summary>
        public IReadOnlyList<PrestigeRecord> Records => _records;

        /// <summary>Artículos que se conservan (id → cantidad).</summary>
        public IReadOnlyList<KeyValuePair<string, double>> Items => _items;

        /// <summary>Legado de los demás participantes (doctrina codificada, 0.0.61), por su clave.</summary>
        public IReadOnlyDictionary<string, JsonObject> Carry => _carry;

        internal List<PrestigeRecord> RecordList => _records;

        internal void AddItem(string id, double amount) => _items.Add(new KeyValuePair<string, double>(id, amount));

        /// <summary>Escenario de la campaña que se abre (0.0.95; el servicio de repliegue lo fija, vacío: el mismo).</summary>
        public string NextScenario { get; set; } = string.Empty;

        /// <summary>Anota en la línea de la campaña que se cierra su escenario (0.0.95; lo hace el servicio de repliegue).</summary>
        public void NoteScenario(string scenarioId)
        {
            if (_records.Count > 0) _records[0].Scenario = scenarioId ?? string.Empty;
        }

        /// <summary>Anota el legado de un participante (lo hace el servicio de repliegue).</summary>
        public void SetCarry(string key, JsonObject legacy)
        {
            if (string.IsNullOrEmpty(key) || legacy == null) return;
            _carry[key] = legacy;
        }
    }

    /// <summary>
    /// Repliegue estratégico y hoja de servicios (0.0.60). Valora la campaña en curso por sus méritos
    /// (contadores de la campaña con curva, peso y tope de prestige.json), lleva la solicitud de repliegue con
    /// su plazo de confirmación y aplica la bonificación de los EXPEDIENTES DE DOCTRINA en archivo como fuente
    /// de modificadores "prs:archive". El repliegue en sí lo ejecuta el servicio de composición, que crea la
    /// campaña nueva y le pasa el <see cref="PrestigeLegacy"/>.
    /// </summary>
    public sealed class PrestigeState : IStateHashContributor, ISaveParticipant
    {
        public const string Callsign = "ALTO MANDO";

        public const string BonusSource = "prs:archive";

        public const string DaysCounter = "cal.days";

        public const int MaxJournal = 12;

        private readonly ModifierRegistry _modifiers;
        private readonly CampaignCounters _counters;
        private readonly List<MeritScore> _scores = new List<MeritScore>();
        private readonly List<PrestigeRecord> _records = new List<PrestigeRecord>();
        private readonly List<KeyValuePair<long, string>> _journal = new List<KeyValuePair<long, string>>();
        private readonly List<ItemId> _persisting = new List<ItemId>();

        public PrestigeState(GameCatalog catalog, EconomyState economy, ModifierRegistry modifiers, CampaignCounters counters)
        {
            Catalog = catalog;
            Economy = economy;
            _modifiers = modifiers;
            _counters = counters;
            Configured = catalog.HasPrestige && economy != null && economy.Catalog.Contains(catalog.Regroup.Item);
            if (!Configured) return;
            Regroup = catalog.Regroup;
            Item = economy.Catalog.Require(Regroup.Item);
            for (int i = 0; i < catalog.Merits.Count; i++) _scores.Add(new MeritScore(catalog.Merits[i]));
            for (int i = 0; i < economy.Catalog.Count; i++)
            {
                if (economy.Catalog[i].PersistsOnRegroup) _persisting.Add(economy.Catalog.Require(economy.Catalog[i].Id));
            }
        }

        public GameCatalog Catalog { get; }

        public EconomyState Economy { get; }

        public bool Configured { get; }

        public PrestigeDefinition Regroup { get; }

        /// <summary>Ítem que gana la valoración (EXPEDIENTES DE DOCTRINA).</summary>
        public ItemId Item { get; }

        public string SaveKey => "prog.prestige";

        // ── Estado ─────────────────────────────────────────────────────────

        public bool Started { get; internal set; }

        public long Now { get; internal set; } = -1;

        /// <summary>Repliegues ordenados en campañas anteriores.</summary>
        public int Regroups { get; private set; }

        /// <summary>Número de la campaña en curso.</summary>
        public int Campaign => Regroups + 1;

        /// <summary>Indicador con el número de la campaña en curso (registro de campaña, 0.0.80).</summary>
        public const string CampaignGauge = "prog.campaign";

        /// <summary>Expedientes ganados en campañas anteriores.</summary>
        public int TotalEarned { get; private set; }

        /// <summary>Mejor valoración de una campaña anterior.</summary>
        public int Best { get; private set; }

        /// <summary>Jornadas cerradas en campañas anteriores.</summary>
        public int TotalDays { get; private set; }

        /// <summary>Expedientes recibidos al abrir esta campaña (los archivados más los ganados en la anterior).</summary>
        public double Inherited { get; private set; }

        /// <summary>Ya se dio parte de que el Alto Mando autoriza el repliegue.</summary>
        public bool Announced { get; internal set; }

        /// <summary>Minuto de la solicitud de repliegue en curso (-1 sin solicitud).</summary>
        public long RequestedAt { get; private set; } = -1;

        /// <summary>Último minuto en que se puede confirmar la solicitud.</summary>
        public long Deadline { get; private set; } = -1;

        /// <summary>Solicitudes cursadas, retiradas y caducadas en esta campaña.</summary>
        public int Requests { get; private set; }

        public int Withdrawn { get; private set; }

        public int Lapsed { get; private set; }

        /// <summary>Valoración al dar el último parte diario (para la variación).</summary>
        public double LastReported { get; internal set; }

        /// <summary>Valoración máxima de la campaña en curso, medida en cada hora en punto (0.0.88).</summary>
        public double Peak { get; private set; }

        /// <summary>Minuto de campaña del máximo (-1 sin medir).</summary>
        public long PeakAt { get; private set; } = -1;

        /// <summary>Minuto en que la campaña rebasó su punto culminante con el repliegue autorizado (-1 si no lo ha rebasado).</summary>
        public long CulminatedAt { get; private set; } = -1;

        /// <summary>Veces que la campaña ha rebasado su punto culminante (la recuperación del máximo rearma el aviso).</summary>
        public int Culminations { get; private set; }

        /// <summary>La campaña ha rebasado su punto culminante y el Alto Mando recomienda el repliegue.</summary>
        public bool Culminated => CulminatedAt >= 0;

        /// <summary>Expedientes que valía la campaña en su máximo.</summary>
        public int PeakEarned => Math.Max(0, (int)Math.Floor(Peak + 1e-9));

        /// <summary>Expedientes que cuentan ahora para la bonificación aplicada.</summary>
        public int Applied { get; private set; } = -1;

        public IReadOnlyList<PrestigeRecord> Records => _records;

        public IReadOnlyList<KeyValuePair<long, string>> Journal => _journal;

        public IReadOnlyList<MeritScore> Scores
        {
            get
            {
                Evaluate();
                return _scores;
            }
        }

        // ── Consultas ──────────────────────────────────────────────────────

        /// <summary>Jornadas cerradas en esta campaña.</summary>
        public int Days => (int)Math.Floor(_counters.Get(DaysCounter));

        /// <summary>Expedientes de doctrina en archivo.</summary>
        public double Held => Configured ? Economy.TotalOf(Item) : 0;

        /// <summary>
        /// Lo que otros servicios ingresarán en el archivo al abrir la campaña siguiente (0.0.88, <see cref="IRegroupDividend"/>),
        /// con el rótulo de cada concepto. Se suma al pronóstico del repliegue: archivo tras el repliegue = en archivo +
        /// valoración + ingresos pendientes.
        /// </summary>
        public double Dividend(IReadOnlyList<object> services, List<string> labels = null)
        {
            labels?.Clear();
            if (!Configured || services == null) return 0;
            string id = Economy.Catalog[Item].Id;
            double total = 0;
            for (int i = 0; i < services.Count; i++)
            {
                if (!(services[i] is IRegroupDividend d)) continue;
                double amount = d.RegroupDividend(id);
                if (amount <= 0) continue;
                total += amount;
                labels?.Add(Number(amount) + " DE " + d.DividendLabel);
            }

            return total;
        }

        /// <summary>Expedientes en archivo que cuentan para la bonificación (con su tope).</summary>
        public int Counted => Configured ? (int)Math.Min(Math.Floor(Held + 1e-9), Regroup.BonusCap) : 0;

        /// <summary>
        /// Valoración sin redondear de la campaña en curso: los méritos multiplicados por el factor de valoración
        /// del árbol de doctrina (0.0.62, <see cref="StatKeys.PrestigeValuation"/>) y los deméritos tal cual.
        /// </summary>
        public double Valuation
        {
            get
            {
                Evaluate();
                double merits = 0, demerits = 0;
                for (int i = 0; i < _scores.Count; i++)
                {
                    double v = _scores[i].Score;
                    if (v >= 0) merits += v;
                    else demerits += v;
                }

                return merits * ValuationFactor + demerits;
            }
        }

        /// <summary>Factor sobre los méritos de la valoración (1 sin normas del árbol que lo cambien).</summary>
        public double ValuationFactor => _modifiers != null ? Math.Max(0, _modifiers.Factor(StatKeys.PrestigeValuation)) : 1;

        /// <summary>Expedientes que se ganarían con el repliegue ahora.</summary>
        public int Earned => Math.Max(0, (int)Math.Floor(Valuation + 1e-9));

        public bool Requested => RequestedAt >= 0;

        /// <summary>La solicitud en curso aún se puede confirmar en el minuto dado.</summary>
        public bool RequestValid(long now) => RequestedAt >= 0 && now <= Deadline;

        /// <summary>El Alto Mando autoriza el repliegue (jornadas y valoración mínimas).</summary>
        public bool Authorized => Configured && Days >= Regroup.MinDays && Earned >= Regroup.MinDossiers;

        /// <summary>Se puede cursar la solicitud; si no, el motivo en texto de parte.</summary>
        public RegroupResult CanRequest(out string detail)
        {
            detail = string.Empty;
            if (!Configured || !Started)
            {
                detail = "REPLIEGUE NO DISPONIBLE";
                return RegroupResult.NotReady;
            }

            if (Requested)
            {
                detail = "SOLICITUD YA CURSADA; CONFIRME ANTES DE " + Clock(Deadline);
                return RegroupResult.AlreadyRequested;
            }

            if (Days < Regroup.MinDays)
            {
                detail = "EL ALTO MANDO EXIGE " + Regroup.MinDays + " JORNADAS CERRADAS (" + Days + " HASTA AHORA)";
                return RegroupResult.TooEarly;
            }

            int earned = Earned;
            if (earned < Regroup.MinDossiers)
            {
                detail = "LA VALORACIÓN (" + earned + ") NO ALCANZA EL MÍNIMO DE " + Regroup.MinDossiers + " EXPEDIENTES";
                return RegroupResult.LowValuation;
            }

            return RegroupResult.Ok;
        }

        /// <summary>
        /// El mismo resultado que <see cref="CanRequest(out string)"/>; con <paramref name="detail"/>, escribe en él el mismo
        /// motivo sin crear cadenas (0.0.96).
        /// </summary>
        public RegroupResult CanRequest(TextComposer detail)
        {
            if (!Configured || !Started)
            {
                detail?.Add("REPLIEGUE NO DISPONIBLE");
                return RegroupResult.NotReady;
            }

            if (Requested)
            {
                if (detail != null) AddClock(detail.Add("SOLICITUD YA CURSADA; CONFIRME ANTES DE "), Deadline);
                return RegroupResult.AlreadyRequested;
            }

            if (Days < Regroup.MinDays)
            {
                detail?.Add("EL ALTO MANDO EXIGE ").Add(Regroup.MinDays).Add(" JORNADAS CERRADAS (").Add(Days).Add(" HASTA AHORA)");
                return RegroupResult.TooEarly;
            }

            int earned = Earned;
            if (earned < Regroup.MinDossiers)
            {
                detail?.Add("LA VALORACIÓN (").Add(earned).Add(") NO ALCANZA EL MÍNIMO DE ").Add(Regroup.MinDossiers).Add(" EXPEDIENTES");
                return RegroupResult.LowValuation;
            }

            return RegroupResult.Ok;
        }

        /// <summary>Se puede confirmar la solicitud en el minuto dado; si no, el motivo.</summary>
        public RegroupResult CanConfirm(long now, out string detail)
        {
            detail = string.Empty;
            if (!Configured || !Started)
            {
                detail = "REPLIEGUE NO DISPONIBLE";
                return RegroupResult.NotReady;
            }

            if (!Requested)
            {
                detail = "NO HAY SOLICITUD DE REPLIEGUE EN CURSO";
                return RegroupResult.NotRequested;
            }

            if (!RequestValid(now))
            {
                detail = "LA SOLICITUD CADUCÓ A LAS " + Clock(Deadline);
                return RegroupResult.Expired;
            }

            if (!Authorized)
            {
                detail = Days < Regroup.MinDays
                    ? "EL ALTO MANDO EXIGE " + Regroup.MinDays + " JORNADAS CERRADAS"
                    : "LA VALORACIÓN (" + Earned + ") NO ALCANZA EL MÍNIMO DE " + Regroup.MinDossiers + " EXPEDIENTES";
                return Days < Regroup.MinDays ? RegroupResult.TooEarly : RegroupResult.LowValuation;
            }

            return RegroupResult.Ok;
        }

        /// <summary>
        /// El mismo resultado que <see cref="CanConfirm(long, out string)"/>; con <paramref name="detail"/>, escribe en él el
        /// mismo motivo sin crear cadenas (0.0.96).
        /// </summary>
        public RegroupResult CanConfirm(long now, TextComposer detail)
        {
            if (!Configured || !Started)
            {
                detail?.Add("REPLIEGUE NO DISPONIBLE");
                return RegroupResult.NotReady;
            }

            if (!Requested)
            {
                detail?.Add("NO HAY SOLICITUD DE REPLIEGUE EN CURSO");
                return RegroupResult.NotRequested;
            }

            if (!RequestValid(now))
            {
                if (detail != null) AddClock(detail.Add("LA SOLICITUD CADUCÓ A LAS "), Deadline);
                return RegroupResult.Expired;
            }

            if (!Authorized)
            {
                if (Days < Regroup.MinDays)
                {
                    detail?.Add("EL ALTO MANDO EXIGE ").Add(Regroup.MinDays).Add(" JORNADAS CERRADAS");
                    return RegroupResult.TooEarly;
                }

                detail?.Add("LA VALORACIÓN (").Add(Earned).Add(") NO ALCANZA EL MÍNIMO DE ").Add(Regroup.MinDossiers).Add(" EXPEDIENTES");
                return RegroupResult.LowValuation;
            }

            return RegroupResult.Ok;
        }

        /// <summary>Méritos y deméritos con aportación, de mayor a menor peso en valor absoluto.</summary>
        public List<MeritScore> Ranked()
        {
            Evaluate();
            var list = new List<MeritScore>();
            for (int i = 0; i < _scores.Count; i++)
            {
                if (Math.Abs(_scores[i].Score) >= 0.005) list.Add(_scores[i]);
            }

            list.Sort((a, b) =>
            {
                int c = Math.Abs(b.Score).CompareTo(Math.Abs(a.Score));
                return c != 0 ? c : string.CompareOrdinal(a.Id, b.Id);
            });
            return list;
        }

        /// <summary>Efectos de la bonificación con n expedientes en archivo.</summary>
        public List<StatModifier> BonusFor(int n)
        {
            var list = new List<StatModifier>();
            if (!Configured || n <= 0) return list;
            for (int i = 0; i < Regroup.Effects.Count; i++) list.Add(Regroup.Effects[i].Scaled(n));
            return list;
        }

        /// <summary>
        /// Los efectos de la bonificación con n expedientes, separados por " · ", como los escribe <see cref="PrestigeCommands.Describe(StatModifier)"/>
        /// sobre <see cref="BonusFor"/>, compuestos en <paramref name="into"/> sin crear la lista ni las cadenas (0.0.96).
        /// </summary>
        public TextComposer AddBonusText(TextComposer into, int n)
        {
            if (!Configured || n <= 0) return into;
            for (int i = 0; i < Regroup.Effects.Count; i++)
            {
                if (i > 0) into.Add(" · ");
                PrestigeCommands.AddDescribe(into, Regroup.Effects[i].Scaled(n));
            }

            return into;
        }

        /// <summary>
        /// Los rótulos de <see cref="Dividend"/> ("12 DE HITOS DEL MANDO"), separados por ", ", compuestos en
        /// <paramref name="into"/> sin crear cadenas (0.0.96). Devuelve cuántos escribió.
        /// </summary>
        public int AddDividendLabels(TextComposer into, IReadOnlyList<object> services)
        {
            if (!Configured || services == null) return 0;
            string id = Economy.Catalog[Item].Id;
            int n = 0;
            for (int i = 0; i < services.Count; i++)
            {
                if (!(services[i] is IRegroupDividend d)) continue;
                double amount = d.RegroupDividend(id);
                if (amount <= 0) continue;
                if (n++ > 0) into.Add(", ");
                AddNumber(into, amount).Add(" DE ").Add(d.DividendLabel);
            }

            return n;
        }

        /// <summary>Aportación de un mérito con una cifra dada del contador.</summary>
        public static double ScoreOf(PrestigeDefinition merit, double value, out bool capped)
        {
            double x = Math.Max(0, value) / merit.Per;
            double v = merit.Curve == MeritCurve.Root ? Math.Sqrt(x) : x;
            double s = v * Math.Abs(merit.Weight);
            capped = s >= merit.Cap;
            s = Math.Min(s, merit.Cap);
            return merit.Weight < 0 ? -s : s;
        }

        public static string Number(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

        /// <summary>El mismo texto que <see cref="Number"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddNumber(TextComposer into, double v) => into.Add(v, "0.#");

        /// <summary>El mismo texto que <see cref="Clock"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddClock(TextComposer into, long minute)
        {
            if (minute < 0) return into.Add('—');
            long m = minute % 1440;
            return into.Add("D+").Add(minute / 1440, "0").Add(' ').Add(m / 60, "00").Add(':').Add(m % 60, "00");
        }

        /// <summary>"D+n HH:MM" de un minuto de campaña.</summary>
        public static string Clock(long minute)
        {
            if (minute < 0) return "—";
            long day = minute / 1440;
            long m = minute % 1440;
            return "D+" + day.ToString(CultureInfo.InvariantCulture) + " " + (m / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (m % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        // ── Mutaciones ─────────────────────────────────────────────────────

        internal void Evaluate()
        {
            for (int i = 0; i < _scores.Count; i++)
            {
                MeritScore s = _scores[i];
                bool capped;
                s.Value = _counters.Get(s.Definition.Counter);
                s.Score = ScoreOf(s.Definition, s.Value, out capped);
                s.Capped = capped;
            }
        }

        /// <summary>Pone en vigor la bonificación de los expedientes en archivo si ha cambiado. Devuelve si cambió.</summary>
        internal bool Refresh(bool force = false)
        {
            if (!Configured) return false;
            int n = Counted;
            if (!force && n == Applied) return false;
            Applied = n;
            if (n <= 0) _modifiers.ClearSource(BonusSource);
            else _modifiers.SetSource(BonusSource, BonusFor(n));
            return true;
        }

        /// <summary>
        /// Mide la valoración contra el máximo de la campaña. Un máximo nuevo rearma el aviso; con el repliegue autorizado,
        /// una caída de <see cref="PrestigeDefinition.Culmination"/> expedientes bajo el máximo marca el punto culminante
        /// rebasado. Devuelve si lo rebasó en esta medición.
        /// </summary>
        internal bool Track(long now)
        {
            if (!Configured) return false;
            double v = Valuation;
            if (PeakAt < 0 || v > Peak + 1e-9)
            {
                Peak = Math.Max(0, v);
                PeakAt = now;
                CulminatedAt = -1;
                return false;
            }

            if (Culminated || Regroup.Culmination <= 0 || !Authorized) return false;
            if (Peak - v < Regroup.Culmination - 1e-9) return false;
            CulminatedAt = now;
            Culminations++;
            return true;
        }

        internal void Request(long now, long window)
        {
            RequestedAt = now;
            Deadline = now + Math.Max(1, window);
            Requests++;
        }

        internal void Withdraw(bool lapsed)
        {
            RequestedAt = -1;
            Deadline = -1;
            if (lapsed) Lapsed++;
            else Withdrawn++;
        }

        internal void Note(long minute, string text)
        {
            _journal.Insert(0, new KeyValuePair<long, string>(minute, text));
            while (_journal.Count > MaxJournal) _journal.RemoveAt(_journal.Count - 1);
        }

        /// <summary>
        /// Cierra la campaña en curso: anota su línea en la hoja de servicios y reúne lo que se conserva. No
        /// cambia esta campaña; el servicio de repliegue crea la siguiente con el resultado.
        /// </summary>
        public PrestigeLegacy BuildLegacy(long now)
        {
            if (!Configured) throw new InvalidOperationException("Repliegue estratégico no configurado.");
            Evaluate();
            int earned = Earned;
            var record = new PrestigeRecord { Campaign = Campaign, Days = Days, Earned = earned, Valuation = Valuation, Ended = now };
            for (int i = 0; i < _scores.Count; i++) record.AddMerit(_scores[i].Id, _scores[i].Score);
            var legacy = new PrestigeLegacy
            {
                Regroups = Regroups + 1,
                TotalEarned = TotalEarned + earned,
                Best = Math.Max(Best, earned),
                TotalDays = TotalDays + record.Days,
                Earned = earned,
            };
            legacy.RecordList.Add(record);
            for (int i = 0; i < _records.Count && legacy.RecordList.Count < Regroup.Records; i++) legacy.RecordList.Add(_records[i].Copy());
            for (int i = 0; i < _persisting.Count; i++)
            {
                ItemId id = _persisting[i];
                double amount = Economy.TotalOf(id) + (id == Item ? earned : 0);
                if (amount > 0) legacy.AddItem(Economy.Catalog[id].Id, amount);
            }

            return legacy;
        }

        /// <summary>Recibe el legado de la campaña anterior en una campaña recién creada.</summary>
        public void ApplyLegacy(PrestigeLegacy legacy)
        {
            if (!Configured || legacy == null) return;
            Regroups = legacy.Regroups;
            TotalEarned = legacy.TotalEarned;
            Best = legacy.Best;
            TotalDays = legacy.TotalDays;
            _records.Clear();
            for (int i = 0; i < legacy.Records.Count && i < Regroup.Records; i++) _records.Add(legacy.Records[i].Copy());
            Inherited = 0;
            for (int i = 0; i < legacy.Items.Count; i++)
            {
                ItemId id;
                if (!Economy.Catalog.TryGet(legacy.Items[i].Key, out id)) continue;
                double accepted = Economy.Base.Add(id, legacy.Items[i].Value);
                if (id == Item) Inherited += accepted;
            }

            Refresh(true);
        }

        // ── Persistencia ───────────────────────────────────────────────────

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            if (!Configured) return root;
            root.Set("started", Started).Set("now", Now).Set("regroups", Regroups).Set("earned", TotalEarned).Set("best", Best)
                .Set("days", TotalDays).Set("inh", Inherited).Set("ann", Announced).Set("req", RequestedAt).Set("dl", Deadline)
                .Set("rq", Requests).Set("wd", Withdrawn).Set("lp", Lapsed).Set("lr", LastReported).Set("ap", Applied)
                .Set("pk", Peak).Set("pka", PeakAt).Set("cul", CulminatedAt).Set("culn", Culminations);
            var records = new JsonArray();
            for (int i = 0; i < _records.Count; i++)
            {
                PrestigeRecord r = _records[i];
                var merits = new JsonArray();
                for (int k = 0; k < r.Merits.Count; k++) merits.Add(new JsonObject().Set("id", r.Merits[k].Key).Set("s", r.Merits[k].Value));
                var line = new JsonObject().Set("c", r.Campaign).Set("d", r.Days).Set("e", r.Earned).Set("v", r.Valuation).Set("m", r.Ended).Set("mer", merits);
                if (r.Scenario.Length > 0) line.Set("sc", r.Scenario);
                records.Add(line);
            }

            root.Set("records", records);
            var journal = new JsonArray();
            for (int i = 0; i < _journal.Count; i++) journal.Add(new JsonObject().Set("m", _journal[i].Key).Set("x", _journal[i].Value));
            root.Set("log", journal);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            _records.Clear();
            _journal.Clear();
            Started = state.GetBool("started", false);
            Now = state.GetLong("now", -1);
            Regroups = Math.Max(0, state.GetInt("regroups", 0));
            TotalEarned = Math.Max(0, state.GetInt("earned", 0));
            Best = Math.Max(0, state.GetInt("best", 0));
            TotalDays = Math.Max(0, state.GetInt("days", 0));
            Inherited = Math.Max(0, state.GetDouble("inh", 0));
            Announced = state.GetBool("ann", false);
            RequestedAt = state.GetLong("req", -1);
            Deadline = RequestedAt >= 0 ? state.GetLong("dl", RequestedAt) : -1;
            Requests = Math.Max(0, state.GetInt("rq", 0));
            Withdrawn = Math.Max(0, state.GetInt("wd", 0));
            Lapsed = Math.Max(0, state.GetInt("lp", 0));
            LastReported = state.GetDouble("lr", 0);
            Peak = Math.Max(0, state.GetDouble("pk", 0));
            PeakAt = state.GetLong("pka", -1);
            CulminatedAt = PeakAt >= 0 ? state.GetLong("cul", -1) : -1;
            Culminations = Math.Max(0, state.GetInt("culn", 0));
            JsonArray records = state.GetArray("records", true);
            for (int i = 0; records != null && i < records.Count && _records.Count < (Configured ? Regroup.Records : 0); i++)
            {
                JsonObject o = records[i].AsObject();
                var r = new PrestigeRecord
                {
                    Campaign = Math.Max(1, o.GetInt("c", 1)),
                    Days = Math.Max(0, o.GetInt("d", 0)),
                    Earned = Math.Max(0, o.GetInt("e", 0)),
                    Valuation = o.GetDouble("v", 0),
                    Ended = o.GetLong("m", -1),
                    Scenario = o.GetString("sc", string.Empty),
                };
                JsonArray merits = o.GetArray("mer", true);
                for (int k = 0; merits != null && k < merits.Count; k++)
                {
                    JsonObject m = merits[k].AsObject();
                    r.AddMerit(m.GetString("id", string.Empty), m.GetDouble("s", 0));
                }

                _records.Add(r);
            }

            JsonArray journal = state.GetArray("log", true);
            for (int i = 0; journal != null && i < journal.Count && _journal.Count < MaxJournal; i++)
            {
                JsonObject o = journal[i].AsObject();
                _journal.Add(new KeyValuePair<long, string>(o.GetLong("m", 0), o.GetString("x", string.Empty)));
            }

            Applied = -1;
            _savedApplied = state.GetInt("ap", -1);
        }

        private int _savedApplied = -1;

        /// <summary>
        /// Tras cargar: rehace la bonificación tal como regía al guardar (0.0.64), aunque el archivo haya cambiado después
        /// de su cálculo en el último ciclo; las partidas anteriores la recalculan con lo que hay en el archivo.
        /// </summary>
        internal void RestoreBonus()
        {
            if (!Configured) return;
            int n = _savedApplied;
            _savedApplied = -1;
            if (n < 0)
            {
                Refresh(true);
                return;
            }

            Applied = n;
            if (n <= 0) _modifiers.ClearSource(BonusSource);
            else _modifiers.SetSource(BonusSource, BonusFor(n));
        }

        public void WriteStateHash(StateHasher hasher)
        {
            if (!Configured) return;
            hasher.Add(Started).Add(Now).Add(Regroups).Add(TotalEarned).Add(Best).Add(TotalDays).Add(Inherited).Add(Announced)
                .Add(RequestedAt).Add(Deadline).Add(Requests).Add(Withdrawn).Add(Lapsed).Add(LastReported).Add(_records.Count)
                .Add(Peak).Add(PeakAt).Add(CulminatedAt).Add(Culminations);
            for (int i = 0; i < _records.Count; i++) hasher.Add(_records[i].Campaign).Add(_records[i].Earned).Add(_records[i].Days);
        }
    }
}
