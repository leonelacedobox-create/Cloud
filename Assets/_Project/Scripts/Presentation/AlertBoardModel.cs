using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Combat.Alerts;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Presentation
{
    /// <summary>Fila de la cola de alertas: una alerta abierta.</summary>
    public sealed class AlertRow
    {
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
        public string AgeText { get; internal set; }

        /// <summary>"ELEVA A Z EN 18 MIN", "REPITE EN 6 MIN", "REMITE EN 9 MIN" o vacío.</summary>
        public string NextText { get; internal set; }

        /// <summary>Línea compuesta de la cola.</summary>
        public string Text { get; internal set; }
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

        /// <summary>Sonido silenciado por el puesto (las alertas siguen entrando).</summary>
        /// <summary>Ajuste PARPADEO DE ALERTAS desactivado (0.0.71): la banda queda fija en rojo en lugar de parpadear.</summary>
        public bool Steady { get; set; }

        /// <summary>La banda parpadea: alerta Z sin acuse y parpadeo permitido.</summary>
        public bool Blinking => BannerFlash && !Steady;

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
            var order = new List<FrontAlert>(state.Alerts);
            order.Sort((a, b) =>
            {
                if (a.Acknowledged != b.Acknowledged) return a.Acknowledged ? 1 : -1;
                if (a.Precedence != b.Precedence) return b.Precedence.CompareTo(a.Precedence);
                return a.Number.CompareTo(b.Number);
            });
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
                r.Prosign = FrontAlertState.Prosign(a.Precedence);
                r.Acknowledged = a.Acknowledged;
                r.AgeText = a.Acknowledged
                    ? "ACUSADA A LOS " + FrontAlertState.Minutes(a.AcknowledgedAt - a.LastCall)
                    : "HACE " + FrontAlertState.Minutes(now - a.LastCall);
                r.NextText = NextText(a, now);
                r.Text = r.Prosign + " " + a.Number + " · " + a.Title + " · " + a.Detail + " · " + r.AgeText + (r.NextText.Length > 0 ? " · " + r.NextText : string.Empty);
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
            BannerText = top != null
                ? "ALERTA " + top.Precedence.ToLabel() + " " + top.Number + " · " + top.Title + " · " + top.Detail + (Pending > 1 ? " · " + (Pending - 1) + " MÁS SIN ACUSE" : string.Empty)
                : string.Empty;

            var sb = new StringBuilder();
            if (Open == 0) sb.Append("SIN ALERTAS ABIERTAS");
            else
            {
                sb.Append(Open).Append(Open == 1 ? " ALERTA ABIERTA" : " ALERTAS ABIERTAS");
                if (Pending > 0) sb.Append(" · ").Append(Pending).Append(" SIN ACUSE");
                for (int p = (int)Precedence.Flash; p >= (int)Precedence.Priority; p--)
                {
                    int n = state.CountAt((Precedence)p);
                    if (n > 0) sb.Append(" · ").Append(FrontAlertState.Prosign((Precedence)p)).Append(' ').Append(n);
                }
            }

            HeaderText = sb.ToString();
            sb.Clear();
            sb.Append("DESDE EL ENLACE: ").Append(state.TotalRaised).Append(state.TotalRaised == 1 ? " ALERTA" : " ALERTAS");
            if (state.TotalEscalated > 0) sb.Append(" · ").Append(state.TotalEscalated).Append(state.TotalEscalated == 1 ? " ELEVADA" : " ELEVADAS").Append(" SIN ACUSE");
            if (state.TotalAcknowledged > 0)
            {
                sb.Append(" · ACUSE MEDIO ").Append(FrontAlertState.Minutes((long)Math.Round(state.MeanAck))).Append(" · PEOR ").Append(FrontAlertState.Minutes(state.WorstAck));
            }

            if (state.TotalClosed > 0) sb.Append(" · ").Append(state.TotalClosed).Append(state.TotalClosed == 1 ? " CERRADA" : " CERRADAS");
            StatsText = sb.ToString();
        }

        private static string NextText(FrontAlert a, long now)
        {
            if (a.EaseSince >= 0)
            {
                long left = Math.Max(0, a.Rule.HoldMinutes - (now - a.EaseSince));
                return "REMITE EN " + FrontAlertState.Minutes(left);
            }

            if (a.Acknowledged) return string.Empty;
            if (a.Rule.EscalateMinutes > 0 && a.Precedence < Precedence.Flash)
            {
                long left = Math.Max(0, a.Rule.EscalateMinutes - (now - a.PrecedenceSince));
                return "ELEVA A " + FrontAlertState.Prosign(a.Precedence + 1) + " EN " + FrontAlertState.Minutes(left);
            }

            long due = FrontAlertState.RepeatDue(a);
            if (due >= 0) return "REPITE EN " + FrontAlertState.Minutes(Math.Max(0, due - now));

            return string.Empty;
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

    /// <summary>
    /// Síntesis de las señales de alerta (0.0.53): pulsos secos de tono fijo, sin recursos de audio. Una
    /// onda senoidal con un 25 % de tercer armónico (timbre de zumbador de radio) y rampas de 4 ms para que
    /// no chasquee. P: un pulso de 880 Hz; O: dos de 988 Hz; Z: tres de 1319 Hz, más cortos.
    /// </summary>
    public static class AlertToneSynth
    {
        public const int DefaultSampleRate = 22050;
        public const float Amplitude = 0.32f;

        public static int Pulses(AlertTone tone) => tone == AlertTone.Triple ? 3 : tone == AlertTone.Double ? 2 : 1;

        public static double Frequency(AlertTone tone) => tone == AlertTone.Triple ? 1318.5 : tone == AlertTone.Double ? 987.8 : 880.0;

        public static double PulseSeconds(AlertTone tone) => tone == AlertTone.Triple ? 0.09 : 0.13;

        public static double GapSeconds(AlertTone tone) => tone == AlertTone.Triple ? 0.06 : 0.08;

        public static float[] Render(AlertTone tone, int sampleRate = DefaultSampleRate)
        {
            if (sampleRate < 8000) sampleRate = 8000;
            int pulses = Pulses(tone);
            int pulse = (int)Math.Round(PulseSeconds(tone) * sampleRate);
            int gap = (int)Math.Round(GapSeconds(tone) * sampleRate);
            int ramp = Math.Max(1, (int)Math.Round(0.004 * sampleRate));
            var data = new float[pulses * pulse + (pulses - 1) * gap + gap];
            double w = 2 * Math.PI * Frequency(tone) / sampleRate;
            int at = 0;
            for (int p = 0; p < pulses; p++)
            {
                for (int i = 0; i < pulse; i++)
                {
                    double env = Math.Min(1.0, Math.Min((i + 1.0) / ramp, (double)(pulse - i - 1) / ramp));
                    if (env < 0) env = 0;
                    double v = Math.Sin(w * i) + 0.25 * Math.Sin(3 * w * i);
                    data[at + i] = (float)(Amplitude * env * v / 1.25);
                }

                at += pulse + gap;
            }

            return data;
        }
    }
}
