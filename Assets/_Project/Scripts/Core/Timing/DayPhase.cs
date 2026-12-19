namespace Retaguardia.Core.Timing
{
    /// <summary>
    /// Fase del ciclo diario. Rige visibilidad, riesgo en ruta y, desde 0.0.44,
    /// la intensidad de las oleadas nocturnas.
    /// </summary>
    public enum DayPhase
    {
        Dawn = 0,
        Day = 1,
        Dusk = 2,
        Night = 3,
    }

    public static class DayPhaseExtensions
    {
        public static string ToLabel(this DayPhase phase)
        {
            switch (phase)
            {
                case DayPhase.Dawn: return "AMANECER";
                case DayPhase.Day: return "DÍA";
                case DayPhase.Dusk: return "CREPÚSCULO";
                case DayPhase.Night: return "NOCHE";
                default: return "??";
            }
        }

        /// <summary>Visibilidad reducida: crepúsculo y noche.</summary>
        public static bool IsLowVisibility(this DayPhase phase)
        {
            return phase == DayPhase.Dusk || phase == DayPhase.Night;
        }
    }
}
