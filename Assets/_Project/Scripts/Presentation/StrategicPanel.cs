using System;
using System.Collections.Generic;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Strategic;
using Retaguardia.Core;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Text;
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
        private readonly TextComposer _text = new TextComposer(256);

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

        /// <summary>El mismo texto que <see cref="Shape"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.81).</summary>
        internal TextComposer AddShape(TextComposer into) => Visible
            ? into.Add('H').Add(_bonus.Count).Add('.').Add(_levels.Count).Add('.').Add(_front.Count).Add('.').Add(_history.Count).Add('.').Add(OutputText.Length > 0 ? 1 : 0).Add(MeasuredText.Length > 0 ? 1 : 0)
            : into.Add('-');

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
            // 0.0.81: los textos se componen en un búfer y conservan su cadena mientras dicen lo mismo.
            TextComposer t = _text;
            BindGrade(t, state, h);
            BindBonus(t, game.Context.Modifiers, state, h);
            BindOutput(t, state, h);
            BindExploitation(t, state, h, running);
            BindHours(state, h);
            BindFront(t, state, front);
            int n = state.History.Count;
            for (int i = 0; i < n; i++)
            {
                HoldRecord r = state.History[i];
                t.Begin().Add(r.When).Add(" · ").Add(r.Sector).Add(" · ").Add(Kind(r.Kind)).Add(" · ").Add(r.Text);
                if (i < _history.Count) _history[i] = t.Text(_history[i]);
                else _history.Add(t.ToString());
            }

            if (_history.Count > n) _history.RemoveRange(n, _history.Count - n);
            t.Begin().Add("DESDE EL ENLACE: ");
            int delivered = t.Length;
            state.AddDeliveredText(t);
            if (t.Length == delivered) t.Add("SIN PRODUCCIÓN ENTREGADA");
            t.Add(" · ").Add(state.Saved).Add(state.Saved == 1 ? " VIDA SALVADA" : " VIDAS SALVADAS")
                .Add(" · ").Add(state.TotalGrades).Add(state.TotalGrades == 1 ? " GRADO ALCANZADO" : " GRADOS ALCANZADOS")
                .Add(" · ").Add(state.TotalLosses).Add(state.TotalLosses == 1 ? " BONIFICACIÓN PERDIDA POR CAÍDA" : " BONIFICACIONES PERDIDAS POR CAÍDA")
                .Add(" · ").Add(state.TotalRegains).Add(state.TotalRegains == 1 ? " RECUPERADA" : " RECUPERADAS");
            TotalsText = t.Text(TotalsText);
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

        private void BindGrade(TextComposer t, StrategicState state, SectorHold h)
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
                StrategicState.AddHours(t.Begin().Add("CAÍDO HACE "), since).Add(": SIN BONIFICACIÓN; AL RECUPERARLO VOLVERÁ EN GRADO ").Add(state.Def(HoldGrade.Initial)?.Name ?? "INICIAL");
                GradeText = t.Text(GradeText);
                FactorText = "BONIFICACIÓN EN VIGOR 0 %";
                WarningText = string.Empty;
                Alert = true;
                return;
            }

            HoldGradeDefinition g = state.Def(h.Grade);
            t.Begin();
            t.Add(g != null ? g.Name : h.Grade.ToString());
            StrategicState.AddHours(t.Add(" · "), h.HeldHours).Add(" SOSTENIDO SIN CAER");
            double toNext = state.HoursToNext(h);
            if (!double.IsNaN(toNext))
            {
                HoldGradeDefinition next = state.Def(h.Grade + 1);
                StrategicState.AddHours(t.Add(" · ").Add(next != null ? next.Name : string.Empty).Add(" EN "), Math.Max(toNext, 1 / 60.0));
            }

            GradeText = t.Text(GradeText);
            SectorStatusDefinition status = state.Catalog.StatusOf(h.Front.Status);
            ExploitationDefinition e = state.Def(h.Effective);
            StrategicState.AddPercent(t.Begin().Add("BONIFICACIÓN EN VIGOR "), h.Factor).Add(" = GRADO ");
            StrategicState.AddPercent(t, h.GradeFactor).Add(" × ");
            t.Add(status != null ? status.Name : h.Front.Status.ToString());
            StrategicState.AddPercent(t.Add(' '), h.StatusFactor).Add(" × ").Add(e != null ? e.Name : "ORDINARIA").Add(' ');
            FactorText = StrategicState.AddPercent(t, h.ExploitFactor).Text(FactorText);
            if (h.Front.Status == SectorStatus.Red)
            {
                t.Begin().Add("SECTOR EN ").Add(status != null ? status.Name : "ROJO").Add(": LAS HORAS SOSTENIDO NO CUENTAN Y LA BONIFICACIÓN QUEDA AL ");
                WarningText = StrategicState.AddPercent(t, h.StatusFactor).Add(" DE SU GRADO").Text(WarningText);
            }
            else if (h.Front.Status == SectorStatus.Amber)
            {
                t.Begin().Add("SECTOR EN ").Add(status != null ? status.Name : "ÁMBAR").Add(": LA BONIFICACIÓN QUEDA AL ");
                WarningText = StrategicState.AddPercent(t, h.StatusFactor).Add(" DE SU GRADO").Text(WarningText);
            }
            else WarningText = string.Empty;
            Alert = h.Front.Status >= SectorStatus.Red;
        }

        private void BindBonus(TextComposer t, ModifierRegistry modifiers, StrategicState state, SectorHold h)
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
                row.Full = StatLabels.AddDescribeEffect(t.Begin(), m).Text(row.Full);
                row.Now = h.Factor > 1e-9 ? AddEffect(t.Begin(), m.Scaled(h.Factor)).Text(row.Now) : "SIN EFECTO";
                row.Total = t.Begin().Add("EN TODO EL FRENTE ×").Add(modifiers.Factor(m.Stat), "0.00").Text(row.Total);
            }

            for (int i = 0; i < h.Sector.HeldOutput.Count; i++, k++)
            {
                ItemAmount a = h.Sector.HeldOutput[i];
                ItemDefinition d = state.Catalog.Items[a.Item];
                StrategicBonusRow row = _bonus[k];
                row.Output = true;
                row.Full = StrategicState.AddAmount(t.Begin().Add(d.Name).Add(' '), a.Amount).Add(' ').AddUpperInvariant(d.Unit).Add("/H A BASE CENTRAL").Text(row.Full);
                row.Now = h.Factor > 1e-9 ? t.Begin().Add(state.OutputPerHour(h, i), "0.#").Add(' ').AddUpperInvariant(d.Unit).Add("/H").Text(row.Now) : "SIN PRODUCCIÓN";
                row.Total = StrategicState.AddAmount(t.Begin(), h.Delivered[i]).Add(' ').AddUpperInvariant(d.Unit).Add(" ENTREGADOS").Text(row.Total);
            }
        }

        /// <summary>El efecto en vigor de una bonificación, "+26.3 %" (multiplicativa o porcentual) o "+1.5" (aditiva), compuesto sin crear cadenas (0.0.81).</summary>
        private static TextComposer AddEffect(TextComposer into, StatModifier m)
        {
            double v = m.Kind == ModifierKind.Multiply ? m.Value - 1 : m.Value;
            if (m.Kind == ModifierKind.Add) return into.Add(v >= 0 ? "+" : "−").Add(Math.Abs(v), "0.##");
            return into.Add(v >= 0 ? "+" : "−").Add(Math.Abs(v) * 100, "0.#").Add(" %");
        }

        private void BindOutput(TextComposer t, StrategicState state, SectorHold h)
        {
            if (h.Sector.HeldOutput.Count == 0) OutputText = string.Empty;
            else
            {
                t.Begin().Add("PRODUCCIÓN ");
                if (h.Factor <= 1e-9) t.Add("DETENIDA");
                else state.AddOutputText(t, h, h.Factor);
                for (int i = 0; i < h.Sector.HeldOutput.Count; i++)
                {
                    ItemDefinition d = state.Catalog.Items[h.Sector.HeldOutput[i].Item];
                    StrategicState.AddAmount(t.Add(" · "), h.Delivered[i]).Add(' ').AddUpperInvariant(d.Unit).Add(" ENTREGADOS DESDE EL ENLACE");
                    if (h.Wasted[i] >= 1) StrategicState.AddAmount(t.Add(" · "), h.Wasted[i]).Add(' ').AddUpperInvariant(d.Unit).Add(" SIN SITIO EN BASE CENTRAL");
                }

                if (h.Factor > 1e-9) t.Add(" · PRÓXIMA ENTREGA EN ").Add(60 - (int)(((state.Now % 60) + 60) % 60)).Add(" MIN");
                OutputText = t.Text(OutputText);
            }

            string measured = MeasuredText;
            MeasuredText = string.Empty;
            IReadOnlyList<StatModifier> full = h.Sector.HeldBonus;
            for (int i = 0; full != null && i < full.Count; i++)
            {
                if (full[i].Stat != StatKeys.CombatLethality) continue;
                Combat.Garrison.GarrisonState garrison = state.Garrison;
                StrategicState.AddHours(t.Begin().Add("VIDAS SALVADAS POR LA ATENCIÓN SANITARIA DESDE EL ENLACE: ").Add(state.Saved).Add(" · HERIDOS LEVES DE ALTA EN "), garrison.RecoveryMinutes / 60.0)
                    .Add(" (BASE ");
                MeasuredText = StrategicState.AddHours(t, Combat.Garrison.GarrisonState.RecoveryHours).Add(')').Text(measured);
                break;
            }
        }

        private void BindExploitation(TextComposer t, StrategicState state, SectorHold h, bool running)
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
                t.Begin().Add("BONIFICACIÓN ×").Add(d.Bonus, "0.##").Add(" · ATRACCIÓN ×").Add(d.Attraction, "0.##");
                if (d.WorstStatus < SectorStatus.Red)
                {
                    t.Add(" · SOLO HASTA ");
                    t.Add(worst != null ? worst.Name : d.WorstStatus.ToString());
                }

                row.Text = t.Text(row.Text);
                row.Selected = d.Level == h.Exploitation;
                row.Suspended = row.Selected && h.Effective != h.Exploitation;
                row.CanSelect = running && !h.Front.Fallen && d.Level != h.Exploitation;
            }

            ExploitationDefinition ordered = state.Def(h.Exploitation);
            if (h.Front.Fallen) ExploitationText = "SECTOR CAÍDO: SIN EXPLOTACIÓN";
            else if (h.Effective != h.Exploitation && ordered != null)
            {
                SectorStatusDefinition s = state.Catalog.StatusOf(h.Front.Status);
                t.Begin().Add("EXPLOTACIÓN ").Add(ordered.Name).Add(" SUSPENDIDA: EL SECTOR ESTÁ EN ");
                t.Add(s != null ? s.Name : h.Front.Status.ToString());
                ExploitationText = t.Add("; RIGE LA ORDINARIA").Text(ExploitationText);
            }
            else ExploitationText = t.Begin().Add("ATRACCIÓN DE INFECTADOS ×").Add(h.Attraction, "0.00").Add(" SOBRE LOS CONTACTOS DEL SECTOR Y SU PESO EN PICOS Y HORDAS").Text(ExploitationText);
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

        private void BindFront(TextComposer t, StrategicState state, FrontSector selected)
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
                t.Begin();
                t.Add(g != null ? g.Name : h.Grade.ToString());
                StrategicState.AddHours(StrategicState.AddPercent(t.Add(' '), h.Factor).Add(" · "), h.HeldHours);
                ExploitationDefinition e = state.Def(h.Exploitation);
                if (h.Exploitation != ExploitationLevel.Normal && e != null) t.Add(" · ").Add(e.Name).Add(h.Effective != h.Exploitation ? " SUSPENDIDA" : string.Empty);
                row.Text = t.Text(row.Text);
            }

            int held = state.CountHeld(), consolidated = state.CountGrade(HoldGrade.Consolidated), established = state.CountGrade(HoldGrade.Established), initial = state.CountGrade(HoldGrade.Initial);
            t.Begin().Add("FRENTE: ").Add(held).Add(" DE ").Add(n).Add(" SECTORES SOSTENIDOS");
            if (consolidated > 0) t.Add(" · ").Add(consolidated).Add(consolidated == 1 ? " CONSOLIDADO" : " CONSOLIDADOS");
            if (established > 0) t.Add(" · ").Add(established).Add(established == 1 ? " ESTABLECIDO" : " ESTABLECIDOS");
            if (initial > 0) t.Add(" · ").Add(initial).Add(initial == 1 ? " INICIAL" : " INICIALES");
            FrontText = StrategicState.AddPercent(t.Add(" · BONIFICACIÓN MEDIA "), state.MeanFactor()).Text(FrontText);
        }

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
