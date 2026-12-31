using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;
using Settings85 = Retaguardia.SaveSystem.Settings.CommandSettings;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int P6Days = 3;

        /// <summary>
        /// 0.0.85: cierre de Fase 6. (1) Contraste de la hoja de estilo en el tema normal y en el de alto contraste: cada
        /// color de texto sobre cada fondo de panel, cada regla con color y fondo propios y cada elemento sobre el fondo de
        /// su bloque. (2) Campaña integral de tres jornadas con la consola completa recorriendo las pestañas, la paleta, la
        /// FICHA TÉCNICA abierta sobre cada línea, convoy y sector y fijada en un convoy hasta su disolución: todos los
        /// partes del diario y todos los textos de la consola pasan la auditoría de tono, ninguna ficha muestra valores sin
        /// resolver, la ficha cuesta poco y la campaña es la misma que la de una gemela sin consola.
        /// </summary>
        private static void PhaseSix(Report report, ulong seed)
        {
            P6Contrast(report);
            P6Campaign(report, seed);
        }

        // ---------------------------------------------------------------- Contraste

        private static void P6Contrast(Report report)
        {
            string uss = File.ReadAllText(Path.Combine(CatalogLocator.FindDirectory(), "..", "UI", "CommandCenter.uss"));
            List<KeyValuePair<string, string>> rules = VpRules(uss);
            Dictionary<string, string> normal = P6Vars(rules, ".cc-root");
            Dictionary<string, string> high = P6Vars(rules, ".cc-root.cc-root--contrast");
            foreach (KeyValuePair<string, string> v in normal)
            {
                if (!high.ContainsKey(v.Key)) high[v.Key] = v.Value;
            }

            string[] fores = { "--c-text", "--c-dim", "--c-amber", "--c-red", "--c-green" };
            string[] backs = { "--c-bg", "--c-panel", "--c-panel-2" };
            var paletteFaults = new List<string>();
            double paletteMin = double.MaxValue, highMin = double.MaxValue;
            foreach (bool hc in new[] { false, true })
            {
                Dictionary<string, string> theme = hc ? high : normal;
                foreach (string f in fores)
                {
                    foreach (string b in backs)
                    {
                        double r = P6Ratio(theme[f], theme[b]);
                        paletteMin = Math.Min(paletteMin, r);
                        if (r < 4.5) paletteFaults.Add((hc ? "AC " : string.Empty) + f + " SOBRE " + b + " " + Vp(r, "0.00"));
                    }

                    double r3 = P6Ratio(theme[f], theme["--c-panel-3"]);
                    if (r3 < 3.0) paletteFaults.Add((hc ? "AC " : string.Empty) + f + " SOBRE --c-panel-3 " + Vp(r3, "0.00"));
                    if (hc)
                    {
                        double r7 = P6Ratio(theme[f], theme["--c-bg"]);
                        highMin = Math.Min(highMin, r7);
                        if (r7 < 7) paletteFaults.Add("AC " + f + " SOBRE FONDO " + Vp(r7, "0.00") + " (MENOS DE 7)");
                    }
                }
            }

            Line("CONTRASTE · PALETA: " + fores.Length + " COLORES DE TEXTO × 4 FONDOS EN DOS TEMAS · MÍNIMO " + Vp(paletteMin, "0.00")
                 + " SOBRE PANELES · ALTO CONTRASTE SOBRE FONDO ≥ " + Vp(highMin, "0.00") + " · " + paletteFaults.Count + " FALTAS"
                 + (paletteFaults.Count > 0 ? ": " + string.Join("; ", paletteFaults.Take(6)) : string.Empty));
            report.Check("CONTRASTE · PALETA: todo color de texto alcanza 4.5:1 sobre fondo y paneles y 3:1 sobre el panel más claro en ambos temas, y el alto contraste supera 7:1 sobre el fondo",
                paletteFaults.Count == 0);

            // Reglas con color y fondo propios.
            var pairFaults = new List<string>();
            int pairs = 0;
            double pairMin = double.MaxValue;
            var blockBacks = new Dictionary<string, List<string>>();
            var elements = new List<KeyValuePair<string, string>>();
            foreach (KeyValuePair<string, string> rule in rules)
            {
                string sel = rule.Key;
                if (sel.IndexOf(' ') >= 0 || sel.IndexOf(':') >= 0 || !sel.StartsWith(".", StringComparison.Ordinal)) continue;
                string color = P6Prop(rule.Value, "color");
                string back = P6Prop(rule.Value, "background-color");
                if (color != null && back != null)
                {
                    foreach (bool hc in new[] { false, true })
                    {
                        Dictionary<string, string> theme = hc ? high : normal;
                        string fc = P6Resolve(color, theme), bc = P6Resolve(back, theme);
                        if (fc == null || bc == null) continue;
                        pairs++;
                        double r = P6Ratio(fc, bc);
                        pairMin = Math.Min(pairMin, r);
                        if (r < 4.5) pairFaults.Add((hc ? "AC " : string.Empty) + sel + " " + Vp(r, "0.00"));
                    }
                }

                string first = sel.Substring(1).Split('.')[0];
                if (back != null && first.IndexOf("__", StringComparison.Ordinal) < 0)
                {
                    string block = first.Split(new[] { "--" }, StringSplitOptions.None)[0];
                    if (!blockBacks.TryGetValue(block, out List<string> list)) blockBacks[block] = list = new List<string>();
                    list.Add(back);
                }
                else if (color != null && back == null && sel.IndexOf('.', 1) < 0 && first.IndexOf("__", StringComparison.Ordinal) > 0)
                {
                    elements.Add(new KeyValuePair<string, string>(sel, color));
                }
            }

            Line("CONTRASTE · REGLAS CON COLOR Y FONDO: " + pairs + " PARES EN DOS TEMAS · MÍNIMO " + Vp(pairMin, "0.00") + " · " + pairFaults.Count + " FALTAS"
                 + (pairFaults.Count > 0 ? ": " + string.Join("; ", pairFaults.Take(6)) : string.Empty));
            report.Check("CONTRASTE · REGLAS: toda regla que fija color y fondo alcanza 4.5:1 (banda de alerta fija incluida)", pairs > 40 && pairFaults.Count == 0);

            var elementFaults = new List<string>();
            int elementPairs = 0;
            double elementMin = double.MaxValue;
            foreach (KeyValuePair<string, string> e in elements)
            {
                string block = e.Key.Substring(1).Split(new[] { "__" }, StringSplitOptions.None)[0];
                if (!blockBacks.TryGetValue(block, out List<string> list)) continue;
                foreach (string back in list.Distinct())
                {
                    foreach (bool hc in new[] { false, true })
                    {
                        Dictionary<string, string> theme = hc ? high : normal;
                        string fc = P6Resolve(e.Value, theme), bc = P6Resolve(back, theme);
                        if (fc == null || bc == null) continue;
                        elementPairs++;
                        double r = P6Ratio(fc, bc);
                        elementMin = Math.Min(elementMin, r);
                        if (r < 4.5) elementFaults.Add((hc ? "AC " : string.Empty) + e.Key + " SOBRE ." + block + " " + Vp(r, "0.00"));
                    }
                }
            }

            Line("CONTRASTE · ELEMENTOS SOBRE SU BLOQUE: " + elements.Count + " ELEMENTOS CON COLOR, " + blockBacks.Count + " BLOQUES CON FONDO, " + elementPairs
                 + " PARES · MÍNIMO " + Vp(elementMin, "0.00") + " · " + elementFaults.Count + " FALTAS"
                 + (elementFaults.Count > 0 ? ": " + string.Join("; ", elementFaults.Take(6)) : string.Empty));
            report.Check("CONTRASTE · ELEMENTOS: el texto de cada elemento alcanza 4.5:1 sobre cada fondo de su bloque y de sus variantes (ficha técnica incluida)",
                elementPairs > 150 && elementFaults.Count == 0 && blockBacks.ContainsKey("inspect"));
        }

        private static Dictionary<string, string> P6Vars(List<KeyValuePair<string, string>> rules, string selector)
        {
            var vars = new Dictionary<string, string>();
            foreach (KeyValuePair<string, string> rule in rules)
            {
                if (rule.Key != selector) continue;
                foreach (Match m in Regex.Matches(rule.Value, @"(--c-[a-z0-9-]+)\s*:\s*(#[0-9A-Fa-f]{6})"))
                {
                    vars[m.Groups[1].Value] = m.Groups[2].Value;
                }
            }

            return vars;
        }

        private static string P6Prop(string body, string property)
        {
            Match m = Regex.Match(body, @"(?<![-\w])" + Regex.Escape(property) + @"\s*:\s*([^;]+);");
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }

        private static string P6Resolve(string value, Dictionary<string, string> theme)
        {
            Match v = Regex.Match(value, @"^var\((--c-[a-z0-9-]+)\)$");
            if (v.Success) return theme.TryGetValue(v.Groups[1].Value, out string hex) ? hex : null;
            Match h = Regex.Match(value, @"^#([0-9A-Fa-f]{6}|[0-9A-Fa-f]{3})$");
            if (!h.Success) return null;
            string s = h.Groups[1].Value;
            return s.Length == 3 ? "#" + s[0] + s[0] + s[1] + s[1] + s[2] + s[2] : "#" + s;
        }

        private static double P6Luminance(string hex)
        {
            double Channel(int at)
            {
                double c = int.Parse(hex.Substring(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
                return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            }

            return 0.2126 * Channel(1) + 0.7152 * Channel(3) + 0.0722 * Channel(5);
        }

        private static double P6Ratio(string a, string b)
        {
            double la = P6Luminance(a), lb = P6Luminance(b);
            return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
        }

        // ---------------------------------------------------------------- Campaña integral

        private sealed class P6Audit
        {
            public long Strings;
            public long Messages;
            public readonly List<string> Faults = new List<string>();
            public readonly HashSet<string> Seen = new HashSet<string>();

            public void Check(string where, string text, ToneStyle style)
            {
                if (string.IsNullOrEmpty(text)) return;
                // Códigos de transferencia y claves internas: sin espacios y largos, no son texto para el operador.
                if (text.Length > 40 && text.IndexOf(' ') < 0) return;
                if (where.StartsWith("DIARIO", StringComparison.Ordinal)) Messages++;
                else Strings++;
                string fault = ToneAudit.Fault(text, style);
                if (fault == null) return;
                string key = where + "|" + fault;
                if (Seen.Add(key) && Faults.Count < 40) Faults.Add(where + ": " + fault + " · " + (text.Length > 90 ? text.Substring(0, 90) : text));
            }
        }

        private static void P6Campaign(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            GameManager twin = Program.CreateGame(seed);
            game.Start();
            twin.Start();
            var cg = new PfCommand();
            var ct = new PfCommand();
            var model = new CommandCenterModel();
            game.Context.Services.TryGet(out GameCatalog catalog);
            var settings = new Settings85(catalog.Settings);
            SettingsBridge.Apply(settings, model);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions());
            int tps = game.Config.TicksPerSecond;
            var tone = new P6Audit();
            var sheets = new P6Audit();
            long lastSequence = -1;
            int tab = 0;
            int sheetsOpened = 0, sheetRows = 0, gone = 0, history = 0, steps = 0, paletteOpens = 0;
            var levels = new int[4];
            var targets = new int[3];
            var watch = new Stopwatch();
            long refreshes = 0;
            double worstMs = 0, totalMs = 0;
            int collected = 0;
            string pinned = null;
            string goneText = string.Empty;
            var pin = new InspectionModel();
            model.Tabs.Select(CommandTab.Command);
            for (int minute = 1; minute <= P6Days * 1440; minute++)
            {
                cg.Decide(game);
                ct.Decide(twin);
                EnduranceActionsOf(game, minute, true);
                EnduranceActionsOf(twin, minute, true);
                if (minute % EnRefillMinutes == 0)
                {
                    BaseAmmo(game);
                    BaseAmmo(twin);
                }

                game.Step(tps);
                twin.Step(tps);

                // Diario: cada parte nuevo pasa la auditoría como mensaje compuesto.
                MilitaryLog log = game.Log;
                for (int i = log.Count - 1; i >= 0; i--)
                {
                    LogEntry e = log[i];
                    if (e.Sequence <= lastSequence) break;
                    tone.Check("DIARIO " + e.Origin, e.Message, ToneStyle.Message);
                }

                if (log.Count > 0) lastSequence = log[log.Count - 1].Sequence;

                // Consola: una pestaña distinta cada 20 minutos y refresco completo.
                if (minute % 20 == 0)
                {
                    for (int k = 0; k < 11; k++)
                    {
                        tab = (tab + 1) % 11;
                        if (model.Tabs.Select((CommandTab)tab)) break;
                    }

                    model.RefreshFast(game);
                    model.RefreshSlow(game, saves, null);
                    if (minute % 120 == 0) P6Walk(model, "CONSOLA " + model.Tabs.Selected.ToString().ToUpperInvariant(), tone, 0, new HashSet<object>(ReferenceComparer.Instance));
                }

                // Paleta: la orden FICHA TÉCNICA se cursa por la misma vía que su atajo.
                if (minute % 240 == 0)
                {
                    model.Palette.Show(game, settings);
                    model.Palette.SetQuery("ficha tecnica");
                    model.Palette.Refresh(game, settings);
                    PaletteRow row = model.Palette.Results.FirstOrDefault(r => r.Entry != null && r.Entry.Id == "pal.view.inspect");
                    if (row != null)
                    {
                        PaletteOutcome outcome = model.Palette.Execute(game, row);
                        if (outcome.Kind == PaletteOutcomeKind.Console && outcome.Action == ShortcutAction.Inspect)
                        {
                            string convoy = model.Map.SelectionKind == MapSelectionKind.Convoy ? model.Map.SelectionId : null;
                            if (model.Inspection.Toggle(game, model.Tabs.Selected, convoy, model.Front.SelectedId)) paletteOpens++;
                            if (model.Inspection.Open)
                            {
                                model.RefreshSlow(game, saves, null);
                                P6Sheet(model.Inspection, sheets, levels, ref sheetRows, ref history);
                                model.Inspection.Close();
                            }
                        }
                    }

                    model.Palette.Hide();
                }

                // Fichas: cada 90 minutos se recorre cada clase entera con SIGUIENTE; los convoyes, cada 10 minutos.
                if (minute % 10 == 0)
                {
                    InspectionModel m = model.Inspection;
                    for (int t = 0; t < 3; t++)
                    {
                        if (t != (int)InspectionTarget.Convoy && minute % 90 != 0) continue;
                        if (!m.ShowFirst(game, (InspectionTarget)t)) continue;
                        int count = m.Keys.Count;
                        for (int k = 0; k < count; k++)
                        {
                            if (k > 0 && m.Step(game, 1)) steps++;
                            int collections = GC.CollectionCount(0);
                            watch.Restart();
                            m.Refresh(game);
                            watch.Stop();
                            refreshes++;
                            P6Worst(watch, collections, ref worstMs, ref collected);
                            totalMs += watch.Elapsed.TotalMilliseconds;
                            sheetsOpened++;
                            targets[t]++;
                            P6Sheet(m, sheets, levels, ref sheetRows, ref history);
                        }

                        m.Close();
                    }
                }

                // Ficha fijada en el primer convoy que aparezca hasta que el convoy se disuelva.
                if (pinned == null && minute % 10 == 0 && pin.ShowFirst(game, InspectionTarget.Convoy)) pinned = pin.Key;
                if (pinned != null && !pin.Gone)
                {
                    int collections = GC.CollectionCount(0);
                    watch.Restart();
                    pin.Refresh(game);
                    watch.Stop();
                    refreshes++;
                    P6Worst(watch, collections, ref worstMs, ref collected);
                    totalMs += watch.Elapsed.TotalMilliseconds;
                    if (pin.Gone)
                    {
                        gone++;
                        goneText = "MIN " + minute + " " + pin.Title + ": " + pin.Subtitle + " · " + pin.History.Count + " PARTES";
                        P6Sheet(pin, sheets, levels, ref sheetRows, ref history);
                    }
                }
            }

            ulong hash = game.ComputeStateHash();
            ulong twinHash = twin.ComputeStateHash();
            Line("TONO · DIARIO: " + tone.Messages + " PARTES AUDITADOS · CONSOLA: " + tone.Strings + " TEXTOS AUDITADOS EN " + P6Days + " JORNADAS · "
                 + tone.Faults.Count + " FALTAS DISTINTAS");
            foreach (string f in tone.Faults.Take(40)) Line("  " + f);
            report.Check("TONO: cada parte del diario y cada texto de la consola de tres jornadas pasan la auditoría (sin exclamaciones, emoticonos, registro coloquial, NaN, infinito ni marcadores)",
                tone.Messages > 500 && tone.Strings > 100000 && tone.Faults.Count == 0);

            Line("FICHA TÉCNICA: " + sheetsOpened + " FICHAS (" + targets[0] + " DE LÍNEA, " + targets[1] + " DE CONVOY, " + targets[2] + " DE SECTOR) · " + steps
                 + " PASOS CON SIGUIENTE · " + sheetRows + " FILAS: " + levels[1] + " NORMALES, " + levels[2] + " EN AVISO, " + levels[3] + " EN ALARMA, "
                 + levels[0] + " INFORMATIVAS · " + history + " PARTES EN HISTORIAL · " + paletteOpens + " APERTURAS DESDE LA PALETA · "
                 + sheets.Strings + " TEXTOS AUDITADOS, " + sheets.Faults.Count + " FALTAS");
            foreach (string f in sheets.Faults.Take(8)) Line("  " + f);
            Line("FICHA FIJADA: " + (goneText.Length > 0 ? goneText : "EL CONVOY " + (pinned ?? "-") + " SIGUE EN LA RELACIÓN"));
            report.Check("FICHA TÉCNICA: abierta sobre todas las líneas, convoyes y sectores, con umbrales en aviso y alarma, historial del diario, apertura desde la paleta y sin valores sin resolver",
                targets[0] > 20 && targets[1] > 5 && targets[2] > 20 && steps > 30 && levels[1] > 100 && levels[2] + levels[3] > 0 && history > 50 && paletteOpens > 3
                && sheets.Faults.Count == 0);
            report.Check("FICHA FIJADA: el convoy disuelto deja la ficha con sus últimos datos y la marca SIN DATOS EN VIVO", gone == 1 && goneText.Contains("SIN DATOS EN VIVO"));
            Line("CAMPAÑA: " + refreshes + " REFRESCOS DE FICHA, MEDIA " + Vp(totalMs / Math.Max(1, refreshes), "0.000") + " MS, EL PEOR " + Vp(worstMs, "0.00") + " MS"
                + (collected > 0 ? " (" + collected + " CON RECOLECCIÓN DE MEMORIA EN CURSO, FUERA DEL PEOR)" : string.Empty) + " · HUELLA " + (hash == twinHash ? "IGUAL A LA GEMELA SIN CONSOLA" : "DISTINTA"));
            report.Check("CAMPAÑA: la consola completa, la paleta y las fichas no tocan la simulación y la ficha se refresca en menos de 5 ms", hash == twinHash && worstMs < 5 && collected * 20 < Math.Max(1, refreshes));
            game.Dispose();
            twin.Dispose();
        }

        /// <summary>
        /// Peor refresco de ficha (0.0.86). Un refresco durante el que corre una recolección de memoria no cuenta para el
        /// peor: la pausa es del recolector del proceso entero (en la batería completa acumula el montón de todos los
        /// escenarios anteriores), no de la ficha. Se cuentan aparte y la comprobación exige que sean menos del 5 %.
        /// </summary>
        private static void P6Worst(System.Diagnostics.Stopwatch watch, int collections, ref double worstMs, ref int collected)
        {
            if (GC.CollectionCount(0) != collections)
            {
                collected++;
                return;
            }

            worstMs = Math.Max(worstMs, watch.Elapsed.TotalMilliseconds);
        }

        private static void P6Sheet(InspectionModel m, P6Audit audit, int[] levels, ref int rows, ref int history)
        {
            audit.Check("FICHA TÍTULO", m.Title, ToneStyle.Message);
            audit.Check("FICHA SUBTÍTULO", m.Subtitle, ToneStyle.Message);
            audit.Check("FICHA RESUMEN", m.Summary, ToneStyle.Message);
            audit.Check("FICHA POSICIÓN", m.PositionText, ToneStyle.Message);
            if (m.Sections.Count == 0) audit.Faults.Add("FICHA SIN APARTADOS: " + m.Title);
            foreach (InspectionSection s in m.Sections)
            {
                audit.Check("FICHA APARTADO", s.Title, ToneStyle.Label);
                if (s.Rows.Count == 0) audit.Faults.Add("APARTADO VACÍO: " + m.Title + " · " + s.Title);
                foreach (InspectionRow r in s.Rows)
                {
                    rows++;
                    levels[(int)r.Level]++;
                    audit.Check("FICHA RÓTULO " + s.Title, r.Label, ToneStyle.Label);
                    audit.Check("FICHA VALOR " + s.Title + " · " + r.Label, r.Value, ToneStyle.Message);
                    if (r.Value.Length == 0) audit.Faults.Add("FILA SIN VALOR: " + m.Title + " · " + r.Label);
                    if (Regex.IsMatch(r.Value, @"(?<![\w.])-\d")) audit.Faults.Add("VALOR NEGATIVO: " + m.Title + " · " + r.Label + " " + r.Value);
                }
            }

            foreach (InspectionNote n in m.History)
            {
                history++;
                audit.Check("FICHA HISTORIAL", n.Text, ToneStyle.Message);
            }
        }

        /// <summary>Recorre por reflexión los textos públicos de la consola: propiedades de texto, listas y submodelos.</summary>
        private static void P6Walk(object node, string where, P6Audit audit, int depth, HashSet<object> visited)
        {
            if (node == null || depth > 5 || !visited.Add(node)) return;
            Type type = node.GetType();
            foreach (PropertyInfo p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (p.GetIndexParameters().Length > 0) continue;
                Type pt = p.PropertyType;
                object value;
                try
                {
                    if (pt != typeof(string) && !typeof(IEnumerable).IsAssignableFrom(pt) && !P6Presentation(pt)) continue;
                    value = p.GetValue(node);
                }
                catch (Exception)
                {
                    continue;
                }

                if (value is string s)
                {
                    audit.Check(where + "." + p.Name, s, ToneStyle.Message);
                }
                else if (value is IEnumerable list)
                {
                    int n = 0;
                    foreach (object item in list)
                    {
                        if (n++ > 60) break;
                        if (item is string t) audit.Check(where + "." + p.Name + "[]", t, ToneStyle.Message);
                        else if (item != null && P6Presentation(item.GetType())) P6Walk(item, where + "." + p.Name + "[]", audit, depth + 1, visited);
                    }
                }
                else if (value != null)
                {
                    P6Walk(value, where + "." + p.Name, audit, depth + 1, visited);
                }
            }
        }

        private static bool P6Presentation(Type t) => t.IsClass && t != typeof(string) && t.Namespace == "Retaguardia.Presentation";

        private sealed class ReferenceComparer : IEqualityComparer<object>
        {
            public static readonly ReferenceComparer Instance = new ReferenceComparer();

            public new bool Equals(object a, object b) => ReferenceEquals(a, b);

            public int GetHashCode(object o) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
        }
    }
}
