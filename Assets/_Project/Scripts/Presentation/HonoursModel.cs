using System;
using System.Collections.Generic;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Honours;
using Retaguardia.Core;
using Retaguardia.Data.Definitions;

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
            // Puerta de refresco (0.0.85): la junta, la guarnición, la retaguardia y los contadores de los hitos.
            _gate.Begin(game);
            _gate.Add(s.Revision);
            _gate.Add(s.Now);
            _gate.Add(s.Garrison.Revision);
            _gate.Add(s.Rear != null ? s.Rear.Revision : -1);
            _gate.Watch(game.Context.Counters);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            long now = Math.Max(0, s.Now);
            HeaderText = "JUNTA DE RECOMPENSAS · CAMPAÑA " + s.Campaign + " · PRÓXIMA JUNTA " + HonoursState.When(s.NextJunta(now));
            int held = s.HeldCount(), front = s.Serving(HonourSide.Front), rear = s.Serving(HonourSide.Rear);
            SummaryText = "CONCEDIDAS EN LA CAMPAÑA " + s.CampaignAwarded + " · PROPUESTAS PENDIENTES " + s.Proposals.Count
                          + (held > 0 ? " (" + held + (held == 1 ? " RESERVADA)" : " RESERVADAS)") : string.Empty)
                          + " · CONDECORADOS EN SERVICIO: " + front + " DEL FRENTE Y " + rear + " DE RETAGUARDIA";
            FillQuotas(s);
            FillProposals(s);
            FillDecorations(s);
            FillMilestones(s);
            int mentions = s.MentionsTotal();
            MilestonesText = (s.BookOpen ? string.Empty : "EL LIBRO DE HITOS SE ABRE CON EL PRIMER REPLIEGUE ESTRATÉGICO: LOS GRADOS SE INSCRIBEN AL ABRIR LA CAMPAÑA 2 · ")
                             + "LIBRO DE HITOS: " + s.TiersReached() + " DE " + s.TiersTotal() + " GRADOS DE SERVICIO · " + mentions
                             + (mentions == 1 ? " MENCIÓN DE CAMPAÑA" : " MENCIONES DE CAMPAÑA") + " · " + HonoursState.Number(s.TotalReward)
                             + " EXPEDIENTES INGRESADOS (" + HonoursState.Number(s.CampaignReward) + " EN ESTA CAMPAÑA)";
            TotalsText = "CONCEDIDAS EN TODAS LAS CAMPAÑAS " + s.TotalAwarded + " · A TÍTULO PÓSTUMO " + s.TotalPosthumous + " · CONDECORADOS CAÍDOS "
                         + s.FallenDecorated + " · HEREDADAS CON EL CUADRO " + s.Inherited;
            _roll.Clear();
            for (int i = 0; i < s.Roll.Count && _roll.Count < MaxRollRows; i++)
            {
                HonourRollEntry e = s.Roll[i];
                _roll.Add(e.Abbr + " · " + e.Name + (e.Posthumous ? " · A TÍTULO PÓSTUMO" : string.Empty) + " · CAMPAÑA " + e.Campaign + ", "
                          + HonoursState.When(e.Minute) + (e.Citation.Length > 0 ? " · " + e.Citation : string.Empty));
            }

            _journal.Clear();
            for (int i = 0; i < s.Journal.Count && i < MaxJournalRows; i++) _journal.Add(HonoursState.When(s.Journal[i].Minute) + " · " + s.Journal[i].Text);
        }

        private void FillQuotas(HonoursState s)
        {
            _quotas.Clear();
            for (int i = 0; i < s.Medals.Count; i++)
            {
                HonourDefinition m = s.Medals[i];
                int awarded = s.AwardedOf(m), pending = s.PendingOf(m);
                _quotas.Add(new HonourQuotaRow
                {
                    Abbr = m.Abbr,
                    Name = m.Name,
                    Automatic = m.Automatic,
                    Text = m.Automatic
                        ? "POR DERECHO · " + awarded + (awarded == 1 ? " CONCEDIDA" : " CONCEDIDAS")
                        : awarded + " DE " + m.Quota + " CONCEDIDAS · " + pending + (pending == 1 ? " PROPUESTA" : " PROPUESTAS"),
                    RuleText = Rule(m) + (m.Morale > 0 ? " · MORAL +" + HonoursState.Number(m.Morale) + (m.Side == HonourSide.Front ? " A SU ESCUADRA" : " A LA RETAGUARDIA") : string.Empty),
                    Fill = m.Automatic || m.Quota <= 0 ? 0 : Math.Min(1, (double)awarded / m.Quota),
                    Spent = !m.Automatic && s.QuotaLeft(m) <= 0,
                });
            }
        }

        private static string Rule(HonourDefinition m)
        {
            switch (m.Deed)
            {
                case HonourDeed.Engagements: return HonoursState.Number(m.Threshold) + " COMBATES EN LÍNEA";
                case HonourDeed.Horde: return "JEFE DE ESCUADRA EN POSICIÓN AL RECHAZAR UNA HORDA";
                case HonourDeed.Wounded: return "HERIDO EN COMBATE QUE VUELVE AL SERVICIO";
                default: return HonoursState.Number(m.Threshold) + " DÍAS EN SU OFICIO";
            }
        }

        private void FillProposals(HonoursState s)
        {
            _proposals.Clear();
            s.InOrder(_order);
            var left = new Dictionary<HonourDefinition, int>();
            for (int i = 0; i < s.Medals.Count; i++) left[s.Medals[i]] = s.QuotaLeft(s.Medals[i]);
            string junta = "CONCEDIDA EN LA JUNTA DE LAS " + Clock(s.Board.Minute);
            for (int i = 0; i < _order.Count; i++)
            {
                HonourProposal p = _order[i];
                int quota = left[p.Medal];
                bool inQuota = !p.Held && quota > 0;
                if (inQuota) left[p.Medal] = quota - 1;
                string status = p.Held ? "RESERVADA POR EL MANDO" : inQuota ? junta : s.QuotaLeft(p.Medal) <= 0 ? "SIN CUPO EN LA CAMPAÑA" : "QUEDA FUERA DEL CUPO";
                if (p.Medal.Side == HonourSide.Front && s.Garrison.BySerial(p.Serial) == null) status += " · NO FIGURA EN LA GUARNICIÓN";
                if (_proposals.Count >= MaxProposalRows) continue;
                bool can = s.QuotaLeft(p.Medal) > 0;
                _proposals.Add(new HonourProposalRow
                {
                    Id = p.Id,
                    Abbr = p.Medal.Abbr,
                    Name = p.Name,
                    Detail = p.Detail,
                    Citation = p.Citation,
                    RaisedText = "PROPUESTA " + HonoursState.When(p.Raised) + " · " + p.Medal.Name,
                    StatusText = status,
                    Held = p.Held,
                    InQuota = inQuota,
                    CanAward = can,
                    AwardReason = can ? string.Empty : "SIN CUPO DE " + p.Medal.Abbr + " EN LA CAMPAÑA",
                    HoldLabel = p.Held ? "LEVANTAR RESERVA" : "RESERVAR",
                });
            }
        }

        private void FillDecorations(HonoursState s)
        {
            _decorations.Clear();
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = s.Decorations.Count - 1; i >= 0 && _decorations.Count < MaxDecorationRows; i--)
                {
                    Decoration d = s.Decorations[i];
                    if (d.Serving != (pass == 0)) continue;
                    _decorations.Add(new DecorationRow
                    {
                        Abbr = d.Medal.Abbr,
                        Name = d.Name,
                        Detail = d.Detail,
                        Citation = d.Citation,
                        WhenText = "CAMPAÑA " + d.Campaign + " · " + HonoursState.When(d.Minute)
                                   + (d.Inherited ? " · HEREDADA CON EL CUADRO" : d.Posthumous ? " · A TÍTULO PÓSTUMO" : string.Empty),
                        StatusText = Status(s, d),
                        Fate = d.Fate,
                        Inherited = d.Inherited,
                        Posthumous = d.Posthumous,
                    });
                }
            }
        }

        private static string Status(HonoursState s, Decoration d)
        {
            if (!d.Serving) return HonoursState.FateText(d.Fate) + (d.FateAt >= 0 ? " · " + HonoursState.When(d.FateAt) : string.Empty);
            string text = "EN SERVICIO";
            if (d.Medal.Morale <= 0) return text;
            if (d.Medal.Side == HonourSide.Front)
            {
                Soldier x = s.Garrison.BySerial(d.Serial);
                return x != null && x.Squad != null ? text + " · MORAL +" + HonoursState.Number(d.Medal.Morale) + " A " + x.Squad.Callsign : text + " · FUERA DE ESCUADRA";
            }

            return text + " · MORAL +" + HonoursState.Number(d.Medal.Morale) + " A LA RETAGUARDIA";
        }

        private void FillMilestones(HonoursState s)
        {
            _milestones.Clear();
            double squads = 0;
            int decorated = 0;
            for (int i = 0; i < s.Garrison.Squads.Count; i++)
            {
                double h = s.SquadHonour(s.Garrison.Squads[i]);
                if (h <= 1e-9) continue;
                squads += h;
                decorated++;
            }

            MoraleText = "MORAL DE LOS CONDECORADOS: +" + HonoursState.Number(squads) + " EN " + decorated + (decorated == 1 ? " ESCUADRA" : " ESCUADRAS") + " (TOPE "
                         + HonoursState.Number(s.Board.SquadCap) + " POR ESCUADRA) · +" + HonoursState.Number(s.RearHonour()) + " EN LA RETAGUARDIA (TOPE "
                         + HonoursState.Number(s.Board.RearCap) + ")";
            for (int i = 0; i < s.Milestones.Count; i++)
            {
                MilestoneProgress m = s.Milestones[i];
                HonourDefinition d = m.Definition;
                double value = s.ValueOf(m);
                var row = new MilestoneRow { Id = d.Id, Name = d.Name, Scope = d.Scope, Maxed = m.Maxed };
                if (d.Scope == MilestoneScope.Service)
                {
                    HonourTier next = m.Next;
                    double from = m.Tier > 0 ? d.Tiers[m.Tier - 1].At : 0;
                    row.TierText = m.Tier > 0 ? "GRADO " + HonoursState.Roman(m.Tier) + " DE " + HonoursState.Roman(d.Tiers.Count) : "SIN GRADO";
                    row.ValueText = next != null
                        ? HonoursState.Number(value) + " DE " + HonoursState.Number(next.At) + " " + d.Label + " EN EL SERVICIO"
                        : HonoursState.Number(value) + " " + d.Label + " EN EL SERVICIO";
                    row.Fill = next != null ? Math.Max(0, Math.Min(1, (value - from) / Math.Max(1e-9, next.At - from))) : 1;
                    row.LegendText = d.Legend.Length > 0 ? d.Legend + (m.Tier > 0 ? " · EN VIGOR × " + m.Tier : " · SIN EFECTO AÚN") : string.Empty;
                    row.RewardText = !s.BookOpen && next != null && value >= next.At - 1e-9
                        ? "GRADO CUMPLIDO: SE INSCRIBE CON EL PRIMER REPLIEGUE"
                        : next != null ? "SIGUIENTE GRADO: " + HonoursState.Number(next.Reward) + (next.Reward == 1 ? " EXPEDIENTE" : " EXPEDIENTES") : "TODOS LOS GRADOS ALCANZADOS";
                    for (int k = 0; k < m.Tier; k++) if (m.TierCampaigns[k] == s.Campaign) row.ReachedNow = true;
                }
                else
                {
                    HonourTier t = d.Tiers[0];
                    bool holds = s.GuardHolds(m);
                    row.TierText = m.EarnedNow ? "MENCIÓN GANADA EN ESTA CAMPAÑA" : m.Earned > 0 ? "GANADA EN " + m.Earned + (m.Earned == 1 ? " CAMPAÑA" : " CAMPAÑAS") : "SIN MENCIÓN";
                    row.ValueText = HonoursState.Number(Math.Min(value, t.At)) + " DE " + HonoursState.Number(t.At) + " " + d.Label;
                    row.Fill = Math.Max(0, Math.Min(1, value / Math.Max(1e-9, t.At)));
                    row.RewardText = "MENCIÓN: " + HonoursState.Number(t.Reward) + (t.Reward == 1 ? " EXPEDIENTE" : " EXPEDIENTES")
                                     + (s.BookOpen ? string.Empty : " · DESDE LA CAMPAÑA 2");
                    row.GuardText = d.Guard.Length > 0
                        ? d.GuardLabel + ": " + (m.EarnedNow ? "CUMPLIDA" : holds ? "SE CUMPLE" : "NO SE CUMPLE") + " (" + HonoursState.Number(s.GuardOf(m)) + " DE "
                          + HonoursState.Number(d.GuardMax) + ")"
                        : string.Empty;
                    row.ReachedNow = m.EarnedNow;
                    row.Broken = !m.EarnedNow && !holds;
                }

                _milestones.Add(row);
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

        private static string Clock(int minute) => (minute / 60).ToString("00") + (minute % 60).ToString("00");
    }
}
