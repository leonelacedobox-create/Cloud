using Retaguardia.Core.Logging;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Valoración del frente por la Jefatura de Operaciones (0.0.55), de menos a más grave.</summary>
    public enum FrontAssessment : byte
    {
        /// <summary>Sectores sostenidos con holgura.</summary>
        Stable = 0,

        /// <summary>Algún sector bajo presión o corto de medios.</summary>
        Tense = 1,

        /// <summary>Sectores en riesgo de caída.</summary>
        Critical = 2,

        /// <summary>El frente no se sostiene: sectores caídos o a punto de caer.</summary>
        Overrun = 3,
    }

    /// <summary>
    /// Escalón de la valoración del frente (assessment.json, 0.0.55): desde qué índice de tensión rige,
    /// con qué precedencia sale el parte diario de operaciones y su descripción.
    /// </summary>
    public sealed class FrontAssessmentDefinition : IDefinition
    {
        public string Id { get; internal set; }

        /// <summary>Nombre en el parte ("TENSO").</summary>
        public string Name { get; internal set; }

        public FrontAssessment Level { get; internal set; }

        /// <summary>Índice de tensión del frente (0–100) desde el que rige.</summary>
        public int From { get; internal set; }

        /// <summary>Precedencia del parte diario de operaciones con el frente en este escalón.</summary>
        public Precedence Precedence { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        public override string ToString() => Id;
    }

    /// <summary>Magnitud de un sector que suma tensión (0.0.55).</summary>
    public enum TensionFactor : byte
    {
        /// <summary>Estado del sector: VERDE, ÁMBAR, ROJO (caído vale 100).</summary>
        Status = 0,

        /// <summary>Nivel del tiempo restante de combate: SOSTENIDO … AGOTÁNDOSE.</summary>
        Endurance = 1,

        /// <summary>Escalón de amenaza: BAJA … HORDA.</summary>
        Threat = 2,

        /// <summary>Hombres en posición frente a las plazas: al 90 % o más, al 75 %, al 50 %, por debajo.</summary>
        Manning = 3,

        /// <summary>Escuadras agotadas en la línea: ninguna, una, dos, tres o más.</summary>
        Fatigue = 4,
    }

    /// <summary>
    /// Factor de tensión de un sector (tension.json, 0.0.55): puntos que suma cada paso de su magnitud. La
    /// tensión del sector es la suma de sus factores, hasta 100; un sector caído vale 100.
    /// </summary>
    public sealed class TensionFactorDefinition : IDefinition
    {
        public string Id { get; internal set; }

        /// <summary>Nombre en el desglose ("ESTADO").</summary>
        public string Name { get; internal set; }

        public TensionFactor Factor { get; internal set; }

        /// <summary>Puntos por paso de la magnitud, del más leve al más grave.</summary>
        public int[] Weights { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        /// <summary>Puntos del paso (el último si se pasa).</summary>
        public int WeightOf(int step)
        {
            if (Weights == null || Weights.Length == 0) return 0;
            if (step < 0) step = 0;
            return Weights[step < Weights.Length ? step : Weights.Length - 1];
        }

        /// <summary>Pasos que exige cada magnitud.</summary>
        public static int StepsOf(TensionFactor factor)
        {
            switch (factor)
            {
                case TensionFactor.Status: return 3;
                case TensionFactor.Endurance: return 5;
                case TensionFactor.Threat: return 5;
                default: return 4;
            }
        }

        public override string ToString() => Id;
    }
}
