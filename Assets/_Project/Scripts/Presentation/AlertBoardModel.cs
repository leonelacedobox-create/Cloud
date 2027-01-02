using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Combat.Alerts;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Presentation
{
    /// <summary>Lo que sigue en una alerta abierta, como lo dice su fila (0.0.92).</summary>
    internal enum AlertNext
    {
        None = 0,
        Remits = 1,
        Escalates = 2,
        Repeats = 3,
    }

    /// <summary>
    /// Fila de la cola de alertas: una alerta abierta. Desde la 0.0.92, la edad, lo que sigue y la línea entera se
    /// componen al leerlos, con lo que decía la alerta en el último refresco del tablero: la cola solo se pinta
    /// desplegada, y a cadencia alta cada minuto nuevo rehacía las tres cadenas de cada fila aunque nadie las leyera.
    /// </summary>
    public sealed class AlertRow
    {
        [ThreadStatic] private static StringBuilder s_sb;
        private bool _ageAcknowledged;
        private long _ageMinutes;
        private AlertNext _next;
        private long _nextMinutes;
        private string _nextProsign;
        private bool _ageStale = true, _nextStale = true, _textStale = true;
        private string _age, _nextText, _text;

        private static StringBuilder Builder => s_sb ?? (s_sb = new StringBuilder(256));

        public int Number { get; internal set; }

        public string SectorId { get; internal set; }

        public string Callsign { get; internal set; }

        public AlertKind Kind { get; internal set; }

        public string Title { get; internal set; }

        public string Detail { get; internal set; }

        public Precedence Precedence { get; internal set; }

        /// <summary>Prosigno de la precedencia (P, O, Z).</summary>
        public string Prosign { get; internal set; }

        public bool Acknowledged { get; internal set; }

        /// <summary>"HACE 12 MIN" o "ACUSADA A LOS 3 MIN".</summary>
        public string AgeText
        {
            get
            {
                if (!_ageStale) return _age;
                _ageStale = false;
                StringBuilder sb = Builder.Clear();
                TextCompose.AppendMinutes(sb.Append(_ageAcknowledged ? "ACUSADA A LOS " : "HACE "), _ageMinutes);
                TextCompose.Commit(sb, ref _age);
                return _age;
            }
        }

        /// <summary>"ELEVA A Z EN 18 MIN", "REPITE EN 6 MIN", "REMITE EN 9 MIN" o vacío.</summary>
        public string NextText
        {
            get
            {
                if (!_nextStale) return _nextText;
                _nextStale = false;
                StringBuilder sb = Builder.Clear();
                switch (_next)
                {
                    case AlertNext.Remits:
                        TextCompose.AppendMinutes(sb.Append("REMITE EN "), _nextMinutes);
                        break;
                    case AlertNext.Escalates:
                        TextCompose.AppendMinutes(sb.Append("ELEVA A ").Append(_nextProsign).Append(" EN "), _nextMinutes);
                        break;
                    case AlertNext.Repeats:
                        TextCompose.AppendMinutes(sb.Append("REPITE EN "), _nextMinutes);
                        break;
                }

                TextCompose.Commit(sb, ref _nextText);
                return _nextText;
            }
        }

        /// <summary>Línea compuesta de la cola.</summary>
        public string Text
        {
            get
            {
                if (!_textStale) return _text;
                _textStale = false;
                string age = AgeText, next = NextText; // antes de tomar el constructor, que también componen
                StringBuilder sb = Builder.Clear();
                TextCompose.AppendInt(sb.Append(Prosign).Append(' '), Number).Append(" · ").Append(Title).Append(" · ").Append(Detail).Append(" · ").Append(age);
                if (next.Length > 0) sb.Append(" · ").Append(next);
                TextCompose.Commit(sb, ref _text);
                return _text;
            }
        }

        /// <summary>Lo que dirán la edad, lo que sigue y la línea cuando se lean; la fila ya tiene el resto.</summary>
        internal void Describe(bool acknowledged, long ageMinutes, AlertNext next, long nextMinutes, string nextProsign)
        {
            _ageAcknowledged = acknowledged;
            _ageMinutes = ageMinutes;
            _next = next;
            _nextMinutes = nextMinutes;
            _nextProsign = nextProsign;
            _ageStale = _nextStale = _textStale = true;
        }
    }

    /// <summary>Señal sonora pendiente de sonar en la capa de presentación.</summary>
    public readonly struct AlertCue
    {
        public AlertCue(long sequence, Precedence precedence, AlertTone tone, int number)
        {
            Sequence = sequence;
            Precedence = precedence;
            Tone = tone;
            Number = number;
        }

        public long Sequence { get; }

        public Precedence Precedence { get; }

        public AlertTone Tone { get; }

        public int Number { get; }
    }

    /// <summary>
    /// Tablero de alertas críticas (0.0.53): banda superior con la alerta más grave sin acuse, cola de
    /// alertas abiertas (sin acuse primero, por precedencia y antigüedad), contadores, estadística de acuses
    /// y señales sonoras. Solo se reconstruye cuando cambian las alertas o el minuto. Las órdenes de acuse
    /// salen de aquí; el silencio del sonido es preferencia del puesto, no estado de la partida.
    /// </summary>
    public sealed class AlertBoardModel
    {
        /// <summary>Segundos reales entre recordatorios sonoros de una alerta Z sin acuse.</summary>
        public const float FlashReminderSeconds = 8f;

        private readonly List<AlertRow> _rows = new List<AlertRow>();
        private readonly Dictionary<string, Precedence> _bySector = new Dictionary<string, Precedence>();

        // 0.0.90: la cola se recompone cada minuto de simulación; orden, textos y prosignos se reutilizan y una cadena solo
        // se crea cuando su texto cambia.
        private readonly List<FrontAlert> _order = new List<FrontAlert>();
        private readonly StringBuilder _sb = new StringBuilder(256);
        private static readonly Comparison<FrontAlert> ByUrgency = (a, b) =>
        {
            if (a.Acknowledged != b.Acknowledged) return a.Acknowledged ? 1 : -1;
            if (a.Precedence != b.Precedence) return b.Precedence > a.Precedence ? 1 : -1; // 0.0.92: Enum.CompareTo encajonaba las dos
            return a.Number.CompareTo(b.Number);
        };

        private static readonly string[] Prosigns = BuildProsigns();
        private long _seenSignals = -1;
        private long _shapeNow = -1;
        private int _shapeCount = -1;
        private int _shapeAcks = -1;
        private int _shapeClosed = -1;
        private long _shapeSignals = -1;
        private bool _hasCue;
        private AlertCue _cue;

        public bool Visible { get; private set; }

        /// <summary>Alertas abiertas, sin acuse primero, por precedencia y antigüedad.</summary>
        public IReadOnlyList<AlertRow> Rows => _rows;

        public int Open { get; private set; }

        public int Pending { get; private set; }

        public bool BannerVisible { get; private set; }

        public string BannerText { get; private set; } = string.Empty;

        public Precedence BannerPrecedence { get; private set; }

        /// <summary>Alerta de la banda (la más grave sin acuse; 0 sin ninguna).</summary>
        public int BannerNumber { get; private set; }

        /// <summary>Hay alertas O o Z sin acuse: la banda parpadea.</summary>
        public bool BannerFlash { get; private set; }

        /// <summary>Hay alertas Z sin acuse: el recordatorio sonoro sigue.</summary>
        public bool FlashPending { get; private set; }

        public string HeaderText { get; private set; } = string.Empty;

        public string StatsText { get; private set; } = string.Empty;

        /// <summary>Ajuste PARPADEO DE ALERTAS desactivado (0.0.71): la banda queda fija en rojo en lugar de parpadear.</summary>
        public bool Steady { get; set; }

        /// <summary>La banda parpadea: alerta Z sin acuse y parpadeo permitido.</summary>
        public bool Blinking => BannerFlash && !Steady;

        /// <summary>Sonido silenciado por el puesto (las alertas siguen entrando).</summary>
        public bool Muted { get; set; }

        public string MuteText => Muted ? "SONIDO: SILENCIADO" : "SONIDO: ACTIVO";

        /// <summary>Se incrementa con cada reconstrucción.</summary>
        public int Revision { get; private set; }

        /// <summary>Precedencia más alta sin acuse sobre el sector (Routine si no hay).</summary>
        public Precedence PendingOn(string sectorId)
        {
            Precedence p;
            return sectorId != null && _bySector.TryGetValue(sectorId, out p) ? p : Precedence.Routine;
        }

        /// <summary>
        /// Toma la señal sonora nueva, si la hay. La primera lectura tras abrir la partida no suena (sería la de
        /// antes de guardar). Con el sonido silenciado la señal se consume sin sonar.
        /// </summary>
        public bool TryTakeCue(out AlertCue cue)
        {
            cue = _cue;
            if (!_hasCue) return false;
            _hasCue = false;
            return !Muted;
        }

        public void Refresh(GameManager game)
        {
            FrontAlertState state;
            if (game == null || !game.Context.Services.TryGet(out state) || !state.Active)
            {
                if (Visible) Clear();
                return;
            }

            Visible = true;
            if (_seenSignals < 0) _seenSignals = state.Signals;
            else if (state.Signals > _seenSignals)
            {
                _seenSignals = state.Signals;
                _cue = new AlertCue(state.Signals, state.SignalPrecedence, state.SignalTone, state.SignalNumber);
                _hasCue = true;
            }
            else if (state.Signals < _seenSignals)
            {
                _seenSignals = state.Signals; // partida cargada más atrás
            }

            if (_shapeNow == state.Now && _shapeCount == state.Alerts.Count && _shapeAcks == state.TotalAcknowledged && _shapeClosed == state.TotalClosed
                && _shapeSignals == state.Signals)
            {
                return;
            }

            _shapeNow = state.Now;
            _shapeCount = state.Alerts.Count;
            _shapeAcks = state.TotalAcknowledged;
            _shapeClosed = state.TotalClosed;
            _shapeSignals = state.Signals;
            Build(state);
            Revision++;
        }

        private void Clear()
        {
            Visible = false;
            _rows.Clear();
            _bySector.Clear();
            Open = Pending = 0;
            BannerVisible = BannerFlash = FlashPending = false;
            BannerText = HeaderText = StatsText = string.Empty;
            BannerNumber = 0;
            _seenSignals = -1;
            _shapeNow = -1;
            Revision++;
        }

        private void Build(FrontAlertState state)
        {
            long now = state.Now;
            while (_rows.Count < state.Alerts.Count) _rows.Add(new AlertRow());
            while (_rows.Count > state.Alerts.Count) _rows.RemoveAt(_rows.Count - 1);
            _bySector.Clear();
            List<FrontAlert> order = _order;
            order.Clear();
            for (int i = 0; i < state.Alerts.Count; i++) order.Add(state.Alerts[i]);
            order.Sort(ByUrgency);
            Open = order.Count;
            Pending = 0;
            FlashPending = false;
            BannerFlash = false;
            FrontAlert top = null;
            for (int i = 0; i < order.Count; i++)
            {
                FrontAlert a = order[i];
                AlertRow r = _rows[i];
                r.Number = a.Number;
                r.SectorId = a.Sector;
                r.Callsign = a.Front.Callsign;
                r.Kind = a.Kind;
                r.Title = a.Title;
                r.Detail = a.Detail;
                r.Precedence = a.Precedence;
                r.Prosign = ProsignOf(a.Precedence);
                r.Acknowledged = a.Acknowledged;
                Describe(r, a, now);
                if (a.Acknowledged) continue;
                Pending++;
                if (top == null) top = a;
                if (a.Precedence >= Precedence.Immediate) BannerFlash = true;
                if (a.Precedence == Precedence.Flash) FlashPending = true;
                Precedence p;
                if (!_bySector.TryGetValue(a.Sector, out p) || a.Precedence > p) _bySector[a.Sector] = a.Precedence;
            }

            BannerVisible = top != null;
            BannerNumber = top != null ? top.Number : 0;
            BannerPrecedence = top != null ? top.Precedence : Precedence.Routine;
            StringBuilder sb = _sb;
            if (top != null)
            {
                TextCompose.AppendInt(sb.Append("ALERTA ").Append(top.Precedence.ToLabel()).Append(' '), top.Number).Append(" · ").Append(top.Title).Append(" · ").Append(top.Detail);
                if (Pending > 1) TextCompose.AppendInt(sb.Append(" · "), Pending - 1).Append(" MÁS SIN ACUSE");
            }

            string banner = BannerText;
            TextCompose.Commit(sb, ref banner);
            BannerText = banner;
            if (Open == 0) sb.Append("SIN ALERTAS ABIERTAS");
            else
            {
                TextCompose.AppendInt(sb, Open).Append(Open == 1 ? " ALERTA ABIERTA" : " ALERTAS ABIERTAS");
                if (Pending > 0) TextCompose.AppendInt(sb.Append(" · "), Pending).Append(" SIN ACUSE");
                for (int p = (int)Precedence.Flash; p >= (int)Precedence.Priority; p--)
                {
                    int n = state.CountAt((Precedence)p);
                    if (n > 0) TextCompose.AppendInt(sb.Append(" · ").Append(ProsignOf((Precedence)p)).Append(' '), n);
                }
            }

            string header = HeaderText;
            TextCompose.Commit(sb, ref header);
            HeaderText = header;
            TextCompose.AppendInt(sb.Append("DESDE EL ENLACE: "), state.TotalRaised).Append(state.TotalRaised == 1 ? " ALERTA" : " ALERTAS");
            if (state.TotalEscalated > 0) TextCompose.AppendInt(sb.Append(" · "), state.TotalEscalated).Append(state.TotalEscalated == 1 ? " ELEVADA" : " ELEVADAS").Append(" SIN ACUSE");
            if (state.TotalAcknowledged > 0)
            {
                TextCompose.AppendMinutes(sb.Append(" · ACUSE MEDIO "), (long)Math.Round(state.MeanAck));
                TextCompose.AppendMinutes(sb.Append(" · PEOR "), state.WorstAck);
            }

            if (state.TotalClosed > 0) TextCompose.AppendInt(sb.Append(" · "), state.TotalClosed).Append(state.TotalClosed == 1 ? " CERRADA" : " CERRADAS");
            string stats = StatsText;
            TextCompose.Commit(sb, ref stats);
            StatsText = stats;
        }

        private static string[] BuildProsigns()
        {
            var all = new string[(int)Precedence.Flash + 1];
            for (int i = 0; i < all.Length; i++) all[i] = FrontAlertState.Prosign((Precedence)i);
            return all;
        }

        private static string ProsignOf(Precedence p) => (int)p >= 0 && (int)p < Prosigns.Length ? Prosigns[(int)p] : FrontAlertState.Prosign(p);

        /// <summary>
        /// La edad de la alerta ("HACE 12 MIN", "ACUSADA A LOS 3 MIN") y lo que sigue ("ELEVA A Z EN 18 MIN", "REPITE EN 6
        /// MIN", "REMITE EN 9 MIN" o nada) en este minuto, para que la fila los escriba cuando se lean (0.0.92).
        /// </summary>
        private static void Describe(AlertRow r, FrontAlert a, long now)
        {
            long age = a.Acknowledged ? a.AcknowledgedAt - a.LastCall : now - a.LastCall;
            if (a.EaseSince >= 0)
            {
                r.Describe(a.Acknowledged, age, AlertNext.Remits, Math.Max(0, a.Rule.HoldMinutes - (now - a.EaseSince)), null);
                return;
            }

            if (a.Acknowledged)
            {
                r.Describe(true, age, AlertNext.None, 0, null);
                return;
            }

            if (a.Rule.EscalateMinutes > 0 && a.Precedence < Precedence.Flash)
            {
                r.Describe(false, age, AlertNext.Escalates, Math.Max(0, a.Rule.EscalateMinutes - (now - a.PrecedenceSince)), ProsignOf(a.Precedence + 1));
                return;
            }

            long due = FrontAlertState.RepeatDue(a);
            r.Describe(false, age, due >= 0 ? AlertNext.Repeats : AlertNext.None, due >= 0 ? Math.Max(0, due - now) : 0, null);
        }

        /// <summary>Acuse de recibo de una alerta.</summary>
        public static AcknowledgeAlertCommand Acknowledge(GameManager game, int number)
        {
            if (game == null || game.State != GameState.Running || number <= 0) return null;
            var cmd = new AcknowledgeAlertCommand(number);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Acuse de recibo de todas las alertas sin acuse.</summary>
        public static AcknowledgeAlertCommand AcknowledgeAll(GameManager game)
        {
            if (game == null || game.State != GameState.Running) return null;
            var cmd = new AcknowledgeAlertCommand(0);
            game.Enqueue(cmd);
            return cmd;
        }
    }
}
