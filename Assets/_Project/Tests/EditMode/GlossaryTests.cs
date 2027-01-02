using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem.Settings;

namespace Retaguardia.Tests.EditMode
{
    /// <summary>Glosario glossary.json, lector de términos y panel AYUDA Y GLOSARIO (0.0.75).</summary>
    public sealed class GlossaryTests
    {
        private static GameCatalog _catalog;

        private static GameCatalog Catalog => _catalog ?? (_catalog = GameCatalog.Load(new DirectoryCatalogSource(CatalogLocator.FindDirectory())));

        private static GlossaryCatalog Glossary => Catalog.Glossary;

        private static InMemoryCatalogSource ProjectCopy() => new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));

        private static HelpModel Bound()
        {
            var m = new HelpModel();
            m.Bind(Glossary, null, null, null);
            return m;
        }

        private static string Hits(GlossaryMatcher m, string text)
        {
            var hits = new List<GlossaryHit>();
            m.Scan(text, hits);
            return string.Join(" | ", hits.Select(h => text.Substring(h.Start, h.Length) + "=" + h.Entry.Id));
        }

        /// <summary>Lector de referencia: todas las formas contra cada palabra, por fuerza bruta y sobre el texto plegado.</summary>
        private static List<(int start, int length, string id)> Naive(GlossaryCatalog g, string text)
        {
            var words = new List<(int start, int length, string folded)>();
            int i = 0;
            while (i < text.Length)
            {
                if (!char.IsLetterOrDigit(text[i]))
                {
                    i++;
                    continue;
                }

                int s = i;
                while (i < text.Length && char.IsLetterOrDigit(text[i])) i++;
                words.Add((s, i - s, TextFold.FoldText(text.Substring(s, i - s))));
            }

            var forms = new List<(string[] words, GlossaryEntry entry)>();
            foreach (GlossaryEntry e in g.Entries)
                foreach (string f in e.Forms)
                    forms.Add((TextFold.Words(f).ToArray(), e));
            forms = forms.OrderByDescending(f => f.words.Length).ThenBy(f => f.entry.Index).ToList();
            var result = new List<(int, int, string)>();
            int w = 0;
            while (w < words.Count)
            {
                int used = 0;
                foreach ((string[] fw, GlossaryEntry entry) in forms)
                {
                    if (w + fw.Length > words.Count) continue;
                    bool ok = true;
                    for (int k = 0; k < fw.Length && ok; k++) ok = words[w + k].folded == fw[k];
                    if (!ok) continue;
                    int end = words[w + fw.Length - 1].start + words[w + fw.Length - 1].length;
                    result.Add((words[w].start, end - words[w].start, entry.Id));
                    used = fw.Length;
                    break;
                }

                w += used > 0 ? used : 1;
            }

            return result;
        }

        // ------------------------------------------------------------ Catálogo

        [Test]
        public void TheGlossaryCoversEveryTabWithItsSectionAndDerivesTheCatalogCards()
        {
            Assert.IsTrue(Catalog.HasGlossary);
            GlossaryCatalog g = Glossary;
            Assert.AreEqual(10, g.Sections.Count, "Nueve secciones de pestaña y, desde 0.0.94, ABREVIATURAS Y CÓDIGOS.");
            Assert.AreEqual(115, g.Terms, "Términos redactados en glossary.json (desde 0.0.83, CÓDIGO DE CAMPAÑA y CAMPAÑA APARTADA; desde 0.0.85, FICHA TÉCNICA; desde 0.0.86, PLAN DE APERTURA; desde 0.0.92, PARTE y RÉGIMEN DE AUSENCIA; desde 0.0.93, PARTE DE MIGRACIÓN y COPIA DE ORIGEN; desde 0.0.94, NORMA DE REDACCIÓN y CUADRO DE ABREVIATURAS; desde 0.0.95, ESCENARIO DE CAMPAÑA y ORDEN DE OPERACIONES).");
            Assert.AreEqual(291, g.Cards, "153 fichas de veintiuna tablas del catálogo y, desde 0.0.94, 135 del cuadro de abreviaturas (138 desde 0.0.95, con ESD, DSV y CRT).");
            Assert.AreEqual(g.Terms + g.Cards, g.Entries.Count);
            for (int i = 0; i < g.Entries.Count; i++) Assert.AreEqual(i, g.Entries[i].Index);
            foreach (SettingDefinition d in Catalog.Settings.Where(s => s.Id.StartsWith("set.key.tab.", StringComparison.Ordinal)))
            {
                string tab = d.Id.Substring("set.key.tab.".Length);
                Assert.IsNotNull(g.SectionForTab(tab), "Pestaña sin sección de ayuda: " + tab);
            }

            foreach (CommandTab tab in Enum.GetValues(typeof(CommandTab)))
                Assert.IsNotNull(g.SectionForTab(HelpModel.TabKey(tab)), tab.ToString());
            Assert.AreEqual("glo.sec.logistics", g.SectionForTab("map").Id, "MAPA comparte la sección de LOGÍSTICA.");
            Assert.AreEqual("glo.sec.archive", g.SectionForTab("honours").Id);

            // Fichas derivadas: la de un artículo remite a EXISTENCIAS y lee su existencia en Base Central.
            GlossaryEntry rations = g.CardOf(GlossaryTable.Items, "res.rations");
            Assert.IsNotNull(rations);
            Assert.AreEqual("glo.items.res.rations", rations.Id);
            Assert.IsTrue(rations.Derived);
            Assert.AreEqual("glo.stock", rations.Parent.Id);
            Assert.IsTrue(rations.Parent.Children.Contains(rations));
            Assert.AreEqual("stock:res.rations", rations.Readings[0].Gauge);
            GlossaryEntry north = g.CardOf(GlossaryTable.Sectors, "sec.north_bridge");
            Assert.AreEqual("PN", north.Headword);
            CollectionAssert.AreEqual(new[] { "integrity:sec.north_bridge", "endurance:sec.north_bridge" }, north.Readings.Select(r => r.Gauge).ToArray());
            Assert.AreEqual("TRC BAJO", g.CardOf(GlossaryTable.Endurance, "trc.low").Headword, "Los niveles ambiguos llevan su calificativo.");

            // Las colisiones se resuelven por precedencia y quedan anotadas: el sector se queda la sigla de su puesto.
            Assert.AreEqual(8, g.Ceded.Count, "Desde 0.0.94 PAT, POL y PMO ya no se repiten (patio PAC, polvorín PVN, patrulla motorizada PTM): " + string.Join("\n", g.Ceded));
            Assert.IsTrue(g.Ceded.Any(c => c.Contains("'PN' DE glo.nodes.node.outpost_pn CEDIDA A glo.sectors.sec.north_bridge")));
            Assert.IsTrue(g.Ceded.Any(c => c.Contains("'MASA' DE glo.infected.inf.mass CEDIDA A glo.mass")), "MASA en los partes es el tamaño del grupo.");

            // Cuadro de abreviaturas (0.0.94): sección general sin pestaña, un código por ficha, sin reclamar el significado.
            GlossarySection abbr = g.Sections.Single(x => x.Id == "glo.sec.abbr");
            Assert.IsTrue(abbr.General);
            Assert.AreEqual(2, abbr.Terms);
            Assert.AreEqual(138, abbr.Cards, "Desde 0.0.95, con los códigos de escenario ESD, DSV y CRT.");
            GlossaryEntry amx = abbr.Entries.Single(e => e.Headword == "AMX");
            Assert.AreEqual("ALERTA MÁXIMA EN EL PERÍMETRO", amx.Title);
            Assert.AreEqual("Orden ejecutiva del mando.", amx.Text);
            CollectionAssert.AreEqual(new[] { "AMX" }, amx.Forms.ToArray(), "El significado es prosa, no forma del glosario.");
            Assert.AreEqual("glo.abbrtable", amx.Parent.Id);
            Assert.IsTrue(amx.Parent.Children.Contains(amx), "La ficha cuelga del término CUADRO DE ABREVIATURAS y ATRÁS vuelve a él.");
            CollectionAssert.AreEqual(new[] { amx.Parent }, amx.SeeAlso.ToArray());
            Assert.AreEqual("Leyenda de una serie de la pestaña TENDENCIAS.", abbr.Entries.Single(e => e.Headword == "M.RET.").Text);
            Assert.IsFalse(abbr.Entries.Any(e => e.Headword == "CAJAS"), "De las familias de abreviaturas solo entran los truncamientos.");
            Assert.IsFalse(abbr.Entries.Any(e => e.Headword == "TRC"), "TRC tiene término propio: no se repite en el cuadro.");
            Assert.AreEqual(GlossaryTable.Abbreviations, amx.Table);
            var owners = new Dictionary<string, string>();
            foreach (GlossaryEntry e in g.Entries)
                foreach (string f in e.Forms)
                {
                    string key = GlossaryCatalog.FormKey(f);
                    Assert.IsFalse(owners.ContainsKey(key), "Forma con dos dueños: " + f);
                    owners[key] = e.Id;
                }

            Assert.AreEqual(g.Forms, owners.Count);
        }

        [Test]
        public void TheValidatorRejectsBrokenGlossaryData()
        {
            void Expect(string fragment, Action<List<JsonObject>> mutate)
            {
                InMemoryCatalogSource src = ProjectCopy();
                JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Glossary));
                List<JsonObject> entries = doc.GetArray("entries").Items.Select(v => v.AsObject()).ToList();
                mutate(entries);
                var array = new JsonArray();
                foreach (JsonObject o in entries) array.Add(o);
                doc.Set("entries", array);
                src.Set(CatalogDocuments.Glossary, JsonWriter.Write(doc));
                var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
                StringAssert.Contains(fragment, ex.Message);
            }

            JsonObject ById(List<JsonObject> e, string id) => e.First(o => o.GetString("id") == id);
            JsonArray Of(params string[] items)
            {
                var a = new JsonArray();
                foreach (string s in items) a.Add(s);
                return a;
            }

            Expect("la forma 'INTEGRIDAD' ya es de", e => ById(e, "glo.trc").Set("aliases", Of("INTEGRIDAD")));
            Expect("artículo desconocido", e => ById(e, "glo.rationing").Set("gauge", "stock:res.unobtainium"));
            Expect("sector desconocido", e => ById(e, "glo.trc").Set("gauge", "endurance:sec.atlantis"));
            Expect("serie de tendencia desconocida 'trd.no'", e => ById(e, "glo.trc").Set("trend", "trd.no"));
            Expect("remisión a sí mismo", e => ById(e, "glo.trc").Set("seeAlso", Of("glo.trc")));
            Expect("remisión a término desconocido 'glo.sec.front'", e => ById(e, "glo.trc").Set("seeAlso", Of("glo.sec.front")));
            Expect("la pestaña 'map' no tiene sección de ayuda", e => ById(e, "glo.sec.logistics").Set("tabs", Of("logistics")));
            Expect("ya es de la sección", e => ById(e, "glo.sec.trends").Set("tabs", Of("trends", "front")));
            Expect("pestaña desconocida 'radar'", e => ById(e, "glo.sec.trends").Set("tabs", Of("trends", "radar")));
            Expect("la tabla Items ya la deriva glo.src.lines", e => ById(e, "glo.src.lines").Set("table", "Items"));
            Expect("sin calificativo, el nombre tiene que reconocerse solo", e => ById(e, "glo.src.fatigue").Remove("qualifier"));
            Expect("forma inservible '9'", e => ById(e, "glo.trc").Set("aliases", Of("9")));
            Expect("lectura sin indicador", e => ById(e, "glo.contact").Set("reading", "CONTACTOS"));
            Expect("la definición pasa de", e => ById(e, "glo.contact").Set("description", new string('X', 701)));
        }

        // ------------------------------------------------------------ Lector

        [Test]
        public void TheMatcherTakesTheLongestFormWithoutOverlapsIgnoringCaseAndAccents()
        {
            var m = new GlossaryMatcher(Glossary);
            Assert.AreEqual(Glossary.Forms, m.FormCount);
            Assert.AreEqual("TRC BAJO=glo.endurance.trc.low | CE=glo.sectors.sec.east_containment", Hits(m, "TRC BAJO EN CE."));
            Assert.AreEqual("trc=glo.trc | ce=glo.sectors.sec.east_containment", Hits(m, "trc de ce"), "Sin el nivel, la sigla del término.");
            Assert.AreEqual("tiempo restante de combate=glo.trc", Hits(m, "tiempo restante de combate"));
            Assert.AreEqual("ÍNTEGRIDAD=glo.integrity", Hits(m, "ÍNTEGRIDAD"), "El acento sobra en el parte, no en la ficha.");
            Assert.AreEqual("integridad=glo.integrity", Hits(m, "integridad"), "Sin mayúsculas.");
            Assert.AreEqual("PERIMETRO=glo.perimeter", Hits(m, "PERIMETRO"), "Sin acentos.");
            Assert.AreEqual("MASA=glo.mass | CAMINANTES=glo.infected.inf.walker", Hits(m, "MASA DE 20 CAMINANTES ABATIDO"));
            Assert.AreEqual("AMT=glo.squads.sqd.mg | CE=glo.sectors.sec.east_containment", Hits(m, "PROVEEDOR DE AMT-2/CE"), "Guiones y barras separan palabras.");
            Assert.AreEqual(string.Empty, Hits(m, "CEX TRCX PNX BCZ"), "Solo palabras enteras.");
            Assert.AreEqual(string.Empty, Hits(m, string.Empty));
            Assert.AreEqual(string.Empty, Hits(m, null));
            var terms = new List<GlossaryEntry>();
            Assert.AreEqual(2, m.Terms("CE, CE, CE Y TRC", terms));
            CollectionAssert.AreEqual(new[] { "glo.sectors.sec.east_containment", "glo.trc" }, terms.Select(t => t.Id).ToArray(), "Distintas y en orden de aparición.");
            Assert.IsTrue(m.Mentions("TRC BAJO EN CE", Glossary.Get("glo.endurance.trc.low")));
            Assert.IsFalse(m.Mentions("TRC BAJO EN CE", Glossary.Get("glo.trc")), "TRC BAJO se lee entero: no menciona TRC a secas.");
        }

        [Test]
        public void TheMatcherAgreesWithTheBruteForceReferenceOnTheTrafficOfACampaign()
        {
            GameManager g = GameComposition.CreateGame(TestGames.Config(), null, Catalog);
            try
            {
                g.Start();
                g.Step(480L * g.Config.TicksPerSecond);
                var m = new GlossaryMatcher(Glossary);
                var hits = new List<GlossaryHit>();
                int compared = 0, found = 0;
                for (int i = 0; i < g.Log.Count; i++)
                {
                    string text = g.Log[i].Message;
                    hits.Clear();
                    m.Scan(text, hits);
                    List<(int start, int length, string id)> expect = Naive(Glossary, text);
                    CollectionAssert.AreEqual(expect.Select(x => x.start + ":" + x.length + ":" + x.id).ToArray(),
                        hits.Select(h => h.Start + ":" + h.Length + ":" + h.Entry.Id).ToArray(), text);
                    compared++;
                    found += hits.Count;
                }

                Assert.Greater(compared, 60);
                Assert.Greater(found, compared / 2, "El tráfico de una campaña nombra términos en casi cada parte.");
            }
            finally
            {
                g.Dispose();
            }
        }

        [Test]
        public void ScanningAllocatesNothingOnceWarm()
        {
            var m = new GlossaryMatcher(Glossary);
            var hits = new List<GlossaryHit>(64);
            const string text = "MANDO DEL PERÍMETRO | CE: CONTACTO A CORTA DISTANCIA EN LIENZO DEL MURO. MASA DE 21 CAMINANTES ABATIDO. TRC BAJO; INTEGRIDAD 64 %. BAJAS: SDO. 1.º LEÓN VARGAS, F. (PROVEEDOR DE AMT-2/CE) HERIDO.";
            m.Scan(text, hits);
            int n = hits.Count;
            Assert.Greater(n, 6);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 5000; i++)
            {
                hits.Clear();
                m.Scan(text, hits);
            }

            Assert.Less(GC.GetAllocatedBytesForCurrentThread() - before, 64, "El lector no asigna memoria por texto.");
            Assert.AreEqual(n, hits.Count);
        }

        // ------------------------------------------------------------ Ayuda

        [Test]
        public void TheSearchRanksTheExactWordThenPrefixesThenFormsThenDefinitions()
        {
            HelpModel h = Bound();
            h.Show();
            h.SetQuery("trc");
            Assert.AreEqual(HelpList.Search, h.List);
            Assert.AreEqual("glo.trc", h.Rows[0].Entry.Id, "La voz exacta primero.");
            Assert.IsTrue(h.Rows.Skip(1).Take(5).All(r => r.Entry.Id.StartsWith("glo.endurance.", StringComparison.Ordinal)), "Después las formas que empiezan por la búsqueda.");
            h.SetQuery("Tiempo restánte");
            Assert.AreEqual("glo.trc", h.Rows[0].Entry.Id, "Sin mayúsculas ni acentos, por el título.");
            h.SetQuery("solidez");
            Assert.Greater(h.Results, 0);
            Assert.IsTrue(h.Rows.Any(r => r.Entry.Id == "glo.integrity"));
            foreach (HelpRow r in h.Rows) Assert.AreEqual(3, h.Score(r.Entry, "SOLIDEZ", new[] { "SOLIDEZ" }), r.Entry.Id + ": solo la definición la nombra.");
            h.SetQuery("convoy");
            Assert.AreEqual("glo.convoy", h.Rows[0].Entry.Id);
            int[] scores = h.Rows.Select(r => h.Score(r.Entry, "CONVOY", new[] { "CONVOY" })).ToArray();
            Assert.AreEqual(0, scores[0]);
            Assert.IsTrue(scores.All(x => x >= 0));
            CollectionAssert.IsOrdered(scores, "Las filas van por prioridad.");
            h.SetQuery("xqzw");
            Assert.AreEqual(0, h.Rows.Count);
            StringAssert.EndsWith("SIN RESULTADOS", h.ListHeader);
            h.SetQuery("de");
            Assert.LessOrEqual(h.Rows.Count, HelpModel.MaxResults);
            StringAssert.Contains("SE MUESTRAN " + HelpModel.MaxResults, h.ListHeader);
            h.SetQuery(string.Empty);
            Assert.AreEqual(HelpList.Section, h.List);
        }

        [Test]
        public void TheHelpOpensOnTheTabSectionAndReadsTheTermsOfThePart()
        {
            HelpModel h = Bound();
            h.OpenFor(CommandTab.Map, "CONVOY 3 SALE DE BC HACIA CE CON 40 CAJAS DE C09.", "EN EL PARTE #12:");
            Assert.IsTrue(h.Open);
            Assert.AreEqual("glo.sec.logistics", h.Sections[h.TabSection].Id);
            CollectionAssert.AreEqual(new[] { "glo.convoy", "glo.nodes.node.base", "glo.sectors.sec.east_containment", "glo.items.ammo.9mm" },
                h.Context.Select(e => e.Id).ToArray());
            Assert.AreEqual("glo.convoy", h.Selected.Id, "Se abre sobre el primer término del parte.");
            Assert.AreEqual("EN EL PARTE #12:", h.ContextLabel);
            StringAssert.StartsWith("AYUDA DE LA PESTAÑA MAPA: LOGÍSTICA Y RUTAS", h.Header);
            Assert.IsTrue(h.Rows.Any(r => r.InContext), "La lista marca los términos del parte.");
            Assert.AreEqual("CONVOY", h.DetailHeadword);
            StringAssert.StartsWith("SE RECONOCE EN LOS PARTES COMO CONVOY", h.DetailForms);

            h.OpenFor(CommandTab.Honours, string.Empty, "EN LA AYUDA A LA VISTA:");
            Assert.AreEqual("glo.sec.archive", h.Section.Id);
            Assert.IsNull(h.Selected);
            Assert.AreEqual("SECCIÓN DEL GLOSARIO", h.DetailKind);
            Assert.AreEqual(h.Section.Description, h.DetailText);
            Assert.AreEqual(string.Empty, h.ContextLabel);
            Assert.AreEqual(h.Section.Entries.Count, h.Rows.Count);

            // Sin glosario en el catálogo, el panel abre vacío y lo dice.
            var empty = new HelpModel();
            empty.Bind(GlossaryCatalog.Empty, null, null, null);
            empty.OpenFor(CommandTab.Front, "TRC BAJO EN CE", "EN EL PARTE #1:");
            Assert.AreEqual(0, empty.Rows.Count);
            Assert.AreEqual("SIN GLOSARIO", empty.Header);
            Assert.AreEqual("GLOSARIO NO DISPONIBLE EN ESTE CATÁLOGO", empty.ListHeader);
        }

        [Test]
        public void SeeAlsoLinksKeepAHistoryAndBackReturnsAlongIt()
        {
            HelpModel h = Bound();
            h.OpenFor(CommandTab.Front, "TRC BAJO EN CE", "EN EL PARTE #1:");
            Assert.AreEqual("glo.endurance.trc.low", h.Selected.Id);
            Assert.AreEqual("glo.trc", h.Links[0].Id, "La ficha derivada remite a su término.");
            Assert.IsFalse(h.CanBack);
            h.Follow(h.Links[0]);
            Assert.AreEqual("glo.trc", h.Selected.Id);
            Assert.IsTrue(h.Links.Any(l => l.Id == "glo.alert"), "Véase del término.");
            Assert.AreEqual(5, h.Links.Count(l => l.Id.StartsWith("glo.endurance.", StringComparison.Ordinal)), "Y sus fichas derivadas.");
            h.Follow(h.Links.First(l => l.Id == "glo.alert"));
            Assert.AreEqual("glo.alert", h.Selected.Id);
            Assert.IsTrue(h.Back());
            Assert.AreEqual("glo.trc", h.Selected.Id);
            Assert.IsTrue(h.Back());
            Assert.AreEqual("glo.endurance.trc.low", h.Selected.Id);
            Assert.IsFalse(h.Back());
            Assert.IsFalse(h.CanBack);

            // Elegir en la lista no apila; el historial tiene tope.
            h.Select("glo.convoy");
            Assert.IsFalse(h.CanBack);
            GlossaryEntry[] chain = Glossary.Entries.Take(HelpModel.MaxHistory + 5).ToArray();
            foreach (GlossaryEntry e in chain) h.Follow(e);
            int backs = 0;
            while (h.Back()) backs++;
            Assert.AreEqual(HelpModel.MaxHistory, backs);

            // Todas las remisiones del glosario llevan a fichas que existen y no a sí mismas.
            foreach (GlossaryEntry e in Glossary.Entries)
            {
                foreach (GlossaryEntry s in e.SeeAlso) Assert.AreNotSame(e, s, e.Id);
                if (e.Derived) Assert.IsNotNull(e.Parent, e.Id);
            }
        }

        [Test]
        public void LiveReadingsTrendsAndRadioMentionsReadTheComposedGame()
        {
            GameManager g = GameComposition.CreateGame(TestGames.Config(), null, Catalog);
            try
            {
                g.Start();
                g.Step(130L * g.Config.TicksPerSecond);
                var cc = new CommandCenterModel();
                cc.RefreshSlow(g, null, null);
                HelpModel h = cc.Help;
                Assert.IsNotNull(h.Matcher, "El refresco lento enlaza el glosario aunque el panel esté cerrado.");
                Assert.AreSame(Glossary, h.Glossary);

                // Toda lectura del glosario resuelve su indicador en la partida compuesta.
                foreach (GlossaryEntry e in Glossary.Entries)
                    foreach (GlossaryReading r in e.Readings)
                        Assert.IsTrue(g.Context.Gauges.TryResolve(r.Gauge, out _), e.Id + ": " + r.Gauge);

                h.OpenFor(CommandTab.Front, "TIEMPO RESTANTE DE COMBATE", "EN LA AYUDA A LA VISTA:");
                Assert.AreEqual("glo.trc", h.Selected.Id);
                Assert.AreEqual(1, h.Readings.Count);
                HelpReading reading = h.Readings[0];
                Assert.IsTrue(reading.Resolved);
                Assert.AreEqual("SECTOR MÁS EXPUESTO", reading.Label);
                Assert.AreEqual(HelpModel.FormatReading(reading.Definition, g.Context.Gauges.Read("cmb.endurance.worst")), reading.Value);
                Assert.IsTrue(h.HasTrend);
                StringAssert.StartsWith("SERIE TRC · ", h.TrendLine);
                StringAssert.Contains("ÚLTIMA MUESTRA", h.TrendLine);

                h.Select("glo.items.res.rations");
                Assert.AreEqual(HelpModel.FormatReading(h.Readings[0].Definition, g.Context.Gauges.Read("stock:res.rations")), h.Readings[0].Value);
                StringAssert.EndsWith(" RAC", h.Readings[0].Value, "Las piezas se cuentan por su abreviatura.");

                // Menciones: el lector cuenta los partes retenidos que nombran la ficha y apunta el último.
                h.Select("glo.perimeter");
                Assert.Greater(h.RadioCount, 0, h.RadioLine);
                Assert.IsTrue(g.Log.TryFind(h.RadioLast, out LogEntry last));
                Assert.IsTrue(h.Matcher.Mentions(last.Message, h.Selected));
                int expected = 0;
                for (int i = 0; i < g.Log.Count; i++)
                    if (h.Matcher.Mentions(g.Log[i].Message, h.Selected)) expected++;
                Assert.AreEqual(expected, h.RadioCount);
                StringAssert.StartsWith("NOMBRADO EN " + expected + " DE " + g.Log.Count + " PARTES RETENIDOS", h.RadioLine);

                // Con la partida en marcha, solo se leen los partes nuevos y la cuenta sigue al registro.
                g.Step(60L * g.Config.TicksPerSecond);
                h.RefreshLive();
                expected = 0;
                for (int i = 0; i < g.Log.Count; i++)
                    if (h.Matcher.Mentions(g.Log[i].Message, h.Selected)) expected++;
                Assert.AreEqual(expected, h.RadioCount);

                // Sin cambios, el refresco en vivo no rehace la lista ni asigna memoria.
                h.Select("glo.trc");
                h.RefreshLive();
                int rebuilds = h.Rebuilds;
                int revision = h.Revision;
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 2000; i++) h.RefreshLive();
                Assert.Less(GC.GetAllocatedBytesForCurrentThread() - before, 256);
                Assert.AreEqual(rebuilds, h.Rebuilds);
                Assert.AreEqual(revision, h.Revision);
            }
            finally
            {
                g.Dispose();
            }
        }

        [Test]
        public void ReadingsFormatWithTheirUnitAndCompactLargeFigures()
        {
            var pct = new GlossaryReading("X", "x", "%", 0, 100);
            Assert.AreEqual("89 %", HelpModel.FormatReading(pct, 0.894));
            var adaptive = new GlossaryReading("X", "x", "KG", -1, 1);
            Assert.AreEqual("12.3 K KG", HelpModel.FormatReading(adaptive, 12345));
            Assert.AreEqual("2.50 M KG", HelpModel.FormatReading(adaptive, 2.5e6));
            Assert.AreEqual("640 KG", HelpModel.FormatReading(adaptive, 640));
            Assert.AreEqual("12.5 KG", HelpModel.FormatReading(adaptive, 12.5));
            Assert.AreEqual("0.50 KG", HelpModel.FormatReading(adaptive, 0.5));
            Assert.AreEqual(TrendFormat.NoData, HelpModel.FormatReading(adaptive, double.NaN));
            var hours = new GlossaryReading("X", "x", "H", 0, 1);
            Assert.AreEqual("SIN CONSUMO", HelpModel.FormatReading(hours, double.PositiveInfinity));
            Assert.AreEqual("34 H", HelpModel.FormatReading(hours, 34.2));
        }

        [Test]
        public void TheHelpKeyIsHAndEscapeClearsTheSearchBeforeClosing()
        {
            SettingDefinition help = Catalog.Settings.First(d => d.Id == SettingIds.HelpKey);
            Assert.AreEqual("H", help.DefaultValue);
            Assert.AreEqual("AYUDA Y GLOSARIO", help.Name);
            Assert.IsTrue(ShortcutMap.TryAction(SettingIds.HelpKey, out ShortcutAction action, out _));
            Assert.AreEqual(ShortcutAction.Help, action);

            HelpModel h = Bound();
            Assert.IsFalse(h.OfferKey("Escape"), "Cerrado, ESC no es del panel.");
            h.OpenFor(CommandTab.Front, "TRC BAJO EN CE", "EN EL PARTE #1:");
            h.Follow(Glossary.Get("glo.trc"));
            Assert.IsTrue(h.OfferKey("Backspace"));
            Assert.AreEqual("glo.endurance.trc.low", h.Selected.Id, "RETROCESO vuelve a la ficha anterior.");
            h.SetQuery("convoy");
            Assert.IsTrue(h.OfferKey("Escape"));
            Assert.IsTrue(h.Open, "El primer ESC borra la búsqueda.");
            Assert.AreEqual(string.Empty, h.Query);
            Assert.IsTrue(h.OfferKey("Escape"));
            Assert.IsFalse(h.Open);
            Assert.IsFalse(h.OfferKey("H"));
        }
    }
}
