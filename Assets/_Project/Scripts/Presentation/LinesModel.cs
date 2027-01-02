using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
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
using Retaguardia.Progression.Unlocks;

namespace Retaguardia.Presentation
{
    /// <summary>Utillaje que admite una línea (botón de cambio).</summary>
    public sealed class ToolingOption
    {
        public string RecipeId { get; internal set; }

        public string Label { get; internal set; }

        internal RecipeDefinition LabelFor;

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

        internal readonly TextKey TextKey = new TextKey();
        internal readonly TextKey StateKey = new TextKey();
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

        // Firmas de los textos (0.0.96): cada uno se compone solo cuando cambian los datos de los que sale.
        internal readonly TextKey MachinesKey = new TextKey();
        internal readonly TextKey InputKey = new TextKey();
        internal readonly TextKey OutputKey = new TextKey();
        internal readonly TextKey RateKey = new TextKey();
        internal readonly TextKey TargetKey = new TextKey();
        internal readonly TextKey CostKey = new TextKey();
        internal readonly TextKey ExpandKey = new TextKey();
        internal readonly TextKey HeatKey = new TextKey();
        internal readonly TextKey QualityKey = new TextKey();
        internal readonly TextKey SafetyKey = new TextKey();
        internal readonly TextKey PowerKey = new TextKey();
        internal readonly TextKey WearKey = new TextKey();
        internal readonly TextKey PolicyKey = new TextKey();
        internal readonly TextKey MaintainKey = new TextKey();
        internal readonly TextKey StatusKey = new TextKey();
        internal readonly TextKey QueueKey = new TextKey();
        internal ItemBundle ExpandCost;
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

        internal readonly TextKey CostKey = new TextKey();
        internal readonly TextKey StatusKey = new TextKey();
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
        private readonly RefreshGate _gate = new RefreshGate();
        private readonly TextKey _summaryKey = new TextKey();

        // Textos compuestos (0.0.96): el panel recompone en cada ciclo, y lo que cambia con cada ciclo (el desgaste, el calor,
        // lo entregado, el diagnóstico de cada minuto) se escribe aquí; solo se crea la cadena del texto que dice otra cosa.
        private readonly TextComposer _text = new TextComposer(256);

        public IReadOnlyList<LineCard> Cards => _cards;

        public IReadOnlyList<LineBuildOption> BuildOptions => _build;

        /// <summary>Hay algún tipo de línea autorizado o alguna línea construida.</summary>
        public bool Visible { get; private set; }

        public string SummaryText { get; private set; } = string.Empty;

        /// <summary>Veces que el panel ha recompuesto sus textos (0.0.96): en cada ciclo, o cuando cambia lo que lee.</summary>
        public int Compositions { get; private set; }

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
                _gate.Reset();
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

            // Puerta de refresco (0.0.96): las líneas cambian en cada ciclo, así que el panel firma el ciclo. Sin un
            // ciclo de por medio (en pausa, o si la interfaz refresca más deprisa que la simulación) no recompone; el
            // avance visual de las barras sigue. Entran también las revisiones de lo que lee, por si cambia fuera de
            // un ciclo: líneas, existencias de Base, contadores, autorizaciones, plantas, diagnóstico y dirección.
            UnlockState granted;
            _gate.Begin(game);
            _gate.Add(game.CurrentTick);
            _gate.Add(lines.Revision);
            _gate.Add(stock.Revision);
            _gate.Add(game.Context.Counters.Revision);
            _gate.Add(game.Context.Services.TryGet(out granted) ? granted.GrantedCount : -1);
            _gate.Add(_plants != null ? _plants.Revision : -1);
            _gate.Add(_diagnostics != null ? _diagnostics.Revision : -1);
            _gate.Add(directorate != null ? directorate.Revision : -1);
            if (!_gate.End())
            {
                Interpolate(game);
                return;
            }

            Compositions++;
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
                if (o.CostKey.Begin().AddRef(def).AddRef(items).Changed()) o.CostText = def.BuildCost.Describe(items);
                int built = lines.CountOf(def.Id);
                bool room = built < def.MaxInstances;
                bool affordable = stock.CanAfford(def.BuildCost);
                o.CanBuild = unlocked && room && affordable;
                o.Commissioned = works && directorate.CommissionType == def.Id;
                o.CanCommission = unlocked && room && !affordable && works && !o.Commissioned;
                if (o.StatusKey.Begin().AddRef(def).Add(unlocked).Add(room).Add(built).Add(o.Commissioned).Add(affordable).Add(o.CanCommission).Changed())
                {
                    if (!unlocked)
                    {
                        o.StatusText = "PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO";
                    }
                    else
                    {
                        TextComposer t = _text.Begin();
                        if (!room) t.Add("NAVE COMPLETA · ");
                        t.Add(built).Add('/').Add(def.MaxInstances).Add(" LÍNEAS");
                        if (room)
                        {
                            t.Add(o.Commissioned ? " · ENCARGADA A LA DIRECCIÓN DE PRODUCCIÓN"
                                : affordable ? string.Empty : o.CanCommission ? " · RECURSOS INSUFICIENTES: SE PUEDE ENCARGAR A LA DIRECCIÓN" : " · RECURSOS INSUFICIENTES");
                        }

                        o.StatusText = t.Text(o.StatusText);
                    }
                }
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
            double cycles = game.Context.Counters.Get(ProductionCounters.AutoCycles);
            double accidents = game.Context.Counters.Get(ProductionCounters.Incidents);
            if (_summaryKey.Begin().Add(lines.Lines.Count).Add(lines.TotalMachines).Add(producing).Add(stalled).Add(held).Add(unpowered).Add(broken)
                    .Add(service).Add(refit).Add(cycles).Add(accidents).Changed())
            {
                if (lines.Lines.Count == 0)
                {
                    SummaryText = "SIN LÍNEAS CONSTRUIDAS · LA OBRA INCLUYE LA PRIMERA MÁQUINA";
                }
                else
                {
                    TextComposer t = _text.Begin().Add("LÍNEAS ").Add(lines.Lines.Count).Add(" · MÁQUINAS ").Add(lines.TotalMachines)
                        .Add(" · EN MARCHA ").Add(producing).Add(" · DETENIDAS ").Add(stalled).Add(" · EN TOPE ").Add(held);
                    if (unpowered > 0) t.Add(" · SIN ENERGÍA ").Add(unpowered);
                    if (broken > 0) t.Add(" · AVERIADAS ").Add(broken);
                    if (service > 0) t.Add(" · EN MANTENIMIENTO ").Add(service);
                    if (refit > 0) t.Add(" · EN REFORMA ").Add(refit);
                    t.Add(" · CICLOS AUTOMÁTICOS ").Add(cycles, "0");
                    if (accidents > 0) t.Add(" · ACCIDENTES ").Add(accidents, "0");
                    SummaryText = t.Text(SummaryText);
                }
            }

            Interpolate(game);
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
            TextComposer t = _text;
            if (c.MachinesKey.Begin().Add(line.Machines).Add(line.MaxMachines).Changed())
            {
                c.MachinesText = t.Begin().Add("MÁQUINAS ").Add(line.Machines).Add('/').Add(line.MaxMachines).Text(c.MachinesText);
            }

            PlantRecord plant = _plants != null ? _plants.Of(line.Definition) : null;
            BindPlant(c, plant);
            if (c.InputKey.Begin().AddRef(r).AddRef(items).Add(line.Machines).Changed())
            {
                c.InputText = r.Inputs.IsEmpty ? "SIN CONSUMO" : r.Inputs.AddDescribeScaled(t.Begin(), items, line.Machines).Text(c.InputText);
            }

            if (c.OutputKey.Begin().AddRef(r).AddRef(items).Add(line.Machines).Add(line.YieldFactor).Changed())
            {
                c.OutputText = r.Outputs.AddDescribeScaled(t.Begin(), items, line.YieldFactor * line.Machines).Text(c.OutputText);
            }

            if (c.RateKey.Begin().AddRef(primary).Add(line.NominalPerHour).Add(line.EffectiveCycleSeconds).Add(line.Produced).Add(line.Spilled).Changed())
            {
                NumberFormatter.AddFormat(t.Begin().Add("CAPACIDAD "), line.NominalPerHour).Add(' ').Add(primary.Name).Add("/H · CICLO ")
                    .Add(line.EffectiveCycleSeconds, "0.0").Add(" MIN · ENTREGADO ");
                NumberFormatter.AddFormat(t, line.Produced);
                if (line.Spilled > 0) NumberFormatter.AddFormat(t.Add(" · MERMA "), line.Spilled);
                c.RateText = t.Text(c.RateText);
            }

            c.HasTarget = line.HasTarget;
            RecipeDefinition basis = line.HasQueue && line.StandingRecipe != null ? line.StandingRecipe : r;
            double inBase = Math.Floor(economy.Base.Get(basis.Outputs[0].Item) + 1e-9);
            if (c.TargetKey.Begin().AddRef(basis).Add(line.HasQueue).Add(line.HasTarget).Add(line.TargetStock).Add(line.DirectedTarget).Add(inBase).Changed())
            {
                t.Begin();
                if (line.HasQueue)
                {
                    if (line.HasTarget) LineTargets.AddFormat(t.Add("TOPE PERMANENTE "), line.TargetStock);
                    else t.Add("SIN TOPE PERMANENTE");
                    c.TargetText = t.Add(" · RIGE AL AGOTAR LA COLA").Text(c.TargetText);
                }
                else if (line.HasTarget)
                {
                    LineTargets.AddFormat(t.Add(line.DirectedTarget ? "TOPE DE EQUILIBRIO " : "TOPE "), line.TargetStock).Add(" · EN BASE ");
                    LineTargets.AddFormat(t, inBase);
                    if (line.DirectedTarget) t.Add(" · LO FIJA LA DIRECCIÓN DE PRODUCCIÓN");
                    c.TargetText = t.Text(c.TargetText);
                }
                else
                {
                    c.TargetText = "SIN TOPE DE EXISTENCIAS";
                }
            }

            // El coste de la máquina siguiente solo depende del tipo de línea y de sus máquinas.
            if (c.CostKey.Begin().AddRef(line.Definition).Add(line.Machines).Changed()) c.ExpandCost = line.Definition.CostForMachine(line.Machines);
            c.CanExpand = line.CanExpand && economy.Base.CanAfford(c.ExpandCost);
            if (c.ExpandKey.Begin().Add(line.CanExpand).AddRef(c.ExpandCost).AddRef(items).Changed())
            {
                c.ExpandText = line.CanExpand ? c.ExpandCost.AddDescribe(t.Begin().Add("+ MÁQUINA · "), items).Text(c.ExpandText) : "LÍNEA AL MÁXIMO DE MÁQUINAS";
            }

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

            if (c.HeatKey.Begin().AddRef(line.Definition).Add(line.Heat).Add(line.HeatFactor).Changed())
            {
                c.HeatLine = line.Definition.HasHeat ? AddHeatText(t.Begin(), line).Text(c.HeatLine) : string.Empty;
            }

            if (c.QualityKey.Begin().AddRef(line.Definition).AddRef(modifiers).Add(modifiers != null ? modifiers.Revision : -1).Add(line.Rejected).Changed())
            {
                c.QualityLine = line.Definition.RejectRate > 0 ? AddQualityText(t.Begin(), line, modifiers).Text(c.QualityLine) : string.Empty;
            }

            if (c.SafetyKey.Begin().AddRef(line.Definition).Add(line.IncidentRisk).Add(line.HazardFactor).Add(line.Incidents).Add(line.Lost).Changed())
            {
                c.SafetyLine = line.Definition.HasHazard ? AddSafetyText(t.Begin(), line).Text(c.SafetyLine) : string.Empty;
            }

            c.Priority = line.Priority;
            c.PowerCut = !line.Powered;
            if (c.PowerKey.Begin().AddRef(line.Definition).Add(line.Powered).Add(line.LoadKw).Add(line.Machines).Add(line.KwPerMachine).Add((int)line.Priority).Changed())
            {
                c.PowerLine = line.Definition.PowerKw > 0 ? AddPowerText(t.Begin(), line).Text(c.PowerLine) : string.Empty;
            }

            c.Wear = line.Wear;
            if (c.WearKey.Begin().AddRef(line.Definition).Add(line.Wear).Add(line.WearFactor).Add(line.BreakdownRisk).Add(line.MaintenancePolicy)
                    .Add(line.MaintenanceOrdered).Add(line.PartsShortReported).Add(line.InService).Add(line.Breakdowns).Changed())
            {
                c.WearLine = line.Definition.HasWear ? AddWearText(t.Begin(), line).Text(c.WearLine) : string.Empty;
            }

            c.WearAlert = line.Broken || line.Wear + 1e-9 >= LineDefinition.BreakdownWearStart + 0.3 || line.PartsShortReported;
            if (c.PolicyKey.Begin().Add(line.MaintenancePolicy).Changed())
            {
                c.PolicyText = line.MaintenancePolicy > 0 ? NumberFormatter.AddPercent(t.Begin().Add("AUTO "), line.MaintenancePolicy).Text(c.PolicyText) : "AUTO NO";
            }

            c.CanMaintain = line.Definition.HasWear && !line.Broken && !line.InService && !line.MaintenanceOrdered;
            if (c.MaintainKey.Begin().Add(line.Broken).Add(line.InService).Add(line.MaintenanceOrdered).Add(line.PartsForService).Changed())
            {
                c.MaintainText = line.Broken ? "AVERIADA"
                    : line.InService ? "EN MANTENIMIENTO"
                    : line.MaintenanceOrdered ? "MANTENIMIENTO ORDENADO"
                    : t.Begin().Add("MANTENIMIENTO · ").Add(line.PartsForService).Add(" REPUESTOS").Text(c.MaintainText);
            }

            if (StatusChanged(c, line, r, items, economy.Base, plant))
            {
                t.Begin();
                if (line.Status == LineStatus.Starved)
                {
                    AddShortfall(t.Add("SIN MATERIAL · FALTA "), economy.Base, r.Inputs, items).Add(" POR MÁQUINA");
                }
                else if (line.Status == LineStatus.Refit && plant != null && plant.Reforming != null)
                {
                    NumberFormatter.AddPercent(t.Add("EN REFORMA · ").Add(plant.Reforming.Name).Add(" · "), plant.ReformProgress).Add(" · ")
                        .Add(Math.Ceiling(plant.ReformRemaining), "0").Add(" MIN");
                }
                else
                {
                    AddStatusText(t, line);
                }

                c.StatusText = t.Text(c.StatusText);
            }

            lines.RecipesFor(line.Definition, _recipes);
            List<ToolingOption> tooling = c.ToolingList;
            for (int i = 0; i < _recipes.Count; i++)
            {
                if (i == tooling.Count) tooling.Add(new ToolingOption());
                RecipeDefinition option = _recipes[i];
                ToolingOption o = tooling[i];
                o.RecipeId = option.Id;
                if (!ReferenceEquals(o.LabelFor, option))
                {
                    o.Label = ShortLabel(option, items);
                    o.LabelFor = option;
                }

                o.Current = ReferenceEquals(option, line.HasQueue && line.StandingRecipe != null ? line.StandingRecipe : r);
                o.Unlocked = (option.RequiredUnlock == null || (unlocks != null && unlocks.IsUnlocked(option.RequiredUnlock)))
                    && (option.RequiredPlant == null || (_plants != null && _plants.IsAvailable(option)));
                o.Available = !o.Current && o.Unlocked;
                o.Step = QueueStep(option);
            }

            if (tooling.Count > _recipes.Count) tooling.RemoveRange(_recipes.Count, tooling.Count - _recipes.Count);
            BindQueue(t, c, line, items);
            BindDiagnosis(t, c, line, items);
        }

        /// <summary>Firma del texto de estado: todo lo que leen sus ramas y <see cref="StatusText(ProductionLine)"/>.</summary>
        private static bool StatusChanged(LineCard c, ProductionLine line, RecipeDefinition r, ItemCatalog items, Stockpile stock, PlantRecord plant)
        {
            TextKey k = c.StatusKey.Begin().Add((int)line.Status).AddRef(line.Definition).AddRef(r).AddRef(items).AddRef(line.Detail)
                .Add(line.WarmingUp).Add(line.Heat).Add(line.HeatFactor).Add(line.Running).Add(line.InService)
                .Add(line.RetoolProgress).Add(line.RetoolRemaining).Add(line.ServiceProgress).Add(line.ServiceRemaining).Add(line.SafetyRemaining)
                .AddRef(plant).AddRef(plant != null ? plant.Reforming : null).Add(plant != null ? plant.ReformProgress : 0).Add(plant != null ? plant.ReformRemaining : 0);
            if (line.Status == LineStatus.Starved)
            {
                for (int i = 0; i < r.Inputs.Count; i++) k.Add(stock.Get(r.Inputs[i].Item));
            }

            return k.Changed();
        }

        /// <summary>Diagnóstico de la última hora (0.0.24): solo se recompone con cada análisis.</summary>
        private void BindDiagnosis(TextComposer t, LineCard c, ProductionLine line, ItemCatalog items)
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
            DiagnosisText.AddPercent(t.Begin().Add("DIAGNÓSTICO 1H: UTILIZACIÓN "), d.Working);
            if (d.Brake == LineBrake.None)
            {
                t.Add(" · SIN FRENO");
            }
            else
            {
                DiagnosisText.AddBrakeWithShare(t.Add(" · FRENO: "), d, items).Add(" · CAUSA RAÍZ: ");
                DiagnosisText.AddRemedy(DiagnosisText.AddRoot(t, d, items).Add(" · RECOMENDACIÓN: "), d, items);
            }

            if (d.Constraint) DiagnosisText.AddCount(t.Add(" · CUELLO DE BOTELLA DE "), d.Constrains, "LÍNEA", "LÍNEAS");
            c.DiagnosisText = t.Text(c.DiagnosisText);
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

        private static void BindQueue(TextComposer t, LineCard c, ProductionLine line, ItemCatalog items)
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
                bool text = row.TextKey.Begin().Add(i).Add((int)e.Mode).AddRef(item).Add(Math.Floor(e.Delivered + 1e-9)).Add(Math.Floor(e.Stock + 1e-9)).Add(e.Amount).Changed();
                switch (e.Mode)
                {
                    case QueueMode.Lot:
                        if (text)
                        {
                            LineTargets.AddFormat(t.Begin().Add(i + 1).Add(" · LOTE "), Math.Floor(e.Delivered + 1e-9)).Add('/');
                            row.Text = LineTargets.AddFormat(t, e.Amount).Add(' ').Add(item).Text(row.Text);
                        }

                        row.Fill = e.Amount > 0 ? Math.Min(1, e.Delivered / e.Amount) : 1;
                        break;
                    case QueueMode.Stock:
                        if (text)
                        {
                            LineTargets.AddFormat(t.Begin().Add(i + 1).Add(" · EXISTENCIAS "), Math.Floor(e.Stock + 1e-9)).Add('/');
                            row.Text = LineTargets.AddFormat(t, e.Amount).Add(' ').Add(item).Text(row.Text);
                        }

                        row.Fill = e.Amount > 0 ? Math.Min(1, e.Stock / e.Amount) : 1;
                        break;
                    default:
                        if (text) row.Text = t.Begin().Add(i + 1).Add(" · CONTINUA · ").Add(item).Text(row.Text);
                        row.Fill = 1;
                        break;
                }

                bool retooling = active && line.Status == LineStatus.Retooling;
                bool working = active && (line.IsProducing || line.Running);
                row.Alert = !working && !retooling && (e.State == QueueEntryState.Starved || e.State == QueueEntryState.Blocked || e.State == QueueEntryState.Locked);
                if (row.StateKey.Begin().Add(retooling).Add(working).Add(active).Add((int)e.State).Changed())
                {
                    row.StateText = retooling ? "MONTANDO UTILLAJE"
                        : working ? "EN CURSO"
                        : active ? t.Begin().Add("VIGENTE · ").Add(LineQueue.StateLabel(e.State)).Text(row.StateText)
                        : LineQueue.StateLabel(e.State);
                }
            }

            if (rows.Count > q.Count) rows.RemoveRange(q.Count, rows.Count - q.Count);
            RecipeDefinition permanent = line.StandingRecipe ?? line.Recipe;
            if (!c.QueueKey.Begin().AddRef(permanent).AddRef(items).Add(q.Count).Add(line.QueueActive).Add(line.QueueSwitches).Add(line.LotsCompleted).Changed()) return;
            t.Begin();
            if (q.Count == 0)
            {
                AddShortLabel(t.Add("SIN COLA DE FABRICACIÓN · RÉGIMEN PERMANENTE "), permanent, items);
                if (line.LotsCompleted > 0) AddLots(t.Add(" · "), line.LotsCompleted);
            }
            else
            {
                t.Add("COLA ").Add(q.Count).Add('/').Add(LineQueue.MaxEntries);
                if (line.QueueActive >= 0) t.Add(" · VIGENTE ").Add(line.QueueActive + 1);
                else t.Add(" · DESPACHANDO");
                t.Add(" · ").Add(line.QueueSwitches).Add(line.QueueSwitches == 1 ? " CAMBIO" : " CAMBIOS");
                if (line.LotsCompleted > 0) AddLots(t.Add(" · "), line.LotsCompleted);
                AddShortLabel(t.Add(" · PERMANENTE "), permanent, items);
            }

            c.QueueLine = t.Text(c.QueueLine);
        }

        private static TextComposer AddLots(TextComposer into, int n) => into.Add(n).Add(n == 1 ? " LOTE CUMPLIDO" : " LOTES CUMPLIDOS");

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

        /// <summary>El mismo texto que <see cref="StatusText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddStatusText(TextComposer into, ProductionLine line)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            switch (line.Status)
            {
                case LineStatus.Running:
                    return line.WarmingUp ? AddHeatText(into.Add("PRECALENTANDO · "), line) : into.Add("EN MARCHA");
                case LineStatus.Partial:
                    into.Add("MARCHA PARCIAL · ").Add(line.Detail);
                    return line.WarmingUp ? AddHeatText(into.Add(" · "), line) : into;
                case LineStatus.Starved:
                    return into.Add("SIN MATERIAL · ").Add(line.Detail);
                case LineStatus.OutputBlocked:
                    return into.Add("SIN ESPACIO · ").Add(line.Detail);
                case LineStatus.AtTarget:
                    return into.Add("EN ESPERA · ").Add(line.Detail);
                case LineStatus.Retooling:
                    return AddProgress(into.Add("CAMBIO DE UTILLAJE · "), line.RetoolProgress, line.RetoolRemaining);
                case LineStatus.Off:
                    return into.Add(line.Running ? "PARADA POR ORDEN · CICLO CARGADO EN PAUSA" : "PARADA POR ORDEN DEL MANDO");
                case LineStatus.NoPower:
                    into.Add("SIN ENERGÍA · ").Add(line.Detail);
                    return line.Running ? into.Add(" · CICLO CONGELADO") : into;
                case LineStatus.Maintenance:
                    return AddProgress(into.Add("MANTENIMIENTO PREVENTIVO · "), line.ServiceProgress, line.ServiceRemaining);
                case LineStatus.Broken:
                    return line.InService
                        ? AddProgress(into.Add("AVERIADA · REPARACIÓN "), line.ServiceProgress, line.ServiceRemaining)
                        : into.Add("AVERIADA · ").Add(line.Detail);
                case LineStatus.SafetyHold:
                    return into.Add("PARADA DE SEGURIDAD · ").Add(line.Detail).Add(" · ").Add(Math.Ceiling(line.SafetyRemaining), "0").Add(" MIN");
                default:
                    return into.Add("SIN AUTORIZACIÓN · ").Add(line.Detail);
            }
        }

        /// <summary>"40% · 12 MIN".</summary>
        private static TextComposer AddProgress(TextComposer into, double progress, double remaining)
        {
            return NumberFormatter.AddPercent(into, progress).Add(" · ").Add(Math.Ceiling(remaining), "0").Add(" MIN");
        }

        /// <summary>"BANCO DE PRUEBAS: RECHAZO 3% · 12 RECHAZADOS".</summary>
        public static string QualityText(ProductionLine line, ModifierRegistry modifiers)
        {
            double rate = Math.Max(0, Math.Min(1, line.Definition.RejectRate * (modifiers != null ? modifiers.Factor(StatKeys.HeavyReject) : 1)));
            return "BANCO DE PRUEBAS: RECHAZO " + NumberFormatter.FormatPercent(rate, 1) + " · "
                + line.Rejected.ToString("0", CultureInfo.InvariantCulture) + " RECHAZADOS";
        }

        /// <summary>El mismo texto que <see cref="QualityText"/> (0.0.96).</summary>
        public static TextComposer AddQualityText(TextComposer into, ProductionLine line, ModifierRegistry modifiers)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            double rate = Math.Max(0, Math.Min(1, line.Definition.RejectRate * (modifiers != null ? modifiers.Factor(StatKeys.HeavyReject) : 1)));
            return NumberFormatter.AddPercent(into.Add("BANCO DE PRUEBAS: RECHAZO "), rate, 1).Add(" · ").Add(line.Rejected, "0").Add(" RECHAZADOS");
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

        /// <summary>El mismo texto que <see cref="SafetyText"/> (0.0.96).</summary>
        public static TextComposer AddSafetyText(TextComposer into, ProductionLine line)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            NumberFormatter.AddPercent(into.Add("SEGURIDAD: RIESGO "), line.IncidentRisk, 2).Add(" POR MÁQUINA Y CICLO · POLVORÍN ×")
                .Add(line.HazardFactor, "0.0").Add(" · ");
            if (line.Incidents == 0) return into.Add("SIN ACCIDENTES");
            into.Add(line.Incidents).Add(line.Incidents == 1 ? " ACCIDENTE" : " ACCIDENTES").Add(" · PERDIDO ");
            return NumberFormatter.AddFormat(into, line.Lost);
        }

        /// <summary>"RED: 12 KW EN CARGA · 24 KW INSTALADOS · PRIORIDAD NORMAL".</summary>
        public static string PowerText(ProductionLine line)
        {
            return "RED: " + PowerSystem.Kw(line.Powered ? line.LoadKw : 0) + " EN CARGA · " + PowerSystem.Kw(line.Machines * line.KwPerMachine)
                + " INSTALADOS · PRIORIDAD " + SetLinePriorityCommand.Label(line.Priority);
        }

        /// <summary>El mismo texto que <see cref="PowerText"/> (0.0.96).</summary>
        public static TextComposer AddPowerText(TextComposer into, ProductionLine line)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            PowerSystem.AddKw(into.Add("RED: "), line.Powered ? line.LoadKw : 0).Add(" EN CARGA · ");
            return PowerSystem.AddKw(into, line.Machines * line.KwPerMachine).Add(" INSTALADOS · PRIORIDAD ").Add(SetLinePriorityCommand.Label(line.Priority));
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

        /// <summary>El mismo texto que <see cref="WearText"/> (0.0.96).</summary>
        public static TextComposer AddWearText(TextComposer into, ProductionLine line)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            double slow = 1 - line.WearFactor;
            NumberFormatter.AddPercent(into.Add("DESGASTE "), line.Wear);
            if (slow > 1e-9) NumberFormatter.AddPercent(into.Add(" · CADENCIA −"), slow);
            NumberFormatter.AddPercent(into.Add(" · AVERÍA "), line.BreakdownRisk, 2).Add(" POR MÁQUINA Y CICLO · ");
            if (line.MaintenancePolicy > 0) NumberFormatter.AddPercent(into.Add("MANTENIMIENTO AL "), line.MaintenancePolicy);
            else into.Add("MANTENIMIENTO POR ORDEN");
            if (line.MaintenanceOrdered) into.Add(" · ORDENADO");
            if (line.PartsShortReported && !line.InService) into.Add(" · FALTAN REPUESTOS");
            return line.Breakdowns > 0 ? into.Add(" · ").Add(line.Breakdowns).Add(line.Breakdowns == 1 ? " AVERÍA" : " AVERÍAS") : into;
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

        /// <summary>El mismo texto que <see cref="HeatText"/> (0.0.96).</summary>
        public static TextComposer AddHeatText(TextComposer into, ProductionLine line)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            NumberFormatter.AddPercent(into.Add(line.Definition.Station == RecipeStation.Refinery ? "REACTORES AL " : "HORNOS AL "), line.Heat);
            return NumberFormatter.AddPercent(into.Add(" · CADENCIA "), line.HeatFactor);
        }

        /// <summary>
        /// Lo que falta en almacén para cargar una máquina (cantidades actuales), como lo describía el lote de lo que falta
        /// (0.0.96: sin crear el lote). Las entradas de una receta ya van ordenadas y sin repetir, como las deja el lote.
        /// </summary>
        private static TextComposer AddShortfall(TextComposer into, Stockpile stock, ItemBundle inputs, ItemCatalog items)
        {
            int written = 0;
            for (int i = 0; i < inputs.Count; i++)
            {
                double gap = inputs[i].Amount - stock.Get(inputs[i].Item);
                if (!(gap > 1e-9)) continue;
                if (written++ > 0) into.Add(", ");
                ItemBundle.AddDescribeSingle(into, items, inputs[i].Item, gap);
            }

            return written == 0 ? into.Add("NADA") : into;
        }

        /// <summary>Etiqueta corta de utillaje: el artículo principal que produce ("9MM", "FULMINANTES", "CAJAS 5.56").</summary>
        internal static string ShortLabel(RecipeDefinition r, ItemCatalog items)
        {
            if (r.ShortLabel != null) return r.ShortLabel;
            ItemDefinition def = items[r.Outputs[0].Item];
            string name = def.Name;
            return name.StartsWith("CARTUCHOS ", StringComparison.Ordinal) ? name.Substring(10) : name;
        }

        /// <summary>El mismo texto que <see cref="ShortLabel"/>, sin recortar el nombre en una cadena nueva (0.0.96).</summary>
        private static TextComposer AddShortLabel(TextComposer into, RecipeDefinition r, ItemCatalog items)
        {
            if (r.ShortLabel != null) return into.Add(r.ShortLabel);
            string name = items[r.Outputs[0].Item].Name;
            return name.StartsWith("CARTUCHOS ", StringComparison.Ordinal) ? into.Add(name.AsSpan(10)) : into.Add(name);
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

        /// <summary>El mismo texto que <see cref="Format"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddFormat(TextComposer into, double value)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            return value < 1e6 ? into.Add(value, "0") : NumberFormatter.AddFormat(into, value);
        }
    }
}
