using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Combat.Ammunition;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int AmmoDays = 13;
        private const int AmmoCutFrom = 3 * 1440;
        private const int AmmoCutTo = 8 * 1440;
        private const int AmmoRefillMinutes = 360;
        private const string AmmoCutSector = "sec.industrial_zone";

        /// <summary>Seguimiento del municionamiento de una columna.</summary>
        private sealed class AmmoLedger
        {
            public long DryMinutes;
            public long DryMinutesCut;
            public long ScarceMinutes;
            public double DayRounds, NightRounds, HordeRounds;
            public int DayMinutes, NightMinutes, HordeMinutes;
            public double WearBefore, WearCut;
            public int CasualtiesBefore, CasualtiesCut;
            public double MinSolidity = 1;
            public long Last556;
            public string DryAlert = string.Empty;
            public string Recovery = string.Empty;
            public string Depot = string.Empty;
            public bool AllDryInCut;
            public bool Dry762, DryAt, Dry556;
            public string LinkText = string.Empty;
            public string SeedText = string.Empty;
            public bool LinkFull;
        }

        /// <summary>
        /// 0.0.45: munición por arma y ráfaga en flujo real. Tres campañas de trece días con la misma
        /// semilla y amenaza natural, puestos avanzados con su sostenimiento y convoyes simulados que cada
        /// 6 h dejan cada línea a 3 días de su gasto. ABASTECIDA mantiene los convoyes; CORTE deja sin
        /// munición la Zona Industrial (ZI: ametralladora, tres escuadras de fusileros y equipo
        /// contracarro) del día 4 al 10 y luego la repone; la gemela sigue a CORTE y se guarda y carga con
        /// ZI sin munición. Comprueba el enlace y la entrega del Alto Mando, el modelo de crédito de las
        /// asignaciones, las líneas de combate al gasto medido, el fuego de posición de noche, el pico de
        /// gasto en las noches de horda, la ametralladora al 20 % y el contracarro sin cohetes, el mayor
        /// desgaste y las bajas de ZI sin munición, la reposición y su parte, el consumo desatendido, el
        /// panel MUNICIÓN DEL SECTOR, la gemela y el coste.
        /// </summary>
        private static void Ammunition(Report report, ulong seed)
        {
            GameManager supplied = Program.CreateGame(seed);
            GameManager cut = Program.CreateGame(seed);
            GameManager twin = Program.CreateGame(seed);
            foreach (GameManager g in new[] { supplied, cut, twin })
            {
                g.Start();
                g.Step(1);
            }

            var ledgers = new Dictionary<GameManager, AmmoLedger> { [supplied] = new AmmoLedger(), [cut] = new AmmoLedger(), [twin] = new AmmoLedger() };
            int tps = cut.Config.TicksPerSecond;
            GameCatalog catalog = cut.Context.Services.Get<GameCatalog>();
            SectorDefinition zi = catalog.Sectors.Require(AmmoCutSector);
            bool reloaded = false, reloadMatches = false;
            int reloadMinute = -1;
            string reloadState = string.Empty;
            string[] panelText = null;
            bool panelSound = false;
            var creditRows = new List<string>();
            bool creditSound = true, combatLinesSound = true;
            for (int minute = 1; minute <= AmmoDays * 1440; minute++)
            {
                AmmoActionsOf(supplied, minute, false);
                AmmoActionsOf(cut, minute, true);
                AmmoActionsOf(twin, minute, true);
                foreach (GameManager g in new[] { supplied, cut, twin }) g.Step(tps);
                foreach (GameManager g in new[] { supplied, cut }) ObserveAmmo(g, zi, minute, ledgers[g]);

                // Modelo de crédito, medido sobre el quinto día de la columna abastecida.
                if (minute == 5 * 1440) creditSnapshot = Snapshot(supplied);
                if (minute == 6 * 1440) creditSound = Credit(supplied, creditSnapshot, creditRows, out combatLinesSound);

                // Gemela y panel con ZI sin munición: seis horas antes de levantar el corte (0.0.46: el corte acaba antes de que caiga el sector).
                if (!reloaded && minute == AmmoCutTo - 360)
                {
                    reloaded = true;
                    reloadMinute = minute;
                    FrontSector zt = twin.Context.Services.Get<PerimeterState>().Find(AmmoCutSector);
                    reloadState = "ZI: " + string.Join(", ", zt.Squads.Select(q => q.Callsign + " " + q.Rounds + "/" + q.Definition.AmmoLoad + " " + q.Ammo));
                    var model = new PerimeterModel();
                    model.Select(AmmoCutSector);
                    model.Refresh(twin);
                    AmmunitionPanel p = model.Ammunition;
                    PerimeterSectorRow ziRow = model.Sectors.First(r => r.Id == AmmoCutSector);
                    GarrisonSquadRow mgRow = model.Garrison.Squads.First(r => r.Callsign.StartsWith("AMT-", StringComparison.Ordinal));
                    GarrisonSquadRow dryRow = model.Garrison.Squads.FirstOrDefault(r => r.Ammo == AmmoStatus.Dry);
                    panelText = new[] { p.StatusText, p.SourceText }.Concat(p.Rows.SelectMany(r => new[] { r.Title + " · " + r.HandText, "   " + r.FireText, "   " + r.DepotText }))
                        .Concat(new[] { p.TotalsText, ziRow.AmmoText, mgRow.Callsign + " · " + mgRow.AmmoText, dryRow != null ? dryRow.Callsign + " · " + dryRow.AmmoText : "SIN ESCUADRA SIN MUNICIÓN" }).ToArray();
                    panelSound = p.Visible && p.Alert && p.Rows.Count >= 4 && p.Rows.Any(r => r.Alert) && ziRow.AmmoAlert && dryRow != null && dryRow.Alert
                        && mgRow.AmmoText.StartsWith("MUNICIÓN: 7.62 ", StringComparison.Ordinal) && mgRow.AmmoText.Contains("ARMA PERSONAL 9MM")
                        && p.TotalsText.StartsWith("DESDE EL ENLACE: ", StringComparison.Ordinal) && p.SourceText.Contains("DEPÓSITO DEL PUESTO");

                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                    bool loaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0;
                    bool sameHash = loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    AmmunitionState a = twin.Context.Services.Get<AmmunitionState>(), b = loaded ? load.Game.Context.Services.Get<AmmunitionState>() : null;
                    bool sameAmmo = b != null && a.Hours == b.Hours && a.TotalResupplies == b.TotalResupplies
                        && a.Calibers.Select(c => c.Fired + "/" + c.Drawn + "/" + c.Unserved).SequenceEqual(b.Calibers.Select(c => c.Fired + "/" + c.Drawn + "/" + c.Unserved))
                        && load.Game.Context.Services.Get<PerimeterState>().Find(AmmoCutSector).Squads.Select(q => q.Rounds + "/" + q.SideRounds + "/" + q.Ammo)
                            .SequenceEqual(zt.Squads.Select(q => q.Rounds + "/" + q.SideRounds + "/" + q.Ammo));
                    reloadMatches = loaded && sameHash && sameAmmo;
                    if (!reloadMatches) reloadState += " · CARGA " + load.Status + " " + string.Join(" | ", load.Warnings) + (sameHash ? string.Empty : " · HUELLA DISTINTA") + (sameAmmo ? string.Empty : " · MUNICIÓN DISTINTA");
                    twin.Dispose();
                    twin = load.Game;
                }
            }

            AmmunitionState aSup = supplied.Context.Services.Get<AmmunitionState>(), aCut = cut.Context.Services.Get<AmmunitionState>();
            OutpostState oSup = supplied.Context.Services.Get<OutpostState>(), oCut = cut.Context.Services.Get<OutpostState>();
            AmmoLedger ls = ledgers[supplied], lc = ledgers[cut];
            foreach (var row in new[] { ("ABASTECIDA", supplied, aSup, oSup, ls), ("CORTE", cut, aCut, oCut, lc) })
            {
                AmmunitionState a = row.Item3;
                Line(row.Item1 + ": " + a.TotalResupplies + " REPOSICIONES · " + a.Calibers.Sum(c => c.Drawn) + " CAJAS DE LOS DEPÓSITOS · " + a.Calibers.Sum(c => c.HighCommand) + " DEL ALTO MANDO · "
                    + a.Calibers.Sum(c => c.Unserved) + " DESATENDIDAS (" + string.Join(" ", a.Calibers.Where(c => c.Unserved > 0).Select(c => c.Short + " " + c.Unserved)) + ") · " + a.TotalScarce + " ESCASAS · " + a.TotalDry + " SIN MUNICIÓN (" + a.TotalSilenced + " SIN FUEGO)");
                Line("   DISPAROS: " + string.Join(", ", a.Calibers.Select(c => c.Short + " " + AmmunitionState.Num(c.Fired))) + " · GASTO 24 H: "
                    + string.Join(", ", a.Calibers.Select(c => c.Short + " " + AmmunitionState.Num(a.FiredLastDay(c)))));
                AmmoLedger l = row.Item5;
                Line("   ZI DEL DÍA 3 AL 8: " + l.DryMinutesCut + " MINUTOS-ESCUADRA SIN MUNICIÓN · DESGASTE " + F(Math.Round(l.WearCut - l.WearBefore)) + " PUNTOS · BAJAS "
                    + (l.CasualtiesCut - l.CasualtiesBefore) + " · SOLIDEZ MÍNIMA " + PerimeterState.Percent(l.MinSolidity) + " · CONSUMO DESATENDIDO "
                    + F(Math.Round(row.Item4.Of(zi).Lines.Sum(x => x.Unmet), 1)) + " · TOTAL CAMPAÑA " + l.DryMinutes + " MIN-ESCUADRA SIN MUNICIÓN, " + l.ScarceMinutes + " ESCASA");
            }

            double nightRatio = (ls.NightRounds / Math.Max(1, ls.NightMinutes)) / Math.Max(1e-9, ls.DayRounds / Math.Max(1, ls.DayMinutes));
            double hordeRatio = (ls.HordeRounds / Math.Max(1, ls.HordeMinutes)) / Math.Max(1e-9, ls.NightRounds / Math.Max(1, ls.NightMinutes));
            Line("DISPAROS DE TIRO DIRECTO POR HORA (ABASTECIDA): DE DÍA " + F(Math.Round(ls.DayRounds * 60 / Math.Max(1, ls.DayMinutes))) + " · DE NOCHE " + F(Math.Round(ls.NightRounds * 60 / Math.Max(1, ls.NightMinutes)))
                + " (×" + F(Math.Round(nightRatio, 2)) + ") · EN HORDA " + F(Math.Round(ls.HordeRounds * 60 / Math.Max(1, ls.HordeMinutes))) + " (×" + F(Math.Round(hordeRatio, 2)) + " SOBRE LA NOCHE)");
            Line("CRÉDITO DEL DÍA 5 (ABASTECIDA): ");
            foreach (string r in creditRows) Line("   " + r);
            Line("GEMELA GUARDADA Y CARGADA EN EL MIN " + reloadMinute + ": " + reloadState);
            Line(lc.LinkText.Length > 0 ? lc.LinkText : "SIN PARTE DE MUNICIONAMIENTO EN MARCHA");
            Line(lc.SeedText.Length > 0 ? lc.SeedText : "SIN PARTE DE ENTREGA DEL ALTO MANDO");
            Line(lc.DryAlert.Length > 0 ? lc.DryAlert : "SIN PARTE DE ESCUADRA SIN MUNICIÓN EN ZI");
            string depot = lc.Depot.Length > 0 ? lc.Depot : null;
            Line(depot ?? "SIN PARTE DE DEPÓSITO SIN CAJAS");
            Line(lc.Recovery.Length > 0 ? lc.Recovery : "SIN PARTE DE RECUPERACIÓN");
            if (panelText != null) foreach (string t in panelText) Line("   " + t);
            string sitrep = cut.Context.Services.Get<PerimeterState>().LastSitrep;
            int at = sitrep.IndexOf("MUNICIÓN: ", StringComparison.Ordinal);
            Line(at >= 0 ? sitrep.Substring(at) : "SIN MUNICIÓN EN EL PARTE: " + sitrep);

            FrontSector ziCut = cut.Context.Services.Get<PerimeterState>().Find(AmmoCutSector);
            Squad mgCut = ziCut.Squads.First(q => q.Definition.Id == "sqd.mg");
            bool linkOk = aCut.Active && oCut.CombatSeeded && lc.LinkText.Contains("DOTACIÓN A MANO: ") && lc.LinkFull
                && lc.SeedText.Contains("SU REPOSICIÓN CORRE A CARGO DE BASE CENTRAL") && oCut.Of(zi).LineOf(catalog.Calibers.Require("cal.762").BoxItem).CombatOnly;
            report.Check("MUNICIÓN: enlace con las dotaciones completas; el Alto Mando entrega a los puestos 3 días de las armas de dotación sin asignación",
                linkOk && aSup.Active);
            report.Check("MUNICIÓN: las escuadras retiran del depósito del puesto; lo retirado va a cuenta de la asignación diaria y el puesto gasta la asignación",
                creditSound && aSup.Calibers.Sum(c => c.HighCommand) == 0 && aSup.Calibers.Sum(c => c.Drawn) > 0);
            report.Check("MUNICIÓN: líneas solo de combate al gasto medido; toda caja retirada contada como consumo del puesto",
                combatLinesSound && Math.Abs(oSup.CombatBoxes - aSup.Calibers.Sum(c => c.Drawn)) < 1e-6 && Math.Abs(oCut.CombatBoxes - aCut.Calibers.Sum(c => c.Drawn)) < 1e-6
                && Math.Abs(oSup.TotalBoxes - supplied.Context.Counters.Get(LogisticsCounters.OutpostBoxes)) < 1e-6);
            report.Check("MUNICIÓN: fuego de posición mayor de noche y pico de gasto en las noches de horda",
                nightRatio > 1.25 && hordeRatio > 1.5 && ls.HordeMinutes > 0);
            report.Check("MUNICIÓN: con los convoyes, ninguna escuadra de ZI sin munición más de lo que tarda una reposición",
                ls.DryMinutesCut <= 3 * AmmunitionState.ResupplyMinutes && oSup.Of(zi).Lines.Sum(x => x.Unmet) == 0);
            report.Check("MUNICIÓN: sin cajas en ZI, la ametralladora a armas cortas (20 %), el contracarro sin fuego contra masas ni acorazados y los fusileros sin fuego",
                lc.AllDryInCut && lc.DryAlert.Contains("SIN MUNICIÓN DE") && lc.Dry762 && lc.DryAt && lc.Dry556);
            report.Check("MUNICIÓN: sin munición, ZI sufre más desgaste y más bajas que con los convoyes",
                lc.WearCut - lc.WearBefore > (ls.WearCut - ls.WearBefore) * 1.05 && lc.CasualtiesCut - lc.CasualtiesBefore >= ls.CasualtiesCut - ls.CasualtiesBefore && lc.MinSolidity < ls.MinSolidity);
            report.Check("MUNICIÓN: el depósito sin cajas da parte y anota el consumo desatendido; al volver los convoyes, reposición con parte y fuego recuperado",
                depot != null && oCut.Of(zi).Lines.Sum(x => x.Unmet) > 0 && aCut.Calibers.Sum(c => c.Unserved) > 0 && lc.Recovery.Contains("RECUPERAN EL FUEGO")
                && ziCut.Squads.All(q => q.Status != SquadStatus.Posted || q.Ammo != AmmoStatus.Dry) && mgCut.AmmoFactor > 0.5);
            report.Check("PANEL MUNICIÓN DEL SECTOR: munición a mano, gasto de 24 h, depósito y días al gasto por calibre, alerta de ZI y estado por escuadra",
                panelSound);
            report.Check("MUNICIÓN: el parte de situación lleva el estado y el gasto de 24 h por calibre",
                sitrep.Contains("MUNICIÓN: ") && sitrep.Contains("GASTO 24 H: ") && sitrep.Contains("7.62 "));
            report.Check("MUNICIÓN: gemela guardada con ZI sin munición, idéntica hasta el final",
                reloadMatches && cut.ComputeStateHash() == twin.ComputeStateHash());

            long measured = tps * 1440L;
            var watchModel = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++) new PerimeterModel().Refresh(twin);
            watchModel.Stop();
            double msRefresh = watchModel.Elapsed.TotalMilliseconds / 20;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            twin.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE CON MUNICIONAMIENTO: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture)
                + " B/CICLO · REFRESCO COMPLETO DE LA PESTAÑA " + msRefresh.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
            report.Check("MUNICIÓN: coste estable (< 45 µs y < 128 B por ciclo; refresco completo de la pestaña < 10 ms)", usPerTick < 45 && bytesPerTick < 128 && msRefresh < 10);
            supplied.Dispose();
            cut.Dispose();
            twin.Dispose();
        }

        private static Dictionary<OutpostUpkeepLine, double> creditSnapshot;

        /// <summary>Crédito de cada línea al tomar la instantánea: cajas ya retiradas a cuenta de la asignación.</summary>
        private static readonly Dictionary<OutpostUpkeepLine, double> creditBefore = new Dictionary<OutpostUpkeepLine, double>();

        private static Dictionary<OutpostUpkeepLine, double> Snapshot(GameManager g)
        {
            var map = new Dictionary<OutpostUpkeepLine, double>();
            foreach (Outpost o in g.Context.Services.Get<OutpostState>().Outposts)
                foreach (OutpostUpkeepLine l in o.Lines)
                {
                    map[l] = l.Consumed;
                    creditBefore[l] = l.Credit;
                }

            return map;
        }

        /// <summary>
        /// Consumo de un día de cada línea de munición: las de catálogo gastan su asignación (o el fuego
        /// real si lo supera); las solo de combate, lo que retiran las escuadras.
        /// </summary>
        private static bool Credit(GameManager g, Dictionary<OutpostUpkeepLine, double> before, List<string> rows, out bool combatLines)
        {
            AmmunitionState a = g.Context.Services.Get<AmmunitionState>();
            bool ok = true;
            combatLines = true;
            foreach (Outpost o in g.Context.Services.Get<OutpostState>().Outposts)
            {
                FrontSector s = g.Context.Services.Get<PerimeterState>().Find(o.Sector.Id);
                var parts = new List<string>();
                foreach (OutpostUpkeepLine l in o.Lines)
                {
                    AmmoCaliber c = a.OfItem(l.Item);
                    if (c == null) continue;
                    double used = l.Consumed - before[l];

                    // La asignación del día menos lo que ya se retiró a cuenta antes de la instantánea, más lo retirado
                    // a cuenta del día siguiente: el crédito arrastrado no se gasta dos veces.
                    double due = l.PerDay - creditBefore[l] + l.Credit;
                    double fired = a.FiredLastDay(s, c) / c.Definition.RoundsPerBox;
                    parts.Add(c.Short + (l.CombatOnly ? "*" : string.Empty) + " " + F(Math.Round(used, 1)) + (l.CombatOnly ? string.Empty : "/" + F(Math.Round(l.PerDay, 1))) + " (FUEGO " + F(Math.Round(fired, 1)) + ")");
                    if (l.CombatOnly)
                    {
                        if (Math.Abs(l.CombatPerDay - a.PerDayOf(o.Sector, l.Item)) > 1e-9 || Math.Abs(o.RateOf(l, 1) - l.CombatPerDay) > 1e-9) combatLines = false;
                        if (used > fired + 2 * Math.Ceiling(l.CombatPerDay / 4 + 1)) combatLines = false;
                    }
                    else if (fired < 0.8 * l.PerDay)
                    {
                        if (Math.Abs(used - due) > 1.5) ok = false;
                    }
                    else if (used < due - 1.5)
                    {
                        ok = false;
                    }
                }

                rows.Add(o.Callsign + ": " + string.Join(" · ", parts));
            }

            return ok;
        }

        /// <summary>Gasto por fase del día, minutos sin munición y daño en ZI de una columna.</summary>
        private static void ObserveAmmo(GameManager g, SectorDefinition zi, int minute, AmmoLedger l)
        {
            AmmunitionState a = g.Context.Services.Get<AmmunitionState>();
            if (!a.Active) return;
            if (l.LinkText.Length == 0)
            {
                l.LinkText = g.Log.FindLatestContaining("MUNICIONAMIENTO DE LAS GUARNICIONES EN MARCHA").Message ?? string.Empty;
                l.LinkFull = g.Context.Services.Get<GarrisonState>().Squads.All(q => q.Status != SquadStatus.Posted || (q.Definition.AmmoLoad - q.Rounds <= 2 * q.Definition.Burst && q.SideRounds == q.Definition.SideLoad));
            }

            if (l.SeedText.Length == 0) l.SeedText = g.Log.FindLatestContaining("ENLACE CON LAS GUARNICIONES: LAS ESCUADRAS RETIRAN").Message ?? string.Empty;
            PerimeterState p = g.Context.Services.Get<PerimeterState>();
            FrontSector s = p.Find(zi.Id);
            // 0.0.51: todas las armas de tiro directo; la horda puede caer sobre un sector armado sobre todo con 7.62 o 12.7.
            long now = 0;
            foreach (AmmoCaliber c in a.Calibers)
            {
                if (c.Definition.Id != "cal.at" && c.Definition.Id != "cal.mortar") now += c.Fired;
            }

            long spent = l.Last556 > 0 ? now - l.Last556 : 0;
            l.Last556 = now;
            ThreatState t = g.Context.Services.Get<ThreatState>();
            if (t.Horde != null && t.Horde.Started)
            {
                l.HordeRounds += spent;
                l.HordeMinutes++;
            }
            else if (g.CurrentPhase == DayPhase.Night)
            {
                l.NightRounds += spent;
                l.NightMinutes++;
            }
            else if (g.CurrentPhase == DayPhase.Day)
            {
                l.DayRounds += spent;
                l.DayMinutes++;
            }

            int dry = 0, scarce = 0, posted = 0;
            foreach (Squad q in s.Squads)
            {
                if (q.Status != SquadStatus.Posted) continue;
                posted++;
                if (q.Ammo == AmmoStatus.Dry) dry++;
                else if (q.Ammo == AmmoStatus.Scarce) scarce++;
            }

            l.DryMinutes += dry;
            l.ScarceMinutes += scarce;
            bool window = minute > AmmoCutFrom && minute <= AmmoCutTo;
            if (minute == AmmoCutFrom)
            {
                l.WearBefore = s.Positions.Sum(x => x.TotalWear);
                l.CasualtiesBefore = s.Squads.Sum(q => q.Killed + q.Wounded);
            }

            if (window)
            {
                l.DryMinutesCut += dry;
                l.MinSolidity = Math.Min(l.MinSolidity, s.Solidity);
                if (posted > 0 && dry == posted) l.AllDryInCut = true;
            }

            if (minute == AmmoCutTo)
            {
                l.WearCut = s.Positions.Sum(x => x.TotalWear);
                l.CasualtiesCut = s.Squads.Sum(q => q.Killed + q.Wounded);
            }

            // Los partes de cada calibre agotado se anotan al darse: con la moral (0.0.58) el registro rota antes.
            if (window)
            {
                if (!l.Dry762) l.Dry762 = g.Log.FindLatestContaining("SIN MUNICIÓN DE 7.62: ").IsValid;
                if (!l.DryAt) l.DryAt = g.Log.FindLatestContaining("SIN MUNICIÓN DE AT: SIN FUEGO CONTRA MASAS NI ACORAZADOS").IsValid;
                if (!l.Dry556) l.Dry556 = g.Log.FindLatestContaining("SIN MUNICIÓN DE 5.56: ESCUADRA SIN FUEGO").IsValid;
            }

            if (l.DryAlert.Length == 0 && window)
            {
                Core.Logging.LogEntry e = g.Log.FindLatestContaining(" SIN MUNICIÓN DE ");
                if (e.IsValid && e.Message.StartsWith("ZI: ", StringComparison.Ordinal)) l.DryAlert = e.Message;
            }

            // El parte del depósito sin cajas se anota al darse: en una campaña larga el registro de radio rota.
            if (l.Depot.Length == 0 && window)
            {
                string m = g.Log.FindLatestContaining("ZI: EL DEPÓSITO DEL PUESTO NO TIENE CAJAS").Message;
                if (m != null) l.Depot = m;
            }

            if (l.Recovery.Length == 0 && minute > AmmoCutTo)
            {
                string m = g.Log.FindLatestContaining("ZI: MUNICIÓN REPUESTA").Message;
                if (m != null) l.Recovery = m;
            }
        }

        /// <summary>
        /// Minuto 1: centro de rutas y enlace con los sectores. Cada 6 h, convoyes simulados: cada línea de
        /// cada puesto queda a 3 días de su gasto. La columna de corte no repone la munición de ZI del día
        /// 4 al 10 (el resto de sus líneas, sí).
        /// </summary>
        private static void AmmoActionsOf(GameManager g, int minute, bool cut)
        {
            if (minute == 1)
            {
                UnlockState unlocks = g.Context.Services.Get<UnlockState>();
                unlocks.GrantSilently(RouteNetworkState.Unlock);
                unlocks.GrantSilently(PerimeterState.Unlock);
                return;
            }

            // 0.0.51: ZI en explotación intensiva en las tres columnas (con CE sostenido el corte vuelve a pesar).
            HoldIntensive(g, AmmoCutSector);

            if (minute % AmmoRefillMinutes != 0) return;
            OutpostState outposts = g.Context.Services.Get<OutpostState>();
            AmmunitionState ammo = g.Context.Services.Get<AmmunitionState>();
            if (!outposts.Initialized || !ammo.Active) return;
            bool cutting = cut && minute >= AmmoCutFrom && minute < AmmoCutTo;
            foreach (Outpost o in outposts.Outposts)
            {
                foreach (OutpostUpkeepLine l in o.Lines)
                {
                    if (cutting && o.Sector.Id == AmmoCutSector && ammo.OfItem(l.Item) != null) continue;
                    double target = Math.Ceiling(o.RateOf(l, 1) * OutpostState.InitialDays);
                    if (o.Stock.Get(l.Item) < target) o.Stock.SetAmount(l.Item, target);
                }
            }
        }
    }
}
