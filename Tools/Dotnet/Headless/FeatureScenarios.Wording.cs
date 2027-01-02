using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Data;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;
using Settings94 = Retaguardia.SaveSystem.Settings.CommandSettings;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int WdDays = 3;

        /// <summary>
        /// 0.0.94: pulido final de textos militares. (1) Censo estático: todos los textos de los treinta y tantos catálogos y
        /// todos los literales de las fuentes de Scripts pasan la norma de redacción de style.json (tono, ortografía con tilde,
        /// vocabulario sin anglicismos ni jerga, cifras con espacio de millares y tanto por ciento separado, calibre unido a
        /// la cifra, MÍN./MÁX./N.º); no queda una pareja de formas que difieran solo en la tilde sin declarar; todo código
        /// corto del código está en el índice o en el cuadro; cada código de catálogo sale de las letras de su nombre y cada
        /// abreviatura nombra un solo concepto. (2) Campaña de tres jornadas con la consola completa: cada pestaña, la ayuda
        /// con su sección ABREVIATURAS Y CÓDIGOS, la paleta y la ficha técnica, censadas cada hora por reflexión sobre los
        /// modelos, y el diario entero al final: cero faltas.
        /// </summary>
        private static void Wording(Report report, ulong seed)
        {
            GameCatalog catalog = GameCatalog.Load(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            var guide = new StyleGuide(catalog.Style);
            StyleCatalog style = catalog.Style;

            // ---------------------------------------------------------------- Censo estático
            var census = new TextCensus(guide);
            census.AddCatalog(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
            string scripts = Path.GetFullPath(Path.Combine(CatalogLocator.FindDirectory(), "..", "..", "..", "Scripts"));
            int files = 0;
            foreach (string file in Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
            {
                census.AddSource(file.Substring(scripts.Length + 1).Replace('\\', '/'), File.ReadAllText(file));
                files++;
            }

            List<string> variants = census.Variants();
            List<string> unlisted = census.UnlistedLabels();
            List<string> abbrFaults = census.AbbreviationFaults();
            Line("NORMA: " + style.Sections.Count + " SECCIONES · " + style.Words.Count + " FORMAS VETADAS · " + style.Patterns.Count + " PATRONES · "
                 + style.Pairs.Count + " HOMÓGRAFOS · " + style.Families.Count + " FAMILIAS DE CÓDIGOS · " + style.Legend.Count + " ENTRADAS EN EL CUADRO · "
                 + style.Abbreviations.Count + " ABREVIATURAS DEL CATÁLOGO");
            Line("CENSO ESTÁTICO: " + census.Summary() + " · " + files + " FUENTES");
            foreach (StyleFinding f in census.Findings.Take(20)) Line("  " + f);
            foreach (string v in variants.Take(10)) Line("  VARIANTE " + v);
            foreach (string u in unlisted.Take(10)) Line("  SIN CUADRO " + u);
            foreach (string a in abbrFaults.Take(10)) Line("  " + a);
            report.Check("NORMA: todos los textos de los catálogos y todos los literales de Scripts pasan la norma de redacción (tono, ortografía, vocabulario, cifras y abreviaturas)",
                census.CatalogTexts > 2900 && census.Literals > 7500 && files > 400 && census.FaultCount == 0);
            report.Check("NORMA: ninguna pareja de formas que difieren solo en la tilde queda sin declarar y todo código corto del código está en el índice o en el cuadro",
                variants.Count == 0 && unlisted.Count == 0);
            report.Check("CUADRO: cada código de catálogo sale de las letras de su nombre, cada truncamiento conserva la tilde y cada abreviatura nombra un solo concepto",
                abbrFaults.Count == 0 && style.Abbreviations.Count > 280);

            // Cada código de una familia marcada para la ayuda tiene ficha en ABREVIATURAS Y CÓDIGOS o término propio.
            GlossaryCatalog glossary = catalog.Glossary;
            GlossarySection abbrSection = glossary.Sections.FirstOrDefault(s => s.General);
            var headwords = new HashSet<string>(glossary.Entries.Select(e => AbbreviationRules.Normal(e.Headword)), StringComparer.Ordinal);
            foreach (GlossaryEntry e in glossary.Entries)
                foreach (string form in e.Forms) headwords.Add(AbbreviationRules.Normal(form));
            int explained = 0, unexplained = 0;
            var missing = new List<string>();
            foreach (StyleAbbreviation a in style.Abbreviations)
            {
                if (!a.Family.Glossary) continue;
                if (a.Family.Class == AbbreviationClass.Abbreviation && a.Abbr.IndexOf('.') < 0) continue;
                if (headwords.Contains(AbbreviationRules.Normal(a.Abbr))) explained++;
                else
                {
                    unexplained++;
                    missing.Add(a.Abbr + " (" + a.Source + ")");
                }
            }

            int legendCards = abbrSection == null ? 0 : abbrSection.Entries.Count(e => e.Derived && style.LegendOf(e.Headword) != null);
            Line("AYUDA · ABREVIATURAS Y CÓDIGOS: " + (abbrSection == null ? 0 : abbrSection.Cards) + " FICHAS (" + legendCards + " DEL CUADRO) · "
                 + explained + " CÓDIGOS EXPLICADOS, " + unexplained + " SIN EXPLICAR" + (missing.Count > 0 ? ": " + string.Join(", ", missing.Take(10)) : string.Empty));
            report.Check("AYUDA: la sección ABREVIATURAS Y CÓDIGOS explica cada entrada del cuadro y cada código de las familias marcadas que no tiene término propio",
                abbrSection != null && abbrSection.General && abbrSection.Cards > 100 && legendCards == style.Legend.Count(l => AbbreviationRules.Normal(l.Abbr).Length > 0
                    && glossary.Entries.First(e => AbbreviationRules.Normal(e.Headword) == AbbreviationRules.Normal(l.Abbr) || e.Forms.Any(f => AbbreviationRules.Normal(f) == AbbreviationRules.Normal(l.Abbr))).Section == abbrSection)
                && unexplained == 0);

            // ---------------------------------------------------------------- Campaña con la consola completa
            GameManager game = Program.CreateGame(seed);
            game.Start();
            var cg = new PfCommand();
            var model = new CommandCenterModel();
            var settings = new Settings94(catalog.Settings);
            SettingsBridge.Apply(settings, model);
            var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions());
            var live = new TextCensus(guide);
            int tps = game.Config.TicksPerSecond;
            int tab = 0, harvests = 0, helpCards = 0, sheets = 0, palettes = 0;
            var tabsSeen = new HashSet<CommandTab>();
            model.Tabs.Select(CommandTab.Command);
            for (int minute = 1; minute <= WdDays * 1440; minute++)
            {
                cg.Decide(game);
                EnduranceActionsOf(game, minute, true);
                if (minute % EnRefillMinutes == 0) BaseAmmo(game);
                game.Step(tps);

                if (minute % 20 == 0)
                {
                    for (int k = 0; k < 11; k++)
                    {
                        tab = (tab + 1) % 11;
                        if (model.Tabs.Select((CommandTab)tab)) break;
                    }

                    model.RefreshFast(game);
                    model.RefreshSlow(game, saves, null);
                    if (minute % 60 == 0)
                    {
                        live.AddModel(model, "CONSOLA " + model.Tabs.Selected.ToString().ToUpperInvariant());
                        tabsSeen.Add(model.Tabs.Selected);
                        harvests++;
                    }
                }

                // Ayuda: la sección de la pestaña y la de ABREVIATURAS Y CÓDIGOS, ficha a ficha.
                if (minute % 360 == 0)
                {
                    model.Help.OpenFor(model.Tabs.Selected, string.Empty, "EN LA AYUDA A LA VISTA:");
                    model.Help.Refresh(game);
                    live.AddModel(model.Help, "AYUDA " + model.Tabs.Selected.ToString().ToUpperInvariant());
                    int index = model.Help.Sections.ToList().FindIndex(s => s.General);
                    if (index >= 0)
                    {
                        model.Help.SelectSection(index);
                        foreach (GlossaryEntry e in model.Help.Section.Entries.ToList())
                        {
                            model.Help.Select(e);
                            model.Help.Refresh(game);
                            live.AddModel(model.Help, "AYUDA ABREVIATURAS " + e.Headword);
                            helpCards++;
                        }
                    }

                    model.Help.Hide();
                }

                // Paleta y ficha técnica sobre la pestaña a la vista.
                if (minute % 240 == 0)
                {
                    model.Palette.Show(game, settings);
                    model.Palette.SetQuery("ficha tecnica");
                    model.Palette.Refresh(game, settings);
                    live.AddModel(model.Palette, "PALETA");
                    palettes++;
                    model.Palette.Hide();
                    foreach (InspectionTarget t in new[] { InspectionTarget.Line, InspectionTarget.Convoy, InspectionTarget.Sector })
                    {
                        var sheet = new InspectionModel();
                        if (!sheet.ShowFirst(game, t)) continue;
                        sheet.Refresh(game);
                        live.AddModel(sheet, "FICHA " + t.ToString().ToUpperInvariant());
                        sheets++;
                        sheet.Close();
                    }
                }
            }

            live.AddLog(game.Log);
            Line("CENSO EN CAMPAÑA: " + live.Summary() + " · " + harvests + " RECORRIDOS DE LA CONSOLA EN " + tabsSeen.Count + " PESTAÑAS · "
                 + helpCards + " FICHAS DE AYUDA LEÍDAS · " + palettes + " PALETAS · " + sheets + " FICHAS TÉCNICAS · " + game.Log.Count + " PARTES EN EL DIARIO");
            foreach (StyleFinding f in live.Findings.Take(30)) Line("  " + f);
            List<string> liveVariants = live.Variants();
            foreach (string v in liveVariants.Take(10)) Line("  VARIANTE " + v);
            report.Check("CAMPAÑA: tres jornadas con cada pestaña, la ayuda, la paleta, las fichas y el diario entero censados y sin una falta de redacción",
                harvests > 60 && tabsSeen.Count >= 8 && helpCards > 100 && sheets > 10 && live.ModelTexts > 10000 && live.LogTexts > 500 && live.FaultCount == 0 && liveVariants.Count == 0);
            game.Dispose();
        }
    }
}
