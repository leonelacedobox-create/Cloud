using Retaguardia.Combat.Evacuation;
using Retaguardia.Combat.Fatigue;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;

namespace Retaguardia.Combat.Operations
{
    /// <summary>Resultado de una orden a la Jefatura de Operaciones (0.0.55).</summary>
    public enum OperationsResult : byte
    {
        Done = 0,
        Invalid = 1,
        Locked = 2,
        NoChange = 3,

        /// <summary>La propuesta ya no está pendiente.</summary>
        Closed = 4,

        /// <summary>La situación cambió y la propuesta ya no procede.</summary>
        Lapsed = 5,

        /// <summary>La medida no se pudo cursar.</summary>
        Failed = 6,
    }

    /// <summary>Lo que pide cada medida en un sector y cómo se cursa: lo comparten el sistema y las órdenes del mando.</summary>
    public static class FrontOperationsActions
    {
        public static string Label(OperationsResult result)
        {
            switch (result)
            {
                case OperationsResult.Done: return "ORDEN CURSADA";
                case OperationsResult.Locked: return "JEFATURA DE OPERACIONES SIN ENLACE CON LOS SECTORES";
                case OperationsResult.NoChange: return "SIN CAMBIOS";
                case OperationsResult.Closed: return "LA PROPUESTA YA NO ESTÁ PENDIENTE";
                case OperationsResult.Lapsed: return "LA SITUACIÓN CAMBIÓ: LA PROPUESTA YA NO PROCEDE";
                case OperationsResult.Failed: return "MEDIDA NO CURSADA";
                default: return "ORDEN NO VÁLIDA";
            }
        }

        /// <summary>Minutos hasta poder repetir la medida en el sector.</summary>
        public static int Cooldown(OperationsMeasure m, bool ok)
        {
            switch (m)
            {
                case OperationsMeasure.Posture: return ok ? 60 : 120;
                case OperationsMeasure.Form:
                case OperationsMeasure.DepotLift:
                case OperationsMeasure.Evacuate: return 720;
                default: return 360;
            }
        }

        public static SectorStatus StatusOf(FrontOperationsState state, FrontSector f)
        {
            if (f.Fallen) return SectorStatus.Fallen;
            SectorIntegrity si = state.Integrity.Active ? state.Integrity.Of(f) : null;
            return si != null ? si.Status : f.Status;
        }

        private static int From(FrontOperationsState state, FrontAssessment level, int fallback)
        {
            FrontAssessmentDefinition d = state.Catalog.AssessmentOf(level);
            return d != null ? d.From : fallback;
        }

        /// <summary>
        /// Postura que pide el sector por su tensión, su amenaza y su estado, sin pasar del techo que permite su
        /// tiempo restante de combate.
        /// </summary>
        public static SectorPosture Desired(FrontOperationsState state, SectorOperations s)
        {
            SectorStatus status = StatusOf(state, s.Front);
            int threat = s.Steps[(int)TensionFactor.Threat];
            SectorPosture wanted = SectorPosture.Normal;
            if (s.Tension >= From(state, FrontAssessment.Critical, 45) || threat >= (int)ThreatBand.Horde || status >= SectorStatus.Red) wanted = SectorPosture.Maximum;
            else if (s.Tension >= From(state, FrontAssessment.Tense, 25) || threat >= (int)ThreatBand.High || status >= SectorStatus.Amber) wanted = SectorPosture.Reinforced;
            SectorPosture cap = Ceiling(s);
            return wanted > cap ? cap : wanted;
        }

        /// <summary>
        /// Techo de postura por el tiempo restante de combate: la alerta reforzada y la máxima multiplican el
        /// consumo del puesto (×1,25 y ×1,6). Solo con el TRC SOSTENIDO se llega a MÁXIMA; AJUSTADO, REFORZADA;
        /// BAJO o peor, NORMAL: un sector sin munición cae antes por mucha alerta que tenga.
        /// </summary>
        public static SectorPosture Ceiling(SectorOperations s)
        {
            int endurance = s.Steps[(int)TensionFactor.Endurance];
            if (endurance >= (int)EnduranceLevel.Low) return SectorPosture.Normal;
            if (endurance >= (int)EnduranceLevel.Tight) return SectorPosture.Reinforced;
            return SectorPosture.Maximum;
        }

        private static string EnduranceWord(int level)
        {
            switch ((EnduranceLevel)level)
            {
                case EnduranceLevel.Tight: return "AJUSTADO";
                case EnduranceLevel.Low: return "BAJO";
                case EnduranceLevel.Critical: return "CRÍTICO";
                case EnduranceLevel.Exhausted: return "AGOTÁNDOSE";
                default: return "SUFICIENTE";
            }
        }

        /// <summary>"TENSIÓN 37 (ESTADO +25 · AMENAZA +10 · FATIGA +2)", compuesto en <paramref name="into"/>.</summary>
        private static TextComposer AddTension(TextComposer into, FrontOperationsState state, SectorOperations s)
            => state.AddBreakdown(into.Add("TENSIÓN ").Add(s.Tension).Add(" ("), s).Add(')');

        private static int OpenPlaces(FrontSector f)
        {
            int n = 0;
            for (int i = 0; i < f.Squads.Count; i++)
            {
                Squad q = f.Squads[i];
                int open = q.Absent - q.WoundedHeld - q.Inbound;
                if (open > 0) n += open;
            }

            return n;
        }

        private static bool FallRisk(FrontOperationsState state, FrontSector f, out string risk)
        {
            risk = string.Empty;
            if (StatusOf(state, f) < SectorStatus.Red) return false;
            SectorIntegrity si = state.Integrity.Active ? state.Integrity.Of(f) : null;
            if (si == null || si.RiskText.Length == 0) return false;
            risk = si.RiskText;
            return true;
        }

        /// <summary>
        /// ¿Pide el sector la medida? Con su argumento; su texto y su motivo se componen en <paramref name="text"/> y
        /// <paramref name="reason"/>, que empiezan vacíos (0.0.96: antes los devolvía en cadenas, cada una concatenada).
        /// </summary>
        public static bool Want(FrontOperationsState state, SimulationContext context, SectorOperations s, OperationsMeasure m, long now, out int arg, TextComposer text, TextComposer reason)
        {
            Guard.NotNull(text, nameof(text));
            Guard.NotNull(reason, nameof(reason));
            text.Begin();
            reason.Begin();
            return Want(state, context, s, m, now, true, out arg, text, reason);
        }

        /// <summary>Si la medida procede y con qué argumento, sin componer textos (repaso de cada 30 min, sin asignaciones).</summary>
        public static bool Want(FrontOperationsState state, SimulationContext context, SectorOperations s, OperationsMeasure m, long now, out int arg)
            => Want(state, context, s, m, now, false, out arg, null, null);

        private static bool Want(FrontOperationsState state, SimulationContext context, SectorOperations s, OperationsMeasure m, long now, bool describe, out int arg, TextComposer text, TextComposer reason)
        {
            arg = 0;
            FrontSector f = s.Front;
            if (f.Fallen) return false;
            string cs = f.Callsign;
            switch (m)
            {
                case OperationsMeasure.Posture:
                {
                    if (s.VetoUntil > now) return false;
                    SectorPosture desired = Desired(state, s), current = f.Posture, cap = Ceiling(s);
                    if (desired > current)
                    {
                        arg = (int)desired;
                        if (describe) AddTension(reason, state, s);
                    }
                    else if (current > cap)
                    {
                        arg = (int)cap;
                        if (describe) reason.Add("TIEMPO DE COMBATE ").Add(EnduranceWord(s.Steps[(int)TensionFactor.Endurance])).Add(": SE REBAJA LA ALERTA PARA AHORRAR MUNICIÓN");
                    }
                    else if (desired < current && s.CalmSince >= 0 && now - s.CalmSince >= FrontOperationsState.CalmMinutes)
                    {
                        arg = (int)current - 1;
                        if (describe) AddTension(reason.Add("12 H DE CALMA EN EL SECTOR, "), state, s);
                    }
                    else return false;

                    if (describe) text.Add("POSTURA ").Add(PerimeterState.Label((SectorPosture)arg)).Add(" EN ").Add(cs);
                    return true;
                }

                case OperationsMeasure.Rotation:
                {
                    SectorRotation rot = state.Fatigue != null ? state.Fatigue.Of(f) : null;
                    int exhausted = s.Steps[(int)TensionFactor.Fatigue];
                    if (rot == null || rot.Auto || exhausted <= 0) return false;
                    if (describe) text.Add("ROTACIÓN AUTOMÁTICA DE ESCUADRAS EN ").Add(cs);
                    if (describe) reason.Add(exhausted >= 3 ? "TRES O MÁS ESCUADRAS AGOTADAS" : exhausted == 1 ? "UNA ESCUADRA AGOTADA" : "DOS ESCUADRAS AGOTADAS").Add(" EN LA LÍNEA");
                    return true;
                }

                case OperationsMeasure.Replace:
                {
                    if (state.Garrison.AutoReplace || state.Garrison.ReserveCount <= 0 || s.Steps[(int)TensionFactor.Manning] <= 0) return false;
                    int open = OpenPlaces(f);
                    if (open <= 0) return false;
                    if (describe) text.Add("CUBRIR LAS BAJAS DE ").Add(cs).Add(" CON LA RESERVA");
                    if (describe) reason.Add(open).Add(open == 1 ? " PLAZA SIN CUBRIR" : " PLAZAS SIN CUBRIR").Add(", ").Add(f.Manned).Add(" DE ").Add(f.Establishment).Add(" HOMBRES EN POSICIÓN");
                    return true;
                }

                case OperationsMeasure.Form:
                {
                    SquadDefinition d = state.Reinforcement;
                    if (d == null || s.Tension < From(state, FrontAssessment.Tense, 25) || StatusOf(state, f) >= SectorStatus.Red) return false;
                    if (!GarrisonState.HasFreeSlot(f) || state.Garrison.ReserveCount < d.Men) return false;
                    if (state.Evacuation != null && state.Evacuation.OperationIn(f) != null) return false;
                    // Un refuerzo en un sector sin munición para sostenerlo solo acelera su caída.
                    if (s.Steps[(int)TensionFactor.Endurance] >= (int)EnduranceLevel.Low) return false;
                    if (describe) text.Add("FORMAR UNA ").Add(d.Name).Add(" DE REFUERZO PARA ").Add(cs);
                    if (describe) AddTension(reason, state, s).Add(" CON PLAZA DE ESCUADRA LIBRE");
                    return true;
                }

                case OperationsMeasure.Build:
                {
                    if (StatusOf(state, f) >= SectorStatus.Red) return false;
                    // Solo obras que el mando puede ordenar ya: autorizadas y con el material en Base Central.
                    EconomyState economy;
                    IUnlockQuery unlocks;
                    context.Services.TryGet(out economy);
                    context.Services.TryGet(out unlocks);
                    for (int i = 0; i < f.Positions.Count; i++)
                    {
                        FieldPosition p = f.Positions[i];
                        if (p.Built) continue;
                        if (p.Definition.Unlock.Length > 0 && (unlocks == null || !unlocks.IsUnlocked(p.Definition.Unlock))) continue;
                        if (economy == null || !economy.Base.CanAfford(p.Definition.Cost)) continue;
                        bool queued = false;
                        for (int k = 0; k < f.Jobs.Count && !queued; k++) queued = f.Jobs[k].Position == p;
                        if (queued) continue;
                        arg = i;
                        if (describe) text.Add("CONSTRUIR ").Add(p.Name).Add(" EN ").Add(cs);
                        if (describe) AddTension(reason.Add("POSICIÓN SIN CONSTRUIR, "), state, s);
                        return true;
                    }

                    return false;
                }

                case OperationsMeasure.DepotLift:
                case OperationsMeasure.Evacuate:
                {
                    EvacuationPlanDefinition plan = m == OperationsMeasure.DepotLift ? state.DepotPlan : state.FullPlan;
                    string risk;
                    if (plan == null || state.Evacuation == null || !FallRisk(state, f, out risk)) return false;
                    if (EvacuationResults.Check(context, state.Evacuation, f, plan) != EvacuationResult.Done) return false;
                    // Sin carga que merezca la columna, la saca del depósito no se propone ni se cursa.
                    double kg = m == OperationsMeasure.DepotLift ? state.Evacuation.Forecast(plan, f).DepotKg : 0;
                    if (m == OperationsMeasure.DepotLift && kg < FrontOperationsState.MinLiftKg) return false;
                    if (describe) text.Add(plan.Name).Add(" DE ").Add(cs);
                    if (describe)
                    {
                        reason.Add("SECTOR EN ROJO, ").Add(risk);
                        if (m == OperationsMeasure.DepotLift) EvacuationState.AddKg(reason.Add(", "), kg).Add(" EN EL DEPÓSITO");
                    }
                    return true;
                }
            }

            return false;
        }

        /// <summary>Cursa la medida con la orden del mando que le corresponde.</summary>
        public static bool Run(FrontOperationsState state, SimulationContext context, in TickContext tick, SectorOperations s, OperationsMeasure m, int arg, out string result)
        {
            string id = s.Front.Sector.Id;
            switch (m)
            {
                case OperationsMeasure.Posture:
                {
                    var c = new SetSectorPostureCommand(id, (SectorPosture)arg);
                    c.Execute(context, tick);
                    result = PerimeterResults.Label(c.Result);
                    if (c.Result != PerimeterResult.Done) return false;
                    s.Known = s.Front.Posture;
                    s.CalmSince = -1;
                    return true;
                }

                case OperationsMeasure.Rotation:
                {
                    var c = new SetRotationCommand(id, true);
                    c.Execute(context, tick);
                    result = FatigueCommands.Label(c.Result);
                    return c.Result == RotationResult.Done;
                }

                case OperationsMeasure.Replace:
                {
                    var c = new ReplaceCasualtiesCommand(id);
                    c.Execute(context, tick);
                    result = c.Result == GarrisonResult.Done && c.Sent <= 0 ? "SIN PLAZAS QUE CUBRIR" : GarrisonResults.Label(c.Result);
                    return c.Result == GarrisonResult.Done && c.Sent > 0;
                }

                case OperationsMeasure.Form:
                {
                    if (state.Reinforcement == null)
                    {
                        result = GarrisonResults.Label(GarrisonResult.Invalid);
                        return false;
                    }

                    var c = new FormSquadCommand(id, state.Reinforcement.Id);
                    c.Execute(context, tick);
                    result = GarrisonResults.Label(c.Result);
                    return c.Result == GarrisonResult.Done;
                }

                case OperationsMeasure.Build:
                {
                    if (arg < 0 || arg >= s.Front.Positions.Count)
                    {
                        result = PerimeterResults.Label(PerimeterResult.Invalid);
                        return false;
                    }

                    var c = new OrderFortificationCommand(s.Front.Positions[arg].Definition.Id);
                    c.Execute(context, tick);
                    result = PerimeterResults.Label(c.Result);
                    return c.Result == PerimeterResult.Done;
                }

                default:
                {
                    EvacuationPlanDefinition plan = m == OperationsMeasure.DepotLift ? state.DepotPlan : state.FullPlan;
                    if (plan == null)
                    {
                        result = EvacuationResults.Label(EvacuationResult.Invalid);
                        return false;
                    }

                    var c = new OrderEvacuationCommand(id, plan.Id);
                    c.Execute(context, tick);
                    result = EvacuationResults.Label(c.Result);
                    return c.Result == EvacuationResult.Done;
                }
            }
        }

        internal static bool Ready(SimulationContext context, out FrontOperationsState state, out OperationsResult result)
        {
            if (!context.Services.TryGet(out state) || !state.Configured)
            {
                result = OperationsResult.Invalid;
                return false;
            }

            result = state.Active && state.Perimeter.Active ? OperationsResult.Done : OperationsResult.Locked;
            return result == OperationsResult.Done;
        }
    }

    /// <summary>Delega o retira una competencia en la Jefatura de Operaciones (0.0.55).</summary>
    public sealed class SetFrontDelegationCommand : ISimCommand
    {
        public SetFrontDelegationCommand(FrontDelegation delegation, bool enabled)
        {
            Delegation = delegation;
            Enabled = enabled;
        }

        public FrontDelegation Delegation { get; }

        public bool Enabled { get; }

        public string Name => "DELEGACIÓN EN LA JEFATURA DE OPERACIONES";

        public OperationsResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            FrontOperationsState state;
            OperationsResult result;
            if (!FrontOperationsActions.Ready(context, out state, out result))
            {
                Result = result;
                return;
            }

            if ((int)Delegation < 0 || (int)Delegation >= FrontOperationsState.DelegationCount)
            {
                Result = OperationsResult.Invalid;
                return;
            }

            if (state.IsDelegated(Delegation) == Enabled)
            {
                Result = OperationsResult.NoChange;
                return;
            }

            state.SetDelegated(Delegation, Enabled);
            if (Enabled && Delegation == FrontDelegation.Device)
            {
                // Con el dispositivo delegado, la Jefatura parte de las posturas que encuentra.
                for (int i = 0; i < state.Sectors.Count; i++) state.Sectors[i].Known = state.Sectors[i].Front.Posture;
            }

            string text = Enabled
                ? "COMPETENCIA " + FrontOperationsState.DelegationName(Delegation) + " DELEGADA EN LA JEFATURA DE OPERACIONES: " + FrontOperationsState.DelegationText(Delegation) + "."
                : "COMPETENCIA " + FrontOperationsState.DelegationName(Delegation) + " RETIRADA A LA JEFATURA DE OPERACIONES: SUS MEDIDAS PASAN A PROPUESTAS AL MANDO.";
            state.Record(state.Now, OperationsEntryKind.Delegation, text);
            context.Log.Routine(LogChannel.Combat, FrontOperationsState.Callsign, text);
            Result = OperationsResult.Done;
        }
    }

    /// <summary>El mando aprueba una propuesta de la Jefatura: se cursa la medida en el acto.</summary>
    public sealed class ApproveProposalCommand : ISimCommand
    {
        public ApproveProposalCommand(int number)
        {
            Number = number;
        }

        public int Number { get; }

        public string Name => "APROBACIÓN DE PROPUESTA";

        public OperationsResult Result { get; private set; }

        /// <summary>Texto del resultado de la medida.</summary>
        public string Outcome { get; private set; } = string.Empty;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            FrontOperationsState state;
            OperationsResult result;
            if (!FrontOperationsActions.Ready(context, out state, out result))
            {
                Result = result;
                return;
            }

            OperationsProposal p = state.FindProposal(Number);
            if (p == null)
            {
                Result = OperationsResult.Invalid;
                return;
            }

            if (!p.IsOpen)
            {
                Result = OperationsResult.Closed;
                return;
            }

            long now = state.Now;
            int arg;
            // Solo importa si la medida sigue procediendo y con qué argumento: sin componer su texto ni su motivo (0.0.96).
            if (!FrontOperationsActions.Want(state, context, p.Sector, p.Measure, now, out arg) || arg != p.Arg)
            {
                state.Close(p, ProposalStatus.Lapsed, now, "YA NO PROCEDE");
                state.Record(now, OperationsEntryKind.Lapsed, "PROPUESTA " + p.Number + " SIN OBJETO AL APROBARLA: " + p.Text + ".");
                Result = OperationsResult.Lapsed;
                return;
            }

            string outcome;
            bool ok = FrontOperationsActions.Run(state, context, tick, p.Sector, p.Measure, p.Arg, out outcome);
            p.Sector.Next[(int)p.Measure] = now + FrontOperationsActions.Cooldown(p.Measure, ok);
            state.Close(p, ok ? ProposalStatus.Approved : ProposalStatus.Failed, now, outcome);
            Outcome = outcome;
            string line = "PROPUESTA " + p.Number + (ok ? " APROBADA POR EL MANDO: " : " APROBADA Y NO CURSADA: ") + p.Text + ". " + outcome + ".";
            state.Record(now, ok ? OperationsEntryKind.Approved : OperationsEntryKind.Refused, line);
            if (ok) context.Counters.Increment(CombatCounters.OperationsApproved);
            context.Log.Routine(LogChannel.Combat, FrontOperationsState.Callsign, line);
            Result = ok ? OperationsResult.Done : OperationsResult.Failed;
        }
    }

    /// <summary>El mando desestima una propuesta: la Jefatura no la repite en el sector en 12 h.</summary>
    public sealed class DeclineProposalCommand : ISimCommand
    {
        public DeclineProposalCommand(int number)
        {
            Number = number;
        }

        public int Number { get; }

        public string Name => "PROPUESTA DESESTIMADA";

        public OperationsResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            FrontOperationsState state;
            OperationsResult result;
            if (!FrontOperationsActions.Ready(context, out state, out result))
            {
                Result = result;
                return;
            }

            OperationsProposal p = state.FindProposal(Number);
            if (p == null)
            {
                Result = OperationsResult.Invalid;
                return;
            }

            if (!p.IsOpen)
            {
                Result = OperationsResult.Closed;
                return;
            }

            long now = state.Now;
            p.Sector.Next[(int)p.Measure] = now + FrontOperationsState.DeclineMinutes;
            state.Close(p, ProposalStatus.Declined, now, "DESESTIMADA POR EL MANDO");
            string line = "PROPUESTA " + p.Number + " DESESTIMADA POR EL MANDO: " + p.Text + ". LA JEFATURA NO LA REPITE HASTA " + ThreatState.When(p.Sector.Next[(int)p.Measure]) + ".";
            state.Record(now, OperationsEntryKind.Declined, line);
            context.Log.Routine(LogChannel.Combat, FrontOperationsState.Callsign, line);
            Result = OperationsResult.Done;
        }
    }

    /// <summary>Pide a la Jefatura un parte inmediato de operaciones con el libro desde las 0600.</summary>
    public sealed class RequestOperationsReportCommand : ISimCommand
    {
        public string Name => "PARTE INMEDIATO DE OPERACIONES";

        public OperationsResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            FrontOperationsState state;
            OperationsResult result;
            if (!FrontOperationsActions.Ready(context, out state, out result))
            {
                Result = result;
                return;
            }

            if (state.ReportRequested)
            {
                Result = OperationsResult.NoChange;
                return;
            }

            state.ReportRequested = true;
            state.Touch();
            Result = OperationsResult.Done;
        }
    }
}
