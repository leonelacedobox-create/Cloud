using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy.Personnel;
using Retaguardia.Progression.Opening;

namespace Retaguardia.Presentation
{
    /// <summary>Estado de un hito de apertura frente a su ventana de referencia.</summary>
    public enum OpeningMark
    {
        /// <summary>Sin alcanzar y aún dentro de plazo.</summary>
        Pending = 0,

        /// <summary>Alcanzado dentro de la ventana o antes.</summary>
        OnTime = 1,

        /// <summary>Alcanzado después de la ventana.</summary>
        Late = 2,

        /// <summary>Sin alcanzar con la ventana ya vencida.</summary>
        Overdue = 3,
    }

    /// <summary>Un hito de apertura (0.0.86).</summary>
    public sealed class OpeningMilestoneRow
    {
        public string Abbr { get; internal set; } = string.Empty;

        public string Name { get; internal set; } = string.Empty;

        /// <summary>"T+15:22" (horas y minutos de campaña desde el inicio; a x1, minutos y segundos reales) o "—".</summary>
        public string WhenText { get; internal set; } = string.Empty;

        /// <summary>"REF. T+10:00 A T+18:00".</summary>
        public string WindowText { get; internal set; } = string.Empty;

        public OpeningMark Mark { get; internal set; }

        public string Description { get; internal set; } = string.Empty;
    }

    /// <summary>
    /// Modelo del PLAN DE APERTURA en la pestaña MANDO (0.0.86): fase en curso con el apoyo de la reserva del Alto Mando,
    /// la fase siguiente con su hora, su requisito y su avance, la tabla de fases, los hitos de apertura con su minuto y su
    /// ventana de referencia, y el diario del plan. Solo lee <see cref="OpeningState"/>.
    /// </summary>
    public sealed class OpeningModel
    {
        public const int MaxJournalRows = 6;

        private readonly List<OpeningMilestoneRow> _milestones = new List<OpeningMilestoneRow>();
        private readonly List<string> _stages = new List<string>();
        private readonly List<string> _journal = new List<string>();
        private long _revision = -1;
        private long _minute = -1;

        public bool Visible { get; private set; }

        /// <summary>"PLAN DE APERTURA · FASE 2/4 RELEVO PARCIAL" o "PLAN DE APERTURA · PENDIENTE DEL ENLACE".</summary>
        public string HeaderText { get; private set; } = string.Empty;

        /// <summary>"APOYO DE LA RESERVA: CONSUMO DE LOS PUESTOS −40 %, PRESIÓN ENEMIGA −20 %" o el estado sin apoyo.</summary>
        public string SupportText { get; private set; } = string.Empty;

        /// <summary>Fase siguiente con su hora y lo que falta, o el cierre del plan.</summary>
        public string NextText { get; private set; } = string.Empty;

        /// <summary>Avance de la fase siguiente en [0, 1] (tiempo y requisito; el menor de los dos).</summary>
        public double NextProgress { get; private set; }

        /// <summary>La fase siguiente espera un requisito que no se cumple a su hora.</summary>
        public bool Waiting { get; private set; }

        /// <summary>Plan concluido (responsabilidad plena).</summary>
        public bool Concluded { get; private set; }

        /// <summary>"HITOS 6/8 · 6 EN PLAZO".</summary>
        public string MilestoneSummary { get; private set; } = string.Empty;

        public IReadOnlyList<OpeningMilestoneRow> Milestones => _milestones;

        /// <summary>Tabla de fases: "▶ RELEVO PARCIAL · DESDE D+1 03:22 · CONSUMO −40 %, PRESIÓN −20 %".</summary>
        public IReadOnlyList<string> Stages => _stages;

        public IReadOnlyList<string> Journal => _journal;

        public void Refresh(GameManager game)
        {
            OpeningState s;
            if (game == null || !game.Context.Services.TryGet(out s) || !s.Configured)
            {
                Visible = false;
                _milestones.Clear();
                _stages.Clear();
                _journal.Clear();
                _revision = -1;
                _minute = -1;
                return;
            }

            Visible = true;
            long now = game.Context.Clock.CurrentTime.TotalSeconds / 60;
            if (s.Revision == _revision && now == _minute) return;
            _revision = s.Revision;
            _minute = now;
            long origin = game.Context.Calendar.Start.TotalSeconds / 60;
            OpeningCatalog plan = s.Plan;
            int total = plan.Stages.Count;
            Concluded = s.Concluded;
            Waiting = false;
            NextProgress = 0;
            if (!s.Linked)
            {
                HeaderText = plan.Plan.Name + " · PENDIENTE DEL ENLACE CON LOS SECTORES";
                OpeningDefinition first = plan.Stages[0];
                SupportText = "AL ENLAZAR, LA RESERVA DEL ALTO MANDO CUBRE: " + Legend(game, s, first) + ".";
                NextText = "EL PLAN ENTRA EN VIGOR CON EL CENTRO DE CONTROL DE RUTAS Y EL ENLACE CON LAS GUARNICIONES DEL PERÍMETRO.";
            }
            else
            {
                OpeningDefinition current = s.Current;
                HeaderText = plan.Plan.Name + " · FASE " + (s.Stage + 1).ToString(CultureInfo.InvariantCulture) + "/" + total.ToString(CultureInfo.InvariantCulture)
                    + " " + (current != null ? current.Name : string.Empty);
                SupportText = s.InForce && current != null && current.Effects.Count > 0
                    ? "APOYO DE LA RESERVA: " + Legend(game, s, current) + "."
                    : "SIN APOYO DE LA RESERVA: CONSUMO DE LOS PUESTOS Y PRESIÓN SOBRE LOS ACCESOS DE PLENA CAMPAÑA.";
                OpeningDefinition next = s.Next;
                if (next == null)
                {
                    NextText = "PLAN CONCLUIDO " + RearPersonnelState.When(s.StageSince) + ", " + Elapsed(s.StageSince - s.LinkedAt) + " DESPUÉS DEL ENLACE.";
                    NextProgress = 1;
                }
                else
                {
                    long at = s.DueAt(next);
                    long span = Math.Max(1, at - s.StageSince);
                    double time = Math.Min(1, Math.Max(0, (now - s.StageSince) / (double)span));
                    double requirement = s.ConditionProgress(next, game.Context);
                    NextProgress = Math.Min(time, requirement);
                    Waiting = now >= at && requirement < 1;
                    string text = "SIGUIENTE: " + next.Name + " DESDE " + RearPersonnelState.When(at);
                    text += now < at ? " (EN " + Elapsed(at - now) + ")" : " (VENCIDA)";
                    if (next.Conditions.Count > 0) text += " CON " + next.Requirement + " (" + Percent(requirement) + ")";
                    text += ". " + (next.Effects.Count > 0 ? "EL APOYO QUEDA EN " + Legend(game, s, next) : "LA RESERVA SE RETIRA DEL PERÍMETRO") + ".";
                    NextText = text;
                }
            }

            _stages.Clear();
            for (int i = 0; i < total; i++)
            {
                OpeningDefinition d = plan.Stages[i];
                string mark = !s.Linked ? "·" : i < s.Stage ? "■" : i == s.Stage ? "▶" : "·";
                string when = s.Linked ? "DESDE " + RearPersonnelState.When(s.DueAt(d)) : "ENLACE + " + Elapsed(d.After);
                _stages.Add(mark + " " + d.Name + " · " + when + " · " + (d.Effects.Count > 0 ? Legend(game, s, d) : "SIN APOYO") + (d.Conditions.Count > 0 ? " · CON " + d.Requirement : string.Empty));
            }

            while (_milestones.Count < plan.Milestones.Count) _milestones.Add(new OpeningMilestoneRow());
            while (_milestones.Count > plan.Milestones.Count) _milestones.RemoveAt(_milestones.Count - 1);
            int reached = 0, onTime = 0;
            for (int i = 0; i < plan.Milestones.Count; i++)
            {
                OpeningDefinition d = plan.Milestones[i];
                OpeningMilestoneRow r = _milestones[i];
                long at = s.ReachedAt(i);
                long elapsed = at >= 0 ? at - origin : -1;
                r.Abbr = d.Abbreviation;
                r.Name = d.Name;
                r.Description = d.Description;
                r.WhenText = at >= 0 ? "T+" + Clock(elapsed) : "—";
                r.WindowText = "REF. T+" + Clock(d.From) + " A T+" + Clock(d.To);
                r.Mark = at >= 0 ? (elapsed <= d.To ? OpeningMark.OnTime : OpeningMark.Late) : now - origin > d.To ? OpeningMark.Overdue : OpeningMark.Pending;
                if (at >= 0) reached++;
                if (r.Mark == OpeningMark.OnTime) onTime++;
            }

            MilestoneSummary = "HITOS DE APERTURA " + reached.ToString(CultureInfo.InvariantCulture) + "/" + plan.Milestones.Count.ToString(CultureInfo.InvariantCulture)
                + " · " + onTime.ToString(CultureInfo.InvariantCulture) + " EN PLAZO";
            _journal.Clear();
            for (int i = 0; i < s.Journal.Count && _journal.Count < MaxJournalRows; i++)
            {
                _journal.Add(RearPersonnelState.When(s.Journal[i].Key) + " · " + s.Journal[i].Value);
            }
        }

        /// <summary>"15:22": horas y minutos de campaña (a x1, minutos y segundos reales).</summary>
        public static string Clock(long minutes)
        {
            long m = Math.Max(0, minutes);
            return (m / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (m % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>"12 H", "1 H 30 MIN", "45 MIN".</summary>
        public static string Elapsed(long minutes)
        {
            long m = Math.Max(0, minutes);
            long h = m / 60, r = m % 60;
            if (h == 0) return r.ToString(CultureInfo.InvariantCulture) + " MIN";
            return h.ToString(CultureInfo.InvariantCulture) + " H" + (r > 0 ? " " + r.ToString(CultureInfo.InvariantCulture) + " MIN" : string.Empty);
        }

        private static string Percent(double v) => (Math.Max(0, Math.Min(1, v)) * 100).ToString("0", CultureInfo.InvariantCulture) + " %";

        /// <summary>
        /// Leyenda del apoyo de una fase (0.0.95): la del catálogo con el escenario de referencia; recortada por el escenario
        /// en curso, calculada de sus efectos con los nombres de las reglas del escenario ("CONSUMO DE LOS PUESTOS −45 %").
        /// </summary>
        public static string Legend(GameManager game, OpeningState s, OpeningDefinition stage)
        {
            if (stage == null) return string.Empty;
            double scale = s.SupportScale;
            if (Math.Abs(scale - 1) < 1e-9) return stage.Legend;
            var parts = new List<string>(stage.Effects.Count);
            for (int i = 0; i < stage.Effects.Count; i++)
            {
                StatModifier e = stage.Effects[i].Scaled(scale);
                ScenarioDefinition rule = game.Context.Services.Get<GameCatalog>().Scenarios.RuleFor(e.Stat);
                string name = rule != null ? rule.Name : e.Stat.ToUpperInvariant();
                parts.Add(name + " " + ScenarioCatalog.Signed(e, rule != null ? rule.Unit : string.Empty));
            }

            return string.Join(", ", parts) + " (" + Math.Round(scale * 100).ToString("0", CultureInfo.InvariantCulture) + " % DEL PLAN)";
        }

        /// <summary>Apoyo vigente de la reserva sobre una estadística (fracción negativa; 0 sin apoyo).</summary>
        public static double Support(GameManager game, string stat)
        {
            OpeningState s;
            return game != null && game.Context.Services.TryGet(out s) ? s.SupportOn(stat) : 0;
        }
    }
}
