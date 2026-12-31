using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Data.Catalog
{
    /// <summary>
    /// Coherencia de display.json (0.0.84): un marco de referencia, bandas de proporción contiguas de 0 a sin límite y
    /// modos de ventana que coinciden uno a uno con las opciones del ajuste MODO DE VENTANA.
    /// </summary>
    internal static class DisplayValidator
    {
        public const string WindowSetting = "set.display.window";

        public const int MinAspects = 3;

        public const int MaxAspects = 10;

        public const int MaxWindows = 6;

        public const int MaxName = 32;

        public const int MaxAbbreviation = 8;

        public const int MaxDescription = 260;

        /// <summary>La última banda llega al menos hasta aquí: más ancho no lo fabrica nadie.</summary>
        public const double OpenAspect = 10;

        public static void Validate(CatalogReader r, List<DisplayDefinition> list, IReadOnlyList<SettingDefinition> settings)
        {
            if (list.Count == 0) return;
            DisplayDefinition frame = null;
            var aspects = new List<DisplayDefinition>();
            var windows = new List<DisplayDefinition>();
            var abbreviations = new HashSet<string>(StringComparer.Ordinal);
            foreach (DisplayDefinition d in list)
            {
                string at = "display.json [" + d.Id + "]: ";
                if (d.Name.Length > MaxName) r.Error(at + "nombre de más de " + MaxName + " caracteres.");
                if (d.Abbreviation.Length > MaxAbbreviation) r.Error(at + "rótulo corto de más de " + MaxAbbreviation + " caracteres.");
                if (d.Description.Length == 0 || d.Description.Length > MaxDescription) r.Error(at + "descripción vacía o de más de " + MaxDescription + " caracteres.");
                if (!abbreviations.Add(d.Kind + "|" + d.Abbreviation)) r.Error(at + "rótulo corto repetido '" + d.Abbreviation + "'.");
                switch (d.Kind)
                {
                    case DisplayKind.Frame:
                        if (frame != null) r.Error(at + "hay más de un marco de referencia ('" + frame.Id + "').");
                        else frame = d;
                        break;
                    case DisplayKind.Aspect:
                        aspects.Add(d);
                        break;
                    case DisplayKind.Window:
                        windows.Add(d);
                        break;
                }
            }

            if (frame == null)
            {
                r.Error("display.json: falta el marco de referencia (kind Frame).");
                return;
            }

            Frame(r, frame);
            Aspects(r, aspects, frame);
            Windows(r, windows, frame, settings);
        }

        private static void Frame(CatalogReader r, DisplayDefinition f)
        {
            string at = "display.json [" + f.Id + "]: ";
            if (f.MinWidth > f.ReferenceWidth || f.MinHeight > f.ReferenceHeight) r.Error(at + "la ventana mínima supera la resolución de referencia.");
            if (f.MinWidth < f.MinHeight) r.Error(at + "la ventana mínima debe ser apaisada.");
            double floor = f.TextFloor / f.SmallestFont;
            if (floor > f.MaxScale) r.Error(at + "el mínimo legible exige una escala (" + Num(floor) + ") por encima de la máxima (" + Num(f.MaxScale) + ").");
            if (floor > 1.5) r.Error(at + "el mínimo legible exige una escala de " + Num(floor) + ": suba el cuerpo de letra más pequeño de la hoja.");
            if (f.TabStripCompact >= f.TabStrip) r.Error(at + "la columna de secciones compacta no es más estrecha que la completa.");
            if (f.TabRowCompact > f.TabRow) r.Error(at + "la fila de sección compacta es más alta que la completa.");
            if (f.FrameMin > f.FrameMax) r.Error(at + "lienzo de página con mínimo por encima del máximo.");
            if (f.PageHeight - f.FrameReserve < f.FrameMin) r.Error(at + "en la página mínima no cabe el lienzo mínimo con sus rótulos.");
            if (f.Hysteresis > 0.1) r.Error(at + "histéresis de proporción por encima del 10 %.");
            if (f.PageWidth + f.TabStripCompact + f.PagePadding > f.ReferenceWidth) r.Error(at + "la página mínima no cabe en la resolución de referencia.");
            if (f.PageHeight + f.TopBar + f.Banner + f.RadioHead + f.RadioLines * f.RadioLine > f.ReferenceHeight) r.Error(at + "la página mínima y la radio no caben en el alto de referencia.");
        }

        private static void Aspects(CatalogReader r, List<DisplayDefinition> aspects, DisplayDefinition frame)
        {
            if (aspects.Count < MinAspects || aspects.Count > MaxAspects)
            {
                r.Error("display.json: se esperan entre " + MinAspects + " y " + MaxAspects + " bandas de proporción; hay " + aspects.Count + ".");
                return;
            }

            aspects.Sort((a, b) => a.MinAspect.CompareTo(b.MinAspect));
            if (aspects[0].MinAspect != 0) r.Error("display.json [" + aspects[0].Id + "]: la primera banda de proporción debe empezar en 0.");
            if (aspects[aspects.Count - 1].MaxAspect < OpenAspect) r.Error("display.json [" + aspects[aspects.Count - 1].Id + "]: la última banda debe llegar al menos a " + Num(OpenAspect) + ".");
            for (int i = 0; i < aspects.Count; i++)
            {
                DisplayDefinition a = aspects[i];
                string at = "display.json [" + a.Id + "]: ";
                if (!(a.MaxAspect > a.MinAspect)) r.Error(at + "banda de proporción vacía o invertida.");
                if (i > 0 && Math.Abs(aspects[i - 1].MaxAspect - a.MinAspect) > 1e-9)
                {
                    r.Error(at + "la banda no empieza donde acaba '" + aspects[i - 1].Id + "' (" + Num(aspects[i - 1].MaxAspect) + " frente a " + Num(a.MinAspect) + ").");
                }

                bool open = i == aspects.Count - 1;
                if (!open && a.MinAspect > 0 && a.MaxAspect - a.MinAspect < 2 * frame.Hysteresis * a.MaxAspect)
                {
                    r.Error(at + "banda más estrecha que dos veces la histéresis: la disposición no se asentaría.");
                }

                if (a.Radio == RadioDock.Side && (a.Share < 0.15 || a.Share > 0.40)) r.Error(at + "radio lateral fuera del 15-40 % del ancho.");
                if (a.Radio == RadioDock.Bottom && (a.Share < 0.18 || a.Share > 0.45)) r.Error(at + "radio inferior fuera del 18-45 % del alto.");
                if (a.Radio == RadioDock.Side && a.MinAspect < 1.9) r.Error(at + "la radio lateral es solo para panorámicas (desde 1.9).");
                if (a.MaxContent != 0 && a.MaxContent < frame.ReferenceWidth) r.Error(at + "tope de contenido por debajo del ancho de referencia.");
            }
        }

        private static void Windows(CatalogReader r, List<DisplayDefinition> windows, DisplayDefinition frame, IReadOnlyList<SettingDefinition> settings)
        {
            if (windows.Count == 0 || windows.Count > MaxWindows)
            {
                r.Error("display.json: se esperan entre 1 y " + MaxWindows + " modos de ventana; hay " + windows.Count + ".");
                return;
            }

            bool full = false;
            foreach (DisplayDefinition w in windows)
            {
                string at = "display.json [" + w.Id + "]: ";
                bool sized = w.Width > 0 || w.Height > 0;
                if (w.Mode == WindowMode.FullScreen)
                {
                    full = true;
                    if (sized || w.Fraction > 0) r.Error(at + "la pantalla completa no lleva medida ni fracción: usa la del escritorio.");
                    continue;
                }

                if (sized == w.Fraction > 0) r.Error(at + "una ventana lleva medida fija o fracción del escritorio, una de las dos.");
                if (w.Fraction > 0 && (w.Fraction < 0.3 || w.Fraction > 0.95)) r.Error(at + "fracción del escritorio fuera de 0.3-0.95.");
                if (sized && (w.Width < frame.MinWidth || w.Height < frame.MinHeight))
                {
                    r.Error(at + "ventana de " + w.Width + "×" + w.Height + " por debajo del mínimo admitido (" + frame.MinWidth + "×" + frame.MinHeight + ").");
                }
            }

            if (!full) r.Error("display.json: falta un modo de pantalla completa.");
            if (settings == null || settings.Count == 0) return;
            SettingDefinition setting = null;
            foreach (SettingDefinition s in settings)
            {
                if (s.Id == WindowSetting) setting = s;
            }

            if (setting == null || setting.Kind != SettingKind.Choice)
            {
                r.Error("display.json: falta el ajuste de elección '" + WindowSetting + "' en settings.json.");
                return;
            }

            foreach (DisplayDefinition w in windows)
            {
                if (setting.OptionIndex(w.SettingValue) < 0) r.Error("display.json [" + w.Id + "]: '" + WindowSetting + "' no ofrece la opción '" + w.SettingValue + "'.");
            }

            foreach (SettingOption o in setting.Options)
            {
                bool found = false;
                foreach (DisplayDefinition w in windows) found |= w.SettingValue == o.Value;
                if (!found) r.Error("settings.json [" + WindowSetting + "]: la opción '" + o.Value + "' no tiene modo de ventana en display.json.");
            }
        }

        private static string Num(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    }
}
