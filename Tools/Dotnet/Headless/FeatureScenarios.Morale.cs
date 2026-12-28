using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Combat;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Morale;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;
using Retaguardia.Economy.Personnel;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int MrDays = 12;
        private const int MrRefillMinutes = 360;
        private const int MrTwinSave = 4 * 1440 + 600;
        private static readonly string[] MrMessSectors = { "sec.central_hospital", "sec.east_containment" };

        private enum MoraleColumn
        {
            Base,
            Mess,
            Extra,
            Strict,
        }

        /// <summary>Lo que se mide de cada columna del escenario de moral.</summary>
        private sealed class MoraleLedger
        {
            public readonly MoraleColumn Column;
            public readonly PersonnelModel Tab = new PersonnelModel();
            public readonly PerimeterModel Front = new PerimeterModel();
            public bool StartSteady, IntroSeen, Ordered;
            public bool HighEfficiency, LowEfficiency;
            public int RearFaults;
            public int Hours, EffectFaults, Refreshes, ReadOnlyBreaks, RearHigh, RearLow, ServedDays, FullDays;
            public double FrontSum, MessFrontSum, RearSum, MinFront = 100, MinRear = 100;

            public MoraleLedger(MoraleColumn column)
            {
                Column = column;
            }

            public double MeanFront => Hours > 0 ? FrontSum / Hours : 0;

            public double MeanMessFront => Hours > 0 ? MessFrontSum / Hours : 0;

            public double MeanRear => Hours > 0 ? RearSum / Hours : 0;
        }

        /// <summary>
        /// 0.0.58: raciones y moral operativa. Cuatro campañas de 12 días con la misma semilla, amenaza natural y
        /// puestos abastecidos por convoyes simulados cada 6 h: BASE (racionamiento normal, sin rancho), RANCHO
        /// (rancho caliente al frente en HC y CE), EXTRAORDINARIA (ración extraordinaria en la base) y ESTRICTA
        /// (racionamiento estricto). Una gemela de RANCHO se guarda y carga el día 4. Comprueba el arranque en
        /// FIRME, que cada nivel aplica sus efectos al fuego y a las bajas, el rancho servido a diario desde la
        /// cámara de víveres y su alivio en HC y CE, los golpes por bajas propias, la retaguardia ALTA con la ración
        /// extraordinaria y BAJA con la estricta con sus efectos en los oficios, el parte diario, las pestañas
        /// PERSONAL y FRENTE, la gemela y el coste.
        /// </summary>
        private static void Morale(Report report, ulong seed)
        {
            var columns = new[] { MoraleColumn.Base, MoraleColumn.Mess, MoraleColumn.Extra, MoraleColumn.Strict };
            var games = new GameManager[columns.Length];
            var ledgers = new Dictionary<GameManager, MoraleLedger>();
            for (int k = 0; k < columns.Length; k++)
            {
                games[k] = Program.CreateGame(seed);
                games[k].Start();
                ledgers[games[k]] = new MoraleLedger(columns[k]);
            }

            GameManager twin = Program.CreateGame(seed);
            twin.Start();
            ledgers[twin] = new MoraleLedger(MoraleColumn.Mess);
            int tps = games[0].Config.TicksPerSecond;
            bool reloadMatches = false;
            string reloadState = string.Empty;
            for (int minute = 1; minute <= MrDays * 1440; minute++)
            {
                for (int k = 0; k < games.Length; k++) MoraleMinute(games[k], minute, ledgers[games[k]], tps, k == 1);
                MoraleMinute(twin, minute, ledgers[twin], tps, false);
                if (minute != MrTwinSave) continue;
                MoraleState ts = twin.Context.Services.Get<MoraleState>();
                reloadState = "RETAGUARDIA " + MoraleState.Points(ts.RearMorale) + " · " + ts.TotalMeals + " RANCHOS · " + ts.TotalChanges + " CAMBIOS DE NIVEL";
                var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                saves.Save(twin, SaveReason.Manual);
                LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                bool loaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0;
                MoraleState b = loaded ? load.Game.Context.Services.Get<MoraleState>() : null;
                GarrisonState gb = loaded ? load.Game.Context.Services.Get<GarrisonState>() : null;
                GarrisonState gt = twin.Context.Services.Get<GarrisonState>();
                bool sameMorale = b != null && b.Started && Math.Abs(b.RearMorale - ts.RearMorale) < 1e-12 && b.TotalMeals == ts.TotalMeals
                                  && b.Mess.Count(m => m.Ordered) == MrMessSectors.Length
                                  && gt.Squads.All(q => gb.Find(q.Id) != null && Math.Abs(gb.Find(q.Id).Morale - q.Morale) < 1e-12 && gb.Find(q.Id).MealUntil == q.MealUntil);
                bool sameHash = loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                reloadMatches = loaded && sameHash && sameMorale;
                if (!reloadMatches) reloadState += " · CARGA " + load.Status + " " + string.Join(" | ", load.Warnings) + (sameHash ? string.Empty : " · HUELLA DISTINTA") + (sameMorale ? string.Empty : " · MORAL DISTINTA");
                MoraleLedger lt = ledgers[twin];
                ledgers.Remove(twin);
                twin.Dispose();
                twin = load.Game;
                ledgers[twin] = lt;
            }

            bool twinSame = twin.ComputeStateHash() == games[1].ComputeStateHash();
            foreach (GameManager g in games)
            {
                MoraleLedger l = ledgers[g];
                MoraleState s = g.Context.Services.Get<MoraleState>();
                RearPersonnelState rear = g.Context.Services.Get<RearPersonnelState>();
                GarrisonState gar = g.Context.Services.Get<GarrisonState>();
                Line(MrName(l.Column) + ": ESCUADRAS MEDIA " + F(l.MeanFront) + " (MÍNIMA " + F(l.MinFront) + ") · HC Y CE " + F(l.MeanMessFront) + " · RETAGUARDIA MEDIA " + F(l.MeanRear)
                     + " (MÍNIMA " + F(l.MinRear) + "), " + l.RearHigh + " H ALTA O MEJOR, " + l.RearLow + " H BAJA O PEOR · " + s.TotalChanges + " CAMBIOS DE NIVEL (" + s.TotalDrops
                     + " CAÍDAS) · " + s.LowHours + " HORAS-ESCUADRA EN BAJA · " + s.TotalMeals + " RANCHOS (" + RearPersonnelState.Amount(s.TotalRations) + " RACIONES) · "
                     + gar.TotalKilled + " MUERTOS · RACIONES EN LA CÁMARA " + RearPersonnelState.Amount(rear.Stock));
            }

            MoraleLedger lb = ledgers[games[0]], lm = ledgers[games[1]], le = ledgers[games[2]], lst = ledgers[games[3]];
            MoraleState sb = games[0].Context.Services.Get<MoraleState>(), sm = games[1].Context.Services.Get<MoraleState>();
            RearPersonnelState rm = games[1].Context.Services.Get<RearPersonnelState>();
            Line("ÚLTIMO PARTE (BASE): " + (sb.Reports.Count > 0 ? sb.Reports[0].Text : "NINGUNO"));
            Line("ÚLTIMO PARTE (RANCHO): " + (sm.Reports.Count > 0 ? sm.Reports[0].Text : "NINGUNO"));
            for (int i = 0; i < Math.Min(4, sb.Changes.Count); i++) Line("   " + sb.Changes[i].Text);
            Line("PESTAÑA PERSONAL (RANCHO): " + lm.Tab.Morale.RearText + " · " + lm.Tab.Morale.MessText);
            Line("   " + lm.Tab.Morale.FrontText);
            MonitorCard hcCard = lm.Front.Monitor.Cards.FirstOrDefault(c => c.Id == MrMessSectors[0]);
            Line("   MONITOR HC: " + (hcCard != null ? hcCard.MoraleText : "SIN TARJETA"));
            Line("GEMELA DE RANCHO GUARDADA Y CARGADA EN EL MIN " + MrTwinSave + ": " + reloadState);

            Line("RANCHO CALIENTE: " + lm.ServedDays + " DÍAS SERVIDO (" + lm.FullDays + " COMPLETO) · " + RearPersonnelState.Amount(sm.Mess.Sum(m => m.TotalRations)) + " RACIONES DE LA CÁMARA, "
                 + RearPersonnelState.Amount(rm.TotalField) + " EN EL CONSUMO DEL FRENTE DE LA RETAGUARDIA · " + sm.Reports.Count + " PARTES DE MORAL GUARDADOS");
            report.Check("MORAL: enlace con todas las escuadras y la retaguardia en FIRME (60) y parte de la Sección de Personal",
                ledgers.Values.All(l => l.StartSteady && l.IntroSeen));
            report.Check("MORAL: cada escuadra tira y arriesga lo que fija su nivel (fuego y bajas del catálogo) en todas las horas de las cuatro campañas",
                ledgers.Values.All(l => l.EffectFaults == 0 && l.Hours == MrDays * 24) && games.All(g => g.Context.Services.Get<MoraleState>().TotalChanges > 0));
            double drawn = sm.Mess.Sum(m => m.TotalRations);
            report.Check("RANCHO CALIENTE: servido a las 1300 los " + MrDays + " días en HC y CE con raciones de la cámara de víveres (lo servido es lo que sale de la cámara)",
                lm.Ordered && lm.ServedDays == MrDays && sm.TotalMeals == MrDays && Math.Abs(drawn - sm.TotalRations) < 1e-6 && Math.Abs(rm.TotalField - sm.TotalRations) < 1e-6
                && sm.Mess.Where(m => !MrMessSectors.Contains(m.Front.Sector.Id)).All(m => m.TotalServed == 0) && sb.TotalMeals == 0);
            report.Check("RANCHO CALIENTE: la moral media de HC y CE queda al menos 5 puntos por encima de la campaña sin rancho",
                lm.MeanMessFront > lb.MeanMessFront + 5);
            bool shocked = sb.Changes.Any(c => c.Text.Contains("BAJAS −")) || games[0].Context.Services.Get<GarrisonState>().Squads.Any(q => q.Shock > 0);
            report.Check("BAJAS: los muertos y heridos propios golpean la moral de la escuadra y de la sección; la retaguardia cuenta los muertos del frente",
                games[0].Context.Services.Get<GarrisonState>().TotalKilled > 0 && shocked
                && Math.Abs(sb.SeenKilled - games[0].Context.Counters.Get(CombatCounters.Killed)) < 1e-9);
            report.Check("RETAGUARDIA: la ración extraordinaria sube la moral media de la base más de 10 puntos y la lleva a ALTA (oficios al 104 %); la estricta la baja más de 20 y la deja en BAJA (93 %) más de la mitad de las horas",
                le.MeanRear > lb.MeanRear + 10 && le.RearHigh >= 24 && le.HighEfficiency && lst.MeanRear < lb.MeanRear - 20 && lst.RearLow >= MrDays * 24 / 2 && lst.LowEfficiency
                && lb.RearHigh == 0 && lb.RearLow == 0);
            report.Check("RETAGUARDIA: en cada hora de las cuatro campañas los oficios rinden, aprenden y se accidentan lo que fija el nivel de moral de la base",
                ledgers.Values.All(l => l.RearFaults == 0));
            report.Check("PARTE DE MORAL: uno cada día a las 0600 con retaguardia, escuadras por nivel y sectores; el de RANCHO cuenta sus raciones",
                games.All(g => MrReports(g)) && sm.Reports.Count > 0 && sm.Reports[0].Text.Contains(" RANCHO CALIENTE EN ") && sm.Reports[0].Rations > 0);
            report.Check("PESTAÑAS PERSONAL Y FRENTE: moral de la retaguardia, escuadras, rancho por sector y tarjetas del monitor sin alterar la partida",
                lm.Refreshes > 0 && lm.ReadOnlyBreaks == 0 && lm.Tab.Morale.Visible && lm.Tab.Morale.Sectors.Count == 6 && lm.Tab.Morale.Sectors.Count(r => r.MessOrdered) == 2
                && lm.Tab.Orders.Count == GameCatalog.ExtraRationOrder + 1 && hcCard != null && hcCard.MoraleText.StartsWith("MORAL MEDIA ", StringComparison.Ordinal)
                && hcCard.MoraleText.EndsWith(" · RANCHO CALIENTE", StringComparison.Ordinal));
            report.Check("MORAL: gemela de RANCHO guardada en el día 4, idéntica hasta el final", reloadMatches && twinSame);

            // Coste: la columna RANCHO un día más, tras calentar.
            GameManager cost = games[1];
            cost.Step(1000);
            long measured = 6L * 60 * tps;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            cost.Step(measured);
            watch.Stop();
            double us = watch.Elapsed.TotalMilliseconds * 1000.0 / measured, perCycle = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            var model = new PersonnelModel();
            var refresh = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) model.Refresh(cost);
            refresh.Stop();
            double ms = refresh.Elapsed.TotalMilliseconds / 20;
            Line("COSTE CON MORAL Y RANCHO: " + us.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + perCycle.ToString("0.0", CultureInfo.InvariantCulture)
                 + " B/CICLO · REFRESCO DE LA PESTAÑA PERSONAL " + ms.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
            report.Check("MORAL: coste estable (< 45 µs y < 128 B por ciclo; refresco de la pestaña PERSONAL < 10 ms)", us < 45 && perCycle < 128 && ms < 10);

            twin.Dispose();
            foreach (GameManager g in games) g.Dispose();
        }

        private static string MrName(MoraleColumn c)
        {
            switch (c)
            {
                case MoraleColumn.Mess: return "RANCHO        ";
                case MoraleColumn.Extra: return "EXTRAORDINARIA";
                case MoraleColumn.Strict: return "ESTRICTA      ";
                default: return "BASE          ";
            }
        }

        /// <summary>Un parte por día desde el primer 0600 tras el enlace, con su formato.</summary>
        private static bool MrReports(GameManager g)
        {
            MoraleState s = g.Context.Services.Get<MoraleState>();
            if (s.Reports.Count != Math.Min(MoraleState.MaxReports, MrDays)) return false;
            for (int i = 0; i < s.Reports.Count; i++)
            {
                MoraleReport r = s.Reports[i];
                if (r.Minute % 1440 != MoraleSystem.ReportMinute || r.Day != s.Now / 1440 - i) return false;
                if (!r.Text.StartsWith("PARTE DE MORAL D+", StringComparison.Ordinal) || !r.Text.Contains("RETAGUARDIA ") || !r.Text.Contains("SECTORES: ")) return false;
            }

            return true;
        }

        /// <summary>
        /// Minuto 1: enlace y orden de su columna. Cada 6 h, convoyes simulados que dejan cada puesto a 3 días de su
        /// gasto. A cada hora en punto (tras el paso de la moral) se mide; RANCHO refresca las pestañas cada 6 h.
        /// </summary>
        private static void MoraleMinute(GameManager g, int minute, MoraleLedger l, int tps, bool tabs)
        {
            if (minute == 1)
            {
                UnlockState unlocks = g.Context.Services.Get<UnlockState>();
                unlocks.GrantSilently(RouteNetworkState.Unlock);
                unlocks.GrantSilently(PerimeterState.Unlock);
            }
            else if (minute == 2)
            {
                switch (l.Column)
                {
                    case MoraleColumn.Mess:
                        foreach (string id in MrMessSectors) g.Enqueue(new SetHotMealCommand(id, true));
                        break;
                    case MoraleColumn.Extra:
                        g.Enqueue(new SetRationOrderCommand(GameCatalog.ExtraRationOrder));
                        break;
                    case MoraleColumn.Strict:
                        g.Enqueue(new SetRationOrderCommand(2));
                        break;
                }
            }

            if (minute % MrRefillMinutes == 0)
            {
                OutpostState outposts = g.Context.Services.Get<OutpostState>();
                if (outposts.Initialized)
                {
                    foreach (Outpost o in outposts.Outposts)
                    {
                        foreach (OutpostUpkeepLine line in o.Lines)
                        {
                            double target = Math.Ceiling(o.RateOf(line, 1) * OutpostState.InitialDays);
                            if (o.Stock.Get(line.Item) < target) o.Stock.SetAmount(line.Item, target);
                        }
                    }
                }
            }

            g.Step(tps);
            MoraleState s = g.Context.Services.Get<MoraleState>();
            GarrisonState garrison = g.Context.Services.Get<GarrisonState>();
            if (minute == 3)
            {
                // El primer paso horario cae en el 0600 del enlace: a 3 puntos de los 60 de arranque.
                l.StartSteady = s.Started && garrison.Squads.Count > 0 && garrison.Squads.All(q => q.MoraleLevel == MoraleLevel.Steady && Math.Abs(q.Morale - 60) <= 3)
                                && s.RearLevel == MoraleLevel.Steady && Math.Abs(s.RearMorale - 60) <= 3;
                l.IntroSeen = g.Log.FindLatestContaining("SEGUIMIENTO DE LA MORAL OPERATIVA").IsValid;
                l.Ordered = s.Mess.Count(m => m.Ordered) == (l.Column == MoraleColumn.Mess ? MrMessSectors.Length : 0);
            }

            long now = s.Now;
            if (now % 1440 == s.Catalog.Mess.Minute + 1 && s.Mess.Any(m => m.Ordered))
            {
                bool served = MrMessSectors.All(id => s.FindMess(id).LastServed == now - 1);
                if (served) l.ServedDays++;
                if (served && MrMessSectors.All(id => s.FindMess(id).LastShare > 0.999)) l.FullDays++;
            }

            if (now % 60 != 0) return;
            l.Hours++;
            GameCatalog catalog = s.Catalog;
            double front = s.FrontMorale;
            l.FrontSum += front;
            l.MinFront = Math.Min(l.MinFront, front);
            double mess = 0;
            int men = 0;
            foreach (string id in MrMessSectors)
            {
                foreach (Squad q in g.Context.Services.Get<PerimeterState>().Find(id).Squads)
                {
                    if (!MoraleState.Counts(q)) continue;
                    mess += q.Morale * Math.Max(1, q.Present);
                    men += Math.Max(1, q.Present);
                }
            }

            l.MessFrontSum += men > 0 ? mess / men : 0;
            l.RearSum += s.RearMorale;
            l.MinRear = Math.Min(l.MinRear, s.RearMorale);
            if (s.RearLevel >= MoraleLevel.High) l.RearHigh++;
            if (s.RearLevel <= MoraleLevel.Low) l.RearLow++;
            RearPersonnelState rear = g.Context.Services.Get<RearPersonnelState>();
            MoraleDefinition rd = catalog.MoraleOf(s.RearLevel);
            if (rear.MoraleLevel != s.RearLevel || rd == null || Math.Abs(rear.MoraleEfficiency - rd.Efficiency) > 1e-12 || Math.Abs(rear.MoraleAccidents - rd.Accidents) > 1e-12
                || Math.Abs(rear.MoraleLearning - rd.Learning) > 1e-12) l.RearFaults++;
            if (s.RearLevel == MoraleLevel.High && Math.Abs(rear.MoraleEfficiency - 1.04) < 1e-12) l.HighEfficiency = true;
            if (s.RearLevel == MoraleLevel.Low && Math.Abs(rear.MoraleEfficiency - 0.93) < 1e-12) l.LowEfficiency = true;
            foreach (Squad q in garrison.Squads)
            {
                MoraleDefinition d = catalog.MoraleOf(q.MoraleLevel);
                if (d == null || Math.Abs(q.MoraleFire - d.Fire) > 1e-12 || Math.Abs(q.MoraleRisk - d.Risk) > 1e-12) l.EffectFaults++;
            }

            if (!tabs || now % 360 != 0) return;
            ulong hash = g.ComputeStateHash();
            l.Tab.Refresh(g);
            l.Front.Refresh(g);
            l.Refreshes++;
            if (g.ComputeStateHash() != hash) l.ReadOnlyBreaks++;
        }
    }
}
