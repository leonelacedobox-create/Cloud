using Retaguardia.Core;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;
using Retaguardia.Progression.Unlocks;
using Retaguardia.SaveSystem;

namespace Retaguardia.Presentation
{
    /// <summary>
    /// Modelo raíz del puesto de mando. C# puro: la vista de Unity solo lee sus propiedades y
    /// llama a sus acciones; toda decisión de presentación (umbrales, textos, estados) vive aquí
    /// y se prueba sin motor.
    /// </summary>
    public sealed class CommandCenterModel
    {
        public TopBarModel TopBar { get; } = new TopBarModel();

        public ClockModel Clock { get; } = new ClockModel();

        public RadioConsoleModel Radio { get; } = new RadioConsoleModel();

        /// <summary>Alertas críticas del oficial de guardia: banda, cola y señales sonoras (0.0.53).</summary>
        public AlertBoardModel Alerts { get; } = new AlertBoardModel();

        /// <summary>Respuesta de emergencia de la consola: sacudida de la radio y destaque de sectores rojos (0.0.82).</summary>
        public EmergencyFeedback Emergency { get; } = new EmergencyFeedback();

        public TabsModel Tabs { get; } = new TabsModel();

        public CommandPanelModel Command { get; } = new CommandPanelModel();

        public ArchiveModel Archive { get; } = new ArchiveModel();

        /// <summary>Parte de ausencia y avance de su cómputo al volver (0.0.92).</summary>
        public AbsenceModel Absence { get; } = new AbsenceModel();

        /// <summary>Exportación e importación de partida en la pestaña ARCHIVO (0.0.83).</summary>
        public TransferModel Transfer { get; } = new TransferModel();

        public IndustryPanelModel Industry { get; } = new IndustryPanelModel();

        public WarehouseModel Warehouses { get; } = new WarehouseModel();

        public PlannerModel Planner { get; } = new PlannerModel();

        public LinesModel Lines { get; } = new LinesModel();

        public PowerModel Power { get; } = new PowerModel();

        public RecyclingModel Recycling { get; } = new RecyclingModel();

        /// <summary>Combustible y racionamiento (0.0.22).</summary>
        public FuelModel Fuel { get; } = new FuelModel();

        /// <summary>Taller de fabricación y servicio técnico (0.0.23).</summary>
        public WorkshopModel Workshop { get; } = new WorkshopModel();

        /// <summary>Diagnóstico de cuellos de botella (0.0.24).</summary>
        public DiagnosticsModel Diagnostics { get; } = new DiagnosticsModel();

        /// <summary>Dirección de producción con competencias delegadas (0.0.25).</summary>
        public DirectorateModel Directorate { get; } = new DirectorateModel();

        /// <summary>Plantas de producción: niveles, hitos y reformas (0.0.21).</summary>
        public PlantsModel Plants { get; } = new PlantsModel();

        public DockModel Dock { get; } = new DockModel();

        /// <summary>Mapa táctico de rutas del perímetro (0.0.26).</summary>
        public RouteMapModel Routes { get; } = new RouteMapModel();

        /// <summary>Parque móvil: unidades, altas y repostaje (0.0.27).</summary>
        public FleetModel Fleet { get; } = new FleetModel();

        public ConvoyModel Convoys { get; } = new ConvoyModel();

        /// <summary>Depósitos avanzados y nodos de transbordo (0.0.32).</summary>
        public DepotModel Depots { get; } = new DepotModel();

        public RouteOrderModel Orders { get; } = new RouteOrderModel();

        /// <summary>Puente aéreo y lanzamiento de suministros (0.0.34).</summary>
        public AirliftModel Air { get; } = new AirliftModel();

        /// <summary>Taller del parque móvil (0.0.35).</summary>
        public RepairModel Repair { get; } = new RepairModel();

        /// <summary>Obras de vías (0.0.37).</summary>
        public RoadWorksModel Works { get; } = new RoadWorksModel();

        /// <summary>Panel SALVAMENTO EN RUTA (0.0.38).</summary>
        public SalvageModel Salvage { get; } = new SalvageModel();

        /// <summary>Panel RED DE TRÁNSITO (0.0.39).</summary>
        public TransitRadioModel TransitRadio { get; } = new TransitRadioModel();

        /// <summary>Panel CADENA DE SUMINISTRO y Jefatura de Logística (0.0.40).</summary>
        public SupplyChainModel Chain { get; } = new SupplyChainModel();

        /// <summary>Plano de operaciones de la pestaña MAPA (0.0.36).</summary>
        public LogisticsMapModel Map { get; } = new LogisticsMapModel();

        /// <summary>Estructura del perímetro de la pestaña FRENTE (0.0.41).</summary>
        public PerimeterModel Front { get; } = new PerimeterModel();

        /// <summary>Personal de retaguardia y raciones (0.0.56).</summary>
        public PersonnelModel Personnel { get; } = new PersonnelModel();

        /// <summary>Cuadro de veteranos de la pestaña PERSONAL (0.0.63).</summary>
        public CadreModel Cadre { get; } = new CadreModel();

        /// <summary>Junta de Recompensas e hitos del mando (0.0.64).</summary>
        public HonoursModel Honours { get; } = new HonoursModel();

        /// <summary>Pestaña TENDENCIAS (0.0.74).</summary>
        public TrendModel Trends { get; } = new TrendModel();

        /// <summary>Gabinete del Mando y órdenes ejecutivas, en la pestaña MANDO (0.0.65).</summary>
        public ExecutiveModel Executive { get; } = new ExecutiveModel();

        /// <summary>Centro de Operaciones Tácticas e incidentes abiertos, en la pestaña MANDO (0.0.66).</summary>
        public IncidentModel Incidents { get; } = new IncidentModel();

        /// <summary>Jefatura de Estado Mayor, en la pestaña MANDO (0.0.70).</summary>
        public HqStaffModel Staff { get; } = new HqStaffModel();

        /// <summary>Plan de apertura del Alto Mando en la pestaña MANDO (0.0.86).</summary>
        public OpeningModel Opening { get; } = new OpeningModel();

        /// <summary>Panel AYUDA Y GLOSARIO (0.0.75): se enlaza en cada refresco lento y solo trabaja abierto.</summary>
        public HelpModel Help { get; } = new HelpModel();

        /// <summary>Instrucción inicial (0.0.76): paso en curso, objetivos y avance.</summary>
        public InstructionModel Instruction { get; } = new InstructionModel();

        /// <summary>Bandeja de avisos (0.0.77): novedades y condiciones que piden la atención del mando.</summary>
        public NoticeTrayModel Notices { get; } = new NoticeTrayModel();

        /// <summary>Paleta de órdenes (0.0.78): la refresca la consola en cada cuadro con sus ajustes de teclas.</summary>
        public CommandPaletteModel Palette { get; } = new CommandPaletteModel();

        /// <summary>0.0.79: cadencia del refresco lento, atada al avance de la simulación (AJUSTES · RENDIMIENTO).</summary>
        public RefreshCadence Cadence { get; } = new RefreshCadence();

        /// <summary>0.0.79: parte de rendimiento de AJUSTES · RENDIMIENTO.</summary>
        public PerformanceModel Performance { get; } = new PerformanceModel();

        private bool _watchPrimed;
        private long _seenRadio;
        private bool _seenHelpOpen;
        private bool _seenSettingsOpen;
        private int _seenFollows;
        private int _seenNotes;
        private int _seenPicks;

        /// <summary>
        /// 0.0.76: lleva a la instrucción inicial los hechos de la consola que cambiaron desde la última llamada (parte
        /// elegido, ayuda abierta, remisión seguida, anotación en el libro, serie llevada a la gráfica, ajustes abiertos,
        /// cadencia) y la pestaña a la vista. Sin asignaciones: el anfitrión la llama en cada cuadro.
        /// </summary>
        public void ObserveConsole(SimSpeed speed)
        {
            Instruction.Observe(speed);
            if (!_watchPrimed)
            {
                _watchPrimed = true;
                _seenRadio = Radio.Selected;
                _seenHelpOpen = Help.Open;
                _seenSettingsOpen = Settings.Open;
                _seenFollows = Help.Follows;
                _seenNotes = Radio.NotesIssued;
                _seenPicks = Trends.Picks;
            }

            if (Radio.Selected != _seenRadio)
            {
                _seenRadio = Radio.Selected;
                if (Radio.HasSelection) Instruction.Note(InstructionFact.RadioSelect);
            }

            if (Help.Open != _seenHelpOpen)
            {
                _seenHelpOpen = Help.Open;
                if (Help.Open) Instruction.Note(InstructionFact.HelpOpen);
            }

            if (Settings.Open != _seenSettingsOpen)
            {
                _seenSettingsOpen = Settings.Open;
                if (Settings.Open) Instruction.Note(InstructionFact.Settings);
            }

            if (Help.Follows != _seenFollows)
            {
                _seenFollows = Help.Follows;
                Instruction.Note(InstructionFact.HelpFollow);
            }

            if (Radio.NotesIssued != _seenNotes)
            {
                _seenNotes = Radio.NotesIssued;
                Instruction.Note(InstructionFact.BookNote);
            }

            if (Trends.Picks != _seenPicks)
            {
                _seenPicks = Trends.Picks;
                Instruction.Note(InstructionFact.TrendSelect);
            }

            Instruction.Note(InstructionFact.Tab, HelpModel.TabKey(Tabs.Selected));
        }

        /// <summary>Panel AJUSTES DE MANDO (0.0.71): lo refresca el anfitrión con los ajustes del archivo.</summary>
        public SettingsModel Settings { get; } = new SettingsModel();

        /// <summary>Pestaña INVESTIGACIÓN (0.0.59).</summary>
        public ResearchModel Research { get; } = new ResearchModel();

        /// <summary>Pestaña DOCTRINA (0.0.61).</summary>
        public DoctrineModel Doctrine { get; } = new DoctrineModel();

        /// <summary>Árbol permanente de la pestaña DOCTRINA (0.0.62).</summary>
        public DoctrineTreeModel Tree { get; } = new DoctrineTreeModel();

        /// <summary>Modo CUADRO DE MANDO de la pestaña DOCTRINA (0.0.68).</summary>
        public DoctrineBoardModel Board { get; } = new DoctrineBoardModel();

        /// <summary>Repliegue estratégico y hoja de servicios, en la pestaña ARCHIVO (0.0.60).</summary>
        public PrestigeModel Prestige { get; } = new PrestigeModel();

        /// <summary>Escenario de campaña y su orden de operaciones (0.0.95): panel de ARCHIVO y elección sobre la consola.</summary>
        public ScenarioModel Scenario { get; } = new ScenarioModel();

        /// <summary>Contratos del Alto Mando en la pestaña ARCHIVO (0.0.69).</summary>
        public ContractModel Contracts { get; } = new ContractModel();

        /// <summary>Modo REGISTRO DE CAMPAÑA de la pestaña ARCHIVO (0.0.80); se recompone solo a la vista.</summary>
        public CampaignRecordModel Records { get; } = new CampaignRecordModel();

        public FactoryFlowModel Factory { get; } = new FactoryFlowModel();

        /// <summary>FICHA TÉCNICA de una línea, un convoy o un sector (0.0.85); se refresca solo abierta.</summary>
        public InspectionModel Inspection { get; } = new InspectionModel();

        public ProductionDashboardModel Dashboard { get; } = new ProductionDashboardModel();

        /// <summary>Refresco de alta frecuencia (cada cuadro): reloj y consola.</summary>
        public void RefreshFast(GameManager game)
        {
            Clock.Refresh(game);
            Radio.Refresh(game.Log, game.Context.WatchBook);
            Alerts.Refresh(game);
            // Disciplina de radio: con alertas O o Z sin acuse, el tráfico de rutina se atenúa en la consola.
            Radio.QuietRoutine = Alerts.BannerFlash;
            Emergency.Observe(game, Radio.Channels);
            if (Tabs.Selected == CommandTab.Industry && !Factory.Shown)
            {
                Industry.Interpolate(game);
                Lines.Interpolate(game);
            }
        }

        /// <summary>Refresco de baja frecuencia (≈10 Hz): barra de recursos, pestañas y la página activa.</summary>
        public void RefreshSlow(GameManager game, SaveGameService saves, LoadOutcome lastLoad)
        {
            EconomyState economy;
            if (game.Context.Services.TryGet(out economy)) TopBar.Refresh(economy);
            UnlockState unlocks;
            game.Context.Services.TryGet(out unlocks);
            Tabs.Refresh(unlocks);
            switch (Tabs.Selected)
            {
                case CommandTab.Command:
                    Command.Refresh(game);
                    Dashboard.Refresh(game);
                    Executive.Refresh(game);
                    Incidents.Refresh(game);
                    Staff.Refresh(game);
                    Opening.Refresh(game);
                    break;
                case CommandTab.Industry:
                    Industry.Refresh(game);
                    if (Factory.Shown)
                    {
                        Factory.Refresh(game);
                        break;
                    }

                    Diagnostics.Refresh(game);
                    Directorate.Refresh(game);
                    Power.Refresh(game);
                    Fuel.Refresh(game);
                    Workshop.Refresh(game);
                    Recycling.Refresh(game);
                    Lines.Refresh(game);
                    Plants.Refresh(game);
                    Planner.Refresh(game);
                    break;
                case CommandTab.Logistics:
                    Chain.Refresh(game);
                    Dock.Refresh(game);
                    Routes.Refresh(game);
                    Fleet.Refresh(game);
                    Convoys.Refresh(game);
                    Depots.Refresh(game);
                    Orders.Refresh(game);
                    Air.Refresh(game);
                    Repair.Refresh(game);
                    Works.Refresh(game);
                    Salvage.Refresh(game);
                    TransitRadio.Refresh(game);
                    Warehouses.Refresh(game);
                    break;
                case CommandTab.Map:
                    Map.Refresh(game);
                    break;
                case CommandTab.Front:
                    Front.Refresh(game);
                    break;
                case CommandTab.Personnel:
                    Personnel.Refresh(game);
                    Cadre.Refresh(game);
                    break;
                case CommandTab.Research:
                    Research.Refresh(game);
                    break;
                case CommandTab.Doctrine:
                    Doctrine.Refresh(game);
                    Tree.Refresh(game);
                    Board.Refresh(game);
                    break;
                case CommandTab.Archive:
                    Archive.Refresh(game, saves, lastLoad);
                    Prestige.Refresh(game);
                    Scenario.Refresh(game);
                    Contracts.Refresh(game);
                    Records.Refresh(game);
                    break;
                case CommandTab.Honours:
                    Honours.Refresh(game);
                    break;
                case CommandTab.Trends:
                    Trends.Refresh(game);
                    break;
            }

            Inspection.Refresh(game);
            Help.Refresh(game);
            Instruction.Refresh(game);
            Notices.Refresh(game);
            Tabs.Mark(Instruction.Visible ? Instruction.TabTarget : null);
        }
    }
}
