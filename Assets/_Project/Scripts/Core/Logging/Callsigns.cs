namespace Retaguardia.Core.Logging
{
    /// <summary>
    /// Indicativos de radio fijos del mando de retaguardia. Los módulos definen los
    /// suyos (fábricas, convoyes, sectores) a partir de sus propios datos.
    /// </summary>
    public static class Callsigns
    {
        /// <summary>Núcleo de simulación: arranque, reloj, fallas.</summary>
        public const string Kernel = "NÚCLEO";

        /// <summary>Puesto de mando de retaguardia: órdenes y partes generales.</summary>
        public const string Command = "MANDO RETAGUARDIA";

        /// <summary>Centro de operaciones: calendario, meteorología, partes diarios.</summary>
        public const string Operations = "CENTRO DE OPERACIONES";
    }
}
