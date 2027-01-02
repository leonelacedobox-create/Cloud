using System;
using System.Collections.Generic;
using Retaguardia.Core;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Text;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Diagnostics;
using Retaguardia.Industry.Lines;

namespace Retaguardia.Presentation
{
    /// <summary>Tramo de la barra de capacidad de una línea: trabajo útil o un freno.</summary>
    public sealed class BrakeSegment
    {
        public LineBrake Brake { get; internal set; }

        /// <summary>Fracción de la capacidad (0–1); 0 oculta el tramo.</summary>
        public double Share { get; internal set; }

        /// <summary>Familia para el color: "work", "material", "storage", "power", "maint", "idle", "transient".</summary>
        public string Kind { get; internal set; } = "work";

        /// <summary>"TRABAJO 62%", "LATÓN 31%".</summary>
        public string Label { get; internal set; } = string.Empty;
    }

    /// <summary>Ficha de diagnóstico de una línea tal como la muestra el panel.</summary>
    public sealed class LineDiagnosisRow
    {
        public const int Segments = 5;

        private readonly BrakeSegment[] _segments = new BrakeSegment[Segments];
        internal readonly double[] Signature = new double[32];
        internal bool Signed;

        public LineDiagnosisRow()
        {
            for (int i = 0; i < Segments; i++) _segments[i] = new BrakeSegment();
        }

        public string Key { get; internal set; }

        public string Callsign { get; internal set; }

        /// <summary>"CARTUCHOS 9MM".</summary>
        public string RecipeText { get; internal set; } = string.Empty;

        /// <summary>Utilización de la última hora (0–1).</summary>
        public double Working { get; internal set; }

        /// <summary>"UTILIZACIÓN 62%".</summary>
        public string UtilizationText { get; internal set; } = string.Empty;

        /// <summary>Tramos de la barra: trabajo y los frenos mayores.</summary>
        public IReadOnlyList<BrakeSegment> SegmentList => _segments;

        internal BrakeSegment Segment(int i) => _segments[i];

        /// <summary>"FALTA LATÓN 31%" o "SIN FRENO · A PLENA CARGA".</summary>
        public string BrakeText { get; internal set; } = string.Empty;

        /// <summary>Nombre del artículo que frena (para resaltarlo); vacío si el freno no es un artículo.</summary>
        public string BrakeItemName { get; internal set; } = string.Empty;

        public LineBrake Brake { get; internal set; }

        /// <summary>"CAUSA RAÍZ: FUN-1 A PLENA CARGA: NO CUBRE LATÓN (FALTAN 120/H)".</summary>
        public string RootText { get; internal set; } = string.Empty;

        /// <summary>"RECOMENDACIÓN: AMPLIAR FUN-1 EN 2 MÁQUINAS".</summary>
        public string RemedyText { get; internal set; } = string.Empty;

        /// <summary>La recomendación tiene orden directa.</summary>
        public bool CanApply { get; internal set; }

        public DiagnosisSeverity Severity { get; internal set; }

        /// <summary>Es el cuello de botella de otras líneas.</summary>
        public bool Constraint { get; internal set; }

        /// <summary>"CUELLO DE BOTELLA DE 3 LÍNEAS" o vacío.</summary>
        public string ConstraintText { get; internal set; } = string.Empty;
    }

    /// <summary>Recurso de la clasificación de cuellos de botella.</summary>
    public sealed class ResourceRow
    {
        internal readonly double[] Signature = new double[32];
        internal bool Signed;

        public int Key { get; internal set; }

        /// <summary>"LATÓN", "ENERGÍA", "HUECO PARA 9MM".</summary>
        public string Name { get; internal set; } = string.Empty;

        /// <summary>"FRENA 3 LÍNEAS: PRN-1, PRN-2, EMP-1".</summary>
        public string LinesText { get; internal set; } = string.Empty;

        /// <summary>"1.4 LÍNEAS EQUIVALENTES PERDIDAS".</summary>
        public string LostText { get; internal set; } = string.Empty;

        public double Lost { get; internal set; }

        /// <summary>"FABRICACIÓN 340/H · CONSUMO 460/H · FALTAN 120/H"; vacío si no es un material.</summary>
        public string BalanceText { get; internal set; } = string.Empty;

        public string RootText { get; internal set; } = string.Empty;

        public string RemedyText { get; internal set; } = string.Empty;

        /// <summary>Línea cuya recomendación vale para el recurso (la más frenada).</summary>
        public string LineKey { get; internal set; }

        public bool CanApply { get; internal set; }

        public DiagnosisSeverity Severity { get; internal set; }

        /// <summary>Es el cuello de botella principal.</summary>
        public bool Primary { get; internal set; }
    }

    /// <summary>
    /// DIAGNÓSTICO DE PRODUCCIÓN (0.0.24) en la pestaña INDUSTRIA: utilización de la última
    /// hora, cuello de botella principal con su causa raíz y recomendación ejecutable,
    /// clasificación de recursos que frenan líneas con su balance de fabricación y consumo, y
    /// ficha de cada línea con la barra de capacidad y el recurso que la frena resaltado.
    /// Los textos de cada fila solo se recomponen cuando cambia lo que muestran.
    /// </summary>
    public sealed class DiagnosticsModel
    {
        /// <summary>Recursos que se listan en la clasificación.</summary>
        public const int MaxResources = 6;

        private readonly List<LineDiagnosisRow> _rows = new List<LineDiagnosisRow>();
        private readonly List<ResourceRow> _resources = new List<ResourceRow>();
        private readonly double[] _signature = new double[32];

        // 0.0.93: las fichas de línea componen sus textos aquí; cuando cambia un porcentaje solo se crea la cadena del texto
        // que dice otra cosa.
        private readonly TextComposer _text = new TextComposer();
        private double[] _target;
        private int _slot;
        private bool _signed;
        private bool _changed;

        public bool Visible { get; private set; }

        /// <summary>"DIAGNÓSTICO DE LA ÚLTIMA HORA: 9 LÍNEAS · UTILIZACIÓN MEDIA 78% · 3 FRENADAS · 2 RECURSOS CRÍTICOS".</summary>
        public string SummaryText { get; private set; } = string.Empty;

        /// <summary>Cuello de botella principal con causa y recomendación, o "SIN CUELLOS DE BOTELLA…".</summary>
        public string PrimaryText { get; private set; } = string.Empty;

        public bool PrimaryAlert { get; private set; }

        /// <summary>Línea cuya recomendación resuelve el principal (null sin principal).</summary>
        public string PrimaryLineKey { get; private set; }

        public bool PrimaryCanApply { get; private set; }

        /// <summary>"PARTE DE RADIO VIGENTE: LATÓN, HACE 42 MIN · 3 PARTES · 2 RESUELTOS".</summary>
        public string AlertText { get; private set; } = string.Empty;

        /// <summary>"DIAGNÓSTICO: UTILIZACIÓN 78% · LATÓN FRENA 3 LÍNEAS · AMPLIAR FUN-1 EN 2 MÁQUINAS" para el cuadro de mando.</summary>
        public string DashboardText { get; private set; } = string.Empty;

        public double Utilization { get; private set; }

        public IReadOnlyList<LineDiagnosisRow> Rows => _rows;

        public IReadOnlyList<ResourceRow> Resources => _resources;

        public void Refresh(GameManager game)
        {
            DiagnosticsState state;
            EconomyState economy;
            if (game == null || !game.Context.Services.TryGet(out state) || !game.Context.Services.TryGet(out economy) || state.Lines.Count == 0)
            {
                Visible = false;
                _signed = false;
                return;
            }

            Visible = true;
            ItemCatalog catalog = economy.Catalog;
            IReadOnlyList<LineDiagnosis> lines = state.Lines;
            for (int i = 0; i < lines.Count; i++)
            {
                if (i == _rows.Count) _rows.Add(new LineDiagnosisRow());
                Bind(_rows[i], lines[i], catalog);
            }

            if (_rows.Count > lines.Count) _rows.RemoveRange(lines.Count, _rows.Count - lines.Count);

            int n = Math.Min(MaxResources, state.Ranking.Count);
            ResourceBrake primary = state.Primary;
            for (int i = 0; i < n; i++)
            {
                if (i == _resources.Count) _resources.Add(new ResourceRow());
                Bind(_resources[i], state.Ranking[i], state, catalog, ReferenceEquals(state.Ranking[i], primary));
            }

            if (_resources.Count > n) _resources.RemoveRange(n, _resources.Count - n);

            int critical = 0;
            for (int i = 0; i < state.Ranking.Count; i++)
            {
                ResourceBrake rb = state.Ranking[i];
                if (rb.Worst != null && rb.Worst.Severity == DiagnosisSeverity.Critical) critical++;
            }

            Begin(_signature, !_signed);
            Sig(lines.Count);
            Sig(Math.Round(state.Utilization * 100));
            Sig(state.Braked);
            Sig(state.Ranking.Count);
            Sig(primary != null ? primary.Key : -1);
            Sig(primary != null ? TextComposer.Printed(primary.Lost, "0.0") : 0);
            Sig(primary != null ? primary.Lines : 0);
            Sig(primary != null ? state.Lines.Count + IndexOf(state, primary.Worst) : -1);
            Sig(state.ReportedKey);
            Sig(state.ReportedKey >= 0 ? state.ReportedMinutes : -1); // «HACE N MIN» da el minuto exacto (antes de 0.0.93, la decena: el parte se quedaba atrasado).
            Sig(state.Alerts * 1000 + state.Resolved);
            Sig(state.MinutesObserved > 0 ? 1 : 0);
            Sig(critical); // Antes de la 0.0.93 no se anotaba: el resumen se quedaba con la cuenta de recursos críticos de antes.
            SigCause(primary != null ? primary.Worst : null);
            _signed = true;
            if (!_changed) return;

            Utilization = state.Utilization;

            // 0.0.93: compuestos; el texto que dice lo mismo conserva su cadena.
            TextComposer t = _text;
            if (state.MinutesObserved == 0)
            {
                SummaryText = "DIAGNÓSTICO: SIN MUESTRAS TODAVÍA";
            }
            else
            {
                DiagnosisText.AddCount(t.Begin().Add("DIAGNÓSTICO DE LA ÚLTIMA HORA: "), lines.Count, "LÍNEA", "LÍNEAS").Add(" · UTILIZACIÓN MEDIA ");
                DiagnosisText.AddPercent(t, state.Utilization).Add(" · ").Add(state.Braked).Add(state.Braked == 1 ? " FRENADA" : " FRENADAS");
                if (critical > 0) t.Add(" · ").Add(critical).Add(critical == 1 ? " RECURSO CRÍTICO" : " RECURSOS CRÍTICOS");
                SummaryText = t.Text(SummaryText);
            }

            if (primary == null)
            {
                PrimaryText = "SIN CUELLOS DE BOTELLA: NINGÚN RECURSO CUESTA UN CUARTO DE LÍNEA";
                PrimaryAlert = false;
                PrimaryLineKey = null;
                PrimaryCanApply = false;
                DashboardText = state.MinutesObserved == 0 ? string.Empty : AddDashboard(t.Begin(), state, catalog).Text(DashboardText);
            }
            else
            {
                LineDiagnosis worst = primary.Worst;
                DiagnosisText.AddResource(t.Begin().Add("CUELLO DE BOTELLA PRINCIPAL: "), primary.Brake, primary.Item, catalog).Add(" FRENA ");
                DiagnosisText.AddCount(t, primary.Lines, "LÍNEA", "LÍNEAS").Add(" · ");
                DiagnosisText.AddAmount(t, primary.Lost).Add(" LÍNEAS EQUIVALENTES PERDIDAS · CAUSA RAÍZ: ");
                DiagnosisText.AddRemedy(DiagnosisText.AddRoot(t, worst, catalog).Add(" · RECOMENDACIÓN: "), worst, catalog);
                PrimaryText = t.Text(PrimaryText);
                PrimaryAlert = true;
                PrimaryLineKey = worst.Line.Key;
                PrimaryCanApply = worst.Executable;
                DashboardText = AddDashboard(t.Begin(), state, catalog).Text(DashboardText);
            }

            if (state.ReportedKey >= 0)
            {
                DiagnosisText.AddResourceOfKey(t.Begin().Add("PARTE DE RADIO VIGENTE: "), state.ReportedKey, catalog).Add(", HACE ").Add(state.ReportedMinutes).Add(" MIN · ");
                AlertText = AddParts(t, state).Text(AlertText);
            }
            else
            {
                AlertText = state.Alerts > 0 ? AddParts(t.Begin().Add("SIN PARTE VIGENTE · "), state).Text(AlertText) : "SIN PARTES DE CUELLO DE BOTELLA";
            }
        }

        /// <summary>
        /// <see cref="DashboardText"/> compuesto en <paramref name="into"/> desde el estado del diagnóstico, sin las fichas, la
        /// clasificación ni la firma del panel (0.0.93): el cuadro de mando solo muestra esta línea, y antes guardaba un modelo
        /// entero que componía todas las fichas para ella. Sin diagnóstico o sin líneas no añade nada.
        /// </summary>
        public static TextComposer AddDashboardText(TextComposer into, GameManager game)
        {
            DiagnosticsState state;
            EconomyState economy;
            if (game == null || !game.Context.Services.TryGet(out state) || !game.Context.Services.TryGet(out economy) || state.Lines.Count == 0) return into;
            return state.Primary == null && state.MinutesObserved == 0 ? into : AddDashboard(into, state, economy.Catalog);
        }

        /// <summary>Hay cuello de botella principal (<see cref="PrimaryAlert"/>), sin componer el panel (0.0.93).</summary>
        public static bool DashboardAlert(GameManager game)
        {
            DiagnosticsState state;
            return game != null && game.Context.Services.TryGet(out state) && state.Lines.Count > 0 && state.Primary != null;
        }

        /// <summary>"DIAGNÓSTICO: UTILIZACIÓN 78% · LATÓN FRENA 3 LÍNEAS · AMPLIAR FUN-1 EN 2 MÁQUINAS", o "… · SIN CUELLOS DE BOTELLA".</summary>
        private static TextComposer AddDashboard(TextComposer into, DiagnosticsState state, ItemCatalog catalog)
        {
            ResourceBrake primary = state.Primary;
            DiagnosisText.AddPercent(into.Add("DIAGNÓSTICO: UTILIZACIÓN "), state.Utilization);
            if (primary == null) return into.Add(" · SIN CUELLOS DE BOTELLA");
            DiagnosisText.AddResource(into.Add(" · "), primary.Brake, primary.Item, catalog).Add(" FRENA ");
            return DiagnosisText.AddRemedy(DiagnosisText.AddCount(into, primary.Lines, "LÍNEA", "LÍNEAS").Add(" · "), primary.Worst, catalog);
        }

        /// <summary>Ficha de una línea por clave (null si no hay).</summary>
        public LineDiagnosisRow Find(string lineKey)
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Key == lineKey) return _rows[i];
            }

            return null;
        }

        /// <summary>"3 PARTES · 2 RESUELTOS · 1 ORDEN EJECUTADA" (compuesto en 0.0.93).</summary>
        private static TextComposer AddParts(TextComposer into, DiagnosticsState state)
        {
            into.Add(state.Alerts).Add(state.Alerts == 1 ? " PARTE" : " PARTES").Add(" · ").Add(state.Resolved).Add(state.Resolved == 1 ? " RESUELTO" : " RESUELTOS");
            return state.Remedies > 0 ? into.Add(" · ").Add(state.Remedies).Add(state.Remedies == 1 ? " ORDEN EJECUTADA" : " ÓRDENES EJECUTADAS") : into;
        }

        private static int IndexOf(DiagnosticsState state, LineDiagnosis d)
        {
            for (int i = 0; i < state.Lines.Count; i++)
            {
                if (ReferenceEquals(state.Lines[i], d)) return i;
            }

            return -1;
        }

        private void Bind(LineDiagnosisRow row, LineDiagnosis d, ItemCatalog catalog)
        {
            ProductionLine line = d.Line;
            Begin(row.Signature, !row.Signed || row.Key != line.Key);
            Sig(Math.Round(d.Working * 100));
            Sig((int)d.Brake * 1000 + Math.Round(d.BrakeShare * 100));
            Sig(d.BrakeItem.Index);
            SigCause(d);
            Sig(line.Recipe.Order);
            Sig(d.Minutes > 0 ? 1 : 0);
            SigSegments(d);
            row.Signed = true;
            if (!_changed) return;

            row.Key = line.Key;
            row.Callsign = line.Callsign;
            row.RecipeText = line.Recipe.Name;
            row.Working = d.Working;
            row.UtilizationText = d.Minutes > 0 ? DiagnosisText.AddPercent(_text.Begin().Add("UTILIZACIÓN "), d.Working).Text(row.UtilizationText) : "UTILIZACIÓN: SIN MUESTRAS";
            row.Brake = d.Brake;
            row.Severity = d.Severity;
            row.BrakeText = DiagnosisText.AddBrakeWithShare(_text.Begin(), d, catalog).Text(row.BrakeText);
            row.BrakeItemName = d.BrakeItem.IsValid ? catalog[d.BrakeItem].Name : string.Empty;
            row.RootText = d.Brake == LineBrake.None && !d.Constraint ? string.Empty : DiagnosisText.AddRoot(_text.Begin().Add("CAUSA RAÍZ: "), d, catalog).Text(row.RootText);
            row.RemedyText = d.Brake == LineBrake.None ? string.Empty : DiagnosisText.AddRemedy(_text.Begin().Add("RECOMENDACIÓN: "), d, catalog).Text(row.RemedyText);
            row.CanApply = d.Executable;
            row.Constraint = d.Constraint;
            row.ConstraintText = d.Constraint ? DiagnosisText.AddCount(_text.Begin().Add("CUELLO DE BOTELLA DE "), d.Constrains, "LÍNEA", "LÍNEAS").Text(row.ConstraintText) : string.Empty;
            Segments(_text, row, d, catalog);
        }

        private void Bind(ResourceRow row, ResourceBrake rb, DiagnosticsState state, ItemCatalog catalog, bool primary)
        {
            LineDiagnosis worst = rb.Worst;
            bool material = rb.Brake == LineBrake.Material && rb.Item.IsValid;
            bool storage = rb.Brake == LineBrake.Storage && rb.Item.IsValid;
            Begin(row.Signature, !row.Signed || row.Key != rb.Key);
            Sig(rb.Lines);
            Sig(TextComposer.Printed(rb.Lost, "0.0"));
            Sig(primary ? 1 : 0);
            Sig(IndexOf(state, worst));
            Sig(material ? NumberFormatter.Printed(state.Supply(rb.Item)) : 0);
            Sig(material ? NumberFormatter.Printed(state.Demand(rb.Item)) : 0);
            Sig(material ? Gap(state.Shortfall(rb.Item)) : storage ? NumberFormatter.Printed(state.Excess(rb.Item)) : 0);
            SigCause(worst);
            SigLinesOf(state, rb);
            row.Signed = true;
            if (!_changed) return;

            row.Key = rb.Key;
            TextComposer t = _text;
            row.Name = DiagnosisText.AddResource(t.Begin(), rb.Brake, rb.Item, catalog).Text(row.Name);
            row.Lost = rb.Lost;
            DiagnosisText.AddCount(t.Begin().Add("FRENA "), rb.Lines, "LÍNEA", "LÍNEAS").Add(": ");
            row.LinesText = DiagnosisText.AddLinesOf(t, state, rb, 4).Text(row.LinesText);
            row.LostText = DiagnosisText.AddAmount(t.Begin(), rb.Lost).Add(" LÍNEAS EQUIVALENTES PERDIDAS").Text(row.LostText);
            if (material)
            {
                double supply = state.Supply(rb.Item), demand = state.Demand(rb.Item), shortfall = state.Shortfall(rb.Item);
                DiagnosisText.AddRate(t.Begin().Add("FABRICACIÓN "), supply).Add(" · CONSUMO ");
                DiagnosisText.AddRate(t, demand);
                if (shortfall > 1e-9) DiagnosisText.AddRate(t.Add(" · FALTAN "), shortfall);
                row.BalanceText = t.Text(row.BalanceText);
            }
            else if (storage)
            {
                row.BalanceText = DiagnosisText.AddRate(t.Begin().Add("PRODUCCIÓN PERDIDA POR FALTA DE HUECO "), state.Excess(rb.Item)).Text(row.BalanceText);
            }
            else
            {
                row.BalanceText = string.Empty;
            }

            row.RootText = worst != null ? DiagnosisText.AddRoot(t.Begin().Add("CAUSA RAÍZ: "), worst, catalog).Text(row.RootText) : string.Empty;
            row.RemedyText = worst != null ? DiagnosisText.AddRemedy(t.Begin().Add("RECOMENDACIÓN: "), worst, catalog).Text(row.RemedyText) : string.Empty;
            row.LineKey = worst != null ? worst.Line.Key : null;
            row.CanApply = worst != null && worst.Executable;
            row.Severity = worst != null ? worst.Severity : DiagnosisSeverity.Nominal;
            row.Primary = primary;
        }

        /// <summary>Trabajo y los cuatro frenos mayores (por encima del 2 %).</summary>
        private static void Segments(TextComposer t, LineDiagnosisRow row, LineDiagnosis d, ItemCatalog catalog)
        {
            BrakeSegment work = row.Segment(0);
            work.Brake = LineBrake.None;
            work.Share = d.Working;
            work.Kind = "work";
            work.Label = DiagnosisText.AddPercent(t.Begin().Add("TRABAJO "), d.Working).Text(work.Label);
            int used = 1;
            double last = double.PositiveInfinity;
            int lastBrake = 0;
            while (used < LineDiagnosisRow.Segments)
            {
                int pick = NextSegment(d, last, lastBrake, out double best);
                if (pick < 0) break;
                last = best;
                lastBrake = pick;
                BrakeSegment seg = row.Segment(used++);
                seg.Brake = (LineBrake)pick;
                seg.Share = best;
                seg.Kind = KindOf(seg.Brake);
                seg.Label = DiagnosisText.AddPercent(AddSegmentName(t.Begin(), d, seg.Brake, catalog).Add(' '), best).Text(seg.Label);
            }

            for (int i = used; i < LineDiagnosisRow.Segments; i++)
            {
                // Vacío como en una fila nueva (0.0.93): el hueco oculto no conserva el freno ni el color del tramo que tuvo.
                BrakeSegment seg = row.Segment(i);
                seg.Brake = LineBrake.None;
                seg.Share = 0;
                seg.Kind = "work";
                seg.Label = string.Empty;
            }
        }

        /// <summary>Material: la entrada que más capacidad cuesta; otros frenos, su recurso (compuesto en 0.0.93).</summary>
        private static TextComposer AddSegmentName(TextComposer into, LineDiagnosis d, LineBrake brake, ItemCatalog catalog)
        {
            if (brake == LineBrake.Material)
            {
                Data.Definitions.RecipeDefinition r = d.Line.Recipe;
                int top = -1;
                double best = 0;
                for (int k = 0; k < r.Inputs.Count && k < LineDiagnosis.MaxInputs; k++)
                {
                    if (d.InputShare(k) > best + 1e-12)
                    {
                        best = d.InputShare(k);
                        top = k;
                    }
                }

                return into.Add(top >= 0 ? catalog[r.Inputs[top].Item].Name : "MATERIAL");
            }

            return DiagnosisText.AddResource(into, brake, brake == d.Brake ? d.BrakeItem : brake == LineBrake.Storage ? d.Line.Recipe.Outputs[0].Item : ItemId.None, catalog);
        }

        /// <summary>Siguiente freno mayor sin repetir (orden estable por fracción y por índice); -1 si no queda ninguno del 2 %.</summary>
        private static int NextSegment(LineDiagnosis d, double last, int lastBrake, out double best)
        {
            int pick = -1;
            best = 0;
            for (int c = 1; c < LineDiagnosis.BrakeCount; c++)
            {
                double s = d.Share((LineBrake)c);
                bool below = s < last - 1e-12 || Math.Abs(s - last) <= 1e-12 && c > lastBrake;
                if (!below || s < 0.02) continue;
                if (s > best + 1e-12)
                {
                    best = s;
                    pick = c;
                }
            }

            return pick;
        }

        /// <summary>
        /// Los tramos de la barra tal como se dibujan (0.0.93): qué freno va en cada sitio, su porcentaje y, si es de
        /// material, qué entrada lo nombra. Antes se anotaba el porcentaje redondeado de cada freno en un orden fijo: dos
        /// frenos con el mismo porcentaje podían cambiar de sitio, uno del 1,96 % entrar en la barra al pasar del 2 % y la
        /// entrada que más cuesta cambiar, sin que la barra se recompusiera.
        /// </summary>
        private void SigSegments(LineDiagnosis d)
        {
            double last = double.PositiveInfinity;
            int lastBrake = 0;
            for (int used = 1; used < LineDiagnosisRow.Segments; used++)
            {
                int pick = NextSegment(d, last, lastBrake, out double best);
                Sig(pick);
                if (pick < 0) return;
                Sig(Math.Round(best * 100));
                Sig(pick == (int)LineBrake.Material ? TopInput(d) : -1);
                last = best;
                lastBrake = pick;
            }
        }

        /// <summary>La entrada que más capacidad cuesta (la que nombra el tramo de material), o -1.</summary>
        private static int TopInput(LineDiagnosis d)
        {
            Data.Definitions.RecipeDefinition r = d.Line.Recipe;
            int top = -1;
            double best = 0;
            for (int k = 0; k < r.Inputs.Count && k < LineDiagnosis.MaxInputs; k++)
            {
                if (d.InputShare(k) > best + 1e-12)
                {
                    best = d.InputShare(k);
                    top = k;
                }
            }

            return top;
        }

        /// <summary>
        /// Lo que escriben la causa raíz y la recomendación (0.0.93), para las tres puertas que las muestran: la fila de la
        /// línea, la del recurso y el cuello de botella principal. Antes cada una anotaba una parte: la principal no anotaba
        /// el artículo, el corte de energía ni la línea, la receta o el tipo de la recomendación; la del recurso tampoco, y
        /// ninguna la prioridad del depósito lleno ni la gravedad que colorea la fila.
        /// </summary>
        private void SigCause(LineDiagnosis d)
        {
            if (d == null)
            {
                Sig(-1);
                return;
            }

            Sig(0);
            Sig((int)d.Root * 100 + (int)d.RootBrake + (int)d.RootRoom * 10000 + Math.Round(d.RootFill * 100) * 100000);
            Sig(d.RootLine != null ? d.RootLine.Serial * 1000 + d.RootLine.Definition.Order : -1);
            Sig(d.RootItem.Index);
            Sig((int)d.RootCut * 2 + (d.RootOutlet ? 1 : 0));
            Sig((int)d.RootPriority);
            Sig(Gap(d.RootGap));
            Sig((int)d.Remedy * 1000 + d.Constrains);
            Sig(d.RemedyLine != null ? d.RemedyLine.Serial * 1000 + d.RemedyLine.Definition.Order : -1);
            Sig(d.RemedyAmount * 4096 + d.RemedyItem.Index + 1);
            Sig(d.RemedyRecipe != null ? d.RemedyRecipe.Order : -1);
            Sig(d.RemedyType != null ? d.RemedyType.Order : d.RemedyGenerator != null ? 100000 + d.RemedyGenerator.Order : d.RemedyUpgrade != null ? 200000 + d.RemedyUpgrade.Order : -1);
            Sig((int)d.Severity);
        }

        /// <summary>
        /// Las líneas que nombra «FRENA 2 LÍNEAS: PRN-1, PRN-2» (0.0.93): antes solo se anotaba cuántas, y si una dejaba de
        /// frenarse por el recurso y otra empezaba, seguía nombrando la de antes.
        /// </summary>
        private void SigLinesOf(DiagnosticsState state, ResourceBrake rb)
        {
            int shown = 0;
            for (int i = 0; i < state.Lines.Count && shown < 4; i++)
            {
                LineDiagnosis d = state.Lines[i];
                if (!DiagnosisText.Matches(d, rb)) continue;
                Sig(d.Line.Serial * 1000 + d.Line.Definition.Order);
                shown++;
            }

            Sig(-1 - shown);
        }

        /// <summary>Familia de color de un freno.</summary>
        public static string KindOf(LineBrake brake)
        {
            switch (brake)
            {
                case LineBrake.None:
                    return "work";
                case LineBrake.Material:
                    return "material";
                case LineBrake.Storage:
                    return "storage";
                case LineBrake.Power:
                    return "power";
                case LineBrake.Parts:
                case LineBrake.Repair:
                case LineBrake.Maintenance:
                case LineBrake.Wear:
                    return "maint";
                case LineBrake.Target:
                case LineBrake.Off:
                    return "idle";
                default:
                    return "transient";
            }
        }

        /// <summary>
        /// Una tasa que el texto solo escribe por encima de 1e-9 («FALTAN 12.35 K/H»), tal como la escribe (0.0.93). Antes se
        /// anotaban tres cifras significativas redondeadas al par: en los miles el formateador escribe hasta cinco, y
        /// «12.34 K» y «12.35 K» firmaban igual.
        /// </summary>
        private static double Gap(double perHour) => perHour > 1e-9 ? NumberFormatter.Printed(perHour) : -1;

        private void Begin(double[] target, bool force)
        {
            _target = target;
            _slot = 0;
            _changed = force;
        }

        private void Sig(double value)
        {
            if (!_target[_slot].Equals(value))
            {
                _target[_slot] = value;
                _changed = true;
            }

            _slot++;
        }

        /// <summary>Ejecuta la recomendación vigente para una línea.</summary>
        public static ApplyRemedyCommand Apply(GameManager game, string lineKey)
        {
            if (game == null || game.State != GameState.Running || string.IsNullOrEmpty(lineKey)) return null;
            var cmd = new ApplyRemedyCommand(lineKey);
            game.Enqueue(cmd);
            return cmd;
        }
    }
}
