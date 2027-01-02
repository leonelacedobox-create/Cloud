using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Combat.Alerts
{
    /// <summary>Alerta crítica abierta sobre un sector: una por sector y magnitud (0.0.53).</summary>
    public sealed class FrontAlert
    {
        private AlertRuleDefinition _rule;
        private string _title;

        internal FrontAlert(int number, FrontSector front, AlertKind kind)
        {
            Number = number;
            Front = front;
            Kind = kind;
        }

        /// <summary>Número de la alerta, correlativo desde el enlace.</summary>
        public int Number { get; }

        public FrontSector Front { get; }

        public AlertKind Kind { get; }

        /// <summary>Regla en vigor: la de umbral más alto que alcanza la magnitud.</summary>
        public AlertRuleDefinition Rule
        {
            get => _rule;
            internal set
            {
                if (ReferenceEquals(_rule, value)) return;
                _rule = value;
                _title = null;
            }
        }

        /// <summary>Precedencia en vigor: la de la regla o la elevada por falta de acuse.</summary>
        public Precedence Precedence { get; internal set; }

        /// <summary>Precedencia más alta que ha tenido la alerta.</summary>
        public Precedence Peak { get; internal set; }

        public long RaisedAt { get; internal set; }

        /// <summary>Minuto desde el que rige la precedencia actual (base de la elevación por falta de acuse).</summary>
        public long PrecedenceSince { get; internal set; }

        /// <summary>Último parte de la alerta que exige acuse (alta, agravamiento, elevación o repetición).</summary>
        public long LastCall { get; internal set; }

        public bool Acknowledged { get; internal set; }

        public long AcknowledgedAt { get; internal set; } = -1;

        /// <summary>Minuto desde el que la magnitud queda por debajo de la regla en vigor (-1: no queda).</summary>
        public long EaseSince { get; internal set; } = -1;

        /// <summary>Valor de la magnitud en el último minuto.</summary>
        public int Value { get; internal set; }

        /// <summary>Lectura de la magnitud en el último minuto ("TRC 1 H 40 MIN · LIMITA 5.56 MM").</summary>
        public string Detail { get; internal set; } = string.Empty;

        public int Escalations { get; internal set; }

        public int Repeats { get; internal set; }

        public string Sector => Front.Sector.Id;

        /// <summary>
        /// "PN · SECTOR EN ROJO". Desde la 0.0.94 se compone una vez por regla (el sector y la regla no cambian por dentro):
        /// el tablero de alertas la lee en cada refresco, y cada lectura concatenaba una cadena nueva.
        /// </summary>
        public string Title => _title ?? (_title = Front.Callsign + " · " + (_rule != null ? _rule.Name : "ALERTA"));
    }

    /// <summary>Asiento de una alerta cerrada.</summary>
    public sealed class AlertRecord
    {
        public int Number { get; internal set; }

        public string Sector { get; internal set; }

        public AlertKind Kind { get; internal set; }

        /// <summary>Regla más grave que tuvo la alerta.</summary>
        public string Rule { get; internal set; }

        public Precedence Peak { get; internal set; }

        public long RaisedAt { get; internal set; }

        public long AcknowledgedAt { get; internal set; }

        public long ClosedAt { get; internal set; }

        public int Escalations { get; internal set; }

        public string Text { get; internal set; }
    }

    /// <summary>
    /// Alertas críticas del frente (0.0.53): el oficial de guardia vigila cada minuto, en cada sector, el
    /// tiempo restante de combate, el estado, el escalón de amenaza, las escuadras sin munición y las
    /// agotadas contra las reglas de alerts.json. Una alerta por sector y magnitud, con la regla más grave
    /// que alcanza; sube de regla en el acto y remite o se cierra tras la permanencia mínima. Sin acuse de
    /// recibo, la alerta se eleva un grado de precedencia y, si la regla lo pide, repite su parte. Cada
    /// alta, agravamiento, elevación o repetición es una señal sonora (<see cref="Signals"/>).
    /// </summary>
    public sealed class FrontAlertState : ISaveParticipant, IStateHashContributor
    {
        public const string Callsign = "OFICIAL DE GUARDIA";
        public const int MaxHistory = 60;
        public const int ReportHour = 6;
        public const int KindCount = 5;

        /// <summary>
        /// Repeticiones del parte por alerta sin acuse: la primera al plazo de la regla, cada una al doble
        /// de la anterior. Después la alerta sigue en la banda y en la señal sonora, sin más partes de radio.
        /// </summary>
        public const int MaxRepeats = 3;

        /// <summary>Minuto de la próxima repetición del parte (-1 si la regla no repite, ya no quedan o está acusada).</summary>
        public static long RepeatDue(FrontAlert a)
        {
            if (a == null || a.Acknowledged || a.Rule == null || a.Rule.RepeatMinutes <= 0 || a.Repeats >= MaxRepeats) return -1;
            return a.LastCall + ((long)a.Rule.RepeatMinutes << Math.Min(a.Repeats, 2));
        }

        private readonly GameCatalog _catalog;
        private readonly List<FrontAlert> _alerts = new List<FrontAlert>();
        private readonly List<AlertRecord> _history = new List<AlertRecord>();
        private readonly List<AlertRuleDefinition>[] _rules = new List<AlertRuleDefinition>[KindCount];
        private readonly int[] _raisedBy = new int[4];
        private readonly int[] _dayBy = new int[4];

        public FrontAlertState(GameCatalog catalog, PerimeterState perimeter)
        {
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            Perimeter = perimeter ?? throw new ArgumentNullException(nameof(perimeter));
            for (int i = 0; i < KindCount; i++) _rules[i] = new List<AlertRuleDefinition>();
            foreach (AlertRuleDefinition r in catalog.AlertRules)
            {
                int k = (int)r.Kind;
                if (k >= 0 && k < KindCount) _rules[k].Add(r);
            }

            for (int i = 0; i < KindCount; i++) _rules[i].Sort((a, b) => a.Threshold.CompareTo(b.Threshold));
        }

        public GameCatalog Catalog => _catalog;

        public PerimeterState Perimeter { get; }

        /// <summary>Hay reglas en el catálogo.</summary>
        public bool Configured => _catalog.AlertRules.Count > 0;

        /// <summary>Vigilancia en servicio (desde el enlace con el perímetro).</summary>
        public bool Active { get; internal set; }

        public long Now { get; internal set; }

        public int NextNumber { get; internal set; } = 1;

        /// <summary>Alertas abiertas, por orden de alta.</summary>
        public IReadOnlyList<FrontAlert> Alerts => _alerts;

        /// <summary>Alertas cerradas, la más reciente primero.</summary>
        public IReadOnlyList<AlertRecord> History => _history;

        /// <summary>Señales sonoras emitidas desde el enlace: altas, agravamientos, elevaciones y repeticiones.</summary>
        public long Signals { get; internal set; }

        /// <summary>Precedencia de la última señal.</summary>
        public Precedence SignalPrecedence { get; internal set; }

        /// <summary>Señal sonora de la última señal.</summary>
        public AlertTone SignalTone { get; internal set; }

        /// <summary>Alerta de la última señal.</summary>
        public int SignalNumber { get; internal set; }

        public int TotalRaised { get; internal set; }

        public int TotalWorsened { get; internal set; }

        public int TotalEscalated { get; internal set; }

        public int TotalRepeats { get; internal set; }

        public int TotalAcknowledged { get; internal set; }

        public int TotalClosed { get; internal set; }

        /// <summary>Minutos sumados del alta (o del último agravamiento) al acuse.</summary>
        public long AckMinutes { get; internal set; }

        /// <summary>Minutos sumados del alta al cierre de las alertas cerradas.</summary>
        public long OpenMinutes { get; internal set; }

        /// <summary>Peor acuse en minutos.</summary>
        public long WorstAck { get; internal set; }

        public int DayRaised { get; internal set; }

        public int DayEscalated { get; internal set; }

        public int DayAcknowledged { get; internal set; }

        public long DayAckMinutes { get; internal set; }

        /// <summary>Altas por precedencia inicial (índice de <see cref="Precedence"/>).</summary>
        public int RaisedBy(Precedence p) => (int)p >= 0 && (int)p < _raisedBy.Length ? _raisedBy[(int)p] : 0;

        internal int[] DayBy => _dayBy;

        internal int[] RaisedArray => _raisedBy;

        /// <summary>Reglas de una magnitud, de menor a mayor umbral.</summary>
        public IReadOnlyList<AlertRuleDefinition> RulesOf(AlertKind kind) => _rules[(int)kind];

        /// <summary>La regla más grave que alcanza el valor (null si ninguna).</summary>
        public AlertRuleDefinition RuleFor(AlertKind kind, int value)
        {
            List<AlertRuleDefinition> list = _rules[(int)kind];
            AlertRuleDefinition best = null;
            for (int i = 0; i < list.Count; i++)
            {
                if (value >= list[i].Threshold) best = list[i];
            }

            return best;
        }

        public FrontAlert Find(int number)
        {
            for (int i = 0; i < _alerts.Count; i++)
            {
                if (_alerts[i].Number == number) return _alerts[i];
            }

            return null;
        }

        /// <summary>Alerta abierta del sector y la magnitud (null si no hay).</summary>
        public FrontAlert Of(FrontSector s, AlertKind kind)
        {
            for (int i = 0; i < _alerts.Count; i++)
            {
                if (_alerts[i].Front == s && _alerts[i].Kind == kind) return _alerts[i];
            }

            return null;
        }

        /// <summary>Precedencia más alta de las alertas abiertas del sector (Routine si no hay).</summary>
        public Precedence WorstOn(FrontSector s, bool unacknowledgedOnly = false)
        {
            Precedence p = Precedence.Routine;
            for (int i = 0; i < _alerts.Count; i++)
            {
                FrontAlert a = _alerts[i];
                if (a.Front != s || (unacknowledgedOnly && a.Acknowledged)) continue;
                if (a.Precedence > p) p = a.Precedence;
            }

            return p;
        }

        public int Count(bool unacknowledgedOnly)
        {
            int n = 0;
            for (int i = 0; i < _alerts.Count; i++)
            {
                if (!unacknowledgedOnly || !_alerts[i].Acknowledged) n++;
            }

            return n;
        }

        public int CountAt(Precedence p)
        {
            int n = 0;
            for (int i = 0; i < _alerts.Count; i++)
            {
                if (_alerts[i].Precedence == p) n++;
            }

            return n;
        }

        /// <summary>Acuse medio de recibo, en minutos (NaN sin acuses).</summary>
        public double MeanAck => TotalAcknowledged > 0 ? (double)AckMinutes / TotalAcknowledged : double.NaN;

        // ---------------------------------------------------------------- Cambios (los aplica el sistema)

        internal FrontAlert Open(FrontSector s, AlertKind kind, AlertRuleDefinition rule, long now)
        {
            var a = new FrontAlert(NextNumber++, s, kind)
            {
                Rule = rule, Precedence = rule.Precedence, Peak = rule.Precedence, RaisedAt = now, PrecedenceSince = now, LastCall = now,
            };
            _alerts.Add(a);
            TotalRaised++;
            DayRaised++;
            _raisedBy[(int)rule.Precedence]++;
            _dayBy[(int)rule.Precedence]++;
            Signal(a, rule.Tone);
            return a;
        }

        internal void Worsen(FrontAlert a, AlertRuleDefinition rule, long now)
        {
            a.Rule = rule;
            if (rule.Precedence > a.Precedence) a.Precedence = rule.Precedence;
            if (a.Precedence > a.Peak) a.Peak = a.Precedence;
            a.PrecedenceSince = now;
            a.LastCall = now;
            a.Acknowledged = false;
            a.AcknowledgedAt = -1;
            a.EaseSince = -1;
            TotalWorsened++;
            Signal(a, rule.Tone);
        }

        internal void Escalate(FrontAlert a, long now)
        {
            a.Precedence = (Precedence)Math.Min((int)Precedence.Flash, (int)a.Precedence + 1);
            if (a.Precedence > a.Peak) a.Peak = a.Precedence;
            a.PrecedenceSince = now;
            a.LastCall = now;
            a.Escalations++;
            TotalEscalated++;
            DayEscalated++;
            Signal(a, a.Precedence == Precedence.Flash ? AlertTone.Triple : AlertTone.Double);
        }

        internal void Repeat(FrontAlert a, long now)
        {
            a.LastCall = now;
            a.Repeats++;
            TotalRepeats++;
            Signal(a, a.Rule.Tone);
        }

        /// <summary>Acuse de oficio (cesión ordenada, 0.0.54): no cuenta en la estadística de acuses del puesto.</summary>
        internal void Standing(FrontAlert a, long now)
        {
            a.Acknowledged = true;
            a.AcknowledgedAt = now;
        }

        internal void Acknowledge(FrontAlert a, long now)
        {
            a.Acknowledged = true;
            a.AcknowledgedAt = now;
            long wait = Math.Max(0, now - a.LastCall);
            AckMinutes += wait;
            DayAckMinutes += wait;
            if (wait > WorstAck) WorstAck = wait;
            TotalAcknowledged++;
            DayAcknowledged++;
        }

        internal void Close(FrontAlert a, long now, string text)
        {
            _alerts.Remove(a);
            TotalClosed++;
            OpenMinutes += Math.Max(0, now - a.RaisedAt);
            _history.Insert(0, new AlertRecord
            {
                Number = a.Number, Sector = a.Front.Callsign, Kind = a.Kind, Rule = a.Rule != null ? a.Rule.Name : string.Empty, Peak = a.Peak,
                RaisedAt = a.RaisedAt, AcknowledgedAt = a.AcknowledgedAt, ClosedAt = now, Escalations = a.Escalations, Text = text,
            });
            if (_history.Count > MaxHistory) _history.RemoveAt(_history.Count - 1);
        }

        internal void ResetDay()
        {
            DayRaised = 0;
            DayEscalated = 0;
            DayAcknowledged = 0;
            DayAckMinutes = 0;
            Array.Clear(_dayBy, 0, _dayBy.Length);
        }

        private void Signal(FrontAlert a, AlertTone tone)
        {
            Signals++;
            SignalPrecedence = a.Precedence;
            SignalTone = tone;
            SignalNumber = a.Number;
        }

        // ---------------------------------------------------------------- Textos

        public static string Prosign(Precedence p) => p.ToProsign().ToString();

        /// <summary>Minutos en texto ("1 H 05 MIN", "12 MIN").</summary>
        public static string Minutes(long minutes)
        {
            if (minutes < 0) minutes = 0;
            if (minutes < 60) return minutes.ToString(CultureInfo.InvariantCulture) + " MIN";
            return (minutes / 60).ToString(CultureInfo.InvariantCulture) + " H " + (minutes % 60).ToString("00", CultureInfo.InvariantCulture) + " MIN";
        }

        public static string KindLabel(AlertKind kind)
        {
            switch (kind)
            {
                case AlertKind.Endurance: return "TIEMPO DE COMBATE";
                case AlertKind.Integrity: return "ESTADO DEL SECTOR";
                case AlertKind.Threat: return "AMENAZA";
                case AlertKind.DrySquads: return "MUNICIÓN DE ESCUADRAS";
                case AlertKind.ExhaustedSquads: return "FATIGA DE ESCUADRAS";
                default: return "ALERTA";
            }
        }

        /// <summary>Cláusula del parte de situación.</summary>
        public string SitrepClause()
        {
            if (!Active) return string.Empty;
            if (_alerts.Count == 0) return "ALERTAS: SIN ALERTAS ABIERTAS";
            var sb = new StringBuilder("ALERTAS: ");
            sb.Append(_alerts.Count).Append(_alerts.Count == 1 ? " ABIERTA (" : " ABIERTAS (");
            bool first = true;
            for (int p = (int)Precedence.Flash; p >= (int)Precedence.Priority; p--)
            {
                int n = CountAt((Precedence)p);
                if (n == 0) continue;
                if (!first) sb.Append(", ");
                sb.Append(Prosign((Precedence)p)).Append(' ').Append(n);
                first = false;
            }

            sb.Append(')');
            int pending = Count(true);
            if (pending > 0) sb.Append(", ").Append(pending).Append(" SIN ACUSE DE RECIBO");
            return sb.ToString();
        }

        // ---------------------------------------------------------------- Persistencia

        public string SaveKey => "cmb.alerts";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            // Sin servicio ni historia no hay nada que guardar: el archivo no crece en las partidas sin frente.
            if (!Active && TotalRaised == 0 && _history.Count == 0) return root;
            root.Set("active", Active).Set("now", Now).Set("next", NextNumber).Set("signals", Signals).Set("sp", (int)SignalPrecedence).Set("st", (int)SignalTone)
                .Set("sn", SignalNumber).Set("raised", TotalRaised).Set("worse", TotalWorsened).Set("esc", TotalEscalated).Set("rep", TotalRepeats)
                .Set("ack", TotalAcknowledged).Set("closed", TotalClosed).Set("ackMin", AckMinutes).Set("openMin", OpenMinutes).Set("worst", WorstAck)
                .Set("dRaised", DayRaised).Set("dEsc", DayEscalated).Set("dAck", DayAcknowledged).Set("dAckMin", DayAckMinutes);
            var by = new JsonArray();
            for (int i = 0; i < _raisedBy.Length; i++) by.Add(_raisedBy[i]);
            root.Set("by", by);
            var day = new JsonArray();
            for (int i = 0; i < _dayBy.Length; i++) day.Add(_dayBy[i]);
            root.Set("dayBy", day);
            var alerts = new JsonArray();
            for (int i = 0; i < _alerts.Count; i++)
            {
                FrontAlert a = _alerts[i];
                alerts.Add(new JsonObject().Set("n", a.Number).Set("s", a.Sector).Set("k", (int)a.Kind).Set("r", a.Rule.Id).Set("p", (int)a.Precedence).Set("pk", (int)a.Peak)
                    .Set("at", a.RaisedAt).Set("ps", a.PrecedenceSince).Set("lc", a.LastCall).Set("ack", a.Acknowledged).Set("aa", a.AcknowledgedAt).Set("es", a.EaseSince)
                    .Set("v", a.Value).Set("d", a.Detail).Set("e", a.Escalations).Set("x", a.Repeats));
            }

            root.Set("alerts", alerts);
            var history = new JsonArray();
            for (int i = 0; i < _history.Count; i++)
            {
                AlertRecord r = _history[i];
                history.Add(new JsonObject().Set("n", r.Number).Set("s", r.Sector).Set("k", (int)r.Kind).Set("r", r.Rule).Set("p", (int)r.Peak).Set("at", r.RaisedAt)
                    .Set("aa", r.AcknowledgedAt).Set("c", r.ClosedAt).Set("e", r.Escalations).Set("t", r.Text));
            }

            root.Set("history", history);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            _alerts.Clear();
            _history.Clear();
            Active = state.GetBool("active", false);
            Now = state.GetLong("now", 0);
            NextNumber = Math.Max(1, state.GetInt("next", 1));
            Signals = Math.Max(0, state.GetLong("signals", 0));
            SignalPrecedence = ClampPrecedence(state.GetInt("sp", 0));
            SignalTone = (AlertTone)Math.Max(0, Math.Min((int)AlertTone.Triple, state.GetInt("st", 0)));
            SignalNumber = Math.Max(0, state.GetInt("sn", 0));
            TotalRaised = Math.Max(0, state.GetInt("raised", 0));
            TotalWorsened = Math.Max(0, state.GetInt("worse", 0));
            TotalEscalated = Math.Max(0, state.GetInt("esc", 0));
            TotalRepeats = Math.Max(0, state.GetInt("rep", 0));
            TotalAcknowledged = Math.Max(0, state.GetInt("ack", 0));
            TotalClosed = Math.Max(0, state.GetInt("closed", 0));
            AckMinutes = Math.Max(0, state.GetLong("ackMin", 0));
            OpenMinutes = Math.Max(0, state.GetLong("openMin", 0));
            WorstAck = Math.Max(0, state.GetLong("worst", 0));
            DayRaised = Math.Max(0, state.GetInt("dRaised", 0));
            DayEscalated = Math.Max(0, state.GetInt("dEsc", 0));
            DayAcknowledged = Math.Max(0, state.GetInt("dAck", 0));
            DayAckMinutes = Math.Max(0, state.GetLong("dAckMin", 0));
            JsonArray by = state.GetArray("by", true);
            for (int i = 0; i < _raisedBy.Length; i++) _raisedBy[i] = i < by.Count ? Math.Max(0, (int)by[i].AsDouble()) : 0;
            JsonArray day = state.GetArray("dayBy", true);
            for (int i = 0; i < _dayBy.Length; i++) _dayBy[i] = i < day.Count ? Math.Max(0, (int)day[i].AsDouble()) : 0;
            JsonArray alerts = state.GetArray("alerts", true);
            for (int i = 0; i < alerts.Count; i++)
            {
                JsonObject o = alerts[i].AsObject();
                FrontSector s = Perimeter.Find(o.GetString("s", string.Empty));
                AlertRuleDefinition rule;
                if (s == null || !_catalog.AlertRules.TryGet(o.GetString("r", string.Empty), out rule))
                {
                    context?.Warn("ALERTA DESCARTADA: " + o.GetString("s", string.Empty) + " " + o.GetString("r", string.Empty));
                    continue;
                }

                var a = new FrontAlert(Math.Max(1, o.GetInt("n", 1)), s, rule.Kind)
                {
                    Rule = rule, Precedence = ClampPrecedence(o.GetInt("p", (int)rule.Precedence)), Peak = ClampPrecedence(o.GetInt("pk", (int)rule.Precedence)),
                    RaisedAt = o.GetLong("at", 0), PrecedenceSince = o.GetLong("ps", 0), LastCall = o.GetLong("lc", 0), Acknowledged = o.GetBool("ack", false),
                    AcknowledgedAt = o.GetLong("aa", -1), EaseSince = o.GetLong("es", -1), Value = o.GetInt("v", 0), Detail = o.GetString("d", string.Empty),
                    Escalations = Math.Max(0, o.GetInt("e", 0)), Repeats = Math.Max(0, o.GetInt("x", 0)),
                };
                _alerts.Add(a);
            }

            JsonArray history = state.GetArray("history", true);
            for (int i = 0; i < history.Count && _history.Count < MaxHistory; i++)
            {
                JsonObject o = history[i].AsObject();
                _history.Add(new AlertRecord
                {
                    Number = o.GetInt("n", 0), Sector = o.GetString("s", string.Empty), Kind = (AlertKind)Math.Max(0, Math.Min(KindCount - 1, o.GetInt("k", 0))),
                    Rule = o.GetString("r", string.Empty), Peak = ClampPrecedence(o.GetInt("p", 1)), RaisedAt = o.GetLong("at", 0), AcknowledgedAt = o.GetLong("aa", -1),
                    ClosedAt = o.GetLong("c", 0), Escalations = Math.Max(0, o.GetInt("e", 0)), Text = o.GetString("t", string.Empty),
                });
            }
        }

        private static Precedence ClampPrecedence(int p) => (Precedence)Math.Max(0, Math.Min((int)Precedence.Flash, p));

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Active).Add(Now).Add(NextNumber).Add(Signals).Add((int)SignalPrecedence).Add((int)SignalTone).Add(SignalNumber).Add(TotalRaised).Add(TotalWorsened)
                .Add(TotalEscalated).Add(TotalRepeats).Add(TotalAcknowledged).Add(TotalClosed).Add(AckMinutes).Add(OpenMinutes).Add(WorstAck).Add(DayRaised).Add(DayEscalated)
                .Add(DayAcknowledged).Add(DayAckMinutes);
            for (int i = 0; i < _raisedBy.Length; i++) hasher.Add(_raisedBy[i]).Add(_dayBy[i]);
            hasher.Add(_alerts.Count);
            for (int i = 0; i < _alerts.Count; i++)
            {
                FrontAlert a = _alerts[i];
                hasher.Add(a.Number).Add(a.Sector).Add((int)a.Kind).Add(a.Rule.Id).Add((int)a.Precedence).Add((int)a.Peak).Add(a.RaisedAt).Add(a.PrecedenceSince)
                    .Add(a.LastCall).Add(a.Acknowledged).Add(a.AcknowledgedAt).Add(a.EaseSince).Add(a.Value).Add(a.Detail).Add(a.Escalations).Add(a.Repeats);
            }

            hasher.Add(_history.Count);
            for (int i = 0; i < _history.Count; i++) hasher.Add(_history[i].Number).Add(_history[i].ClosedAt).Add(_history[i].Text);
        }
    }
}
