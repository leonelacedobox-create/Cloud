using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Events;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Storage;
using Retaguardia.Industry;
using Retaguardia.Industry.Diagnostics;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Power;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int DiagnosticsHours = 72;
        private const int DiagnosticsTwinMinute = 20 * 60 + 17;

        /// <summary>Chatarra que deja el convoy: cubre la obra más cara sin colmar el patio de acopio.</summary>
        private const double DiagnosticsScrap = 400;

        /// <summary>Gasóleo que repone el convoy para los grupos electrógenos.</summary>
        private const double DiagnosticsFuel = 200;

        /// <summary>Repuestos de Intendencia para reparaciones y mantenimiento de las líneas.</summary>
        private const double DiagnosticsParts = 20;

        /// <summary>
        /// 0.0.24: fábrica desequilibrada a propósito (una fundición de latón, tres prensas de 5.56
        /// y una de 9MM, sin cebadora y con 400 fulminantes de dotación) alimentada por un convoy
        /// de materias primas, gasóleo y repuestos y vaciada por el frente cada minuto. La partida
        /// ejecuta cada hora la orden del cuello de botella principal que propone el diagnóstico
        /// (acopiando material si la obra se deniega); el control no recibe órdenes. Por el camino
        /// llegan la restricción de la acometida civil (30 000 cartuchos) y las remesas de vainas
        /// servidas al patio de acopio (40 000). Cada minuto audita que el reparto de capacidad de
        /// cada línea suma uno; en las últimas doce horas compara la utilización diagnosticada con
        /// la producción medida por receta. Al cierre comprueba la secuencia de órdenes, los partes
        /// de radio (alta y resolución), la producción frente al control, una gemela guardada en
        /// mitad de la secuencia y el coste del subsistema y del panel.
        /// </summary>
        private static void Diagnostics(Report report, ulong seed)
        {
            GameManager game = DiagnosticsGame(seed);
            GameManager twin = DiagnosticsGame(seed);
            GameManager control = DiagnosticsGame(seed);
            int tps = game.Config.TicksPerSecond;
            DiagnosticsState diag = game.Context.Services.Get<DiagnosticsState>();
            LineState lines = game.Context.Services.Get<LineState>();
            EconomyState eco = game.Context.Services.Get<EconomyState>();

            const int Window = 12 * 60;
            int windowStart = DiagnosticsHours * 60 - Window;
            var produced = new Dictionary<string, double>();
            bool measuring = false;
            game.Context.Events.Subscribe<ProductionCompleted>(e =>
            {
                if (!measuring || e.Manual) return;
                double v;
                produced.TryGetValue(e.SourceId, out v);
                produced[e.SourceId] = v + e.Amount;
            });

            var diagnosed = new Dictionary<string, double>();
            var model = new DiagnosticsModel();
            var chief = new DiagnosisOperator();
            var twinChief = new DiagnosisOperator();
            double rounds = 0, controlRounds = 0, lastDayRounds = 0, controlLastDayRounds = 0;
            int shareFaults = 0, twinSavedAt = -1, alertMinute = -1, resolvedMinute = -1, tripsBeforeLastDay = 0;
            bool reloadMatches = false;
            long ticksMeasured = 0, allocated = 0;
            double elapsedUs = 0;

            for (int minute = 1; minute <= DiagnosticsHours * 60; minute++)
            {
                double shipped = DiagnosticsSupply(game);
                DiagnosticsSupply(twin);
                double controlShipped = DiagnosticsSupply(control);
                rounds += shipped;
                controlRounds += controlShipped;
                if (minute == (DiagnosticsHours - 24) * 60) tripsBeforeLastDay = game.Context.Services.Get<PowerGridState>().Trips;
                if (minute > (DiagnosticsHours - 24) * 60)
                {
                    lastDayRounds += shipped;
                    controlLastDayRounds += controlShipped;
                }

                if (minute % 360 == 0)
                {
                    model.Refresh(game);
                    Line("SITUACIÓN MIN " + minute + " · " + model.SummaryText + " · " + model.PrimaryText);
                }

                chief.Decide(game, minute);
                twinChief.Decide(twin, minute);

                if (minute == windowStart) measuring = true;
                if (minute > 60 * 60 && minute <= 61 * 60)
                {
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

                chief.Observe(game, minute);
                twinChief.Observe(twin, minute);

                if (alertMinute < 0 && game.Context.Counters.Get(ProductionCounters.DiagnosisAlerts) > 0) alertMinute = minute;
                if (resolvedMinute < 0 && game.Context.Counters.Get(ProductionCounters.DiagnosisResolved) > 0) resolvedMinute = minute;

                for (int i = 0; i < diag.Lines.Count; i++)
                {
                    LineDiagnosis d = diag.Lines[i];
                    if (d.Minutes == 0) continue;
                    double sum = 0;
                    for (int c = 0; c < LineDiagnosis.BrakeCount; c++) sum += d.Share((LineBrake)c);
                    if (Math.Abs(sum - 1) > 1e-9) shareFaults++;
                    if (measuring)
                    {
                        // Producción esperada por receta según el diagnóstico: utilización × cadencia nominal
                        // (máquinas, rendimiento y velocidad de la línea, sin desgaste ni horno frío, que ya
                        // descuenta la utilización).
                        double expected = d.Line.OutputPerCycle * d.Line.SpeedFactor / d.Line.Recipe.Seconds * d.Working;
                        double v;
                        diagnosed.TryGetValue(d.Line.Recipe.Id, out v);
                        diagnosed[d.Line.Recipe.Id] = v + expected;
                    }
                }

                if (twinSavedAt < 0 && minute == DiagnosticsTwinMinute)
                {
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                    reloadMatches = load.Status == LoadStatus.Loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    twin.Dispose();
                    twin = load.Game;
                    twinSavedAt = minute;
                    Line("GEMELA GUARDADA EN EL MIN " + minute + " CON " + twin.Context.Services.Get<LineState>().Lines.Count + " LÍNEAS");
                }
            }

            foreach (string o in chief.Orders) Line("ORDEN " + o);
            PowerGridState grid = game.Context.Services.Get<PowerGridState>();
            Line("RED: " + grid.CountOf("gen.diesel.60") + " GRUPOS DE 60 KW · " + grid.Trips + " DISPAROS DEL DISYUNTOR (" + (grid.Trips - tripsBeforeLastDay)
                + " EN LA ÚLTIMA JORNADA) · CONTROL " + control.Context.Services.Get<PowerGridState>().Trips + " DISPAROS");
            {
                Retaguardia.Economy.Storage.Facility yard = eco.Base.Layout.FacilityOf(eco.Catalog.Require(ItemKeys.Brass));
                string text = yard.Name + ": " + F(yard.Used) + " / " + F(yard.Capacity) + " KG · LATÓN CON PRIORIDAD " + eco.Base.Layout.PriorityOf(eco.Catalog.Require(ItemKeys.Brass)).ToLabel();
                foreach (ItemId it in yard.Items) text += " · " + eco.Catalog[it].Name + " " + F(eco.Base.Get(it));
                Line(text);
            }
            double worstError = 0;
            int compared = 0;
            foreach (KeyValuePair<string, double> kv in diagnosed)
            {
                double real;
                produced.TryGetValue(kv.Key, out real);
                double error = Math.Abs(real - kv.Value) / Math.Max(1e-9, Math.Max(real, kv.Value));
                worstError = Math.Max(worstError, error);
                compared++;
                Line(string.Format(CultureInfo.InvariantCulture, "PRODUCCIÓN DE {0} EN 12 H: {1} SEGÚN LA UTILIZACIÓN DIAGNOSTICADA · {2} MEDIDA ({3:0.0} % DE DESVÍO)", kv.Key, F(kv.Value), F(real), error * 100));
            }

            model.Refresh(game);
            Line(model.SummaryText);
            Line(model.PrimaryText);
            Line(model.AlertText);
            foreach (LineDiagnosisRow row in model.Rows)
            {
                Line("  " + row.Callsign + " · " + row.RecipeText + " · " + row.UtilizationText + " · " + row.BrakeText
                    + (row.RootText.Length > 0 ? " · " + row.RootText : string.Empty) + (row.RemedyText.Length > 0 ? " · " + row.RemedyText : string.Empty)
                    + (row.Constraint ? " · " + row.ConstraintText : string.Empty));
            }

            var controlModel = new DiagnosticsModel();
            controlModel.Refresh(control);
            Line("CONTROL · " + controlModel.SummaryText);
            Line("CONTROL · " + controlModel.PrimaryText);
            foreach (ResourceRow r in controlModel.Resources) Line("  CONTROL · " + r.Name + " · " + r.LinesText + " · " + r.LostText + " · " + r.BalanceText + " · " + r.RootText + " · " + r.RemedyText);

            double alerts = game.Context.Counters.Get(ProductionCounters.DiagnosisAlerts);
            double resolved = game.Context.Counters.Get(ProductionCounters.DiagnosisResolved);
            double remedies = game.Context.Counters.Get(ProductionCounters.DiagnosisRemedies);
            double controlAlerts = control.Context.Counters.Get(ProductionCounters.DiagnosisAlerts);
            Line("PARTES: " + F(alerts) + " CUELLOS DE BOTELLA (PRIMERO EN EL MIN " + alertMinute + ") · " + F(resolved) + " RESUELTOS (PRIMERO EN EL MIN " + resolvedMinute + ") · "
                + F(remedies) + " ÓRDENES DEL DIAGNÓSTICO · " + chief.Done + " OBRAS HECHAS · " + chief.Refused + " DENEGADAS · " + chief.Reserves + " ACOPIOS · ÚLTIMA EN EL MIN "
                + chief.LastOrderMinute + " · CONTROL " + F(controlAlerts) + " PARTES");
            Line("PRODUCCIÓN: " + F(rounds) + " CARTUCHOS · CONTROL " + F(controlRounds) + " (" + (rounds / Math.Max(1, controlRounds) * 100).ToString("0.0", CultureInfo.InvariantCulture)
                + " %) · ÚLTIMA JORNADA " + F(lastDayRounds) + " · CONTROL " + F(controlLastDayRounds) + " (" + (lastDayRounds / Math.Max(1, controlLastDayRounds) * 100).ToString("0.0", CultureInfo.InvariantCulture) + " %)");

            var dashboard = new ProductionDashboardModel();
            dashboard.Refresh(game);
            Line(dashboard.DiagnosisText);
            var cards = new LinesModel();
            cards.Refresh(game);
            foreach (LineCard c in cards.Cards) Line("  FICHA " + c.Callsign + " · " + c.DiagnosisText);

            ulong hashBefore = game.ComputeStateHash();
            const int Refreshes = 2000;
            long modelAlloc = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < Refreshes; i++) model.Refresh(game);
            watch.Stop();
            double refreshUs = watch.Elapsed.TotalMilliseconds * 1000.0 / Refreshes;
            double refreshBytes = (GC.GetAllocatedBytesForCurrentThread() - modelAlloc) / (double)Refreshes;
            bool neutral = game.ComputeStateHash() == hashBefore;
            double usPerTick = ticksMeasured > 0 ? elapsedUs / ticksMeasured : 0;
            double bytesPerTick = ticksMeasured > 0 ? (double)allocated / ticksMeasured : 0;
            Line(string.Format(CultureInfo.InvariantCulture, "COSTE: {0:0.0} µS/CICLO · {1:0.0} B/CICLO CON {2} LÍNEAS · PANEL {3:0.0} µS Y {4:0} B POR REFRESCO",
                usPerTick, bytesPerTick, lines.Lines.Count, refreshUs, refreshBytes));

            report.Check("DIAGNÓSTICO: trabajo y frenos reparten toda la capacidad de cada línea en cada minuto", shareFaults == 0);
            report.Check("DIAGNÓSTICO: la utilización diagnosticada explica la producción medida de cada receta (desvío < 5 %)", compared >= 3 && worstError < 0.05);
            report.Check("DIAGNÓSTICO: las órdenes construyen la cebadora, amplían las líneas que no dan abasto y levantan el grupo que frena los apagones",
                remedies >= 3 && chief.Orders.Count > 0 && chief.Orders[0].Contains("CONSTRUIR") && lines.CountOf("line.press") == 3
                && chief.LastOrderMinute < windowStart && lines.Lines[0].Machines >= 2 && grid.CountOf("gen.diesel.60") >= 1 && grid.Trips > 0
                && grid.Trips == tripsBeforeLastDay);
            report.Check("DIAGNÓSTICO: un parte de radio por cuello de botella sostenido y su resolución tras las órdenes",
                alerts >= 1 && resolved >= 1 && alertMinute < resolvedMinute && controlAlerts >= 1);
            report.Check("DIAGNÓSTICO: con las órdenes del diagnóstico la producción supera ampliamente al control (≥ 150 % en la última jornada)",
                lastDayRounds > 0 && lastDayRounds >= 1.5 * controlLastDayRounds && rounds > controlRounds);
            report.Check("DIAGNÓSTICO: al cierre sin cuello de botella principal; el control sigue frenado y el panel lo nombra",
                diag.Primary == null && controlModel.PrimaryText.StartsWith("CUELLO DE BOTELLA PRINCIPAL: ", StringComparison.Ordinal));
            report.Check("DIAGNÓSTICO: panel, fichas de línea y tablero muestran el diagnóstico",
                model.Visible && model.Rows.Count == lines.Lines.Count && dashboard.DiagnosisText.StartsWith("DIAGNÓSTICO: UTILIZACIÓN ", StringComparison.Ordinal)
                && cards.Cards.Count == lines.Lines.Count && cards.Cards[0].DiagnosisText.StartsWith("DIAGNÓSTICO 1H: ", StringComparison.Ordinal));
            report.Check("DIAGNÓSTICO: gemela guardada en mitad de la secuencia de órdenes idéntica a la partida al cierre",
                twinSavedAt > 0 && reloadMatches && twin.ComputeStateHash() == game.ComputeStateHash());
            report.Check("DIAGNÓSTICO: coste estable (< 50 µs y < 64 B por ciclo; panel < 50 µs y < 2 KB por refresco, sin alterar el estado)",
                usPerTick < 50 && bytesPerTick < 64 && refreshUs < 50 && refreshBytes < 2048 && neutral);
            game.Dispose();
            twin.Dispose();
            control.Dispose();
        }

        /// <summary>Partida con la planta inicial desequilibrada del escenario de diagnóstico.</summary>
        private static GameManager DiagnosticsGame(ulong seed)
        {
            GameManager game = Program.CreateGame(seed);
            game.Start();
            UnlockState unlocks = game.Context.Services.Get<UnlockState>();
            foreach (string id in new[] { "unl.lines.press", "unl.lines.foundry", "unl.press.rifle" }) unlocks.GrantSilently(id);
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            DiagnosticsOrder(game, eco, new BuildLineCommand("line.foundry", "rec.auto.smelt.brass"));
            DiagnosticsOrder(game, eco, new BuildLineCommand("line.press", "rec.auto.press.556"));
            DiagnosticsOrder(game, eco, new ExpandLineCommand("line.press#1"));
            DiagnosticsOrder(game, eco, new ExpandLineCommand("line.press#1"));
            DiagnosticsOrder(game, eco, new BuildLineCommand("line.press"));
            eco.Base.SetAmount(eco.Catalog.Require(ItemKeys.Brass), 200);
            eco.Base.SetAmount(eco.Catalog.Require(ItemKeys.Primer), 400);
            return game;
        }

        private static void DiagnosticsOrder(GameManager game, EconomyState eco, Core.Commands.ISimCommand cmd)
        {
            eco.Base.SetAmount(eco.Catalog.Require(ItemKeys.Scrap), 500);
            eco.Base.SetAmount(eco.Catalog.Require(ItemKeys.Brass), 200);
            game.Enqueue(cmd);
            game.Step(1);
        }

        /// <summary>
        /// Convoy cada minuto (chatarra sin colmar el patio, químicos y pólvora a tope de depósito,
        /// gasóleo y repuestos) y salida de todos los cartuchos al frente. Devuelve los cartuchos enviados.
        /// </summary>
        private static double DiagnosticsSupply(GameManager game)
        {
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            Stockpile stock = eco.Base;
            foreach (string key in new[] { ItemKeys.Scrap, ItemKeys.Chemicals, ItemKeys.Powder, ItemKeys.Fuel, ItemKeys.SpareParts })
            {
                ItemId id = eco.Catalog.Require(key);
                stock.SetAmount(id, key == ItemKeys.Scrap ? DiagnosticsScrap : key == ItemKeys.Fuel ? DiagnosticsFuel : key == ItemKeys.SpareParts ? DiagnosticsParts : stock.Capacity(id));
            }

            double shipped = 0;
            foreach (string key in new[] { ItemKeys.Ammo9, ItemKeys.Ammo556 })
            {
                ItemId id = eco.Catalog.Require(key);
                shipped += stock.Get(id);
                stock.SetAmount(id, 0);
            }

            return shipped;
        }

        /// <summary>
        /// Jefe de producción del escenario: cada hora ejecuta la orden del cuello de botella
        /// principal del panel de diagnóstico. Si la obra se deniega por falta de material, para
        /// las líneas que lo gastan sin fabricarlo, acopia y ejecuta la obra en cuanto hay
        /// existencias (dos horas como máximo); después las vuelve a poner en marcha.
        /// </summary>
        private sealed class DiagnosisOperator
        {
            private const int ReserveMinutes = 120;
            private readonly DiagnosticsModel _model = new DiagnosticsModel();
            private readonly List<string> _paused = new List<string>();
            private Core.Commands.ISimCommand _pending;
            private string _pendingText;
            private ItemBundle _cost;
            private Func<Core.Commands.ISimCommand> _work;
            private int _reserveSince = -1;

            public List<string> Orders { get; } = new List<string>();

            public int Done { get; private set; }

            public int Refused { get; private set; }

            public int Reserves { get; private set; }

            public int LastOrderMinute { get; private set; } = -1;

            public void Decide(GameManager game, int minute)
            {
                _pending = null;
                if (_reserveSince >= 0)
                {
                    if (Affordable(game, _cost))
                    {
                        _pending = _work();
                        _pendingText = "OBRA CON MATERIAL ACOPIADO";
                        game.Enqueue(_pending);
                    }
                    else if (minute - _reserveSince >= ReserveMinutes)
                    {
                        Orders.Add("MIN " + minute + " · ACOPIO SIN COMPLETAR: LÍNEAS EN MARCHA");
                        Resume(game);
                    }

                    return;
                }

                if (minute % 60 != 0) return;
                _model.Refresh(game);
                if (!_model.PrimaryCanApply) return;
                _pendingText = _model.Find(_model.PrimaryLineKey).RemedyText;
                _pending = DiagnosticsModel.Apply(game, _model.PrimaryLineKey);
            }

            public void Observe(GameManager game, int minute)
            {
                if (_pending == null) return;
                LineOrderStatus status = StatusOf(_pending);
                Orders.Add("MIN " + minute + " · " + status + " · " + _pendingText);
                if (status == LineOrderStatus.Done)
                {
                    Done++;
                    LastOrderMinute = minute;
                    if (_reserveSince >= 0) Resume(game);
                    return;
                }

                if (_reserveSince >= 0) return;
                Refused++;
                var order = _pending as ApplyRemedyCommand;
                if (order == null || status != LineOrderStatus.InsufficientResources) return;
                LineDiagnosis d = game.Context.Services.Get<DiagnosticsState>().Find(order.LineKey);
                if (d == null) return;
                if (d.Remedy == RemedyKind.Expand && d.RemedyLine != null)
                {
                    string key = d.RemedyLine.Key;
                    _work = () => new ExpandLineCommand(key);
                    _cost = d.RemedyLine.Definition.CostForMachine(d.RemedyLine.Machines);
                }
                else if (d.Remedy == RemedyKind.Build && d.RemedyType != null)
                {
                    string type = d.RemedyType.Id, recipe = d.RemedyRecipe != null ? d.RemedyRecipe.Id : null;
                    _work = () => new BuildLineCommand(type, recipe);
                    _cost = d.RemedyType.BuildCost;
                }
                else if (d.Remedy == RemedyKind.Generator && d.RemedyGenerator != null)
                {
                    string id = d.RemedyGenerator.Id;
                    _work = () => new BuildGeneratorCommand(id);
                    _cost = d.RemedyGenerator.BuildCost;
                }
                else
                {
                    return;
                }

                // Se paran las líneas que gastan lo que falta sin fabricarlo.
                EconomyState eco = game.Context.Services.Get<EconomyState>();
                foreach (ProductionLine line in game.Context.Services.Get<LineState>().Lines)
                {
                    if (!line.Enabled) continue;
                    bool consumes = false, produces = false;
                    for (int i = 0; i < _cost.Count; i++)
                    {
                        if (eco.Base.Get(_cost[i].Item) + 1e-9 >= _cost[i].Amount) continue;
                        if (line.Recipe.Inputs.AmountOf(_cost[i].Item) > 0) consumes = true;
                        if (line.Recipe.Outputs.AmountOf(_cost[i].Item) > 0) produces = true;
                    }

                    if (!consumes || produces) continue;
                    game.Enqueue(new ToggleLineCommand(line.Key, false));
                    _paused.Add(line.Key);
                }

                _reserveSince = minute;
                Reserves++;
                Orders.Add("MIN " + minute + " · ACOPIO PARA LA OBRA: " + _paused.Count + " LÍNEAS PARADAS");
            }

            private void Resume(GameManager game)
            {
                foreach (string key in _paused) game.Enqueue(new ToggleLineCommand(key, true));
                _paused.Clear();
                _reserveSince = -1;
            }

            private static bool Affordable(GameManager game, ItemBundle cost)
            {
                EconomyState eco = game.Context.Services.Get<EconomyState>();
                for (int i = 0; i < cost.Count; i++)
                {
                    if (eco.Base.Get(cost[i].Item) + 1e-9 < cost[i].Amount) return false;
                }

                return true;
            }

            private static LineOrderStatus StatusOf(Core.Commands.ISimCommand cmd)
            {
                if (cmd is ApplyRemedyCommand a) return a.Status;
                if (cmd is ExpandLineCommand e) return e.Status;
                if (cmd is BuildGeneratorCommand g) return g.Status;
                return ((BuildLineCommand)cmd).Status;
            }
        }
    }
}
