using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Strategic;
using Retaguardia.Core;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Presentation
{
    /// <summary>Una línea de la bonificación del sector: a pleno y en vigor.</summary>
    public sealed class StrategicBonusRow
    {
        /// <summary>"MUERTOS EN COMBATE −35%" a bonificación plena.</summary>
        public string Full { get; internal set; } = string.Empty;

        /// <summary>"−26.3%" en vigor, o "SIN EFECTO".</summary>
        public string Now { get; internal set; } = string.Empty;

        /// <summary>"EN TODO EL FRENTE ×0.74" con el factor total del parámetro en el registro.</summary>
        public string Total { get; internal set; } = string.Empty;

        public bool Output { get; internal set; }
    }

    /// <summary>Un nivel de explotación que el mando puede ordenar.</summary>
    public sealed class StrategicExploitationRow
    {
        public ExploitationLevel Level { get; internal set; }

        public string Name { get; internal set; } = string.Empty;

        /// <summary>"BONIFICACIÓN ×1.5 · ATRACCIÓN ×1.25 · SE SUSPENDE EN ROJO".</summary>
        public string Text { get; internal set; } = string.Empty;

        public string Description { get; internal set; } = string.Empty;

        /// <summary>La explotación ordenada.</summary>
        public bool Selected { get; internal set; }

        /// <summary>La explotación ordenada está suspendida por el estado del sector.</summary>
        public bool Suspended { get; internal set; }

        public bool CanSelect { get; internal set; }
    }

    /// <summary>Sostenimiento de un sector del frente.</summary>
    public sealed class StrategicFrontRow
    {
        public string Id { get; internal set; } = string.Empty;

        public string Callsign { get; internal set; } = string.Empty;

        /// <summary>"CONSOLIDADO 100 % · 61 H · INTENSIVA" o "CAÍDO".</summary>
        public string Text { get; internal set; } = string.Empty;

        /// <summary>Bonificación en vigor (0–1,5).</summary>
        public double Factor { get; internal set; }

        /// <summary>Bonificación frente al máximo de la explotación intensiva (0–1).</summary>
        public double Fill { get; internal set; }

        public HoldGrade Grade { get; internal set; }

        public bool Selected { get; internal set; }

        public bool Fallen { get; internal set; }
    }

    /// <summary>
    /// Panel "SECTOR SOSTENIDO" de la pestaña FRENTE (0.0.51): grado de sostenimiento del sector
    /// seleccionado con las horas sostenido y el progreso al grado siguiente, bonificación en vigor con su
    /// desglose (grado × estado × explotación), una línea por cada efecto a pleno y en vigor con el factor
    /// total del parámetro en todo el frente, la producción y lo entregado a Base Central, efectos medidos
    /// (vidas salvadas por la atención sanitaria), la explotación con sus tres niveles, la bonificación de
    /// las últimas 24 horas, el sostenimiento de los seis sectores, el registro y los totales.
    /// </summary>
    public sealed class StrategicPanel
    {
        private readonly List<StrategicBonusRow> _bonus = new List<StrategicBonusRow>();
        private readonly List<StrategicExploitationRow> _levels = new List<StrategicExploitationRow>();
        private readonly List<StrategicFrontRow> _front = new List<StrategicFrontRow>();
        private readonly List<string> _history = new List<string>();
        private readonly double[] _hours = new double[24];
        private readonly double[] _marks = new double[2];

        public bool Visible { get; private set; }

        public string SectorId { get; private set; } = string.Empty;

        public string Callsign { get; private set; } = string.Empty;

        public bool Held { get; private set; }

        public HoldGrade Grade { get; private set; }

        /// <summary>"ESTABLECIDO · 30 H SOSTENIDO SIN CAER · CONSOLIDADO EN 18 H" o "CAÍDO: SIN BONIFICACIÓN".</summary>
        public string GradeText { get; private set; } = string.Empty;

        /// <summary>Horas sostenido frente a las del último grado (0–1).</summary>
        public double GradeProgress { get; private set; }

        /// <summary>Horas de ESTABLECIDO y CONSOLIDADO frente a las del último grado (0–1), para las marcas de la barra.</summary>
        public IReadOnlyList<double> Marks => _marks;

        /// <summary>"BONIFICACIÓN EN VIGOR 75 % = GRADO 75 % × VERDE 100 % × ORDINARIA 100 %".</summary>
        public string FactorText { get; private set; } = string.Empty;

        public double Factor { get; private set; }

        /// <summary>Bonificación frente al máximo de la explotación intensiva (0–1).</summary>
        public double Fill { get; private set; }

        /// <summary>"LAS HORAS NO CUENTAN EN ROJO" o vacío.</summary>
        public string WarningText { get; private set; } = string.Empty;

        /// <summary>"RECUPERACIÓN DE HERIDOS +25 %, MUERTOS EN COMBATE −35 %" a bonificación plena.</summary>
        public string BonusText { get; private set; } = string.Empty;

        public IReadOnlyList<StrategicBonusRow> Bonus => _bonus;

        /// <summary>"PRODUCCIÓN 27 KG/H DE CHATARRA A BASE CENTRAL · 312 KG ENTREGADOS · PRÓXIMA ENTREGA EN 23 MIN" o vacío.</summary>
        public string OutputText { get; private set; } = string.Empty;

        /// <summary>"VIDAS SALVADAS POR LA ATENCIÓN SANITARIA: 4 · HERIDOS DE ALTA EN 61 H (BASE 72 H)" o vacío.</summary>
        public string MeasuredText { get; private set; } = string.Empty;

        public ExploitationLevel Exploitation { get; private set; }

        public IReadOnlyList<StrategicExploitationRow> Levels => _levels;

        /// <summary>"EXPLOTACIÓN INTENSIVA SUSPENDIDA: EL SECTOR ESTÁ EN ROJO" o "ATRACCIÓN DE INFECTADOS ×1.25: …".</summary>
        public string ExploitationText { get; private set; } = string.Empty;

        /// <summary>Bonificación de cada una de las últimas 24 horas, de la más antigua a la última (0–1,5).</summary>
        public IReadOnlyList<double> HourFactors => _hours;

        public int HourCount { get; private set; }

        public IReadOnlyList<StrategicFrontRow> Front => _front;

        /// <summary>"FRENTE: 6 DE 6 SECTORES SOSTENIDOS · 2 CONSOLIDADOS · 4 ESTABLECIDOS · BONIFICACIÓN MEDIA 83 %".</summary>
        public string FrontText { get; private set; } = string.Empty;

        public IReadOnlyList<string> History => _history;

        /// <summary>"DESDE EL ENLACE: 1.240 KG DE CHATARRA DE ZI · 7 VIDAS SALVADAS · 1 BONIFICACIÓN PERDIDA POR CAÍDA · 9 GRADOS ALCANZADOS".</summary>
        public string TotalsText { get; private set; } = string.Empty;

        /// <summary>Sector caído o con la bonificación rebajada por su estado.</summary>
        public bool Alert { get; private set; }

        internal string Shape() => Visible ? "H" + _bonus.Count + "." + _levels.Count + "." + _front.Count + "." + _history.Count + "." + (OutputText.Length > 0 ? 1 : 0) + (MeasuredText.Length > 0 ? 1 : 0) : "-";

        internal void Refresh(GameManager game, FrontSector front)
        {
            StrategicState state;
            SectorHold h;
            if (game == null || front == null || !game.Context.Services.TryGet(out state) || !state.Active || (h = state.Of(front)) == null)
            {
                Visible = false;
                _bonus.Clear();
                _levels.Clear();
                _front.Clear();
                _history.Clear();
                return;
            }

            Visible = true;
            SectorId = front.Sector.Id;
            Callsign = front.Callsign;
            bool running = game.State == GameState.Running;
            BindGrade(state, h);
            BindBonus(game.Context.Modifiers, state, h);
            BindOutput(game, state, h);
            BindExploitation(state, h, running);
            BindHours(state, h);
            BindFront(state, front);
            _history.Clear();
            for (int i = 0; i < state.History.Count; i++)
            {
                HoldRecord r = state.History[i];
                _history.Add(r.When + " · " + r.Sector + " · " + Kind(r.Kind) + " · " + r.Text);
            }

            var totals = new StringBuilder("DESDE EL ENLACE: ", 200);
            string delivered = state.DeliveredText();
            totals.Append(delivered.Length > 0 ? delivered : "SIN PRODUCCIÓN ENTREGADA");
            totals.Append(" · ").Append(state.Saved).Append(state.Saved == 1 ? " VIDA SALVADA" : " VIDAS SALVADAS")
                .Append(" · ").Append(state.TotalGrades).Append(state.TotalGrades == 1 ? " GRADO ALCANZADO" : " GRADOS ALCANZADOS")
                .Append(" · ").Append(state.TotalLosses).Append(state.TotalLosses == 1 ? " BONIFICACIÓN PERDIDA POR CAÍDA" : " BONIFICACIONES PERDIDAS POR CAÍDA")
                .Append(" · ").Append(state.TotalRegains).Append(state.TotalRegains == 1 ? " RECUPERADA" : " RECUPERADAS");
            TotalsText = totals.ToString();
        }

        private static string Kind(HoldRecordKind kind)
        {
            switch (kind)
            {
                case HoldRecordKind.Grade: return "GRADO";
                case HoldRecordKind.Lost: return "PÉRDIDA";
                case HoldRecordKind.Regained: return "RECUPERACIÓN";
                case HoldRecordKind.Exploitation: return "EXPLOTACIÓN";
                default: return "SUSPENSIÓN";
            }
        }

        private void BindGrade(StrategicState state, SectorHold h)
        {
            Held = !h.Front.Fallen;
            Grade = h.Grade;
            HoldGradeDefinition last = state.Def(HoldGrade.Consolidated), established = state.Def(HoldGrade.Established);
            double top = last != null ? Math.Max(1, last.Hours) : 48;
            _marks[0] = established != null ? established.Hours / top : 0.25;
            _marks[1] = 1;
            GradeProgress = Held ? Math.Max(0, Math.Min(1, h.HeldHours / top)) : 0;
            Factor = h.Factor;
            ExploitationDefinition intensive = state.Def(ExploitationLevel.Intensive);
            Fill = Math.Max(0, Math.Min(1, h.Factor / Math.Max(1, intensive != null ? intensive.Bonus : 1)));
            if (!Held)
            {
                double since = h.LostAt >= 0 ? (state.Now - h.LostAt) / 60.0 : 0;
                GradeText = "CAÍDO HACE " + StrategicState.Hours(since) + ": SIN BONIFICACIÓN; AL RECUPERARLO VOLVERÁ EN GRADO " + (state.Def(HoldGrade.Initial)?.Name ?? "INICIAL");
                FactorText = "BONIFICACIÓN EN VIGOR 0 %";
                WarningText = string.Empty;
                Alert = true;
                return;
            }

            HoldGradeDefinition g = state.Def(h.Grade);
            var sb = new StringBuilder(120);
            sb.Append(g != null ? g.Name : h.Grade.ToString()).Append(" · ").Append(StrategicState.Hours(h.HeldHours)).Append(" SOSTENIDO SIN CAER");
            double toNext = state.HoursToNext(h);
            if (!double.IsNaN(toNext))
            {
                HoldGradeDefinition next = state.Def(h.Grade + 1);
                sb.Append(" · ").Append(next != null ? next.Name : string.Empty).Append(" EN ").Append(StrategicState.Hours(Math.Max(toNext, 1 / 60.0)));
            }

            GradeText = sb.ToString();
            SectorStatusDefinition status = state.Catalog.StatusOf(h.Front.Status);
            ExploitationDefinition e = state.Def(h.Effective);
            FactorText = "BONIFICACIÓN EN VIGOR " + StrategicState.Percent(h.Factor) + " = GRADO " + StrategicState.Percent(h.GradeFactor) + " × "
                + (status != null ? status.Name : h.Front.Status.ToString()) + " " + StrategicState.Percent(h.StatusFactor) + " × " + (e != null ? e.Name : "ORDINARIA") + " "
                + StrategicState.Percent(h.ExploitFactor);
            WarningText = h.Front.Status == SectorStatus.Red ? "SECTOR EN " + (status != null ? status.Name : "ROJO") + ": LAS HORAS SOSTENIDO NO CUENTAN Y LA BONIFICACIÓN QUEDA AL " + StrategicState.Percent(h.StatusFactor) + " DE SU GRADO"
                : h.Front.Status == SectorStatus.Amber ? "SECTOR EN " + (status != null ? status.Name : "ÁMBAR") + ": LA BONIFICACIÓN QUEDA AL " + StrategicState.Percent(h.StatusFactor) + " DE SU GRADO"
                : string.Empty;
            Alert = h.Front.Status >= SectorStatus.Red;
        }

        private void BindBonus(ModifierRegistry modifiers, StrategicState state, SectorHold h)
        {
            BonusText = h.Sector.BonusText ?? string.Empty;
            IReadOnlyList<StatModifier> full = h.Sector.HeldBonus;
            int n = (full != null ? full.Count : 0) + h.Sector.HeldOutput.Count;
            while (_bonus.Count < n) _bonus.Add(new StrategicBonusRow());
            while (_bonus.Count > n) _bonus.RemoveAt(_bonus.Count - 1);
            int k = 0;
            for (int i = 0; full != null && i < full.Count; i++, k++)
            {
                StatModifier m = full[i];
                StrategicBonusRow row = _bonus[k];
                row.Output = false;
                row.Full = StatLabels.DescribeEffect(m);
                row.Now = h.Factor > 1e-9 ? Effect(m.Scaled(h.Factor)) : "SIN EFECTO";
                row.Total = "EN TODO EL FRENTE ×" + modifiers.Factor(m.Stat).ToString("0.00", CultureInfo.InvariantCulture);
            }

            for (int i = 0; i < h.Sector.HeldOutput.Count; i++, k++)
            {
                ItemAmount a = h.Sector.HeldOutput[i];
                ItemDefinition d = state.Catalog.Items[a.Item];
                StrategicBonusRow row = _bonus[k];
                row.Output = true;
                row.Full = d.Name + " " + StrategicState.Amount(a.Amount) + " " + StrategicState.Unit(d) + "/H A BASE CENTRAL";
                row.Now = h.Factor > 1e-9 ? Num1(state.OutputPerHour(h, i)) + " " + StrategicState.Unit(d) + "/H" : "SIN PRODUCCIÓN";
                row.Total = StrategicState.Amount(h.Delivered[i]) + " " + StrategicState.Unit(d) + " ENTREGADOS";
            }
        }

        private static string Effect(StatModifier m)
        {
            double v = m.Kind == ModifierKind.Multiply ? m.Value - 1 : m.Value;
            if (m.Kind == ModifierKind.Add) return (v >= 0 ? "+" : "−") + Math.Abs(v).ToString("0.##", CultureInfo.InvariantCulture);
            return (v >= 0 ? "+" : "−") + (Math.Abs(v) * 100).ToString("0.#", CultureInfo.InvariantCulture) + " %";
        }

        private void BindOutput(GameManager game, StrategicState state, SectorHold h)
        {
            if (h.Sector.HeldOutput.Count == 0) OutputText = string.Empty;
            else
            {
                var sb = new StringBuilder(160);
                sb.Append("PRODUCCIÓN ");
                if (h.Factor <= 1e-9) sb.Append("DETENIDA");
                else sb.Append(state.OutputText(h, h.Factor));
                for (int i = 0; i < h.Sector.HeldOutput.Count; i++)
                {
                    ItemDefinition d = state.Catalog.Items[h.Sector.HeldOutput[i].Item];
                    sb.Append(" · ").Append(StrategicState.Amount(h.Delivered[i])).Append(' ').Append(StrategicState.Unit(d)).Append(" ENTREGADOS DESDE EL ENLACE");
                    if (h.Wasted[i] >= 1) sb.Append(" · ").Append(StrategicState.Amount(h.Wasted[i])).Append(' ').Append(StrategicState.Unit(d)).Append(" SIN SITIO EN BASE CENTRAL");
                }

                if (h.Factor > 1e-9) sb.Append(" · PRÓXIMA ENTREGA EN ").Append(60 - (int)(((state.Now % 60) + 60) % 60)).Append(" MIN");
                OutputText = sb.ToString();
            }

            MeasuredText = string.Empty;
            IReadOnlyList<StatModifier> full = h.Sector.HeldBonus;
            for (int i = 0; full != null && i < full.Count; i++)
            {
                if (full[i].Stat != StatKeys.CombatLethality) continue;
                Combat.Garrison.GarrisonState garrison = state.Garrison;
                MeasuredText = "VIDAS SALVADAS POR LA ATENCIÓN SANITARIA DESDE EL ENLACE: " + state.Saved + " · HERIDOS LEVES DE ALTA EN "
                    + StrategicState.Hours(garrison.RecoveryMinutes / 60.0) + " (BASE " + StrategicState.Hours(Combat.Garrison.GarrisonState.RecoveryHours) + ")";
                break;
            }
        }

        private void BindExploitation(StrategicState state, SectorHold h, bool running)
        {
            Exploitation = h.Exploitation;
            int n = state.Catalog.Exploitations.Count;
            while (_levels.Count < n) _levels.Add(new StrategicExploitationRow());
            while (_levels.Count > n) _levels.RemoveAt(_levels.Count - 1);
            int k = 0;
            foreach (ExploitationDefinition d in state.Catalog.Exploitations)
            {
                StrategicExploitationRow row = _levels[k++];
                row.Level = d.Level;
                row.Name = d.Name;
                row.Description = d.Description;
                SectorStatusDefinition worst = state.Catalog.StatusOf(d.WorstStatus);
                row.Text = "BONIFICACIÓN ×" + d.Bonus.ToString("0.##", CultureInfo.InvariantCulture) + " · ATRACCIÓN ×" + d.Attraction.ToString("0.##", CultureInfo.InvariantCulture)
                    + (d.WorstStatus < SectorStatus.Red ? " · SOLO HASTA " + (worst != null ? worst.Name : d.WorstStatus.ToString()) : string.Empty);
                row.Selected = d.Level == h.Exploitation;
                row.Suspended = row.Selected && h.Effective != h.Exploitation;
                row.CanSelect = running && !h.Front.Fallen && d.Level != h.Exploitation;
            }

            ExploitationDefinition ordered = state.Def(h.Exploitation);
            if (h.Front.Fallen) ExploitationText = "SECTOR CAÍDO: SIN EXPLOTACIÓN";
            else if (h.Effective != h.Exploitation && ordered != null)
            {
                SectorStatusDefinition s = state.Catalog.StatusOf(h.Front.Status);
                ExploitationText = "EXPLOTACIÓN " + ordered.Name + " SUSPENDIDA: EL SECTOR ESTÁ EN " + (s != null ? s.Name : h.Front.Status.ToString()) + "; RIGE LA ORDINARIA";
            }
            else ExploitationText = "ATRACCIÓN DE INFECTADOS ×" + h.Attraction.ToString("0.00", CultureInfo.InvariantCulture) + " SOBRE LOS CONTACTOS DEL SECTOR Y SU PESO EN PICOS Y HORDAS";
        }

        private void BindHours(StrategicState state, SectorHold h)
        {
            HourCount = h.RingHours;
            long hour = state.Now / 60;
            for (int i = 0; i < 24; i++)
            {
                // De la más antigua a la última hora cerrada.
                int slot = (int)(((hour - 24 + i) % 24 + 24) % 24);
                _hours[i] = i >= 24 - h.RingHours ? h.Ring[slot] : 0;
            }
        }

        private void BindFront(StrategicState state, FrontSector selected)
        {
            int n = state.Sectors.Count;
            while (_front.Count < n) _front.Add(new StrategicFrontRow());
            while (_front.Count > n) _front.RemoveAt(_front.Count - 1);
            ExploitationDefinition intensive = state.Def(ExploitationLevel.Intensive);
            double top = Math.Max(1, intensive != null ? intensive.Bonus : 1);
            for (int i = 0; i < n; i++)
            {
                SectorHold h = state.Sectors[i];
                StrategicFrontRow row = _front[i];
                row.Id = h.Sector.Id;
                row.Callsign = h.Callsign;
                row.Selected = h.Front == selected;
                row.Fallen = h.Front.Fallen;
                row.Grade = h.Grade;
                row.Factor = h.Factor;
                row.Fill = Math.Max(0, Math.Min(1, h.Factor / top));
                if (row.Fallen)
                {
                    row.Text = "CAÍDO";
                    continue;
                }

                HoldGradeDefinition g = state.Def(h.Grade);
                var sb = new StringBuilder(60);
                sb.Append(g != null ? g.Name : h.Grade.ToString()).Append(' ').Append(StrategicState.Percent(h.Factor)).Append(" · ").Append(StrategicState.Hours(h.HeldHours));
                ExploitationDefinition e = state.Def(h.Exploitation);
                if (h.Exploitation != ExploitationLevel.Normal && e != null) sb.Append(" · ").Append(e.Name).Append(h.Effective != h.Exploitation ? " SUSPENDIDA" : string.Empty);
                row.Text = sb.ToString();
            }

            int held = state.CountHeld(), consolidated = state.CountGrade(HoldGrade.Consolidated), established = state.CountGrade(HoldGrade.Established), initial = state.CountGrade(HoldGrade.Initial);
            var text = new StringBuilder("FRENTE: ", 160);
            text.Append(held).Append(" DE ").Append(n).Append(" SECTORES SOSTENIDOS");
            if (consolidated > 0) text.Append(" · ").Append(consolidated).Append(consolidated == 1 ? " CONSOLIDADO" : " CONSOLIDADOS");
            if (established > 0) text.Append(" · ").Append(established).Append(established == 1 ? " ESTABLECIDO" : " ESTABLECIDOS");
            if (initial > 0) text.Append(" · ").Append(initial).Append(initial == 1 ? " INICIAL" : " INICIALES");
            text.Append(" · BONIFICACIÓN MEDIA ").Append(StrategicState.Percent(state.MeanFactor()));
            FrontText = text.ToString();
        }

        private static string Num1(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

        // ---------------------------------------------------------------- Órdenes

        public static SetExploitationCommand SetExploitation(GameManager game, StrategicPanel panel, StrategicExploitationRow row)
        {
            if (game == null || panel == null || row == null || !panel.Visible || !row.CanSelect || game.State != GameState.Running) return null;
            var cmd = new SetExploitationCommand(panel.SectorId, row.Level);
            game.Enqueue(cmd);
            return cmd;
        }
    }
}
