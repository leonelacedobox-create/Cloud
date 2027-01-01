using System.Globalization;
using System.Text;

namespace Retaguardia.Core.Diagnostics
{
    /// <summary>
    /// Rótulo de una comprobación de integridad (0.0.89): hasta tres partes y un número que solo se componen en texto si la
    /// comprobación falla, para que una inspección limpia no asigne memoria.
    /// </summary>
    public readonly struct IntegrityLabel
    {
        private readonly string _a;
        private readonly string _b;
        private readonly string _c;
        private readonly long _number;
        private readonly byte _numberAt;

        public IntegrityLabel(string a, string b = null, string c = null)
        {
            _a = a;
            _b = b;
            _c = c;
            _number = 0;
            _numberAt = 0;
        }

        /// <summary>Rótulo "a número".</summary>
        public IntegrityLabel(string a, long number)
        {
            _a = a;
            _b = null;
            _c = null;
            _number = number;
            _numberAt = 1;
        }

        /// <summary>Rótulo "a número b" (CONVOY 12 MASA).</summary>
        public IntegrityLabel(string a, long number, string b)
        {
            _a = a;
            _b = b;
            _c = null;
            _number = number;
            _numberAt = 1;
        }

        /// <summary>Rótulo "a b número" (FUS-1/HC PUESTO 3).</summary>
        public IntegrityLabel(string a, string b, long number)
        {
            _a = a;
            _b = b;
            _c = null;
            _number = number;
            _numberAt = 2;
        }

        public static implicit operator IntegrityLabel(string text) => new IntegrityLabel(text);

        public override string ToString()
        {
            var sb = new StringBuilder();
            Append(sb, _a);
            if (_numberAt == 1) Append(sb, _number.ToString(CultureInfo.InvariantCulture));
            Append(sb, _b);
            if (_numberAt == 2) Append(sb, _number.ToString(CultureInfo.InvariantCulture));
            Append(sb, _c);
            return sb.ToString();
        }

        private static void Append(StringBuilder sb, string part)
        {
            if (string.IsNullOrEmpty(part)) return;
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(part);
        }
    }
}
