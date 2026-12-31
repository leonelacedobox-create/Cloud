using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using Retaguardia.Core.Persistence;

namespace Retaguardia.SaveSystem
{
    /// <summary>
    /// Código de campaña (0.0.83): la partida completa en una sola cadena de texto, para copiarla y pegarla o guardarla
    /// en un archivo externo como copia de seguridad.
    /// <para>
    /// Formato: "RTG1." seguido de Base64 URL sin relleno de [longitud 4 B][CRC-32 4 B][longitud comprimida 4 B][datos DEFLATE] del
    /// archivo de partida en UTF-8. La CRC cubre el texto descomprimido y la suma de control del propio archivo, la campaña:
    /// un solo carácter alterado o un código cortado se rechazan antes de tocar nada.
    /// </para>
    /// <para>
    /// El lector tolera espacios y saltos de línea (correo, notas), el alfabeto Base64 normal, el relleno y el texto que
    /// rodee al código (la hoja de exportación lleva cabecera legible). Acepta también el archivo de partida en JSON tal
    /// cual. Nunca descomprime más de lo que declara el código ni más de <see cref="MaxDecodedBytes"/>.
    /// </para>
    /// </summary>
    public static class CampaignCode
    {
        public const string Prefix = "RTG1.";

        /// <summary>Tope del archivo de partida descomprimido (las partidas reales rondan unos cientos de KB).</summary>
        public const int MaxDecodedBytes = 32 * 1024 * 1024;

        /// <summary>Ancho de línea del código en la hoja de exportación.</summary>
        public const int LineWidth = 76;

        /// <summary>Cabecera binaria: longitud del archivo, CRC-32 y longitud comprimida, 4 B cada una.</summary>
        private const int HeaderBytes = 12;

        /// <summary>Caracteres Base64 de la cabecera (12 B justos, sin relleno).</summary>
        private const int HeaderChars = 16;

        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        private static readonly uint[] CrcTable = BuildCrcTable();

        /// <summary>Código de campaña del texto de un archivo de partida.</summary>
        public static string Encode(string saveText)
        {
            if (string.IsNullOrEmpty(saveText)) throw new ArgumentException("Archivo de partida vacío.", nameof(saveText));
            byte[] raw = Utf8.GetBytes(saveText);
            if (raw.Length > MaxDecodedBytes) throw new SaveDataException("Partida demasiado grande para un código de campaña.");
            using (var buffer = new MemoryStream(raw.Length / 4 + 64))
            {
                WriteUInt32(buffer, (uint)raw.Length);
                WriteUInt32(buffer, Crc32(raw, 0, raw.Length));
                WriteUInt32(buffer, 0);
                using (var deflate = new DeflateStream(buffer, CompressionLevel.Optimal, true))
                {
                    deflate.Write(raw, 0, raw.Length);
                }

                byte[] bytes = buffer.GetBuffer();
                int count = (int)buffer.Length;
                PutUInt32(bytes, 8, (uint)(count - HeaderBytes));
                return Prefix + ToBase64Url(bytes, count);
            }
        }

        /// <summary>
        /// Lee un código de campaña (o un archivo de partida en JSON) y devuelve el texto del archivo de partida. No valida
        /// la partida: eso lo hace <see cref="SaveDocument.Parse"/>. El error va en texto de parte.
        /// </summary>
        public static bool TryDecode(string input, out string saveText, out bool rawJson, out string error)
        {
            return TryDecode(input, out saveText, out rawJson, out _, out error);
        }

        /// <summary>
        /// Como <see cref="TryDecode(string, out string, out bool, out string)"/>, y además el código tal como salió del
        /// codificador (marca y alfabeto URL, sin espacios, relleno ni texto alrededor), para su huella.
        /// </summary>
        public static bool TryDecode(string input, out string saveText, out bool rawJson, out string code, out string error)
        {
            saveText = null;
            rawJson = false;
            code = null;
            if (string.IsNullOrWhiteSpace(input))
            {
                error = "CÓDIGO VACÍO";
                return false;
            }

            int start = 0;
            while (start < input.Length && (char.IsWhiteSpace(input[start]) || input[start] == '\uFEFF')) start++;
            if (input[start] == '{')
            {
                rawJson = true;
                saveText = input.Substring(start);
                error = null;
                return true;
            }

            int at = input.IndexOf(Prefix, StringComparison.Ordinal);
            if (at < 0)
            {
                error = "NO ES UN CÓDIGO DE CAMPAÑA DE RETAGUARDIA (FALTA LA MARCA " + Prefix + ")";
                return false;
            }

            // Se recogen los caracteres del código saltando espacios, saltos de línea, relleno y marcas de cita de correo a
            // principio de línea. La cabecera (los 16 primeros) dice cuántos hacen falta: lo que sigue se ignora.
            var digits = new StringBuilder(Math.Min(input.Length - at, 1 << 20));
            int needed = -1;
            uint length = 0, crc = 0, packed = 0;
            bool lineStart = false;
            for (int i = at + Prefix.Length; i < input.Length && (needed < 0 || digits.Length < needed); i++)
            {
                char c = input[i];
                if (c == '\n' || c == '\r')
                {
                    lineStart = true;
                    continue;
                }

                if (char.IsWhiteSpace(c) || c == '=') continue;
                if (c == '>' && lineStart) continue;
                lineStart = false;
                if (c == '-') c = '+';
                else if (c == '_') c = '/';
                else if (!((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '+' || c == '/')) break;
                digits.Append(c);
                if (needed >= 0 || digits.Length != HeaderChars) continue;
                byte[] head = Convert.FromBase64String(digits.ToString());
                length = ReadUInt32(head, 0);
                crc = ReadUInt32(head, 4);
                packed = ReadUInt32(head, 8);
                if (length == 0 || length > MaxDecodedBytes || packed == 0 || packed > MaxDecodedBytes + 1024)
                {
                    error = "CÓDIGO DAÑADO: LONGITUD DECLARADA FUERA DE LÍMITE";
                    return false;
                }

                needed = (int)(((HeaderBytes + (long)packed) * 4 + 2) / 3);
            }

            if (needed < 0 || digits.Length < needed)
            {
                error = needed < 0
                    ? "CÓDIGO INCOMPLETO: SIN CABECERA"
                    : "CÓDIGO INCOMPLETO: " + digits.Length.ToString(CultureInfo.InvariantCulture) + " DE " + needed.ToString(CultureInfo.InvariantCulture) + " CARACTERES";
                return false;
            }

            var url = new StringBuilder(Prefix.Length + needed);
            url.Append(Prefix);
            for (int i = 0; i < needed; i++)
            {
                char c = digits[i];
                url.Append(c == '+' ? '-' : c == '/' ? '_' : c);
            }

            switch (digits.Length % 4)
            {
                case 2: digits.Append("=="); break;
                case 3: digits.Append('='); break;
            }

            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(digits.ToString());
            }
            catch (FormatException)
            {
                error = "CÓDIGO DAÑADO: CARACTERES FUERA DEL ALFABETO";
                return false;
            }

            var raw = new byte[length];
            int read = 0;
            try
            {
                using (var stream = new MemoryStream(bytes, HeaderBytes, (int)packed, false))
                using (var inflate = new DeflateStream(stream, CompressionMode.Decompress))
                {
                    while (read < raw.Length)
                    {
                        int n = inflate.Read(raw, read, raw.Length - read);
                        if (n <= 0) break;
                        read += n;
                    }
                }
            }
            catch (InvalidDataException)
            {
                error = "CÓDIGO DAÑADO: COMPRESIÓN ILEGIBLE";
                return false;
            }

            if (read != raw.Length)
            {
                error = "CÓDIGO DAÑADO: " + Kb(read) + " DE " + Kb(raw.Length) + " DE PARTIDA";
                return false;
            }

            uint actual = Crc32(raw, 0, raw.Length);
            if (actual != crc)
            {
                error = "CÓDIGO ALTERADO: CRC " + actual.ToString("X8", CultureInfo.InvariantCulture) + " FRENTE A " + crc.ToString("X8", CultureInfo.InvariantCulture);
                return false;
            }

            try
            {
                saveText = Utf8.GetString(raw);
            }
            catch (DecoderFallbackException)
            {
                error = "CÓDIGO DAÑADO: TEXTO ILEGIBLE";
                return false;
            }

            code = url.ToString();
            error = null;
            return true;
        }

        /// <summary>Huella corta para cotejar a ojo un código copiado con el pegado: CRC-32 del código, en dos grupos.</summary>
        public static string Fingerprint(string code)
        {
            if (string.IsNullOrEmpty(code)) return "----";
            byte[] bytes = Encoding.ASCII.GetBytes(code);
            string hex = Crc32(bytes, 0, bytes.Length).ToString("X8", CultureInfo.InvariantCulture);
            return hex.Substring(0, 4) + "-" + hex.Substring(4, 4);
        }

        /// <summary>
        /// Hoja de exportación: cabecera legible y el código partido en líneas de <see cref="LineWidth"/> caracteres. La
        /// cabecera no contiene la marca del código, así que la hoja entera se puede pegar tal cual.
        /// </summary>
        public static string Sheet(string code, SaveHeader header)
        {
            if (string.IsNullOrEmpty(code)) throw new ArgumentException("Código vacío.", nameof(code));
            var sb = new StringBuilder(code.Length + code.Length / LineWidth + 512);
            sb.Append("RETAGUARDIA · CÓDIGO DE CAMPAÑA\n");
            if (header != null)
            {
                sb.Append("VERSIÓN ").Append(header.GameVersion).Append(" · ").Append(header.CampaignTime)
                    .Append(" · CICLO ").Append(header.Tick.ToString(CultureInfo.InvariantCulture))
                    .Append(" · SEMILLA ").Append(GameSnapshot.Hex(header.Seed)).Append('\n');
                sb.Append("ARCHIVADA ").Append(header.SavedAtUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(" UTC · ");
            }

            sb.Append(code.Length.ToString(CultureInfo.InvariantCulture)).Append(" CARACTERES · HUELLA ").Append(Fingerprint(code)).Append('\n');
            sb.Append("PARA RECUPERARLA: ARCHIVO > EXPORTACIÓN E IMPORTACIÓN. NO EDITE EL BLOQUE: CUALQUIER ALTERACIÓN LO INVALIDA.\n\n");
            for (int i = 0; i < code.Length; i += LineWidth)
            {
                sb.Append(code, i, Math.Min(LineWidth, code.Length - i)).Append('\n');
            }

            return sb.ToString();
        }

        public static uint Crc32(byte[] data, int offset, int count)
        {
            uint crc = 0xFFFFFFFFu;
            for (int i = offset; i < offset + count; i++)
            {
                crc = CrcTable[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
            }

            return ~crc;
        }

        private static uint[] BuildCrcTable()
        {
            var table = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                table[n] = c;
            }

            return table;
        }

        private static string ToBase64Url(byte[] data, int count)
        {
            string text = Convert.ToBase64String(data, 0, count);
            int end = text.Length;
            while (end > 0 && text[end - 1] == '=') end--;
            var sb = new StringBuilder(end);
            for (int i = 0; i < end; i++)
            {
                char c = text[i];
                sb.Append(c == '+' ? '-' : c == '/' ? '_' : c);
            }

            return sb.ToString();
        }

        private static void WriteUInt32(Stream s, uint v)
        {
            s.WriteByte((byte)(v >> 24));
            s.WriteByte((byte)(v >> 16));
            s.WriteByte((byte)(v >> 8));
            s.WriteByte((byte)v);
        }

        private static void PutUInt32(byte[] b, int at, uint v)
        {
            b[at] = (byte)(v >> 24);
            b[at + 1] = (byte)(v >> 16);
            b[at + 2] = (byte)(v >> 8);
            b[at + 3] = (byte)v;
        }

        private static uint ReadUInt32(byte[] b, int at)
        {
            return ((uint)b[at] << 24) | ((uint)b[at + 1] << 16) | ((uint)b[at + 2] << 8) | b[at + 3];
        }

        /// <summary>Tamaño en KB para los partes (una cifra decimal por debajo de 10 KB).</summary>
        public static string Kb(long bytes)
        {
            return (bytes / 1024.0).ToString(bytes < 10240 ? "0.0" : "0", CultureInfo.InvariantCulture) + " KB";
        }
    }
}
