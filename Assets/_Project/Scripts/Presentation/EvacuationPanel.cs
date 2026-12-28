using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Evacuation;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;

namespace Retaguardia.Presentation
{
    /// <summary>Fase del panel de evacuación del sector seleccionado.</summary>
    public enum EvacuationMode : byte
    {
        /// <summary>Sector en pie sin evacuación: planes con su previsión.</summary>
        Planning = 0,

        /// <summary>Evacuación en curso.</summary>
        Operation = 1,

        /// <summary>Sector caído o cedido: solo el registro.</summary>
        Closed = 2,
    }

    /// <summary>Un plan de evacuación con su previsión en el sector seleccionado.</summary>
    public sealed class EvacuationPlanRow
    {
        public string Id { get; internal set; } = string.Empty;

        /// <summary>"REPLIEGUE DEL DEPÓSITO".</summary>
        public string Name { get; internal set; } = string.Empty;

        /// <summary>"DEPÓSITO 1.2 T EN 48 MIN · 4 ESCUADRAS (38 HOMBRES) CADA 20 MIN · SIN PRESIÓN AL SALIR · TOTAL 1 H 20 MIN".</summary>
        public string Text { get; internal set; } = string.Empty;

        /// <summary>"DESDE ÁMBAR · 60 L DE GASÓLEO".</summary>
        public string Requirement { get; internal set; } = string.Empty;

        public string Description { get; internal set; } = string.Empty;

        /// <summary>El plan cede el sector con la retaguardia fuera.</summary>
        public bool Cede { get; internal set; }

        public bool CanOrder { get; internal set; }

        /// <summary>Por qué no se puede ordenar (vacío si se puede).</summary>
        public string Block { get; internal set; } = string.Empty;
    }

    /// <summary>
    /// Panel "EVACUACIÓN DEL SECTOR" de la pestaña FRENTE (0.0.54). Sector en pie: estado y riesgo de
    /// caída, y los tres planes (depósito, armas pesadas, evacuación total con cesión) con su previsión
    /// en el sector (carga del depósito y su tiempo, escuadras, hombres y escalones, bajas por hombre al
    /// salir con el estado de ahora, duración total), lo que exigen y ORDENAR. Con una evacuación en
    /// curso: avance de la saca del depósito, escalones y hombres en marcha, el siguiente en salir, las
    /// bajas y SUSPENDER (salvo con la cesión ordenada). Siempre: registro de evacuaciones y totales.
    /// </summary>
    public sealed class EvacuationPanel
    {
        private readonly List<EvacuationPlanRow> _plans = new List<EvacuationPlanRow>();
        private readonly List<string> _history = new List<string>();

        public bool Visible { get; private set; }

        public EvacuationMode Mode { get; private set; }

        public string SectorId { get; private set; } = string.Empty;

        public string Callsign { get; private set; } = string.Empty;

        /// <summary>"ESTADO ÁMBAR · ÍNDICE 62 % · RIESGO DE CAÍDA EN 9 H" o "SECTOR CEDIDO EL DÍA 3 A LAS 14:20".</summary>
        public string StatusText { get; private set; } = string.Empty;

        public SectorStatus Status { get; private set; }

        public IReadOnlyList<EvacuationPlanRow> Plans => _plans;

        /// <summary>"REPLIEGUE DE ARMAS PESADAS · ORDENADA HACE 35 MIN".</summary>
        public string OperationText { get; private set; } = string.Empty;

        /// <summary>"DEPÓSITO 620 KG DE 1.4 T (44 %) · 31 CAJAS DE MUNICIÓN · 1.5 T POR HORA".</summary>
        public string DepotText { get; private set; } = string.Empty;

        /// <summary>Carga sacada frente a la del inicio (0–1).</summary>
        public double DepotProgress { get; private set; }

        /// <summary>"2 ESCALONES · 2 ESCUADRAS Y 17 HOMBRES EN REPLIEGUE".</summary>
        public string SquadText { get; private set; } = string.Empty;

        /// <summary>"SIGUIENTE ESCALÓN EN 12 MIN: AMP-1/PN (AMETRALLADORA PESADA)" o "RETAGUARDIA CUBRIENDO LA SACA DEL DEPÓSITO".</summary>
        public string NextText { get; private set; } = string.Empty;

        /// <summary>"BAJAS AL SALIR: 1 MUERTO, 0 EVACUADOS, 2 HERIDOS · PRESIÓN 2 % POR HOMBRE".</summary>
        public string LossText { get; private set; } = string.Empty;

        public bool CanSuspend { get; private set; }

        /// <summary>Por qué no se puede suspender (vacío si se puede).</summary>
        public string SuspendBlock { get; private set; } = string.Empty;

        public IReadOnlyList<string> History => _history;

        /// <summary>"DESDE EL ENLACE: 3 EVACUACIONES · 1 SECTOR CEDIDO · 9 ESCUADRAS Y 74 HOMBRES REPLEGADOS · 2.4 T DE DEPÓSITO EN BASE CENTRAL · 1 MUERTO".</summary>
        public string TotalsText { get; private set; } = string.Empty;

        /// <summary>Evacuación en curso, o sector en rojo sin ella.</summary>
        public bool Alert { get; private set; }

        internal string Shape() => Visible ? "V" + (int)Mode + "." + _plans.Count + "." + _history.Count + "." + (DepotText.Length > 0 ? 1 : 0) + (SquadText.Length > 0 ? 1 : 0) : "-";

        internal void Refresh(GameManager game, FrontSector front)
        {
            EvacuationState state;
            if (game == null || front == null || !game.Context.Services.TryGet(out state) || !state.Configured || !state.Perimeter.Active || !state.Integrity.Active)
            {
                Visible = false;
                _plans.Clear();
                _history.Clear();
                return;
            }

            Visible = true;
            SectorId = front.Sector.Id;
            Callsign = front.Callsign;
            Status = state.StatusOf(front);
            bool running = game.State == GameState.Running;
            long now = ThreatState.MinuteOf(game.CurrentTime);
            EvacuationOperation op = state.OperationIn(front);
            SectorIntegrity si = state.Integrity.Of(front);
            Mode = front.Fallen ? EvacuationMode.Closed : op != null ? EvacuationMode.Operation : EvacuationMode.Planning;
            BindStatus(state, front, si);
            BindPlans(game, state, front, running);
            BindOperation(state, op, now, running);
            Alert = op != null || (!front.Fallen && Status == SectorStatus.Red);

            _history.Clear();
            for (int i = 0; i < state.History.Count; i++) _history.Add(HistoryLine(state.History[i]));
            TotalsText = Totals(state);
        }

        private void BindStatus(EvacuationState state, FrontSector front, SectorIntegrity si)
        {
            if (front.Fallen)
            {
                StatusText = si != null && si.FallText.Length > 0 ? si.FallText : "SECTOR CAÍDO";
                if (si != null && !si.Ceded) StatusText += " · SIN NADA QUE EVACUAR";
                return;
            }

            var sb = new StringBuilder("ESTADO ", 120).Append(EvacuationResults.StatusText(Status));
            if (si != null)
            {
                sb.Append(" · ÍNDICE ").Append(SectorIntegrityState.IndexPercent(si.Index));
                if (si.RiskText.Length > 0) sb.Append(" · ").Append(si.RiskText);
            }

            StatusText = sb.ToString();
        }

        private void BindPlans(GameManager game, EvacuationState state, FrontSector front, bool running)
        {
            _plans.Clear();
            if (front.Fallen) return;
            EconomyState economy;
            game.Context.Services.TryGet(out economy);
            for (int i = 0; i < state.Catalog.EvacuationPlans.Count; i++)
            {
                EvacuationPlanDefinition plan = state.Catalog.EvacuationPlans[i];
                EvacuationForecast f = state.Forecast(plan, front);
                EvacuationResult check = EvacuationResults.Check(game.Context, state, front, plan);
                if (check == EvacuationResult.Done && economy != null && !economy.Base.CanAfford(plan.Cost)) check = EvacuationResult.NoMaterial;
                var row = new EvacuationPlanRow
                {
                    Id = plan.Id,
                    Name = plan.Name,
                    Text = ForecastText(plan, f),
                    Requirement = "DESDE " + EvacuationResults.StatusText(plan.MinStatus) + " · " + plan.Cost.Describe(state.Catalog.Items),
                    Description = plan.Description,
                    Cede = plan.Cede,
                    CanOrder = running && check == EvacuationResult.Done,
                    Block = check == EvacuationResult.Done ? (running ? string.Empty : "SIMULACIÓN DETENIDA") : EvacuationResults.Label(check),
                };
                _plans.Add(row);
            }
        }

        /// <summary>Previsión de un plan en el sector con el depósito, la guarnición y el estado de ahora.</summary>
        public static string ForecastText(EvacuationPlanDefinition plan, EvacuationForecast f)
        {
            var sb = new StringBuilder(160);
            if (plan.Depot)
            {
                if (f.DepotKg <= 1e-6) sb.Append("DEPÓSITO SIN CARGA QUE SACAR");
                else sb.Append("DEPÓSITO ").Append(EvacuationState.Kg(f.DepotKg)).Append(" EN ").Append(GarrisonState.Minutes(f.LiftMinutes));
                if (plan.AmmoReserve > 0) sb.Append(" (QUEDA EL ").Append(SectorIntegrityState.Percent(plan.AmmoReserve)).Append(" DE LA MUNICIÓN)");
            }

            if (plan.Withdraw != EvacuationScope.None)
            {
                if (sb.Length > 0) sb.Append(" · ");
                if (f.Squads == 0) sb.Append("SIN ESCUADRAS QUE REPLEGAR");
                else
                {
                    sb.Append(f.Squads).Append(f.Squads == 1 ? " ESCUADRA (" : " ESCUADRAS (").Append(f.Men).Append(" HOMBRES) CADA ").Append(GarrisonState.Minutes(plan.EchelonMinutes));
                    if (plan.Rearguard > 0) sb.Append(", RETAGUARDIA AL FINAL");
                }

                sb.Append(" · ").Append(f.Loss > 0 ? "BAJAS AL SALIR " + SectorIntegrityState.Percent(f.Loss) + " POR HOMBRE" : "SIN PRESIÓN AL SALIR");
            }

            if (f.TotalMinutes > 0) sb.Append(" · TOTAL ").Append(GarrisonState.Minutes(f.TotalMinutes));
            if (plan.Cede) sb.Append(" · EL SECTOR SE CEDE");
            return sb.ToString();
        }

        private void BindOperation(EvacuationState state, EvacuationOperation op, long now, bool running)
        {
            OperationText = DepotText = SquadText = NextText = LossText = SuspendBlock = string.Empty;
            DepotProgress = 0;
            CanSuspend = false;
            if (op == null) return;
            EvacuationPlanDefinition plan = op.Plan;
            OperationText = plan.Name + " · ORDENADA HACE " + GarrisonState.Minutes(Math.Max(0, now - op.OrderedAt));
            if (plan.Depot)
            {
                DepotProgress = op.Progress;
                var d = new StringBuilder(op.DepotDone ? "DEPÓSITO FUERA: " : "DEPÓSITO ", 140).Append(EvacuationState.Kg(op.LiftedKg));
                if (!op.DepotDone) d.Append(" DE ").Append(EvacuationState.Kg(op.StartKg)).Append(" (").Append(SectorIntegrityState.Percent(op.Progress)).Append(')');
                d.Append(" · ").Append(EvacuationState.Count(op.LiftedBoxes)).Append(" CAJAS DE MUNICIÓN");
                if (!op.DepotDone) d.Append(" · ").Append(EvacuationState.Kg(plan.LiftKgPerHour)).Append(" POR HORA");
                if (op.Blocked) d.Append(" · BASE CENTRAL SIN SITIO PARA PARTE DE LA CARGA");
                DepotText = d.ToString();
            }

            if (plan.Withdraw != EvacuationScope.None)
            {
                var s = new StringBuilder(120).Append(op.Echelons).Append(op.Echelons == 1 ? " ESCALÓN · " : " ESCALONES · ").Append(op.Squads).Append(op.Squads == 1 ? " ESCUADRA Y " : " ESCUADRAS Y ")
                    .Append(op.Men).Append(op.Men == 1 ? " HOMBRE EN REPLIEGUE" : " HOMBRES EN REPLIEGUE");
                if (op.Disbanded > 0) s.Append(" · ").Append(op.Disbanded).Append(op.Disbanded == 1 ? " EN FORMACIÓN DISUELTA" : " EN FORMACIÓN DISUELTAS");
                SquadText = s.ToString();
                NextText = Next(op, now);
                int losses = op.Killed + op.Evacuated + op.Wounded;
                double pressure = EvacuationState.LossOf(plan, state.StatusOf(op.Sector));
                LossText = (losses == 0 ? "SIN BAJAS AL SALIR" : "BAJAS AL SALIR: " + op.Killed + (op.Killed == 1 ? " MUERTO, " : " MUERTOS, ") + op.Evacuated + (op.Evacuated == 1 ? " EVACUADO, " : " EVACUADOS, ")
                    + op.Wounded + (op.Wounded == 1 ? " HERIDO" : " HERIDOS")) + (pressure > 0 ? " · PRESIÓN " + SectorIntegrityState.Percent(pressure) + " POR HOMBRE" : " · SIN PRESIÓN");
            }
            else NextText = op.DepotDone ? string.Empty : "LA GUARNICIÓN SIGUE EN POSICIÓN; LAS ÓRDENES PERMANENTES AL PUESTO EN ESPERA";

            if (op.CedeOrdered) SuspendBlock = EvacuationResults.Label(EvacuationResult.Ceding);
            else if (!running) SuspendBlock = "SIMULACIÓN DETENIDA";
            CanSuspend = SuspendBlock.Length == 0;
        }

        private static string Next(EvacuationOperation op, long now)
        {
            if (op.CedeOrdered) return "RETAGUARDIA FUERA: EL SECTOR SE CEDE";
            if (op.SquadsDone) return op.Plan.Withdraw == EvacuationScope.All ? "TODA LA GUARNICIÓN EN MARCHA" : "ARMAS PESADAS EN MARCHA; LOS FUSILEROS SOSTIENEN EL SECTOR";
            int rifles;
            Squad next = EvacuationState.NextOut(op.Sector, op.Plan.Withdraw, out rifles);
            if (next == null) return "SIN ESCUADRAS EN EL SECTOR QUE REPLEGAR";
            if (EvacuationState.RearguardOnly(op.Plan, next, rifles))
            {
                string rear = "RETAGUARDIA (" + rifles + (rifles == 1 ? " ESCUADRA DE FUSILEROS)" : " ESCUADRAS DE FUSILEROS)");
                return op.LiftingDepot ? rear + " CUBRIENDO LA SACA DEL DEPÓSITO" : rear + " SALE AHORA";
            }

            return "SIGUIENTE ESCALÓN EN " + GarrisonState.Minutes(Math.Max(0, op.NextEchelon - now)) + ": " + next.Callsign + " (" + next.Definition.Name + ")";
        }

        private static string HistoryLine(EvacuationRecord r)
        {
            var sb = new StringBuilder(r.Sector, 120).Append(" · ").Append(r.Plan).Append(" · ").Append(EvacuationState.OutcomeText(r.Outcome)).Append(" EN ")
                .Append(GarrisonState.Minutes(Math.Max(0, r.Resolved - r.Ordered)));
            if (r.Kg > 0) sb.Append(" · ").Append(EvacuationState.Kg(r.Kg)).Append(" A BASE CENTRAL");
            if (r.Squads > 0) sb.Append(" · ").Append(r.Squads).Append(r.Squads == 1 ? " ESCUADRA, " : " ESCUADRAS, ").Append(r.Men).Append(" HOMBRES");
            int losses = r.Killed + r.Evacuated + r.Wounded;
            if (losses > 0) sb.Append(" · ").Append(losses).Append(losses == 1 ? " BAJA AL SALIR" : " BAJAS AL SALIR");
            return sb.ToString();
        }

        private static string Totals(EvacuationState state)
        {
            if (state.TotalOrdered == 0) return "SIN EVACUACIONES DESDE EL ENLACE";
            var sb = new StringBuilder("DESDE EL ENLACE: ", 200).Append(state.TotalOrdered).Append(state.TotalOrdered == 1 ? " EVACUACIÓN" : " EVACUACIONES")
                .Append(" (").Append(state.TotalCompleted).Append(state.TotalCompleted == 1 ? " TERMINADA, " : " TERMINADAS, ").Append(state.TotalSuspended).Append(state.TotalSuspended == 1 ? " SUSPENDIDA, " : " SUSPENDIDAS, ")
                .Append(state.TotalInterrupted).Append(state.TotalInterrupted == 1 ? " INTERRUMPIDA)" : " INTERRUMPIDAS)")
                .Append(" · ").Append(state.TotalCeded).Append(state.TotalCeded == 1 ? " SECTOR CEDIDO" : " SECTORES CEDIDOS")
                .Append(" · ").Append(state.TotalSquads).Append(" ESCUADRAS Y ").Append(state.TotalMen).Append(" HOMBRES REPLEGADOS (").Append(state.TotalHeavy).Append(" ARMAS PESADAS)")
                .Append(" · ").Append(EvacuationState.Kg(state.TotalKg)).Append(" DE DEPÓSITO EN BASE CENTRAL, ").Append(EvacuationState.Count(state.TotalBoxes)).Append(" CAJAS");
            int losses = state.TotalKilled + state.TotalEvacuated + state.TotalWounded;
            if (losses > 0) sb.Append(" · ").Append(losses).Append(losses == 1 ? " BAJA AL SALIR (" : " BAJAS AL SALIR (").Append(state.TotalKilled).Append(state.TotalKilled == 1 ? " MUERTO)" : " MUERTOS)");
            return sb.ToString();
        }

        /// <summary>Cursa la orden de evacuación del plan de la fila.</summary>
        public static OrderEvacuationCommand Order(GameManager game, EvacuationPanel panel, EvacuationPlanRow row)
        {
            if (game == null || panel == null || row == null || !panel.Visible || !row.CanOrder || game.State != GameState.Running) return null;
            var cmd = new OrderEvacuationCommand(panel.SectorId, row.Id);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Suspende la evacuación en curso del sector del panel.</summary>
        public static SuspendEvacuationCommand Suspend(GameManager game, EvacuationPanel panel)
        {
            if (game == null || panel == null || !panel.Visible || !panel.CanSuspend || game.State != GameState.Running) return null;
            var cmd = new SuspendEvacuationCommand(panel.SectorId);
            game.Enqueue(cmd);
            return cmd;
        }
    }
}
