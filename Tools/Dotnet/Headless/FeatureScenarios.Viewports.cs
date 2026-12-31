using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Retaguardia.Core;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;
using Retaguardia.SaveSystem.Settings;
using Settings84 = Retaguardia.SaveSystem.Settings.CommandSettings;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        /// <summary>Jornadas de la campaña con cambios de pantalla y ventana.</summary>
        private const int VpDays = 2;

        /// <summary>Cuadros de consola por minuto de campaña a x1 (30 por segundo).</summary>
        private const int VpFps = 30;

        /// <summary>Secciones de la consola (TabsModel).</summary>
        private const int VpTabs = 11;

        /// <summary>Pantallas de la matriz: escritorio, portátil, panorámicas, superpanorámicas, 4K, 8K y monitor girado.</summary>
        private static readonly int[][] VpScreens =
        {
            new[] { 1024, 640 }, new[] { 1024, 768 }, new[] { 1152, 864 }, new[] { 1280, 720 }, new[] { 1280, 800 }, new[] { 1280, 1024 },
            new[] { 1360, 768 }, new[] { 1366, 768 }, new[] { 1440, 900 }, new[] { 1536, 864 }, new[] { 1600, 900 }, new[] { 1600, 1200 },
            new[] { 1680, 1050 }, new[] { 1920, 1080 }, new[] { 1920, 1200 }, new[] { 2048, 1536 }, new[] { 2160, 1440 }, new[] { 2256, 1504 },
            new[] { 2560, 1080 }, new[] { 2560, 1440 }, new[] { 2560, 1600 }, new[] { 2880, 1800 }, new[] { 2880, 1920 }, new[] { 3000, 2000 },
            new[] { 3440, 1440 }, new[] { 3840, 1080 }, new[] { 3840, 1200 }, new[] { 3840, 1600 }, new[] { 3840, 2160 }, new[] { 5120, 1440 },
            new[] { 5120, 2160 }, new[] { 5120, 2880 }, new[] { 6880, 2880 }, new[] { 7680, 2160 }, new[] { 7680, 4320 }, new[] { 1080, 1920 },
            new[] { 1200, 1920 }, new[] { 1440, 2560 },
        };

        private static readonly int[][] VpDesktops =
        {
            new[] { 1280, 720 }, new[] { 1366, 768 }, new[] { 1440, 900 }, new[] { 1920, 1080 }, new[] { 1920, 1200 }, new[] { 2560, 1080 },
            new[] { 2560, 1440 }, new[] { 3440, 1440 }, new[] { 3840, 2160 }, new[] { 5120, 1440 },
        };

        private static void Viewports(Report report, ulong seed)
        {
            GameCatalog catalog = GameCatalog.LoadDefault();
            DisplayCatalog display = catalog.Display;
            DisplayDefinition frame = display.Frame;
            Line("MARCO: REFERENCIA " + frame.ReferenceWidth + "×" + frame.ReferenceHeight + " · MÍNIMO " + frame.MinWidth + "×" + frame.MinHeight
                 + " · TEXTO ≥ " + Vp(frame.TextFloor, "0") + " PX DE PANTALLA SOBRE CUERPO " + Vp(frame.SmallestFont, "0") + " (ESCALA MÍNIMA "
                 + Vp(ScreenLayout.FloorScale(frame), "0.00") + ") · " + display.Aspects.Count + " PROPORCIONES · " + display.Windows.Count + " MODOS DE VENTANA");

            // ------------------------------------------------------------ Matriz de pantallas y escalas
            int cells = 0, cellsOk = 0, floored = 0, limited = 0;
            double minText = double.MaxValue;
            var watch = Stopwatch.StartNew();
            foreach (int[] r in VpScreens)
            {
                for (int p = 80; p <= 140; p += 10)
                {
                    ScreenArrangement a = ScreenLayout.Solve(display, r[0], r[1], p, VpTabs, null);
                    cells++;
                    bool ok = a.Fits && !a.BelowMinimum && a.SmallestText >= frame.TextFloor - 1e-9 && a.RadioLines >= frame.RadioLines
                              && a.TabNeed <= a.TabSpace && a.PageWidth >= frame.PageWidth && a.PageHeight >= frame.PageHeight && a.FrameHeight >= frame.FrameMin;
                    if (ok) cellsOk++;
                    else Line("  NO CABE: " + r[0] + "×" + r[1] + " AL " + p + " %: " + a.Detail);
                    if (a.Floored) floored++;
                    if (a.Limited) limited++;
                    minText = Math.Min(minText, a.SmallestText);
                }
            }

            double solveUs = watch.Elapsed.TotalMilliseconds * 1000 / Math.Max(1, cells);
            Line("MATRIZ: " + VpScreens.Length + " PANTALLAS × 7 ESCALAS (80-140 %) = " + cells + " DISPOSICIONES · " + cellsOk + " CABEN · "
                 + floored + " ELEVADAS AL MÍNIMO LEGIBLE · " + limited + " REBAJADAS · TEXTO MÍNIMO " + Vp(minText, "0.0") + " PX · "
                 + Vp(solveUs, "0.0") + " µS POR CÁLCULO");
            foreach (int[] r in new[] { new[] { 1024, 640 }, new[] { 1280, 720 }, new[] { 1366, 768 }, new[] { 1440, 900 }, new[] { 1920, 1080 }, new[] { 1920, 1200 },
                         new[] { 2560, 1440 }, new[] { 2560, 1080 }, new[] { 3440, 1440 }, new[] { 3840, 2160 }, new[] { 5120, 1440 }, new[] { 1080, 1920 } })
            {
                ScreenArrangement a = ScreenLayout.Solve(display, r[0], r[1], 100, VpTabs, null);
                Line("  " + (r[0] + "×" + r[1]).PadRight(10) + " " + a.Aspect.Abbreviation.PadRight(6) + " ESCALA " + Vp(a.Scale, "0.00") + " · LIENZO "
                     + (int)Math.Round(a.LogicalWidth) + "×" + (int)Math.Round(a.LogicalHeight) + " · RADIO " + (a.Radio == RadioDock.Side ? "LATERAL " : "INFERIOR ")
                     + (int)a.RadioSize + " (" + a.RadioLines + " LÍN.) · SECCIONES " + (a.CompactTabs ? "COMPACTAS" : "COMPLETAS") + " · PÁGINA "
                     + (int)a.PageWidth + "×" + (int)a.PageHeight + (a.ContentWidth < a.LogicalWidth - 0.5 ? " · CENTRADA A " + (int)a.ContentWidth : string.Empty));
            }

            report.Check("MATRIZ: 38 pantallas de 4:3 a 32:9, 4K, 8K y vertical a todas las escalas de la consola caben sin desplazamiento, con texto de al menos 9 px de pantalla, radio de 6 líneas y columna de secciones entera",
                cellsOk == cells && minText >= frame.TextFloor - 1e-9);

            // ------------------------------------------------------------ Disposición por proporción
            bool bands = true;
            var bandText = new List<string>();
            foreach (DisplayDefinition aspect in display.Aspects)
            {
                int[] sample = VpScreens.LastOrDefault(r => display.AspectFor(r[0] / (double)r[1]) == aspect);
                if (sample == null)
                {
                    bands = false;
                    continue;
                }

                ScreenArrangement a = ScreenLayout.Solve(display, sample[0], sample[1], 100, VpTabs, null);
                bool own = a.Radio == aspect.Radio && a.Step == 0;
                bool centered = aspect.MaxContent == 0 || a.LogicalWidth <= aspect.MaxContent || Math.Abs(a.ContentWidth - aspect.MaxContent) < 1e-9;
                double expected = Math.Max(ScreenLayout.FloorScale(frame), Math.Min(frame.MaxScale, ScreenLayout.NaturalScale(frame, aspect, sample[0], sample[1])));
                bands &= own && centered && Math.Abs(a.Scale - expected) < 1e-9;
                bandText.Add(aspect.Abbreviation + " " + sample[0] + "×" + sample[1] + " RADIO " + (a.Radio == RadioDock.Side ? "LATERAL" : "INFERIOR"));
            }

            ScreenArrangement wide = ScreenLayout.Solve(display, 3440, 1440, 100, VpTabs, null);
            ScreenArrangement superWide = ScreenLayout.Solve(display, 5120, 1440, 100, VpTabs, null);
            bands &= wide.Radio == RadioDock.Side && Math.Abs(wide.LogicalHeight - frame.ReferenceHeight) < 1e-6
                     && superWide.Radio == RadioDock.Side && superWide.ContentWidth < superWide.LogicalWidth;
            Line("PROPORCIONES: " + string.Join(" · ", bandText));
            report.Check("PROPORCIONES: cada banda tiene su disposición a su escala (radio inferior hasta 16:9, lateral a toda altura en 21:9 y 32:9, alto de referencia en panorámica y consola centrada en superpanorámica)",
                bands);

            // ------------------------------------------------------------ Mínimo admitido
            ScreenArrangement min = ScreenLayout.Solve(display, frame.MinWidth, frame.MinHeight, 100, VpTabs, null);
            int realWidth = frame.MinWidth, realHeight = frame.MinHeight;
            while (realWidth > 320 && ScreenLayout.Solve(display, realWidth - 1, frame.MinHeight, 100, VpTabs, null).Fits) realWidth--;
            while (realHeight > 240 && ScreenLayout.Solve(display, frame.MinWidth, realHeight - 1, 100, VpTabs, null).Fits) realHeight--;
            ScreenArrangement below = ScreenLayout.Solve(display, realWidth - 1, frame.MinHeight, 100, VpTabs, null);
            ScreenArrangement tiny = ScreenLayout.Solve(display, 800, 600, 140, VpTabs, null);
            Line("MÍNIMO: " + frame.MinWidth + "×" + frame.MinHeight + " " + (min.Fits ? "CABE" : "NO CABE") + " (" + min.Summary + ") · MÍNIMO REAL "
                 + realWidth + "×" + realHeight + " · " + (realWidth - 1) + "×" + frame.MinHeight + ": " + below.Detail);
            report.Check("MÍNIMO: la ventana mínima admitida (1024×640) cabe con la columna de secciones compacta; por debajo del mínimo real el texto sigue a 9 px y la consola lo avisa y desplaza las páginas",
                min.Fits && min.CompactTabs && realWidth <= frame.MinWidth && realHeight <= frame.MinHeight
                && below.BelowMinimum && Math.Abs(below.Scale - ScreenLayout.FloorScale(frame)) < 1e-9 && below.Detail.Contains("POR DEBAJO DEL MÍNIMO")
                && tiny.BelowMinimum && Math.Abs(tiny.Scale - ScreenLayout.FloorScale(frame)) < 1e-9);

            // ------------------------------------------------------------ Arrastre de la ventana
            int sweeps = 0, sweepSolves = 0, sweepChanges = 0, flaps = 0;
            var swWatch = Stopwatch.StartNew();
            foreach (int height in new[] { 600, 640, 720, 800, 900, 1080, 1200, 1440 })
            {
                var layout = new ScreenLayout(display);
                var down = new List<string>();
                var up = new List<string>();
                for (int w = 3840; w >= 900; w -= 2) VpNote(layout, w, height, 100, down, ref sweepChanges);
                for (int w = 900; w <= 3840; w += 2) VpNote(layout, w, height, 100, up, ref sweepChanges);
                flaps += down.Count - down.Distinct().Count() + up.Count - up.Distinct().Count();
                sweepSolves += layout.Solves;
                sweeps += 2;
            }

            foreach (int width in new[] { 1024, 1280, 1920, 2560, 3440 })
            {
                var layout = new ScreenLayout(display);
                var down = new List<string>();
                var up = new List<string>();
                for (int h = 1600; h >= 560; h -= 2) VpNote(layout, width, h, 100, down, ref sweepChanges);
                for (int h = 560; h <= 1600; h += 2) VpNote(layout, width, h, 100, up, ref sweepChanges);
                flaps += down.Count - down.Distinct().Count() + up.Count - up.Distinct().Count();
                sweepSolves += layout.Solves;
                sweeps += 2;
            }

            // Escala de la consola de 80 a 140 y vuelta sobre la ventana mínima y sobre una panorámica pequeña.
            foreach (int[] r in new[] { new[] { 1024, 640 }, new[] { 1400, 700 } })
            {
                var layout = new ScreenLayout(display);
                var trail = new List<string>();
                for (int k = 0; k < 4; k++)
                {
                    for (int p = 80; p <= 140; p += 10) VpNote(layout, r[0], r[1], p, trail, ref sweepChanges);
                    for (int p = 140; p >= 80; p -= 10) VpNote(layout, r[0], r[1], p, trail, ref sweepChanges);
                }

                sweepSolves += layout.Solves;
            }

            double sweepMs = swWatch.Elapsed.TotalMilliseconds;
            Line("ARRASTRE: " + sweeps + " BARRIDOS DE IDA Y VUELTA A PASO DE 2 PX · " + sweepSolves + " CÁLCULOS · " + sweepChanges + " CAMBIOS DE DISPOSICIÓN · "
                 + flaps + " OSCILACIONES · " + Vp(sweepMs, "0") + " MS");
            report.Check("ARRASTRE: al arrastrar la ventana de 900 a 3840 de ancho y de 560 a 1600 de alto, en los dos sentidos, ninguna disposición vuelve a una anterior dentro del mismo barrido",
                flaps == 0 && sweepChanges > 0);

            // ------------------------------------------------------------ Hoja de estilo
            string ussPath = Path.GetFullPath(Path.Combine(CatalogLocator.FindDirectory(), "..", "UI", "CommandCenter.uss"));
            string uss = File.ReadAllText(ussPath);
            var rules = VpRules(uss);
            var fonts = new List<double>();
            foreach (KeyValuePair<string, string> rule in rules)
            {
                foreach (Match m in Regex.Matches(rule.Value, @"(?<![-\w])font-size\s*:\s*(\d+(?:\.\d+)?)px")) fonts.Add(double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
            }

            double smallestFont = fonts.Count > 0 ? fonts.Min() : 0;
            var sizeIssues = new List<string>();
            double logicalMinW = min.LogicalWidth;
            double logicalMinH = min.LogicalHeight;
            int widths = 0, heights = 0;
            foreach (KeyValuePair<string, string> rule in rules)
            {
                foreach (Match m in Regex.Matches(rule.Value, @"(?<![-\w])(width|min-width)\s*:\s*(\d+)px"))
                {
                    widths++;
                    int v = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                    if (v > frame.PageWidth) sizeIssues.Add(rule.Key + " " + m.Groups[1].Value + " " + v);
                }

                foreach (Match m in Regex.Matches(rule.Value, @"(?<![-\w])(height|min-height)\s*:\s*(\d+)px"))
                {
                    heights++;
                    int v = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                    if (v > logicalMinH - frame.TopBar - frame.Banner) sizeIssues.Add(rule.Key + " " + m.Groups[1].Value + " " + v);
                }
            }

            int tabStrip = VpPx(rules, ".tab-strip", "width");
            int tabCompact = VpPx(rules, ".tab-strip--compact", "width");
            int radioMin = VpPx(rules, ".radio", "min-height");
            int mapPair = VpPx(rules, ".map__left", "min-width") + VpPx(rules, ".map__right", "width") + 12;
            int trendsPair = VpPx(rules, ".trends__left", "width") + VpPx(rules, ".trends__right", "min-width") + 12;
            int[] canvases = { VpPx(rules, ".map__frame", "min-height"), VpPx(rules, ".trends__frame", "min-height"), VpPx(rules, ".routes__map", "height") };
            int flowHeight = VpPx(rules, ".flow__scroll", "height");
            bool classes = rules.Any(r => r.Key == ".cc-main") && rules.Any(r => r.Key == ".radio--side") && rules.Any(r => r.Key == ".tab-strip--compact");
            Line("HOJA DE ESTILO: " + rules.Count + " REGLAS · " + fonts.Count + " CUERPOS DE LETRA, EL MENOR " + Vp(smallestFont, "0") + " PX · " + widths + " ANCHOS Y "
                 + heights + " ALTOS FIJOS, " + sizeIssues.Count + " FUERA DEL LIENZO MÍNIMO (" + (int)logicalMinW + "×" + (int)logicalMinH + ") · SECCIONES "
                 + tabStrip + "/" + tabCompact + " · RADIO MÍNIMA " + radioMin + " · MAPA " + mapPair + " Y TENDENCIAS " + trendsPair + " DE " + frame.PageWidth
                 + " · LIENZOS " + string.Join("/", canvases) + " (MÍNIMO " + frame.FrameMin + ") · PLANO " + flowHeight);
            foreach (string issue in sizeIssues.Take(6)) Line("  FUERA: " + issue);
            report.Check("HOJA DE ESTILO: ningún cuerpo de letra por debajo de 10 px, columnas de secciones, radio, páginas a dos columnas y lienzos dentro de las medidas de display.json, y ningún ancho ni alto fijo mayor que el lienzo mínimo",
                Math.Abs(smallestFont - frame.SmallestFont) < 1e-9 && tabStrip == frame.TabStrip && tabCompact == frame.TabStripCompact
                && radioMin <= frame.RadioHead + frame.RadioLines * frame.RadioLine && mapPair <= frame.PageWidth && trendsPair <= frame.PageWidth
                && canvases.All(c => c > 0 && c <= frame.FrameMin) && flowHeight == frame.FrameMax && sizeIssues.Count == 0 && classes);

            // ------------------------------------------------------------ Modos de ventana
            int plans = 0, plansOk = 0;
            var planText = new List<string>();
            foreach (DisplayDefinition w in display.Windows)
            {
                foreach (int[] d in VpDesktops)
                {
                    WindowPlan p = WindowPlan.For(w, frame, d[0], d[1]);
                    plans++;
                    ScreenArrangement a = ScreenLayout.Solve(display, p.Width, p.Height, 100, VpTabs, null);
                    bool ok = p.Width <= d[0] && p.Height <= d[1] && p.Width % 2 == 0 && p.Height % 2 == 0 && a.Fits
                              && p.FullScreen == (w.Mode == WindowMode.FullScreen) && p.Width >= frame.MinWidth && p.Height >= frame.MinHeight;
                    if (ok) plansOk++;
                    else Line("  VENTANA FALLIDA: " + p.Text);
                }

                planText.Add(WindowPlan.For(w, frame, 1920, 1080).Text);
            }

            Line("VENTANAS: " + string.Join(" · ", planText));
            report.Check("VENTANAS: pantalla completa, ventana al 80 % y ventana compacta dan sobre 10 escritorios medidas pares, dentro del escritorio, no menores que el mínimo y en las que la consola cabe",
                plansOk == plans);

            // ------------------------------------------------------------ Ajustes, atajo, paleta y nota de AJUSTES
            var storage = new MemorySaveStorage();
            var settingsStore = new SettingsService(storage, new Settings84(catalog.Settings));
            settingsStore.Load();
            Settings84 cs = settingsStore.Settings;
            var cycle = new List<string> { cs.GetText(SettingIds.Window) };
            for (int i = 0; i < 3; i++)
            {
                cs.Step(SettingIds.Window, 1);
                cycle.Add(cs.GetText(SettingIds.Window));
            }

            cs.Step(SettingIds.Window, 1);
            cs.Step(SettingIds.Window, 1);
            settingsStore.Save(1);
            var reread = new SettingsService(storage, new Settings84(catalog.Settings));
            reread.Load();
            var map = new ShortcutMap();
            map.Refresh(reread.Settings);
            bool key = map.TryGet("V", out Shortcut shortcut) && shortcut.Action == ShortcutAction.Window;
            bool palette = catalog.Palette.Console.Any(d => d.Action == "Window" && d.ShortcutId == SettingIds.WindowKey);
            var panel = new SettingsModel();
            ScreenArrangement shown = ScreenLayout.Solve(display, 2560, 1080, 100, VpTabs, null);
            panel.DisplayNote = shown.Summary + "\n" + shown.Detail;
            panel.Select(SettingSection.Display);
            panel.Refresh(reread.Settings, reread);
            bool note = panel.SectionNote.Contains("PANORÁMICA 21:9") && panel.SectionNote.Contains("RADIO LATERAL");
            bool row = panel.Rows.Any(r => r.Id == SettingIds.Window);
            Line("AJUSTES: MODO DE VENTANA " + string.Join(" > ", cycle).ToUpperInvariant() + " · ARCHIVADO Y RELEÍDO '" + reread.Settings.GetText(SettingIds.Window)
                 + "' · ATAJO " + (key ? "V" : "—") + " · PALETA " + (palette ? "MODO DE VENTANA" : "—") + " · NOTA DE PANTALLA EN AJUSTES: " + panel.SectionNote.Split('\n')[0]);
            report.Check("AJUSTES: MODO DE VENTANA recorre pantalla completa, ventana y ventana compacta, se archiva y se relee; el atajo V y la paleta lo cursan y AJUSTES · PANTALLA muestra la disposición en vigor",
                cycle.SequenceEqual(new[] { "full", "window", "compact", "full" }) && reread.Settings.GetText(SettingIds.Window) == "compact" && key && palette && note && row);

            // ------------------------------------------------------------ Campaña con cambios de pantalla
            VpCampaign(report, display, frame, seed);
        }

        /// <summary>
        /// Dos jornadas a x1 con 30 cuadros por segundo: el operador pasa de pantalla completa a ventana, a ventana compacta,
        /// arrastra la ventana, cambia a una panorámica y a una superpanorámica y toca la escala. La disposición se recalcula
        /// solo al cambiar algo, sin asignar memoria en los cuadros quietos, y no toca la simulación: una gemela sin consola
        /// llega a la misma huella.
        /// </summary>
        private static void VpCampaign(Report report, DisplayCatalog display, DisplayDefinition frame, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            GameManager twin = Program.CreateGame(seed);
            game.Start();
            twin.Start();
            int tps = game.Config.TicksPerSecond;
            var layout = new ScreenLayout(display);
            DisplayDefinition full = display.Window("full"), window = display.Window("window"), compact = display.Window("compact");
            int w = 1920, h = 1080, percent = 100, frames = 0, quietFrames = 0, changes = 0, belowFrames = 0, sideFrames = 0, compactFrames = 0;
            long quietBytes = 0;
            double updateMs = 0, worstUs = 0;
            var events = new List<string>();
            var watch = new Stopwatch();
            for (int minute = 1; minute <= VpDays * 1440; minute++)
            {
                string evt = null;
                switch (minute)
                {
                    case 360:
                        WindowPlan p1 = WindowPlan.For(window, frame, 1920, 1080);
                        w = p1.Width;
                        h = p1.Height;
                        evt = "VENTANA " + w + "×" + h;
                        break;
                    case 720:
                        WindowPlan p2 = WindowPlan.For(compact, frame, 1920, 1080);
                        w = p2.Width;
                        h = p2.Height;
                        evt = "COMPACTA " + w + "×" + h;
                        break;
                    case 1080:
                        evt = "ESCALA 140 %";
                        percent = 140;
                        break;
                    case 1440:
                        WindowPlan p3 = WindowPlan.For(full, frame, 3440, 1440);
                        w = p3.Width;
                        h = p3.Height;
                        percent = 100;
                        evt = "PANORÁMICA " + w + "×" + h;
                        break;
                    case 1800:
                        w = 5120;
                        h = 1440;
                        evt = "SUPERPANORÁMICA " + w + "×" + h;
                        break;
                    case 2160:
                        w = 960;
                        h = 600;
                        evt = "VENTANA REDUCIDA " + w + "×" + h;
                        break;
                    case 2520:
                        w = 1920;
                        h = 1080;
                        percent = 80;
                        evt = "PANTALLA COMPLETA 1920×1080 AL 80 %";
                        break;
                }

                for (int f = 0; f < VpFps; f++)
                {
                    // Entre los minutos 730 y 760 el operador arrastra la ventana compacta hasta 1500×940.
                    if (minute >= 730 && minute < 760)
                    {
                        w = Math.Min(1500, w + 1);
                        h = Math.Min(940, h + 1);
                    }

                    bool quiet = minute % 120 == 60;
                    long before = quiet ? GC.GetAllocatedBytesForCurrentThread() : 0;
                    watch.Restart();
                    bool changed = layout.Update(w, h, percent, VpTabs);
                    watch.Stop();
                    if (quiet)
                    {
                        quietBytes += GC.GetAllocatedBytesForCurrentThread() - before;
                        quietFrames++;
                    }

                    double us = watch.Elapsed.TotalMilliseconds * 1000;
                    updateMs += watch.Elapsed.TotalMilliseconds;
                    worstUs = Math.Max(worstUs, us);
                    frames++;
                    if (changed) changes++;
                    ScreenArrangement a = layout.Current;
                    if (a.BelowMinimum) belowFrames++;
                    if (a.Radio == RadioDock.Side) sideFrames++;
                    if (a.CompactTabs) compactFrames++;
                }

                if (evt != null) events.Add("MIN " + minute + " " + evt + ": " + layout.Current.Aspect.Abbreviation + " ESCALA " + Vp(layout.Current.Scale, "0.00")
                                            + (layout.Current.Radio == RadioDock.Side ? " RADIO LATERAL" : " RADIO INFERIOR") + (layout.Current.CompactTabs ? " SECC. COMPACTAS" : string.Empty)
                                            + (layout.Current.BelowMinimum ? " BAJO MÍNIMO" : string.Empty));
                EnduranceActionsOf(game, minute, false);
                EnduranceActionsOf(twin, minute, false);
                if (minute % EnRefillMinutes == 0)
                {
                    BaseAmmo(game);
                    BaseAmmo(twin);
                }

                game.Step(tps);
                twin.Step(tps);
            }

            ulong hash = game.ComputeStateHash();
            ulong twinHash = twin.ComputeStateHash();
            foreach (string e in events) Line("  " + e);
            Line("CAMPAÑA: " + VpDays + " JORNADAS · " + frames + " CUADROS · " + layout.Solves + " CÁLCULOS · " + changes + " CAMBIOS DE DISPOSICIÓN (REVISIÓN "
                 + layout.Revision + ") · " + quietFrames + " CUADROS QUIETOS MEDIDOS: " + quietBytes + " B ASIGNADOS · COSTE MEDIO "
                 + Vp(updateMs * 1000 / Math.Max(1, frames), "0.00") + " µS, PEOR " + Vp(worstUs, "0") + " µS · CUADROS CON RADIO LATERAL " + sideFrames
                 + ", SECCIONES COMPACTAS " + compactFrames + ", BAJO MÍNIMO " + belowFrames + " · HUELLA " + (hash == twinHash ? "IGUAL A LA GEMELA SIN CONSOLA" : "DISTINTA"));
            report.Check("CAMPAÑA: dos jornadas con cambios de ventana, arrastre, panorámica, superpanorámica y escala; la disposición sigue a cada cambio, no asigna memoria en cuadros quietos, cuesta menos de 50 µs y no toca la simulación",
                hash == twinHash && quietBytes == 0 && quietFrames > 0 && changes >= 7 && sideFrames > 0 && compactFrames > 0 && belowFrames > 0
                && layout.Solves < frames / 10 && updateMs * 1000 / Math.Max(1, frames) < 50);
        }

        private static void VpNote(ScreenLayout layout, int w, int h, int percent, List<string> states, ref int changes)
        {
            if (layout.Update(w, h, percent, VpTabs)) changes++;
            ScreenArrangement a = layout.Current;
            string state = a.Aspect.Id + "|" + a.Radio + "|" + a.CompactTabs + "|" + a.BelowMinimum + "|" + a.Step;
            if (states.Count == 0 || states[states.Count - 1] != state) states.Add(state);
        }

        /// <summary>Reglas de la hoja: selector (la última línea, sin comentarios) y cuerpo.</summary>
        private static List<KeyValuePair<string, string>> VpRules(string uss)
        {
            string clean = Regex.Replace(uss, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline);
            var rules = new List<KeyValuePair<string, string>>();
            foreach (Match m in Regex.Matches(clean, @"([^{}]+)\{([^}]*)\}"))
            {
                string[] lines = m.Groups[1].Value.Trim().Split('\n');
                foreach (string selector in string.Join(" ", lines).Split(','))
                {
                    rules.Add(new KeyValuePair<string, string>(selector.Trim(), m.Groups[2].Value));
                }
            }

            return rules;
        }

        private static int VpPx(List<KeyValuePair<string, string>> rules, string selector, string property)
        {
            foreach (KeyValuePair<string, string> rule in rules)
            {
                if (rule.Key != selector) continue;
                Match m = Regex.Match(rule.Value, @"(?<![-\w])" + Regex.Escape(property) + @"\s*:\s*(\d+)px");
                if (m.Success) return int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            }

            return 0;
        }

        private static string Vp(double v, string format) => v.ToString(format, CultureInfo.InvariantCulture);
    }
}
