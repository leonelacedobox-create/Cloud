using System;
using System.Linq;
using NUnit.Framework;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;
using Retaguardia.SaveSystem.Settings;

namespace Retaguardia.Tests.EditMode
{
    /// <summary>0.0.71: ajustes de mando (catálogo, valores, atajos, archivo, panel y traslado a la consola).</summary>
    public sealed class CommandSettingsTests
    {
        private static GameCatalog _catalog;

        private static GameCatalog Catalog => _catalog ?? (_catalog = GameCatalog.Load(new DirectoryCatalogSource(CatalogLocator.FindDirectory())));

        private static CommandSettings Fresh() => new CommandSettings(Catalog.Settings);

        private static InMemoryCatalogSource ProjectCopy() => new InMemoryCatalogSource(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));

        private static JsonObject Entry(JsonArray entries, string id)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                JsonObject o = entries[i].AsObject();
                if (o.GetString("id", string.Empty) == id) return o;
            }

            throw new AssertionException("Sin entrada " + id);
        }

        private static string Rejects(Action<JsonArray> change)
        {
            InMemoryCatalogSource src = ProjectCopy();
            JsonObject doc = JsonReader.ParseObject(src.Get(CatalogDocuments.Settings));
            change(doc.GetArray("entries"));
            src.Set(CatalogDocuments.Settings, JsonWriter.Write(doc));
            var ex = Assert.Throws<CatalogException>(() => GameCatalog.Load(src));
            return ex.Message;
        }

        // ---------------------------------------------------------------- Catálogo

        [Test]
        public void TheCatalogDefinesTheCommandSettingsInFiveSections()
        {
            Assert.IsTrue(Catalog.HasSettings);
            Assert.AreEqual(62, Catalog.Settings.Count, "33 de 0.0.71, 3 volúmenes de 0.0.72, 10 de la consola de radio de 0.0.73, la pestaña TENDENCIAS de 0.0.74, AYUDA Y GLOSARIO de 0.0.75, INSTRUCCIÓN INICIAL (ajuste y tecla) de 0.0.76, BANDEJA DE AVISOS de 0.0.77, PALETA DE ÓRDENES de 0.0.78 los 3 de RENDIMIENTO de 0.0.79 TRANSICIONES SUAVES de 0.0.81, VIBRACIÓN DE LA RADIO de 0.0.82, MODO DE VENTANA (ajuste y tecla) de 0.0.84, FICHA TÉCNICA de 0.0.85 y RÉGIMEN y LÍMITE DE AUSENCIA de 0.0.92.");
            foreach (SettingSection s in Enum.GetValues(typeof(SettingSection)))
                Assert.IsTrue(Catalog.Settings.Any(d => d.Section == s), "Sección sin ajustes: " + s);
            SettingDefinition[] keys = Catalog.Settings.Where(d => d.Kind == SettingKind.Key).ToArray();
            Assert.AreEqual(27, keys.Length, "18 de 0.0.71, BUSCAR y LIBRO DE GUARDIA de 0.0.73, TENDENCIAS de 0.0.74, AYUDA de 0.0.75, INSTRUCCIÓN de 0.0.76, AVISOS de 0.0.77, PALETA de 0.0.78, MODO DE VENTANA de 0.0.84 y FICHA TÉCNICA de 0.0.85.");
            Assert.AreEqual(keys.Length, keys.Select(k => k.DefaultValue).Distinct().Count(), "Las teclas de reglamento no se repiten.");
            for (int i = 0; i < Catalog.Settings.Count; i++) Assert.AreEqual(i, Catalog.Settings[i].Index);
            CommandSettings s0 = Fresh();
            Assert.AreEqual("80 %", s0.ValueText(SettingIds.MasterVolume));
            Assert.AreEqual("TODOS", s0.ValueText(SettingIds.RadioFilter));
            Assert.AreEqual("LA DEL ARCHIVO", s0.ValueText(SettingIds.OpenSpeed));
            Assert.AreEqual("F12", s0.ValueText(SettingIds.SettingsKey));
            Assert.AreEqual(60, s0.GetChoiceNumber(SettingIds.Autosave, 0));
            Assert.AreEqual(0, s0.ChangedCount);
            Assert.IsFalse(s0.Dirty);
        }

        [Test]
        public void TheValidatorRejectsBrokenSettingsData()
        {
            StringAssert.Contains("ya es de", Rejects(e => Entry(e, "set.key.pause").Set("default", "F1")));
            StringAssert.Contains("ESC está reservada", Rejects(e => Entry(e, "set.key.pause").Set("default", "Escape")));
            StringAssert.Contains("tecla desconocida", Rejects(e => Entry(e, "set.key.pause").Set("default", "Mouse0")));
            StringAssert.Contains("fuera del intervalo", Rejects(e => Entry(e, "set.audio.master").Set("default", 120)));
            StringAssert.Contains("no cae en un paso", Rejects(e => Entry(e, "set.audio.master").Set("default", 82)));
            StringAssert.Contains("no es una de sus opciones", Rejects(e => Entry(e, "set.radio.filter").Set("default", "none")));
            StringAssert.Contains("un atajo va en la sección TECLADO", Rejects(e => Entry(e, "set.key.pause").Set("section", "Audio")));
            StringAssert.Contains("solo admite atajos", Rejects(e => Entry(e, "set.audio.mute").Set("section", "Keys")));
            StringAssert.Contains("falta el ajuste set.display.grid", Rejects(e => Entry(e, "set.display.grid").Set("id", "set.display.grid2")));
            StringAssert.Contains("el máximo ha de superar al mínimo", Rejects(e => Entry(e, "set.display.scale").Set("max", 80)));
            StringAssert.Contains("al menos 2 opciones", Rejects(e => Entry(e, "set.radio.lines").Set("options", new JsonArray().Add(new JsonObject().Set("value", "160").Set("label", "160 LÍNEAS"))).Set("default", "160")));
        }

        // ---------------------------------------------------------------- Valores

        [Test]
        public void ValuesAreTypedSnappedToTheirStepAndCycled()
        {
            CommandSettings s = Fresh();
            int rev = s.Revision;
            Assert.AreEqual(SettingResult.Ok, s.SetNumber(SettingIds.Scale, 117));
            Assert.AreEqual(120, s.GetNumber(SettingIds.Scale), "Se ajusta al paso de 10.");
            Assert.AreEqual(SettingResult.Ok, s.SetNumber(SettingIds.Scale, 500));
            Assert.AreEqual(140, s.GetNumber(SettingIds.Scale), "Y al máximo del intervalo.");
            Assert.AreEqual(SettingResult.Unchanged, s.Step(SettingIds.Scale, 1), "En el máximo, un paso más no cambia nada.");
            Assert.AreEqual(SettingResult.Ok, s.Step(SettingIds.Scale, -1));
            Assert.AreEqual(130, s.GetNumber(SettingIds.Scale));
            Assert.AreEqual(1.0f, Fresh().Fraction(SettingIds.AlertVolume), 1e-6);
            Assert.AreEqual(SettingResult.Invalid, s.SetNumber(SettingIds.Scale, double.NaN));
            Assert.AreEqual(SettingResult.Invalid, s.SetBool(SettingIds.Scale, true), "Cada ajuste admite su clase de valor.");
            Assert.AreEqual(SettingResult.Unknown, s.SetBool("set.audio.nada", true));
            Assert.AreEqual(SettingResult.Ok, s.Step(SettingIds.OpenSpeed, -1));
            Assert.AreEqual("x4", s.GetText(SettingIds.OpenSpeed), "La lista se recorre en círculo.");
            Assert.AreEqual(SettingResult.Ok, s.Step(SettingIds.OpenSpeed, 1));
            Assert.AreEqual("last", s.GetText(SettingIds.OpenSpeed));
            Assert.AreEqual(SettingResult.Invalid, s.SetChoice(SettingIds.OpenSpeed, "x8"));
            Assert.AreEqual(SettingResult.Ok, s.Step(SettingIds.Grid, 1));
            Assert.IsFalse(s.GetBool(SettingIds.Grid));
            Assert.AreEqual("DESACTIVADO", s.ValueText(SettingIds.Grid));
            Assert.AreEqual(SettingResult.Unchanged, s.SetBool(SettingIds.Grid, false));
            Assert.AreEqual(rev + 6, s.Revision, "La revisión sube con cada cambio, no con las órdenes sin efecto.");
            Assert.IsTrue(s.Dirty);
            Assert.AreEqual(2, s.ChangedCount);
            Assert.AreEqual(2, s.ChangedIn(SettingSection.Display), "Escala y retícula en PANTALLA.");
            Assert.AreEqual(SettingResult.Invalid, s.Step(SettingIds.SettingsKey, 1), "Un atajo no se recorre: se reasigna.");
            Assert.AreEqual(2, s.ResetSection(SettingSection.Display));
            Assert.AreEqual(0, s.ChangedCount);
        }

        [Test]
        public void RebindingAKeySwapsItWithTheShortcutThatHeldIt()
        {
            CommandSettings s = Fresh();
            Assert.AreEqual(SettingResult.Ok, s.SetKey("set.key.pause", "F5", out SettingDefinition swapped));
            Assert.AreEqual("set.key.tab.front", swapped.Id);
            Assert.AreEqual("F5", s.GetText("set.key.pause"));
            Assert.AreEqual("Space", s.GetText("set.key.tab.front"), "FRENTE pasa a la tecla que deja PAUSA.");
            Assert.AreEqual("ESPACIO", s.ValueText("set.key.tab.front"));
            Assert.AreEqual(SettingResult.Reserved, s.SetKey("set.key.pause", SettingKeys.Reserved, out _));
            Assert.AreEqual(SettingResult.Invalid, s.SetKey("set.key.pause", "Mouse0", out _));
            Assert.AreEqual(SettingResult.Unchanged, s.SetKey("set.key.pause", "F5", out _));
            Assert.AreEqual(SettingResult.Ok, s.SetKey("set.key.save", "S", out SettingDefinition none));
            Assert.IsNull(none, "Una tecla libre no desplaza a nadie.");
            Assert.AreEqual("set.key.save", s.KeyOwner("S").Id);
            Assert.AreEqual(SettingResult.Ok, s.Reset("set.key.pause"));
            Assert.AreEqual("Space", s.GetText("set.key.pause"));
            Assert.AreEqual("F5", s.GetText("set.key.tab.front"), "Volver al reglamento recupera el intercambio.");
            var all = s.Definitions.Where(d => d.Kind == SettingKind.Key).Select(d => s.GetText(d.Id)).ToList();
            Assert.AreEqual(all.Count, all.Distinct().Count(), "Nunca dos atajos con la misma tecla.");
            Assert.AreEqual("1", SettingKeys.Label("Alpha1"));
            Assert.AreEqual("TECLADO 4", SettingKeys.Label("Keypad4"));
            Assert.AreEqual("↑", SettingKeys.Label("UpArrow"));
        }

        [Test]
        public void TheFileKeepsOnlyChangesAndRestoreRepairsWhatItCannotAdmit()
        {
            CommandSettings s = Fresh();
            s.SetNumber(SettingIds.MasterVolume, 35);
            s.SetChoice(SettingIds.RadioFilter, "priority");
            s.SetKey("set.key.pause", "F5", out _);
            JsonObject doc = s.Capture();
            Assert.AreEqual(CommandSettings.Schema, doc.GetInt("schema"));
            Assert.AreEqual(4, doc.GetObject("values").Count, "Volumen, filtro y los dos atajos intercambiados.");
            CommandSettings t = Fresh();
            Assert.AreEqual(0, t.Restore(doc).Count);
            Assert.AreEqual(35, t.GetNumber(SettingIds.MasterVolume));
            Assert.AreEqual("priority", t.GetText(SettingIds.RadioFilter));
            Assert.AreEqual("F5", t.GetText("set.key.pause"));
            Assert.AreEqual("Space", t.GetText("set.key.tab.front"));

            var bad = new JsonObject().Set("schema", 1).Set("values", new JsonObject()
                .Set("set.audio.nada", 3)
                .Set(SettingIds.Scale, 113)
                .Set(SettingIds.Contrast, "SI")
                .Set(SettingIds.RadioLines, "999")
                .Set("set.key.save", "Mouse0")
                .Set("set.key.speed1", "F1"));
            CommandSettings u = Fresh();
            var warnings = u.Restore(bad);
            Assert.AreEqual(6, warnings.Count, string.Join(" | ", warnings));
            Assert.IsTrue(warnings.Any(w => w.Contains("AJUSTE DESCONOCIDO set.audio.nada")));
            Assert.IsTrue(warnings.Any(w => w.Contains("113 % AJUSTADO A 110 %")));
            Assert.IsTrue(warnings.Any(w => w.Contains("CONTRASTE REFORZADO: VALOR NO VÁLIDO")));
            Assert.IsTrue(warnings.Any(w => w.Contains("LÍNEAS EN CONSOLA: OPCIÓN NO VÁLIDA")));
            Assert.IsTrue(warnings.Any(w => w.Contains("GUARDAR AHORA: TECLA NO VÁLIDA")));
            Assert.IsTrue(warnings.Any(w => w.Contains("VELOCIDAD X1: TECLA F1 YA ASIGNADA A PESTAÑA MANDO")));
            Assert.AreEqual(110, u.GetNumber(SettingIds.Scale));
            Assert.IsFalse(u.GetBool(SettingIds.Contrast));
            Assert.AreEqual("Alpha1", u.GetText("set.key.speed1"));
            Assert.AreEqual("F1", u.GetText("set.key.tab.command"));
        }

        [Test]
        public void TheServiceLoadsSavesRecoversFromTheBackupAndQuarantines()
        {
            var storage = new MemorySaveStorage();
            var a = new SettingsService(storage, Fresh());
            Assert.AreEqual(SettingsLoadStatus.Defaults, a.Load());
            StringAssert.Contains("SIN ARCHIVO DE AJUSTES", a.Report());
            Assert.IsFalse(a.Save(0), "Sin cambios no se escribe.");
            a.Settings.SetNumber(SettingIds.Scale, 120);
            Assert.IsTrue(a.Save(1));
            Assert.IsFalse(a.Settings.Dirty);
            a.Settings.SetBool(SettingIds.Contrast, true);
            Assert.IsTrue(a.Save(2));

            var b = new SettingsService(storage, Fresh());
            Assert.AreEqual(SettingsLoadStatus.Loaded, b.Load());
            Assert.AreEqual(120, b.Settings.GetNumber(SettingIds.Scale));
            Assert.IsTrue(b.Settings.GetBool(SettingIds.Contrast));
            Assert.AreEqual("AJUSTES DE MANDO CARGADOS: 2 FUERA DE REGLAMENTO.", b.Report());

            storage.Overwrite(SettingsService.Slot, "{\"schema\":1,\"values\":{");
            var c = new SettingsService(storage, Fresh());
            Assert.AreEqual(SettingsLoadStatus.FromBackup, c.Load(), "Archivo roto: se lee el respaldo (la escritura anterior).");
            Assert.AreEqual(120, c.Settings.GetNumber(SettingIds.Scale));
            Assert.IsFalse(c.Settings.GetBool(SettingIds.Contrast), "El respaldo es la escritura anterior al último cambio.");
            StringAssert.Contains("SE LEE EL RESPALDO", c.Report());
            Assert.AreEqual(1, c.Saves, "El respaldo se vuelve a escribir como archivo al momento.");
            Assert.IsFalse(c.Save(3), "Reescrito el respaldo, sin cambios no se vuelve a escribir.");
            Assert.AreEqual(SettingsLoadStatus.Loaded, new SettingsService(storage, Fresh()).Load());

            var broken = new MemorySaveStorage();
            broken.Overwrite(SettingsService.Slot, "{\"schema\":9,\"values\":{}}");
            var d = new SettingsService(broken, Fresh());
            Assert.AreEqual(SettingsLoadStatus.Quarantined, d.Load());
            StringAssert.Contains("ESQUEMA 9 NO ADMITIDO", d.Report());
            Assert.AreEqual(0, d.Settings.ChangedCount);
            Assert.IsFalse(broken.Exists(SettingsService.Slot), "El archivo ilegible se aparta.");

            var repaired = new MemorySaveStorage();
            repaired.Overwrite(SettingsService.Slot, "{\"schema\":1,\"values\":{\"set.display.scale\":125}}");
            var e = new SettingsService(repaired, Fresh());
            Assert.AreEqual(SettingsLoadStatus.Repaired, e.Load());
            StringAssert.Contains("CON 1 AVISO", e.Report());
            Assert.AreEqual(130, e.Settings.GetNumber(SettingIds.Scale), "125 cae a medio paso: sube a 130.");
        }

        // ---------------------------------------------------------------- Consola

        [Test]
        public void TheBridgeCarriesTheSettingsToTheRadioAndTheAlerts()
        {
            CommandSettings s = Fresh();
            var m = new CommandCenterModel();
            SettingsBridge.Apply(s, m);
            Assert.AreEqual(RadioFilter.All, m.Radio.Filter);
            Assert.AreEqual(160, m.Radio.MaxLines);
            Assert.IsFalse(m.Alerts.Muted);
            Assert.IsFalse(m.Alerts.Steady);
            s.SetChoice(SettingIds.RadioFilter, "critical");
            s.SetChoice(SettingIds.RadioLines, "320");
            s.SetBool(SettingIds.Flash, false);
            SettingsBridge.ToggleMute(s);
            SettingsBridge.Apply(s, m);
            Assert.AreEqual(RadioFilter.Critical, m.Radio.Filter);
            Assert.AreEqual(320, m.Radio.MaxLines);
            Assert.IsTrue(m.Alerts.Muted);
            Assert.IsTrue(m.Alerts.Steady);
            Assert.AreEqual(SettingResult.Ok, SettingsBridge.SetFilter(s, RadioFilter.Priority), "El botón de la consola de radio fija el ajuste.");
            Assert.AreEqual("PRIORIDAD Y SUPERIOR", s.ValueText(SettingIds.RadioFilter));
        }

        [Test]
        public void TheShortcutMapFollowsTheSettings()
        {
            CommandSettings s = Fresh();
            var map = new ShortcutMap();
            map.Refresh(s);
            Assert.AreEqual(27, map.Count);
            Assert.IsTrue(map.TryGet("T", out Shortcut t));
            Assert.AreEqual(CommandTab.Trends, t.Tab);
            Assert.IsTrue(map.TryGet("F1", out Shortcut a));
            Assert.AreEqual(ShortcutAction.Tab, a.Action);
            Assert.AreEqual(CommandTab.Command, a.Tab);
            Assert.IsTrue(map.TryGet("F10", out Shortcut h));
            Assert.AreEqual(CommandTab.Honours, h.Tab);
            Assert.IsTrue(map.TryGet("Space", out Shortcut p));
            Assert.AreEqual(ShortcutAction.Pause, p.Action);
            Assert.IsTrue(map.TryGet("F12", out Shortcut st));
            Assert.AreEqual(ShortcutAction.Settings, st.Action);
            Assert.IsTrue(map.TryGet("Return", out Shortcut ack));
            Assert.AreEqual(ShortcutAction.Acknowledge, ack.Action);
            Assert.IsFalse(map.TryGet("Q", out _));
            s.SetKey("set.key.pause", "Q", out _);
            map.Refresh(s);
            Assert.IsTrue(map.TryGet("Q", out Shortcut q));
            Assert.AreEqual(ShortcutAction.Pause, q.Action);
            Assert.IsFalse(map.TryGet("Space", out _), "La tecla que se deja libre deja de ser atajo.");
        }

        [Test]
        public void ThePanelListsSectionsAndRowsAndAnswersEveryOrder()
        {
            CommandSettings s = Fresh();
            var store = new SettingsService(new MemorySaveStorage(), s);
            store.Load();
            var m = new SettingsModel();
            m.Show();
            m.Refresh(s, store);
            Assert.IsTrue(m.Open);
            Assert.AreEqual(6, m.Sections.Count, "AUDIO, PANTALLA, RADIO, CAMPAÑA, RENDIMIENTO (0.0.79) Y TECLADO");
            Assert.AreEqual("RENDIMIENTO", m.Sections[4].Label);
            Assert.AreEqual("AUDIO", m.Sections[0].Text);
            Assert.AreEqual(7, m.Rows.Count);
            Assert.AreEqual("VOLUMEN GENERAL", m.Rows[0].Name);
            Assert.AreEqual(0.8, m.Rows[0].Fill, 1e-9);
            Assert.AreEqual("REGLAMENTO", m.Rows[0].Status);
            StringAssert.Contains("TODOS DE REGLAMENTO", m.HeaderText);
            StringAssert.Contains("REGLAMENTO, SIN ARCHIVO", m.StatusText);
            m.Step(s, SettingIds.MasterVolume, -1);
            Assert.AreEqual("VOLUMEN GENERAL: 75 %.", m.Feedback);
            m.Refresh(s, store);
            Assert.AreEqual("AUDIO · 1", m.Sections[0].Text);
            Assert.AreEqual("REGLAMENTO: 80 %", m.Rows[0].Status);
            StringAssert.Contains("CAMBIOS PENDIENTES DE ARCHIVAR", m.StatusText);
            store.Save(5);
            m.Refresh(s, store);
            StringAssert.StartsWith("ARCHIVADO", m.StatusText);

            m.Select(SettingSection.Keys);
            m.Refresh(s, store);
            Assert.AreEqual(27, m.Rows.Count);
            m.BeginCapture(s, "set.key.pause");
            m.Refresh(s, store);
            Assert.IsTrue(m.Rows.First(r => r.Id == "set.key.pause").Capturing);
            Assert.IsTrue(m.OfferKey(s, "F5"));
            Assert.AreEqual("PAUSA: F5. PESTAÑA FRENTE PASA A ESPACIO.", m.Feedback);
            Assert.IsNull(m.Capturing);
            m.BeginCapture(s, "set.key.pause");
            Assert.IsTrue(m.OfferKey(s, "Mouse0"));
            StringAssert.Contains("TECLA NO ADMITIDA", m.Feedback);
            Assert.IsTrue(m.OfferKey(s, SettingKeys.Reserved));
            Assert.AreEqual("REASIGNACIÓN CANCELADA.", m.Feedback);
            Assert.IsTrue(m.Open, "ESC durante la reasignación solo la cancela.");
            Assert.IsFalse(m.OfferKey(s, "F1"), "Sin reasignación, las teclas siguen siendo atajos.");
            m.Reset(s, "set.key.pause");
            Assert.AreEqual("PAUSA AL REGLAMENTO: ESPACIO. PESTAÑA FRENTE PASA A F5.", m.Feedback);

            Assert.AreEqual(0, m.ResetAll(s));
            Assert.IsTrue(m.ConfirmResetAll);
            Assert.AreEqual("CONFIRMAR: TODO AL REGLAMENTO", m.ResetAllLabel);
            Assert.AreEqual(1, m.ResetAll(s));
            Assert.AreEqual("AJUSTES AL REGLAMENTO: 1 CAMBIO.", m.Feedback);
            Assert.AreEqual(0, s.ChangedCount);
            Assert.IsTrue(m.OfferKey(s, SettingKeys.Reserved));
            Assert.IsFalse(m.Open, "ESC cierra el panel.");
        }

        [Test]
        public void SettingsAndTheirPanelNeverTouchTheSimulation()
        {
            GameManager a = GameComposition.CreateGame(TestGames.Config(), null, Catalog);
            GameManager b = GameComposition.CreateGame(TestGames.Config(), null, Catalog);
            a.Start();
            b.Start();
            int tps = a.Config.TicksPerSecond;
            CommandSettings s = Fresh();
            var m = new CommandCenterModel();
            var panel = new SettingsModel();
            panel.Show();
            for (int minute = 0; minute < 180; minute++)
            {
                a.Step(tps);
                b.Step(tps);
                s.Step(SettingIds.RadioFilter, 1);
                s.Step(SettingIds.RadioLines, 1);
                s.Step(SettingIds.Flash, 1);
                SettingsBridge.Apply(s, m);
                m.Radio.Refresh(b.Log);
                panel.Select((SettingSection)(minute % 5));
                panel.Refresh(s, null);
            }

            Assert.AreEqual(a.ComputeStateHash(), b.ComputeStateHash());
            a.Dispose();
            b.Dispose();
        }
    }
}
