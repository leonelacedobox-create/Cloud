using System;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Manual;
using Retaguardia.Industry.Planning;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        /// <summary>
        /// 0.0.11: 48 h de campaña con el operador de líneas (obras, utillaje, topes y ampliación
        /// a través de los modelos de la interfaz) frente a una partida de control idéntica que
        /// nunca construye líneas. Guardado y recarga a las 24 h comparados con una partida
        /// gemela; coste por ciclo y memoria asignada con las líneas en marcha.
        /// </summary>
        private static void AutomaticLines(Report report, ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            game.Start();
            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            GameManager control = Program.CreateGame(seed);
            control.Start();
            int tps = game.Config.TicksPerSecond;
            var ops = new LineOperator();
            var twinOps = new LineOperator();
            var controlOps = new LineOperator { BuildLines = false };
            var model = new LinesModel();
            int firstLineMinute = -1, primerLineMinute = -1, packLineMinute = -1;
            double boxesAt24 = 0, controlBoxesAt24 = 0, roundsAt24 = 0, controlRoundsAt24 = 0;
            bool reloadMatches = false;
            long ticksMeasured = 0, allocated = 0;
            double elapsedUs = 0;

            for (int minute = 1; minute <= 48 * 60; minute++)
            {
                ops.Decide(game, model);
                twinOps.Decide(twin, null);
                controlOps.Decide(control, null);
                if (minute % 60 == 0)
                {
                    foreach (GameManager g in new[] { game, twin, control }) SupplyFront(g);
                }

                // 0.0.86: el centro de convoyes abre con la primera línea y el frente entra en servicio dentro de la
                // medición (unos 20 µs por ciclo de combate, puestos y cadena logística, con el Alto Mando sosteniendo los
                // puestos cada hora); los partes periódicos de la cadena caen dentro: se mide la media de 6 h.
                if (minute > 36 * 60 && minute <= 42 * 60)
                {
                    // Horas de medición con todas las líneas en servicio.
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    game.Step(tps);
                    sw.Stop();
                    elapsedUs += sw.Elapsed.TotalMilliseconds * 1000.0;
                    allocated += GC.GetAllocatedBytesForCurrentThread() - before;
                    ticksMeasured += tps;
                }
                else
                {
                    game.Step(tps);
                }

                twin.Step(tps);
                control.Step(tps);

                LineState lines = game.Context.Services.Get<LineState>();
                if (firstLineMinute < 0 && lines.Lines.Count > 0) firstLineMinute = minute;
                if (primerLineMinute < 0 && HasRecipe(lines, "rec.auto.primer")) primerLineMinute = minute;
                if (packLineMinute < 0 && lines.CountOf("line.pack") > 0) packLineMinute = minute;

                if (minute == 24 * 60)
                {
                    boxesAt24 = game.Context.Counters.Get(ProductionCounters.Boxes);
                    controlBoxesAt24 = control.Context.Counters.Get(ProductionCounters.Boxes);
                    roundsAt24 = game.Context.Counters.Get(ProductionCounters.Rounds);
                    controlRoundsAt24 = control.Context.Counters.Get(ProductionCounters.Rounds);
                    // Guardado y recarga: la partida recargada sustituye a la gemela.
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                    reloadMatches = load.Status == LoadStatus.Loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    twin.Dispose();
                    twin = load.Game;
                }
            }

            LineState final = game.Context.Services.Get<LineState>();
            double boxes = game.Context.Counters.Get(ProductionCounters.Boxes);
            double controlBoxes = control.Context.Counters.Get(ProductionCounters.Boxes);
            double lastDay = boxes - boxesAt24, controlLastDay = controlBoxes - controlBoxesAt24;
            double roundsDay2 = game.Context.Counters.Get(ProductionCounters.Rounds) - roundsAt24;
            double controlRoundsDay2 = control.Context.Counters.Get(ProductionCounters.Rounds) - controlRoundsAt24;
            double autoRounds = 0;
            foreach (ProductionLine l in final.Lines)
            {
                Line(l.Callsign + " · " + l.Recipe.Name + " · " + l.Machines + " MÁQ. · " + l.CyclesCompleted + " CICLOS · ENTREGADO " + F(l.Produced)
                    + " · " + LinesModel.StatusText(l));
                if (l.Recipe.Id == "rec.auto.press.9mm" || l.Recipe.Id == "rec.auto.press.556") autoRounds += l.Produced;
            }

            model.Refresh(game);
            Line(model.SummaryText);
            Line("PRIMERA LÍNEA MIN " + firstLineMinute + " · CEBADORA MIN " + primerLineMinute + " · EMPAQUETADORA MIN " + packLineMinute);
            Line("CAJAS 48 H: CON LÍNEAS " + F(boxes) + " · CONTROL MANUAL " + F(controlBoxes)
                + " · SEGUNDO DÍA " + F(lastDay) + " FRENTE A " + F(controlLastDay));
            Line("CARTUCHOS DEL SEGUNDO DÍA: " + F(roundsDay2) + " FRENTE A " + F(controlRoundsDay2) + " · OBRAS DE POLVORÍN " + ops.Magazines
                + " · POLVORÍN AL " + (game.Context.Services.Get<EconomyState>().Base.Layout.FacilityOf(game.Context.Services.Get<EconomyState>().Catalog.Require(ItemKeys.Box9)).Fill * 100).ToString("0", CultureInfo.InvariantCulture) + "%");
            Line("OBRAS DE LÍNEA " + ops.Builds + " · MÁQUINAS AÑADIDAS " + ops.Expansions + " · CAMBIOS DE UTILLAJE " + F(game.Context.Counters.Get(ProductionCounters.LineRetools))
                + " · DETENCIONES INFORMADAS " + F(game.Context.Counters.Get(ProductionCounters.LineStalls)));
            Line("CARTUCHOS DE LÍNEA " + F(autoRounds) + " DE " + F(game.Context.Counters.Get(ProductionCounters.Rounds)) + " · MERMA "
                + F(game.Context.Counters.Get(ProductionCounters.Wasted)));
            double usPerTick = ticksMeasured > 0 ? elapsedUs / ticksMeasured : 0;
            double bytesPerTick = ticksMeasured > 0 ? (double)allocated / ticksMeasured : 0;
            Line("COSTE CON LÍNEAS: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · "
                + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO");

            for (int i = 0; i < game.Systems.Count; i++)
            {
                Core.Systems.SystemTiming t = game.Systems.GetTiming(i);
                double perTick = t.Samples > 0 ? t.AllocatedBytes / (double)t.Samples : 0;
                if (perTick >= 0.05) Line("ASIGNACIÓN " + t.Id + ": " + perTick.ToString("0.00", CultureInfo.InvariantCulture) + " B/CICLO (48 H)");
            }

            report.Check("LÍNEAS: la prensa automática se construye tras la autorización (3 cajas)", firstLineMinute > 0 && ops.Builds >= 1);
            report.Check("LÍNEAS: cebadora y empaquetadora en servicio antes de 36 h", primerLineMinute > 0 && packLineMinute > 0 && packLineMinute < 36 * 60);
            report.Check("LÍNEAS: el segundo día fabrica al menos el triple de cartuchos que el control manual", roundsDay2 >= 3 * Math.Max(1, controlRoundsDay2));
            report.Check("LÍNEAS: más cajas cerradas que el control en 48 h", boxes > controlBoxes);
            report.Check("LÍNEAS: más de la mitad de los cartuchos salen de línea", autoRounds > 0.5 * game.Context.Counters.Get(ProductionCounters.Rounds));
            report.Check("LÍNEAS: guardado y recarga a las 24 h idénticos a la gemela al cierre", reloadMatches && twin.ComputeStateHash() == game.ComputeStateHash());
            report.Check("LÍNEAS: coste estable con líneas y frente en marcha (< 60 µs y < 64 B por ciclo, solo partes de radio)", usPerTick < 60 && bytesPerTick < 64);
            game.Dispose();
            twin.Dispose();
            control.Dispose();
        }

        private static bool HasRecipe(LineState lines, string recipeId)
        {
            foreach (ProductionLine l in lines.Lines)
            {
                if (l.Recipe.Id == recipeId) return true;
            }

            return false;
        }

        /// <summary>
        /// Operador de la fase 2: mantiene los puestos de materia prima (chatarra, fundición de
        /// latón, reactivos, pólvora, cajas vacías) y, cuando el Alto Mando autoriza, construye
        /// la prensa de 9MM, una segunda prensa con utillaje de cebado y la empaquetadora; amplía
        /// máquinas si sobra material. Antes de tener líneas, pide cadenas de cajas al planificador.
        /// </summary>
        private sealed class LineOperator
        {
            public bool BuildLines = true;
            public int Builds;
            public int Expansions;
            public int Magazines;

            public void Decide(GameManager game, LinesModel model)
            {
                EconomyState eco = game.Context.Services.Get<EconomyState>();
                ManualProductionState manual = game.Context.Services.Get<ManualProductionState>();
                LineState lines = game.Context.Services.Get<LineState>();
                Stockpile b = eco.Base;
                double scrap = b.Get(eco.Catalog.Require(ItemKeys.Scrap));
                double brass = b.Get(eco.Catalog.Require(ItemKeys.Brass));
                double chem = b.Get(eco.Catalog.Require(ItemKeys.Chemicals));
                double powder = b.Get(eco.Catalog.Require(ItemKeys.Powder));
                double crates = b.Get(eco.Catalog.Require(ItemKeys.EmptyCrate));

                if (b.FillRatio(eco.Catalog.Require(ItemKeys.Scrap)) < 0.85) Keep(game, manual, "rec.manual.scrap", 3);
                if (brass < 120 && scrap >= 24) Keep(game, manual, "rec.manual.smelt.brass", 2);
                if (chem < 40) Keep(game, manual, "rec.manual.reagents", 2);
                if (powder < 10 && chem >= 3) Keep(game, manual, "rec.manual.powder", 2);

                // Sin consumo del frente todavía: el polvorín se amplía cuando pasa del 75%.
                if (b.Layout.FacilityOf(eco.Catalog.Require(ItemKeys.Box9)).Fill > 0.75 && scrap >= 180 && brass >= 30)
                {
                    var buy = new Progression.Upgrades.PurchaseUpgradeCommand("upg.magazine");
                    game.Enqueue(buy);
                    Magazines++;
                    return;
                }

                bool hasPress = lines.CountOf("line.press") > 0;
                bool hasPack = lines.CountOf("line.pack") > 0;
                if (hasPack && crates < 6 && scrap >= 10) Keep(game, manual, "rec.manual.crate", 3);

                if (BuildLines)
                {
                    if (model != null) model.Refresh(game);
                    bool pressUnlocked = Unlocked(game, "unl.lines.press");
                    bool packUnlocked = Unlocked(game, "unl.lines.pack");
                    Data.Definitions.LineDefinition pressDef = lines.Definitions.Require("line.press");
                    Data.Definitions.LineDefinition packDef = lines.Definitions.Require("line.pack");
                    int presses = lines.CountOf("line.press");
                    if (pressUnlocked && presses == 0 && b.CanAfford(pressDef.BuildCost))
                    {
                        Order(game, new BuildLineCommand("line.press"));
                        return;
                    }

                    if (pressUnlocked && presses == 1 && b.CanAfford(pressDef.BuildCost) && scrap >= 300)
                    {
                        Order(game, new BuildLineCommand("line.press", "rec.auto.primer"));
                        return;
                    }

                    if (packUnlocked && !hasPack && b.CanAfford(packDef.BuildCost))
                    {
                        Order(game, new BuildLineCommand("line.pack"));
                        return;
                    }

                    for (int i = 0; i < lines.Lines.Count; i++)
                    {
                        ProductionLine l = lines.Lines[i];
                        if (l.Recipe.Id == "rec.auto.primer" && !l.HasTarget)
                        {
                            game.Enqueue(new SetLineTargetCommand(l.Key, 6000));
                        }
                        else if (l.Recipe.Id == "rec.auto.press.9mm" && !l.HasTarget)
                        {
                            game.Enqueue(new SetLineTargetCommand(l.Key, 5000));
                        }
                    }

                    // Amplía la prensa de cartuchos si la línea va cargada y sobra material para la obra.
                    if (presses >= 2 && hasPack)
                    {
                        ProductionLine press = lines.Lines[0];
                        if (press.CanExpand && press.Machines < 3 && press.Status == LineStatus.Running)
                        {
                            Data.Items.ItemBundle cost = press.Definition.CostForMachine(press.Machines);
                            if (b.CanAfford(cost) && scrap >= cost.AmountOf(eco.Catalog.Require(ItemKeys.Scrap)) + 150)
                            {
                                game.Enqueue(new ExpandLineCommand(press.Key));
                                Expansions++;
                                return;
                            }
                        }
                    }

                    if (hasPress) Keep(game, manual, "rec.manual.primer", lines.Lines.Count >= 2 ? 0 : 2);
                    if (hasPack) return;
                }

                // Sin empaquetadora: cadenas de cajas del planificador cuando los subcomponentes están libres.
                if (game.Context.Services.Get<ChainOrderBook>().Orders.Count > 0 || !IdleFeeders(game)) return;
                if (hasPress)
                {
                    Keep(game, manual, "rec.manual.crate", crates < 2 ? 1 : 0);
                    if (b.Get(eco.Catalog.Require(ItemKeys.Ammo9)) >= 1000) Keep(game, manual, "rec.manual.pack.9mm", 1);
                    return;
                }

                game.Enqueue(new PlanOrderCommand(ItemKeys.Box9, 1));
            }

            private void Order(GameManager game, BuildLineCommand cmd)
            {
                game.Enqueue(cmd);
                Builds++;
            }
        }
    }
}
