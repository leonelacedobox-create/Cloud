using System;
using System.Text.RegularExpressions;

namespace Retaguardia.Presentation
{
    /// <summary>Clase de texto que se audita: rótulo (mayúsculas), prosa de catálogo o mensaje en tiempo de ejecución.</summary>
    public enum ToneStyle
    {
        /// <summary>Nombre, rótulo corto, título o leyenda: todo en mayúsculas.</summary>
        Label = 0,

        /// <summary>Descripción de catálogo: frase completa que empieza en mayúscula y acaba en punto.</summary>
        Prose = 1,

        /// <summary>Parte del diario o texto de la consola ya compuesto: sin marcadores ni valores sin resolver.</summary>
        Message = 2,
    }

    /// <summary>
    /// AUDITORÍA DE TONO (0.0.85): regla única de lo que no puede aparecer en un texto de la consola, del diario o de los
    /// catálogos. Tono militar seco: sin exclamaciones, emoticonos ni registro coloquial; sin valores sin resolver (NaN,
    /// infinito, marcadores de plantilla); sin espacios dobles ni en los extremos; rótulos en mayúsculas y prosa con
    /// mayúscula inicial y punto final. Las unidades del sistema internacional (kg, km, kW) se admiten en minúscula.
    /// </summary>
    public static class ToneAudit
    {
        /// <summary>Registro coloquial o de humor ajeno a un parte militar ("BRAVO" queda fuera: es apellido de la filiación).</summary>
        public static readonly string[] Colloquial =
        {
            "JAJA", "JEJE", "LOL", "XD", "OOPS", "UPS", "GUAY", "GENIAL", "WOW", "ÉPICO", "INCREÍBLE", "SÚPER", "MOLA", "CHULO",
            "DIVERTIDO", "GRACIOSO", "OKAY", "HEY", "HOLA", "PORFA", "CRACK", "YUJU", "FELICIDADES", "TOMA YA",
        };

        private static readonly Regex Placeholder = new Regex(@"\{[A-Za-z][A-Za-z0-9]*\}", RegexOptions.CultureInvariant);
        private static readonly Regex Unresolved = new Regex(@"\{\d*\}|\{[A-Za-z][A-Za-z0-9]*\}", RegexOptions.CultureInvariant);
        private static readonly Regex NotANumber = new Regex(@"(?<![\p{L}\p{N}])NAN(?![\p{L}\p{N}])", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        private static readonly Regex Infinite = new Regex(@"INFINITY|∞", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        private static readonly Regex Units = new Regex(@"(?<![\p{L}])(kg|km|kW|kWh|mm|cm|m|h|min|s|l)(?![\p{L}])", RegexOptions.CultureInvariant);
        private static readonly Regex Words;

        static ToneAudit()
        {
            Words = new Regex(@"(?<![\p{L}])(" + string.Join("|", Colloquial) + @")(?![\p{L}])", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        }

        /// <summary>Campos de catálogo que son rótulos y deben ir en mayúsculas.</summary>
        public static bool IsLabelField(string key)
        {
            switch (key)
            {
                case "name":
                case "abbr":
                case "label":
                case "short":
                case "title":
                case "legend":
                case "text":
                case "message":
                case "names":
                case "aliases":
                case "measures":
                case "findings":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Campos de catálogo con prosa.</summary>
        public static bool IsProseField(string key) => key == "description" || key == "kinds";

        /// <summary>Falta del texto o null si es conforme. Los catálogos admiten marcadores {nombre}; los mensajes, no.</summary>
        public static string Fault(string text, ToneStyle style)
        {
            if (string.IsNullOrEmpty(text)) return "VACÍO";
            if (char.IsWhiteSpace(text[0]) || char.IsWhiteSpace(text[text.Length - 1])) return "ESPACIOS EN LOS EXTREMOS";
            if (text.IndexOf("  ", StringComparison.Ordinal) >= 0) return "DOBLE ESPACIO";
            if (text.IndexOf('!') >= 0 || text.IndexOf('¡') >= 0) return "EXCLAMACIÓN";
            for (int i = 0; i < text.Length; i++)
            {
                if (Decorative(text[i])) return "EMOTICONO O SÍMBOLO DECORATIVO";
            }

            if (NotANumber.IsMatch(text)) return "VALOR NO NUMÉRICO";
            if (Infinite.IsMatch(text)) return "VALOR INFINITO";
            string body = text;
            if (style == ToneStyle.Message)
            {
                if (Unresolved.IsMatch(text) || text.IndexOf('{') >= 0 || text.IndexOf('}') >= 0) return "MARCADOR SIN RESOLVER";
            }
            else
            {
                body = Placeholder.Replace(text, "X");
                if (body.IndexOf('{') >= 0 || body.IndexOf('}') >= 0) return "MARCADOR MAL FORMADO";
            }

            if (Words.IsMatch(body)) return "REGISTRO COLOQUIAL";
            if (style == ToneStyle.Label && HasLowerCase(Units.Replace(body, "U"))) return "MINÚSCULAS EN UN RÓTULO";
            if (style == ToneStyle.Prose)
            {
                char first = body[0];
                if (char.IsLetter(first) && char.IsLower(first)) return "PROSA QUE EMPIEZA EN MINÚSCULA";
                char last = body[body.Length - 1];
                if (last != '.' && last != ')') return "PROSA SIN PUNTO FINAL";
            }

            return null;
        }

        /// <summary>Emoticonos, pictogramas y selectores de variante: fuera del juego de caracteres de un parte.</summary>
        public static bool Decorative(char c) =>
            char.IsSurrogate(c) || (c >= '\u2600' && c <= '\u27BF') || (c >= '\uFE00' && c <= '\uFE0F') || c == '\u200D' || (c >= '\u2B00' && c <= '\u2BFF');

        private static bool HasLowerCase(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                if (char.IsLetter(s[i]) && char.IsLower(s[i])) return true;
            }

            return false;
        }
    }
}
