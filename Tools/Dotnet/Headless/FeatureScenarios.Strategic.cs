using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Strategic;
using Retaguardia.Core;
using Retaguardia.Core.Logging;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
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
        private const int StDays = 5;
        private const int StRefillMinutes = 360;
        private const int StAbandonAt = 1440;
        private const string StPn = "sec.north_bridge";
        private const string StDf = "sec.rail_depot";
        private const string StHc = "sec.central_hospital";
        private const string StZi = "sec.industrial_zone";

        /// <summary>Seguimiento de los sectores sostenidos en una columna.</summary>
        private sealed class StrategicLedger
        {
            public readonly string Name;
            public readonly ExploitationLevel Level;
            public readonly string[] Exploited;
            public readonly bool Abandon;
            public readonly List<SetExploitationCommand> Orders = new List<SetExploitationCommand>();
            public string Service = string.Empty;
            public bool LinkEstablished;
            public double LinkSpeed, LinkRisk, LinkLethality;
            public int ConsolidatedAt = -1;
            public double SpeedSum, RiskSum, FactorSum;
            public int Measured;
            public double ScrapBefore, ScrapAt;
            public int Withdrawn;
            public double Consumed;
            public int LostAt = -1;
            public string Lost = string.Empty;
            public double RiskBeforeLoss, RiskAfterLoss;
            public string[] Panel;
            public bool PanelSound;

            public StrategicLedger(string name, ExploitationLevel level, string[] exploited, bool abandon)
            {
                Name = name;
                Level = level;
                Exploited = exploited;
                Abandon = abandon;
            }
        }

        /// <summary>
        /// 0.0.51: bonificaciones estratégicas por sector sostenido en flujo real. Cuatro campañas de 5 días
        /// con la misma semilla y la amenaza natural; convoyes simulados cada 6 h reponen los puestos.
        /// ORDINARIA no da órdenes; INTENSIVA explota a fondo la zona industrial y el depósito ferroviario y
        /// su gemela se guarda y se carga con chatarra pendiente de entrega; RESTRINGIDA limita la
        /// explotación de los seis sectores; ABANDONO retira la guarnición del puente norte el segundo día.
        /// Comprueba el enlace con 24 h de crédito (ESTABLECIDO), la consolidación a las 48 h, la chatarra de
        /// ZI entregada cada hora en Base Central y su escala con la explotación, la velocidad y el riesgo de
        /// la red, las vidas salvadas por el hospital, la atracción de la explotación intensiva, la pérdida de
        /// la bonificación con la caída, el panel, el parte de situación, el parte diario, la gemela y el coste.
        /// </summary>
        private static void Strategic(Report report, ulong seed)
        {
            GameManager ordinary = Program.CreateGame(seed);
            GameManager intensive = Program.CreateGame(seed);
            GameManager restricted = Program.CreateGame(seed);
            GameManager abandon = Program.CreateGame(seed);
            GameManager twin = Program.CreateGame(seed);
            GameManager[] all = { ordinary, intensive, restricted, abandon, twin };
            foreach (GameManager g in all)
            {
                g.Start();
                g.Step(1);
            }

            string[] six = { StPn, StDf, StHc, StZi, "sec.airfield", "sec.east_containment" };
            var ledgers = new Dictionary<GameManager, StrategicLedger>
            {
                [ordinary] = new StrategicLedger("ORDINARIA", ExploitationLevel.Normal, new string[0], false),
                [intensive] = new StrategicLedger("INTENSIVA ZI Y DF", ExploitationLevel.Intensive, new[] { StZi, StDf }, false),
                [restricted] = new StrategicLedger("RESTRINGIDA", ExploitationLevel.Restricted, six, false),
                [abandon] = new StrategicLedger("ABANDONO DE PN", ExploitationLevel.Normal, new string[0], true),
                [twin] = new StrategicLedger("GEMELA", ExploitationLevel.Intensive, new[] { StZi, StDf }, false),
            };

            var model = new PerimeterModel();
            int tps = ordinary.Config.TicksPerSecond;
            bool reloaded = false, reloadMatches = false;
            string reloadState = string.Empty;
            for (int minute = 1; minute <= StDays * 1440; minute++)
            {
                foreach (GameManager g in all) StrategicActionsOf(g, minute, ledgers[g]);
                foreach (GameManager g in all) g.Step(tps);
                foreach (GameManager g in all) ObserveStrategic(g, minute, ledgers[g], model);

                // Gemela de la intensiva guardada y cargada con chatarra pendiente, a la media hora del segundo día.
                if (!reloaded && minute == 1440 + 30)
                {
                    reloaded = true;
                    StrategicState a = twin.Context.Services.Get<StrategicState>();
                    SectorHold za = a.Find(StZi);
                    reloadState = "MIN " + minute + " · ZI " + za.HeldHours.ToString("0.0", CultureInfo.InvariantCulture) + " H " + a.Def(za.Grade).Name + " · PENDIENTE "
                                  + za.Pending[0].ToString("0.00", CultureInfo.InvariantCulture) + " KG · " + StrategicState.Amount(za.Delivered[0]) + " KG ENTREGADOS";
                    var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                    saves.Save(twin, SaveReason.Manual);
                    LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), twin.Config);
                    bool loaded = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0;
                    bool sameHash = loaded && load.Game.ComputeStateHash() == twin.ComputeStateHash();
                    StrategicState b = loaded ? load.Game.Context.Services.Get<StrategicState>() : null;
                    SectorHold zb = b?.Find(StZi);
                    bool same = zb != null && zb.Pending[0] > 0 && Math.Abs(zb.Pending[0] - za.Pending[0]) < 1e-12 && zb.Exploitation == ExploitationLevel.Intensive
                                && Math.Abs(zb.Front.Attraction - za.Front.Attraction) < 1e-12
                                && Math.Abs(load.Game.Context.Modifiers.Factor(StatKeys.LogisticsSpeed) - twin.Context.Modifiers.Factor(StatKeys.LogisticsSpeed)) < 1e-12
                                && b.Sectors.Select(h => h.HeldMinutes.ToString("R", CultureInfo.InvariantCulture) + "/" + h.Grade + "/" + h.Factor.ToString("R", CultureInfo.InvariantCulture))
                                    .SequenceEqual(a.Sectors.Select(h => h.HeldMinutes.ToString("R", CultureInfo.InvariantCulture) + "/" + h.Grade + "/" + h.Factor.ToString("R", CultureInfo.InvariantCulture)));
                    reloadMatches = loaded && sameHash && same;
                    if (!reloadMatches) reloadState += " · CARGA " + load.Status + " " + string.Join(" | ", load.Warnings) + (sameHash ? string.Empty : " · HUELLA DISTINTA") + (same ? string.Empty : " · SECTORES DISTINTOS");
                    StrategicLedger lt = ledgers[twin];
                    twin.Dispose();
                    twin = load.Game;
                    all[4] = twin;
                    ledgers[twin] = lt;
                }
            }

            bool twinSame = reloaded && twin.ComputeStateHash() == intensive.ComputeStateHash();
            StrategicLedger lOrd = ledgers[ordinary], lInt = ledgers[intensive], lRes = ledgers[restricted], lAb = ledgers[abandon];
            var rows = new[] { (ordinary, lOrd), (intensive, lInt), (restricted, lRes), (abandon, lAb) };
            var scrap = new Dictionary<StrategicLedger, double>();
            var contactsZi = new Dictionary<StrategicLedger, int>();
            foreach (var row in rows)
            {
                StrategicLedger l = row.Item2;
                GameManager g = row.Item1;
                StrategicState s = g.Context.Services.Get<StrategicState>();
                GarrisonState gs = g.Context.Services.Get<GarrisonState>();
                ItemId scrapId = g.Context.Services.Get<GameCatalog>().Items.Require(ItemKeys.Scrap);
                scrap[l] = s.DeliveredOf(scrapId);
                contactsZi[l] = s.Find(StZi).Front.Contacts;
                Line(l.Name + ": BONIFICACIÓN MEDIA " + StrategicState.Percent(l.FactorSum / Math.Max(1, l.Measured)) + " · VELOCIDAD DE LA RED ×" + Num2(l.SpeedSum / Math.Max(1, l.Measured))
                     + " · RIESGO ×" + Num2(l.RiskSum / Math.Max(1, l.Measured)) + " · " + StrategicState.Amount(scrap[l]) + " KG DE CHATARRA DE ZI (" + StrategicState.Amount(s.Find(StZi).Wasted[0]) + " SIN SITIO) · CONTACTOS EN ZI " + contactsZi[l]
                     + " · " + gs.TotalSaved + " VIDAS SALVADAS, " + gs.TotalKilled + " MUERTOS · " + s.TotalGrades + " ASCENSOS DE GRADO · " + s.TotalLosses + " PÉRDIDAS");
                Line("   " + s.FrontText());
            }

            Line("SERVICIO: " + lOrd.Service);
            Line("AL ENLACE: VELOCIDAD ×" + Num3(lOrd.LinkSpeed) + " · RIESGO ×" + Num3(lOrd.LinkRisk) + " · MUERTOS EN COMBATE ×" + Num3(lOrd.LinkLethality) + " · CONSOLIDACIÓN EN EL MIN " + lOrd.ConsolidatedAt);
            Line("ÓRDENES: " + string.Join(" · ", lInt.Orders.Concat(lRes.Orders).Select(o => o.Result.ToString()).Distinct()));
            Line("ABANDONO: " + lAb.Withdrawn + " ESCUADRAS RETIRADAS DE PN EN EL MIN " + StAbandonAt + " · MIN " + lAb.LostAt + ": " + lAb.Lost);
            Line("   RIESGO DE LA RED ×" + Num3(lAb.RiskBeforeLoss) + " ANTES DE LA CAÍDA, ×" + Num3(lAb.RiskAfterLoss) + " DESPUÉS");
            Line("GEMELA: " + reloadState);
            if (lInt.Panel != null) foreach (string t in lInt.Panel) Line("   " + t);
            string sitrep = intensive.Context.Services.Get<PerimeterState>().LastSitrep;
            int at = sitrep.IndexOf("SECTORES SOSTENIDOS: ", StringComparison.Ordinal);
            Line(at >= 0 ? sitrep.Substring(at) : "SIN SECTORES SOSTENIDOS EN EL PARTE: " + sitrep);
            LogEntry daily = intensive.Log.FindLatestContaining("PARTE DIARIO DE SECTORES SOSTENIDOS: ");
            Line(daily.IsValid ? daily.Message : "SIN PARTE DIARIO");

            StrategicState sOrd = ordinary.Context.Services.Get<StrategicState>(), sInt = intensive.Context.Services.Get<StrategicState>(), sRes = restricted.Context.Services.Get<StrategicState>();
            GarrisonState gOrd = ordinary.Context.Services.Get<GarrisonState>(), gInt = intensive.Context.Services.Get<GarrisonState>(), gRes = restricted.Context.Services.Get<GarrisonState>(), gAb = abandon.Context.Services.Get<GarrisonState>();
            int saved = gOrd.TotalSaved + gInt.TotalSaved + gRes.TotalSaved + gAb.TotalSaved;
            bool service = lOrd.Service.StartsWith("SECTORES SOSTENIDOS EN SERVICIO: ", StringComparison.Ordinal) && lOrd.LinkEstablished && lInt.LinkEstablished && lRes.LinkEstablished
                           && Math.Abs(lOrd.LinkSpeed - 1.09) < 1e-9 && Math.Abs(lOrd.LinkRisk - 0.925) < 1e-9 && Math.Abs(lOrd.LinkLethality - (1 - 0.35 * 0.75)) < 1e-9;
            bool consolidate = lOrd.ConsolidatedAt > 0 && lOrd.ConsolidatedAt <= 2 + 24 * 60 + 2 && sOrd.TotalGrades >= 1 && ordinary.Log.FindLatestContaining(" CONSOLIDADO: 48 H SOSTENIDO").IsValid;
            bool scrapOk = scrap[lOrd] > 0 && sOrd.Find(StZi).Wasted[0] < 1 && lOrd.Consumed >= scrap[lOrd] - 12 && scrap[lInt] > scrap[lOrd] && scrap[lRes] < scrap[lOrd] && Math.Abs(lOrd.ScrapAt - lOrd.ScrapBefore - 12) < 1.0001
                           && sOrd.DeliveredText().Contains(" KG DE CHATARRA DE ZI");
            bool network = lInt.SpeedSum > lOrd.SpeedSum && lOrd.SpeedSum > lRes.SpeedSum && lRes.SpeedSum > lRes.Measured && lRes.RiskSum > lOrd.RiskSum && lOrd.RiskSum < lOrd.Measured;
            bool hospital = saved > 0 && gOrd.TotalSaved <= gOrd.TotalEvacuated && Math.Abs(gOrd.Lethality - (1 - 0.35 * sOrd.Find(StHc).Factor)) < 1e-9;
            bool attraction = sInt.Find(StZi).Front.Attraction > 1.2 || sInt.Find(StZi).Effective != ExploitationLevel.Intensive;
            attraction &= sRes.Find(StZi).Front.Attraction < 1 && contactsZi[lInt] > contactsZi[lRes] && lInt.Orders.All(o => o.Result == ExploitationResult.Done) && lRes.Orders.All(o => o.Result == ExploitationResult.Done);
            bool loss = lAb.Withdrawn > 0 && lAb.LostAt > StAbandonAt && lAb.Lost.Contains("PN CAÍDO: SE PIERDE LA BONIFICACIÓN DEL SECTOR") && lAb.RiskBeforeLoss < 1 && Math.Abs(lAb.RiskAfterLoss - 1) < 1e-9;
            bool sitrepOk = at >= 0 && sitrep.Substring(at).Contains("BONIFICACIÓN MEDIA") && daily.IsValid && daily.Message.Contains("BONIFICACIÓN MEDIA") && daily.Message.Contains(" KG DE CHATARRA DE ZI A BASE CENTRAL")
                            && !daily.Message.Contains("EN 24 H: 0 KG");
            report.Check("SECTORES SOSTENIDOS: en servicio con el enlace; 24 h de crédito dejan los seis ESTABLECIDOS con la bonificación al 75 %", service);
            report.Check("SECTORES SOSTENIDOS: consolidados a las 48 h sostenidos, con su parte", consolidate);
            report.Check("ZONA INDUSTRIAL: chatarra entregada cada hora en Base Central; más con la intensiva y menos con la restringida", scrapOk);
            report.Check("DEPÓSITO FERROVIARIO Y PUENTE NORTE: la red va más rápida y con menos riesgo; la explotación lo escala", network);
            report.Check("HOSPITAL: vidas salvadas en combate; la letalidad sigue la bonificación del hospital", hospital);
            report.Check("EXPLOTACIÓN: la intensiva atrae más contactos sobre el sector y la restringida menos; órdenes cursadas", attraction);
            report.Check("ABANDONO: el sector caído pierde su bonificación y la red vuelve al riesgo sin ella", loss);
            report.Check("PANEL SECTOR SOSTENIDO: grado, bonificación, producción, explotación, horas, frente, chip de la tarjeta y resumen", lInt.PanelSound);
            report.Check("SECTORES SOSTENIDOS: el parte de situación y el parte diario de las 0600 llevan los grados, la bonificación media y la chatarra entregada", sitrepOk);
            report.Check("SECTORES SOSTENIDOS: gemela de la intensiva guardada con chatarra pendiente, idéntica hasta el final", reloadMatches && twinSame);

            const int measured = 3000;
            var watchModel = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 20; i++)
            {
                var m = new PerimeterModel();
                m.Select(StZi);
                m.Refresh(intensive);
            }

            watchModel.Stop();
            double msRefresh = watchModel.Elapsed.TotalMilliseconds / 20;
            intensive.Step(1000); // Calentamiento: el compilador por niveles termina de optimizar los caminos del frente.
            long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            intensive.Step(measured);
            watch.Stop();
            double usPerTick = watch.Elapsed.TotalMilliseconds * 1000.0 / measured;
            double bytesPerTick = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
            Line("COSTE CON SECTORES SOSTENIDOS: " + usPerTick.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + bytesPerTick.ToString("0.0", CultureInfo.InvariantCulture)
                 + " B/CICLO · REFRESCO DE LA PESTAÑA CON EL PANEL " + msRefresh.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
            report.Check("SECTORES SOSTENIDOS: coste estable (< 45 µs y < 128 B por ciclo; refresco de la pestaña < 10 ms)", usPerTick < 45 && bytesPerTick < 128 && msRefresh < 10);
            foreach (GameManager g in all) g.Dispose();
        }

        /// <summary>
        /// 0.0.51: ordena la explotación intensiva de un sector en cuanto los sectores sostenidos están en servicio. Los
        /// escenarios de combate anteriores la usan en todas sus columnas sobre el sector que someten a prueba: con CE
        /// sostenido la presión enemiga baja un 10 % y la explotación intensiva devuelve al sector sus contactos.
        /// </summary>
        private static void HoldIntensive(GameManager g, string sectorId)
        {
            StrategicState strategic = g.Context.Services.Get<StrategicState>();
            if (strategic.Active && strategic.Find(sectorId).Exploitation != ExploitationLevel.Intensive)
            {
                g.Enqueue(new SetExploitationCommand(sectorId, ExploitationLevel.Intensive));
            }
        }

        /// <summary>Suma de las porcentuales que dan los sectores sostenidos a una estadística (0.0.51).</summary>
        private static double HeldPercent(GameManager g, string stat)
        {
            double sum = 0;
            foreach (string source in g.Context.Modifiers.Sources)
            {
                if (!source.StartsWith(StrategicState.SourcePrefix, StringComparison.Ordinal)) continue;
                foreach (Core.Modifiers.StatModifier m in g.Context.Modifiers.GetSource(source))
                {
                    if (m.Stat == stat && m.Kind == Core.Modifiers.ModifierKind.Percent) sum += m.Value;
                }
            }

            return sum;
        }

        private static string Num2(double v) => v.ToString("0.00", CultureInfo.InvariantCulture);

        private static string Num3(double v) => v.ToString("0.000", CultureInfo.InvariantCulture);

        /// <summary>
        /// Minuto 1: enlace. Minuto 3 (sectores ya en servicio): órdenes de explotación. Cada 6 h, convoyes
        /// simulados. ABANDONO: retirada de toda la guarnición de PN el segundo día.
        /// </summary>
        private static void StrategicActionsOf(GameManager g, int minute, StrategicLedger l)
        {
            if (minute == 1)
            {
                UnlockState unlocks = g.Context.Services.Get<UnlockState>();
                unlocks.GrantSilently(RouteNetworkState.Unlock);
                unlocks.GrantSilently(PerimeterState.Unlock);
                return;
            }

            if (minute == 3 && l.Orders.Count == 0)
            {
                foreach (string id in l.Exploited)
                {
                    var order = new SetExploitationCommand(id, l.Level);
                    l.Orders.Add(order);
                    g.Enqueue(order);
                }
            }

            if (l.Abandon && minute == StAbandonAt)
            {
                PerimeterState perimeter = g.Context.Services.Get<PerimeterState>();
                foreach (Squad q in perimeter.Find(StPn).Squads.ToArray())
                {
                    g.Enqueue(new WithdrawSquadCommand(q.Id));
                    l.Withdrawn++;
                }
            }

            // La planta consume la chatarra de Base Central (aquí, a la media hora): deja sitio a las entregas de ZI.
            if (minute % 60 == 30)
            {
                EconomyState eco = g.Context.Services.Get<EconomyState>();
                ItemId scrap = g.Context.Services.Get<GameCatalog>().Items.Require(ItemKeys.Scrap);
                l.Consumed += eco.Base.Get(scrap);
                eco.Base.SetAmount(scrap, 0);
            }

            if (minute % StRefillMinutes == 0)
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
        }

        private static void ObserveStrategic(GameManager g, int minute, StrategicLedger l, PerimeterModel model)
        {
            StrategicState s = g.Context.Services.Get<StrategicState>();
            if (!s.Active) return;
            RouteNetworkState net = g.Context.Services.Get<RouteNetworkState>();
            EconomyState eco = g.Context.Services.Get<EconomyState>();
            ItemId scrap = g.Context.Services.Get<GameCatalog>().Items.Require(ItemKeys.Scrap);
            if (l.Service.Length == 0)
            {
                LogEntry e = g.Log.FindLatestContaining("SECTORES SOSTENIDOS EN SERVICIO: ");
                if (e.IsValid) l.Service = e.Message;
                l.LinkEstablished = s.Sectors.All(h => h.Held && h.Grade == HoldGrade.Established && Math.Abs(h.Factor - 0.75 * s.StatusHold(h.Front.Status)) < 1e-12);
                l.LinkSpeed = g.Context.Modifiers.Factor(StatKeys.LogisticsSpeed);
                l.LinkRisk = g.Context.Modifiers.Factor(StatKeys.LogisticsRisk);
                l.LinkLethality = g.Context.Modifiers.Factor(StatKeys.CombatLethality);
            }

            if (l.ConsolidatedAt < 0 && s.CountGrade(HoldGrade.Consolidated) > 0) l.ConsolidatedAt = minute;
            l.SpeedSum += net.SpeedFactor;
            l.RiskSum += net.RiskFactor;
            l.FactorSum += s.MeanFactor();
            l.Measured++;

            // Una hora de entregas en la campaña ordinaria, con la zona industrial ya consolidada y en verde.
            if (minute == 3 * 1440 - 1) l.ScrapBefore = s.DeliveredOf(scrap);
            if (minute == 3 * 1440 + 59) l.ScrapAt = s.Find(StZi).Grade == HoldGrade.Consolidated && s.Find(StZi).Front.Status == Retaguardia.Data.Definitions.SectorStatus.Green ? s.DeliveredOf(scrap) : -1;

            if (l.Abandon)
            {
                SectorHold pn = s.Find(StPn);
                if (minute == StAbandonAt - 1) l.RiskBeforeLoss = g.Context.Modifiers.Factor(StatKeys.LogisticsRisk);
                if (l.LostAt < 0 && pn.Front.Fallen)
                {
                    l.LostAt = minute;
                    LogEntry e = g.Log.FindLatestContaining("PN CAÍDO: SE PIERDE LA BONIFICACIÓN DEL SECTOR");
                    l.Lost = e.IsValid ? e.Message : "SIN PARTE DE PÉRDIDA";
                    l.RiskAfterLoss = g.Context.Modifiers.Factor(StatKeys.LogisticsRisk);
                }
            }

            // Panel de la zona industrial en la campaña intensiva, a mitad del tercer día.
            if (l.Level == ExploitationLevel.Intensive && l.Panel == null && minute == 2 * 1440 + 720 && eco != null)
            {
                model.Select(StZi);
                model.Refresh(g);
                StrategicPanel p = model.Strategic;
                PerimeterSectorRow row = model.Sectors.FirstOrDefault(r => r.Callsign == "ZI");
                l.Panel = new[]
                {
                    p.GradeText, p.FactorText, p.Bonus.Count > 0 ? p.Bonus[0].Full + " → " + p.Bonus[0].Now : string.Empty, p.OutputText, p.ExploitationText, p.FrontText,
                    row != null ? "TARJETA: " + row.HoldText : string.Empty, model.StrategicSummary,
                };
                l.PanelSound = p.Visible && p.GradeText.Length > 0 && p.FactorText.Contains(" × INTENSIVA 150 %") && p.Bonus.Count == 2 && p.Bonus[1].Output
                               && p.OutputText.StartsWith("PRODUCCIÓN ", StringComparison.Ordinal) && p.Levels.Count == 3 && p.Levels[2].Selected && p.HourCount >= 24
                               && p.Front.Count == 6 && p.Front.Count(r => r.Selected) == 1 && row != null && row.HoldText.EndsWith(" · INTENSIVA", StringComparison.Ordinal)
                               && model.StrategicSummary.StartsWith("SECTORES SOSTENIDOS: ", StringComparison.Ordinal);
            }
        }
    }
}
