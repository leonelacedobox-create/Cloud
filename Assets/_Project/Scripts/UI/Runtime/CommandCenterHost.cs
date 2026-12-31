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

        [Tooltip("Refrescos por segundo de barra de recursos y páginas.")]
        [SerializeField] private float slowRefreshHz = 10f;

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
        private readonly ShortcutMap _shortcuts = new ShortcutMap();
        private VisualElement _root;
        private GridBackground _grid;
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
        private float _nextSlow;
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
                Acknowledge = n => { AlertBoardModel.Acknowledge(Game, n); _model.Instruction.Note(InstructionFact.Acknowledge); _nextSlow = 0f; },
                AcknowledgeAll = () => { AlertBoardModel.AcknowledgeAll(Game); _model.Instruction.Note(InstructionFact.Acknowledge); _nextSlow = 0f; },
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
                    _nextSlow = 0f;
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
            layer.Add(body);
            layer.Add(_radio.Root);

            var executive = new ExecutivePanelView(_model.Executive, _hints, row =>
            {
                ExecutiveOrderCommand c = ExecutiveModel.Order(Game, row);
                _model.Executive.Feedback = c == null ? string.Empty
                    : (c.Action == ExecutiveAction.Revoke ? "ORDEN CURSADA: REVOCAR " : "ORDEN CURSADA: ") + row.Abbr + " (" + row.Name + ").";
                _nextSlow = 0f;
            });
            var incidents = new IncidentPanelView(_model.Incidents, _hints, (row, option) =>
            {
                ResolveIncidentCommand c = IncidentModel.Order(Game, row, option);
                _model.Incidents.Feedback = c == null || row == null || option < 0 || option >= row.Options.Count ? string.Empty
                    : "ORDEN CURSADA SOBRE " + row.Code + ": " + row.Options[option].Text + ".";
                _nextSlow = 0f;
            });
            var staff = new HqStaffPanelView(_model.Staff, _hints, new HqStaffActions
            {
                Toggle = area => { _model.Staff.Toggle(Game, area); _nextSlow = 0f; },
                Approve = n => { _model.Staff.Approve(Game, n); _nextSlow = 0f; },
                Decline = n => { _model.Staff.Decline(Game, n); _nextSlow = 0f; },
            });
            _commandPage = new CommandPageView(_model.Command, _hints, Purchase, new DashboardView(_model.Dashboard, OrderBox), executive, incidents, staff);
            _archivePage = new ArchivePageView(_model.Archive, _model.Prestige, _model.Contracts, _hints, SaveNow, new PrestigeActions
            {
                Request = () => { PrestigeModel.Request(Game); _model.Prestige.Feedback = string.Empty; _nextSlow = 0f; },
                Withdraw = () => { PrestigeModel.Withdraw(Game); _model.Prestige.Feedback = string.Empty; _nextSlow = 0f; },
                Confirm = ConfirmRegroup,
            }, new ContractActions
            {
                Accept = id => { _model.Contracts.Accept(Game, id); _nextSlow = 0f; },
                Refuse = id => { _model.Contracts.Refuse(Game, id); _nextSlow = 0f; },
                Deliver = id => { _model.Contracts.Deliver(Game, id); _nextSlow = 0f; },
                Abandon = id => { _model.Contracts.Abandon(Game, id); _nextSlow = 0f; },
            });
            var planner = new PlannerView(_model.Planner, SelectPlanTarget, SetPlanMultiplier, OrderPlan, CancelChain);
            var lineActions = new LineActions
            {
                Build = id => { LinesModel.Build(Game, id); _nextSlow = 0f; },
                Commission = id => { DirectorateModel.Commission(Game, id); _nextSlow = 0f; },
                Expand = key => { LinesModel.Expand(Game, key); _nextSlow = 0f; },
                Retool = (key, recipe) => { LinesModel.Retool(Game, key, recipe); _nextSlow = 0f; },
                Toggle = key => { LinesModel.Toggle(Game, key); _nextSlow = 0f; },
                StepTarget = (key, dir) => { LinesModel.StepTarget(Game, key, dir); _nextSlow = 0f; },
                ClearTarget = key => { LinesModel.ClearTarget(Game, key); _nextSlow = 0f; },
                SetPriority = (key, priority) => { LinesModel.SetPriority(Game, key, priority); _nextSlow = 0f; },
                Maintain = key => { LinesModel.Maintain(Game, key); _nextSlow = 0f; },
                CyclePolicy = key => { LinesModel.CyclePolicy(Game, key); _nextSlow = 0f; },
                Enqueue = (key, recipe, mode, amount) => { LinesModel.Enqueue(Game, key, recipe, mode, amount); _nextSlow = 0f; },
                Dequeue = (key, index) => { LinesModel.Dequeue(Game, key, index); _nextSlow = 0f; },
                MoveQueue = (key, index, delta) => { LinesModel.MoveQueue(Game, key, index, delta); _nextSlow = 0f; },
                StepQueue = (key, index, direction) => { LinesModel.StepQueue(Game, key, index, direction); _nextSlow = 0f; },
                ClearQueue = key => { LinesModel.ClearQueue(Game, key); _nextSlow = 0f; },
            };
            var lines = new LinesView(_model.Lines, _hints, lineActions);
            var powerActions = new PowerActions
            {
                Build = id => { PowerModel.Build(Game, id); _nextSlow = 0f; },
                Toggle = key => { PowerModel.Toggle(Game, key); _nextSlow = 0f; },
            };
            var power = new PowerView(_model.Power, _hints, powerActions);
            var fuel = new FuelView(_model.Fuel, _hints, new FuelActions
            {
                StepReserve = direction => { FuelModel.StepReserve(Game, direction); _nextSlow = 0f; },
                SetRegime = (regime, auto) => { FuelModel.SetRegime(Game, regime, auto); _nextSlow = 0f; },
            });
            var workshop = new WorkshopView(_model.Workshop, _hints, new WorkshopActions
            {
                Service = key => { WorkshopModel.Service(Game, key); _nextSlow = 0f; },
                SetAuto = auto => { WorkshopModel.SetAuto(Game, auto); _nextSlow = 0f; },
            });
            var recycling = new RecyclingView(_model.Recycling, _hints, () => { RecyclingModel.ToggleAccepting(Game); _nextSlow = 0f; });
            var plants = new PlantsView(_model.Plants, _hints, id => { PlantsModel.Reform(Game, id); _nextSlow = 0f; });
            var factory = new FactoryFlowView(_model.Factory, _hints, new FlowActions
            {
                Select = id => { _model.Factory.Select(id); _nextSlow = 0f; },
                Chain = key => { _model.Factory.SelectChain(key); _nextSlow = 0f; },
                Toggle = () => { _model.Factory.ToggleSelected(Game); _nextSlow = 0f; },
                Expand = () => { _model.Factory.ExpandSelected(Game); _nextSlow = 0f; },
                Maintain = () => { _model.Factory.MaintainSelected(Game); _nextSlow = 0f; },
            });
            var diagnostics = new DiagnosticsView(_model.Diagnostics, _hints, key => { DiagnosticsModel.Apply(Game, key); _nextSlow = 0f; });
            var directorate = new DirectorateView(_model.Directorate, _hints, new DirectorateActions
            {
                SetDelegation = (d, on) => { DirectorateModel.SetDelegation(Game, d, on); _nextSlow = 0f; },
                CycleCoverage = () => { DirectorateModel.CycleCoverage(Game, _model.Directorate.CoverageHours); _nextSlow = 0f; },
                CancelAcopio = () => { DirectorateModel.CancelAcopio(Game); _nextSlow = 0f; },
                CancelCommission = () => { DirectorateModel.CancelCommission(Game); _nextSlow = 0f; },
            });
            _industryPage = new IndustryPageView(_model.Industry, _hints, OrderManual, CancelManual, planner, lines, power, fuel, workshop, recycling, plants, factory,
                () => _model.Factory.Shown, ShowFactory, diagnostics, directorate);
            var dock = new DockView(
                _model.Dock,
                _hints,
                () => { DockModel.ToggleActive(Game); _nextSlow = 0f; },
                direction => { DockModel.StepEmptyTarget(Game, direction); _nextSlow = 0f; },
                row => { DockModel.ToggleRule(Game, row); _nextSlow = 0f; },
                (row, direction) => { DockModel.StepReserve(Game, row, direction); _nextSlow = 0f; });
            var routes = new RouteMapView(
                _model.Routes,
                _hints,
                edge => { RouteMapModel.ToggleClosed(Game, edge); _nextSlow = 0f; },
                edge => { RouteMapModel.Prioritize(Game, edge); _nextSlow = 0f; },
                criterion => { RouteMapModel.SetCriterion(Game, criterion); _nextSlow = 0f; });
            var fleet = new FleetView(
                _model.Fleet,
                _hints,
                type => { FleetModel.Order(Game, type); _nextSlow = 0f; },
                order => { FleetModel.Cancel(Game, order); _nextSlow = 0f; },
                unit => { FleetModel.Decommission(Game, unit); _nextSlow = 0f; });
            var convoys = new ConvoyView(
                _model.Convoys,
                _hints,
                sector => { ConvoyModel.DispatchPallets(Game, sector); _nextSlow = 0f; },
                sector => { ConvoyModel.DispatchFuel(Game, sector); _nextSlow = 0f; },
                (pallets, steps) => { ConvoyModel.StepLoad(Game, _model.Convoys, pallets, steps); _nextSlow = 0f; },
                sector => { ConvoyModel.DispatchManifest(Game, sector); _nextSlow = 0f; },
                (row, steps) => { ConvoyModel.StepManifest(Game, row, steps); _nextSlow = 0f; },
                row => { ConvoyModel.ManifestAll(Game, row); _nextSlow = 0f; },
                () => { ConvoyModel.ClearManifest(Game); _nextSlow = 0f; },
                () => { ConvoyModel.CyclePolicy(Game, _model.Convoys); _nextSlow = 0f; },
                step => { ConvoyModel.StepEscorts(Game, _model.Convoys, step); _nextSlow = 0f; });
            var depots = new DepotView(
                _model.Depots,
                _hints,
                new DepotActions
                {
                    Build = row => { DepotModel.Build(Game, row); _nextSlow = 0f; },
                    SupplyPallets = row => { DepotModel.SupplyPallets(Game, row); _nextSlow = 0f; },
                    SupplyFuel = row => { DepotModel.SupplyFuel(Game, row); _nextSlow = 0f; },
                    Station = (row, kind) => { DepotModel.Station(Game, row, kind); _nextSlow = 0f; },
                    Withdraw = (row, kind) => { DepotModel.Withdraw(Game, row, kind); _nextSlow = 0f; },
                    DispatchPallets = (row, outpost) => { DepotModel.DispatchPallets(Game, row, outpost); _nextSlow = 0f; },
                    DispatchFuel = (row, outpost) => { DepotModel.DispatchFuel(Game, row, outpost); _nextSlow = 0f; },
                });
            var orders = new RouteOrderView(
                _model.Orders,
                _hints,
                new RouteOrderActions
                {
                    Create = () => { RouteOrderModel.Create(Game, _model.Orders); _nextSlow = 0f; },
                    Configure = (row, setting, steps) => { RouteOrderModel.Configure(Game, row, setting, steps); _nextSlow = 0f; },
                    Delete = row => { RouteOrderModel.Delete(Game, row); _nextSlow = 0f; },
                    CycleOrigin = step => { _model.Orders.CycleOrigin(step); _nextSlow = 0f; },
                    CycleTarget = step => { _model.Orders.CycleTarget(step); _nextSlow = 0f; },
                    ToggleKind = () => { _model.Orders.ToggleKind(); _nextSlow = 0f; },
                    ToggleTrigger = () => { _model.Orders.ToggleTrigger(); _nextSlow = 0f; },
                });
            var air = new AirliftView(
                _model.Air,
                _hints,
                new AirliftActions
                {
                    Launch = (row, mode) => { AirliftModel.Launch(Game, row, mode); _nextSlow = 0f; },
                    CyclePolicy = () => { AirliftModel.CyclePolicy(Game, _model.Air); _nextSlow = 0f; },
                });
            var repair = new RepairView(
                _model.Repair,
                _hints,
                new RepairActions
                {
                    Send = row => { RepairModel.Send(Game, row); _nextSlow = 0f; },
                    Withdraw = row => { RepairModel.Withdraw(Game, row); _nextSlow = 0f; },
                    Promote = row => { RepairModel.Promote(Game, row); _nextSlow = 0f; },
                    CyclePolicy = () => { RepairModel.CyclePolicy(Game, _model.Repair); _nextSlow = 0f; },
                    ToggleServices = () => { RepairModel.ToggleServices(Game, _model.Repair); _nextSlow = 0f; },
                });
            var works = new RoadWorksView(
                _model.Works,
                _hints,
                new RoadWorksActions
                {
                    Order = row => { RoadWorksModel.Order(Game, row); _nextSlow = 0f; },
                    Cancel = row => { RoadWorksModel.Cancel(Game, row); _nextSlow = 0f; },
                    Prioritize = row => { RoadWorksModel.Prioritize(Game, row); _nextSlow = 0f; },
                });
            var salvage = new SalvageView(
                _model.Salvage,
                _hints,
                new SalvageActions
                {
                    Dispatch = row => { SalvageModel.Dispatch(Game, row); _nextSlow = 0f; },
                    Discard = row => { SalvageModel.Discard(Game, row); _nextSlow = 0f; },
                    Recall = row => { SalvageModel.Recall(Game, row); _nextSlow = 0f; },
                    CyclePolicy = () => { SalvageModel.CyclePolicy(Game, _model.Salvage); _nextSlow = 0f; },
                });
            var transit = new TransitRadioView(
                _model.TransitRadio,
                _hints,
                new TransitRadioActions
                {
                    Request = row => { TransitRadioModel.Request(Game, row); _nextSlow = 0f; },
                    Install = row => { TransitRadioModel.Install(Game, row); _nextSlow = 0f; },
                    CycleCadence = () => { TransitRadioModel.CycleCadence(Game, _model.TransitRadio); _nextSlow = 0f; },
                });
            var chain = new SupplyChainView(
                _model.Chain,
                _hints,
                new SupplyChainActions
                {
                    ToggleDelegation = row => { SupplyChainModel.ToggleDelegation(Game, row); _nextSlow = 0f; },
                    RequestReport = () => { SupplyChainModel.RequestReport(Game, _model.Chain); _nextSlow = 0f; },
                });
            _logisticsPage = new LogisticsPageView(_model.Warehouses, _hints, CyclePriority, StepLimit, ClearLimit, StepSection, dock, routes, fleet, convoys, depots, orders, air, repair,
                works, salvage, transit, chain);
            _mapPage = new MapPageView(
                _model.Map,
                _hints,
                new MapActions
                {
                    Pallets = () => { LogisticsMapModel.DispatchPallets(Game, _model.Map); _nextSlow = 0f; },
                    Fuel = () => { LogisticsMapModel.DispatchFuel(Game, _model.Map); _nextSlow = 0f; },
                    Land = () => { LogisticsMapModel.Fly(Game, _model.Map, AirMode.Land); _nextSlow = 0f; },
                    Drop = () => { LogisticsMapModel.Fly(Game, _model.Map, AirMode.Drop); _nextSlow = 0f; },
                    ToggleRoute = () => { LogisticsMapModel.ToggleRoute(Game, _model.Map); _nextSlow = 0f; },
                    Prioritize = () => { LogisticsMapModel.Prioritize(Game, _model.Map); _nextSlow = 0f; },
                    Work = () => { LogisticsMapModel.Work(Game, _model.Map); _nextSlow = 0f; },
                    Salvage = () => { LogisticsMapModel.Recover(Game, _model.Map); _nextSlow = 0f; },
                    Changed = () => _nextSlow = 0f,
                });
            _frontPage = new FrontPageView(
                _model.Front,
                _hints,
                new FrontActions
                {
                    Select = row => { _model.Front.Select(row.Id); _nextSlow = 0f; },
                    SetPosture = (row, posture) => { PerimeterModel.SetPosture(Game, row, posture); _nextSlow = 0f; },
                    ToggleAuto = row => { PerimeterModel.ToggleAuto(Game, row); _nextSlow = 0f; },
                    Order = row => { PerimeterModel.Order(Game, row); _nextSlow = 0f; },
                    Cancel = row => { PerimeterModel.Cancel(Game, row); _nextSlow = 0f; },
                    FormSquad = row => { GarrisonPanel.Form(Game, _model.Front.Garrison, row); _nextSlow = 0f; },
                    Redeploy = (row, approach) => { GarrisonPanel.Redeploy(Game, row, approach); _nextSlow = 0f; },
                    Withdraw = row => { GarrisonPanel.Withdraw(Game, row); _nextSlow = 0f; },
                    Replace = () => { GarrisonPanel.Replace(Game, _model.Front.Garrison); _nextSlow = 0f; },
                    ToggleAutoReplace = () => { GarrisonPanel.ToggleAuto(Game, _model.Front.Garrison); _nextSlow = 0f; },
                    TogglePriority = () => { GarrisonPanel.TogglePriority(Game, _model.Front.Garrison); _nextSlow = 0f; },
                    SetPlan = plan => { ThreatPanel.SetPlan(Game, plan); _nextSlow = 0f; },
                    SelectRecoveryPlan = row => { _model.Front.Recovery.SelectPlan(row.Id); _nextSlow = 0f; },
                    AddToForce = row => { _model.Front.Recovery.Add(row.Id); _nextSlow = 0f; },
                    RemoveFromForce = row => { _model.Front.Recovery.Remove(row.Id); _nextSlow = 0f; },
                    SuggestForce = () => { _model.Front.Recovery.Suggest(); _nextSlow = 0f; },
                    OrderRecapture = () => { RecoveryPanel.Order(Game, _model.Front.Recovery); _nextSlow = 0f; },
                    CancelRecapture = () => { RecoveryPanel.Cancel(Game, _model.Front.Recovery); _nextSlow = 0f; },
                    SelectFireMission = row => { _model.Front.FireSupport.SelectMission(row.Id); _nextSlow = 0f; },
                    SelectFireSource = row => { _model.Front.FireSupport.SelectSource(row.Id); _nextSlow = 0f; },
                    OrderFireMission = () => { FireSupportPanel.Order(Game, _model.Front.FireSupport); _nextSlow = 0f; },
                    CancelFireMission = row => { FireSupportPanel.Cancel(Game, row); _nextSlow = 0f; },
                    ToggleFirePlan = () => { FireSupportPanel.TogglePlan(Game, _model.Front.FireSupport); _nextSlow = 0f; },
                    RestSquad = row => { FatiguePanel.Rest(Game, row); _nextSlow = 0f; },
                    ReturnSquad = row => { FatiguePanel.Return(Game, row); _nextSlow = 0f; },
                    RelieveSquad = row => { FatiguePanel.Relieve(Game, row); _nextSlow = 0f; },
                    ToggleRotation = () => { FatiguePanel.ToggleRotation(Game, _model.Front.Fatigue); _nextSlow = 0f; },
                    SetExploitation = row => { StrategicPanel.SetExploitation(Game, _model.Front.Strategic, row); _nextSlow = 0f; },
                    OrderEvacuation = row => { EvacuationPanel.Order(Game, _model.Front.Evacuation, row); _nextSlow = 0f; },
                    SuspendEvacuation = () => { EvacuationPanel.Suspend(Game, _model.Front.Evacuation); _nextSlow = 0f; },
                    OrderRecon = row => { ReconPanel.Order(Game, _model.Front.Recon, row); _nextSlow = 0f; },
                    ToggleReconPlan = row => { ReconPanel.TogglePlan(Game, _model.Front.Recon, row); _nextSlow = 0f; },
                    RecallRecon = row => { ReconPanel.Recall(Game, _model.Front.Recon, row); _nextSlow = 0f; },
                    ToggleDelegation = row => { FrontOperationsPanel.Toggle(Game, _model.Front.Operations, row); _nextSlow = 0f; },
                    ApproveProposal = row => { FrontOperationsPanel.Approve(Game, _model.Front.Operations, row); _nextSlow = 0f; },
                    DeclineProposal = row => { FrontOperationsPanel.Decline(Game, _model.Front.Operations, row); _nextSlow = 0f; },
                    RequestOperationsReport = () => { FrontOperationsPanel.RequestReport(Game, _model.Front.Operations); _nextSlow = 0f; },
                    Resupply = (card, means) => { FrontMonitorPanel.Resupply(Game, _model.Front.Monitor, card, means); _nextSlow = 0f; },
                    ResupplyAlerted = () => { FrontMonitorPanel.ResupplyAlerted(Game, _model.Front.Monitor); _nextSlow = 0f; },
                    ToggleMonitorSort = () => { _model.Front.Monitor.ToggleSort(); _nextSlow = 0f; },
                    OpenSector = card => { _model.Front.Select(card.Id); _nextSlow = 0f; },
                });
            _personnelPage = new PersonnelPageView(
                _model.Personnel,
                _model.Cadre,
                _hints,
                new PersonnelActions
                {
                    Request = row => { PersonnelModel.Request(Game, row); _nextSlow = 0f; },
                    RequestSeasoned = row => { PersonnelModel.RequestSeasoned(Game, row); _nextSlow = 0f; },
                    ToggleInstruction = row => { PersonnelModel.ToggleInstruction(Game, row); _nextSlow = 0f; },
                    Discharge = row => { PersonnelModel.Discharge(Game, row); _nextSlow = 0f; },
                    TogglePriority = row => { PersonnelModel.TogglePriority(Game, row); _nextSlow = 0f; },
                    Retrain = (from, to) => { PersonnelModel.Retrain(Game, from, to); _nextSlow = 0f; },
                    SetOrder = level => { PersonnelModel.SetOrder(Game, level); _nextSlow = 0f; },
                    Cancel = row => { PersonnelModel.Cancel(Game, row); _nextSlow = 0f; },
                    Morale = new MoraleActions
                    {
                        ToggleMess = row => { MoraleModel.ToggleMess(Game, row); _nextSlow = 0f; },
                        SetAllMess = on => { MoraleModel.SetAll(Game, on); _nextSlow = 0f; },
                    },
                    Cadre = new CadreActions
                    {
                        Designate = row =>
                        {
                            CadreModel.Designate(Game, row);
                            _model.Cadre.Feedback = "ORDEN CURSADA: " + (row.Designated ? "RETIRAR LA DESIGNACIÓN DE " : "DESIGNAR PARA EL CUADRO A ") + row.Name + ".";
                            _nextSlow = 0f;
                        },
                    },
                });
            _researchPage = new ResearchPageView(
                _model.Research,
                _hints,
                new ResearchActions
                {
                    Open = row => { ResearchModel.Open(Game, row); _nextSlow = 0f; },
                    Cancel = row => { ResearchModel.Cancel(Game, row); _nextSlow = 0f; },
                    Prioritize = row => { ResearchModel.Prioritize(Game, row); _nextSlow = 0f; },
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
                        _nextSlow = 0f;
                    },
                    Suspend = () =>
                    {
                        DoctrineModel.Suspend(Game);
                        _model.Doctrine.Feedback = "ORDEN CURSADA: SUSPENDER LA REDACCIÓN.";
                        _nextSlow = 0f;
                    },
                    Adopt = row =>
                    {
                        AdoptDoctrineNodeCommand c = DoctrineTreeModel.Adopt(Game, row);
                        _model.Tree.Feedback = c != null ? "ORDEN CURSADA: ADOPTAR " + row.Name + " R" + (row.Rank + 1) + "." : string.Empty;
                        _nextSlow = 0f;
                    },
                    FollowBoard = () =>
                    {
                        string title = _model.Board.RecommendationTitle;
                        FollowBoardRecommendationCommand c = DoctrineBoardModel.Follow(Game, _model.Board);
                        _model.Board.Feedback = c != null ? "ORDEN CURSADA: " + title + "." : string.Empty;
                        _nextSlow = 0f;
                    },
                });
            _honoursPage = new HonoursPageView(
                _model.Honours,
                _hints,
                (row, action) =>
                {
                    HonourOrderCommand c = HonoursModel.Order(Game, row, action);
                    _model.Honours.Feedback = c != null ? "ORDEN CURSADA: " + Verb(action, row.Held) + " " + row.Abbr + " PARA " + row.Name + "." : string.Empty;
                    _nextSlow = 0f;
                });
            _trendsPage = new TrendsPageView(_model.Trends, _hints, () => { _nextSlow = 0f; });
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

            // 0.0.78: paleta de órdenes sobre la consola.
            _paletteView = new CommandPaletteView(_model.Palette, _hints, ExecutePaletteRow);
            root.Add(_paletteView.Root);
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
            if (_document == null || _document.rootVisualElement == null) return;
            if (!_built) Build();

            GameManagerHost host = GameManagerHost.Instance;
            GameManager game = host != null ? host.Game : null;
            bool online = game != null;
            _standby.style.display = online ? DisplayStyle.None : DisplayStyle.Flex;
            if (!online)
            {
                Ui.SetText(_standbyText, host != null && !host.enabled
                    ? "NÚCLEO FUERA DE SERVICIO. CONSULTE LA CONSOLA DEL EDITOR"
                    : "ESTABLECIENDO ENLACE CON EL NÚCLEO");
                return;
            }

            if (_boundGame != null && !ReferenceEquals(game, _boundGame))
            {
                // 0.0.60: tras el repliegue estratégico el núcleo es otro; la consola se rehace sobre la campaña nueva.
                _boundGame = game;
                Rebuild();
                return;
            }

            _boundGame = game;
            ApplySettings();
            _model.RefreshFast(game);
            _topBar.RefreshFast(_model.Clock);
            _alertBanner.Refresh();
            if (_audio != null)
            {
                _audio.Director.Update(Time.unscaledDeltaTime, game.Log, game.CurrentTime.TotalSeconds, _model.Alerts, Settings);
                _audio.Apply();
            }

            _radio.Refresh();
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
            _topBar.RefreshNotices();
            _model.Palette.Refresh(game, Settings);
            _paletteView.Refresh();
            if (_model.Instruction.Record.Dirty && GameManagerHost.Instance != null) GameManagerHost.Instance.SaveInstruction();

            if (_shownTab == CommandTab.Industry) _industryPage.RefreshBars();

            if (Time.unscaledTime >= _nextSlow)
            {
                _nextSlow = Time.unscaledTime + 1f / Mathf.Max(1f, slowRefreshHz);
                _model.RefreshSlow(game, host.Saves, host.LastLoad);
                _topBar.RefreshSlow(_model.TopBar);
                _tabs.Refresh();
                ShowSelectedPage();
                RefreshPage();
                _hints.Refresh();
            }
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
            _nextSlow = 0f;
        }

        private void SelectTab(CommandTab tab)
        {
            if (_model.Tabs.Select(tab)) _nextSlow = 0f;
        }

        private void Purchase(string upgradeId)
        {
            CommandPanelModel.Purchase(Game, upgradeId);
            _nextSlow = 0f;
        }

        private void OrderManual(string recipeId, int cycles)
        {
            IndustryPanelModel.Order(Game, recipeId, cycles);
            _nextSlow = 0f;
        }

        private void CancelManual(string recipeId)
        {
            IndustryPanelModel.Cancel(Game, recipeId);
            _nextSlow = 0f;
        }

        private void SelectPlanTarget(string itemKey)
        {
            _model.Planner.Select(itemKey);
            _nextSlow = 0f;
        }

        private void SetPlanMultiplier(int multiplier)
        {
            _model.Planner.SetMultiplier(multiplier);
            _nextSlow = 0f;
        }

        private void OrderPlan()
        {
            PlannerModel.Order(Game, _model.Planner.SelectedKey, _model.Planner.Amount);
            _nextSlow = 0f;
        }

        private void OrderBox(string boxKey)
        {
            ProductionDashboardModel.OrderBox(Game, boxKey);
            _nextSlow = 0f;
        }

        private void CancelChain(int serial)
        {
            PlannerModel.CancelChain(Game, serial);
            _nextSlow = 0f;
        }

        private void CyclePriority(StoredItemRow row)
        {
            WarehouseModel.SetPriority(Game, row.ItemKey, WarehouseModel.NextPriority(row.Priority));
            _nextSlow = 0f;
        }

        private void StepLimit(StoredItemRow row, int direction)
        {
            WarehouseModel.SetLimit(Game, row.ItemKey, WarehouseModel.SteppedLimit(row, direction));
            _nextSlow = 0f;
        }

        private void StepSection(StoredItemRow row, int direction)
        {
            WarehouseModel.SetSection(Game, row.ItemKey, WarehouseModel.SteppedSection(row, direction));
            _nextSlow = 0f;
        }

        private void ClearLimit(StoredItemRow row)
        {
            WarehouseModel.SetLimit(Game, row.ItemKey, double.PositiveInfinity);
            _nextSlow = 0f;
        }

        /// <summary>Segundo paso del repliegue: lo ejecuta el anfitrión del núcleo; la consola se rehace en el siguiente fotograma.</summary>
        private void ConfirmRegroup()
        {
            GameManagerHost host = GameManagerHost.Instance;
            string detail = "REPLIEGUE NO DISPONIBLE";
            bool executed = host != null && host.Regroup(out detail);
            _model.Prestige.Feedback = executed ? string.Empty : "REPLIEGUE NO EJECUTADO: " + detail;
            _nextSlow = 0f;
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
            _nextSlow = 0f;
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

            _nextSlow = 0f;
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

        private void ToggleNotices()
        {
            _model.Notices.Toggle();
            if (!_model.Notices.Open) return;
            if (_model.Settings.Open) _model.Settings.Hide();
            if (_model.Help.Open) _model.Help.Hide();
            _nextSlow = 0f;
        }

        private void SaveNow()
        {
            GameManagerHost host = GameManagerHost.Instance;
            if (host != null) host.SaveNow();
            _model.Instruction.Note(InstructionFact.Save);
            _nextSlow = 0f;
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
            if (_panelSettings != null) _panelSettings.scale = Mathf.Clamp((float)s.GetNumber(SettingIds.Scale) / 100f, 0.5f, 2f);
            if (_root != null) Ui.Toggle(_root, "cc-root--contrast", s.GetBool(SettingIds.Contrast));
            if (_grid != null) _grid.style.display = s.GetBool(SettingIds.Grid) ? DisplayStyle.Flex : DisplayStyle.None;
            if (_hints != null) _hints.Enabled = s.GetBool(SettingIds.Hints);
            SettingsBridge.Apply(s, _model);
            _shortcuts.Refresh(s);
            ApplyAudio();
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
            // 0.0.78: con la paleta abierta, sus teclas de navegación; las demás son del campo de búsqueda.
            if (_model.Palette.Open)
            {
                if (OfferPaletteKey(evt.keyCode)) evt.StopPropagation();
                return;
            }

            // 0.0.73: escribiendo en BUSCAR, las teclas son del campo y no de los atajos.
            if (_radio != null && _radio.Typing) return;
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
                    _nextSlow = 0f;
                    break;
                case ShortcutAction.Save: SaveNow(); break;
                case ShortcutAction.Settings: ToggleSettings(); break;
                case ShortcutAction.Search: _radio.Root.schedule.Execute(_radio.FocusSearch); break;
                case ShortcutAction.Book: _radio.ToggleBook(); break;
                case ShortcutAction.Help: ToggleHelp(); break;
                case ShortcutAction.Instruction: _model.Instruction.Toggle(); _nextSlow = 0f; break;
                case ShortcutAction.Notices: ToggleNotices(); break;
                case ShortcutAction.Palette: TogglePalette(); break;
                default: return false;
            }

            return true;
        }
    }
}
