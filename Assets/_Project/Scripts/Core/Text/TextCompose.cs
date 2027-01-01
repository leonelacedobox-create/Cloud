using System.Text;

namespace Retaguardia.Core.Text
{
    /// <summary>
    /// Composición de texto de consola sin asignaciones (0.0.90): números y minutos se escriben cifra a cifra en un
    /// <see cref="StringBuilder"/> reutilizado, y <see cref="Commit"/> solo crea la cadena si el texto cambió. Un panel que
    /// se recompone cada minuto de simulación no asigna nada mientras lo que muestra no cambia, en .NET y en Mono.
    /// </summary>
    public static class TextCompose
    {
        /// <summary>Entero en cifras decimales invariantes (signo menos si es negativo), sin asignar.</summary>
        public static StringBuilder AppendInt(StringBuilder sb, long value)
        {
            if (value == long.MinValue) return sb.Append("-9223372036854775808");
            if (value < 0)
            {
                sb.Append('-');
                value = -value;
            }

            long div = 1;
            while (value / div >= 10) div *= 10;
            for (; div > 0; div /= 10) sb.Append((char)('0' + (int)(value / div % 10)));
            return sb;
        }

        /// <summary>Entero con al menos <paramref name="digits"/> cifras (ceros a la izquierda), sin asignar.</summary>
        public static StringBuilder AppendPadded(StringBuilder sb, long value, int digits)
        {
            if (value >= 0)
            {
                long limit = 1;
                for (int i = 1; i < digits; i++)
                {
                    limit *= 10;
                    if (value < limit) sb.Append('0');
                }
            }

            return AppendInt(sb, value);
        }

        /// <summary>Minutos en texto como los partes: "12 MIN", "1 H 05 MIN" (los negativos cuentan como 0).</summary>
        public static StringBuilder AppendMinutes(StringBuilder sb, long minutes)
        {
            if (minutes < 0) minutes = 0;
            if (minutes < 60) return AppendInt(sb, minutes).Append(" MIN");
            AppendInt(sb, minutes / 60).Append(" H ");
            return AppendPadded(sb, minutes % 60, 2).Append(" MIN");
        }

        /// <summary>El contenido del constructor es igual a <paramref name="text"/>, carácter a carácter.</summary>
        public static bool Same(StringBuilder sb, string text)
        {
            if (text == null || sb.Length != text.Length) return false;
            for (int i = 0; i < text.Length; i++)
            {
                if (sb[i] != text[i]) return false;
            }

            return true;
        }

        /// <summary>
        /// Deja en <paramref name="target"/> el texto del constructor, creando la cadena solo si cambió, y vacía el
        /// constructor. Devuelve si cambió.
        /// </summary>
        public static bool Commit(StringBuilder sb, ref string target)
        {
            bool changed = !Same(sb, target);
            if (changed) target = sb.Length == 0 ? string.Empty : sb.ToString();
            sb.Clear();
            return changed;
        }
    }
}
