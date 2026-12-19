namespace Retaguardia.Core
{
    /// <summary>
    /// Identificación de la versión del producto. Se usa en el arranque del núcleo,
    /// en la cabecera de transcripciones de radio y, a partir de 0.0.4, en el
    /// versionado de partidas guardadas.
    /// </summary>
    public static class GameVersion
    {
        public const string Codename = "RETAGUARDIA";

        public const int Major = 0;
        public const int Minor = 0;
        public const int Patch = 15;

        /// <summary>Versión semántica en texto, p. ej. "0.0.1".</summary>
        public const string Current = "0.0.15";

        /// <summary>Etiqueta completa para cabeceras: "RETAGUARDIA 0.0.1".</summary>
        public const string Label = Codename + " " + Current;
    }
}
