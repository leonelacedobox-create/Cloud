using System.Collections.Generic;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de entrada de board.json (0.0.68).</summary>
    public enum DoctrineBoardKind
    {
        /// <summary>El cuadro de mando: hora del parte, días de serie, cambios que conserva y umbral de cambio.</summary>
        Board = 0,

        /// <summary>Área doctrinal: agrupa indicadores y las ramas de doctrina y del árbol que la sirven.</summary>
        Area = 1,

        /// <summary>Origen de modificadores: un prefijo de fuente y su permanencia.</summary>
        Origin = 2,

        /// <summary>Indicador: una magnitud del juego medida en el sentido en que mejora.</summary>
        Indicator = 3,
    }

    /// <summary>Permanencia de un origen de modificadores.</summary>
    public enum BoardTier
    {
        /// <summary>Rige en todas las campañas: doctrina codificada, árbol, condecoraciones, archivo de prestigio.</summary>
        Permanent = 0,

        /// <summary>Rige hasta el repliegue: mejoras, investigación, plantas, personal de retaguardia.</summary>
        Campaign = 1,

        /// <summary>Rige horas o días: órdenes ejecutivas, incidentes, posturas, reconocimiento, combustible.</summary>
        Transient = 2,
    }

    /// <summary>Sentido en que mejora un indicador.</summary>
    public enum BoardBetter
    {
        /// <summary>Mejora al subir (cadencia, vigilancia, moral).</summary>
        Higher = 0,

        /// <summary>Mejora al bajar (desgaste, riesgo, bajas, consumo).</summary>
        Lower = 1,
    }

    /// <summary>Cómo se mide la ganancia de un indicador.</summary>
    public enum BoardScale
    {
        /// <summary>Por el factor multiplicativo de la magnitud (porcentajes y productos).</summary>
        Factor = 0,

        /// <summary>Por la suma aditiva de la magnitud, en su unidad (puntos, oficiales, raciones).</summary>
        Additive = 1,
    }

    /// <summary>
    /// Entrada de board.json (0.0.68): el Cuadro de Mando Doctrinal de la Oficina de Doctrina. El cuadro fija la hora del
    /// parte diario, los días de la serie, los cambios que conserva y la parte del objetivo que cuenta como cambio. Cada
    /// área agrupa indicadores y nombra las ramas de expedientes y del árbol permanente que la sirven, para recomendar.
    /// Cada origen asigna a un prefijo de fuente de modificadores su permanencia; el origen de prefijo vacío recoge las
    /// fuentes sin origen catalogado. Cada indicador mide una magnitud en el sentido en que mejora, con el objetivo de
    /// ganancia permanente que vale la nota máxima y su peso en el índice de su área.
    /// </summary>
    public sealed class DoctrineBoardDefinition : IDefinition
    {
        public string Id { get; internal set; } = string.Empty;

        public DoctrineBoardKind Kind { get; internal set; }

        public string Name { get; internal set; } = string.Empty;

        /// <summary>Abreviatura en los partes ("IND", "DOC"); en el cuadro, su indicativo.</summary>
        public string Abbr { get; internal set; } = string.Empty;

        /// <summary>Cuadro: hora del parte diario doctrinal.</summary>
        public int ReportHour { get; internal set; }

        /// <summary>Cuadro: días de la serie del índice.</summary>
        public int SeriesDays { get; internal set; }

        /// <summary>Cuadro: cambios con causa que se conservan.</summary>
        public int Changes { get; internal set; }

        /// <summary>Cuadro: parte del objetivo de un indicador a partir de la cual su variación se anota como cambio.</summary>
        public double ChangeShare { get; internal set; }

        /// <summary>Área: ramas de expedientes de doctrina y del árbol permanente que la sirven.</summary>
        public IReadOnlyList<string> Branches { get; internal set; } = new string[0];

        /// <summary>Origen: prefijo de las fuentes de modificadores; vacío en el origen que recoge el resto.</summary>
        public string Prefix { get; internal set; } = string.Empty;

        /// <summary>Origen: permanencia.</summary>
        public BoardTier Tier { get; internal set; }

        /// <summary>Indicador: magnitud medida.</summary>
        public string Stat { get; internal set; } = string.Empty;

        /// <summary>Indicador: área.</summary>
        public string Area { get; internal set; } = string.Empty;

        /// <summary>Indicador: sentido en que mejora.</summary>
        public BoardBetter Better { get; internal set; }

        /// <summary>Indicador: escala de la ganancia.</summary>
        public BoardScale Scale { get; internal set; }

        /// <summary>Indicador: ganancia permanente que vale la nota máxima (0.12 = 12 %; en aditivos, unidades).</summary>
        public double Target { get; internal set; }

        /// <summary>Indicador: peso en el índice de su área.</summary>
        public double Weight { get; internal set; }

        /// <summary>Indicador aditivo: unidad en los partes ("PUNTOS").</summary>
        public string Unit { get; internal set; } = string.Empty;

        public int Order { get; internal set; }

        public string Description { get; internal set; } = string.Empty;

        public override string ToString() => Id;
    }
}
