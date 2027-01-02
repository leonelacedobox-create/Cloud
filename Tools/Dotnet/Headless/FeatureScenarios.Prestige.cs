using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Combat.Honours;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Presentation;
using Retaguardia.Progression.Prestige;
using Retaguardia.Progression.Research;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int PrsDays = 7;
        private const int PrsEarly = 2 * 1440;
        private const int PrsLapse = 6 * 1440;
        private const int PrsTwinSave = 3 * 1440 + 500;

        /// <summary>Lo que se mide de una campaña del escenario de repliegue.</summary>
        private sealed class PrestigeLedger
        {
            public readonly ResearchLedger Drive = new ResearchLedger(true);
            public readonly PrestigeModel Tab = new PrestigeModel();
            public int Daily, DailyFaults, Refreshes, ReadOnlyBreaks;
            public long AnnouncedAt = -1;
            public int EarlyAt = -1, LapseAt = -1;
            public bool EarlyDenied, LapseOk;
            public RegroupResult Early = RegroupResult.Ok;
        }

        /// <summary>
        /// 0.0.60: repliegue estratégico. Tres campañas encadenadas con la misma conducción que el escenario de
        /// investigación (frente enlazado, puestos abastecidos, suministro y actividad diarios, la sección técnica
        /// abriendo lo disponible): la primera solicita el repliegue antes de tiempo (denegado) y lo confirma el día
        /// 7; la segunda abre con su legado y la bonificación del archivo, deja caducar una solicitud el día 6 y se
        /// repliega el día 7; la tercera comprueba la hoja de servicios. Una campaña de CONTROL con la semilla de la
        /// segunda y sin legado mide la bonificación; una gemela de la segunda se guarda y carga el día 3 y se
        /// repliega igual. Comprueba la valoración, el aviso de autorización, el parte diario, el plazo, el legado, la
        /// semilla derivada, el archivo tras el repliegue, la pestaña ARCHIVO y el coste.
        /// </summary>
        private static void Prestige(Report report, ulong seed)
        {
            GameManager a1 = Program.CreateGame(seed);
            a1.Start();
            int tps = a1.Config.TicksPerSecond;
            var l1 = new PrestigeLedger { EarlyAt = PrsEarly };
            PrsCampaign(a1, l1, tps, false);
            PrestigeState p1 = a1.Context.Services.Get<PrestigeState>();
            double v1 = p1.Valuation;
            int e1 = p1.Earned;
            List<MeritScore> ranked1 = p1.Ranked();
            RegroupOutcome o1 = PrsRegroup(a1);
            bool executed1 = o1.Executed;
            bool val1 = PrsValuation(a1, o1);
            // Gemela: el mismo legado aplicado a otra campaña nueva (la solicitud sigue en plazo).
            RegroupOutcome o1b = RegroupService.Execute(a1, cfg => Program.CreateGameUnstarted(cfg));
            ulong seed2 = executed1 ? o1.Game.Config.Seed : 0;
            bool flash1 = a1.Log.FindLatestContaining("REPLIEGUE ESTRATÉGICO EJECUTADO").Precedence == Core.Logging.Precedence.Flash;
            a1.Dispose();

            GameManager a2 = o1.Game;
            var config = Program.Config(seed2);
            GameManager control = Program.CreateGameUnstarted(config);
            control.Start();
            GameManager twin = o1b.Game;
            bool twinStart = twin != null && twin.ComputeStateHash() == a2.ComputeStateHash();
            PrestigeState p2 = a2.Context.Services.Get<PrestigeState>();
            bool legacy2 = p2.Campaign == 2 && p2.Regroups == 1 && p2.TotalEarned == e1 && p2.Records.Count == 1 && p2.Records[0].Earned == e1
                           && Math.Abs(p2.Held - e1) < 1e-9 && Math.Abs(p2.Inherited - e1) < 1e-9;
            IReadOnlyList<StatModifier> bonus = a2.Context.Modifiers.GetSource(PrestigeState.BonusSource);
            bool bonus2 = e1 > 0 && bonus != null && bonus.Count == 4
                          && Math.Abs(bonus.First(m => m.Stat == StatKeys.IndustrySpeed).Value - 0.015 * e1) < 1e-12
                          && Math.Abs(bonus.First(m => m.Stat == StatKeys.CombatDamage).Value - 0.0025 * e1) < 1e-12
                          && Math.Abs(bonus.First(m => m.Stat == StatKeys.ResearchSpeed).Value - 0.02 * e1) < 1e-12
                          && !control.Context.Modifiers.HasSource(PrestigeState.BonusSource);
            double factor2 = a2.Context.Modifiers.Factor(StatKeys.ResearchSpeed) / control.Context.Modifiers.Factor(StatKeys.ResearchSpeed);

            // Campaña 2, CONTROL y gemela (guardada y cargada el día 3).
            var l2 = new PrestigeLedger { LapseAt = PrsLapse };
            var lc = new PrestigeLedger();
            var lt = new PrestigeLedger { LapseAt = PrsLapse };
            bool reloadMatches = false;
            string reloadState = string.Empty;
            for (int minute = 1; minute <= PrsDays * 1440; minute++)
            {
                PrsMinute(a2, minute, l2, tps, true);
                PrsMinute(control, minute, lc, tps, false);
                if (twin != null) PrsMinute(twin, minute, lt, tps, false);
                if (minute != PrsTwinSave) continue;
                var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                saves.Save(twin, SaveReason.Manual);
                LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                bool loaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0;
                PrestigeState b = loaded ? load.Game.Context.Services.Get<PrestigeState>() : null;
                bool same = b != null && b.Campaign == 2 && b.TotalEarned == p2.TotalEarned && b.Records.Count == 1 && b.Applied == p2.Applied
                            && load.Game.Context.Modifiers.HasSource(PrestigeState.BonusSource);
                bool sameHash = loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash() && twin.ComputeStateHash() == a2.ComputeStateHash();
                reloadMatches = loaded && same && sameHash;
                reloadState = "CAMPAÑA " + (b != null ? b.Campaign : 0) + " · " + (b != null ? b.Applied : 0) + " EXPEDIENTES EN VIGOR"
                              + (reloadMatches ? string.Empty : " · CARGA " + load.Status + " " + string.Join(" | ", load.Warnings) + (sameHash ? string.Empty : " · HUELLA DISTINTA"));
                twin.Dispose();
                twin = load.Game;
            }

            double v2 = p2.Valuation;
            int e2 = p2.Earned;
            ResearchState r2 = a2.Context.Services.Get<ResearchState>(), rc = control.Context.Services.Get<ResearchState>();
            bool twinEnd = twin != null && twin.ComputeStateHash() == a2.ComputeStateHash();
            RegroupOutcome o2 = PrsRegroup(a2);
            bool val2 = PrsValuation(a2, o2);
            RegroupOutcome ot = twin != null ? PrsRegroup(twin) : null;
            bool twinSame = o2.Executed && ot != null && ot.Executed && ot.Game.ComputeStateHash() == o2.Game.ComputeStateHash()
                            && ot.Game.Config.Seed == o2.Game.Config.Seed;
            GameManager a3 = o2.Game;
            PrestigeState p3 = a3 != null ? a3.Context.Services.Get<PrestigeState>() : null;
            bool legacy3 = p3 != null && p3.Campaign == 3 && p3.Records.Select(r => r.Campaign).SequenceEqual(new[] { 2, 1 })
                           && p3.TotalEarned == e1 + e2 && p3.Best == Math.Max(e1, e2) && p3.TotalDays == 2 * PrsDays
                           && Math.Abs(p3.Held - (e1 + e2 + MilestoneDossiers(a3))) < 1e-9 && p3.Records[0].Earned == e2;
            bool seeds = executed1 && a3 != null && seed2 == RegroupService.SeedFor(seed, 2) && a3.Config.Seed == RegroupService.SeedFor(seed2, 3)
                         && seed2 != seed && a3.Config.Seed != seed2;

            // Archivo tras el repliegue, como el host: se guarda la campaña nueva y se vuelve a cargar.
            bool archived = false;
            string archiveState = "SIN CAMPAÑA 3";
            if (a3 != null)
            {
                a3.Step(tps);
                var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                bool saved = saves.Save(a3, SaveReason.Regroup);
                LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), new GameConfig());
                PrestigeState b = load.Game != null ? load.Game.Context.Services.Get<PrestigeState>() : null;
                archived = saved && load.Status == LoadStatus.Loaded && load.Warnings.Count == 0 && b != null && b.Campaign == 3 && b.Records.Count == 2
                           && load.Game.Config.Seed == a3.Config.Seed && load.Game.ComputeStateHash() == a3.ComputeStateHash()
                           && a3.Log.FindLatestContaining("CAMPAÑA NUEVA ARCHIVADA TRAS EL REPLIEGUE").IsValid;
                archiveState = load.Status + " · CAMPAÑA " + (b != null ? b.Campaign : 0) + " · SEMILLA " + (load.Game != null ? load.Game.Config.SeedHex : "—");
                load.Game?.Dispose();
            }

            Line("CAMPAÑA 1: VALORACIÓN " + PrestigeState.Number(v1) + " → " + e1 + " EXPEDIENTES · " + string.Join(", ", ranked1.Select(m => m.Name + " " + PrestigeState.Number(m.Score)))
                 + " · AUTORIZADO " + PrestigeState.Clock(l1.AnnouncedAt) + " · SOLICITUD TEMPRANA " + PrestigeCommands.Describe(l1.Early));
            Line("CAMPAÑA 2: VALORACIÓN " + PrestigeState.Number(v2) + " → " + e2 + " EXPEDIENTES · " + e1 + " EN ARCHIVO AL ABRIR · ESTUDIO ×"
                 + factor2.ToString("0.###", CultureInfo.InvariantCulture) + " FRENTE A CONTROL · " + PrestigeState.Number(r2.TotalStudied) + " H DE ESTUDIO ("
                 + PrestigeState.Number(rc.TotalStudied) + " EN CONTROL) · " + r2.TotalClosed + " EXPEDIENTES CERRADOS (" + rc.TotalClosed + " EN CONTROL)");
            Line("CAMPAÑA 3: " + (p3 != null ? p3.Campaign + " · HOJA DE SERVICIOS " + string.Join(" · ", p3.Records.Select(r => "C" + r.Campaign + " " + r.Days + " J " + r.Earned + " EXD"))
                                              + " · " + PrestigeState.Number(p3.Held) + " EN ARCHIVO" : "NO ABIERTA"));
            Line("SEMILLAS: " + seed.ToString("X16", CultureInfo.InvariantCulture) + " → " + seed2.ToString("X16", CultureInfo.InvariantCulture) + " → "
                 + (a3 != null ? a3.Config.SeedHex : "—") + " · ARCHIVO TRAS EL REPLIEGUE: " + archiveState);
            Line("PESTAÑA ARCHIVO (CAMPAÑA 2): " + l2.Tab.CampaignText + " · " + l2.Tab.ValuationText);
            Line("   " + l2.Tab.ArchiveText + " · " + l2.Tab.BonusText);
            Line("   " + l2.Tab.GateText);
            Line("GEMELA DE LA CAMPAÑA 2 GUARDADA Y CARGADA EN EL MIN " + PrsTwinSave + ": " + reloadState);

            report.Check("REPLIEGUE: la solicitud antes de las jornadas mínimas se deniega; el Alto Mando autoriza a la hora en punto de la jornada 5 y da parte una vez por campaña",
                l1.EarlyDenied && l1.Early == RegroupResult.TooEarly && PrsAnnounced(l1) && PrsAnnounced(l2));
            report.Check("VALORACIÓN: la aportación de cada mérito sigue su curva, peso y tope sobre el contador de la campaña, y suma la valoración",
                val1 && val2);
            report.Check("PARTE DE VALORACIÓN: uno cada día a las 0710 en las campañas 1 y 2, con la valoración en expedientes y su variación",
                l1.Daily == PrsDays && l2.Daily == PrsDays && l1.DailyFaults == 0 && l2.DailyFaults == 0);
            report.Check("REPLIEGUE 1: confirmado en plazo, parte FLASH y campaña 2 con la hoja de servicios y los expedientes ganados en archivo",
                executed1 && flash1 && legacy2 && e1 > 0);
            report.Check("BONIFICACIÓN: los expedientes en archivo rigen desde el primer ciclo de la campaña nueva (líneas y taller +1.5 %, estudio +2 %, eficacia de fuego +0.25 % por expediente) y no en CONTROL",
                bonus2 && Math.Abs(factor2 - (1 + 0.02 * e1)) < 1e-9 && r2.TotalStudied + r2.IdleHours > rc.TotalStudied + rc.IdleHours);
            report.Check("PLAZO: la solicitud sin confirmar caduca a los 120 minutos, se anota y la campaña sigue", l2.LapseOk && p2.Lapsed == 1);
            report.Check("REPLIEGUE 2: campaña 3 con dos campañas en la hoja de servicios (la más reciente primero), totales y archivo acumulados",
                o2.Executed && legacy3);
            report.Check("SEMILLA: cada campaña abre con la semilla derivada de la anterior y su número", seeds);
            report.Check("ARCHIVO: la campaña nueva se archiva tras el repliegue y se carga con su semilla, su hoja de servicios y la misma huella", archived);
            report.Check("PESTAÑA ARCHIVO: valoración, méritos, archivo y solicitud sin alterar la partida",
                l2.Refreshes > 0 && l2.ReadOnlyBreaks == 0 && l2.Tab.Available && l2.Tab.Merits.Count == 10 && l2.Tab.Authorized);
            report.Check("REPLIEGUE: gemela de la campaña 2 (mismo legado) guardada en el día 3, idéntica hasta su repliegue y con la misma campaña 3",
                twinStart && reloadMatches && twinEnd && twinSame);

            // Coste: la campaña 3 un día, tras calentar.
            if (a3 != null)
            {
                var l3 = new PrestigeLedger();
                for (int minute = 2; minute <= 360; minute++) PrsMinute(a3, minute, l3, tps, false);
                long measured = 6L * 60 * tps;
                long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
                var watch = System.Diagnostics.Stopwatch.StartNew();
                a3.Step(measured);
                watch.Stop();
                double us = watch.Elapsed.TotalMilliseconds * 1000.0 / measured, perCycle = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
                var model = new PrestigeModel();
                var refresh = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 20; i++) model.Refresh(a3);
                refresh.Stop();
                double ms = refresh.Elapsed.TotalMilliseconds / 20;
                var regroup = System.Diagnostics.Stopwatch.StartNew();
                a3.Context.Counters.Add(PrestigeState.DaysCounter, 10);
                RegroupOutcome o3 = PrsRegroup(a3);
                regroup.Stop();
                Line("COSTE CON EL ALTO MANDO: " + us.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + perCycle.ToString("0.0", CultureInfo.InvariantCulture)
                     + " B/CICLO · REFRESCO DEL PANEL " + ms.ToString("0.00", CultureInfo.InvariantCulture) + " MS · REPLIEGUE " + regroup.Elapsed.TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture) + " MS");
                report.Check("REPLIEGUE: coste estable (< 45 µs y < 128 B por ciclo; panel < 10 ms; repliegue completo < 1 s)",
                    us < 45 && perCycle < 128 && ms < 10 && o3.Executed && regroup.Elapsed.TotalMilliseconds < 1000);
                o3.Game?.Dispose();
                a3.Dispose();
            }

            ot?.Game?.Dispose();
            twin?.Dispose();
            a2.Dispose();
            control.Dispose();
        }

        /// <summary>Una campaña de 7 días; la primera intenta el repliegue antes de tiempo.</summary>
        private static void PrsCampaign(GameManager g, PrestigeLedger l, int tps, bool tabs)
        {
            for (int minute = 1; minute <= PrsDays * 1440; minute++) PrsMinute(g, minute, l, tps, tabs);
        }

        private static void PrsMinute(GameManager g, int minute, PrestigeLedger l, int tps, bool tabs)
        {
            PrestigeState p = g.Context.Services.Get<PrestigeState>();
            RequestRegroupCommand request = null;
            if (minute == l.EarlyAt || minute == l.LapseAt)
            {
                request = new RequestRegroupCommand();
                g.Enqueue(request);
            }

            bool announced = p.Announced;
            ResearchMinute(g, minute, l.Drive, tps, false);
            if (request != null && minute == l.EarlyAt)
            {
                l.Early = request.Result;
                l.EarlyDenied = request.Result == RegroupResult.TooEarly && !p.Requested;
            }

            if (l.LapseAt > 0 && minute == l.LapseAt + p.Regroup.Window + 5)
            {
                l.LapseOk = !p.Requested && p.Lapsed == 1 && g.Log.FindLatestContaining("SOLICITUD DE REPLIEGUE ESTRATÉGICO CADUCADA").IsValid;
            }

            if (!announced && p.Announced) l.AnnouncedAt = p.Now;
            if (p.Now % 1440 == p.Regroup.ReportMinute)
            {
                l.Daily++;
                Core.Logging.LogEntry e = g.Log.FindLatestContaining("VALORACIÓN DEL ALTO MANDO " + PrestigeState.Clock(p.Now) + ": ");
                if (!e.IsValid || !e.Message.Contains(" EXPEDIENTES DE DOCTRINA (") || !e.Message.Contains(" EN 24 H)")) l.DailyFaults++;
            }

            if (tabs && minute % 60 == 30)
            {
                ulong hash = g.ComputeStateHash();
                l.Tab.Refresh(g);
                l.Refreshes++;
                if (hash != g.ComputeStateHash()) l.ReadOnlyBreaks++;
            }
        }

        /// <summary>Autorizado a la hora en punto de la jornada 5, con la valoración mínima.</summary>
        private static bool PrsAnnounced(PrestigeLedger l)
        {
            long d5 = 5 * 1440;
            return l.AnnouncedAt >= d5 && l.AnnouncedAt <= d5 + 60 && l.AnnouncedAt % 60 == 0;
        }

        /// <summary>
        /// La línea de la hoja de servicios cuadra con los contadores de la campaña cerrada: cada mérito recalculado
        /// aquí con su curva, peso y tope, la suma y el redondeo a la baja.
        /// </summary>
        private static bool PrsValuation(GameManager closed, RegroupOutcome o)
        {
            if (!o.Executed) return false;
            PrestigeRecord r = o.Legacy.Records[0];
            GameCatalog catalog = closed.Context.Services.Get<GameCatalog>();
            double sum = 0;
            for (int i = 0; i < catalog.Merits.Count; i++)
            {
                PrestigeDefinition m = catalog.Merits[i];
                double x = closed.Context.Counters.Get(m.Counter) / m.Per;
                double v = Math.Min((m.Curve == MeritCurve.Root ? Math.Sqrt(x) : x) * Math.Abs(m.Weight), m.Cap) * Math.Sign(m.Weight);
                KeyValuePair<string, double> rec = r.Merits.FirstOrDefault(k => k.Key == m.Id);
                if (rec.Key == null || Math.Abs(rec.Value - v) > 1e-9) return false;
                sum += v;
            }

            return Math.Abs(sum - r.Valuation) < 1e-9 && r.Earned == Math.Max(0, (int)Math.Floor(sum + 1e-9)) && r.Merits.Count == catalog.Merits.Count && r.Days == PrsDays;
        }

        /// <summary>Solicita el repliegue, avanza un ciclo para cursarla y la confirma con el servicio de composición.</summary>
        private static RegroupOutcome PrsRegroup(GameManager g)
        {
            g.Enqueue(new RequestRegroupCommand());
            g.Step(1);
            return RegroupService.Execute(g, cfg => Program.CreateGameUnstarted(cfg));
        }

        /// <summary>Expedientes que el libro de hitos del mando ingresó en el archivo desde el primer repliegue (0.0.64).</summary>
        private static double MilestoneDossiers(GameManager game)
        {
            HonoursState h;
            return game != null && game.Context.Services.TryGet(out h) ? h.TotalReward : 0;
        }
    }
}
