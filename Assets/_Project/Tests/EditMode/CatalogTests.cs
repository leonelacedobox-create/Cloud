using System.Collections.Generic;
using NUnit.Framework;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Tests
{
    public sealed class ModifierRegistryTests
    {
        [Test]
        public void CombinesAddPercentAndMultiply()
        {
            var m = new ModifierRegistry();
            Assert.AreEqual(100, m.Apply("ind.speed", 100));
            m.SetSource("a", new[] { new StatModifier("ind.speed", ModifierKind.Percent, 0.25), new StatModifier("ind.speed", ModifierKind.Add, 20) });
            m.SetSource("b", new[] { new StatModifier("ind.speed", ModifierKind.Percent, 0.25), new StatModifier("ind.speed", ModifierKind.Multiply, 0.5) });
            Assert.AreEqual((100 + 20) * 1.5 * 0.5, m.Apply("ind.speed", 100), 1e-9);
            Assert.AreEqual(0.75, m.Factor("ind.speed"), 1e-9);
            Assert.AreEqual(1, m.Factor("log.speed"));
            StringAssert.Contains("a: ind.speed +25 %", m.Describe("ind.speed"));
        }

        [Test]
        public void RevisionOnlyChangesOnRealChanges()
        {
            var m = new ModifierRegistry();
            var list = new[] { new StatModifier("log.risk", ModifierKind.Percent, -0.1) };
            m.SetSource("sec:pn", list);
            long rev = m.Revision;
            m.SetSource("sec:pn", new[] { new StatModifier("log.risk", ModifierKind.Percent, -0.1) });
            Assert.AreEqual(rev, m.Revision, "Reaplicar lo mismo no invalida cachés.");
            m.SetSource("upg:x", list);
            Assert.AreEqual(2, m.ClearSourcesWithPrefix("")); 
            Assert.Greater(m.Revision, rev);
            Assert.AreEqual(1, m.Factor("log.risk"));
        }

        [Test]
        public void PercentBelowMinusOneClampsToZero()
        {
            var m = new ModifierRegistry();
            m.SetSource("x", new[] { new StatModifier("combat.threat", ModifierKind.Percent, -1.5) });
            Assert.AreEqual(0, m.Apply("combat.threat", 10));
        }

        [Test]
        public void SumsFollowTheOrdinalOrderOfSourcesAfterEveryChange()
        {
            // Valores en los que el orden de la suma cambia el resultado en coma flotante.
            double[] values = { 1e16, 0.1, -1e16, 0.3, 1e-3, 7.7, -0.2, 1e15, 3.3e-5, -1e15 };
            string[] names = { "upg:b", "sec:pn", "upg:a", "doc:x", "Upg:c", "sec:pn2", "res:1", "upg:", "doc:y", "z" };
            var m = new ModifierRegistry();
            var expected = new SortedDictionary<string, StatModifier[]>(System.StringComparer.Ordinal);
            void Check(string when)
            {
                double add = 0, pct = 0, product = 1;
                foreach (StatModifier[] list in expected.Values)
                {
                    foreach (StatModifier x in list)
                    {
                        if (x.Stat != "log.speed") continue;
                        if (x.Kind == ModifierKind.Add) add += x.Value;
                        else if (x.Kind == ModifierKind.Percent) pct += x.Value;
                        else product *= x.Value;
                    }
                }

                Assert.AreEqual((5 + add) * System.Math.Max(0, 1 + pct) * product, m.Apply("log.speed", 5), when);
                CollectionAssert.AreEqual(new List<string>(expected.Keys), new List<string>(m.Sources), when);
                var copied = new List<string> { "resto" };
                m.CopySourcesTo(copied);
                CollectionAssert.AreEqual(new List<string>(expected.Keys), copied, when);
            }

            for (int i = 0; i < names.Length; i++)
            {
                var list = new[]
                {
                    new StatModifier("log.speed", ModifierKind.Add, values[i]),
                    new StatModifier("log.speed", ModifierKind.Percent, values[(i + 3) % values.Length] * 1e-17),
                    new StatModifier("log.risk", ModifierKind.Add, 1),
                };
                m.SetSource(names[i], list);
                expected[names[i]] = list;
                Check("alta de " + names[i]);
            }

            var replaced = new[] { new StatModifier("log.speed", ModifierKind.Add, 2.5), new StatModifier("log.speed", ModifierKind.Multiply, 0.9) };
            m.SetSource("sec:pn", replaced);
            expected["sec:pn"] = replaced;
            Check("sustitución");
            Assert.IsTrue(m.ClearSource("doc:x"));
            expected.Remove("doc:x");
            Check("baja");
            Assert.AreEqual(3, m.ClearSourcesWithPrefix("upg:"));
            foreach (string k in new[] { "upg:a", "upg:b", "upg:" }) expected.Remove(k);
            Check("baja por prefijo");
            Assert.AreEqual(0, m.ClearSourcesWithPrefix("nada:"));
            m.SetSource("upg:a", replaced);
            expected["upg:a"] = replaced;
            Check("nueva alta");
        }

        [Test]
        public void ReapplyingTheSameModifiersKeepsTheStoredSource()
        {
            var m = new ModifierRegistry();
            m.SetSource("sec:pn", new[] { new StatModifier("log.risk", ModifierKind.Percent, -0.1), new StatModifier("log.speed", ModifierKind.Multiply, 0.8) });
            IReadOnlyList<StatModifier> stored = m.GetSource("sec:pn");
            long rev = m.Revision;
            m.SetSource("sec:pn", new List<StatModifier> { new StatModifier("log.risk", ModifierKind.Percent, -0.1), new StatModifier("log.speed", ModifierKind.Multiply, 0.8) });
            Assert.AreSame(stored, m.GetSource("sec:pn"));
            Assert.AreEqual(rev, m.Revision);
            m.SetSource("sec:pn", new[] { new StatModifier("log.risk", ModifierKind.Percent, -0.1), new StatModifier("log.speed", ModifierKind.Multiply, 0.7) });
            Assert.AreNotSame(stored, m.GetSource("sec:pn"));
            Assert.AreEqual(rev + 1, m.Revision);
            Assert.AreEqual(0.7, m.Factor("log.speed"), 1e-12);
        }

        [Test]
        public void StorageCapacityKeysAreComposedOnce()
        {
            foreach (StorageClass c in System.Enum.GetValues(typeof(StorageClass)))
            {
                Assert.AreEqual(StatKeys.StoragePrefix + c.ToString().ToLowerInvariant(), StatKeys.StorageCapacity(c));
                Assert.AreSame(StatKeys.StorageCapacity(c), StatKeys.StorageCapacity(c));
            }

            Assert.AreEqual("storage.cap.bulk", StatKeys.StorageCapacity(StorageClass.Bulk));
            Assert.AreEqual("storage.cap.99", StatKeys.StorageCapacity((StorageClass)99));
        }

        [Test]
        public void ScaledModifierCompoundsMultiplyAndLinearOthers()
        {
            Assert.AreEqual(0.81, new StatModifier("fleet.wear", ModifierKind.Multiply, 0.9).Scaled(2).Value, 1e-12);
            Assert.AreEqual(0.75, new StatModifier("fleet.wear", ModifierKind.Percent, 0.25).Scaled(3).Value, 1e-12);
        }
    }

    public sealed class CatalogTests
    {
        private static InMemoryCatalogSource ProjectCopy()
        {
            return new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
        }

        [Test]
        public void ProjectCatalogLoadsWithRoadmapContent()
        {
            GameCatalog c = GameCatalog.LoadDefault();
            CollectionAssert.AreEqual(new[] { "9MM", "5.56", "7.62", "12.7", "AT", "MRT" }, Names(c.Calibers, x => x.ShortName));
            CollectionAssert.AreEqual(new[] { "CAMIONETA 4X4", "CAMIÓN 6X6", "VEHÍCULO DE ESCOLTA", "CAMIÓN BLINDADO", "CISTERNA DE COMBUSTIBLE", "HELICÓPTERO DE CARGA" },
                Names(c.Vehicles, x => x.Name));
            CollectionAssert.AreEqual(new[] { "PUENTE NORTE", "DEPÓSITO FERROVIARIO", "HOSPITAL CENTRAL", "ZONA INDUSTRIAL", "AERÓDROMO", "CONTENCIÓN ESTE" },
                Names(c.Sectors, x => x.Name));
            Assert.GreaterOrEqual(c.Upgrades.Count, 6);
            StringAssert.Contains("6 CALIBRES", c.Summary());
        }

        [Test]
        public void CaliberLinksRoundsAndBoxes()
        {
            GameCatalog c = GameCatalog.LoadDefault();
            CaliberDefinition c762 = c.Calibers.Require("cal.762");
            Assert.AreEqual(ItemKeys.Ammo762, c.Items.KeyOf(c762.RoundItem));
            Assert.AreEqual(ItemKeys.Box762, c.Items.KeyOf(c762.BoxItem));
            Assert.IsTrue(c.TryGetCaliberForBox(c762.BoxItem, out CaliberDefinition byBox));
            Assert.AreSame(c762, byBox);
            foreach (CaliberDefinition cal in c.Calibers)
            {
                Assert.GreaterOrEqual(c.Items[cal.BoxItem].UnitMassKg, cal.RoundsPerBox * c.Items[cal.RoundItem].UnitMassKg, cal.Id);
            }
        }

        [Test]
        public void VehiclesRespectRoleRules()
        {
            GameCatalog c = GameCatalog.LoadDefault();
            Assert.AreEqual(CargoRestriction.LiquidOnly, c.Vehicles.Require("veh.tanker").Cargo);
            Assert.IsTrue(c.Vehicles.Require("veh.helo").Airborne);
            Assert.IsTrue(c.Vehicles.Require("veh.pickup").AvailableAtStart);
            Assert.Greater(c.Vehicles.Require("veh.armored").Armor, c.Vehicles.Require("veh.truck6x6").Armor);
        }

        [Test]
        public void UpgradeCostGrowsGeometrically()
        {
            GameCatalog c = GameCatalog.LoadDefault();
            UpgradeDefinition yard = c.Upgrades.Require("upg.yard.bulk");
            ItemId scrap = c.Items.Require(ItemKeys.Scrap);
            Assert.AreEqual(60, yard.CostForNextLevel(0).AmountOf(scrap), 1e-9);
            Assert.AreEqual(60 * 1.55 * 1.55, yard.CostForNextLevel(2).AmountOf(scrap), 1e-9);
        }

        [Test]
        public void ValidationCollectsEveryError()
        {
            InMemoryCatalogSource src = ProjectCopy();
            JsonObject calibers = JsonReader.ParseObject(src.Get(CatalogDocuments.Calibers));
            JsonObject first = (JsonObject)calibers.GetArray("entries")[0];
            first.Set("roundItem", "ammo.inexistente");
            JsonObject second = (JsonObject)calibers.GetArray("entries")[1];
            second.Set("penetration", 3.0);
            src.Set(CatalogDocuments.Calibers, JsonWriter.Write(calibers));

            JsonObject upgrades = JsonReader.ParseObject(src.Get(CatalogDocuments.Upgrades));
            JsonObject up = (JsonObject)upgrades.GetArray("entries")[0];
            up.Set("effects", new JsonArray().Add(new JsonObject().Set("stat", "Velocidad Total").Set("kind", "Percent").Set("value", 0.1)));
            src.Set(CatalogDocuments.Upgrades, JsonWriter.Write(upgrades));

            var ex = Assert.Throws<CatalogException>(() => CatalogLoader.Load(src));
            Assert.AreEqual(3, ex.Errors.Count, ex.Message);
            StringAssert.Contains("ammo.inexistente", ex.Message);
            StringAssert.Contains("penetration", ex.Message);
            StringAssert.Contains("Velocidad Total", ex.Message);
        }

        [Test]
        public void ByproductCannotDisplaceTheMainOutputOrSalvageBeProduced()
        {
            InMemoryCatalogSource src = ProjectCopy();
            JsonObject recipes = JsonReader.ParseObject(src.Get(CatalogDocuments.Recipes));
            JsonArray entries = recipes.GetArray("entries");
            for (int i = 0; i < entries.Count; i++)
            {
                var r = (JsonObject)entries[i];
                if (r.GetString("id") == "rec.auto.recondition.light")
                {
                    // La chatarra figura antes que las vainas en items.json: pasaría a ser la salida principal.
                    r.GetArray("outputs").Add(new JsonObject().Set("item", "res.scrap").Set("amount", 0.1));
                }
                else if (r.GetString("id") == "rec.auto.salvage")
                {
                    r.GetArray("outputs").Add(new JsonObject().Set("item", "res.spent.light").Set("amount", 10));
                }
            }

            src.Set(CatalogDocuments.Recipes, JsonWriter.Write(recipes));
            var ex = Assert.Throws<CatalogException>(() => CatalogLoader.Load(src));
            StringAssert.Contains("producto principal 'cmp.casing.light'", ex.Message);
            StringAssert.Contains("rec.auto.salvage", ex.Message);
            StringAssert.Contains("ninguna receta lo produce", ex.Message);
        }

        [Test]
        public void DetectsRequirementCyclesAndMissingDocuments()
        {
            InMemoryCatalogSource src = ProjectCopy();
            JsonObject upgrades = JsonReader.ParseObject(src.Get(CatalogDocuments.Upgrades));
            JsonObject a = (JsonObject)upgrades.GetArray("entries")[0];
            JsonObject b = (JsonObject)upgrades.GetArray("entries")[1];
            a.Set("requires", new JsonArray().Add(new JsonObject().Set("upgrade", b.GetString("id")).Set("level", 1)));
            b.Set("requires", new JsonArray().Add(new JsonObject().Set("upgrade", a.GetString("id")).Set("level", 1)));
            src.Set(CatalogDocuments.Upgrades, JsonWriter.Write(upgrades));
            var ex = Assert.Throws<CatalogException>(() => CatalogLoader.Load(src));
            StringAssert.Contains("ciclo", ex.Message);

            var empty = new InMemoryCatalogSource();
            var missing = Assert.Throws<CatalogException>(() => CatalogLoader.Load(empty));
            StringAssert.Contains("items.json", missing.Message);
        }

        [Test]
        public void RejectsBoxLighterThanContents()
        {
            InMemoryCatalogSource src = ProjectCopy();
            JsonObject items = JsonReader.ParseObject(src.Get(CatalogDocuments.Items));
            foreach (JsonValue v in items.GetArray("entries").Items)
            {
                if (((JsonObject)v).GetString("id") == ItemKeys.Box127) ((JsonObject)v).Set("massKg", 1);
            }

            src.Set(CatalogDocuments.Items, JsonWriter.Write(items));
            var ex = Assert.Throws<CatalogException>(() => CatalogLoader.Load(src));
            StringAssert.Contains("cal.127", ex.Message);
        }

        [Test]
        public void StatKeyFamiliesAreEnforced()
        {
            Assert.IsTrue(StatKeys.IsKnown("storage.cap.bulk"));
            Assert.IsTrue(StatKeys.IsKnown(StatKeys.StorageCapacity(StorageClass.Munitions)));
            Assert.IsFalse(StatKeys.IsKnown("storage."));
            Assert.IsFalse(StatKeys.IsKnown("unknown.stat"));
            Assert.IsFalse(StatKeys.IsKnown("ind..speed"));
            Assert.IsFalse(StatKeys.IsKnown("Ind.Speed"));
        }

        private static List<string> Names<T>(IEnumerable<T> list, System.Func<T, string> f)
        {
            var result = new List<string>();
            foreach (T x in list) result.Add(f(x));
            return result;
        }
    }
}
