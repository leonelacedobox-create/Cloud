using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy.Personnel;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int RsDays = 9;
        private const int RsCrisisEnd = 6 * 1440 + 720;
        private const string RsCut = "scn.rear.cut";

        /// <summary>Lo que se mide de cada columna del escenario de personal de retaguardia.</summary>
        private sealed class RearStaffLedger
        {
            public readonly bool Managed;
            public readonly PersonnelModel Tab = new PersonnelModel();
            public readonly List<string> Faults = new List<string>();
            public int Reports, Balanced, WorstState, OrderChanges, Refreshes, ReadOnlyBreaks, LowWarnings;
            public double MinEfficiency = 1, MinManual = 1, MinStock = double.MaxValue;
            public int EmptyAt = -1, RecoveredAt = -1, ArrivedAt = -1, RequestedAt = -1, RadioPosts;
            public double LastStock = double.NaN;
            public bool WasLow, Discharged;
            public int LastOrder;
            public long Ticks;
            public double Micros, Bytes;

            public RearStaffLedger(bool managed)
            {
                Managed = managed;
            }
        }

        /// <summary>
        /// 0.0.56: personal de retaguardia y raciones. Tres partidas con la misma semilla; el Alto Mando suspende
        /// el cupo de intendencia durante seis días y medio. GESTIONADA ajusta cada mañana la orden de
        /// racionamiento a lo que queda en la cámara hasta el fin del corte, vuelve a ración normal al día siguiente
        /// y pide dos operadores de radio titulares, trasladados de otra unidad, en cuanto vuelve el cupo; PASIVA no toca nada; la gemela sigue a la
        /// gestionada y se guarda y carga a mitad del corte. Comprueba la plantilla inicial neutra, el cuadre de
        /// cada parte diario con las existencias, el hambre y las retiradas de la pasiva, que la gestionada
        /// aguanta el corte a media ración sin perder a nadie, la recuperación, la llegada de los operadores y
        /// el segundo puesto de radio, la pestaña PERSONAL, la gemela y el coste.
        /// </summary>
        private static void RearStaff(Report report, ulong seed)
        {
            GameManager managed = Program.CreateGame(seed);
            GameManager passive = Program.CreateGame(seed);
            GameManager twin = Program.CreateGame(seed);
            foreach (GameManager g in new[] { managed, passive, twin })
            {
                g.Start();
                g.Step(1);
            }

            RearPersonnelState first = managed.Context.Services.Get<RearPersonnelState>();
            bool neutral = first.Configured && first.Heads == 30 && Math.Abs(first.DailyNeed - 34.5) < 1e-9 && first.Allotment == 40
                           && first.Rosters.All(r => r.Present == r.Definition.Establishment && !managed.Context.Modifiers.HasSource(r.Source))
                           && Math.Abs(managed.Context.Modifiers.Factor("manual.speed") - 1) < 1e-12;
            Line("APERTURA: " + first.Heads + " EFECTIVOS · CONSUMO " + F(first.DailyNeed) + " RACIONES/DÍA · CUPO " + first.Allotment + " · EXISTENCIAS " + F(first.Stock)
                 + " · " + string.Join(", ", first.Rosters.Select(r => r.Definition.Abbr + " " + r.Present + "/" + r.Definition.Establishment)));

            var ledgers = new Dictionary<GameManager, RearStaffLedger> { [managed] = new RearStaffLedger(true), [passive] = new RearStaffLedger(false), [twin] = new RearStaffLedger(true) };
            foreach (GameManager g in new[] { managed, passive, twin }) Cut(g, true);
            int tps = managed.Config.TicksPerSecond;
            bool reloaded = false, reloadMatches = false;
            int reloadMinute = -1;
            string reloadState = string.Empty;
            for (int minute = 1; minute <= RsDays * 1440; minute++)
            {
                foreach (GameManager g in new[] { managed, passive, twin })
                {
                    RearStaffLedger l = ledgers[g];
                    if (minute == RsCrisisEnd) Cut(g, false);
                    if (l.Managed) RearStaffOrders(g, minute, l);
                    if (g == managed)
                    {
                        long before = GC.GetAllocatedBytesForCurrentThread();
                        var watch = System.Diagnostics.Stopwatch.StartNew();
                        g.Step(tps);
                        watch.Stop();
                        l.Ticks += tps;
                        l.Micros += watch.Elapsed.TotalMilliseconds * 1000.0;
                        l.Bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                    }
                    else g.Step(tps);

                    ObserveRearStaff(g, minute, l);
                }

                if (!reloaded && minute == 3 * 1440 + 400)
                {
                    reloaded = true;
                    reloadMinute = minute;
                    RearPersonnelState ts = twin.Context.Services.Get<RearPersonnelState>();
                    reloadState = ts.Heads + " EFECTIVOS · " + F(ts.Stock) + " RACIONES · " + ts.OrderName(ts.RationOrder) + " · " + ts.StateName(ts.OverallState) + " · " + ts.Reports.Count + " PARTES";
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                    bool loaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0;
                    if (loaded) Cut(load.Game, true);
                    bool sameHash = loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    RearPersonnelState b = loaded ? load.Game.Context.Services.Get<RearPersonnelState>() : null;
                    bool sameRear = b != null && b.Heads == ts.Heads && b.RationOrder == ts.RationOrder && Math.Abs(b.Stock - ts.Stock) < 1e-9 && b.Reports.Count == ts.Reports.Count
                                    && b.Staff.Select(m => m.Name).SequenceEqual(ts.Staff.Select(m => m.Name)) && b.Rosters.Select(r => r.Fraction).SequenceEqual(ts.Rosters.Select(r => r.Fraction));
                    reloadMatches = loaded && sameHash && sameRear;
                    if (!reloadMatches) reloadState += " · CARGA " + load.Status + " " + string.Join(" | ", load.Warnings) + (sameHash ? string.Empty : " · HUELLA DISTINTA") + (sameRear ? string.Empty : " · PERSONAL DISTINTO");
                    RearStaffLedger lt = ledgers[twin];
                    ledgers.Remove(twin);
                    twin.Dispose();
                    twin = load.Game;
                    ledgers[twin] = lt;
                }
            }

            bool twinSame = reloaded && twin.ComputeStateHash() == managed.ComputeStateHash();
            RearStaffLedger lm = ledgers[managed], lp = ledgers[passive];
            lm.RadioPosts = Logistics.Radio.TransitRadio.Operators(managed.Context);
            lp.RadioPosts = Logistics.Radio.TransitRadio.Operators(passive.Context);
            RearPersonnelState rm = managed.Context.Services.Get<RearPersonnelState>(), rp = passive.Context.Services.Get<RearPersonnelState>();
            foreach (var row in new[] { ("GESTIONADA", managed), ("PASIVA", passive) })
            {
                RearPersonnelState s = row.Item2.Context.Services.Get<RearPersonnelState>();
                RearStaffLedger l = ledgers[row.Item2];
                Line(row.Item1 + ": " + s.Heads + " EFECTIVOS · " + s.TotalArrivals + " INCORPORADOS · " + s.TotalWithdrawn + " RETIRADOS · " + s.TotalMeals + " COMIDAS (" + s.TotalShortMeals + " CORTAS) · CONSUMIDAS "
                     + F(s.TotalConsumed) + " · FALTARON " + F(s.TotalShort) + " · PEOR ESTADO " + s.StateName(l.WorstState) + " · RENDIMIENTO MÍNIMO " + F(l.MinEfficiency)
                     + " · CADENCIA MANUAL MÍNIMA ×" + F(l.MinManual) + " · CÁMARA VACÍA " + (l.EmptyAt < 0 ? "NUNCA" : "EN EL MIN " + l.EmptyAt));
                Line("   PARTES CUADRADOS: " + l.Balanced + " DE " + l.Reports + " · CAMBIOS DE ORDEN " + l.OrderChanges + " · AVISOS DE MENOS DE 24 H " + l.LowWarnings + " · RACIÓN COMPLETA DE NUEVO EN EL MIN " + l.RecoveredAt
                     + (l.Faults.Count > 0 ? " · FALLOS: " + string.Join(" | ", l.Faults.Take(4)) : string.Empty));
                Line("   ÚLTIMO PARTE: " + (s.Reports.Count > 0 ? s.Reports[0].Text : "NINGUNO"));
            }

            Line("GESTIONADA: " + (lm.Discharged ? "BAJA DE UN OPERARIO DE SALVAMENTO AL CONOCER EL CORTE · " : string.Empty) + "OPERADORES DE RADIO PEDIDOS EN EL MIN " + lm.RequestedAt + ", INCORPORADOS EN EL MIN " + lm.ArrivedAt
                 + " · PUESTOS DE RADIO AL FINAL " + lm.RadioPosts + " (PASIVA " + lp.RadioPosts + ")");
            Line("PESTAÑA PERSONAL (PASIVA): " + lp.Tab.Summary + " · " + lp.Tab.StockText + " · " + lp.Tab.StateText);
            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + ": " + reloadState);

            report.Check("PERSONAL: la base abre con la plantilla justa, ración completa y efectos neutros (30 efectivos, 34,5 raciones al día, cupo 40)", neutral);
            report.Check("PARTES: cada parte diario cuadra con las existencias de la cámara (anteriores − consumidas + cupo)",
                lm.Reports >= RsDays - 1 && lp.Reports >= RsDays - 1 && lm.Balanced == lm.Reports && lp.Balanced == lp.Reports);
            report.Check("PASIVA: sin cupo agota la cámara, pasa a SIN RACIÓN, el rendimiento cae y el Alto Mando retira a uno por oficio tras 48 h sin ración",
                lp.EmptyAt > 0 && lp.WorstState == 3 && lp.MinEfficiency < 0.6 && lp.MinManual < 0.85 && rp.TotalWithdrawn >= 5 && rp.Rosters.All(r => r.TotalWithdrawn > 0)
                && rp.Heads == 30 - rp.TotalWithdrawn && lp.LowWarnings > 0 && rp.TotalShortMeals > 0);
            report.Check("GESTIONADA: el racionamiento (y una baja en salvamento) estira la cámara hasta el cupo restablecido sin comidas cortas ni retiradas, a media ración como mucho",
                lm.EmptyAt < 0 && lm.WorstState <= 2 && lm.MinEfficiency >= 0.8 - 1e-9 && rm.TotalWithdrawn == 0 && rm.TotalShortMeals == 0 && lm.OrderChanges >= 2 && lm.MinManual > lp.MinManual);
            report.Check("RECUPERACIÓN: vuelto el cupo, las dos columnas recuperan la ración completa y el rendimiento en 48 h",
                lm.RecoveredAt > RsCrisisEnd && lp.RecoveredAt > RsCrisisEnd && lm.RecoveredAt - RsCrisisEnd <= 2880 && lp.RecoveredAt - RsCrisisEnd <= 2880
                && rm.Rosters.All(r => r.State == 0) && rp.Rosters.All(r => r.State == 0));
            report.Check("PETICIONES: los dos operadores titulares trasladados de otra unidad (todo el cupo del día) llegan a las 48 h y, con ración completa, abren un segundo puesto en la red de tránsito",
                lm.RequestedAt > 0 && lm.ArrivedAt - lm.RequestedAt >= 2879 && lm.ArrivedAt - lm.RequestedAt <= 2881 && lm.RadioPosts == 2 && lp.RadioPosts == 1
                && rm.Heads == 30 - (lm.Discharged ? 1 : 0) + 2 && rm.TotalArrivals == 2 && rm.TotalAccidents == 0);
            report.Check("PESTAÑA PERSONAL: el modelo lee las plantillas y la cámara sin alterar la partida",
                lp.Refreshes > 0 && lm.ReadOnlyBreaks == 0 && lp.ReadOnlyBreaks == 0 && lp.Tab.Trades.Count == 5 && lp.Tab.Staff.Count == rp.Heads);
            report.Check("PERSONAL: gemela guardada a mitad del corte, idéntica hasta el final", reloadMatches && twinSame);

            double us = lm.Ticks > 0 ? lm.Micros / lm.Ticks : 0, bytes = lm.Ticks > 0 ? lm.Bytes / lm.Ticks : 0;
            Line("COSTE (GESTIONADA): " + us.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + bytes.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO EN " + lm.Ticks + " CICLOS");
            report.Check("PERSONAL: coste estable con la jefatura de personal en marcha (< 60 µs y < 64 B por ciclo)", lm.Ticks > 0 && us < 60 && bytes < 64);
            managed.Dispose();
            passive.Dispose();
            twin.Dispose();
        }

        /// <summary>El corte del cupo de intendencia: el escenario lo impone como modificador (no se guarda: se repone tras cargar).</summary>
        private static void Cut(GameManager g, bool on)
        {
            if (on) g.Context.Modifiers.SetSource(RsCut, new[] { new StatModifier(StatKeys.RearAllotment, ModifierKind.Add, -1000) });
            else g.Context.Modifiers.ClearSource(RsCut);
        }

        /// <summary>
        /// Mando gestionado: al conocer el corte calcula las comidas que faltan hasta el primer cupo restablecido
        /// (la 0600 siguiente al levantamiento) y, si ni la ración mínima llega, da de baja a un operario de
        /// salvamento, el oficio que más come; cada mañana a las 0630 elige la orden más generosa con la que la
        /// cámara llega a ese cupo; vuelto el cupo, ración normal y dos operadores de radio titulares pedidos por traslado (todo el cupo del día).
        /// </summary>
        private static void RearStaffOrders(GameManager g, int minute, RearStaffLedger l)
        {
            RearPersonnelState s = g.Context.Services.Get<RearPersonnelState>();
            bool morning = s.Now >= 0 && s.Now % 1440 == 390;
            if (minute == RsCrisisEnd + 1)
            {
                g.Enqueue(new RequestRearStaffCommand(RearTrade.RadioOperators, 2, true));
                l.RequestedAt = minute;
            }

            if (!morning && minute != 1) return;
            int order = 0;
            if (minute < RsCrisisEnd)
            {
                double full = 0;
                for (int i = 0; i < s.Rosters.Count; i++) full += s.Rosters[i].Present * s.Rosters[i].Definition.Rations;
                int allotment = s.Commissary.AllotmentMinute;
                long lift = s.Now + (RsCrisisEnd - minute);
                long restore = lift + ((allotment - lift % 1440) % 1440 + 1440) % 1440;
                double daysLeft = (restore - s.Now) / 1440.0 + 0.02;
                if (minute == 1 && s.Stock < full * s.Catalog.RationOrderOf(2).Share * daysLeft)
                {
                    g.Enqueue(new DischargeRearStaffCommand(RearTrade.Salvage));
                    full -= s.Of(RearTrade.Salvage).Definition.Rations;
                    l.Discharged = true;
                }

                order = 2;
                for (int level = 0; level < 3; level++)
                {
                    if (s.Stock < full * s.Catalog.RationOrderOf(level).Share * daysLeft) continue;
                    order = level;
                    break;
                }
            }

            if (order != s.RationOrder) g.Enqueue(new SetRationOrderCommand(order));
        }

        private static void ObserveRearStaff(GameManager g, int minute, RearStaffLedger l)
        {
            RearPersonnelState s = g.Context.Services.Get<RearPersonnelState>();
            ModifierRegistry mods = g.Context.Modifiers;
            for (int i = 0; i < s.Rosters.Count; i++)
            {
                TradeRoster r = s.Rosters[i];
                if (r.State > l.WorstState) l.WorstState = r.State;
                if (r.Efficiency < l.MinEfficiency) l.MinEfficiency = r.Efficiency;
            }

            double manual = mods.Factor("manual.speed");
            if (manual < l.MinManual) l.MinManual = manual;
            if (s.Stock < l.MinStock) l.MinStock = s.Stock;
            if (l.EmptyAt < 0 && s.Stock < 1e-9) l.EmptyAt = minute;
            if (l.RecoveredAt < 0 && minute > RsCrisisEnd && s.Rosters.All(r => r.State == 0 && r.Efficiency >= 1 - 1e-12)) l.RecoveredAt = minute;
            if (l.RequestedAt > 0 && l.ArrivedAt < 0 && s.Of(RearTrade.RadioOperators).Present == 6) l.ArrivedAt = minute;

            if (s.RationOrder != l.LastOrder)
            {
                l.OrderChanges++;
                l.LastOrder = s.RationOrder;
            }

            if (s.LowWarned && !l.WasLow) l.LowWarnings++;
            l.WasLow = s.LowWarned;

            if (s.Reports.Count > 0 && s.Reports[0].Minute == s.Now)
            {
                RearReport r = s.Reports[0];
                l.Reports++;
                bool ok = r.Text.StartsWith("PARTE DE PERSONAL DE RETAGUARDIA", StringComparison.Ordinal) && Math.Abs(r.Received - s.Allotment) < 1e-9 && r.Lost < 1e-9;
                if (!double.IsNaN(l.LastStock)) ok &= Math.Abs(l.LastStock - r.Consumed + r.Received - r.Stock) < 1e-6;
                if (ok) l.Balanced++;
                else l.Faults.Add("PARTE DEL MIN " + minute + ": " + F(l.LastStock) + " − " + F(r.Consumed) + " + " + F(r.Received) + " ≠ " + F(r.Stock));
                l.LastStock = r.Stock;
            }

            if (minute % 180 == 0)
            {
                ulong hash = g.ComputeStateHash();
                l.Tab.Refresh(g);
                l.Refreshes++;
                if (g.ComputeStateHash() != hash) l.ReadOnlyBreaks++;
            }
        }
    }
}
