using System;
using System.Collections.Generic;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Honours;
using Retaguardia.Core;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy.Personnel;

namespace Retaguardia.Presentation
{
    /// <summary>Cupo de una condecoración en la campaña (0.0.64).</summary>
    public sealed class HonourQuotaRow
    {
        public string Abbr { get; internal set; } = string.Empty;

        public string Name { get; internal set; } = string.Empty;

        /// <summary>"2 DE 6 CONCEDIDAS · 3 PROPUESTAS" o "POR DERECHO · 4 CONCEDIDAS".</summary>
        public string Text { get; internal set; } = string.Empty;

        /// <summary>"15 COMBATES EN LÍNEA · MORAL +3 A SU ESCUADRA".</summary>
        public string RuleText { get; internal set; } = string.Empty;

        public double Fill { get; internal set; }

        public bool Automatic { get; internal set; }

        public bool Spent { get; internal set; }
    }

    /// <summary>Propuesta de recompensa pendiente, en el orden en que la resolvería la junta.</summary>
    public sealed class HonourProposalRow
    {
        public int Id { get; internal set; }

        public string Abbr { get; internal set; } = string.Empty;

        public string Name { get; internal set; } = string.Empty;

        public string Detail { get; internal set; } = string.Empty;

        public string Citation { get; internal set; } = string.Empty;

        /// <summary>"PROPUESTA D+3 07:00 · CRUZ AL MÉRITO EN COMBATE".</summary>
        public string RaisedText { get; internal set; } = string.Empty;

        /// <summary>"CONCEDIDA EN LA JUNTA DE LAS 1900" · "RESERVADA POR EL MANDO" · "SIN CUPO EN LA CAMPAÑA" · "QUEDA FUERA DEL CUPO".</summary>
        public string StatusText { get; internal set; } = string.Empty;

        public bool Held { get; internal set; }

        /// <summary>La junta la concedería con el cupo que queda.</summary>
        public bool InQuota { get; internal set; }

        public bool CanAward { get; internal set; }

        public string AwardReason { get; internal set; } = string.Empty;

        /// <summary>"RESERVAR" o "LEVANTAR RESERVA".</summary>
        public string HoldLabel { get; internal set; } = string.Empty;
    }

    /// <summary>Condecoración de un hombre de esta campaña.</summary>
    public sealed class DecorationRow
    {
        public string Abbr { get; internal set; } = string.Empty;

        public string Name { get; internal set; } = string.Empty;

        public string Detail { get; internal set; } = string.Empty;

        public string Citation { get; internal set; } = string.Empty;

        /// <summary>"CAMPAÑA 2 · D+3 19:00" con "HEREDADA CON EL CUADRO" o "A TÍTULO PÓSTUMO".</summary>
        public string WhenText { get; internal set; } = string.Empty;

        /// <summary>"EN SERVICIO · MORAL +3 A SU ESCUADRA" · "MUERTO EN COMBATE" · "EVACUADO".</summary>
        public string StatusText { get; internal set; } = string.Empty;

        public HonourFate Fate { get; internal set; }

        public bool Inherited { get; internal set; }

        public bool Posthumous { get; internal set; }
    }

    /// <summary>Hito del mando con sus grados o su mención de campaña.</summary>
    public sealed class MilestoneRow
    {
        public string Id { get; internal set; } = string.Empty;

        public string Name { get; internal set; } = string.Empty;

        public MilestoneScope Scope { get; internal set; }

        /// <summary>"GRADO II DE III" · "SIN GRADO" · "GANADA EN 2 CAMPAÑAS".</summary>
        public string TierText { get; internal set; } = string.Empty;

        /// <summary>"38.500 DE 100.000 CARTUCHOS FABRICADOS EN EL SERVICIO".</summary>
        public string ValueText { get; internal set; } = string.Empty;

        public double Fill { get; internal set; }

        /// <summary>"CADENCIA DE LAS LÍNEAS +1 % POR GRADO · EN VIGOR × 2".</summary>
        public string LegendText { get; internal set; } = string.Empty;

        /// <summary>"SIGUIENTE GRADO: 2 EXPEDIENTES" · "TODOS LOS GRADOS ALCANZADOS" · "MENCIÓN: 2 EXPEDIENTES".</summary>
        public string RewardText { get; internal set; } = string.Empty;

        /// <summary>Hito de campaña: "SIN PERDER NINGÚN SECTOR: SE CUMPLE (0 DE 0)".</summary>
        public string GuardText { get; internal set; } = string.Empty;

        /// <summary>Grado o mención alcanzados en esta campaña.</summary>
        public bool ReachedNow { get; internal set; }

        public bool Maxed { get; internal set; }

        /// <summary>Hito de campaña ya fuera de alcance: la condición se ha pasado.</summary>
        public bool Broken { get; internal set; }
    }

    /// <summary>
    /// Pestaña HONORES (0.0.64): Junta de Recompensas con el cupo de cada condecoración, las propuestas en el orden de la
    /// junta con CONCEDER, RESERVAR y DESESTIMAR, los condecorados de la campaña con su suerte y la moral que dan, el libro
    /// de hitos del mando con sus grados y menciones, el libro de honor de todas las campañas, el diario y los totales.
    /// Solo lee el estado; las órdenes se cursan con <see cref="HonourOrderCommand"/>.
    /// </summary>
    public sealed class HonoursModel
    {
        public const int MaxProposalRows = 16;

        public const int MaxDecorationRows = 16;

        public const int MaxRollRows = 12;

        public const int MaxJournalRows = 8;

        private readonly List<HonourQuotaRow> _quotas = new List<HonourQuotaRow>();
        private readonly List<HonourProposalRow> _proposals = new List<HonourProposalRow>();
        private readonly List<DecorationRow> _decorations = new List<DecorationRow>();
        private readonly List<MilestoneRow> _milestones = new List<MilestoneRow>();
        private readonly List<string> _roll = new List<string>();
        private readonly List<string> _journal = new List<string>();
        private readonly List<HonourProposal> _order = new List<HonourProposal>();
        private readonly RefreshGate _gate = new RefreshGate();
        private readonly TextComposer _text = new TextComposer(256);
        private readonly Dictionary<HonourDefinition, int> _left = new Dictionary<HonourDefinition, int>();

        public bool Visible { get; private set; }

        /// <summary>"JUNTA DE RECOMPENSAS · CAMPAÑA 2 · PRÓXIMA JUNTA D+3 19:00".</summary>
        public string HeaderText { get; private set; } = string.Empty;

        /// <summary>"CONCEDIDAS EN LA CAMPAÑA 5 · PROPUESTAS PENDIENTES 3 (1 RESERVADA) · CONDECORADOS EN SERVICIO: 6 DEL FRENTE Y 2 DE RETAGUARDIA".</summary>
        public string SummaryText { get; private set; } = string.Empty;

        /// <summary>"MORAL DE LOS CONDECORADOS: +14 EN 4 ESCUADRAS (TOPE 8 POR ESCUADRA) · +4 EN LA RETAGUARDIA (TOPE 6)".</summary>
        public string MoraleText { get; private set; } = string.Empty;

        /// <summary>"LIBRO DE HITOS: 4 DE 18 GRADOS DE SERVICIO · 1 MENCIÓN DE CAMPAÑA · 7 EXPEDIENTES INGRESADOS (3 EN ESTA CAMPAÑA)".</summary>
        public string MilestonesText { get; private set; } = string.Empty;

        /// <summary>"CONCEDIDAS EN TODAS LAS CAMPAÑAS 21 · A TÍTULO PÓSTUMO 2 · CONDECORADOS CAÍDOS 3 · HEREDADAS CON EL CUADRO 4".</summary>
        public string TotalsText { get; private set; } = string.Empty;

        /// <summary>Respuesta a la última orden, la escribe el host.</summary>
        public string Feedback { get; set; } = string.Empty;

        public IReadOnlyList<HonourQuotaRow> Quotas => _quotas;

        public IReadOnlyList<HonourProposalRow> Proposals => _proposals;

        public IReadOnlyList<DecorationRow> Decorations => _decorations;

        public IReadOnlyList<MilestoneRow> Milestones => _milestones;

        public IReadOnlyList<string> Roll => _roll;

        public IReadOnlyList<string> Journal => _journal;

        public void Refresh(GameManager game)
        {
            HonoursState s;
            if (game == null || !game.Context.Services.TryGet(out s) || !s.Configured)
            {
                Visible = false;
                _quotas.Clear();
                _proposals.Clear();
                _decorations.Clear();
                _milestones.Clear();
                _roll.Clear();
                _journal.Clear();
                _gate.Reset();
                return;
            }

            Visible = true;
            // Puerta de refresco (0.0.90): la junta, la guarnición, la retaguardia y los contadores de los hitos.
            _gate.Begin(game);
            _gate.Add(s.Revision);
            _gate.Add(s.Now);
            _gate.Add(s.Garrison.Revision);
            _gate.Add(s.Rear != null ? s.Rear.Revision : -1);
            _gate.Watch(game.Context.Counters);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            Compositions++;
            TextComposer t = _text;
            long now = Math.Max(0, s.Now);
            HeaderText = HonoursState.AddWhen(t.Begin().Add("JUNTA DE RECOMPENSAS · CAMPAÑA ").Add(s.Campaign).Add(" · PRÓXIMA JUNTA "), s.NextJunta(now)).Text(HeaderText);
            int held = s.HeldCount(), front = s.Serving(HonourSide.Front), rear = s.Serving(HonourSide.Rear);
            t.Begin().Add("CONCEDIDAS EN LA CAMPAÑA ").Add(s.CampaignAwarded).Add(" · PROPUESTAS PENDIENTES ").Add(s.Proposals.Count);
            if (held > 0) t.Add(" (").Add(held).Add(held == 1 ? " RESERVADA)" : " RESERVADAS)");
            SummaryText = t.Add(" · CONDECORADOS EN SERVICIO: ").Add(front).Add(" DEL FRENTE Y ").Add(rear).Add(" DE RETAGUARDIA").Text(SummaryText);
            FillQuotas(s);
            FillProposals(s);
            FillDecorations(s);
            FillMilestones(s);
            int mentions = s.MentionsTotal();
            t.Begin();
            if (!s.BookOpen) t.Add("EL LIBRO DE HITOS SE ABRE CON EL PRIMER REPLIEGUE ESTRATÉGICO: LOS GRADOS SE INSCRIBEN AL ABRIR LA CAMPAÑA 2 · ");
            t.Add("LIBRO DE HITOS: ").Add(s.TiersReached()).Add(" DE ").Add(s.TiersTotal()).Add(" GRADOS DE SERVICIO · ").Add(mentions)
                .Add(mentions == 1 ? " MENCIÓN DE CAMPAÑA" : " MENCIONES DE CAMPAÑA").Add(" · ");
            HonoursState.AddNumber(t, s.TotalReward).Add(" EXPEDIENTES INGRESADOS (");
            MilestonesText = HonoursState.AddNumber(t, s.CampaignReward).Add(" EN ESTA CAMPAÑA)").Text(MilestonesText);
            TotalsText = t.Begin().Add("CONCEDIDAS EN TODAS LAS CAMPAÑAS ").Add(s.TotalAwarded).Add(" · A TÍTULO PÓSTUMO ").Add(s.TotalPosthumous)
                .Add(" · CONDECORADOS CAÍDOS ").Add(s.FallenDecorated).Add(" · HEREDADAS CON EL CUADRO ").Add(s.Inherited).Text(TotalsText);
            int roll = 0;
            for (int i = 0; i < s.Roll.Count && roll < MaxRollRows; i++)
            {
                HonourRollEntry e = s.Roll[i];
                t.Begin().Add(e.Abbr).Add(" · ").Add(e.Name);
                if (e.Posthumous) t.Add(" · A TÍTULO PÓSTUMO");
                HonoursState.AddWhen(t.Add(" · CAMPAÑA ").Add(e.Campaign).Add(", "), e.Minute);
                if (e.Citation.Length > 0) t.Add(" · ").Add(e.Citation);
                Put(_roll, roll++, t);
            }

            Trim(_roll, roll);
            int journal = 0;
            for (int i = 0; i < s.Journal.Count && i < MaxJournalRows; i++) Put(_journal, journal++, HonoursState.AddWhen(t.Begin(), s.Journal[i].Minute).Add(" · ").Add(s.Journal[i].Text));
            Trim(_journal, journal);
        }

        /// <summary>Veces que el panel ha recompuesto sus textos (0.0.90): la cadena que dice lo mismo ya no cambia.</summary>
        public int Compositions { get; private set; }

        private static void Put(List<string> list, int i, TextComposer t)
        {
            if (i < list.Count) list[i] = t.Text(list[i]);
            else list.Add(t.ToString());
        }

        private static void Trim<T>(List<T> list, int n)
        {
            if (list.Count > n) list.RemoveRange(n, list.Count - n);
        }

        private void FillQuotas(HonoursState s)
        {
            TextComposer t = _text;
            while (_quotas.Count < s.Medals.Count) _quotas.Add(new HonourQuotaRow());
            Trim(_quotas, s.Medals.Count);
            for (int i = 0; i < s.Medals.Count; i++)
            {
                HonourDefinition m = s.Medals[i];
                HonourQuotaRow r = _quotas[i];
                int awarded = s.AwardedOf(m), pending = s.PendingOf(m);
                r.Abbr = m.Abbr;
                r.Name = m.Name;
                r.Automatic = m.Automatic;
                if (m.Automatic) t.Begin().Add("POR DERECHO · ").Add(awarded).Add(awarded == 1 ? " CONCEDIDA" : " CONCEDIDAS");
                else t.Begin().Add(awarded).Add(" DE ").Add(m.Quota).Add(" CONCEDIDAS · ").Add(pending).Add(pending == 1 ? " PROPUESTA" : " PROPUESTAS");
                r.Text = t.Text(r.Text);
                AddRule(t.Begin(), m);
                if (m.Morale > 0) HonoursState.AddNumber(t.Add(" · MORAL +"), m.Morale).Add(m.Side == HonourSide.Front ? " A SU ESCUADRA" : " A LA RETAGUARDIA");
                r.RuleText = t.Text(r.RuleText);
                r.Fill = m.Automatic || m.Quota <= 0 ? 0 : Math.Min(1, (double)awarded / m.Quota);
                r.Spent = !m.Automatic && s.QuotaLeft(m) <= 0;
            }
        }

        /// <summary>Lo que exige una condecoración: "15 COMBATES EN LÍNEA", "JEFE DE ESCUADRA EN POSICIÓN AL RECHAZAR UNA HORDA"…</summary>
        private static TextComposer AddRule(TextComposer into, HonourDefinition m)
        {
            switch (m.Deed)
            {
                case HonourDeed.Engagements: return HonoursState.AddNumber(into, m.Threshold).Add(" COMBATES EN LÍNEA");
                case HonourDeed.Horde: return into.Add("JEFE DE ESCUADRA EN POSICIÓN AL RECHAZAR UNA HORDA");
                case HonourDeed.Wounded: return into.Add("HERIDO EN COMBATE QUE VUELVE AL SERVICIO");
                default: return HonoursState.AddNumber(into, m.Threshold).Add(" DÍAS EN SU OFICIO");
            }
        }

        private void FillProposals(HonoursState s)
        {
            TextComposer t = _text;
            s.InOrder(_order);
            _left.Clear();
            for (int i = 0; i < s.Medals.Count; i++) _left[s.Medals[i]] = s.QuotaLeft(s.Medals[i]);
            int n = 0;
            for (int i = 0; i < _order.Count; i++)
            {
                HonourProposal p = _order[i];
                int quota = _left[p.Medal];
                bool inQuota = !p.Held && quota > 0;
                if (inQuota) _left[p.Medal] = quota - 1;
                if (n >= MaxProposalRows) continue;
                if (n == _proposals.Count) _proposals.Add(new HonourProposalRow());
                HonourProposalRow r = _proposals[n++];
                t.Begin();
                if (p.Held) t.Add("RESERVADA POR EL MANDO");
                else if (inQuota) RearPersonnelState.AddClock(t.Add("CONCEDIDA EN LA JUNTA DE LAS "), s.Board.Minute);
                else t.Add(s.QuotaLeft(p.Medal) <= 0 ? "SIN CUPO EN LA CAMPAÑA" : "QUEDA FUERA DEL CUPO");
                if (p.Medal.Side == HonourSide.Front && s.Garrison.BySerial(p.Serial) == null) t.Add(" · NO FIGURA EN LA GUARNICIÓN");
                bool can = s.QuotaLeft(p.Medal) > 0;
                r.Id = p.Id;
                r.Abbr = p.Medal.Abbr;
                r.Name = p.Name;
                r.Detail = p.Detail;
                r.Citation = p.Citation;
                r.StatusText = t.Text(r.StatusText);
                r.RaisedText = HonoursState.AddWhen(t.Begin().Add("PROPUESTA "), p.Raised).Add(" · ").Add(p.Medal.Name).Text(r.RaisedText);
                r.Held = p.Held;
                r.InQuota = inQuota;
                r.CanAward = can;
                r.AwardReason = can ? string.Empty : t.Begin().Add("SIN CUPO DE ").Add(p.Medal.Abbr).Add(" EN LA CAMPAÑA").Text(r.AwardReason);
                r.HoldLabel = p.Held ? "LEVANTAR RESERVA" : "RESERVAR";
            }

            Trim(_proposals, n);
        }

        private void FillDecorations(HonoursState s)
        {
            TextComposer t = _text;
            int n = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = s.Decorations.Count - 1; i >= 0 && n < MaxDecorationRows; i--)
                {
                    Decoration d = s.Decorations[i];
                    if (d.Serving != (pass == 0)) continue;
                    if (n == _decorations.Count) _decorations.Add(new DecorationRow());
                    DecorationRow r = _decorations[n++];
                    r.Abbr = d.Medal.Abbr;
                    r.Name = d.Name;
                    r.Detail = d.Detail;
                    r.Citation = d.Citation;
                    HonoursState.AddWhen(t.Begin().Add("CAMPAÑA ").Add(d.Campaign).Add(" · "), d.Minute);
                    if (d.Inherited) t.Add(" · HEREDADA CON EL CUADRO");
                    else if (d.Posthumous) t.Add(" · A TÍTULO PÓSTUMO");
                    r.WhenText = t.Text(r.WhenText);
                    r.StatusText = AddStatus(t.Begin(), s, d).Text(r.StatusText);
                    r.Fate = d.Fate;
                    r.Inherited = d.Inherited;
                    r.Posthumous = d.Posthumous;
                }
            }

            Trim(_decorations, n);
        }

        /// <summary>Suerte de un condecorado: "EN SERVICIO · MORAL +3 A A1", "MUERTO EN COMBATE · D+3 19:00"…</summary>
        private static TextComposer AddStatus(TextComposer into, HonoursState s, Decoration d)
        {
            if (!d.Serving)
            {
                into.Add(HonoursState.FateText(d.Fate));
                return d.FateAt >= 0 ? HonoursState.AddWhen(into.Add(" · "), d.FateAt) : into;
            }

            into.Add("EN SERVICIO");
            if (d.Medal.Morale <= 0) return into;
            if (d.Medal.Side == HonourSide.Front)
            {
                Soldier x = s.Garrison.BySerial(d.Serial);
                return x != null && x.Squad != null
                    ? HonoursState.AddNumber(into.Add(" · MORAL +"), d.Medal.Morale).Add(" A ").Add(x.Squad.Callsign)
                    : into.Add(" · FUERA DE ESCUADRA");
            }

            return HonoursState.AddNumber(into.Add(" · MORAL +"), d.Medal.Morale).Add(" A LA RETAGUARDIA");
        }

        private void FillMilestones(HonoursState s)
        {
            TextComposer t = _text;
            double squads = 0;
            int decorated = 0;
            for (int i = 0; i < s.Garrison.Squads.Count; i++)
            {
                double h = s.SquadHonour(s.Garrison.Squads[i]);
                if (h <= 1e-9) continue;
                squads += h;
                decorated++;
            }

            HonoursState.AddNumber(t.Begin().Add("MORAL DE LOS CONDECORADOS: +"), squads).Add(" EN ").Add(decorated).Add(decorated == 1 ? " ESCUADRA" : " ESCUADRAS").Add(" (TOPE ");
            HonoursState.AddNumber(HonoursState.AddNumber(t, s.Board.SquadCap).Add(" POR ESCUADRA) · +"), s.RearHonour()).Add(" EN LA RETAGUARDIA (TOPE ");
            MoraleText = HonoursState.AddNumber(t, s.Board.RearCap).Add(')').Text(MoraleText);
            while (_milestones.Count < s.Milestones.Count) _milestones.Add(new MilestoneRow());
            Trim(_milestones, s.Milestones.Count);
            for (int i = 0; i < s.Milestones.Count; i++)
            {
                MilestoneProgress m = s.Milestones[i];
                HonourDefinition d = m.Definition;
                double value = s.ValueOf(m);
                MilestoneRow row = _milestones[i];
                row.Id = d.Id;
                row.Name = d.Name;
                row.Scope = d.Scope;
                row.Maxed = m.Maxed;
                row.ReachedNow = false;
                row.Broken = false;
                if (d.Scope == MilestoneScope.Service)
                {
                    HonourTier next = m.Next;
                    double from = m.Tier > 0 ? d.Tiers[m.Tier - 1].At : 0;
                    row.TierText = m.Tier > 0
                        ? HonoursState.AddRoman(HonoursState.AddRoman(t.Begin().Add("GRADO "), m.Tier).Add(" DE "), d.Tiers.Count).Text(row.TierText)
                        : "SIN GRADO";
                    HonoursState.AddNumber(t.Begin(), value);
                    if (next != null) HonoursState.AddNumber(t.Add(" DE "), next.At);
                    row.ValueText = t.Add(' ').Add(d.Label).Add(" EN EL SERVICIO").Text(row.ValueText);
                    row.Fill = next != null ? Math.Max(0, Math.Min(1, (value - from) / Math.Max(1e-9, next.At - from))) : 1;
                    if (d.Legend.Length == 0) row.LegendText = string.Empty;
                    else if (m.Tier > 0) row.LegendText = t.Begin().Add(d.Legend).Add(" · EN VIGOR × ").Add(m.Tier).Text(row.LegendText);
                    else row.LegendText = t.Begin().Add(d.Legend).Add(" · SIN EFECTO AÚN").Text(row.LegendText);
                    if (!s.BookOpen && next != null && value >= next.At - 1e-9) row.RewardText = "GRADO CUMPLIDO: SE INSCRIBE CON EL PRIMER REPLIEGUE";
                    else if (next == null) row.RewardText = "TODOS LOS GRADOS ALCANZADOS";
                    else row.RewardText = HonoursState.AddNumber(t.Begin().Add("SIGUIENTE GRADO: "), next.Reward).Add(next.Reward == 1 ? " EXPEDIENTE" : " EXPEDIENTES").Text(row.RewardText);
                    row.GuardText = string.Empty;
                    for (int k = 0; k < m.Tier; k++) if (m.TierCampaigns[k] == s.Campaign) row.ReachedNow = true;
                }
                else
                {
                    HonourTier tier = d.Tiers[0];
                    bool holds = s.GuardHolds(m);
                    if (m.EarnedNow) row.TierText = "MENCIÓN GANADA EN ESTA CAMPAÑA";
                    else if (m.Earned > 0) row.TierText = t.Begin().Add("GANADA EN ").Add(m.Earned).Add(m.Earned == 1 ? " CAMPAÑA" : " CAMPAÑAS").Text(row.TierText);
                    else row.TierText = "SIN MENCIÓN";
                    HonoursState.AddNumber(HonoursState.AddNumber(t.Begin(), Math.Min(value, tier.At)).Add(" DE "), tier.At);
                    row.ValueText = t.Add(' ').Add(d.Label).Text(row.ValueText);
                    row.Fill = Math.Max(0, Math.Min(1, value / Math.Max(1e-9, tier.At)));
                    row.LegendText = string.Empty;
                    HonoursState.AddNumber(t.Begin().Add("MENCIÓN: "), tier.Reward).Add(tier.Reward == 1 ? " EXPEDIENTE" : " EXPEDIENTES");
                    if (!s.BookOpen) t.Add(" · DESDE LA CAMPAÑA 2");
                    row.RewardText = t.Text(row.RewardText);
                    if (d.Guard.Length == 0) row.GuardText = string.Empty;
                    else
                    {
                        t.Begin().Add(d.GuardLabel).Add(": ").Add(m.EarnedNow ? "CUMPLIDA" : holds ? "SE CUMPLE" : "NO SE CUMPLE").Add(" (");
                        row.GuardText = HonoursState.AddNumber(HonoursState.AddNumber(t, s.GuardOf(m)).Add(" DE "), d.GuardMax).Add(')').Text(row.GuardText);
                    }

                    row.ReachedNow = m.EarnedNow;
                    row.Broken = !m.EarnedNow && !holds;
                }
            }
        }

        public HonourProposalRow Find(int id)
        {
            for (int i = 0; i < _proposals.Count; i++) if (_proposals[i].Id == id) return _proposals[i];
            return null;
        }

        public static HonourOrderCommand Order(GameManager game, HonourProposalRow row, HonourAction action)
        {
            if (game == null || row == null) return null;
            var c = new HonourOrderCommand(row.Id, action);
            game.Enqueue(c);
            return c;
        }
    }
}
