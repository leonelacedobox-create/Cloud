using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using NUnit.Framework;
using Retaguardia.Combat.Ammunition;
using Retaguardia.Combat.Endurance;
using Retaguardia.Combat.Evacuation;
using Retaguardia.Combat.Fatigue;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Morale;
using Retaguardia.Combat.Operations;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Recovery;
using Retaguardia.Combat.Strategic;
using Retaguardia.Combat.Threat;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Personnel;
using Retaguardia.Industry.Power;
using Retaguardia.Industry.Recycling;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;

namespace Retaguardia.Tests
{
    /// <summary>0.0.96: compositor de textos de estado sin asignaciones mientras el texto no cambia.</summary>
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
        public void ANumberWithoutFormatIsWrittenAsItsConcatenationWritesIt()
        {
            // 0.0.96: los partes de la red de tránsito escriben minutos redondeados con el número sin formato, como
            // «"…" + Math.Round(x)». Lo mismo en cualquier cultura, con ceros negativos, no números e infinitos.
            var t = new TextComposer(8);
            double[] values =
            {
                0, -0.0, Math.Round(-0.3), 1, 12, 90, 1234567, 0.1, 1.0 / 3, -2.5, 1e14, 1e15, 1e16, 123456789012345678, 1e-7,
                double.Epsilon, double.MaxValue, double.MinValue, double.NaN, double.PositiveInfinity, double.NegativeInfinity,
            };
            System.Globalization.CultureInfo before = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                foreach (string culture in new[] { "", "es-ES", "de-CH", "ar-SA", "fa-IR" })
                {
                    System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo(culture);
                    foreach (double v in values) Assert.AreEqual("X=" + v, t.Begin().Add("X=").Add(v).ToString(), culture + " " + v.ToString("R", CultureInfo.InvariantCulture));
                    for (double v = -40; v < 400; v += 0.37) Assert.AreEqual("DETENIDO " + Math.Round(v) + " MIN", t.Begin().Add("DETENIDO ").Add(Math.Round(v)).Add(" MIN").ToString(), culture);
                }
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentCulture = before;
            }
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

        /// <summary>
        /// 0.0.96: las líneas de un diario que crece por la cabeza. Cada entrada conserva la línea que se compuso para ella aunque
        /// entren otras por delante, el diario llegue a su tope, se muestren solo las primeras o dos entradas digan lo mismo a la
        /// misma hora; solo se componen las que no se mostraban (una copia del texto en otra cadena es otra entrada), lo
        /// olvidado se vuelve a componer y recomponer sin entradas nuevas no asigna.
        /// </summary>
        [Test]
        public void AJournalComposesEachLineOnceAndKeepsItWhileItsEntryStays()
        {
            var random = new Random(61);
            string[] pool = { "ENLACE", "PARTE", "VETO" }; // literales: la misma cadena en entradas distintas
            var entries = new List<KeyValuePair<long, string>>();
            var previous = new List<KeyValuePair<KeyValuePair<long, string>, string>>();
            var lines = new TextLines();
            var shown = new List<string> { "SOBRA" };
            int composed = 0, kept = 0, still = 0, duplicated = 0, forgotten = 0, twins = 0;
            long minute = 0;
            string Compose(long m, string x)
            {
                composed++;
                return m.ToString(CultureInfo.InvariantCulture) + " · " + x;
            }

            for (int round = 0; round < 600; round++)
            {
                if (round % 97 == 96) entries.Clear(); // otra partida
                int k = round % 5 == 0 ? 0 : random.Next(0, 4);
                for (int i = 0; i < k; i++)
                {
                    minute += random.Next(0, 2);
                    int kind = random.Next(8);
                    string x = kind < 2 ? pool[random.Next(pool.Length)] : kind == 2 ? new string(pool[random.Next(pool.Length)].ToCharArray()) : "ENTRADA " + round + "." + i;
                    entries.Insert(0, new KeyValuePair<long, string>(minute, x));
                }

                while (entries.Count > 12) entries.RemoveAt(entries.Count - 1);
                if (round % 150 == 149)
                {
                    lines.Clear();
                    previous.Clear();
                    forgotten++;
                }

                int limit = round % 60 < 30 ? 12 : 5, n = Math.Min(limit, entries.Count), before = composed;
                long bytes = GC.GetAllocatedBytesForCurrentThread();
                lines.Begin();
                for (int i = 0; i < n; i++)
                {
                    if (lines.Keep(entries[i].Key, entries[i].Value)) kept++;
                    else lines.Add(entries[i].Key, entries[i].Value, Compose(entries[i].Key, entries[i].Value));
                }

                lines.End(shown);
                bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;

                Assert.AreEqual(n, shown.Count, "Ronda " + round);
                int expected = 0;
                for (int i = 0; i < n; i++)
                {
                    Assert.AreEqual(entries[i].Key.ToString(CultureInfo.InvariantCulture) + " · " + entries[i].Value, shown[i], "Ronda " + round + ", línea " + i);
                    int j = previous.FindIndex(p => p.Key.Key == entries[i].Key && ReferenceEquals(p.Key.Value, entries[i].Value));
                    if (j < 0)
                    {
                        expected++;
                        if (previous.Exists(p => p.Key.Key == entries[i].Key && p.Key.Value == entries[i].Value)) twins++;
                    }
                    else Assert.AreSame(previous[j].Value, shown[i], "Ronda " + round + ", línea " + i + ": la entrada conserva su línea.");
                    for (int d = 0; d < i; d++) if (entries[d].Key == entries[i].Key && ReferenceEquals(entries[d].Value, entries[i].Value)) duplicated++;
                }

                Assert.AreEqual(expected, composed - before, "Ronda " + round + ": solo se componen las que no se mostraban.");
                if (composed == before && round > 20)
                {
                    Assert.AreEqual(0, bytes, "Ronda " + round + ": sin entradas nuevas no asigna.");
                    still++;
                }

                previous.Clear();
                for (int i = 0; i < n; i++) previous.Add(new KeyValuePair<KeyValuePair<long, string>, string>(entries[i], shown[i]));
            }

            Assert.Greater(kept, 3000);
            Assert.Greater(still, 100);
            Assert.Greater(duplicated, 5, "Hay entradas que dicen lo mismo a la misma hora.");
            Assert.Greater(twins, 5, "Y copias de un texto que se mostraba, a su misma hora.");
            Assert.AreEqual(4, forgotten);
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
                Assert.AreEqual(NumberFormatter.FormatDuration(v), NumberFormatter.AddDuration(t.Begin(), v).ToString(), "Duración " + at);
            }

            // Duraciones en segundos, minutos y horas, hasta el tope de 99 h 59 min 59 s y un poco más.
            var durations = new List<double> { 59, 59.999, 60, 3599, 3599.5, 3600, 3660, 359998.9, 359999, 359999.5, 360000, -1, -0.5 };
            for (double v = 0; v < 362000; v += 7.31) durations.Add(v);
            foreach (double v in durations)
            {
                Assert.AreEqual(NumberFormatter.FormatDuration(v), NumberFormatter.AddDuration(t.Begin(), v).ToString(), "Duración " + v.ToString("R", CultureInfo.InvariantCulture));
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
        public void AListOfAmountsDescribesAsTheBundleItWouldMake()
        {
            // 0.0.96: lo que falta de un plan se escribe sin crear el lote: artículos repetidos, ceros delante y detrás, en
            // cualquier orden, y listas vacías o solo con ceros.
            var t = new TextComposer(2);
            using (GameManager game = GameComposition.CreateGame(TestGames.Config()))
            {
                ItemCatalog catalog = game.Context.Services.Get<EconomyState>().Catalog;
                IReadOnlyList<ItemId> order = catalog.DisplayOrder;
                double[] amounts = { 0, 1e-9, 0.1, 0.2, 0.5, 1, 2.25, 9.999, 10, 99.5, 999.995, 1000, 1500, 123456.789, 1e21, double.MaxValue };
                var lists = new List<List<ItemAmount>> { new List<ItemAmount>(), new List<ItemAmount> { new ItemAmount(order[0], 0) } };
                for (int i = 0; i < order.Count; i++)
                {
                    int n = order.Count;
                    ItemId a = order[i], b = order[(i * 7 + 3) % n], c = order[(i * 13 + 5) % n];
                    double x = amounts[i % amounts.Length], y = amounts[(i + 5) % amounts.Length], z = amounts[(i + 11) % amounts.Length];
                    lists.Add(new List<ItemAmount> { new ItemAmount(a, x) });
                    lists.Add(new List<ItemAmount> { new ItemAmount(c, z), new ItemAmount(a, x), new ItemAmount(b, y) });
                    lists.Add(new List<ItemAmount> { new ItemAmount(a, 0), new ItemAmount(b, y), new ItemAmount(a, x), new ItemAmount(b, 0), new ItemAmount(a, z), new ItemAmount(c, 0) });
                    lists.Add(new List<ItemAmount> { new ItemAmount(b, 0.1), new ItemAmount(b, 0.2), new ItemAmount(b, x), new ItemAmount(a, 0), new ItemAmount(a, 0) });
                }

                int merged = 0, dropped = 0, none = 0;
                foreach (List<ItemAmount> list in lists)
                {
                    var bundle = new ItemBundle(list);
                    if (bundle.Count < list.Count) merged++;
                    if (list.Exists(e => e.Amount == 0)) dropped++;
                    if (bundle.IsEmpty) none++;
                    foreach (NotationStyle style in new[] { NotationStyle.SiPrefix, NotationStyle.Scientific, NotationStyle.Full })
                    {
                        Assert.AreEqual(bundle.Describe(catalog, style), ItemBundle.AddDescribe(t.Begin(), catalog, list, style).ToString(), style + " " + list.Count);
                    }

                    Assert.AreEqual("SIN MEDIOS PARA " + bundle.Describe(catalog), ItemBundle.AddDescribe(t.Begin().Add("SIN MEDIOS PARA "), catalog, list).ToString());
                }

                Assert.Greater(merged, 100, "Artículos repetidos que se suman.");
                Assert.Greater(dropped, 100, "Ceros que no cuentan.");
                Assert.Greater(none, 1, "Listas que no dicen nada.");
                Assert.Throws<ArgumentNullException>(() => ItemBundle.AddDescribe(t.Begin(), catalog, null));
            }
        }

        [Test]
        public void TheHoursOfTheFactoryFuelAndPlantsReadExactlyAsTheirStrings()
        {
            // Las horas que el plano, el combustible y las plantas componen sin crear cadenas (0.0.96), en los bordes de cada formato.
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
            // Trozos, recortes y lo que el tablero compone con las piezas de la flota y de los lotes (0.0.96).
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

            // Lo último compuesto buscado en lo anterior, como IndexOf ordinal sobre la cadena de antes (0.0.96).
            string[] lists = { string.Empty, "PRS-1 (LAT)", "MAN (LAT), MAN (PÓL)", "XPRS-1 (LAT), MUE (C9)", "A, A", "aAá, ÁA" };
            string[] parts = { "PRS-1 (LAT)", "MAN (LAT)", "MAN (LA", "LAT)", "A", "a", "á", "Á", ", ", "(C9)" };
            foreach (string list in lists)
            {
                foreach (string part in parts)
                {
                    t.Begin().Add("ABASTECE A: ").Add(list);
                    int mark = t.Length;
                    t.Add(part);
                    int expected = list.IndexOf(part, StringComparison.Ordinal);
                    Assert.AreEqual(expected < 0 ? -1 : 12 + expected, t.IndexOf(12, mark, mark), "«" + part + "» en «" + list + "»");
                    Assert.AreEqual(("ABASTECE A: " + list).IndexOf(part, StringComparison.Ordinal), t.IndexOf(0, mark, mark), "desde el principio: «" + part + "» en «" + list + "»");
                }
            }

            t.Begin().Add("abcabc");
            Assert.AreEqual(3, t.IndexOf(1, 6, 3), "Lo buscado puede estar dentro del tramo.");
            Assert.AreEqual(-1, t.IndexOf(1, 5, 3), "Sin entrar entero en el tramo no está.");
            Assert.AreEqual(2, t.IndexOf(2, 2, 6), "Lo vacío está al principio del tramo, como en IndexOf.");
            Assert.AreEqual("end", Assert.Throws<ArgumentOutOfRangeException>(() => t.IndexOf(0, 7, 3)).ParamName);
            Assert.AreEqual("from", Assert.Throws<ArgumentOutOfRangeException>(() => t.IndexOf(0, 3, 7)).ParamName);
            Assert.AreEqual("from", Assert.Throws<ArgumentOutOfRangeException>(() => t.IndexOf(0, 3, -1)).ParamName);
            Assert.AreEqual("start", Assert.Throws<ArgumentOutOfRangeException>(() => t.IndexOf(4, 3, 3)).ParamName);
            Assert.AreEqual("start", Assert.Throws<ArgumentOutOfRangeException>(() => t.IndexOf(-1, 3, 3)).ParamName);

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

        [Test]
        public void PrintedFiguresChangeExactlyWhenTheirTextChanges()
        {
            // Por qué hace falta: los formatos no redondean igual en los puntos medios. Una firma con Math.Round y un texto con
            // "0.0" o "0" se desfasaban (antes de la 0.0.96, en el combustible, el taller, las plantas y el diagnóstico).
            Assert.AreEqual("0.3", 0.25.ToString("0.0", CultureInfo.InvariantCulture));
            Assert.AreEqual("0.2", 0.25.ToString("F1", CultureInfo.InvariantCulture));
            Assert.AreEqual(2, Math.Round(0.25 * 10));
            Assert.AreEqual("245", 244.5.ToString("0", CultureInfo.InvariantCulture));
            Assert.AreEqual(244, Math.Round(244.5));
            Assert.AreEqual("13", 12.499999999999998.ToString("0", CultureInfo.InvariantCulture), "El personalizado redondea antes a 15 cifras.");

            var values = new List<double> { 0, -0.0, -0.4, -0.5, double.NaN, double.PositiveInfinity, double.NegativeInfinity, double.MaxValue, 1e15, 1e20, 123456789012345678 };
            for (int k = -40; k <= 2400; k++)
            {
                foreach (double v in new[] { k + 0.5, k / 8.0, k / 20.0, k / 40.0, k / 3.0, k * 0.1, k * 0.15, k * 4.999, k * 12.345, k * 1000.5, k * 99999.5 })
                {
                    values.Add(v);
                    values.Add(Math.BitDecrement(v));
                    values.Add(Math.BitIncrement(v));
                }
            }

            var random = new Random(24);
            for (int i = 0; i < 20000; i++) values.Add(Math.Pow(10, random.NextDouble() * 12 - 3) * (random.Next(4) == 0 ? -1 : 1));
            foreach (string format in new[] { "0", "0.0", "F0", "F1", "F2", "#,0" })
            {
                var byText = new Dictionary<string, double>();
                var byFigure = new Dictionary<double, string>();
                foreach (double v in values)
                {
                    string text = v.ToString(format, CultureInfo.InvariantCulture);
                    double figure = TextComposer.Printed(v, format);
                    if (byText.TryGetValue(text, out double seen)) Assert.AreEqual(seen, figure, format + ": «" + text + "» con dos cifras");
                    else byText[text] = figure;
                    if (byFigure.TryGetValue(figure, out string said)) Assert.AreEqual(said, text, format + ": " + figure.ToString("R", CultureInfo.InvariantCulture) + " con dos textos");
                    else byFigure[figure] = text;
                }
            }

            // Lo que escribe el formateador con prefijos: si la cifra es la misma, el texto también. Por debajo de la notación
            // científica, además, el mismo texto da la misma cifra (la firma no recompone de más).
            var formatted = new Dictionary<double, string>();
            var figures = new Dictionary<string, double>();
            foreach (double v in values)
            {
                string text = NumberFormatter.Format(v);
                Assert.AreEqual(text, NumberFormatter.AddFormat(new TextComposer().Begin(), v).ToString(), "formato de " + v.ToString("R", CultureInfo.InvariantCulture));
                double figure = NumberFormatter.Printed(v);
                if (formatted.TryGetValue(figure, out string said)) Assert.AreEqual(said, text, "prefijos: " + figure.ToString("R", CultureInfo.InvariantCulture) + " con dos textos");
                else formatted[figure] = text;
                if (double.IsNaN(v) || double.IsInfinity(v) || Math.Abs(v) >= 1e18) continue;
                if (figures.TryGetValue(text, out double seen)) Assert.AreEqual(seen, figure, "prefijos: «" + text + "» con dos cifras");
                else figures[text] = figure;
            }

            Assert.Greater(figures.Count, 15000, "Textos distintos del formateador (16.828 al escribir la prueba).");
        }

        [Test]
        public void TheFrontFiguresReadExactlyAsTheirStrings()
        {
            // Las cifras que el frente compone sin crear cadenas (0.0.96), en los bordes de cada redondeo y formato.
            var t = new TextComposer(2);
            double[] values =
            {
                double.NaN, double.NegativeInfinity, -1e9, -1234.5, -60, -1.5, -0.5, -0.0049, -0.0, 0, 1e-9, 0.0049, 0.005, 0.0083, 0.0167, 0.125, 0.4999, 0.5,
                0.995, 0.999, 1, 1.0001, 1.5, 1.95, 2.5, 9.95, 9.999, 10, 59.5, 60, 99.5, 119, 119.4, 120, 599, 600, 999.5, 1000, 1499.95, 1999.5, 12345.5, 1e6, 1e15,
                double.MaxValue, double.PositiveInfinity,
            };
            var swept = new List<double>(values);
            for (double v = -2; v < 130; v += 0.0617) swept.Add(v);
            for (double v = 0; v < 1.2; v += 0.00137) swept.Add(v);
            foreach (double v in swept)
            {
                string at = " " + v.ToString("R", CultureInfo.InvariantCulture);
                Assert.AreEqual(GarrisonState.Minutes(v), GarrisonState.AddMinutes(t.Begin(), v).ToString(), "minutos" + at);
                Assert.AreEqual(FatigueState.Points(v), FatigueState.AddPoints(t.Begin(), v).ToString(), "fatiga" + at);
                Assert.AreEqual(FatigueState.Hours(v), FatigueState.AddHours(t.Begin(), v).ToString(), "horas de fatiga" + at);
                Assert.AreEqual(SectorIntegrityState.Percent(v), SectorIntegrityState.AddPercent(t.Begin(), v).ToString(), "porcentaje de integridad" + at);
                Assert.AreEqual(SectorIntegrityState.Points(v), SectorIntegrityState.AddPoints(t.Begin(), v).ToString(), "control" + at);
                Assert.AreEqual(SectorIntegrityState.IndexPercent(v), SectorIntegrityState.AddIndexPercent(t.Begin(), v).ToString(), "índice" + at);
                Assert.AreEqual(MoraleState.Points(v), MoraleState.AddPoints(t.Begin(), v).ToString(), "moral" + at);
                Assert.AreEqual(PerimeterState.Percent(v), PerimeterState.AddPercent(t.Begin(), v).ToString(), "porcentaje del perímetro" + at);
                Assert.AreEqual(RecoveryState.Count(v), RecoveryState.AddCount(t.Begin(), v).ToString(), "infectados" + at);
                Assert.AreEqual(StrategicState.Percent(v), StrategicState.AddPercent(t.Begin(), v).ToString(), "bonificación" + at);
                Assert.AreEqual(StrategicState.Amount(v), StrategicState.AddAmount(t.Begin(), v).ToString(), "producción" + at);
                Assert.AreEqual(StrategicState.Hours(v), StrategicState.AddHours(t.Begin(), v).ToString(), "horas sostenido" + at);
                Assert.AreEqual(EvacuationState.Kg(v), EvacuationState.AddKg(t.Begin(), v).ToString(), "carga" + at);
                Assert.AreEqual(EvacuationState.Count(v), EvacuationState.AddCount(t.Begin(), v).ToString(), "cajas" + at);
                Assert.AreEqual(AmmunitionState.Num(v), AmmunitionState.AddNum(t.Begin(), v).ToString(), "disparos" + at);
                Assert.AreEqual(EnduranceState.Duration(v), EnduranceState.AddDuration(t.Begin(), v).ToString(), "duración" + at);
                Assert.AreEqual(EnduranceState.ForecastText(v), EnduranceState.AddForecastText(t.Begin(), v).ToString(), "previsión" + at);
                Assert.AreEqual(EnduranceState.Rounds(v), EnduranceState.AddRounds(t.Begin(), v).ToString(), "disparos o sin límite" + at);
                Assert.AreEqual(OrderFortificationCommand.Hours(v), OrderFortificationCommand.AddHours(t.Begin(), v).ToString(), "obra" + at);
                Assert.AreEqual(PerimeterModel.Thousands(v), PerimeterModel.AddThousands(t.Begin(), v).ToString(), "millares" + at);
            }

            long[] minutes = { long.MinValue + 1, -1441, -61, -1, 0, 1, 59, 60, 61, 119, 120, 1439, 1440, 1441, 2879, 2880, 2881, 4319, 9999, 100000, 1L << 40, long.MaxValue };
            var counts = new List<long>(minutes);
            for (long m = 0; m < 6000; m += 7) counts.Add(m);
            foreach (long m in counts)
            {
                Assert.AreEqual(PerimeterModel.Ago(m), PerimeterModel.AddAgo(t.Begin(), m).ToString(), "hace " + m);
                Assert.AreEqual(ThreatState.Clock(m), ThreatState.AddClock(t.Begin(), m).ToString(), "hora " + m);
                Assert.AreEqual(ThreatState.When(m), ThreatState.AddWhen(t.Begin(), m).ToString(), "cuándo " + m);
                Assert.AreEqual(FrontOperationsState.Count(m), FrontOperationsState.AddCount(t.Begin(), m).ToString(), "cuenta " + m);
                Assert.AreEqual("N=" + m, t.Begin().Add("N=").Add(m).ToString(), "entero largo " + m);
                Assert.AreEqual(m.ToString("00", CultureInfo.InvariantCulture), t.Begin().Add(m, "00").ToString(), "entero largo con formato " + m);
                Assert.AreEqual(m.ToString("#,0", CultureInfo.InvariantCulture), t.Begin().Add(m, "#,0").ToString(), "entero largo con millares " + m);
            }

            foreach (int n in new[] { int.MinValue, -2, -1, 0, 1, 2, 3, 99, int.MaxValue })
            {
                Assert.AreEqual(UrgentResupply.PalletsText(n), UrgentResupply.AddPalletsText(t.Begin(), n).ToString(), "palés " + n);
            }

            Assert.AreEqual("1.234.567", t.Begin().Add("1,234,567").Replace(0, ',', '.').ToString());
            Assert.AreEqual("A,B.C.D", t.Begin().Add("A,B").Add(",C,D").Replace(3, ',', '.').ToString(), "Solo desde la posición dada.");
            Assert.AreEqual("A,B", t.Begin().Add("A,B").Replace(3, ',', '.').ToString(), "Desde el final, nada.");
            Assert.Throws<ArgumentOutOfRangeException>(() => t.Begin().Add("AB").Replace(3, ',', '.'));
            Assert.Throws<ArgumentOutOfRangeException>(() => t.Begin().Add("AB").Replace(-1, ',', '.'));
            foreach (SectorPosture posture in (SectorPosture[])Enum.GetValues(typeof(SectorPosture)))
            {
                Assert.AreEqual(SetSectorPostureCommand.Effects(posture), SetSectorPostureCommand.AddEffects(t.Begin(), posture).ToString(), posture.ToString());
            }
        }

        [Test]
        public void TheRearFiguresReadExactlyAsTheirStrings()
        {
            // Las cifras que componen el personal y la moral al recomponer (0.0.96), en los bordes de cada redondeo.
            var t = new TextComposer(2);
            var swept = new List<double>
            {
                double.NaN, double.NegativeInfinity, -1e9, -12.25, -1.5, -0.55, -0.5, -0.45, -0.05, -0.0, 0, 1e-12, 0.04, 0.05, 0.0499999, 0.95, 0.9500001, 0.96, 1, 1.04,
                1.0499, 1.05, 1.25, 2.45, 2.5, 9.95, 10.05, 98.95, 98.99, 99, 100.5, 1e6, 1e15, double.MaxValue, double.PositiveInfinity,
            };
            for (double v = -3; v < 120; v += 0.0337) swept.Add(v);
            for (double v = 0.9; v < 1.1; v += 0.0007) swept.Add(v);
            foreach (double v in swept)
            {
                string at = " " + v.ToString("R", CultureInfo.InvariantCulture);
                Assert.AreEqual(RearPersonnelState.Amount(v), RearPersonnelState.AddAmount(t.Begin(), v).ToString(), "raciones" + at);
                Assert.AreEqual(RearPersonnelState.Days(v), RearPersonnelState.AddDays(t.Begin(), v).ToString(), "días" + at);
                Assert.AreEqual(MoraleState.Signed(v), MoraleState.AddSigned(t.Begin(), v).ToString(), "con signo" + at);
            }

            var minutes = new List<long> { long.MinValue + 1, -1441, -1, 0, 1, 59, 60, 61, 599, 600, 1439, 1440, 1441, 14399, 14400, 1L << 40, long.MaxValue };
            for (long m = 0; m < 9000; m += 11) minutes.Add(m);
            foreach (long m in minutes) Assert.AreEqual(RearPersonnelState.When(m), RearPersonnelState.AddWhen(t.Begin(), m).ToString(), "cuándo " + m);
            for (int m = 0; m < 1440; m++) Assert.AreEqual(RearPersonnelState.Clock(m), RearPersonnelState.AddClock(t.Begin(), m).ToString(), "hora " + m);

            using (GameManager game = GameComposition.CreateGame(TestGames.Config()))
            {
                foreach (TradeRoster r in game.Context.Services.Get<RearPersonnelState>().Rosters)
                {
                    foreach (int n in new[] { 0, 1, 2, 12 })
                        Assert.AreEqual(RearPersonnelState.HeadsText(r.Definition, n), RearPersonnelState.AddHeadsText(t.Begin(), r.Definition, n).ToString(), r.Definition.Name + " " + n);
                }
            }

            // Los factores salen igual y en el mismo orden, también con pesos iguales y más de los que caben.
            var a = new List<MoraleFactor>();
            var b = new List<MoraleFactor>();
            Assert.AreEqual(MoraleState.FactorsText(a), MoraleState.AddFactorsText(t.Begin(), b).ToString(), "sin factores");
            Assert.AreEqual(MoraleState.FactorsText(null), MoraleState.AddFactorsText(t.Begin(), null).ToString(), "sin lista");
            double[] points = { -8, 12, 0.4, -15, 8, -0.6, 3, -3, 25.5, -25.5 };
            for (int i = 0; i < points.Length; i++)
            {
                for (int max = 1; max <= 5; max++)
                {
                    a.Clear();
                    b.Clear();
                    for (int k = 0; k <= i; k++)
                    {
                        a.Add(new MoraleFactor("F" + k, points[k]));
                        b.Add(new MoraleFactor("F" + k, points[k]));
                    }

                    Assert.AreEqual(MoraleState.FactorsText(a, max), MoraleState.AddFactorsText(t.Begin(), b, max).ToString(), (i + 1) + " factores, " + max + " como mucho");
                }
            }
        }

        [Test]
        public void TheSalvageFiguresReadExactlyAsTheirStrings()
        {
            // Las cifras que compone el salvamento al recomponer (0.0.96), en los bordes de cada redondeo, y las cantidades
            // de cada artículo del catálogo, con la unidad en singular y en plural.
            var t = new TextComposer(2);
            var swept = new List<double>
            {
                double.NaN, double.NegativeInfinity, -1e9, -0.5, -0.05, -0.0, 0, 1e-12, 0.04, 0.05, 0.45, 0.5, 0.55, 0.95, 0.999, 1, 1.04, 1.05, 1.5, 2.5,
                9.95, 59.5, 60, 60.5, 999.4, 999.5, 999.9999, 1000, 1049.99, 1050, 1250, 1e6, 1e15, double.MaxValue, double.PositiveInfinity,
            };
            for (double v = -3; v < 1500; v += 0.731) swept.Add(v);
            for (double v = 995; v < 1005; v += 0.0173) swept.Add(v);
            foreach (double v in swept)
            {
                string at = " " + v.ToString("R", CultureInfo.InvariantCulture);
                Assert.AreEqual(FleetSystem.Tonnes(v), FleetSystem.AddTonnes(t.Begin(), v).ToString(), "toneladas" + at);
                Assert.AreEqual(Logistics.Routes.RouteNetworkSystem.Km(v), Logistics.Routes.RouteNetworkSystem.AddKm(t.Begin(), v).ToString(), "km" + at);
                Assert.AreEqual(Logistics.Routes.RouteNetworkSystem.Percent(v / 100), Logistics.Routes.RouteNetworkSystem.AddPercent(t.Begin(), v / 100).ToString(), "riesgo" + at);
                if (!double.IsNaN(v) && Math.Abs(v) < 1e12)
                    Assert.AreEqual(Logistics.Routes.RouteNetworkSystem.Hours(v), Logistics.Routes.RouteNetworkSystem.AddHours(t.Begin(), v).ToString(), "horas" + at);
            }

            for (double m = 0; m < 3000; m += 0.25)
                Assert.AreEqual(Logistics.Routes.RouteNetworkSystem.Hours(m), Logistics.Routes.RouteNetworkSystem.AddHours(t.Begin(), m).ToString(), "horas " + m);

            using (GameManager game = GameComposition.CreateGame(TestGames.Config()))
            {
                GameCatalog catalog = game.Context.Services.Get<GameCatalog>();
                foreach (Data.Definitions.RouteDefinition d in catalog.Routes)
                    Assert.AreEqual(Logistics.Routes.RouteNetworkSystem.Label(d), Logistics.Routes.RouteNetworkSystem.AddLabel(t.Begin(), d).ToString(), d.Id);
                int units = 0;
                foreach (ItemId item in catalog.Items.DisplayOrder)
                {
                    foreach (double n in new[] { -1, 0, 0.4, 0.5, 0.6, 0.9999999999, 1, 1.0000000001, 1.4999, 1.5, 2, 2.5, 12, 1e6 })
                        Assert.AreEqual(ConvoyPlanner.AmountText(catalog, item, n), ConvoyPlanner.AddAmountText(t.Begin(), catalog, item, n).ToString(), catalog.Items.KeyOf(item) + " " + n);
                    if (ConvoyPlanner.AmountText(catalog, item, 1) != ConvoyPlanner.AmountText(catalog, item, 2).Replace("2 ", "1 ")) units++;
                }

                Assert.Greater(units, 0, "Algún artículo cambia su unidad en singular.");
            }

            // Una unidad que es el principio del nombre sin el espacio («PAL» ante «PALÉS 7.62MM») no se cambia al singular.
            var src = new Data.Catalog.InMemoryCatalogSource(new Data.Catalog.DirectoryCatalogSource(Data.Catalog.CatalogLocator.FindDirectory()));
            string cargo = src.Get(Data.Catalog.CatalogDocuments.Cargo);
            Assert.IsTrue(cargo.Contains("\"unit\": \"PALÉS\""));
            src.Set(Data.Catalog.CatalogDocuments.Cargo, cargo.Replace("\"unit\": \"PALÉS\"", "\"unit\": \"PAL\""));
            GameCatalog short_ = GameCatalog.Load(src);
            int prefixed = 0;
            foreach (ItemId item in short_.Items.DisplayOrder)
            {
                foreach (double n in new[] { 1, 1.4, 2 })
                {
                    string expected = ConvoyPlanner.AmountText(short_, item, n);
                    Assert.AreEqual(expected, ConvoyPlanner.AddAmountText(t.Begin(), short_, item, n).ToString(), short_.Items.KeyOf(item) + " " + n);
                    if (n == 1 && expected.StartsWith("1 PALÉS ", StringComparison.Ordinal)) prefixed++;
                }
            }

            Assert.Greater(prefixed, 0, "Algún palé lleva la unidad corta delante del nombre.");
        }

        [Test]
        public void TheConvoyFiguresReadExactlyAsTheirStrings()
        {
            // Las cifras y los textos que compone el panel de convoyes al recomponer (0.0.96): litros, cuentas y horas en los
            // bordes de cada redondeo, la política de escolta, el itinerario y su riesgo entre cada par de nodos (con rutas
            // cerradas y con los tres criterios) y el motivo por el que no cabe un manifiesto.
            var t = new TextComposer(2);
            var swept = new List<double>
            {
                double.NaN, double.NegativeInfinity, -1e9, -0.5, -0.05, -0.0, 0, 1e-12, 0.04, 0.45, 0.5, 0.55, 0.999, 1, 1.5, 2.5, 59.5, 60, 60.000000000001, 60.0000001, 60.5,
                119.999999999, 120, 999.5, 1e6, 1e15, double.MaxValue, double.PositiveInfinity,
            };
            for (double v = -3; v < 1500; v += 0.731) swept.Add(v);
            foreach (double v in swept)
            {
                string at = " " + v.ToString("R", CultureInfo.InvariantCulture);
                Assert.AreEqual(FleetSystem.L(v), FleetSystem.AddL(t.Begin(), v).ToString(), "litros" + at);
                Assert.AreEqual(ConvoySystem.Count(v), ConvoySystem.AddCount(t.Begin(), v).ToString(), "cuenta" + at);
                if (!double.IsNaN(v) && Math.Abs(v) < 1e12) Assert.AreEqual(FleetSystem.Hours(v), FleetSystem.AddHours(t.Begin(), v).ToString(), "horas" + at);
            }

            for (double m = 0; m < 3000; m += 0.25) Assert.AreEqual(FleetSystem.Hours(m), FleetSystem.AddHours(t.Begin(), m).ToString(), "horas " + m);
            foreach (EscortPolicy policy in new[] { EscortPolicy.Never, EscortPolicy.HighRisk, EscortPolicy.Always, (EscortPolicy)7 })
            {
                for (int escorts = -1; escorts <= 4; escorts++)
                    Assert.AreEqual(ConvoySystem.PolicyText(policy, escorts), ConvoySystem.AddPolicyText(t.Begin(), policy, escorts).ToString(), policy + " " + escorts);
            }

            using (GameManager game = GameComposition.CreateGame(TestGames.Config()))
            {
                game.Start();
                game.Context.Services.Get<UnlockState>().GrantSilently(RouteNetworkState.Unlock);
                game.Step(60L * game.Config.TicksPerSecond);
                GameCatalog catalog = game.Context.Services.Get<GameCatalog>();
                RouteNetworkState network = game.Context.Services.Get<RouteNetworkState>();
                int reachable = 0, cut = 0;
                void Sweep(string what)
                {
                    foreach (double speed in new[] { 12.5, 40, RouteNetworkSystem.ReferenceSpeed(network) })
                    {
                        foreach (RouteNodeDefinition from in catalog.RouteNodes)
                        {
                            foreach (RouteNodeDefinition to in catalog.RouteNodes)
                            {
                                RoutePlan plan = RoutePlanner.Plan(network, from, to, speed);
                                string pair = what + " " + from.Id + " › " + to.Id + " a " + speed;
                                Assert.AreEqual(plan.Path, plan.AddPath(t.Begin()).ToString(), pair);
                                Assert.AreEqual(plan.Reachable ? ConvoyHazards.PathRisk(network, plan.Legs) : 0, ConvoyHazards.PlannedRisk(network, from, to, speed), pair);
                                if (plan.Reachable) reachable++;
                                else cut++;
                            }
                        }
                    }
                }

                foreach (RouteCriterion criterion in new[] { RouteCriterion.Fastest, RouteCriterion.Balanced, RouteCriterion.Safest })
                {
                    game.Enqueue(new SetRouteCriterionCommand(criterion));
                    game.Step(1);
                    Assert.AreEqual(criterion, network.Criterion);
                    Sweep(criterion.ToString());
                }

                // Con la mitad de las rutas cerradas, algunos pares quedan sin ruta.
                for (int i = 0; i < catalog.Routes.Count; i += 2) game.Enqueue(new SetRouteClosedCommand(catalog.Routes[i].Id, true));
                game.Step(1);
                Sweep("CERRADAS");
                Assert.Greater(reachable, 0);
                Assert.Greater(cut, 0, "Algún par queda sin ruta.");

                // Motivos por los que no cabe un manifiesto, con la flota del parque lista.
                FleetState fleet = game.Context.Services.Get<FleetState>();
                Assert.IsTrue(fleet.Issued);
                var kinds = new HashSet<CargoShortfall>();
                var units = new List<FleetUnit>();
                foreach (ItemId item in catalog.Items.DisplayOrder)
                {
                    foreach (double n in new[] { 0.5, 1.5, 3, 40, 1e3, 1e4, 1e5, 1e6 })
                    {
                        foreach (ConvoyLoad[] cargo in new[]
                        {
                            new[] { new ConvoyLoad(item, n) },
                            new[] { new ConvoyLoad(catalog.Items.Require(ItemKeys.SpareParts), 3), new ConvoyLoad(item, n) },
                        })
                        {
                            LoadPlan plan = ConvoyPlanner.ComposeManifest(catalog, fleet, cargo, units);
                            if (plan == null) continue;
                            if (!plan.Fits) kinds.Add(plan.Shortfall);
                            Assert.AreEqual(ConvoyPlanner.ShortfallText(catalog, plan, cargo), ConvoyPlanner.AddShortfallText(t.Begin(), catalog, plan, cargo).ToString(),
                                catalog.Items.KeyOf(item) + " " + n);
                        }
                    }
                }

                CollectionAssert.IsSupersetOf(kinds, new[] { CargoShortfall.NotCargo, CargoShortfall.Fractional, CargoShortfall.Weight, CargoShortfall.Positions });
            }
        }

        /// <summary>
        /// 0.0.96: el texto de un grupo, la cifra redonda del perímetro y lo escrito en un <see cref="System.Text.StringBuilder"/>
        /// compuestos sin crear cadenas dicen lo mismo que sus cadenas: cada clase de infectado (y ninguna) con tamaños a los
        /// dos lados de la masa y de los que conserva el perímetro, cifras con medios y negativas, y búferes vacíos, nulos y de
        /// varios trozos.
        /// </summary>
        [Test]
        public void ThePerimeterGroupsFiguresAndBuildersReadExactlyAsTheirStrings()
        {
            using (GameManager game = GameComposition.CreateGame(TestGames.Config()))
            {
                GameCatalog catalog = game.Context.Services.Get<GameCatalog>();
                var t = new TextComposer(4);
                var kinds = new List<InfectedDefinition>(catalog.Infected) { null };
                foreach (InfectedDefinition kind in kinds)
                {
                    for (int size = -1; size <= 300; size++)
                        Assert.AreEqual(PerimeterSystem.GroupText(kind, size), PerimeterSystem.AddGroupText(t.Begin(), kind, size).ToString(), (kind != null ? kind.Id : "ninguna") + " " + size);
                }
            }

            var c = new TextComposer(4);
            foreach (double v in new[] { -2.5, -1.5, -0.5, -0.4, 0, 0.4, 0.5, 1.5, 2.5, 226.49, 226.5, 357.5, 5550, 1e6 + 0.5, 123456789.5 })
                Assert.AreEqual(PerimeterSystem.Number(v), PerimeterSystem.AddNumber(c.Begin(), v).ToString(), v.ToString("R", CultureInfo.InvariantCulture));

            var sb = new System.Text.StringBuilder();
            Assert.AreEqual("X", c.Begin().Add("X").Add(sb).ToString(), "vacío");
            Assert.AreEqual("X", c.Begin().Add("X").Add((System.Text.StringBuilder)null).ToString(), "nulo");
            for (int i = 0; i < 400; i++) sb.Append("AMT-").Append(i).Append("/HC; ");
            Assert.AreEqual("HC: " + sb, c.Begin().Add("HC: ").Add(sb).ToString(), "varios trozos");
            sb.Length = 5;
            Assert.AreEqual("HC: " + sb + ".", new TextComposer(2).Add("HC: ").Add(sb).Add('.').ToString(), "recortado");
        }

        [Test]
        public void TheFrontPhrasesReadExactlyAsTheirStrings()
        {
            // Las frases del frente compuestas sin crear cadenas (0.0.96) frente a sus versiones con cadena, minuto a minuto
            // mientras el frente combate, y con valores de fuera de la partida.
            using (GameManager game = GameComposition.CreateGame(TestGames.Config()))
            {
                game.Start();
                TestGames.NoUpkeep(game);
                var unlocks = game.Context.Services.Get<Retaguardia.Progression.Unlocks.UnlockState>();
                unlocks.GrantSilently(Retaguardia.Logistics.Routes.RouteNetworkState.Unlock);
                unlocks.GrantSilently(PerimeterState.Unlock);
                GameCatalog catalog = game.Context.Services.Get<GameCatalog>();
                PerimeterState perimeter = game.Context.Services.Get<PerimeterState>();
                SectorIntegrityState integrity = game.Context.Services.Get<SectorIntegrityState>();
                StrategicState strategic = game.Context.Services.Get<StrategicState>();
                EnduranceState endurance = game.Context.Services.Get<EnduranceState>();
                FrontOperationsState operations = game.Context.Services.Get<FrontOperationsState>();
                EvacuationState evacuation = game.Context.Services.Get<EvacuationState>();
                EconomyState economy = game.Context.Services.Get<EconomyState>();
                var t = new TextComposer(4);
                var lines = new List<ResupplyLine>();
                int squads = 0, factors = 0, delivered = 0, inbound = 0, plans = 0, missing = 0;
                for (int minute = 0; minute < 12 * 60; minute += 7)
                {
                    game.Step(7L * game.Config.TicksPerSecond);
                    if (integrity.Active) Assert.AreEqual(integrity.CountsText(), integrity.AddCountsText(t.Begin()).ToString(), "cuentas");
                    if (strategic.Active)
                    {
                        Assert.AreEqual(strategic.DeliveredText(), strategic.AddDeliveredText(t.Begin().Add("X")).ToString().Substring(1), "entregado");
                        if (strategic.DeliveredText().Length > 0) delivered++;
                        foreach (SectorHold h in strategic.Sectors)
                        {
                            foreach (double f in new[] { 0, 0.5, h.Factor, 1.25 }) Assert.AreEqual(strategic.OutputText(h, f), strategic.AddOutputText(t.Begin(), h, f).ToString(), "producción " + f);
                        }
                    }

                    foreach (FrontSector s in perimeter.Sectors)
                    {
                        SectorIntegrity si = integrity.Of(s);
                        if (si != null)
                        {
                            foreach (IntegrityFactorDefinition d in catalog.IntegrityFactors)
                            {
                                Assert.AreEqual(SectorIntegritySystem.FactorText(d, si), SectorIntegritySystem.AddFactorText(t.Begin(), d, si).ToString(), d.Id);
                                factors++;
                            }
                        }

                        foreach (Squad q in s.Squads)
                        {
                            Assert.AreEqual(AmmunitionState.LoadText(q), AmmunitionState.AddLoadText(t.Begin(), q).ToString(), "dotación " + q.Callsign);
                            Assert.AreEqual(AmmunitionState.DryText(q), AmmunitionState.AddDryText(t.Begin(), q).ToString(), "sin munición " + q.Callsign);
                            Assert.AreEqual(GarrisonPanel.AmmoText(q), GarrisonPanel.AddAmmoText(t.Begin(), q).ToString(), "munición " + q.Callsign);
                            squads++;
                        }

                        SectorEndurance e = endurance.Of(s);
                        if (e != null)
                        {
                            Assert.AreEqual(endurance.DetailText(e), endurance.AddDetailText(t.Begin(), e).ToString(), "detalle " + s.Callsign);
                            foreach (EnduranceLine l in e.Lines)
                            {
                                Assert.AreEqual(EnduranceState.InboundText(l), EnduranceState.AddInboundText(t.Begin(), l).ToString(), "en camino " + s.Callsign);
                                Assert.AreEqual(EnduranceState.CarrierText(l), EnduranceState.AddCarrierText(t.Begin(), l).ToString(), "portador " + s.Callsign);
                                if (l.InboundLots > 0) inbound++;
                            }
                        }

                        SectorOperations o = operations.Of(s);
                        if (o != null) Assert.AreEqual(operations.Breakdown(o), operations.AddBreakdown(t.Begin(), o).ToString(), "desglose " + s.Callsign);
                        List<ResupplyLine> plan = UrgentResupply.Plan(game.Context, s.Sector);
                        Assert.AreEqual(UrgentResupply.PlanText(catalog, plan), UrgentResupply.AddPlanText(t.Begin(), catalog, UrgentResupply.Plan(game.Context, s.Sector, lines)).ToString(), "plan " + s.Callsign);
                        Assert.AreEqual(plan.Count, lines.Count, "La lista dada se vacía y se llena con lo mismo.");
                        if (plan.Count > 0) plans++;
                        foreach (EvacuationPlanDefinition p in catalog.EvacuationPlans)
                        {
                            EvacuationForecast f = evacuation.Forecast(p, s);
                            Assert.AreEqual(EvacuationPanel.ForecastText(p, f), EvacuationPanel.AddForecastText(t.Begin(), p, f).ToString(), p.Id + " " + s.Callsign);
                        }

                        foreach (FieldPosition pos in s.Positions)
                        {
                            ItemBundle cost = pos.Definition.Cost;
                            Assert.AreEqual(OrderFortificationCommand.MissingText(economy, cost), OrderFortificationCommand.AddMissingText(t.Begin(), economy, cost).ToString(), pos.Definition.Id);
                            if (OrderFortificationCommand.MissingText(economy, cost).Length > 0) missing++;
                        }
                    }
                }

                foreach (FrontAssessment level in (FrontAssessment[])Enum.GetValues(typeof(FrontAssessment)))
                {
                    Assert.AreEqual(operations.AssessmentName(level), operations.AddAssessmentName(t.Begin(), level).ToString(), level.ToString());
                }

                foreach (FatigueLevelDefinition d in catalog.FatigueLevels) Assert.AreEqual(FatigueSystem.Effects(d), FatigueSystem.AddEffects(t.Begin(), d).ToString(), d.Id);
                foreach (CaliberDefinition c in catalog.Calibers)
                {
                    Assert.AreEqual(EnduranceState.CaliberText(c), EnduranceState.AddCaliberText(t.Begin(), c).ToString(), c.Id);
                    foreach (double a in new[] { double.NaN, double.NegativeInfinity, -1, 0, 0.5, 0.9, 1, 1.4, 1.5, 2, 1000, double.PositiveInfinity })
                    {
                        Assert.AreEqual(EnduranceState.RoundsWord(c, a), EnduranceState.AddRoundsWord(t.Begin(), c, a).ToString(), c.Id + " " + a);
                    }
                }

                foreach (EvacuationPlanDefinition p in catalog.EvacuationPlans)
                {
                    foreach (double v in new[] { 0, 1e-7, 0.5, 1, 59.5, 120, 999.5, 1000, 25000 })
                    {
                        var f = new EvacuationForecast { DepotKg = v, LiftMinutes = v, Squads = (int)Math.Min(v, 3), Men = (int)Math.Min(v, 30), EchelonMinutes = v, TotalMinutes = v, Loss = v / 1000 };
                        Assert.AreEqual(EvacuationPanel.ForecastText(p, f), EvacuationPanel.AddForecastText(t.Begin(), p, f).ToString(), p.Id + " " + v);
                    }
                }

                string[] stats = { StatKeys.CombatLethality, "stat.desconocido" };
                foreach (string stat in stats)
                {
                    foreach (ModifierKind kind in (ModifierKind[])Enum.GetValues(typeof(ModifierKind)))
                    {
                        foreach (double v in new[] { -1.5, -0.35, -0.0, 0, 0.004, 0.25, 0.65, 1, 1.0005, 1.35, 2, 12.345 })
                        {
                            if (kind == ModifierKind.Multiply && v < 0) continue;
                            var m = new StatModifier(stat, kind, v);
                            Assert.AreEqual(StatLabels.DescribeEffect(m), StatLabels.AddDescribeEffect(t.Begin(), m).ToString(), stat + " " + kind + " " + v);
                        }
                    }
                }

                Assert.Greater(squads, 0, "Escuadras en el frente.");
                Assert.Greater(factors, 0, "Factores de integridad medidos.");
            }
        }
    }

    /// <summary>
    /// Los textos de un panel (0.0.96), con su ruta, también los de sus filas: para comprobar que el panel que conserva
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
