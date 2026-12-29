using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Data;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Personnel;
using Retaguardia.Presentation;
using Retaguardia.Progression.Doctrine;
using Retaguardia.Progression.Prestige;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int DocDays = 7;
        private const int DocTwinSave = 4 * 1440 + 300;

        /// <summary>Lo que se mide de una campaña del escenario de doctrina.</summary>
        private sealed class DoctrineLedger
        {
            public readonly ResearchLedger Drive = new ResearchLedger(true);
            public readonly DoctrineModel Tab = new DoctrineModel();
            public long FirstMinute = -1, ConstitutedAt = -1;
            public int OpenHours, HourFaults, ClosedFaults, MeasureFaults, RewardFaults, OffHour, Daily, DailyFaults, Refreshes, ReadOnlyBreaks, Drafts;
            public bool Switch, SwitchDone, SwitchKept;
            public string SwitchFrom = string.Empty, SwitchTo = string.Empty;
            public double SwitchProgress;
            public long FirstCodifiedAt = -1;
            public readonly List<string> Order = new List<string>();
        }

        /// <summary>
        /// 0.0.61: expedientes de doctrina. Tres campañas encadenadas de 7 días con la conducción del escenario de
        /// investigación, en las que el mando pone en la mesa el primer expediente con pruebas (antes el suspendido) y en
        /// la primera suspende una redacción empezada para redactar el siguiente expediente que reúne sus pruebas. Una
        /// campaña de CONTROL con la semilla de la segunda y sin legado mide la ventaja de la doctrina heredada; una
        /// gemela de la primera se guarda y carga el día 4 y se repliega igual. Comprueba la constitución de la oficina,
        /// las horas de redacción hora a hora, los avisos de pruebas, la codificación con sus normas y sus expedientes de
        /// doctrina al archivo, la suspensión con su avance, el parte diario, el legado del repliegue (lo codificado pasa,
        /// el avance se pierde), la pestaña DOCTRINA y el coste.
        /// </summary>
        private static void Doctrine(Report report, ulong seed)
        {
            GameManager a1 = Program.CreateGame(seed);
            a1.Start();
            GameManager b1 = Program.CreateGame(seed);
            b1.Start();
            int tps = a1.Config.TicksPerSecond;
            var l1 = new DoctrineLedger { Switch = true };
            var lb = new DoctrineLedger { Switch = true };
            bool twinLoaded = false;
            string twinState = string.Empty;
            for (int minute = 1; minute <= DocDays * 1440; minute++)
            {
                DocMinute(a1, minute, l1, tps, false);
                DocMinute(b1, minute, lb, tps, false);
                if (minute != DocTwinSave) continue;
                var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                saves.Save(b1, SaveReason.Manual);
                LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), b1.Config);
                DoctrineState lds = load.Game != null ? load.Game.Context.Services.Get<DoctrineState>() : null;
                DoctrineState bds = b1.Context.Services.Get<DoctrineState>();
                twinLoaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0 && lds != null && lds.CodifiedCount() == bds.CodifiedCount()
                             && (lds.Drafting != null ? lds.Drafting.Id : string.Empty) == (bds.Drafting != null ? bds.Drafting.Id : string.Empty)
                             && load.Game.ComputeStateHash() == b1.ComputeStateHash() && b1.ComputeStateHash() == a1.ComputeStateHash();
                twinState = lds != null
                    ? lds.CodifiedCount() + " CODIFICADOS · " + (lds.Drafting != null ? "EN REDACCIÓN " + lds.Drafting.Code + " " + DoctrineState.Number(lds.Drafting.Progress) + " H" : "MESA LIBRE")
                    : "CARGA " + load.Status;
                b1.Dispose();
                b1 = load.Game;
            }

            DoctrineState d1 = a1.Context.Services.Get<DoctrineState>();
            PrestigeState p1 = a1.Context.Services.Get<PrestigeState>();
            string[] codified1 = d1.Documents.Where(d => d.Codified).Select(d => d.Id).ToArray();
            double hours1 = d1.CampaignHours, idle1 = d1.IdleHours, reward1 = d1.CampaignReward;
            int e1 = p1.Earned;
            bool archive1 = Math.Abs(DocHeld(a1) - reward1) < 1e-9 && Math.Abs(reward1 - d1.Documents.Where(d => d.Codified).Sum(d => d.Definition.Reward)) < 1e-9
                            && p1.Applied == (int)Math.Min(Math.Floor(DocHeld(a1) + 1e-9), p1.Regroup.BonusCap);
            bool twinEnd = b1 != null && b1.ComputeStateHash() == a1.ComputeStateHash();
            RegroupOutcome o1 = PrsRegroup(a1);
            RegroupOutcome ob = b1 != null ? PrsRegroup(b1) : null;
            bool twinRegroup = o1.Executed && ob != null && ob.Executed && ob.Game.ComputeStateHash() == o1.Game.ComputeStateHash();
            ob?.Game?.Dispose();
            b1?.Dispose();
            a1.Dispose();
            if (!o1.Executed)
            {
                report.Check("DOCTRINA: repliegue de la campaña 1 ejecutado", false);
                return;
            }

            // Campaña 2 frente a CONTROL (misma semilla, sin legado), antes del primer ciclo.
            GameManager a2 = o1.Game;
            GameManager control = Program.CreateGameUnstarted(new GameConfig { Seed = a2.Config.Seed });
            control.Start();
            DoctrineState d2 = a2.Context.Services.Get<DoctrineState>(), dc = control.Context.Services.Get<DoctrineState>();
            bool legacy2 = d2.Documents.Where(d => d.Codified).Select(d => d.Id).SequenceEqual(codified1) && d2.Documents.Where(d => d.Codified).All(d => d.Inherited && d.CodifiedCampaign == 1)
                           && d2.Documents.Where(d => !d.Codified).All(d => d.Progress == 0) && d2.Drafting == null && d2.InheritedCount == codified1.Length
                           && Math.Abs(d2.PastHours - hours1) < 1e-9 && Math.Abs(d2.PastReward - reward1) < 1e-9 && d2.CampaignHours == 0
                           && d2.Documents.All(d => a2.Context.Modifiers.HasSource(DoctrineState.Source(d.Definition)) == d.Codified)
                           && dc.CodifiedCount() == 0 && !control.Context.Modifiers.Sources.Any(k => k.StartsWith(DoctrineState.SourcePrefix, StringComparison.Ordinal))
                           && Math.Abs(DocHeld(a2) - (e1 + reward1)) < 1e-9;
            var l2 = new DoctrineLedger();
            var lc = new DoctrineLedger();
            for (int minute = 1; minute <= DocDays * 1440; minute++)
            {
                DocMinute(a2, minute, l2, tps, true);
                DocMinute(control, minute, lc, tps, false);
            }

            string[] codified2 = d2.Documents.Where(d => d.Codified && !d.Inherited).Select(d => d.Id).ToArray();
            double hours2 = d2.CampaignHours, reward2 = d2.CampaignReward;
            string pending2 = string.Join(", ", d2.Documents.Where(d => d2.StatusOf(d) == DoctrineStatus.Gathering).Select(d => d.Code + " " + DoctrineState.Number(d2.Evidence(d)) + "/" + DoctrineState.Number(d.Definition.Evidence.Amount)));
            long firstCodified = lc.FirstCodifiedAt;
            bool edge = l2.ConstitutedAt >= 0 && l2.ConstitutedAt - l2.FirstMinute <= 1 && d2.CodifiedCount() > dc.CodifiedCount() && firstCodified > l2.FirstMinute + 1440;
            RegroupOutcome o2 = PrsRegroup(a2);
            GameManager a3 = o2.Game;
            DoctrineState d3 = a3 != null ? a3.Context.Services.Get<DoctrineState>() : null;
            bool legacy3 = d3 != null && d3.Documents.Where(d => d.Codified).Select(d => d.Id).OrderBy(x => x, StringComparer.Ordinal)
                               .SequenceEqual(codified1.Concat(codified2).OrderBy(x => x, StringComparer.Ordinal))
                           && codified1.All(id => d3.Find(id).CodifiedCampaign == 1) && codified2.All(id => d3.Find(id).CodifiedCampaign == 2)
                           && Math.Abs(d3.PastHours - (hours1 + hours2)) < 1e-9 && Math.Abs(d3.TotalReward - (reward1 + reward2)) < 1e-9
                           && d3.InheritedCount == codified1.Length + codified2.Length;

            // Archivo de la campaña 3 tras el repliegue: la doctrina codificada viaja con la partida.
            bool archived = false;
            if (a3 != null)
            {
                a3.Step(tps);
                var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                bool saved = saves.Save(a3, SaveReason.Regroup);
                LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), new GameConfig());
                DoctrineState b = load.Game != null ? load.Game.Context.Services.Get<DoctrineState>() : null;
                archived = saved && load.Status == LoadStatus.Loaded && load.Warnings.Count == 0 && b != null && b.CodifiedCount() == d3.CodifiedCount()
                           && b.InheritedCount == d3.InheritedCount && load.Game.ComputeStateHash() == a3.ComputeStateHash();
                load.Game?.Dispose();
            }

            Line("CAMPAÑA 1: OFICINA CONSTITUIDA " + RearPersonnelState.When(l1.ConstitutedAt) + " · " + codified1.Length + " CODIFICADOS (" + string.Join(" → ", l1.Order) + ") · "
                 + DoctrineState.Number(hours1) + " H DE REDACCIÓN · " + DoctrineState.Number(idle1) + " H CON LA MESA LIBRE · +" + DoctrineState.Number(reward1) + " EXD AL ARCHIVO");
            Line("SUSPENSIÓN: " + (l1.SwitchDone ? d1.Find(l1.SwitchFrom).Code + " SUSPENDIDO CON " + DoctrineState.Number(l1.SwitchProgress) + " H PARA REDACTAR " + d1.Find(l1.SwitchTo).Code
                                                       + (l1.SwitchKept ? "; REANUDADO CON SU AVANCE Y CODIFICADO" : "; SIN REANUDAR") : "NO SE PRODUJO"));
            Line("CAMPAÑA 2: " + d2.InheritedCount + " HEREDADOS EN VIGOR DESDE EL MINUTO 0 · OFICINA CONSTITUIDA " + RearPersonnelState.When(l2.ConstitutedAt) + " (CONTROL "
                 + RearPersonnelState.When(lc.ConstitutedAt) + ") · " + codified2.Length + " CODIFICADOS EN LA CAMPAÑA (" + string.Join(" → ", l2.Order) + ") · "
                 + DoctrineState.Number(hours2) + " H · " + DoctrineState.Number(d2.IdleHours) + " H CON LA MESA LIBRE (CONTROL " + DoctrineState.Number(dc.CampaignHours) + " H, "
                 + dc.CodifiedCount() + " CODIFICADOS, EL PRIMERO " + RearPersonnelState.When(lc.FirstCodifiedAt) + ")");
            Line("   PENDIENTES DE PRUEBAS AL CIERRE: " + (pending2.Length > 0 ? pending2 : "NINGUNO"));
            Line("CAMPAÑA 3: " + (d3 != null ? d3.CodifiedCount() + " DE " + d3.Documents.Count + " CODIFICADOS · " + DoctrineState.Number(d3.TotalHours) + " H EN TOTAL · +"
                                              + DoctrineState.Number(d3.TotalReward) + " EXD · ARCHIVADA Y CARGADA " + (archived ? "CONFORME" : "CON DIFERENCIAS") : "NO ABIERTA"));
            Line("   EN VIGOR: " + (d3 != null ? d3.InForce() : "—"));
            Line("PESTAÑA DOCTRINA (CAMPAÑA 2): " + l2.Tab.OfficeText + " · " + l2.Tab.SummaryText);
            Line("   " + l2.Tab.CampaignText + " · " + l2.Tab.DraftTitle);
            Line("GEMELA DE LA CAMPAÑA 1 GUARDADA Y CARGADA EN EL MIN " + DocTwinSave + ": " + twinState);

            report.Check("OFICINA: se constituye tras dos jornadas cerradas sin doctrina (campaña 1 y CONTROL) y desde el primer minuto con doctrina heredada (campaña 2)",
                l1.ConstitutedAt >= 2880 && l1.ConstitutedAt <= 2882 && lc.ConstitutedAt >= 2880 && lc.ConstitutedAt <= 2882 && l2.ConstitutedAt >= 0 && l2.ConstitutedAt - l2.FirstMinute <= 1);
            report.Check("REDACCIÓN: cada hora en punto con la oficina constituida dedica 2 h a la mesa o las pierde, y nada sin constituir; las horas de la campaña cuadran con el contador y con lo redactado",
                l1.HourFaults == 0 && l2.HourFaults == 0 && lc.HourFaults == 0 && l1.ClosedFaults == 0 && lc.ClosedFaults == 0 && l1.OpenHours > 0
                && DocAccounts(d1) && DocAccounts(d2) && DocAccounts(dc));
            report.Check("PRUEBAS: cada expediente con pruebas se anuncia una sola vez por campaña y solo se redacta con ellas",
                DocAnnounced(d1) && DocAnnounced(d2) && DocAnnounced(dc));
            report.Check("CODIFICACIÓN: solo a la hora en punto, con sus normas en vigor como fuente doc:<id> y sus expedientes de doctrina ingresados en el archivo",
                l1.OffHour == 0 && l2.OffHour == 0 && lc.OffHour == 0 && l1.MeasureFaults == 0 && l2.MeasureFaults == 0 && lc.MeasureFaults == 0
                && l1.RewardFaults == 0 && l2.RewardFaults == 0 && lc.RewardFaults == 0 && codified1.Length >= 4 && archive1);
            report.Check("SUSPENSIÓN: el expediente suspendido conserva su avance, se reanuda sin pedir pruebas y se codifica después del que lo desplazó",
                l1.SwitchDone && l1.SwitchKept);
            report.Check("PARTE DIARIO: uno cada día a las 0720 desde la constitución de la oficina",
                l1.Daily == DocDays - 2 && lc.Daily == DocDays - 2 && l2.Daily == DocDays && l1.DailyFaults == 0 && l2.DailyFaults == 0 && lc.DailyFaults == 0);
            report.Check("LEGADO 1: la campaña 2 abre con lo codificado heredado y sus normas en vigor, sin avance de redacción y con los totales de la oficina; CONTROL sin doctrina",
                legacy2);
            report.Check("VENTAJA: con la doctrina heredada la campaña 2 tiene sus normas en vigor desde el primer minuto (CONTROL no codifica nada hasta pasada una jornada) y acaba con más doctrina codificada",
                edge);
            report.Check("LEGADO 2: la campaña 3 recibe lo codificado en las campañas 1 y 2, cada expediente con su campaña, y se archiva y carga igual",
                o2.Executed && legacy3 && archived);
            report.Check("DOCTRINA: gemela de la campaña 1 guardada a mitad de una redacción el día 4, idéntica hasta el final y con la misma campaña 2",
                twinLoaded && twinEnd && twinRegroup);
            report.Check("PESTAÑA DOCTRINA: oficina, mesa, ramas y expedientes sin alterar la partida",
                l2.Refreshes > 0 && l2.ReadOnlyBreaks == 0 && l2.Tab.Visible && l2.Tab.Open && l2.Tab.Branches.Count == 4 && l2.Tab.Branches.Sum(b => b.Documents.Count) == 12
                && l2.Tab.InForce.Count == d2.CodifiedCount());

            // Coste: la campaña 3 seis horas, tras calentar.
            if (a3 != null)
            {
                var l3 = new DoctrineLedger();
                for (int minute = 2; minute <= 360; minute++) DocMinute(a3, minute, l3, tps, false);
                long measured = 6L * 60 * tps;
                long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
                var watch = System.Diagnostics.Stopwatch.StartNew();
                a3.Step(measured);
                watch.Stop();
                double us = watch.Elapsed.TotalMilliseconds * 1000.0 / measured, perCycle = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
                var model = new DoctrineModel();
                var refresh = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 20; i++) model.Refresh(a3);
                refresh.Stop();
                double ms = refresh.Elapsed.TotalMilliseconds / 20;
                Line("COSTE CON LA OFICINA DE DOCTRINA: " + us.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + perCycle.ToString("0.0", CultureInfo.InvariantCulture)
                     + " B/CICLO · REFRESCO DE LA PESTAÑA " + ms.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
                report.Check("DOCTRINA: coste estable (< 45 µs y < 128 B por ciclo; pestaña < 10 ms)", us < 45 && perCycle < 128 && ms < 10);
                a3.Dispose();
            }

            a2.Dispose();
            control.Dispose();
        }

        /// <summary>Un minuto: la conducción de investigación, la política de la mesa y las medidas de la hora.</summary>
        private static void DocMinute(GameManager g, int minute, DoctrineLedger l, int tps, bool tabs)
        {
            DoctrineState s = g.Context.Services.Get<DoctrineState>();
            bool open = s.Open && s.Constituted;
            if (open) DocPolicy(g, s, l);
            double before = s.CampaignHours + s.IdleHours, held = DocHeld(g), rate = s.Rate;
            var codifiedBefore = new HashSet<string>(s.Documents.Where(d => d.Codified).Select(d => d.Id), StringComparer.Ordinal);
            ResearchMinute(g, minute, l.Drive, tps, false);
            if (l.FirstMinute < 0) l.FirstMinute = s.Now;
            if (l.ConstitutedAt < 0 && s.Constituted) l.ConstitutedAt = s.Now;
            long now = s.Now;
            DoctrineDocument[] fresh = s.Documents.Where(d => d.Codified && !codifiedBefore.Contains(d.Id)).ToArray();
            foreach (DoctrineDocument d in fresh)
            {
                l.Order.Add(d.Code);
                if (l.FirstCodifiedAt < 0) l.FirstCodifiedAt = d.CodifiedAt;
                if (d.CodifiedAt % 60 != 0) l.OffHour++;
            }

            if (fresh.Length > 0 && Math.Abs(DocHeld(g) - held - fresh.Sum(d => d.Definition.Reward)) > 1e-9) l.RewardFaults++;
            if (now % 60 == 0)
            {
                double delta = s.CampaignHours + s.IdleHours - before;
                if (open)
                {
                    l.OpenHours++;
                    if (Math.Abs(delta - rate) > 1e-9) l.HourFaults++;
                }
                else if (Math.Abs(delta) > 1e-12)
                {
                    l.ClosedFaults++;
                }

                foreach (DoctrineDocument d in s.Documents)
                {
                    bool has = g.Context.Modifiers.HasSource(DoctrineState.Source(d.Definition));
                    if (has != d.Codified) l.MeasureFaults++;
                    if (has && g.Context.Modifiers.GetSource(DoctrineState.Source(d.Definition)).Count != d.Definition.Effects.Count) l.MeasureFaults++;
                }
            }

            if (s.Constituted && now % 1440 == s.Office.ReportMinute)
            {
                l.Daily++;
                Core.Logging.LogEntry e = g.Log.FindLatestContaining("PARTE DE LA OFICINA DE DOCTRINA " + RearPersonnelState.When(now) + ": ");
                if (!e.IsValid || !e.Message.Contains(" H DE REDACCIÓN POR HORA. ") || !e.Message.Contains(" DE 12 (")) l.DailyFaults++;
            }

            if (tabs && minute % 60 == 30)
            {
                ulong hash = g.ComputeStateHash();
                l.Tab.Refresh(g);
                l.Refreshes++;
                if (hash != g.ComputeStateHash()) l.ReadOnlyBreaks++;
            }
        }

        /// <summary>
        /// Política del mando: con la mesa libre, el suspendido o el primer expediente con pruebas por orden del catálogo.
        /// Con <see cref="DoctrineLedger.Switch"/>, la primera vez que otro expediente tiene sus pruebas mientras se redacta
        /// uno ya empezado, suspende la redacción en curso para redactar el nuevo.
        /// </summary>
        private static void DocPolicy(GameManager g, DoctrineState s, DoctrineLedger l)
        {
            if (s.Drafting == null)
            {
                DoctrineDocument next = s.Documents.FirstOrDefault(d => s.StatusOf(d) == DoctrineStatus.Suspended)
                                        ?? s.Documents.FirstOrDefault(d => s.StatusOf(d) == DoctrineStatus.Available);
                if (next == null) return;
                if (l.SwitchDone && !l.SwitchKept && next.Id == l.SwitchFrom) l.SwitchKept = Math.Abs(next.Progress - l.SwitchProgress) < 1e-9 && s.Find(l.SwitchTo).Codified;
                g.Enqueue(new DraftDoctrineCommand(next.Id));
                l.Drafts++;
                return;
            }

            if (!l.Switch || l.SwitchDone || s.Drafting.Progress <= 1e-9) return;
            DoctrineDocument second = s.Documents.FirstOrDefault(d => s.StatusOf(d) == DoctrineStatus.Available);
            if (second == null) return;
            l.SwitchDone = true;
            l.SwitchFrom = s.Drafting.Id;
            l.SwitchProgress = s.Drafting.Progress;
            l.SwitchTo = second.Id;
            g.Enqueue(new DraftDoctrineCommand(second.Id));
            l.Drafts++;
        }

        private static double DocHeld(GameManager g)
        {
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            return eco.Base.Get(eco.Catalog.Require("res.dossiers"));
        }

        /// <summary>Horas de la campaña = contador = horas de lo codificado en ella + avance de lo no codificado; ingresos = expedientes de lo codificado en ella.</summary>
        private static bool DocAccounts(DoctrineState s)
        {
            double drafted = 0, reward = 0;
            int campaign = s.Campaign;
            foreach (DoctrineDocument d in s.Documents)
            {
                if (d.Codified && !d.Inherited && d.CodifiedCampaign == campaign)
                {
                    drafted += d.Definition.Hours;
                    reward += d.Definition.Reward;
                }
                else if (!d.Codified)
                {
                    drafted += d.Progress;
                }
            }

            return Math.Abs(drafted - s.CampaignHours) < 1e-6 && Math.Abs(reward - s.CampaignReward) < 1e-9;
        }

        /// <summary>Todo lo redactado o con pruebas en la campaña fue anunciado (o ya tenía pruebas al constituirse) y nada se anunció dos veces.</summary>
        private static bool DocAnnounced(DoctrineState s)
        {
            foreach (DoctrineDocument d in s.Documents)
            {
                DoctrineStatus st = s.StatusOf(d);
                bool touched = (d.Codified && !d.Inherited) || st == DoctrineStatus.Available || st == DoctrineStatus.Suspended || st == DoctrineStatus.Drafting;
                if (touched && !d.Announced) return false;
            }

            return true;
        }
    }
}
