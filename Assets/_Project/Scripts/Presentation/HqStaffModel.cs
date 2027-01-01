using System;
using System.Collections.Generic;
using Retaguardia.Core;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Progression.Prestige;
using Retaguardia.Progression.Staff;

namespace Retaguardia.Presentation
{
    /// <summary>Una competencia delegable de la Jefatura de Estado Mayor (0.0.70).</summary>
    public sealed class HqDelegationRow
    {
        public StaffArea Area { get; internal set; }

        public string Abbr { get; internal set; } = string.Empty;

        public string Name { get; internal set; } = string.Empty;

        public bool Delegated { get; internal set; }

        /// <summary>"DELEGADA · 5 ACTUACIONES" o "EN EL MANDO · PROPUESTA 3 ABIERTA".</summary>
        public string StatusText { get; internal set; } = string.Empty;

        /// <summary>"DELEGAR" o "REASUMIR".</summary>
        public string ActionLabel { get; internal set; } = string.Empty;

        public string Description { get; internal set; } = string.Empty;
    }

    /// <summary>Una propuesta abierta de la Jefatura.</summary>
    public sealed class HqProposalRow
    {
        public int Number { get; internal set; }

        /// <summary>"PROPUESTA 3 · ESTUDIOS · ELEVADA D+1 06:20".</summary>
        public string Title { get; internal set; } = string.Empty;

        public string Text { get; internal set; } = string.Empty;

        public string Reason { get; internal set; } = string.Empty;
    }

    /// <summary>
    /// Modelo de la JEFATURA DE ESTADO MAYOR en la pestaña MANDO (0.0.70): competencias con su delegación y sus
    /// actuaciones, propuestas abiertas con APROBAR y DENEGAR, el último parte de Estado Mayor con la serie de
    /// valoración y la asesoría de repliegue, el diario y los totales. Solo lee; las órdenes se encolan desde aquí.
    /// </summary>
    public sealed class HqStaffModel
    {
        public const int MaxJournalRows = 8;

        private readonly List<HqDelegationRow> _delegations = new List<HqDelegationRow>();
        private readonly List<HqProposalRow> _proposals = new List<HqProposalRow>();
        private readonly List<string> _report = new List<string>();
        private readonly List<string> _journal = new List<string>();
        private readonly List<string> _old = new List<string>();
        private readonly TextComposer _text = new TextComposer(256);
        private long _revision = -1;
        private long _minute = -1;

        public bool Visible { get; private set; }

        /// <summary>Veces que el panel ha recompuesto sus textos (0.0.91): la cadena que dice lo mismo ya no lo delata.</summary>
        public int Compositions { get; private set; }

        /// <summary>"JEFATURA DE ESTADO MAYOR · DELEGADAS EST, DOC · 1 PROPUESTA ABIERTA".</summary>
        public string HeaderText { get; private set; } = string.Empty;

        /// <summary>"PARTE DE ESTADO MAYOR D+2 07:30" o el aviso del primer parte.</summary>
        public string ReportTitle { get; private set; } = string.Empty;

        /// <summary>"VALORACIÓN EN LOS PARTES: 2.0 · 5.5 · 8.1".</summary>
        public string SeriesText { get; private set; } = string.Empty;

        /// <summary>Asesoría de repliegue con lo ganado en 24 h frente a la media diaria.</summary>
        public string AdviceText { get; private set; } = string.Empty;

        /// <summary>Si la asesoría aconseja ya el repliegue.</summary>
        public bool AdviceRegroup { get; private set; }

        public string TotalsText { get; private set; } = string.Empty;

        /// <summary>"DELEGACIONES HEREDADAS DE 1 CAMPAÑA · 24 ACTUACIONES ANTERIORES" o vacío.</summary>
        public string LegacyText { get; private set; } = string.Empty;

        public string EmptyProposals { get; private set; } = string.Empty;

        /// <summary>Horas sin repetir una propuesta denegada.</summary>
        public int DeclineHours { get; private set; }

        /// <summary>Resultado de la última orden del mando (lo fijan las órdenes).</summary>
        public string Feedback { get; set; } = string.Empty;

        public IReadOnlyList<HqDelegationRow> Delegations => _delegations;

        public IReadOnlyList<HqProposalRow> Proposals => _proposals;

        public IReadOnlyList<string> ReportLines => _report;

        public IReadOnlyList<string> Journal => _journal;

        public void Refresh(GameManager game)
        {
            HqStaffState s;
            if (game == null || !game.Context.Services.TryGet(out s) || !s.Configured || !s.Started)
            {
                Visible = false;
                _delegations.Clear();
                _proposals.Clear();
                _report.Clear();
                _journal.Clear();
                _revision = -1;
                _minute = -1;
                return;
            }

            Visible = true;
            long now = Math.Max(0, s.Now);
            long revision = s.Revision;
            if (revision == _revision && now == _minute) return;
            _revision = revision;
            _minute = now;
            Compositions++;

            // Cada texto se compone en el búfer y conserva su cadena si dice lo mismo, y las filas se reutilizan (0.0.91).
            TextComposer t = _text;
            int open = s.OpenCount;
            DeclineHours = s.Office.DeclineHours;
            HeaderText = s.AddDelegatedText(t.Begin().Add("JEFATURA DE ESTADO MAYOR · DELEGADAS ")).Add(" · ").Add(open)
                .Add(open == 1 ? " PROPUESTA ABIERTA" : " PROPUESTAS ABIERTAS").Text(HeaderText);
            IReadOnlyList<StaffDefinition> areas = s.Catalog.StaffDelegations;
            while (_delegations.Count < areas.Count) _delegations.Add(new HqDelegationRow());
            if (_delegations.Count > areas.Count) _delegations.RemoveRange(areas.Count, _delegations.Count - areas.Count);
            for (int i = 0; i < areas.Count; i++)
            {
                StaffDefinition d = areas[i];
                HqDelegationRow row = _delegations[i];
                bool on = s.IsDelegated(d.Area);
                HqProposal p = s.OpenProposal(d.Area);
                int n = s.ActionsOf(d.Area);
                row.Area = d.Area;
                row.Abbr = d.Abbr;
                row.Name = d.Name;
                row.Delegated = on;
                t.Begin();
                if (on) t.Add("DELEGADA · ").Add(n).Add(n == 1 ? " ACTUACIÓN" : " ACTUACIONES");
                else if (p != null) t.Add("EN EL MANDO · PROPUESTA ").Add(p.Number).Add(" ABIERTA");
                else t.Add("EN EL MANDO · SIN PROPUESTA");
                row.StatusText = t.Text(row.StatusText);
                row.ActionLabel = on ? "REASUMIR" : "DELEGAR";
                row.Description = d.Description;
            }

            // Las propuestas abiertas, de la más reciente a la más antigua: la nueva entra arriba y la resuelta sale de donde
            // estuviera, así que el título de cada una se busca entre los que había.
            _old.Clear();
            for (int i = 0; i < _proposals.Count; i++) _old.Add(_proposals[i].Title);
            int shown = 0;
            for (int i = s.Proposals.Count - 1; i >= 0; i--)
            {
                HqProposal p = s.Proposals[i];
                if (!p.IsOpen) continue;
                if (shown == _proposals.Count) _proposals.Add(new HqProposalRow());
                HqProposalRow row = _proposals[shown++];
                row.Number = p.Number;
                PrestigeState.AddClock(t.Begin().Add("PROPUESTA ").Add(p.Number).Add(" · ").Add(HqStaffState.AreaName(p.Area)).Add(" · ELEVADA "), p.RaisedAt);
                row.Title = Kept(t, _old);
                row.Text = p.Text;
                row.Reason = p.Reason;
            }

            if (_proposals.Count > shown) _proposals.RemoveRange(shown, _proposals.Count - shown);
            EmptyProposals = _proposals.Count == 0
                ? t.Begin().Add("SIN PROPUESTAS ABIERTAS. LA JEFATURA REVISA A LOS ").Add(s.Office.ReviewMinute).Add(" MINUTOS DE CADA HORA.").Text(EmptyProposals)
                : string.Empty;
            if (s.Reports.Count > 0)
            {
                // Cada parte trae sus propias líneas: la que dice lo mismo que la de antes conserva la de antes.
                HqReport r = s.Reports[0];
                ReportTitle = PrestigeState.AddClock(t.Begin().Add("PARTE DE ESTADO MAYOR "), r.Minute).Text(ReportTitle);
                if (_report.Count > r.Lines.Count) _report.RemoveRange(r.Lines.Count, _report.Count - r.Lines.Count);
                for (int i = 0; i < r.Lines.Count; i++)
                {
                    if (i == _report.Count) _report.Add(r.Lines[i]);
                    else if (!string.Equals(_report[i], r.Lines[i], StringComparison.Ordinal)) _report[i] = r.Lines[i];
                }
            }
            else
            {
                _report.Clear();
                int m = s.Office.ReportMinute;
                ReportTitle = t.Begin().Add("SIN PARTE TODAVÍA: EL PARTE DE ESTADO MAYOR SE DA A LAS ").Add(m / 60, "00").Add(m % 60, "00").Text(ReportTitle);
            }

            if (s.Series.Count > 0)
            {
                t.Begin().Add("VALORACIÓN EN LOS PARTES: ");
                for (int i = 0; i < s.Series.Count; i++) HqStaffState.AddFixed(i > 0 ? t.Add(" · ") : t, s.Series[i]);
                SeriesText = t.Text(SeriesText);
            }
            else SeriesText = string.Empty;

            AdviceRegroup = s.RegroupAdvised();
            if (AdviceRegroup) AdviceText = s.AddRegroupReason(t.Begin().Add("ASESORÍA DE REPLIEGUE: ACONSEJADO. ")).Add('.').Text(AdviceText);
            else if (s.Prestige != null && s.Prestige.Requested) AdviceText = "ASESORÍA DE REPLIEGUE: SOLICITUD EN CURSO; CONFIRME EN ARCHIVO.";
            else if (s.LastGain >= 0 && s.Series.Count >= 2)
            {
                HqStaffState.AddFixed(t.Begin().Add("ASESORÍA DE REPLIEGUE: CONTINUAR. +"), s.LastGain).Add(" EN 24 H FRENTE A UNA MEDIA DE ");
                HqStaffState.AddFixed(t, s.LastAverage).Add(" POR JORNADA")
                    .Add(s.Prestige != null && s.Prestige.Authorized ? "; REPLIEGUE AUTORIZADO." : "; REPLIEGUE AÚN NO AUTORIZADO.");
                AdviceText = t.Text(AdviceText);
            }
            else AdviceText = "ASESORÍA DE REPLIEGUE: SIN SERIE DE VALORACIÓN; HACEN FALTA DOS PARTES.";

            t.Begin().Add("ACTUACIONES ").Add(s.TotalActions).Add(" (");
            for (int i = 0; i < areas.Count; i++) t.Add(i > 0 ? " · " : string.Empty).Add(areas[i].Abbr).Add(' ').Add(s.ActionsOf(areas[i].Area));
            TotalsText = t.Add(") · PROPUESTAS ").Add(s.TotalRaised).Add(": ").Add(s.TotalApproved).Add(" APROBADAS · ").Add(s.TotalDeclined)
                .Add(" DENEGADAS · ").Add(s.TotalLapsed).Add(" DECAÍDAS · ").Add(s.TotalFailed).Add(" SIN EFECTO").Text(TotalsText);
            LegacyText = s.Inherited
                ? t.Begin().Add("DELEGACIONES HEREDADAS DE ").Add(s.PastCampaigns).Add(s.PastCampaigns == 1 ? " CAMPAÑA" : " CAMPAÑAS").Add(" · ").Add(s.PastActions)
                    .Add(" ACTUACIONES ANTERIORES").Text(LegacyText)
                : string.Empty;

            // El diario mete lo nuevo arriba: la línea que baja de fila se busca entre las que había y conserva su cadena.
            _old.Clear();
            for (int i = 0; i < _journal.Count; i++) _old.Add(_journal[i]);
            int lines = Math.Min(MaxJournalRows, s.Journal.Count);
            while (_journal.Count < lines) _journal.Add(string.Empty);
            if (_journal.Count > lines) _journal.RemoveRange(lines, _journal.Count - lines);
            for (int i = 0; i < lines; i++)
            {
                HqNote n = s.Journal[i];
                PrestigeState.AddClock(t.Begin(), n.Minute).Add(" · ");
                if (n.Own) t.Add(HqStaffState.AreaName(n.Area)).Add(" · ");
                _journal[i] = Kept(t.Add(n.Text), _old);
            }

            _old.Clear();
        }

        /// <summary>La cadena de <paramref name="old"/> que dice lo compuesto, o una nueva si ninguna.</summary>
        private static string Kept(TextComposer t, List<string> old)
        {
            for (int i = 0; i < old.Count; i++) if (t.Matches(old[i])) return old[i];
            return t.ToString();
        }

        public HqDelegationRow FindDelegation(StaffArea a)
        {
            for (int i = 0; i < _delegations.Count; i++) if (_delegations[i].Area == a) return _delegations[i];
            return null;
        }

        /// <summary>Delega la competencia si está en el mando o la reasume si está delegada.</summary>
        public SetHqDelegationCommand Toggle(GameManager game, StaffArea area)
        {
            HqStaffState s;
            if (game == null || !game.Context.Services.TryGet(out s) || !s.Configured) return null;
            bool on = !s.IsDelegated(area);
            var c = new SetHqDelegationCommand(area, on);
            game.Enqueue(c);
            Feedback = "ORDEN CURSADA: " + (on ? "DELEGAR " : "REASUMIR ") + HqStaffState.AreaName(area) + ".";
            return c;
        }

        public ApproveHqProposalCommand Approve(GameManager game, int number)
        {
            if (game == null) return null;
            var c = new ApproveHqProposalCommand(number);
            game.Enqueue(c);
            Feedback = "ORDEN CURSADA: APROBAR LA PROPUESTA " + number + ".";
            return c;
        }

        public DeclineHqProposalCommand Decline(GameManager game, int number)
        {
            if (game == null) return null;
            var c = new DeclineHqProposalCommand(number);
            game.Enqueue(c);
            Feedback = "ORDEN CURSADA: DENEGAR LA PROPUESTA " + number + ".";
            return c;
        }
    }
}
