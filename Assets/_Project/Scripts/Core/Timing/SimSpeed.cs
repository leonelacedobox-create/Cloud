using System;

namespace Retaguardia.Core.Timing
{
    /// <summary>
    /// Cadencia de simulación seleccionable por el jugador. El valor numérico es el
    /// multiplicador sobre el tiempo real: a x1, un segundo real equivale a un segundo
    /// de simulación. La cadencia nunca altera el resultado de un ciclo, solo cuántos
    /// ciclos se ejecutan por segundo real.
    /// </summary>
    public enum SimSpeed
    {
        Paused = 0,
        X1 = 1,
        X2 = 2,
        X4 = 4,
    }

    public static class SimSpeedExtensions
    {
        /// <summary>Multiplicador sobre el tiempo real (0 en pausa).</summary>
        public static int Multiplier(this SimSpeed speed)
        {
            switch (speed)
            {
                case SimSpeed.Paused: return 0;
                case SimSpeed.X1: return 1;
                case SimSpeed.X2: return 2;
                case SimSpeed.X4: return 4;
                default: throw new ArgumentOutOfRangeException(nameof(speed), speed, "Cadencia no definida.");
            }
        }

        public static bool IsDefined(this SimSpeed speed)
        {
            return speed == SimSpeed.Paused || speed == SimSpeed.X1 || speed == SimSpeed.X2 || speed == SimSpeed.X4;
        }

        /// <summary>Siguiente cadencia activa en ciclo x1 → x2 → x4 → x1. Desde pausa devuelve x1.</summary>
        public static SimSpeed NextActive(this SimSpeed speed)
        {
            switch (speed)
            {
                case SimSpeed.X1: return SimSpeed.X2;
                case SimSpeed.X2: return SimSpeed.X4;
                default: return SimSpeed.X1;
            }
        }

        /// <summary>Etiqueta para radio y paneles: "PAUSA", "x1", "x2", "x4".</summary>
        public static string ToLabel(this SimSpeed speed)
        {
            switch (speed)
            {
                case SimSpeed.Paused: return "PAUSA";
                case SimSpeed.X1: return "x1";
                case SimSpeed.X2: return "x2";
                case SimSpeed.X4: return "x4";
                default: return "??";
            }
        }
    }
}
