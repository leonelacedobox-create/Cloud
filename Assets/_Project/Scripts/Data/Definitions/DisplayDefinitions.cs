using System;
using System.Collections.Generic;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de entrada de display.json (0.0.84).</summary>
    public enum DisplayKind
    {
        /// <summary>Marco de referencia: resolución de diseño, mínimos de legibilidad y medidas fijas de la consola.</summary>
        Frame = 0,

        /// <summary>Banda de proporción de pantalla (4:3, 16:10, 16:9, 21:9, 32:9...) con su disposición.</summary>
        Aspect = 1,

        /// <summary>Modo de ventana de escritorio (pantalla completa, ventana, ventana compacta).</summary>
        Window = 2,
    }

    /// <summary>Dónde va la consola de radio: bajo las páginas o en columna a su derecha.</summary>
    public enum RadioDock
    {
        Bottom = 0,
        Side = 1,
    }

    /// <summary>Cómo ocupa la ventana el escritorio.</summary>
    public enum WindowMode
    {
        /// <summary>Ventana sin bordes a toda la pantalla, a la resolución del escritorio.</summary>
        FullScreen = 0,

        Windowed = 1,
    }

    /// <summary>
    /// Entrada de display.json (0.0.84): marco de referencia de la consola, bandas de proporción con su disposición y
    /// modos de ventana. Las medidas de la consola van en píxeles lógicos (los de la hoja de estilo); la legibilidad, en
    /// píxeles físicos de la pantalla.
    /// </summary>
    public sealed class DisplayDefinition : IDefinition
    {
        public string Id { get; set; } = string.Empty;

        public DisplayKind Kind { get; set; }

        public string Name { get; set; } = string.Empty;

        /// <summary>Rótulo corto ("16:9", "21:9", "VENT.").</summary>
        public string Abbreviation { get; set; } = string.Empty;

        public int Order { get; set; }

        public string Description { get; set; } = string.Empty;

        // ── Marco (Frame) ──

        /// <summary>Resolución de diseño de la consola (1920×1080): a ella corresponde la escala 1.</summary>
        public int ReferenceWidth { get; set; }

        public int ReferenceHeight { get; set; }

        /// <summary>Ventana mínima admitida, en píxeles físicos: por debajo la consola se desplaza.</summary>
        public int MinWidth { get; set; }

        public int MinHeight { get; set; }

        /// <summary>Tamaño físico mínimo del texto más pequeño de la hoja, en píxeles de pantalla.</summary>
        public double TextFloor { get; set; }

        /// <summary>Cuerpo de letra más pequeño de la hoja de estilo, en píxeles lógicos.</summary>
        public double SmallestFont { get; set; }

        /// <summary>Escala máxima (píxeles físicos por lógico) para pantallas de muy alta densidad.</summary>
        public double MaxScale { get; set; }

        /// <summary>Banda de histéresis de la proporción (fracción): evita que la disposición oscile al arrastrar la ventana.</summary>
        public double Hysteresis { get; set; }

        /// <summary>Holgura, en píxeles lógicos, para volver a una disposición mejor tras degradarla.</summary>
        public int Margin { get; set; }

        /// <summary>Alto de la barra superior.</summary>
        public int TopBar { get; set; }

        /// <summary>Alto reservado para la banda de alertas.</summary>
        public int Banner { get; set; }

        /// <summary>Ancho de la columna de secciones completa.</summary>
        public int TabStrip { get; set; }

        /// <summary>Ancho de la columna de secciones compacta (atajo y rótulo corto).</summary>
        public int TabStripCompact { get; set; }

        /// <summary>Alto de una fila de sección completa y compacta, y de la cabecera de la columna.</summary>
        public int TabRow { get; set; }

        public int TabRowCompact { get; set; }

        public int TabHead { get; set; }

        /// <summary>Relleno de la página (suma de ambos lados).</summary>
        public int PagePadding { get; set; }

        /// <summary>Área mínima de página que toda pestaña necesita sin desplazamiento lateral.</summary>
        public int PageWidth { get; set; }

        public int PageHeight { get; set; }

        /// <summary>Alto de los lienzos de página (plano de fábrica, mapa, gráficas): mínimo y máximo.</summary>
        public int FrameMin { get; set; }

        public int FrameMax { get; set; }

        /// <summary>Alto de página que dejan los rótulos y mandos sobre el lienzo.</summary>
        public int FrameReserve { get; set; }

        /// <summary>Líneas mínimas de tráfico de radio a la vista.</summary>
        public int RadioLines { get; set; }

        /// <summary>Alto de una línea de tráfico y de la cabecera y herramientas de la consola de radio.</summary>
        public int RadioLine { get; set; }

        public int RadioHead { get; set; }

        /// <summary>Ancho mínimo de la consola de radio en columna lateral.</summary>
        public int RadioSideMin { get; set; }

        // ── Proporción (Aspect) ──

        /// <summary>Banda de proporción ancho/alto: [MinAspect, MaxAspect).</summary>
        public double MinAspect { get; set; }

        public double MaxAspect { get; set; }

        /// <summary>Regla de escala sobre la referencia: 0 manda el ancho, 1 manda el alto.</summary>
        public double Match { get; set; }

        public RadioDock Radio { get; set; }

        /// <summary>Parte del alto (radio abajo) o del ancho (radio lateral) que ocupa la consola de radio.</summary>
        public double Share { get; set; }

        /// <summary>Ancho lógico máximo del contenido (0 = sin tope): en superpanorámicas la consola se centra.</summary>
        public int MaxContent { get; set; }

        // ── Ventana (Window) ──

        public WindowMode Mode { get; set; }

        /// <summary>Parte del escritorio que ocupa la ventana (0 si tiene medida fija).</summary>
        public double Fraction { get; set; }

        /// <summary>Medida fija de la ventana en píxeles físicos (0 si va por fracción).</summary>
        public int Width { get; set; }

        public int Height { get; set; }

        /// <summary>Valor del ajuste set.display.window que la elige ("win.compact" → "compact").</summary>
        public string SettingValue => Id.StartsWith(DisplayCatalog.WindowPrefix, StringComparison.Ordinal) ? Id.Substring(DisplayCatalog.WindowPrefix.Length) : Id;
    }

    /// <summary>Lectura ordenada de display.json: el marco, las bandas de proporción de menor a mayor y los modos de ventana.</summary>
    public sealed class DisplayCatalog
    {
        public const string WindowPrefix = "win.";

        public static readonly DisplayCatalog Empty = new DisplayCatalog(Array.Empty<DisplayDefinition>());

        private readonly List<DisplayDefinition> _aspects = new List<DisplayDefinition>();
        private readonly List<DisplayDefinition> _windows = new List<DisplayDefinition>();

        public DisplayCatalog(IReadOnlyList<DisplayDefinition> entries)
        {
            Entries = entries ?? Array.Empty<DisplayDefinition>();
            for (int i = 0; i < Entries.Count; i++)
            {
                DisplayDefinition d = Entries[i];
                switch (d.Kind)
                {
                    case DisplayKind.Frame:
                        if (Frame == null) Frame = d;
                        break;
                    case DisplayKind.Aspect:
                        _aspects.Add(d);
                        break;
                    case DisplayKind.Window:
                        _windows.Add(d);
                        break;
                }
            }

            _aspects.Sort((a, b) => a.MinAspect.CompareTo(b.MinAspect));
        }

        public IReadOnlyList<DisplayDefinition> Entries { get; }

        public DisplayDefinition Frame { get; }

        /// <summary>Bandas de proporción de la más estrecha a la más ancha, contiguas desde 0.</summary>
        public IReadOnlyList<DisplayDefinition> Aspects => _aspects;

        public IReadOnlyList<DisplayDefinition> Windows => _windows;

        public bool IsEmpty => Frame == null || _aspects.Count == 0;

        /// <summary>Banda que contiene la proporción; fuera de todas, la más próxima.</summary>
        public DisplayDefinition AspectFor(double ratio)
        {
            if (_aspects.Count == 0) return null;
            for (int i = 0; i < _aspects.Count; i++)
            {
                DisplayDefinition a = _aspects[i];
                if (ratio >= a.MinAspect && ratio < a.MaxAspect) return a;
            }

            return ratio < _aspects[0].MinAspect ? _aspects[0] : _aspects[_aspects.Count - 1];
        }

        /// <summary>Modo de ventana por su valor de ajuste ("full", "window", "compact"); null si no existe.</summary>
        public DisplayDefinition Window(string settingValue)
        {
            if (string.IsNullOrEmpty(settingValue)) return null;
            for (int i = 0; i < _windows.Count; i++)
            {
                if (string.Equals(_windows[i].SettingValue, settingValue, StringComparison.Ordinal)) return _windows[i];
            }

            return null;
        }
    }
}
