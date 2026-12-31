using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Industry.Manual;
using Retaguardia.Presentation;
using Retaguardia.Progression.Contracts;
using Retaguardia.Progression.Executive;
using Retaguardia.Progression.Research;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem.Settings;
using KeySettings = Retaguardia.SaveSystem.Settings.CommandSettings;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int PlDays = 3;
        private const int PlOrderEvery = 20;
        private const int PlRefuseEvery = 240;
        private const int PlTypeEvery = 360;

        /// <summary>
        /// 0.0.78: la paleta de órdenes sobre una campaña real de tres jornadas, operada por la red de industria. Se comprueba
        /// el catálogo contra los atajos de teclado, que cada orden de consola sale la primera por su rótulo y por su rótulo
        /// abreviado y sin acentos, y que el mando, cursando cada veinte minutos una orden de partida desde la paleta (obras,
        /// producción manual, expedientes, contratos, órdenes ejecutivas), obtiene lo mismo que una gemela que recibe esas
        /// órdenes directamente: mismo resultado orden a orden y misma huella al cierre. Las filas no disponibles no se cursan.
        /// Se mide el coste de cada pulsación y de la revisión por minuto.
        /// </summary>
        private static void Palette(Report report, ulong seed)
        {
            GameManager game = Program.CreateGameUnstarted(new GameConfig { Seed = seed });
            GameManager twin = Program.CreateGameUnstarted(new GameConfig { Seed = seed });
            game.Start();
            twin.Start();
            game.Context.Services.TryGet(out GameCatalog catalog);
            PaletteCatalog entries = catalog != null && catalog.HasPalette ? catalog.Palette : PaletteCatalog.Empty;
            var settings = new KeySettings(catalog != null ? catalog.Settings : (IReadOnlyList<SettingDefinition>)Array.Empty<SettingDefinition>());

            // Catálogo: cada atajo (salvo el de la paleta) tiene su orden de consola, con la misma acción, y están las cinco familias.
            int faults = 0;
            var keyIds = catalog.Settings.Where(s => s.Kind == SettingKind.Key && s.Id != SettingIds.PaletteKey).Select(s => s.Id).ToList();
            var consoleKeys = entries.Console.Select(d => d.ShortcutId).ToList();
            faults += keyIds.Count(k => !consoleKeys.Contains(k)) + consoleKeys.Count(k => !keyIds.Contains(k));
            foreach (PaletteDefinition d in entries.Console)
            {
                if (!ShortcutMap.TryAction(d.ShortcutId, out ShortcutAction action, out CommandTab tab) || action.ToString() != d.Action) faults++;
                else if (d.Action == PaletteActions.Tab && InstructionModel.TabOf(d.Tab) != tab) faults++;
            }

            int families = PaletteFamilies.All.Count(f => entries.Orders.Any(d => d.Family == f));
            Line(string.Format(CultureInfo.InvariantCulture, "PALETA: {0} ENTRADAS · {1} ÓRDENES DE CONSOLA PARA {2} ATAJOS · {3} PLANTILLAS DE PARTIDA EN {4} FAMILIAS · {5} FALLOS DE CATÁLOGO",
                entries.Count, entries.Console.Count, keyIds.Count, entries.Orders.Count, families, faults));
            report.Check("CATÁLOGO: palette.json da una orden de consola por atajo de teclado, con su misma acción y pestaña, y plantillas para las cinco familias de órdenes de partida",
                faults == 0 && entries.Console.Count == keyIds.Count && families == PaletteFamilies.All.Length);

            var palette = new CommandPaletteModel();
            palette.Show(game, settings);

            // Búsqueda: por el rótulo exacto, por el rótulo en minúsculas sin acentos y por las tres primeras letras de cada palabra.
            int byName = 0, byFolded = 0, byShort = 0, outcomes = 0;
            foreach (PaletteDefinition d in entries.Console)
            {
                palette.SetQuery(d.Name);
                if (palette.Results.Count > 0 && palette.Results[0].Entry == d) byName++;
                palette.SetQuery(TextFold.FoldText(d.Name).ToLowerInvariant());
                if (palette.Results.Count > 0 && palette.Results[0].Entry == d) byFolded++;
                palette.SetQuery(string.Join(" ", TextFold.Words(d.Name).Select(w => w.Length > 3 ? w.Substring(0, 3) : w)).ToLowerInvariant());
                if (palette.Results.Take(3).Any(r => r.Entry == d)) byShort++;

                // Cursarla devuelve a la consola la misma acción que su atajo.
                PaletteRow row = palette.All.First(r => r.Entry == d);
                PaletteOutcome o = palette.Execute(game, row);
                ShortcutMap.TryAction(d.ShortcutId, out ShortcutAction expected, out CommandTab expectedTab);
                if (o.Kind == PaletteOutcomeKind.Console && o.Action == expected && o.Tab == expectedTab && !palette.Open) outcomes++;
                palette.Show(game, settings);
            }

            int n = entries.Console.Count;
            Line(string.Format(CultureInfo.InvariantCulture, "BÚSQUEDA: PRIMERA POR SU RÓTULO {0}/{1} · SIN ACENTOS EN MINÚSCULAS {2}/{1} · ABREVIADA (3 LETRAS POR PALABRA) ENTRE LAS 3 PRIMERAS {3}/{1} · ACCIÓN DEVUELTA A LA CONSOLA {4}/{1}",
                byName, n, byFolded, byShort, outcomes));
            report.Check("BÚSQUEDA: cada orden de consola sale la primera por su rótulo, también en minúsculas y sin acentos, y abreviada entre las tres primeras",
                byName == n && byFolded == n && byShort == n);
            report.Check("CONSOLA: cursar una orden de consola desde la paleta devuelve la misma acción y pestaña que su atajo y cierra la paleta", outcomes == n);
            palette.SetQuery(string.Empty);

            var og = new IndustryOperator(IndustryOperator.PlanUpTo(15)) { MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true };
            var ot = new IndustryOperator(IndustryOperator.PlanUpTo(15)) { MagazineThreshold = 0.5, SaveForMagazine = true, UseQueues = true };
            int tps = game.Config.TicksPerSecond;
            var issued = PaletteFamilies.All.ToDictionary(f => f, f => 0, StringComparer.Ordinal);
            var maxRows = PaletteFamilies.All.ToDictionary(f => f, f => 0, StringComparer.Ordinal);
            int familyTurn = 0, foundFirst = 0, agree = 0, compared = 0, refused = 0, refusedClean = 0, maxAll = 0;
            ISimCommand paletteCommand = null, twinCommand = null;
            string firstDisagreement = null;
            var scanWatch = new Stopwatch();
            long scans = 0;
            var keyWatch = new Stopwatch();
            long keystrokes = 0, keyBytes = 0;
            for (int minute = 1; minute <= PlDays * 1440; minute++)
            {
                // La paleta revisa la disponibilidad al cambiar el minuto y recoge el resultado de la orden anterior.
                long scansBefore = palette.Scans;
                scanWatch.Start();
                palette.Refresh(game, settings);
                scanWatch.Stop();
                scans += palette.Scans - scansBefore;
                if (paletteCommand != null)
                {
                    bool a = CommandPaletteModel.Outcome(paletteCommand, out string da);
                    bool b = CommandPaletteModel.Outcome(twinCommand, out string db);
                    compared++;
                    if (a == b && da == db) agree++;
                    else firstDisagreement ??= paletteCommand.Name + ": PALETA " + a + " (" + da + ") · GEMELA " + b + " (" + db + ")";
                    paletteCommand = null;
                    twinCommand = null;
                }

                foreach (string f in PaletteFamilies.All) maxRows[f] = Math.Max(maxRows[f], palette.All.Count(r => r.Kind == PaletteKind.Order && r.Entry.Family == f));
                maxAll = Math.Max(maxAll, palette.All.Count);

                if (minute % PlOrderEvery == 0)
                {
                    // Orden de partida por turno de familia: la primera fila disponible, buscada por su rótulo.
                    PaletteRow row = null;
                    for (int k = 0; k < PaletteFamilies.All.Length && row == null; k++)
                    {
                        string family = PaletteFamilies.All[(familyTurn + k) % PaletteFamilies.All.Length];
                        row = palette.All.FirstOrDefault(r => r.Kind == PaletteKind.Order && r.Entry.Family == family && r.Available
                            && (family != PaletteFamilies.Manual || r.Entry.Amount == new[] { 1, 5, 10 }[(minute / PlOrderEvery) % 3]));
                    }

                    familyTurn++;
                    if (row != null)
                    {
                        palette.SetQuery(row.Title);
                        if (palette.Results.Count > 0 && ReferenceEquals(palette.Results[0], row)) foundFirst++;
                        PaletteOutcome o = palette.Execute(game);
                        if (o.Kind == PaletteOutcomeKind.Order)
                        {
                            issued[row.Entry.Family]++;
                            paletteCommand = o.Command;
                            twinCommand = PlDirect(row);
                            twin.Enqueue(twinCommand);
                        }

                        palette.SetQuery(string.Empty);
                    }
                }

                if (minute % PlRefuseEvery == 0)
                {
                    // Una fila no disponible no llega al núcleo.
                    PaletteRow blocked = palette.All.FirstOrDefault(r => r.Kind == PaletteKind.Order && !r.Available);
                    if (blocked != null)
                    {
                        refused++;
                        int pending = game.Commands.PendingCount;
                        PaletteOutcome o = palette.Execute(game, blocked);
                        if (o.Kind == PaletteOutcomeKind.Refused && game.Commands.PendingCount == pending && o.Command == null) refusedClean++;
                    }
                }

                if (minute % PlTypeEvery == 0)
                {
                    // El mando teclea, letra a letra, el rótulo de tres filas; los prefijos se preparan fuera de la medida.
                    var prefixes = new List<string>();
                    foreach (PaletteRow r in palette.All.Where((r, i) => i % Math.Max(1, palette.All.Count / 3) == 0).Take(3))
                    {
                        for (int c = 1; c <= r.Title.Length; c++) prefixes.Add(r.Title.Substring(0, c));
                    }

                    foreach (string p in prefixes) palette.SetQuery(p);
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    keyWatch.Start();
                    foreach (string p in prefixes) palette.SetQuery(p);
                    keyWatch.Stop();
                    keyBytes += GC.GetAllocatedBytesForCurrentThread() - before;
                    keystrokes += prefixes.Count;
                    palette.SetQuery(string.Empty);
                }

                og.Decide(game);
                ot.Decide(twin);
                game.Step(tps);
                twin.Step(tps);
            }

            palette.Refresh(game, settings);
            if (paletteCommand != null)
            {
                compared++;
                if (CommandPaletteModel.Outcome(paletteCommand, out string da) == CommandPaletteModel.Outcome(twinCommand, out string db) && da == db) agree++;
            }

            int totalIssued = issued.Values.Sum();
            Line("  FAMILIA     CURSADAS  MÁX. FILAS");
            foreach (string f in PaletteFamilies.All)
            {
                Line(string.Format(CultureInfo.InvariantCulture, "  {0,-10} {1,9} {2,11}", f, issued[f], maxRows[f]));
            }

            Line(string.Format(CultureInfo.InvariantCulture, "CAMPAÑA: {0} JORNADAS · {1} ÓRDENES CURSADAS DESDE LA PALETA · {2} APLICADAS · {3} DENEGADAS · PRIMERA POR SU RÓTULO {4}/{1} · MÁX. {5} FILAS",
                PlDays, totalIssued, palette.Applied, palette.Denied, foundFirst, maxAll));
            Line(string.Format(CultureInfo.InvariantCulture, "GEMELA CON ÓRDENES DIRECTAS: {0}/{1} RESULTADOS IGUALES · HUELLA {2}",
                agree, compared, game.ComputeStateHash() == twin.ComputeStateHash() ? "IGUAL" : "DISTINTA"));
            if (firstDisagreement != null) Line("PRIMERA DISCREPANCIA: " + firstDisagreement);
            int familiesIssued = PaletteFamilies.All.Count(f => issued[f] > 0);
            report.Check("ÓRDENES: la campaña cursa desde la paleta órdenes de al menos tres familias, cada una buscada por su rótulo y hallada la primera",
                familiesIssued >= 3 && totalIssued >= 50 && foundFirst == totalIssued);
            report.Check("DISPONIBILIDAD: toda fila disponible que se cursa se aplica (la paleta revisa su estado cada minuto)",
                palette.Applied == totalIssued && palette.Denied == 0);
            report.Check("GEMELA: cada orden de la paleta da el mismo resultado que la misma orden cursada directamente, y las dos partidas terminan con la misma huella",
                compared == totalIssued && agree == compared && game.ComputeStateHash() == twin.ComputeStateHash());

            Line(string.Format(CultureInfo.InvariantCulture, "NO DISPONIBLES: {0} INTENTOS · {1} RECHAZADOS SIN ENCOLAR NADA", refused, refusedClean));
            report.Check("RECHAZO: una fila no disponible no llega al núcleo y deja su motivo en el parte", refused > 0 && refusedClean == refused);

            double keyUs = keyWatch.Elapsed.TotalMilliseconds * 1000.0 / Math.Max(1, keystrokes);
            double scanUs = scanWatch.Elapsed.TotalMilliseconds * 1000.0 / Math.Max(1, scans);
            Line(string.Format(CultureInfo.InvariantCulture, "COSTE: {0} PULSACIONES A {1:0.00} µs CON {2} B · {3} REVISIONES POR MINUTO A {4:0.0} µs",
                keystrokes, keyUs, keyBytes, scans, scanUs));
            report.Check("COSTE: cada pulsación busca en < 50 µs sin asignar memoria; la revisión por minuto con la paleta abierta < 500 µs",
                keystrokes > 0 && keyUs < 50 && keyBytes == 0 && scanUs < 500);

            twin.Dispose();
            game.Dispose();
        }

        /// <summary>La orden que el panel de cada familia cursaría para el mismo asunto (para la gemela).</summary>
        private static ISimCommand PlDirect(PaletteRow row)
        {
            switch (row.Entry.Family)
            {
                case PaletteFamilies.Upgrade: return new PurchaseUpgradeCommand(row.Subject);
                case PaletteFamilies.Manual: return new ManualOrderCommand(row.Subject, row.Entry.Amount);
                case PaletteFamilies.Research: return new OpenResearchCommand(row.Subject);
                case PaletteFamilies.Contract: return new AcceptContractCommand(row.Subject);
                default: return new ExecutiveOrderCommand(row.Subject, ExecutiveAction.Issue);
            }
        }
    }
}
