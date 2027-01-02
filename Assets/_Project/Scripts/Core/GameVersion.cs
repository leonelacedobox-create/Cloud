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
        public const int Patch = 94;

        /// <summary>Versión semántica en texto, p. ej. "0.0.1".</summary>
        public const string Current = "0.0.94";

        /// <summary>Etiqueta completa para cabeceras: "RETAGUARDIA 0.0.1".</summary>
        public const string Label = Codename + " " + Current;

        /// <summary>Lee una versión "M.m.p" (0.0.93). Falso si el texto no es una versión.</summary>
        public static bool TryParse(string text, out int major, out int minor, out int patch)
        {
            major = minor = patch = 0;
            if (string.IsNullOrEmpty(text)) return false;
            string[] parts = text.Trim().Split('.');
            return parts.Length == 3
                && int.TryParse(parts[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out major)
                && int.TryParse(parts[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out minor)
                && int.TryParse(parts[2], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out patch);
        }

        /// <summary>
        /// Compara dos versiones: negativo si <paramref name="a"/> es anterior, cero si es la misma, positivo si es posterior.
        /// Un texto ilegible cuenta como anterior a cualquier versión legible (0.0.93).
        /// </summary>
        public static int Compare(string a, string b)
        {
            int a1, a2, a3, b1, b2, b3;
            bool pa = TryParse(a, out a1, out a2, out a3);
            bool pb = TryParse(b, out b1, out b2, out b3);
            if (!pa || !pb) return pa == pb ? 0 : (pa ? 1 : -1);
            if (a1 != b1) return a1.CompareTo(b1);
            if (a2 != b2) return a2.CompareTo(b2);
            return a3.CompareTo(b3);
        }

        /// <summary>La versión es posterior a la que se ejecuta (archivo escrito por una versión más nueva).</summary>
        public static bool IsNewer(string version) => TryParse(version, out _, out _, out _) && Compare(version, Current) > 0;

        /// <summary>La versión es anterior a la que se ejecuta (archivo escrito por una versión más antigua).</summary>
        public static bool IsOlder(string version) => Compare(version, Current) < 0;
    }
}
