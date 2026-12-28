using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Combat.Fatigue;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Presentation;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int FtDays = 8;
        private const int FtRefillMinutes = 360;
        private const int FtCommandEvery = 30;

        /// <summary>Escuadras que forma el mando en las tres campañas para tener reserva de rotación: (sector, escuadra).</summary>
        private static readonly string[][] FtForms =
        {
            new[] { "sec.central_hospital", "sqd.mg" },
            new[] { "sec.industrial_zone", "sqd.mg" },
        };

        /// <summary>Seguimiento de la fatiga en una columna.</summary>
        private sealed class FatigueLedger
        {
            public readonly string Name;
            public readonly bool Auto, Manual;
            public readonly List<FormSquadCommand> Forms = new List<FormSquadCommand>();
            public string Service = string.Empty;
            public bool AtEquilibrium;
            public double Peak;
            public string PeakSquad = string.Empty;
            public int FirstExhaustedAt = -1;
            public string FirstExhausted = string.Empty;
            public int Orders, OrdersDone;
            public readonly List<string> OrderLog = new List<string>();
            public readonly List<Core.Commands.ISimCommand> PendingOrders = new List<Core.Commands.ISimCommand>();
            public string[] Panel;
            public bool PanelSound;
            public string FirstRotation = string.Empty;

            public FatigueLedger(string name, bool auto, bool manual)
            {
                Name = name;
                Auto = auto;
                Manual = manual;
            }
        }

        /// <summary>
        /// 0.0.50: fatiga y rotación de las escuadras en flujo real. Tres campañas de 8 días con la misma
        /// semilla y la amenaza natural; convoyes simulados cada 6 h reponen todos los puestos y el mando forma
        /// una ametralladora media en HC y otra en ZI. SIN ROTACIÓN deja a las escuadras en sus puestos;
        /// ROTACIÓN AUTOMÁTICA la activa en los seis sectores y su gemela se guarda y se carga con escuadras en
        /// descanso; MANDO releva, da descanso y devuelve escuadras desde el panel FATIGA Y ROTACIÓN cada 30
        /// min. Comprueba el control en servicio y el equilibrio al enlace, la subida con los contactos hasta
        /// AGOTADA con su solicitud de relevo, la rotación automática (descansos, relevos y vueltas al puesto),
        /// las órdenes del mando, menos tiempo agotado que sin rotación, el panel, el parte de situación, la
        /// gemela y el coste.
        /// </summary>
        private static void Fatigue(Report report, ulong seed)
        {
            GameManager none = Program.CreateGame(seed);
            GameManager auto = Program.CreateGame(seed);
            GameManager manual = Program.CreateGame(seed);
            GameManager twin = Program.CreateGame(seed);
            GameManager[] all = { none, auto, manual, twin };
            foreach (GameManager g in all)
            {
                g.Start();
                g.Step(1);
            }

            var ledgers = new Dictionary<GameManager, FatigueLedger>
            {
                [none] = new FatigueLedger("SIN ROTACIÓN", false, false), [auto] = new FatigueLedger("ROTACIÓN AUTOMÁTICA", true, false),
                [manual] = new FatigueLedger("MANDO", false, true), [twin] = new FatigueLedger("GEMELA", true, false),
            };

            var model = new PerimeterModel();
            int tps = auto.Config.TicksPerSecond;
            bool reloaded = false, reloadMatches = false;
            string reloadState = string.Empty;
            for (int minute = 1; minute <= FtDays * 1440; minute++)
            {
                foreach (GameManager g in all) FatigueActionsOf(g, minute, ledgers[g], model);
                foreach (GameManager g in all) g.Step(tps);
                foreach (GameManager g in all) ObserveFatigue(g, minute, ledgers[g]);

                // Gemela de la rotación automática guardada y cargada con escuadras en descanso, a partir del segundo día.
                if (!reloaded && minute > 1440)
                {
                    FatigueState a = twin.Context.Services.Get<FatigueState>();
                    if (a.CountResting() == 0) continue;
                    reloaded = true;
                    reloadState = "MIN " + minute + " · " + a.CountResting() + " EN DESCANSO · " + a.Reliefs.Count + " RELEVOS EN CURSO · " + a.TotalRests + " DESCANSOS · " + a.TotalReliefs + " RELEVOS";
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                    bool loaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0;
                    bool sameHash = loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    FatigueState b = loaded ? load.Game.Context.Services.Get<FatigueState>() : null;
                    GarrisonState ga = twin.Context.Services.Get<GarrisonState>(), gb = loaded ? load.Game.Context.Services.Get<GarrisonState>() : null;
                    bool same = b != null && b.CountResting() == a.CountResting() && b.Reliefs.Count == a.Reliefs.Count && b.TotalRests == a.TotalRests && b.Sectors.All(r => r.Auto)
                                && ga.Squads.Select(q => q.Id + "/" + q.Status + "/" + q.Fatigue.ToString("R", CultureInfo.InvariantCulture) + "/" + q.FatigueLevel)
                                    .SequenceEqual(gb.Squads.Select(q => q.Id + "/" + q.Status + "/" + q.Fatigue.ToString("R", CultureInfo.InvariantCulture) + "/" + q.FatigueLevel));
                    reloadMatches = loaded && sameHash && same;
                    if (!reloadMatches) reloadState += " · CARGA " + load.Status + " " + string.Join(" | ", load.Warnings) + (sameHash ? string.Empty : " · HUELLA DISTINTA") + (same ? string.Empty : " · ESCUADRAS DISTINTAS");
                    FatigueLedger lt = ledgers[twin];
                    twin.Dispose();
                    twin = load.Game;
                    all[3] = twin;
                    ledgers[twin] = lt;
                }
            }

            bool twinSame = reloaded && twin.ComputeStateHash() == auto.ComputeStateHash();
            FatigueLedger lNone = ledgers[none], lAuto = ledgers[auto], lMan = ledgers[manual];
            foreach (var row in new[] { (none, lNone), (auto, lAuto), (manual, lMan) })
            {
                FatigueLedger l = row.Item2;
                FatigueState s = row.Item1.Context.Services.Get<FatigueState>();
                GarrisonState gs = row.Item1.Context.Services.Get<GarrisonState>();
                Line(l.Name + ": " + FtHours(s.TiredMinutes) + " H-ESCUADRA CANSADAS O PEOR · " + FtHours(s.ExhaustedMinutes) + " AGOTADAS O PEOR · PICO " + FatigueState.Points(l.Peak) + " ("
                     + l.PeakSquad + ") · " + s.TotalReliefs + " RELEVOS · " + s.TotalRests + " DESCANSOS · " + s.TotalReturns + " VUELTAS · " + s.TotalAuto + " DE LA ROTACIÓN · "
                     + s.TotalCollapses + " CAÍDAS POR AGOTAMIENTO · BAJAS " + gs.TotalKilled + " MUERTOS, " + (gs.TotalWounded + gs.TotalEvacuated) + " HERIDOS");
                if (l.FirstExhausted.Length > 0) Line("   MIN " + l.FirstExhaustedAt + ": " + l.FirstExhausted);
                if (l.FirstRotation.Length > 0) Line("   " + l.FirstRotation);
                if (l.Manual) Line("   " + l.Orders + " ÓRDENES DESDE EL PANEL, " + l.OrdersDone + " CURSADAS · " + string.Join(" · ", l.OrderLog.Take(4)));
            }

            Line("SERVICIO: " + lAuto.Service);
            Line("ESCUADRAS FORMADAS: " + string.Join(" · ", lAuto.Forms.Select(f => f.Result.ToString())));
            Line("GEMELA: " + reloadState);
            if (lNone.Panel != null) foreach (string t in lNone.Panel) Line("   " + t);
            string sitrep = auto.Context.Services.Get<PerimeterState>().LastSitrep;
            int at = sitrep.IndexOf("FATIGA DE LA GUARNICIÓN: ", StringComparison.Ordinal);
            Line(at >= 0 ? sitrep.Substring(at) : "SIN FATIGA EN EL PARTE: " + sitrep);

            FatigueState fNone = none.Context.Services.Get<FatigueState>(), fAuto = auto.Context.Services.Get<FatigueState>(), fMan = manual.Context.Services.Get<FatigueState>();
            bool service = lAuto.Service.StartsWith("CONTROL DE FATIGA Y ROTACIÓN EN SERVICIO: ", StringComparison.Ordinal) && lNone.AtEquilibrium && lAuto.AtEquilibrium && lMan.AtEquilibrium
                           && lAuto.Forms.Count == FtForms.Length && lAuto.Forms.All(f => f.Result == GarrisonResult.Done) && lNone.Forms.All(f => f.Result == GarrisonResult.Done);
            bool rise = lNone.FirstExhaustedAt > 0 && lNone.FirstExhausted.Contains(" AGOTADA: FATIGA ") && lNone.FirstExhausted.Contains("SOLICITA RELEVO")
                        && fNone.ExhaustedMinutes > 0 && fNone.TotalReliefs + fNone.TotalRests + fNone.TotalReturns == 0 && lNone.Peak >= 70;
            bool rotation = fAuto.TotalRests > 0 && fAuto.TotalReturns > 0 && fAuto.TotalAuto >= fAuto.TotalRests + fAuto.TotalReturns && fAuto.Sectors.All(r => r.Auto)
                            && lAuto.FirstRotation.Contains("POR LA ROTACIÓN AUTOMÁTICA");
            bool less = fAuto.ExhaustedMinutes < fNone.ExhaustedMinutes && fAuto.TiredMinutes < fNone.TiredMinutes && fAuto.TotalCollapses <= fNone.TotalCollapses;
            bool command = lMan.Orders > 0 && lMan.OrdersDone == lMan.Orders && fMan.TotalAuto == 0 && fMan.TotalRests + fMan.TotalReliefs > 0 && fMan.ExhaustedMinutes < fNone.ExhaustedMinutes;
            bool sitrepOk = at >= 0 && sitrep.Substring(at).Contains(" EN DESCANSO") && sitrep.Contains("ROTACIÓN AUTOMÁTICA EN 6 SECTORES");
            report.Check("FATIGA: control en servicio con el enlace; las escuadras en su puesto al equilibrio de su postura; las ametralladoras de HC y ZI formadas", service);
            report.Check("SIN ROTACIÓN: los contactos llevan escuadras a AGOTADA con su solicitud de relevo; nadie releva ni descansa", rise);
            report.Check("ROTACIÓN AUTOMÁTICA: descansos y vueltas al puesto en los seis sectores sin orden del mando", rotation);
            report.Check("ROTACIÓN AUTOMÁTICA: menos horas-escuadra cansadas y agotadas que sin rotación, sin más caídas por agotamiento", less);
            report.Check("MANDO: relevos y descansos ordenados desde el panel, todos cursados; menos tiempo agotado que sin rotación", command);
            report.Check("PANEL FATIGA Y ROTACIÓN: peor escuadra AGOTADA, reserva de rotación, ficha con barra, ritmo y efectos, marca de la tarjeta y resumen del frente", lNone.PanelSound);
            report.Check("FATIGA: el parte de situación lleva la fatiga de la guarnición y la rotación", sitrepOk);
            report.Check("FATIGA: gemela de la rotación guardada con escuadras en descanso, idéntica hasta el final", reloadMatches && twinSame);

            const int measured = 3000;
            var watchModel = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++)
            {
                var m = new PerimeterModel();
                m.Select("sec.central_hospital");
                m.Refresh(auto);
            }

            watchModel.Stop();
            double msRefresh = watchModel.Elapsed.TotalMilliseconds / 20;
            auto.Step(1000); // Calentamiento: el compilador por niveles termina de optimizar los caminos de la rotación.
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            auto.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE CON FATIGA Y ROTACIÓN AUTOMÁTICA: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture)
                 + " B/CICLO · REFRESCO DE LA PESTAÑA CON EL PANEL " + msRefresh.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
            report.Check("FATIGA: coste estable (< 45 µs y < 128 B por ciclo; refresco de la pestaña < 10 ms)", usPerTick < 45 && bytesPerTick < 128 && msRefresh < 10);
            foreach (GameManager g in all) g.Dispose();
        }

        private static string FtHours(long minutes) => (minutes / 60.0).ToString("0", CultureInfo.InvariantCulture);

        /// <summary>
        /// Minuto 1: enlace. Minuto 2: material de las escuadras, que se forman, y rotación automática en los
        /// seis sectores. Cada 6 h, convoyes simulados. MANDO: cada 30 min, una orden por sector desde el panel.
        /// </summary>
        private static void FatigueActionsOf(GameManager g, int minute, FatigueLedger l, PerimeterModel model)
        {
            if (minute == 1)
            {
                UnlockState unlocks = g.Context.Services.Get<UnlockState>();
                unlocks.GrantSilently(RouteNetworkState.Unlock);
                unlocks.GrantSilently(PerimeterState.Unlock);
                return;
            }

            if (minute == 2)
            {
                if (l.Forms.Count > 0) return;
                EconomyState eco = g.Context.Services.Get<EconomyState>();
                GameCatalog catalog = g.Context.Services.Get<GameCatalog>();
                foreach (string[] f in FtForms)
                {
                    SquadDefinition d = catalog.Squads.Require(f[1]);
                    for (int i = 0; i < d.FormCost.Count; i++) eco.Base.Add(d.FormCost[i].Item, d.FormCost[i].Amount);
                    var form = new FormSquadCommand(f[0], d.Id);
                    l.Forms.Add(form);
                    g.Enqueue(form);
                }

                if (l.Auto) g.Enqueue(new SetRotationCommand(string.Empty, true));
                return;
            }

            // 0.0.51: HC en explotación intensiva en las tres columnas (con CE sostenido la presión baja y su
            // ametralladora vuelve a cargar con los contactos que la llevan a AGOTADA).
            HoldIntensive(g, "sec.central_hospital");
            if (minute % FtRefillMinutes == 0)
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

            if (l.Manual && minute % FtCommandEvery == 0) Command(g, l, model);
        }

        /// <summary>
        /// El mando revisa cada sector en el panel: releva la agotada que tiene relevo; si no, da descanso a la
        /// cansada cuyo puesto queda guarnecido (a la extenuada aunque no); devuelve a su puesto la descansada.
        /// Una orden por sector y revisión.
        /// </summary>
        private static void Command(GameManager g, FatigueLedger l, PerimeterModel model)
        {
            FatigueState state = g.Context.Services.Get<FatigueState>();
            if (!state.Active) return;
            for (int i = 0; i < state.Sectors.Count; i++)
            {
                model.Select(state.Sectors[i].Front.Sector.Id);
                model.Refresh(g);
                FatiguePanel p = model.Fatigue;
                if (!p.Visible) continue;
                Core.Commands.ISimCommand order = null;
                string text = string.Empty;
                for (int k = 0; k < p.Squads.Count && order == null; k++)
                {
                    FatigueSquadRow row = p.Squads[k];
                    if (row.Alert && row.CanRelieve)
                    {
                        order = FatiguePanel.Relieve(g, row);
                        text = "RELEVO DE " + row.Callsign;
                    }
                }

                for (int k = 0; k < p.Squads.Count && order == null; k++)
                {
                    FatigueSquadRow row = p.Squads[k];
                    if (row.CanRest && row.Level >= FatigueLevel.Tired && (row.RestWarning.Length == 0 || row.Level >= FatigueLevel.Spent))
                    {
                        order = FatiguePanel.Rest(g, row);
                        text = "DESCANSO DE " + row.Callsign;
                    }
                }

                for (int k = 0; k < p.Squads.Count && order == null; k++)
                {
                    FatigueSquadRow row = p.Squads[k];
                    if (row.CanReturn && row.Level == FatigueLevel.Rested)
                    {
                        order = FatiguePanel.Return(g, row);
                        text = "VUELTA DE " + row.Callsign;
                    }
                }

                if (order == null) continue;
                l.Orders++;
                l.PendingOrders.Add(order);
                if (l.OrderLog.Count < 8) l.OrderLog.Add(text);
            }
        }

        private static void ObserveFatigue(GameManager g, int minute, FatigueLedger l)
        {
            FatigueState s = g.Context.Services.Get<FatigueState>();
            if (!s.Active) return;
            if (l.Service.Length == 0)
            {
                LogEntry e = g.Log.FindLatestContaining("CONTROL DE FATIGA Y ROTACIÓN EN SERVICIO: ");
                if (e.IsValid) l.Service = e.Message;
                l.AtEquilibrium = s.Garrison.Squads.Where(q => q.Status == SquadStatus.Posted).All(q => Math.Abs(q.Fatigue - FatigueState.Equilibrium(q.Sector, s.Night)) < 1e-9);
            }

            // Las órdenes del mando se encolan antes del paso: aquí ya están ejecutadas.
            for (int i = 0; i < l.PendingOrders.Count; i++) if (Result(l.PendingOrders[i]) == RotationResult.Done) l.OrdersDone++;
            l.PendingOrders.Clear();

            GarrisonState gs = s.Garrison;
            for (int i = 0; i < gs.Squads.Count; i++)
            {
                Squad q = gs.Squads[i];
                if (q.Status == SquadStatus.Posted && q.Fatigue > l.Peak)
                {
                    l.Peak = q.Fatigue;
                    l.PeakSquad = q.Callsign;
                }
            }

            if (l.FirstExhaustedAt < 0)
            {
                Squad worst = null;
                for (int i = 0; i < gs.Squads.Count; i++)
                {
                    Squad q = gs.Squads[i];
                    if (q.Status == SquadStatus.Posted && q.FatigueLevel >= FatigueLevel.Exhausted) worst = q;
                }

                if (worst != null)
                {
                    l.FirstExhaustedAt = minute;
                    LogEntry e = g.Log.FindLatestContaining(worst.Callsign + " (" + worst.Definition.Name + ") AGOTADA");
                    l.FirstExhausted = e.IsValid ? e.Message : worst.Callsign + " AGOTADA SIN PARTE";
                    if (!l.Auto && !l.Manual) l.Panel = FatiguePanelSnapshot(g, worst, l);
                }
            }

            if (l.FirstRotation.Length == 0 && s.TotalAuto > 0)
            {
                LogEntry e = g.Log.FindLatestContaining("POR LA ROTACIÓN AUTOMÁTICA");
                if (e.IsValid) l.FirstRotation = e.Message;
            }
        }

        private static RotationResult Result(Core.Commands.ISimCommand cmd)
        {
            switch (cmd)
            {
                case RestSquadCommand r: return r.Result;
                case ReturnSquadCommand r: return r.Result;
                case RelieveSquadCommand r: return r.Result;
                default: return RotationResult.Invalid;
            }
        }

        private static string[] FatiguePanelSnapshot(GameManager g, Squad worst, FatigueLedger l)
        {
            var model = new PerimeterModel();
            model.Select(worst.Sector.Sector.Id);
            model.Refresh(g);
            FatiguePanel p = model.Fatigue;
            FatigueSquadRow row = p.Squads.FirstOrDefault(r => r.Id == worst.Id);
            PerimeterSectorRow card = model.Sectors.FirstOrDefault(r => r.Id == worst.Sector.Sector.Id);
            l.PanelSound = p.Visible && p.Alert && p.WorstText.StartsWith("PEOR ESCUADRA: ", StringComparison.Ordinal) && p.WorstText.Contains(" AGOTADA")
                           && p.ReserveText.Contains("ROTACIÓN") && p.Marks.Count == 3 && row != null && row.Alert && row.Fill >= 0.7 && row.LevelText.EndsWith("AGOTADA", StringComparison.Ordinal)
                           && row.EffectsText.StartsWith("FUEGO −22 %", StringComparison.Ordinal) && row.TrendText.Length > 0 && row.StatusText.StartsWith("EN POSICIÓN ", StringComparison.Ordinal)
                           && card != null && card.FatigueText.StartsWith("AGOTADA ", StringComparison.Ordinal) && card.FatigueLevel == FatigueLevel.Exhausted
                           && model.FatigueSummary.StartsWith("FATIGA: ", StringComparison.Ordinal) && p.Front.Count == 6 && p.FrontText.StartsWith("FRENTE: ", StringComparison.Ordinal);
            var lines = new List<string> { "PANEL " + worst.Sector.Callsign + ": " + p.WorstText, p.EquilibriumText, p.ReserveText };
            if (row != null) lines.Add(row.Title + " · " + row.StatusText + " · " + row.LevelText + " · " + row.TrendText + " · " + row.EffectsText + " · " + row.RelieveText);
            lines.Add("TARJETA: " + (card != null ? card.FatigueText : string.Empty) + " · " + model.FatigueSummary);
            lines.Add(p.FrontText);
            return lines.ToArray();
        }
    }
}
