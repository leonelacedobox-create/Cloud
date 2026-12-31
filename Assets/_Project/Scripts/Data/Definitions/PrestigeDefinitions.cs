using System.Collections.Generic;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de entrada del documento de prestigio (prestige.json, 0.0.60).</summary>
    public enum PrestigeKind : byte
    {
        /// <summary>Repliegue estratégico: ítem que se archiva, mínimos, bonificación por expediente y hoja de servicios.</summary>
        Regroup = 0,

        /// <summary>Mérito de la valoración del Alto Mando: un contador de la campaña con su curva, peso y tope.</summary>
        Merit = 1,
    }

    /// <summary>Curva de un mérito sobre el contador dividido por su unidad.</summary>
    public enum MeritCurve : byte
    {
        /// <summary>Proporcional.</summary>
        Linear = 0,

        /// <summary>Raíz cuadrada: rendimiento decreciente.</summary>
        Root = 1,
    }

    /// <summary>Entrada de prestige.json: el repliegue estratégico o un mérito de su valoración (0.0.60).</summary>
    public sealed class PrestigeDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        public PrestigeKind Kind { get; internal set; }

        /// <summary>Repliegue: ítem que gana la valoración y se conserva (res.dossiers).</summary>
        public string Item { get; internal set; } = string.Empty;

        /// <summary>Repliegue: jornadas cerradas que exige el Alto Mando antes de autorizarlo.</summary>
        public int MinDays { get; internal set; }

        /// <summary>Repliegue: valoración mínima en expedientes.</summary>
        public int MinDossiers { get; internal set; }

        /// <summary>Repliegue: expedientes en archivo que cuentan para la bonificación.</summary>
        public int BonusCap { get; internal set; }

        /// <summary>Repliegue: campañas que guarda la hoja de servicios.</summary>
        public int Records { get; internal set; }

        /// <summary>Repliegue: minutos de campaña para confirmar una solicitud de repliegue.</summary>
        public int Window { get; internal set; }

        /// <summary>Repliegue: minuto del día del parte de valoración.</summary>
        public int ReportMinute { get; internal set; }

        /// <summary>
        /// Repliegue (0.0.88): caída de la valoración, en expedientes, bajo el máximo de la campaña que marca el punto culminante
        /// rebasado: con el repliegue autorizado el Alto Mando lo recomienda. 0 sin aviso.
        /// </summary>
        public double Culmination { get; internal set; }

        /// <summary>Repliegue: efectos de cada expediente en archivo.</summary>
        public IReadOnlyList<StatModifier> Effects { get; internal set; } = new StatModifier[0];

        /// <summary>Repliegue: efectos por expediente en texto de parte.</summary>
        public string Measures { get; internal set; } = string.Empty;

        /// <summary>Mérito: contador de la campaña.</summary>
        public string Counter { get; internal set; } = string.Empty;

        /// <summary>Mérito: unidad del contador.</summary>
        public double Per { get; internal set; } = 1;

        public MeritCurve Curve { get; internal set; }

        /// <summary>Mérito: expedientes por unidad (negativo para los deméritos).</summary>
        public double Weight { get; internal set; } = 1;

        /// <summary>Mérito: tope en expedientes, en valor absoluto.</summary>
        public double Cap { get; internal set; }

        /// <summary>Mérito: leyenda del contador ("INFECTADOS ABATIDOS").</summary>
        public string Label { get; internal set; } = string.Empty;

        public int Order { get; internal set; }

        public string Description { get; internal set; } = string.Empty;

        public override string ToString() => Id;
    }
}
