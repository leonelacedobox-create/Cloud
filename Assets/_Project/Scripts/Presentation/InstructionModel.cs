using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;
using Retaguardia.Core.Trends;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.SaveSystem.Instruction;

namespace Retaguardia.Presentation
{
    /// <summary>Un objetivo del paso en curso, tal como lo muestra el panel.</summary>
    public sealed class InstructionGoalRow
    {
        public InstructionGoal Goal { get; internal set; }

        public string Label { get; internal set; } = string.Empty;

        /// <summary>34/60 KG · CONCEDIDA · HECHO · PENDIENTE.</summary>
        public string Progress { get; internal set; } = string.Empty;

        /// <summary>Avance de 0 a 1 (los objetivos de sí o no saltan de 0 a 1).</summary>
        public double Fraction { get; internal set; }

        /// <summary>Cumplido; un objetivo cumplido no se pierde aunque su cifra baje después.</summary>
        public bool Met { get; internal set; }

        /// <summary>Indicador: lectura al empezar el paso (para los objetivos de subida).</summary>
        internal double Baseline;

        /// <summary>Última cifra mostrada: el texto solo se rehace cuando cambia.</summary>
        internal double Shown = double.NaN;

        /// <summary>Lectura resuelta del indicador (una vez por paso: las familias no se resuelven en cada evaluación).</summary>
        internal Func<double> Read;
    }

    /// <summary>
    /// Instrucción inicial (0.0.76, C# puro): sigue el paso en curso de instruction.json, comprueba sus objetivos sobre el
    /// estado real (indicadores del registro, autorizaciones y hechos de consola que anota el puesto de mando), anota en el
    /// registro cada paso cumplido u omitido y pasa al siguiente. Solo lee la partida: nunca cursa órdenes.
    /// </summary>
    public sealed class InstructionModel
    {
        public const string Title = "INSTRUCCIÓN INICIAL";

        private readonly List<InstructionGoalRow> _rows = new List<InstructionGoalRow>();
        private readonly List<GlossaryEntry> _terms = new List<GlossaryEntry>();
        private SimSpeed _lastSpeed = (SimSpeed)(-1);
        private int _seenRecord = -1;
        private bool _baselinePending;

        /// <summary>Hasta que el mando lo mueva, el panel se muestra solo si queda instrucción y el ajuste está encendido.</summary>
        private bool _autoShow = true;

        public InstructionCatalog Catalog { get; private set; } = InstructionCatalog.Empty;

        /// <summary>Avance. Lo fija el anfitrión con el archivo cargado; sin él, uno en memoria.</summary>
        public InstructionRecord Record { get; private set; } = new InstructionRecord();

        public GaugeRegistry Gauges { get; private set; }

        public IUnlockQuery Unlocks { get; private set; }

        public GlossaryCatalog Glossary { get; private set; } = GlossaryCatalog.Empty;

        /// <summary>El ajuste INSTRUCCIÓN INICIAL está encendido.</summary>
        public bool Enabled { get; private set; } = true;

        /// <summary>El panel está a la vista.</summary>
        public bool Shown { get; private set; } = true;

        /// <summary>Hay instrucción que mostrar y el panel está a la vista.</summary>
        public bool Visible => Shown && !Catalog.IsEmpty;

        /// <summary>Paso en curso (null si no queda ninguno o la instrucción está terminada).</summary>
        public InstructionDefinition Current { get; private set; }

        /// <summary>Segundo de campaña en que empezó el paso en curso.</summary>
        public long CurrentSince { get; private set; }

        public IReadOnlyList<InstructionGoalRow> Goals => _rows;

        /// <summary>Términos del glosario que enseña el paso en curso.</summary>
        public IReadOnlyList<GlossaryEntry> Terms => _terms;

        /// <summary>Pestaña donde se cumple el paso (para recuadrarla); null si es la radio o la barra superior.</summary>
        public CommandTab? TabTarget { get; private set; }

        /// <summary>EN LA PESTAÑA INDUSTRIA [F2].</summary>
        public string TabLine { get; private set; } = string.Empty;

        /// <summary>PASO 3 DE 13 · 2 CUMPLIDOS.</summary>
        public string Header { get; private set; } = string.Empty;

        /// <summary>Último paso anotado: PASO 2 CUMPLIDO: CADENCIA DE LA CAMPAÑA · D+0 06:14.</summary>
        public string LastLine { get; private set; } = string.Empty;

        /// <summary>Con la instrucción cumplida o terminada: su resumen.</summary>
        public string Summary { get; private set; } = string.Empty;

        /// <summary>Todos los pasos anotados.</summary>
        public bool Finished { get; private set; }

        /// <summary>El mando la dio por terminada.</summary>
        public bool Closed => Record.Closed;

        /// <summary>TERMINAR INSTRUCCIÓN pide confirmación.</summary>
        public bool ConfirmingClose { get; private set; }

        public int DoneCount => Record.Count(InstructionStepState.Done);

        public int SkippedCount => Record.Count(InstructionStepState.Skipped);

        /// <summary>Avance de toda la instrucción, de 0 a 1.</summary>
        public double Fraction => Catalog.Count == 0 ? 0 : (double)(DoneCount + SkippedCount) / Catalog.Count;

        /// <summary>Último segundo de campaña observado.</summary>
        public long Now { get; private set; }

        /// <summary>Sube con cada cambio visible.</summary>
        public int Revision { get; private set; }

        /// <summary>Pasos cumplidos desde que se enlazó el modelo (para el puesto y las pruebas).</summary>
        public int Completions { get; private set; }

        /// <summary>Evaluaciones hechas.</summary>
        public long Evaluations { get; private set; }

        /// <summary>Enlaza el avance archivado (lo carga el anfitrión de <see cref="InstructionService"/>).</summary>
        public void UseRecord(InstructionRecord record)
        {
            if (record == null || ReferenceEquals(record, Record)) return;
            Record = record;
            _seenRecord = -1;
            Sync();
        }

        /// <summary>Enlaza con los servicios de la partida y evalúa el paso en curso.</summary>
        public void Refresh(GameManager game)
        {
            if (game == null) return;
            InstructionCatalog catalog = game.Context.Services.TryGet(out GameCatalog gc) && gc.HasInitialInstruction ? gc.InitialInstruction : InstructionCatalog.Empty;
            GlossaryCatalog glossary = gc != null && gc.HasGlossary ? gc.Glossary : GlossaryCatalog.Empty;
            game.Context.Services.TryGet(out IUnlockQuery unlocks);
            Bind(catalog, game.Context.Gauges, unlocks, glossary);
            Observe(game.Speed);
            Update(game.CurrentTime.TotalSeconds);
        }

        public void Bind(InstructionCatalog catalog, GaugeRegistry gauges, IUnlockQuery unlocks, GlossaryCatalog glossary)
        {
            catalog = catalog ?? InstructionCatalog.Empty;
            glossary = glossary ?? GlossaryCatalog.Empty;
            bool changed = !ReferenceEquals(catalog, Catalog) || !ReferenceEquals(gauges, Gauges) || !ReferenceEquals(unlocks, Unlocks)
                           || !ReferenceEquals(glossary, Glossary);
            if (!changed) return;
            bool sameCatalog = ReferenceEquals(catalog, Catalog);
            Catalog = catalog;
            Gauges = gauges;
            Unlocks = unlocks;
            Glossary = glossary;
            if (sameCatalog && Current != null)
            {
                // Otra partida con el mismo paso: las subidas cuentan desde ahora.
                _baselinePending = true;
                BuildTerms();
                Revision++;
            }
            else
            {
                _seenRecord = -1;
                Sync();
            }
        }

        /// <summary>El ajuste INSTRUCCIÓN INICIAL. Encenderlo vuelve a mostrar el panel si queda instrucción.</summary>
        public void SetEnabled(bool on)
        {
            if (Enabled == on) return;
            _autoShow = false;
            Enabled = on;
            Shown = on && !Finished && !Record.Closed;
            ConfirmingClose = false;
            Revision++;
        }

        /// <summary>Tecla de la instrucción: muestra u oculta el panel (también terminada, para repetirla).</summary>
        public void Toggle()
        {
            _autoShow = false;
            Shown = !Shown;
            ConfirmingClose = false;
            Revision++;
        }

        public void Hide()
        {
            _autoShow = false;
            if (!Shown) return;
            Shown = false;
            ConfirmingClose = false;
            Revision++;
        }

        public void Show()
        {
            _autoShow = false;
            if (Shown) return;
            Shown = true;
            Revision++;
        }

        /// <summary>Segundo de campaña; cambia la cadencia observada si el anfitrión no llama a <see cref="Refresh"/>.</summary>
        public void Observe(SimSpeed speed)
        {
            if (speed == _lastSpeed) return;
            bool first = (int)_lastSpeed < 0;
            _lastSpeed = speed;
            if (first) return;
            if (speed == SimSpeed.Paused) Note(InstructionFact.Pause);
            else Note(InstructionFact.Cadence, speed.ToString().ToUpperInvariant());
        }

        /// <summary>
        /// Un hecho de consola: lo anota el puesto de mando al elegir un parte, abrir una pestaña, guardar... Solo cuenta
        /// para el paso en curso y desde que empezó. Devuelve si cumplió algún objetivo.
        /// </summary>
        public bool Note(InstructionFact fact, string argument = null)
        {
            if (Current == null || Record.Closed) return false;
            bool any = false;
            for (int i = 0; i < _rows.Count; i++)
            {
                InstructionGoalRow row = _rows[i];
                InstructionGoal g = row.Goal;
                if (row.Met || g.Kind != InstructionGoalKind.Console || g.Fact != fact) continue;
                if (!Matches(g.Argument, argument)) continue;
                SetMet(row, true);
                any = true;
            }

            if (any)
            {
                Revision++;
                Advance();
            }

            return any;
        }

        /// <summary>Evalúa el paso en curso en el segundo de campaña dado y anota los que se cumplen.</summary>
        public void Update(long campaignSeconds)
        {
            Now = campaignSeconds;
            if (_seenRecord != Record.Revision) Sync();
            if (Current == null) return;
            if (_baselinePending && Gauges != null) TakeBaselines();
            Evaluate();
            Advance();
        }

        /// <summary>OMITIR PASO: anota el paso en curso como omitido y pasa al siguiente.</summary>
        public bool Skip()
        {
            if (Current == null) return false;
            InstructionDefinition step = Current;
            Record.Mark(step.Id, InstructionStepState.Skipped, Now);
            LastLine = "PASO " + (step.Index + 1) + " OMITIDO: " + step.Name + " · " + new CampaignTime(Now);
            ConfirmingClose = false;
            Sync();
            return true;
        }

        /// <summary>TERMINAR INSTRUCCIÓN: la primera vez pide confirmación; la segunda la termina y oculta el panel.</summary>
        public bool RequestClose()
        {
            if (Record.Closed || Finished) return false;
            if (!ConfirmingClose)
            {
                ConfirmingClose = true;
                Revision++;
                return false;
            }

            ConfirmingClose = false;
            Record.Close();
            LastLine = "INSTRUCCIÓN TERMINADA POR EL MANDO EN EL PASO " + (Current != null ? (Current.Index + 1).ToString(CultureInfo.InvariantCulture) : "—") + ".";
            Shown = false;
            Sync();
            return true;
        }

        public void CancelClose()
        {
            if (!ConfirmingClose) return;
            ConfirmingClose = false;
            Revision++;
        }

        /// <summary>REPETIR INSTRUCCIÓN: borra el avance y empieza por el primer paso.</summary>
        public void Restart()
        {
            Record.Reset();
            LastLine = string.Empty;
            ConfirmingClose = false;
            Shown = true;
            Sync();
        }

        /// <summary>Clave de pestaña (industry) a pestaña; null si no hay o no es de la consola.</summary>
        public static CommandTab? TabOf(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            foreach (CommandTab tab in (CommandTab[])Enum.GetValues(typeof(CommandTab)))
            {
                if (HelpModel.TabKey(tab) == key) return tab;
            }

            return null;
        }

        /// <summary>Cifra de un objetivo de indicador: el valor (o la subida) sobre la meta, con su unidad.</summary>
        public static string FormatGauge(InstructionGoal goal, double value)
        {
            string unit = goal.Unit.Length > 0 ? " " + goal.Unit : string.Empty;
            string target = goal.Target.ToString("F" + goal.Decimals, CultureInfo.InvariantCulture);
            if (double.IsNaN(value) || double.IsInfinity(value)) return TrendFormat.NoData + "/" + target + unit;
            return value.ToString("F" + goal.Decimals, CultureInfo.InvariantCulture) + "/" + target + unit;
        }

        /// <summary>El argumento del hecho es una de las alternativas del objetivo ("X2|X4"); sin alternativas vale cualquiera.</summary>
        public static bool Matches(string goalArgument, string argument)
        {
            if (string.IsNullOrEmpty(goalArgument)) return true;
            if (string.IsNullOrEmpty(argument)) return false;
            int start = 0;
            while (true)
            {
                int bar = goalArgument.IndexOf('|', start);
                int end = bar < 0 ? goalArgument.Length : bar;
                int length = end - start;
                if (length == argument.Length && string.CompareOrdinal(goalArgument, start, argument, 0, length) == 0) return true;
                if (bar < 0) return false;
                start = bar + 1;
            }
        }

        /// <summary>Busca el primer paso pendiente y lo pone en curso (con sus objetivos a cero).</summary>
        private void Sync()
        {
            _seenRecord = Record.Revision;
            InstructionDefinition next = null;
            if (!Record.Closed)
            {
                for (int i = 0; i < Catalog.Count; i++)
                {
                    if (Record.StateOf(Catalog.Steps[i].Id) == InstructionStepState.Pending)
                    {
                        next = Catalog.Steps[i];
                        break;
                    }
                }
            }

            Finished = !Catalog.IsEmpty && next == null && !Record.Closed;
            if (_autoShow && !Catalog.IsEmpty)
            {
                Shown = Enabled && next != null;
                _autoShow = false;
            }

            if (!ReferenceEquals(next, Current)) Activate(next);
            UpdateHeader();
            Revision++;
        }

        private void Activate(InstructionDefinition step)
        {
            Current = step;
            CurrentSince = Now;
            _rows.Clear();
            TabTarget = null;
            TabLine = string.Empty;
            if (step != null)
            {
                foreach (InstructionGoal g in step.Goals)
                {
                    _rows.Add(new InstructionGoalRow { Goal = g, Label = g.Label, Progress = "PENDIENTE" });
                }

                TabTarget = TabOf(step.Tab);
                TabLine = TabTarget.HasValue
                    ? "EN LA PESTAÑA " + HelpModel.TabLabel(TabTarget.Value) + " [" + HotkeyOf(TabTarget.Value) + "]"
                    : "EN LA CONSOLA DE RADIO Y LA BARRA SUPERIOR";
                _baselinePending = true;
                if (Gauges != null) TakeBaselines();
            }

            BuildTerms();
        }

        private static string HotkeyOf(CommandTab tab)
        {
            IReadOnlyList<TabInfo> tabs = HelpModel.TabSource.Tabs;
            for (int i = 0; i < tabs.Count; i++)
            {
                if (tabs[i].Tab == tab) return tabs[i].Hotkey;
            }

            return string.Empty;
        }

        private void BuildTerms()
        {
            _terms.Clear();
            if (Current == null || Glossary.IsEmpty) return;
            foreach (string id in Current.Terms)
            {
                GlossaryEntry e = Glossary.Get(id);
                if (e != null) _terms.Add(e);
            }
        }

        private void TakeBaselines()
        {
            _baselinePending = false;
            for (int i = 0; i < _rows.Count; i++)
            {
                InstructionGoalRow row = _rows[i];
                if (row.Goal.Kind != InstructionGoalKind.Gauge) continue;
                row.Read = Gauges.TryResolve(row.Goal.Gauge, out Func<double> read) ? read : null;
                double v = row.Read != null ? row.Read() : double.NaN;
                row.Baseline = double.IsNaN(v) ? 0 : v;
                row.Shown = double.NaN;
            }
        }

        private void Evaluate()
        {
            Evaluations++;
            bool changed = false;
            for (int i = 0; i < _rows.Count; i++)
            {
                InstructionGoalRow row = _rows[i];
                InstructionGoal g = row.Goal;
                switch (g.Kind)
                {
                    case InstructionGoalKind.Gauge:
                        if (Gauges == null || _baselinePending) break;
                        double raw = row.Read != null ? row.Read() : double.NaN;
                        double v = g.Mode == InstructionGoalMode.Rise ? Math.Max(0, raw - row.Baseline) : raw;
                        double shown = row.Met && !double.IsNaN(v) ? Math.Max(v, g.Target) : v;
                        double rounded = double.IsNaN(shown) ? double.NaN : Math.Round(shown, g.Decimals);
                        if (!(rounded == row.Shown) && !(double.IsNaN(rounded) && double.IsNaN(row.Shown)))
                        {
                            row.Shown = rounded;
                            row.Progress = FormatGauge(g, rounded);
                            row.Fraction = double.IsNaN(rounded) ? 0 : Math.Max(0, Math.Min(1, rounded / g.Target));
                            changed = true;
                        }

                        if (!row.Met && !double.IsNaN(v) && v >= g.Target - 1e-9)
                        {
                            row.Met = true;
                            row.Fraction = 1;
                            changed = true;
                        }

                        break;
                    case InstructionGoalKind.Unlock:
                        if (!row.Met && Unlocks != null && Unlocks.IsUnlocked(g.Unlock))
                        {
                            SetMet(row, true);
                            changed = true;
                        }

                        break;
                }
            }

            if (changed) Revision++;
        }

        private static void SetMet(InstructionGoalRow row, bool met)
        {
            row.Met = met;
            row.Fraction = met ? 1 : 0;
            if (row.Goal.Kind == InstructionGoalKind.Unlock) row.Progress = met ? "CONCEDIDA" : "PENDIENTE";
            else if (row.Goal.Kind == InstructionGoalKind.Console) row.Progress = met ? "HECHO" : "PENDIENTE";
        }

        /// <summary>Anota los pasos cumplidos y pasa al siguiente (en cascada, si el siguiente ya estaba cumplido).</summary>
        private void Advance()
        {
            for (int guard = 0; Current != null && guard <= Catalog.Count; guard++)
            {
                for (int i = 0; i < _rows.Count; i++)
                {
                    if (!_rows[i].Met) return;
                }

                InstructionDefinition step = Current;
                Record.Mark(step.Id, InstructionStepState.Done, Now);
                Completions++;
                LastLine = "PASO " + (step.Index + 1) + " CUMPLIDO: " + step.Name + " · " + new CampaignTime(Now);
                Sync();
                if (Current != null && Gauges != null)
                {
                    Evaluate();
                }
            }
        }

        private void UpdateHeader()
        {
            int done = DoneCount;
            int skipped = SkippedCount;
            string tally = done + (done == 1 ? " CUMPLIDO" : " CUMPLIDOS") + (skipped > 0 ? " · " + skipped + (skipped == 1 ? " OMITIDO" : " OMITIDOS") : string.Empty);
            if (Current != null)
            {
                Header = "PASO " + (Current.Index + 1) + " DE " + Catalog.Count + " · " + tally;
                Summary = string.Empty;
            }
            else if (Record.Closed)
            {
                Header = "INSTRUCCIÓN TERMINADA · " + tally;
                Summary = "INSTRUCCIÓN INICIAL TERMINADA POR EL MANDO: " + tally + " DE " + Catalog.Count + " PASOS. REPETIR INSTRUCCIÓN LA EMPIEZA DE NUEVO.";
            }
            else if (Finished)
            {
                Header = "INSTRUCCIÓN CUMPLIDA · " + tally;
                Summary = "INSTRUCCIÓN INICIAL CUMPLIDA: " + Catalog.Count + " PASOS, " + tally + ". LA AYUDA Y EL GLOSARIO SIGUEN A DISPOSICIÓN DEL MANDO.";
            }
            else
            {
                Header = string.Empty;
                Summary = string.Empty;
            }
        }
    }
}
