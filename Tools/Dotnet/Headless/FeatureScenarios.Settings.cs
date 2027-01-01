using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;
using Retaguardia.SaveSystem.Settings;
using Settings71 = Retaguardia.SaveSystem.Settings.CommandSettings;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int CsDays = 2;

        /// <summary>
        /// 0.0.71: ajustes de mando. Archivo de ajustes (reglamento, carga, respaldo, apartado), atajos reasignables sin
        /// choques, traslado a la radio y a las alertas en una campaña real de dos jornadas, panel de ajustes, y la
        /// garantía de que nada de ello toca la simulación: una partida con ajustes cambiados sin parar es idéntica a otra.
        /// </summary>
        private static void CommandSettings(Report report, ulong seed)
        {
            GameCatalog catalog = GameCatalog.LoadDefault();
            Line("AJUSTES DE MANDO: " + catalog.Settings.Count + " AJUSTES EN "
                 + catalog.Settings.Select(d => d.Section).Distinct().Count() + " SECCIONES");
            foreach (SettingSection section in Enum.GetValues(typeof(SettingSection)))
            {
                SettingDefinition[] defs = catalog.Settings.Where(d => d.Section == section).ToArray();
                Line("  " + SettingsModel.SectionName(section) + ": " + string.Join(" · ", defs.Take(6).Select(d => d.Name + " " + Settings71.DefaultText(d)))
                     + (defs.Length > 6 ? " · (" + (defs.Length - 6) + " MÁS)" : string.Empty));
            }

            // ------------------------------------------------------------ Archivo
            var storage = new MemorySaveStorage();
            var first = new SettingsService(storage, new Settings71(catalog.Settings));
            SettingsLoadStatus s0 = first.Load();
            Settings71 cs = first.Settings;
            cs.SetNumber(SettingIds.MasterVolume, 45);
            cs.SetNumber(SettingIds.Scale, 120);
            cs.SetChoice(SettingIds.RadioFilter, "priority");
            cs.SetChoice(SettingIds.RadioLines, "320");
            cs.SetBool(SettingIds.Flash, false);
            cs.SetChoice(SettingIds.Autosave, "300");
            cs.SetKey("set.key.pause", "F5", out SettingDefinition swapped);
            bool wrote = first.Save(1);
            bool idle = !first.Save(2);
            string captured = JsonWriter.Write(cs.Capture());
            var second = new SettingsService(storage, new Settings71(catalog.Settings));
            SettingsLoadStatus s1 = second.Load();
            bool same = JsonWriter.Write(second.Settings.Capture()) == captured;
            Line("ARCHIVO: " + first.Report() + " → " + second.Report());
            Line("  " + captured.Replace("\n", " ").Replace("  ", string.Empty));
            report.Check("ARCHIVO: reglamento sin archivo; solo los cambios se archivan, una vez; la segunda carga es idéntica",
                s0 == SettingsLoadStatus.Defaults && wrote && idle && s1 == SettingsLoadStatus.Loaded && same
                && second.Settings.ChangedCount == 8 && swapped != null && swapped.Id == "set.key.tab.front");

            second.Settings.SetBool(SettingIds.Contrast, true);
            second.Save(3);
            storage.Overwrite(SettingsService.Slot, "{\"schema\":1,\"values\":{\"set.audio");
            var third = new SettingsService(storage, new Settings71(catalog.Settings));
            SettingsLoadStatus s2 = third.Load();
            bool backup = s2 == SettingsLoadStatus.FromBackup && JsonWriter.Write(third.Settings.Capture()) == captured
                          && storage.TryRead(SettingsService.Slot, out string rewritten) && rewritten.Contains("set.audio.master");
            Line("RESPALDO: " + third.Report());
            var broken = new MemorySaveStorage();
            broken.Overwrite(SettingsService.Slot, "{\"schema\":7,\"values\":{}}");
            var fourth = new SettingsService(broken, new Settings71(catalog.Settings));
            SettingsLoadStatus s3 = fourth.Load();
            Line("APARTADO: " + fourth.Report());
            var repairedStore = new MemorySaveStorage();
            repairedStore.Overwrite(SettingsService.Slot,
                "{\"schema\":1,\"values\":{\"set.display.scale\":93,\"set.radio.lines\":\"5000\",\"set.key.save\":\"F1\",\"set.audio.eco\":true}}");
            var fifth = new SettingsService(repairedStore, new Settings71(catalog.Settings));
            SettingsLoadStatus s4 = fifth.Load();
            Line("REPARADO: " + fifth.Report());
            report.Check("RESPALDO: archivo roto, se lee el respaldo y se reescribe; esquema ajeno, se aparta; valores inadmisibles, al reglamento con aviso",
                backup && s3 == SettingsLoadStatus.Quarantined && !broken.Exists(SettingsService.Slot) && fourth.Settings.ChangedCount == 0
                && s4 == SettingsLoadStatus.Repaired && fifth.Warnings.Count == 4 && fifth.Settings.GetNumber(SettingIds.Scale) == 90
                && fifth.Settings.GetText("set.key.save") == "F11");

            // ------------------------------------------------------------ Atajos
            var keys = new Settings71(catalog.Settings);
            var rng = new Random(unchecked((int)seed));
            string[] allowed = SettingKeys.All.ToArray();
            SettingDefinition[] keyDefs = catalog.Settings.Where(d => d.Kind == SettingKind.Key).ToArray();
            int ok = 0, refused = 0;
            bool clashFree = true;
            for (int i = 0; i < 2000; i++)
            {
                string id = keyDefs[rng.Next(keyDefs.Length)].Id;
                string key = rng.Next(20) == 0 ? SettingKeys.Reserved : allowed[rng.Next(allowed.Length)];
                SettingResult r = keys.SetKey(id, key, out _);
                if (r == SettingResult.Ok) ok++;
                else if (r == SettingResult.Reserved) refused++;
                var taken = new HashSet<string>(StringComparer.Ordinal);
                foreach (SettingDefinition d in keyDefs) clashFree &= taken.Add(keys.GetText(d.Id));
            }

            var map = new ShortcutMap();
            map.Refresh(keys);
            bool mapped = map.Count == keyDefs.Length && keyDefs.All(d => map.TryGet(keys.GetText(d.Id), out Shortcut sc) && sc.SettingId == d.Id);
            var shuffled = new Settings71(catalog.Settings);
            bool keyRoundtrip = shuffled.Restore(keys.Capture()).Count == 0 && keyDefs.All(d => shuffled.GetText(d.Id) == keys.GetText(d.Id));
            keys.ResetSection(SettingSection.Keys);
            map.Refresh(keys);
            bool regulation = map.TryGet("Space", out Shortcut pause) && pause.Action == ShortcutAction.Pause
                              && map.TryGet("F12", out Shortcut open) && open.Action == ShortcutAction.Settings;
            Line("ATAJOS: 2000 REASIGNACIONES AL AZAR, " + ok + " EFECTIVAS, " + refused + " CON ESC RECHAZADAS; SIN CHOQUES: " + (clashFree ? "SÍ" : "NO"));
            report.Check("ATAJOS: reasignar intercambia teclas sin dejar nunca dos atajos en una; ESC reservada; el mapa y el archivo siguen al teclado",
                clashFree && ok > 0 && refused > 0 && mapped && keyRoundtrip && regulation);

            // ------------------------------------------------------------ Consola sobre una campaña real
            GameManager a = Program.CreateGame(seed);
            a.Start();
            GameManager b = Program.CreateGame(seed);
            b.Start();
            int tps = a.Config.TicksPerSecond;
            var live = new Settings71(catalog.Settings);
            var console = new CommandCenterModel();
            var plain = new CommandCenterModel();
            var panel = new SettingsModel();
            panel.Show();
            int filterViolations = 0, lineViolations = 0, refreshes = 0;
            for (int minute = 1; minute <= CsDays * 1440; minute++)
            {
                a.Step(tps);
                b.Step(tps);
                if (minute % 37 == 0) live.Step(SettingIds.RadioFilter, 1);
                if (minute % 53 == 0) live.Step(SettingIds.RadioLines, 1);
                if (minute % 61 == 0) live.Step(SettingIds.Flash, 1);
                if (minute % 97 == 0) live.Step(SettingIds.Scale, minute % 2 == 0 ? 1 : -1);
                SettingsBridge.Apply(live, console);
                console.Radio.Refresh(b.Log);
                plain.Radio.Refresh(a.Log);
                if (minute % 30 == 0)
                {
                    panel.Select((SettingSection)(minute / 30 % 5));
                    panel.Refresh(live, null);
                    refreshes++;
                }

                Precedence floor = console.Radio.Filter == RadioFilter.Critical ? Precedence.Immediate
                    : console.Radio.Filter == RadioFilter.Priority ? Precedence.Priority : Precedence.Routine;
                IReadOnlyList<RadioLine> lines = console.Radio.Lines;
                for (int i = 0; i < lines.Count; i++)
                {
                    if (lines[i].Precedence < floor) filterViolations++;
                }

                if (lines.Count > console.Radio.MaxLines) lineViolations++;
            }

            bool identical = a.ComputeStateHash() == b.ComputeStateHash();
            Line("CONSOLA: " + CsDays + " JORNADAS CON " + live.Revision + " CAMBIOS DE AJUSTES; RADIO " + console.Radio.Lines.Count + "/" + console.Radio.MaxLines
                 + " LÍNEAS (" + SettingsBridge.FilterOf(live) + "), SIN AJUSTES " + plain.Radio.Lines.Count + "/" + plain.Radio.MaxLines);
            report.Check("CONSOLA: el filtro y el tope de líneas de la radio siguen a los ajustes en cada minuto de una campaña de dos jornadas",
                filterViolations == 0 && lineViolations == 0 && refreshes == CsDays * 48 && console.Alerts.Steady == !live.GetBool(SettingIds.Flash));
            report.Check("SIMULACIÓN: ajustes, panel y consola no alteran la partida (huella idéntica a la de una partida sin tocar)", identical);
            a.Dispose();
            b.Dispose();

            // ------------------------------------------------------------ Coste
            var probe = new Settings71(catalog.Settings);
            var probeMap = new ShortcutMap();
            probeMap.Refresh(probe);
            const int reads = 200000;
            double acc = 0;
            for (int i = 0; i < 1000; i++) acc += probe.GetNumber(SettingIds.MasterVolume);
            // La mejor de cinco tandas, con la asignación de todas (0.0.91). Con una sola tanda, la lectura daba 120-170 ns o
            // 210-350 ns según la ejecución, con el mismo código y la máquina en reposo: la primera tanda puede correr antes de
            // que el compilador optimice lo que lee, y una sola tanda caía a veces por encima de 200 ns.
            var watch = new Stopwatch();
            long bytes = 0;
            double ns = double.MaxValue;
            for (int batch = 0; batch < 5; batch++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                watch.Restart();
                for (int i = 0; i < reads; i++)
                {
                    acc += probe.Fraction(SettingIds.MasterVolume) + (probe.GetBool(SettingIds.Mute) ? 1 : 0) + probe.GetText(SettingIds.RadioFilter).Length;
                    probeMap.Refresh(probe);
                    if (probeMap.TryGet("F3", out Shortcut sc)) acc += (int)sc.Tab;
                }

                watch.Stop();
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                ns = Math.Min(ns, watch.Elapsed.TotalMilliseconds * 1e6 / reads);
            }

            var costPanel = new SettingsModel();
            costPanel.Show();
            costPanel.Select(SettingSection.Keys);
            watch.Restart();
            for (int i = 0; i < 100; i++) costPanel.Refresh(probe, first);
            watch.Stop();
            double panelMs = watch.Elapsed.TotalMilliseconds / 100;
            Line(string.Format(System.Globalization.CultureInfo.InvariantCulture, "COSTE: {0:0.0} ns POR LECTURA DE CUADRO, {1} B EN {2} LECTURAS; PANEL TECLADO {3:0.000} ms ({4:0})",
                ns, bytes, 5 * reads, panelMs, acc % 10));
            report.Check("AJUSTES: lecturas por cuadro sin asignaciones (< 200 ns) y panel < 5 ms", bytes == 0 && ns < 200 && panelMs < 5);
        }
    }
}
