using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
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

        public bool Visible { get; private set; }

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
                // Puerta de refresco (0.0.81): la oficina y Base Central, de donde salen las entregas.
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

            _offers.Clear();
            _runs.Clear();
            _measures.Clear();
            _book.Clear();
            _journal.Clear();
            if (!Visible) return;
            using RefreshGate.Reading reads = _gate.Record();
            long now = Math.Max(0, s.Now);
            CreditText = "CRÉDITO ANTE EL ALTO MANDO " + s.Credit + "/100";
            CreditFill = s.Credit / 100f;
            int next = s.NextStep;
            CreditDetail = s.OfferCount + " OFERTAS POR PLIEGO" + (next > 0 ? " (UNA MÁS CON " + next + ")" : string.Empty) + " · RECOMPENSA ×"
                           + s.RewardFactor.ToString("0.00", CultureInfo.InvariantCulture) + (s.RewardFactor < s.Office.MaxReward - 1e-9 ? " (MÁXIMO ×" + s.Office.MaxReward.ToString("0.00", CultureInfo.InvariantCulture) + ")" : string.Empty);
            SlotsText = "PLAZAS DE CONTRATO: " + s.Active.Count + " EN CURSO DE " + s.Slots;
            PliegoText = "PRÓXIMO PLIEGO " + RearPersonnelState.When(s.NextPliego(now));
            LegacyText = s.PastCampaigns > 0
                ? "CAMPAÑAS ANTERIORES: " + s.PastCampaigns + " · " + s.PastFulfilled + " CUMPLIDOS · " + s.PastFailed + " INCUMPLIDOS. EL CRÉDITO PASA CON EL REPLIEGUE"
                : "EL CRÉDITO PASA CON EL REPLIEGUE; OFERTAS, CONTRATOS EN CURSO Y MEDIDAS NO";
            TotalsText = "PLIEGOS " + s.Pliegos + " · OFRECIDOS " + s.TotalOffered + " · ACEPTADOS " + s.TotalAccepted + " · REHUSADOS " + s.TotalRefused
                         + " · RETIRADOS " + s.TotalExpired + " · CUMPLIDOS " + s.TotalFulfilled + " · INCUMPLIDOS " + s.TotalFailed + " · RESCINDIDOS " + s.TotalAbandoned;
            OffersTitle = s.LastPliegoDay >= 0 ? "PLIEGO " + RearPersonnelState.When(s.LastPliegoDay * 1440L + s.Office.PliegoMinute) : "PLIEGO EN VIGOR";
            EmptyOffers = s.LastPliegoDay < 0 ? "SIN PLIEGO AÚN. " + PliegoText : "SIN OFERTAS PENDIENTES EN EL PLIEGO EN VIGOR. " + PliegoText;

            for (int i = 0; i < s.Offers.Count; i++)
            {
                ContractOffer o = s.Offers[i];
                ContractDefinition d = o.Definition;
                string reason;
                bool ok = s.CanAccept(o.Id, out reason) == ContractResult.Ok;
                _offers.Add(new ContractOfferRow
                {
                    Id = o.Id, Title = d.Abbr + " " + d.Name, BranchText = BranchName(d.Branch), GoalText = ContractState.GoalText(d, o.Amount),
                    RewardText = "RECOMPENSA: " + s.RewardText(d, s.RewardFactor) + " · CRÉDITO +" + d.Credit, PenaltyText = "SI SE INCUMPLE: " + ContractState.PenaltyText(d),
                    ExpiresText = "OFERTA HASTA " + RearPersonnelState.When(o.ExpiresAt), Description = d.Description, CanAccept = ok, Reason = ok ? string.Empty : reason,
                });
            }

            for (int i = 0; i < s.Active.Count; i++)
            {
                ContractRun r = s.Active[i];
                ContractDefinition d = r.Definition;
                long left = Math.Max(0, r.Deadline - now);
                bool delivery = d.Goal == ContractGoal.Deliver;
                double held = delivery ? s.Economy.Base.Get(d.Item) : 0;
                string ignored;
                _runs.Add(new ContractRunRow
                {
                    Id = r.Id, Title = "CONTRATO " + r.Serial + " · " + d.Abbr + " " + d.Name, GoalText = ContractState.GoalText(d, r.Amount),
                    ProgressText = ContractState.ProgressText(r), Fill = (float)ContractState.Share(r),
                    DeadlineText = "PLAZO " + RearPersonnelState.When(r.Deadline) + " · QUEDAN " + Span(left) + (d.Goal == ContractGoal.Limit ? " · SE CUMPLE AL VENCER" : string.Empty),
                    RewardText = "RECOMPENSA: " + s.RewardText(d, r.RewardFactor), PenaltyText = "SI SE INCUMPLE: " + ContractState.PenaltyText(d),
                    Limit = d.Goal == ContractGoal.Limit, Urgent = d.Goal != ContractGoal.Limit && left < 12 * 60, Delivery = delivery,
                    CanDeliver = delivery && s.CanDeliver(r.Id, out ignored) == ContractResult.Ok,
                    DeliverLabel = delivery ? "ENTREGAR (" + ContractState.Number(Math.Min(held, r.Amount - r.Delivered)) + " DE " + ContractState.Number(held) + " EN BASE CENTRAL)" : string.Empty,
                });
            }

            for (int i = 0; i < s.Measures.Count; i++)
            {
                ContractMeasure m = s.Measures[i];
                _measures.Add(new ContractMeasureRow
                {
                    Text = m.Definition.Abbr + (m.Fail ? " · PENALIZACIÓN: " : " · ") + m.Legend + " HASTA " + RearPersonnelState.When(m.Until),
                    Fail = m.Fail,
                });
            }

            for (int i = 0; i < s.Book.Count; i++)
            {
                ContractClosure c = s.Book[i];
                string end = c.End == ContractEnd.Fulfilled ? "CUMPLIDO" : c.End == ContractEnd.Failed ? "INCUMPLIDO" : "RESCINDIDO";
                _book.Add(RearPersonnelState.When(c.Minute) + " · CONTRATO " + c.Serial + " " + c.Abbr + " " + end + " · CRÉDITO " + c.CreditBefore + " → " + c.CreditAfter
                          + (c.Received.Length > 0 ? " · " + c.Received : string.Empty));
            }

            for (int i = 0; i < s.Journal.Count; i++) _journal.Add(RearPersonnelState.When(s.Journal[i].Key) + " · " + s.Journal[i].Value);
        }

        public static string Span(long minutes)
        {
            long h = minutes / 60, m = minutes % 60;
            return h > 0 ? h + " H " + m.ToString("00", CultureInfo.InvariantCulture) + " MIN" : m + " MIN";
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
