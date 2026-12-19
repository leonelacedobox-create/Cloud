using System;
using System.Collections.Generic;
using NUnit.Framework;
using Retaguardia.Core.Determinism;

namespace Retaguardia.Tests
{
    public sealed class DeterministicRandomTests
    {
        [Test]
        public void SplitMix64MatchesReferenceSequence()
        {
            ulong state = 0;
            Assert.AreEqual(0xE220A8397B1DCDAFUL, DeterministicRandom.SplitMix64(ref state));
            Assert.AreEqual(0x6E789E6AA1B965F4UL, DeterministicRandom.SplitMix64(ref state));
            Assert.AreEqual(0x06C45D188009454FUL, DeterministicRandom.SplitMix64(ref state));
        }

        /// <summary>
        /// Valores de referencia de xoshiro256** sembrado con SplitMix64(12345). Fijan el
        /// algoritmo: si cambian, las partidas guardadas dejarían de reproducirse igual.
        /// </summary>
        [Test]
        public void Xoshiro256StarStarGoldenValues()
        {
            var random = new DeterministicRandom(12345);
            Assert.AreEqual(0xBE6A36374160D49BUL, random.NextULong());
            Assert.AreEqual(0x214AAA0637A688C6UL, random.NextULong());
            Assert.AreEqual(0xF69D16DE9954D388UL, random.NextULong());
        }

        [Test]
        public void Fnv1aStringHashGoldenValue()
        {
            Assert.AreEqual(0x1285F7134565B466UL, StateHasher.HashString("sim.calendar"));
        }

        [Test]
        public void SameSeedSameSequence()
        {
            var a = new DeterministicRandom(42);
            var b = new DeterministicRandom(42);
            for (int i = 0; i < 1000; i++)
            {
                Assert.AreEqual(a.NextULong(), b.NextULong());
            }
        }

        [Test]
        public void DifferentSeedsDiverge()
        {
            var a = new DeterministicRandom(1);
            var b = new DeterministicRandom(2);
            Assert.AreNotEqual(a.NextULong(), b.NextULong());
        }

        [Test]
        public void StreamsAreIndependentOfCreationOrder()
        {
            DeterministicRandom first = DeterministicRandom.CreateStream(7, "log.routes");
            DeterministicRandom.CreateStream(7, "cmb.waves").NextULong();
            DeterministicRandom again = DeterministicRandom.CreateStream(7, "log.routes");
            Assert.AreEqual(first.NextULong(), again.NextULong());
            Assert.AreNotEqual(DeterministicRandom.DeriveSeed(7, "a"), DeterministicRandom.DeriveSeed(7, "b"));
            Assert.AreNotEqual(DeterministicRandom.DeriveSeed(7, "a"), DeterministicRandom.DeriveSeed(8, "a"));
        }

        [Test]
        public void StateRoundTripResumesSequence()
        {
            var original = new DeterministicRandom(99);
            original.NextULong();
            RandomState saved = original.GetState();
            ulong expected = original.NextULong();

            DeterministicRandom restored = DeterministicRandom.FromState(saved);
            Assert.AreEqual(expected, restored.NextULong());
            Assert.Throws<ArgumentException>(() => DeterministicRandom.FromState(default));
        }

        [Test]
        public void BoundedIntegersStayInRangeAndCoverIt()
        {
            var random = new DeterministicRandom(5);
            var seen = new bool[6];
            for (int i = 0; i < 5000; i++)
            {
                int value = random.NextInt(6);
                Assert.That(value, Is.InRange(0, 5));
                seen[value] = true;

                int ranged = random.NextInt(-3, 4);
                Assert.That(ranged, Is.InRange(-3, 3));
            }

            CollectionAssert.DoesNotContain(seen, false);
            Assert.Throws<ArgumentOutOfRangeException>(() => random.NextInt(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => random.NextInt(5, 5));
        }

        [Test]
        public void NextIntHandlesFullIntRange()
        {
            var random = new DeterministicRandom(11);
            for (int i = 0; i < 1000; i++)
            {
                int value = random.NextInt(int.MinValue, int.MaxValue);
                Assert.Less(value, int.MaxValue);
            }
        }

        [Test]
        public void DoublesAreInUnitIntervalWithSaneMean()
        {
            var random = new DeterministicRandom(8);
            double sum = 0;
            const int samples = 20000;
            for (int i = 0; i < samples; i++)
            {
                double value = random.NextDouble();
                Assert.That(value, Is.GreaterThanOrEqualTo(0.0).And.LessThan(1.0));
                sum += value;
            }

            Assert.AreEqual(0.5, sum / samples, 0.01);
        }

        [Test]
        public void ChanceEdgeCases()
        {
            var random = new DeterministicRandom(3);
            Assert.IsFalse(random.Chance(0));
            Assert.IsFalse(random.Chance(-1));
            Assert.IsFalse(random.Chance(double.NaN));
            Assert.IsTrue(random.Chance(1));
            Assert.IsTrue(random.Chance(2));
        }

        [Test]
        public void ShuffleIsDeterministicPermutation()
        {
            var a = new List<int> { 1, 2, 3, 4, 5, 6, 7, 8 };
            var b = new List<int>(a);
            new DeterministicRandom(17).Shuffle(a);
            new DeterministicRandom(17).Shuffle(b);
            CollectionAssert.AreEqual(a, b);
            CollectionAssert.AreEquivalent(new[] { 1, 2, 3, 4, 5, 6, 7, 8 }, a);
        }

        [Test]
        public void HasherDistinguishesOrderAndNegativeZero()
        {
            ulong ab = new StateHasher().Add(1).Add(2).Value;
            ulong ba = new StateHasher().Add(2).Add(1).Value;
            Assert.AreNotEqual(ab, ba);
            Assert.AreEqual(new StateHasher().Add(0.0).Value, new StateHasher().Add(-0.0).Value);
            Assert.AreNotEqual(new StateHasher().Add((string)null).Value, new StateHasher().Add(string.Empty).Value);
            Assert.AreEqual(16, new StateHasher().ToHex().Length);
        }
    }
}
