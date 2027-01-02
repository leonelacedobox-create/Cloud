using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Diagnostics;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Manual;
using Retaguardia.Industry.Planning;
using Retaguardia.Industry.Recycling;
using Retaguardia.Industry.Telemetry;
using Retaguardia.Logistics.Dock;

namespace Retaguardia.Presentation
{
    /// <summary>Semáforo del plano de fábrica.</summary>
    public enum FlowState
    {
        /// <summary>En espera, parada por orden o sin flujo: gris.</summary>
        Idle = 0,

        /// <summary>En servicio: verde.</summary>
        Normal = 1,

        /// <summary>Con aviso o limitante: ámbar.</summary>
        Warning = 2,

        /// <summary>Detenida o material que la detiene: rojo.</summary>
        Critical = 3,
    }

    public enum FlowNodeKind
    {
        Line = 0,
        Manual = 1,
        Dock = 2,
        Remittance = 3,
    }

    /// <summary>Unidad de producción del plano: línea, puesto manual en uso, muelle o remesas del frente.</summary>
    public sealed class FlowNode
    {
        internal readonly List<ItemId> Inputs = new List<ItemId>();
        internal readonly List<ItemId> Outputs = new List<ItemId>();
        internal ItemId Primary;
        internal int Slot = -1;
        internal RecipeDefinition Recipe;
        internal bool Starved;
        internal bool Blocked;
        internal string BlockText;
        internal string BaseStatus;
        internal LineStatus TextStatus = (LineStatus)(-1);
        internal int TextMachines = -1;
        internal int TextActive = -1;
        internal double TextNominal = -1;
        internal int TextLoad = -2;
        internal int TextWear = -1;
        internal int TextMissing = -1;
        internal double SortKey; // baricentro al disponer su columna (0.0.92)

        /// <summary>Clave de la línea, id de la receta del puesto, "dock" o "remesas".</summary>
        public string Id { get; internal set; }

        public FlowNodeKind Kind { get; internal set; }

        /// <summary>"PRS-1", "MAN", "MUE", "FRENTE".</summary>
        public string Code { get; internal set; }

        /// <summary>Lo que produce: "9MM", "CAJAS 7.62", "PALÉS", "VAINAS SERVIDAS".</summary>
        public string Title { get; internal set; }

        /// <summary>"EN MARCHA", "SIN MATERIAL · LAT", "A PLENA CARGA · LIMITANTE".</summary>
        public string StatusText { get; internal set; } = string.Empty;

        /// <summary>"3/6 MÁQ. · 1.2K/H · CARGA 87%".</summary>
        public string MetricText { get; internal set; } = string.Empty;

        public FlowState State { get; internal set; }

        /// <summary>Carga de la última hora (líneas) o avance (puestos, muelle) para la barra.</summary>
        public double Load { get; internal set; }

        /// <summary>A plena carga con consumidores sin material: el cuello de botella del flujo.</summary>
        public bool Limiting { get; internal set; }

        /// <summary>Dentro de la cadena elegida (o sin filtro).</summary>
        public bool Highlighted { get; internal set; } = true;

        /// <summary>El diagnóstico (0.0.24) la señala como causa raíz por capacidad de otras líneas.</summary>
        public bool Bottleneck { get; internal set; }

        public bool Selected { get; internal set; }

        public int Column { get; internal set; }

        public int Row { get; internal set; }
    }

    /// <summary>Flujo de un material de un productor a un consumidor del plano.</summary>
    public sealed class FlowEdge
    {
        internal ItemId Item;

        public int From { get; internal set; }

        public int To { get; internal set; }

        public string ItemKey { get; internal set; }

        public string Abbreviation { get; internal set; }

        public FlowState State { get; internal set; }

        public bool Highlighted { get; internal set; } = true;

        /// <summary>Retorno hacia un escalón anterior o igual (reciclado, chatarra).</summary>
        public bool Backward { get; internal set; }

        /// <summary>Posición de salida entre las aristas que salen del productor (0..FromSlots−1).</summary>
        public int FromSlot { get; internal set; }

        public int FromSlots { get; internal set; }

        public int ToSlot { get; internal set; }

        public int ToSlots { get; internal set; }
    }

    /// <summary>Fila del balance de materiales del plano.</summary>
    public sealed class FlowMaterialRow
    {
        internal ItemId Item;
        internal int Starving;
        internal int Blocking;
        internal int Stamp;
        internal int TextReason = -1;
        internal double TextStock = double.NaN;
        internal double TextIn;
        internal double TextOut;
        internal double TextRoom;

        public string ItemKey { get; internal set; }

        public string Abbreviation { get; internal set; }

        public string Name { get; internal set; }

        /// <summary>"340 / 500".</summary>
        public string StockText { get; internal set; }

        /// <summary>"+120/H".</summary>
        public string InText { get; internal set; }

        /// <summary>"−95/H".</summary>
        public string OutText { get; internal set; }

        /// <summary>"COBERTURA 2.4 H", "BALANCE POSITIVO", "SIN CONSUMO".</summary>
        public string CoverageText { get; internal set; }

        /// <summary>"FALTA EN 2 PUESTOS", "SIN HUECO EN POLVORÍN", "COBERTURA BAJA", vacío.</summary>
        public string ReasonText { get; internal set; }

        public FlowState State { get; internal set; }

        public bool Highlighted { get; internal set; } = true;

        public double InPerHour { get; internal set; }

        public double OutPerHour { get; internal set; }

        public double Stock { get; internal set; }

        /// <summary>El diagnóstico (0.0.24) lo da como recurso que frena líneas.</summary>
        public bool Brake { get; internal set; }

        /// <summary>"CUELLO DE BOTELLA PRINCIPAL · FRENA 3 LÍNEAS · 1.4 LÍNEAS EQ."; vacío si no frena.</summary>
        public string BrakeText { get; internal set; } = string.Empty;

    }

    /// <summary>Renglón de la ficha de inspección con su semáforo.</summary>
    public sealed class FlowInspectRow
    {
        public string Text { get; internal set; }

        public FlowState State { get; internal set; }
    }

    /// <summary>Filtro de cadena: la caja final cuya cadena aguas arriba se resalta.</summary>
    public sealed class FlowChainOption
    {
        /// <summary>null: todas las cadenas.</summary>
        public string ItemKey { get; internal set; }

        public string Label { get; internal set; }

        public bool Selected { get; internal set; }
    }

    /// <summary>
    /// PLANO DE FÁBRICA (0.0.20): grafo de las unidades de producción de Base Central por
    /// escalón de la cadena, con el material que pasa de unas a otras. Cada nodo y cada flujo
    /// lleva semáforo: verde en servicio, ámbar con aviso o limitante, rojo detenido o material
    /// que detiene, gris en espera. La carga de la última hora sale de la telemetría; el nodo
    /// a plena carga cuyos consumidores pasan sin material se marca LIMITANTE. Incluye balance
    /// de materiales (entra/sale por hora, cobertura), filtro por cadena y ficha de inspección.
    /// </summary>
    public sealed class FactoryFlowModel
    {
        public const string RemittanceId = "remesas";
        public const string DockId = "dock";

        /// <summary>Carga mínima de la última hora para considerar una línea a plena carga.</summary>
        public const double FullLoad = 0.95;

        /// <summary>Minutos mínimos de telemetría para juzgar la carga.</summary>
        public const int MinSamples = 30;

        /// <summary>Fracción de la última hora sin material que convierte a un consumidor en víctima del limitante.</summary>
        public const double StarvedShare = 0.25;

        /// <summary>Cobertura (h) por debajo de la cual un material en descenso pasa a ámbar.</summary>
        public const double LowCoverageHours = 2;

        /// <summary>Hueco restante (fracción del techo) por debajo del cual un material que entra pasa a ámbar.</summary>
        public const double NearFull = 0.05;

        public const string LegendText = "VERDE EN SERVICIO · ÁMBAR AVISO O LIMITANTE · ROJO DETENIDO · GRIS EN ESPERA";

        private static readonly string[] ChainBoxes = { ItemKeys.Box9, ItemKeys.Box556, ItemKeys.Box762, ItemKeys.Box127, ItemKeys.BoxAT, ItemKeys.BoxMortar };

        private readonly List<FlowNode> _nodes = new List<FlowNode>();
        private readonly List<FlowNode> _pool = new List<FlowNode>();
        private readonly List<FlowEdge> _edges = new List<FlowEdge>();
        private readonly List<FlowMaterialRow> _materials = new List<FlowMaterialRow>();
        private readonly List<FlowInspectRow> _inspect = new List<FlowInspectRow>();
        private readonly List<FlowInspectRow> _inspectRows = new List<FlowInspectRow>();
        private readonly List<FlowChainOption> _chains = new List<FlowChainOption>();
        private readonly List<string> _columnTitles = new List<string>();
        private readonly List<string> _tierTitles = new List<string>();
        private readonly List<object> _signature = new List<object>();
        private readonly List<object> _scratchSignature = new List<object>();
        private readonly Dictionary<int, FlowMaterialRow> _materialOf = new Dictionary<int, FlowMaterialRow>();
        private readonly Dictionary<int, FlowMaterialRow> _rowOf = new Dictionary<int, FlowMaterialRow>();
        private int _rowStamp;
        private readonly HashSet<int> _chainItems = new HashSet<int>();

        // 0.0.92: la disposición reutiliza sus listas, sus aristas y sus comparaciones; redisponer el plano no asigna.
        private readonly List<int> _tiers = new List<int>();
        private readonly List<FlowNode> _column = new List<FlowNode>();
        private readonly List<FlowEdge> _edgePool = new List<FlowEdge>();
        private readonly List<FlowEdge> _mine = new List<FlowEdge>();
        private Comparison<FlowNode> _byBarycenter;
        private Comparison<FlowEdge> _bySlot;
        private bool _slotsOutgoing;
        private string _chain;
        // 0.0.92: el último coste de ampliación compuesto, para conservar su cadena entre un nodo y otro.
        private string _expandText;

        // El coste de la máquina siguiente de la línea en la ficha, con su firma (definición y máquinas): sin rehacerlo en cada refresco.
        private readonly TextKey _costKey = new TextKey();
        private ItemBundle _cost;

        // 0.0.92: los textos de nodos y materiales se componen aquí y solo se crea la cadena cuando dice otra cosa.
        private readonly TextComposer _text = new TextComposer();
        private readonly bool _summaryOnly;

        /// <summary>El plano entero: textos de cada nodo y material, diagnóstico, cadenas y ficha.</summary>
        public FactoryFlowModel()
            : this(false)
        {
        }

        /// <summary>
        /// Con <paramref name="summaryOnly"/>, solo lo que lee el cuadro de mando (0.0.92): los estados de nodos, materiales y
        /// flujos, los limitantes y el resumen, sin los textos de cada nodo y material, el diagnóstico, las cadenas ni la ficha.
        /// El cuadro de mando componía el plano entero para leer su línea corta.
        /// </summary>
        public FactoryFlowModel(bool summaryOnly)
        {
            _summaryOnly = summaryOnly;
        }

        // 0.0.92: cuentas pequeñas de la firma ya encajonadas, para no encajonar una nueva en cada refresco.
        private static readonly object[] BoxedCounts = BoxCounts(64);

        public bool Visible { get; private set; }

        /// <summary>La vista muestra el plano: solo entonces se refresca desde el puesto de mando.</summary>
        public bool Shown { get; set; }

        /// <summary>Cambia cuando cambian los nodos o las aristas (no sus estados).</summary>
        public int Revision { get; private set; }

        /// <summary>"PLANO: 17 NODOS · 11 EN SERVICIO · 2 CON AVISO · 3 DETENIDOS · 1 EN ESPERA · LIMITANTE PRS-1 (9MM)".</summary>
        public string SummaryText { get; private set; } = string.Empty;

        /// <summary>"PLANO: 11 EN SERVICIO · 3 DETENIDOS · LIMITANTE PRS-1" para el panel de producción.</summary>
        public string ShortText { get; private set; } = string.Empty;

        public int Running { get; private set; }

        public int Warnings { get; private set; }

        public int Stopped { get; private set; }

        public int Waiting { get; private set; }

        public int ColumnCount { get; private set; }

        public int RowCount { get; private set; }

        public IReadOnlyList<string> ColumnTitles => _columnTitles;

        public IReadOnlyList<FlowNode> Nodes => _nodes;

        public IReadOnlyList<FlowEdge> Edges => _edges;

        public IReadOnlyList<FlowMaterialRow> Materials => _materials;

        public IReadOnlyList<FlowChainOption> Chains => _chains;

        public string ChainKey => _chain;

        public string SelectedId { get; private set; }

        /// <summary>"PRS-1 · PRENSA AUTOMÁTICA · CARTUCHOS 9MM" o la indicación de seleccionar.</summary>
        public string InspectTitle { get; private set; } = string.Empty;

        public IReadOnlyList<FlowInspectRow> Inspect => _inspect;

        /// <summary>El nodo seleccionado es una línea: la ficha ofrece sus órdenes.</summary>
        public bool InspectIsLine { get; private set; }

        public string ToggleText { get; private set; } = string.Empty;

        public bool CanExpand { get; private set; }

        public string ExpandText { get; private set; } = string.Empty;

        public bool CanMaintain { get; private set; }

        /// <summary>Nodos limitantes en orden del plano.</summary>
        public int LimitingCount { get; private set; }

        /// <summary>Selecciona un nodo para la ficha (null la vacía). Se conserva entre refrescos.</summary>
        public void Select(string nodeId)
        {
            SelectedId = string.IsNullOrEmpty(nodeId) || nodeId == SelectedId ? null : nodeId;
        }

        /// <summary>Resalta la cadena aguas arriba de una caja (null: todas).</summary>
        public void SelectChain(string itemKey)
        {
            _chain = string.IsNullOrEmpty(itemKey) ? null : itemKey;
        }

        public FlowNode Find(string id)
        {
            for (int i = 0; i < _nodes.Count; i++)
            {
                if (_nodes[i].Id == id) return _nodes[i];
            }

            return null;
        }

        public void Refresh(GameManager game)
        {
            EconomyState economy;
            ProductionPlanning planning;
            if (game == null || !game.Context.Services.TryGet(out economy) || !game.Context.Services.TryGet(out planning))
            {
                Clear();
                return;
            }

            LineState lines;
            ManualProductionState manual;
            ProductionTelemetry telemetry;
            DockState dock;
            RecyclingState recycling;
            IUnlockQuery unlocks;
            game.Context.Services.TryGet(out lines);
            game.Context.Services.TryGet(out manual);
            game.Context.Services.TryGet(out telemetry);
            game.Context.Services.TryGet(out dock);
            game.Context.Services.TryGet(out recycling);
            game.Context.Services.TryGet(out unlocks);
            RecipeGraph graph = planning.Graph;
            ItemCatalog items = economy.Catalog;
            Stockpile stock = economy.Base;
            long now = game.Context.Clock.CurrentTick;
            long hourTicks = 60L * game.Config.TicksPerSecond;

            // 1. Nodos en orden estable: remesas, líneas, puestos en uso, muelle.
            int count = 0;
            _scratchSignature.Clear();
            if (recycling != null && recycling.SpentCount > 0 && unlocks != null && unlocks.IsUnlocked(RecyclingState.Unlock))
            {
                FlowNode n = Take(count++, RemittanceId, FlowNodeKind.Remittance);
                n.Code = "FRENTE";
                n.Title = "REMESAS DE VAINAS";
                n.Recipe = null;
                n.Inputs.Clear();
                n.Outputs.Clear();
                for (int i = 0; i < recycling.SpentCount; i++) AddUnique(n.Outputs, recycling.SpentItem(i));
                n.Primary = recycling.SpentItem(0);
                _scratchSignature.Add(RemittanceId);
            }

            if (lines != null)
            {
                IReadOnlyList<ProductionLine> list = lines.Lines;
                for (int i = 0; i < list.Count; i++)
                {
                    ProductionLine line = list[i];
                    FlowNode n = Take(count++, line.Key, FlowNodeKind.Line);
                    n.Slot = i;
                    n.Code = line.Callsign;
                    SetRecipe(n, line.Recipe, items);
                    _scratchSignature.Add(line.Key);
                    _scratchSignature.Add(line.Recipe);
                }
            }

            if (manual != null)
            {
                IReadOnlyList<ManualStation> stations = manual.Stations;
                for (int i = 0; i < stations.Count; i++)
                {
                    ManualStation st = stations[i];
                    bool recent = st.LastCompletedTick >= 0 && now - st.LastCompletedTick <= hourTicks;
                    if (!st.Unlocked || (st.Pending == 0 && st.Status != StationStatus.Blocked && !recent)) continue;
                    FlowNode n = Take(count++, st.Id, FlowNodeKind.Manual);
                    n.Code = "MAN";
                    SetRecipe(n, st.Recipe, items);
                    _scratchSignature.Add(st.Id);
                }
            }

            if (dock != null && dock.Rules.Count > 0 && DockSystem.IsUnlocked(game.Context))
            {
                FlowNode n = Take(count++, DockId, FlowNodeKind.Dock);
                n.Code = "MUE";
                n.Title = "PALÉS DE CARGA";
                n.Recipe = null;
                n.Inputs.Clear();
                n.Outputs.Clear();
                for (int r = 0; r < dock.Rules.Count; r++)
                {
                    AddUnique(n.Inputs, dock.Rules[r].Box);
                    AddUnique(n.Outputs, dock.Rules[r].Pallet);
                }

                if (dock.HasFrames)
                {
                    for (int i = 0; i < dock.FrameRecipe.Inputs.Count; i++) AddUnique(n.Inputs, dock.FrameRecipe.Inputs[i].Item);
                }

                n.Primary = dock.Rules[0].Pallet;
                _scratchSignature.Add(DockId);
                _scratchSignature.Add(Boxed(dock.Rules.Count));
            }

            if (_nodes.Count > count) _nodes.RemoveRange(count, _nodes.Count - count);
            Visible = count > 0;
            if (!SameSignature())
            {
                _signature.Clear();
                _signature.AddRange(_scratchSignature);
                Layout(graph);
                BuildEdges();
                Revision++;
            }

            // 2. Estado de cada nodo; solo el resumen no compone sus textos (0.0.92).
            TextComposer text = _summaryOnly ? null : _text;
            for (int i = 0; i < _nodes.Count; i++)
            {
                FlowNode n = _nodes[i];
                n.Limiting = false;
                n.Starved = false;
                n.Blocked = false;
                switch (n.Kind)
                {
                    case FlowNodeKind.Line:
                        BindLine(text, n, lines.Lines[n.Slot], telemetry, stock, items);
                        break;
                    case FlowNodeKind.Manual:
                        BindManual(text, n, manual, stock, items);
                        break;
                    case FlowNodeKind.Dock:
                        BindDock(text, n, dock);
                        break;
                    default:
                        BindRemittance(text, n, recycling);
                        break;
                }
            }

            // 3. Materiales, aristas y limitantes.
            BindMaterials(stock, items, telemetry, graph);
            BindEdges();
            MarkLimiting(lines, telemetry);
            if (_summaryOnly)
            {
                BindSummary();
                return;
            }

            MarkDiagnosis(game, lines);
            BindChains(items, graph);
            BindSummary();
            BindInspect(game, lines, manual, dock, recycling, telemetry, stock, items);
        }

        private void Clear()
        {
            Visible = false;
            _nodes.Clear();
            _edges.Clear();
            _materials.Clear();
            _inspect.Clear();
            _signature.Clear();
            SummaryText = string.Empty;
            ShortText = string.Empty;
            Revision++;
        }

        private FlowNode Take(int index, string id, FlowNodeKind kind)
        {
            FlowNode n = null;
            if (index < _nodes.Count && _nodes[index].Id == id && _nodes[index].Kind == kind)
            {
                n = _nodes[index];
            }
            else
            {
                for (int i = 0; i < _pool.Count; i++)
                {
                    if (_pool[i].Id == id && _pool[i].Kind == kind)
                    {
                        n = _pool[i];
                        break;
                    }
                }

                if (n == null)
                {
                    n = new FlowNode { Id = id, Kind = kind };
                    _pool.Add(n);
                }

                if (index < _nodes.Count) _nodes[index] = n;
                else _nodes.Add(n);
            }

            n.Slot = -1;
            return n;
        }

        private static void SetRecipe(FlowNode n, RecipeDefinition recipe, ItemCatalog items)
        {
            if (ReferenceEquals(n.Recipe, recipe) && n.Title != null) return;
            n.Recipe = recipe;
            n.Inputs.Clear();
            n.Outputs.Clear();
            for (int i = 0; i < recipe.Inputs.Count; i++) AddUnique(n.Inputs, recipe.Inputs[i].Item);
            for (int i = 0; i < recipe.Outputs.Count; i++) AddUnique(n.Outputs, recipe.Outputs[i].Item);
            n.Primary = recipe.Outputs[0].Item;
            n.Title = recipe.ShortLabel ?? ShortName(items[n.Primary].Name);
        }

        /// <summary>"CARTUCHOS 9MM" → "9MM".</summary>
        public static string ShortName(string name)
        {
            return name.StartsWith("CARTUCHOS ", StringComparison.Ordinal) ? name.Substring(10) : name;
        }

        private static void AddUnique(List<ItemId> list, ItemId item)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Index == item.Index) return;
            }

            list.Add(item);
        }

        private static bool Has(List<ItemId> list, ItemId item)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Index == item.Index) return true;
            }

            return false;
        }

        private static object[] BoxCounts(int n)
        {
            var boxes = new object[n];
            for (int i = 0; i < n; i++) boxes[i] = i;
            return boxes;
        }

        /// <summary>La cuenta encajonada: la misma caja para las pequeñas (se compara por valor).</summary>
        private static object Boxed(int count) => count >= 0 && count < BoxedCounts.Length ? BoxedCounts[count] : count;

        private bool SameSignature()
        {
            if (_signature.Count != _scratchSignature.Count) return false;
            for (int i = 0; i < _signature.Count; i++)
            {
                if (!Equals(_signature[i], _scratchSignature[i])) return false;
            }

            return true;
        }

        // ---------------------------------------------------------------- disposición

        /// <summary>
        /// Columna = escalón del producto principal (las columnas vacías se compactan). Filas por
        /// baricentro de los productores ya colocados, a igualdad por artículo y clave: estable.
        /// </summary>
        private void Layout(RecipeGraph graph)
        {
            List<int> tiers = _tiers;
            tiers.Clear();
            for (int i = 0; i < _nodes.Count; i++)
            {
                int tier = TierOf(_nodes[i], graph);
                if (!tiers.Contains(tier)) tiers.Add(tier);
            }

            tiers.Sort();
            ColumnCount = tiers.Count;
            _columnTitles.Clear();
            for (int c = 0; c < tiers.Count; c++) _columnTitles.Add(TierTitle(tiers[c]));
            for (int i = 0; i < _nodes.Count; i++)
            {
                _nodes[i].Column = tiers.IndexOf(TierOf(_nodes[i], graph));
                _nodes[i].Row = -1;
            }

            RowCount = 0;
            List<FlowNode> column = _column;
            if (_byBarycenter == null) _byBarycenter = CompareByBarycenter;
            for (int c = 0; c < ColumnCount; c++)
            {
                column.Clear();
                for (int i = 0; i < _nodes.Count; i++)
                {
                    if (_nodes[i].Column == c) column.Add(_nodes[i]);
                }

                // Todos los baricentros antes de ordenar: la columna aún no tiene filas.
                for (int i = 0; i < column.Count; i++) column[i].SortKey = Barycenter(column[i]);
                column.Sort(_byBarycenter);
                for (int r = 0; r < column.Count; r++) column[r].Row = r;
                RowCount = Math.Max(RowCount, column.Count);
            }
        }

        private static int CompareByBarycenter(FlowNode a, FlowNode b)
        {
            int k = a.SortKey.CompareTo(b.SortKey);
            if (k != 0) return k;
            k = a.Primary.Index.CompareTo(b.Primary.Index);
            if (k != 0) return k;
            return string.CompareOrdinal(a.Id, b.Id);
        }

        /// <summary>"ESCALÓN 2": la misma cadena cada vez que el plano se redispone (0.0.92).</summary>
        private string TierTitle(int tier)
        {
            if (tier < 0 || tier > 64) return "ESCALÓN " + tier.ToString(CultureInfo.InvariantCulture);
            while (_tierTitles.Count <= tier) _tierTitles.Add(null);
            return _tierTitles[tier] ?? (_tierTitles[tier] = "ESCALÓN " + tier.ToString(CultureInfo.InvariantCulture));
        }

        private static int TierOf(FlowNode n, RecipeGraph graph)
        {
            if (n.Kind == FlowNodeKind.Remittance) return 0;
            int tier = 0;
            for (int i = 0; i < n.Outputs.Count; i++) tier = Math.Max(tier, graph.TierOf(n.Outputs[i]));
            return n.Kind == FlowNodeKind.Dock ? tier : graph.TierOf(n.Primary);
        }

        /// <summary>Fila media de los productores ya colocados de sus entradas; −1 sin productores.</summary>
        private double Barycenter(FlowNode n)
        {
            double sum = 0;
            int hits = 0;
            for (int i = 0; i < _nodes.Count; i++)
            {
                FlowNode p = _nodes[i];
                if (p == n || p.Row < 0) continue;
                for (int k = 0; k < n.Inputs.Count; k++)
                {
                    if (!Has(p.Outputs, n.Inputs[k])) continue;
                    sum += p.Row;
                    hits++;
                    break;
                }
            }

            return hits > 0 ? sum / hits : -1;
        }

        private void BuildEdges()
        {
            _edges.Clear();
            for (int c = 0; c < _nodes.Count; c++)
            {
                FlowNode consumer = _nodes[c];
                for (int k = 0; k < consumer.Inputs.Count; k++)
                {
                    ItemId item = consumer.Inputs[k];
                    for (int p = 0; p < _nodes.Count; p++)
                    {
                        if (p == c || !Has(_nodes[p].Outputs, item)) continue;
                        FlowEdge e = NextEdge();
                        e.From = p;
                        e.To = c;
                        e.Item = item;
                        e.Backward = _nodes[p].Column >= consumer.Column;
                        _edges.Add(e);
                    }
                }
            }

            // Puertos: salidas ordenadas por fila de destino; entradas por fila de origen.
            for (int n = 0; n < _nodes.Count; n++)
            {
                AssignSlots(n, true);
                AssignSlots(n, false);
            }
        }

        /// <summary>
        /// La arista siguiente (0.0.92): la que ocupaba ese puesto en la disposición anterior, o una nueva si hay más que
        /// nunca. Sus puertos los reescribe <see cref="AssignSlots"/>, y su artículo, su estado y su resalte
        /// <see cref="BindEdges"/> y <see cref="BindChains"/> en el mismo refresco, antes de que nada los lea; la vista
        /// las lee por su índice en cada pintado y no guarda ninguna.
        /// </summary>
        private FlowEdge NextEdge()
        {
            if (_edges.Count < _edgePool.Count) return _edgePool[_edges.Count];
            var e = new FlowEdge();
            _edgePool.Add(e);
            return e;
        }

        private void AssignSlots(int node, bool outgoing)
        {
            List<FlowEdge> mine = _mine;
            mine.Clear();
            for (int i = 0; i < _edges.Count; i++)
            {
                if ((outgoing ? _edges[i].From : _edges[i].To) == node) mine.Add(_edges[i]);
            }

            _slotsOutgoing = outgoing;
            if (_bySlot == null) _bySlot = CompareBySlot;
            mine.Sort(_bySlot);
            for (int i = 0; i < mine.Count; i++)
            {
                if (outgoing)
                {
                    mine[i].FromSlot = i;
                    mine[i].FromSlots = mine.Count;
                }
                else
                {
                    mine[i].ToSlot = i;
                    mine[i].ToSlots = mine.Count;
                }
            }
        }

        /// <summary>Por el nodo del otro extremo (columna y fila) y, entre las del mismo, por artículo.</summary>
        private int CompareBySlot(FlowEdge a, FlowEdge b)
        {
            FlowNode x = _nodes[_slotsOutgoing ? a.To : a.From], y = _nodes[_slotsOutgoing ? b.To : b.From];
            int k = x.Column.CompareTo(y.Column);
            if (k != 0) return k;
            k = x.Row.CompareTo(y.Row);
            return k != 0 ? k : a.Item.Index.CompareTo(b.Item.Index);
        }

        // ---------------------------------------------------------------- estados

        private static void BindLine(TextComposer t, FlowNode n, ProductionLine line, ProductionTelemetry telemetry, Stockpile stock, ItemCatalog items)
        {
            int samples = telemetry != null ? telemetry.LineSamples(n.Slot) : 0;
            double load = telemetry != null ? telemetry.LineLoad(n.Slot) : 0;
            n.Load = load;
            bool worn = line.Definition.HasWear && line.Wear + 1e-9 >= LineDefinition.BreakdownWearStart + 0.3;
            n.Starved = line.Status == LineStatus.Starved;
            n.Blocked = line.Status == LineStatus.OutputBlocked;
            n.BlockText = n.Blocked ? line.Detail : null;
            n.State = StateOf(line.Status, worn);
            if (t == null) return; // Solo el resumen (0.0.92).

            // Textos recompuestos solo si cambia lo que muestran.
            // Math.Round redondea como el "F0" de los porcentajes (al par). El precalentamiento cuenta también con la línea
            // gastada (0.0.92): antes, al acabar de precalentar, seguía en «PRECALENTANDO» hasta que cambiaba otra cifra.
            int loadPct = samples >= 2 ? (int)Math.Round(load * 100) : -1;
            int wearPct = (worn ? (int)Math.Round(line.Wear * 100) : -1) * 2 + (line.WarmingUp ? 1 : 0);
            int missing = n.Starved ? MissingMask(line.Recipe.Inputs, stock) : 0;
            if (line.Status == n.TextStatus && line.Machines == n.TextMachines && line.ActiveMachines == n.TextActive && line.NominalPerHour == n.TextNominal
                && loadPct == n.TextLoad && wearPct == n.TextWear && missing == n.TextMissing)
            {
                n.StatusText = n.BaseStatus;
                return;
            }

            n.TextStatus = line.Status;
            n.TextMachines = line.Machines;
            n.TextActive = line.ActiveMachines;
            n.TextNominal = line.NominalPerHour;
            n.TextLoad = loadPct;
            n.TextWear = wearPct;
            n.TextMissing = missing;
            NumberFormatter.AddFormat(t.Begin().Add(line.Machines).Add('/').Add(line.MaxMachines).Add(" MÁQ. · "), line.NominalPerHour).Add("/H · CARGA ");
            n.MetricText = (loadPct >= 0 ? NumberFormatter.AddPercent(t, load) : t.Add("—")).Text(n.MetricText);
            string text;
            switch (line.Status)
            {
                case LineStatus.Running:
                    text = line.WarmingUp ? "PRECALENTANDO"
                        : worn ? NumberFormatter.AddPercent(t.Begin().Add("EN MARCHA · DESGASTE "), line.Wear).Text(n.BaseStatus)
                        : "EN MARCHA";
                    break;
                case LineStatus.Partial:
                    text = t.Begin().Add("MARCHA PARCIAL · ").Add(line.ActiveMachines).Add('/').Add(line.Machines).Add(" MÁQ.").Text(n.BaseStatus);
                    break;
                case LineStatus.Retooling:
                    text = "CAMBIO DE UTILLAJE";
                    break;
                case LineStatus.Maintenance:
                    text = "MANTENIMIENTO";
                    break;
                case LineStatus.Refit:
                    text = "REFORMA DE PLANTA";
                    break;
                case LineStatus.Starved:
                    text = AddMissingAbbreviations(t.Begin().Add("SIN MATERIAL · "), line.Recipe.Inputs, stock, items).Text(n.BaseStatus);
                    break;
                case LineStatus.OutputBlocked:
                    text = t.Begin().Add("SIN ESPACIO · ").Add(items[n.Primary].Abbreviation).Text(n.BaseStatus);
                    break;
                case LineStatus.NoPower:
                    text = "SIN ENERGÍA";
                    break;
                case LineStatus.Broken:
                    text = "AVERIADA";
                    break;
                case LineStatus.SafetyHold:
                    text = "PARADA DE SEGURIDAD";
                    break;
                case LineStatus.Locked:
                    text = "SIN AUTORIZACIÓN";
                    break;
                case LineStatus.AtTarget:
                    text = "EN TOPE";
                    break;
                default:
                    text = "PARADA POR ORDEN";
                    break;
            }

            n.BaseStatus = text;
            n.StatusText = text;
        }

        private static FlowState StateOf(LineStatus status, bool worn)
        {
            switch (status)
            {
                case LineStatus.Running:
                    return worn ? FlowState.Warning : FlowState.Normal;
                case LineStatus.Partial:
                case LineStatus.Retooling:
                case LineStatus.Maintenance:
                case LineStatus.Refit:
                    return FlowState.Warning;
                case LineStatus.Starved:
                case LineStatus.OutputBlocked:
                case LineStatus.NoPower:
                case LineStatus.Broken:
                case LineStatus.SafetyHold:
                case LineStatus.Locked:
                    return FlowState.Critical;
                default:
                    return FlowState.Idle;
            }
        }

        /// <summary>Bit por entrada que no alcanza para cargar una máquina.</summary>
        private static int MissingMask(ItemBundle inputs, Stockpile stock)
        {
            int mask = 0;
            for (int i = 0; i < inputs.Count && i < 30; i++)
            {
                if (stock.Get(inputs[i].Item) + 1e-9 < inputs[i].Amount) mask |= 1 << i;
            }

            return mask;
        }

        private static void BindManual(TextComposer t, FlowNode n, ManualProductionState manual, Stockpile stock, ItemCatalog items)
        {
            ManualStation st;
            manual.TryGet(n.Id, out st);
            n.Load = st != null ? st.Progress : 0;
            if (st == null)
            {
                n.State = FlowState.Idle;
                n.StatusText = string.Empty;
                n.MetricText = string.Empty;
                return;
            }

            switch (st.Status)
            {
                case StationStatus.Running:
                    n.State = FlowState.Normal;
                    n.StatusText = "EN CICLO";
                    break;
                case StationStatus.Blocked:
                    n.State = FlowState.Critical;
                    n.Starved = st.Block == BlockReason.MissingInputs;
                    n.Blocked = st.Block == BlockReason.StorageFull;
                    n.BlockText = st.BlockDetail;
                    if (t == null) break; // Solo el resumen (0.0.92).
                    n.StatusText = (n.Starved ? AddMissingAbbreviations(t.Begin().Add("SIN MATERIAL · "), st.Recipe.Inputs, stock, items)
                        : t.Begin().Add("SIN ESPACIO · ").Add(items[n.Primary].Abbreviation)).Text(n.StatusText);
                    break;
                case StationStatus.Locked:
                    n.State = FlowState.Critical;
                    n.StatusText = "SIN AUTORIZACIÓN";
                    break;
                default:
                    n.State = FlowState.Idle;
                    n.StatusText = "SIN ÓRDENES";
                    break;
            }

            if (t != null) n.MetricText = t.Begin().Add("PUESTO MANUAL · COLA ").Add(st.Pending).Text(n.MetricText);
        }

        private static void BindDock(TextComposer t, FlowNode n, DockState dock)
        {
            n.Load = dock.Crews.Count > 0 ? (double)dock.BusyCrews / dock.Crews.Count : 0;
            switch (dock.Status)
            {
                case DockStatus.Working:
                    n.State = FlowState.Normal;
                    break;
                case DockStatus.NoPallets:
                case DockStatus.DockFull:
                    n.State = FlowState.Critical;
                    break;
                default:
                    n.State = FlowState.Idle;
                    break;
            }

            n.StatusText = DockModel.StatusOf(dock.Status);
            if (t != null) n.MetricText = t.Begin().Add(dock.BusyCrews).Add('/').Add(dock.Crews.Count).Add(" EQUIPOS · ").Add(dock.Rules.Count).Add(" CALIBRES").Text(n.MetricText);
        }

        private static void BindRemittance(TextComposer t, FlowNode n, RecyclingState recycling)
        {
            n.Load = 1 - recycling.NextRemesaIn / RecyclingState.RemesaIntervalSeconds;
            bool lost = false;
            for (int i = 0; i < recycling.SpentCount; i++) lost |= recycling.LastLost(i) > 0;
            n.State = !recycling.Accepting ? FlowState.Idle : lost ? FlowState.Warning : FlowState.Normal;
            n.StatusText = !recycling.Accepting ? "RECEPCIÓN SUSPENDIDA" : lost ? "PÉRDIDAS EN PATIO" : "RECEPCIÓN ACTIVA";
            if (t != null) n.MetricText = SetCasingReturnCommand.AddMinutes(t.Begin().Add("PRÓXIMA EN "), recycling.NextRemesaIn).Add(" · ×").Add(recycling.Intensity, "0.00").Text(n.MetricText);
        }

        /// <summary>"LAT, FUL" con lo que falta para cargar una máquina; "EN ESPERA DE CARGA" si no falta nada.</summary>
        private static TextComposer AddMissingAbbreviations(TextComposer into, ItemBundle inputs, Stockpile stock, ItemCatalog items)
        {
            bool any = false;
            for (int i = 0; i < inputs.Count; i++)
            {
                if (stock.Get(inputs[i].Item) + 1e-9 >= inputs[i].Amount) continue;
                if (any) into.Add(", ");
                into.Add(items[inputs[i].Item].Abbreviation);
                any = true;
            }

            return any ? into : into.Add("EN ESPERA DE CARGA");
        }

        private static bool Lacks(ItemBundle inputs, ItemId item, Stockpile stock)
        {
            for (int i = 0; i < inputs.Count; i++)
            {
                if (inputs[i].Item.Index == item.Index) return stock.Get(item) + 1e-9 < inputs[i].Amount;
            }

            return false;
        }

        private void BindMaterials(Stockpile stock, ItemCatalog items, ProductionTelemetry telemetry, RecipeGraph graph)
        {
            // Filas por artículo presente en el plano, por escalón y orden de catálogo.
            // Cada artículo conserva su fila entre refrescos, así sus textos solo cambian con sus cifras.
            _rowStamp++;
            _materials.Clear();
            for (int i = 0; i < _nodes.Count; i++)
            {
                FlowNode n = _nodes[i];
                for (int k = 0; k < n.Inputs.Count; k++) Row(n.Inputs[k], items);
                for (int k = 0; k < n.Outputs.Count; k++) Row(n.Outputs[k], items);
            }

            _graph = graph;
            if (_byTier == null) _byTier = CompareByTier;
            _materials.Sort(_byTier);
            _materialOf.Clear();
            for (int i = 0; i < _materials.Count; i++)
            {
                _materialOf[_materials[i].Item.Index] = _materials[i];
                _materials[i].Starving = 0;
                _materials[i].Blocking = 0;
            }

            // Quién se detiene por cada material: sin hueco para su salida o sin una entrada.
            for (int i = 0; i < _nodes.Count; i++)
            {
                FlowNode n = _nodes[i];
                FlowMaterialRow row;
                if (n.Blocked && _materialOf.TryGetValue(n.Primary.Index, out row)) row.Blocking++;
                if (!n.Starved) continue;
                for (int k = 0; k < n.Inputs.Count; k++)
                {
                    if (_materialOf.TryGetValue(n.Inputs[k].Index, out row) && stock.Get(n.Inputs[k]) + 1e-9 < NeedOf(n, n.Inputs[k])) row.Starving++;
                }
            }

            for (int m = 0; m < _materials.Count; m++)
            {
                FlowMaterialRow row = _materials[m];
                ItemId item = row.Item;
                double stockNow = stock.Get(item);
                double inRate = telemetry != null ? telemetry.InflowPerHour(item) : 0;
                double outRate = telemetry != null ? telemetry.OutflowPerHour(item) : 0;
                row.Stock = stockNow;
                row.InPerHour = inRate;
                row.OutPerHour = outRate;
                double ceiling = stock.Ceiling(item);
                double room = stock.Free(item);
                double net = inRate - outRate;
                double hours = net < -1e-9 ? stockNow / -net : double.PositiveInfinity;

                // Los textos solo se recomponen cuando cambian sus cifras (la telemetría avanza por minuto); solo el resumen no los
                // compone (0.0.92).
                if (!_summaryOnly && (stockNow != row.TextStock || inRate != row.TextIn || outRate != row.TextOut || room != row.TextRoom))
                {
                    row.TextStock = stockNow;
                    row.TextIn = inRate;
                    row.TextOut = outRate;
                    row.TextRoom = room;
                    NumberFormatter.AddFormat(_text.Begin(), Math.Floor(stockNow + 1e-9));
                    if (!double.IsPositiveInfinity(ceiling)) NumberFormatter.AddFormat(_text.Add(" / "), stockNow + room);
                    row.StockText = _text.Text(row.StockText);
                    row.InText = NumberFormatter.AddFormat(_text.Begin().Add('+'), inRate).Add("/H").Text(row.InText);
                    row.OutText = NumberFormatter.AddFormat(_text.Begin().Add('−'), outRate).Add("/H").Text(row.OutText);
                    row.CoverageText = outRate <= 1e-9 && inRate <= 1e-9 ? "SIN FLUJO"
                        : outRate <= 1e-9 ? "SIN CONSUMO"
                        : net >= -1e-9 ? "BALANCE POSITIVO"
                        : AddHours(_text.Begin().Add("COBERTURA "), hours).Text(row.CoverageText);
                }
                bool nearFull = inRate > 1e-9 && !double.IsPositiveInfinity(ceiling) && room < NearFull * (stockNow + room);
                if (row.Starving > 0 || row.Blocking > 0)
                {
                    row.State = FlowState.Critical;
                }
                else if (hours < LowCoverageHours || nearFull)
                {
                    row.State = FlowState.Warning;
                }
                else
                {
                    row.State = inRate > 1e-9 || outRate > 1e-9 ? FlowState.Normal : FlowState.Idle;
                }

                int reason = row.Starving > 0 ? 2 * row.Starving
                    : row.Blocking > 0 ? 2 * row.Blocking + 1
                    : nearFull ? -2
                    : hours < LowCoverageHours ? -3
                    : 0;
                if (!_summaryOnly && reason != row.TextReason)
                {
                    row.TextReason = reason;
                    row.ReasonText = row.Starving > 0 ? _text.Begin().Add("FALTA EN ").Add(row.Starving).Add(row.Starving == 1 ? " PUESTO" : " PUESTOS").Text(row.ReasonText)
                        : row.Blocking > 0 ? _text.Begin().Add("SIN HUECO PARA ").Add(row.Blocking).Add(row.Blocking == 1 ? " PUESTO" : " PUESTOS").Text(row.ReasonText)
                        : nearFull ? "DEPÓSITO CASI LLENO"
                        : hours < LowCoverageHours ? "COBERTURA BAJA"
                        : string.Empty;
                }
            }
        }

        /// <summary>
        /// Diagnóstico (0.0.24): resalta los materiales que frenan líneas en la última hora (el
        /// principal primero) y las líneas que son la causa raíz por capacidad.
        /// </summary>
        private void MarkDiagnosis(GameManager game, LineState lines)
        {
            DiagnosticsState diag;
            bool has = game.Context.Services.TryGet(out diag);
            for (int m = 0; m < _materials.Count; m++) _materials[m].Brake = false;
            if (has)
            {
                ResourceBrake primary = diag.Primary;
                for (int i = 0; i < diag.Ranking.Count; i++)
                {
                    ResourceBrake rb = diag.Ranking[i];
                    FlowMaterialRow row;
                    if (rb.Brake != LineBrake.Material && rb.Brake != LineBrake.Storage || !rb.Item.IsValid) continue;
                    if (!_materialOf.TryGetValue(rb.Item.Index, out row) || row.Brake) continue;
                    row.Brake = true;
                    bool main = ReferenceEquals(rb, primary);
                    // Compuesto y guardado si dice lo mismo (0.0.92). Antes se firmaba Math.Round(rb.Lost * 10), que redondea al
                    // par, y el "0.0" del texto se aleja de cero: de 0,2 a 0,25 seguía diciendo 0.2 y un plano nuevo, 0.3.
                    _text.Begin().Add(main ? "CUELLO DE BOTELLA PRINCIPAL · " : string.Empty).Add(rb.Brake == LineBrake.Storage ? "SIN HUECO: " : string.Empty).Add("FRENA ");
                    DiagnosisText.AddAmount(DiagnosisText.AddCount(_text, rb.Lines, "LÍNEA", "LÍNEAS").Add(" · "), rb.Lost).Add(" LÍNEAS EQ.");
                    row.BrakeText = _text.Text(row.BrakeText);
                }
            }

            for (int m = 0; m < _materials.Count; m++)
            {
                FlowMaterialRow row = _materials[m];
                if (row.Brake) continue;
                row.BrakeText = string.Empty;
            }

            for (int i = 0; i < _nodes.Count; i++)
            {
                FlowNode n = _nodes[i];
                n.Bottleneck = false;
                if (!has || n.Kind != FlowNodeKind.Line || lines == null || n.Slot < 0 || n.Slot >= diag.Lines.Count) continue;
                LineDiagnosis d = diag.Lines[n.Slot];
                n.Bottleneck = ReferenceEquals(d.Line, lines.Lines[n.Slot]) && d.Constraint;
            }
        }

        private RecipeGraph _graph;
        private Comparison<FlowMaterialRow> _byTier;

        private int CompareByTier(FlowMaterialRow a, FlowMaterialRow b)
        {
            int k = _graph.TierOf(a.Item).CompareTo(_graph.TierOf(b.Item));
            return k != 0 ? k : a.Item.Index.CompareTo(b.Item.Index);
        }

        private void Row(ItemId item, ItemCatalog items)
        {
            FlowMaterialRow row;
            if (!_rowOf.TryGetValue(item.Index, out row))
            {
                ItemDefinition def = items[item];
                row = new FlowMaterialRow
                {
                    Item = item,
                    ItemKey = def.Id,
                    Abbreviation = def.Abbreviation,
                    Name = def.Name,
                    TextStock = double.NaN,
                };
                _rowOf.Add(item.Index, row);
            }

            if (row.Stamp == _rowStamp) return;
            row.Stamp = _rowStamp;
            _materials.Add(row);
        }

        private void BindEdges()
        {
            // Rojo solo si su propio consumidor se detiene por ese material o su productor no tiene
            // hueco para él; el rojo de otro consumidor llega como ámbar.
            for (int i = 0; i < _edges.Count; i++)
            {
                FlowEdge e = _edges[i];
                FlowNode to = _nodes[e.To];
                FlowNode from = _nodes[e.From];
                FlowMaterialRow row;
                _materialOf.TryGetValue(e.Item.Index, out row);
                e.ItemKey = row != null ? row.ItemKey : string.Empty;
                e.Abbreviation = row != null ? row.Abbreviation : string.Empty;
                bool starving = to.Starved && row != null && row.Stock + 1e-9 < NeedOf(to, e.Item);
                bool blocking = from.Blocked && from.Primary.Index == e.Item.Index;
                e.State = starving || blocking ? FlowState.Critical
                    : row == null ? FlowState.Idle
                    : row.State == FlowState.Critical ? FlowState.Warning
                    : row.State;
            }
        }

        /// <summary>Cantidad del artículo que necesita una máquina del nodo para arrancar.</summary>
        private static double NeedOf(FlowNode n, ItemId item)
        {
            RecipeDefinition r = n.Recipe;
            if (r == null) return 0;
            for (int i = 0; i < r.Inputs.Count; i++)
            {
                if (r.Inputs[i].Item.Index == item.Index) return r.Inputs[i].Amount;
            }

            return 0;
        }

        private void MarkLimiting(LineState lines, ProductionTelemetry telemetry)
        {
            LimitingCount = 0;
            if (lines == null || telemetry == null) return;
            for (int i = 0; i < _nodes.Count; i++)
            {
                FlowNode n = _nodes[i];
                if (n.Kind != FlowNodeKind.Line || n.State == FlowState.Critical || n.State == FlowState.Idle) continue;
                if (telemetry.LineSamples(n.Slot) < MinSamples || n.Load + 1e-9 < FullLoad) continue;
                bool victims = false;
                for (int k = 0; k < _edges.Count && !victims; k++)
                {
                    FlowEdge e = _edges[k];
                    if (e.From != i || e.Item.Index != n.Primary.Index) continue;
                    FlowNode to = _nodes[e.To];
                    if (e.State == FlowState.Critical)
                    {
                        victims = true;
                        continue;
                    }

                    // Consumidor en servicio que pasa parte de la hora sin material, con este material corto.
                    FlowMaterialRow row;
                    victims = to.Kind == FlowNodeKind.Line && to.State != FlowState.Idle && _materialOf.TryGetValue(e.Item.Index, out row)
                        && row.State >= FlowState.Warning && telemetry.LineShare(to.Slot, LineStatus.Starved) >= StarvedShare;
                }

                if (!victims) continue;
                n.Limiting = true;
                n.State = FlowState.Warning;
                if (!_summaryOnly) n.StatusText = "A PLENA CARGA · LIMITANTE"; // Solo el resumen no tiene textos de nodo (0.0.92).
                LimitingCount++;
            }
        }

        private void BindChains(ItemCatalog items, RecipeGraph graph)
        {
            if (_chains.Count == 0)
            {
                _chains.Add(new FlowChainOption { ItemKey = null, Label = "TODAS" });
                foreach (string key in ChainBoxes)
                {
                    ItemId id;
                    if (!items.TryGet(key, out id)) continue;
                    string name = items[id].Name;
                    _chains.Add(new FlowChainOption { ItemKey = key, Label = name.StartsWith("CAJAS ", StringComparison.Ordinal) ? name.Substring(6) : name });
                }
            }

            ItemId target = default(ItemId);
            bool filtered = _chain != null && items.TryGet(_chain, out target);
            if (!filtered) _chain = null;
            for (int i = 0; i < _chains.Count; i++) _chains[i].Selected = _chains[i].ItemKey == _chain;
            _chainItems.Clear();
            if (filtered) Upstream(target, graph);
            for (int i = 0; i < _nodes.Count; i++)
            {
                FlowNode n = _nodes[i];
                bool on = !filtered;
                for (int k = 0; k < n.Outputs.Count && !on; k++) on = _chainItems.Contains(n.Outputs[k].Index);
                n.Highlighted = on;
                n.Selected = n.Id == SelectedId;
            }

            for (int i = 0; i < _edges.Count; i++)
            {
                FlowEdge e = _edges[i];
                e.Highlighted = !filtered || (_chainItems.Contains(e.Item.Index) && _nodes[e.From].Highlighted && _nodes[e.To].Highlighted);
            }

            for (int i = 0; i < _materials.Count; i++) _materials[i].Highlighted = !filtered || _chainItems.Contains(_materials[i].Item.Index);
        }

        /// <summary>Cierre aguas arriba: el artículo y todo lo que consumen sus productores.</summary>
        private void Upstream(ItemId item, RecipeGraph graph)
        {
            if (!_chainItems.Add(item.Index)) return;
            IReadOnlyList<RecipeDefinition> producers = graph.ProducersOf(item);
            for (int p = 0; p < producers.Count; p++)
            {
                if (producers[p].Station == RecipeStation.Dock && item.Index != producers[p].Outputs[0].Item.Index) continue;
                ItemBundle inputs = producers[p].Inputs;
                for (int i = 0; i < inputs.Count; i++) Upstream(inputs[i].Item, graph);
            }
        }

        private long _summaryKey = -1;
        private FlowNode _summaryLimiting;

        private void BindSummary()
        {
            Running = Warnings = Stopped = Waiting = 0;
            FlowNode firstLimiting = null;
            for (int i = 0; i < _nodes.Count; i++)
            {
                FlowNode n = _nodes[i];
                switch (n.State)
                {
                    case FlowState.Normal: Running++; break;
                    case FlowState.Warning: Warnings++; break;
                    case FlowState.Critical: Stopped++; break;
                    default: Waiting++; break;
                }

                if (n.Limiting && firstLimiting == null) firstLimiting = n;
            }

            if (!Visible)
            {
                SummaryText = "PLANO DE FÁBRICA SIN UNIDADES EN SERVICIO";
                ShortText = string.Empty;
                return;
            }

            long key = ((((((long)_nodes.Count * 64 + Running) * 64 + Warnings) * 64 + Stopped) * 64 + Waiting) * 256 + _edges.Count) * 64 + LimitingCount;
            if (key == _summaryKey && ReferenceEquals(firstLimiting, _summaryLimiting) && SummaryText.Length > 0) return;
            _summaryKey = key;
            _summaryLimiting = firstLimiting;

            // 0.0.92: el resumen y la línea corta se componen en el búfer y conservan su cadena mientras dicen lo mismo.
            TextComposer t = _text;
            t.Begin().Add("PLANO: ").Add(_nodes.Count).Add(" NODOS · ").Add(Running).Add(" EN SERVICIO · ").Add(Warnings).Add(" CON AVISO · ").Add(Stopped)
                .Add(Stopped == 1 ? " DETENIDO" : " DETENIDOS").Add(" · ").Add(Waiting).Add(" EN ESPERA · ").Add(_edges.Count).Add(" FLUJOS");
            if (firstLimiting != null)
            {
                t.Add(" · LIMITANTE ").Add(firstLimiting.Code).Add(" (").Add(firstLimiting.Title).Add(')');
                if (LimitingCount > 1) t.Add(" +").Add(LimitingCount - 1);
            }

            SummaryText = t.Text(SummaryText);
            t.Begin().Add("PLANO: ").Add(Running).Add(" EN SERVICIO · ").Add(Warnings).Add(" CON AVISO · ").Add(Stopped).Add(Stopped == 1 ? " DETENIDO" : " DETENIDOS");
            if (firstLimiting != null) t.Add(" · LIMITANTE ").Add(firstLimiting.Code);
            ShortText = t.Text(ShortText);
        }

        // ---------------------------------------------------------------- ficha

        private void BindInspect(GameManager game, LineState lines, ManualProductionState manual, DockState dock, RecyclingState recycling,
            ProductionTelemetry telemetry, Stockpile stock, ItemCatalog items)
        {
            // 0.0.92: cada texto de la ficha se compone en el búfer y conserva su cadena mientras dice lo mismo.
            TextComposer t = _text;
            _inspect.Clear();
            InspectIsLine = false;
            CanExpand = false;
            CanMaintain = false;
            ToggleText = string.Empty;
            ExpandText = string.Empty;
            FlowNode n = SelectedId != null ? Find(SelectedId) : null;
            if (n == null)
            {
                SelectedId = null;
                InspectTitle = "SELECCIONE UNA UNIDAD DEL PLANO";
                Add("Pulse un nodo para ver su estado, sus materiales y quién lo abastece.", FlowState.Idle);
                return;
            }

            int index = _nodes.IndexOf(n);
            switch (n.Kind)
            {
                case FlowNodeKind.Line:
                {
                    ProductionLine line = lines.Lines[n.Slot];
                    InspectTitle = t.Begin().Add(line.Callsign).Add(" · ").Add(line.Definition.Name).Add(" · ").Add(items[n.Primary].Name).Text(InspectTitle);
                    Add(LinesModel.AddStatusText(t.Begin().Add("ESTADO: "), line), n.State);
                    t.Begin().Add("MÁQUINAS ").Add(line.Machines).Add('/').Add(line.MaxMachines).Add(" · CAPACIDAD ");
                    NumberFormatter.AddFormat(t, line.NominalPerHour).Add(' ').Add(items[n.Primary].Name).Add("/H · ENTREGADO ");
                    Add(NumberFormatter.AddFormat(t, line.Produced), FlowState.Idle);
                    if (telemetry != null && telemetry.LineSamples(n.Slot) >= 2)
                    {
                        NumberFormatter.AddPercent(t.Begin().Add("ÚLTIMA HORA: CARGA "), n.Load);
                        NumberFormatter.AddPercent(t.Add(" · SIN MATERIAL "), telemetry.LineShare(n.Slot, LineStatus.Starved));
                        NumberFormatter.AddPercent(t.Add(" · SIN ESPACIO "), telemetry.LineShare(n.Slot, LineStatus.OutputBlocked));
                        NumberFormatter.AddPercent(t.Add(" · EN TOPE "), telemetry.LineShare(n.Slot, LineStatus.AtTarget));
                        Add(NumberFormatter.AddPercent(t.Add(" · SIN ENERGÍA "), telemetry.LineShare(n.Slot, LineStatus.NoPower)), n.Limiting ? FlowState.Warning : FlowState.Idle);
                    }

                    InspectIsLine = true;
                    ToggleText = line.Enabled ? "PARAR LÍNEA" : "PONER EN MARCHA";
                    if (_costKey.Begin().AddRef(line.Definition).Add(line.Machines).Changed()) _cost = line.Definition.CostForMachine(line.Machines);
                    ItemBundle cost = _cost;
                    CanExpand = line.CanExpand && stock.CanAfford(cost);
                    ExpandText = line.CanExpand ? cost.AddDescribe(t.Begin().Add("+ MÁQUINA · "), items).Text(_expandText) : "AL MÁXIMO DE MÁQUINAS";
                    if (line.CanExpand) _expandText = ExpandText;
                    CanMaintain = line.Definition.HasWear && !line.Broken && !line.InService && !line.MaintenanceOrdered;
                    break;
                }

                case FlowNodeKind.Manual:
                {
                    ManualStation st;
                    manual.TryGet(n.Id, out st);
                    InspectTitle = t.Begin().Add("PUESTO MANUAL · ").Add(st.Recipe.Name).Text(InspectTitle);
                    t.Begin().Add("ESTADO: ").Add(n.StatusText);
                    if (st.Status == StationStatus.Blocked && !string.IsNullOrEmpty(st.BlockDetail)) t.Add(" · ").Add(st.BlockDetail);
                    Add(t.Add(" · COLA ").Add(st.Pending), n.State);
                    break;
                }

                case FlowNodeKind.Dock:
                    InspectTitle = "MUE · MUELLE DE EXPEDICIÓN · PALÉS DE CARGA";
                    t.Begin().Add("ESTADO: ").Add(n.StatusText).Add(" · ").Add(n.MetricText);
                    if (!dock.Active) t.Add(" · PALETIZADO SUSPENDIDO");
                    Add(t, n.State);
                    break;

                default:
                    InspectTitle = "FRENTE · REMESAS DE VAINAS SERVIDAS";
                    Add(t.Begin().Add("ESTADO: ").Add(n.StatusText).Add(" · ").Add(n.MetricText).Add(" · ").Add(recycling.Remesas).Add(" REMESAS RECIBIDAS"), n.State);
                    break;
            }

            if (n.Limiting)
            {
                Add("LIMITANTE: A PLENA CARGA Y AGUAS ABAJO SIN MATERIAL. AMPLÍE MÁQUINAS O DUPLIQUE LA LÍNEA", FlowState.Warning);
            }

            for (int k = 0; k < n.Inputs.Count; k++)
            {
                FlowMaterialRow row;
                if (!_materialOf.TryGetValue(n.Inputs[k].Index, out row)) continue;
                FlowState state = row.State;
                if (n.Starved && row.Stock + 1e-9 < NeedOf(n, row.Item)) state = FlowState.Critical;
                else if (state == FlowState.Critical) state = FlowState.Warning;
                t.Begin().Add("ENTRA ").Add(row.Abbreviation).Add(' ').Add(row.Name).Add(": EN BASE ").Add(row.StockText).Add(" · CONSUMO ").Add(row.OutText.AsSpan(1))
                    .Add(" · ").Add(row.CoverageText);
                if (state == FlowState.Critical) t.Add(" · FALTA");
                Add(t, state);
            }

            for (int k = 0; k < n.Outputs.Count; k++)
            {
                FlowMaterialRow row;
                if (!_materialOf.TryGetValue(n.Outputs[k].Index, out row)) continue;
                bool blocked = n.Blocked && n.Primary.Index == row.Item.Index;
                FlowState state = blocked ? FlowState.Critical : row.State == FlowState.Critical ? FlowState.Warning : row.State;
                t.Begin().Add("SALE ").Add(row.Abbreviation).Add(' ').Add(row.Name).Add(": EN BASE ").Add(row.StockText).Add(" · ENTRADAS ").Add(row.InText.AsSpan(1));
                if (blocked && !string.IsNullOrEmpty(n.BlockText)) t.Add(" · ").Add(n.BlockText);
                Add(t, state);
            }

            Add(AddNeighbours(t.Begin().Add("ABASTECIDO POR: "), index, false), FlowState.Idle);
            Add(AddNeighbours(t.Begin().Add("ABASTECE A: "), index, true), FlowState.Idle);
        }

        /// <summary>
        /// Quién abastece al nodo o a quién abastece, sin repetir una parte que ya diga lo escrito (como <c>IndexOf</c> sobre la
        /// lista), o quién no hay. Compone tras lo que ya tenga el búfer (0.0.92).
        /// </summary>
        private TextComposer AddNeighbours(TextComposer t, int index, bool outgoing)
        {
            int start = t.Length;
            for (int i = 0; i < _edges.Count; i++)
            {
                FlowEdge e = _edges[i];
                if ((outgoing ? e.From : e.To) != index) continue;
                FlowNode other = _nodes[outgoing ? e.To : e.From];
                int mark = t.Length;
                if (mark > start) t.Add(", ");
                int part = t.Length;
                t.Add(other.Code).Add(" (").Add(e.Abbreviation).Add(')');
                if (t.IndexOf(start, mark, part) >= 0) t.Truncate(mark);
            }

            if (t.Length == start) t.Add(outgoing ? "NADIE EN EL PLANO: VA AL ALMACÉN" : "NADIE EN EL PLANO: SALE DEL ALMACÉN");
            return t;
        }

        private void Add(string text, FlowState state)
        {
            // 0.0.92: las filas de la ficha se reutilizan de un refresco a otro, como las de los demás paneles.
            FlowInspectRow row = NextRow();
            row.Text = text;
            row.State = state;
        }

        /// <summary>Una fila de la ficha con lo compuesto: conserva su cadena mientras dice lo mismo (0.0.92).</summary>
        private void Add(TextComposer text, FlowState state)
        {
            FlowInspectRow row = NextRow();
            row.Text = text.Text(row.Text);
            row.State = state;
        }

        private FlowInspectRow NextRow()
        {
            int i = _inspect.Count;
            if (i == _inspectRows.Count) _inspectRows.Add(new FlowInspectRow());
            FlowInspectRow row = _inspectRows[i];
            _inspect.Add(row);
            return row;
        }

        /// <summary>"2.4 H", "35 MIN", "&gt; 99 H".</summary>
        public static string Hours(double hours)
        {
            if (double.IsPositiveInfinity(hours) || hours > 99) return "> 99 H";
            if (hours < 1) return Math.Floor(hours * 60).ToString("0", CultureInfo.InvariantCulture) + " MIN";
            return hours.ToString("0.0", CultureInfo.InvariantCulture) + " H";
        }

        /// <summary>El mismo texto que <see cref="Hours"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.92).</summary>
        public static TextComposer AddHours(TextComposer into, double hours)
        {
            if (double.IsPositiveInfinity(hours) || hours > 99) return into.Add("> 99 H");
            if (hours < 1) return into.Add(Math.Floor(hours * 60), "0").Add(" MIN");
            return into.Add(hours, "0.0").Add(" H");
        }

        // ---------------------------------------------------------------- órdenes

        /// <summary>Parar o poner en marcha la línea seleccionada.</summary>
        public ToggleLineCommand ToggleSelected(GameManager game)
        {
            FlowNode n = SelectedId != null ? Find(SelectedId) : null;
            return n != null && n.Kind == FlowNodeKind.Line ? LinesModel.Toggle(game, n.Id) : null;
        }

        public ExpandLineCommand ExpandSelected(GameManager game)
        {
            FlowNode n = SelectedId != null ? Find(SelectedId) : null;
            return n != null && n.Kind == FlowNodeKind.Line ? LinesModel.Expand(game, n.Id) : null;
        }

        public MaintainLineCommand MaintainSelected(GameManager game)
        {
            FlowNode n = SelectedId != null ? Find(SelectedId) : null;
            return n != null && n.Kind == FlowNodeKind.Line ? LinesModel.Maintain(game, n.Id) : null;
        }
    }
}
