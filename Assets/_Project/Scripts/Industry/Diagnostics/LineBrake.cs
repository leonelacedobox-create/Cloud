namespace Retaguardia.Industry.Diagnostics
{
    /// <summary>
    /// Freno de una línea automática (0.0.24): en qué se va la capacidad instalada que no se
    /// convierte en producción. <see cref="None"/> es la parte que sí trabaja.
    /// </summary>
    public enum LineBrake : byte
    {
        /// <summary>Capacidad en trabajo útil (sin freno).</summary>
        None = 0,

        /// <summary>Falta un material de entrada para cargar todas las máquinas.</summary>
        Material = 1,

        /// <summary>Sin hueco en almacén para la salida principal.</summary>
        Storage = 2,

        /// <summary>Tope de existencias u orden de cola cubiertos: demanda satisfecha, no es fallo.</summary>
        Target = 3,

        /// <summary>Corte de energía (apagón, deslastre, falta de capacidad o racionamiento).</summary>
        Power = 4,

        /// <summary>Averiada a la espera de repuestos.</summary>
        Parts = 5,

        /// <summary>Reparación en curso.</summary>
        Repair = 6,

        /// <summary>Mantenimiento preventivo en curso.</summary>
        Maintenance = 7,

        /// <summary>Cadencia reducida por desgaste de la maquinaria.</summary>
        Wear = 8,

        /// <summary>Hornos o reactores por debajo de régimen.</summary>
        Heat = 9,

        /// <summary>Cambio de utillaje en curso.</summary>
        Retool = 10,

        /// <summary>Reforma de planta en curso.</summary>
        Refit = 11,

        /// <summary>Investigación de accidente.</summary>
        Safety = 12,

        /// <summary>Parada por orden del mando.</summary>
        Off = 13,

        /// <summary>Utillaje sin autorización del Alto Mando.</summary>
        Locked = 14,
    }
}
