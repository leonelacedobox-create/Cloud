using System;

namespace Retaguardia.Data.Items
{
    /// <summary>
    /// Referencia compacta a un artículo del catálogo cargado (índice). Las estructuras
    /// de estado usan arreglos indexados por <see cref="Index"/>; la persistencia usa
    /// siempre la clave textual del artículo.
    /// </summary>
    public readonly struct ItemId : IEquatable<ItemId>, IComparable<ItemId>
    {
        public static readonly ItemId None = new ItemId(-1);

        public ItemId(int index)
        {
            Index = index;
        }

        public int Index { get; }

        public bool IsValid => Index >= 0;

        public bool Equals(ItemId other) => Index == other.Index;

        public override bool Equals(object obj) => obj is ItemId other && Equals(other);

        public override int GetHashCode() => Index;

        public int CompareTo(ItemId other) => Index.CompareTo(other.Index);

        public static bool operator ==(ItemId a, ItemId b) => a.Index == b.Index;

        public static bool operator !=(ItemId a, ItemId b) => a.Index != b.Index;

        public override string ToString() => "item#" + Index;
    }
}
