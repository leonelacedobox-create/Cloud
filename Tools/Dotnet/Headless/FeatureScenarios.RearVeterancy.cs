using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Core;
using Retaguardia.Core.Json;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy.Personnel;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int RvDays = 12;
        private const int RvLongDays = 50;
        private const int RvSeeds = 4;
        private const int RvTwinSave = 3 * 24;

        /// <summary>Lo que se mide de cada partida del escenario de veteranía.</summary>
        private sealed class VeterancyLedger
        {
            public readonly bool Instructed;
            public readonly PersonnelModel Tab = new PersonnelModel();
            public int Hours, NoGreensAt = -1, FirstPromotionAt = -1, LastPromotionAt = -1, Refreshes, ReadOnlyBreaks, LongestInjury, InjuryFaults;
            public double ProficiencySum, ArmorerSum, ArmorerFirstHours;
            public double StartProficiency, StartPressYield, StartWear;

            public VeterancyLedger(bool instructed)
            {
                Instructed = instructed;
            }

            public double MeanProficiency => Hours > 0 ? ProficiencySum / Hours : 0;
        }

        /// <summary>
        /// 0.0.57: especialización y experiencia del personal de retaguardia. Relevo de media plantilla: en cada
        /// oficio la mitad pasa a reemplazos bisoños. Cuatro semillas con dos partidas cada una, con y sin
        /// INSTRUCCIÓN INTENSIVA en todos los oficios, durante 12 días; una gemela de la instruida de la primera
        /// semilla se guarda y carga al tercer día; una dotación ESTABLE sin relevo sigue 50 días. Comprueba la
        /// pericia y los efectos del relevo, que la instrucción lleva a los bisoños a titular en la mitad de
        /// tiempo y con menos accidentes a costa del rendimiento de los instructores, la enfermería (nadie más
        /// de 72 h) y las evacuaciones, el paso de la dotación estable a veteranos con menos desgaste, consumo y
        /// desperdicio, la pestaña PERSONAL, la gemela y el coste.
        /// </summary>
        private static void RearVeterancy(Report report, ulong seed)
        {
            var instructed = new GameManager[RvSeeds];
            var plain = new GameManager[RvSeeds];
            var ledgers = new Dictionary<GameManager, VeterancyLedger>();
            for (int k = 0; k < RvSeeds; k++)
            {
                instructed[k] = VeterancyGame(seed + (ulong)k, true, ledgers);
                plain[k] = VeterancyGame(seed + (ulong)k, false, ledgers);
            }

            GameManager twin = VeterancyGame(seed, true, ledgers);
            VeterancyLedger l0 = ledgers[plain[0]];
            bool relief = Math.Abs(l0.StartProficiency - 0.875) < 1e-9 && Math.Abs(l0.StartPressYield - 0.95) < 1e-9 && Math.Abs(l0.StartWear - 1.125) < 1e-9
                          && ledgers[instructed[0]].StartProficiency.Equals(l0.StartProficiency);
            RearPersonnelState s0 = plain[0].Context.Services.Get<RearPersonnelState>();
            Line("RELEVO DE MEDIA PLANTILLA: " + s0.HeadsOfGrade(0) + " BISOÑOS Y " + s0.HeadsOfGrade(1) + " TITULARES · PERICIA MEDIA " + VPct(l0.StartProficiency)
                 + " · PRENSA MANUAL ×" + F(l0.StartPressYield) + " · DESGASTE DE MAQUINARIA ×" + F(l0.StartWear));

            int tps = plain[0].Config.TicksPerSecond;
            bool reloadMatches = false;
            string reloadState = string.Empty;
            for (int hour = 1; hour <= RvDays * 24; hour++)
            {
                for (int k = 0; k < RvSeeds; k++)
                {
                    VeterancyHour(instructed[k], hour, ledgers[instructed[k]], tps, false);
                    VeterancyHour(plain[k], hour, ledgers[plain[k]], tps, k == 0);
                }

                VeterancyHour(twin, hour, ledgers[twin], tps, false);
                if (hour != RvTwinSave) continue;
                RearPersonnelState ts = twin.Context.Services.Get<RearPersonnelState>();
                reloadState = ts.HeadsOfGrade(0) + " BISOÑOS · " + ts.InInfirmary + " EN ENFERMERÍA · " + ts.TotalAccidents + " ACCIDENTES · " + ts.TotalPromotions + " ASCENSOS";
                var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                saves.Save(twin, SaveReason.Manual);
                LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                bool loaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0;
                RearPersonnelState b = loaded ? load.Game.Context.Services.Get<RearPersonnelState>() : null;
                bool sameRear = b != null && b.Staff.Select(m => m.Experience).SequenceEqual(ts.Staff.Select(m => m.Experience))
                                && b.Staff.Select(m => m.InjuredUntil).SequenceEqual(ts.Staff.Select(m => m.InjuredUntil))
                                && b.Rosters.All(r => r.Instruction) && b.TotalAccidents == ts.TotalAccidents;
                bool sameHash = loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                reloadMatches = loaded && sameHash && sameRear;
                if (!reloadMatches) reloadState += " · CARGA " + load.Status + " " + string.Join(" | ", load.Warnings) + (sameHash ? string.Empty : " · HUELLA DISTINTA") + (sameRear ? string.Empty : " · PERSONAL DISTINTO");
                VeterancyLedger lt = ledgers[twin];
                ledgers.Remove(twin);
                twin.Dispose();
                twin = load.Game;
                ledgers[twin] = lt;
            }

            bool twinSame = twin.ComputeStateHash() == instructed[0].ComputeStateHash();
            int accI = 0, accP = 0, evacI = 0, evacP = 0, injuryFaults = 0, longest = 0, headsFaults = 0, faster = 0;
            double doneI = 0, doneP = 0;
            for (int k = 0; k < RvSeeds; k++)
            {
                foreach (GameManager g in new[] { instructed[k], plain[k] })
                {
                    RearPersonnelState s = g.Context.Services.Get<RearPersonnelState>();
                    VeterancyLedger l = ledgers[g];
                    if (l.Instructed)
                    {
                        accI += s.TotalAccidents;
                        evacI += s.TotalEvacuated;
                        doneI += l.NoGreensAt < 0 ? RvDays * 24 : l.NoGreensAt;
                    }
                    else
                    {
                        accP += s.TotalAccidents;
                        evacP += s.TotalEvacuated;
                        doneP += l.NoGreensAt < 0 ? RvDays * 24 : l.NoGreensAt;
                    }

                    injuryFaults += l.InjuryFaults;
                    longest = Math.Max(longest, l.LongestInjury);
                    if (s.Heads != 30 - s.TotalEvacuated) headsFaults++;
                    Line("SEMILLA " + (k + 1) + (l.Instructed ? " INSTRUIDA  " : " SIN INSTRUIR") + ": SIN BISOÑOS EN LA HORA " + l.NoGreensAt + " · " + s.TotalAccidents + " ACCIDENTES ("
                         + s.TotalEvacuated + " EVACUADOS) · " + s.TotalPromotions + " ASCENSOS · PERICIA MEDIA " + VPct(l.MeanProficiency) + " · FUERZA DE ARMEROS DÍA 1 "
                         + F(l.ArmorerFirstHours / 24) + ", MEDIA " + F(l.ArmorerSum / Math.Max(1, l.Hours)));
                }

                VeterancyLedger li = ledgers[instructed[k]], lp = ledgers[plain[k]];
                if (li.NoGreensAt > 0 && (lp.NoGreensAt < 0 || li.NoGreensAt < lp.NoGreensAt)) faster++;
            }

            Line("INSTRUIDAS: " + accI + " ACCIDENTES, " + evacI + " EVACUADOS, SIN BISOÑOS A LAS " + F(doneI / RvSeeds) + " H DE MEDIA · SIN INSTRUIR: " + accP + " ACCIDENTES, " + evacP
                 + " EVACUADOS, " + F(doneP / RvSeeds) + " H · ENFERMERÍA MÁS LARGA " + longest + " H");
            RearPersonnelState rp0 = plain[0].Context.Services.Get<RearPersonnelState>();
            Line("ÚLTIMO PARTE (SEMILLA 1 SIN INSTRUIR): " + (rp0.Reports.Count > 0 ? rp0.Reports[0].Text : "NINGUNO"));
            Line("PESTAÑA PERSONAL: " + l0.Tab.VeteranSummary + " · " + l0.Tab.ServiceSummary);
            Line("GEMELA INSTRUIDA GUARDADA Y CARGADA EN LA HORA " + RvTwinSave + ": " + reloadState);

            double firstDay = 0;
            VeterancyLedger lf = ledgers[instructed[0]], lpf = ledgers[plain[0]];
            firstDay = lf.ArmorerFirstHours / 24;
            report.Check("VETERANÍA: el relevo de media plantilla deja la pericia en 87,5 % y sube el desperdicio de la prensa manual (×0,95) y el desgaste de la maquinaria (×1,125)", relief);
            report.Check("INSTRUCCIÓN: con instrucción intensiva los bisoños llegan antes a titular en todas las semillas y en menos de dos tercios del tiempo medio",
                faster == RvSeeds && doneI < doneP * 0.67 && doneI / RvSeeds <= 5.5 * 24);
            report.Check("INSTRUCCIÓN: con instrucción, menos de la mitad de accidentes de servicio que sin ella (cuatro semillas)", accP > 0 && accI * 2 < accP);
            report.Check("INSTRUCCIÓN: los instructores rinden menos el primer día, pero la pericia media de los 12 días queda por encima",
                firstDay < lpf.ArmorerFirstHours / 24 - 0.1 && lf.MeanProficiency > lpf.MeanProficiency);
            report.Check("ACCIDENTES: nadie pasa más de 72 h en enfermería, quien está en ella no cuenta en su puesto y solo los evacuados causan baja",
                injuryFaults == 0 && longest <= 72 && headsFaults == 0 && accP > evacP);

            GameManager stable = Program.CreateGame(seed);
            stable.Start();
            stable.Step(1);
            var ls = new VeterancyLedger(false);
            long bytes = 0;
            double micros = 0;
            long ticks = 0;
            for (int hour = 1; hour <= RvLongDays * 24; hour++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                var watch = System.Diagnostics.Stopwatch.StartNew();
                stable.Step(tps * 60);
                watch.Stop();
                ticks += tps * 60;
                micros += watch.Elapsed.TotalMilliseconds * 1000.0;
                bytes += GC.GetAllocatedBytesForCurrentThread() - before;
                RearPersonnelState st = stable.Context.Services.Get<RearPersonnelState>();
                if (st.TotalPromotions > 0 && ls.FirstPromotionAt < 0) ls.FirstPromotionAt = hour;
                if (st.HeadsOfGrade(2) == st.Heads && ls.LastPromotionAt < 0) ls.LastPromotionAt = hour;
            }

            RearPersonnelState sv = stable.Context.Services.Get<RearPersonnelState>();
            double wear = VeterancyEffect(stable, sv, RearTrade.Armorers, "ind.wear"), fuel = VeterancyEffect(stable, sv, RearTrade.Drivers, "log.fuel.use"),
                fleet = VeterancyEffect(stable, sv, RearTrade.Drivers, "fleet.wear"), warning = VeterancyEffect(stable, sv, RearTrade.RadioOperators, "log.radio.warning"),
                press = VeterancyEffect(stable, sv, RearTrade.Armorers, "manual.press.yield"), manual = VeterancyEffect(stable, sv, RearTrade.Armorers, "manual.speed");
            Line("ESTABLE " + RvLongDays + " DÍAS: " + sv.HeadsOfGrade(2) + " VETERANOS DE " + sv.Heads + " · PRIMER ASCENSO EN LA HORA " + ls.FirstPromotionAt + " · TODOS VETERANOS EN LA HORA "
                 + ls.LastPromotionAt + " · PERICIA " + VPct(sv.OverallProficiency) + " · DESGASTE DE MAQUINARIA ×" + F(wear) + " · CONSUMO DE FLOTA ×" + F(fuel) + " · DESGASTE DE FLOTA ×"
                 + F(fleet) + " · AVISOS DE EMBOSCADA ×" + F(warning) + " · PRENSA MANUAL ×" + F(press) + " · CADENCIA MANUAL ×" + F(manual));
            Line("   PARTE: " + (sv.Reports.Count > 0 ? sv.Reports[0].Text : "NINGUNO"));
            report.Check("VETERANÍA: la dotación estable pasa entera a veteranos entre los días 15 y 35 y la pericia sube al 110 %",
                sv.HeadsOfGrade(2) == 30 && sv.TotalPromotions == 30 && ls.FirstPromotionAt >= 15 * 24 && ls.LastPromotionAt > 0 && ls.LastPromotionAt <= 35 * 24
                && Math.Abs(sv.OverallProficiency - 1.1) < 1e-9 && sv.TotalAccidents == 0);
            report.Check("VETERANÍA: los veteranos desgastan menos la maquinaria y la flota, consumen menos combustible, desperdician menos y avisan antes de las emboscadas",
                Math.Abs(wear - 0.925) < 1e-9 && Math.Abs(fuel - 0.96) < 1e-9 && Math.Abs(fleet - 0.94) < 1e-9 && Math.Abs(warning - 1.075) < 1e-9 && Math.Abs(press - 1.025) < 1e-9
                && Math.Abs(manual - 1.015) < 1e-9 && Math.Abs(stable.Context.Modifiers.Factor("ind.wear") - 0.925) < 1e-6);
            report.Check("PESTAÑA PERSONAL: el modelo lee grados, pericia y enfermería sin alterar la partida",
                l0.Refreshes > 0 && l0.ReadOnlyBreaks == 0 && l0.Tab.HasExperience && l0.Tab.VeteranSummary.StartsWith("VETERANÍA: ", StringComparison.Ordinal)
                && l0.Tab.Trades.All(t => t.VeteranText.Length > 0) && l0.Tab.Staff.All(r => r.GradeText.Length > 0));
            report.Check("VETERANÍA: gemela instruida guardada con bisoños y heridos, idéntica hasta el final", reloadMatches && twinSame);
            double us = ticks > 0 ? micros / ticks : 0, perCycle = ticks > 0 ? (double)bytes / ticks : 0;
            Line("COSTE (ESTABLE): " + us.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + perCycle.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO EN " + ticks + " CICLOS");
            report.Check("VETERANÍA: coste estable con experiencia por hora en marcha (< 60 µs y < 64 B por ciclo)", ticks > 0 && us < 60 && perCycle < 64);

            stable.Dispose();
            twin.Dispose();
            for (int k = 0; k < RvSeeds; k++)
            {
                instructed[k].Dispose();
                plain[k].Dispose();
            }
        }

        private static string VPct(double v) => Math.Round(v * 100, 1).ToString("0.#", CultureInfo.InvariantCulture) + " %";

        /// <summary>Partida con relevo de media plantilla (la mitad de cada oficio, bisoños) y, si se pide, instrucción en todos los oficios.</summary>
        private static GameManager VeterancyGame(ulong seed, bool instructed, Dictionary<GameManager, VeterancyLedger> ledgers)
        {
            GameManager g = Program.CreateGame(seed);
            g.Start();
            g.Step(1);
            RearPersonnelState s = g.Context.Services.Get<RearPersonnelState>();
            JsonObject state = s.CaptureState();
            JsonArray staff = state.GetArray("staff");
            var seen = new int[5];
            for (int i = 0; i < staff.Count; i++)
            {
                var o = (JsonObject)staff[i];
                int t = o.GetInt("t");
                if (seen[t]++ % 2 == 0) o.Set("x", 0.0);
            }

            s.RestoreState(state, null);
            if (instructed)
            {
                foreach (RearTrade t in Enum.GetValues(typeof(RearTrade))) g.Enqueue(new SetTradeInstructionCommand(t, true));
                g.Step(1);
            }

            var l = new VeterancyLedger(instructed)
            {
                StartProficiency = s.OverallProficiency,
                StartPressYield = VeterancyEffect(g, s, RearTrade.Armorers, "manual.press.yield"),
                StartWear = VeterancyEffect(g, s, RearTrade.Armorers, "ind.wear"),
            };
            ledgers[g] = l;
            return g;
        }

        private static double VeterancyEffect(GameManager g, RearPersonnelState s, RearTrade trade, string stat)
        {
            var list = g.Context.Modifiers.GetSource(s.Of(trade).Source);
            for (int i = 0; list != null && i < list.Count; i++) if (list[i].Stat == stat) return list[i].Value;
            return 1;
        }

        private static void VeterancyHour(GameManager g, int hour, VeterancyLedger l, int tps, bool tab)
        {
            g.Step(tps * 60);
            RearPersonnelState s = g.Context.Services.Get<RearPersonnelState>();
            l.Hours++;
            l.ProficiencySum += s.OverallProficiency;
            double armorers = s.Of(RearTrade.Armorers).Effective;
            l.ArmorerSum += armorers;
            if (hour <= 24) l.ArmorerFirstHours += armorers;
            if (l.NoGreensAt < 0 && s.HeadsOfGrade(0) == 0) l.NoGreensAt = hour;
            long now = s.Now;
            for (int i = 0; i < s.Staff.Count; i++)
            {
                RearStaffMember m = s.Staff[i];
                if (!m.Injured(now)) continue;
                l.LongestInjury = Math.Max(l.LongestInjury, (int)((m.InjuredUntil - now + 59) / 60));
                if (m.InjuredUntil - now > 72 * 60) l.InjuryFaults++;
            }

            foreach (TradeRoster r in s.Rosters)
            {
                if (r.OnDuty != r.Present - r.Training - r.Injured) l.InjuryFaults++;
            }

            if (!tab || hour % 6 != 0) return;
            ulong hash = g.ComputeStateHash();
            l.Tab.Refresh(g);
            l.Refreshes++;
            if (g.ComputeStateHash() != hash) l.ReadOnlyBreaks++;
        }
    }
}
