using System;
using System.Collections.Generic;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de entrada de glossary.json (0.0.75).</summary>
    public enum GlossaryKind
    {
        /// <summary>Sección del glosario, con las pestañas de las que es ayuda contextual.</summary>
        Section = 0,

        /// <summary>Término redactado: voz, formas en que aparece en los partes, definición, remisiones y lectura en vivo.</summary>
        Term = 1,

        /// <summary>Fuente: deriva una ficha por cada definición de una tabla del catálogo (sectores, líneas, artículos...).</summary>
        Source = 2,
    }

    /// <summary>Tablas del catálogo que pueden alimentar el glosario.</summary>
    public enum GlossaryTable
    {
        Sectors = 0,
        RouteNodes = 1,
        Lines = 2,
        Generators = 3,
        Items = 4,
        Vehicles = 5,
        Squads = 6,
        Ranks = 7,
        Trades = 8,
        Infected = 9,
        Recon = 10,
        SectorStatus = 11,
        Endurance = 12,
        Fatigue = 13,
        Morale = 14,
        Experience = 15,
        ThreatBands = 16,
        ThreatStages = 17,
        Exploitation = 18,
        HoldGrades = 19,

        /// <summary>Instalaciones de almacenamiento de Base Central (storage.json).</summary>
        Facilities = 20,

        /// <summary>
        /// Cuadro de abreviaturas de la norma de redacción (style.json, 0.0.94): las entradas del cuadro y los códigos de
        /// las familias marcadas para la ayuda que no tienen ya ficha o término propio.
        /// </summary>
        Abbreviations = 21,
    }

    public sealed class GlossaryDefinition : IDefinition
    {
        public string Id { get; set; } = string.Empty;

        public GlossaryKind Kind { get; set; }

        /// <summary>Sección: su rótulo. Término: la voz (TRC). Fuente: rótulo del grupo de fichas.</summary>
        public string Name { get; set; } = string.Empty;

        public int Order { get; set; }

        /// <summary>Sección: su alcance. Término: la definición. Fuente: nota común a sus fichas (opcional).</summary>
        public string Description { get; set; } = string.Empty;

        /// <summary>Sección: pestañas de las que es ayuda (las claves de los atajos set.key.tab.*).</summary>
        public string[] Tabs { get; set; } = Array.Empty<string>();

        /// <summary>Sección general (0.0.94): no es ayuda de ninguna pestaña y se abre desde el índice (ABREVIATURAS Y CÓDIGOS).</summary>
        public bool General { get; set; }

        /// <summary>Término y fuente: sección a la que pertenecen.</summary>
        public string Section { get; set; } = string.Empty;

        /// <summary>Término: desarrollo de la voz (TIEMPO RESTANTE DE COMBATE); también se reconoce en los textos.</summary>
        public string Title { get; set; } = string.Empty;

        /// <summary>Término: otras formas en que aparece en los partes.</summary>
        public string[] Aliases { get; set; } = Array.Empty<string>();

        /// <summary>Término: remisiones a otros términos (véase).</summary>
        public string[] SeeAlso { get; set; } = Array.Empty<string>();

        /// <summary>Término: indicador que se lee en vivo (claves de <see cref="GaugeKeys"/> o fijas de los módulos).</summary>
        public string Gauge { get; set; } = string.Empty;

        /// <summary>Término: rótulo de la lectura en vivo.</summary>
        public string Reading { get; set; } = string.Empty;

        public string Unit { get; set; } = string.Empty;

        public int Decimals { get; set; }

        public double Scale { get; set; } = 1;

        /// <summary>Término: serie de la pestaña TENDENCIAS que lo sigue (opcional).</summary>
        public string Trend { get; set; } = string.Empty;

        /// <summary>Fuente: tabla del catálogo.</summary>
        public GlossaryTable Table { get; set; }

        /// <summary>Fuente: palabra que precede al nombre en los partes ("MORAL" → MORAL BAJA).</summary>
        public string Qualifier { get; set; } = string.Empty;

        /// <summary>Fuente: el nombre se reconoce también solo, sin el calificativo.</summary>
        public bool Bare { get; set; } = true;

        /// <summary>Fuente: término del que dependen sus fichas (TRC para los niveles de tiempo restante).</summary>
        public string Parent { get; set; } = string.Empty;
    }

    /// <summary>Lectura en vivo de una ficha: un indicador del registro con su rótulo y formato.</summary>
    public sealed class GlossaryReading
    {
        public GlossaryReading()
        {
        }

        /// <param name="decimals">-1: cifras según la magnitud (y K o M en las grandes).</param>
        public GlossaryReading(string label, string gauge, string unit, int decimals, double scale = 1)
        {
            Label = label ?? string.Empty;
            Gauge = gauge ?? string.Empty;
            Unit = unit ?? string.Empty;
            Decimals = decimals;
            Scale = scale;
        }

        public string Label { get; internal set; } = string.Empty;
        public string Gauge { get; internal set; } = string.Empty;
        public string Unit { get; internal set; } = string.Empty;
        public int Decimals { get; internal set; }
        public double Scale { get; internal set; } = 1;
    }

    /// <summary>Sección resuelta del glosario.</summary>
    public sealed class GlossarySection
    {
        internal readonly List<GlossaryEntry> EntryList = new List<GlossaryEntry>();

        public int Index { get; internal set; }
        public string Id { get; internal set; } = string.Empty;
        public string Name { get; internal set; } = string.Empty;
        public string Description { get; internal set; } = string.Empty;
        public IReadOnlyList<string> Tabs { get; internal set; } = Array.Empty<string>();

        /// <summary>No es ayuda de ninguna pestaña (0.0.94).</summary>
        public bool General => Tabs.Count == 0;

        public IReadOnlyList<GlossaryEntry> Entries => EntryList;
        public int Terms { get; internal set; }
        public int Cards { get; internal set; }
    }

    /// <summary>
    /// Ficha del glosario: un término redactado o una ficha derivada de una definición del catálogo. Las formas son lo
    /// que se reconoce en los textos; una forma repetida se queda en la primera ficha que la reclama (los términos
    /// redactados antes que las fuentes) y se anota en <see cref="GlossaryCatalog.Ceded"/>.
    /// </summary>
    public sealed class GlossaryEntry
    {
        internal readonly List<GlossaryEntry> ChildList = new List<GlossaryEntry>();
        internal readonly List<string> FormList = new List<string>();
        internal readonly List<string[]> WordList = new List<string[]>();

        public int Index { get; internal set; }
        public string Id { get; internal set; } = string.Empty;
        public GlossarySection Section { get; internal set; }

        /// <summary>Voz de la ficha (TRC, PN, PRN, CHATARRA).</summary>
        public string Headword { get; internal set; } = string.Empty;

        /// <summary>Desarrollo (TIEMPO RESTANTE DE COMBATE, PUENTE NORTE) o vacío.</summary>
        public string Title { get; internal set; } = string.Empty;

        public string Text { get; internal set; } = string.Empty;

        /// <summary>Formas que se reconocen en los textos, como se escriben.</summary>
        public IReadOnlyList<string> Forms => FormList;

        /// <summary>Palabras plegadas de cada forma, en el orden de <see cref="Forms"/>.</summary>
        public IReadOnlyList<string[]> FormWords => WordList;

        public IReadOnlyList<GlossaryEntry> SeeAlso { get; internal set; } = Array.Empty<GlossaryEntry>();

        /// <summary>Término del que depende una ficha derivada (TRC para TRC BAJO).</summary>
        public GlossaryEntry Parent { get; internal set; }

        /// <summary>Fichas que dependen de este término.</summary>
        public IReadOnlyList<GlossaryEntry> Children => ChildList;

        public IReadOnlyList<GlossaryReading> Readings { get; internal set; } = Array.Empty<GlossaryReading>();

        public TrendDefinition Trend { get; internal set; }

        /// <summary>Ficha derivada del catálogo (no redactada).</summary>
        public bool Derived { get; internal set; }

        public GlossaryTable Table { get; internal set; }

        /// <summary>Definición del catálogo de la que deriva (vacío en los términos redactados).</summary>
        public string SourceId { get; internal set; } = string.Empty;

        /// <summary>Voz, desarrollo y formas plegados, separados por '|', para la búsqueda.</summary>
        public string SearchKey { get; internal set; } = string.Empty;

        /// <summary>Definición plegada para la búsqueda en el texto.</summary>
        public string SearchText { get; internal set; } = string.Empty;

        public override string ToString() => Id;
    }
}
