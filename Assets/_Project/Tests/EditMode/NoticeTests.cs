using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Events;
using Retaguardia.Core.Json;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Presentation;
using Retaguardia.Progression.Incidents;
using Retaguardia.Progression.Prestige;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem.Settings;

namespace Retaguardia.Tests.EditMode
{
    /// <summary>Bandeja de avisos (0.0.77): notices.json, novedades del bus, sondas de estado, lectura, archivo y tope.</summary>
    public sealed class NoticeTests
    {
        private static GameCatalog _catalog;

        private static GameCatalog Catalog => _catalog ?? (_catalog = GameCatalog.Load(new DirectoryCatalogSource(CatalogLocator.FindDirectory())));

        private static InMemoryCatalogSource ProjectCopy() => new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));

        private GameManager _game;
        private NoticeTrayModel _tray;

        [SetUp]
        public void SetUp()
        {
            _game = GameComposition.CreateGame(TestGames.Config(), null, Catalog);
            _game.Start();
            _tray = new NoticeTrayModel();
            _tray.Refresh(_game);
        }

        [TearDown]
        public void TearDown() => _game?.Dispose();

        /// <summary>Avanza minutos de campaña (un segundo real a X1 es un minuto) leyendo la bandeja en cada uno.</summary>
        private void Minutes(int n)
        {
            long tps = _game.Config.TicksPerSecond;
            for (int i = 0; i < n; i++)
            {
                _game.Step(tps);
                _tray.Refresh(_game);
            }
        }

        private IEnumerable<NoticeRow> Of(string source) => _tray.All.Where(r => r.Kind.Source == source);

        [Test]
        public void TheCatalogDefinesOneKindPerSourceInPrecedenceOrder()
        {
            NoticeCatalog c = Catalog.Notices;
            Assert.IsTrue(Catalog.HasNotices);
            Assert.AreEqual(13, c.Count);
            Assert.AreEqual(NoticeSources.All.Length, c.Count);
            foreach (string source in NoticeSources.All) Assert.IsNotNull(c.OfSource(source), source);
            for (int i = 1; i < c.Count; i++) Assert.Less(c.Kinds[i - 1].Order, c.Kinds[i].Order);
            Assert.AreEqual("ntc.integrity", c.Kinds[0].Id, "La falta de integridad del estado encabeza la bandeja (0.0.89).");
            Assert.IsTrue(c.Kinds[0].Urgent);
            Assert.AreEqual("ntc.incident", c.Kinds[1].Id);
            Assert.IsTrue(c.Kinds[1].Urgent);
            Assert.AreEqual(6, c.OfSource(NoticeSources.ContractDue).Lead);
            Assert.AreEqual(60, c.OfSource(NoticeSources.Waste).Coalesce);
            foreach (NoticeDefinition d in c.Kinds)
            {
                Assert.IsNotNull(InstructionModel.TabOf(d.Tab), d.Id);
                if (NoticeSources.IsHeld(d.Source)) Assert.AreEqual(0, d.Coalesce, d.Id);
            }

            Assert.IsTrue(c.TryGet("ntc.waste", out NoticeDefinition waste));
            Assert.AreSame(c.OfSource(NoticeSources.Waste), waste);
        }

        [Test]
        public void TheValidatorRejectsBrokenNoticeData()
        {
            void Expect(string fragment, Action<List<JsonObject>> mutate)
            {
                InMemoryCatalogSource src = ProjectCopy();
                JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Notices));
                List<JsonObject> entries = doc.GetArray("entries").Items.Select(v => v.AsObject()).ToList();
                mutate(entries);
                var array = new JsonArray();
                foreach (JsonObject o in entries) array.Add(o);
                doc.Set("entries", array);
                src.Set(CatalogDocuments.Notices, JsonWriter.Write(doc));
                var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
                StringAssert.Contains(fragment, ex.Message);
            }

            JsonObject ById(List<JsonObject> e, string id) => e.First(o => o.GetString("id") == id);

            Expect("el orden 10 ya es de ntc.incident", e => ById(e, "ntc.waste").Set("order", 10));
            Expect("fuente desconocida 'radio'", e => ById(e, "ntc.waste").Set("source", "radio"));
            Expect("la fuente 'waste' ya es de", e => ById(e, "ntc.storage").Set("source", "waste"));
            Expect("pestaña desconocida 'armory'", e => ById(e, "ntc.unlock").Set("tab", "armory"));
            Expect("falta el titular", e => ById(e, "ntc.unlock").Set("title", ""));
            Expect("falta la descripción", e => ById(e, "ntc.unlock").Set("description", ""));
            Expect("un aviso de estado no se agrupa", e => ById(e, "ntc.incident").Set("coalesce", 30));
            Expect("antelación de 1 a 72 horas", e => ById(e, "ntc.contract.due").Set("lead", 0));
            Expect("solo el aviso de plazo lleva antelación", e => ById(e, "ntc.unlock").Set("lead", 4));
            Expect("llave sin cerrar en el titular", e => ById(e, "ntc.unlock").Set("title", "AUTORIZACIÓN {name"));
            Expect("la marca {when} no es de la fuente 'unlock'", e => ById(e, "ntc.unlock").Set("title", "AUTORIZACIÓN {name} {when}"));
        }

        [Test]
        public void TitlesFillTheirMarksAndLeaveUnknownOnesEmpty()
        {
            Assert.AreEqual("PÉRDIDAS DE CHATARRA: 12.5 kg (ALMACÉN LLENO)",
                NoticeTrayModel.Format("PÉRDIDAS DE {name}: {amount} {unit} ({detail})", "CHATARRA", "ALMACÉN LLENO", null, "12.5", "kg"));
            Assert.AreEqual("X  Y", NoticeTrayModel.Format("X {zzz} Y"));
            Assert.AreEqual("A {b", NoticeTrayModel.Format("A {b"));
            Assert.AreEqual("D+1 06:05", NoticeTrayModel.When(1440 + 365));
            Assert.AreEqual("1250", NoticeTrayModel.Number(1250.4));
            Assert.AreEqual("12.5", NoticeTrayModel.Number(12.5));
            Assert.AreEqual("3", NoticeTrayModel.Number(3));
        }

        /// <summary>El titular como lo componía la bandeja hasta la 0.0.95: cada marca recortada en una cadena.</summary>
        private static string FormatBefore(string template, string name = null, string detail = null, string n = null, string amount = null,
            string unit = null, string when = null, string left = null)
        {
            var sb = new System.Text.StringBuilder(template.Length + 32);
            int i = 0;
            while (i < template.Length)
            {
                char c = template[i];
                if (c != '{')
                {
                    sb.Append(c);
                    i++;
                    continue;
                }

                int close = template.IndexOf('}', i + 1);
                if (close < 0)
                {
                    sb.Append(template, i, template.Length - i);
                    break;
                }

                switch (template.Substring(i + 1, close - i - 1))
                {
                    case "name": sb.Append(name); break;
                    case "detail": sb.Append(detail); break;
                    case "n": sb.Append(n); break;
                    case "amount": sb.Append(amount); break;
                    case "unit": sb.Append(unit); break;
                    case "when": sb.Append(when); break;
                    case "left": sb.Append(left); break;
                }

                i = close + 1;
            }

            return sb.ToString();
        }

        /// <summary>La hora como la concatenaba la bandeja hasta la 0.0.95.</summary>
        private static string WhenBefore(long minute)
        {
            long day = Math.Max(0, minute) / 1440;
            long m = Math.Max(0, minute) % 1440;
            return "D+" + day.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + (m / 60).ToString("00", System.Globalization.CultureInfo.InvariantCulture)
                   + ":" + (m % 60).ToString("00", System.Globalization.CultureInfo.InvariantCulture);
        }

        private static long SizeOf(string text) => string.IsNullOrEmpty(text) ? 0 : (22 + 2 * text.Length + 7) / 8 * 8;

        /// <summary>Lo que puede asignar un texto de un barrido: su cadena si cambió de texto; si dice lo mismo, es la misma.</summary>
        private static long Changed(string was, string now, int minute)
        {
            if (!string.Equals(was, now, StringComparison.Ordinal)) return SizeOf(now);
            Assert.AreSame(was, now, "minuto " + minute + ": «" + now + "» dice lo mismo y conserva su cadena");
            return 0;
        }

        /// <summary>
        /// Los titulares (0.0.95: las marcas se comparan en el propio titular, en un búfer reutilizado) y la hora dicen lo que
        /// decían, con marcas repetidas, vacías, sin cerrar, dobles, en mayúsculas, con espacios o casi iguales a una marca, y
        /// horas de minutos negativos a años; y cada uno asigna solo la cadena que devuelve.
        /// </summary>
        [Test]
        public void TitlesAndTimesReadAsTheyAlwaysDidWithoutCuttingTheirMarks()
        {
            var templates = new[]
            {
                "", "{", "}", "{}", "{name}", "{name", "a{name}b{detail}c", "{n}{amount}{unit}{when}{left}", "{{name}}", "{name}}", "{NAME}",
                "{nam}", "{names}", "{ name}", "x{left}", "{detail}{zzz}{unit}", "ÁÉ {when} Ñ", "{n}{n}", "{amountx}", "{unit", "}{name}{",
                "OBRA ASEQUIBLE: {name} NIVEL {n}", "PÉRDIDAS DE {name}: {amount} {unit} ({detail})", "{left}{when}{unit}{amount}{n}{detail}{name}",
            };
            var values = new[] { null, string.Empty, "N", "DETALLE", "1", "12.5", "kg", "D+1 06:05", "3" };
            System.Globalization.CultureInfo before = System.Globalization.CultureInfo.CurrentCulture;
            long spent = 0, expected = 0;
            int compared = 0;
            try
            {
                foreach (string culture in new[] { "", "de-CH", "ar-SA", "fa-IR" })
                {
                    System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo(culture);
                    for (int t = 0; t < templates.Length; t++)
                    {
                        for (int v = 0; v < values.Length; v++)
                        {
                            string a = values[v], b = values[(v + 3) % values.Length], c = values[(v + 5) % values.Length];
                            string old = FormatBefore(templates[t], a, b, c, b, a, c, b);
                            NoticeTrayModel.Format(templates[t], a, b, c, b, a, c, b);
                            long b0 = GC.GetAllocatedBytesForCurrentThread();
                            string now = NoticeTrayModel.Format(templates[t], a, b, c, b, a, c, b);
                            spent += GC.GetAllocatedBytesForCurrentThread() - b0;
                            expected += SizeOf(now);
                            Assert.AreEqual(old, now, templates[t]);
                            compared++;
                        }
                    }

                    foreach (long minute in new long[] { -1440, -5, -1, 0, 1, 59, 60, 61, 599, 600, 1439, 1440, 1440 + 365, 14399, 14400, 143999, 144000, 1439999, 52559999, 525600000 })
                    {
                        for (long m = minute; m < minute + 3; m++)
                        {
                            string old = WhenBefore(m);
                            NoticeTrayModel.When(m);
                            long b0 = GC.GetAllocatedBytesForCurrentThread();
                            string now = NoticeTrayModel.When(m);
                            spent += GC.GetAllocatedBytesForCurrentThread() - b0;
                            expected += SizeOf(now);
                            Assert.AreEqual(old, now, m.ToString(System.Globalization.CultureInfo.InvariantCulture));
                            Assert.AreEqual(old, NoticeTrayModel.AppendWhen(new System.Text.StringBuilder("X "), m).ToString().Substring(2));
                            compared++;
                        }
                    }
                }
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentCulture = before;
            }

            Assert.Greater(compared, 1000);
            Assert.AreEqual(expected, spent, "Solo la cadena que devuelven.");
        }

        /// <summary>
        /// Una obra que se puede pagar un minuto y al siguiente no (a cadencia alta, a cada barrido) reabre su aviso sin
        /// rehacer el titular, que conserva su cadena (0.0.95); el estado, el rótulo y la cabecera dicen lo que decía la
        /// concatenación de antes, y cada barrido asigna solo las cadenas de los textos que cambian.
        /// </summary>
        [Test]
        public void AWorkThatComesAndGoesKeepsItsTitleAndEachSweepAllocatesOnlyTheTextsThatChange()
        {
            var upgrades = _game.Context.Services.Get<UpgradeState>();
            var economy = _game.Context.Services.Get<EconomyState>();
            UpgradeDefinition def = upgrades.Definitions.First(d => upgrades.IsOffered(d) && upgrades.CanOrder(d.Id) && !d.BaseCost.IsEmpty);
            ItemId item = def.BaseCost[0].Item;

            void Cover(bool covered)
            {
                for (int i = 0; i < def.BaseCost.Count; i++)
                {
                    ItemAmount c = def.BaseCost[i];
                    double amount = c.Amount * Math.Pow(def.CostGrowth, upgrades.GetLevel(def.Id));
                    economy.Base.SetAmount(c.Item, covered ? amount + 1 : (c.Item == item ? amount * 0.5 : amount + 1));
                }
            }

            Cover(true);
            Minutes(2);
            NoticeRow row = Of(NoticeSources.UpgradeReady).Single(r => r.Subject == def.Id);
            string title = row.Title;
            Assert.AreEqual("OBRA ASEQUIBLE: " + def.Name + " NIVEL " + (upgrades.GetLevel(def.Id) + 1), title);
            // Otro aviso sin leer, para que la cabecera cuente distinto los sin leer y los en curso, y una pérdida por
            // minuto, que se agrupa en su aviso. Empieza con 300 agrupadas: .NET 8 guarda las cadenas de los números
            // menores y la cuenta del estado (×301, ×302...) no saldría a cuenta en la memoria.
            _game.Context.Events.Publish(new UnlockGranted("unl.test.cabecera", "PERMISO", "Order"));
            string key = Catalog.Items.KeyOf(Catalog.Items.DisplayOrder[0]);
            for (int i = 0; i < 300; i++)
            {
                _game.Context.Events.Publish(new ResourceWasted(EconomyState.BaseLocationId, key, 3, "PRUEBA"));
                if (i % 100 == 99) _tray.Refresh(_game); // la cola de eventos guarda 256
            }

            Minutes(1);
            var seen = new Dictionary<NoticeRow, string[]>();
            long tps = _game.Config.TicksPerSecond;
            long bytes = 0, expected = 0;
            int measured = 0, flips = 0;
            for (int minute = 0; minute < 50; minute++)
            {
                bool covered = minute % 2 == 1;
                Cover(covered);
                _game.Context.Events.Publish(new ResourceWasted(EconomyState.BaseLocationId, key, 3, "PRUEBA"));
                _game.Step(tps);
                seen.Clear();
                foreach (NoticeRow r in _tray.All) seen[r] = new[] { r.Title, r.State, r.Stamp };
                string badge = _tray.Badge, header = _tray.Header;
                long b0 = GC.GetAllocatedBytesForCurrentThread();
                _tray.Refresh(_game);
                long spent = GC.GetAllocatedBytesForCurrentThread() - b0;

                Assert.AreEqual(covered, row.Held, "minuto " + minute);
                Assert.AreSame(title, row.Title, "minuto " + minute + ": el titular reabierto conserva su cadena");
                Assert.AreEqual(covered ? "EN CURSO" : "RESUELTO " + WhenBefore(row.ResolvedAt), row.State);
                NoticeRow waste = Of(NoticeSources.Waste).Single(r => r.Subject == key + "|PRUEBA");
                Assert.AreEqual(301 + minute, waste.Count);
                Assert.AreEqual("×" + (301 + minute), waste.State);
                int unread = _tray.All.Count(r => !r.Read), held = _tray.All.Count(r => r.Held);
                Assert.AreEqual(unread > 0 ? "AVISOS · " + unread : "AVISOS", _tray.Badge);
                Assert.AreEqual(NoticeTrayModel.Title + " · " + (unread == 0 ? "SIN AVISOS POR LEER" : unread + " SIN LEER") + " · "
                                + (held == 0 ? "NINGUNO EN CURSO" : held + " EN CURSO"), _tray.Header);
                flips++;
                if (_tray.All.Any(r => !seen.ContainsKey(r))) continue; // un aviso nuevo
                long allowed = 0;
                foreach (NoticeRow r in _tray.All)
                {
                    string[] was = seen[r];
                    allowed += Changed(was[0], r.Title, minute) + Changed(was[1], r.State, minute) + Changed(was[2], r.Stamp, minute);
                }

                allowed += Changed(badge, _tray.Badge, minute) + Changed(header, _tray.Header, minute);

                // La pérdida compone además su asunto y su cantidad (una novedad: no es el barrido).
                allowed += SizeOf(key + "|PRUEBA") + SizeOf(NoticeTrayModel.Number(waste.Amount));
                bytes += spent;
                expected += allowed;
                measured++;
            }

            Assert.Greater(row.Count, 20, "el mismo aviso, reabierto en cada vuelta");
            StringAssert.Contains(" · 3 SIN LEER · ", _tray.Header);
            Assert.Greater(measured, 30);
            Assert.Greater(flips, 40);
            Assert.LessOrEqual(bytes, expected, "Solo las cadenas de los textos que cambian.");
        }

        [Test]
        public void AnUnlockOpensAnUnreadNoticeThatLeadsToTheTabItAuthorises()
        {
            int before = _tray.Unread;
            _game.Context.Events.Publish(new UnlockGranted("unl.tab.front", "ENLACE CON LOS SECTORES", "Feature"));
            _game.Context.Events.Publish(new UnlockGranted("unl.none", "PERMISO", "Order"));
            _tray.Refresh(_game);
            NoticeRow front = Of(NoticeSources.Unlock).Single(r => r.Subject == "unl.tab.front");
            Assert.AreEqual("AUTORIZACIÓN CONCEDIDA: ENLACE CON LOS SECTORES", front.Title);
            Assert.AreEqual(CommandTab.Front, front.Tab);
            Assert.AreEqual(CommandTab.Command, Of(NoticeSources.Unlock).Single(r => r.Subject == "unl.none").Tab);
            Assert.IsFalse(front.Read);
            Assert.IsFalse(front.Held);
            Assert.AreEqual(before + 2, _tray.Unread);
            StringAssert.StartsWith("AVISOS · ", _tray.Badge);

            Assert.AreEqual(CommandTab.Front, _tray.View(front));
            Assert.IsTrue(front.Read);
            Assert.AreSame(front, _tray.Selected);
            Assert.AreEqual(before + 1, _tray.Unread);
        }

        [Test]
        public void WasteOfTheSameItemAndCauseAddsUpWithinTheGroupingWindow()
        {
            string key = Catalog.Items.KeyOf(Catalog.Items.DisplayOrder[0]);
            _game.Context.Events.Publish(new ResourceWasted(EconomyState.BaseLocationId, key, 4, "ALMACÉN LLENO"));
            _tray.Refresh(_game);
            Minutes(10);
            _game.Context.Events.Publish(new ResourceWasted(EconomyState.BaseLocationId, key, 6.5, "ALMACÉN LLENO"));
            _game.Context.Events.Publish(new ResourceWasted(EconomyState.BaseLocationId, key, 2, "ACCIDENTE"));
            _tray.Refresh(_game);

            NoticeRow full = Of(NoticeSources.Waste).Single(r => r.Subject == key + "|ALMACÉN LLENO");
            Assert.AreEqual(2, full.Count);
            Assert.AreEqual(10.5, full.Amount, 1e-9);
            Assert.AreEqual("×2", full.State);
            StringAssert.Contains("10.5", full.Title);
            StringAssert.Contains("(ALMACÉN LLENO)", full.Title);
            Assert.AreEqual(1, Of(NoticeSources.Waste).Count(r => r.Subject == key + "|ACCIDENTE"));
            Assert.GreaterOrEqual(_tray.Coalesced, 1);

            // Pasada la ventana (60 min), la misma pérdida abre aviso nuevo.
            Minutes(61);
            _game.Context.Events.Publish(new ResourceWasted(EconomyState.BaseLocationId, key, 1, "ALMACÉN LLENO"));
            _tray.Refresh(_game);
            Assert.AreEqual(2, Of(NoticeSources.Waste).Count(r => r.Subject == key + "|ALMACÉN LLENO"));
        }

        [Test]
        public void AnOpenIncidentIsHeldUntilDecidedAndThenResolved()
        {
            var raise = new RaiseIncidentCommand("inc.bridge");
            _game.Enqueue(raise);
            Minutes(1);
            Assert.AreEqual(IncidentResult.Ok, raise.Result);
            OpenIncident inc = raise.Opened;
            NoticeRow row = Of(NoticeSources.IncidentOpen).Single();
            Assert.IsTrue(row.Held);
            Assert.AreEqual("EN CURSO", row.State);
            Assert.AreEqual(NoticeLevel.Immediate, row.Level);
            Assert.IsTrue(row.Urgent);
            StringAssert.Contains(inc.Code, row.Title);
            StringAssert.Contains(NoticeTrayModel.When(inc.Deadline), row.Title);
            Assert.GreaterOrEqual(_tray.UrgentUnread, 1);
            Assert.GreaterOrEqual(_tray.HeldCount, 1);

            var incidents = _game.Context.Services.Get<IncidentState>();
            int option = Enumerable.Range(0, inc.Definition.Options.Count).First(i => incidents.CanChoose(inc, i, out string _) == IncidentResult.Ok);
            var resolve = new ResolveIncidentCommand(inc.Serial, option);
            _game.Enqueue(resolve);
            Minutes(1);
            Assert.AreEqual(IncidentResult.Ok, resolve.Result, resolve.Detail);
            Assert.IsFalse(row.Held);
            Assert.AreEqual(_tray.Now, row.ResolvedAt);
            StringAssert.StartsWith("RESUELTO D+", row.State);
            Assert.AreEqual(1, Of(NoticeSources.IncidentOpen).Count());
            Assert.GreaterOrEqual(_tray.Resolved, 1);
        }

        [Test]
        public void TheCulminatingPointIsHeldWhileTheCampaignStaysUnderItsPeakAndResolvesWithANewOne()
        {
            PrestigeState p = _game.Context.Services.Get<PrestigeState>();
            void ToHour()
            {
                do Minutes(1);
                while (p.Now % 60 != 0);
            }

            Minutes(1);
            _game.Context.Counters.Add("cal.days", 6);
            _game.Context.Counters.Add("prod.rounds", 45000);
            ToHour();
            Assert.AreEqual(0, Of(NoticeSources.RegroupAdvised).Count(), "En su máximo no hay aviso.");
            _game.Context.Counters.Add("cmb.sector.falls", 2);
            ToHour();
            Assert.IsTrue(p.Culminated);
            NoticeRow row = Of(NoticeSources.RegroupAdvised).Single();
            Assert.IsTrue(row.Held);
            Assert.AreEqual(NoticeLevel.Priority, row.Level);
            Assert.AreEqual(CommandTab.Archive, row.Tab);
            Assert.AreEqual("PUNTO CULMINANTE REBASADO: VALORACIÓN " + p.Earned + " EXPEDIENTES (MÁXIMO " + p.PeakEarned + " A LAS "
                + PrestigeState.Clock(p.PeakAt) + ") · REPLIEGUE RECOMENDADO", row.Title);
            _game.Context.Counters.Add("cmb.kia", 10);
            Minutes(1);
            Assert.AreEqual(1, Of(NoticeSources.RegroupAdvised).Count(), "La cifra cambia en el mismo aviso.");
            StringAssert.Contains("VALORACIÓN " + p.Earned + " EXPEDIENTES", row.Title);

            _game.Context.Counters.Add("prod.rounds", 400000);
            ToHour();
            Assert.IsFalse(p.Culminated);
            Assert.IsFalse(row.Held, "Con un máximo nuevo el aviso queda resuelto.");
            StringAssert.StartsWith("RESUELTO D+", row.State);
        }

        [Test]
        public void AnAffordableWorkIsHeldWhileTheStockCoversItsNextLevel()
        {
            var upgrades = _game.Context.Services.Get<UpgradeState>();
            var economy = _game.Context.Services.Get<EconomyState>();
            UpgradeDefinition def = upgrades.Definitions.First(d => upgrades.IsOffered(d) && upgrades.CanOrder(d.Id) && !d.BaseCost.IsEmpty);
            int level = upgrades.GetLevel(def.Id);
            double factor = Math.Pow(def.CostGrowth, level);
            var grant = new List<ItemAmount>();
            for (int i = 0; i < def.BaseCost.Count; i++)
            {
                double need = def.BaseCost[i].Amount * factor - economy.Base.Get(def.BaseCost[i].Item);
                if (need > 0) grant.Add(new ItemAmount(def.BaseCost[i].Item, need + 1));
            }

            if (grant.Count > 0) _game.Enqueue(new GrantItemsCommand(EconomyState.BaseLocationId, new ItemBundle(grant), "PRUEBA"));
            Minutes(1);
            Assert.IsTrue(NoticeTrayModel.Affordable(upgrades, def, economy.Base));
            NoticeRow row = Of(NoticeSources.UpgradeReady).Single(r => r.Subject == def.Id && r.Held);
            Assert.AreEqual("OBRA ASEQUIBLE: " + def.Name + " NIVEL " + (level + 1), row.Title);

            // Cada sonda coincide con la comprobación directa sobre todas las obras.
            foreach (UpgradeDefinition d in upgrades.Definitions)
            {
                bool held = Of(NoticeSources.UpgradeReady).Any(r => r.Subject == d.Id && r.Held);
                Assert.AreEqual(upgrades.IsOffered(d) && NoticeTrayModel.Affordable(upgrades, d, economy.Base), held, d.Id);
            }

            var buy = new PurchaseUpgradeCommand(def.Id);
            _game.Enqueue(buy);
            Minutes(1);
            bool still = upgrades.IsOffered(def) && NoticeTrayModel.Affordable(upgrades, def, economy.Base);
            Assert.AreEqual(still, Of(NoticeSources.UpgradeReady).Any(r => r.Subject == def.Id && r.Held));
            if (!still) Assert.IsFalse(row.Held);
        }

        [Test]
        public void AConditionThatReturnsWithinTheHourReopensItsOwnNotice()
        {
            var upgrades = _game.Context.Services.Get<UpgradeState>();
            var economy = _game.Context.Services.Get<EconomyState>();
            UpgradeDefinition def = upgrades.Definitions.First(d => upgrades.IsOffered(d) && upgrades.CanOrder(d.Id) && !d.BaseCost.IsEmpty);
            ItemId item = def.BaseCost[0].Item;
            double need = def.BaseCost[0].Amount * Math.Pow(def.CostGrowth, upgrades.GetLevel(def.Id));

            void Cover(bool covered)
            {
                for (int i = 0; i < def.BaseCost.Count; i++)
                {
                    ItemAmount c = def.BaseCost[i];
                    double amount = c.Amount * Math.Pow(def.CostGrowth, upgrades.GetLevel(def.Id));
                    economy.Base.SetAmount(c.Item, covered ? amount + 1 : (c.Item == item ? amount * 0.5 : amount + 1));
                }
            }

            Cover(true);
            Minutes(1);
            NoticeRow row = Of(NoticeSources.UpgradeReady).Single(r => r.Subject == def.Id);
            Assert.IsTrue(row.Held);
            Cover(false);
            Minutes(1);
            Assert.IsFalse(row.Held);
            Assert.GreaterOrEqual(row.ResolvedAt, 0);
            int raised = _tray.Raised;
            Minutes(20);
            Cover(true);
            Minutes(1);
            Assert.AreEqual(1, Of(NoticeSources.UpgradeReady).Count(r => r.Subject == def.Id), "la misma obra reabre su aviso");
            Assert.IsTrue(row.Held);
            Assert.AreEqual(-1, row.ResolvedAt);
            Assert.AreEqual(2, row.Count);
            Assert.AreEqual("EN CURSO", row.State);
            Assert.AreEqual(raised, _tray.Raised);
            Assert.GreaterOrEqual(_tray.Reopened, 1);

            Cover(false);
            Minutes((int)NoticeTrayModel.ReopenWindow + 5);
            Cover(true);
            Minutes(1);
            Assert.AreEqual(2, Of(NoticeSources.UpgradeReady).Count(r => r.Subject == def.Id), "pasada la ventana abre aviso nuevo");
            Assert.Greater(need, 0);
        }

        [Test]
        public void ReadingArchivingAndTheCapKeepTheTrayBounded()
        {
            for (int i = 0; i < NoticeTrayModel.MaxRows + 25; i++)
            {
                _game.Context.Events.Publish(new UnlockGranted("unl.test." + i, "PERMISO " + i, "Order"));
            }

            _tray.Refresh(_game);
            Assert.AreEqual(NoticeTrayModel.MaxRows, _tray.All.Count);
            Assert.GreaterOrEqual(_tray.Dropped, 25);
            Assert.AreEqual(NoticeTrayModel.MaxRows, _tray.Unread);
            Assert.AreEqual("PERMISO " + (NoticeTrayModel.MaxRows + 24), _tray.Rows[0].Title.Replace("AUTORIZACIÓN CONCEDIDA: ", string.Empty));

            _tray.SetFilter(NoticeFilter.Unread);
            Assert.AreEqual(NoticeTrayModel.MaxRows, _tray.Rows.Count);
            _tray.Select(_tray.Rows[0]);
            Assert.AreEqual(NoticeTrayModel.MaxRows - 1, _tray.Rows.Count);
            Assert.AreEqual(NoticeTrayModel.MaxRows - 1, _tray.MarkAllRead());
            Assert.AreEqual(0, _tray.Unread);
            Assert.AreEqual(0, _tray.Rows.Count);
            Assert.AreEqual("AVISOS", _tray.Badge);

            int held = _tray.HeldCount;
            int archived = _tray.ArchiveRead();
            Assert.AreEqual(NoticeTrayModel.MaxRows - held, archived);
            Assert.AreEqual(held, _tray.All.Count);
            Assert.IsTrue(_tray.All.All(r => r.Held));
            Assert.IsNull(_tray.Selected);
            _tray.SetFilter(NoticeFilter.All);
            StringAssert.StartsWith(NoticeTrayModel.Title + " · SIN AVISOS POR LEER", _tray.Header);
        }

        [Test]
        public void RefreshingWithoutChangesAllocatesNothing()
        {
            Minutes(90);
            for (int i = 0; i < 50; i++) _tray.Refresh(_game);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 2000; i++) _tray.Refresh(_game);
            long same = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0, same, "sin minuto nuevo");

            // Barridos de sondas en minutos nuevos: los que no levantan ni resuelven avisos no asignan memoria.
            long tps = _game.Config.TicksPerSecond;
            long scans = _tray.Scans;
            long quiet = 0;
            int quietScans = 0;
            for (int i = 0; i < 60; i++)
            {
                _game.Step(tps);
                int revision = _tray.Revision;
                before = GC.GetAllocatedBytesForCurrentThread();
                _tray.Refresh(_game);
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                if (_tray.Revision != revision) continue;
                quiet += bytes;
                quietScans++;
            }

            Assert.AreEqual(scans + 60, _tray.Scans);
            Assert.Greater(quietScans, 30);
            Assert.AreEqual(0, quiet, "barridos sin cambios");
        }

        [Test]
        public void TheNoticesKeyDefaultsToNAndTheModelHangsFromTheCommandCenter()
        {
            var s = new CommandSettings(Catalog.Settings);
            var map = new ShortcutMap();
            map.Refresh(s);
            Assert.IsTrue(map.TryGet("N", out Shortcut key));
            Assert.AreEqual(ShortcutAction.Notices, key.Action);

            var cc = new CommandCenterModel();
            Assert.IsNotNull(cc.Notices);
            Assert.IsFalse(cc.Notices.Open);
            cc.Notices.Toggle();
            Assert.IsTrue(cc.Notices.Open);
            cc.Notices.Toggle();
            Assert.IsFalse(cc.Notices.Open);
        }
    }
}
