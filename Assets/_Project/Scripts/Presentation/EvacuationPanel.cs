using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Combat.Evacuation;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core;
using Retaguardia.Core.Text;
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
        private readonly TextComposer _text = new TextComposer(256);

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

        /// <summary>El mismo texto que <see cref="Shape"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.93).</summary>
        internal TextComposer AddShape(TextComposer into) => Visible
            ? into.Add('V').Add((int)Mode).Add('.').Add(_plans.Count).Add('.').Add(_history.Count).Add('.').Add(DepotText.Length > 0 ? 1 : 0).Add(SquadText.Length > 0 ? 1 : 0)
            : into.Add('-');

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
            // 0.0.93: los textos se componen en un búfer y conservan su cadena mientras dicen lo mismo.
            TextComposer t = _text;
            BindStatus(t, state, front, si);
            BindPlans(t, game, state, front, running);
            BindOperation(t, state, op, now, running);
            Alert = op != null || (!front.Fallen && Status == SectorStatus.Red);

            int n = state.History.Count;
            for (int i = 0; i < n; i++)
            {
                AddHistoryLine(t.Begin(), state.History[i]);
                if (i < _history.Count) _history[i] = t.Text(_history[i]);
                else _history.Add(t.ToString());
            }

            if (_history.Count > n) _history.RemoveRange(n, _history.Count - n);
            TotalsText = state.TotalOrdered == 0 ? "SIN EVACUACIONES DESDE EL ENLACE" : AddTotals(t.Begin(), state).Text(TotalsText);
        }

        private void BindStatus(TextComposer t, EvacuationState state, FrontSector front, SectorIntegrity si)
        {
            if (front.Fallen)
            {
                t.Begin().Add(si != null && si.FallText.Length > 0 ? si.FallText : "SECTOR CAÍDO");
                if (si != null && !si.Ceded) t.Add(" · SIN NADA QUE EVACUAR");
                StatusText = t.Text(StatusText);
                return;
            }

            t.Begin().Add("ESTADO ").Add(EvacuationResults.StatusText(Status));
            if (si != null)
            {
                SectorIntegrityState.AddIndexPercent(t.Add(" · ÍNDICE "), si.Index);
                if (si.RiskText.Length > 0) t.Add(" · ").Add(si.RiskText);
            }

            StatusText = t.Text(StatusText);
        }

        private void BindPlans(TextComposer t, GameManager game, EvacuationState state, FrontSector front, bool running)
        {
            if (front.Fallen)
            {
                _plans.Clear();
                return;
            }

            EconomyState economy;
            game.Context.Services.TryGet(out economy);
            int n = state.Catalog.EvacuationPlans.Count;
            for (int i = 0; i < n; i++)
            {
                EvacuationPlanDefinition plan = state.Catalog.EvacuationPlans[i];
                EvacuationForecast f = state.Forecast(plan, front);
                EvacuationResult check = EvacuationResults.Check(game.Context, state, front, plan);
                if (check == EvacuationResult.Done && economy != null && !economy.Base.CanAfford(plan.Cost)) check = EvacuationResult.NoMaterial;

                // 0.0.93: las filas se reutilizan, para que sus textos conserven la cadena mientras dicen lo mismo.
                EvacuationPlanRow row;
                if (i < _plans.Count) row = _plans[i];
                else
                {
                    row = new EvacuationPlanRow();
                    _plans.Add(row);
                }

                row.Id = plan.Id;
                row.Name = plan.Name;
                row.Text = AddForecastText(t.Begin(), plan, f).Text(row.Text);
                row.Requirement = plan.Cost.AddDescribe(t.Begin().Add("DESDE ").Add(EvacuationResults.StatusText(plan.MinStatus)).Add(" · "), state.Catalog.Items).Text(row.Requirement);
                row.Description = plan.Description;
                row.Cede = plan.Cede;
                row.CanOrder = running && check == EvacuationResult.Done;
                row.Block = check == EvacuationResult.Done ? (running ? string.Empty : "SIMULACIÓN DETENIDA") : EvacuationResults.Label(check);
            }

            if (_plans.Count > n) _plans.RemoveRange(n, _plans.Count - n);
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

        /// <summary>El mismo texto que <see cref="ForecastText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.93).</summary>
        public static TextComposer AddForecastText(TextComposer into, EvacuationPlanDefinition plan, EvacuationForecast f)
        {
            int start = into.Length;
            if (plan.Depot)
            {
                if (f.DepotKg <= 1e-6) into.Add("DEPÓSITO SIN CARGA QUE SACAR");
                else GarrisonState.AddMinutes(EvacuationState.AddKg(into.Add("DEPÓSITO "), f.DepotKg).Add(" EN "), f.LiftMinutes);
                if (plan.AmmoReserve > 0) SectorIntegrityState.AddPercent(into.Add(" (QUEDA EL "), plan.AmmoReserve).Add(" DE LA MUNICIÓN)");
            }

            if (plan.Withdraw != EvacuationScope.None)
            {
                if (into.Length > start) into.Add(" · ");
                if (f.Squads == 0) into.Add("SIN ESCUADRAS QUE REPLEGAR");
                else
                {
                    into.Add(f.Squads).Add(f.Squads == 1 ? " ESCUADRA (" : " ESCUADRAS (").Add(f.Men).Add(" HOMBRES) CADA ");
                    GarrisonState.AddMinutes(into, plan.EchelonMinutes);
                    if (plan.Rearguard > 0) into.Add(", RETAGUARDIA AL FINAL");
                }

                into.Add(" · ");
                if (f.Loss > 0) SectorIntegrityState.AddPercent(into.Add("BAJAS AL SALIR "), f.Loss).Add(" POR HOMBRE");
                else into.Add("SIN PRESIÓN AL SALIR");
            }

            if (f.TotalMinutes > 0) GarrisonState.AddMinutes(into.Add(" · TOTAL "), f.TotalMinutes);
            if (plan.Cede) into.Add(" · EL SECTOR SE CEDE");
            return into;
        }

        private void BindOperation(TextComposer t, EvacuationState state, EvacuationOperation op, long now, bool running)
        {
            DepotProgress = 0;
            CanSuspend = false;
            if (op == null)
            {
                OperationText = DepotText = SquadText = NextText = LossText = SuspendBlock = string.Empty;
                return;
            }

            EvacuationPlanDefinition plan = op.Plan;
            OperationText = GarrisonState.AddMinutes(t.Begin().Add(plan.Name).Add(" · ORDENADA HACE "), Math.Max(0, now - op.OrderedAt)).Text(OperationText);
            if (plan.Depot)
            {
                DepotProgress = op.Progress;
                EvacuationState.AddKg(t.Begin().Add(op.DepotDone ? "DEPÓSITO FUERA: " : "DEPÓSITO "), op.LiftedKg);
                if (!op.DepotDone) SectorIntegrityState.AddPercent(EvacuationState.AddKg(t.Add(" DE "), op.StartKg).Add(" ("), op.Progress).Add(')');
                EvacuationState.AddCount(t.Add(" · "), op.LiftedBoxes).Add(" CAJAS DE MUNICIÓN");
                if (!op.DepotDone) EvacuationState.AddKg(t.Add(" · "), plan.LiftKgPerHour).Add(" POR HORA");
                if (op.Blocked) t.Add(" · BASE CENTRAL SIN SITIO PARA PARTE DE LA CARGA");
                DepotText = t.Text(DepotText);
            }
            else DepotText = string.Empty;

            if (plan.Withdraw != EvacuationScope.None)
            {
                t.Begin().Add(op.Echelons).Add(op.Echelons == 1 ? " ESCALÓN · " : " ESCALONES · ").Add(op.Squads).Add(op.Squads == 1 ? " ESCUADRA Y " : " ESCUADRAS Y ")
                    .Add(op.Men).Add(op.Men == 1 ? " HOMBRE EN REPLIEGUE" : " HOMBRES EN REPLIEGUE");
                if (op.Disbanded > 0) t.Add(" · ").Add(op.Disbanded).Add(op.Disbanded == 1 ? " EN FORMACIÓN DISUELTA" : " EN FORMACIÓN DISUELTAS");
                SquadText = t.Text(SquadText);
                NextText = AddNext(t.Begin(), op, now).Text(NextText);
                int losses = op.Killed + op.Evacuated + op.Wounded;
                double pressure = EvacuationState.LossOf(plan, state.StatusOf(op.Sector));
                t.Begin();
                if (losses == 0) t.Add("SIN BAJAS AL SALIR");
                else
                {
                    t.Add("BAJAS AL SALIR: ").Add(op.Killed).Add(op.Killed == 1 ? " MUERTO, " : " MUERTOS, ").Add(op.Evacuated).Add(op.Evacuated == 1 ? " EVACUADO, " : " EVACUADOS, ")
                        .Add(op.Wounded).Add(op.Wounded == 1 ? " HERIDO" : " HERIDOS");
                }

                if (pressure > 0) SectorIntegrityState.AddPercent(t.Add(" · PRESIÓN "), pressure).Add(" POR HOMBRE");
                else t.Add(" · SIN PRESIÓN");
                LossText = t.Text(LossText);
            }
            else
            {
                SquadText = LossText = string.Empty;
                NextText = op.DepotDone ? string.Empty : "LA GUARNICIÓN SIGUE EN POSICIÓN; LAS ÓRDENES PERMANENTES AL PUESTO EN ESPERA";
            }

            if (op.CedeOrdered) SuspendBlock = EvacuationResults.Label(EvacuationResult.Ceding);
            else if (!running) SuspendBlock = "SIMULACIÓN DETENIDA";
            else SuspendBlock = string.Empty;
            CanSuspend = SuspendBlock.Length == 0;
        }

        private static TextComposer AddNext(TextComposer into, EvacuationOperation op, long now)
        {
            if (op.CedeOrdered) return into.Add("RETAGUARDIA FUERA: EL SECTOR SE CEDE");
            if (op.SquadsDone) return into.Add(op.Plan.Withdraw == EvacuationScope.All ? "TODA LA GUARNICIÓN EN MARCHA" : "ARMAS PESADAS EN MARCHA; LOS FUSILEROS SOSTIENEN EL SECTOR");
            int rifles;
            Squad next = EvacuationState.NextOut(op.Sector, op.Plan.Withdraw, out rifles);
            if (next == null) return into.Add("SIN ESCUADRAS EN EL SECTOR QUE REPLEGAR");
            if (EvacuationState.RearguardOnly(op.Plan, next, rifles))
            {
                into.Add("RETAGUARDIA (").Add(rifles).Add(rifles == 1 ? " ESCUADRA DE FUSILEROS)" : " ESCUADRAS DE FUSILEROS)");
                return into.Add(op.LiftingDepot ? " CUBRIENDO LA SACA DEL DEPÓSITO" : " SALE AHORA");
            }

            return GarrisonState.AddMinutes(into.Add("SIGUIENTE ESCALÓN EN "), Math.Max(0, op.NextEchelon - now)).Add(": ").Add(next.Callsign).Add(" (").Add(next.Definition.Name).Add(')');
        }

        private static TextComposer AddHistoryLine(TextComposer into, EvacuationRecord r)
        {
            into.Add(r.Sector).Add(" · ").Add(r.Plan).Add(" · ").Add(EvacuationState.OutcomeText(r.Outcome)).Add(" EN ");
            GarrisonState.AddMinutes(into, Math.Max(0, r.Resolved - r.Ordered));
            if (r.Kg > 0) EvacuationState.AddKg(into.Add(" · "), r.Kg).Add(" A BASE CENTRAL");
            if (r.Squads > 0) into.Add(" · ").Add(r.Squads).Add(r.Squads == 1 ? " ESCUADRA, " : " ESCUADRAS, ").Add(r.Men).Add(" HOMBRES");
            int losses = r.Killed + r.Evacuated + r.Wounded;
            if (losses > 0) into.Add(" · ").Add(losses).Add(losses == 1 ? " BAJA AL SALIR" : " BAJAS AL SALIR");
            return into;
        }

        private static TextComposer AddTotals(TextComposer into, EvacuationState state)
        {
            into.Add("DESDE EL ENLACE: ").Add(state.TotalOrdered).Add(state.TotalOrdered == 1 ? " EVACUACIÓN" : " EVACUACIONES")
                .Add(" (").Add(state.TotalCompleted).Add(state.TotalCompleted == 1 ? " TERMINADA, " : " TERMINADAS, ").Add(state.TotalSuspended).Add(state.TotalSuspended == 1 ? " SUSPENDIDA, " : " SUSPENDIDAS, ")
                .Add(state.TotalInterrupted).Add(state.TotalInterrupted == 1 ? " INTERRUMPIDA)" : " INTERRUMPIDAS)")
                .Add(" · ").Add(state.TotalCeded).Add(state.TotalCeded == 1 ? " SECTOR CEDIDO" : " SECTORES CEDIDOS")
                .Add(" · ").Add(state.TotalSquads).Add(" ESCUADRAS Y ").Add(state.TotalMen).Add(" HOMBRES REPLEGADOS (").Add(state.TotalHeavy).Add(" ARMAS PESADAS)")
                .Add(" · ");
            EvacuationState.AddKg(into, state.TotalKg).Add(" DE DEPÓSITO EN BASE CENTRAL, ");
            EvacuationState.AddCount(into, state.TotalBoxes).Add(" CAJAS");
            int losses = state.TotalKilled + state.TotalEvacuated + state.TotalWounded;
            if (losses > 0) into.Add(" · ").Add(losses).Add(losses == 1 ? " BAJA AL SALIR (" : " BAJAS AL SALIR (").Add(state.TotalKilled).Add(state.TotalKilled == 1 ? " MUERTO)" : " MUERTOS)");
            return into;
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
