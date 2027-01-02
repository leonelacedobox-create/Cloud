using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Progression.Incidents;

namespace Retaguardia.Presentation
{
    /// <summary>Opción de un incidente abierto, con su coste, su riesgo y si Base Central la cubre (0.0.66).</summary>
    public sealed class IncidentOptionRow
    {
        public int Index { get; internal set; }

        /// <summary>"1) EXTINCIÓN CON LA BRIGADA DE LA BASE".</summary>
        public string Label { get; internal set; } = string.Empty;

        /// <summary>Rótulo sin número ("EXTINCIÓN CON LA BRIGADA DE LA BASE").</summary>
        public string Text { get; internal set; } = string.Empty;

        /// <summary>"COSTE 2 U DE PIEZAS · ÉXITO 80 %" · "SIN COSTE · SIN ORDEN AL VENCER EL PLAZO".</summary>
        public string TermsText { get; internal set; } = string.Empty;

        /// <summary>Consecuencias previstas en éxito (y en fracaso si tiene riesgo).</summary>
        public string OutcomeText { get; internal set; } = string.Empty;

        public bool IsDefault { get; internal set; }

        public bool Risky { get; internal set; }

        public bool CanChoose { get; internal set; }

        /// <summary>Motivo por el que no se puede ordenar (vacío si se puede).</summary>
        public string Reason { get; internal set; } = string.Empty;
    }

    /// <summary>Incidente abierto para la pestaña MANDO (0.0.66).</summary>
    public sealed class IncidentRow
    {
        private readonly List<IncidentOptionRow> _options = new List<IncidentOptionRow>();

        public int Serial { get; internal set; }

        /// <summary>"SUB-4".</summary>
        public string Code { get; internal set; } = string.Empty;

        public string Name { get; internal set; } = string.Empty;

        /// <summary>"INDUSTRIA", "LOGÍSTICA", "FRENTE", "PERSONAL".</summary>
        public string BranchText { get; internal set; } = string.Empty;

        /// <summary>Parte del puesto que dio el aviso.</summary>
        public string Report { get; internal set; } = string.Empty;

        /// <summary>"ABIERTO D+1 14:00 · PLAZO D+1 15:30 · QUEDAN 1 H 10 MIN".</summary>
        public string DeadlineText { get; internal set; } = string.Empty;

        /// <summary>Parte del plazo que queda (1 al abrirse, 0 al vencer).</summary>
        public double Fill { get; internal set; }

        /// <summary>Quedan 30 minutos o menos de plazo.</summary>
        public bool Urgent { get; internal set; }

        public IReadOnlyList<IncidentOptionRow> Options => _options;

        internal List<IncidentOptionRow> OptionList => _options;
    }

    /// <summary>
    /// Modelo del CENTRO DE OPERACIONES TÁCTICAS en la pestaña MANDO (0.0.66): incidentes abiertos con su parte, su plazo
    /// y sus opciones (coste, riesgo, consecuencias y si Base Central las cubre), efectos de incidentes en vigor, totales y
    /// diario. Solo lee; las órdenes del mando se encolan con <see cref="Order"/>.
    /// </summary>
    public sealed class IncidentModel
    {
        public const int MaxJournalRows = 6;

        private readonly List<IncidentRow> _rows = new List<IncidentRow>();
        private readonly List<string> _effects = new List<string>();
        private readonly List<string> _journal = new List<string>();
        private readonly RefreshGate _gate = new RefreshGate();

        // 0.0.93: los textos se componen aquí y se conserva la cadena que dice lo mismo.
        private readonly TextComposer _text = new TextComposer(256);

        public bool Visible { get; private set; }

        /// <summary>"CENTRO DE OPERACIONES TÁCTICAS · 1 INCIDENTE ABIERTO" · "… · SIN INCIDENTES ABIERTOS".</summary>
        public string HeaderText { get; private set; } = string.Empty;

        /// <summary>"SIN INCIDENTES HASTA D+0 18:00" · "MEDIA DE 14 H ENTRE INCIDENTES · ÚLTIMO D+1 09:00".</summary>
        public string CadenceText { get; private set; } = string.Empty;

        /// <summary>"ABIERTOS 6 · POR ORDEN DEL MANDO 4 · SIN ORDEN 2 · FRACASOS 1 · A ENFERMERÍA 3".</summary>
        public string TotalsText { get; private set; } = string.Empty;

        /// <summary>Resultado de la última orden del mando (lo fija la vista).</summary>
        public string Feedback { get; set; } = string.Empty;

        /// <summary>Hay un incidente con 30 minutos o menos de plazo.</summary>
        public bool Urgent { get; private set; }

        public IReadOnlyList<IncidentRow> Rows => _rows;

        /// <summary>"SUB-4 · CADENCIA DE LAS LÍNEAS −20 % · HASTA D+1 20:00".</summary>
        public IReadOnlyList<string> Effects => _effects;

        public IReadOnlyList<string> Journal => _journal;

        public IncidentRow Find(int serial)
        {
            for (int i = 0; i < _rows.Count; i++) if (_rows[i].Serial == serial) return _rows[i];
            return null;
        }

        public void Refresh(GameManager game)
        {
            IncidentState s;
            if (game == null || !game.Context.Services.TryGet(out s) || !s.Configured)
            {
                Visible = false;
                _rows.Clear();
                _effects.Clear();
                _journal.Clear();
                _gate.Reset();
                return;
            }

            Visible = true;
            long now = Math.Max(0, s.Now);
            // Puerta de refresco (0.0.93): los incidentes cambian en el minuto o por una orden, y leen los costes en
            // Base Central, que cuentan por los artículos que leen.
            _gate.Begin(game);
            _gate.Add(s.Revision);
            _gate.Add(now);
            _gate.Watch(s.Economy.Base);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            TextComposer t = _text;
            int open = s.Open.Count;
            t.Begin().Add(IncidentState.Callsign).Add(" · ");
            HeaderText = (open == 0 ? t.Add("SIN INCIDENTES ABIERTOS") : t.Add(open).Add(open == 1 ? " INCIDENTE ABIERTO" : " INCIDENTES ABIERTOS")).Text(HeaderText);
            IncidentDefinition b = s.Board;
            if (s.Suspended) CadenceText = "INCIDENTES ALEATORIOS SUSPENDIDOS POR LA CONFIGURACIÓN DE LA CAMPAÑA";
            else if (!s.Started) CadenceText = "SIN DATOS DE CADENCIA";
            else if (now < s.QuietUntil)
            {
                AddHours(IncidentState.AddWhen(t.Begin().Add("SIN INCIDENTES HASTA "), s.QuietUntil).Add(" · MEDIA DE "), b.Mean).Add(" ENTRE INCIDENTES");
                CadenceText = t.Text(CadenceText);
            }
            else
            {
                AddHours(t.Begin().Add("MEDIA DE "), b.Mean).Add(" ENTRE INCIDENTES · SEPARACIÓN MÍNIMA ").Add(b.Gap).Add(" H · HASTA ").Add(b.MaxOpen).Add(" ABIERTOS");
                if (s.LastOpened >= 0) IncidentState.AddWhen(t.Add(" · ÚLTIMO "), s.LastOpened);
                CadenceText = t.Text(CadenceText);
            }

            TotalsText = t.Begin().Add("ABIERTOS ").Add(s.TotalOpened).Add(" · POR ORDEN DEL MANDO ").Add(s.TotalOrdered).Add(" · SIN ORDEN ").Add(s.TotalDefaulted)
                .Add(" · FRACASOS ").Add(s.TotalFailed).Add(" · A ENFERMERÍA ").Add(s.TotalInjured).Text(TotalsText);
            Urgent = false;
            while (_rows.Count < open) _rows.Add(new IncidentRow());
            while (_rows.Count > open) _rows.RemoveAt(_rows.Count - 1);
            for (int i = 0; i < open; i++)
            {
                Fill(s, s.Open[i], _rows[i], now, t);
                Urgent |= _rows[i].Urgent;
            }

            // Los efectos entran al final y salen de cualquier sitio: de arriba abajo, la línea de una fila estaba antes en esa
            // fila o en una de debajo, que todavía no se ha reescrito, y si dice lo mismo conserva su cadena.
            int had = _effects.Count;
            while (_effects.Count < s.Effects.Count) _effects.Add(string.Empty);
            for (int i = 0; i < s.Effects.Count; i++)
            {
                IncidentEffect e = s.Effects[i];
                IncidentState.AddWhen(IncidentState.AddCode(t.Begin(), e.Definition, e.Serial).Add(" · ").Add(e.Outcome.Legend).Add(" · HASTA "), e.Until);
                string line = null;
                for (int j = i; j < had && line == null; j++)
                {
                    if (t.Matches(_effects[j])) line = _effects[j];
                }

                _effects[i] = line ?? t.ToString();
            }

            if (_effects.Count > s.Effects.Count) _effects.RemoveRange(s.Effects.Count, _effects.Count - s.Effects.Count);

            // El diario mete lo nuevo arriba: de abajo arriba, la línea de una fila estaba antes en esa fila o en una de encima,
            // que todavía no se ha reescrito, y si dice lo mismo conserva su cadena.
            int n = Math.Min(MaxJournalRows, s.Journal.Count);
            while (_journal.Count < n) _journal.Add(string.Empty);
            if (_journal.Count > n) _journal.RemoveRange(n, _journal.Count - n);
            for (int i = n - 1; i >= 0; i--)
            {
                IncidentEntry e = s.Journal[i];
                IncidentState.AddWhen(t.Begin(), e.Minute).Add(" · ").Add(e.Text);
                string line = null;
                for (int j = i; j >= 0 && line == null; j--)
                {
                    if (t.Matches(_journal[j])) line = _journal[j];
                }

                _journal[i] = line ?? t.ToString();
            }
        }

        private static void Fill(IncidentState s, OpenIncident inc, IncidentRow r, long now, TextComposer t)
        {
            IncidentDefinition d = inc.Definition;
            r.Serial = inc.Serial;
            r.Code = IncidentState.AddCode(t.Begin(), d, inc.Serial).Text(r.Code);
            r.Name = d.Name;
            r.BranchText = Branch(d.Branch);
            r.Report = d.Report;
            long left = Math.Max(0, inc.Deadline - now);
            IncidentState.AddWhen(t.Begin().Add("ABIERTO "), inc.OpenedAt).Add(" · PLAZO ");
            IncidentState.AddSpan(IncidentState.AddWhen(t, inc.Deadline).Add(" · QUEDAN "), left);
            r.DeadlineText = t.Text(r.DeadlineText);
            r.Fill = d.Deadline > 0 ? Math.Max(0, Math.Min(1, left / (double)d.Deadline)) : 0;
            r.Urgent = left <= IncidentState.ReminderMinutes;
            List<IncidentOptionRow> list = r.OptionList;
            while (list.Count < d.Options.Count) list.Add(new IncidentOptionRow());
            while (list.Count > d.Options.Count) list.RemoveAt(list.Count - 1);
            for (int k = 0; k < d.Options.Count; k++)
            {
                IncidentOption o = d.Options[k];
                IncidentOptionRow row = list[k];
                row.Index = k;
                row.Label = t.Begin().Add(k + 1).Add(") ").Add(o.Label).Text(row.Label);
                row.Text = o.Label;
                row.IsDefault = k == d.Default;
                row.Risky = o.Risky;
                t.Begin();
                if (o.Cost.IsEmpty) t.Add("SIN COSTE");
                else s.AddDescribe(t.Add("COSTE "), o.Cost);
                if (o.Risky) IncidentState.AddPercent(t.Add(" · ÉXITO "), o.Chance);
                else t.Add(" · SIN RIESGO");
                if (row.IsDefault) t.Add(" · SE APLICA AL VENCER EL PLAZO");
                row.TermsText = t.Text(row.TermsText);
                t.Begin();
                if (o.Risky) AddConsequences(AddConsequences(t.Add("ÉXITO: "), s, o.Success).Add(" · FRACASO: "), s, o.Failure);
                else AddConsequences(t, s, o.Success);
                row.OutcomeText = t.Text(row.OutcomeText);
                IncidentResult can = s.Judge(inc, k);
                row.CanChoose = can == IncidentResult.Ok;
                row.Reason = row.CanChoose ? string.Empty : s.AddDetail(t.Begin(), inc, k, can).Text(row.Reason);
            }
        }

        /// <summary>"PIERDE 30 % DEL COMBUSTIBLE · 2 HOMBRES A ENFERMERÍA 36 H" · "SIN CONSECUENCIAS".</summary>
        public static string Consequences(IncidentState s, IncidentOutcome o)
        {
            if (o == null || o.IsEmpty) return "SIN CONSECUENCIAS";
            var sb = new StringBuilder();
            if (!o.Gain.IsEmpty) sb.Append("RECUPERA ").Append(s.Describe(o.Gain));
            for (int i = 0; i < o.Losses.Count; i++)
            {
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append("PIERDE ").Append(IncidentState.Percent(o.Losses[i].Share)).Append(" DE ").Append(s.Economy.Catalog[o.Losses[i].Item].Name);
            }

            if (o.Injured > 0)
            {
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(o.Injured).Append(o.Injured == 1 ? " HOMBRE" : " HOMBRES").Append(" A ENFERMERÍA ").Append(o.InjuredHours).Append(" H");
            }

            if (o.Effects.Count > 0)
            {
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(o.Legend).Append(" DURANTE ").Append(o.Hours).Append(" H");
            }

            return sb.ToString();
        }

        /// <summary>El mismo texto que <see cref="Consequences"/>, compuesto en <paramref name="into"/> (0.0.93).</summary>
        public static TextComposer AddConsequences(TextComposer into, IncidentState s, IncidentOutcome o)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            if (o == null || o.IsEmpty) return into.Add("SIN CONSECUENCIAS");
            int start = into.Length;
            if (!o.Gain.IsEmpty) s.AddDescribe(into.Add("RECUPERA "), o.Gain);
            for (int i = 0; i < o.Losses.Count; i++)
            {
                if (into.Length > start) into.Add(" · ");
                IncidentState.AddPercent(into.Add("PIERDE "), o.Losses[i].Share).Add(" DE ").Add(s.Economy.Catalog[o.Losses[i].Item].Name);
            }

            if (o.Injured > 0)
            {
                if (into.Length > start) into.Add(" · ");
                into.Add(o.Injured).Add(o.Injured == 1 ? " HOMBRE" : " HOMBRES").Add(" A ENFERMERÍA ").Add(o.InjuredHours).Add(" H");
            }

            if (o.Effects.Count > 0)
            {
                if (into.Length > start) into.Add(" · ");
                into.Add(o.Legend).Add(" DURANTE ").Add(o.Hours).Add(" H");
            }

            return into;
        }

        /// <summary>"14 H", "7,5 H": horas con coma decimal, compuestas en <paramref name="into"/> (0.0.93).</summary>
        private static TextComposer AddHours(TextComposer into, double h)
        {
            int start = into.Length;
            return into.Add(h, "0.#").Replace(start, '.', ',').Add(" H");
        }

        public static string Branch(IncidentBranch b)
        {
            switch (b)
            {
                case IncidentBranch.Industry: return "INDUSTRIA";
                case IncidentBranch.Logistics: return "LOGÍSTICA";
                case IncidentBranch.Front: return "FRENTE";
                default: return "PERSONAL";
            }
        }

        /// <summary>Encola la orden del mando sobre el incidente con la opción elegida.</summary>
        public static ResolveIncidentCommand Order(GameManager game, IncidentRow row, int option)
        {
            if (game == null || row == null) return null;
            var c = new ResolveIncidentCommand(row.Serial, option);
            game.Enqueue(c);
            return c;
        }
    }
}
