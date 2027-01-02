using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Retaguardia.Bootstrap;
using Retaguardia.Core;
using Retaguardia.Core.Timing;
using Retaguardia.Logistics.Air;
using Retaguardia.Combat.Honours;
using Retaguardia.Progression.Executive;
using Retaguardia.Progression.Incidents;
using Retaguardia.Presentation;
using Retaguardia.Progression.Doctrine;
using Retaguardia.Data.Definitions;
using Retaguardia.SaveSystem;
using Retaguardia.SaveSystem.Settings;
using UnityEngine;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>
    /// Puesto de Mando en pantalla (UI Toolkit construido en C#, sin UXML). Lee el núcleo a
    /// través de <see cref="CommandCenterModel"/> y envía órdenes por la cola de comandos;
    /// nunca toca el estado de simulación directamente.
    ///
    /// Se crea solo tras cargar la primera escena si ninguna trae uno. El refresco está
    /// desacoplado de la simulación: reloj y radio cada cuadro, el resto a ≈10 Hz.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CommandCenterHost : MonoBehaviour
    {
        public const string StyleSheetPath = "Retaguardia/UI/CommandCenter";
        public const string ThemePath = "Retaguardia/UI/CommandCenterTheme";
        public const string FontPath = "Retaguardia/UI/Fonts/IBMPlexMono-Regular";

        [Tooltip("Resolución de referencia del panel (escala con la pantalla).")]
        [SerializeField] private Vector2Int referenceResolution = new Vector2Int(1920, 1080);

        private CommandCenterModel _model = new CommandCenterModel();
        private GameManager _boundGame;
        private PanelSettings _panelSettings;
        private UIDocument _document;
        private HintLine _hints;
        private TopBarView _topBar;
        private TabStripView _tabs;
        private RadioConsoleView _radio;
        private AlertBannerView _alertBanner;
        private TacticalAudioPlayer _audio;
        private const string MutePref = "retaguardia.alerts.muted";

        private SettingsOverlayView _settingsView;
        private HelpOverlayView _helpView;
        private InstructionPanelView _instructionView;
        private NoticeTrayView _noticeView;
        private CommandPaletteView _paletteView;
        private InspectionOverlayView _inspectionView;
        private AbsenceOverlayView _absenceView;
        private ScenarioOverlayView _scenarioView;
        private readonly ShortcutMap _shortcuts = new ShortcutMap();
        private VisualElement _root;
        private GridBackground _grid;

        // 0.0.84: disposición por pantalla (display.json) y modo de ventana.
        private ScreenLayout _layout;
        private VisualElement _layer;
        private VisualElement _main;
        private int _layoutRevision = -1;
        private int _layoutSolves = -1;
        private string _appliedWindow;
        private string _windowText = string.Empty;
        private FactoryFlowView _factoryView;
        private int _appliedSettings = -1;
        private int _shownSettings = -1;
        private int _shownSettingsSaves = -1;
        private bool _focused = true;
        private const string KeyCue = "aud.cue.key";
        private int _keyCue = -1;
        private float _nextAudioNote;
        private CommandPageView _commandPage;
        private ArchivePageView _archivePage;
        private IndustryPageView _industryPage;
        private LogisticsPageView _logisticsPage;
        private MapPageView _mapPage;
        private FrontPageView _frontPage;
        private PersonnelPageView _personnelPage;
        private ResearchPageView _researchPage;
        private DoctrinePageView _doctrinePage;
        private HonoursPageView _honoursPage;
        private TrendsPageView _trendsPage;
        private VisualElement _pageHost;
        private VisualElement _placeholder;
        private Label _placeholderReason;
        private VisualElement _standby;
        private Label _standbyText;
        private CommandTab _shownTab = (CommandTab)(-1);
        private int _shownTabsRevision = -1;
        private readonly System.Diagnostics.Stopwatch _frameWatch = new System.Diagnostics.Stopwatch();
        private bool _built;

        public static CommandCenterHost Instance { get; private set; }

        public CommandCenterModel Model => _model;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureHost()
        {
            if (Instance != null || FindAnyObjectByType<CommandCenterHost>() != null) return;
            new GameObject("[" + GameVersion.Codename + "] CommandCenter").AddComponent<CommandCenterHost>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);
            CreateDocument();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_panelSettings != null) Destroy(_panelSettings);
        }

        private void CreateDocument()
        {
            _panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            _panelSettings.name = "CommandCenterPanel";
            _panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            _panelSettings.referenceResolution = referenceResolution;
            _panelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            _panelSettings.match = 0.5f;
            ThemeStyleSheet theme = Resources.Load<ThemeStyleSheet>(ThemePath);
            if (theme != null) _panelSettings.themeStyleSheet = theme;
            else Debug.LogWarning("[RETAGUARDIA] Tema de UI no encontrado en Resources/" + ThemePath + ".");

            // El documento se crea inactivo para asignar el panel antes de su OnEnable.
            var child = new GameObject("CommandCenterDocument");
            child.SetActive(false);
            child.transform.SetParent(transform, false);
            _document = child.AddComponent<UIDocument>();
            _document.panelSettings = _panelSettings;
            child.SetActive(true);
        }

        private void Build()
        {
            VisualElement docRoot = _document.rootVisualElement;
            docRoot.style.flexGrow = 1;

            var root = new VisualElement();
            root.AddToClassList("cc-root");
            root.style.position = Position.Absolute;
            root.style.left = 0;
            root.style.top = 0;
            root.style.right = 0;
            root.style.bottom = 0;
            StyleSheet sheet = Resources.Load<StyleSheet>(StyleSheetPath);
            if (sheet != null) root.styleSheets.Add(sheet);
            else Debug.LogWarning("[RETAGUARDIA] Hoja de estilo no encontrada en Resources/" + StyleSheetPath + ".");
            ApplyFont(root);
            docRoot.Add(root);

            _root = root;
            _grid = new GridBackground();
            root.Add(_grid);
            VisualElement layer = Ui.Box("cc-layer");
            root.Add(layer);
            _layer = layer;

            _radio = new RadioConsoleView(_model.Radio, filter =>
            {
                CommandSettings s = Settings;
                if (s != null) SettingsBridge.SetFilter(s, filter);
            }, mask =>
            {
                // 0.0.73: las fichas de red de la consola pasan a los ajustes RED DE … y se archivan.
                CommandSettings s = Settings;
                if (s != null) SettingsBridge.SetChannels(s, mask);
            }, () => Game, _model.Help, OpenHelpOn);
            _hints = new HintLine(_radio.Hint);
            _topBar = new TopBarView(_hints, () => Game, ToggleSettings, KeyLabel, ToggleHelp, _model.Notices, ToggleNotices);
            layer.Add(_topBar.Root);

            // 0.0.53: banda de alertas críticas bajo la barra superior y señales sonoras sintetizadas.
            // 0.0.71: el silencio de las señales pasa a los ajustes de mando; se recoge una sola vez el de PlayerPrefs.
            MigrateMutePreference();
            _alertBanner = new AlertBannerView(_model.Alerts, _hints, new AlertActions
            {
                Acknowledge = n => { AlertBoardModel.Acknowledge(Game, n); _model.Instruction.Note(InstructionFact.Acknowledge); _model.Cadence.Force(); },
                AcknowledgeAll = () => { AlertBoardModel.AcknowledgeAll(Game); _model.Instruction.Note(InstructionFact.Acknowledge); _model.Cadence.Force(); },
                ToggleMute = () =>
                {
                    CommandSettings s = Settings;
                    if (s != null) SettingsBridge.ToggleMute(s);
                    else _model.Alerts.Muted = !_model.Alerts.Muted;
                    ApplySettings();
                },
                OpenSector = id =>
                {
                    _model.Front.Select(id);
                    SelectTab(CommandTab.Front);
                    _frontPage?.SetDetail(true);
                    _model.Cadence.Force();
                },
            });
            layer.Add(_alertBanner.Root);
            GameManagerHost audioHost = GameManagerHost.Instance;
            if (_audio == null && audioHost != null && audioHost.Catalog != null)
            {
                // 0.0.72: la red de audio táctica sobrevive al repliegue; el director vuelve a enlazar con el registro nuevo.
                _audio = new TacticalAudioPlayer(gameObject, new AudioDirector(audioHost.Catalog.Audio));
                _keyCue = audioHost.Catalog.Audio.CueIndexOf(KeyCue);
                Ui.Pressed = () => _audio?.Director.Request(_keyCue);
            }

            VisualElement body = Ui.Box("body");
            _tabs = new TabStripView(_model.Tabs, _hints, SelectTab);
            body.Add(_tabs.Root);
            _pageHost = Ui.Box("page");
            body.Add(_pageHost);

            // 0.0.76: ficha de la instrucción inicial en la esquina de la zona de pestañas; el avance es el archivado.
            GameManagerHost instructionHost = GameManagerHost.Instance;
            if (instructionHost != null && instructionHost.InstructionRecord != null) _model.Instruction.UseRecord(instructionHost.InstructionRecord);
            _instructionView = new InstructionPanelView(_model.Instruction, _hints, new InstructionActions
            {
                OpenTerm = OpenHelpOn,
                OpenTab = SelectTab,
            });
            body.Add(_instructionView.Root);
            // 0.0.84: páginas y radio en un contenedor que pone la radio abajo o en columna lateral según la pantalla.
            _main = Ui.Box("cc-main");
            _main.Add(body);
            _main.Add(_radio.Root);
            layer.Add(_main);
            _layout?.Reset();
            _layoutRevision = -1;

            var executive = new ExecutivePanelView(_model.Executive, _hints, row =>
            {
                ExecutiveOrderCommand c = ExecutiveModel.Order(Game, row);
                _model.Executive.Feedback = c == null ? string.Empty
                    : (c.Action == ExecutiveAction.Revoke ? "ORDEN CURSADA: REVOCAR " : "ORDEN CURSADA: ") + row.Abbr + " (" + row.Name + ").";
                _model.Cadence.Force();
            });
            var incidents = new IncidentPanelView(_model.Incidents, _hints, (row, option) =>
            {
                ResolveIncidentCommand c = IncidentModel.Order(Game, row, option);
                _model.Incidents.Feedback = c == null || row == null || option < 0 || option >= row.Options.Count ? string.Empty
                    : "ORDEN CURSADA SOBRE " + row.Code + ": " + row.Options[option].Text + ".";
                _model.Cadence.Force();
            });
            var staff = new HqStaffPanelView(_model.Staff, _hints, new HqStaffActions
            {
                Toggle = area => { _model.Staff.Toggle(Game, area); _model.Cadence.Force(); },
                Approve = n => { _model.Staff.Approve(Game, n); _model.Cadence.Force(); },
                Decline = n => { _model.Staff.Decline(Game, n); _model.Cadence.Force(); },
            });
            _commandPage = new CommandPageView(_model.Command, _hints, Purchase, new DashboardView(_model.Dashboard, OrderBox), executive, incidents, staff,
                new OpeningPanelView(_model.Opening, _hints));
            _archivePage = new ArchivePageView(_model.Archive, _model.Prestige, _model.Contracts, _model.Records, _hints, SaveNow, new PrestigeActions
            {
                Request = () => { PrestigeModel.Request(Game); _model.Prestige.Feedback = string.Empty; _model.Cadence.Force(); },
                Withdraw = () => { PrestigeModel.Withdraw(Game); _model.Prestige.Feedback = string.Empty; _model.Cadence.Force(); },
                Confirm = ConfirmRegroup,
                ChooseScenario = () => { _model.Scenario.Show(ScenarioChoice.Regroup, _model.Prestige.NextScenarioId); _model.Cadence.Force(); },
            }, new ContractActions
            {
                Accept = id => { _model.Contracts.Accept(Game, id); _model.Cadence.Force(); },
                Refuse = id => { _model.Contracts.Refuse(Game, id); _model.Cadence.Force(); },
                Deliver = id => { _model.Contracts.Deliver(Game, id); _model.Cadence.Force(); },
                Abandon = id => { _model.Contracts.Abandon(Game, id); _model.Cadence.Force(); },
            }, _model.Transfer, new TransferActions
            {
                Copy = CopyCampaignCode,
                WriteFile = WriteCampaignFile,
                OpenFolder = OpenExportFolder,
                Paste = PasteCampaignCode,
                Examine = ExamineCampaignFile,
                Recover = RecoverPreviousCampaign,
                Import = ConfirmImport,
                Cancel = () => _model.Transfer.Cancel(),
            }, () => _model.Absence.Reopen(), _model.Scenario,
                () => { _model.Scenario.Show(ScenarioChoice.Review, string.Empty); _model.Cadence.Force(); },
                () => { _model.Scenario.Show(ScenarioChoice.NewCampaign, string.Empty); _model.Cadence.Force(); });
            var planner = new PlannerView(_model.Planner, SelectPlanTarget, SetPlanMultiplier, OrderPlan, CancelChain);
            var lineActions = new LineActions
            {
                Build = id => { LinesModel.Build(Game, id); _model.Cadence.Force(); },
                Commission = id => { DirectorateModel.Commission(Game, id); _model.Cadence.Force(); },
                Expand = key => { LinesModel.Expand(Game, key); _model.Cadence.Force(); },
                Inspect = key => Inspect(InspectionTarget.Line, key),
                Retool = (key, recipe) => { LinesModel.Retool(Game, key, recipe); _model.Cadence.Force(); },
                Toggle = key => { LinesModel.Toggle(Game, key); _model.Cadence.Force(); },
                StepTarget = (key, dir) => { LinesModel.StepTarget(Game, key, dir); _model.Cadence.Force(); },
                ClearTarget = key => { LinesModel.ClearTarget(Game, key); _model.Cadence.Force(); },
                SetPriority = (key, priority) => { LinesModel.SetPriority(Game, key, priority); _model.Cadence.Force(); },
                Maintain = key => { LinesModel.Maintain(Game, key); _model.Cadence.Force(); },
                CyclePolicy = key => { LinesModel.CyclePolicy(Game, key); _model.Cadence.Force(); },
                Enqueue = (key, recipe, mode, amount) => { LinesModel.Enqueue(Game, key, recipe, mode, amount); _model.Cadence.Force(); },
                Dequeue = (key, index) => { LinesModel.Dequeue(Game, key, index); _model.Cadence.Force(); },
                MoveQueue = (key, index, delta) => { LinesModel.MoveQueue(Game, key, index, delta); _model.Cadence.Force(); },
                StepQueue = (key, index, direction) => { LinesModel.StepQueue(Game, key, index, direction); _model.Cadence.Force(); },
                ClearQueue = key => { LinesModel.ClearQueue(Game, key); _model.Cadence.Force(); },
            };
            var lines = new LinesView(_model.Lines, _hints, lineActions);
            var powerActions = new PowerActions
            {
                Build = id => { PowerModel.Build(Game, id); _model.Cadence.Force(); },
                Toggle = key => { PowerModel.Toggle(Game, key); _model.Cadence.Force(); },
            };
            var power = new PowerView(_model.Power, _hints, powerActions);
            var fuel = new FuelView(_model.Fuel, _hints, new FuelActions
            {
                StepReserve = direction => { FuelModel.StepReserve(Game, direction); _model.Cadence.Force(); },
                SetRegime = (regime, auto) => { FuelModel.SetRegime(Game, regime, auto); _model.Cadence.Force(); },
            });
            var workshop = new WorkshopView(_model.Workshop, _hints, new WorkshopActions
            {
                Service = key => { WorkshopModel.Service(Game, key); _model.Cadence.Force(); },
                SetAuto = auto => { WorkshopModel.SetAuto(Game, auto); _model.Cadence.Force(); },
            });
            var recycling = new RecyclingView(_model.Recycling, _hints, () => { RecyclingModel.ToggleAccepting(Game); _model.Cadence.Force(); });
            var plants = new PlantsView(_model.Plants, _hints, id => { PlantsModel.Reform(Game, id); _model.Cadence.Force(); });
            var factory = _factoryView = new FactoryFlowView(_model.Factory, _hints, new FlowActions
            {
                Select = id => { _model.Factory.Select(id); _model.Cadence.Force(); },
                Chain = key => { _model.Factory.SelectChain(key); _model.Cadence.Force(); },
                Toggle = () => { _model.Factory.ToggleSelected(Game); _model.Cadence.Force(); },
                Expand = () => { _model.Factory.ExpandSelected(Game); _model.Cadence.Force(); },
                Maintain = () => { _model.Factory.MaintainSelected(Game); _model.Cadence.Force(); },
            });
            var diagnostics = new DiagnosticsView(_model.Diagnostics, _hints, key => { DiagnosticsModel.Apply(Game, key); _model.Cadence.Force(); });
            var directorate = new DirectorateView(_model.Directorate, _hints, new DirectorateActions
            {
                SetDelegation = (d, on) => { DirectorateModel.SetDelegation(Game, d, on); _model.Cadence.Force(); },
                CycleCoverage = () => { DirectorateModel.CycleCoverage(Game, _model.Directorate.CoverageHours); _model.Cadence.Force(); },
                CancelAcopio = () => { DirectorateModel.CancelAcopio(Game); _model.Cadence.Force(); },
                CancelCommission = () => { DirectorateModel.CancelCommission(Game); _model.Cadence.Force(); },
            });
            _industryPage = new IndustryPageView(_model.Industry, _hints, OrderManual, CancelManual, planner, lines, power, fuel, workshop, recycling, plants, factory,
                () => _model.Factory.Shown, ShowFactory, diagnostics, directorate);
            var dock = new DockView(
                _model.Dock,
                _hints,
                () => { DockModel.ToggleActive(Game); _model.Cadence.Force(); },
                direction => { DockModel.StepEmptyTarget(Game, direction); _model.Cadence.Force(); },
                row => { DockModel.ToggleRule(Game, row); _model.Cadence.Force(); },
                (row, direction) => { DockModel.StepReserve(Game, row, direction); _model.Cadence.Force(); });
            var routes = new RouteMapView(
                _model.Routes,
                _hints,
                edge => { RouteMapModel.ToggleClosed(Game, edge); _model.Cadence.Force(); },
                edge => { RouteMapModel.Prioritize(Game, edge); _model.Cadence.Force(); },
                criterion => { RouteMapModel.SetCriterion(Game, criterion); _model.Cadence.Force(); });
            var fleet = new FleetView(
                _model.Fleet,
                _hints,
                type => { FleetModel.Order(Game, type); _model.Cadence.Force(); },
                order => { FleetModel.Cancel(Game, order); _model.Cadence.Force(); },
                unit => { FleetModel.Decommission(Game, unit); _model.Cadence.Force(); });
            var convoys = new ConvoyView(
                _model.Convoys,
                _hints,
                sector => { ConvoyModel.DispatchPallets(Game, sector); _model.Cadence.Force(); },
                sector => { ConvoyModel.DispatchFuel(Game, sector); _model.Cadence.Force(); },
                (pallets, steps) => { ConvoyModel.StepLoad(Game, _model.Convoys, pallets, steps); _model.Cadence.Force(); },
                sector => { ConvoyModel.DispatchManifest(Game, sector); _model.Cadence.Force(); },
                (row, steps) => { ConvoyModel.StepManifest(Game, row, steps); _model.Cadence.Force(); },
                row => { ConvoyModel.ManifestAll(Game, row); _model.Cadence.Force(); },
                () => { ConvoyModel.ClearManifest(Game); _model.Cadence.Force(); },
                () => { ConvoyModel.CyclePolicy(Game, _model.Convoys); _model.Cadence.Force(); },
                step => { ConvoyModel.StepEscorts(Game, _model.Convoys, step); _model.Cadence.Force(); },
                number => Inspect(InspectionTarget.Convoy, number.ToString(CultureInfo.InvariantCulture)));
            var depots = new DepotView(
                _model.Depots,
                _hints,
                new DepotActions
                {
                    Build = row => { DepotModel.Build(Game, row); _model.Cadence.Force(); },
                    SupplyPallets = row => { DepotModel.SupplyPallets(Game, row); _model.Cadence.Force(); },
                    SupplyFuel = row => { DepotModel.SupplyFuel(Game, row); _model.Cadence.Force(); },
                    Station = (row, kind) => { DepotModel.Station(Game, row, kind); _model.Cadence.Force(); },
                    Withdraw = (row, kind) => { DepotModel.Withdraw(Game, row, kind); _model.Cadence.Force(); },
                    DispatchPallets = (row, outpost) => { DepotModel.DispatchPallets(Game, row, outpost); _model.Cadence.Force(); },
                    DispatchFuel = (row, outpost) => { DepotModel.DispatchFuel(Game, row, outpost); _model.Cadence.Force(); },
                });
            var orders = new RouteOrderView(
                _model.Orders,
                _hints,
                new RouteOrderActions
                {
                    Create = () => { RouteOrderModel.Create(Game, _model.Orders); _model.Cadence.Force(); },
                    Configure = (row, setting, steps) => { RouteOrderModel.Configure(Game, row, setting, steps); _model.Cadence.Force(); },
                    Delete = row => { RouteOrderModel.Delete(Game, row); _model.Cadence.Force(); },
                    CycleOrigin = step => { _model.Orders.CycleOrigin(step); _model.Cadence.Force(); },
                    CycleTarget = step => { _model.Orders.CycleTarget(step); _model.Cadence.Force(); },
                    ToggleKind = () => { _model.Orders.ToggleKind(); _model.Cadence.Force(); },
                    ToggleTrigger = () => { _model.Orders.ToggleTrigger(); _model.Cadence.Force(); },
                });
            var air = new AirliftView(
                _model.Air,
                _hints,
                new AirliftActions
                {
                    Launch = (row, mode) => { AirliftModel.Launch(Game, row, mode); _model.Cadence.Force(); },
                    CyclePolicy = () => { AirliftModel.CyclePolicy(Game, _model.Air); _model.Cadence.Force(); },
                });
            var repair = new RepairView(
                _model.Repair,
                _hints,
                new RepairActions
                {
                    Send = row => { RepairModel.Send(Game, row); _model.Cadence.Force(); },
                    Withdraw = row => { RepairModel.Withdraw(Game, row); _model.Cadence.Force(); },
                    Promote = row => { RepairModel.Promote(Game, row); _model.Cadence.Force(); },
                    CyclePolicy = () => { RepairModel.CyclePolicy(Game, _model.Repair); _model.Cadence.Force(); },
                    ToggleServices = () => { RepairModel.ToggleServices(Game, _model.Repair); _model.Cadence.Force(); },
                });
            var works = new RoadWorksView(
                _model.Works,
                _hints,
                new RoadWorksActions
                {
                    Order = row => { RoadWorksModel.Order(Game, row); _model.Cadence.Force(); },
                    Cancel = row => { RoadWorksModel.Cancel(Game, row); _model.Cadence.Force(); },
                    Prioritize = row => { RoadWorksModel.Prioritize(Game, row); _model.Cadence.Force(); },
                });
            var salvage = new SalvageView(
                _model.Salvage,
                _hints,
                new SalvageActions
                {
                    Dispatch = row => { SalvageModel.Dispatch(Game, row); _model.Cadence.Force(); },
                    Discard = row => { SalvageModel.Discard(Game, row); _model.Cadence.Force(); },
                    Recall = row => { SalvageModel.Recall(Game, row); _model.Cadence.Force(); },
                    CyclePolicy = () => { SalvageModel.CyclePolicy(Game, _model.Salvage); _model.Cadence.Force(); },
                });
            var transit = new TransitRadioView(
                _model.TransitRadio,
                _hints,
                new TransitRadioActions
                {
                    Request = row => { TransitRadioModel.Request(Game, row); _model.Cadence.Force(); },
                    Install = row => { TransitRadioModel.Install(Game, row); _model.Cadence.Force(); },
                    CycleCadence = () => { TransitRadioModel.CycleCadence(Game, _model.TransitRadio); _model.Cadence.Force(); },
                });
            var chain = new SupplyChainView(
                _model.Chain,
                _hints,
                new SupplyChainActions
                {
                    ToggleDelegation = row => { SupplyChainModel.ToggleDelegation(Game, row); _model.Cadence.Force(); },
                    RequestReport = () => { SupplyChainModel.RequestReport(Game, _model.Chain); _model.Cadence.Force(); },
                });
            _logisticsPage = new LogisticsPageView(_model.Warehouses, _hints, CyclePriority, StepLimit, ClearLimit, StepSection, dock, routes, fleet, convoys, depots, orders, air, repair,
                works, salvage, transit, chain);
            _mapPage = new MapPageView(
                _model.Map,
                _hints,
                new MapActions
                {
                    Pallets = () => { LogisticsMapModel.DispatchPallets(Game, _model.Map); _model.Cadence.Force(); },
                    Fuel = () => { LogisticsMapModel.DispatchFuel(Game, _model.Map); _model.Cadence.Force(); },
                    Land = () => { LogisticsMapModel.Fly(Game, _model.Map, AirMode.Land); _model.Cadence.Force(); },
                    Drop = () => { LogisticsMapModel.Fly(Game, _model.Map, AirMode.Drop); _model.Cadence.Force(); },
                    ToggleRoute = () => { LogisticsMapModel.ToggleRoute(Game, _model.Map); _model.Cadence.Force(); },
                    Prioritize = () => { LogisticsMapModel.Prioritize(Game, _model.Map); _model.Cadence.Force(); },
                    Work = () => { LogisticsMapModel.Work(Game, _model.Map); _model.Cadence.Force(); },
                    Salvage = () => { LogisticsMapModel.Recover(Game, _model.Map); _model.Cadence.Force(); },
                    Inspect = id => Inspect(InspectionTarget.Convoy, id),
                    Changed = () => _model.Cadence.Force(),
                });
            _frontPage = new FrontPageView(
                _model.Front,
                _hints,
                new FrontActions
                {
                    Select = row => { _model.Front.Select(row.Id); _model.Cadence.Force(); },
                    SetPosture = (row, posture) => { PerimeterModel.SetPosture(Game, row, posture); _model.Cadence.Force(); },
                    ToggleAuto = row => { PerimeterModel.ToggleAuto(Game, row); _model.Cadence.Force(); },
                    Order = row => { PerimeterModel.Order(Game, row); _model.Cadence.Force(); },
                    Cancel = row => { PerimeterModel.Cancel(Game, row); _model.Cadence.Force(); },
                    FormSquad = row => { GarrisonPanel.Form(Game, _model.Front.Garrison, row); _model.Cadence.Force(); },
                    Redeploy = (row, approach) => { GarrisonPanel.Redeploy(Game, row, approach); _model.Cadence.Force(); },
                    Withdraw = row => { GarrisonPanel.Withdraw(Game, row); _model.Cadence.Force(); },
                    Replace = () => { GarrisonPanel.Replace(Game, _model.Front.Garrison); _model.Cadence.Force(); },
                    ToggleAutoReplace = () => { GarrisonPanel.ToggleAuto(Game, _model.Front.Garrison); _model.Cadence.Force(); },
                    TogglePriority = () => { GarrisonPanel.TogglePriority(Game, _model.Front.Garrison); _model.Cadence.Force(); },
                    SetPlan = plan => { ThreatPanel.SetPlan(Game, plan); _model.Cadence.Force(); },
                    SelectRecoveryPlan = row => { _model.Front.Recovery.SelectPlan(row.Id); _model.Cadence.Force(); },
                    AddToForce = row => { _model.Front.Recovery.Add(row.Id); _model.Cadence.Force(); },
                    RemoveFromForce = row => { _model.Front.Recovery.Remove(row.Id); _model.Cadence.Force(); },
                    SuggestForce = () => { _model.Front.Recovery.Suggest(); _model.Cadence.Force(); },
                    OrderRecapture = () => { RecoveryPanel.Order(Game, _model.Front.Recovery); _model.Cadence.Force(); },
                    CancelRecapture = () => { RecoveryPanel.Cancel(Game, _model.Front.Recovery); _model.Cadence.Force(); },
                    SelectFireMission = row => { _model.Front.FireSupport.SelectMission(row.Id); _model.Cadence.Force(); },
                    SelectFireSource = row => { _model.Front.FireSupport.SelectSource(row.Id); _model.Cadence.Force(); },
                    OrderFireMission = () => { FireSupportPanel.Order(Game, _model.Front.FireSupport); _model.Cadence.Force(); },
                    CancelFireMission = row => { FireSupportPanel.Cancel(Game, row); _model.Cadence.Force(); },
                    ToggleFirePlan = () => { FireSupportPanel.TogglePlan(Game, _model.Front.FireSupport); _model.Cadence.Force(); },
                    RestSquad = row => { FatiguePanel.Rest(Game, row); _model.Cadence.Force(); },
                    ReturnSquad = row => { FatiguePanel.Return(Game, row); _model.Cadence.Force(); },
                    RelieveSquad = row => { FatiguePanel.Relieve(Game, row); _model.Cadence.Force(); },
                    ToggleRotation = () => { FatiguePanel.ToggleRotation(Game, _model.Front.Fatigue); _model.Cadence.Force(); },
                    SetExploitation = row => { StrategicPanel.SetExploitation(Game, _model.Front.Strategic, row); _model.Cadence.Force(); },
                    OrderEvacuation = row => { EvacuationPanel.Order(Game, _model.Front.Evacuation, row); _model.Cadence.Force(); },
                    SuspendEvacuation = () => { EvacuationPanel.Suspend(Game, _model.Front.Evacuation); _model.Cadence.Force(); },
                    OrderRecon = row => { ReconPanel.Order(Game, _model.Front.Recon, row); _model.Cadence.Force(); },
                    ToggleReconPlan = row => { ReconPanel.TogglePlan(Game, _model.Front.Recon, row); _model.Cadence.Force(); },
                    RecallRecon = row => { ReconPanel.Recall(Game, _model.Front.Recon, row); _model.Cadence.Force(); },
                    ToggleDelegation = row => { FrontOperationsPanel.Toggle(Game, _model.Front.Operations, row); _model.Cadence.Force(); },
                    ApproveProposal = row => { FrontOperationsPanel.Approve(Game, _model.Front.Operations, row); _model.Cadence.Force(); },
                    DeclineProposal = row => { FrontOperationsPanel.Decline(Game, _model.Front.Operations, row); _model.Cadence.Force(); },
                    RequestOperationsReport = () => { FrontOperationsPanel.RequestReport(Game, _model.Front.Operations); _model.Cadence.Force(); },
                    Resupply = (card, means) => { FrontMonitorPanel.Resupply(Game, _model.Front.Monitor, card, means); _model.Cadence.Force(); },
                    ResupplyAlerted = () => { FrontMonitorPanel.ResupplyAlerted(Game, _model.Front.Monitor); _model.Cadence.Force(); },
                    ToggleMonitorSort = () => { _model.Front.Monitor.ToggleSort(); _model.Cadence.Force(); },
                    Inspect = id => Inspect(InspectionTarget.Sector, id),
                    OpenSector = card => { _model.Front.Select(card.Id); _model.Cadence.Force(); },
                });
            _personnelPage = new PersonnelPageView(
                _model.Personnel,
                _model.Cadre,
                _hints,
                new PersonnelActions
                {
                    Request = row => { PersonnelModel.Request(Game, row); _model.Cadence.Force(); },
                    RequestSeasoned = row => { PersonnelModel.RequestSeasoned(Game, row); _model.Cadence.Force(); },
                    ToggleInstruction = row => { PersonnelModel.ToggleInstruction(Game, row); _model.Cadence.Force(); },
                    Discharge = row => { PersonnelModel.Discharge(Game, row); _model.Cadence.Force(); },
                    TogglePriority = row => { PersonnelModel.TogglePriority(Game, row); _model.Cadence.Force(); },
                    Retrain = (from, to) => { PersonnelModel.Retrain(Game, from, to); _model.Cadence.Force(); },
                    SetOrder = level => { PersonnelModel.SetOrder(Game, level); _model.Cadence.Force(); },
                    Cancel = row => { PersonnelModel.Cancel(Game, row); _model.Cadence.Force(); },
                    Morale = new MoraleActions
                    {
                        ToggleMess = row => { MoraleModel.ToggleMess(Game, row); _model.Cadence.Force(); },
                        SetAllMess = on => { MoraleModel.SetAll(Game, on); _model.Cadence.Force(); },
                    },
                    Cadre = new CadreActions
                    {
                        Designate = row =>
                        {
                            CadreModel.Designate(Game, row);
                            _model.Cadre.Feedback = "ORDEN CURSADA: " + (row.Designated ? "RETIRAR LA DESIGNACIÓN DE " : "DESIGNAR PARA EL CUADRO A ") + row.Name + ".";
                            _model.Cadence.Force();
                        },
                    },
                });
            _researchPage = new ResearchPageView(
                _model.Research,
                _hints,
                new ResearchActions
                {
                    Open = row => { ResearchModel.Open(Game, row); _model.Cadence.Force(); },
                    Cancel = row => { ResearchModel.Cancel(Game, row); _model.Cadence.Force(); },
                    Prioritize = row => { ResearchModel.Prioritize(Game, row); _model.Cadence.Force(); },
                });
            _doctrinePage = new DoctrinePageView(
                _model.Doctrine,
                _model.Tree,
                _model.Board,
                _hints,
                new DoctrineActions
                {
                    Draft = row =>
                    {
                        DraftDoctrineCommand c = DoctrineModel.Draft(Game, row);
                        _model.Doctrine.Feedback = c != null ? "ORDEN CURSADA: REDACTAR " + row.Code + "." : string.Empty;
                        _model.Cadence.Force();
                    },
                    Suspend = () =>
                    {
                        DoctrineModel.Suspend(Game);
                        _model.Doctrine.Feedback = "ORDEN CURSADA: SUSPENDER LA REDACCIÓN.";
                        _model.Cadence.Force();
                    },
                    Adopt = row =>
                    {
                        AdoptDoctrineNodeCommand c = DoctrineTreeModel.Adopt(Game, row);
                        _model.Tree.Feedback = c != null ? "ORDEN CURSADA: ADOPTAR " + row.Name + " R" + (row.Rank + 1) + "." : string.Empty;
                        _model.Cadence.Force();
                    },
                    FollowBoard = () =>
                    {
                        string title = _model.Board.RecommendationTitle;
                        FollowBoardRecommendationCommand c = DoctrineBoardModel.Follow(Game, _model.Board);
                        _model.Board.Feedback = c != null ? "ORDEN CURSADA: " + title + "." : string.Empty;
                        _model.Cadence.Force();
                    },
                });
            _honoursPage = new HonoursPageView(
                _model.Honours,
                _hints,
                (row, action) =>
                {
                    HonourOrderCommand c = HonoursModel.Order(Game, row, action);
                    _model.Honours.Feedback = c != null ? "ORDEN CURSADA: " + Verb(action, row.Held) + " " + row.Abbr + " PARA " + row.Name + "." : string.Empty;
                    _model.Cadence.Force();
                });
            _trendsPage = new TrendsPageView(_model.Trends, _hints, () => { _model.Cadence.Force(); });
            _placeholder = Ui.Box("locked");
            _placeholder.Add(Ui.Text("SECCIÓN SIN DESPLEGAR", "locked__title"));
            _placeholderReason = Ui.Text(string.Empty, "locked__reason");
            _placeholder.Add(_placeholderReason);

            _standby = Ui.Box("locked", "standby");
            _standby.style.position = Position.Absolute;
            _standby.style.left = 0;
            _standby.style.top = 0;
            _standby.style.right = 0;
            _standby.style.bottom = 0;
            _standby.Add(Ui.Text(GameVersion.Codename, "locked__title"));
            _standbyText = Ui.Text("ESTABLECIENDO ENLACE CON EL NÚCLEO", "locked__reason");
            _standby.Add(_standbyText);
            _settingsView = new SettingsOverlayView(_model.Settings, new SettingsActions
            {
                Close = () => { _model.Settings.Hide(); },
                Select = section => { _model.Settings.Select(section); RefreshSettingsPanel(); },
                Step = (id, dir) => { if (Settings != null) _model.Settings.Step(Settings, id, dir); ApplySettings(); RefreshSettingsPanel(); },
                Capture = id => { if (Settings != null) _model.Settings.BeginCapture(Settings, id); RefreshSettingsPanel(); },
                Reset = id => { if (Settings != null) _model.Settings.Reset(Settings, id); ApplySettings(); RefreshSettingsPanel(); },
                ResetSection = () => { if (Settings != null) _model.Settings.ResetSection(Settings); ApplySettings(); RefreshSettingsPanel(); },
                ResetAll = () => { if (Settings != null) _model.Settings.ResetAll(Settings); ApplySettings(); RefreshSettingsPanel(); },
            });
            _helpView = new HelpOverlayView(_model.Help, new HelpActions
            {
                Close = () => _model.Help.Hide(),
                OpenTrend = series =>
                {
                    // 0.0.75: la serie del término pasa a la gráfica de TENDENCIAS y el panel se cierra.
                    _model.Trends.Select(series);
                    _model.Help.Hide();
                    SelectTab(CommandTab.Trends);
                },
                OpenRadio = sequence =>
                {
                    _model.Radio.Select(sequence);
                    _model.Help.Hide();
                },
            });
            root.Add(_settingsView.Root);
            root.Add(_helpView.Root);

            // 0.0.77: bandeja de avisos desplegada bajo la barra superior.
            _noticeView = new NoticeTrayView(_model.Notices, _hints, SelectTab);
            root.Add(_noticeView.Root);

            // 0.0.85: ficha técnica de línea, convoy o sector sobre la consola.
            _inspectionView = new InspectionOverlayView(_model.Inspection, _hints, delta =>
            {
                _model.Inspection.Step(Game, delta);
                _model.Cadence.Force();
            });
            root.Add(_inspectionView.Root);

            // 0.0.78: paleta de órdenes sobre la consola.
            _paletteView = new CommandPaletteView(_model.Palette, _hints, ExecutePaletteRow);
            root.Add(_paletteView.Root);

            // 0.0.95: escenario de campaña y orden de operaciones, sobre la consola y bajo el parte de ausencia.
            _scenarioView = new ScenarioOverlayView(_model.Scenario, _hints, id => _model.Scenario.Select(id), ConfirmScenario, CloseScenario);
            root.Add(_scenarioView.Root);

            // 0.0.92: parte de ausencia y avance de su cómputo, por encima de todo salvo el aviso de enlace.
            _absenceView = new AbsenceOverlayView(_model.Absence, _hints, AssumeCommand);
            root.Add(_absenceView.Root);
            root.Add(_standby);

            if (docRoot.panel != null)
            {
                docRoot.panel.visualTree.RegisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);
            }

            _built = true;
        }

        private static void ApplyFont(VisualElement root)
        {
            Font font = Resources.Load<Font>(FontPath);
            if (font == null)
            {
                Debug.LogWarning("[RETAGUARDIA] Fuente monoespaciada no encontrada en Resources/" + FontPath + ". Se usa la fuente integrada.");
                font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }

            if (font != null) root.style.unityFontDefinition = FontDefinition.FromFont(font);
        }

        private static GameManager Game
        {
            get
            {
                GameManagerHost host = GameManagerHost.Instance;
                return host != null ? host.Game : null;
            }
        }

        private void Update()
        {
            // 0.0.79: el coste de la consola en cada cuadro va al monitor de rendimiento del núcleo.
            _frameWatch.Restart();
            GameManager measured = UpdateConsole();
            _frameWatch.Stop();
            if (measured != null) measured.Performance.NoteInterface(_frameWatch.Elapsed.TotalMilliseconds);
        }

        /// <summary>Actualización de la consola en el cuadro; devuelve el núcleo atendido (o null).</summary>
        private GameManager UpdateConsole()
        {
            if (_document == null || _document.rootVisualElement == null) return null;
            if (!_built) Build();
            UpdateLayout();

            GameManagerHost host = GameManagerHost.Instance;
            GameManager game = host != null ? host.Game : null;
            bool online = game != null;
            _standby.style.display = online ? DisplayStyle.None : DisplayStyle.Flex;
            if (!online)
            {
                Ui.SetText(_standbyText, host != null && !host.enabled
                    ? "NÚCLEO FUERA DE SERVICIO. CONSULTE LA CONSOLA DEL EDITOR"
                    : "ESTABLECIENDO ENLACE CON EL NÚCLEO");
                return null;
            }

            if (_boundGame != null && !ReferenceEquals(game, _boundGame))
            {
                // 0.0.60: tras el repliegue estratégico el núcleo es otro; la consola se rehace sobre la campaña nueva.
                _boundGame = game;
                Rebuild();
                return game;
            }

            _boundGame = game;
            ApplySettings();

            // 0.0.92: mientras se computa la ausencia, solo el avance; al cerrarse, el parte hasta que el mando lo asume.
            _model.Absence.Refresh(host.CatchUp, host.Absence);
            _absenceView.Refresh();
            if (_model.Absence.Computing)
            {
                if (_audio != null) _audio.Director.Skip(game.Log);
                return game;
            }

            // 0.0.95: una campaña sin ningún ciclo espera la elección del escenario; el panel no se cierra hasta fijarlo.
            if (host.AwaitingScenario && !(_model.Scenario.Open && _model.Scenario.Mode == ScenarioChoice.Opening))
            {
                _model.Scenario.Show(ScenarioChoice.Opening, string.Empty);
            }
            else if (!host.AwaitingScenario && _model.Scenario.Open && _model.Scenario.Mode == ScenarioChoice.Opening)
            {
                _model.Scenario.Hide();
            }

            if (_model.Scenario.Open) _model.Scenario.Refresh(game);
            _scenarioView.Refresh();

            _model.RefreshFast(game);
            _topBar.RefreshFast(_model.Clock);
            _alertBanner.Refresh();
            if (_audio != null)
            {
                _audio.Director.Update(Time.unscaledDeltaTime, game.Log, game.CurrentTime.TotalSeconds, _model.Alerts, Settings);
                _audio.Apply();
            }

            _radio.Refresh();

            // 0.0.82: respuesta de emergencia en el cuadro: sacudida y filo de la radio, pulso de la banda y destaque de
            // los sectores rojos en la página a la vista (todo en fase, con el tiempo real del cuadro).
            EmergencyFeedback emergency = _model.Emergency;
            emergency.Step(Time.unscaledDeltaTime);
            _radio.Animate(emergency);
            _alertBanner.Animate(emergency);
            if (_shownTab == CommandTab.Archive)
            {
                _model.Transfer.Refresh(game, host.Saves, Time.unscaledTimeAsDouble);
                _archivePage.RefreshTransfer();
            }

            if (_shownTab == CommandTab.Front) _frontPage.Animate(emergency);
            else if (_shownTab == CommandTab.Map) _mapPage.Pulse(emergency);
            if (_model.Settings.Open)
            {
                CommandSettings s = Settings;
                SettingsService store = host.SettingsStore;
                if (s != null && (s.Revision != _shownSettings || (store != null && store.Saves != _shownSettingsSaves))) RefreshSettingsPanel();
            }

            if (_model.Settings.Open && _model.Settings.Section == SettingSection.Audio && _audio != null && Time.unscaledTime >= _nextAudioNote)
            {
                _nextAudioNote = Time.unscaledTime + 1f;
                string note = _audio.Director.Summary();
                if (note != _model.Settings.AudioNote)
                {
                    _model.Settings.AudioNote = note;
                    RefreshSettingsPanel();
                }
            }

            _settingsView.Refresh();
            if (_model.Help.Open) _model.Help.Refresh(game);
            _helpView.Refresh();

            // 0.0.76: hechos de consola para la instrucción inicial; el avance se archiva en cuanto cambia.
            _model.ObserveConsole(game.Speed);
            _instructionView.Refresh();
            _noticeView.Refresh();
            _inspectionView.Refresh();
            _topBar.RefreshNotices();
            _model.Palette.Refresh(game, Settings);
            _paletteView.Refresh();
            if (_model.Instruction.Record.Dirty && GameManagerHost.Instance != null) GameManagerHost.Instance.SaveInstruction();

            if (_shownTab == CommandTab.Industry) _industryPage.RefreshBars();

            // 0.0.79: refresco lento a la cadencia de AJUSTES · RENDIMIENTO y solo con ciclos nuevos o por petición.
            if (_model.Cadence.Due(Time.unscaledTimeAsDouble, game.Engine.CompletedTicks))
            {
                _model.RefreshSlow(game, host.Saves, host.LastLoad);
                _topBar.RefreshSlow(_model.TopBar);
                _tabs.Refresh();
                ShowSelectedPage();
                RefreshPage();
                _hints.Refresh();
            }

            if (_model.Settings.Open && _model.Settings.Section == SettingSection.Performance
                && _model.Performance.Refresh(game, _model.Cadence, Time.unscaledTimeAsDouble))
            {
                _model.Settings.PerformanceNote = _model.Performance.Note;
                RefreshSettingsPanel();
            }

            return game;
        }

        private void ShowSelectedPage()
        {
            CommandTab tab = _model.Tabs.Selected;
            if (tab == _shownTab && _shownTabsRevision == _model.Tabs.Revision) return;
            _shownTab = tab;
            _shownTabsRevision = _model.Tabs.Revision;
            _pageHost.Clear();
            switch (tab)
            {
                case CommandTab.Command:
                    _pageHost.Add(_commandPage.Root);
                    break;
                case CommandTab.Archive:
                    _pageHost.Add(_archivePage.Root);
                    ListExports();
                    break;
                case CommandTab.Industry:
                    _pageHost.Add(_industryPage.Root);
                    break;
                case CommandTab.Logistics:
                    _pageHost.Add(_logisticsPage.Root);
                    break;
                case CommandTab.Map:
                    _pageHost.Add(_mapPage.Root);
                    break;
                case CommandTab.Front:
                    _pageHost.Add(_frontPage.Root);
                    break;
                case CommandTab.Personnel:
                    _pageHost.Add(_personnelPage.Root);
                    break;
                case CommandTab.Research:
                    _pageHost.Add(_researchPage.Root);
                    break;
                case CommandTab.Doctrine:
                    _pageHost.Add(_doctrinePage.Root);
                    break;
                case CommandTab.Honours:
                    _pageHost.Add(_honoursPage.Root);
                    break;
                case CommandTab.Trends:
                    _pageHost.Add(_trendsPage.Root);
                    break;
                default:
                    Ui.SetText(_placeholderReason, _model.Tabs.Get(tab).Label + ": " + _model.Tabs.Get(tab).LockedReason);
                    _pageHost.Add(_placeholder);
                    break;
            }
        }

        private static string Verb(HonourAction action, bool held)
        {
            switch (action)
            {
                case HonourAction.Award: return "CONCEDER LA";
                case HonourAction.Hold: return held ? "LEVANTAR LA RESERVA DE LA" : "RESERVAR LA PROPUESTA DE";
                default: return "DESESTIMAR LA PROPUESTA DE";
            }
        }

        private void RefreshPage()
        {
            switch (_shownTab)
            {
                case CommandTab.Command:
                    _commandPage.Refresh();
                    break;
                case CommandTab.Archive:
                    _archivePage.Refresh();
                    break;
                case CommandTab.Industry:
                    _industryPage.Refresh();
                    break;
                case CommandTab.Logistics:
                    _logisticsPage.Refresh();
                    break;
                case CommandTab.Map:
                    _mapPage.Refresh();
                    break;
                case CommandTab.Front:
                    _frontPage.Refresh();
                    break;
                case CommandTab.Personnel:
                    _personnelPage.Refresh();
                    break;
                case CommandTab.Research:
                    _researchPage.Refresh();
                    break;
                case CommandTab.Doctrine:
                    _doctrinePage.Refresh();
                    break;
                case CommandTab.Honours:
                    _honoursPage.Refresh();
                    break;
                case CommandTab.Trends:
                    _trendsPage.Refresh();
                    break;
            }
        }

        private void ShowFactory(bool shown)
        {
            _model.Factory.Shown = shown;
            _model.Cadence.Force();
        }

        private void SelectTab(CommandTab tab)
        {
            if (_model.Tabs.Select(tab)) _model.Cadence.Force();
        }

        private void Purchase(string upgradeId)
        {
            CommandPanelModel.Purchase(Game, upgradeId);
            _model.Cadence.Force();
        }

        private void OrderManual(string recipeId, int cycles)
        {
            IndustryPanelModel.Order(Game, recipeId, cycles);
            _model.Cadence.Force();
        }

        private void CancelManual(string recipeId)
        {
            IndustryPanelModel.Cancel(Game, recipeId);
            _model.Cadence.Force();
        }

        private void SelectPlanTarget(string itemKey)
        {
            _model.Planner.Select(itemKey);
            _model.Cadence.Force();
        }

        private void SetPlanMultiplier(int multiplier)
        {
            _model.Planner.SetMultiplier(multiplier);
            _model.Cadence.Force();
        }

        private void OrderPlan()
        {
            PlannerModel.Order(Game, _model.Planner.SelectedKey, _model.Planner.Amount);
            _model.Cadence.Force();
        }

        private void OrderBox(string boxKey)
        {
            ProductionDashboardModel.OrderBox(Game, boxKey);
            _model.Cadence.Force();
        }

        private void CancelChain(int serial)
        {
            PlannerModel.CancelChain(Game, serial);
            _model.Cadence.Force();
        }

        private void CyclePriority(StoredItemRow row)
        {
            WarehouseModel.SetPriority(Game, row.ItemKey, WarehouseModel.NextPriority(row.Priority));
            _model.Cadence.Force();
        }

        private void StepLimit(StoredItemRow row, int direction)
        {
            WarehouseModel.SetLimit(Game, row.ItemKey, WarehouseModel.SteppedLimit(row, direction));
            _model.Cadence.Force();
        }

        private void StepSection(StoredItemRow row, int direction)
        {
            WarehouseModel.SetSection(Game, row.ItemKey, WarehouseModel.SteppedSection(row, direction));
            _model.Cadence.Force();
        }

        private void ClearLimit(StoredItemRow row)
        {
            WarehouseModel.SetLimit(Game, row.ItemKey, double.PositiveInfinity);
            _model.Cadence.Force();
        }

        /// <summary>Segundo paso del repliegue: lo ejecuta el anfitrión del núcleo; la consola se rehace en el siguiente fotograma.</summary>
        /// <summary>Orden del panel de escenario según su modo (0.0.95).</summary>
        private void ConfirmScenario()
        {
            GameManagerHost host = GameManagerHost.Instance;
            ScenarioModel m = _model.Scenario;
            if (host == null || !m.Open) return;
            string detail;
            switch (m.Mode)
            {
                case ScenarioChoice.Opening:
                    if (host.ConfirmScenario(m.SelectedId, out detail)) m.Hide();
                    else m.SetFeedback("ELECCIÓN NO EJECUTADA: " + detail);
                    break;
                case ScenarioChoice.Regroup:
                    _model.Prestige.NextScenarioId = m.SelectedId;
                    m.Hide();
                    break;
                case ScenarioChoice.NewCampaign:
                    if (!m.Armed)
                    {
                        m.Arm(true);
                        break;
                    }

                    // Con éxito el núcleo es otro y la consola se rehace sobre la campaña nueva.
                    if (!host.NewCampaign(m.SelectedId, out detail)) m.SetFeedback("CAMPAÑA NUEVA NO EJECUTADA: " + detail);
                    m.Arm(false);
                    break;
                default:
                    m.Hide();
                    break;
            }

            _model.Cadence.Force();
        }

        private void CloseScenario()
        {
            if (_model.Scenario.Mode == ScenarioChoice.Opening) return;
            _model.Scenario.Hide();
            _model.Cadence.Force();
        }

        private void ConfirmRegroup()
        {
            GameManagerHost host = GameManagerHost.Instance;
            string detail = "REPLIEGUE NO DISPONIBLE";
            bool executed = host != null && host.Regroup(string.IsNullOrEmpty(_model.Prestige.NextScenarioId) ? null : _model.Prestige.NextScenarioId, out detail);
            _model.Prestige.Feedback = executed ? string.Empty : "REPLIEGUE NO EJECUTADO: " + detail;
            _model.Cadence.Force();
        }

        /// <summary>Descarta la consola y su modelo y la vuelve a montar sobre el núcleo en curso.</summary>
        private void Rebuild()
        {
            VisualElement docRoot = _document.rootVisualElement;
            if (docRoot.panel != null) docRoot.panel.visualTree.UnregisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);
            docRoot.Clear();
            _model = new CommandCenterModel();
            _shownTab = (CommandTab)(-1);
            _shownTabsRevision = -1;
            _model.Cadence.Force();
            _appliedSettings = -1;
            _shownSettings = -1;
            _built = false;
        }

        /// <summary>PALETA DE ÓRDENES (0.0.78): la abre sobre la consola, cerrando los paneles que la tapan, o la cierra.</summary>
        private void TogglePalette()
        {
            CommandPaletteModel palette = _model.Palette;
            if (palette.Open)
            {
                palette.Hide();
                return;
            }

            if (_model.Settings.Open) _model.Settings.Hide();
            if (_model.Help.Open) _model.Help.Hide();
            if (_model.Notices.Open) _model.Notices.SetOpen(false);
            palette.Show(Game, Settings);
        }

        /// <summary>Cursa una fila de la paleta: las de consola, por la misma vía que su atajo.</summary>
        private void ExecutePaletteRow(PaletteRow row)
        {
            PaletteOutcome outcome = _model.Palette.Execute(Game, row);
            if (outcome.Kind == PaletteOutcomeKind.Console)
            {
                if (outcome.Action == ShortcutAction.Factory && _model.Tabs.Selected != CommandTab.Industry) SelectTab(CommandTab.Industry);
                Perform(outcome.Action, outcome.Tab);
            }

            _model.Cadence.Force();
        }

        /// <summary>Teclas de la paleta abierta: ESC cierra, flechas eligen, INTRO cursa; el resto es del campo.</summary>
        private bool OfferPaletteKey(KeyCode code)
        {
            CommandPaletteModel palette = _model.Palette;
            switch (code)
            {
                case KeyCode.Escape: palette.Hide(); return true;
                case KeyCode.UpArrow: palette.Move(-1); return true;
                case KeyCode.DownArrow: palette.Move(1); return true;
                case KeyCode.PageUp: palette.Move(-8); return true;
                case KeyCode.PageDown: palette.Move(8); return true;
                case KeyCode.Return:
                case KeyCode.KeypadEnter:
                    ExecutePaletteRow(palette.SelectedRow);
                    return true;
                default: return false;
            }
        }

        /// <summary>FICHA TÉCNICA (0.0.85) de una unidad pedida desde su tarjeta o desde el mapa.</summary>
        private void Inspect(InspectionTarget target, string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            CloseForInspection();
            _model.Inspection.Show(target, key);
            _model.Inspection.Refresh(Game);
            _model.Cadence.Force();
        }

        /// <summary>Atajo y paleta: abre la ficha de la pestaña en curso o la cierra.</summary>
        /// <summary>El mando asume el parte de ausencia: el panel se retira y la consola vuelve a admitir órdenes (0.0.92).</summary>
        private void AssumeCommand()
        {
            if (_model.Absence.Computing) return;
            _model.Absence.Acknowledge();
            _model.Cadence.Force();
        }

        private void ToggleInspection()
        {
            if (!_model.Inspection.Open) CloseForInspection();
            string convoy = _model.Map.SelectionKind == MapSelectionKind.Convoy ? _model.Map.SelectionId : null;
            _model.Inspection.Toggle(Game, _model.Tabs.Selected, convoy, _model.Front.SelectedId);
            _model.Cadence.Force();
        }

        private void CloseForInspection()
        {
            if (_model.Settings.Open) _model.Settings.Hide();
            if (_model.Help.Open) _model.Help.Hide();
            if (_model.Notices.Open) _model.Notices.SetOpen(false);
        }

        private bool OfferInspectionKey(KeyCode code)
        {
            switch (code)
            {
                case KeyCode.Escape: _model.Inspection.Close(); return true;
                case KeyCode.LeftArrow: _model.Inspection.Step(Game, -1); _model.Cadence.Force(); return true;
                case KeyCode.RightArrow: _model.Inspection.Step(Game, 1); _model.Cadence.Force(); return true;
                default: return false;
            }
        }

        private void ToggleNotices()
        {
            _model.Notices.Toggle();
            if (!_model.Notices.Open) return;
            if (_model.Settings.Open) _model.Settings.Hide();
            if (_model.Help.Open) _model.Help.Hide();
            _model.Cadence.Force();
        }

        /// <summary>COPIAR CÓDIGO (0.0.83): código de la campaña en curso al portapapeles del sistema.</summary>
        private void CopyCampaignCode()
        {
            GameManagerHost host = GameManagerHost.Instance;
            string code = _model.Transfer.Export(Game, host != null ? host.Saves : null);
            if (code == null) return;
            GUIUtility.systemCopyBuffer = code;
            _model.Transfer.Copied();
        }

        /// <summary>EXPORTAR A ARCHIVO (0.0.83): hoja de campaña .rtg en la carpeta de exportación.</summary>
        private void WriteCampaignFile()
        {
            GameManagerHost host = GameManagerHost.Instance;
            if (host == null || host.Exports == null) return;
            if (_model.Transfer.Export(Game, host.Saves) == null) return;
            string name = null, error = null;
            try
            {
                name = host.Exports.Write(_model.Transfer.LastHeader, _model.Transfer.Sheet(), DateTime.UtcNow);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                error = ex.Message;
            }

            _model.Transfer.Written(name, error);
            ListExports();
        }

        private void OpenExportFolder()
        {
            GameManagerHost host = GameManagerHost.Instance;
            if (host == null || host.Exports == null) return;
            try
            {
                Directory.CreateDirectory(host.Exports.Directory);
                Application.OpenURL(new Uri(host.Exports.Directory).AbsoluteUri);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is UriFormatException)
            {
                Debug.LogWarning("[RETAGUARDIA] Carpeta de exportación no disponible: " + ex.Message);
            }

            ListExports();
        }

        /// <summary>Relee la carpeta de exportación (al abrir ARCHIVO, al escribir una hoja y al abrir la carpeta).</summary>
        private void ListExports()
        {
            GameManagerHost host = GameManagerHost.Instance;
            if (host == null || host.Exports == null) return;
            IReadOnlyList<CampaignFileEntry> files = null;
            try
            {
                files = host.Exports.List(TransferModel.MaxFiles);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Debug.LogWarning("[RETAGUARDIA] Carpeta de exportación ilegible: " + ex.Message);
            }

            _model.Transfer.SetFiles(host.Exports.Directory, files);
        }

        /// <summary>PEGAR CÓDIGO (0.0.83): examina el portapapeles sin tocar la campaña en curso.</summary>
        private void PasteCampaignCode()
        {
            _model.Transfer.Stage(GUIUtility.systemCopyBuffer, CampaignTransfer.Clipboard, Game);
        }

        private void ExamineCampaignFile(string name)
        {
            GameManagerHost host = GameManagerHost.Instance;
            if (host == null || host.Exports == null) return;
            string text = null, error;
            try
            {
                if (!host.Exports.TryRead(name, out text, out error)) text = null;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                error = ex.Message.ToUpperInvariant();
            }

            if (text == null) _model.Transfer.Refuse(name, error);
            else _model.Transfer.Stage(text, name, Game);
        }

        private void RecoverPreviousCampaign()
        {
            GameManagerHost host = GameManagerHost.Instance;
            string text;
            if (host == null || host.Saves == null || !host.Saves.TryReadPrevious(out text)) _model.Transfer.Refuse(TransferModel.PreviousSource, "SIN CAMPAÑA APARTADA");
            else _model.Transfer.Stage(text, TransferModel.PreviousSource, Game);
        }

        /// <summary>IMPORTAR en dos pasos: el primero arma; el segundo, en plazo, sustituye la campaña en curso.</summary>
        private void ConfirmImport()
        {
            if (!_model.Transfer.Confirm(Time.unscaledTimeAsDouble)) return;
            GameManagerHost host = GameManagerHost.Instance;
            string detail = "IMPORTACIÓN NO DISPONIBLE";
            bool executed = host != null && host.Import(_model.Transfer.Staged, out detail);
            if (!executed) _model.Transfer.Failed(detail);
            _model.Cadence.Force();
        }

        private void SaveNow()
        {
            GameManagerHost host = GameManagerHost.Instance;
            if (host != null) host.SaveNow();
            _model.Instruction.Note(InstructionFact.Save);
            _model.Cadence.Force();
        }

        private static CommandSettings Settings => GameManagerHost.Instance != null ? GameManagerHost.Instance.Settings : null;

        private static SettingsService SettingsStore => GameManagerHost.Instance != null ? GameManagerHost.Instance.SettingsStore : null;

        /// <summary>Tecla vigente de un atajo para las ayudas ("F12", "ESPACIO").</summary>
        private static string KeyLabel(string settingId)
        {
            CommandSettings s = Settings;
            return s != null && s.IndexOf(settingId) >= 0 ? SettingKeys.Label(s.GetText(settingId)) : string.Empty;
        }

        /// <summary>
        /// AYUDA Y GLOSARIO (0.0.75): abre sobre la pestaña a la vista y, como contexto, el parte seleccionado en la radio
        /// o, sin parte, la ayuda del elemento bajo el puntero; si ya estaba abierta, la cierra.
        /// </summary>
        private void ToggleHelp()
        {
            HelpModel help = _model.Help;
            if (help.Open)
            {
                help.Hide();
                return;
            }

            if (_model.Settings.Open) _model.Settings.Hide();
            help.Refresh(Game);
            RadioConsoleModel radio = _model.Radio;
            string hint = _hints != null ? _hints.Current : string.Empty;
            if (radio.HasSelection) help.OpenFor(_model.Tabs.Selected, radio.SelectedLine.Text, "EN EL PARTE #" + radio.Selected + ":");
            else help.OpenFor(_model.Tabs.Selected, hint, "EN LA AYUDA A LA VISTA:");
        }

        /// <summary>Ficha de un término desde la consola de radio.</summary>
        private void OpenHelpOn(GlossaryEntry entry)
        {
            if (entry == null) return;
            HelpModel help = _model.Help;
            if (_model.Settings.Open) _model.Settings.Hide();
            help.Refresh(Game);
            RadioConsoleModel radio = _model.Radio;
            help.OpenFor(_model.Tabs.Selected, radio.HasSelection ? radio.SelectedLine.Text : string.Empty, "EN EL PARTE #" + radio.Selected + ":");
            help.Select(entry);
        }

        private void ToggleSettings()
        {
            if (!_model.Settings.Open && _model.Help.Open) _model.Help.Hide();
            _model.Settings.Toggle();
            if (_model.Settings.Open) RefreshSettingsPanel();
        }

        private void RefreshSettingsPanel()
        {
            CommandSettings s = Settings;
            if (s == null) return;
            SettingsService store = SettingsStore;
            _model.Settings.Refresh(s, store);
            _shownSettings = s.Revision;
            _shownSettingsSaves = store != null ? store.Saves : -1;
        }

        private void MigrateMutePreference()
        {
            CommandSettings s = Settings;
            if (s == null || !PlayerPrefs.HasKey(MutePref)) return;
            SettingsService store = SettingsStore;
            if (store == null || store.Status == SettingsLoadStatus.Defaults) s.SetBool(SettingIds.Mute, PlayerPrefs.GetInt(MutePref, 0) == 1);
            PlayerPrefs.DeleteKey(MutePref);
        }

        /// <summary>
        /// Aplica los ajustes de mando a la consola al cambiar su revisión (0.0.71): escala, contraste, retícula, línea de
        /// ayuda, radio y alertas (por <see cref="SettingsBridge"/>), atajos y volúmenes.
        /// </summary>
        private void ApplySettings()
        {
            CommandSettings s = Settings;
            if (s == null || s.Revision == _appliedSettings) return;
            _appliedSettings = s.Revision;
            _model.Cadence.Force();
            // 0.0.84: la escala la da la disposición de pantalla (UpdateLayout); sin display.json, la escala pedida tal cual.
            if (_panelSettings != null && (_layout == null || _layout.IsEmpty)) _panelSettings.scale = Mathf.Clamp((float)s.GetNumber(SettingIds.Scale) / 100f, 0.5f, 2f);
            ApplyWindow(s);
            if (_root != null) Ui.Toggle(_root, "cc-root--contrast", s.GetBool(SettingIds.Contrast));
            if (_grid != null) _grid.style.display = s.GetBool(SettingIds.Grid) ? DisplayStyle.Flex : DisplayStyle.None;
            if (_hints != null) _hints.Enabled = s.GetBool(SettingIds.Hints);
            if (_mapPage != null) _mapPage.SetMotion(s.GetBool(SettingIds.Motion));
            SettingsBridge.Apply(s, _model);
            _shortcuts.Refresh(s);
            ApplyAudio();
        }

        /// <summary>
        /// Disposición de la consola (0.0.84): con la ventana, la escala pedida o las secciones cambiadas, la recalcula
        /// <see cref="ScreenLayout"/> y se aplica. Sin cambios no hace nada ni asigna memoria.
        /// </summary>
        private void UpdateLayout()
        {
            if (_layout == null)
            {
                GameManagerHost h = GameManagerHost.Instance;
                if (h == null || h.Catalog == null || !h.Catalog.HasDisplay) return;
                _layout = new ScreenLayout(h.Catalog.Display);
                if (_panelSettings != null) _panelSettings.scaleMode = PanelScaleMode.ConstantPixelSize;
            }

            CommandSettings s = Settings;
            int percent = s != null ? (int)Math.Round(s.GetNumber(SettingIds.Scale)) : 100;
            _layout.Update(Screen.width, Screen.height, percent, _model.Tabs.Tabs.Count);
            if (_layout.Current == null) return;
            if (_layoutRevision != _layout.Revision) ApplyLayout(_layout.Current);
            if (_layoutSolves != _layout.Solves)
            {
                _layoutSolves = _layout.Solves;
                RefreshDisplayNote();
            }
        }

        private void ApplyLayout(ScreenArrangement a)
        {
            _layoutRevision = _layout.Revision;
            if (_panelSettings != null) _panelSettings.scale = (float)a.Scale;
            bool side = a.Radio == RadioDock.Side;
            if (_main != null) _main.style.flexDirection = side ? FlexDirection.Row : FlexDirection.Column;
            if (_radio != null)
            {
                VisualElement r = _radio.Root;
                Ui.Toggle(r, "radio--side", side);
                if (side)
                {
                    r.style.width = (float)a.RadioSize;
                    r.style.height = new StyleLength(StyleKeyword.Auto);
                }
                else
                {
                    r.style.height = (float)a.RadioSize;
                    r.style.width = new StyleLength(StyleKeyword.Null);
                }
            }

            _tabs?.SetCompact(a.CompactTabs);
            _factoryView?.SetHeight((float)a.FrameHeight);
            if (_layer != null)
            {
                float gutter = (float)Math.Max(0, Math.Floor((a.LogicalWidth - a.ContentWidth) / 2));
                _layer.style.marginLeft = gutter;
                _layer.style.marginRight = gutter;
            }

            if (_root != null) Ui.Toggle(_root, "cc-root--below", a.BelowMinimum);
            _model.Cadence.Force();
        }

        private void RefreshDisplayNote()
        {
            ScreenArrangement a = _layout != null ? _layout.Current : null;
            string note = a == null ? string.Empty : a.Summary + "\n" + a.Detail + (_windowText.Length > 0 ? "\nVENTANA: " + _windowText + "." : string.Empty);
            if (note == _model.Settings.DisplayNote) return;
            _model.Settings.DisplayNote = note;
            if (_model.Settings.Open) RefreshSettingsPanel();
        }

        /// <summary>
        /// MODO DE VENTANA (0.0.84): al cambiar el ajuste, la medida de <see cref="WindowPlan"/> sobre el escritorio. Al
        /// arrancar solo corrige si la ventana no está en el modo elegido: respeta la medida a la que la dejó el operador.
        /// </summary>
        private void ApplyWindow(CommandSettings s)
        {
            string value = s.GetText(SettingIds.Window);
            if (value == _appliedWindow) return;
            bool first = _appliedWindow == null;
            _appliedWindow = value;
            GameManagerHost h = GameManagerHost.Instance;
            if (h == null || h.Catalog == null || !h.Catalog.HasDisplay) return;
            DisplayCatalog c = h.Catalog.Display;
            DisplayDefinition w = c.Window(value);
            if (w == null) return;
            Display display = Display.main;
            int dw = display != null && display.systemWidth > 0 ? display.systemWidth : Screen.currentResolution.width;
            int dh = display != null && display.systemHeight > 0 ? display.systemHeight : Screen.currentResolution.height;
            WindowPlan plan = WindowPlan.For(w, c.Frame, dw, dh);
            _windowText = plan.Text;
            if (Application.isEditor) _windowText += " (EN EL EDITOR NO SE APLICA)";
            else
            {
                bool fullNow = Screen.fullScreenMode != FullScreenMode.Windowed;
                if (!first || fullNow != plan.FullScreen)
                {
                    Screen.SetResolution(plan.Width, plan.Height, plan.FullScreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
                }
            }

            _layoutSolves = -1;
        }

        /// <summary>Atajo MODO DE VENTANA: siguiente opción del ajuste, aplicada y archivada como cualquier cambio de ajustes.</summary>
        private void CycleWindow()
        {
            CommandSettings s = Settings;
            if (s == null) return;
            if (s.Step(SettingIds.Window, 1) != SettingResult.Ok) return;
            ApplySettings();
            if (_model.Settings.Open) RefreshSettingsPanel();
        }

        private void ApplyAudio()
        {
            CommandSettings s = Settings;
            if (s == null) return;
            bool audible = _focused || s.GetBool(SettingIds.BackgroundSound);
            AudioListener.volume = audible ? s.Fraction(SettingIds.MasterVolume) : 0f;
        }

        private void OnApplicationFocus(bool focused)
        {
            _focused = focused;
            ApplyAudio();
        }

        private void OnKeyDown(KeyDownEvent evt)
        {
            if (evt.keyCode == KeyCode.None) return;
            // 0.0.92: con el parte de ausencia a la vista, ENTER lo asume y ninguna otra tecla llega a la consola.
            if (_model.Absence.Open)
            {
                if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter) AssumeCommand();
                evt.StopPropagation();
                return;
            }

            // 0.0.95: con la elección de escenario a la vista, ENTER da su orden y ESC la cierra (salvo al abrir la campaña).
            if (_model.Scenario.Open)
            {
                if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter) ConfirmScenario();
                else if (evt.keyCode == KeyCode.Escape) CloseScenario();
                evt.StopPropagation();
                return;
            }

            // 0.0.78: con la paleta abierta, sus teclas de navegación; las demás son del campo de búsqueda.
            if (_model.Palette.Open)
            {
                if (OfferPaletteKey(evt.keyCode)) evt.StopPropagation();
                return;
            }

            // 0.0.73: escribiendo en BUSCAR, las teclas son del campo y no de los atajos.
            if (_radio != null && _radio.Typing) return;
            // 0.0.85: con la ficha técnica abierta, ESC la cierra y las flechas pasan de unidad.
            if (_model.Inspection.Open && OfferInspectionKey(evt.keyCode))
            {
                evt.StopPropagation();
                return;
            }

            if (_helpView != null && _helpView.Typing) return;
            string key = evt.keyCode.ToString();
            CommandSettings settings = Settings;
            if (_model.Help.OfferKey(key))
            {
                evt.StopPropagation();
                return;
            }

            if (settings != null && _model.Settings.OfferKey(settings, key))
            {
                ApplySettings();
                RefreshSettingsPanel();
                evt.StopPropagation();
                return;
            }

            _shortcuts.Refresh(settings);
            if (!_shortcuts.TryGet(key, out Shortcut shortcut)) return;
            // Al cuadro siguiente se enfoca el campo: el carácter de la tecla pulsada no debe caer en él.
            if (shortcut.Action == ShortcutAction.Search || shortcut.Action == ShortcutAction.Palette) evt.StopPropagation();
            if (Perform(shortcut.Action, shortcut.Tab)) _model.Radio.AcknowledgeAlert();
        }

        /// <summary>Ejecuta una orden de consola: la de un atajo de teclado o la de una fila de la paleta (0.0.78).</summary>
        private bool Perform(ShortcutAction action, CommandTab tab)
        {
            switch (action)
            {
                case ShortcutAction.Tab: SelectTab(tab); break;
                case ShortcutAction.Factory:
                    if (_model.Tabs.Selected != CommandTab.Industry) return false;
                    ShowFactory(!_model.Factory.Shown);
                    break;
                case ShortcutAction.Pause: ClockModel.TogglePause(Game); break;
                case ShortcutAction.Speed1: ClockModel.SetSpeed(Game, SimSpeed.X1); break;
                case ShortcutAction.Speed2: ClockModel.SetSpeed(Game, SimSpeed.X2); break;
                case ShortcutAction.Speed4: ClockModel.SetSpeed(Game, SimSpeed.X4); break;
                case ShortcutAction.Acknowledge:
                    AlertBoardModel.AcknowledgeAll(Game);
                    _model.Instruction.Note(InstructionFact.Acknowledge);
                    _model.Cadence.Force();
                    break;
                case ShortcutAction.Save: SaveNow(); break;
                case ShortcutAction.Settings: ToggleSettings(); break;
                case ShortcutAction.Search: _radio.Root.schedule.Execute(_radio.FocusSearch); break;
                case ShortcutAction.Book: _radio.ToggleBook(); break;
                case ShortcutAction.Help: ToggleHelp(); break;
                case ShortcutAction.Instruction: _model.Instruction.Toggle(); _model.Cadence.Force(); break;
                case ShortcutAction.Notices: ToggleNotices(); break;
                case ShortcutAction.Palette: TogglePalette(); break;
                case ShortcutAction.Window: CycleWindow(); break;
                case ShortcutAction.Inspect: ToggleInspection(); break;
                default: return false;
            }

            return true;
        }
    }
}
