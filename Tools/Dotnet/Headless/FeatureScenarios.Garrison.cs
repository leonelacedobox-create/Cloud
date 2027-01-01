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
        private const int GarrisonDays = 6;

        private static readonly string[] PersonnelUpgrades = { "upg.front.replacements", "upg.front.replacements", "upg.front.aidpost", "upg.front.aidpost", "upg.front.barracks" };

        /// <summary>Escuadras que la columna GESTIONADA forma: el parque de HC y una plaza libre de AD.</summary>
        private static readonly (string Sector, string Squad)[] GarrisonForms = { ("sec.central_hospital", "sqd.hmg"), ("sec.airfield", "sqd.at") };

        /// <summary>Seguimiento de la guarnición de una columna.</summary>
        private sealed class GarrisonLedger
        {
            public readonly PerimeterLedger Material = new PerimeterLedger();
            public double MannedSum;
            public int MannedMinutes;
            public double MinManned = 1;
            public string MinMannedAt = string.Empty;
            public int MaxVacancies;
            public int Upgrades;
            public int PriorityChanges;
            public readonly List<FormSquadCommand> Forms = new List<FormSquadCommand>();
            public IEnumerable<Squad> Formed => Forms.Where(c => c.Squad != null).Select(c => c.Squad);
            public int ParkFireMinutes;
            public double MannedAverage => MannedMinutes > 0 ? MannedSum / MannedMinutes : 0;
        }

        /// <summary>
        /// 0.0.42: guarniciones y escuadras en flujo real. Cuatro campañas de seis días con la misma
        /// semilla. BASE: amenaza ×1, sin órdenes y con la cobertura automática de la Jefatura de
        /// Personal (mide el desgaste de referencia). Con amenaza ×2: DESATENDIDA suspende la cobertura
        /// automática y no da órdenes; GESTIONADA compra con material del Alto Mando las mejoras de
        /// personal (reemplazos, puesto de socorro y acuartelamiento), forma una pieza de ametralladora
        /// pesada para el parque sin guarnecer de HC y un equipo anticarro para AD, y da prioridad de
        /// reemplazos cada noche al sector con más plazas vacantes. La gemela sigue a la gestionada y se
        /// guarda y carga con heridos en el puesto de socorro y reemplazos en camino. Compara efectivos en
        /// posición, plazas vacantes y fuego del parque; comprueba la conservación de los efectivos,
        /// contadores, altas, reemplazos del amanecer, panel GUARNICIÓN, gemela y coste por ciclo.
        /// </summary>
        private static void Garrison(Report report, ulong seed)
        {
            GameManager baseline = Program.NoUpkeep(Program.CreateGame(seed));
            GameManager loose = Program.NoUpkeep(Program.CreateGame(seed));
            GameManager managed = Program.NoUpkeep(Program.CreateGame(seed));
            GameManager twin = Program.NoUpkeep(Program.CreateGame(seed));
            var threat = new[] { new StatModifier(StatKeys.CombatThreat, ModifierKind.Multiply, 2.0) };
            foreach (GameManager g in new[] { baseline, loose, managed, twin })
            {
                g.Start();
                if (g != baseline) g.Context.Modifiers.SetSource("scenario.threat", threat);
                g.Step(1);
            }

            var ledgers = new Dictionary<GameManager, GarrisonLedger> { [baseline] = new GarrisonLedger(), [loose] = new GarrisonLedger(), [managed] = new GarrisonLedger(), [twin] = new GarrisonLedger() };
            int tps = managed.Config.TicksPerSecond;
            string muster = string.Empty;
            int musterSquads = 0, musterMen = 0, musterReserve = 0;
            bool reloaded = false, reloadMatches = false;
            int reloadMinute = -1;
            string reloadState = string.Empty;
            var dawnReceived = new List<int>();
            // Partes de formación anotados en la partida (0.0.91): el diario circular puede haberlos desplazado al cierre.
            var formationParts = new Dictionary<string, string>(StringComparer.Ordinal);
            string[] formationFragments = { "FORMADA E INSTRUIDA EN BASE CENTRAL", "EN POSICIÓN EN PARQUE DEL PABELLÓN ESTE" };

            for (int minute = 1; minute <= GarrisonDays * 1440; minute++)
            {
                GarrisonActionsOf(baseline, minute, 0, ledgers[baseline]);
                GarrisonActionsOf(loose, minute, 1, ledgers[loose]);
                GarrisonActionsOf(managed, minute, 2, ledgers[managed]);
                GarrisonActionsOf(twin, minute, 2, ledgers[twin]);
                int receivedBefore = managed.Context.Services.Get<GarrisonState>().TotalReceived;
                foreach (GameManager g in new[] { baseline, loose, managed, twin }) g.Step(tps);
                int receivedNow = managed.Context.Services.Get<GarrisonState>().TotalReceived;
                if (receivedNow > receivedBefore) dawnReceived.Add(receivedNow - receivedBefore);
                if (minute % 60 == 0)
                {
                    foreach (string fragment in formationFragments)
                    {
                        if (formationParts.ContainsKey(fragment)) continue;
                        string found = managed.Log.FindLatestContaining(fragment).Message;
                        if (found != null) formationParts[fragment] = found;
                    }
                }

                foreach (GameManager g in new[] { baseline, loose, managed })
                {
                    PerimeterState p = g.Context.Services.Get<PerimeterState>();
                    if (!p.Active) continue;
                    GarrisonLedger l = ledgers[g];
                    int manned = 0, establishment = 0, vacancies = 0;
                    for (int i = 0; i < p.Sectors.Count; i++)
                    {
                        manned += p.Sectors[i].Manned;
                        establishment += p.Sectors[i].Establishment;
                        vacancies += GarrisonState.Vacancies(p.Sectors[i]);
                    }

                    double ratio = establishment > 0 ? manned / (double)establishment : 0;
                    l.MannedSum += ratio;
                    l.MannedMinutes++;
                    if (ratio < l.MinManned)
                    {
                        l.MinManned = ratio;
                        l.MinMannedAt = "MIN " + minute;
                    }

                    l.MaxVacancies = Math.Max(l.MaxVacancies, vacancies);
                    FrontApproach park = p.Find("sec.central_hospital").Approaches.First(a => a.Definition.Id == "app.hc.park");
                    if (park.Fire > 0) l.ParkFireMinutes++;
                }

                if (minute == 2)
                {
                    LogEntryText(managed, "ESTADILLO DE LA GUARNICIÓN DEL PERÍMETRO", out muster);
                    GarrisonState gs = managed.Context.Services.Get<GarrisonState>();
                    musterSquads = gs.Squads.Count;
                    musterMen = gs.FitCount;
                    musterReserve = gs.ReserveCount;
                }

                if (!reloaded && minute >= 3 * 1440 + 300)
                {
                    GarrisonState tg = twin.Context.Services.Get<GarrisonState>();
                    if ((tg.InTransitCount > 0 && tg.WoundedCount > 0) || minute >= (GarrisonDays - 1) * 1440)
                    {
                        reloaded = true;
                        reloadMinute = minute;
                        reloadState = tg.WoundedCount + " EN EL PUESTO DE SOCORRO · " + tg.InTransitCount + " EN CAMINO · RESERVA " + tg.ReserveCount + " · "
                            + tg.TotalKilled + " MUERTOS · " + tg.Squads.Count + " ESCUADRAS";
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
                        bool sameState = restored != null && restored.WoundedCount == tg.WoundedCount && restored.InTransitCount == tg.InTransitCount
                            && restored.ReserveCount == tg.ReserveCount && restored.Squads.Count == tg.Squads.Count && restored.TotalKilled == tg.TotalKilled;
                        reloadMatches = loaded && sameHash && sameState;
                        if (!reloadMatches) reloadState += " · CARGA " + load.Status + " " + string.Join(" | ", load.Warnings) + (sameHash ? string.Empty : " · HUELLA DISTINTA") + (sameState ? string.Empty : " · ESTADO DISTINTO");
                        GarrisonLedger twinLedger = ledgers[twin];
                        twin.Dispose();
                        twin = load.Game;
                        ledgers[twin] = twinLedger;
                    }
                }
            }

            GarrisonState gb = baseline.Context.Services.Get<GarrisonState>();
            GarrisonState gl = loose.Context.Services.Get<GarrisonState>();
            GarrisonState gm = managed.Context.Services.Get<GarrisonState>();
            PerimeterState pb = baseline.Context.Services.Get<PerimeterState>();
            PerimeterState pl = loose.Context.Services.Get<PerimeterState>();
            PerimeterState pm = managed.Context.Services.Get<PerimeterState>();
            GarrisonLedger lb = ledgers[baseline], ll = ledgers[loose], lm = ledgers[managed];
            GameCatalog catalog = managed.Context.Services.Get<GameCatalog>();
            int initialMen = catalog.Perimeters.Sum(p => p.Garrison.Sum(x => x.Squad.Men));

            Line("ESTADILLO EN EL MIN 1: " + muster);
            foreach (var row in new[] { ("BASE ×1", baseline, gb, pb, lb), ("DESATENDIDA ×2", loose, gl, pl, ll), ("GESTIONADA ×2", managed, gm, pm, lm) })
            {
                GarrisonState g = row.Item3;
                PerimeterState p = row.Item4;
                int vac = p.Sectors.Sum(s => GarrisonState.Vacancies(s));
                Line(row.Item1 + ": " + p.TotalContacts + " CONTACTOS · BAJAS " + g.TotalKilled + " MUERTOS, " + g.TotalEvacuated + " EVACUADOS, " + g.TotalWounded + " HERIDOS LEVES ("
                    + F(Math.Round((g.TotalKilled + g.TotalEvacuated + g.TotalWounded) / (double)GarrisonDays, 1)) + "/DÍA) · " + g.TotalRecovered + " ALTAS · "
                    + g.TotalReceived + " REEMPLAZOS RECIBIDOS, " + g.TotalTurnedAway + " DESVIADOS · " + g.TotalDispatched + " ENVIADOS AL FRENTE · RESERVA " + g.ReserveCount + " · "
                    + vac + " PLAZAS VACANTES AL CIERRE (MÁX " + row.Item5.MaxVacancies + ") · EN POSICIÓN " + PerimeterState.Percent(row.Item5.MannedAverage) + " DE MEDIA, MÍNIMO "
                    + PerimeterState.Percent(row.Item5.MinManned) + " EN " + row.Item5.MinMannedAt + " · SOLIDEZ MÍNIMA " + PerimeterState.Percent(p.Weakest.Solidity) + " EN " + p.Weakest.Callsign);
                Line("   " + string.Join(" · ", p.Sectors.Select(s => s.Callsign + " " + s.Manned + "/" + s.Establishment + " " + PerimeterState.Percent(s.Solidity))));
            }

            Line("GESTIONADA: " + lm.Upgrades + " MEJORAS · " + lm.Formed.Count() + " ESCUADRAS FORMADAS (" + string.Join(", ", lm.Formed.Select(q => q.Callsign + " " + q.Status)) + ") · "
                + lm.PriorityChanges + " CAMBIOS DE PRIORIDAD · MATERIAL " + string.Join(" · ", lm.Material.Delivered.Select(kv => kv.Key + " " + F(Math.Round(kv.Value))))
                + " · REEMPLAZOS DIARIOS " + gm.DailyReplacements + " · TOPE " + gm.ReserveCap + " · ALTA EN " + GarrisonState.Minutes(gm.RecoveryMinutes));
            Line("REEMPLAZOS RECIBIDOS AL AMANECER EN LA GESTIONADA: " + string.Join(", ", dawnReceived));
            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + ": " + reloadState);
            Line(pm.LastSitrep);
            foreach (string fragment in new[] { "FORMADA E INSTRUIDA", "EN POSICIÓN EN PARQUE", "REEMPLAZOS EN MARCHA", "INCORPORADOS A ", "ALTA EN EL PUESTO DE SOCORRO", "DEL ALTO MANDO A BASE CENTRAL", "PRIORIDAD DE REEMPLAZOS", " MUERTO", "PIERDE SU FUEGO", "FUEGO DISCONTINUO" })
            {
                string noted = formationParts.Where(kv => kv.Key.StartsWith(fragment, StringComparison.Ordinal)).Select(kv => kv.Value).FirstOrDefault();
                string msg = managed.Log.FindLatestContaining(fragment).Message ?? noted ?? loose.Log.FindLatestContaining(fragment).Message;
                Line(msg ?? "SIN MENSAJE: " + fragment);
            }

            var model = new PerimeterModel();
            model.Select("sec.central_hospital");
            model.Refresh(managed);
            GarrisonPanel panel = model.Garrison;
            Line(panel.ReserveText);
            Line(panel.TotalsText);
            Line(panel.SectorText + " · " + panel.PriorityText + " · " + panel.AutoText);
            foreach (GarrisonSquadRow r in panel.Squads) Line("   " + r.Title + " · " + r.WeaponText + " · " + r.PostText + " · " + r.StatusText + " · " + r.StrengthText + " · " + r.CrewText);
            foreach (PerimeterApproachRow a in model.Approaches) Line("   " + a.Title + ": " + a.GarrisonText + " · " + a.ValuesText);

            bool Conserved(GameManager g)
            {
                GarrisonState s = g.Context.Services.Get<GarrisonState>();
                return s.Soldiers.Count == initialMen + GarrisonState.InitialReserve + s.TotalReceived - s.TotalKilled - s.TotalEvacuated
                    && s.Soldiers.Count == s.ReserveCount + s.FitCount + s.InTransitCount + s.WoundedCount;
            }

            bool Counters(GameManager g)
            {
                GarrisonState s = g.Context.Services.Get<GarrisonState>();
                return g.Context.Counters.Get(CombatCounters.Killed) == s.TotalKilled && g.Context.Counters.Get(CombatCounters.Wounded) == s.TotalWounded
                    && g.Context.Counters.Get(CombatCounters.Evacuated) == s.TotalEvacuated && g.Context.Counters.Get(CombatCounters.Replacements) == s.TotalReceived
                    && g.Context.Counters.Get(CombatCounters.Dispatched) == s.TotalDispatched && g.Context.Counters.Get(CombatCounters.SquadsFormed) == s.TotalFormed
                    && s.Squads.Sum(q => q.Killed) <= s.TotalKilled;
            }

            bool Manning(GarrisonState s)
            {
                foreach (Squad q in s.Squads)
                {
                    if (q.Present + q.Absent + q.Inbound != q.Definition.Men) return false;
                    if (q.Status == SquadStatus.Posted && q.Manning > 1 + 1e-12) return false;
                    if (q.Status != SquadStatus.Posted && q.Effective != 0) return false;
                    if (Math.Abs(q.Effective - q.Definition.Firepower * q.Manning * q.VeteranFactor * q.FatigueFire * q.MoraleFire) > 1e-12) return false;
                }

                return true;
            }

            report.Check("GUARNICIÓN: estadillo en el enlace con 26 escuadras, " + initialMen + " hombres en posición y reserva de 12; todos los sectores con un acceso guarnecido",
                musterSquads == 26 && musterMen == initialMen && musterReserve == GarrisonState.InitialReserve && muster.Contains("26 ESCUADRAS")
                && pm.Sectors.All(s => s.Squads.Any(q => q.Post != null)));
            report.Check("BAJAS: muertos, evacuados y heridos en flujo real en las cuatro columnas; efectivos conservados (iniciales + recibidos − muertos − evacuados) y contadores coherentes",
                gb.TotalKilled > 0 && gl.TotalKilled > 0 && gm.TotalKilled > 0 && gl.TotalWounded > 0 && gm.TotalEvacuated > 0
                && Conserved(baseline) && Conserved(loose) && Conserved(managed) && Conserved(twin) && Counters(baseline) && Counters(loose) && Counters(managed));
            report.Check("PLANTILLAS: eficacia de cada escuadra coherente con los hombres en posición, tirador, cargador y jefe; ninguna escuadra fuera de posición aporta fuego",
                Manning(gb) && Manning(gl) && Manning(gm));
            report.Check("AMENAZA: con amenaza ×2 hay más bajas que con ×1 y el desgaste de referencia queda en un margen sostenible (≤ 12 bajas al día con ×1)",
                gl.TotalKilled + gl.TotalEvacuated + gl.TotalWounded > gb.TotalKilled + gb.TotalEvacuated + gb.TotalWounded
                && (gb.TotalKilled + gb.TotalEvacuated + gb.TotalWounded) / (double)GarrisonDays <= 12);
            report.Check("HERIDOS: los leves reciben el alta en el puesto de socorro y vuelven a su escuadra o a la reserva",
                gb.TotalRecovered > 0 && gm.TotalRecovered > 0 && managed.Log.FindLatestContaining("ALTA EN EL PUESTO DE SOCORRO").IsValid);
            report.Check("REEMPLAZOS: llegada diaria del Alto Mando a las 0600 hasta el tope de la reserva, " + GarrisonDays + " entregas en la gestionada y cobertura automática por criticidad",
                dawnReceived.Count == GarrisonDays && gm.TotalReceived > 0 && gb.TotalDispatched > 0 && gl.TotalDispatched == 0
                && managed.Log.FindLatestContaining("REEMPLAZOS EN MARCHA").IsValid && managed.Log.FindLatestContaining("INCORPORADOS A ").IsValid);
            report.Check("DESATENDIDA: sin cobertura automática las plazas vacantes se acumulan y la guarnición en posición cae por debajo de la gestionada",
                ll.MaxVacancies > lm.MaxVacancies && pl.Sectors.Sum(s => GarrisonState.Vacancies(s)) > pm.Sectors.Sum(s => GarrisonState.Vacancies(s))
                && ll.MannedAverage < lm.MannedAverage && ll.MinManned < lm.MinManned);
            report.Check("GESTIONADA: cinco mejoras de personal compradas, reemplazos diarios 8, tope 60 y alta acelerada ×1.6 (más la del hospital sostenido); prioridad nocturna de reemplazos",
                lm.Upgrades == PersonnelUpgrades.Length && gm.DailyReplacements == 8 && gm.ReserveCap == 60 && Math.Abs(gm.RecoveryMinutes - 72 * 60 / (1.6 + HeldPercent(managed, StatKeys.CasualtyRecovery))) < 1e-6
                && lm.PriorityChanges >= 2 * (GarrisonDays - 1) && Math.Abs(gm.CasualtyFactor - 0.8) < 1e-12);
            report.Check("FORMACIÓN: pieza de ametralladora pesada para el parque de HC y equipo anticarro para AD formados, en marcha y en posición; el parque gana fuego",
                lm.Formed.Count() == GarrisonForms.Length && lm.Formed.All(q => q.Status == SquadStatus.Posted) && gm.TotalFormed == GarrisonForms.Length
                && lm.ParkFireMinutes > (GarrisonDays - 1) * 1440 && ll.ParkFireMinutes == 0
                && formationFragments.All(formationParts.ContainsKey));
            report.Check("PANEL GUARNICIÓN: reserva, totales, escuadras del sector seleccionado con plantilla y escuadras tipo para formar",
                panel.Visible && panel.Squads.Count == pm.Find("sec.central_hospital").Squads.Count && panel.Forms.Count == catalog.Squads.Count
                && panel.ReserveText.StartsWith("RESERVA DE REEMPLAZOS", StringComparison.Ordinal) && panel.Squads.All(r => r.SlotNames.Count == r.SlotStates.Count && r.SlotNames.Count > 0)
                && !model.Approaches.Any(a => a.Unmanned));
            report.Check("PARTE DE SITUACIÓN: incluye la guarnición en posición, plazas sin cubrir, puesto de socorro, reserva y bajas desde el enlace",
                pm.LastSitrep.Contains(". GUARNICIÓN: ") && pm.LastSitrep.Contains("EN EL PUESTO DE SOCORRO") && pm.LastSitrep.Contains("BAJAS DESDE EL ENLACE"));
            report.Check("GUARNICIÓN: gemela guardada con heridos en el puesto de socorro y reemplazos en camino, idéntica hasta el final",
                reloadMatches && managed.ComputeStateHash() == twin.ComputeStateHash());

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
            Line("COSTE CON LA GUARNICIÓN GESTIONADA Y AMENAZA ×2: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · "
                + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " B/CICLO · REFRESCO COMPLETO DE LA PESTAÑA " + msRefresh.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
            report.Check("GUARNICIÓN: coste estable (< 40 µs y < 64 B por ciclo; refresco completo de la pestaña con guarnición < 10 ms)", usPerTick < 40 && bytesPerTick < 64 && msRefresh < 10);
            baseline.Dispose();
            loose.Dispose();
            managed.Dispose();
            twin.Dispose();
        }

        private static void LogEntryText(GameManager g, string fragment, out string text) => text = g.Log.FindLatestContaining(fragment).Message ?? string.Empty;

        /// <summary>
        /// Minuto 1: centro de rutas y enlace con los sectores. Modo 1 (desatendida): suspende la
        /// cobertura automática en el minuto 3. Modo 2 (gestionada): del minuto 3 en adelante recibe el
        /// material de una mejora de personal por minuto y la compra; después recibe el material de cada
        /// escuadra y la forma. Cada día a las 2000 da prioridad de reemplazos al sector con más plazas
        /// vacantes (o al más débil) y a las 0600 la retira.
        /// </summary>
        private static void GarrisonActionsOf(GameManager g, int minute, int mode, GarrisonLedger ledger)
        {
            PerimeterState perimeter = g.Context.Services.Get<PerimeterState>();
            if (minute == 1)
            {
                UnlockState unlocks = g.Context.Services.Get<UnlockState>();
                unlocks.GrantSilently(RouteNetworkState.Unlock);
                unlocks.GrantSilently(PerimeterState.Unlock);
                return;
            }

            if (!perimeter.Active || mode == 0) return;
            if (mode == 1)
            {
                if (minute == 3) g.Enqueue(new SetAutoReplaceCommand(false));
                return;
            }

            EconomyState eco = g.Context.Services.Get<EconomyState>();
            GameCatalog catalog = g.Context.Services.Get<GameCatalog>();
            int step = minute - 3;
            if (step >= 0 && step < PersonnelUpgrades.Length)
            {
                UpgradeState upgrades = g.Context.Services.Get<UpgradeState>();
                ItemBundle cost = upgrades.Evaluate(PersonnelUpgrades[step], eco.Base).Cost;
                Deliver(eco, ledger.Material, cost);
                g.Enqueue(new PurchaseUpgradeCommand(PersonnelUpgrades[step]));
                ledger.Upgrades++;
                return;
            }

            int form = step - PersonnelUpgrades.Length;
            if (form >= 0 && form < GarrisonForms.Length)
            {
                SquadDefinition squad = catalog.Squads.Require(GarrisonForms[form].Squad);
                Deliver(eco, ledger.Material, squad.FormCost);
                var cmd = new FormSquadCommand(GarrisonForms[form].Sector, squad.Id);
                g.Enqueue(cmd);
                ledger.Forms.Add(cmd);
                return;
            }

            CampaignTime now = g.CurrentTime;
            if (now.Minute != 0) return;
            GarrisonState garrison = g.Context.Services.Get<GarrisonState>();
            if (now.Hour == 20)
            {
                FrontSector target = perimeter.Weakest;
                int most = 0;
                for (int i = 0; i < perimeter.Sectors.Count; i++)
                {
                    int v = GarrisonState.Vacancies(perimeter.Sectors[i]);
                    if (v > most)
                    {
                        most = v;
                        target = perimeter.Sectors[i];
                    }
                }

                g.Enqueue(new SetReplacementPriorityCommand(target.Sector.Id));
                ledger.PriorityChanges++;
            }
            else if (now.Hour == 6 && garrison.Priority != null)
            {
                g.Enqueue(new SetReplacementPriorityCommand(string.Empty));
                ledger.PriorityChanges++;
            }
        }
    }
}
