using System;
using System.Collections.Generic;
using Retaguardia.Core.Diagnostics;

namespace Retaguardia.Core.Determinism
{
    /// <summary>Estado serializable completo de un <see cref="DeterministicRandom"/>.</summary>
    [Serializable]
    public struct RandomState : IEquatable<RandomState>
    {
        public ulong S0;
        public ulong S1;
        public ulong S2;
        public ulong S3;

        public RandomState(ulong s0, ulong s1, ulong s2, ulong s3)
        {
            S0 = s0;
            S1 = s1;
            S2 = s2;
            S3 = s3;
        }

        public bool IsZero => (S0 | S1 | S2 | S3) == 0;

        public bool Equals(RandomState other) => S0 == other.S0 && S1 == other.S1 && S2 == other.S2 && S3 == other.S3;

        public override bool Equals(object obj) => obj is RandomState other && Equals(other);

        public override int GetHashCode() => (S0 ^ S1 ^ S2 ^ S3).GetHashCode();
    }

    /// <summary>
    /// Generador pseudoaleatorio determinista (xoshiro256**, sembrado con SplitMix64).
    /// Es el ÚNICO origen de azar permitido en código que altera el estado de simulación:
    /// <c>System.Random</c>, <c>UnityEngine.Random</c>, la hora del sistema y similares
    /// quedan prohibidos en la capa de simulación.
    ///
    /// Cada subsistema obtiene su propio flujo derivado de la semilla raíz y de un
    /// identificador estable (<see cref="DeriveSeed"/>), de forma que añadir o reordenar
    /// subsistemas no altera las secuencias de los demás.
    /// </summary>
    public sealed class DeterministicRandom
    {
        private const double DoubleUnit = 1.0 / (1UL << 53);

        private ulong _s0;
        private ulong _s1;
        private ulong _s2;
        private ulong _s3;

        public DeterministicRandom(ulong seed)
        {
            ulong sm = seed;
            _s0 = SplitMix64(ref sm);
            _s1 = SplitMix64(ref sm);
            _s2 = SplitMix64(ref sm);
            _s3 = SplitMix64(ref sm);
        }

        private DeterministicRandom(RandomState state)
        {
            SetState(state);
        }

        /// <summary>Reconstruye un generador desde un estado guardado.</summary>
        public static DeterministicRandom FromState(RandomState state)
        {
            return new DeterministicRandom(state);
        }

        /// <summary>
        /// Semilla de un flujo independiente: mezcla la semilla raíz con el hash FNV-1a del
        /// identificador del flujo. Estable entre plataformas y versiones.
        /// </summary>
        public static ulong DeriveSeed(ulong rootSeed, string streamId)
        {
            Guard.NotNullOrWhiteSpace(streamId, nameof(streamId));
            ulong mixed = rootSeed ^ StateHasher.HashString(streamId);
            return SplitMix64(ref mixed);
        }

        public static DeterministicRandom CreateStream(ulong rootSeed, string streamId)
        {
            return new DeterministicRandom(DeriveSeed(rootSeed, streamId));
        }

        /// <summary>Un paso de SplitMix64 (Steele, Lea, Flood 2014).</summary>
        public static ulong SplitMix64(ref ulong state)
        {
            state += 0x9E3779B97F4A7C15UL;
            ulong z = state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        public RandomState GetState()
        {
            return new RandomState(_s0, _s1, _s2, _s3);
        }

        public void SetState(RandomState state)
        {
            if (state.IsZero)
            {
                throw new ArgumentException("Estado nulo no válido para xoshiro256**.", nameof(state));
            }

            _s0 = state.S0;
            _s1 = state.S1;
            _s2 = state.S2;
            _s3 = state.S3;
        }

        /// <summary>Siguiente valor de 64 bits (xoshiro256**, Blackman y Vigna 2018).</summary>
        public ulong NextULong()
        {
            ulong result = RotateLeft(_s1 * 5, 7) * 9;
            ulong t = _s1 << 17;

            _s2 ^= _s0;
            _s3 ^= _s1;
            _s1 ^= _s2;
            _s0 ^= _s3;
            _s2 ^= t;
            _s3 = RotateLeft(_s3, 45);

            return result;
        }

        public uint NextUInt()
        {
            return (uint)(NextULong() >> 32);
        }

        /// <summary>Entero uniforme en [0, <paramref name="maxExclusive"/>), sin sesgo.</summary>
        public int NextInt(int maxExclusive)
        {
            if (maxExclusive <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxExclusive), maxExclusive, "Debe ser mayor que cero.");
            }

            return (int)NextBounded((ulong)maxExclusive);
        }

        /// <summary>Entero uniforme en [<paramref name="minInclusive"/>, <paramref name="maxExclusive"/>).</summary>
        public int NextInt(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
            {
                throw new ArgumentOutOfRangeException(nameof(maxExclusive), maxExclusive, "El máximo debe superar al mínimo.");
            }

            ulong range = (ulong)((long)maxExclusive - minInclusive);
            return (int)(minInclusive + (long)NextBounded(range));
        }

        /// <summary>Real uniforme en [0, 1) con 53 bits de resolución.</summary>
        public double NextDouble()
        {
            return (NextULong() >> 11) * DoubleUnit;
        }

        /// <summary>Real uniforme en [<paramref name="min"/>, <paramref name="max"/>).</summary>
        public double Range(double min, double max)
        {
            if (!(max >= min))
            {
                throw new ArgumentOutOfRangeException(nameof(max), max, "El máximo no puede ser menor que el mínimo.");
            }

            return min + (max - min) * NextDouble();
        }

        /// <summary>Devuelve verdadero con probabilidad <paramref name="probability"/> (acotada a [0, 1]).</summary>
        public bool Chance(double probability)
        {
            if (probability <= 0 || double.IsNaN(probability))
            {
                return false;
            }

            if (probability >= 1)
            {
                return true;
            }

            return NextDouble() < probability;
        }

        public T Pick<T>(IReadOnlyList<T> items)
        {
            Guard.NotNull(items, nameof(items));
            if (items.Count == 0)
            {
                throw new ArgumentException("La lista está vacía.", nameof(items));
            }

            return items[NextInt(items.Count)];
        }

        /// <summary>Barajado Fisher-Yates in situ.</summary>
        public void Shuffle<T>(IList<T> items)
        {
            Guard.NotNull(items, nameof(items));
            for (int i = items.Count - 1; i > 0; i--)
            {
                int j = NextInt(i + 1);
                T swap = items[i];
                items[i] = items[j];
                items[j] = swap;
            }
        }

        /// <summary>Rechazo por umbral (estilo arc4random_uniform): entero uniforme en [0, range) sin sesgo de módulo.</summary>
        private ulong NextBounded(ulong range)
        {
            ulong threshold = (0UL - range) % range;
            while (true)
            {
                ulong value = NextULong();
                if (value >= threshold)
                {
                    return value % range;
                }
            }
        }

        private static ulong RotateLeft(ulong value, int count)
        {
            return (value << count) | (value >> (64 - count));
        }
    }
}
