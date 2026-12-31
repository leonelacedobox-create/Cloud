using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Core;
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
            // Puerta de refresco (0.0.78): los incidentes cambian en el minuto o por una orden, y leen los costes en
            // Base Central, que cuentan por los artículos que leen.
            _gate.Begin(game);
            _gate.Add(s.Revision);
            _gate.Add(now);
            _gate.Watch(s.Economy.Base);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            int open = s.Open.Count;
            HeaderText = IncidentState.Callsign + " · " + (open == 0 ? "SIN INCIDENTES ABIERTOS" : open + (open == 1 ? " INCIDENTE ABIERTO" : " INCIDENTES ABIERTOS"));
            IncidentDefinition b = s.Board;
            if (s.Suspended) CadenceText = "INCIDENTES ALEATORIOS SUSPENDIDOS POR LA CONFIGURACIÓN DE LA CAMPAÑA";
            else if (!s.Started) CadenceText = "SIN DATOS DE CADENCIA";
            else if (now < s.QuietUntil) CadenceText = "SIN INCIDENTES HASTA " + IncidentState.When(s.QuietUntil) + " · MEDIA DE " + Hours(b.Mean) + " ENTRE INCIDENTES";
            else CadenceText = "MEDIA DE " + Hours(b.Mean) + " ENTRE INCIDENTES · SEPARACIÓN MÍNIMA " + b.Gap + " H · HASTA " + b.MaxOpen + " ABIERTOS"
                               + (s.LastOpened >= 0 ? " · ÚLTIMO " + IncidentState.When(s.LastOpened) : string.Empty);
            TotalsText = "ABIERTOS " + s.TotalOpened + " · POR ORDEN DEL MANDO " + s.TotalOrdered + " · SIN ORDEN " + s.TotalDefaulted
                         + " · FRACASOS " + s.TotalFailed + " · A ENFERMERÍA " + s.TotalInjured;
            Urgent = false;
            while (_rows.Count < open) _rows.Add(new IncidentRow());
            while (_rows.Count > open) _rows.RemoveAt(_rows.Count - 1);
            for (int i = 0; i < open; i++)
            {
                Fill(s, s.Open[i], _rows[i], now);
                Urgent |= _rows[i].Urgent;
            }

            _effects.Clear();
            for (int i = 0; i < s.Effects.Count; i++)
            {
                IncidentEffect e = s.Effects[i];
                _effects.Add(e.Code + " · " + e.Outcome.Legend + " · HASTA " + IncidentState.When(e.Until));
            }

            _journal.Clear();
            for (int i = 0; i < s.Journal.Count && _journal.Count < MaxJournalRows; i++)
            {
                IncidentEntry e = s.Journal[i];
                _journal.Add(IncidentState.When(e.Minute) + " · " + e.Text);
            }
        }

        private static void Fill(IncidentState s, OpenIncident inc, IncidentRow r, long now)
        {
            IncidentDefinition d = inc.Definition;
            r.Serial = inc.Serial;
            r.Code = inc.Code;
            r.Name = d.Name;
            r.BranchText = Branch(d.Branch);
            r.Report = d.Report;
            long left = Math.Max(0, inc.Deadline - now);
            r.DeadlineText = "ABIERTO " + IncidentState.When(inc.OpenedAt) + " · PLAZO " + IncidentState.When(inc.Deadline) + " · QUEDAN " + IncidentState.Span(left);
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
                row.Label = (k + 1) + ") " + o.Label;
                row.Text = o.Label;
                row.IsDefault = k == d.Default;
                row.Risky = o.Risky;
                row.TermsText = (o.Cost.IsEmpty ? "SIN COSTE" : "COSTE " + s.Describe(o.Cost)) + (o.Risky ? " · ÉXITO " + IncidentState.Percent(o.Chance) : " · SIN RIESGO")
                                + (row.IsDefault ? " · SE APLICA AL VENCER EL PLAZO" : string.Empty);
                row.OutcomeText = o.Risky ? "ÉXITO: " + Consequences(s, o.Success) + " · FRACASO: " + Consequences(s, o.Failure) : Consequences(s, o.Success);
                string reason;
                row.CanChoose = s.CanChoose(inc, k, out reason) == IncidentResult.Ok;
                row.Reason = row.CanChoose ? string.Empty : reason;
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

        private static string Hours(double h) => h.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') + " H";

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
