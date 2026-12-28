using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Combat.FireSupport;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Data;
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
        private const int FsMaxDays = 8;
        private const int FsRefillMinutes = 360;
        private const string FsPiece = "sec.airfield";

        /// <summary>Seguimiento del apoyo de fuegos en una columna.</summary>
        private sealed class FireLedger
        {
            public readonly string Name;
            public readonly bool Auto, Manual;
            public FormSquadCommand Form;
            public int FormedAt = -1;
            public string Service = string.Empty;
            public int WarnAt = -1, StartAt = -1, EndAt = -1, SitrepsAtEnd = -1;
            public string HordeSector = string.Empty;
            public int HordeTotal, HordeWaves;
            public PressureLevel LevelAtWarn;
            public string ReasonAtWarn = string.Empty;
            public bool NeighboursElevated;
            public double PressureAtWarn, HordePressure;
            public string BarrageOrder = string.Empty;
            public FireMission Barrage;
            public OrderFireMissionCommand ManualBarrage;
            public double IntegrityAtWarn = -1, IntegrityAtEnd = -1, IntegrityMax;
            public HordeRecord Record;
            public string CloseText = string.Empty, BarrageClose = string.Empty;
            public readonly List<string> WaveReports = new List<string>();
            public int PeakAt = -1;
            public string PeakSector = string.Empty, PeakReason = string.Empty;
            public PressureLevel PeakLevel;
            public FireMission PeakHarass;
            public OrderFireMissionCommand ManualHarass;
            public string PeakOrder = string.Empty, PeakClose = string.Empty;
            public string[] Panel;
            public bool PanelSound;

            public FireLedger(string name, bool auto, bool manual)
            {
                Name = name;
                Auto = auto;
                Manual = manual;
            }

            public bool Done => EndAt > 0 && PeakAt > 0 && (PeakHarass == null || PeakClose.Length > 0);
        }

        /// <summary>
        /// 0.0.49: apoyo de fuegos en flujo real. Tres campañas con la misma semilla y amenaza natural;
        /// convoyes simulados cada 6 h reponen todos los puestos (munición de mortero incluida) y el mando
        /// forma una segunda pieza de 81 mm en AD, cuya sección bate AD, ZI y PN. SIN
        /// APOYO no tira ninguna misión. PLAN AUTOMÁTICO deja que la central abra la barrera ante la horda y
        /// el hostigamiento en el pico de actividad sin gastar la reserva de las piezas; su gemela se guarda y
        /// se carga entre dos oleadas. MANDO ordena las mismas misiones desde el panel APOYO DE FUEGOS, sin
        /// reserva. Comprueba la central y las secciones, la presión con su nivel y su motivo ante el pico y
        /// la horda, la apertura de las misiones, la barrera oleada a oleada con lo que bate en la
        /// aproximación, el cierre de la horda con los batidos, la comparación de infectados que llegan a los
        /// accesos, desgaste y bajas con SIN APOYO, la reserva respetada por el plan, el panel, el parte de
        /// situación, la gemela y el coste.
        /// </summary>
        private static void FireSupport(Report report, ulong seed)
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

            var ledgers = new Dictionary<GameManager, FireLedger>
            {
                [none] = new FireLedger("SIN APOYO", false, false), [auto] = new FireLedger("PLAN AUTOMÁTICO", true, false),
                [manual] = new FireLedger("MANDO", false, true), [twin] = new FireLedger("GEMELA", true, false),
            };

            int tps = auto.Config.TicksPerSecond;
            bool reloaded = false, reloadMatches = false;
            string reloadState = string.Empty;
            int minute = 0;
            for (minute = 1; minute <= FsMaxDays * 1440; minute++)
            {
                foreach (GameManager g in all) FireActionsOf(g, minute, ledgers[g]);
                foreach (GameManager g in all) g.Step(tps);
                foreach (GameManager g in all) ObserveFire(g, minute, ledgers[g]);

                // Gemela del plan automático guardada y cargada entre la primera y la segunda oleada.
                FireLedger la = ledgers[auto];
                if (!reloaded && la.StartAt > 0 && minute == la.StartAt + 5)
                {
                    reloaded = true;
                    FireSupportState a = twin.Context.Services.Get<FireSupportState>();
                    reloadState = "MIN " + minute + " · " + a.Missions.Count + " MISIONES EN CURSO · " + a.TotalRounds + " GRANADAS · " + a.TotalShelled + " BATIDOS";
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                    bool loaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0;
                    bool sameHash = loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    FireSupportState b = loaded ? load.Game.Context.Services.Get<FireSupportState>() : null;
                    bool same = b != null && b.Missions.Count == a.Missions.Count && b.TotalRounds == a.TotalRounds && b.TotalShelled == a.TotalShelled && b.Automatic
                                && a.Missions.Select(m => m.Number + "/" + m.Fired + "/" + m.Killed).SequenceEqual(b.Missions.Select(m => m.Number + "/" + m.Fired + "/" + m.Killed));
                    reloadMatches = loaded && sameHash && same;
                    if (!reloadMatches) reloadState += " · CARGA " + load.Status + " " + string.Join(" | ", load.Warnings) + (sameHash ? string.Empty : " · HUELLA DISTINTA") + (same ? string.Empty : " · MISIONES DISTINTAS");
                    FireLedger lt = ledgers[twin];
                    twin.Dispose();
                    twin = load.Game;
                    all[3] = twin;
                    ledgers[twin] = lt;
                }

                // Hasta el primer parte de situación tras la horda, que recoge el apoyo de fuegos.
                if (ledgers[none].Done && ledgers[auto].Done && ledgers[manual].Done && auto.Context.Services.Get<PerimeterState>().TotalSitreps > la.SitrepsAtEnd) break;
            }

            bool twinSame = reloaded && twin.ComputeStateHash() == auto.ComputeStateHash();
            FireLedger lNone = ledgers[none], lAuto = ledgers[auto], lMan = ledgers[manual];
            foreach (var row in new[] { (none, lNone), (auto, lAuto), (manual, lMan) })
            {
                FireLedger l = row.Item2;
                FireSupportState s = row.Item1.Context.Services.Get<FireSupportState>();
                Line(l.Name + ": " + s.TotalMissions + " MISIONES (" + s.TotalAuto + " DEL PLAN) · " + s.TotalRounds + " GRANADAS · " + s.TotalShelled + " INFECTADOS BATIDOS · "
                     + s.TotalAvoided.ToString("0.0", CultureInfo.InvariantCulture) + " CONTACTOS EVITADOS · RESERVA ALCANZADA " + CountLog(row.Item1, "LLEGA A SU RESERVA")
                     + " VECES · SIN GRANADAS " + CountLog(row.Item1, "SE QUEDA SIN GRANADAS") + " VECES");
                if (l.Record != null)
                {
                    Line("   HORDA SOBRE " + l.HordeSector + " (" + l.Record.When + "): " + l.Record.Total + " INFECTADOS EN " + l.Record.Waves + " OLEADAS · " + l.Record.Shelled
                         + " BATIDOS EN LA APROXIMACIÓN · " + (l.Record.Total - l.Record.Shelled) + " LLEGAN A LOS ACCESOS · BAJAS " + l.Record.Casualties + " (" + l.Record.Dead + " MUERTOS) · "
                         + l.Record.Breaches + " INFILTRACIONES · INTEGRIDAD PERDIDA " + (l.IntegrityAtWarn - l.IntegrityAtEnd).ToString("0", CultureInfo.InvariantCulture) + " DE "
                         + l.IntegrityMax.ToString("0", CultureInfo.InvariantCulture));
                }

                if (l.BarrageOrder.Length > 0) Line("   " + l.BarrageOrder);
                foreach (string w in l.WaveReports) Line("   " + w);
                if (l.BarrageClose.Length > 0) Line("   " + l.BarrageClose);
                if (l.PeakAt > 0) Line("   PICO SOBRE " + l.PeakSector + ": PRESIÓN " + FireSupportState.Label(l.PeakLevel) + " (" + l.PeakReason + ")" + (l.PeakOrder.Length > 0 ? " · " + l.PeakOrder : " · SIN MISIÓN"));
                if (l.PeakClose.Length > 0) Line("   " + l.PeakClose);
            }

            Line("SERVICIO: " + lAuto.Service);
            Line("PIEZA DE AD: " + (lAuto.Form != null ? lAuto.Form.Result.ToString() : "SIN ORDEN") + " · EN POSICIÓN EL MIN " + lAuto.FormedAt);
            Line("HORDA ANUNCIADA (PLAN): " + lAuto.HordeSector + " PRESIÓN " + FireSupportState.Label(lAuto.LevelAtWarn) + " · " + lAuto.ReasonAtWarn + " · "
                 + lAuto.PressureAtWarn.ToString("0", CultureInfo.InvariantCulture) + " INF/H (" + lAuto.HordePressure.ToString("0", CultureInfo.InvariantCulture) + " DE LA HORDA) · VECINOS EN ELEVADA: " + lAuto.NeighboursElevated);
            Line("GEMELA: " + reloadState);
            if (lAuto.Panel != null) foreach (string t in lAuto.Panel) Line("   " + t);
            string sitrep = auto.Context.Services.Get<PerimeterState>().LastSitrep;
            int at = sitrep.IndexOf("APOYO DE FUEGOS ", StringComparison.Ordinal);
            Line(at >= 0 ? sitrep.Substring(at) : "SIN APOYO DE FUEGOS EN EL PARTE: " + sitrep);

            FireSupportState fNone = none.Context.Services.Get<FireSupportState>(), fAuto = auto.Context.Services.Get<FireSupportState>(), fMan = manual.Context.Services.Get<FireSupportState>();
            bool service = lAuto.Service.Contains("CENTRAL DE FUEGOS EN SERVICIO: 1 PIEZA DE MORTERO (CE 1 PIEZA)") && lAuto.FormedAt > 0
                           && fAuto.Of(fAuto.Perimeter.Find(FsPiece)).Unit.Tubes == 1 && fNone.Of(fNone.Perimeter.Find(FsPiece)).Unit.Tubes == 1;
            bool sameHorde = lNone.WarnAt > 0 && lNone.WarnAt == lAuto.WarnAt && lAuto.WarnAt == lMan.WarnAt && lNone.HordeSector == lAuto.HordeSector && lAuto.HordeSector == lMan.HordeSector
                             && lNone.HordeTotal == lAuto.HordeTotal && lAuto.HordeTotal == lMan.HordeTotal;
            bool pressure = lAuto.LevelAtWarn == PressureLevel.Emergency && lAuto.ReasonAtWarn.StartsWith("HORDA ANUNCIADA: PRIMER CONTACTO A LAS ", StringComparison.Ordinal)
                            && lAuto.NeighboursElevated && lAuto.HordePressure > 0 && lAuto.PeakAt > 0 && lAuto.PeakLevel == PressureLevel.Emergency
                            && lAuto.PeakReason.StartsWith("PICO DE ACTIVIDAD EN CURSO HASTA LAS ", StringComparison.Ordinal);
            bool plan = lAuto.Barrage != null && lAuto.Barrage.Auto && lAuto.BarrageOrder.StartsWith("PLAN DE FUEGOS: MISIÓN DE FUEGO ", StringComparison.Ordinal)
                        && lAuto.BarrageOrder.Contains("SIN GASTAR LA RESERVA DE 4 GRANADAS POR PIEZA") && lAuto.PeakHarass != null && lAuto.PeakHarass.Auto
                        && lNone.Barrage == null && fNone.TotalMissions == 0 && fNone.TotalRounds == 0;
            bool barrage = lAuto.WaveReports.Count == lAuto.HordeWaves && lAuto.WaveReports.All(w => w.Contains(": BARRERA SOBRE LA OLEADA ") && w.Contains(" INFECTADOS BATIDOS EN LA APROXIMACIÓN"))
                           && lAuto.Record != null && lAuto.Record.Shelled > 0 && lAuto.CloseText.Contains(" DE ELLOS POR EL FUEGO INDIRECTO EN LA APROXIMACIÓN")
                           && lAuto.BarrageClose.Contains("TERMINADA: HORDA RECHAZADA");
            bool fewer = lNone.Record != null && lAuto.Record != null && lMan.Record != null && lNone.Record.Shelled == 0
                         && lAuto.Record.Total - lAuto.Record.Shelled < lNone.Record.Total && lMan.Record.Total - lMan.Record.Shelled < lNone.Record.Total;
            bool wear = lNone.IntegrityAtEnd >= 0 && lAuto.IntegrityAtEnd >= 0 && lMan.IntegrityAtEnd >= 0
                        && lAuto.IntegrityAtWarn - lAuto.IntegrityAtEnd < lNone.IntegrityAtWarn - lNone.IntegrityAtEnd
                        && lMan.IntegrityAtWarn - lMan.IntegrityAtEnd < lNone.IntegrityAtWarn - lNone.IntegrityAtEnd
                        && lAuto.Record.Casualties <= lNone.Record.Casualties && lMan.Record.Casualties <= lNone.Record.Casualties;
            bool reserve = CountLog(auto, "LLEGA A SU RESERVA") > 0 && CountLog(manual, "LLEGA A SU RESERVA") == 0 && lMan.ManualBarrage != null
                           && lMan.ManualBarrage.Result == FireResult.Done && !lMan.ManualBarrage.Mission.Auto && lMan.Record.Shelled >= lAuto.Record.Shelled;
            bool harass = lAuto.PeakClose.Contains("TERMINADA: ") && lAuto.PeakHarass.Fired > 0 && lAuto.PeakHarass.Avoided > 0
                          && lMan.ManualHarass != null && lMan.ManualHarass.Result == FireResult.Done && lMan.ManualHarass.Mission.Fired > 0;
            bool sitrepOk = at >= 0 && sitrep.Substring(at).StartsWith("APOYO DE FUEGOS CON PLAN AUTOMÁTICO: ", StringComparison.Ordinal)
                            && sitrep.Contains(" " + fAuto.TotalShelled + " INFECTADOS BATIDOS") && fAuto.TotalShelled > lAuto.Record.Shelled;
            report.Check("FUEGOS: central en servicio con el enlace y la sección de CE; la pieza formada en AD entra en la sección de su sector", service);
            report.Check("FUEGOS: la misma horda en las tres campañas (sector, hora y efectivos) para comparar", sameHorde);
            report.Check("FUEGOS: presión EMERGENCIA con su motivo ante la horda anunciada y en el pico en curso; los vecinos de la horda en ELEVADA", pressure);
            report.Check("PLAN AUTOMÁTICO: barrera ante la horda anunciada y hostigamiento en el pico, sin gastar la reserva; SIN APOYO no tira", plan);
            report.Check("BARRERA: cada oleada recibe su salva con el parte de lo que bate en la aproximación; la horda cierra con los batidos por el fuego indirecto", barrage);
            report.Check("FUEGOS: con barrera llegan a los accesos menos infectados que sin apoyo, en el plan y a orden del mando", fewer);
            report.Check("FUEGOS: con barrera el sector de la horda pierde menos integridad y no sufre más bajas que sin apoyo", wear);
            report.Check("RESERVA: el plan se detiene en la reserva de las piezas; a orden del mando se tira hasta la última granada y se bate al menos lo mismo", reserve);
            report.Check("HOSTIGAMIENTO: el del plan en el pico tira y evita contactos (estimación); el ordenado desde el panel tira", harass);
            report.Check("PANEL APOYO DE FUEGOS: presión, motivo, secciones en alcance, barrera en curso, marca del sector y resumen del frente ante la horda", lAuto.PanelSound);
            report.Check("FUEGOS: el primer parte de situación tras la horda lleva el apoyo de fuegos con todo lo batido (pico y horda)", sitrepOk);
            report.Check("FUEGOS: gemela del plan guardada entre dos oleadas con la barrera en curso, idéntica hasta el final", reloadMatches && twinSame);

            const int measured = 3000;
            var watchModel = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++)
            {
                var m = new PerimeterModel();
                m.Select("sec.east_containment");
                m.Refresh(auto);
            }

            watchModel.Stop();
            double msRefresh = watchModel.Elapsed.TotalMilliseconds / 20;
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            auto.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE CON LA CENTRAL DE FUEGOS Y EL PLAN AUTOMÁTICO: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture)
                 + " B/CICLO · REFRESCO DE LA PESTAÑA CON EL PANEL " + msRefresh.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
            report.Check("FUEGOS: coste estable (< 45 µs y < 128 B por ciclo; refresco de la pestaña < 10 ms)", usPerTick < 45 && bytesPerTick < 128 && msRefresh < 10);
            foreach (GameManager g in all) g.Dispose();
        }

        /// <summary>
        /// Minuto 1: enlace. Minuto 2: material de la pieza de AD, que se forma. Minuto 2 (plan): plan de fuegos
        /// automático. Cada 6 h, convoyes simulados: cada línea de cada puesto a 3 días de su gasto.
        /// </summary>
        private static void FireActionsOf(GameManager g, int minute, FireLedger l)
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
                EconomyState eco = g.Context.Services.Get<EconomyState>();
                SquadDefinition mortar = g.Context.Services.Get<GameCatalog>().Squads.Require("sqd.mortar");
                for (int i = 0; i < mortar.FormCost.Count; i++) eco.Base.Add(mortar.FormCost[i].Item, mortar.FormCost[i].Amount);
                if (l.Form == null)
                {
                    l.Form = new FormSquadCommand(FsPiece, mortar.Id);
                    g.Enqueue(l.Form);
                }

                if (l.Auto) g.Enqueue(new SetFirePlanCommand(true));
                return;
            }

            if (minute % FsRefillMinutes != 0) return;
            OutpostState outposts = g.Context.Services.Get<OutpostState>();
            if (!outposts.Initialized) return;
            foreach (Outpost o in outposts.Outposts)
            {
                foreach (OutpostUpkeepLine line in o.Lines)
                {
                    double target = Math.Ceiling(o.RateOf(line, 1) * OutpostState.InitialDays);
                    if (o.Stock.Get(line.Item) < target) o.Stock.SetAmount(line.Item, target);
                }
            }
        }

        private static double IntegrityOf(FrontSector s)
        {
            double sum = 0;
            for (int i = 0; i < s.Positions.Count; i++) if (s.Positions[i].Built) sum += s.Positions[i].Integrity;
            return sum;
        }

        private static void ObserveFire(GameManager g, int minute, FireLedger l)
        {
            FireSupportState s = g.Context.Services.Get<FireSupportState>();
            ThreatState threat = g.Context.Services.Get<ThreatState>();
            if (!s.Active) return;
            if (l.Service.Length == 0)
            {
                LogEntry e = g.Log.FindLatestContaining("CENTRAL DE FUEGOS EN SERVICIO: ");
                if (e.IsValid) l.Service = e.Message;
            }

            if (l.FormedAt < 0 && s.Of(s.Perimeter.Find(FsPiece)).Unit.Tubes > 0) l.FormedAt = minute;

            Horde h = threat.Horde;
            if (h != null && h.Warned && l.WarnAt < 0 && l.EndAt < 0)
            {
                l.WarnAt = minute;
                l.HordeSector = h.Sector.Callsign;
                l.HordeTotal = h.Total;
                l.HordeWaves = h.Waves;
                SectorFires f = s.Of(h.Sector);
                l.LevelAtWarn = f.Level;
                l.ReasonAtWarn = f.Reason;
                l.PressureAtWarn = f.Pressure;
                l.HordePressure = f.Horde;
                l.NeighboursElevated = s.Sectors.Where(x => x.Front == h.Sector.Left || x.Front == h.Sector.Right).All(x => x.Level == PressureLevel.Elevated);
                l.IntegrityAtWarn = IntegrityOf(h.Sector);
                l.IntegrityMax = h.Sector.Positions.Where(p => p.Built).Sum(p => p.MaxIntegrity);
                l.Barrage = s.MissionOn(h.Sector, FireMissionKind.Barrage);
                if (l.Barrage != null)
                {
                    LogEntry e = g.Log.FindLatestContaining("PLAN DE FUEGOS: MISIÓN DE FUEGO " + l.Barrage.Number + ",");
                    l.BarrageOrder = e.IsValid ? e.Message : string.Empty;
                }

                if (l.Auto) l.Panel = FirePanelSnapshot(g, h.Sector, l);
                if (l.Manual)
                {
                    // El mando ordena la barrera desde el panel con la sección que propone.
                    var model = new PerimeterModel();
                    model.Select(h.Sector.Sector.Id);
                    model.Refresh(g);
                    l.ManualBarrage = model.FireSupport.MissionId == "fms.barrage" ? FireSupportPanel.Order(g, model.FireSupport) : null;
                }
            }

            if (l.Manual && l.ManualBarrage != null && l.Barrage == null && l.ManualBarrage.Mission != null)
            {
                l.Barrage = l.ManualBarrage.Mission;
                LogEntry e = g.Log.FindLatestContaining("MISIÓN DE FUEGO " + l.Barrage.Number + ", BARRERA");
                l.BarrageOrder = e.IsValid ? e.Message : string.Empty;
            }

            if (h != null && h.Started && l.StartAt < 0 && l.WarnAt > 0) l.StartAt = minute;
            if (h != null && h.Started && l.WarnAt > 0 && l.EndAt < 0)
            {
                LogEntry e = g.Log.FindLatestContaining(h.Sector.Callsign + ": BARRERA SOBRE LA OLEADA " + h.Wave + ":");
                if (e.IsValid && !l.WaveReports.Contains(e.Message)) l.WaveReports.Add(e.Message);
            }

            if (h == null && l.StartAt > 0 && l.EndAt < 0)
            {
                l.EndAt = minute;
                l.SitrepsAtEnd = s.Perimeter.TotalSitreps;
                l.Record = threat.Hordes[0];
                FrontSector sector = s.Perimeter.Sectors.First(x => x.Callsign == l.HordeSector);
                l.IntegrityAtEnd = IntegrityOf(sector);
                LogEntry e = g.Log.FindLatestContaining("HORDA RECHAZADA TRAS ");
                l.CloseText = e.IsValid ? e.Message : string.Empty;
                if (l.Barrage != null)
                {
                    LogEntry c = g.Log.FindLatestContaining("MISIÓN DE FUEGO " + l.Barrage.Number + " (BARRERA");
                    l.BarrageClose = c.IsValid ? c.Message : string.Empty;
                }
            }

            ActivityPeak p = threat.Peak;
            if (p != null && p.Started && l.PeakAt < 0)
            {
                l.PeakAt = minute;
                l.PeakSector = p.Sector.Callsign;
                SectorFires f = s.Of(p.Sector);
                l.PeakLevel = f.Level;
                l.PeakReason = f.Reason;
                l.PeakHarass = s.MissionOn(p.Sector, FireMissionKind.Harass);
                if (l.PeakHarass != null)
                {
                    LogEntry e = g.Log.FindLatestContaining("MISIÓN DE FUEGO " + l.PeakHarass.Number + ", HOSTIGAMIENTO");
                    l.PeakOrder = e.IsValid ? e.Message : string.Empty;
                }

                if (l.Manual)
                {
                    var model = new PerimeterModel();
                    model.Select(p.Sector.Sector.Id);
                    model.Refresh(g);
                    model.FireSupport.SelectMission("fms.harass");
                    model.Refresh(g);
                    l.ManualHarass = FireSupportPanel.Order(g, model.FireSupport);
                }
            }

            if (l.Manual && l.ManualHarass != null && l.PeakHarass == null && l.ManualHarass.Mission != null)
            {
                l.PeakHarass = l.ManualHarass.Mission;
                LogEntry e = g.Log.FindLatestContaining("MISIÓN DE FUEGO " + l.PeakHarass.Number + ", HOSTIGAMIENTO");
                l.PeakOrder = e.IsValid ? e.Message : string.Empty;
            }

            if (l.PeakHarass != null && l.PeakClose.Length == 0 && !s.Missions.Contains(l.PeakHarass))
            {
                LogEntry e = g.Log.FindLatestContaining("MISIÓN DE FUEGO " + l.PeakHarass.Number + " (HOSTIGAMIENTO");
                l.PeakClose = e.IsValid ? e.Message : "CERRADA SIN PARTE";
            }
        }

        private static string[] FirePanelSnapshot(GameManager g, FrontSector sector, FireLedger l)
        {
            var model = new PerimeterModel();
            model.Select(sector.Sector.Id);
            model.Refresh(g);
            FireSupportPanel p = model.FireSupport;
            PerimeterSectorRow row = model.Sectors.First(r => r.Id == sector.Sector.Id);
            l.PanelSound = p.Visible && p.Alert && p.Level == PressureLevel.Emergency && p.LevelText == "PRESIÓN EMERGENCIA" && p.ReasonText.StartsWith("HORDA ANUNCIADA", StringComparison.Ordinal)
                           && p.PressureText.Contains(" DE LA HORDA)") && p.Sources.Count >= 1 && p.Sources.Any(x => !x.Free && x.Status.Contains(": BARRERA SOBRE " + sector.Callsign))
                           && p.Missions.Any(m => m.OnSelected && m.Title.Contains("BARRERA SOBRE " + sector.Callsign) && m.Auto) && p.EffectText.Contains("BARRERA PREPARADA")
                           && row.FireText == "EMERGENCIA · BARRERA" && row.Pressure == PressureLevel.Emergency
                           && model.FireSummary.Contains("EMERGENCIA EN " + sector.Callsign) && model.FireSummary.EndsWith("PLAN AUTOMÁTICO", StringComparison.Ordinal) && p.Front.Count == 6;
            return new[] { p.LevelText + " · " + p.ReasonText, p.PressureText, p.EffectText }
                .Concat(p.Sources.Select(x => x.Title + " · " + x.Status))
                .Concat(p.Choices.Select(c => (c.Selected ? "▸ " : "  ") + c.Name + (c.Locked ? " (BLOQUEADA)" : string.Empty) + ": " + c.Text))
                .Concat(new[] { p.PreviewText, p.CanOrder ? "ORDEN POSIBLE" : "ORDEN BLOQUEADA: " + p.OrderBlock })
                .Concat(p.Missions.Select(m => m.Title + " · " + m.Text))
                .Concat(new[] { p.PlanText, p.FrontText, row.FireText, model.FireSummary }).ToArray();
        }
    }
}
