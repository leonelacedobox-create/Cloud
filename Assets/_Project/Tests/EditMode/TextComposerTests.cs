using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Text;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Power;
using Retaguardia.Industry.Recycling;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Fleet;

namespace Retaguardia.Tests
{
    /// <summary>0.0.81: compositor de textos de estado sin asignaciones mientras el texto no cambia.</summary>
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
        public void ComposedFiguresOfTheIndustryPanelsReadExactlyAsTheirStrings()
        {
            var t = new TextComposer(8);
            var values = new List<double>
            {
                0, -0.0, 1e-10, 0.004999, 0.005, 0.5, 0.995, 0.9999999999, 1, 9.95, 9.999, 10, 99.95, 99.99, 100, 999.4, 999.5, 999.995, 999.999,
                1000, 1000.004, 1000.005, 9999.5, 10000, 99999.5, 999994, 999995, 1e6, 123456.789, 5e8, 999995000, 1e12, 1e15, 1e18,
                999.995e18, 1e21, 1.5e22, 1e25, double.Epsilon, double.MaxValue, double.NaN, double.PositiveInfinity, double.NegativeInfinity,
            };
            for (double v = 0; v < 2200; v += 0.0731) values.Add(v);
            for (double v = 990; v < 1010; v += 0.000731) values.Add(v);
            for (int e = -6; e <= 24; e++) values.Add(Math.Pow(10, e) * (1 - 1e-12));
            int n = values.Count;
            for (int i = 0; i < n; i++) values.Add(-values[i]);
            foreach (double v in values)
            {
                string at = v.ToString("R", CultureInfo.InvariantCulture);
                foreach (NotationStyle style in new[] { NotationStyle.SiPrefix, NotationStyle.Scientific, NotationStyle.Full })
                {
                    foreach (int d in new[] { -1, 0, 1, 2, 3, 9 })
                    {
                        Assert.AreEqual(NumberFormatter.Format(v, style, d), NumberFormatter.AddFormat(t.Begin(), v, style, d).ToString(), style + " " + d + " " + at);
                    }
                }

                Assert.AreEqual(NumberFormatter.Format(v), NumberFormatter.AddFormat(t.Begin(), v).ToString(), at);
                Assert.AreEqual(NumberFormatter.FormatPercent(v / 1000), NumberFormatter.AddPercent(t.Begin(), v / 1000).ToString(), "% " + at);
                Assert.AreEqual(NumberFormatter.FormatPercent(v / 1000, 2), NumberFormatter.AddPercent(t.Begin(), v / 1000, 2).ToString(), "% " + at);
                Assert.AreEqual(NumberFormatter.FormatPercent(v, 8), NumberFormatter.AddPercent(t.Begin(), v, 8).ToString(), "% " + at);
                Assert.AreEqual(PowerSystem.Kw(v), PowerSystem.AddKw(t.Begin(), v).ToString(), "KW " + at);
                Assert.AreEqual(CasingReturnSystem.Count(v), CasingReturnSystem.AddCount(t.Begin(), v).ToString(), "Vainas " + at);
                Assert.AreEqual(DockManifest.Tonnes(v), DockManifest.AddTonnes(t.Begin(), v).ToString(), "T " + at);
                if (Math.Abs(v) < 1e8) Assert.AreEqual(SetCasingReturnCommand.Minutes(v), SetCasingReturnCommand.AddMinutes(t.Begin(), v).ToString(), "Minutos " + at);
            }

            for (int i = -150; i <= 150; i++)
            {
                foreach (string f in new[] { "00", "0", "000" }) Assert.AreEqual(i.ToString(f), t.Begin().Add(i, f).ToString(), f + " " + i);
            }

            foreach (string text in new[] { "kg", "l", "cajas", "Ñandú", "straße", "ıi", "αβγ", "ǆ", "Ǉ", "\ud801\udc28", "MIXED Case 9mm", "" })
            {
                Assert.AreEqual(text.ToUpperInvariant(), t.Begin().Add('<').AddUpperInvariant(text).Add('>').ToString().Trim('<', '>'), text);
            }

            Assert.AreEqual("<>", t.Begin().Add('<').AddUpperInvariant(null).Add('>').ToString());
        }

        [Test]
        public void RatesBundlesAndCapitalsOfTheStoresReadExactlyAsTheirStrings()
        {
            var t = new TextComposer(8);
            var values = new List<double>
            {
                0, -0.0, 0.004999, 0.005, -0.004999, -0.005, 0.0049999999999999993, 0.5, 1, 999.995, 1000, 1500, 123456.789, 1e21,
                double.Epsilon, double.MaxValue, double.NaN, double.PositiveInfinity, double.NegativeInfinity,
            };
            for (double v = -1500; v < 1500; v += 0.731) values.Add(v);
            foreach (double v in values)
            {
                string at = v.ToString("R", CultureInfo.InvariantCulture);
                foreach (NotationStyle style in new[] { NotationStyle.SiPrefix, NotationStyle.Scientific, NotationStyle.Full })
                {
                    Assert.AreEqual(NumberFormatter.FormatRate(v, style), NumberFormatter.AddRate(t.Begin(), v, style).ToString(), style + " " + at);
                    Assert.AreEqual(NumberFormatter.FormatRate(v, style).ToUpperInvariant(), NumberFormatter.AddRate(t.Begin(), v, style).UpperInvariant(0).ToString(), style + " " + at);
                }

                Assert.AreEqual(NumberFormatter.FormatRate(v), NumberFormatter.AddRate(t.Begin(), v).ToString(), at);
            }

            // Las mayúsculas, desde la posición dada: lo de antes queda como estaba.
            foreach (string text in new[] { "kg", "Ñandú", "straße", "ıi", "αβγ", "ǆ", "\ud801\udc28", "MIXED Case 9mm", "" })
            {
                Assert.AreEqual("ab:" + text.ToUpperInvariant(), t.Begin().Add("ab:").Add(text).UpperInvariant(3).ToString(), text);
                Assert.AreEqual(("ab:" + text).ToUpperInvariant(), t.Begin().Add("ab:").Add(text).UpperInvariant(0).ToString(), text);
            }

            var full = new TextComposer(16);
            string sixteen = new string('k', 15) + "ñ";
            Assert.AreEqual(sixteen.ToUpperInvariant(), full.Begin().Add(sixteen).UpperInvariant(0).ToString(), "Con el búfer lleno, crece para la copia.");
            Assert.AreEqual(16, full.Length);
            Assert.AreEqual("ab", t.Begin().Add("ab").UpperInvariant(2).ToString());
            Assert.Throws<ArgumentOutOfRangeException>(() => t.Begin().Add("ab").UpperInvariant(3));
            Assert.Throws<ArgumentOutOfRangeException>(() => t.Begin().Add("ab").UpperInvariant(-1));

            // Los lotes de artículos: lo mismo que Describe y que Scale(f).Describe, con cada notación.
            using (GameManager game = GameComposition.CreateGame(TestGames.Config()))
            {
                ItemCatalog catalog = game.Context.Services.Get<EconomyState>().Catalog;
                IReadOnlyList<ItemId> order = catalog.DisplayOrder;
                var bundles = new List<ItemBundle> { ItemBundle.Empty };
                double[] amounts = { 1e-9, 0.004, 0.5, 1, 2.25, 9.999, 10, 99.5, 999.995, 1000, 1500, 123456.789, 1e21, 1e300, double.MaxValue };
                for (int i = 0; i < order.Count; i++)
                {
                    bundles.Add(ItemBundle.Single(order[i], amounts[i % amounts.Length]));
                    var several = new List<ItemAmount>();
                    for (int k = 0; k < 3; k++) several.Add(new ItemAmount(order[(i + k * 7) % order.Count], amounts[(i + k) % amounts.Length]));
                    bundles.Add(new ItemBundle(several));
                }

                bool unitless = false, unit = false;
                foreach (ItemBundle b in bundles)
                {
                    for (int i = 0; i < b.Count; i++)
                    {
                        if (catalog[b[i].Item].Unit.Length > 0) unit = true;
                        else unitless = true;
                    }

                    foreach (NotationStyle style in new[] { NotationStyle.SiPrefix, NotationStyle.Scientific, NotationStyle.Full })
                    {
                        Assert.AreEqual(b.Describe(catalog, style), b.AddDescribe(t.Begin(), catalog, style).ToString());
                        foreach (double f in new[] { 1, 1.1, 0.5, 0, -1, 1e9, double.NaN, double.PositiveInfinity })
                        {
                            Assert.AreEqual(b.Scale(f).Describe(catalog, style), b.AddDescribeScaled(t.Begin(), catalog, f, style).ToString(), style + " ×" + f);
                        }
                    }

                    Assert.AreEqual(b.Describe(catalog), b.AddDescribe(t.Begin(), catalog).ToString());
                }

                Assert.IsTrue(unit && unitless, "Artículos con unidad y sin ella.");
                Assert.AreEqual("PEDIDO: NADA", ItemBundle.Empty.AddDescribeScaled(t.Begin().Add("PEDIDO: "), catalog, 2).ToString());
            }
        }

        [Test]
        public void TheHoursOfTheFactoryFuelAndPlantsReadExactlyAsTheirStrings()
        {
            // Las horas que el plano, el combustible y las plantas componen sin crear cadenas (0.0.81), en los bordes de cada formato.
            var t = new TextComposer(2);
            double[] values =
            {
                double.NaN, double.NegativeInfinity, -12.5, -0.5, -0.0, 0, 0.0083, 0.016, 0.5, 0.999, 1, 1.05, 9.95, 99, 99.0001, 99.95,
                100, 150.7, 999, 999.04, 999.06, 1000, 1234.5, 1e6, double.MaxValue, double.PositiveInfinity,
            };
            foreach (double v in values)
            {
                Assert.AreEqual(Retaguardia.Presentation.FactoryFlowModel.Hours(v), Retaguardia.Presentation.FactoryFlowModel.AddHours(t.Begin(), v).ToString(), "plano " + v);
                Assert.AreEqual(Retaguardia.Industry.Fuel.FuelSystem.Hours(v), Retaguardia.Industry.Fuel.FuelSystem.AddHours(t.Begin(), v).ToString(), "combustible " + v);
                Assert.AreEqual(Retaguardia.Presentation.PlantsModel.Hours(v), Retaguardia.Presentation.PlantsModel.AddHours(t.Begin(), v).ToString(), "plantas " + v);
            }
        }

        [Test]
        public void TheDashboardPiecesReadExactlyAsTheirStrings()
        {
            // Trozos, recortes y lo que el tablero compone con las piezas de la flota y de los lotes (0.0.81).
            var t = new TextComposer(4);
            Assert.AreEqual("ab·cd", t.Begin().Add("ab").Add("·cd".AsSpan()).ToString());
            Assert.AreEqual("ab", t.Begin().Add("ab").Add(ReadOnlySpan<char>.Empty).ToString());
            string longer = new string('x', 40) + "ñ";
            Assert.AreEqual("a" + longer, t.Begin().Add('a').Add(longer.AsSpan()).ToString(), "Crece para el trozo.");
            Assert.AreEqual("  x · y ".Split('·')[0].Trim(), t.Begin().Add("  x · y ".AsSpan(0, "  x · y ".IndexOf('·')).Trim()).ToString());
            Assert.AreEqual("ALMACENES: ", t.Begin().Add("ALMACENES: ").Add("PATIO").Truncate(11).ToString());
            Assert.AreEqual(string.Empty, t.Begin().Add("abc").Truncate(0).ToString());
            Assert.AreEqual("abc", t.Begin().Add("abc").Truncate(3).ToString());
            Assert.AreEqual("abd", t.Begin().Add("abc").Truncate(2).Add('d').ToString());
            Assert.Throws<ArgumentOutOfRangeException>(() => t.Begin().Add("abc").Truncate(4));
            Assert.Throws<ArgumentOutOfRangeException>(() => t.Begin().Add("abc").Truncate(-1));

            foreach (double f in new[] { -1, -0.0, 0, 0.004, 0.005, 0.0049999, 0.125, 0.5, 0.995, 0.9951, 1, 1.5, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            {
                Assert.AreEqual(FleetSystem.Percent(f), FleetSystem.AddPercent(t.Begin(), f).ToString(), f.ToString("R", CultureInfo.InvariantCulture));
            }

            using (GameManager game = GameComposition.CreateGame(TestGames.Config()))
            {
                game.Start();
                ItemCatalog catalog = game.Context.Services.Get<EconomyState>().Catalog;
                IReadOnlyList<ItemId> order = catalog.DisplayOrder;
                double[] amounts = { 0, -0.0, 1e-9, 0.004, 0.5, 1, 2.25, 999.995, 1000, 1500, 123456.789, 1e21, 1e300, double.MaxValue };
                for (int i = 0; i < order.Count; i++)
                {
                    foreach (double a in amounts)
                    {
                        foreach (NotationStyle style in new[] { NotationStyle.SiPrefix, NotationStyle.Scientific, NotationStyle.Full })
                        {
                            Assert.AreEqual("FALTAN " + ItemBundle.Single(order[i], a).Describe(catalog, style),
                                ItemBundle.AddDescribeSingle(t.Begin().Add("FALTAN "), catalog, order[i], a, style).ToString(), order[i] + " " + a + " " + style);
                        }

                        Assert.AreEqual(ItemBundle.Single(order[i], a).Describe(catalog), ItemBundle.AddDescribeSingle(t.Begin(), catalog, order[i], a).ToString());
                    }

                    foreach (double bad in new[] { -1, double.NaN, double.PositiveInfinity })
                    {
                        Assert.Throws<ArgumentOutOfRangeException>(() => ItemBundle.Single(order[i], bad));
                        Assert.Throws<ArgumentOutOfRangeException>(() => ItemBundle.AddDescribeSingle(t.Begin(), catalog, order[i], bad), "Valida como el lote de uno.");
                    }
                }

                Assert.Throws<ArgumentException>(() => ItemBundle.AddDescribeSingle(t.Begin(), catalog, ItemId.None, 1));

                FleetState fleet = game.Context.Services.Get<FleetState>();
                var sb = new System.Text.StringBuilder();
                FleetSystem.Composition(sb, fleet);
                Assert.AreEqual(sb.ToString(), FleetSystem.AddComposition(t.Begin(), fleet).ToString(), "Sin parque.");
                game.Context.Services.Get<Retaguardia.Progression.Unlocks.UnlockState>().GrantSilently(FleetState.Unlock);
                game.Step(60L * game.Config.TicksPerSecond);
                Assert.Greater(fleet.Units.Count, 0, "El parque se constituye.");
                sb.Clear();
                FleetSystem.Composition(sb, fleet);
                Assert.AreEqual(sb.ToString(), FleetSystem.AddComposition(t.Begin().Add("FLOTA"), fleet).ToString().Substring(5));
                StringAssert.StartsWith(" (", sb.ToString());
            }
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

    /// <summary>
    /// Los textos de un panel (0.0.81), con su ruta, también los de sus filas: para comprobar que el panel que conserva
    /// sus textos dice lo mismo que uno recién creado y que un texto que no cambia sigue siendo la misma cadena.
    /// </summary>
    internal static class PanelTexts
    {
        public static Dictionary<string, string> Of(object model, int depth = 4)
        {
            var texts = new Dictionary<string, string>();
            Walk(texts, string.Empty, model, 0, depth);
            return texts;
        }

        /// <summary>Lo mismo que <paramref name="expected"/>, ruta por ruta.</summary>
        public static void AreEqual(Dictionary<string, string> expected, Dictionary<string, string> actual, string what)
        {
            Assert.AreEqual(expected.Count, actual.Count, what + ": número de textos");
            foreach (KeyValuePair<string, string> kv in expected)
            {
                string value;
                Assert.IsTrue(actual.TryGetValue(kv.Key, out value), what + ": falta " + kv.Key);
                Assert.AreEqual(kv.Value, value, what + kv.Key);
            }
        }

        /// <summary>Frente a lo del refresco anterior: lo que dice lo mismo es la misma cadena. Cuenta lo que se conservó y lo que cambió.</summary>
        public static void Kept(Dictionary<string, string> before, Dictionary<string, string> now, string what, ref int kept, ref int changed)
        {
            foreach (KeyValuePair<string, string> kv in now)
            {
                string previous;
                if (before == null || !before.TryGetValue(kv.Key, out previous)) continue;
                if (previous != kv.Value)
                {
                    changed++;
                    continue;
                }

                Assert.AreSame(previous, kv.Value, what + kv.Key + ": dice lo mismo y es otra cadena");
                if (!ReferenceEquals(string.IsInterned(previous), previous)) kept++; // Compuesto y conservado, no un literal.
            }
        }

        private static void Walk(Dictionary<string, string> texts, string path, object o, int depth, int max)
        {
            if (o == null || depth > max) return;
            string s = o as string;
            if (s != null)
            {
                texts[path] = s;
                return;
            }

            Type t = o.GetType();
            if (t.IsValueType) return;
            IEnumerable e = o as IEnumerable;
            if (e != null)
            {
                int i = 0;
                foreach (object x in e) Walk(texts, path + "[" + i++ + "]", x, depth + 1, max);
                return;
            }

            foreach (PropertyInfo p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (p.GetIndexParameters().Length > 0) continue;
                Type pt = p.PropertyType;
                if (pt == typeof(string) || typeof(IEnumerable).IsAssignableFrom(pt) || (pt.IsClass && pt.Namespace == "Retaguardia.Presentation")) Walk(texts, path + "." + p.Name, p.GetValue(o), depth + 1, max);
            }
        }
    }
}
