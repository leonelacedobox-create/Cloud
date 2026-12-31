using System;
using System.Collections.Generic;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Cómo lleva el registro de campaña (0.0.80) una cifra a partir de sus indicadores.</summary>
    public enum RecordMode
    {
        /// <summary>Acumulado: suma de contadores de campaña; cifra de la jornada, media y marca de una jornada.</summary>
        Total = 0,

        /// <summary>Máximo de un indicador de nivel en la campaña, con su jornada y hora.</summary>
        Peak = 1,

        /// <summary>Mínimo de un indicador de nivel en la campaña, con su jornada y hora.</summary>
        Low = 2,

        /// <summary>Racha: jornadas cerradas seguidas sin que suba el contador (sin pérdidas, sin sectores caídos).</summary>
        Streak = 3,

        /// <summary>Tiempo sostenido desde el inicio de operaciones, en horas de campaña. No lleva indicador.</summary>
        Elapsed = 4,
    }

    /// <summary>Cifra del registro de campaña (records.json, 0.0.80).</summary>
    public sealed class RecordDefinition : IDefinition
    {
        private readonly List<string> _gauges = new List<string>();

        public string Id { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        /// <summary>Abreviatura en las columnas del diario de jornadas (hasta 6 caracteres).</summary>
        public string Abbreviation { get; set; } = string.Empty;

        public int Order { get; set; }

        public string Description { get; set; } = string.Empty;

        /// <summary>Sección del registro (las mismas cinco de TENDENCIAS).</summary>
        public TrendGroup Group { get; set; }

        public RecordMode Mode { get; set; }

        /// <summary>Indicadores que se suman para dar la lectura (registro de indicadores del núcleo).</summary>
        public IReadOnlyList<string> Gauges => _gauges;

        /// <summary>Unidad visible de la cifra ya escalada (CART., T, BAJAS, H).</summary>
        public string Unit { get; set; } = string.Empty;

        /// <summary>Factor sobre la lectura (0.001 para pasar de kg a toneladas, 100 para porcentajes).</summary>
        public double Scale { get; set; } = 1;

        public int Decimals { get; set; }

        /// <summary>Cifra de cabecera del registro y del parte diario.</summary>
        public bool Headline { get; set; }

        /// <summary>Columna del diario de jornadas (las cifras de cabecera acumuladas van siempre).</summary>
        public bool Ledger { get; set; }

        /// <summary>Cifra adversa (bajas, pérdidas): su marca de una jornada es la peor, y se señala en rojo.</summary>
        public bool Adverse { get; set; }

        public int Index { get; internal set; }

        /// <summary>Columna del diario de jornadas: acumulados de cabecera o marcados.</summary>
        public bool InLedger => Mode == RecordMode.Total && (Headline || Ledger);

        /// <summary>Lleva marca de una jornada (acumulados).</summary>
        public bool HasDayRecord => Mode == RecordMode.Total;

        public void AddGauge(string key)
        {
            if (!string.IsNullOrEmpty(key)) _gauges.Add(key);
        }
    }

    /// <summary>records.json: las cifras del registro de campaña en el orden de sus secciones.</summary>
    public sealed class RecordCatalog
    {
        private readonly Dictionary<string, RecordDefinition> _byId = new Dictionary<string, RecordDefinition>(StringComparer.Ordinal);
        private readonly List<RecordDefinition> _headlines = new List<RecordDefinition>();
        private readonly List<RecordDefinition> _ledger = new List<RecordDefinition>();

        public RecordCatalog(IReadOnlyList<RecordDefinition> all)
        {
            All = all ?? new RecordDefinition[0];
            for (int i = 0; i < All.Count; i++)
            {
                RecordDefinition d = All[i];
                d.Index = i;
                _byId[d.Id] = d;
                if (d.Headline) _headlines.Add(d);
                if (d.InLedger) _ledger.Add(d);
            }
        }

        /// <summary>Cifras por sección y orden.</summary>
        public IReadOnlyList<RecordDefinition> All { get; }

        /// <summary>Cifras de cabecera, en su orden.</summary>
        public IReadOnlyList<RecordDefinition> Headlines => _headlines;

        /// <summary>Columnas del diario de jornadas, en su orden.</summary>
        public IReadOnlyList<RecordDefinition> LedgerColumns => _ledger;

        public int Count => All.Count;

        public bool IsEmpty => All.Count == 0;

        public RecordDefinition Get(string id) => id != null && _byId.TryGetValue(id, out RecordDefinition d) ? d : null;
    }
}
