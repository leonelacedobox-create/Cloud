using System;
using System.Collections.Generic;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de entrada de trends.json (0.0.74).</summary>
    public enum TrendKind
    {
        /// <summary>Resolución del registrador: intervalo entre muestras y muestras retenidas.</summary>
        Resolution = 0,

        /// <summary>Serie: un indicador de la partida muestreado en cada resolución.</summary>
        Series = 1,
    }

    /// <summary>Grupo de la pestaña TENDENCIAS.</summary>
    public enum TrendGroup
    {
        Industry = 0,
        Logistics = 1,
        Front = 2,
        Rear = 3,
        Command = 4,
    }

    /// <summary>Cómo se convierte la lectura del indicador en el valor de la serie.</summary>
    public enum TrendMode
    {
        /// <summary>Nivel: la lectura tal cual (existencias, integridad, moral).</summary>
        Level = 0,

        /// <summary>Ritmo: diferencia entre dos muestras de un acumulado, por la unidad de tiempo de la serie.</summary>
        Rate = 1,
    }

    public sealed class TrendDefinition : IDefinition
    {
        public string Id { get; set; } = string.Empty;

        public TrendKind Kind { get; set; }

        public string Name { get; set; } = string.Empty;

        /// <summary>Abreviatura de la serie o de la resolución en botones y leyendas.</summary>
        public string Abbreviation { get; set; } = string.Empty;

        public int Order { get; set; }

        public string Description { get; set; } = string.Empty;

        public int Index { get; internal set; }

        /// <summary>Posición entre las de su clase.</summary>
        public int KindIndex { get; internal set; } = -1;

        // ------------------------------------------------------------ Resolución

        /// <summary>Minutos de campaña entre dos muestras.</summary>
        public int IntervalMinutes { get; set; }

        /// <summary>Muestras retenidas en el anillo.</summary>
        public int Samples { get; set; }

        /// <summary>Muestras más recientes con que se calcula la tendencia (regresión lineal).</summary>
        public int FitSamples { get; set; }

        /// <summary>Minutos que cubre el anillo completo.</summary>
        public int SpanMinutes => IntervalMinutes * Math.Max(0, Samples - 1);

        // ------------------------------------------------------------ Serie

        public TrendGroup Group { get; set; }

        /// <summary>Clave del indicador (registro de indicadores del núcleo).</summary>
        public string Gauge { get; set; } = string.Empty;

        public TrendMode Mode { get; set; }

        /// <summary>Horas de la unidad de ritmo: 1 por hora, 24 por jornada.</summary>
        public double PerHours { get; set; } = 1;

        /// <summary>Unidad visible del valor ya escalado (CART./H, %, H).</summary>
        public string Unit { get; set; } = string.Empty;

        public int Decimals { get; set; }

        /// <summary>Factor sobre la lectura (100 para pasar de fracción a porcentaje).</summary>
        public double Scale { get; set; } = 1;

        /// <summary>Tope del valor (0: sin tope). Recorta lecturas infinitas, como el TRC de un sector sin consumo.</summary>
        public double Cap { get; set; }

        /// <summary>El eje vertical empieza en cero aunque los valores estén lejos.</summary>
        public bool ZeroBased { get; set; } = true;

        public bool HasWarnBelow { get; set; }

        /// <summary>Umbral de alarma por abajo: valores por debajo en rojo y proyección del cruce.</summary>
        public double WarnBelow { get; set; }

        public bool HasWarnAbove { get; set; }

        /// <summary>Umbral de alarma por arriba (pérdidas, bajas).</summary>
        public double WarnAbove { get; set; }

        public bool HasThreshold => HasWarnBelow || HasWarnAbove;

        public double Threshold => HasWarnBelow ? WarnBelow : WarnAbove;

        /// <summary>El valor está en zona de alarma.</summary>
        public bool Alarming(double value)
        {
            if (double.IsNaN(value)) return false;
            if (HasWarnBelow && value < WarnBelow) return true;
            return HasWarnAbove && value > WarnAbove;
        }
    }

    /// <summary>trends.json por clases.</summary>
    public sealed class TrendCatalog
    {
        private readonly Dictionary<string, TrendDefinition> _series = new Dictionary<string, TrendDefinition>(StringComparer.Ordinal);
        private readonly Dictionary<string, TrendDefinition> _resolutions = new Dictionary<string, TrendDefinition>(StringComparer.Ordinal);

        public TrendCatalog(IReadOnlyList<TrendDefinition> all)
        {
            All = all ?? new TrendDefinition[0];
            var resolutions = new List<TrendDefinition>();
            var series = new List<TrendDefinition>();
            for (int i = 0; i < All.Count; i++)
            {
                TrendDefinition d = All[i];
                d.Index = i;
                if (d.Kind == TrendKind.Resolution)
                {
                    d.KindIndex = resolutions.Count;
                    resolutions.Add(d);
                    _resolutions[d.Id] = d;
                }
                else
                {
                    d.KindIndex = series.Count;
                    series.Add(d);
                    _series[d.Id] = d;
                }
            }

            Resolutions = resolutions;
            Series = series;
        }

        public IReadOnlyList<TrendDefinition> All { get; }

        /// <summary>Resoluciones de la más fina a la más gruesa.</summary>
        public IReadOnlyList<TrendDefinition> Resolutions { get; }

        /// <summary>Series en orden de grupo y de pestaña.</summary>
        public IReadOnlyList<TrendDefinition> Series { get; }

        public bool IsEmpty => Resolutions.Count == 0 || Series.Count == 0;

        public TrendDefinition SeriesOf(string id) => id != null && _series.TryGetValue(id, out TrendDefinition d) ? d : null;

        public TrendDefinition ResolutionOf(string id) => id != null && _resolutions.TryGetValue(id, out TrendDefinition d) ? d : null;
    }
}
