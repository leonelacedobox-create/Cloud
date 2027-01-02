using System;
using System.Collections.Generic;
using Retaguardia.Core;
using Retaguardia.Core.Text;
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
        private readonly TextComposer _text = new TextComposer(256);

        public bool Visible { get; private set; }

        /// <summary>Veces que el panel ha recompuesto sus textos (0.0.95): la cadena que dice lo mismo ya no lo delata.</summary>
        public int Compositions { get; private set; }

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
            // Puerta de refresco (0.0.95): el gabinete cambia en el minuto o por una orden, y lee los costes en Base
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
            Compositions++;

            // Cada texto se compone en el búfer y conserva su cadena si dice lo mismo (0.0.95).
            TextComposer t = _text;
            int active = s.ActiveCount, slots = s.Slots;
            double cool = s.CooldownFactor;
            t.Begin().Add("GABINETE DEL MANDO · PLAZAS ").Add(active).Add(" DE ").Add(slots).Add(" EN USO");
            if (Math.Abs(cool - 1) > 1e-9)
            {
                t.Add(" · ENFRIAMIENTO ×");
                int at = t.Length;
                t.Add(cool, "0.00").Replace(at, '.', ',');
            }

            HeaderText = t.Text(HeaderText);
            t.Begin();
            int on = 0, after = 0;
            for (int i = 0; i < s.Orders.Count; i++)
            {
                ExecutiveOrder o = s.Orders[i];
                if (o.Active) ExecutiveState.AddWhen(t.Add(on++ == 0 ? "EN VIGOR: " : ", ").Add(o.Abbr).Add(" HASTA "), o.Until);
            }

            if (on == 0) t.Add("SIN ÓRDENES EN VIGOR");
            for (int i = 0; i < s.Orders.Count; i++)
            {
                ExecutiveOrder o = s.Orders[i];
                if (o.InAftermath) ExecutiveState.AddWhen(t.Add(after++ == 0 ? " · SECUELAS: " : ", ").Add(o.Abbr).Add(" HASTA "), o.AfterUntil);
            }

            ActiveText = t.Text(ActiveText);
            TotalsText = t.Begin().Add("CURSADAS ").Add(s.TotalIssued).Add(" · CUMPLIDAS ").Add(s.TotalExpired).Add(" · REVOCADAS ").Add(s.TotalRevoked).Add(" · CADUCADAS ")
                .Add(s.TotalLapsed).Text(TotalsText);
            while (_rows.Count < s.Orders.Count) _rows.Add(new ExecutiveOrderRow());
            while (_rows.Count > s.Orders.Count) _rows.RemoveAt(_rows.Count - 1);
            for (int i = 0; i < s.Orders.Count; i++) Fill(s, s.Orders[i], _rows[i], now, t);

            // El diario mete lo nuevo arriba: de abajo arriba, la línea de una fila estaba antes en esa fila o en una de encima,
            // que todavía no se ha reescrito, y si dice lo mismo conserva su cadena.
            int n = Math.Min(MaxJournalRows, s.Journal.Count);
            while (_journal.Count < n) _journal.Add(string.Empty);
            if (_journal.Count > n) _journal.RemoveRange(n, _journal.Count - n);
            for (int i = n - 1; i >= 0; i--)
            {
                ExecutiveEntry e = s.Journal[i];
                ExecutiveState.AddWhen(t.Begin(), e.Minute).Add(" · ").Add(e.Text);
                string line = null;
                for (int j = i; j >= 0 && line == null; j--)
                {
                    if (t.Matches(_journal[j])) line = _journal[j];
                }

                _journal[i] = line ?? t.ToString();
            }
        }

        private static void Fill(ExecutiveState s, ExecutiveOrder o, ExecutiveOrderRow r, long now, TextComposer t)
        {
            ExecutiveOrderDefinition d = o.Definition;
            r.Id = o.Id;
            r.Abbr = o.Abbr;
            r.Name = o.Name;
            r.BranchText = Branch(d.Branch);
            r.Status = s.StatusOf(o);
            r.LegendText = d.Legend;
            r.AfterText = d.Aftermath > 0 ? ExecutiveState.AddSpan(t.Begin().Add("SECUELA AL CESAR: ").Add(d.AfterLegend).Add(" DURANTE "), d.Aftermath).Text(r.AfterText) : string.Empty;
            ExecutiveState.AddSpan(ExecutiveState.AddSpan(t.Begin().Add("VIGENCIA "), d.Duration).Add(" · ENFRIAMIENTO "), s.CooldownMinutes(o));
            if (d.Cost.IsEmpty) t.Add(" · SIN COSTE");
            else s.AddDescribe(t.Add(" · COSTE "), d.Cost);
            if (!d.Upkeep.IsEmpty) s.AddDescribe(t.Add(" · MANTENIMIENTO "), d.Upkeep).Add(" POR HORA");
            if (d.Group.Length > 0) t.Add(" · EXCLUYENTE EN SU GRUPO");
            if (o.Issued > 0) t.Add(" · CURSADA ").Add(o.Issued).Add(o.Issued == 1 ? " VEZ" : " VECES");
            r.TermsText = t.Text(r.TermsText);
            r.Description = d.Description;
            ExecutiveResult can = s.CanIssue(o, t.Begin());
            r.CanIssue = can == ExecutiveResult.Ok;
            r.CanRevoke = o.Active;
            r.Reason = r.CanIssue ? string.Empty : t.Text(r.Reason);
            r.ActionLabel = o.Active ? "REVOCAR" : "CURSAR";
            switch (r.Status)
            {
                case ExecutiveStatus.Active:
                    ExecutiveState.AddSpan(ExecutiveState.AddWhen(t.Begin().Add("EN VIGOR HASTA "), o.Until).Add(" · QUEDAN "), o.Until - now);
                    if (o.NextUpkeep >= 0) ExecutiveState.AddWhen(t.Add(" · PRÓXIMO MANTENIMIENTO "), o.NextUpkeep);
                    r.StatusText = t.Text(r.StatusText);
                    r.Fill = d.Duration > 0 ? Math.Max(0, Math.Min(1, (o.Until - now) / (double)d.Duration)) : 0;
                    break;
                case ExecutiveStatus.Aftermath:
                case ExecutiveStatus.Cooldown:
                    t.Begin();
                    if (r.Status == ExecutiveStatus.Aftermath) ExecutiveState.AddWhen(t.Add("SECUELA HASTA "), o.AfterUntil).Add(" · ");
                    if (o.Ended) t.Add(Ended(o.LastEnd)).Add(" · ");
                    r.StatusText = ExecutiveState.AddWhen(t.Add("DISPONIBLE "), o.ReadyAt).Text(r.StatusText);
                    long span = Math.Max(1, o.ReadyAt - o.Until);
                    r.Fill = Math.Max(0, Math.Min(1, (now - o.Until) / (double)span));
                    break;
                case ExecutiveStatus.Ready:
                    r.StatusText = r.CanIssue ? "DISPONIBLE" : t.Begin().Add("DISPONIBLE · ").Add(r.Reason).Text(r.StatusText);
                    r.Fill = 1;
                    break;
                default:
                    r.StatusText = t.Begin().Add("SIN AUTORIZACIÓN DEL ALTO MANDO: ").Add(s.UnlockName(d.Unlock)).Text(r.StatusText);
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
