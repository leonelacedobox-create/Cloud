using System;
using System.Collections.Generic;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de entrada de inspection.json (0.0.85).</summary>
    public enum InspectionKind
    {
        /// <summary>Ficha técnica de una clase de unidad: título, partes del diario que guarda y alcance de la búsqueda.</summary>
        Sheet = 0,

        /// <summary>Umbral de aviso y de alarma de una magnitud de la ficha.</summary>
        Threshold = 1,
    }

    /// <summary>Clase de unidad que se inspecciona.</summary>
    public enum InspectionTarget
    {
        /// <summary>Línea automática de Base Central (máquinas de una misma clase).</summary>
        Line = 0,

        /// <summary>Convoy en marcha.</summary>
        Convoy = 1,

        /// <summary>Sector del frente.</summary>
        Sector = 2,
    }

    /// <summary>Magnitud con umbral de la ficha técnica. Cada una pertenece a una clase de unidad.</summary>
    public enum InspectionMetric
    {
        /// <summary>Desgaste de la línea (0 a 1). Peor cuanto más alto.</summary>
        LineWear = 0,

        /// <summary>Parte de la producción que el banco de pruebas rechaza (0 a 1). Peor cuanto más alto.</summary>
        LineReject = 1,

        /// <summary>Riesgo de avería por máquina y ciclo (0 a 1). Peor cuanto más alto.</summary>
        LineBreakdown = 2,

        /// <summary>Riesgo de accidente por máquina y ciclo (0 a 1). Peor cuanto más alto.</summary>
        LineAccident = 3,

        /// <summary>Estado del vehículo más castigado del convoy (0 a 1). Peor cuanto más bajo.</summary>
        ConvoyCondition = 10,

        /// <summary>Depósito del vehículo con menos combustible (0 a 1). Peor cuanto más bajo.</summary>
        ConvoyFuel = 11,

        /// <summary>Minutos de detención acumulados en el viaje. Peor cuanto más alto.</summary>
        ConvoyHalt = 12,

        /// <summary>Parte de la carga perdida en ruta (0 a 1). Peor cuanto más alto.</summary>
        ConvoyLosses = 13,

        /// <summary>Munición de la escolta con menos dotación (0 a 1). Peor cuanto más bajo.</summary>
        ConvoyEscortAmmo = 14,

        /// <summary>Integridad del sector (0 a 1). Peor cuanto más baja.</summary>
        SectorIntegrity = 20,

        /// <summary>Plantilla en posición frente a la de reglamento (0 a 1). Peor cuanto más baja.</summary>
        SectorManning = 21,

        /// <summary>Horas de fuego que quedan contando lo que va en camino. Peor cuanto menos.</summary>
        SectorEndurance = 22,

        /// <summary>Presión enemiga sobre el sector (factor, 1 de reglamento). Peor cuanto más alta.</summary>
        SectorPressure = 23,
    }

    /// <summary>Nivel de una magnitud de la ficha frente a sus umbrales.</summary>
    public enum InspectionLevel
    {
        /// <summary>Dato informativo, sin umbral.</summary>
        Info = 0,

        Normal = 1,

        /// <summary>Pasado el umbral de aviso.</summary>
        Warning = 2,

        /// <summary>Pasado el umbral de alarma.</summary>
        Critical = 3,
    }

    /// <summary>
    /// Entrada de inspection.json (0.0.85): ficha técnica de cada clase de unidad (línea, convoy, sector) y umbrales de
    /// sus magnitudes. La ficha la compone <c>Presentation.InspectionModel</c>; aquí solo están los datos de diseño.
    /// </summary>
    public sealed class InspectionDefinition : IDefinition
    {
        public string Id { get; set; } = string.Empty;

        public InspectionKind Kind { get; set; }

        public InspectionTarget Target { get; set; }

        public string Name { get; set; } = string.Empty;

        /// <summary>Rótulo corto ("LÍNEA", "DESG.").</summary>
        public string Abbreviation { get; set; } = string.Empty;

        public int Order { get; set; }

        public string Description { get; set; } = string.Empty;

        // ── Ficha (Sheet) ──

        /// <summary>Partes del diario de operaciones que muestra la ficha (los más recientes que nombran la unidad).</summary>
        public int History { get; set; }

        /// <summary>Partes que se repasan hacia atrás como mucho para encontrarlos.</summary>
        public int Scan { get; set; }

        // ── Umbral (Threshold) ──

        public InspectionMetric Metric { get; set; }

        /// <summary>Umbral de aviso.</summary>
        public double Warning { get; set; }

        /// <summary>Umbral de alarma.</summary>
        public double Critical { get; set; }
    }

    /// <summary>Lectura de inspection.json: una ficha por clase de unidad y un umbral por magnitud.</summary>
    public sealed class InspectionCatalog
    {
        public static readonly InspectionCatalog Empty = new InspectionCatalog(Array.Empty<InspectionDefinition>());

        private readonly InspectionDefinition[] _sheets = new InspectionDefinition[3];
        private readonly Dictionary<InspectionMetric, InspectionDefinition> _thresholds = new Dictionary<InspectionMetric, InspectionDefinition>();

        public InspectionCatalog(IEnumerable<InspectionDefinition> definitions)
        {
            var all = new List<InspectionDefinition>();
            foreach (InspectionDefinition d in definitions)
            {
                all.Add(d);
                if (d.Kind == InspectionKind.Sheet)
                {
                    int t = (int)d.Target;
                    if (t >= 0 && t < _sheets.Length && _sheets[t] == null) _sheets[t] = d;
                }
                else if (!_thresholds.ContainsKey(d.Metric))
                {
                    _thresholds[d.Metric] = d;
                }
            }

            All = all;
        }

        public IReadOnlyList<InspectionDefinition> All { get; }

        public bool IsEmpty => All.Count == 0;

        /// <summary>Ficha de la clase de unidad, o nula si el catálogo no la trae.</summary>
        public InspectionDefinition Sheet(InspectionTarget target)
        {
            int t = (int)target;
            return t >= 0 && t < _sheets.Length ? _sheets[t] : null;
        }

        public InspectionDefinition Threshold(InspectionMetric metric)
        {
            _thresholds.TryGetValue(metric, out InspectionDefinition d);
            return d;
        }

        /// <summary>Nivel de un valor frente a los umbrales de su magnitud (Info si no hay umbral o el valor no es un número).</summary>
        public InspectionLevel Level(InspectionMetric metric, double value)
        {
            InspectionDefinition d = Threshold(metric);
            if (d == null || double.IsNaN(value)) return InspectionLevel.Info;
            if (InspectionMetrics.HigherIsWorse(metric))
            {
                return value >= d.Critical ? InspectionLevel.Critical : value >= d.Warning ? InspectionLevel.Warning : InspectionLevel.Normal;
            }

            return value <= d.Critical ? InspectionLevel.Critical : value <= d.Warning ? InspectionLevel.Warning : InspectionLevel.Normal;
        }
    }

    /// <summary>Propiedades fijas de cada magnitud: clase de unidad, sentido y escala admitida.</summary>
    public static class InspectionMetrics
    {
        public static readonly InspectionMetric[] All =
        {
            InspectionMetric.LineWear, InspectionMetric.LineReject, InspectionMetric.LineBreakdown, InspectionMetric.LineAccident,
            InspectionMetric.ConvoyCondition, InspectionMetric.ConvoyFuel, InspectionMetric.ConvoyHalt, InspectionMetric.ConvoyLosses,
            InspectionMetric.ConvoyEscortAmmo, InspectionMetric.SectorIntegrity, InspectionMetric.SectorManning,
            InspectionMetric.SectorEndurance, InspectionMetric.SectorPressure,
        };

        public static InspectionTarget TargetOf(InspectionMetric metric)
        {
            int m = (int)metric;
            return m >= 20 ? InspectionTarget.Sector : m >= 10 ? InspectionTarget.Convoy : InspectionTarget.Line;
        }

        public static bool HigherIsWorse(InspectionMetric metric)
        {
            switch (metric)
            {
                case InspectionMetric.ConvoyCondition:
                case InspectionMetric.ConvoyFuel:
                case InspectionMetric.ConvoyEscortAmmo:
                case InspectionMetric.SectorIntegrity:
                case InspectionMetric.SectorManning:
                case InspectionMetric.SectorEndurance:
                    return false;
                default:
                    return true;
            }
        }

        /// <summary>Valor máximo admitido para un umbral de la magnitud (fracciones hasta 1).</summary>
        public static double MaxValue(InspectionMetric metric)
        {
            switch (metric)
            {
                case InspectionMetric.ConvoyHalt:
                    return 1440;
                case InspectionMetric.SectorEndurance:
                    return 240;
                case InspectionMetric.SectorPressure:
                    return 10;
                default:
                    return 1;
            }
        }
    }
}
