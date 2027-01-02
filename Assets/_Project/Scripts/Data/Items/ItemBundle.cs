using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Text;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Items
{
    /// <summary>Cantidad de un artículo.</summary>
    public readonly struct ItemAmount
    {
        public ItemAmount(ItemId item, double amount)
        {
            if (!item.IsValid) throw new ArgumentException("Artículo no válido.", nameof(item));
            if (!SafeNumber.IsUsable(amount) || amount < 0) throw new ArgumentOutOfRangeException(nameof(amount), amount, "Cantidad no válida.");
            Item = item;
            Amount = amount;
        }

        public ItemId Item { get; }

        public double Amount { get; }

        public ItemAmount Scale(double factor)
        {
            return new ItemAmount(Item, SafeNumber.SanitizeNonNegative(Amount * factor));
        }
    }

    /// <summary>
    /// Lista inmutable de cantidades (costes, entradas y salidas de recetas, cargas).
    /// Las entradas repetidas del mismo artículo se fusionan.
    /// </summary>
    public sealed class ItemBundle
    {
        public static readonly ItemBundle Empty = new ItemBundle(new ItemAmount[0]);

        private readonly ItemAmount[] _entries;

        public ItemBundle(IEnumerable<ItemAmount> entries)
        {
            Guard.NotNull(entries, nameof(entries));
            var merged = new List<ItemAmount>();
            foreach (ItemAmount entry in entries)
            {
                int existing = merged.FindIndex(e => e.Item == entry.Item);
                if (existing >= 0)
                {
                    merged[existing] = new ItemAmount(entry.Item, merged[existing].Amount + entry.Amount);
                }
                else if (entry.Amount > 0)
                {
                    merged.Add(entry);
                }
            }

            merged.Sort((a, b) => a.Item.Index.CompareTo(b.Item.Index));
            _entries = merged.ToArray();
        }

        public int Count => _entries.Length;

        public bool IsEmpty => _entries.Length == 0;

        public ItemAmount this[int index] => _entries[index];

        public static ItemBundle Of(ItemCatalog catalog, params (string key, double amount)[] entries)
        {
            Guard.NotNull(catalog, nameof(catalog));
            var list = new List<ItemAmount>(entries.Length);
            foreach (var entry in entries)
            {
                list.Add(new ItemAmount(catalog.Require(entry.key), entry.amount));
            }

            return new ItemBundle(list);
        }

        public static ItemBundle Single(ItemId item, double amount)
        {
            return new ItemBundle(new[] { new ItemAmount(item, amount) });
        }

        public double AmountOf(ItemId item)
        {
            for (int i = 0; i < _entries.Length; i++)
            {
                if (_entries[i].Item == item)
                {
                    return _entries[i].Amount;
                }
            }

            return 0;
        }

        public ItemBundle Scale(double factor)
        {
            var list = new ItemAmount[_entries.Length];
            for (int i = 0; i < _entries.Length; i++)
            {
                list[i] = _entries[i].Scale(factor);
            }

            return new ItemBundle(list);
        }

        /// <summary>Masa total en kg según el catálogo.</summary>
        public double TotalMassKg(ItemCatalog catalog)
        {
            double total = 0;
            for (int i = 0; i < _entries.Length; i++)
            {
                total += _entries[i].Amount * catalog[_entries[i].Item].UnitMassKg;
            }

            return total;
        }

        /// <summary>
        /// El mismo texto que <see cref="Describe"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).
        /// </summary>
        public TextComposer AddDescribe(TextComposer into, ItemCatalog catalog, NotationStyle style = NotationStyle.SiPrefix)
        {
            if (_entries.Length == 0) return into.Add("NADA");
            for (int i = 0; i < _entries.Length; i++) AddEntry(into, catalog, _entries[i].Item, i == 0, _entries[i].Amount, style);
            return into;
        }

        /// <summary>
        /// El mismo texto que <c>new ItemBundle(entries).Describe(catalog, style)</c>, compuesto en <paramref name="into"/> sin crear
        /// el lote (0.0.96): cada artículo una vez, de menor a mayor índice, con la suma de sus entradas en el orden en que llegan,
        /// y solo los que suman algo.
        /// </summary>
        public static TextComposer AddDescribe(TextComposer into, ItemCatalog catalog, IReadOnlyList<ItemAmount> entries, NotationStyle style = NotationStyle.SiPrefix)
        {
            Guard.NotNull(entries, nameof(entries));
            int written = 0, last = -1;
            while (true)
            {
                int next = int.MaxValue;
                for (int i = 0; i < entries.Count; i++)
                {
                    int index = entries[i].Item.Index;
                    if (index > last && index < next) next = index;
                }

                if (next == int.MaxValue) break;
                last = next;
                double amount = 0;
                bool any = false;
                for (int i = 0; i < entries.Count; i++)
                {
                    if (entries[i].Item.Index != next) continue;
                    if (!any && !(entries[i].Amount > 0)) continue;
                    amount = any ? amount + entries[i].Amount : entries[i].Amount;
                    any = true;
                }

                if (any) AddEntry(into, catalog, new ItemId(next), written++ == 0, amount, style);
            }

            return written == 0 ? into.Add("NADA") : into;
        }

        /// <summary>
        /// El mismo texto que <c>Scale(factor).Describe(catalog, style)</c>, compuesto en <paramref name="into"/> sin crear el
        /// lote escalado ni cadenas (0.0.96). Como el lote escalado, deja fuera lo que no queda en positivo.
        /// </summary>
        public TextComposer AddDescribeScaled(TextComposer into, ItemCatalog catalog, double factor, NotationStyle style = NotationStyle.SiPrefix)
        {
            int written = 0;
            for (int i = 0; i < _entries.Length; i++)
            {
                double amount = _entries[i].Scale(factor).Amount;
                if (!(amount > 0)) continue;
                AddEntry(into, catalog, _entries[i].Item, written++ == 0, amount, style);
            }

            return written == 0 ? into.Add("NADA") : into;
        }

        /// <summary>
        /// El mismo texto que <c>Single(item, amount).Describe(catalog, style)</c>, compuesto en <paramref name="into"/> sin
        /// crear el lote ni cadenas (0.0.96). Valida la cantidad como <see cref="Single"/>.
        /// </summary>
        public static TextComposer AddDescribeSingle(TextComposer into, ItemCatalog catalog, ItemId item, double amount, NotationStyle style = NotationStyle.SiPrefix)
        {
            var entry = new ItemAmount(item, amount);
            if (!(entry.Amount > 0)) return into.Add("NADA");
            AddEntry(into, catalog, item, true, entry.Amount, style);
            return into;
        }

        /// <summary>Descripción para radio: "10 KG CHATARRA, 5 L QUÍMICOS".</summary>
        public string Describe(ItemCatalog catalog, NotationStyle style = NotationStyle.SiPrefix)
        {
            if (_entries.Length == 0)
            {
                return "NADA";
            }

            var sb = new StringBuilder();
            for (int i = 0; i < _entries.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                ItemDefinition def = catalog[_entries[i].Item];
                sb.Append(NumberFormatter.Format(_entries[i].Amount, style));
                if (def.Unit.Length > 0)
                {
                    sb.Append(' ').Append(def.Unit.ToUpper(CultureInfo.InvariantCulture));
                }

                sb.Append(' ').Append(def.Name);
            }

            return sb.ToString();
        }

        private static void AddEntry(TextComposer into, ItemCatalog catalog, ItemId item, bool first, double amount, NotationStyle style)
        {
            if (!first) into.Add(", ");
            ItemDefinition def = catalog[item];
            NumberFormatter.AddFormat(into, amount, style);
            if (def.Unit.Length > 0) into.Add(' ').AddUpperInvariant(def.Unit);
            into.Add(' ').Add(def.Name);
        }
    }
}
