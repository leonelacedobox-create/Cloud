using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Data.Definitions;
using Retaguardia.Progression.Executive;
using Retaguardia.Progression.Unlocks;

namespace Retaguardia.Presentation
{
    /// <summary>Una orden ejecutiva del Gabinete del Mando para la pestaña MANDO (0.0.65).</summary>
    public sealed class ExecutiveOrderRow
    {
        public string Id { get; internal set; } = string.Empty;

        public string Abbr { get; internal set; } = string.Empty;

        public string Name { get; internal set; } = string.Empty;

        /// <summary>"INDUSTRIA", "LOGÍSTICA", "FRENTE", "PERSONAL", "ESTADO MAYOR".</summary>
        public string BranchText { get; internal set; } = string.Empty;

        public ExecutiveStatus Status { get; internal set; }

        /// <summary>"EN VIGOR HASTA D+1 16:00 · QUEDAN 5 H 20 MIN" · "SECUELA HASTA …" · "EN ENFRIAMIENTO HASTA …" · "DISPONIBLE".</summary>
        public string StatusText { get; internal set; } = string.Empty;

        /// <summary>Medidas en vigor mientras rige la orden.</summary>
        public string LegendText { get; internal set; } = string.Empty;

        /// <summary>"SECUELA AL CESAR: MORAL DE RETAGUARDIA −4 DURANTE 12 H" o vacío.</summary>
        public string AfterText { get; internal set; } = string.Empty;

        /// <summary>"VIGENCIA 8 H · ENFRIAMIENTO 24 H · COSTE 30 U RACIONES · MANTENIMIENTO 8 L COMBUSTIBLE/H".</summary>
        public string TermsText { get; internal set; } = string.Empty;

        /// <summary>En vigor: vigencia que queda; en enfriamiento: parte cumplida del enfriamiento.</summary>
        public double Fill { get; internal set; }

        public bool CanIssue { get; internal set; }

        public bool CanRevoke { get; internal set; }

        /// <summary>Motivo por el que no se puede cursar (vacío si se puede).</summary>
        public string Reason { get; internal set; } = string.Empty;

        /// <summary>"CURSAR" o "REVOCAR".</summary>
        public string ActionLabel { get; internal set; } = string.Empty;

        public string Description { get; internal set; } = string.Empty;
    }

    /// <summary>
    /// Modelo del GABINETE DEL MANDO en la pestaña MANDO (0.0.65): plazas en uso, órdenes en vigor, cada orden con su
    /// situación, sus medidas, su secuela, sus condiciones y si se puede cursar o revocar, y el diario del gabinete. Solo
    /// lee; las órdenes del mando se encolan con <see cref="Order"/>.
    /// </summary>
    public sealed class ExecutiveModel
    {
        public const int MaxJournalRows = 8;

        private readonly List<ExecutiveOrderRow> _rows = new List<ExecutiveOrderRow>();
        private readonly List<string> _journal = new List<string>();
        private readonly RefreshGate _gate = new RefreshGate();

        public bool Visible { get; private set; }

        /// <summary>"GABINETE DEL MANDO · PLAZAS 1 DE 2 EN USO · ENFRIAMIENTO ×0,90".</summary>
        public string HeaderText { get; private set; } = string.Empty;

        /// <summary>"EN VIGOR: JIL HASTA D+1 16:00 · SECUELAS: AMP" o "SIN ÓRDENES EN VIGOR".</summary>
        public string ActiveText { get; private set; } = string.Empty;

        /// <summary>"CURSADAS 4 · CUMPLIDAS 2 · REVOCADAS 1 · CADUCADAS 0".</summary>
        public string TotalsText { get; private set; } = string.Empty;

        /// <summary>Resultado de la última orden del mando (lo fija la vista).</summary>
        public string Feedback { get; set; } = string.Empty;

        public IReadOnlyList<ExecutiveOrderRow> Rows => _rows;

        public IReadOnlyList<string> Journal => _journal;

        public ExecutiveOrderRow Find(string id)
        {
            for (int i = 0; i < _rows.Count; i++) if (string.Equals(_rows[i].Id, id, StringComparison.Ordinal)) return _rows[i];
            return null;
        }

        public void Refresh(GameManager game)
        {
            ExecutiveState s;
            if (game == null || !game.Context.Services.TryGet(out s) || !s.Configured)
            {
                Visible = false;
                _rows.Clear();
                _journal.Clear();
                _gate.Reset();
                return;
            }

            Visible = true;
            long now = Math.Max(0, s.Now);
            // Puerta de refresco (0.0.86): el gabinete cambia en el minuto o por una orden, y lee los costes en Base
            // Central, que cuentan por los artículos que lee, y las autorizaciones de cada orden.
            UnlockState granted;
            _gate.Begin(game);
            _gate.Add(s.Revision);
            _gate.Add(now);
            _gate.Add(s.Orders.Count);
            _gate.Add(game.Context.Services.TryGet(out granted) ? granted.GrantedCount : -1);
            _gate.Watch(s.Economy.Base);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            int active = s.ActiveCount, slots = s.Slots;
            double cool = s.CooldownFactor;
            HeaderText = "GABINETE DEL MANDO · PLAZAS " + active + " DE " + slots + " EN USO"
                         + (Math.Abs(cool - 1) > 1e-9 ? " · ENFRIAMIENTO ×" + cool.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') : string.Empty);
            var on = new StringBuilder();
            var after = new StringBuilder();
            for (int i = 0; i < s.Orders.Count; i++)
            {
                ExecutiveOrder o = s.Orders[i];
                if (o.Active) on.Append(on.Length == 0 ? string.Empty : ", ").Append(o.Abbr).Append(" HASTA ").Append(ExecutiveState.When(o.Until));
                if (o.InAftermath) after.Append(after.Length == 0 ? string.Empty : ", ").Append(o.Abbr).Append(" HASTA ").Append(ExecutiveState.When(o.AfterUntil));
            }

            ActiveText = (on.Length > 0 ? "EN VIGOR: " + on : "SIN ÓRDENES EN VIGOR") + (after.Length > 0 ? " · SECUELAS: " + after : string.Empty);
            TotalsText = "CURSADAS " + s.TotalIssued + " · CUMPLIDAS " + s.TotalExpired + " · REVOCADAS " + s.TotalRevoked + " · CADUCADAS " + s.TotalLapsed;
            while (_rows.Count < s.Orders.Count) _rows.Add(new ExecutiveOrderRow());
            while (_rows.Count > s.Orders.Count) _rows.RemoveAt(_rows.Count - 1);
            for (int i = 0; i < s.Orders.Count; i++) Fill(s, s.Orders[i], _rows[i], now);
            _journal.Clear();
            for (int i = 0; i < s.Journal.Count && _journal.Count < MaxJournalRows; i++)
            {
                ExecutiveEntry e = s.Journal[i];
                _journal.Add(ExecutiveState.When(e.Minute) + " · " + e.Text);
            }
        }

        private static void Fill(ExecutiveState s, ExecutiveOrder o, ExecutiveOrderRow r, long now)
        {
            ExecutiveOrderDefinition d = o.Definition;
            r.Id = o.Id;
            r.Abbr = o.Abbr;
            r.Name = o.Name;
            r.BranchText = Branch(d.Branch);
            r.Status = s.StatusOf(o);
            r.LegendText = d.Legend;
            r.AfterText = d.Aftermath > 0 ? "SECUELA AL CESAR: " + d.AfterLegend + " DURANTE " + ExecutiveState.Span(d.Aftermath) : string.Empty;
            r.TermsText = "VIGENCIA " + ExecutiveState.Span(d.Duration) + " · ENFRIAMIENTO " + ExecutiveState.Span(s.CooldownMinutes(o))
                          + (d.Cost.IsEmpty ? " · SIN COSTE" : " · COSTE " + s.Describe(d.Cost)) + (d.Upkeep.IsEmpty ? string.Empty : " · MANTENIMIENTO " + s.Describe(d.Upkeep) + " POR HORA")
                          + (d.Group.Length > 0 ? " · EXCLUYENTE EN SU GRUPO" : string.Empty)
                          + (o.Issued > 0 ? " · CURSADA " + o.Issued + (o.Issued == 1 ? " VEZ" : " VECES") : string.Empty);
            r.Description = d.Description;
            string reason;
            ExecutiveResult can = s.CanIssue(o, out reason);
            r.CanIssue = can == ExecutiveResult.Ok;
            r.CanRevoke = o.Active;
            r.Reason = r.CanIssue ? string.Empty : reason;
            r.ActionLabel = o.Active ? "REVOCAR" : "CURSAR";
            switch (r.Status)
            {
                case ExecutiveStatus.Active:
                    r.StatusText = "EN VIGOR HASTA " + ExecutiveState.When(o.Until) + " · QUEDAN " + ExecutiveState.Span(o.Until - now)
                                   + (o.NextUpkeep >= 0 ? " · PRÓXIMO MANTENIMIENTO " + ExecutiveState.When(o.NextUpkeep) : string.Empty);
                    r.Fill = d.Duration > 0 ? Math.Max(0, Math.Min(1, (o.Until - now) / (double)d.Duration)) : 0;
                    break;
                case ExecutiveStatus.Aftermath:
                case ExecutiveStatus.Cooldown:
                    r.StatusText = (r.Status == ExecutiveStatus.Aftermath ? "SECUELA HASTA " + ExecutiveState.When(o.AfterUntil) + " · " : string.Empty)
                                   + (o.Ended ? Ended(o.LastEnd) + " · " : string.Empty) + "DISPONIBLE " + ExecutiveState.When(o.ReadyAt);
                    long span = Math.Max(1, o.ReadyAt - o.Until);
                    r.Fill = Math.Max(0, Math.Min(1, (now - o.Until) / (double)span));
                    break;
                case ExecutiveStatus.Ready:
                    r.StatusText = r.CanIssue ? "DISPONIBLE" : "DISPONIBLE · " + reason;
                    r.Fill = 1;
                    break;
                default:
                    r.StatusText = "SIN AUTORIZACIÓN DEL ALTO MANDO: " + s.UnlockName(d.Unlock);
                    r.Fill = 0;
                    break;
            }
        }

        private static string Ended(ExecutiveEnd e)
        {
            switch (e)
            {
                case ExecutiveEnd.Revoked: return "REVOCADA";
                case ExecutiveEnd.Lapsed: return "CADUCADA";
                default: return "CUMPLIDA";
            }
        }

        public static string Branch(ExecutiveBranch b)
        {
            switch (b)
            {
                case ExecutiveBranch.Industry: return "INDUSTRIA";
                case ExecutiveBranch.Logistics: return "LOGÍSTICA";
                case ExecutiveBranch.Front: return "FRENTE";
                case ExecutiveBranch.Personnel: return "PERSONAL";
                default: return "ESTADO MAYOR";
            }
        }

        /// <summary>Encola la orden del mando: cursar si no está en vigor, revocar si lo está.</summary>
        public static ExecutiveOrderCommand Order(GameManager game, ExecutiveOrderRow row)
        {
            if (game == null || row == null) return null;
            var c = new ExecutiveOrderCommand(row.Id, row.CanRevoke ? ExecutiveAction.Revoke : ExecutiveAction.Issue);
            game.Enqueue(c);
            return c;
        }
    }
}
