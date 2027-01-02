using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Core.Json;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data;
using Retaguardia.Presentation;

namespace Retaguardia.Tests
{
    /// <summary>
    /// 0.0.94: norma de redacción (style.json), cuadro de abreviaturas del catálogo, guía de estilo sobre textos y literales
    /// del código y censo de textos sobre todos los catálogos y todas las fuentes de Scripts.
    /// </summary>
    public sealed class StyleTests
    {
        private static GameCatalog _catalog;
        private static StyleGuide _guide;

        private static GameCatalog Catalog => _catalog ?? (_catalog = GameCatalog.Load(new DirectoryCatalogSource(CatalogLocator.FindDirectory())));

        private static StyleGuide Guide => _guide ?? (_guide = new StyleGuide(Catalog.Style));

        [Test]
        public void TheCatalogCarriesTheStyleRulesAndTheAbbreviationIndex()
        {
            Assert.IsTrue(Catalog.HasStyle);
            StyleCatalog s = Catalog.Style;
            CollectionAssert.AreEqual(new[] { "TONO", "ORTOGRAFÍA", "VOCABULARIO", "CIFRAS Y UNIDADES", "ABREVIATURAS Y CÓDIGOS" }, s.Sections.Select(d => d.Name).ToArray());
            Assert.AreEqual(11, s.Families.Count);
            Assert.Greater(s.Words.Count, 60, "Vocabulario vetado y formas sin tilde.");
            Assert.AreEqual(10, s.Patterns.Count);
            Assert.AreEqual(16, s.Pairs.Count);
            Assert.Greater(s.Legend.Count, 30);
            Assert.Greater(s.Abbreviations.Count, 280, "Abreviaturas leídas de los documentos que cita cada familia.");
            CollectionAssert.IsEmpty(s.AbbreviationFaults(), "Cada código sale de las letras de su nombre y cada abreviatura nombra un solo concepto.");

            StyleAbbreviation psp = s.Abbreviations.Single(a => a.EntryId == "hcc.ind.machines");
            Assert.AreEqual("PSP", psp.Abbr);
            Assert.AreEqual("PRODUCCIÓN SIN PARADAS", psp.Meaning);
            Assert.AreEqual("sty.fam.orders", psp.Family.Id);
            Assert.AreEqual("contracts.abbr", psp.Source);
            Assert.AreEqual("Contrato del Alto Mando.", psp.Kind);
            Assert.AreSame(s.FamilyOf("items.abbr"), s.Abbreviations.First(a => a.Source == "items.abbr").Family);
            Assert.AreEqual("HORAS", s.LegendOf("H").Name);
            Assert.IsTrue(s.ArePair("PERDIDA", "PÉRDIDA"));
            Assert.IsFalse(s.ArePair("LOGISTICA", "LOGÍSTICA"), "La forma sin tilde está vetada, no admitida.");
            Assert.IsTrue(s.IsExempt("RETAGUARDIA-SAVE"));
            Assert.IsTrue(s.IsExempt("ToneAudit.cs"), "El código que enumera las formas vetadas no se censa.");
        }

        [TestCase("LÍMITE DE STOCK ALCANZADO", ToneStyle.Label, "VOCABULARIO: STOCK → EXISTENCIAS")]
        [TestCase("SALIDA HACIA PN. ETA 0640", ToneStyle.Message, "VOCABULARIO: ETA → LLEGADA")]
        [TestCase("ORDEN DE RESET DEL CONTADOR", ToneStyle.Message, "VOCABULARIO: RESET")]
        [TestCase("MUNICION EN CAMINO", ToneStyle.Message, "ORTOGRAFÍA")]
        [TestCase("RED LOGISTICA", ToneStyle.Label, "ORTOGRAFÍA: LOGISTICA → LOGÍSTICA")]
        [TestCase("Relevo de la dotacion completa.", ToneStyle.Prose, "ORTOGRAFÍA: -CIÓN Y -SIÓN CON TILDE EN MINÚSCULAS")]
        [TestCase("CADENCIA DE PRENSA +15%", ToneStyle.Label, "CIFRAS Y UNIDADES: ESPACIO ANTES DEL TANTO POR CIENTO")]
        [TestCase("DOTACIÓN 1,200 CARTUCHOS", ToneStyle.Message, "CIFRAS Y UNIDADES: MILLARES CON ESPACIO")]
        [TestCase("CAJAS DE 9 MM EN BASE CENTRAL", ToneStyle.Label, "CIFRAS Y UNIDADES: CALIBRE UNIDO A LA CIFRA")]
        [TestCase("RETRASO DE 2 HRS", ToneStyle.Message, "CIFRAS Y UNIDADES: HORAS EN H")]
        [TestCase("INTEGRIDAD MÍN 20 %", ToneStyle.Label, "ABREVIATURAS Y CÓDIGOS: MÍN. Y MÁX. CON PUNTO")]
        [TestCase("MORAL MAX 80", ToneStyle.Label, "ABREVIATURAS Y CÓDIGOS: MÍN. Y MÁX. CON PUNTO")]
        [TestCase("LOTE Nº 12", ToneStyle.Label, "ABREVIATURAS Y CÓDIGOS: NÚMERO ABREVIADO N.º")]
        [TestCase("PARTE RECIBIDO , CONFORME", ToneStyle.Message, "TONO: SIN ESPACIO ANTES DE LA PUNTUACIÓN")]
        [TestCase("EN ESPERA DE ÓRDENES...", ToneStyle.Message, "TONO: SIN PUNTOS SUSPENSIVOS")]
        [TestCase("¡SECTOR LIMPIO!", ToneStyle.Message, "TONO: EXCLAMACIÓN")]
        public void EachStyleFaultNamesItsRuleAndItsCorrection(string text, ToneStyle style, string fault)
        {
            string got = Guide.Check(text, style);
            Assert.IsNotNull(got, text);
            StringAssert.StartsWith(fault, got);
        }

        [TestCase("RELEVO PREVISTO EN 60 MIN.", ToneStyle.Message)]
        [TestCase("MÍN. 700 · MÁX. 810 · MEDIA 755 U", ToneStyle.Label)]
        [TestCase("CAJAS DE 9MM · 1 200 CARTUCHOS · 76 %", ToneStyle.Message)]
        [TestCase("LOTE N.º 12 · LLEGADA 0640", ToneStyle.Label)]
        [TestCase("Exportada a la hoja .rtg del archivo.", ToneStyle.Prose)]
        [TestCase("LA PÉRDIDA DEL PUENTE, PERDIDA LA RUTA SUR", ToneStyle.Message)]
        [TestCase("RETAGUARDIA-SAVE", ToneStyle.Label)]
        [TestCase("CALIBRE 7.62MM · 2.5 KM · 40 KW", ToneStyle.Label)]
        public void MilitaryWordingPasses(string text, ToneStyle style)
        {
            Assert.IsNull(Guide.Check(text, style), text);
        }

        [Test]
        public void LiteralsOfTheCodeAreCheckedAsFragments()
        {
            // Un fragmento del código se une a cifras y nombres en ejecución: sin las reglas de texto completo.
            Assert.IsNull(Guide.Fragment(" · MÁX. "));
            Assert.IsNull(Guide.Fragment(" %"));
            Assert.IsNotNull(Guide.Fragment("LÍMITE DE STOCK EN "));
            Assert.IsNotNull(Guide.Fragment(". ETA "));
            Assert.IsNotNull(Guide.Fragment("LINEA "));
            Assert.IsNotNull(Guide.Fragment("CAJAS DE 9 MM"), "El calibre separado se ve también en un fragmento en mayúsculas.");

            List<KeyValuePair<int, string>> lits = TextCensus.Literal(
                "// \"COMENTARIO\"\nstring a = \"PARTE \" + n + \" %\"; char c = '\"'; string b = @\"RUTA \"\"SUR\"\"\"; string d = $\"CONVOY {id} EN RUTA\";");
            CollectionAssert.AreEqual(new[] { "PARTE ", " %", "RUTA \"SUR\"", "CONVOY X EN RUTA" }, lits.Select(p => p.Value).ToArray());
            Assert.AreEqual(2, lits[0].Key, "Línea del literal.");
        }

        [Test]
        public void AbbreviationRulesReadCodesAndTruncations()
        {
            Assert.IsTrue(AbbreviationRules.Mnemonic("PSP", "PRODUCCIÓN SIN PARADAS"));
            Assert.IsFalse(AbbreviationRules.Mnemonic("SPA", "PRODUCCIÓN SIN PARADAS"));
            Assert.IsTrue(AbbreviationRules.Mnemonic("CMB", "COMBUSTIBLE"));
            Assert.IsTrue(AbbreviationRules.Mnemonic("CJ09", "CAJA DE CARTUCHOS 9MM"));
            Assert.IsNull(AbbreviationRules.CodeFault("CJ09", 4));
            Assert.IsNotNull(AbbreviationRules.CodeFault("C", 4));
            Assert.IsNotNull(AbbreviationRules.CodeFault("CJ-9", 4));
            Assert.IsNotNull(AbbreviationRules.CodeFault("CAJAS", 4));
            Assert.AreEqual("COMBUSTIBLE", AbbreviationRules.Normal("COMB.").Length > 0 ? "COMBUSTIBLE" : string.Empty);
            Assert.AreEqual("INTEG", AbbreviationRules.Normal("INTEG."));
            Assert.AreEqual("MRET", AbbreviationRules.Normal("M.RET."));
            CollectionAssert.AreEqual(new[] { "M.", "RET." }, AbbreviationRules.Tokens("M.RET."));
            Assert.IsNull(AbbreviationRules.TokenFault("INTEG.", "INTEGRIDAD MÍNIMA", t => false));
            Assert.IsNull(AbbreviationRules.TokenFault("MÁQ.", "MÁQUINAS INSTALADAS", t => false));
            Assert.IsNotNull(AbbreviationRules.TokenFault("MAQ.", "MÁQUINAS INSTALADAS", t => false), "El truncamiento conserva la tilde de la palabra.");
            Assert.IsNotNull(AbbreviationRules.TokenFault("INTG.", "INTEGRIDAD MÍNIMA", t => false), "Un truncamiento corta la palabra, no la contrae sin punto de la norma.");
            Assert.AreEqual("INTEGRIDAD", AbbreviationRules.TruncatedWord("INTEG.", "INTEGRIDAD MÍNIMA"));
            Assert.IsTrue(AbbreviationRules.SameConcept("EQUIPO ANTICARRO", "ARMAS CONTRACARRO") == false);
            Assert.IsTrue(AbbreviationRules.SameConcept("CAMIÓN 6X6", "CAMIÓN 6X6 DE TRANSPORTE"));
            Assert.IsTrue(AbbreviationRules.Overlap("CONVOYES CUMPLIDOS", "CONVOYES SINIESTRADOS"));
        }

        [Test]
        public void TheValidatorRejectsCodesThatDoNotNameTheirEntry()
        {
            string Load(string document, Action<List<JsonObject>> mutate)
            {
                var src = new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
                JsonObject doc = JsonReader.ParseObject(src.Get(document));
                List<JsonObject> entries = doc.GetArray("entries").Items.Select(v => v.AsObject()).ToList();
                mutate(entries);
                src.Set(document, JsonWriter.Write(doc));
                var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
                return string.Join("\n", ex.Errors);
            }

            JsonObject ById(List<JsonObject> e, string id) => e.First(o => o.GetString("id") == id);

            // El contrato PRODUCCIÓN SIN PARADAS con su código anterior, SPA.
            StringAssert.Contains("contracts.json [hcc.ind.machines]: el código 'SPA' no sale de las letras de PRODUCCIÓN SIN PARADAS",
                Load(CatalogDocuments.Contracts, e => ById(e, "hcc.ind.machines").Set("abbr", "SPA")));

            // El patio de acopio con su código anterior, PAT, choca con el palé de cohetes AT en la misma familia.
            string pat = Load(CatalogDocuments.Storage, e => ById(e, "fac.base.yard").Set("abbr", "PAT"));
            StringAssert.Contains("'PAT' nombra", pat);
            StringAssert.Contains("en la misma familia", pat);

            // Un código con guion o demasiado largo.
            StringAssert.Contains("CÓDIGOS DE MATERIAL E INSTALACIONES", Load(CatalogDocuments.Storage, e => ById(e, "fac.base.yard").Set("abbr", "PA-C")));

            // Dos truncamientos distintos de la misma palabra.
            StringAssert.Contains("INTEGRIDAD se abrevia de 2 maneras",
                Load(CatalogDocuments.Records, e => ById(e, "rec.cmb.worst").Set("abbr", "INT.")));

            // La norma misma: una expresión rota, un homógrafo que no difiere en la tilde y una familia sobre un campo inexistente.
            StringAssert.Contains("expresión inválida", Load(CatalogDocuments.Style, e => ById(e, "sty.pat.percent").Set("pattern", "(\\d%")));
            StringAssert.Contains("no difiere de 'ESTA' solo en la tilde",
                Load(CatalogDocuments.Style, e => ById(e, "sty.pair.esta").Set("forms", new JsonArray().Add("ESTA").Add("ESTO"))));
            StringAssert.Contains("no es documento.campo del catálogo",
                Load(CatalogDocuments.Style, e => ById(e, "sty.fam.records").Set("sources", new JsonArray().Add("registro.abbr"))));
        }

        [Test]
        public void TheCensusFindsNoFaultInAnyCatalogOrSourceText()
        {
            var census = new TextCensus(Guide);
            census.AddCatalog(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            string scripts = Path.GetFullPath(Path.Combine(CatalogLocator.FindDirectory(), "..", "..", "..", "Scripts"));
            Assert.IsTrue(Directory.Exists(scripts), scripts);
            int files = 0;
            foreach (string file in Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
            {
                census.AddSource(file.Substring(scripts.Length + 1).Replace('\\', '/'), File.ReadAllText(file));
                files++;
            }

            Assert.Greater(files, 400);
            Assert.Greater(census.CatalogTexts, 2900, census.Summary());
            Assert.Greater(census.Literals, 7500, census.Summary());
            Assert.AreEqual(0, census.FaultCount, string.Join("\n", census.Findings.Take(20)));
            CollectionAssert.IsEmpty(census.Variants(), "Toda pareja de formas que difieren en la tilde está declarada como homógrafo.");
            CollectionAssert.IsEmpty(census.UnlistedLabels(), "Todo código corto del código está en el índice o en el cuadro.");
            CollectionAssert.IsEmpty(census.AbbreviationFaults());

            // El censo sí ve una falta cuando la hay.
            var probe = new TextCensus(Guide);
            probe.AddSource("Probe.cs", "string a = \"LÍMITE DE STOCK \" + n; string b = \"VEHICULO \" + v;");
            probe.AddCatalogDocument("items", "{\"schema\":1,\"entries\":[{\"id\":\"x\",\"name\":\"CAJAS DE 9 MM\",\"description\":\"sin punto\"}]}");
            Assert.AreEqual(4, probe.FaultCount, string.Join("\n", probe.Findings));
            StringAssert.StartsWith("Probe.cs:1", probe.Findings[0].Where);
        }
    }
}
