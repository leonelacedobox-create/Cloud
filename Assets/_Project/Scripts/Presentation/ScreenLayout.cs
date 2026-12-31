using System;
using System.Globalization;
using System.Text;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Presentation
{
    /// <summary>
    /// Disposición de la consola para una pantalla (0.0.84): escala efectiva, lienzo lógico, posición de la radio,
    /// columna de secciones y comprobación de que todo cabe. La aplica la vista; la calcula <see cref="ScreenLayout"/>.
    /// </summary>
    public sealed class ScreenArrangement
    {
        /// <summary>Ventana en píxeles físicos.</summary>
        public int Width { get; internal set; }

        public int Height { get; internal set; }

        public double Ratio { get; internal set; }

        public DisplayDefinition Aspect { get; internal set; }

        /// <summary>Escala pedida en ESCALA DE LA CONSOLA (1 = 100 %).</summary>
        public double Requested { get; internal set; }

        /// <summary>Escala que daría la regla de la referencia sin mínimos ni topes.</summary>
        public double Natural { get; internal set; }

        /// <summary>Escala aplicada: píxeles físicos por píxel lógico de la hoja.</summary>
        public double Scale { get; internal set; }

        /// <summary>Lienzo lógico: lo que ve la hoja de estilo.</summary>
        public double LogicalWidth { get; internal set; }

        public double LogicalHeight { get; internal set; }

        /// <summary>Ancho lógico que ocupa la consola (menor que el lienzo con tope de contenido).</summary>
        public double ContentWidth { get; internal set; }

        public RadioDock Radio { get; internal set; }

        /// <summary>Alto de la radio (abajo) o ancho (lateral), en píxeles lógicos.</summary>
        public double RadioSize { get; internal set; }

        public bool CompactTabs { get; internal set; }

        /// <summary>Área lógica de página que queda.</summary>
        public double PageWidth { get; internal set; }

        public double PageHeight { get; internal set; }

        /// <summary>Alto disponible para la columna de secciones y alto que pide.</summary>
        /// <summary>Alto de los lienzos de página (plano de fábrica): el de la página menos sus rótulos, entre mínimo y máximo.</summary>
        public double FrameHeight { get; internal set; }

        public double TabSpace { get; internal set; }

        public double TabNeed { get; internal set; }

        public int RadioLines { get; internal set; }

        /// <summary>Texto más pequeño de la hoja en píxeles de pantalla.</summary>
        public double SmallestText { get; internal set; }

        /// <summary>Escala subida al mínimo legible.</summary>
        public bool Floored { get; internal set; }

        /// <summary>Escala rebajada para que quepa.</summary>
        public bool Limited { get; internal set; }

        /// <summary>Ni al mínimo legible cabe: ventana por debajo del mínimo; las páginas se desplazan.</summary>
        public bool BelowMinimum { get; internal set; }

        /// <summary>Peldaño de degradación: 0 la disposición propia de la proporción; más alto, más recortada.</summary>
        public int Step { get; internal set; }

        public bool Fits { get; internal set; }

        public string Summary { get; internal set; } = string.Empty;

        public string Detail { get; internal set; } = string.Empty;

        /// <summary>Misma disposición a efectos de la vista (escala, radio, columna y tope).</summary>
        public bool SameLayout(ScreenArrangement other)
        {
            return other != null && other.Scale == Scale && other.Radio == Radio && other.RadioSize == RadioSize
                && other.CompactTabs == CompactTabs && other.ContentWidth == ContentWidth && other.BelowMinimum == BelowMinimum
                && other.FrameHeight == FrameHeight;
        }
    }

    /// <summary>
    /// Cálculo de la disposición (0.0.84), C# puro. Escala natural por la regla de la referencia de display.json (mezcla
    /// lineal de las razones de ancho y alto según la banda de proporción), por la escala pedida; nunca por debajo del
    /// mínimo legible ni por encima del tope. Después busca, en orden de preferencia, la primera disposición que cabe:
    /// la propia de la banda, la columna de secciones compacta, la radio abajo y, por último, escalas menores hasta el
    /// mínimo legible. Con histéresis en la banda y holgura para volver a una disposición mejor, al arrastrar la
    /// ventana la consola no oscila. Sin asignaciones mientras la ventana y la escala no cambian.
    /// </summary>
    public sealed class ScreenLayout
    {
        /// <summary>Factor de cada rebaja de escala cuando ninguna disposición cabe.</summary>
        public const double ReductionStep = 0.95;

        public const int MaxReductions = 24;

        private readonly DisplayCatalog _catalog;
        private int _width = -1;
        private int _height = -1;
        private int _percent = -1;
        private int _tabs = -1;

        public ScreenLayout(DisplayCatalog catalog)
        {
            _catalog = catalog ?? DisplayCatalog.Empty;
        }

        public ScreenArrangement Current { get; private set; }

        /// <summary>Sube cada vez que cambia la disposición que ve la vista.</summary>
        public int Revision { get; private set; }

        public int Solves { get; private set; }

        public bool IsEmpty => _catalog.IsEmpty;

        /// <summary>Recalcula si cambian la ventana, la escala pedida o el número de secciones. Devuelve si cambió la disposición.</summary>
        public bool Update(int width, int height, int scalePercent, int tabs)
        {
            if (_catalog.IsEmpty) return false;
            if (width == _width && height == _height && scalePercent == _percent && tabs == _tabs) return false;
            _width = width;
            _height = height;
            _percent = scalePercent;
            _tabs = tabs;
            Solves++;
            ScreenArrangement next = Solve(_catalog, width, height, scalePercent, tabs, Current);
            bool changed = !next.SameLayout(Current);
            Current = next;
            if (changed) Revision++;
            return changed;
        }

        /// <summary>Olvida la disposición anterior (sin histéresis en el próximo cálculo).</summary>
        public void Reset()
        {
            _width = _height = _percent = _tabs = -1;
            Current = null;
        }

        /// <summary>Regla de la referencia: mezcla lineal de las razones de ancho y alto (0 manda el ancho, 1 el alto).</summary>
        public static double NaturalScale(DisplayDefinition frame, DisplayDefinition aspect, int width, int height)
        {
            double rw = width / (double)frame.ReferenceWidth;
            double rh = height / (double)frame.ReferenceHeight;
            return rw + (rh - rw) * aspect.Match;
        }

        /// <summary>Escala mínima legible: el texto más pequeño de la hoja llega al mínimo de píxeles de pantalla.</summary>
        public static double FloorScale(DisplayDefinition frame) => frame.TextFloor / frame.SmallestFont;

        /// <summary>Banda de proporción con histéresis: se conserva la anterior mientras la proporción no salga de ella por más de la banda.</summary>
        public static DisplayDefinition AspectFor(DisplayCatalog catalog, double ratio, DisplayDefinition previous)
        {
            if (previous != null)
            {
                double h = catalog.Frame.Hysteresis;
                double low = previous.MinAspect * (1 - h);
                double high = previous.MaxAspect * (1 + h);
                if (ratio >= low && ratio < high) return previous;
            }

            return catalog.AspectFor(ratio);
        }

        public static ScreenArrangement Solve(DisplayCatalog catalog, int width, int height, int scalePercent, int tabs, ScreenArrangement previous)
        {
            DisplayDefinition f = catalog.Frame;
            width = Math.Max(1, width);
            height = Math.Max(1, height);
            tabs = Math.Max(0, tabs);
            double ratio = width / (double)height;
            DisplayDefinition aspect = AspectFor(catalog, ratio, previous?.Aspect);
            double requested = Math.Max(0.25, Math.Min(4, scalePercent / 100.0));
            double natural = NaturalScale(f, aspect, width, height) * requested;
            double floor = FloorScale(f);
            double scale = Math.Max(floor, Math.Min(f.MaxScale, natural));

            int candidates = aspect.Radio == RadioDock.Side ? 4 : 2;
            var a = new ScreenArrangement();
            int previousStep = previous != null && previous.Aspect == aspect ? previous.Step : -1;
            bool fit = false;
            for (int step = 0; step < candidates && !fit; step++)
            {
                Measure(f, aspect, width, height, scale, step, tabs, a);
                a.Step = step;
                fit = Fits(f, a, previousStep > step ? f.Margin : 0);
            }

            // Ninguna disposición cabe a la escala pedida: escalas menores, hasta el mínimo legible.
            double reduced = scale;
            for (int k = 1; !fit && k <= MaxReductions && reduced > floor; k++)
            {
                reduced = Math.Max(floor, scale * Math.Pow(ReductionStep, k));
                int step = candidates - 1 + k;
                Measure(f, aspect, width, height, reduced, candidates - 1, tabs, a);
                a.Step = step;
                fit = Fits(f, a, previousStep > step ? f.Margin : 0);
            }

            a.Fits = fit;
            a.Width = width;
            a.Height = height;
            a.Ratio = ratio;
            a.Aspect = aspect;
            a.Requested = requested;
            a.Natural = natural;
            a.Floored = natural < floor;
            a.Limited = a.Scale < scale - 1e-9;
            a.BelowMinimum = !a.Fits;
            a.SmallestText = f.SmallestFont * a.Scale;
            a.Summary = SummaryOf(a);
            a.Detail = DetailOf(f, a);
            return a;
        }

        /// <summary>Mide una disposición: 0..3 = radio propia o abajo con secciones completas o compactas.</summary>
        private static void Measure(DisplayDefinition f, DisplayDefinition aspect, int width, int height, double scale, int layout, int tabs, ScreenArrangement into)
        {
            bool sideFirst = aspect.Radio == RadioDock.Side;
            RadioDock dock = sideFirst && layout < 2 ? RadioDock.Side : RadioDock.Bottom;
            bool compact = sideFirst ? (layout == 1 || layout == 3) : layout == 1;
            double lw = width / scale;
            double lh = height / scale;
            double content = aspect.MaxContent > 0 ? Math.Min(lw, aspect.MaxContent) : lw;
            double body = lh - f.TopBar - f.Banner;
            double tabsWidth = compact ? f.TabStripCompact : f.TabStrip;
            double share = dock == aspect.Radio ? aspect.Share : BottomShare(aspect);
            double radio;
            double pageW;
            double pageH;
            double tabSpace;
            if (dock == RadioDock.Side)
            {
                radio = Math.Max(f.RadioSideMin, content * share);
                pageW = content - tabsWidth - radio - f.PagePadding;
                pageH = body - f.PagePadding;
                tabSpace = body;
            }
            else
            {
                radio = Math.Max(f.RadioHead + f.RadioLines * f.RadioLine, body * share);
                pageW = content - tabsWidth - f.PagePadding;
                pageH = body - radio - f.PagePadding;
                tabSpace = body - radio;
            }

            into.Scale = scale;
            into.LogicalWidth = lw;
            into.LogicalHeight = lh;
            into.ContentWidth = content;
            into.Radio = dock;
            into.RadioSize = Math.Floor(radio);
            into.CompactTabs = compact;
            into.PageWidth = pageW;
            into.PageHeight = pageH;
            into.TabSpace = tabSpace;
            into.FrameHeight = Math.Floor(Math.Max(f.FrameMin, Math.Min(f.FrameMax, pageH - f.FrameReserve)));
            into.TabNeed = f.TabHead + tabs * (compact ? f.TabRowCompact : f.TabRow);
            double radioHeight = dock == RadioDock.Side ? body : radio;
            into.RadioLines = (int)Math.Floor(Math.Max(0, radioHeight - f.RadioHead) / f.RadioLine);
        }

        /// <summary>Parte del alto que toma la radio cuando una panorámica la baja: la de la referencia.</summary>
        private static double BottomShare(DisplayDefinition aspect) => aspect.Radio == RadioDock.Bottom ? aspect.Share : 0.30;

        private static bool Fits(DisplayDefinition f, ScreenArrangement a, int margin)
        {
            return a.PageWidth >= f.PageWidth + margin
                && a.PageHeight >= f.PageHeight + margin
                && a.TabSpace >= a.TabNeed + margin
                && a.RadioLines >= f.RadioLines;
        }

        private static string SummaryOf(ScreenArrangement a)
        {
            var b = new StringBuilder(160);
            b.Append("PANTALLA ").Append(a.Width).Append('×').Append(a.Height).Append(" · ").Append(a.Aspect.Name)
                .Append(" · ESCALA ").Append(Num(a.Scale, "0.00")).Append(" · LIENZO ")
                .Append((int)Math.Round(a.LogicalWidth)).Append('×').Append((int)Math.Round(a.LogicalHeight))
                .Append(a.Radio == RadioDock.Side ? " · RADIO LATERAL" : " · RADIO INFERIOR")
                .Append(a.CompactTabs ? " · SECCIONES COMPACTAS" : " · SECCIONES COMPLETAS");
            return b.ToString();
        }

        private static string DetailOf(DisplayDefinition f, ScreenArrangement a)
        {
            var b = new StringBuilder(240);
            b.Append("TEXTO MÍNIMO ").Append(Num(a.SmallestText, "0.0")).Append(" PX DE PANTALLA · PÁGINA ")
                .Append((int)Math.Floor(a.PageWidth)).Append('×').Append((int)Math.Floor(a.PageHeight))
                .Append(" · RADIO ").Append(a.RadioLines).Append(" LÍNEAS");
            if (a.ContentWidth < a.LogicalWidth - 0.5) b.Append(" · CONSOLA CENTRADA A ").Append((int)a.ContentWidth);
            if (a.BelowMinimum)
            {
                b.Append(". VENTANA POR DEBAJO DEL MÍNIMO ADMITIDO (").Append(f.MinWidth).Append('×').Append(f.MinHeight).Append("): LAS PÁGINAS SE DESPLAZAN");
            }
            else if (a.Floored)
            {
                b.Append(". ESCALA ELEVADA AL MÍNIMO LEGIBLE (PEDIDA ").Append((int)Math.Round(a.Requested * 100)).Append(" %)");
            }
            else if (a.Limited)
            {
                b.Append(". ESCALA REBAJADA PARA CABER (PEDIDA ").Append((int)Math.Round(a.Requested * 100)).Append(" %)");
            }

            return b.Append('.').ToString();
        }

        internal static string Num(double v, string format) => v.ToString(format, CultureInfo.InvariantCulture);
    }

    /// <summary>Medida que pide un modo de ventana sobre un escritorio (0.0.84).</summary>
    public struct WindowPlan
    {
        public int Width;

        public int Height;

        public bool FullScreen;

        public string Text;

        /// <summary>
        /// Pantalla completa: el escritorio. Ventana por fracción: esa parte del escritorio en su proporción. Ventana fija:
        /// su medida, recortada al 90 % del escritorio si no cabe. Nunca por debajo de la ventana mínima admitida salvo que
        /// el escritorio sea menor; medidas pares.
        /// </summary>
        public static WindowPlan For(DisplayDefinition window, DisplayDefinition frame, int desktopWidth, int desktopHeight)
        {
            desktopWidth = Math.Max(1, desktopWidth);
            desktopHeight = Math.Max(1, desktopHeight);
            var plan = new WindowPlan { FullScreen = window == null || window.Mode == WindowMode.FullScreen };
            if (plan.FullScreen)
            {
                plan.Width = desktopWidth;
                plan.Height = desktopHeight;
            }
            else
            {
                double w;
                double h;
                if (window.Fraction > 0)
                {
                    w = desktopWidth * window.Fraction;
                    h = desktopHeight * window.Fraction;
                }
                else
                {
                    w = window.Width;
                    h = window.Height;
                    double fit = Math.Min(1, Math.Min(desktopWidth * 0.9 / w, desktopHeight * 0.9 / h));
                    w *= fit;
                    h *= fit;
                }

                if (frame != null)
                {
                    w = Math.Max(w, Math.Min(frame.MinWidth, desktopWidth));
                    h = Math.Max(h, Math.Min(frame.MinHeight, desktopHeight));
                }

                plan.Width = Even(Math.Min(w, desktopWidth));
                plan.Height = Even(Math.Min(h, desktopHeight));
            }

            string name = window != null ? window.Name : "PANTALLA COMPLETA";
            plan.Text = name + " " + plan.Width + "×" + plan.Height + " SOBRE ESCRITORIO " + desktopWidth + "×" + desktopHeight;
            return plan;
        }

        private static int Even(double v)
        {
            int n = (int)Math.Floor(v);
            return Math.Max(2, n - (n & 1));
        }
    }
}
