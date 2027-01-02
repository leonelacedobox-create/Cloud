using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Personnel;
using Retaguardia.Progression.Executive;
using Retaguardia.Progression.Unlocks;

namespace Retaguardia.Progression.Incidents
{
    /// <summary>Resultado de una orden del mando sobre un incidente.</summary>
    public enum IncidentResult
    {
        Ok = 0,
        NotReady = 1,
        Closed = 2,
        BadOption = 3,
        Insufficient = 4,
        Unknown = 5,
        AlreadyOpen = 6,
    }

    /// <summary>Incidente táctico abierto, a la espera de la orden del mando.</summary>
    public sealed class OpenIncident
    {
        internal OpenIncident(int serial, IncidentDefinition definition, long opened)
        {
            Serial = serial;
            Definition = definition;
            OpenedAt = opened;
            Deadline = opened + definition.Deadline;
        }

        /// <summary>Número del incidente en la campaña (1, 2, …).</summary>
        public int Serial { get; }

        public IncidentDefinition Definition { get; }

        public long OpenedAt { get; }

        /// <summary>Minuto en que se aplica la opción sin orden del mando.</summary>
        public long Deadline { get; internal set; }

        /// <summary>Aviso de los últimos 30 minutos dado.</summary>
        public bool Reminded { get; internal set; }

        public string Abbr => Definition.Abbr;

        /// <summary>"SUB-4 (AVERÍA EN LA SUBESTACIÓN DE LA NAVE)".</summary>
        public string Title => Definition.Abbr + "-" + Serial.ToString(CultureInfo.InvariantCulture) + " (" + Definition.Name + ")";

        public string Code => Definition.Abbr + "-" + Serial.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Efectos temporales de un incidente resuelto, en vigor hasta su minuto.</summary>
    public sealed class IncidentEffect
    {
        public int Serial { get; internal set; }

        public IncidentDefinition Definition { get; internal set; }

        public int Option { get; internal set; }

        public bool Success { get; internal set; }

        public long Until { get; internal set; }

        public IncidentOutcome Outcome => Success ? Definition.Options[Option].Success : Definition.Options[Option].Failure;

        public string Source => IncidentState.SourcePrefix + Serial.ToString(CultureInfo.InvariantCulture);

        public string Code => Definition.Abbr + "-" + Serial.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Lo que lleva el centro de cada clase de incidente.</summary>
    public sealed class IncidentRecord
    {
        internal IncidentRecord(IncidentDefinition definition)
        {
            Definition = definition;
        }

        public IncidentDefinition Definition { get; }

        /// <summary>Minuto en que se abrió por última vez (−1 si nunca).</summary>
        public long LastOpened { get; internal set; } = -1;

        public int Count { get; internal set; }
    }

    /// <summary>Asiento del diario del Centro de Operaciones Tácticas.</summary>
    public sealed class IncidentEntry
    {
        public long Minute { get; internal set; }

        public string Text { get; internal set; }

        /// <summary>El asiento cierra un incidente con fracaso o sin orden del mando.</summary>
        public bool Adverse { get; internal set; }
    }

    /// <summary>
    /// Centro de Operaciones Tácticas (0.0.66): incidentes tácticos aleatorios con plazo de respuesta.
    /// <list type="bullet">
    /// <item>tras las horas de calma de la campaña, cada hora en punto hay una probabilidad de 1/media de que se abra un
    /// incidente, con la separación mínima y el tope de abiertos del centro; la clase se sortea por peso entre las
    /// autorizadas, sin abrir, fuera de su enfriamiento y con su condición de existencias;</item>
    /// <item>el mando elige una opción antes del plazo (<see cref="ResolveIncidentCommand"/>) pagando su coste; si vence
    /// el plazo se aplica la opción sin orden, que no tiene coste;</item>
    /// <item>una opción con riesgo tira su probabilidad de éxito con el flujo de consecuencias; el resultado da material,
    /// quita una parte de las existencias, pasa hombres de retaguardia a enfermería y pone efectos temporales como
    /// fuente <c>inc:&lt;número&gt;</c> hasta su hora.</item>
    /// </list>
    /// Es estado de campaña: el repliegue estratégico abre la siguiente sin incidentes.
    /// </summary>
    public sealed class IncidentState : IStateHashContributor, ISaveParticipant
    {
        public const string Callsign = "CENTRO DE OPERACIONES TÁCTICAS";

        public const string SourcePrefix = "inc:";

        /// <summary>Flujo de azar de la apertura de incidentes.</summary>
        public const string OnsetStream = "prog.incidents";

        /// <summary>Flujo de azar de las consecuencias (éxito o fracaso y hombres afectados).</summary>
        public const string OutcomeStream = "prog.incidents.outcome";

        public const int MaxJournal = 16;

        /// <summary>Minutos antes del plazo en que se avisa al mando.</summary>
        public const int ReminderMinutes = 30;

        private readonly ModifierRegistry _modifiers;
        private readonly UnlockState _unlocks;
        private readonly List<IncidentRecord> _records = new List<IncidentRecord>();
        private readonly Dictionary<string, IncidentRecord> _byId = new Dictionary<string, IncidentRecord>(StringComparer.Ordinal);
        private readonly List<OpenIncident> _open = new List<OpenIncident>();
        private readonly List<IncidentEffect> _effects = new List<IncidentEffect>();
        private readonly List<IncidentEntry> _journal = new List<IncidentEntry>();

        public IncidentState(GameCatalog catalog, EconomyState economy, ModifierRegistry modifiers, UnlockState unlocks, RearPersonnelState rear = null)
        {
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            Economy = economy ?? throw new ArgumentNullException(nameof(economy));
            _modifiers = modifiers;
            _unlocks = unlocks;
            Rear = rear;
            Board = catalog.IncidentBoard;
            for (int i = 0; i < catalog.IncidentKinds.Count; i++)
            {
                var r = new IncidentRecord(catalog.IncidentKinds[i]);
                _records.Add(r);
                _byId[r.Definition.Id] = r;
            }
        }

        public GameCatalog Catalog { get; }

        public EconomyState Economy { get; }

        public RearPersonnelState Rear { get; }

        public IncidentDefinition Board { get; }

        public bool Configured => Catalog.HasIncidents;

        public IReadOnlyList<IncidentRecord> Records => _records;

        /// <summary>Incidentes abiertos, por orden de apertura.</summary>
        public IReadOnlyList<OpenIncident> Open => _open;

        /// <summary>Efectos temporales en vigor, por orden de resolución.</summary>
        public IReadOnlyList<IncidentEffect> Effects => _effects;

        /// <summary>Asientos del diario, del más reciente al más antiguo.</summary>
        public IReadOnlyList<IncidentEntry> Journal => _journal;

        public long Now { get; internal set; } = -1;

        public bool Started { get; internal set; }

        /// <summary>Primer minuto de la campaña tratado por el centro.</summary>
        public long FirstMinute { get; internal set; } = -1;

        /// <summary>Minuto del último incidente abierto (−1 si ninguno).</summary>
        public long LastOpened { get; internal set; } = -1;

        public int NextSerial { get; internal set; } = 1;

        public int TotalOpened { get; internal set; }

        /// <summary>Cerrados por orden del mando.</summary>
        public int TotalOrdered { get; internal set; }

        /// <summary>Cerrados al vencer el plazo sin orden.</summary>
        public int TotalDefaulted { get; internal set; }

        /// <summary>Opciones con riesgo que salieron bien.</summary>
        public int TotalSucceeded { get; internal set; }

        /// <summary>Opciones con riesgo que fracasaron.</summary>
        public int TotalFailed { get; internal set; }

        /// <summary>Hombres de retaguardia que pasaron a enfermería por incidentes.</summary>
        public int TotalInjured { get; internal set; }

        public long Revision { get; private set; }

        /// <summary>
        /// La configuración de la campaña suspende los incidentes aleatorios. Se fija al abrir la campaña y se guarda con
        /// ella: al cargar manda lo guardado.
        /// </summary>
        public bool Suspended { get; internal set; }

        /// <summary>Primer minuto en que puede abrirse un incidente: las horas de calma desde la hora en que abre la campaña (−1 antes de empezar).</summary>
        public long QuietUntil => FirstMinute < 0 || Board == null ? -1 : FirstMinute / 60 * 60 + Board.Quiet * 60L;

        public IncidentRecord RecordOf(string id)
        {
            IncidentRecord r;
            return id != null && _byId.TryGetValue(id, out r) ? r : null;
        }

        public OpenIncident FindOpen(int serial)
        {
            for (int i = 0; i < _open.Count; i++) if (_open[i].Serial == serial) return _open[i];
            return null;
        }

        public bool IsOpen(IncidentDefinition d)
        {
            for (int i = 0; i < _open.Count; i++) if (_open[i].Definition == d) return true;
            return false;
        }

        public bool Authorized(IncidentDefinition d) => d != null && (d.Unlock.Length == 0 || (_unlocks != null && _unlocks.IsUnlocked(d.Unlock)));

        /// <summary>La clase puede abrirse ahora: autorizada, sin abrir, fuera de su enfriamiento y con su condición.</summary>
        public bool Eligible(IncidentDefinition d, long now)
        {
            if (!Authorized(d) || IsOpen(d)) return false;
            IncidentRecord r = RecordOf(d.Id);
            if (r != null && r.LastOpened >= 0 && now - r.LastOpened < d.Cooldown * 60L) return false;
            if (d.RequireItem.Length > 0)
            {
                ItemId item;
                if (!Economy.Catalog.TryGet(d.RequireItem, out item) || Economy.Base.Get(item) + 1e-9 < d.RequireAmount) return false;
            }

            return true;
        }

        /// <summary>Si la opción puede ordenarse ahora y, si no, por qué.</summary>
        public IncidentResult CanChoose(OpenIncident incident, int option, out string detail)
        {
            IncidentResult result = Judge(incident, option);
            detail = result == IncidentResult.Insufficient ? "BASE CENTRAL NO CUBRE EL COSTE: " + Shortfall(incident.Definition.Options[option].Cost) : Detail(result);
            return result;
        }

        /// <summary>Lo que responde <see cref="CanChoose"/>, sin componer el motivo (0.0.94).</summary>
        public IncidentResult Judge(OpenIncident incident, int option)
        {
            if (!Configured) return IncidentResult.NotReady;
            if (incident == null || !_open.Contains(incident)) return IncidentResult.Closed;
            if (option < 0 || option >= incident.Definition.Options.Count) return IncidentResult.BadOption;
            ItemBundle cost = incident.Definition.Options[option].Cost;
            return !cost.IsEmpty && !Economy.Base.CanAfford(cost) ? IncidentResult.Insufficient : IncidentResult.Ok;
        }

        /// <summary>
        /// El motivo que da <see cref="CanChoose"/> con el resultado <paramref name="result"/> de <see cref="Judge"/>, compuesto en
        /// <paramref name="into"/> (0.0.94); nada si se puede.
        /// </summary>
        public TextComposer AddDetail(TextComposer into, OpenIncident incident, int option, IncidentResult result)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            return result == IncidentResult.Insufficient
                ? AddShortfall(into.Add("BASE CENTRAL NO CUBRE EL COSTE: "), incident.Definition.Options[option].Cost)
                : into.Add(Detail(result));
        }

        private static string Detail(IncidentResult result)
        {
            switch (result)
            {
                case IncidentResult.NotReady: return "SIN CENTRO DE OPERACIONES TÁCTICAS";
                case IncidentResult.Closed: return "INCIDENTE CERRADO";
                case IncidentResult.BadOption: return "OPCIÓN NO PREVISTA";
                default: return string.Empty;
            }
        }

        // ---------------------------------------------------------------- Cambios

        internal OpenIncident OpenNew(IncidentDefinition d, long now)
        {
            var inc = new OpenIncident(NextSerial++, d, now);
            _open.Add(inc);
            IncidentRecord r = RecordOf(d.Id);
            if (r != null)
            {
                r.LastOpened = now;
                r.Count++;
            }

            LastOpened = now;
            TotalOpened++;
            Note(now, "ABIERTO " + inc.Title + ". PLAZO " + When(inc.Deadline) + ".", false);
            Touch();
            return inc;
        }

        /// <summary>
        /// Cierra el incidente con la opción: cobra su coste si la ordena el mando, tira el riesgo y aplica las
        /// consecuencias. Devuelve el parte.
        /// </summary>
        internal IncidentClosure Resolve(OpenIncident inc, int option, long now, DeterministicRandom rng, bool ordered)
        {
            IncidentOption opt = inc.Definition.Options[option];
            if (ordered && !opt.Cost.IsEmpty) Economy.Base.TrySpend(opt.Cost);
            bool success = !opt.Risky || rng == null || rng.NextDouble() < opt.Chance;
            IncidentOutcome outcome = success ? opt.Success : opt.Failure;
            var sb = new StringBuilder();
            sb.Append("INCIDENTE ").Append(inc.Code).Append(ordered ? " RESUELTO POR ORDEN DEL MANDO: " : " SIN ORDEN DEL MANDO AL VENCER EL PLAZO: ").Append(opt.Label);
            if (opt.Risky) sb.Append(success ? ", CON ÉXITO" : ", FRACASA");
            sb.Append(". ").Append(outcome.Text);

            // Material que entra.
            var gained = new StringBuilder();
            var spilled = new StringBuilder();
            for (int i = 0; i < outcome.Gain.Count; i++)
            {
                ItemAmount a = outcome.Gain[i];
                double accepted = Economy.Base.Add(a.Item, a.Amount);
                Append(gained, a.Item, accepted);
                if (accepted + 1e-9 < a.Amount) Append(spilled, a.Item, a.Amount - accepted);
            }

            if (gained.Length > 0) sb.Append(" RECUPERADO PARA BASE CENTRAL: ").Append(gained).Append('.');
            if (spilled.Length > 0) sb.Append(" SIN CABIDA Y PERDIDO: ").Append(spilled).Append('.');

            // Existencias que se pierden.
            var lost = new StringBuilder();
            for (int i = 0; i < outcome.Losses.Count; i++)
            {
                IncidentLoss l = outcome.Losses[i];
                double amount = Math.Floor(Economy.Base.Get(l.Item) * l.Share + 1e-9);
                if (amount <= 0) continue;
                Append(lost, l.Item, Economy.Base.Remove(l.Item, amount));
            }

            if (lost.Length > 0) sb.Append(" PÉRDIDAS EN BASE CENTRAL: ").Append(lost).Append('.');

            // Hombres a enfermería.
            int injured = 0;
            if (outcome.Injured > 0 && Rear != null)
            {
                injured = Rear.Hospitalize(outcome.Injured, now, outcome.InjuredHours * 60L, "INCIDENTE " + inc.Code, rng).Count;
                if (injured > 0)
                {
                    sb.Append(" A ENFERMERÍA: ").Append(injured).Append(injured == 1 ? " HOMBRE " : " HOMBRES ").Append(outcome.InjuredHours).Append(" H.");
                    TotalInjured += injured;
                }
            }

            // Efectos temporales.
            if (outcome.Effects.Count > 0)
            {
                var e = new IncidentEffect { Serial = inc.Serial, Definition = inc.Definition, Option = option, Success = success, Until = now + outcome.Hours * 60L };
                _effects.Add(e);
                _modifiers?.SetSource(e.Source, outcome.Effects);
                sb.Append(" EFECTOS: ").Append(outcome.Legend).Append(" HASTA ").Append(When(e.Until)).Append('.');
            }

            _open.Remove(inc);
            if (ordered) TotalOrdered++;
            else TotalDefaulted++;
            if (opt.Risky)
            {
                if (success) TotalSucceeded++;
                else TotalFailed++;
            }

            string text = sb.ToString();
            bool adverse = !success || !ordered;
            Note(now, text, adverse);
            Touch();
            return new IncidentClosure { Text = text, Success = success, Ordered = ordered, Adverse = adverse, Injured = injured };
        }

        internal void Expire(IncidentEffect e)
        {
            _effects.Remove(e);
            _modifiers?.ClearSource(e.Source);
            Touch();
        }

        internal void Remind(OpenIncident inc)
        {
            inc.Reminded = true;
            Touch();
        }

        internal void Note(long minute, string text, bool adverse)
        {
            _journal.Insert(0, new IncidentEntry { Minute = minute, Text = text, Adverse = adverse });
            while (_journal.Count > MaxJournal) _journal.RemoveAt(_journal.Count - 1);
        }

        internal void Touch() => Revision++;

        // ---------------------------------------------------------------- Textos

        public static string When(long minute) => ExecutiveState.When(minute);

        public static string Span(long minutes) => ExecutiveState.Span(minutes);

        public static string Percent(double chance) => Math.Round(chance * 100).ToString("0", CultureInfo.InvariantCulture) + " %";

        public string Describe(ItemBundle bundle) => bundle.IsEmpty ? "SIN COSTE" : bundle.Describe(Economy.Catalog);

        /// <summary>El mismo texto que <see cref="When"/>, compuesto en <paramref name="into"/> (0.0.94).</summary>
        public static TextComposer AddWhen(TextComposer into, long minute) => ExecutiveState.AddWhen(into, minute);

        /// <summary>El mismo texto que <see cref="Span"/>, compuesto en <paramref name="into"/> (0.0.94).</summary>
        public static TextComposer AddSpan(TextComposer into, long minutes) => ExecutiveState.AddSpan(into, minutes);

        /// <summary>El mismo texto que <see cref="Percent"/>, compuesto en <paramref name="into"/> (0.0.94).</summary>
        public static TextComposer AddPercent(TextComposer into, double chance)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            return into.Add(Math.Round(chance * 100), "0").Add(" %");
        }

        /// <summary>"SUB-4": el mismo texto que <c>Code</c> de un incidente o de sus efectos, compuesto en <paramref name="into"/> (0.0.94).</summary>
        public static TextComposer AddCode(TextComposer into, IncidentDefinition definition, int serial)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            return into.Add(definition.Abbr).Add('-').Add((long)serial, "0");
        }

        /// <summary>El mismo texto que <see cref="Describe"/>, compuesto en <paramref name="into"/> (0.0.94).</summary>
        public TextComposer AddDescribe(TextComposer into, ItemBundle bundle)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            return bundle.IsEmpty ? into.Add("SIN COSTE") : bundle.AddDescribe(into, Economy.Catalog);
        }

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
                sb.Append(ExecutiveState.Number(have)).Append(" DE ").Append(Amount(a.Item, a.Amount));
            }

            return sb.ToString();
        }

        /// <summary>"300 L DE COMBUSTIBLE" · "2 CAJAS MORTERO 81MM".</summary>
        public string Amount(ItemId id, double amount)
        {
            ItemDefinition item = Economy.Catalog[id];
            return ExecutiveState.Number(amount) + (item.Unit.Length > 0 ? " " + item.Unit.ToUpperInvariant() + " DE " : " ") + item.Name;
        }

        /// <summary>El mismo texto que <see cref="Shortfall"/>, compuesto en <paramref name="into"/> (0.0.94).</summary>
        public TextComposer AddShortfall(TextComposer into, ItemBundle bundle)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            bool any = false;
            for (int i = 0; i < bundle.Count; i++)
            {
                ItemAmount a = bundle[i];
                double have = Economy.Base.Get(a.Item);
                if (have + 1e-9 >= a.Amount) continue;
                if (any) into.Add(", ");
                any = true;
                AddAmount(ExecutiveState.AddNumber(into, have).Add(" DE "), a.Item, a.Amount);
            }

            return into;
        }

        /// <summary>El mismo texto que <see cref="Amount"/>, compuesto en <paramref name="into"/> (0.0.94).</summary>
        public TextComposer AddAmount(TextComposer into, ItemId id, double amount)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            ItemDefinition item = Economy.Catalog[id];
            ExecutiveState.AddNumber(into, amount);
            if (item.Unit.Length > 0) into.Add(' ').AddUpperInvariant(item.Unit).Add(" DE ");
            else into.Add(' ');
            return into.Add(item.Name);
        }

        private void Append(StringBuilder sb, ItemId item, double amount)
        {
            if (amount <= 1e-9) return;
            if (sb.Length > 0) sb.Append(", ");
            sb.Append(Amount(item, amount));
        }

        // ---------------------------------------------------------------- Persistencia

        public string SaveKey => "prog.incidents";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            if (!Configured) return root;
            root.Set("suspended", Suspended).Set("started", Started).Set("now", Now).Set("first", FirstMinute).Set("last", LastOpened).Set("serial", NextSerial)
                .Set("opened", TotalOpened).Set("ordered", TotalOrdered).Set("defaulted", TotalDefaulted).Set("succeeded", TotalSucceeded)
                .Set("failed", TotalFailed).Set("injured", TotalInjured);
            var records = new JsonArray();
            for (int i = 0; i < _records.Count; i++)
            {
                IncidentRecord r = _records[i];
                if (r.Count == 0) continue;
                records.Add(new JsonObject().Set("id", r.Definition.Id).Set("lo", r.LastOpened).Set("n", r.Count));
            }

            root.Set("records", records);
            var open = new JsonArray();
            for (int i = 0; i < _open.Count; i++)
            {
                OpenIncident o = _open[i];
                open.Add(new JsonObject().Set("s", o.Serial).Set("id", o.Definition.Id).Set("at", o.OpenedAt).Set("dl", o.Deadline).Set("r", o.Reminded));
            }

            root.Set("open", open);
            var effects = new JsonArray();
            for (int i = 0; i < _effects.Count; i++)
            {
                IncidentEffect e = _effects[i];
                effects.Add(new JsonObject().Set("s", e.Serial).Set("id", e.Definition.Id).Set("o", e.Option).Set("ok", e.Success).Set("u", e.Until));
            }

            root.Set("effects", effects);
            var journal = new JsonArray();
            for (int i = 0; i < _journal.Count; i++) journal.Add(new JsonObject().Set("m", _journal[i].Minute).Set("x", _journal[i].Text).Set("a", _journal[i].Adverse));
            root.Set("log", journal);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            for (int i = 0; i < _effects.Count; i++) _modifiers?.ClearSource(_effects[i].Source);
            _modifiers?.ClearSourcesWithPrefix(SourcePrefix);
            for (int i = 0; i < _records.Count; i++)
            {
                _records[i].LastOpened = -1;
                _records[i].Count = 0;
            }

            _open.Clear();
            _effects.Clear();
            _journal.Clear();
            Suspended = state.GetBool("suspended", Suspended);
            Started = state.GetBool("started", false);
            Now = state.GetLong("now", -1);
            FirstMinute = state.GetLong("first", -1);
            LastOpened = state.GetLong("last", -1);
            NextSerial = Math.Max(1, state.GetInt("serial", 1));
            TotalOpened = Math.Max(0, state.GetInt("opened", 0));
            TotalOrdered = Math.Max(0, state.GetInt("ordered", 0));
            TotalDefaulted = Math.Max(0, state.GetInt("defaulted", 0));
            TotalSucceeded = Math.Max(0, state.GetInt("succeeded", 0));
            TotalFailed = Math.Max(0, state.GetInt("failed", 0));
            TotalInjured = Math.Max(0, state.GetInt("injured", 0));
            JsonArray records = state.GetArray("records", true);
            for (int i = 0; records != null && i < records.Count; i++)
            {
                JsonObject j = records[i].AsObject();
                IncidentRecord r = RecordOf(j.GetString("id", string.Empty));
                if (r == null) continue;
                r.LastOpened = j.GetLong("lo", -1);
                r.Count = Math.Max(0, j.GetInt("n", 0));
            }

            JsonArray open = state.GetArray("open", true);
            for (int i = 0; open != null && i < open.Count; i++)
            {
                JsonObject j = open[i].AsObject();
                IncidentRecord r = RecordOf(j.GetString("id", string.Empty));
                if (r == null)
                {
                    context?.Warn("CENTRO DE OPERACIONES TÁCTICAS: CLASE DE INCIDENTE RETIRADA DEL CATÁLOGO " + j.GetString("id", string.Empty) + ".");
                    continue;
                }

                _open.Add(new OpenIncident(j.GetInt("s", 0), r.Definition, j.GetLong("at", 0)) { Deadline = j.GetLong("dl", 0), Reminded = j.GetBool("r", false) });
            }

            JsonArray effects = state.GetArray("effects", true);
            for (int i = 0; effects != null && i < effects.Count; i++)
            {
                JsonObject j = effects[i].AsObject();
                IncidentRecord r = RecordOf(j.GetString("id", string.Empty));
                int option = j.GetInt("o", 0);
                bool success = j.GetBool("ok", true);
                if (r == null || option < 0 || option >= r.Definition.Options.Count || (!success && r.Definition.Options[option].Failure == null))
                {
                    context?.Warn("CENTRO DE OPERACIONES TÁCTICAS: EFECTOS DE UN INCIDENTE QUE YA NO ESTÁ EN EL CATÁLOGO.");
                    continue;
                }

                _effects.Add(new IncidentEffect { Serial = j.GetInt("s", 0), Definition = r.Definition, Option = option, Success = success, Until = j.GetLong("u", 0) });
            }

            JsonArray journal = state.GetArray("log", true);
            for (int i = 0; journal != null && i < journal.Count && i < MaxJournal; i++)
            {
                JsonObject j = journal[i].AsObject();
                _journal.Add(new IncidentEntry { Minute = j.GetLong("m", 0), Text = j.GetString("x", string.Empty), Adverse = j.GetBool("a", false) });
            }

            ApplyAll();
            Touch();
        }

        /// <summary>Pone en vigor los efectos según el estado (tras cargar).</summary>
        internal void ApplyAll()
        {
            if (_modifiers == null) return;
            _modifiers.ClearSourcesWithPrefix(SourcePrefix);
            for (int i = 0; i < _effects.Count; i++) _modifiers.SetSource(_effects[i].Source, _effects[i].Outcome.Effects);
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Suspended).Add(Started).Add(Now).Add(FirstMinute).Add(LastOpened).Add(NextSerial).Add(TotalOpened).Add(TotalOrdered).Add(TotalDefaulted)
                .Add(TotalSucceeded).Add(TotalFailed).Add(TotalInjured).Add(_records.Count);
            for (int i = 0; i < _records.Count; i++) hasher.Add(_records[i].LastOpened).Add(_records[i].Count);
            hasher.Add(_open.Count);
            for (int i = 0; i < _open.Count; i++) hasher.Add(_open[i].Serial).Add(_open[i].Definition.Id).Add(_open[i].OpenedAt).Add(_open[i].Deadline).Add(_open[i].Reminded);
            hasher.Add(_effects.Count);
            for (int i = 0; i < _effects.Count; i++) hasher.Add(_effects[i].Serial).Add(_effects[i].Definition.Id).Add(_effects[i].Option).Add(_effects[i].Success).Add(_effects[i].Until);
            hasher.Add(_journal.Count);
        }
    }

    /// <summary>Parte del cierre de un incidente.</summary>
    public struct IncidentClosure
    {
        public string Text;
        public bool Success;
        public bool Ordered;
        public bool Adverse;
        public int Injured;
    }
}
