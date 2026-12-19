namespace Retaguardia.Economy.Storage
{
    /// <summary>
    /// Prioridad de llenado de un artículo dentro de su depósito: hasta qué fracción de la
    /// capacidad compartida puede ocupar el depósito cuando entra ese artículo.
    /// </summary>
    public enum FillPriority
    {
        /// <summary>Entra mientras el depósito esté por debajo del 80 %.</summary>
        Low = 0,

        /// <summary>Entra mientras el depósito esté por debajo del 95 %.</summary>
        Normal = 1,

        /// <summary>Puede ocupar hasta el 100 %.</summary>
        High = 2,
    }

    public static class FillPriorityExtensions
    {
        public const double LowCeiling = 0.80;
        public const double NormalCeiling = 0.95;

        /// <summary>Fracción máxima de ocupación del depósito admitida para esta prioridad.</summary>
        public static double Ceiling(this FillPriority priority)
        {
            switch (priority)
            {
                case FillPriority.Low: return LowCeiling;
                case FillPriority.High: return 1.0;
                default: return NormalCeiling;
            }
        }

        public static string ToLabel(this FillPriority priority)
        {
            switch (priority)
            {
                case FillPriority.Low: return "BAJA";
                case FillPriority.High: return "ALTA";
                default: return "NORMAL";
            }
        }
    }
}
