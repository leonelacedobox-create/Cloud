using System.Globalization;
using NUnit.Framework;
using Retaguardia.Core.Text;

namespace Retaguardia.Tests
{
    /// <summary>0.0.78: compositor de textos de estado sin asignaciones mientras el texto no cambia.</summary>
    public sealed class TextComposerTests
    {
        [Test]
        public void NumbersAreWrittenExactlyAsToStringWritesThem()
        {
            var t = new TextComposer(16);
            double[] values =
            {
                0, -0.0, 0.5, 1.5, 2.5, -0.5, -2.5, 0.04999, 0.05, 0.95, 9.95, 99.5, 1e-9, 12345678.5, 1e20, -1e20,
                double.Epsilon, double.MaxValue, double.NaN, double.PositiveInfinity, double.NegativeInfinity,
            };
            string[] formats = { "0", "0.#", "0.0", "0.##" };
            foreach (string f in formats)
            {
                foreach (double v in values) Assert.AreEqual(v.ToString(f, CultureInfo.InvariantCulture), t.Begin().Add(v, f).ToString(), f + " " + v.ToString("R", CultureInfo.InvariantCulture));
                for (double v = -3; v < 3; v += 0.0173) Assert.AreEqual(v.ToString(f, CultureInfo.InvariantCulture), t.Begin().Add(v, f).ToString());
            }

            foreach (int n in new[] { int.MinValue, -1, 0, 7, 42, int.MaxValue }) Assert.AreEqual("N=" + n, t.Begin().Add("N=").Add(n).ToString());
        }

        [Test]
        public void TextKeepsTheSameStringWhileTheContentIsUnchanged()
        {
            var t = new TextComposer();
            string first = t.Begin().Add("PN CON ").Add(2.3, "0.#").Add(" DÍAS").Text(null);
            Assert.AreEqual("PN CON 2.3 DÍAS", first);
            Assert.AreSame(first, t.Begin().Add("PN CON ").Add(2.3, "0.#").Add(" DÍAS").Text(first), "Mismo contenido: la misma cadena.");
            string next = t.Begin().Add("PN CON ").Add(2.2, "0.#").Add(" DÍAS").Text(first);
            Assert.AreNotSame(first, next);
            Assert.AreEqual("PN CON 2.2 DÍAS", next);
            Assert.IsFalse(t.Begin().Add("PN").Matches("PN CON"), "Un prefijo no es el mismo texto.");
            Assert.IsTrue(t.Begin().Matches(string.Empty));
            Assert.AreSame(string.Empty, t.Begin().Text(string.Empty));
        }

        [Test]
        public void ComposerGrowsBeyondItsInitialCapacity()
        {
            var t = new TextComposer(16).Begin();
            var expected = new System.Text.StringBuilder();
            for (int i = 0; i < 200; i++)
            {
                t.Add("TRAMO ").Add(i).Add(' ').Add(i * 1.25, "0.##").Add(';');
                expected.Append("TRAMO ").Append(i).Append(' ').Append((i * 1.25).ToString("0.##", CultureInfo.InvariantCulture)).Append(';');
            }

            Assert.AreEqual(expected.ToString(), t.ToString());
            Assert.AreEqual(expected.Length, t.Length);
            Assert.AreEqual('T', t[0]);
            Assert.Throws<System.ArgumentOutOfRangeException>(() => { char c = t[t.Length]; });
        }

        [Test]
        public void APrintedWholeIsTheNumberThatToStringWrites()
        {
            double[] values =
            {
                0, -0.0, 0.5, 1.5, 2.5, -0.5, -0.3, -2.5, 0.49999999999999994, 0.4, 0.6, 1e-9, 12345678.5, 99999999999999.5,
                999999999999999.0, 1e15, 1e20, -1e20, double.Epsilon, double.MaxValue, double.NaN, double.PositiveInfinity,
                double.NegativeInfinity,
            };
            int whole = 0;
            foreach (double v in values) whole += Check(v);
            for (double v = -30; v < 3000; v += 0.0173) whole += Check(v);
            Assert.Greater(whole, 170000);
            Assert.AreEqual(TextComposer.PrintedWhole(1234.125), TextComposer.PrintedWhole(1234.375), "Lo mismo escrito, lo mismo leído.");
            Assert.AreEqual(1e20, TextComposer.PrintedWhole(1e20), "Más de 15 cifras: el valor mismo.");
            Assert.IsTrue(double.IsNaN(TextComposer.PrintedWhole(double.NaN)));

            static int Check(double v)
            {
                string text = v.ToString("0", CultureInfo.InvariantCulture);
                double w = TextComposer.PrintedWhole(v);
                string at = v.ToString("R", CultureInfo.InvariantCulture);
                Assert.AreEqual(text, w.ToString("0", CultureInfo.InvariantCulture), at);
                string digits = text.StartsWith("-", System.StringComparison.Ordinal) ? text.Substring(1) : text;
                if (digits.Length > 15 || digits.Length == 0 || !System.Linq.Enumerable.All(digits, char.IsDigit)) return 0;
                double parsed = double.Parse(text, CultureInfo.InvariantCulture);
                Assert.AreEqual(System.BitConverter.DoubleToInt64Bits(parsed), System.BitConverter.DoubleToInt64Bits(w), "El entero escrito, bit a bit: " + at);
                return 1;
            }
        }
    }
}
