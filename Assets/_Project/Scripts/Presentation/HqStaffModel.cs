using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Core;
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
        private long _revision = -1;
        private long _minute = -1;

        public bool Visible { get; private set; }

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
            int open = s.OpenCount;
            DeclineHours = s.Office.DeclineHours;
            HeaderText = "JEFATURA DE ESTADO MAYOR · DELEGADAS " + s.DelegatedText() + " · " + open + (open == 1 ? " PROPUESTA ABIERTA" : " PROPUESTAS ABIERTAS");
            _delegations.Clear();
            foreach (StaffDefinition d in s.Catalog.StaffDelegations)
            {
                bool on = s.IsDelegated(d.Area);
                HqProposal p = s.OpenProposal(d.Area);
                int n = s.ActionsOf(d.Area);
                _delegations.Add(new HqDelegationRow
                {
                    Area = d.Area,
                    Abbr = d.Abbr,
                    Name = d.Name,
                    Delegated = on,
                    StatusText = on ? "DELEGADA · " + n + (n == 1 ? " ACTUACIÓN" : " ACTUACIONES")
                        : "EN EL MANDO" + (p != null ? " · PROPUESTA " + p.Number + " ABIERTA" : " · SIN PROPUESTA"),
                    ActionLabel = on ? "REASUMIR" : "DELEGAR",
                    Description = d.Description,
                });
            }

            _proposals.Clear();
            for (int i = s.Proposals.Count - 1; i >= 0; i--)
            {
                HqProposal p = s.Proposals[i];
                if (!p.IsOpen) continue;
                _proposals.Add(new HqProposalRow
                {
                    Number = p.Number,
                    Title = "PROPUESTA " + p.Number + " · " + HqStaffState.AreaName(p.Area) + " · ELEVADA " + PrestigeState.Clock(p.RaisedAt),
                    Text = p.Text,
                    Reason = p.Reason,
                });
            }

            EmptyProposals = _proposals.Count == 0 ? "SIN PROPUESTAS ABIERTAS. LA JEFATURA REVISA A LOS " + s.Office.ReviewMinute + " MINUTOS DE CADA HORA." : string.Empty;
            _report.Clear();
            if (s.Reports.Count > 0)
            {
                HqReport r = s.Reports[0];
                ReportTitle = "PARTE DE ESTADO MAYOR " + PrestigeState.Clock(r.Minute);
                for (int i = 0; i < r.Lines.Count; i++) _report.Add(r.Lines[i]);
            }
            else
            {
                int m = s.Office.ReportMinute;
                ReportTitle = "SIN PARTE TODAVÍA: EL PARTE DE ESTADO MAYOR SE DA A LAS " + (m / 60).ToString("00") + (m % 60).ToString("00");
            }

            var series = new StringBuilder();
            for (int i = 0; i < s.Series.Count; i++) series.Append(i > 0 ? " · " : string.Empty).Append(HqStaffState.Fixed(s.Series[i]));
            SeriesText = s.Series.Count > 0 ? "VALORACIÓN EN LOS PARTES: " + series : string.Empty;
            string reason;
            AdviceRegroup = s.RegroupAdvised(out reason);
            if (AdviceRegroup) AdviceText = "ASESORÍA DE REPLIEGUE: ACONSEJADO. " + reason + ".";
            else if (s.Prestige != null && s.Prestige.Requested) AdviceText = "ASESORÍA DE REPLIEGUE: SOLICITUD EN CURSO; CONFIRME EN ARCHIVO.";
            else if (s.LastGain >= 0 && s.Series.Count >= 2)
            {
                AdviceText = "ASESORÍA DE REPLIEGUE: CONTINUAR. +" + HqStaffState.Fixed(s.LastGain) + " EN 24 H FRENTE A UNA MEDIA DE " + HqStaffState.Fixed(s.LastAverage)
                             + " POR JORNADA" + (s.Prestige != null && s.Prestige.Authorized ? "; REPLIEGUE AUTORIZADO." : "; REPLIEGUE AÚN NO AUTORIZADO.");
            }
            else AdviceText = "ASESORÍA DE REPLIEGUE: SIN SERIE DE VALORACIÓN; HACEN FALTA DOS PARTES.";

            TotalsText = "ACTUACIONES " + s.TotalActions + " (" + PerArea(s) + ") · PROPUESTAS " + s.TotalRaised + ": " + s.TotalApproved + " APROBADAS · " + s.TotalDeclined
                         + " DENEGADAS · " + s.TotalLapsed + " DECAÍDAS · " + s.TotalFailed + " SIN EFECTO";
            LegacyText = s.Inherited
                ? "DELEGACIONES HEREDADAS DE " + s.PastCampaigns + (s.PastCampaigns == 1 ? " CAMPAÑA" : " CAMPAÑAS") + " · " + s.PastActions + " ACTUACIONES ANTERIORES"
                : string.Empty;
            _journal.Clear();
            for (int i = 0; i < s.Journal.Count && _journal.Count < MaxJournalRows; i++)
            {
                HqNote n = s.Journal[i];
                _journal.Add(PrestigeState.Clock(n.Minute) + " · " + (n.Own ? HqStaffState.AreaName(n.Area) + " · " : string.Empty) + n.Text);
            }
        }

        private static string PerArea(HqStaffState s)
        {
            var sb = new StringBuilder();
            foreach (StaffDefinition d in s.Catalog.StaffDelegations) sb.Append(sb.Length > 0 ? " · " : string.Empty).Append(d.Abbr).Append(' ').Append(s.ActionsOf(d.Area));
            return sb.ToString();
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
