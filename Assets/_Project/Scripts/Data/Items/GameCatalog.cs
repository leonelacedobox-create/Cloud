using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Data.Catalog;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Data
{
    /// <summary>Catálogo inmutable completo del juego, construido por <see cref="CatalogLoader"/>.</summary>
    public sealed class GameCatalog
    {
        private static readonly object DefaultLock = new object();
        private static GameCatalog _default;

        private readonly Dictionary<int, CaliberDefinition> _caliberByBox = new Dictionary<int, CaliberDefinition>();
        private readonly Dictionary<int, CaliberDefinition> _caliberByRound = new Dictionary<int, CaliberDefinition>();

        public GameCatalog(ItemCatalog items,
            DefinitionTable<CaliberDefinition> calibers = null,
            DefinitionTable<VehicleDefinition> vehicles = null,
            DefinitionTable<SectorDefinition> sectors = null,
            DefinitionTable<UpgradeDefinition> upgrades = null,
            DefinitionTable<UnlockDefinition> unlocks = null,
            DefinitionTable<RecipeDefinition> recipes = null,
            DefinitionTable<FacilityDefinition> facilities = null,
            string origin = null,
            DefinitionTable<LineDefinition> lines = null,
            DefinitionTable<GeneratorDefinition> generators = null,
            DefinitionTable<PlantDefinition> plants = null,
            DefinitionTable<MotorPoolDutyDefinition> motorPool = null,
            DefinitionTable<RouteNodeDefinition> routeNodes = null,
            DefinitionTable<RouteDefinition> routes = null,
            DefinitionTable<CargoDefinition> cargo = null,
            DefinitionTable<DepotDefinition> depots = null,
            DefinitionTable<RoadWorkDefinition> roadWorks = null,
            DefinitionTable<SalvageKindDefinition> salvageKinds = null,
            DefinitionTable<RadioSiteDefinition> radioSites = null,
            DefinitionTable<PerimeterDefinition> perimeters = null,
            DefinitionTable<SquadDefinition> squads = null,
            DefinitionTable<RankDefinition> ranks = null,
            DefinitionTable<NamePoolDefinition> names = null,
            DefinitionTable<InfectedDefinition> infected = null,
            DefinitionTable<ThreatStageDefinition> threatStages = null,
            DefinitionTable<IntegrityFactorDefinition> integrityFactors = null,
            DefinitionTable<SectorStatusDefinition> sectorStatuses = null,
            DefinitionTable<RecoveryPlanDefinition> recoveryPlans = null,
            DefinitionTable<EnduranceLevelDefinition> enduranceLevels = null,
            DefinitionTable<FireMissionDefinition> fireMissions = null,
            DefinitionTable<FatigueLevelDefinition> fatigueLevels = null,
            DefinitionTable<HoldGradeDefinition> holdGrades = null,
            DefinitionTable<ExploitationDefinition> exploitations = null,
            DefinitionTable<ThreatBandDefinition> threatBands = null,
            DefinitionTable<AlertRuleDefinition> alertRules = null,
            DefinitionTable<EvacuationPlanDefinition> evacuationPlans = null,
            DefinitionTable<FrontAssessmentDefinition> frontAssessments = null,
            DefinitionTable<TensionFactorDefinition> tensionFactors = null,
            DefinitionTable<TradeDefinition> trades = null,
            DefinitionTable<RationingDefinition> rationing = null,
            DefinitionTable<ExperienceDefinition> experience = null,
            DefinitionTable<MoraleDefinition> morale = null,
            DefinitionTable<ResearchDefinition> research = null,
            DefinitionTable<PrestigeDefinition> prestige = null,
            DefinitionTable<DoctrineDefinition> doctrine = null,
            DefinitionTable<DoctrineTreeDefinition> tree = null,
            DefinitionTable<CadreDefinition> cadre = null,
            DefinitionTable<HonourDefinition> honours = null,
            DefinitionTable<ExecutiveOrderDefinition> executive = null,
            DefinitionTable<IncidentDefinition> incidents = null,
            DefinitionTable<ReconDefinition> recon = null,
            DefinitionTable<DoctrineBoardDefinition> board = null,
            DefinitionTable<ContractDefinition> contracts = null,
            DefinitionTable<StaffDefinition> staff = null,
            DefinitionTable<SettingDefinition> settings = null,
            DefinitionTable<AudioDefinition> audio = null,
            DefinitionTable<TrendDefinition> trends = null,
            DefinitionTable<GlossaryDefinition> glossary = null,
            DefinitionTable<InstructionDefinition> instruction = null,
            DefinitionTable<NoticeDefinition> notices = null,
            DefinitionTable<PaletteDefinition> palette = null,
            DefinitionTable<RecordDefinition> records = null,
            DefinitionTable<WeatherDefinition> weather = null,
            DefinitionTable<DisplayDefinition> display = null,
            DefinitionTable<InspectionDefinition> inspection = null,
            DefinitionTable<OpeningDefinition> opening = null,
            DefinitionTable<AbsenceDefinition> absence = null,
            DefinitionTable<PersistenceDefinition> persistence = null,
            StyleCatalog style = null,
            DefinitionTable<ScenarioDefinition> scenarios = null)
        {
            Items = Guard.NotNull(items, nameof(items));
            Calibers = calibers ?? DefinitionTable<CaliberDefinition>.Empty("Calibre");
            Vehicles = vehicles ?? DefinitionTable<VehicleDefinition>.Empty("Vehículo");
            Sectors = sectors ?? DefinitionTable<SectorDefinition>.Empty("Sector");
            Upgrades = upgrades ?? DefinitionTable<UpgradeDefinition>.Empty("Mejora");
            Unlocks = unlocks ?? DefinitionTable<UnlockDefinition>.Empty("Autorización");
            Recipes = recipes ?? DefinitionTable<RecipeDefinition>.Empty("Receta");
            Facilities = facilities ?? DefinitionTable<FacilityDefinition>.Empty("Depósito");
            Lines = lines ?? DefinitionTable<LineDefinition>.Empty("Línea");
            Generators = generators ?? DefinitionTable<GeneratorDefinition>.Empty("Fuente de energía");
            Plants = plants ?? DefinitionTable<PlantDefinition>.Empty("Planta");
            MotorPool = motorPool ?? DefinitionTable<MotorPoolDutyDefinition>.Empty("Servicio de flota");
            RouteNodes = routeNodes ?? DefinitionTable<RouteNodeDefinition>.Empty("Nodo de ruta");
            Routes = routes ?? DefinitionTable<RouteDefinition>.Empty("Ruta");
            Cargo = cargo ?? DefinitionTable<CargoDefinition>.Empty("Embalaje de carga");
            Depots = depots ?? DefinitionTable<DepotDefinition>.Empty("Depósito avanzado");
            RoadWorks = roadWorks ?? DefinitionTable<RoadWorkDefinition>.Empty("Obra de vías");
            SalvageKinds = salvageKinds ?? DefinitionTable<SalvageKindDefinition>.Empty("Clase de restos");
            foreach (SalvageKindDefinition kind in SalvageKinds) _salvageBySource[(int)kind.Source] = kind;
            RadioSites = radioSites ?? DefinitionTable<RadioSiteDefinition>.Empty("Emplazamiento de radio");
            Perimeters = perimeters ?? DefinitionTable<PerimeterDefinition>.Empty("Perímetro de sector");
            Squads = squads ?? DefinitionTable<SquadDefinition>.Empty("Escuadra tipo");
            Ranks = ranks ?? DefinitionTable<RankDefinition>.Empty("Empleo");
            NamePools = names ?? DefinitionTable<NamePoolDefinition>.Empty("Relación de nombres");
            Infected = infected ?? DefinitionTable<InfectedDefinition>.Empty("Clase de infectado");
            ThreatStages = threatStages ?? DefinitionTable<ThreatStageDefinition>.Empty("Fase de la amenaza");
            IntegrityFactors = integrityFactors ?? DefinitionTable<IntegrityFactorDefinition>.Empty("Factor de integridad");
            SectorStatuses = sectorStatuses ?? DefinitionTable<SectorStatusDefinition>.Empty("Estado de sector");
            RecoveryPlans = recoveryPlans ?? DefinitionTable<RecoveryPlanDefinition>.Empty("Plan de recaptura");
            foreach (SectorStatusDefinition status in SectorStatuses) _statusByKind[(int)status.Status] = status;
            EnduranceLevels = enduranceLevels ?? DefinitionTable<EnduranceLevelDefinition>.Empty("Nivel de tiempo restante de combate");
            foreach (EnduranceLevelDefinition level in EnduranceLevels) _enduranceByLevel[(int)level.Level] = level;
            FireMissions = fireMissions ?? DefinitionTable<FireMissionDefinition>.Empty("Misión de fuego");
            foreach (FireMissionDefinition mission in FireMissions) _missionByKind[(int)mission.Kind] = mission;
            FatigueLevels = fatigueLevels ?? DefinitionTable<FatigueLevelDefinition>.Empty("Nivel de fatiga");
            foreach (FatigueLevelDefinition level in FatigueLevels) _fatigueByLevel[(int)level.Level] = level;
            HoldGrades = holdGrades ?? DefinitionTable<HoldGradeDefinition>.Empty("Grado de sostenimiento");
            foreach (HoldGradeDefinition grade in HoldGrades) _gradeByGrade[(int)grade.Grade] = grade;
            Exploitations = exploitations ?? DefinitionTable<ExploitationDefinition>.Empty("Nivel de explotación");
            foreach (ExploitationDefinition level in Exploitations) _exploitationByLevel[(int)level.Level] = level;
            ThreatBands = threatBands ?? DefinitionTable<ThreatBandDefinition>.Empty("Escalón de amenaza");
            foreach (ThreatBandDefinition band in ThreatBands) _bandByBand[(int)band.Band] = band;
            AlertRules = alertRules ?? DefinitionTable<AlertRuleDefinition>.Empty("Regla de alerta");
            EvacuationPlans = evacuationPlans ?? DefinitionTable<EvacuationPlanDefinition>.Empty("Plan de evacuación");
            FrontAssessments = frontAssessments ?? DefinitionTable<FrontAssessmentDefinition>.Empty("Valoración del frente");
            foreach (FrontAssessmentDefinition level in FrontAssessments) _assessmentByLevel[(int)level.Level] = level;
            TensionFactors = tensionFactors ?? DefinitionTable<TensionFactorDefinition>.Empty("Factor de tensión");
            foreach (TensionFactorDefinition factor in TensionFactors) _factorByFactor[(int)factor.Factor] = factor;
            Trades = trades ?? DefinitionTable<TradeDefinition>.Empty("Oficio de retaguardia");
            foreach (TradeDefinition trade in Trades) _tradeByTrade[(int)trade.Trade] = trade;
            Rationing = rationing ?? DefinitionTable<RationingDefinition>.Empty("Racionamiento");
            foreach (RationingDefinition r in Rationing)
            {
                if (r.Kind == RationingKind.Commissary) Commissary = r;
                else if (r.Kind == RationingKind.Order && r.Level < _rationOrders.Length) _rationOrders[r.Level] = r;
                else if (r.Kind == RationingKind.State && r.Level < _rationStates.Length) _rationStates[r.Level] = r;
            }

            Experience = experience ?? DefinitionTable<ExperienceDefinition>.Empty("Veteranía");
            foreach (ExperienceDefinition e in Experience)
            {
                if (e.Kind == ExperienceKind.Grade && e.Level >= 0 && e.Level < _grades.Length) _grades[e.Level] = e;
                else if (e.Kind == ExperienceKind.Instruction) Instruction = e;
                else if (e.Kind == ExperienceKind.Accidents) Accidents = e;
                else if (e.Kind == ExperienceKind.Service) Service = e;
            }

            Morale = morale ?? DefinitionTable<MoraleDefinition>.Empty("Moral");
            foreach (MoraleDefinition m in Morale)
            {
                if (m.Kind == MoraleKind.Level && (int)m.Level < _moraleLevels.Length) _moraleLevels[(int)m.Level] = m;
                else if (m.Kind == MoraleKind.Front) FrontMorale = m;
                else if (m.Kind == MoraleKind.Rear) RearMorale = m;
                else if (m.Kind == MoraleKind.Mess) Mess = m;
            }

            Research = research ?? DefinitionTable<ResearchDefinition>.Empty("Investigación");
            var branches = new List<ResearchDefinition>();
            var files = new List<ResearchDefinition>();
            foreach (ResearchDefinition d in Research)
            {
                if (d.Kind == ResearchKind.Office) ResearchOffice = d;
                else if (d.Kind == ResearchKind.Branch) branches.Add(d);
                else files.Add(d);
            }

            ResearchBranches = branches;
            ResearchFiles = files;
            Prestige = prestige ?? DefinitionTable<PrestigeDefinition>.Empty("Prestigio");
            var merits = new List<PrestigeDefinition>();
            foreach (PrestigeDefinition d in Prestige)
            {
                if (d.Kind == PrestigeKind.Regroup) Regroup = d;
                else merits.Add(d);
            }

            Merits = merits;
            Doctrine = doctrine ?? DefinitionTable<DoctrineDefinition>.Empty("Doctrina");
            var doctrineBranches = new List<DoctrineDefinition>();
            var doctrineDocuments = new List<DoctrineDefinition>();
            foreach (DoctrineDefinition d in Doctrine)
            {
                if (d.Kind == DoctrineKind.Office) DoctrineOffice = d;
                else if (d.Kind == DoctrineKind.Branch) doctrineBranches.Add(d);
                else doctrineDocuments.Add(d);
            }

            DoctrineBranches = doctrineBranches;
            DoctrineDocuments = doctrineDocuments;
            Tree = tree ?? DefinitionTable<DoctrineTreeDefinition>.Empty("Norma permanente");
            var treeBranches = new List<DoctrineTreeDefinition>();
            var treeNodes = new List<DoctrineTreeDefinition>();
            foreach (DoctrineTreeDefinition d in Tree)
            {
                if (d.Kind == DoctrineTreeKind.Board) TreeBoard = d;
                else if (d.Kind == DoctrineTreeKind.Branch) treeBranches.Add(d);
                else treeNodes.Add(d);
            }

            TreeBranches = treeBranches;
            TreeNodes = treeNodes;
            Cadres = cadre ?? DefinitionTable<CadreDefinition>.Empty("Cuadro de veteranos");
            Honours = honours ?? DefinitionTable<HonourDefinition>.Empty("Recompensa");
            var medals = new List<HonourDefinition>();
            var milestones = new List<HonourDefinition>();
            foreach (HonourDefinition d in Honours)
            {
                if (d.Kind == HonourKind.Board) HonoursBoard = d;
                else if (d.Kind == HonourKind.Medal) medals.Add(d);
                else milestones.Add(d);
            }

            Medals = medals;
            Milestones = milestones;
            Executive = executive ?? DefinitionTable<ExecutiveOrderDefinition>.Empty("Orden ejecutiva");
            var exo = new List<ExecutiveOrderDefinition>();
            foreach (ExecutiveOrderDefinition d in Executive)
            {
                if (d.Kind == ExecutiveKind.Cabinet) ExecutiveCabinet = d;
                else exo.Add(d);
            }

            ExecutiveOrders = exo;
            Incidents = incidents ?? DefinitionTable<IncidentDefinition>.Empty("Incidente táctico");
            var inc = new List<IncidentDefinition>();
            foreach (IncidentDefinition d in Incidents)
            {
                if (d.Kind == IncidentKind.Board) IncidentBoard = d;
                else inc.Add(d);
            }

            IncidentKinds = inc;
            Recon = recon ?? DefinitionTable<ReconDefinition>.Empty("Reconocimiento");
            var missions = new List<ReconDefinition>();
            foreach (ReconDefinition d in Recon)
            {
                if (d.Kind == ReconKind.Section) ReconSection = d;
                else missions.Add(d);
            }

            ReconMissions = missions;
            Board = board ?? DefinitionTable<DoctrineBoardDefinition>.Empty("Cuadro de mando doctrinal");
            var areas = new List<DoctrineBoardDefinition>();
            var origins = new List<DoctrineBoardDefinition>();
            var indicators = new List<DoctrineBoardDefinition>();
            foreach (DoctrineBoardDefinition d in Board)
            {
                if (d.Kind == DoctrineBoardKind.Board) BoardDefinition = d;
                else if (d.Kind == DoctrineBoardKind.Area) areas.Add(d);
                else if (d.Kind == DoctrineBoardKind.Origin) origins.Add(d);
                else indicators.Add(d);
            }

            BoardAreas = areas;
            BoardOrigins = origins;
            BoardIndicators = indicators;
            Contracts = contracts ?? DefinitionTable<ContractDefinition>.Empty("Contrato del Alto Mando");
            var offered = new List<ContractDefinition>();
            foreach (ContractDefinition d in Contracts)
            {
                if (d.Kind == ContractKind.Office) ContractOffice = d;
                else offered.Add(d);
            }

            ContractList = offered;
            Staff = staff ?? DefinitionTable<StaffDefinition>.Empty("Jefatura de Estado Mayor");
            var delegations = new List<StaffDefinition>();
            foreach (StaffDefinition d in Staff)
            {
                if (d.Kind == StaffKind.Office) StaffOffice = d;
                else delegations.Add(d);
            }

            StaffDelegations = delegations;
            Settings = settings ?? DefinitionTable<SettingDefinition>.Empty("Ajuste de mando");
            AudioDefinitions = audio ?? DefinitionTable<AudioDefinition>.Empty("Red de audio");
            Audio = new AudioCatalog(AudioDefinitions);
            TrendDefinitions = trends ?? DefinitionTable<TrendDefinition>.Empty("Serie de tendencia");
            Trends = new TrendCatalog(TrendDefinitions);
            GlossaryDefinitions = glossary ?? DefinitionTable<GlossaryDefinition>.Empty("Entrada de glosario");
            InstructionDefinitions = instruction ?? DefinitionTable<InstructionDefinition>.Empty("Paso de instrucción");
            InitialInstruction = new InstructionCatalog(InstructionDefinitions);
            NoticeDefinitions = notices ?? DefinitionTable<NoticeDefinition>.Empty("Clase de aviso");
            Notices = new NoticeCatalog(NoticeDefinitions);
            PaletteDefinitions = palette ?? DefinitionTable<PaletteDefinition>.Empty("Entrada de paleta");
            Palette = new PaletteCatalog(PaletteDefinitions);
            RecordDefinitions = records ?? DefinitionTable<RecordDefinition>.Empty("Cifra del registro de campaña");
            Records = new RecordCatalog(RecordDefinitions);
            WeatherDefinitions = weather ?? DefinitionTable<WeatherDefinition>.Empty("Estado del tiempo");
            Weather = new WeatherCatalog(WeatherDefinitions);
            DisplayDefinitions = display ?? DefinitionTable<DisplayDefinition>.Empty("Pantalla y ventana");
            Display = new DisplayCatalog(DisplayDefinitions);
            InspectionDefinitions = inspection ?? DefinitionTable<InspectionDefinition>.Empty("Ficha técnica");
            Inspection = new InspectionCatalog(InspectionDefinitions);
            OpeningDefinitions = opening ?? DefinitionTable<OpeningDefinition>.Empty("Plan de apertura");
            Opening = new OpeningCatalog(OpeningDefinitions);
            AbsenceDefinitions = absence ?? DefinitionTable<AbsenceDefinition>.Empty("Parte de ausencia");
            Absence = new AbsenceCatalog(AbsenceDefinitions);
            PersistenceDefinitions = persistence ?? DefinitionTable<PersistenceDefinition>.Empty("Registro de partida");
            Persistence = new PersistenceCatalog(PersistenceDefinitions);
            Style = style ?? StyleCatalog.Empty;
            ScenarioDefinitions = scenarios ?? DefinitionTable<ScenarioDefinition>.Empty("Escenario de campaña");
            Scenarios = new ScenarioCatalog(ScenarioDefinitions);
            foreach (CadreDefinition d in Cadres)
            {
                if (d.Kind == CadreKind.Front) CadreFront = d;
                else CadreRear = d;
            }

            var given = new List<string>();
            var surnames = new List<string>();
            foreach (NamePoolDefinition pool in NamePools) (pool.Kind == NamePoolKind.Given ? given : surnames).AddRange(pool.Names);
            GivenNames = given;
            Surnames = surnames;
            _perimeterBySector = new PerimeterDefinition[Sectors.Count];
            foreach (PerimeterDefinition p in Perimeters)
            {
                int index = Sectors.IndexOf(p.Sector.Id);
                if (index >= 0) _perimeterBySector[index] = p;
            }
            Origin = origin ?? "CÓDIGO";
            foreach (CaliberDefinition caliber in Calibers)
            {
                _caliberByBox[caliber.BoxItem.Index] = caliber;
                _caliberByRound[caliber.RoundItem.Index] = caliber;
            }

            _cargoByItem = new CargoDefinition[Items.Count];
            for (int i = 0; i < Items.Count; i++)
            {
                ItemDefinition item = Items[i];
                ItemId id = new ItemId(i);
                foreach (CargoDefinition rule in Cargo)
                {
                    if (!rule.Matches(id, item)) continue;
                    // La regla de artículo prevalece sobre la de categoría.
                    if (_cargoByItem[i] == null || (rule.HasItem && !_cargoByItem[i].HasItem)) _cargoByItem[i] = rule;
                }
            }
        }

        private readonly CargoDefinition[] _cargoByItem;

        public ItemCatalog Items { get; }

        public DefinitionTable<CaliberDefinition> Calibers { get; }

        public DefinitionTable<VehicleDefinition> Vehicles { get; }

        public DefinitionTable<SectorDefinition> Sectors { get; }

        public DefinitionTable<UpgradeDefinition> Upgrades { get; }

        public DefinitionTable<UnlockDefinition> Unlocks { get; }

        public DefinitionTable<RecipeDefinition> Recipes { get; }

        /// <summary>Depósitos por ubicación (árbol ubicación → depósito → artículo).</summary>
        public DefinitionTable<FacilityDefinition> Facilities { get; }

        /// <summary>Tipos de línea de producción automática (0.0.11).</summary>
        public DefinitionTable<LineDefinition> Lines { get; }

        /// <summary>Fuentes de la red eléctrica de retaguardia (0.0.15).</summary>
        public DefinitionTable<GeneratorDefinition> Generators { get; }

        /// <summary>Plantas de producción por tipo de línea: niveles, hitos y reformas (0.0.21).</summary>
        public DefinitionTable<PlantDefinition> Plants { get; }

        /// <summary>Servicios periódicos del parque móvil de Base Central (0.0.22).</summary>
        public DefinitionTable<MotorPoolDutyDefinition> MotorPool { get; }

        /// <summary>Nodos del mapa táctico de rutas: Base Central, depósitos intermedios y puestos avanzados (0.0.26).</summary>
        public DefinitionTable<RouteNodeDefinition> RouteNodes { get; }

        /// <summary>Rutas (tramos de doble sentido) del mapa táctico (0.0.26).</summary>
        public DefinitionTable<RouteDefinition> Routes { get; }

        /// <summary>Embalajes de carga de convoy: posiciones, masa con tara y minutos por unidad (0.0.29).</summary>
        public DefinitionTable<CargoDefinition> Cargo { get; }

        /// <summary>Depósitos avanzados que se pueden levantar en los depósitos intermedios (0.0.32).</summary>
        public DefinitionTable<DepotDefinition> Depots { get; }

        /// <summary>Obras de vías (0.0.37): apertura de vías secundarias, afirmado y puestos de control.</summary>
        public DefinitionTable<RoadWorkDefinition> RoadWorks { get; }

        /// <summary>Clases de restos en ruta por origen (salvage.json, 0.0.38).</summary>
        public DefinitionTable<SalvageKindDefinition> SalvageKinds { get; }

        /// <summary>Estaciones fijas y repetidores de la red de radio de tránsito (0.0.39).</summary>
        public DefinitionTable<RadioSiteDefinition> RadioSites { get; }

        /// <summary>Estructura del perímetro de cada sector: accesos, posiciones y flancos (perimeter.json, 0.0.41).</summary>
        public DefinitionTable<PerimeterDefinition> Perimeters { get; }

        /// <summary>Escuadras tipo de las guarniciones (squads.json, 0.0.42).</summary>
        public DefinitionTable<SquadDefinition> Squads { get; }

        /// <summary>Escala de empleos de tropa y suboficiales, de menor a mayor grado (ranks.json, 0.0.43).</summary>
        public DefinitionTable<RankDefinition> Ranks { get; }

        /// <summary>Relaciones de nombres de la filiación (names.json, 0.0.43).</summary>
        public DefinitionTable<NamePoolDefinition> NamePools { get; }

        /// <summary>Clases de infectados (0.0.44).</summary>
        public DefinitionTable<InfectedDefinition> Infected { get; }

        /// <summary>Fases de la amenaza por día del enlace, ordenadas (0.0.44).</summary>
        public DefinitionTable<ThreatStageDefinition> ThreatStages { get; }

        /// <summary>Fase de la amenaza que rige el día del enlace dado (null sin fases).</summary>
        public ThreatStageDefinition StageForDay(int day)
        {
            ThreatStageDefinition stage = null;
            for (int i = 0; i < ThreatStages.Count; i++) if (ThreatStages[i].FromDay <= day) stage = ThreatStages[i];
            return stage;
        }

        /// <summary>Factores del índice de integridad de sector, ordenados (0.0.46).</summary>
        public DefinitionTable<IntegrityFactorDefinition> IntegrityFactors { get; }

        /// <summary>Estados de sector, de mejor a peor (0.0.46).</summary>
        public DefinitionTable<SectorStatusDefinition> SectorStatuses { get; }

        /// <summary>Planes de recaptura de los sectores caídos (recovery.json, 0.0.47).</summary>
        public DefinitionTable<RecoveryPlanDefinition> RecoveryPlans { get; }

        private readonly SectorStatusDefinition[] _statusByKind = new SectorStatusDefinition[4];

        /// <summary>Niveles del tiempo restante de combate, de mejor a peor (endurance.json, 0.0.48).</summary>
        public DefinitionTable<EnduranceLevelDefinition> EnduranceLevels { get; }

        private readonly EnduranceLevelDefinition[] _enduranceByLevel = new EnduranceLevelDefinition[5];

        /// <summary>Misiones de fuego de las secciones de morteros (firesupport.json, 0.0.49).</summary>
        public DefinitionTable<FireMissionDefinition> FireMissions { get; }

        private readonly FireMissionDefinition[] _missionByKind = new FireMissionDefinition[3];

        /// <summary>Niveles de fatiga de las escuadras, de mejor a peor (fatigue.json, 0.0.50).</summary>
        public DefinitionTable<FatigueLevelDefinition> FatigueLevels { get; }

        private readonly FatigueLevelDefinition[] _fatigueByLevel = new FatigueLevelDefinition[5];

        /// <summary>Definición de un nivel de fatiga (null si el catálogo no la tiene).</summary>
        public FatigueLevelDefinition FatigueOf(FatigueLevel level)
        {
            int i = (int)level;
            return i >= 0 && i < _fatigueByLevel.Length ? _fatigueByLevel[i] : null;
        }

        /// <summary>Grados de sostenimiento de los sectores (0.0.51).</summary>
        public DefinitionTable<HoldGradeDefinition> HoldGrades { get; }

        private readonly HoldGradeDefinition[] _gradeByGrade = new HoldGradeDefinition[3];

        /// <summary>Definición de un grado de sostenimiento (null si el catálogo no la tiene).</summary>
        public HoldGradeDefinition GradeOf(HoldGrade grade)
        {
            int i = (int)grade;
            return i >= 0 && i < _gradeByGrade.Length ? _gradeByGrade[i] : null;
        }

        /// <summary>Niveles de explotación de los sectores sostenidos (0.0.51).</summary>
        public DefinitionTable<ExploitationDefinition> Exploitations { get; }

        private readonly ExploitationDefinition[] _exploitationByLevel = new ExploitationDefinition[3];

        /// <summary>Definición de un nivel de explotación (null si el catálogo no la tiene).</summary>
        public ExploitationDefinition ExploitationOf(ExploitationLevel level)
        {
            int i = (int)level;
            return i >= 0 && i < _exploitationByLevel.Length ? _exploitationByLevel[i] : null;
        }

        /// <summary>Escalones de amenaza del monitor del frente (0.0.52).</summary>
        public DefinitionTable<ThreatBandDefinition> ThreatBands { get; }

        private readonly ThreatBandDefinition[] _bandByBand = new ThreatBandDefinition[5];

        /// <summary>Reglas de alerta crítica del oficial de guardia (0.0.53).</summary>
        public DefinitionTable<AlertRuleDefinition> AlertRules { get; }

        /// <summary>Planes de evacuación de los sectores (0.0.54).</summary>
        public DefinitionTable<EvacuationPlanDefinition> EvacuationPlans { get; }

        private readonly FrontAssessmentDefinition[] _assessmentByLevel = new FrontAssessmentDefinition[4];
        private readonly TensionFactorDefinition[] _factorByFactor = new TensionFactorDefinition[5];

        /// <summary>Escalones de la valoración del frente de la Jefatura de Operaciones (0.0.55).</summary>
        public DefinitionTable<FrontAssessmentDefinition> FrontAssessments { get; }

        /// <summary>Factores de tensión de los sectores (0.0.55).</summary>
        public DefinitionTable<TensionFactorDefinition> TensionFactors { get; }

        /// <summary>Definición de un escalón de la valoración (null si el catálogo no la tiene).</summary>
        public FrontAssessmentDefinition AssessmentOf(FrontAssessment level) => (int)level >= 0 && (int)level < _assessmentByLevel.Length ? _assessmentByLevel[(int)level] : null;

        /// <summary>Escalón que rige con un índice de tensión del frente.</summary>
        public FrontAssessment AssessmentFor(int index)
        {
            FrontAssessment level = FrontAssessment.Stable;
            for (int i = 0; i < _assessmentByLevel.Length; i++) if (_assessmentByLevel[i] != null && index >= _assessmentByLevel[i].From) level = (FrontAssessment)i;
            return level;
        }

        /// <summary>Definición de un factor de tensión (null si el catálogo no la tiene).</summary>
        private readonly TradeDefinition[] _tradeByTrade = new TradeDefinition[5];
        /// <summary>Nivel de la orden de RACIÓN EXTRAORDINARIA (0.0.58): la última de las cuatro órdenes de racionamiento.</summary>
        public const int ExtraRationOrder = 3;

        private readonly RationingDefinition[] _rationOrders = new RationingDefinition[ExtraRationOrder + 1];
        private readonly RationingDefinition[] _rationStates = new RationingDefinition[4];
        private readonly ExperienceDefinition[] _grades = new ExperienceDefinition[GradeCount];

        /// <summary>Grados de veteranía del personal de retaguardia (0.0.57).</summary>
        public const int GradeCount = 4;

        /// <summary>Escalón del grado que rinde 1 (TITULAR).</summary>
        public const int NeutralGrade = 1;

        /// <summary>Grados, instrucción, accidentes y servicio de la veteranía (0.0.57).</summary>
        public DefinitionTable<ExperienceDefinition> Experience { get; }

        public ExperienceDefinition Instruction { get; private set; }

        public ExperienceDefinition Accidents { get; private set; }

        public ExperienceDefinition Service { get; private set; }

        // ---------------------------------------------------------------- Moral (0.0.58)

        private readonly MoraleDefinition[] _moraleLevels = new MoraleDefinition[5];

        public DefinitionTable<MoraleDefinition> Morale { get; }

        /// <summary>Moral de las escuadras del frente (null sin moral).</summary>
        public MoraleDefinition FrontMorale { get; private set; }

        /// <summary>Moral de la retaguardia (null sin moral).</summary>
        public MoraleDefinition RearMorale { get; private set; }

        /// <summary>Rancho caliente al frente (null sin moral).</summary>
        public MoraleDefinition Mess { get; private set; }

        /// <summary>Hay los cinco niveles, la moral del frente, la de la retaguardia y el rancho.</summary>
        public bool HasMorale
        {
            get
            {
                for (int i = 0; i < _moraleLevels.Length; i++) if (_moraleLevels[i] == null) return false;
                return FrontMorale != null && RearMorale != null && Mess != null;
            }
        }

        /// <summary>Nivel de moral por escalón (null fuera de escala o sin moral).</summary>
        public MoraleDefinition MoraleOf(MoraleLevel level) => (int)level < _moraleLevels.Length ? _moraleLevels[(int)level] : null;

        /// <summary>
        /// Nivel de moral para unos puntos, con histéresis: se sube a un nivel al alcanzar su umbral y se pierde
        /// al caer por debajo del umbral menos su margen. Sin catálogo de moral, FIRME.
        /// </summary>
        public MoraleLevel MoraleLevelFor(double value, MoraleLevel current)
        {
            if (_moraleLevels[0] == null) return MoraleLevel.Steady;
            int level = 0;
            for (int i = _moraleLevels.Length - 1; i >= 0; i--)
            {
                MoraleDefinition d = _moraleLevels[i];
                if (d == null) continue;
                double from = i <= (int)current ? d.From - d.Margin : d.From;
                if (value >= from - 1e-9)
                {
                    level = i;
                    break;
                }
            }

            return (MoraleLevel)level;
        }

        /// <summary>Sección Técnica de Investigación, ramas y expedientes (0.0.59).</summary>
        public DefinitionTable<ResearchDefinition> Research { get; }

        /// <summary>La Sección Técnica de Investigación (null sin research.json).</summary>
        public ResearchDefinition ResearchOffice { get; private set; }

        /// <summary>Ramas de estudio por orden.</summary>
        public IReadOnlyList<ResearchDefinition> ResearchBranches { get; private set; }

        /// <summary>Expedientes por orden.</summary>
        public IReadOnlyList<ResearchDefinition> ResearchFiles { get; private set; }

        /// <summary>Hay sección, al menos una rama y al menos un expediente.</summary>
        public bool HasResearch => ResearchOffice != null && ResearchBranches.Count > 0 && ResearchFiles.Count > 0;

        /// <summary>Repliegue estratégico y méritos de la valoración (0.0.60).</summary>
        public DefinitionTable<PrestigeDefinition> Prestige { get; }

        /// <summary>El repliegue estratégico (null sin prestige.json).</summary>
        public PrestigeDefinition Regroup { get; private set; }

        /// <summary>Méritos de la valoración del Alto Mando, en orden.</summary>
        public IReadOnlyList<PrestigeDefinition> Merits { get; private set; }

        public bool HasPrestige => Regroup != null && Merits.Count > 0;

        /// <summary>Oficina, ramas y expedientes de doctrina (0.0.61).</summary>
        public DefinitionTable<DoctrineDefinition> Doctrine { get; }

        /// <summary>La Oficina de Doctrina (null sin doctrine.json).</summary>
        public DoctrineDefinition DoctrineOffice { get; private set; }

        /// <summary>Ramas de doctrina, en orden.</summary>
        public IReadOnlyList<DoctrineDefinition> DoctrineBranches { get; private set; }

        /// <summary>Expedientes de doctrina, en orden.</summary>
        public IReadOnlyList<DoctrineDefinition> DoctrineDocuments { get; private set; }

        /// <summary>Hay oficina, al menos una rama y al menos un expediente.</summary>
        public bool HasDoctrine => DoctrineOffice != null && DoctrineBranches.Count > 0 && DoctrineDocuments.Count > 0;

        /// <summary>Árbol permanente de doctrina (tree.json, 0.0.62): junta, ramas y normas.</summary>
        public DefinitionTable<DoctrineTreeDefinition> Tree { get; }

        /// <summary>La Junta de Doctrina; null si el catálogo no trae árbol.</summary>
        public DoctrineTreeDefinition TreeBoard { get; private set; }

        /// <summary>Ramas del árbol por orden.</summary>
        public IReadOnlyList<DoctrineTreeDefinition> TreeBranches { get; private set; }

        /// <summary>Normas permanentes por orden.</summary>
        public IReadOnlyList<DoctrineTreeDefinition> TreeNodes { get; private set; }

        public bool HasTree => TreeBoard != null && TreeBranches.Count > 0 && TreeNodes.Count > 0;

        /// <summary>Cuadro de veteranos que pasa con el repliegue (cadre.json, 0.0.63).</summary>
        public DefinitionTable<CadreDefinition> Cadres { get; }

        /// <summary>Veteranos de la guarnición, o null.</summary>
        public CadreDefinition CadreFront { get; private set; }

        /// <summary>Maestros de retaguardia, o null.</summary>
        public CadreDefinition CadreRear { get; private set; }

        public bool HasCadre => CadreFront != null || CadreRear != null;

        /// <summary>Junta de Recompensas, condecoraciones e hitos del mando (honours.json, 0.0.64).</summary>
        public DefinitionTable<HonourDefinition> Honours { get; }

        public HonourDefinition HonoursBoard { get; private set; }

        /// <summary>Condecoraciones por orden de precedencia.</summary>
        public IReadOnlyList<HonourDefinition> Medals { get; private set; }

        /// <summary>Hitos del mando por orden.</summary>
        public IReadOnlyList<HonourDefinition> Milestones { get; private set; }

        public bool HasHonours => HonoursBoard != null;

        /// <summary>Gabinete del Mando y órdenes ejecutivas (0.0.65).</summary>
        public DefinitionTable<ExecutiveOrderDefinition> Executive { get; }

        public ExecutiveOrderDefinition ExecutiveCabinet { get; private set; }

        public IReadOnlyList<ExecutiveOrderDefinition> ExecutiveOrders { get; private set; }

        public bool HasExecutive => ExecutiveCabinet != null && ExecutiveOrders.Count > 0;

        /// <summary>incidents.json (0.0.66): Centro de Operaciones Tácticas y clases de incidente táctico.</summary>
        public DefinitionTable<IncidentDefinition> Incidents { get; }

        public IncidentDefinition IncidentBoard { get; private set; }

        public IReadOnlyList<IncidentDefinition> IncidentKinds { get; private set; }

        public bool HasIncidents => IncidentBoard != null && IncidentKinds.Count > 0;

        /// <summary>recon.json (0.0.67): Sección de Reconocimiento y clases de misión.</summary>
        public DefinitionTable<ReconDefinition> Recon { get; }

        public ReconDefinition ReconSection { get; private set; }

        public IReadOnlyList<ReconDefinition> ReconMissions { get; private set; }

        public bool HasRecon => ReconSection != null && ReconMissions.Count > 0;

        /// <summary>board.json (0.0.68): Cuadro de Mando Doctrinal.</summary>
        public DefinitionTable<DoctrineBoardDefinition> Board { get; }

        public DoctrineBoardDefinition BoardDefinition { get; private set; }

        public IReadOnlyList<DoctrineBoardDefinition> BoardAreas { get; private set; }

        public IReadOnlyList<DoctrineBoardDefinition> BoardOrigins { get; private set; }

        public IReadOnlyList<DoctrineBoardDefinition> BoardIndicators { get; private set; }

        public bool HasBoard => BoardDefinition != null && BoardAreas.Count > 0 && BoardOrigins.Count > 0 && BoardIndicators.Count > 0;

        /// <summary>contracts.json (0.0.69): Enlace del Alto Mando y contratos del pliego.</summary>
        public DefinitionTable<ContractDefinition> Contracts { get; }

        public ContractDefinition ContractOffice { get; private set; }

        public IReadOnlyList<ContractDefinition> ContractList { get; private set; }

        public bool HasContracts => ContractOffice != null && ContractList.Count > 0;

        /// <summary>Jefatura de Estado Mayor y competencias delegables (0.0.70).</summary>
        public DefinitionTable<StaffDefinition> Staff { get; }

        public StaffDefinition StaffOffice { get; private set; }

        /// <summary>Competencias delegables en orden.</summary>
        public IReadOnlyList<StaffDefinition> StaffDelegations { get; private set; }

        public bool HasStaff => StaffOffice != null && StaffDelegations.Count > 0;

        /// <summary>Ajustes de la consola de mando (0.0.71), en orden de sección y de panel.</summary>
        public DefinitionTable<SettingDefinition> Settings { get; }

        public bool HasSettings => Settings.Count > 0;

        /// <summary>audio.json (0.0.72): canales, señales, disparadores y lechos de la red de audio táctica.</summary>
        public DefinitionTable<AudioDefinition> AudioDefinitions { get; }

        /// <summary>La red de audio por clases, con referencias resueltas.</summary>
        public AudioCatalog Audio { get; }

        public bool HasAudio => !Audio.IsEmpty;

        /// <summary>trends.json (0.0.74): resoluciones del registrador y series de la pestaña TENDENCIAS.</summary>
        public DefinitionTable<TrendDefinition> TrendDefinitions { get; }

        /// <summary>El registrador de tendencias por clases.</summary>
        public TrendCatalog Trends { get; }

        public bool HasTrends => !Trends.IsEmpty;

        /// <summary>glossary.json (0.0.75): secciones, términos y fuentes del glosario.</summary>
        public DefinitionTable<GlossaryDefinition> GlossaryDefinitions { get; }

        /// <summary>El glosario resuelto, con las fichas derivadas del catálogo (se construye al primer uso).</summary>
        public GlossaryCatalog Glossary => _glossary ?? (_glossary = GlossaryCatalog.Build(this, GlossaryDefinitions));

        private GlossaryCatalog _glossary;

        public bool HasGlossary => GlossaryDefinitions.Count > 0;

        /// <summary>instruction.json (0.0.76): pasos de la instrucción inicial.</summary>
        public DefinitionTable<InstructionDefinition> InstructionDefinitions { get; }

        /// <summary>Los pasos de la instrucción inicial en su orden.</summary>
        public InstructionCatalog InitialInstruction { get; }

        public bool HasInitialInstruction => !InitialInstruction.IsEmpty;

        /// <summary>Clases de la bandeja de avisos (notices.json, 0.0.77).</summary>
        public DefinitionTable<NoticeDefinition> NoticeDefinitions { get; }

        public NoticeCatalog Notices { get; }

        public bool HasNotices => !Notices.IsEmpty;

        /// <summary>Entradas de la paleta de órdenes (palette.json, 0.0.78).</summary>
        public DefinitionTable<PaletteDefinition> PaletteDefinitions { get; }

        public PaletteCatalog Palette { get; }

        public bool HasPalette => !Palette.IsEmpty;

        /// <summary>Cifras del registro de campaña (records.json, 0.0.80).</summary>
        public DefinitionTable<RecordDefinition> RecordDefinitions { get; }

        public RecordCatalog Records { get; }

        public bool HasRecords => !Records.IsEmpty;

        /// <summary>Estados del tiempo en el teatro de operaciones (weather.json, 0.0.81).</summary>
        public DefinitionTable<WeatherDefinition> WeatherDefinitions { get; }

        /// <summary>Estados del tiempo resueltos: estado inicial y pasos enlazados.</summary>
        public WeatherCatalog Weather { get; }

        public bool HasWeather => !Weather.IsEmpty;

        /// <summary>Pantalla y ventana (display.json, 0.0.84): marco de referencia, proporciones y modos de ventana.</summary>
        public DefinitionTable<DisplayDefinition> DisplayDefinitions { get; }

        public DisplayCatalog Display { get; }

        public bool HasDisplay => !Display.IsEmpty;

        /// <summary>Fichas técnicas y umbrales de sus magnitudes (0.0.85).</summary>
        public DefinitionTable<InspectionDefinition> InspectionDefinitions { get; }

        /// <summary>Lectura de inspection.json: una ficha por clase de unidad y un umbral por magnitud.</summary>
        public InspectionCatalog Inspection { get; }

        public bool HasInspection => !Inspection.IsEmpty;

        /// <summary>Plan de apertura del Alto Mando: fases de apoyo desde el enlace con los sectores e hitos de apertura (0.0.86).</summary>
        public DefinitionTable<OpeningDefinition> OpeningDefinitions { get; }

        /// <summary>Lectura de opening.json.</summary>
        public OpeningCatalog Opening { get; }

        public bool HasOpening => !Opening.IsEmpty;

        /// <summary>Parte de ausencia (0.0.92): secciones y renglones del parte al volver y reglas de alto del cómputo.</summary>
        public DefinitionTable<AbsenceDefinition> AbsenceDefinitions { get; }

        /// <summary>Lectura de absence.json.</summary>
        public AbsenceCatalog Absence { get; }

        public bool HasAbsence => !Absence.IsEmpty;

        /// <summary>Registros de la partida guardada (0.0.93): qué guarda cada subsistema, desde qué versión y si pasa al legado.</summary>
        public DefinitionTable<PersistenceDefinition> PersistenceDefinitions { get; }

        /// <summary>Lectura de persistence.json.</summary>
        public PersistenceCatalog Persistence { get; }

        public bool HasPersistence => !Persistence.IsEmpty;

        /// <summary>Norma de redacción (0.0.94): reglas de texto, homógrafos, familias de abreviaturas y cuadro de abreviaturas.</summary>
        public StyleCatalog Style { get; }

        /// <summary>Escenarios de campaña y dificultad (0.0.95), tal cual en scenarios.json.</summary>
        public DefinitionTable<ScenarioDefinition> ScenarioDefinitions { get; }

        /// <summary>Reglas admitidas y escenarios por grado (0.0.95).</summary>
        public ScenarioCatalog Scenarios { get; }

        public bool HasScenarios => !Scenarios.IsEmpty;

        public bool HasStyle => !Style.IsEmpty;

        /// <summary>Hay los cuatro grados, la instrucción, los accidentes y el servicio.</summary>
        public bool HasExperience
        {
            get
            {
                for (int i = 0; i < _grades.Length; i++) if (_grades[i] == null) return false;
                return Instruction != null && Accidents != null && Service != null;
            }
        }

        /// <summary>Grado de veteranía por escalón (0 bisoño … 3 decano).</summary>
        public ExperienceDefinition GradeOf(int level) => level >= 0 && level < _grades.Length ? _grades[level] : null;

        /// <summary>Escalón del grado que rige con los días de experiencia indicados (titular sin catálogo de veteranía).</summary>
        public int GradeFor(double days)
        {
            if (_grades[0] == null) return NeutralGrade;
            for (int i = _grades.Length - 1; i >= 0; i--)
            {
                if (_grades[i] != null && days >= _grades[i].FromDays - 1e-9) return i;
            }

            return 0;
        }

        /// <summary>Rendimiento por cabeza con los días de experiencia indicados (1 sin catálogo de veteranía).</summary>
        public double GradeEfficiency(double days)
        {
            ExperienceDefinition g = GradeOf(GradeFor(days));
            return g != null ? g.Efficiency : 1;
        }

        /// <summary>
        /// Riesgo de accidente al día con los días de experiencia indicados: el del grado al entrar en él,
        /// bajando linealmente hasta el del grado siguiente (0 sin catálogo de veteranía).
        /// </summary>
        public double AccidentRate(double days)
        {
            int level = GradeFor(days);
            ExperienceDefinition g = GradeOf(level), next = GradeOf(level + 1);
            if (g == null) return 0;
            if (next == null || next.FromDays <= g.FromDays) return g.Accidents;
            double t = Math.Max(0, Math.Min(1, (days - g.FromDays) / (next.FromDays - g.FromDays)));
            return g.Accidents + (next.Accidents - g.Accidents) * t;
        }

        /// <summary>Oficios del personal de retaguardia (0.0.56), en el orden de <see cref="RearTrade"/>.</summary>
        public DefinitionTable<TradeDefinition> Trades { get; }

        /// <summary>Intendencia, órdenes y estados de ración (0.0.56).</summary>
        public DefinitionTable<RationingDefinition> Rationing { get; }

        /// <summary>Intendencia de la base: cupo diario, cupo de incorporaciones y comidas (0.0.56).</summary>
        public RationingDefinition Commissary { get; private set; }

        public TradeDefinition TradeOf(RearTrade trade) => (int)trade >= 0 && (int)trade < _tradeByTrade.Length ? _tradeByTrade[(int)trade] : null;

        /// <summary>Orden de racionamiento por escalón (0 normal, 1 reducida, 2 mínima).</summary>
        public RationingDefinition RationOrderOf(int level) => level >= 0 && level < _rationOrders.Length ? _rationOrders[level] : null;

        /// <summary>Estado de ración por escalón (0 completa … 3 sin ración).</summary>
        public RationingDefinition RationStateOf(int level) => level >= 0 && level < _rationStates.Length ? _rationStates[level] : null;

        /// <summary>Estado de ración que rige con la fracción de ración media indicada.</summary>
        public int RationStateFor(double fraction)
        {
            for (int i = 0; i < _rationStates.Length; i++)
            {
                if (_rationStates[i] != null && fraction >= _rationStates[i].From - 1e-9) return i;
            }

            return _rationStates.Length - 1;
        }

        public TensionFactorDefinition FactorOf(TensionFactor factor) => (int)factor >= 0 && (int)factor < _factorByFactor.Length ? _factorByFactor[(int)factor] : null;

        /// <summary>Definición de un escalón de amenaza (null si el catálogo no la tiene).</summary>
        public ThreatBandDefinition BandOf(ThreatBand band)
        {
            int i = (int)band;
            return i >= 0 && i < _bandByBand.Length ? _bandByBand[i] : null;
        }

        /// <summary>Definición de una clase de misión de fuego (null si el catálogo no la tiene).</summary>
        public FireMissionDefinition MissionOf(FireMissionKind kind)
        {
            int i = (int)kind;
            return i >= 0 && i < _missionByKind.Length ? _missionByKind[i] : null;
        }

        /// <summary>Definición de un nivel del tiempo restante de combate (null si el catálogo no la tiene).</summary>
        public EnduranceLevelDefinition LevelOf(EnduranceLevel level)
        {
            int i = (int)level;
            return i >= 0 && i < _enduranceByLevel.Length ? _enduranceByLevel[i] : null;
        }

        /// <summary>Definición de un estado de sector (null si el catálogo no la tiene).</summary>
        public SectorStatusDefinition StatusOf(SectorStatus status)
        {
            int i = (int)status;
            return i >= 0 && i < _statusByKind.Length ? _statusByKind[i] : null;
        }

        /// <summary>Clase de infectado de un tipo (null si el catálogo no la tiene).</summary>
        public InfectedDefinition InfectedOf(InfectedKind kind)
        {
            for (int i = 0; i < Infected.Count; i++) if (Infected[i].Kind == kind) return Infected[i];
            return null;
        }

        /// <summary>Nombres de pila de todas las relaciones, en orden.</summary>
        public IReadOnlyList<string> GivenNames { get; }

        /// <summary>Apellidos de todas las relaciones, en orden.</summary>
        public IReadOnlyList<string> Surnames { get; }

        /// <summary>Empleo inmediatamente superior, o null en lo alto de la escala.</summary>
        public RankDefinition NextRank(RankDefinition rank) => rank != null && rank.Index + 1 < Ranks.Count ? Ranks[rank.Index + 1] : null;

        /// <summary>Primer empleo con mando accidental (el cabo), o el más alto si ninguno lo tiene.</summary>
        public RankDefinition FirstCommandRank
        {
            get
            {
                for (int i = 0; i < Ranks.Count; i++) if (Ranks[i].Command) return Ranks[i];
                return Ranks.Count > 0 ? Ranks[Ranks.Count - 1] : null;
            }
        }

        private readonly PerimeterDefinition[] _perimeterBySector;

        /// <summary>Perímetro del sector (null si no tiene).</summary>
        public PerimeterDefinition PerimeterOf(SectorDefinition sector)
        {
            if (sector == null) return null;
            int index = Sectors.IndexOf(sector.Id);
            return index >= 0 && index < _perimeterBySector.Length ? _perimeterBySector[index] : null;
        }

        /// <summary>Posiciones de fortificación de todo el perímetro.</summary>
        public int FieldPositions
        {
            get
            {
                int n = 0;
                foreach (PerimeterDefinition p in Perimeters) n += p.Positions.Count;
                return n;
            }
        }

        private readonly SalvageKindDefinition[] _salvageBySource = new SalvageKindDefinition[SalvageSources.Count];

        /// <summary>Clase de restos del origen indicado (null sin catálogo de salvamento).</summary>
        public SalvageKindDefinition SalvageKindOf(SalvageSource source)
        {
            int i = (int)source;
            return i >= 0 && i < _salvageBySource.Length ? _salvageBySource[i] : null;
        }

        /// <summary>Depósito avanzado del nodo (null si el nodo no admite).</summary>
        public DepotDefinition DepotAt(RouteNodeDefinition node)
        {
            if (node == null) return null;
            foreach (DepotDefinition d in Depots)
            {
                if (d.Node == node) return d;
            }

            return null;
        }

        /// <summary>Embalaje con que viaja el artículo en convoy (null: no se transporta).</summary>
        public CargoDefinition CargoOf(ItemId item)
        {
            return item.Index >= 0 && item.Index < _cargoByItem.Length ? _cargoByItem[item.Index] : null;
        }

        /// <summary>Nodo de Base Central (null si el catálogo no tiene red de rutas).</summary>
        /// <summary>Rutas de la red principal (sin las vías secundarias de 0.0.37).</summary>
        public int MainRoutes
        {
            get
            {
                int n = 0;
                foreach (RouteDefinition r in Routes)
                {
                    if (!r.Secondary) n++;
                }

                return n;
            }
        }

        public RouteNodeDefinition BaseNode
        {
            get
            {
                foreach (RouteNodeDefinition n in RouteNodes)
                {
                    if (n.Kind == RouteNodeKind.Base) return n;
                }

                return null;
            }
        }

        /// <summary>Puesto avanzado que sirve al sector (null si no tiene).</summary>
        public RouteNodeDefinition OutpostOf(SectorDefinition sector)
        {
            foreach (RouteNodeDefinition n in RouteNodes)
            {
                if (n.Sector == sector) return n;
            }

            return null;
        }

        /// <summary>Planta de un tipo de línea (null si no tiene).</summary>
        public PlantDefinition PlantOf(LineDefinition line) => line != null ? line.Plant : null;

        /// <summary>Procedencia del catálogo (directorio, Resources o memoria).</summary>
        public string Origin { get; }

        public bool TryGetCaliberForBox(ItemId box, out CaliberDefinition caliber) => _caliberByBox.TryGetValue(box.Index, out caliber);

        public bool TryGetCaliberForRound(ItemId round, out CaliberDefinition caliber) => _caliberByRound.TryGetValue(round.Index, out caliber);

        /// <summary>Carga el catálogo del proyecto desde disco (pruebas, herramientas, simulación sin cabeza). Se cachea.</summary>
        public static GameCatalog LoadDefault()
        {
            lock (DefaultLock)
            {
                if (_default == null)
                {
                    _default = CatalogLoader.Load(new DirectoryCatalogSource(CatalogLocator.FindDirectory()));
                }

                return _default;
            }
        }

        public static GameCatalog Load(ICatalogSource source)
        {
            return CatalogLoader.Load(source ?? throw new ArgumentNullException(nameof(source)));
        }

        public string Summary()
        {
            var sb = new StringBuilder();
            sb.Append(Items.Count).Append(" ARTÍCULOS, ")
                .Append(Calibers.Count).Append(" CALIBRES, ")
                .Append(Vehicles.Count).Append(" VEHÍCULOS, ")
                .Append(Sectors.Count).Append(" SECTORES, ")
                .Append(Upgrades.Count).Append(" MEJORAS, ")
                .Append(Unlocks.Count).Append(" AUTORIZACIONES, ")
                .Append(Recipes.Count).Append(" RECETAS, ")
                .Append(Facilities.Count).Append(" DEPÓSITOS, ")
                .Append(Lines.Count).Append(" TIPOS DE LÍNEA, ")
                .Append(Generators.Count).Append(" FUENTES DE ENERGÍA, ")
                .Append(Plants.Count).Append(" PLANTAS, ")
                .Append(MotorPool.Count).Append(" SERVICIOS DE FLOTA, ")
                .Append(RouteNodes.Count).Append(" NODOS DE RUTA, ")
                .Append(MainRoutes).Append(" RUTAS Y ").Append(Routes.Count - MainRoutes).Append(" VÍAS SECUNDARIAS, ")
                .Append(Cargo.Count).Append(" EMBALAJES DE CARGA, ")
                .Append(Depots.Count).Append(" DEPÓSITOS AVANZADOS, ")
                .Append(RoadWorks.Count).Append(" OBRAS DE VÍAS, ")
                .Append(SalvageKinds.Count).Append(" CLASES DE RESTOS EN RUTA, ")
                .Append(RadioSites.Count).Append(" EMPLAZAMIENTOS DE RADIO, ")
                .Append(FieldPositions).Append(" POSICIONES DEL PERÍMETRO, ")
                .Append(Squads.Count).Append(" ESCUADRAS TIPO, ")
                .Append(Ranks.Count).Append(" EMPLEOS, ")
                .Append(Infected.Count).Append(" CLASES DE INFECTADOS, ")
                .Append(ThreatStages.Count).Append(" FASES DE LA AMENAZA");
            return sb.ToString();
        }
    }
}
