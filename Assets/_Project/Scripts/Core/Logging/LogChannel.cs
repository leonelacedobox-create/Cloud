using System;

namespace Retaguardia.Core.Logging
{
    /// <summary>Red de radio por la que circula un parte.</summary>
    public enum LogChannel
    {
        System = 0,
        Command = 1,
        Industry = 2,
        Logistics = 3,
        Combat = 4,
        Intel = 5,
        Doctrine = 6,
    }

    /// <summary>Máscara de redes para filtrado de consola (0.0.76) y suscripciones.</summary>
    [Flags]
    public enum LogChannelMask
    {
        None = 0,
        System = 1 << (int)LogChannel.System,
        Command = 1 << (int)LogChannel.Command,
        Industry = 1 << (int)LogChannel.Industry,
        Logistics = 1 << (int)LogChannel.Logistics,
        Combat = 1 << (int)LogChannel.Combat,
        Intel = 1 << (int)LogChannel.Intel,
        Doctrine = 1 << (int)LogChannel.Doctrine,
        All = System | Command | Industry | Logistics | Combat | Intel | Doctrine,
    }

    /// <summary>
    /// Precedencia del mensaje según la escala OTAN (ACP 121). Determina orden de
    /// atención, color en consola y, desde 0.0.53, alertas sonoras.
    /// </summary>
    public enum Precedence
    {
        /// <summary>R — tráfico ordinario.</summary>
        Routine = 0,

        /// <summary>P — requiere atención en el turno.</summary>
        Priority = 1,

        /// <summary>O — requiere acción inmediata.</summary>
        Immediate = 2,

        /// <summary>Z — situación crítica; interrumpe todo lo demás.</summary>
        Flash = 3,
    }

    public static class LogLabels
    {
        public const int ChannelCount = 7;
        public const int PrecedenceCount = 4;

        /// <summary>Ancho máximo de <see cref="ToLabel(LogChannel)"/> (para columnas).</summary>
        public const int ChannelLabelWidth = 12;

        /// <summary>Ancho máximo de <see cref="ToLabel(Precedence)"/> (para columnas).</summary>
        public const int PrecedenceLabelWidth = 11;

        public static string ToLabel(this LogChannel channel)
        {
            switch (channel)
            {
                case LogChannel.System: return "SISTEMA";
                case LogChannel.Command: return "MANDO";
                case LogChannel.Industry: return "INDUSTRIA";
                case LogChannel.Logistics: return "LOGÍSTICA";
                case LogChannel.Combat: return "COMBATE";
                case LogChannel.Intel: return "INTELIGENCIA";
                case LogChannel.Doctrine: return "DOCTRINA";
                default: return "??";
            }
        }

        public static string ToLabel(this Precedence precedence)
        {
            switch (precedence)
            {
                case Precedence.Routine: return "RUTINA";
                case Precedence.Priority: return "PRIORITARIO";
                case Precedence.Immediate: return "INMEDIATO";
                case Precedence.Flash: return "FLASH";
                default: return "??";
            }
        }

        /// <summary>Prosigno de precedencia: R, P, O, Z.</summary>
        public static char ToProsign(this Precedence precedence)
        {
            switch (precedence)
            {
                case Precedence.Routine: return 'R';
                case Precedence.Priority: return 'P';
                case Precedence.Immediate: return 'O';
                case Precedence.Flash: return 'Z';
                default: return '?';
            }
        }

        public static LogChannelMask ToMask(this LogChannel channel)
        {
            return (LogChannelMask)(1 << (int)channel);
        }

        public static bool IsDefined(this LogChannel channel)
        {
            return channel >= LogChannel.System && channel <= LogChannel.Doctrine;
        }

        public static bool IsDefined(this Precedence precedence)
        {
            return precedence >= Precedence.Routine && precedence <= Precedence.Flash;
        }
    }
}
