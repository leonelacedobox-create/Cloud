using NUnit.Framework;
using Retaguardia.Core.Json;

namespace Retaguardia.Tests
{
    public sealed class JsonTests
    {
        [Test]
        public void ParsesAllValueKindsAndKeepsKeyOrder()
        {
            JsonObject o = JsonReader.ParseObject("{\"b\": 1, \"a\": [true, false, null, -2.5e3, \"x\\u00e1\\n\"], \"c\": {}}");
            CollectionAssert.AreEqual(new[] { "b", "a", "c" }, o.Keys);
            Assert.AreEqual(1, o.GetInt("b"));
            JsonArray a = o.GetArray("a");
            Assert.IsTrue(a[0].AsBool());
            Assert.IsFalse(a[1].AsBool());
            Assert.AreEqual(JsonType.Null, a[2].Type);
            Assert.AreEqual(-2500, a[3].AsDouble());
            Assert.AreEqual("xá\n", a[4].AsString());
            Assert.AreEqual(0, o.GetObject("c").Count);
            Assert.AreEqual("$.a[3]", a[3].Path);
        }

        [Test]
        public void RoundTripIsStableAndExact()
        {
            var o = new JsonObject()
                .Set("pi", 3.141592653589793)
                .Set("big", 1e300)
                .Set("int", 9007199254740991L)
                .Set("text", "COMILLAS \" Y \\ BARRA")
                .Set("list", new JsonArray().Add(1).Add("dos").Add(false));
            string compact = JsonWriter.Write(o, false);
            string pretty = JsonWriter.Write(o, true);
            JsonObject back = JsonReader.ParseObject(pretty);
            Assert.AreEqual(compact, JsonWriter.Write(back, false));
            Assert.AreEqual(3.141592653589793, back.GetDouble("pi"));
            Assert.AreEqual(1e300, back.GetDouble("big"));
            Assert.AreEqual(9007199254740991L, back.GetLong("int"));
        }

        [TestCase("")]
        [TestCase("{")]
        [TestCase("{\"a\":1,}")]
        [TestCase("{\"a\":1 \"b\":2}")]
        [TestCase("[01]")]
        [TestCase("{\"a\":1}{")]
        [TestCase("{\"a\":1,\"a\":2}")]
        [TestCase("\"sin cerrar")]
        [TestCase("1e999")]
        [TestCase("nul")]
        public void RejectsMalformedDocuments(string text)
        {
            Assert.Throws<JsonException>(() => JsonReader.Parse(text));
        }

        [Test]
        public void RejectsExcessiveNesting()
        {
            string deep = new string('[', JsonReader.MaxDepth + 2) + new string(']', JsonReader.MaxDepth + 2);
            Assert.Throws<JsonException>(() => JsonReader.Parse(deep));
        }

        [Test]
        public void TypedAccessReportsPath()
        {
            JsonObject o = JsonReader.ParseObject("{\"x\": {\"n\": \"texto\"}}");
            var ex = Assert.Throws<JsonException>(() => o.GetObject("x").GetDouble("n"));
            StringAssert.Contains("$.x.n", ex.Message);
            var missing = Assert.Throws<JsonException>(() => o.GetObject("x").GetDouble("falta"));
            StringAssert.Contains("falta", missing.Message);
            Assert.AreEqual(7, o.GetObject("x").GetInt("falta", 7));
            Assert.Throws<JsonException>(() => JsonReader.ParseObject("{\"n\": 1.5}").GetInt("n"));
        }
    }
}
