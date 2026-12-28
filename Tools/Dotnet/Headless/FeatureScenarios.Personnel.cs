using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Combat;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.Progression.Upgrades;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int PersonnelDays = 6;

        private static readonly string[] TrainingUpgrades = { "upg.front.training", "upg.front.training", "upg.front.ncos", "upg.front.ncos" };

        /// <summary>Seguimiento de la filiación de una columna.</summary>
        private sealed class PersonnelLedger
        {
            public readonly PerimeterLedger Material = new PerimeterLedger();
            public int Upgrades;
            public int ActingMinutes;
            public int LeaderlessMinutes;
            public double FactorSum;
            public int FactorMinutes;
            public readonly List<string> Dailies = new List<string>();
            public readonly List<string> Boards = new List<string>();
            public readonly List<int> BoardHours = new List<int>();
            public readonly List<int> BatchNcos = new List<int>();
            public readonly List<double> BatchExperience = new List<double>();
            public double FactorAverage => FactorMinutes > 0 ? FactorSum / FactorMinutes : 0;
        }

        /// <summary>
        /// 0.0.43: nombres individuales, empleos y experiencia en flujo real. Tres campañas de seis días
        /// con la misma semilla y amenaza ×2, con la cobertura automática de la Jefatura de Personal.
        /// BRUTA no da órdenes; INSTRUIDA compra con material del Alto Mando dos niveles del campo de tiro
        /// de instrucción y dos del curso de cabos en la primera hora. La gemela sigue a la instruida y se
        /// guarda y carga a mitad de campaña. Comprueba la filiación de cada hombre, la experiencia por
        /// contacto y jornada, la veteranía en la eficacia, la sucesión en el mando y el mando accidental,
        /// la junta de ascensos de las 1800, la relación de bajas de las 0600 con los muertos por su
        /// nombre, los reemplazos con cabos e instrucción, el panel GUARNICIÓN, la gemela y el coste.
        /// </summary>
        private static void Personnel(Report report, ulong seed)
        {
            GameManager raw = Program.NoUpkeep(Program.CreateGame(seed));
            GameManager trained = Program.NoUpkeep(Program.CreateGame(seed));
            GameManager twin = Program.NoUpkeep(Program.CreateGame(seed));
            var threat = new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, 2.0) };
            foreach (GameManager g in new[] { raw, trained, twin })
            {
                g.Start();
                g.Context.Modifiers.SetSource("scenario.threat", threat);
                g.Step(1);
            }

            var ledgers = new Dictionary<GameManager, PersonnelLedger> { [raw] = new PersonnelLedger(), [trained] = new PersonnelLedger(), [twin] = new PersonnelLedger() };
            int tps = trained.Config.TicksPerSecond;
            GarrisonState g0 = trained.Context.Services.Get<GarrisonState>();
            GameCatalog catalog = trained.Context.Services.Get<GameCatalog>();
            int musterMen = 0, musterNcos = 0, musterVeterans = 0, musterNovices = 0, musterNamed = 0, musterUnique = 0, musterOverRank = 0;
            double musterExperience = 0;
            bool reloaded = false, reloadMatches = false;
            int reloadMinute = -1;
            string reloadState = string.Empty;
            string firstKill = string.Empty;
            CasualtyRecord firstDead = null;

            for (int minute = 1; minute <= PersonnelDays * 1440; minute++)
            {
                PersonnelActionsOf(raw, minute, false, ledgers[raw]);
                PersonnelActionsOf(trained, minute, true, ledgers[trained]);
                PersonnelActionsOf(twin, minute, true, ledgers[twin]);
                int[] serialBefore = { raw.Context.Services.Get<GarrisonState>().NextSerial, trained.Context.Services.Get<GarrisonState>().NextSerial };
                foreach (GameManager g in new[] { raw, trained, twin }) g.Step(tps);

                int col = 0;
                foreach (GameManager g in new[] { raw, trained })
                {
                    GarrisonState gs = g.Context.Services.Get<GarrisonState>();
                    PersonnelLedger l = ledgers[g];
                    if (gs.NextSerial > serialBefore[col] && g.CurrentTime.Hour == GarrisonState.ReplacementHour)
                    {
                        int ncos = 0;
                        double exp = 0, n = 0;
                        foreach (Soldier m in gs.Soldiers)
                        {
                            if (m.Serial < serialBefore[col]) continue;
                            if (m.Rank.Command) ncos++;
                            else
                            {
                                exp += m.Experience;
                                n++;
                            }
                        }

                        l.BatchNcos.Add(ncos);
                        l.BatchExperience.Add(n > 0 ? exp / n : 0);
                    }

                    col++;
                    CampaignTime t = g.CurrentTime;
                    if (t.Hour == GarrisonState.ReplacementHour && t.Minute == 0)
                    {
                        string daily = g.Log.FindLatestContaining("RELACIÓN DE BAJAS DE LAS ÚLTIMAS 24 H").Message ?? string.Empty;
                        if (daily.Length > 0 && (l.Dailies.Count == 0 || l.Dailies[l.Dailies.Count - 1] != daily)) l.Dailies.Add(daily);
                    }

                    if (t.Minute == 0)
                    {
                        string board = g.Log.FindLatestContaining("ASCENSOS EN CAMPAÑA (").Message ?? string.Empty;
                        if (board.Length > 0 && (l.Boards.Count == 0 || l.Boards[l.Boards.Count - 1] != board))
                        {
                            l.Boards.Add(board);
                            l.BoardHours.Add(t.Hour);
                        }
                    }

                    for (int i = 0; i < gs.Squads.Count; i++)
                    {
                        Squad q = gs.Squads[i];
                        if (q.Status != SquadStatus.Posted || q.Definition.CountOf(CrewRole.Leader) == 0) continue;
                        if (q.Commander == null) l.LeaderlessMinutes++;
                        else if (q.ActingCommand) l.ActingMinutes++;
                        l.FactorSum += q.VeteranFactor;
                        l.FactorMinutes++;
                    }
                }

                if (minute == 2)
                {
                    musterMen = g0.Soldiers.Count;
                    musterNcos = g0.Soldiers.Count(m => m.Rank.Command);
                    musterVeterans = g0.Soldiers.Count(m => m.Veterancy == Veterancy.Veteran);
                    musterNovices = g0.Soldiers.Count(m => m.Veterancy == Veterancy.Novice);
                    musterNamed = g0.Soldiers.Count(m => m.Name.StartsWith(m.Rank.Short + " " + m.Surname + " " + m.Surname2 + ", ", StringComparison.Ordinal));
                    musterUnique = g0.Soldiers.Select(m => m.FullName).Distinct().Count();
                    musterExperience = g0.Squads.SelectMany(q => Enumerable.Range(0, q.Definition.Men).Select(q.MemberAt)).Where(m => m != null).Average(m => m.Experience);
                    foreach (Squad q in g0.Squads)
                    {
                        for (int k = 0; k < q.Definition.Men; k++)
                        {
                            Soldier m = q.MemberAt(k);
                            if (m != null && m.Rank.Grade > q.Definition.Slots[k].Rank.Grade) musterOverRank++;
                        }
                    }
                }

                GarrisonState gr = raw.Context.Services.Get<GarrisonState>();
                if (firstDead == null && gr.TotalKilled > 0)
                {
                    firstDead = gr.Register.First(r => r.Kind == CasualtyKind.Killed);
                    firstKill = raw.Log.FindLatestContaining(firstDead.Name + " (").Message ?? string.Empty;
                }

                if (!reloaded && minute >= 3 * 1440 + 420)
                {
                    reloaded = true;
                    reloadMinute = minute;
                    GarrisonState tg = twin.Context.Services.Get<GarrisonState>();
                    reloadState = tg.Soldiers.Count + " HOMBRES · " + tg.Register.Count + " ASIENTOS · " + tg.TotalPromoted + " ASCENSOS · " + tg.TotalSuccessions + " RELEVOS";
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg =>
                    {
                        GameManager fresh = Program.NoUpkeep(Program.CreateGameUnstarted(cfg));
                        fresh.Context.Modifiers.SetSource("scenario.threat", threat);
                        return fresh;
                    }, twin.Config);
                    GarrisonState restored = load.Game != null ? load.Game.Context.Services.Get<GarrisonState>() : null;
                    bool loaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0;
                    bool sameHash = loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    bool sameRoll = restored != null && restored.Soldiers.Select(m => m.Name + m.Experience + m.Engagements).SequenceEqual(tg.Soldiers.Select(m => m.Name + m.Experience + m.Engagements))
                        && restored.Register.Count == tg.Register.Count && restored.TotalPromoted == tg.TotalPromoted && restored.TotalSuccessions == tg.TotalSuccessions;
                    reloadMatches = loaded && sameHash && sameRoll;
                    if (!reloadMatches) reloadState += " · CARGA " + load.Status + " " + string.Join(" | ", load.Warnings) + (sameHash ? string.Empty : " · HUELLA DISTINTA") + (sameRoll ? string.Empty : " · FILIACIÓN DISTINTA");
                    PersonnelLedger twinLedger = ledgers[twin];
                    twin.Dispose();
                    twin = load.Game;
                    ledgers[twin] = twinLedger;
                }
            }

            GarrisonState gRaw = raw.Context.Services.Get<GarrisonState>();
            GarrisonState gTr = trained.Context.Services.Get<GarrisonState>();
            PersonnelLedger lr = ledgers[raw], lt = ledgers[trained];

            Line("FILIACIÓN EN EL ENLACE: " + musterMen + " HOMBRES, " + musterNcos + " CABOS Y SUBOFICIALES · " + musterVeterans + " VETERANOS, " + musterNovices + " NOVATOS · "
                + "EXPERIENCIA MEDIA EN POSICIÓN " + F(Math.Round(musterExperience, 1)) + " · " + musterUnique + " FILIACIONES DISTINTAS");
            foreach (var row in new[] { ("BRUTA ×2", raw, gRaw, lr), ("INSTRUIDA ×2", trained, gTr, lt) })
            {
                GarrisonState g = row.Item3;
                PersonnelLedger l = row.Item4;
                Soldier[] posted = g.Squads.SelectMany(q => Enumerable.Range(0, q.Definition.Men).Select(q.MemberAt)).Where(m => m != null).ToArray();
                Line(row.Item1 + ": " + g.TotalKilled + " MUERTOS, " + g.TotalEvacuated + " EVACUADOS, " + g.TotalWounded + " HERIDOS LEVES · " + g.Register.Count + " ASIENTOS · "
                    + g.TotalPromoted + " ASCENSOS EN " + l.Boards.Count + " JUNTAS · " + g.TotalSuccessions + " RELEVOS EN EL MANDO · " + l.ActingMinutes + " MIN DE MANDO ACCIDENTAL, "
                    + l.LeaderlessMinutes + " SIN MANDO (ESCUADRA-MIN) · EXPERIENCIA MEDIA EN POSICIÓN " + F(Math.Round(posted.Average(m => m.Experience), 1)) + " · "
                    + posted.Count(m => m.Veterancy == Veterancy.Veteran) + " VETERANOS, " + posted.Count(m => m.Veterancy == Veterancy.Seasoned) + " FOGUEADOS, "
                    + posted.Count(m => m.Veterancy == Veterancy.Novice) + " NOVATOS · RENDIMIENTO MEDIO ×" + l.FactorAverage.ToString("0.000", CultureInfo.InvariantCulture));
                Line("   REMESAS: CABOS " + string.Join(", ", l.BatchNcos) + " · EXPERIENCIA DE LOS SOLDADOS " + string.Join(", ", l.BatchExperience.Select(x => F(Math.Round(x, 1))))
                    + " · RESERVA " + g.ReserveCount + ", DE ELLOS CABOS " + g.Soldiers.Count(m => m.Status == SoldierStatus.Reserve && m.Rank.Command));
            }

            Line("PRIMER MUERTO: " + (firstDead != null ? firstDead.When + " " + firstDead.Name + ", " + firstDead.Role + " DE " + firstDead.Squad + ", " + firstDead.Place : "NINGUNO"));
            Line(firstKill);
            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + ": " + reloadState);
            foreach (string s in lt.Dailies.Skip(Math.Max(0, lt.Dailies.Count - 2))) Line(s.Length > 400 ? s.Substring(0, 400) + "…" : s);
            foreach (string s in lt.Boards.Skip(Math.Max(0, lt.Boards.Count - 1))) Line(s.Length > 400 ? s.Substring(0, 400) + "…" : s);
            Line("DIAGNÓSTICO: FILIACIÓN " + Roll(gRaw) + "/" + Roll(gTr) + " · COMBATES MÁX " + gRaw.Soldiers.Max(m => m.Engagements) + " · EMPLEO SOBRE LA PLAZA EN EL ENLACE " + musterOverRank
                + " · REGISTRO " + Register(gRaw) + "/" + Register(gTr));
            foreach (string fragment in new[] { "ASUME EL MANDO DE LA ESCUADRA", "ASUME EL MANDO ACCIDENTAL", "SIN MANDO: ", "DEL ALTO MANDO A BASE CENTRAL", "ESTADILLO DE LA GUARNICIÓN", "INCORPORADOS A " })
            {
                string msg = trained.Log.FindLatestContaining(fragment).Message ?? raw.Log.FindLatestContaining(fragment).Message;
                Line(msg ?? "SIN MENSAJE: " + fragment);
            }

            var model = new PerimeterModel();
            model.Select("sec.north_bridge");
            model.Refresh(trained);
            GarrisonPanel panel = model.Garrison;
            Line(panel.ReserveMenText);
            Line(panel.RegisterText);
            foreach (GarrisonSquadRow r in panel.Squads.Take(3)) Line("   " + r.Title + " · " + r.CommandText + " · " + r.VeterancyText + " · " + string.Join(" / ", r.SlotMen));
            if (panel.Squads.Count > 0 && panel.Squads[0].SlotHints.Count > 0) Line("   " + panel.Squads[0].SlotHints[0]);
            foreach (CasualtyRow r in panel.Register.Take(4)) Line("   " + r.Text);

            bool Roll(GarrisonState s)
            {
                foreach (Squad q in s.Squads)
                {
                    for (int k = 0; k < q.Definition.Men; k++)
                    {
                        Soldier m = q.MemberAt(k);
                        if (m != null && m.Experience + 1e-9 < m.Rank.Experience) return false;
                    }

                    if (Math.Abs(q.Effective - q.Definition.Firepower * q.Manning * q.VeteranFactor * q.FatigueFire * q.MoraleFire) > 1e-12) return false;
                    if (q.Status == SquadStatus.Posted && q.Present > 0 && (q.VeteranFactor < Soldier.Factor(Veterancy.Novice) - 1e-12 || q.VeteranFactor > Soldier.Factor(Veterancy.Veteran) + 1e-12)) return false;
                }

                return s.Soldiers.All(m => m.Name.StartsWith(m.Rank.Short + " ", StringComparison.Ordinal) && m.Veterancy == Soldier.VeterancyOf(m.Experience));
            }

            bool Register(GarrisonState s)
            {
                if (s.Register.Count >= GarrisonState.RegisterCap) return s.Register.Count(r => r.Kind == CasualtyKind.Killed) <= s.TotalKilled;
                return s.Register.Count(r => r.Kind == CasualtyKind.Killed) == s.TotalKilled && s.Register.Count(r => r.Kind == CasualtyKind.Evacuated) == s.TotalEvacuated
                    && s.Register.Count(r => r.Kind == CasualtyKind.Wounded) == s.TotalWounded && s.Register.Count(r => r.Returned) <= s.TotalRecovered
                    && s.Register.All(r => r.Time > 0 && r.Name.Length > 0 && r.Place.Length > 0 && r.Squad.EndsWith("/" + r.Sector, StringComparison.Ordinal));
            }

            report.Check("FILIACIÓN: cada hombre del enlace con nombre, dos apellidos y empleo que no excede el de su plaza; mandos y tiradores fogueados, reserva bisoña",
                musterNamed == musterMen && musterOverRank == 0 && musterUnique >= musterMen - 2 && musterNcos >= 40 && musterVeterans > 40 && musterNovices >= 11);
            report.Check("EXPERIENCIA: la línea gana experiencia por contacto y jornada; la veteranía entra en la eficacia de cada escuadra (novato ×0.9, veterano ×1.1)",
                Roll(gRaw) && Roll(gTr) && gRaw.Squads.SelectMany(q => Enumerable.Range(0, q.Definition.Men).Select(q.MemberAt)).Where(m => m != null).Average(m => m.Experience) > musterExperience
                && gRaw.Soldiers.Max(m => m.Engagements) > 10);
            report.Check("MANDO: al caer o ser evacuado el jefe asume el mando el de más empleo; mando accidental medido en ambas columnas",
                gRaw.TotalSuccessions + gTr.TotalSuccessions > 0 && lr.ActingMinutes > 0 && lt.ActingMinutes > 0
                && (raw.Log.FindLatestContaining("ASUME EL MANDO DE LA ESCUADRA").IsValid || trained.Log.FindLatestContaining("ASUME EL MANDO DE LA ESCUADRA").IsValid)
                && (raw.Log.FindLatestContaining("ASUME EL MANDO ACCIDENTAL").IsValid || trained.Log.FindLatestContaining("ASUME EL MANDO ACCIDENTAL").IsValid)
                && raw.Context.Counters.Get(CombatCounters.Successions) == gRaw.TotalSuccessions && trained.Context.Counters.Get(CombatCounters.Successions) == gTr.TotalSuccessions);
            report.Check("ASCENSOS: junta diaria a las 1800 que asciende un empleo por junta sin pasar del de la plaza; contador coherente",
                gRaw.TotalPromoted > 0 && gTr.TotalPromoted > 0 && lr.BoardHours.All(h => h == GarrisonState.PromotionHour) && lt.BoardHours.All(h => h == GarrisonState.PromotionHour)
                && raw.Context.Counters.Get(CombatCounters.Promotions) == gRaw.TotalPromoted && trained.Context.Counters.Get(CombatCounters.Promotions) == gTr.TotalPromoted);
            report.Check("RELACIÓN DE BAJAS: cada baja asentada con filiación, plaza, escuadra, lugar y hora; relación de las últimas 24 h cada 0600; el parte nombra al caído",
                Register(gRaw) && Register(gTr) && lr.Dailies.Count == PersonnelDays && lt.Dailies.Count == PersonnelDays && firstDead != null
                && firstKill.Contains(firstDead.Name + " (" + firstDead.Role + " DE " + firstDead.Squad + ") MUERTO") && lr.Dailies.Any(d => d.Contains(firstDead.Name)));
            report.Check("REEMPLAZOS: remesa bruta con 1 cabo y soldados sin instrucción; con el campo de tiro (+6) y el curso de cabos (+2) llegan 3 cabos y soldados fogueados",
                lr.BatchNcos.Count == PersonnelDays && lr.BatchNcos.All(n => n == 1) && lr.BatchExperience.All(x => x < Soldier.SeasonedAt)
                && lt.BatchNcos.Count == PersonnelDays && lt.BatchNcos.All(n => n == 3) && lt.BatchExperience.All(x => x >= Soldier.SeasonedAt)
                && Math.Abs(gTr.ReplacementExperience - 6) < 1e-12 && gTr.DailyNcos == 3 && lt.Upgrades == TrainingUpgrades.Length);
            report.Check("INSTRUCCIÓN: la columna instruida sostiene un rendimiento medio por veteranía igual o superior al de la bruta",
                lt.FactorAverage >= lr.FactorAverage);
            report.Check("PANEL GUARNICIÓN: composición de la reserva, mando y veteranía de cada escuadra, nombre en cada plaza y relación de bajas",
                panel.ReserveMenText.StartsWith("EN LA RESERVA: ", StringComparison.Ordinal) && panel.RegisterText.StartsWith("RELACIÓN DE BAJAS: ", StringComparison.Ordinal)
                && panel.Register.Count == Math.Min(GarrisonPanel.RegisterRows, gTr.Register.Count) && panel.Squads.All(r => r.SlotMen.Count == r.SlotNames.Count && r.SlotHints.Count == r.SlotNames.Count)
                && panel.Squads.All(r => r.CommandText.Length > 0 && r.VeterancyText.StartsWith("VETERANÍA: ", StringComparison.Ordinal)));
            report.Check("FILIACIÓN: gemela guardada a mitad de campaña con su relación de bajas, idéntica hasta el final",
                reloadMatches && trained.ComputeStateHash() == twin.ComputeStateHash());

            long measured = tps * 1440L;
            var watchModel = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++)
            {
                var m = new PerimeterModel();
                m.Select("sec.east_containment");
                m.Refresh(twin);
            }

            watchModel.Stop();
            double msRefresh = watchModel.Elapsed.TotalMilliseconds / 20;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            twin.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE CON LA FILIACIÓN Y AMENAZA ×2: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · "
                + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO · REFRESCO COMPLETO DE LA PESTAÑA " + msRefresh.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
            report.Check("FILIACIÓN: coste estable (< 40 µs y < 96 B por ciclo; refresco completo de la pestaña < 10 ms)", usPerTick < 40 && bytesPerTick < 96 && msRefresh < 10);
            raw.Dispose();
            trained.Dispose();
            twin.Dispose();
        }

        /// <summary>
        /// Minuto 1: centro de rutas y enlace con los sectores. Columna instruida: del minuto 3 en
        /// adelante recibe el material de una mejora de instrucción por minuto y la compra.
        /// </summary>
        private static void PersonnelActionsOf(GameManager g, int minute, bool train, PersonnelLedger ledger)
        {
            if (minute == 1)
            {
                UnlockState unlocks = g.Context.Services.Get<UnlockState>();
                unlocks.GrantSilently(RouteNetworkState.Unlock);
                unlocks.GrantSilently(PerimeterState.Unlock);
                return;
            }

            if (!train || !g.Context.Services.Get<PerimeterState>().Active) return;
            int step = minute - 3;
            if (step < 0 || step >= TrainingUpgrades.Length) return;
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            UpgradeState upgrades = g.Context.Services.Get<UpgradeState>();
            ItemBundle cost = upgrades.Evaluate(TrainingUpgrades[step], eco.Base).Cost;
            Deliver(eco, ledger.Material, cost);
            g.Enqueue(new PurchaseUpgradeCommand(TrainingUpgrades[step]));
            ledger.Upgrades++;
        }
    }
}
