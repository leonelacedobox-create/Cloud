using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry;
using Retaguardia.Industry.Diagnostics;
using Retaguardia.Industry.Directorate;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Plants;
using Retaguardia.Industry.Power;

namespace Retaguardia.Presentation
{
    /// <summary>Utillaje que admite una línea (botón de cambio).</summary>
    public sealed class ToolingOption
    {
        public string RecipeId { get; internal set; }

        public string Label { get; internal set; }

        public bool Current { get; internal set; }

        public bool Available { get; internal set; }

        /// <summary>Utillaje autorizado (admisible en cola aunque sea el montado).</summary>
        public bool Unlocked { get; internal set; }

        /// <summary>Escalón de cantidad para órdenes de cola: cinco ciclos de una máquina.</summary>
        public double Step { get; internal set; }
    }

    /// <summary>Orden de la cola de fabricación de una línea tal como se muestra.</summary>
    public sealed class QueueRow
    {
        public int Index { get; internal set; }

        /// <summary>"1 · LOTE 1200/2000 CARTUCHOS 9MM".</summary>
        public string Text { get; internal set; }

        /// <summary>"EN CURSO", "LISTA", "SIN MATERIAL"...</summary>
        public string StateText { get; internal set; }

        public bool Active { get; internal set; }

        /// <summary>Sin material, sin espacio o sin autorización.</summary>
        public bool Alert { get; internal set; }

        public bool CanUp { get; internal set; }

        public bool CanDown { get; internal set; }

        /// <summary>Lote o existencias (cantidad ajustable).</summary>
        public bool Sized { get; internal set; }

        /// <summary>Avance del lote en [0, 1] o cobertura de existencias (1 en continua).</summary>
        public double Fill { get; internal set; }
    }

    /// <summary>Línea automática tal como la muestra la pestaña INDUSTRIA.</summary>
    public sealed class LineCard
    {
        private readonly List<ToolingOption> _tooling = new List<ToolingOption>();

        public string Key { get; internal set; }

        public string Callsign { get; internal set; }

        public string TypeName { get; internal set; }

        public string RecipeName { get; internal set; }

        public string MachinesText { get; internal set; }

        /// <summary>"PLANTA NV 12", "PLANTA NV 25 · REFORMA DISPONIBLE", "PLANTA NV 25 · EN REFORMA" (0.0.21).</summary>
        public string PlantText { get; internal set; } = string.Empty;

        internal long PlantKey = -1;

        public string InputText { get; internal set; }

        public string OutputText { get; internal set; }

        public string StatusText { get; internal set; }

        public string RateText { get; internal set; }

        public string TargetText { get; internal set; }

        public string ExpandText { get; internal set; }

        /// <summary>Temperatura de hornos/reactores; vacío en líneas sin calor.</summary>
        public string HeatLine { get; internal set; }

        /// <summary>Banco de pruebas (rechazo vigente y acumulado); vacío en líneas sin banco.</summary>
        public string QualityLine { get; internal set; }

        /// <summary>Riesgo de accidente, polvorín e incidentes; vacío en líneas sin riesgo.</summary>
        public string SafetyLine { get; internal set; }

        /// <summary>"RED: 12 KW · PRIORIDAD NORMAL"; vacío en líneas sin consumo eléctrico.</summary>
        public string PowerLine { get; internal set; }

        public PowerPriority Priority { get; internal set; }

        /// <summary>"DESGASTE 63% · CADENCIA −8% · AVERÍA 1.20% POR MÁQUINA Y CICLO · 2 AVERÍAS"; vacío sin desgaste.</summary>
        public string WearLine { get; internal set; }

        public double Wear { get; internal set; }

        /// <summary>Desgaste en zona de avería, línea averiada o mantenimiento aplazado por falta de repuestos.</summary>
        public bool WearAlert { get; internal set; }

        /// <summary>"MANTENIMIENTO · 2 REPUESTOS" o el estado del servicio en curso.</summary>
        public string MaintainText { get; internal set; }

        public bool CanMaintain { get; internal set; }

        /// <summary>"AUTO 70%" o "AUTO NO".</summary>
        public string PolicyText { get; internal set; }

        /// <summary>Hay un corte de energía en la línea.</summary>
        public bool PowerCut { get; internal set; }

        public LineStatus Status { get; internal set; }

        /// <summary>
        /// "DIAGNÓSTICO 1H: UTILIZACIÓN 62% · FRENO: FALTA LATÓN 31% · CAUSA RAÍZ: FUN-1 A PLENA CARGA…" (0.0.24);
        /// vacío sin muestras.
        /// </summary>
        public string DiagnosisText { get; internal set; } = string.Empty;

        public DiagnosisSeverity DiagnosisSeverity { get; internal set; }

        /// <summary>Artículo que frena la línea (se resalta en sus entradas); vacío si el freno no es un artículo.</summary>
        public string BrakeItemName { get; internal set; } = string.Empty;

        /// <summary>Es el cuello de botella de otras líneas.</summary>
        public bool Constraint { get; internal set; }

        internal long DiagnosisRevision = -1;

        public bool Enabled { get; internal set; }

        public bool CanExpand { get; internal set; }

        public bool HasTarget { get; internal set; }

        public double Progress { get; internal set; }

        /// <summary>Avance interpolado entre ciclos de simulación (solo visual).</summary>
        public double DisplayProgress { get; internal set; }

        /// <summary>Cambia con cada ciclo completado: destello de entrega.</summary>
        public long CompletedSerial { get; internal set; }

        public IReadOnlyList<ToolingOption> Tooling => _tooling;

        internal List<ToolingOption> ToolingList => _tooling;

        /// <summary>"COLA 2/6 · VIGENTE 1 · 3 CAMBIOS · 1 LOTE CUMPLIDO · PERMANENTE 9MM"; o sin cola, el régimen permanente.</summary>
        public string QueueLine { get; internal set; }

        public bool HasQueue { get; internal set; }

        /// <summary>Hay hueco para otra orden.</summary>
        public bool CanQueue { get; internal set; }

        public IReadOnlyList<QueueRow> QueueRows => QueueList;

        internal readonly List<QueueRow> QueueList = new List<QueueRow>();

        internal double ProgressSeconds;
        internal double BaseSeconds;
        internal double SpeedFactor;
        internal bool Advancing;
    }

    /// <summary>Obra de línea disponible (o pendiente) para el mando.</summary>
    public sealed class LineBuildOption
    {
        public string TypeId { get; internal set; }

        public string Name { get; internal set; }

        public string CostText { get; internal set; }

        public string StatusText { get; internal set; }

        public string Description { get; internal set; }

        public bool CanBuild { get; internal set; }

        /// <summary>Sin material para construirla, la obra se puede encargar a la dirección de producción (obras delegadas).</summary>
        public bool CanCommission { get; internal set; }

        /// <summary>Es el encargo pendiente de la dirección.</summary>
        public bool Commissioned { get; internal set; }
    }

    /// <summary>
    /// LÍNEAS AUTOMÁTICAS (0.0.11) en la pestaña INDUSTRIA: obras de línea, tarjetas con
    /// utillaje, máquinas, estado, capacidad nominal, tope de existencias y órdenes.
    /// </summary>
    public sealed class LinesModel
    {
        private readonly List<LineCard> _cards = new List<LineCard>();
        private readonly List<LineBuildOption> _build = new List<LineBuildOption>();
        private readonly List<RecipeDefinition> _recipes = new List<RecipeDefinition>();
        private PlantState _plants;

        private DiagnosticsState _diagnostics;

        public IReadOnlyList<LineCard> Cards => _cards;

        public IReadOnlyList<LineBuildOption> BuildOptions => _build;

        /// <summary>Hay algún tipo de línea autorizado o alguna línea construida.</summary>
        public bool Visible { get; private set; }

        public string SummaryText { get; private set; } = string.Empty;

        /// <summary>Revisión estructural de las líneas (construcción, ampliación, utillaje).</summary>
        public long Revision { get; private set; } = -1;

        /// <summary>0.0.79: ciclos completados cuando se tomó el último refresco; la interpolación avanza desde ahí.</summary>
        private long _snapshotTicks;

        public void Refresh(GameManager game)
        {
            _snapshotTicks = game.Engine.CompletedTicks;
            LineState lines;
            EconomyState economy;
            if (!game.Context.Services.TryGet(out lines) || !game.Context.Services.TryGet(out economy))
            {
                Visible = false;
                _cards.Clear();
                _build.Clear();
                return;
            }

            IUnlockQuery unlocks;
            game.Context.Services.TryGet(out unlocks);
            game.Context.Services.TryGet(out _plants);
            game.Context.Services.TryGet(out _diagnostics);
            Revision = lines.Revision;
            ItemCatalog items = economy.Catalog;
            Stockpile stock = economy.Base;

            DirectorateState directorate;
            game.Context.Services.TryGet(out directorate);
            bool works = directorate != null && DirectorateState.IsActive(game.Context) && directorate.IsDelegated(Delegation.Works);
            bool anyUnlocked = false;
            int b = 0;
            foreach (LineDefinition def in lines.Definitions)
            {
                bool unlocked = def.RequiredUnlock == null || (unlocks != null && unlocks.IsUnlocked(def.RequiredUnlock));
                anyUnlocked |= unlocked;
                if (b == _build.Count) _build.Add(new LineBuildOption());
                LineBuildOption o = _build[b++];
                o.TypeId = def.Id;
                o.Name = def.Name;
                o.Description = def.Description;
                o.CostText = def.BuildCost.Describe(items);
                int built = lines.CountOf(def.Id);
                bool room = built < def.MaxInstances;
                bool affordable = stock.CanAfford(def.BuildCost);
                o.CanBuild = unlocked && room && affordable;
                o.Commissioned = works && directorate.CommissionType == def.Id;
                o.CanCommission = unlocked && room && !affordable && works && !o.Commissioned;
                o.StatusText = !unlocked ? "PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO"
                    : !room ? "NAVE COMPLETA · " + built + "/" + def.MaxInstances + " LÍNEAS"
                    : built + "/" + def.MaxInstances + " LÍNEAS" + (o.Commissioned ? " · ENCARGADA A LA DIRECCIÓN DE PRODUCCIÓN"
                        : affordable ? string.Empty : o.CanCommission ? " · RECURSOS INSUFICIENTES: SE PUEDE ENCARGAR A LA DIRECCIÓN" : " · RECURSOS INSUFICIENTES");
            }

            if (_build.Count > b) _build.RemoveRange(b, _build.Count - b);

            Visible = anyUnlocked || lines.Lines.Count > 0;
            int producing = 0, stalled = 0, held = 0, unpowered = 0, broken = 0, service = 0, refit = 0;
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                if (i == _cards.Count) _cards.Add(new LineCard());
                ProductionLine line = lines.Lines[i];
                Bind(_cards[i], line, lines, economy, unlocks, game.Context.Modifiers);
                if (line.IsProducing) producing++;
                else if (line.Status == LineStatus.Starved || line.Status == LineStatus.OutputBlocked || line.Status == LineStatus.Locked) stalled++;
                else if (line.Status == LineStatus.AtTarget) held++;
                else if (line.Status == LineStatus.NoPower) unpowered++;
                else if (line.Status == LineStatus.Broken) broken++;
                else if (line.Status == LineStatus.Maintenance) service++;
                else if (line.Status == LineStatus.Refit) refit++;
            }

            if (_cards.Count > lines.Lines.Count) _cards.RemoveRange(lines.Lines.Count, _cards.Count - lines.Lines.Count);
            SummaryText = lines.Lines.Count == 0
                ? "SIN LÍNEAS CONSTRUIDAS · LA OBRA INCLUYE LA PRIMERA MÁQUINA"
                : "LÍNEAS " + lines.Lines.Count + " · MÁQUINAS " + lines.TotalMachines + " · EN MARCHA " + producing
                    + " · DETENIDAS " + stalled + " · EN TOPE " + held
                    + (unpowered > 0 ? " · SIN ENERGÍA " + unpowered : string.Empty)
                    + (broken > 0 ? " · AVERIADAS " + broken : string.Empty)
                    + (service > 0 ? " · EN MANTENIMIENTO " + service : string.Empty)
                    + (refit > 0 ? " · EN REFORMA " + refit : string.Empty)
                    + " · CICLOS AUTOMÁTICOS " + game.Context.Counters.Get(ProductionCounters.AutoCycles).ToString("0", CultureInfo.InvariantCulture)
                    + Incidents(game);
            Interpolate(game);
        }

        private static string Incidents(GameManager game)
        {
            double n = game.Context.Counters.Get(ProductionCounters.Incidents);
            return n > 0 ? " · ACCIDENTES " + n.ToString("0", CultureInfo.InvariantCulture) : string.Empty;
        }

        /// <summary>Solo avance visual (cada cuadro).</summary>
        public void Interpolate(GameManager game)
        {
            bool advancing = game.State == GameState.Running && game.Speed != SimSpeed.Paused;
            // 0.0.79: los paneles se refrescan a su cadencia; entre refrescos la barra avanza con los ciclos ya
            // completados desde el refresco más la fracción del siguiente, sin pasar del avance real.
            long since = game.Engine.CompletedTicks - _snapshotTicks;
            double extra = advancing ? (Math.Max(0, since) + game.Engine.Alpha) * game.Engine.TickDuration : 0;
            for (int i = 0; i < _cards.Count; i++)
            {
                LineCard c = _cards[i];
                if (!c.Advancing || c.BaseSeconds <= 0)
                {
                    c.DisplayProgress = c.Progress;
                    continue;
                }

                double p = (c.ProgressSeconds + extra * c.SpeedFactor) / c.BaseSeconds;
                c.DisplayProgress = p < 0 ? 0 : (p > 1 ? 1 : p);
            }
        }

        private void Bind(LineCard c, ProductionLine line, LineState lines, EconomyState economy, IUnlockQuery unlocks, ModifierRegistry modifiers)
        {
            ItemCatalog items = economy.Catalog;
            RecipeDefinition r = line.Recipe;
            ItemDefinition primary = items[r.Outputs[0].Item];
            c.Key = line.Key;
            c.Callsign = line.Callsign;
            c.TypeName = line.Definition.Name;
            c.RecipeName = r.Name;
            c.Status = line.Status;
            c.Enabled = line.Enabled;
            c.MachinesText = "MÁQUINAS " + line.Machines + "/" + line.MaxMachines;
            PlantRecord plant = _plants != null ? _plants.Of(line.Definition) : null;
            BindPlant(c, plant);
            c.InputText = r.Inputs.IsEmpty ? "SIN CONSUMO" : r.Inputs.Scale(line.Machines).Describe(items);
            c.OutputText = r.Outputs.Scale(line.YieldFactor * line.Machines).Describe(items);
            c.RateText = "CAPACIDAD " + NumberFormatter.Format(line.NominalPerHour) + " " + primary.Name + "/H · CICLO "
                + line.EffectiveCycleSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " MIN · ENTREGADO " + NumberFormatter.Format(line.Produced)
                + (line.Spilled > 0 ? " · MERMA " + NumberFormatter.Format(line.Spilled) : string.Empty);
            c.HasTarget = line.HasTarget;
            RecipeDefinition basis = line.HasQueue && line.StandingRecipe != null ? line.StandingRecipe : r;
            c.TargetText = line.HasQueue
                ? (line.HasTarget ? "TOPE PERMANENTE " + LineTargets.Format(line.TargetStock) : "SIN TOPE PERMANENTE") + " · RIGE AL AGOTAR LA COLA"
                : line.HasTarget
                    ? (line.DirectedTarget ? "TOPE DE EQUILIBRIO " : "TOPE ") + LineTargets.Format(line.TargetStock) + " · EN BASE " + LineTargets.Format(Math.Floor(economy.Base.Get(basis.Outputs[0].Item) + 1e-9))
                      + (line.DirectedTarget ? " · LO FIJA LA DIRECCIÓN DE PRODUCCIÓN" : string.Empty)
                    : "SIN TOPE DE EXISTENCIAS";
            c.CanExpand = line.CanExpand && economy.Base.CanAfford(line.Definition.CostForMachine(line.Machines));
            c.ExpandText = line.CanExpand ? "+ MÁQUINA · " + line.Definition.CostForMachine(line.Machines).Describe(items) : "LÍNEA AL MÁXIMO DE MÁQUINAS";
            c.CompletedSerial = line.CyclesCompleted;
            c.Progress = line.Status == LineStatus.Retooling ? line.RetoolProgress
                : line.Status == LineStatus.Refit && plant != null ? plant.ReformProgress
                : line.Status == LineStatus.SafetyHold ? line.SafetyProgress
                : line.InService ? line.ServiceProgress
                : line.Progress;
            c.Advancing = line.Running && line.Enabled && line.RetoolRemaining <= 0 && !line.Refitting;
            c.ProgressSeconds = line.ProgressSeconds;
            c.BaseSeconds = r.Seconds;
            c.SpeedFactor = line.SpeedFactor * line.HeatFactor * line.WearFactor;
            c.HeatLine = line.Definition.HasHeat ? HeatText(line) : string.Empty;
            c.QualityLine = line.Definition.RejectRate > 0 ? QualityText(line, modifiers) : string.Empty;
            c.SafetyLine = line.Definition.HasHazard ? SafetyText(line) : string.Empty;
            c.Priority = line.Priority;
            c.PowerCut = !line.Powered;
            c.PowerLine = line.Definition.PowerKw > 0 ? PowerText(line) : string.Empty;
            c.Wear = line.Wear;
            c.WearLine = line.Definition.HasWear ? WearText(line) : string.Empty;
            c.WearAlert = line.Broken || line.Wear + 1e-9 >= LineDefinition.BreakdownWearStart + 0.3 || line.PartsShortReported;
            c.PolicyText = line.MaintenancePolicy > 0 ? "AUTO " + NumberFormatter.FormatPercent(line.MaintenancePolicy) : "AUTO NO";
            c.CanMaintain = line.Definition.HasWear && !line.Broken && !line.InService && !line.MaintenanceOrdered;
            c.MaintainText = line.Broken ? "AVERIADA"
                : line.InService ? "EN MANTENIMIENTO"
                : line.MaintenanceOrdered ? "MANTENIMIENTO ORDENADO"
                : "MANTENIMIENTO · " + line.PartsForService.ToString(CultureInfo.InvariantCulture) + " REPUESTOS";
            c.StatusText = line.Status == LineStatus.Starved
                ? "SIN MATERIAL · FALTA " + Shortfall(economy.Base, r.Inputs).Describe(items) + " POR MÁQUINA"
                : line.Status == LineStatus.Refit && plant != null && plant.Reforming != null
                    ? "EN REFORMA · " + plant.Reforming.Name + " · " + NumberFormatter.FormatPercent(plant.ReformProgress) + " · "
                        + Math.Ceiling(plant.ReformRemaining).ToString("0", CultureInfo.InvariantCulture) + " MIN"
                : StatusText(line);

            lines.RecipesFor(line.Definition, _recipes);
            List<ToolingOption> tooling = c.ToolingList;
            for (int i = 0; i < _recipes.Count; i++)
            {
                if (i == tooling.Count) tooling.Add(new ToolingOption());
                RecipeDefinition option = _recipes[i];
                ToolingOption t = tooling[i];
                t.RecipeId = option.Id;
                t.Label = ShortLabel(option, items);
                t.Current = ReferenceEquals(option, line.HasQueue && line.StandingRecipe != null ? line.StandingRecipe : r);
                t.Unlocked = (option.RequiredUnlock == null || (unlocks != null && unlocks.IsUnlocked(option.RequiredUnlock)))
                    && (option.RequiredPlant == null || (_plants != null && _plants.IsAvailable(option)));
                t.Available = !t.Current && t.Unlocked;
                t.Step = QueueStep(option);
            }

            if (tooling.Count > _recipes.Count) tooling.RemoveRange(_recipes.Count, tooling.Count - _recipes.Count);
            BindQueue(c, line, items);
            BindDiagnosis(c, line, items);
        }

        /// <summary>Diagnóstico de la última hora (0.0.24): solo se recompone con cada análisis.</summary>
        private void BindDiagnosis(LineCard c, ProductionLine line, ItemCatalog items)
        {
            LineDiagnosis d = _diagnostics != null ? _diagnostics.Of(line) : null;
            long revision = _diagnostics != null ? _diagnostics.Revision : -1;
            if (d == null || d.Minutes == 0)
            {
                c.DiagnosisText = string.Empty;
                c.DiagnosisSeverity = DiagnosisSeverity.Nominal;
                c.BrakeItemName = string.Empty;
                c.Constraint = false;
                c.DiagnosisRevision = -1;
                return;
            }

            if (revision == c.DiagnosisRevision && c.Key == line.Key) return;
            c.DiagnosisRevision = revision;
            c.DiagnosisSeverity = d.Severity;
            c.Constraint = d.Constraint;
            c.BrakeItemName = d.BrakeItem.IsValid && (d.Brake == LineBrake.Material || d.Brake == LineBrake.Parts) ? items[d.BrakeItem].Name : string.Empty;
            string head = "DIAGNÓSTICO 1H: UTILIZACIÓN " + DiagnosisText.Percent(d.Working);
            if (d.Brake == LineBrake.None)
            {
                c.DiagnosisText = head + " · SIN FRENO" + (d.Constraint ? " · CUELLO DE BOTELLA DE " + DiagnosisText.Count(d.Constrains, "LÍNEA", "LÍNEAS") : string.Empty);
                return;
            }

            c.DiagnosisText = head + " · FRENO: " + DiagnosisText.BrakeWithShare(d, items) + " · CAUSA RAÍZ: " + DiagnosisText.Root(d, items)
                + " · RECOMENDACIÓN: " + DiagnosisText.Remedy(d, items)
                + (d.Constraint ? " · CUELLO DE BOTELLA DE " + DiagnosisText.Count(d.Constrains, "LÍNEA", "LÍNEAS") : string.Empty);
        }

        /// <summary>Nivel de la planta de la línea; el texto solo se recompone si cambia nivel o reforma.</summary>
        private static void BindPlant(LineCard c, PlantRecord plant)
        {
            if (plant == null)
            {
                c.PlantText = string.Empty;
                c.PlantKey = -1;
                return;
            }

            int mode = plant.InReform ? 2 : plant.ReformAvailable ? 1 : 0;
            long key = plant.Level * 10L + mode;
            if (key == c.PlantKey) return;
            c.PlantKey = key;
            c.PlantText = "PLANTA NV " + plant.Level.ToString(CultureInfo.InvariantCulture)
                + (mode == 2 ? " · EN REFORMA" : mode == 1 ? " · REFORMA DISPONIBLE" : string.Empty);
        }

        /// <summary>Escalón de cantidad de una orden de cola: cinco ciclos de una máquina.</summary>
        public static double QueueStep(RecipeDefinition recipe)
        {
            return Math.Max(1, recipe.Outputs[0].Amount * 5);
        }

        private static void BindQueue(LineCard c, ProductionLine line, ItemCatalog items)
        {
            IReadOnlyList<QueueEntry> q = line.Queue;
            List<QueueRow> rows = c.QueueList;
            c.HasQueue = q.Count > 0;
            c.CanQueue = q.Count < LineQueue.MaxEntries;
            for (int i = 0; i < q.Count; i++)
            {
                if (i == rows.Count) rows.Add(new QueueRow());
                QueueEntry e = q[i];
                QueueRow row = rows[i];
                bool active = i == line.QueueActive;
                string item = items[e.Recipe.Outputs[0].Item].Name;
                row.Index = i;
                row.Active = active;
                row.Sized = e.Mode != QueueMode.Continuous;
                row.CanUp = i > 0;
                row.CanDown = i < q.Count - 1;
                switch (e.Mode)
                {
                    case QueueMode.Lot:
                        row.Text = (i + 1) + " · LOTE " + LineTargets.Format(Math.Floor(e.Delivered + 1e-9)) + "/" + LineTargets.Format(e.Amount) + " " + item;
                        row.Fill = e.Amount > 0 ? Math.Min(1, e.Delivered / e.Amount) : 1;
                        break;
                    case QueueMode.Stock:
                        row.Text = (i + 1) + " · EXISTENCIAS " + LineTargets.Format(Math.Floor(e.Stock + 1e-9)) + "/" + LineTargets.Format(e.Amount) + " " + item;
                        row.Fill = e.Amount > 0 ? Math.Min(1, e.Stock / e.Amount) : 1;
                        break;
                    default:
                        row.Text = (i + 1) + " · CONTINUA · " + item;
                        row.Fill = 1;
                        break;
                }

                bool retooling = active && line.Status == LineStatus.Retooling;
                bool working = active && (line.IsProducing || line.Running);
                row.Alert = !working && !retooling && (e.State == QueueEntryState.Starved || e.State == QueueEntryState.Blocked || e.State == QueueEntryState.Locked);
                row.StateText = retooling ? "MONTANDO UTILLAJE"
                    : working ? "EN CURSO"
                    : active ? "VIGENTE · " + LineQueue.StateLabel(e.State)
                    : LineQueue.StateLabel(e.State);
            }

            if (rows.Count > q.Count) rows.RemoveRange(q.Count, rows.Count - q.Count);
            string standing = line.StandingRecipe != null ? ShortLabel(line.StandingRecipe, items) : ShortLabel(line.Recipe, items);
            c.QueueLine = q.Count == 0
                ? "SIN COLA DE FABRICACIÓN · RÉGIMEN PERMANENTE " + standing + (line.LotsCompleted > 0 ? " · " + LotsText(line.LotsCompleted) : string.Empty)
                : "COLA " + q.Count + "/" + LineQueue.MaxEntries + (line.QueueActive >= 0 ? " · VIGENTE " + (line.QueueActive + 1) : " · DESPACHANDO")
                    + " · " + line.QueueSwitches.ToString(CultureInfo.InvariantCulture) + (line.QueueSwitches == 1 ? " CAMBIO" : " CAMBIOS")
                    + (line.LotsCompleted > 0 ? " · " + LotsText(line.LotsCompleted) : string.Empty) + " · PERMANENTE " + standing;
        }

        private static string LotsText(int n) => n + (n == 1 ? " LOTE CUMPLIDO" : " LOTES CUMPLIDOS");

        public static string StatusText(ProductionLine line)
        {
            switch (line.Status)
            {
                case LineStatus.Running:
                    return line.WarmingUp ? "PRECALENTANDO · " + HeatText(line) : "EN MARCHA";
                case LineStatus.Partial:
                    return "MARCHA PARCIAL · " + line.Detail + (line.WarmingUp ? " · " + HeatText(line) : string.Empty);
                case LineStatus.Starved:
                    return "SIN MATERIAL · " + line.Detail;
                case LineStatus.OutputBlocked:
                    return "SIN ESPACIO · " + line.Detail;
                case LineStatus.AtTarget:
                    return "EN ESPERA · " + line.Detail;
                case LineStatus.Retooling:
                    return "CAMBIO DE UTILLAJE · " + NumberFormatter.FormatPercent(line.RetoolProgress) + " · "
                        + Math.Ceiling(line.RetoolRemaining).ToString("0", CultureInfo.InvariantCulture) + " MIN";
                case LineStatus.Off:
                    return line.Running ? "PARADA POR ORDEN · CICLO CARGADO EN PAUSA" : "PARADA POR ORDEN DEL MANDO";
                case LineStatus.NoPower:
                    return "SIN ENERGÍA · " + line.Detail + (line.Running ? " · CICLO CONGELADO" : string.Empty);
                case LineStatus.Maintenance:
                    return "MANTENIMIENTO PREVENTIVO · " + NumberFormatter.FormatPercent(line.ServiceProgress) + " · "
                        + Math.Ceiling(line.ServiceRemaining).ToString("0", CultureInfo.InvariantCulture) + " MIN";
                case LineStatus.Broken:
                    return line.InService
                        ? "AVERIADA · REPARACIÓN " + NumberFormatter.FormatPercent(line.ServiceProgress) + " · " + Math.Ceiling(line.ServiceRemaining).ToString("0", CultureInfo.InvariantCulture) + " MIN"
                        : "AVERIADA · " + line.Detail;
                case LineStatus.SafetyHold:
                    return "PARADA DE SEGURIDAD · " + line.Detail + " · "
                        + Math.Ceiling(line.SafetyRemaining).ToString("0", CultureInfo.InvariantCulture) + " MIN";
                default:
                    return "SIN AUTORIZACIÓN · " + line.Detail;
            }
        }

        /// <summary>"BANCO DE PRUEBAS: RECHAZO 3% · 12 RECHAZADOS".</summary>
        public static string QualityText(ProductionLine line, ModifierRegistry modifiers)
        {
            double rate = Math.Max(0, Math.Min(1, line.Definition.RejectRate * (modifiers != null ? modifiers.Factor(StatKeys.HeavyReject) : 1)));
            return "BANCO DE PRUEBAS: RECHAZO " + NumberFormatter.FormatPercent(rate, 1) + " · "
                + line.Rejected.ToString("0", CultureInfo.InvariantCulture) + " RECHAZADOS";
        }

        /// <summary>"SEGURIDAD: RIESGO 0.40% POR MÁQUINA Y CICLO · POLVORÍN ×1.0 · 2 ACCIDENTES · LOTES PERDIDOS 8".</summary>
        public static string SafetyText(ProductionLine line)
        {
            return "SEGURIDAD: RIESGO " + NumberFormatter.FormatPercent(line.IncidentRisk, 2) + " POR MÁQUINA Y CICLO · POLVORÍN ×"
                + line.HazardFactor.ToString("0.0", CultureInfo.InvariantCulture) + " · "
                + (line.Incidents == 0 ? "SIN ACCIDENTES"
                    : line.Incidents.ToString(CultureInfo.InvariantCulture) + (line.Incidents == 1 ? " ACCIDENTE" : " ACCIDENTES")
                      + " · PERDIDO " + NumberFormatter.Format(line.Lost));
        }

        /// <summary>"RED: 12 KW EN CARGA · 24 KW INSTALADOS · PRIORIDAD NORMAL".</summary>
        public static string PowerText(ProductionLine line)
        {
            return "RED: " + PowerSystem.Kw(line.Powered ? line.LoadKw : 0) + " EN CARGA · " + PowerSystem.Kw(line.Machines * line.KwPerMachine)
                + " INSTALADOS · PRIORIDAD " + SetLinePriorityCommand.Label(line.Priority);
        }

        /// <summary>"DESGASTE 63% · CADENCIA −8% · AVERÍA 1.20% POR MÁQUINA Y CICLO · MANTENIMIENTO AL 70% · 2 AVERÍAS".</summary>
        public static string WearText(ProductionLine line)
        {
            double slow = 1 - line.WearFactor;
            return "DESGASTE " + NumberFormatter.FormatPercent(line.Wear)
                + (slow > 1e-9 ? " · CADENCIA −" + NumberFormatter.FormatPercent(slow) : string.Empty)
                + " · AVERÍA " + NumberFormatter.FormatPercent(line.BreakdownRisk, 2) + " POR MÁQUINA Y CICLO · "
                + (line.MaintenancePolicy > 0 ? "MANTENIMIENTO AL " + NumberFormatter.FormatPercent(line.MaintenancePolicy) : "MANTENIMIENTO POR ORDEN")
                + (line.MaintenanceOrdered ? " · ORDENADO" : string.Empty)
                + (line.PartsShortReported && !line.InService ? " · FALTAN REPUESTOS" : string.Empty)
                + (line.Breakdowns > 0 ? " · " + line.Breakdowns.ToString(CultureInfo.InvariantCulture) + (line.Breakdowns == 1 ? " AVERÍA" : " AVERÍAS") : string.Empty);
        }

        public static MaintainLineCommand Maintain(GameManager game, string key)
        {
            if (game == null || game.State != GameState.Running || string.IsNullOrEmpty(key)) return null;
            var cmd = new MaintainLineCommand(key);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Pasa al siguiente umbral de mantenimiento automático (NO → 50 → 70 → 90 → NO).</summary>
        public static SetMaintenancePolicyCommand CyclePolicy(GameManager game, string key)
        {
            ProductionLine line;
            if (game == null || game.State != GameState.Running || !TryFind(game, key, out line)) return null;
            var cmd = new SetMaintenancePolicyCommand(key, SetMaintenancePolicyCommand.Next(line.MaintenancePolicy));
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>"HORNOS AL 40% · CADENCIA 55%".</summary>
        public static string HeatText(ProductionLine line)
        {
            return (line.Definition.Station == RecipeStation.Refinery ? "REACTORES AL " : "HORNOS AL ") + NumberFormatter.FormatPercent(line.Heat)
                + " · CADENCIA " + NumberFormatter.FormatPercent(line.HeatFactor);
        }

        /// <summary>Lo que falta en almacén para cargar una máquina (cantidades actuales).</summary>
        private static ItemBundle Shortfall(Stockpile stock, ItemBundle inputs)
        {
            var missing = new List<ItemAmount>(inputs.Count);
            for (int i = 0; i < inputs.Count; i++)
            {
                double gap = inputs[i].Amount - stock.Get(inputs[i].Item);
                if (gap > 1e-9) missing.Add(new ItemAmount(inputs[i].Item, gap));
            }

            return new ItemBundle(missing);
        }

        /// <summary>Etiqueta corta de utillaje: el artículo principal que produce ("9MM", "FULMINANTES", "CAJAS 5.56").</summary>
        internal static string ShortLabel(RecipeDefinition r, ItemCatalog items)
        {
            if (r.ShortLabel != null) return r.ShortLabel;
            ItemDefinition def = items[r.Outputs[0].Item];
            string name = def.Name;
            return name.StartsWith("CARTUCHOS ", StringComparison.Ordinal) ? name.Substring(10) : name;
        }

        public static BuildLineCommand Build(GameManager game, string typeId)
        {
            if (game == null || game.State != GameState.Running || string.IsNullOrEmpty(typeId)) return null;
            var cmd = new BuildLineCommand(typeId);
            game.Enqueue(cmd);
            return cmd;
        }

        public static ExpandLineCommand Expand(GameManager game, string key)
        {
            if (game == null || game.State != GameState.Running || string.IsNullOrEmpty(key)) return null;
            var cmd = new ExpandLineCommand(key);
            game.Enqueue(cmd);
            return cmd;
        }

        public static RetoolLineCommand Retool(GameManager game, string key, string recipeId)
        {
            if (game == null || game.State != GameState.Running || string.IsNullOrEmpty(key) || string.IsNullOrEmpty(recipeId)) return null;
            var cmd = new RetoolLineCommand(key, recipeId);
            game.Enqueue(cmd);
            return cmd;
        }

        public static ToggleLineCommand Toggle(GameManager game, string key)
        {
            ProductionLine line;
            if (game == null || game.State != GameState.Running || !TryFind(game, key, out line)) return null;
            var cmd = new ToggleLineCommand(key, !line.Enabled);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Sube o baja el tope un escalón (ver <see cref="LineTargets.Step"/>).</summary>
        public static SetLineTargetCommand StepTarget(GameManager game, string key, int direction)
        {
            ProductionLine line;
            EconomyState economy;
            if (game == null || game.State != GameState.Running || !TryFind(game, key, out line) || !game.Context.Services.TryGet(out economy)) return null;
            RecipeDefinition basis = line.HasQueue && line.StandingRecipe != null ? line.StandingRecipe : line.Recipe;
            double stock = economy.Base.Get(basis.Outputs[0].Item);
            var cmd = new SetLineTargetCommand(key, LineTargets.Step(line.TargetStock, basis.Outputs[0].Amount, stock, direction));
            game.Enqueue(cmd);
            return cmd;
        }

        public static SetLinePriorityCommand SetPriority(GameManager game, string key, PowerPriority priority)
        {
            if (game == null || game.State != GameState.Running || string.IsNullOrEmpty(key)) return null;
            var cmd = new SetLinePriorityCommand(key, priority);
            game.Enqueue(cmd);
            return cmd;
        }

        public static SetLineTargetCommand ClearTarget(GameManager game, string key)
        {
            if (game == null || game.State != GameState.Running || string.IsNullOrEmpty(key)) return null;
            var cmd = new SetLineTargetCommand(key, double.PositiveInfinity);
            game.Enqueue(cmd);
            return cmd;
        }

        public static QueueOrderCommand Enqueue(GameManager game, string key, string recipeId, QueueMode mode, double amount)
        {
            if (game == null || game.State != GameState.Running || string.IsNullOrEmpty(key) || string.IsNullOrEmpty(recipeId)) return null;
            var cmd = new QueueOrderCommand(key, recipeId, mode, amount);
            game.Enqueue(cmd);
            return cmd;
        }

        public static RemoveQueueOrderCommand Dequeue(GameManager game, string key, int index)
        {
            if (game == null || game.State != GameState.Running || string.IsNullOrEmpty(key)) return null;
            var cmd = new RemoveQueueOrderCommand(key, index);
            game.Enqueue(cmd);
            return cmd;
        }

        public static MoveQueueOrderCommand MoveQueue(GameManager game, string key, int index, int delta)
        {
            if (game == null || game.State != GameState.Running || string.IsNullOrEmpty(key)) return null;
            var cmd = new MoveQueueOrderCommand(key, index, delta);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Sube o baja la cantidad de una orden un escalón (cinco ciclos de una máquina; mínimo un escalón).</summary>
        public static SetQueueAmountCommand StepQueue(GameManager game, string key, int index, int direction)
        {
            ProductionLine line;
            if (game == null || game.State != GameState.Running || !TryFind(game, key, out line) || index < 0 || index >= line.Queue.Count) return null;
            QueueEntry e = line.Queue[index];
            if (e.Mode == QueueMode.Continuous) return null;
            double step = QueueStep(e.Recipe);
            var cmd = new SetQueueAmountCommand(key, index, Math.Max(step, e.Amount + (direction > 0 ? step : -step)));
            game.Enqueue(cmd);
            return cmd;
        }

        public static ClearQueueCommand ClearQueue(GameManager game, string key)
        {
            if (game == null || game.State != GameState.Running || string.IsNullOrEmpty(key)) return null;
            var cmd = new ClearQueueCommand(key);
            game.Enqueue(cmd);
            return cmd;
        }

        private static bool TryFind(GameManager game, string key, out ProductionLine line)
        {
            line = null;
            LineState lines;
            return !string.IsNullOrEmpty(key) && game.Context.Services.TryGet(out lines) && lines.TryGet(key, out line);
        }
    }

    /// <summary>Escalones del tope de existencias de una línea.</summary>
    public static class LineTargets
    {
        /// <summary>
        /// Escalón = 5 ciclos de una máquina (1000 cartuchos, 5 cajas). Sin tope, el primer paso
        /// fija el escalón por encima de las existencias actuales; bajar del primer escalón no se
        /// admite (para no producir, se para la línea).
        /// </summary>
        public static double Step(double current, double perCycle, double stock, int direction)
        {
            double step = Math.Max(1, perCycle * 5);
            if (double.IsPositiveInfinity(current))
            {
                double above = Math.Ceiling((stock + 1e-9) / step) * step;
                if (above <= stock + 1e-9) above += step;
                return direction > 0 ? above + step : Math.Max(step, above);
            }

            double next = current + (direction > 0 ? step : -step);
            return Math.Max(step, next);
        }

        public static string Format(double value)
        {
            return value < 1e6 ? value.ToString("0", CultureInfo.InvariantCulture) : NumberFormatter.Format(value);
        }
    }
}
