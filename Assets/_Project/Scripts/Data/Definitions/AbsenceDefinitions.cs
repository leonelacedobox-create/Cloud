using System;
using System.Collections.Generic;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de entrada de absence.json (0.0.92).</summary>
    public enum AbsenceKind
    {
        /// <summary>Sección del parte de ausencia (PRODUCCIÓN, CONSUMO, LOGÍSTICA, FRENTE, ALERTAS).</summary>
        Section = 0,

        /// <summary>Renglón del parte: un indicador de la partida leído al salir y al volver.</summary>
        Line = 1,

        /// <summary>Regla de alto del cómputo: la recuperación se detiene cuando sube su acumulado.</summary>
        Halt = 2,
    }

    /// <summary>Cómo se lee el indicador de un renglón.</summary>
    public enum AbsenceMode
    {
        /// <summary>Acumulado: lo sumado durante la ausencia (al volver menos al salir).</summary>
        Delta = 0,

        /// <summary>Nivel: la lectura al salir y al volver.</summary>
        Level = 1,

        /// <summary>Nivel con el mínimo de la ausencia y su hora (integridad, moral).</summary>
        Low = 2,
    }

    /// <summary>Un renglón del catálogo puede abrirse en uno por sector o por calibre.</summary>
    public enum AbsenceExpand
    {
        None = 0,

        /// <summary>Un renglón por sector del perímetro; el indicador es una familia (integrity:, endurance:).</summary>
        Sectors = 1,

        /// <summary>Un renglón por calibre; el indicador es la familia fired:.</summary>
        Calibers = 2,
    }

    public sealed class AbsenceDefinition : IDefinition
    {
        public string Id { get; set; } = string.Empty;

        public AbsenceKind Kind { get; set; }

        public string Name { get; set; } = string.Empty;

        /// <summary>Forma corta del renglón en el parte de radio (resumen de una línea).</summary>
        public string Abbreviation { get; set; } = string.Empty;

        public int Order { get; set; }

        public string Description { get; set; } = string.Empty;

        public int Index { get; internal set; }

        // ------------------------------------------------------------ Renglón

        /// <summary>Sección del renglón.</summary>
        public string Section { get; set; } = string.Empty;

        /// <summary>Clave del indicador (o familia si el renglón se abre por sector o calibre).</summary>
        public string Gauge { get; set; } = string.Empty;

        public AbsenceMode Mode { get; set; }

        public AbsenceExpand Expand { get; set; }

        /// <summary>Unidad visible del valor ya escalado.</summary>
        public string Unit { get; set; } = string.Empty;

        public int Decimals { get; set; }

        /// <summary>Factor sobre la lectura (100 para pasar de fracción a porcentaje).</summary>
        public double Scale { get; set; } = 1;

        /// <summary>Que suba es adverso (bajas, pérdidas, caídas): se marca en rojo si sube.</summary>
        public bool Adverse { get; set; }

        /// <summary>El renglón entra en el parte de radio de una línea.</summary>
        public bool Summary { get; set; }

        /// <summary>Se omite si no cambió durante la ausencia.</summary>
        public bool HideUnchanged { get; set; }

        // ------------------------------------------------------------ Alto

        /// <summary>Texto del alto en el parte: «CAÍDA DE SECTOR».</summary>
        public string Message { get; set; } = string.Empty;

        /// <summary>Nombre y posición de la sección (se resuelven al componer el catálogo).</summary>
        public AbsenceDefinition SectionDefinition { get; internal set; }
    }

    /// <summary>absence.json por clases: secciones con sus renglones en orden, y reglas de alto.</summary>
    public sealed class AbsenceCatalog
    {
        private readonly Dictionary<string, AbsenceDefinition> _byId = new Dictionary<string, AbsenceDefinition>(StringComparer.Ordinal);
        private readonly List<AbsenceDefinition> _sections = new List<AbsenceDefinition>();
        private readonly List<AbsenceDefinition> _lines = new List<AbsenceDefinition>();
        private readonly List<AbsenceDefinition> _halts = new List<AbsenceDefinition>();
        private readonly Dictionary<string, List<AbsenceDefinition>> _linesOf = new Dictionary<string, List<AbsenceDefinition>>(StringComparer.Ordinal);

        public AbsenceCatalog(IReadOnlyList<AbsenceDefinition> all)
        {
            All = all ?? new AbsenceDefinition[0];
            for (int i = 0; i < All.Count; i++)
            {
                AbsenceDefinition d = All[i];
                d.Index = i;
                _byId[d.Id] = d;
                switch (d.Kind)
                {
                    case AbsenceKind.Section:
                        _sections.Add(d);
                        _linesOf[d.Id] = new List<AbsenceDefinition>();
                        break;
                    case AbsenceKind.Halt:
                        _halts.Add(d);
                        break;
                }
            }

            for (int i = 0; i < All.Count; i++)
            {
                AbsenceDefinition d = All[i];
                if (d.Kind != AbsenceKind.Line) continue;
                _lines.Add(d);
                if (_byId.TryGetValue(d.Section, out AbsenceDefinition s) && s.Kind == AbsenceKind.Section)
                {
                    d.SectionDefinition = s;
                    _linesOf[s.Id].Add(d);
                }
            }
        }

        public IReadOnlyList<AbsenceDefinition> All { get; }

        public IReadOnlyList<AbsenceDefinition> Sections => _sections;

        public IReadOnlyList<AbsenceDefinition> Lines => _lines;

        public IReadOnlyList<AbsenceDefinition> Halts => _halts;

        public bool IsEmpty => _lines.Count == 0;

        /// <summary>Renglones de una sección, en su orden.</summary>
        public IReadOnlyList<AbsenceDefinition> LinesOf(AbsenceDefinition section)
        {
            return section != null && _linesOf.TryGetValue(section.Id, out List<AbsenceDefinition> list) ? list : (IReadOnlyList<AbsenceDefinition>)new AbsenceDefinition[0];
        }

        public bool TryGet(string id, out AbsenceDefinition d) => _byId.TryGetValue(id ?? string.Empty, out d);

        /// <summary>Regla de alto por identificador (el valor del ajuste RÉGIMEN DE AUSENCIA), o null.</summary>
        public AbsenceDefinition Halt(string id)
        {
            return TryGet(id, out AbsenceDefinition d) && d.Kind == AbsenceKind.Halt ? d : null;
        }
    }
}
