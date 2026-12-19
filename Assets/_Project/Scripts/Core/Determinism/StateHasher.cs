using System;
using System.Globalization;

namespace Retaguardia.Core.Determinism
{
    /// <summary>
    /// Huella FNV-1a de 64 bits del estado de simulación. Dos ejecuciones con la misma
    /// semilla y las mismas órdenes en los mismos ciclos deben producir la misma huella;
    /// es la herramienta de verificación de determinismo y, más adelante, de integridad
    /// de partidas guardadas.
    /// </summary>
    public sealed class StateHasher
    {
        public const ulong OffsetBasis = 14695981039346656037UL;
        public const ulong Prime = 1099511628211UL;

        private ulong _hash = OffsetBasis;

        public ulong Value => _hash;

        public string ToHex()
        {
            return _hash.ToString("X16", CultureInfo.InvariantCulture);
        }

        public StateHasher Add(byte value)
        {
            _hash ^= value;
            _hash *= Prime;
            return this;
        }

        public StateHasher Add(bool value)
        {
            return Add(value ? (byte)1 : (byte)0);
        }

        public StateHasher Add(int value)
        {
            return Add(unchecked((ulong)(uint)value), 4);
        }

        public StateHasher Add(long value)
        {
            return Add(unchecked((ulong)value), 8);
        }

        public StateHasher Add(ulong value)
        {
            return Add(value, 8);
        }

        /// <summary>Incorpora los bits exactos IEEE-754; 0.0 y -0.0 se normalizan.</summary>
        public StateHasher Add(double value)
        {
            if (value == 0)
            {
                value = 0;
            }

            return Add(unchecked((ulong)BitConverter.DoubleToInt64Bits(value)), 8);
        }

        /// <summary>Incorpora la cadena (longitud y unidades UTF-16); null y vacía se distinguen.</summary>
        public StateHasher Add(string value)
        {
            if (value == null)
            {
                return Add(-1);
            }

            Add(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                Add((ulong)value[i], 2);
            }

            return this;
        }

        public StateHasher Add(RandomState state)
        {
            return Add(state.S0).Add(state.S1).Add(state.S2).Add(state.S3);
        }

        /// <summary>FNV-1a de una cadena (unidades UTF-16, little-endian).</summary>
        public static ulong HashString(string value)
        {
            ulong hash = OffsetBasis;
            if (value == null)
            {
                return hash;
            }

            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                hash ^= (byte)c;
                hash *= Prime;
                hash ^= (byte)(c >> 8);
                hash *= Prime;
            }

            return hash;
        }

        private StateHasher Add(ulong value, int byteCount)
        {
            for (int i = 0; i < byteCount; i++)
            {
                _hash ^= (byte)(value >> (8 * i));
                _hash *= Prime;
            }

            return this;
        }
    }

    /// <summary>
    /// Implementado por subsistemas con estado propio: deben volcar en la huella todo
    /// dato que influya en ciclos futuros, en orden determinista.
    /// </summary>
    public interface IStateHashContributor
    {
        void WriteStateHash(StateHasher hasher);
    }
}
