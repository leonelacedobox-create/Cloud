using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy.Personnel;
using Retaguardia.Progression.Contracts;

namespace Retaguardia.Presentation
{
    /// <summary>Una oferta del pliego en vigor.</summary>
    public sealed class ContractOfferRow
    {
        public string Id { get; internal set; } = string.Empty;

        public string Title { get; internal set; } = string.Empty;

        public string BranchText { get; internal set; } = string.Empty;

        public string GoalText { get; internal set; } = string.Empty;

        public string RewardText { get; internal set; } = string.Empty;

        public string PenaltyText { get; internal set; } = string.Empty;

        public string ExpiresText { get; internal set; } = string.Empty;

        public string Description { get; internal set; } = string.Empty;

        public bool CanAccept { get; internal set; }

        /// <summary>Por qué no se puede aceptar (vacío si se puede).</summary>
        public string Reason { get; internal set; } = string.Empty;
    }

    /// <summary>Un contrato en curso.</summary>
    public sealed class ContractRunRow
    {
        public string Id { get; internal set; } = string.Empty;

        public string Title { get; internal set; } = string.Empty;

        public string GoalText { get; internal set; } = string.Empty;

        public string ProgressText { get; internal set; } = string.Empty;

        public float Fill { get; internal set; }

        public string DeadlineText { get; internal set; } = string.Empty;

        public string RewardText { get; internal set; } = string.Empty;

        public string PenaltyText { get; internal set; } = string.Empty;

        /// <summary>Límite: el margen se consume; la barra va en ámbar.</summary>
        public bool Limit { get; internal set; }

        /// <summary>Menos de 12 h de plazo sin completar (cifra o entrega).</summary>
        public bool Urgent { get; internal set; }

        public bool CanDeliver { get; internal set; }

        public bool Delivery { get; internal set; }

        public string DeliverLabel { get; internal set; } = string.Empty;
    }

    /// <summary>Una medida temporal en vigor por un contrato.</summary>
    public sealed class ContractMeasureRow
    {
        public string Text { get; internal set; } = string.Empty;

        public bool Fail { get; internal set; }
    }

    /// <summary>
    /// Panel CONTRATOS DEL ALTO MANDO de la pestaña ARCHIVO (0.0.69): crédito con su barra, ofertas por pliego y
    /// factor de recompensa, plazas, próximo pliego, ofertas del pliego en vigor con ACEPTAR y REHUSAR, contratos en
    /// curso con su barra de avance, su plazo, ENTREGAR y RESCINDIR, medidas en vigor, libro de contratos, diario y
    /// totales. Solo lee; las órdenes van por la cola.
    /// </summary>
    public sealed class ContractModel
    {
        private readonly List<ContractOfferRow> _offers = new List<ContractOfferRow>();
        private readonly List<ContractRunRow> _runs = new List<ContractRunRow>();
        private readonly List<ContractMeasureRow> _measures = new List<ContractMeasureRow>();
        private readonly List<string> _book = new List<string>();
        private readonly List<string> _journal = new List<string>();
        private readonly RefreshGate _gate = new RefreshGate();
        private readonly TextComposer _text = new TextComposer(256);

        public bool Visible { get; private set; }

        /// <summary>Veces que el panel ha recompuesto sus textos (0.0.93): la cadena que dice lo mismo ya no lo delata.</summary>
        public int Compositions { get; private set; }

        public string CreditText { get; private set; } = string.Empty;

        public float CreditFill { get; private set; }

        public string CreditDetail { get; private set; } = string.Empty;

        public string SlotsText { get; private set; } = string.Empty;

        public string PliegoText { get; private set; } = string.Empty;

        public string LegacyText { get; private set; } = string.Empty;

        public string TotalsText { get; private set; } = string.Empty;

        public string OffersTitle { get; private set; } = "PLIEGO EN VIGOR";

        public string EmptyOffers { get; private set; } = string.Empty;

        public IReadOnlyList<ContractOfferRow> Offers => _offers;

        public IReadOnlyList<ContractRunRow> Runs => _runs;

        public IReadOnlyList<ContractMeasureRow> Measures => _measures;

        public IReadOnlyList<string> Book => _book;

        public IReadOnlyList<string> Journal => _journal;

        /// <summary>Respuesta a la última orden dada desde el panel.</summary>
        public string Feedback { get; set; } = string.Empty;

        public static string BranchName(ContractBranch b)
        {
            switch (b)
            {
                case ContractBranch.Industry: return "INDUSTRIA DE GUERRA";
                case ContractBranch.Logistics: return "SOSTENIMIENTO";
                case ContractBranch.Front: return "FRENTE";
                default: return "MANDO Y RETAGUARDIA";
            }
        }

        public void Refresh(GameManager game)
        {
            ContractState s = null;
            Visible = game != null && game.Context.Services.TryGet(out s) && s.Configured && s.Started;
            if (Visible)
            {
                // Puerta de refresco (0.0.93): la oficina y Base Central, de donde salen las entregas.
                _gate.Begin(game);
                _gate.Add(s.Revision);
                _gate.Add(s.Now);
                _gate.Watch(s.Economy.Base);
                if (!_gate.End()) return;
            }
            else
            {
                _gate.Reset();
            }

            if (!Visible)
            {
                _offers.Clear();
                _runs.Clear();
                _measures.Clear();
                _book.Clear();
                _journal.Clear();
                return;
            }

            using RefreshGate.Reading reads = _gate.Record();
            Compositions++;

            // Cada texto se compone en el búfer y conserva su cadena si dice lo mismo, y las filas se reutilizan (0.0.93).
            TextComposer t = _text;
            long now = Math.Max(0, s.Now);
            double factor = s.RewardFactor;
            CreditText = t.Begin().Add("CRÉDITO ANTE EL ALTO MANDO ").Add(s.Credit).Add("/100").Text(CreditText);
            CreditFill = s.Credit / 100f;
            int next = s.NextStep;
            t.Begin().Add(s.OfferCount).Add(" OFERTAS POR PLIEGO");
            if (next > 0) t.Add(" (UNA MÁS CON ").Add(next).Add(')');
            t.Add(" · RECOMPENSA ×").Add(factor, "0.00");
            if (factor < s.Office.MaxReward - 1e-9) t.Add(" (MÁXIMO ×").Add(s.Office.MaxReward, "0.00").Add(')');
            CreditDetail = t.Text(CreditDetail);
            SlotsText = t.Begin().Add("PLAZAS DE CONTRATO: ").Add(s.Active.Count).Add(" EN CURSO DE ").Add(s.Slots).Text(SlotsText);
            PliegoText = RearPersonnelState.AddWhen(t.Begin().Add("PRÓXIMO PLIEGO "), s.NextPliego(now)).Text(PliegoText);
            if (s.PastCampaigns > 0)
            {
                LegacyText = t.Begin().Add("CAMPAÑAS ANTERIORES: ").Add(s.PastCampaigns).Add(" · ").Add(s.PastFulfilled).Add(" CUMPLIDOS · ").Add(s.PastFailed)
                    .Add(" INCUMPLIDOS. EL CRÉDITO PASA CON EL REPLIEGUE").Text(LegacyText);
            }
            else
            {
                LegacyText = "EL CRÉDITO PASA CON EL REPLIEGUE; OFERTAS, CONTRATOS EN CURSO Y MEDIDAS NO";
            }

            TotalsText = t.Begin().Add("PLIEGOS ").Add(s.Pliegos).Add(" · OFRECIDOS ").Add(s.TotalOffered).Add(" · ACEPTADOS ").Add(s.TotalAccepted).Add(" · REHUSADOS ")
                .Add(s.TotalRefused).Add(" · RETIRADOS ").Add(s.TotalExpired).Add(" · CUMPLIDOS ").Add(s.TotalFulfilled).Add(" · INCUMPLIDOS ").Add(s.TotalFailed)
                .Add(" · RESCINDIDOS ").Add(s.TotalAbandoned).Text(TotalsText);
            OffersTitle = s.LastPliegoDay >= 0
                ? RearPersonnelState.AddWhen(t.Begin().Add("PLIEGO "), s.LastPliegoDay * 1440L + s.Office.PliegoMinute).Text(OffersTitle)
                : "PLIEGO EN VIGOR";
            EmptyOffers = t.Begin().Add(s.LastPliegoDay < 0 ? "SIN PLIEGO AÚN. " : "SIN OFERTAS PENDIENTES EN EL PLIEGO EN VIGOR. ").Add(PliegoText).Text(EmptyOffers);

            Resize(_offers, s.Offers.Count);
            for (int i = 0; i < s.Offers.Count; i++)
            {
                ContractOffer o = s.Offers[i];
                ContractDefinition d = o.Definition;
                ContractOfferRow row = _offers[i];
                bool ok = s.CanAccept(o.Id, t.Begin()) == ContractResult.Ok;
                row.Reason = ok ? string.Empty : t.Text(row.Reason);
                row.CanAccept = ok;
                row.Id = o.Id;
                row.Title = t.Begin().Add(d.Abbr).Add(' ').Add(d.Name).Text(row.Title);
                row.BranchText = BranchName(d.Branch);
                row.GoalText = ContractState.AddGoalText(t.Begin(), d, o.Amount).Text(row.GoalText);
                row.RewardText = s.AddRewardText(t.Begin().Add("RECOMPENSA: "), d, factor).Add(" · CRÉDITO +").Add(d.Credit).Text(row.RewardText);
                row.PenaltyText = ContractState.AddPenaltyText(t.Begin().Add("SI SE INCUMPLE: "), d).Text(row.PenaltyText);
                row.ExpiresText = RearPersonnelState.AddWhen(t.Begin().Add("OFERTA HASTA "), o.ExpiresAt).Text(row.ExpiresText);
                row.Description = d.Description;
            }

            Resize(_runs, s.Active.Count);
            for (int i = 0; i < s.Active.Count; i++)
            {
                ContractRun r = s.Active[i];
                ContractDefinition d = r.Definition;
                ContractRunRow row = _runs[i];
                long left = Math.Max(0, r.Deadline - now);
                bool delivery = d.Goal == ContractGoal.Deliver;
                double held = delivery ? s.Economy.Base.Get(d.Item) : 0;
                row.Id = r.Id;
                row.Title = t.Begin().Add("CONTRATO ").Add(r.Serial).Add(" · ").Add(d.Abbr).Add(' ').Add(d.Name).Text(row.Title);
                row.GoalText = ContractState.AddGoalText(t.Begin(), d, r.Amount).Text(row.GoalText);
                row.ProgressText = ContractState.AddProgressText(t.Begin(), r).Text(row.ProgressText);
                row.Fill = (float)ContractState.Share(r);
                AddSpan(RearPersonnelState.AddWhen(t.Begin().Add("PLAZO "), r.Deadline).Add(" · QUEDAN "), left);
                if (d.Goal == ContractGoal.Limit) t.Add(" · SE CUMPLE AL VENCER");
                row.DeadlineText = t.Text(row.DeadlineText);
                row.RewardText = s.AddRewardText(t.Begin().Add("RECOMPENSA: "), d, r.RewardFactor).Text(row.RewardText);
                row.PenaltyText = ContractState.AddPenaltyText(t.Begin().Add("SI SE INCUMPLE: "), d).Text(row.PenaltyText);
                row.Limit = d.Goal == ContractGoal.Limit;
                row.Urgent = d.Goal != ContractGoal.Limit && left < 12 * 60;
                row.Delivery = delivery;
                row.CanDeliver = delivery && s.CanDeliver(r.Id, t.Begin()) == ContractResult.Ok;
                row.DeliverLabel = delivery
                    ? ContractState.AddNumber(ContractState.AddNumber(t.Begin().Add("ENTREGAR ("), Math.Min(held, r.Amount - r.Delivered)).Add(" DE "), held)
                        .Add(" EN BASE CENTRAL)").Text(row.DeliverLabel)
                    : string.Empty;
            }

            Resize(_measures, s.Measures.Count);
            for (int i = 0; i < s.Measures.Count; i++)
            {
                ContractMeasure m = s.Measures[i];
                ContractMeasureRow row = _measures[i];
                RearPersonnelState.AddWhen(t.Begin().Add(m.Definition.Abbr).Add(m.Fail ? " · PENALIZACIÓN: " : " · ").Add(m.Legend).Add(" HASTA "), m.Until);
                row.Text = t.Text(row.Text);
                row.Fail = m.Fail;
            }

            // El libro y el diario meten lo nuevo arriba y empujan lo anterior hacia abajo: de abajo arriba, la entrada de una
            // fila estaba antes en esa fila o en una de encima, que todavía no se ha reescrito, y si dice lo mismo conserva su
            // cadena.
            Resize(_book, s.Book.Count);
            for (int i = s.Book.Count - 1; i >= 0; i--)
            {
                ContractClosure c = s.Book[i];
                string end = c.End == ContractEnd.Fulfilled ? "CUMPLIDO" : c.End == ContractEnd.Failed ? "INCUMPLIDO" : "RESCINDIDO";
                RearPersonnelState.AddWhen(t.Begin(), c.Minute).Add(" · CONTRATO ").Add(c.Serial).Add(' ').Add(c.Abbr).Add(' ').Add(end).Add(" · CRÉDITO ")
                    .Add(c.CreditBefore).Add(" → ").Add(c.CreditAfter);
                if (c.Received.Length > 0) t.Add(" · ").Add(c.Received);
                Shifted(_book, i, t);
            }

            Resize(_journal, s.Journal.Count);
            for (int i = s.Journal.Count - 1; i >= 0; i--)
            {
                RearPersonnelState.AddWhen(t.Begin(), s.Journal[i].Key).Add(" · ").Add(s.Journal[i].Value);
                Shifted(_journal, i, t);
            }
        }

        private static void Resize<T>(List<T> rows, int n) where T : new()
        {
            while (rows.Count < n) rows.Add(new T());
            if (rows.Count > n) rows.RemoveRange(n, rows.Count - n);
        }

        private static void Resize(List<string> lines, int n)
        {
            while (lines.Count < n) lines.Add(string.Empty);
            if (lines.Count > n) lines.RemoveRange(n, lines.Count - n);
        }

        private static void Shifted(List<string> lines, int i, TextComposer t)
        {
            for (int j = i; j >= 0; j--)
            {
                if (t.Matches(lines[j]))
                {
                    lines[i] = lines[j];
                    return;
                }
            }

            lines[i] = t.ToString();
        }

        public static string Span(long minutes)
        {
            long h = minutes / 60, m = minutes % 60;
            return h > 0 ? h + " H " + m.ToString("00", CultureInfo.InvariantCulture) + " MIN" : m + " MIN";
        }

        /// <summary>El mismo texto que <see cref="Span"/>, compuesto en <paramref name="into"/> (0.0.93).</summary>
        public static TextComposer AddSpan(TextComposer into, long minutes)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            long h = minutes / 60, m = minutes % 60;
            if (h > 0) return into.Add(h).Add(" H ").Add(m, "00").Add(" MIN");
            return into.Add(m).Add(" MIN");
        }

        /// <summary>Cursa la orden por la cola y deja constancia en el panel.</summary>
        public ContractCommandBase Accept(GameManager game, string id) => Order(game, new AcceptContractCommand(id), "ACEPTAR");

        public ContractCommandBase Refuse(GameManager game, string id) => Order(game, new RefuseContractCommand(id), "REHUSAR");

        public ContractCommandBase Deliver(GameManager game, string id) => Order(game, new DeliverContractCommand(id), "ENTREGAR");

        public ContractCommandBase Abandon(GameManager game, string id) => Order(game, new AbandonContractCommand(id), "RESCINDIR");

        private ContractCommandBase Order(GameManager game, ContractCommandBase c, string verb)
        {
            if (game == null) return null;
            game.Enqueue(c);
            ContractState s;
            ContractDefinition d = null;
            bool known = game.Context.Services.TryGet(out s) && s.Catalog.Contracts.TryGet(c.ContractId, out d);
            string what = known ? d.Abbr + " (" + d.Name + ")" : c.ContractId;
            Feedback = "ORDEN CURSADA: " + verb + " " + what + ".";
            return c;
        }
    }
}
