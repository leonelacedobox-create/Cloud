using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Retaguardia.Combat.Cadre;
using Retaguardia.Combat.Garrison;
using Retaguardia.Composition;
using Retaguardia.Core;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy.Personnel;
using Retaguardia.Presentation;
using Retaguardia.SaveSystem;

namespace Retaguardia.Headless
{
    internal static partial class FeatureScenarios
    {
        private const int CadreDays = 7;
        private const int CadreTwinSave = 3 * 1440 + 410;
        private const int CadreDesignateAt = 5 * 1440 + 720;

        /// <summary>Lo que se mide de una campaña del escenario del cuadro.</summary>
        private sealed class CadreLedger
        {
            public readonly DoctrineLedger Doc = new DoctrineLedger();
            public readonly CadreModel Tab = new CadreModel();
            public bool Designate;
            public int DesignatedSerial = -1;
            public string DesignatedName = string.Empty;
            public bool DesignatedOk;
            public int Hours, ProposalFaults, MemberFaults, Refreshes, ReadOnlyBreaks, Announcements;
            public long FirstMinute = -1, FullAt = -1, AnnounceSeq = -1;
            public ulong HashBefore;
            public double LeadersFirst = -1, KeyFirst = -1, RearFirst = -1;
            public int VeteransFirst = -1, RearGradeFirst = -1;
        }

        /// <summary>
        /// 0.0.63: cuadro de veteranos entre campañas. Tres campañas encadenadas de 7 días con la conducción del escenario
        /// de doctrina; el frente combate solo. En la primera, el mando designa el día 5 al hombre con más combates que
        /// queda fuera de las plazas. Una línea SIN CUADRO con la misma semilla deja las plazas a cero antes de cada
        /// repliegue. Comprueba que el cuadro no altera la campaña en curso, la propuesta hora a hora (mínimo, plazas,
        /// designados primero, un maestro por oficio), el paso con el repliegue con relevo en el sitio (misma plantilla y
        /// filiación, experiencia conservada, plazas de jefe primero, maestros en su oficio), la ventaja al abrir, la suerte
        /// de los incorporados con la relación de caídos, la hoja de servicio en la tercera campaña, una gemela de la
        /// segunda guardada y cargada el día 3, la pestaña PERSONAL y el coste.
        /// </summary>
        private static void Cadre(Report report, ulong seed)
        {
            GameManager a1 = Program.CreateGame(seed);
            a1.Start();
            GameManager n1 = Program.CreateGame(seed);
            n1.Start();
            int tps = a1.Config.TicksPerSecond;
            var c1 = new CadreLedger { Designate = true };
            var cn1 = new CadreLedger();
            for (int minute = 1; minute <= CadreDays * 1440; minute++)
            {
                CadreMinute(a1, minute, c1, tps, false);
                CadreMinute(n1, minute, cn1, tps, false);
            }

            GarrisonState ga1 = a1.Context.Services.Get<GarrisonState>(), gn1 = n1.Context.Services.Get<GarrisonState>();
            bool neutral1 = c1.HashBefore != 0 && c1.HashBefore == cn1.HashBefore && ga1.TotalKilled == gn1.TotalKilled && ga1.TotalWounded == gn1.TotalWounded
                            && ga1.Soldiers.Select(x => x.Experience).SequenceEqual(gn1.Soldiers.Select(x => x.Experience));
            CadreState s1 = a1.Context.Services.Get<CadreState>();
            var proposal = new List<CadreCandidate>();
            s1.Proposal(CadreKind.Front, proposal);
            List<CadreCandidate> front1 = proposal.Where(c => c.Selected).ToList();
            s1.Proposal(CadreKind.Rear, proposal);
            List<CadreCandidate> rear1 = proposal.Where(c => c.Selected).ToList();
            var carried1 = front1.ToDictionary(c => c.Soldier.FullName, c => c.Carried);
            var masters1 = rear1.ToDictionary(c => c.Staff.Name, c => c.Carried);
            bool designatedPasses = c1.DesignatedSerial < 0 || front1.Any(c => c.Serial == c1.DesignatedSerial);
            int killed1 = a1.Context.Services.Get<GarrisonState>().TotalKilled;
            NoCadre(n1);
            RegroupOutcome o1 = PrsRegroup(a1);
            RegroupOutcome on1 = PrsRegroup(n1);
            a1.Dispose();
            n1.Dispose();
            if (!o1.Executed || !on1.Executed)
            {
                report.Check("CUADRO: repliegue de la campaña 1 ejecutado", false);
                o1.Game?.Dispose();
                on1.Game?.Dispose();
                return;
            }

            // Campaña 2 con el cuadro frente a la línea sin cuadro; gemela archivada tras el repliegue.
            GameManager a2 = o1.Game, n2 = on1.Game;
            CadreState s2 = a2.Context.Services.Get<CadreState>(), sn2 = n2.Context.Services.Get<CadreState>();
            GarrisonState g2 = a2.Context.Services.Get<GarrisonState>(), gn2 = n2.Context.Services.Get<GarrisonState>();
            RearPersonnelState r2 = a2.Context.Services.Get<RearPersonnelState>(), rn2 = n2.Context.Services.Get<RearPersonnelState>();
            int relievedFront = 0;
            for (int i = 0; i < g2.Soldiers.Count && i < gn2.Soldiers.Count; i++) if (g2.Soldiers[i].FullName != gn2.Soldiers[i].FullName) relievedFront++;
            bool inPlace = g2.Soldiers.Count == gn2.Soldiers.Count && g2.NextSerial == gn2.NextSerial && r2.Staff.Count == rn2.Staff.Count
                           && g2.Soldiers.Select(x => x.Serial).SequenceEqual(gn2.Soldiers.Select(x => x.Serial)) && relievedFront == s2.InductedFront
                           && sn2.Members.Count == 0;
            List<CadreMember> inducted = s2.Members.ToList();
            bool legacy2 = s2.Campaign == 2 && s2.InductedFront == front1.Count && s2.InductedRear == rear1.Count
                           && inducted.Where(m => m.Kind == CadreKind.Front).All(m =>
                           {
                               Soldier x = g2.BySerial(m.Serial);
                               double want;
                               return x != null && carried1.TryGetValue(x.FullName, out want) && Math.Abs(x.Experience - want) < 1e-6 && m.Campaigns == 2
                                      && m.FirstCampaign == 1 && x.Squad != null && x.Rank.Grade <= x.Post.Rank.Grade;
                           })
                           && inducted.Where(m => m.Kind == CadreKind.Rear).All(m =>
                           {
                               RearStaffMember x = r2.BySerial(m.Serial);
                               double want;
                               return x != null && x.Origin == RearOrigin.Cadre && masters1.TryGetValue(x.Name, out want) && Math.Abs(x.ExperienceDays - want) < 1e-6;
                           });
            CadreMember top = inducted.Where(m => m.Kind == CadreKind.Front).OrderByDescending(m => m.Experience).FirstOrDefault();
            bool leaderFirst = top != null && g2.BySerial(top.Serial).Post.Role == CrewRole.Leader;
            var saves0 = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
            saves0.Save(a2, SaveReason.Regroup);
            LoadOutcome load0 = saves0.Load(cfg => Program.CreateGameUnstarted(cfg), a2.Config);
            GameManager w2 = load0.Game;
            bool twinStart = load0.Status == LoadStatus.Loaded && load0.Warnings.Count == 0 && w2 != null && w2.ComputeStateHash() == a2.ComputeStateHash();
            var c2 = new CadreLedger();
            var cw2 = new CadreLedger();
            var cn2 = new CadreLedger();
            bool twinMid = false;
            string twinState = string.Empty;
            for (int minute = 1; minute <= CadreDays * 1440; minute++)
            {
                CadreMinute(a2, minute, c2, tps, true);
                CadreMinute(n2, minute, cn2, tps, false);
                if (w2 != null) CadreMinute(w2, minute, cw2, tps, false);
                if (minute != CadreTwinSave || w2 == null) continue;
                var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                saves.Save(w2, SaveReason.Manual);
                LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), w2.Config);
                CadreState lc = load.Game != null ? load.Game.Context.Services.Get<CadreState>() : null;
                twinMid = load.Status == LoadStatus.Loaded && load.Warnings.Count == 0 && lc != null && lc.Announced && lc.Members.Count == s2.Members.Count
                          && lc.CampaignLosses == s2.CampaignLosses && load.Game.ComputeStateHash() == a2.ComputeStateHash();
                twinState = lc != null ? lc.Serving(CadreKind.Front) + " VETERANOS Y " + lc.Serving(CadreKind.Rear) + " MAESTROS EN EL CUADRO · BAJAS " + lc.CampaignLosses : "CARGA " + load.Status;
                w2.Dispose();
                w2 = load.Game;
            }

            bool twinEnd = w2 != null && w2.ComputeStateHash() == a2.ComputeStateHash();
            w2?.Dispose();
            bool edge = c2.LeadersFirst > cn2.LeadersFirst && c2.KeyFirst > cn2.KeyFirst && c2.VeteransFirst > cn2.VeteransFirst && c2.RearFirst > cn2.RearFirst;
            int killed2 = g2.TotalKilled, killedN2 = gn2.TotalKilled;
            bool fates = s2.Members.Where(m => m.Fate == CadreFate.Fallen).All(m => g2.Register.Any(r => r.Serial == m.Serial && r.Kind == CasualtyKind.Killed))
                         && s2.Members.Where(m => m.InCadre && m.Kind == CadreKind.Front).All(m => g2.BySerial(m.Serial) != null)
                         && s2.Members.Where(m => m.InCadre && m.Kind == CadreKind.Rear).All(m => r2.BySerial(m.Serial) != null)
                         && s2.TotalFallen == s2.Members.Count(m => m.Fate == CadreFate.Fallen)
                         && Math.Abs(a2.Context.Counters.Get(CadreSystem.FallenCounter) - s2.TotalFallen) < 1e-9
                         && s2.Memorial.Count == Math.Min(CadreState.MaxMemorial, s2.TotalFallen) && c2.MemberFaults == 0;
            s2.Proposal(CadreKind.Front, proposal);
            List<CadreCandidate> front2 = proposal.Where(c => c.Selected).ToList();
            int repeated = front2.Count(c => c.Campaigns == 2);
            s2.Proposal(CadreKind.Rear, proposal);
            int repeatedRear = proposal.Count(c => c.Selected && c.Campaigns == 2);
            int fallen2 = s2.TotalFallen, carried2 = s2.TotalCarried;
            NoCadre(n2);
            RegroupOutcome o2 = PrsRegroup(a2);
            RegroupOutcome on2 = PrsRegroup(n2);
            on2.Game?.Dispose();
            GameManager a3 = o2.Game;
            CadreState s3 = a3 != null ? a3.Context.Services.Get<CadreState>() : null;
            bool legacy3 = s3 != null && s3.Campaign == 3 && s3.InductedFront == front2.Count
                           && s3.Members.Count(m => m.Kind == CadreKind.Front && m.Campaigns == 3 && m.FirstCampaign == 1) == repeated
                           && s3.Members.Count(m => m.Kind == CadreKind.Rear && m.Campaigns == 3 && m.FirstCampaign == 1) == repeatedRear
                           && s3.Members.Count(m => m.Campaigns == 2 && m.FirstCampaign == 2) == s3.Members.Count - repeated - repeatedRear
                           && s3.TotalFallen == fallen2 && s3.Memorial.Count == Math.Min(CadreState.MaxMemorial, fallen2)
                           && s3.TotalCarried == carried2 + s3.Members.Count;

            // Campaña 3: primer minuto y archivo tras el repliegue.
            bool start3 = false, archived = false;
            var c3 = new CadreLedger();
            if (a3 != null)
            {
                for (int minute = 1; minute <= 60; minute++) CadreMinute(a3, minute, c3, tps, false);
                start3 = s3.Announced && c3.Announcements == 1 && c3.AnnounceSeq >= 0;
                var saves = new SaveGameService(new MemorySaveStorage(), new SaveOptions { ApplyOfflineProgress = false });
                bool saved = saves.Save(a3, SaveReason.Regroup);
                LoadOutcome load = saves.Load(cfg => Program.CreateGameUnstarted(cfg), new GameConfig());
                CadreState b = load.Game != null ? load.Game.Context.Services.Get<CadreState>() : null;
                archived = saved && load.Status == LoadStatus.Loaded && load.Warnings.Count == 0 && b != null && b.Members.Count == s3.Members.Count
                           && b.Campaign == 3 && b.TotalCarried == s3.TotalCarried && load.Game.ComputeStateHash() == a3.ComputeStateHash();
                load.Game?.Dispose();
            }

            Line("CAMPAÑA 1: CUADRO DEL FRENTE CUBIERTO " + CadreWhen(c1.FullAt) + " · DESIGNADO EL DÍA 5: " + (c1.DesignatedName.Length > 0 ? c1.DesignatedName : "NADIE")
                 + " · PROPUESTA AL REPLIEGUE: " + front1.Count + " VETERANOS Y " + rear1.Count + " MAESTROS · " + killed1 + " MUERTOS EN LA GUARNICIÓN");
            Line("   PASAN: " + string.Join("; ", front1.Select(c => c.Name + " " + CadreState.Number(c.Experience) + "→" + CadreState.Number(c.Carried))));
            Line("CAMPAÑA 2 AL ABRIR: " + s2.InductedFront + " VETERANOS RELEVAN EN EL SITIO (" + relievedFront + " HOMBRES DISTINTOS DE LA LÍNEA SIN CUADRO, MISMA PLANTILLA Y FILIACIÓN) · "
                 + s2.InductedRear + " MAESTROS");
            Line("   EXPERIENCIA MEDIA DE LOS JEFES DE ESCUADRA " + CadreState.Number(c2.LeadersFirst) + " (SIN CUADRO " + CadreState.Number(cn2.LeadersFirst) + ") · DE LAS PLAZAS DE JEFE Y TIRADOR "
                 + CadreState.Number(c2.KeyFirst) + " (SIN CUADRO " + CadreState.Number(cn2.KeyFirst) + ") · VETERANOS EN LA GUARNICIÓN " + c2.VeteransFirst + " (SIN CUADRO " + cn2.VeteransFirst + ")");
            Line("   DÍAS DE OFICIO DEL MÁS ANTIGUO DE CADA OFICIO " + CadreState.Number(c2.RearFirst) + " (SIN CUADRO " + CadreState.Number(cn2.RearFirst) + ") · VETERANOS Y DECANOS DE RETAGUARDIA "
                 + c2.RearGradeFirst + " (SIN CUADRO " + cn2.RearGradeFirst + ")");
            Line("CAMPAÑA 2 AL CIERRE: BAJAS DEL CUADRO " + s2.CampaignLosses + " (CAÍDOS " + s2.TotalFallen + " · EVACUADOS " + s2.Members.Count(m => m.Fate == CadreFate.Evacuated)
                 + " · OTRAS " + s2.Members.Count(m => m.Fate == CadreFate.Discharged) + ") · MUERTOS EN LA GUARNICIÓN " + killed2 + " (SIN CUADRO " + killedN2
                 + ") · REPITEN EN EL CUADRO " + repeated + " VETERANOS Y " + repeatedRear + " MAESTROS");
            if (s2.Memorial.Count > 0) Line("   RELACIÓN DE CAÍDOS: " + string.Join("; ", s2.Memorial.Select(f => f.Name + " (" + f.Place + ")")));
            Line("CAMPAÑA 3: " + (s3 != null ? s3.Members.Count(m => m.Campaigns == 3) + " HOMBRES EN SU TERCERA CAMPAÑA · " + s3.TotalCarried + " PASOS CON EL REPLIEGUE EN TOTAL · ARCHIVADA Y CARGADA "
                                                + (archived ? "CONFORME" : "CON DIFERENCIAS") : "NO ABIERTA"));
            Line("PESTAÑA PERSONAL (CAMPAÑA 2): " + c2.Tab.HeaderText + " · " + c2.Tab.InductedText);
            Line("   " + c2.Tab.FrontText + " · " + c2.Tab.RearText);
            Line("GEMELA DE LA CAMPAÑA 2 ARCHIVADA TRAS EL REPLIEGUE Y GUARDADA DE NUEVO EN EL MIN " + CadreTwinSave + ": " + twinState);

            report.Check("CUADRO: en la campaña 1 el cuadro no altera la partida (la línea sin cuadro es idéntica salvo la designación) y la propuesta se cubre con hombres de la dotación",
                neutral1 && c1.FullAt >= 0 && front1.Count == 6 && rear1.Count > 0);
            report.Check("PROPUESTA: cada hora en punto, plazas cubiertas hasta el tope con hombres sobre el mínimo, designados primero y un maestro por oficio",
                c1.Hours > 0 && c1.ProposalFaults == 0 && c2.ProposalFaults == 0 && cn2.ProposalFaults == 0);
            report.Check("DESIGNACIÓN: el designado el día 5 fuera de plazas pasa con el repliegue por delante de la experiencia", c1.DesignatedOk && designatedPasses);
            report.Check("RELEVO: la campaña 2 abre con el cuadro en el sitio de la dotación inicial: misma plantilla, filiación y secuencia que la línea sin cuadro",
                inPlace);
            report.Check("LEGADO 1: cada veterano con su experiencia conservada y su hoja de servicio en una plaza de escuadra sin pasar de su empleo, el de más experiencia en una de jefe; cada maestro en su oficio",
                legacy2 && leaderFirst);
            report.Check("APERTURA: un solo parte de incorporación en el primer minuto de cada campaña con cuadro y ninguno sin él",
                c2.Announcements == 1 && c2.AnnounceSeq >= 0 && cn2.Announcements == 0 && c1.Announcements == 0);
            report.Check("VENTAJA: con el cuadro la campaña 2 abre con jefes y tiradores más experimentados, más veteranos y maestros más antiguos",
                edge);
            report.Check("SUERTE: cada caído del cuadro figura en la relación de bajas como muerto, suma al contador y a la relación de caídos; los que siguen están en la relación",
                fates);
            report.Check("LEGADO 2: la campaña 3 recibe el cuadro con las campañas de cada hombre y la relación de caídos, abre con su parte y se archiva y carga igual",
                legacy3 && start3 && archived);
            report.Check("CUADRO: gemela de la campaña 2 archivada tras el repliegue y guardada de nuevo el día 3, idéntica hasta el final",
                twinStart && twinMid && twinEnd);
            report.Check("PESTAÑA PERSONAL: cuadro de veteranos, propuesta e incorporados sin alterar la partida",
                c2.Refreshes > 0 && c2.ReadOnlyBreaks == 0 && c2.Tab.Visible && c2.Tab.Members.Count == s2.Members.Count && c2.Tab.Front.Count > 0);

            // Coste: la campaña 3 seis horas, tras calentar.
            if (a3 != null)
            {
                for (int minute = 61; minute <= 360; minute++) CadreMinute(a3, minute, c3, tps, false);
                long measured = 6L * 60 * tps;
                long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
                var watch = System.Diagnostics.Stopwatch.StartNew();
                a3.Step(measured);
                watch.Stop();
                double us = watch.Elapsed.TotalMilliseconds * 1000.0 / measured, perCycle = (double)(GC.GetAllocatedBytesForCurrentThread() - bytesBefore) / measured;
                var model = new CadreModel();
                var refresh = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 20; i++) model.Refresh(a3);
                refresh.Stop();
                double ms = refresh.Elapsed.TotalMilliseconds / 20;
                Line("COSTE CON EL CUADRO DE VETERANOS: " + us.ToString("0.0", CultureInfo.InvariantCulture) + " µS/CICLO · " + perCycle.ToString("0.0", CultureInfo.InvariantCulture)
                     + " B/CICLO · REFRESCO DEL CUADRO " + ms.ToString("0.00", CultureInfo.InvariantCulture) + " MS");
                report.Check("CUADRO: coste estable (< 45 µs y < 128 B por ciclo; cuadro < 10 ms)", us < 45 && perCycle < 128 && ms < 10);
                a3.Dispose();
            }

            a2.Dispose();
            n2.Dispose();
        }

        private static string CadreWhen(long minute) => minute >= 0 ? RearPersonnelState.When(minute) : "NUNCA";

        /// <summary>Línea sin cuadro: plazas a cero antes del repliegue.</summary>
        private static void NoCadre(GameManager g)
        {
            g.Context.Modifiers.SetSource("scenario:nocadre", new[]
            {
                new StatModifier(StatKeys.CadreFront, ModifierKind.Add, -100),
                new StatModifier(StatKeys.CadreRear, ModifierKind.Add, -100),
            });
        }

        /// <summary>Un minuto: designación del día 5, conducción de doctrina y medidas del cuadro.</summary>
        private static void CadreMinute(GameManager g, int minute, CadreLedger l, int tps, bool tabs)
        {
            CadreState s = g.Context.Services.Get<CadreState>();
            GarrisonState garrison = g.Context.Services.Get<GarrisonState>();
            DesignateCadreCommand queued = null;
            if (minute == CadreDesignateAt) l.HashBefore = g.ComputeStateHash();
            if (l.Designate && minute == CadreDesignateAt)
            {
                var list = new List<CadreCandidate>();
                s.Proposal(CadreKind.Front, list);
                CadreCandidate pick = list.Where(c => !c.Selected).OrderByDescending(c => c.Engagements).ThenBy(c => c.Serial).FirstOrDefault();
                if (pick != null)
                {
                    l.DesignatedSerial = pick.Serial;
                    l.DesignatedName = pick.Name;
                    queued = new DesignateCadreCommand(CadreKind.Front, pick.Serial);
                    g.Enqueue(queued);
                }
            }

            DocMinute(g, minute, l.Doc, tps, false);
            long now = s.Now;
            if (queued != null) l.DesignatedOk = queued.Result == CadreResult.Ok && queued.Designated && s.IsDesignated(CadreKind.Front, l.DesignatedSerial);
            if (l.FirstMinute < 0)
            {
                l.FirstMinute = now;
                var leaders = new List<double>();
                var key = new List<double>();
                foreach (Soldier x in garrison.Soldiers)
                {
                    CrewSlotDefinition post = x.Post;
                    if (post == null) continue;
                    if (post.Role == CrewRole.Leader) leaders.Add(x.Experience);
                    if (post.Role == CrewRole.Leader || post.Role == CrewRole.Gunner || post.Role == CrewRole.Marksman) key.Add(x.Experience);
                }

                l.LeadersFirst = leaders.Count > 0 ? leaders.Average() : 0;
                l.KeyFirst = key.Count > 0 ? key.Average() : 0;
                l.VeteransFirst = garrison.Soldiers.Count(x => x.Veterancy == Veterancy.Veteran);
                RearPersonnelState rear = g.Context.Services.Get<RearPersonnelState>();
                l.RearFirst = rear.Staff.GroupBy(m => m.Trade).Select(t => t.Max(m => m.ExperienceDays)).DefaultIfEmpty(0).Average();
                l.RearGradeFirst = rear.Staff.Count(m => m.Grade >= 2);
            }

            Core.Logging.LogEntry e = g.Log.FindLatestContaining("CUADRO DE VETERANOS INCORPORADO");
            if (e.IsValid && e.Sequence != l.AnnounceSeq)
            {
                l.AnnounceSeq = e.Sequence;
                l.Announcements++;
            }

            if (l.FullAt < 0 && s.FullReported) l.FullAt = now;
            if (now % 60 == 0)
            {
                l.Hours++;
                if (!CadreProposalOk(s, CadreKind.Front) || !CadreProposalOk(s, CadreKind.Rear)) l.ProposalFaults++;
                RearPersonnelState rear = s.RearStaff;
                foreach (CadreMember m in s.Members)
                {
                    if (!m.InCadre) continue;
                    bool present = m.Kind == CadreKind.Front ? garrison.BySerial(m.Serial) != null : rear != null && rear.BySerial(m.Serial) != null;
                    if (!present) l.MemberFaults++;
                }
            }

            if (tabs && minute % 60 == 45)
            {
                ulong hash = g.ComputeStateHash();
                l.Tab.Refresh(g);
                l.Refreshes++;
                if (hash != g.ComputeStateHash()) l.ReadOnlyBreaks++;
            }
        }

        /// <summary>Plazas cubiertas hasta el tope, todos sobre el mínimo, designados vivos primero y seleccionados, un maestro por oficio.</summary>
        private static bool CadreProposalOk(CadreState s, CadreKind kind)
        {
            CadreDefinition d = s.DefinitionOf(kind);
            if (d == null) return true;
            var list = new List<CadreCandidate>();
            s.Proposal(kind, list);
            int capacity = s.CapacityOf(kind), selected = list.Count(c => c.Selected);
            if (list.Any(c => c.Experience < d.Minimum - 1e-9)) return false;
            if (kind == CadreKind.Front && selected != Math.Min(capacity, list.Count)) return false;
            if (selected > capacity) return false;
            if (list.Where(c => c.Designated).Any(c => !c.Selected)) return false;
            int firstPlain = list.FindIndex(c => !c.Designated);
            if (firstPlain >= 0 && list.Skip(firstPlain).Any(c => c.Designated)) return false;
            if (kind == CadreKind.Rear)
            {
                if (list.Where(c => c.Selected).GroupBy(c => c.Trade).Any(t => t.Count() > d.PerTrade)) return false;
                int room = list.GroupBy(c => c.Trade).Sum(t => Math.Min(d.PerTrade, t.Count()));
                if (selected != Math.Min(capacity, room)) return false;
            }

            return true;
        }
    }
}
