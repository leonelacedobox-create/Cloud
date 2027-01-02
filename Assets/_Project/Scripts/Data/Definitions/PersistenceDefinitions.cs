using System;
using System.Collections.Generic;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de entrada de persistence.json (0.0.93).</summary>
    public enum PersistenceKind
    {
        /// <summary>Sección del parte de auditoría de carga (NÚCLEO, ECONOMÍA, INDUSTRIA, LOGÍSTICA, FRENTE, MANDO).</summary>
        Section = 0,

        /// <summary>Registro de la partida: los datos de un subsistema con la versión en que aparecieron.</summary>
        Record = 1,

        /// <summary>
        /// Registro retirado o ajeno a la partida (herramientas de banco de pruebas): su presencia en un archivo es esperada
        /// y sus datos se descartan sin aviso de pérdida.
        /// </summary>
        Retired = 2,
    }

    /// <summary>
    /// Entrada de persistence.json (0.0.93): qué guarda la partida, desde qué versión y si pasa al legado de la campaña
    /// siguiente. La auditoría de carga la usa para clasificar cada bloque de datos del archivo y para saber qué falta de
    /// verdad (un registro anterior a la versión del archivo que no viene en él) y qué es simplemente nuevo.
    /// </summary>
    public sealed class PersistenceDefinition : IDefinition
    {
        public string Id { get; set; } = string.Empty;

        public PersistenceKind Kind { get; set; }

        public string Name { get; set; } = string.Empty;

        public int Order { get; set; }

        public string Description { get; set; } = string.Empty;

        public int Index { get; internal set; }

        /// <summary>Clave de guardado del participante (eco.ledger, prog.doctrine…).</summary>
        public string Key { get; set; } = string.Empty;

        /// <summary>Sección del registro.</summary>
        public string Section { get; set; } = string.Empty;

        /// <summary>Primera versión publicada que guarda el registro (M.m.p).</summary>
        public string Since { get; set; } = string.Empty;

        /// <summary>Versión en que se retiró (solo registros retirados; vacío si nunca formó parte de la partida).</summary>
        public string Until { get; set; } = string.Empty;

        /// <summary>El registro pasa (en todo o en parte) al legado de la campaña siguiente tras el repliegue.</summary>
        public bool Legacy { get; set; }
    }

    /// <summary>Lectura de persistence.json: registros por clave y por sección, y los retirados.</summary>
    public sealed class PersistenceCatalog
    {
        private readonly Dictionary<string, PersistenceDefinition> _byKey = new Dictionary<string, PersistenceDefinition>(StringComparer.Ordinal);
        private readonly List<PersistenceDefinition> _sections = new List<PersistenceDefinition>();
        private readonly List<PersistenceDefinition> _records = new List<PersistenceDefinition>();
        private readonly List<PersistenceDefinition> _retired = new List<PersistenceDefinition>();
        private readonly Dictionary<string, List<PersistenceDefinition>> _recordsOf = new Dictionary<string, List<PersistenceDefinition>>(StringComparer.Ordinal);
        private readonly Dictionary<string, PersistenceDefinition> _sectionById = new Dictionary<string, PersistenceDefinition>(StringComparer.Ordinal);

        public PersistenceCatalog(IReadOnlyList<PersistenceDefinition> all)
        {
            All = all ?? new PersistenceDefinition[0];
            for (int i = 0; i < All.Count; i++)
            {
                PersistenceDefinition d = All[i];
                d.Index = i;
                switch (d.Kind)
                {
                    case PersistenceKind.Section:
                        _sections.Add(d);
                        _sectionById[d.Id] = d;
                        _recordsOf[d.Id] = new List<PersistenceDefinition>();
                        break;
                    case PersistenceKind.Record:
                        _records.Add(d);
                        _byKey[d.Key] = d;
                        break;
                    case PersistenceKind.Retired:
                        _retired.Add(d);
                        _byKey[d.Key] = d;
                        break;
                }
            }

            foreach (PersistenceDefinition d in _records)
            {
                List<PersistenceDefinition> list;
                if (_recordsOf.TryGetValue(d.Section, out list)) list.Add(d);
            }
        }

        public IReadOnlyList<PersistenceDefinition> All { get; }

        public IReadOnlyList<PersistenceDefinition> Sections => _sections;

        public IReadOnlyList<PersistenceDefinition> Records => _records;

        public IReadOnlyList<PersistenceDefinition> RetiredRecords => _retired;

        public bool IsEmpty => _records.Count == 0;

        /// <summary>Registro (o retirado) de una clave de guardado; nulo si el catálogo no la conoce.</summary>
        public PersistenceDefinition Find(string key)
        {
            PersistenceDefinition d;
            return key != null && _byKey.TryGetValue(key, out d) ? d : null;
        }

        public bool IsRetired(string key)
        {
            PersistenceDefinition d = Find(key);
            return d != null && d.Kind == PersistenceKind.Retired;
        }

        public PersistenceDefinition SectionById(string id)
        {
            PersistenceDefinition d;
            return id != null && _sectionById.TryGetValue(id, out d) ? d : null;
        }

        public IReadOnlyList<PersistenceDefinition> RecordsOf(string sectionId)
        {
            List<PersistenceDefinition> list;
            return sectionId != null && _recordsOf.TryGetValue(sectionId, out list) ? (IReadOnlyList<PersistenceDefinition>)list : new PersistenceDefinition[0];
        }

        /// <summary>Nombre visible de una clave: el del catálogo o, si no lo conoce, la clave en mayúsculas.</summary>
        public string NameOf(string key)
        {
            PersistenceDefinition d = Find(key);
            return d != null ? d.Name : (key ?? string.Empty).ToUpperInvariant();
        }
    }
}
