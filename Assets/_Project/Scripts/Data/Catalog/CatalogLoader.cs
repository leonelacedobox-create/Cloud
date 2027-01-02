using System;
using System.Collections.Generic;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Catalog
{
    /// <summary>Nombres de los documentos del catálogo y versión de esquema.</summary>
    public static class CatalogDocuments
    {
        public const int SchemaVersion = 1;

        public const string Items = "items";
        public const string Calibers = "calibers";
        public const string Vehicles = "vehicles";
        public const string Sectors = "sectors";
        public const string Upgrades = "upgrades";
        public const string Unlocks = "unlocks";
        public const string Recipes = "recipes";
        public const string Storage = "storage";
        public const string Lines = "lines";
        public const string Power = "power";
        public const string Plants = "plants";
        public const string MotorPool = "motorpool";
        public const string RouteNodes = "routenodes";
        public const string Routes = "routes";
        public const string Cargo = "cargo";
        public const string Depots = "depots";
        public const string RoadWorks = "roadworks";

        /// <summary>Clases de restos en ruta (0.0.38).</summary>
        public const string Salvage = "salvage";
        public const string Radio = "radio";

        public const string Perimeter = "perimeter";

        public const string Squads = "squads";

        /// <summary>Empleos de tropa y suboficiales (0.0.43).</summary>
        public const string Ranks = "ranks";

        /// <summary>Relaciones de nombres y apellidos para la filiación (0.0.43).</summary>
        public const string Names = "names";

        /// <summary>Clases de infectados (0.0.44).</summary>
        public const string Infected = "infected";

        /// <summary>Fases de la amenaza (0.0.44).</summary>
        public const string Threat = "threat";

        /// <summary>Factores del índice de integridad de sector (0.0.46).</summary>
        public const string Integrity = "integrity";

        /// <summary>Estados de sector: umbrales, histéresis y control del interior (0.0.46).</summary>
        public const string SectorStatus = "sectorstatus";

        /// <summary>Planes de recaptura de los sectores caídos (0.0.47).</summary>
        public const string Recovery = "recovery";

        /// <summary>Niveles del tiempo restante de combate (0.0.48).</summary>
        public const string Endurance = "endurance";

        /// <summary>Misiones de fuego de las secciones de morteros (0.0.49).</summary>
        public const string FireSupport = "firesupport";

        /// <summary>Niveles de fatiga de las escuadras del frente (0.0.50).</summary>
        public const string Fatigue = "fatigue";

        /// <summary>Grados de sostenimiento de los sectores (0.0.51).</summary>
        public const string HoldGrades = "holdgrades";

        /// <summary>Niveles de explotación de los sectores sostenidos (0.0.51).</summary>
        public const string Exploitation = "exploitation";

        /// <summary>Escalones de amenaza del monitor del frente (0.0.52).</summary>
        public const string ThreatBands = "threatbands";

        /// <summary>Reglas de alerta crítica del oficial de guardia (0.0.53).</summary>
        public const string Alerts = "alerts";

        /// <summary>Planes de evacuación de los sectores (0.0.54).</summary>
        public const string Evacuation = "evacuation";

        /// <summary>Escalones de la valoración del frente (0.0.55).</summary>
        public const string Assessment = "assessment";

        /// <summary>Factores de tensión de los sectores (0.0.55).</summary>
        public const string Tension = "tension";

        /// <summary>Oficios del personal de retaguardia (0.0.56).</summary>
        public const string Trades = "trades";

        /// <summary>Intendencia, órdenes y estados de ración (0.0.56).</summary>
        public const string Rationing = "rationing";

        /// <summary>Grados de veteranía, instrucción, accidentes y servicio del personal de retaguardia (0.0.57).</summary>
        public const string Experience = "experience";

        /// <summary>Moral operativa del frente y de la retaguardia y rancho caliente (0.0.58).</summary>
        public const string Morale = "morale";

        /// <summary>Sección Técnica de Investigación, ramas y expedientes (0.0.59).</summary>
        public const string Research = "research";

        /// <summary>Repliegue estratégico y méritos de la valoración (0.0.60).</summary>
        public const string Prestige = "prestige";

        public const string Doctrine = "doctrine";
        public const string Tree = "tree";
        public const string Cadre = "cadre";

        /// <summary>Junta de Recompensas, condecoraciones e hitos del mando (0.0.64).</summary>
        public const string Honours = "honours";

        /// <summary>Gabinete del Mando y órdenes ejecutivas con enfriamiento (0.0.65).</summary>
        public const string Executive = "executive";

        public const string Incidents = "incidents";

        public const string Recon = "recon";

        /// <summary>board.json (0.0.68): Cuadro de Mando Doctrinal (áreas, orígenes e indicadores).</summary>
        public const string Board = "board";

        /// <summary>contracts.json (0.0.69): Enlace del Alto Mando y contratos del pliego.</summary>
        public const string Contracts = "contracts";

        public const string Staff = "staff";

        public const string Settings = "settings";

        /// <summary>0.0.72: red de audio táctica (canales, señales, disparadores y lechos).</summary>
        public const string Audio = "audio";

        /// <summary>0.0.74: registrador de tendencias (resoluciones y series de la pestaña TENDENCIAS).</summary>
        public const string Trends = "trends";

        /// <summary>0.0.75: glosario y ayuda contextual.</summary>
        public const string Glossary = "glossary";

        /// <summary>Pasos de la instrucción inicial (0.0.76).</summary>
        public const string Instruction = "instruction";

        public const string Notices = "notices";

        /// <summary>Paleta de órdenes (0.0.78).</summary>
        public const string Palette = "palette";

        /// <summary>Registro de campaña (0.0.80): cifras, marcas de una jornada y rachas.</summary>
        public const string Records = "records";

        /// <summary>Estados del tiempo en el teatro de operaciones (0.0.81).</summary>
        public const string Weather = "weather";

        /// <summary>Pantalla y ventana (0.0.84): marco de referencia, proporciones y modos de ventana.</summary>
        public const string Display = "display";

        /// <summary>Fichas técnicas de líneas, convoyes y sectores con los umbrales de sus magnitudes (0.0.85).</summary>
        public const string Inspection = "inspection";

        /// <summary>Plan de apertura del Alto Mando y hitos de apertura (0.0.86).</summary>
        public const string Opening = "opening";

        /// <summary>Escenarios de campaña y dificultad (0.0.95).</summary>
        public const string Scenarios = "scenarios";

        /// <summary>Parte de ausencia (0.0.92): secciones, renglones y reglas de alto del cómputo fuera de línea.</summary>
        public const string Absence = "absence";

        /// <summary>Registros de la partida guardada (0.0.93): clave, sección, versión de alta y legado; y los retirados.</summary>
        public const string Persistence = "persistence";

        public const string Style = "style";

        public static readonly string[] All = { Items, Calibers, Vehicles, Sectors, Upgrades, Unlocks, Recipes, Storage, Lines, Power, Plants, MotorPool, RouteNodes, Routes, Cargo, Depots, RoadWorks, Salvage, Radio, Perimeter, Squads, Ranks, Names, Infected, Threat, Integrity, SectorStatus, Recovery, Endurance, FireSupport, Fatigue, HoldGrades, Exploitation, ThreatBands, Alerts, Evacuation, Assessment, Tension, Trades, Rationing, Experience, Morale, Research, Prestige, Doctrine, Tree, Cadre, Honours, Executive, Incidents, Recon, Board, Contracts, Staff, Settings, Audio, Trends, Glossary, Instruction, Notices, Palette, Records, Weather, Display, Inspection, Opening, Absence, Persistence, Style, Scenarios };
    }

    /// <summary>
    /// Construye y valida el <see cref="GameCatalog"/> a partir de documentos JSON. El JSON es la
    /// única fuente de verdad de los datos de diseño: no hay listas paralelas en código.
    /// </summary>
    public static class CatalogLoader
    {
        public static GameCatalog Load(ICatalogSource source)
        {
            var reader = new CatalogReader(source);

            List<ItemDefinition> items = reader.ParseAll(CatalogDocuments.Items, true, ParseItem);
            ItemCatalog itemCatalog;
            try
            {
                itemCatalog = new ItemCatalog(items);
            }
            catch (ArgumentException ex)
            {
                reader.Error(ex.Message);
                reader.ThrowIfErrors();
                throw;
            }

            reader.Items = itemCatalog;
            foreach (string key in ItemKeys.Required)
            {
                if (!itemCatalog.Contains(key)) reader.Error("items.json: falta el artículo obligatorio '" + key + "'.");
            }

            var calibers = reader.ParseAll(CatalogDocuments.Calibers, true, o => ParseCaliber(reader, o));
            var vehicles = reader.ParseAll(CatalogDocuments.Vehicles, true, o => ParseVehicle(reader, o));
            var sectors = reader.ParseAll(CatalogDocuments.Sectors, true, o => ParseSector(reader, o));
            var upgrades = reader.ParseAll(CatalogDocuments.Upgrades, true, o => ParseUpgrade(reader, o));
            var unlocks = reader.ParseAll(CatalogDocuments.Unlocks, true, o => ParseUnlock(reader, o));
            var recipes = reader.ParseAll(CatalogDocuments.Recipes, true, o => ParseRecipe(reader, o));
            var facilities = reader.ParseAll(CatalogDocuments.Storage, true, ParseFacility);
            var lines = reader.ParseAll(CatalogDocuments.Lines, true, o => ParseLine(reader, o));
            var generators = reader.ParseAll(CatalogDocuments.Power, true, o => ParseGenerator(reader, o));
            var plants = reader.ParseAll(CatalogDocuments.Plants, true, o => ParsePlant(reader, o, lines, recipes));
            var duties = reader.ParseAll(CatalogDocuments.MotorPool, true, o => ParseDuty(o, vehicles));
            var nodes = reader.ParseAll(CatalogDocuments.RouteNodes, true, o => ParseRouteNode(o, sectors));
            var routes = reader.ParseAll(CatalogDocuments.Routes, true, o => ParseRoute(o, nodes));
            var cargo = reader.ParseAll(CatalogDocuments.Cargo, true, o => ParseCargo(reader, o));
            var depots = reader.ParseAll(CatalogDocuments.Depots, true, o => ParseDepot(reader, o, nodes));
            var works = reader.ParseAll(CatalogDocuments.RoadWorks, true, o => ParseRoadWork(reader, o, routes));
            var salvage = reader.ParseAll(CatalogDocuments.Salvage, true, o => ParseSalvageKind(reader, o));
            var radio = reader.ParseAll(CatalogDocuments.Radio, true, o => ParseRadioSite(reader, o, nodes));
            var ranks = reader.ParseAll(CatalogDocuments.Ranks, true, ParseRank);
            ranks.Sort((a, b) => a.Grade != b.Grade ? a.Grade.CompareTo(b.Grade) : string.CompareOrdinal(a.Id, b.Id));
            for (int i = 0; i < ranks.Count; i++) ranks[i].Index = i;
            var names = reader.ParseAll(CatalogDocuments.Names, true, ParseNamePool);
            var squads = reader.ParseAll(CatalogDocuments.Squads, true, o => ParseSquad(reader, o, calibers, ranks));
            var perimeters = reader.ParseAll(CatalogDocuments.Perimeter, true, o => ParsePerimeter(reader, o, sectors, squads));
            var infected = reader.ParseAll(CatalogDocuments.Infected, true, ParseInfected);
            infected.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            for (int i = 0; i < infected.Count; i++) infected[i].Index = i;
            var stages = reader.ParseAll(CatalogDocuments.Threat, true, o => ParseThreatStage(reader, o, infected));
            stages.Sort((a, b) => a.FromDay != b.FromDay ? a.FromDay.CompareTo(b.FromDay) : string.CompareOrdinal(a.Id, b.Id));
            for (int i = 0; i < stages.Count; i++) stages[i].Index = i;
            var factors = reader.ParseAll(CatalogDocuments.Integrity, true, ParseIntegrityFactor);
            factors.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            for (int i = 0; i < factors.Count; i++) factors[i].Index = i;
            var statuses = reader.ParseAll(CatalogDocuments.SectorStatus, true, ParseSectorStatus);
            statuses.Sort((a, b) => a.Status != b.Status ? a.Status.CompareTo(b.Status) : string.CompareOrdinal(a.Id, b.Id));
            for (int i = 0; i < statuses.Count; i++) statuses[i].Index = i;
            var plans = reader.ParseAll(CatalogDocuments.Recovery, true, o => ParseRecoveryPlan(reader, o));
            plans.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            for (int i = 0; i < plans.Count; i++) plans[i].Index = i;
            var endurance = reader.ParseAll(CatalogDocuments.Endurance, true, ParseEnduranceLevel);
            endurance.Sort((a, b) => a.Level != b.Level ? a.Level.CompareTo(b.Level) : string.CompareOrdinal(a.Id, b.Id));
            for (int i = 0; i < endurance.Count; i++) endurance[i].Index = i;
            var missions = reader.ParseAll(CatalogDocuments.FireSupport, true, ParseFireMission);
            missions.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : string.CompareOrdinal(a.Id, b.Id));
            for (int i = 0; i < missions.Count; i++) missions[i].Index = i;
            var fatigue = reader.ParseAll(CatalogDocuments.Fatigue, true, ParseFatigueLevel);
            fatigue.Sort((a, b) => a.Level != b.Level ? a.Level.CompareTo(b.Level) : string.CompareOrdinal(a.Id, b.Id));
            for (int i = 0; i < fatigue.Count; i++) fatigue[i].Index = i;
            var grades = reader.ParseAll(CatalogDocuments.HoldGrades, true, ParseHoldGrade);
            grades.Sort((a, b) => a.Grade != b.Grade ? a.Grade.CompareTo(b.Grade) : string.CompareOrdinal(a.Id, b.Id));
            var exploitation = reader.ParseAll(CatalogDocuments.Exploitation, true, ParseExploitation);
            exploitation.Sort((a, b) => a.Level != b.Level ? a.Level.CompareTo(b.Level) : string.CompareOrdinal(a.Id, b.Id));
            var bands = reader.ParseAll(CatalogDocuments.ThreatBands, true, ParseThreatBand);
            bands.Sort((a, b) => a.Band != b.Band ? a.Band.CompareTo(b.Band) : string.CompareOrdinal(a.Id, b.Id));

            CrossValidate(reader, itemCatalog, calibers, vehicles, sectors, upgrades);
            ValidateUnlocks(reader, upgrades, unlocks);
            ValidateRecipes(reader, itemCatalog, calibers, unlocks, recipes);
            ValidateFacilities(reader, itemCatalog, facilities);
            ValidateLines(reader, unlocks, recipes, lines);
            ValidateGenerators(reader, itemCatalog, unlocks, generators);
            ValidatePlants(reader, lines, plants);
            ValidateDuties(reader, unlocks, duties);
            ValidateFleet(reader, unlocks, vehicles);
            RouteCatalogValidator.Validate(reader, sectors, nodes, routes);
            ValidateCargo(reader, itemCatalog, cargo);
            ValidateDepots(reader, unlocks, depots);
            RoadWorkValidator.Validate(reader, unlocks, routes, works);
            SalvageValidator.Validate(reader, salvage);
            RadioValidator.Validate(reader, unlocks, radio);
            PerimeterValidator.Validate(reader, unlocks, sectors, perimeters);
            SquadValidator.Validate(reader, unlocks, squads, perimeters);
            PersonnelValidator.Validate(reader, ranks, names, squads);
            ThreatValidator.Validate(reader, infected, stages);
            SectorStatusValidator.Validate(reader, factors, statuses);
            RecoveryValidator.Validate(reader, unlocks, statuses, plans);
            EnduranceValidator.Validate(reader, endurance);
            FireSupportValidator.Validate(reader, missions);
            FatigueValidator.Validate(reader, fatigue);
            StrategicValidator.Validate(reader, grades, exploitation, statuses);
            MonitorValidator.Validate(reader, bands);
            var alerts = reader.ParseAll(CatalogDocuments.Alerts, true, ParseAlertRule);
            alerts.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            AlertValidator.Validate(reader, alerts);
            var evacuation = reader.ParseAll(CatalogDocuments.Evacuation, true, o => ParseEvacuationPlan(reader, o));
            evacuation.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            for (int i = 0; i < evacuation.Count; i++) evacuation[i].Index = i;
            EvacuationValidator.Validate(reader, unlocks, evacuation);
            var assessment = reader.ParseAll(CatalogDocuments.Assessment, true, ParseAssessment);
            assessment.Sort((a, b) => a.Level != b.Level ? a.Level.CompareTo(b.Level) : string.CompareOrdinal(a.Id, b.Id));
            var tension = reader.ParseAll(CatalogDocuments.Tension, true, ParseTensionFactor);
            tension.Sort((a, b) => a.Factor != b.Factor ? a.Factor.CompareTo(b.Factor) : string.CompareOrdinal(a.Id, b.Id));
            OperationsValidator.Validate(reader, assessment, tension);
            var trades = reader.ParseAll(CatalogDocuments.Trades, true, ParseTrade);
            trades.Sort((a, b) => a.Trade != b.Trade ? a.Trade.CompareTo(b.Trade) : string.CompareOrdinal(a.Id, b.Id));
            var rationing = reader.ParseAll(CatalogDocuments.Rationing, true, ParseRationing);
            rationing.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Level != b.Level ? a.Level.CompareTo(b.Level) : string.CompareOrdinal(a.Id, b.Id));
            var experience = reader.ParseAll(CatalogDocuments.Experience, true, ParseExperience);
            experience.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Level != b.Level ? a.Level.CompareTo(b.Level) : string.CompareOrdinal(a.Id, b.Id));
            RearPersonnelValidator.Validate(reader, trades, rationing, itemCatalog);
            RearPersonnelValidator.ValidateExperience(reader, trades, experience);
            var morale = reader.ParseAll(CatalogDocuments.Morale, true, ParseMorale);
            morale.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Level != b.Level ? a.Level.CompareTo(b.Level) : string.CompareOrdinal(a.Id, b.Id));
            MoraleValidator.Validate(reader, morale, rationing, fatigue);
            var research = reader.ParseAll(CatalogDocuments.Research, true, o => ParseResearch(reader, o));
            research.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            ResearchValidator.Validate(reader, research);
            var prestige = reader.ParseAll(CatalogDocuments.Prestige, true, ParsePrestige);
            prestige.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            PrestigeValidator.Validate(reader, prestige);
            var doctrine = reader.ParseAll(CatalogDocuments.Doctrine, true, o => ParseDoctrine(o));
            doctrine.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            DoctrineValidator.Validate(reader, doctrine);
            reader.ThrowIfErrors();
            var tree = reader.ParseAll(CatalogDocuments.Tree, true, o => ParseTree(reader, o));
            tree.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            DoctrineTreeValidator.Validate(reader, tree, unlocks);
            reader.ThrowIfErrors();
            var cadre = reader.ParseAll(CatalogDocuments.Cadre, true, o => ParseCadre(o));
            cadre.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            CadreValidator.Validate(reader, cadre);
            reader.ThrowIfErrors();
            var honours = reader.ParseAll(CatalogDocuments.Honours, true, o => ParseHonour(o));
            honours.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            HonoursValidator.Validate(reader, honours);
            reader.ThrowIfErrors();
            var executive = reader.ParseAll(CatalogDocuments.Executive, true, o => ParseExecutive(reader, o));
            executive.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            ExecutiveValidator.Validate(reader, executive, unlocks);
            reader.ThrowIfErrors();
            var incidents = reader.ParseAll(CatalogDocuments.Incidents, true, o => ParseIncident(reader, o));
            incidents.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            IncidentValidator.Validate(reader, incidents, unlocks, null);
            reader.ThrowIfErrors();
            var recon = reader.ParseAll(CatalogDocuments.Recon, true, o => ParseRecon(reader, o));
            recon.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            ReconValidator.Validate(reader, recon, unlocks);
            reader.ThrowIfErrors();
            var board = reader.ParseAll(CatalogDocuments.Board, true, o => ParseBoard(o));
            board.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            DoctrineBoardValidator.Validate(reader, board, doctrine, tree);
            reader.ThrowIfErrors();
            var contracts = reader.ParseAll(CatalogDocuments.Contracts, true, o => ParseContract(reader, o));
            contracts.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            ContractValidator.Validate(reader, contracts, unlocks);
            reader.ThrowIfErrors();
            var staff = reader.ParseAll(CatalogDocuments.Staff, true, o => ParseStaff(o));
            staff.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            StaffValidator.Validate(reader, staff);
            reader.ThrowIfErrors();

            var settings = reader.ParseAll(CatalogDocuments.Settings, true, o => ParseSetting(o));
            settings.Sort((a, b) => a.Section != b.Section ? a.Section.CompareTo(b.Section) : a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            for (int i = 0; i < settings.Count; i++) settings[i].Index = i;
            SettingsValidator.Validate(reader, settings);
            reader.ThrowIfErrors();

            var audio = reader.ParseAll(CatalogDocuments.Audio, true, o => ParseAudio(o));
            audio.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind)
                : a.Kind == AudioKind.Trigger && a.Priority != b.Priority ? b.Priority.CompareTo(a.Priority)
                : a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            AudioValidator.Validate(reader, audio, settings);
            reader.ThrowIfErrors();

            var trends = reader.ParseAll(CatalogDocuments.Trends, true, o => ParseTrend(o));
            trends.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind)
                : a.Kind == TrendKind.Resolution && a.IntervalMinutes != b.IntervalMinutes ? a.IntervalMinutes.CompareTo(b.IntervalMinutes)
                : a.Kind == TrendKind.Series && a.Group != b.Group ? a.Group.CompareTo(b.Group)
                : a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            TrendValidator.Validate(reader, trends, itemCatalog, sectors);
            reader.ThrowIfErrors();

            var glossary = reader.ParseAll(CatalogDocuments.Glossary, true, o => ParseGlossary(o));
            glossary.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind)
                : a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            GlossaryValidator.Validate(reader, glossary, settings, trends, itemCatalog, sectors);
            reader.ThrowIfErrors();

            var instruction = reader.ParseAll(CatalogDocuments.Instruction, true, o => ParseInstruction(o));
            instruction.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            InstructionValidator.Validate(reader, instruction, settings, unlocks, glossary, itemCatalog, sectors);
            reader.ThrowIfErrors();

            var notices = reader.ParseAll(CatalogDocuments.Notices, true, o => ParseNotice(o));
            notices.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            NoticeValidator.Validate(reader, notices, settings);
            reader.ThrowIfErrors();

            var palette = reader.ParseAll(CatalogDocuments.Palette, true, o => ParsePalette(o));
            palette.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            PaletteValidator.Validate(reader, palette, settings);
            reader.ThrowIfErrors();

            var records = reader.ParseAll(CatalogDocuments.Records, true, o => ParseRecord(o));
            records.Sort((a, b) => a.Group != b.Group ? a.Group.CompareTo(b.Group) : a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            RecordValidator.Validate(reader, records, itemCatalog, sectors);
            reader.ThrowIfErrors();

            var weather = reader.ParseAll(CatalogDocuments.Weather, true, o => ParseWeather(o));
            weather.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            WeatherValidator.Validate(reader, weather);
            reader.ThrowIfErrors();

            var display = reader.ParseAll(CatalogDocuments.Display, true, o => ParseDisplay(o));
            display.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            DisplayValidator.Validate(reader, display, settings);
            reader.ThrowIfErrors();

            var inspection = reader.ParseAll(CatalogDocuments.Inspection, true, o => ParseInspection(o));
            inspection.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            InspectionValidator.Validate(reader, inspection);
            reader.ThrowIfErrors();

            var opening = reader.ParseAll(CatalogDocuments.Opening, true, o => ParseOpening(reader, o));
            opening.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            OpeningValidator.Validate(reader, opening, unlocks);
            reader.ThrowIfErrors();

            var absence = reader.ParseAll(CatalogDocuments.Absence, true, o => ParseAbsence(o));
            absence.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            AbsenceValidator.Validate(reader, absence, itemCatalog, sectors, calibers, settings);
            reader.ThrowIfErrors();

            var scenarios = reader.ParseAll(CatalogDocuments.Scenarios, true, o => ParseScenario(reader, o));
            scenarios.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            ScenarioValidator.Validate(reader, scenarios);
            reader.ThrowIfErrors();

            var persistence = reader.ParseAll(CatalogDocuments.Persistence, true, o => ParsePersistence(o));
            persistence.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind)
                : a.Kind == PersistenceKind.Record && a.Section != b.Section ? string.CompareOrdinal(a.Section, b.Section)
                : a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            PersistenceValidator.Validate(reader, persistence);
            reader.ThrowIfErrors();

            var style = reader.ParseAll(CatalogDocuments.Style, true, o => ParseStyle(o));
            style.Sort((a, b) => a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind)
                : a.Section != b.Section ? string.CompareOrdinal(a.Section, b.Section)
                : a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            List<StyleAbbreviation> abbreviations = StyleAbbreviations(reader, style);
            StyleValidator.Validate(reader, style, abbreviations);
            reader.ThrowIfErrors();

            calibers.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            vehicles.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            sectors.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            upgrades.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            unlocks.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            recipes.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            facilities.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            lines.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            generators.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            plants.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            duties.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            nodes.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            routes.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            cargo.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            depots.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            works.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            salvage.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            radio.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            perimeters.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            names.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            squads.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) : string.CompareOrdinal(a.Id, b.Id));
            for (int i = 0; i < squads.Count; i++) squads[i].Index = i;
            for (int i = 0; i < nodes.Count; i++) nodes[i].Index = i;
            for (int i = 0; i < routes.Count; i++) routes[i].Index = i;
            for (int i = 0; i < works.Count; i++) works[i].Index = i;
            for (int i = 0; i < salvage.Count; i++) salvage[i].Index = i;
            for (int i = 0; i < radio.Count; i++) radio[i].Index = i;
            for (int i = 0; i < perimeters.Count; i++) perimeters[i].Index = i;

            return new GameCatalog(
                itemCatalog,
                new DefinitionTable<CaliberDefinition>(calibers, "Calibre"),
                new DefinitionTable<VehicleDefinition>(vehicles, "Vehículo"),
                new DefinitionTable<SectorDefinition>(sectors, "Sector"),
                new DefinitionTable<UpgradeDefinition>(upgrades, "Mejora"),
                new DefinitionTable<UnlockDefinition>(unlocks, "Autorización"),
                new DefinitionTable<RecipeDefinition>(recipes, "Receta"),
                new DefinitionTable<FacilityDefinition>(facilities, "Depósito"),
                source.Description,
                new DefinitionTable<LineDefinition>(lines, "Línea"),
                new DefinitionTable<GeneratorDefinition>(generators, "Fuente de energía"),
                new DefinitionTable<PlantDefinition>(plants, "Planta"),
                new DefinitionTable<MotorPoolDutyDefinition>(duties, "Servicio de flota"),
                new DefinitionTable<RouteNodeDefinition>(nodes, "Nodo de ruta"),
                new DefinitionTable<RouteDefinition>(routes, "Ruta"),
                new DefinitionTable<CargoDefinition>(cargo, "Embalaje de carga"),
                new DefinitionTable<DepotDefinition>(depots, "Depósito avanzado"),
                new DefinitionTable<RoadWorkDefinition>(works, "Obra de vías"),
                new DefinitionTable<SalvageKindDefinition>(salvage, "Clase de restos"),
                new DefinitionTable<RadioSiteDefinition>(radio, "Emplazamiento de radio"),
                new DefinitionTable<PerimeterDefinition>(perimeters, "Perímetro de sector"),
                new DefinitionTable<SquadDefinition>(squads, "Escuadra tipo"),
                new DefinitionTable<RankDefinition>(ranks, "Empleo"),
                new DefinitionTable<NamePoolDefinition>(names, "Relación de nombres"),
                new DefinitionTable<InfectedDefinition>(infected, "Clase de infectado"),
                new DefinitionTable<ThreatStageDefinition>(stages, "Fase de la amenaza"),
                new DefinitionTable<IntegrityFactorDefinition>(factors, "Factor de integridad"),
                new DefinitionTable<SectorStatusDefinition>(statuses, "Estado de sector"),
                new DefinitionTable<RecoveryPlanDefinition>(plans, "Plan de recaptura"),
                new DefinitionTable<EnduranceLevelDefinition>(endurance, "Nivel de tiempo restante de combate"),
                new DefinitionTable<FireMissionDefinition>(missions, "Misión de fuego"),
                new DefinitionTable<FatigueLevelDefinition>(fatigue, "Nivel de fatiga"),
                new DefinitionTable<HoldGradeDefinition>(grades, "Grado de sostenimiento"),
                new DefinitionTable<ExploitationDefinition>(exploitation, "Nivel de explotación"),
                new DefinitionTable<ThreatBandDefinition>(bands, "Escalón de amenaza"),
                new DefinitionTable<AlertRuleDefinition>(alerts, "Regla de alerta"),
                new DefinitionTable<EvacuationPlanDefinition>(evacuation, "Plan de evacuación"),
                new DefinitionTable<FrontAssessmentDefinition>(assessment, "Valoración del frente"),
                new DefinitionTable<TensionFactorDefinition>(tension, "Factor de tensión"),
                new DefinitionTable<TradeDefinition>(trades, "Oficio de retaguardia"),
                new DefinitionTable<RationingDefinition>(rationing, "Racionamiento"),
                new DefinitionTable<ExperienceDefinition>(experience, "Veteranía"),
                new DefinitionTable<MoraleDefinition>(morale, "Moral"),
                new DefinitionTable<ResearchDefinition>(research, "Investigación"),
                new DefinitionTable<PrestigeDefinition>(prestige, "Prestigio"),
                new DefinitionTable<DoctrineDefinition>(doctrine, "Doctrina"),
                new DefinitionTable<DoctrineTreeDefinition>(tree, "Norma permanente"),
                new DefinitionTable<CadreDefinition>(cadre, "Cuadro de veteranos"),
                new DefinitionTable<HonourDefinition>(honours, "Recompensa"),
                new DefinitionTable<ExecutiveOrderDefinition>(executive, "Orden ejecutiva"),
                new DefinitionTable<IncidentDefinition>(incidents, "Incidente táctico"),
                new DefinitionTable<ReconDefinition>(recon, "Reconocimiento"),
                new DefinitionTable<DoctrineBoardDefinition>(board, "Cuadro de mando doctrinal"),
                new DefinitionTable<ContractDefinition>(contracts, "Contrato del Alto Mando"),
                new DefinitionTable<StaffDefinition>(staff, "Jefatura de Estado Mayor"),
                new DefinitionTable<SettingDefinition>(settings, "Ajuste de mando"),
                new DefinitionTable<AudioDefinition>(audio, "Red de audio"),
                new DefinitionTable<TrendDefinition>(trends, "Serie de tendencia"),
                new DefinitionTable<GlossaryDefinition>(glossary, "Entrada de glosario"),
                new DefinitionTable<InstructionDefinition>(instruction, "Paso de instrucción"),
                new DefinitionTable<NoticeDefinition>(notices, "Clase de aviso"),
                new DefinitionTable<PaletteDefinition>(palette, "Entrada de paleta"),
                new DefinitionTable<RecordDefinition>(records, "Cifra del registro de campaña"),
                new DefinitionTable<WeatherDefinition>(weather, "Estado del tiempo"),
                new DefinitionTable<DisplayDefinition>(display, "Pantalla y ventana"),
                new DefinitionTable<InspectionDefinition>(inspection, "Ficha técnica"),
                new DefinitionTable<OpeningDefinition>(opening, "Plan de apertura"),
                new DefinitionTable<AbsenceDefinition>(absence, "Parte de ausencia"),
                new DefinitionTable<PersistenceDefinition>(persistence, "Registro de partida"),
                new StyleCatalog(style, abbreviations),
                new DefinitionTable<ScenarioDefinition>(scenarios, "Escenario de campaña"));
        }

        private static TradeEffect[] ParseTradeEffects(JsonArray array, bool proficiency)
        {
            var effects = new TradeEffect[array != null ? array.Count : 0];
            for (int i = 0; i < effects.Length; i++)
            {
                JsonObject e = array[i].AsObject();
                string stat = e.GetString("stat");
                if (!StatKeys.IsKnown(stat)) throw new JsonException(e.Path + ".stat: estadística desconocida '" + stat + "'.");
                effects[i] = new TradeEffect
                {
                    Stat = stat,
                    Kind = proficiency ? TradeEffectKind.Factor : e.GetEnum<TradeEffectKind>("kind"),
                    AtZero = CatalogReader.Number(e, "atZero", 0, 10, 1),
                    AtMax = CatalogReader.Number(e, "atMax", 0, 10, 1),
                    Per = CatalogReader.Integer(e, "per", 1, 100, 1),
                };
            }

            return effects;
        }

        private static TradeDefinition ParseTrade(JsonObject o)
        {
            TradeEffect[] effects = ParseTradeEffects(o.GetArray("effects"), false);
            TradeEffect[] proficiency = ParseTradeEffects(o.GetArray("proficiency", true), true);

            return new TradeDefinition
            {
                Id = CatalogReader.Id(o, "trd."),
                Name = CatalogReader.Label(o, "name"),
                Singular = CatalogReader.Label(o, "singular"),
                Abbr = CatalogReader.Label(o, "abbr"),
                Trade = o.GetEnum<RearTrade>("trade"),
                Initial = CatalogReader.Integer(o, "initial", 0, 100),
                Establishment = CatalogReader.Integer(o, "establishment", 1, 100),
                Max = CatalogReader.Integer(o, "max", 1, 200),
                Rations = CatalogReader.Number(o, "rations", 0.1, 5),
                ArrivalHours = CatalogReader.Integer(o, "arrivalHours", 1, 240),
                RetrainHours = CatalogReader.Integer(o, "retrainHours", 1, 480),
                Effects = effects,
                Proficiency = proficiency,
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static ExperienceDefinition ParseExperience(JsonObject o)
        {
            ExperienceKind kind = o.GetEnum<ExperienceKind>("kind");
            bool grade = kind == ExperienceKind.Grade;
            return new ExperienceDefinition
            {
                Id = CatalogReader.Id(o, "exp."),
                Name = CatalogReader.Label(o, "name"),
                Plural = grade ? CatalogReader.Label(o, "plural") : o.GetString("plural", string.Empty),
                Abbr = grade ? CatalogReader.Label(o, "abbr") : o.GetString("abbr", string.Empty),
                Kind = kind,
                Level = CatalogReader.Integer(o, "level", 0, 10, 0),
                FromDays = CatalogReader.Number(o, "fromDays", 0, 3650, 0),
                Efficiency = CatalogReader.Number(o, "efficiency", 0.1, 3, 1),
                Accidents = CatalogReader.Number(o, "accidents", 0, 1, 0),
                LearnRate = CatalogReader.Number(o, "learnRate", 1, 10, 1),
                TutorCost = CatalogReader.Number(o, "tutorCost", 0, 0.9, 0),
                AccidentFactor = CatalogReader.Number(o, "accidentFactor", 0, 1, 1),
                TutorsPerThree = CatalogReader.Integer(o, "tutorsPerThree", 1, 10, 1),
                InjuryHoursMin = CatalogReader.Integer(o, "injuryHoursMin", 0, 720, 0),
                InjuryHoursMax = CatalogReader.Integer(o, "injuryHoursMax", 0, 720, 0),
                Severe = CatalogReader.Number(o, "severe", 0, 1, 0),
                Hunger = CatalogReader.Number(o, "hunger", 0, 10, 0),
                InitialMinDays = CatalogReader.Number(o, "initialMinDays", 0, 3650, 0),
                InitialMaxDays = CatalogReader.Number(o, "initialMaxDays", 0, 3650, 0),
                TransferDays = CatalogReader.Number(o, "transferDays", 0, 3650, 0),
                TransferDelay = CatalogReader.Integer(o, "transferDelay", 1, 10, 1),
                TransferQuota = CatalogReader.Integer(o, "transferQuota", 1, 10, 1),
                RetainShare = CatalogReader.Number(o, "retainShare", 0, 1, 0),
                Precedence = o.Has("precedence") ? o.GetEnum<Precedence>("precedence") : Precedence.Routine,
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static ResearchDefinition ParseResearch(CatalogReader r, JsonObject o)
        {
            ResearchKind kind = o.GetEnum<ResearchKind>("kind");
            bool file = kind == ResearchKind.File;
            var requires = new List<string>();
            JsonArray req = o.GetArray("requires", true);
            for (int i = 0; req != null && i < req.Count; i++) requires.Add(req[i].AsString());
            ResearchEvidence evidence = null;
            if (file && o.Has("evidence"))
            {
                JsonObject e = o.GetObject("evidence");
                evidence = new ResearchEvidence
                {
                    Counter = e.GetString("counter"),
                    Amount = CatalogReader.Number(e, "amount", 0, 1e12),
                    Label = CatalogReader.Label(e, "label"),
                };
            }

            return new ResearchDefinition
            {
                Id = CatalogReader.Id(o, "rsc."),
                Name = CatalogReader.Label(o, "name"),
                Abbr = kind == ResearchKind.Branch ? CatalogReader.Label(o, "abbr") : o.GetString("abbr", string.Empty),
                Kind = kind,
                Analysts = CatalogReader.Integer(o, "analysts", 0, 100, 0),
                MaxAnalysts = CatalogReader.Integer(o, "maxAnalysts", 0, 100, 0),
                HoursPerAnalyst = CatalogReader.Number(o, "hoursPerAnalyst", 0, 10, 0),
                Queue = CatalogReader.Integer(o, "queue", 0, 32, 0),
                Refund = CatalogReader.Number(o, "refund", 0, 1, 0),
                ReportMinute = CatalogReader.Integer(o, "reportMinute", 0, 1439, 0),
                Branch = file ? o.GetString("branch") : string.Empty,
                Code = file ? CatalogReader.Label(o, "code") : string.Empty,
                Tier = CatalogReader.Integer(o, "tier", 0, 10, 0),
                Hours = CatalogReader.Number(o, "hours", 0, 100000, 0),
                Cost = file ? r.Bundle(o, "cost", true) : ItemBundle.Empty,
                Requires = requires,
                Evidence = evidence,
                Effects = file ? CatalogReader.Modifiers(o, "effects") : new StatModifier[0],
                Measures = file ? CatalogReader.Label(o, "measures") : string.Empty,
                Findings = file ? CatalogReader.Label(o, "findings") : string.Empty,
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static DoctrineDefinition ParseDoctrine(JsonObject o)
        {
            DoctrineKind kind = o.GetEnum<DoctrineKind>("kind");
            bool document = kind == DoctrineKind.Document;
            var requires = new List<string>();
            JsonArray req = o.GetArray("requires", true);
            for (int i = 0; req != null && i < req.Count; i++) requires.Add(req[i].AsString());
            ResearchEvidence evidence = null;
            if (document && o.Has("evidence"))
            {
                JsonObject e = o.GetObject("evidence");
                evidence = new ResearchEvidence
                {
                    Counter = e.GetString("counter"),
                    Amount = CatalogReader.Number(e, "amount", 0, 1e12),
                    Label = CatalogReader.Label(e, "label"),
                };
            }

            return new DoctrineDefinition
            {
                Id = CatalogReader.Id(o, "doc."),
                Name = CatalogReader.Label(o, "name"),
                Abbr = kind == DoctrineKind.Branch ? CatalogReader.Label(o, "abbr") : o.GetString("abbr", string.Empty),
                Kind = kind,
                Officers = CatalogReader.Integer(o, "officers", 0, 100, 0),
                MaxOfficers = CatalogReader.Integer(o, "maxOfficers", 0, 100, 0),
                HoursPerOfficer = CatalogReader.Number(o, "hoursPerOfficer", 0, 10, 0),
                ReportMinute = CatalogReader.Integer(o, "reportMinute", 0, 1439, 0),
                Item = kind == DoctrineKind.Office ? o.GetString("item") : string.Empty,
                Branch = document ? o.GetString("branch") : string.Empty,
                Code = document ? CatalogReader.Label(o, "code") : string.Empty,
                Tier = CatalogReader.Integer(o, "tier", 0, 10, 0),
                Hours = CatalogReader.Number(o, "hours", 0, 100000, 0),
                Reward = CatalogReader.Number(o, "reward", 0, 1000, 0),
                Requires = requires,
                Evidence = evidence,
                Effects = document ? CatalogReader.Modifiers(o, "effects") : new StatModifier[0],
                Measures = document ? CatalogReader.Label(o, "measures") : string.Empty,
                Thesis = document ? CatalogReader.Label(o, "thesis") : string.Empty,
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static ExecutiveOrderDefinition ParseExecutive(CatalogReader reader, JsonObject o)
        {
            ExecutiveKind kind = o.GetEnum<ExecutiveKind>("kind");
            bool order = kind == ExecutiveKind.Order;
            return new ExecutiveOrderDefinition
            {
                Id = CatalogReader.Id(o, "exo."),
                Kind = kind,
                Name = CatalogReader.Label(o, "name"),
                Abbr = order ? CatalogReader.Label(o, "abbr") : o.GetString("abbr", string.Empty),
                Branch = order ? o.GetEnum<ExecutiveBranch>("branch") : ExecutiveBranch.Staff,
                Slots = order ? 0 : CatalogReader.Integer(o, "slots", 1, 10),
                Group = order ? o.GetString("group", string.Empty) : string.Empty,
                Unlock = order ? o.GetString("unlock", string.Empty) : string.Empty,
                Duration = order ? CatalogReader.Integer(o, "duration", 30, 10080) : 0,
                Cooldown = order ? CatalogReader.Integer(o, "cooldown", 0, 20160) : 0,
                Aftermath = order ? CatalogReader.Integer(o, "aftermath", 0, 10080, 0) : 0,
                Cost = order ? reader.Bundle(o, "cost", true) : ItemBundle.Empty,
                Upkeep = order ? reader.Bundle(o, "upkeep", true) : ItemBundle.Empty,
                Effects = order ? CatalogReader.Modifiers(o, "effects") : new StatModifier[0],
                AfterEffects = order && o.Has("afterEffects") ? CatalogReader.Modifiers(o, "afterEffects") : new StatModifier[0],
                Legend = o.GetString("legend", string.Empty),
                AfterLegend = o.GetString("afterLegend", string.Empty),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static IncidentDefinition ParseIncident(CatalogReader reader, JsonObject o)
        {
            IncidentKind kind = o.GetEnum<IncidentKind>("kind");
            bool incident = kind == IncidentKind.Incident;
            var options = new List<IncidentOption>();
            JsonArray list = incident ? o.GetArray("options") : null;
            for (int i = 0; list != null && i < list.Count; i++)
            {
                JsonObject j = list[i].AsObject();
                double chance = CatalogReader.Number(j, "chance", 0.01, 1, 1);
                options.Add(new IncidentOption
                {
                    Label = CatalogReader.Label(j, "label"),
                    Cost = reader.Bundle(j, "cost", true),
                    Chance = chance,
                    Success = ParseOutcome(reader, j.GetObject("success")),
                    Failure = j.Has("failure") ? ParseOutcome(reader, j.GetObject("failure")) : null,
                });
            }

            string require = incident ? o.GetString("requireItem", string.Empty) : string.Empty;
            if (require.Length > 0) reader.Item(o, "requireItem");
            return new IncidentDefinition
            {
                Id = CatalogReader.Id(o, "inc."),
                Kind = kind,
                Name = CatalogReader.Label(o, "name"),
                Abbr = incident ? CatalogReader.Label(o, "abbr") : o.GetString("abbr", string.Empty),
                Branch = incident ? o.GetEnum<IncidentBranch>("branch") : IncidentBranch.Front,
                Quiet = incident ? 0 : CatalogReader.Integer(o, "quiet", 0, 72),
                Mean = incident ? 0 : CatalogReader.Number(o, "mean", 2, 96),
                Gap = incident ? 0 : CatalogReader.Integer(o, "gap", 0, 48),
                MaxOpen = incident ? 0 : CatalogReader.Integer(o, "maxOpen", 1, 10),
                Unlock = incident ? o.GetString("unlock", string.Empty) : string.Empty,
                Weight = incident ? CatalogReader.Integer(o, "weight", 1, 100) : 0,
                Cooldown = incident ? CatalogReader.Integer(o, "cooldown", 1, 720) : 0,
                Deadline = incident ? CatalogReader.Integer(o, "deadline", 30, 1440) : 0,
                RequireItem = require,
                RequireAmount = require.Length > 0 ? CatalogReader.Number(o, "requireAmount", 0, 1e9) : 0,
                Report = o.GetString("report", string.Empty),
                Options = options,
                Default = incident ? CatalogReader.Integer(o, "default", 0, 9) : 0,
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static ContractDefinition ParseContract(CatalogReader reader, JsonObject o)
        {
            ContractKind kind = o.GetEnum<ContractKind>("kind");
            bool office = kind == ContractKind.Office;
            var steps = new List<int>();
            JsonArray list = office ? o.GetArray("creditSteps", true) : null;
            for (int i = 0; list != null && i < list.Count; i++) steps.Add((int)Math.Round(list[i].AsDouble()));
            ContractGoal goal = office ? ContractGoal.Reach : o.GetEnum<ContractGoal>("goal");
            return new ContractDefinition
            {
                Id = CatalogReader.Id(o, "hcc."),
                Kind = kind,
                Name = CatalogReader.Label(o, "name"),
                Abbr = office ? string.Empty : CatalogReader.Label(o, "abbr"),
                Branch = office ? ContractBranch.Rear : o.GetEnum<ContractBranch>("branch"),
                Goal = goal,
                Counter = office ? string.Empty : o.GetString("counter", string.Empty),
                Item = !office && o.GetString("item", string.Empty).Length > 0 ? reader.Item(o, "item") : ItemId.None,
                Label = office ? string.Empty : o.GetString("label", string.Empty),
                Amount = office ? 0 : CatalogReader.Number(o, "amount", 0, 1e9),
                Growth = office ? 0 : CatalogReader.Number(o, "growth", 0, 1, 0),
                MaxScale = office ? 1 : CatalogReader.Number(o, "maxScale", 0, 20, 1),
                Hours = office ? 0 : CatalogReader.Integer(o, "hours", 1, 720),
                Unlock = office ? string.Empty : o.GetString("unlock", string.Empty),
                MinDay = office ? 0 : CatalogReader.Integer(o, "minDay", 0, 1000, 1),
                Weight = office ? 0 : CatalogReader.Number(o, "weight", 0.01, 100, 1),
                Reward = office ? ItemBundle.Empty : reader.Bundle(o, "reward", true),
                Credit = office ? 0 : CatalogReader.Integer(o, "credit", -100, 100),
                Penalty = office ? 0 : CatalogReader.Integer(o, "penalty", -100, 100),
                Effects = !office && o.Has("effects") ? CatalogReader.Modifiers(o, "effects") : new StatModifier[0],
                EffectHours = office ? 0 : CatalogReader.Integer(o, "effectHours", 0, 720, 0),
                Legend = o.GetString("legend", string.Empty),
                FailEffects = !office && o.Has("failEffects") ? CatalogReader.Modifiers(o, "failEffects") : new StatModifier[0],
                FailHours = office ? 0 : CatalogReader.Integer(o, "failHours", 0, 720, 0),
                FailLegend = o.GetString("failLegend", string.Empty),
                Cooldown = office ? 0 : CatalogReader.Integer(o, "cooldown", 0, 720, 0),
                StartDay = office ? CatalogReader.Integer(o, "startDay", 0, 1000) : 0,
                PliegoMinute = office ? CatalogReader.Integer(o, "pliegoMinute", 0, 1439) : 0,
                Offers = office ? CatalogReader.Integer(o, "offers", 0, 10) : 0,
                Slots = office ? CatalogReader.Integer(o, "slots", 0, 10) : 0,
                StartCredit = office ? CatalogReader.Integer(o, "credit", -100, 200) : 0,
                CreditSteps = steps,
                Pivot = office ? CatalogReader.Integer(o, "pivot", 0, 100) : 0,
                RewardPerCredit = office ? CatalogReader.Number(o, "rewardPerCredit", 0, 1) : 0,
                MaxReward = office ? CatalogReader.Number(o, "maxReward", 0, 10) : 1,
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static SettingDefinition ParseSetting(JsonObject o)
        {
            SettingKind kind = o.GetEnum<SettingKind>("kind");
            var d = new SettingDefinition
            {
                Id = CatalogReader.Id(o, "set."),
                Section = o.GetEnum<SettingSection>("section"),
                Kind = kind,
                Name = CatalogReader.Label(o, "name"),
                Description = o.GetString("description", string.Empty).Trim(),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
            };
            switch (kind)
            {
                case SettingKind.Toggle:
                    d.DefaultOn = o.GetBool("default");
                    break;
                case SettingKind.Range:
                    d.Min = CatalogReader.Number(o, "min", -1e6, 1e6);
                    d.Max = CatalogReader.Number(o, "max", -1e6, 1e6);
                    d.Step = CatalogReader.Number(o, "step", 0, 1e6);
                    d.DefaultNumber = CatalogReader.Number(o, "default", -1e6, 1e6);
                    d.Unit = CatalogReader.Label(o, "unit");
                    break;
                case SettingKind.Choice:
                {
                    var options = new List<SettingOption>();
                    JsonArray list = o.GetArray("options");
                    for (int i = 0; i < list.Count; i++)
                    {
                        JsonObject x = list[i].AsObject();
                        options.Add(new SettingOption(x.GetString("value").Trim(), CatalogReader.Label(x, "label")));
                    }

                    d.Options = options;
                    d.DefaultValue = o.GetString("default").Trim();
                    break;
                }
                default:
                    d.DefaultValue = o.GetString("default").Trim();
                    break;
            }

            return d;
        }

        private static AudioDefinition ParseAudio(JsonObject o)
        {
            AudioKind kind = o.GetEnum<AudioKind>("kind");
            var d = new AudioDefinition
            {
                Id = CatalogReader.Id(o, "aud."),
                Kind = kind,
                Name = CatalogReader.Label(o, "name"),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty).Trim(),
            };
            switch (kind)
            {
                case AudioKind.Bus:
                    d.Setting = o.GetString("setting").Trim();
                    d.Voices = CatalogReader.Integer(o, "voices", 0, 16);
                    d.Duck = CatalogReader.Number(o, "duck", 0, 1);
                    d.DuckRelease = CatalogReader.Number(o, "duckRelease", 0, 30, 0.6);
                    break;
                case AudioKind.Cue:
                {
                    d.Bus = o.GetString("bus").Trim();
                    d.Gain = CatalogReader.Number(o, "gain", 0, 1);
                    d.Band = o.GetEnum("band", AudioBand.Full);
                    d.Loop = o.GetBool("loop", false);
                    d.LoopSeconds = d.Loop ? CatalogReader.Number(o, "loopSeconds", 0, 600) : 0;
                    d.HasAlertTone = o.Has("alertTone");
                    if (d.HasAlertTone) d.AlertTone = o.GetEnum<AlertTone>("alertTone");
                    var segments = new List<AudioSegment>();
                    JsonArray list = o.GetArray("segments");
                    for (int i = 0; i < list.Count; i++) segments.Add(ParseAudioSegment(list[i].AsObject()));
                    d.Segments = segments;
                    break;
                }

                case AudioKind.Trigger:
                {
                    d.Cue = o.GetString("cue").Trim();
                    d.MinPrecedence = o.GetEnum("minPrecedence", Precedence.Routine);
                    d.MaxPrecedence = o.GetEnum("maxPrecedence", Precedence.Flash);
                    d.Keyword = o.GetString("keyword", string.Empty).Trim();
                    d.Cooldown = CatalogReader.Number(o, "cooldown", 0, 3600);
                    d.Priority = CatalogReader.Integer(o, "priority", -1000, 1000);
                    if (o.Has("channels"))
                    {
                        LogChannelMask mask = LogChannelMask.None;
                        JsonArray channels = o.GetArray("channels");
                        for (int i = 0; i < channels.Count; i++)
                        {
                            if (!Enum.TryParse(channels[i].AsString(), false, out LogChannel channel) || !Enum.IsDefined(typeof(LogChannel), channel))
                                throw new JsonException("canal de radio desconocido '" + channels[i].AsString() + "'.");
                            mask |= (LogChannelMask)(1 << (int)channel);
                        }

                        d.Channels = mask;
                    }

                    break;
                }

                default:
                    d.Cue = o.GetString("cue").Trim();
                    d.Source = o.GetEnum("source", AudioSourceKind.Constant);
                    d.Channel = d.Source == AudioSourceKind.Channel ? o.GetEnum<LogChannel>("channel") : LogChannel.System;
                    d.Base = CatalogReader.Number(o, "base", 0, 1);
                    d.Span = CatalogReader.Number(o, "span", 0, 1, 0);
                    d.WindowMinutes = CatalogReader.Integer(o, "windowMinutes", 0, 1440, 60);
                    d.FullAt = CatalogReader.Integer(o, "fullAt", 0, 100000, 1);
                    break;
            }

            return d;
        }

        private static TrendDefinition ParseTrend(JsonObject o)
        {
            TrendKind kind = o.GetEnum<TrendKind>("kind");
            var d = new TrendDefinition
            {
                Id = CatalogReader.Id(o, "trd."),
                Kind = kind,
                Name = CatalogReader.Label(o, "name"),
                Abbreviation = CatalogReader.Label(o, "abbr"),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty).Trim(),
            };
            if (kind == TrendKind.Resolution)
            {
                d.IntervalMinutes = CatalogReader.Integer(o, "intervalMinutes", 1, 1440);
                d.Samples = CatalogReader.Integer(o, "samples", 2, 2000);
                d.FitSamples = CatalogReader.Integer(o, "fitSamples", 2, 2000, Math.Min(d.Samples, 12));
                return d;
            }

            d.Group = o.GetEnum<TrendGroup>("group");
            d.Gauge = o.GetString("gauge").Trim();
            d.Mode = o.GetEnum("mode", TrendMode.Level);
            d.PerHours = CatalogReader.Number(o, "perHours", 0.01, 168, 1);
            d.Unit = CatalogReader.Label(o, "unit");
            d.Decimals = CatalogReader.Integer(o, "decimals", 0, 3, 0);
            d.Scale = CatalogReader.Number(o, "scale", 1e-6, 1e6, 1);
            d.Cap = CatalogReader.Number(o, "cap", 0, 1e12, 0);
            d.ZeroBased = o.GetBool("zeroBased", true);
            d.HasWarnBelow = o.Has("warnBelow");
            if (d.HasWarnBelow) d.WarnBelow = CatalogReader.Number(o, "warnBelow", -1e12, 1e12);
            d.HasWarnAbove = o.Has("warnAbove");
            if (d.HasWarnAbove) d.WarnAbove = CatalogReader.Number(o, "warnAbove", -1e12, 1e12);
            return d;
        }

        private static RecordDefinition ParseRecord(JsonObject o)
        {
            var d = new RecordDefinition
            {
                Id = CatalogReader.Id(o, "rec."),
                Name = CatalogReader.Label(o, "name"),
                Abbreviation = CatalogReader.Label(o, "abbr"),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty).Trim(),
                Group = o.GetEnum<TrendGroup>("group"),
                Mode = o.GetEnum<RecordMode>("mode"),
                Unit = CatalogReader.Label(o, "unit"),
                Scale = CatalogReader.Number(o, "scale", 1e-6, 1e6, 1),
                Decimals = CatalogReader.Integer(o, "decimals", 0, 2, 0),
                Headline = o.GetBool("headline", false),
                Adverse = o.GetBool("adverse", false),
                Ledger = o.GetBool("ledger", false),
            };
            foreach (string g in Strings(o, "gauges")) d.AddGauge(g.Trim());
            return d;
        }

        private static WeatherDefinition ParseWeather(JsonObject o)
        {
            var d = new WeatherDefinition
            {
                Id = CatalogReader.Id(o, "wx."),
                Name = CatalogReader.Label(o, "name"),
                Abbreviation = CatalogReader.Label(o, "abbr"),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Summary = o.GetString("summary", string.Empty).Trim(),
                Description = o.GetString("description", string.Empty).Trim(),
                Severity = CatalogReader.Integer(o, "severity", 0, 3),
                Visual = o.GetEnum<WeatherVisual>("visual"),
                Intensity = CatalogReader.Number(o, "intensity", 0, 1, 0),
                Initial = o.GetBool("initial", false),
                Grounded = o.GetBool("grounded", false),
                Effects = CatalogReader.Modifiers(o, "effects"),
            };
            JsonArray hours = o.GetArray("hours");
            if (hours.Count != 2) throw new JsonException(hours.Path + ": se esperan dos duraciones, mínima y máxima, en horas.");
            d.MinHours = hours[0].AsDouble();
            d.MaxHours = hours[1].AsDouble();
            foreach (string phase in Strings(o, "onset"))
            {
                DayPhase p;
                if (!Enum.TryParse(phase, false, out p) || !Enum.IsDefined(typeof(DayPhase), p)) throw new JsonException(o.Path + ".onset: fase del día desconocida '" + phase + "'.");
                d.AddOnset(p);
            }

            JsonArray next = o.GetArray("next", true);
            for (int i = 0; next != null && i < next.Count; i++)
            {
                JsonObject n = next[i].AsObject();
                d.AddNext(n.GetString("to").Trim(), CatalogReader.Number(n, "weight", 0, 1000));
            }

            return d;
        }

        private static InspectionDefinition ParseInspection(JsonObject o)
        {
            InspectionKind kind = o.GetEnum<InspectionKind>("kind");
            var d = new InspectionDefinition
            {
                Id = CatalogReader.Id(o, "ins."),
                Kind = kind,
                Name = CatalogReader.Label(o, "name"),
                Abbreviation = CatalogReader.Label(o, "abbr"),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty).Trim(),
            };
            if (kind == InspectionKind.Sheet)
            {
                d.Target = o.GetEnum<InspectionTarget>("target");
                d.History = CatalogReader.Integer(o, "history", 0, 100);
                d.Scan = CatalogReader.Integer(o, "scan", 0, 1000000);
            }
            else
            {
                d.Metric = o.GetEnum<InspectionMetric>("metric");
                d.Target = o.Has("target") ? o.GetEnum<InspectionTarget>("target") : InspectionMetrics.TargetOf(d.Metric);
                d.Warning = CatalogReader.Number(o, "warning", -1e9, 1e9);
                d.Critical = CatalogReader.Number(o, "critical", -1e9, 1e9);
            }

            return d;
        }

        private static StyleDefinition ParseStyle(JsonObject o)
        {
            StyleKind kind = o.GetEnum<StyleKind>("kind");
            var d = new StyleDefinition
            {
                Id = CatalogReader.Id(o, "sty."),
                Kind = kind,
                Name = CatalogReader.Label(o, "name"),
                Order = CatalogReader.Integer(o, "order", -100000, 100000, 0),
                Description = o.GetString("description", string.Empty).Trim(),
            };
            if (kind == StyleKind.Section) return d;
            d.Section = o.GetString("section").Trim();
            d.Forms = Strings(o, "forms");
            d.Use = o.GetString("use", string.Empty).Trim();
            d.Pattern = o.GetString("pattern", string.Empty);
            d.CaseSensitive = o.GetBool("caseSensitive", false);
            d.Scope = o.Has("scope") ? o.GetEnum<StyleScope>("scope") : StyleScope.All;
            if (kind == StyleKind.Family)
            {
                d.Class = o.GetEnum<AbbreviationClass>("class");
                d.Sources = Strings(o, "sources");
                d.Kinds = Strings(o, "kinds");
                d.MaxLength = CatalogReader.Integer(o, "maxLength", 0, 100);
                d.Mnemonic = o.GetBool("mnemonic", false);
                d.Glossary = o.GetBool("glossary", false);
            }

            if (kind == StyleKind.Legend) d.Abbr = o.GetString("abbr").Trim();
            return d;
        }

        /// <summary>Índice de abreviaturas: cada campo que cita una familia, leído del documento original.</summary>
        private static List<StyleAbbreviation> StyleAbbreviations(CatalogReader reader, List<StyleDefinition> style)
        {
            var list = new List<StyleAbbreviation>();
            var legend = new Dictionary<string, StyleDefinition>(StringComparer.Ordinal);
            foreach (StyleDefinition d in style)
                if (d.Kind == StyleKind.Legend && !legend.ContainsKey(d.Abbr)) legend[d.Abbr] = d;
            var documents = new Dictionary<string, IReadOnlyList<JsonObject>>(StringComparer.Ordinal);
            foreach (StyleDefinition f in style)
            {
                if (f.Kind != StyleKind.Family) continue;
                for (int k = 0; k < f.Sources.Length; k++)
                {
                    string source = f.Sources[k];
                    string kind = k < f.Kinds.Length ? f.Kinds[k] : f.Description;
                    int dot = source.IndexOf('.');
                    if (dot <= 0) continue;
                    string doc = source.Substring(0, dot), field = source.Substring(dot + 1);
                    if (!documents.TryGetValue(doc, out IReadOnlyList<JsonObject> entries)) documents[doc] = entries = reader.Entries(doc, false);
                    foreach (JsonObject e in entries)
                    {
                        string abbr = e.GetString(field, string.Empty).Trim();
                        if (abbr.Length == 0) continue;
                        list.Add(new StyleAbbreviation
                        {
                            Abbr = abbr,
                            Meaning = e.GetString("name", e.GetString("id", string.Empty)).Trim(),
                            Family = f,
                            Source = source,
                            EntryId = e.GetString("id", "?"),
                            Legend = legend.TryGetValue(abbr, out StyleDefinition l) ? l : null,
                            Kind = kind,
                        });
                    }
                }
            }

            return list;
        }

        private static PersistenceDefinition ParsePersistence(JsonObject o)
        {
            PersistenceKind kind = o.GetEnum<PersistenceKind>("kind");
            var d = new PersistenceDefinition
            {
                Id = CatalogReader.Id(o, "per."),
                Kind = kind,
                Name = CatalogReader.Label(o, "name"),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty).Trim(),
            };
            if (kind == PersistenceKind.Section) return d;
            d.Key = o.GetString("key").Trim();
            d.Since = o.GetString("since").Trim();
            d.Until = o.GetString("until", string.Empty).Trim();
            d.Legacy = o.GetBool("legacy", false);
            if (kind == PersistenceKind.Record) d.Section = o.GetString("section").Trim();
            return d;
        }

        private static AbsenceDefinition ParseAbsence(JsonObject o)
        {
            AbsenceKind kind = o.GetEnum<AbsenceKind>("kind");
            var d = new AbsenceDefinition
            {
                Id = CatalogReader.Id(o, "abs."),
                Kind = kind,
                Name = CatalogReader.Label(o, "name"),
                Abbreviation = o.GetString("abbr", string.Empty).Trim(),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty).Trim(),
            };
            switch (kind)
            {
                case AbsenceKind.Line:
                    d.Section = o.GetString("section").Trim();
                    d.Gauge = o.GetString("gauge").Trim();
                    d.Mode = o.GetEnum("mode", AbsenceMode.Delta);
                    d.Expand = o.GetEnum("expand", AbsenceExpand.None);
                    d.Unit = o.GetString("unit", string.Empty).Trim();
                    d.Decimals = CatalogReader.Integer(o, "decimals", 0, 3, 0);
                    d.Scale = CatalogReader.Number(o, "scale", 1e-6, 1e6, 1);
                    d.Adverse = o.GetBool("adverse", false);
                    d.Summary = o.GetBool("summary", false);
                    d.HideUnchanged = o.GetBool("hideUnchanged", false);
                    break;
                case AbsenceKind.Halt:
                    d.Gauge = o.GetString("gauge").Trim();
                    d.Message = o.GetString("message", string.Empty).Trim();
                    break;
            }

            return d;
        }

        private static OpeningDefinition ParseOpening(CatalogReader r, JsonObject o)
        {
            OpeningKind kind = o.GetEnum<OpeningKind>("kind");
            var d = new OpeningDefinition
            {
                Id = CatalogReader.Id(o, "opn."),
                Kind = kind,
                Name = CatalogReader.Label(o, "name"),
                Abbreviation = CatalogReader.Label(o, "abbr"),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty).Trim(),
            };
            switch (kind)
            {
                case OpeningKind.Plan:
                    d.Link = o.GetString("link", string.Empty);
                    d.Notice = CatalogReader.Integer(o, "notice", -100000, 100000);
                    break;
                case OpeningKind.Stage:
                {
                    d.After = CatalogReader.Integer(o, "after", -100000, 1000000);
                    JsonArray array = o.GetArray("conditions", true);
                    var conditions = new List<Condition>(array.Count);
                    for (int i = 0; i < array.Count; i++) conditions.Add(ParseCondition(r, array[i].AsObject()));
                    d.Conditions = conditions;
                    d.Effects = o.Has("effects") ? CatalogReader.Modifiers(o, "effects") : new StatModifier[0];
                    d.Legend = o.GetString("legend", string.Empty).Trim();
                    d.Message = o.GetString("message", string.Empty).Trim();
                    d.Requirement = o.GetString("requirement", string.Empty).Trim();
                    break;
                }

                default:
                    d.Goal = ParseCondition(r, o.GetObject("goal"));
                    d.From = CatalogReader.Integer(o, "from", -100000, 1000000);
                    d.To = CatalogReader.Integer(o, "to", -100000, 1000000);
                    break;
            }

            return d;
        }

        private static ScenarioDefinition ParseScenario(CatalogReader r, JsonObject o)
        {
            ScenarioKind kind = o.GetEnum<ScenarioKind>("kind");
            var d = new ScenarioDefinition
            {
                Id = CatalogReader.Id(o, kind == ScenarioKind.Rule ? "sce.rule." : "sce."),
                Kind = kind,
                Name = CatalogReader.Label(o, "name"),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty).Trim(),
            };
            if (kind == ScenarioKind.Rule)
            {
                d.Stat = o.GetString("stat", string.Empty).Trim();
                d.Harder = o.GetEnum<ScenarioHarder>("harder");
                d.Paragraph = o.GetEnum<ScenarioParagraph>("paragraph");
                d.Unit = o.GetString("unit", string.Empty).Trim();
                return d;
            }

            d.Abbreviation = CatalogReader.Label(o, "abbr");
            d.Grade = CatalogReader.Integer(o, "grade", -100, 100);
            d.Default = o.GetBool("default", false);
            d.Stock = CatalogReader.Number(o, "stock", 0, 10, 1);
            d.Effects = o.Has("effects") ? CatalogReader.Modifiers(o, "effects") : new StatModifier[0];
            d.Legend = o.GetString("legend", string.Empty).Trim();
            d.Situation = o.GetString("situation", string.Empty).Trim();
            d.Mission = o.GetString("mission", string.Empty).Trim();
            return d;
        }

        private static DisplayDefinition ParseDisplay(JsonObject o)
        {
            DisplayKind kind = o.GetEnum<DisplayKind>("kind");
            string prefix = kind == DisplayKind.Window ? DisplayCatalog.WindowPrefix : "scr.";
            var d = new DisplayDefinition
            {
                Id = CatalogReader.Id(o, prefix),
                Kind = kind,
                Name = CatalogReader.Label(o, "name"),
                Abbreviation = CatalogReader.Label(o, "abbr"),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty).Trim(),
            };
            switch (kind)
            {
                case DisplayKind.Frame:
                    Pair(o, "reference", 640, 7680, out int rw, out int rh);
                    d.ReferenceWidth = rw;
                    d.ReferenceHeight = rh;
                    Pair(o, "minimum", 320, 7680, out int mw, out int mh);
                    d.MinWidth = mw;
                    d.MinHeight = mh;
                    d.TextFloor = CatalogReader.Number(o, "textFloor", 6, 24);
                    d.SmallestFont = CatalogReader.Number(o, "smallestFont", 6, 32);
                    d.MaxScale = CatalogReader.Number(o, "maxScale", 1, 8);
                    d.Hysteresis = CatalogReader.Number(o, "hysteresis", 0, 0.2);
                    d.Margin = CatalogReader.Integer(o, "margin", 0, 400);
                    d.TopBar = CatalogReader.Integer(o, "topBar", 0, 400);
                    d.Banner = CatalogReader.Integer(o, "banner", 0, 400);
                    d.TabStrip = CatalogReader.Integer(o, "tabStrip", 40, 600);
                    d.TabStripCompact = CatalogReader.Integer(o, "tabStripCompact", 40, 600);
                    d.TabRow = CatalogReader.Integer(o, "tabRow", 10, 200);
                    d.TabRowCompact = CatalogReader.Integer(o, "tabRowCompact", 10, 200);
                    d.TabHead = CatalogReader.Integer(o, "tabHead", 0, 400);
                    d.PagePadding = CatalogReader.Integer(o, "pagePadding", 0, 200);
                    Pair(o, "page", 100, 4000, out int pw, out int ph);
                    d.PageWidth = pw;
                    d.PageHeight = ph;
                    Pair(o, "frameHeight", 100, 4000, out int fmin, out int fmax);
                    d.FrameMin = fmin;
                    d.FrameMax = fmax;
                    d.FrameReserve = CatalogReader.Integer(o, "frameReserve", 0, 1000);
                    d.RadioLines = CatalogReader.Integer(o, "radioLines", 1, 60);
                    d.RadioLine = CatalogReader.Integer(o, "radioLine", 6, 80);
                    d.RadioHead = CatalogReader.Integer(o, "radioHead", 0, 400);
                    d.RadioSideMin = CatalogReader.Integer(o, "radioSideMin", 100, 2000);
                    break;
                case DisplayKind.Aspect:
                    JsonArray band = o.GetArray("aspect");
                    if (band.Count != 2) throw new JsonException(band.Path + ": se esperan dos proporciones, mínima y máxima.");
                    d.MinAspect = band[0].AsDouble();
                    d.MaxAspect = band[1].AsDouble();
                    d.Match = CatalogReader.Number(o, "match", 0, 1);
                    d.Radio = o.GetEnum<RadioDock>("radio");
                    d.Share = CatalogReader.Number(o, "share", 0.05, 0.6);
                    d.MaxContent = CatalogReader.Integer(o, "maxContent", 0, 16000, 0);
                    break;
                case DisplayKind.Window:
                    d.Mode = o.GetEnum<WindowMode>("mode");
                    d.Fraction = CatalogReader.Number(o, "fraction", 0, 1, 0);
                    if (o.Has("size"))
                    {
                        Pair(o, "size", 320, 7680, out int ww, out int wh);
                        d.Width = ww;
                        d.Height = wh;
                    }

                    break;
            }

            return d;
        }

        private static void Pair(JsonObject o, string key, int min, int max, out int first, out int second)
        {
            JsonArray a = o.GetArray(key);
            if (a.Count != 2) throw new JsonException(a.Path + ": se esperan dos medidas, ancho y alto.");
            first = a[0].AsInt();
            second = a[1].AsInt();
            if (first < min || first > max || second < min || second > max)
            {
                throw new JsonException(a.Path + ": medidas fuera de rango [" + min + ", " + max + "].");
            }
        }

        private static GlossaryDefinition ParseGlossary(JsonObject o)
        {
            GlossaryKind kind = o.GetEnum<GlossaryKind>("kind");
            var d = new GlossaryDefinition
            {
                Id = CatalogReader.Id(o, "glo."),
                Kind = kind,
                Name = CatalogReader.Label(o, "name"),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty).Trim(),
            };
            switch (kind)
            {
                case GlossaryKind.Section:
                    d.Tabs = Strings(o, "tabs");
                    d.General = o.GetBool("general", false);
                    break;
                case GlossaryKind.Term:
                    d.Section = o.GetString("section").Trim();
                    d.Title = o.GetString("title", string.Empty).Trim();
                    d.Aliases = Strings(o, "aliases");
                    d.SeeAlso = Strings(o, "seeAlso");
                    d.Gauge = o.GetString("gauge", string.Empty).Trim();
                    d.Reading = o.GetString("reading", string.Empty).Trim();
                    d.Unit = o.GetString("unit", string.Empty).Trim();
                    d.Decimals = CatalogReader.Integer(o, "decimals", 0, 3, 0);
                    d.Scale = CatalogReader.Number(o, "scale", 1e-6, 1e6, 1);
                    d.Trend = o.GetString("trend", string.Empty).Trim();
                    break;
                default:
                    d.Section = o.GetString("section").Trim();
                    d.Table = o.GetEnum<GlossaryTable>("table");
                    d.Qualifier = o.GetString("qualifier", string.Empty).Trim();
                    d.Bare = o.GetBool("bare", true);
                    d.Parent = o.GetString("parent", string.Empty).Trim();
                    break;
            }

            return d;
        }

        private static InstructionDefinition ParseInstruction(JsonObject o)
        {
            var d = new InstructionDefinition
            {
                Id = CatalogReader.Id(o, "ins."),
                Name = CatalogReader.Label(o, "name"),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty).Trim(),
                Purpose = o.GetString("purpose", string.Empty).Trim(),
                Tab = o.GetString("tab", string.Empty).Trim(),
                Terms = Strings(o, "terms"),
            };
            JsonArray goals = o.GetArray("goals", true);
            var list = new InstructionGoal[goals != null ? goals.Count : 0];
            for (int i = 0; i < list.Length; i++)
            {
                JsonObject g = goals[i].AsObject();
                var goal = new InstructionGoal
                {
                    Kind = g.GetEnum<InstructionGoalKind>("kind"),
                    Label = g.GetString("label", string.Empty).Trim(),
                    Gauge = g.GetString("gauge", string.Empty).Trim(),
                    Unit = g.GetString("unit", string.Empty).Trim(),
                    Unlock = g.GetString("unlock", string.Empty).Trim(),
                    Argument = g.GetString("argument", string.Empty).Trim(),
                };
                if (goal.Kind == InstructionGoalKind.Gauge)
                {
                    goal.Mode = g.GetEnum("mode", InstructionGoalMode.AtLeast);
                    goal.Target = CatalogReader.Number(g, "target", -1e12, 1e12);
                    goal.Decimals = CatalogReader.Integer(g, "decimals", 0, 3, 0);
                }
                else if (goal.Kind == InstructionGoalKind.Console)
                {
                    goal.Fact = g.GetEnum<InstructionFact>("fact");
                }

                list[i] = goal;
            }

            d.Goals = list;
            return d;
        }

        private static NoticeDefinition ParseNotice(JsonObject o)
        {
            return new NoticeDefinition
            {
                Id = CatalogReader.Id(o, "ntc."),
                Name = CatalogReader.Label(o, "name"),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Source = o.GetString("source", string.Empty).Trim(),
                Tab = o.GetString("tab", string.Empty).Trim(),
                Level = o.GetEnum("level", NoticeLevel.Routine),
                Title = o.GetString("title", string.Empty).Trim(),
                Description = o.GetString("description", string.Empty).Trim(),
                Coalesce = CatalogReader.Integer(o, "coalesce", -1, 100000, 0),
                Lead = CatalogReader.Integer(o, "lead", -1, 100000, 0),
            };
        }

        private static PaletteDefinition ParsePalette(JsonObject o)
        {
            return new PaletteDefinition
            {
                Id = CatalogReader.Id(o, "pal."),
                Name = CatalogReader.Label(o, "name"),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Kind = o.GetEnum("kind", PaletteKind.Console),
                Section = o.GetString("section", string.Empty).Trim(),
                Action = o.GetString("action", string.Empty).Trim(),
                Tab = o.GetString("tab", string.Empty).Trim(),
                Family = o.GetString("family", string.Empty).Trim(),
                Title = o.GetString("title", string.Empty).Trim(),
                Keywords = Strings(o, "keywords"),
                Description = o.GetString("description", string.Empty).Trim(),
                Amount = CatalogReader.Integer(o, "amount", -1, 100000, 0),
            };
        }

        private static string[] Strings(JsonObject o, string key)
        {
            JsonArray a = o.GetArray(key, true);
            if (a == null || a.Count == 0) return Array.Empty<string>();
            var list = new string[a.Count];
            for (int i = 0; i < list.Length; i++) list[i] = a[i].AsString().Trim();
            return list;
        }

        private static AudioSegment ParseAudioSegment(JsonObject o)
        {
            AudioWave wave = o.GetEnum<AudioWave>("wave");
            double freq = wave == AudioWave.Noise ? 0 : CatalogReader.Number(o, "freq", 0, 100000);
            return new AudioSegment
            {
                Wave = wave,
                Frequency = freq,
                FrequencyEnd = wave == AudioWave.Noise ? 0 : CatalogReader.Number(o, "freqEnd", 0, 100000, freq),
                Overtone = CatalogReader.Number(o, "overtone", 0, 1, 0),
                Seconds = CatalogReader.Number(o, "seconds", 0, 600),
                Gain = CatalogReader.Number(o, "gain", 0, 1, 1),
                Attack = CatalogReader.Number(o, "attack", 0, 600, 0),
                Release = CatalogReader.Number(o, "release", 0, 600, 0),
                Repeat = CatalogReader.Integer(o, "repeat", 0, 256, 1),
                Gap = CatalogReader.Number(o, "gap", 0, 600, 0),
                At = o.Has("at") ? CatalogReader.Number(o, "at", 0, 600) : -1,
            };
        }

        private static StaffDefinition ParseStaff(JsonObject o)
        {
            StaffKind kind = o.GetEnum<StaffKind>("kind");
            bool office = kind == StaffKind.Office;
            return new StaffDefinition
            {
                Id = CatalogReader.Id(o, "stf."),
                Kind = kind,
                Name = CatalogReader.Label(o, "name"),
                Abbr = office ? string.Empty : CatalogReader.Label(o, "abbr"),
                Area = office ? StaffArea.Research : o.GetEnum<StaffArea>("area"),
                Default = !office && o.GetBool("default", false),
                ReportMinute = office ? CatalogReader.Integer(o, "reportMinute", 0, 1439) : 0,
                ReviewMinute = office ? CatalogReader.Integer(o, "reviewMinute", 0, 59) : 0,
                DeclineHours = office ? CatalogReader.Integer(o, "declineHours", 0, 720) : 0,
                ContractMargin = office ? CatalogReader.Number(o, "contractMargin", 0, 10) : 1,
                RegroupRatio = office ? CatalogReader.Number(o, "regroupRatio", 0, 10) : 0,
                SeriesDays = office ? CatalogReader.Integer(o, "seriesDays", 0, 60) : 0,
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static DoctrineBoardDefinition ParseBoard(JsonObject o)
        {
            DoctrineBoardKind kind = o.GetEnum<DoctrineBoardKind>("kind");
            bool board = kind == DoctrineBoardKind.Board, area = kind == DoctrineBoardKind.Area, origin = kind == DoctrineBoardKind.Origin;
            bool indicator = kind == DoctrineBoardKind.Indicator;
            var branches = new List<string>();
            JsonArray list = area ? o.GetArray("branches", true) : null;
            for (int i = 0; list != null && i < list.Count; i++) branches.Add(list[i].AsString());
            return new DoctrineBoardDefinition
            {
                Id = CatalogReader.Id(o, "dbd."),
                Kind = kind,
                Name = CatalogReader.Label(o, "name"),
                Abbr = o.GetString("abbr", string.Empty),
                ReportHour = board ? CatalogReader.Integer(o, "reportHour", 0, 23) : 0,
                SeriesDays = board ? CatalogReader.Integer(o, "seriesDays", 1, 30) : 0,
                Changes = board ? CatalogReader.Integer(o, "changes", 0, 64) : 0,
                ChangeShare = board ? CatalogReader.Number(o, "changeShare", 0, 1) : 0,
                Branches = branches,
                Prefix = origin ? o.GetString("prefix", string.Empty) : string.Empty,
                Tier = origin ? o.GetEnum<BoardTier>("tier") : BoardTier.Permanent,
                Stat = indicator ? o.GetString("stat", string.Empty) : string.Empty,
                Area = indicator ? o.GetString("area", string.Empty) : string.Empty,
                Better = indicator ? o.GetEnum<BoardBetter>("better") : BoardBetter.Higher,
                Scale = indicator ? o.GetEnum<BoardScale>("scale", BoardScale.Factor) : BoardScale.Factor,
                Target = indicator ? CatalogReader.Number(o, "target", 0, 1000) : 0,
                Weight = indicator ? CatalogReader.Number(o, "weight", 0, 100, 1) : 0,
                Unit = indicator ? o.GetString("unit", string.Empty) : string.Empty,
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static ReconDefinition ParseRecon(CatalogReader reader, JsonObject o)
        {
            ReconKind kind = o.GetEnum<ReconKind>("kind");
            bool section = kind == ReconKind.Section;
            return new ReconDefinition
            {
                Id = CatalogReader.Id(o, "rcn."),
                Kind = kind,
                Name = CatalogReader.Label(o, "name"),
                Abbr = CatalogReader.Label(o, "abbr"),
                Unlock = o.GetString("unlock", string.Empty),
                Teams = section ? CatalogReader.Integer(o, "teams", 1, 12) : 0,
                Men = section ? CatalogReader.Integer(o, "men", 1, 12) : 0,
                MinMen = section ? CatalogReader.Integer(o, "minMen", 1, 12) : 0,
                WoundHours = section ? CatalogReader.Integer(o, "woundHours", 1, 168) : 0,
                ReplaceHours = section ? CatalogReader.Integer(o, "replaceHours", 1, 336) : 0,
                Validity = section ? CatalogReader.Integer(o, "validity", 1, 168) : 0,
                HordeHours = section ? CatalogReader.Number(o, "hordeHours", 0, 12) : 0,
                Watch = section ? CatalogReader.Number(o, "watch", 0, 1) : 0,
                ReportHour = section ? CatalogReader.Integer(o, "reportHour", 0, 23) : 0,
                AutoBelow = section ? CatalogReader.Number(o, "autoBelow", 0, 1) : 0,
                Hours = section ? 0 : CatalogReader.Integer(o, "hours", 1, 48),
                Cost = section ? ItemBundle.Empty : reader.Bundle(o, "cost", true),
                Quality = section ? 0 : CatalogReader.Number(o, "quality", 0.05, 1),
                Coverage = section ? ReconCoverage.Sector : o.GetEnum<ReconCoverage>("coverage"),
                Spill = section ? 0 : CatalogReader.Number(o, "spill", 0, 1, 0),
                Risk = section ? 0 : CatalogReader.Number(o, "risk", 0, 1, 0),
                WoundsMin = section ? 0 : CatalogReader.Integer(o, "woundsMin", 0, 12, 0),
                WoundsMax = section ? 0 : CatalogReader.Integer(o, "woundsMax", 0, 12, 0),
                Lethality = section ? 0 : CatalogReader.Number(o, "lethality", 0, 1, 0),
                Team = !section && o.GetBool("team", true),
                Window = section ? ReconWindow.Any : o.GetEnum<ReconWindow>("window"),
                Detect = !section && o.GetBool("detect", false),
                Continuous = !section && o.GetBool("continuous", false),
                Cooldown = section ? 0 : CatalogReader.Integer(o, "cooldown", 0, 168, 0),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static IncidentOutcome ParseOutcome(CatalogReader reader, JsonObject o)
        {
            var losses = new List<IncidentLoss>();
            JsonArray list = o.GetArray("losses", true);
            for (int i = 0; list != null && i < list.Count; i++)
            {
                JsonObject j = list[i].AsObject();
                losses.Add(new IncidentLoss { Item = reader.Item(j, "item"), Share = CatalogReader.Number(j, "share", 0, 1) });
            }

            return new IncidentOutcome
            {
                Text = o.GetString("text", string.Empty),
                Gain = reader.Bundle(o, "gain", true),
                Losses = losses,
                Effects = o.Has("effects") ? CatalogReader.Modifiers(o, "effects") : new StatModifier[0],
                Hours = CatalogReader.Integer(o, "hours", 0, 168, 0),
                Legend = o.GetString("legend", string.Empty),
                Injured = CatalogReader.Integer(o, "injured", 0, 12, 0),
                InjuredHours = CatalogReader.Integer(o, "injuredHours", 0, 168, 0),
            };
        }

        private static HonourDefinition ParseHonour(JsonObject o)
        {
            HonourKind kind = o.GetEnum<HonourKind>("kind");
            bool board = kind == HonourKind.Board, medal = kind == HonourKind.Medal, milestone = kind == HonourKind.Milestone;
            var tiers = new List<HonourTier>();
            JsonArray tl = milestone ? o.GetArray("tiers") : null;
            for (int i = 0; tl != null && i < tl.Count; i++)
            {
                JsonObject t = tl[i].AsObject();
                tiers.Add(new HonourTier { At = CatalogReader.Number(t, "at", 0, 1e12), Reward = CatalogReader.Number(t, "reward", 0, 1000, 0) });
            }

            JsonObject guard = milestone && o.Has("guard") ? o.GetObject("guard") : null;
            return new HonourDefinition
            {
                Id = CatalogReader.Id(o, "hon."),
                Kind = kind,
                Name = CatalogReader.Label(o, "name"),
                Abbr = medal ? CatalogReader.Label(o, "abbr") : o.GetString("abbr", string.Empty),
                Item = board ? o.GetString("item") : string.Empty,
                Minute = board ? CatalogReader.Integer(o, "minute", 0, 1439) : 0,
                SquadCap = board ? CatalogReader.Number(o, "squadCap", 0, 100) : 0,
                RearCap = board ? CatalogReader.Number(o, "rearCap", 0, 100) : 0,
                Roll = board ? CatalogReader.Integer(o, "roll", 0, 100) : 0,
                Side = medal ? o.GetEnum<HonourSide>("side") : HonourSide.Front,
                Deed = medal ? o.GetEnum<HonourDeed>("deed") : HonourDeed.Engagements,
                Threshold = medal ? CatalogReader.Number(o, "threshold", 0, 100000, 0) : 0,
                Quota = medal ? CatalogReader.Integer(o, "quota", 0, 100, 0) : 0,
                Morale = medal ? CatalogReader.Number(o, "morale", 0, 50, 0) : 0,
                Counter = milestone ? o.GetString("counter") : string.Empty,
                Label = milestone ? CatalogReader.Label(o, "label") : string.Empty,
                Scope = milestone && o.Has("scope") ? o.GetEnum<MilestoneScope>("scope") : MilestoneScope.Service,
                Tiers = tiers,
                Effects = milestone && o.Has("effects") ? CatalogReader.Modifiers(o, "effects") : new StatModifier[0],
                Legend = o.GetString("legend", string.Empty),
                Guard = guard != null ? guard.GetString("counter") : string.Empty,
                GuardMax = guard != null ? CatalogReader.Number(guard, "max", 0, 1e12) : 0,
                GuardLabel = guard != null ? guard.GetString("label", string.Empty) : string.Empty,
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static CadreDefinition ParseCadre(JsonObject o)
        {
            CadreKind kind = o.GetEnum<CadreKind>("kind");
            return new CadreDefinition
            {
                Id = CatalogReader.Id(o, "cad."),
                Kind = kind,
                Name = CatalogReader.Label(o, "name"),
                Abbr = CatalogReader.Label(o, "abbr"),
                Capacity = CatalogReader.Integer(o, "capacity", 0, 100),
                PerTrade = kind == CadreKind.Rear ? CatalogReader.Integer(o, "perTrade", 0, 100, 1) : 0,
                Minimum = CatalogReader.Number(o, "minimum", 0, 100000),
                Retain = CatalogReader.Number(o, "retain", 0, 1, 1),
                Bonus = CatalogReader.Number(o, "bonus", 0, 100000, 0),
                Cap = CatalogReader.Number(o, "cap", 0, 100000),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static DoctrineTreeDefinition ParseTree(CatalogReader reader, JsonObject o)
        {
            DoctrineTreeKind kind = o.GetEnum<DoctrineTreeKind>("kind");
            bool node = kind == DoctrineTreeKind.Node;
            var requires = new List<DoctrineTreeRequirement>();
            JsonArray req = o.GetArray("requires", true);
            for (int i = 0; req != null && i < req.Count; i++)
            {
                JsonObject q = req[i].AsObject();
                requires.Add(new DoctrineTreeRequirement { Node = q.GetString("node"), Rank = CatalogReader.Integer(q, "rank", 1, 10, 1) });
            }

            var stock = new List<DoctrineTreeStock>();
            JsonArray st = o.GetArray("stock", true);
            for (int i = 0; st != null && i < st.Count; i++)
            {
                JsonObject q = st[i].AsObject();
                stock.Add(new DoctrineTreeStock { Item = q.GetString("item"), Amount = CatalogReader.Number(q, "amount", 0, 1e9) });
            }

            var grants = new List<string>();
            JsonArray un = o.GetArray("unlocks", true);
            for (int i = 0; un != null && i < un.Count; i++) grants.Add(un[i].AsString());
            return new DoctrineTreeDefinition
            {
                Id = CatalogReader.Id(o, "tre."),
                Name = CatalogReader.Label(o, "name"),
                Abbr = kind == DoctrineTreeKind.Branch ? CatalogReader.Label(o, "abbr") : o.GetString("abbr", string.Empty),
                Kind = kind,
                Item = kind == DoctrineTreeKind.Board ? o.GetString("item") : string.Empty,
                Branch = node ? o.GetString("branch") : string.Empty,
                Ranks = CatalogReader.Integer(o, "ranks", 0, 10, node ? 1 : 0),
                Cost = CatalogReader.Number(o, "cost", 0, 100000, 0),
                Growth = CatalogReader.Number(o, "growth", 0, 10, 1),
                Requires = requires,
                Effects = node && o.Has("effects") ? CatalogReader.Modifiers(o, "effects") : new StatModifier[0],
                Label = o.GetString("label", string.Empty),
                Stock = stock,
                Unlocks = grants,
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static PrestigeDefinition ParsePrestige(JsonObject o)
        {
            PrestigeKind kind = o.GetEnum<PrestigeKind>("kind");
            bool regroup = kind == PrestigeKind.Regroup;
            return new PrestigeDefinition
            {
                Id = CatalogReader.Id(o, "prs."),
                Name = CatalogReader.Label(o, "name"),
                Kind = kind,
                Item = regroup ? o.GetString("item") : string.Empty,
                MinDays = CatalogReader.Integer(o, "minDays", 0, 1000, 0),
                MinDossiers = CatalogReader.Integer(o, "minDossiers", 0, 1000, 0),
                BonusCap = CatalogReader.Integer(o, "bonusCap", 0, 100000, 0),
                Records = CatalogReader.Integer(o, "records", 0, 1000, 0),
                Window = CatalogReader.Integer(o, "window", 0, 10080, 0),
                ReportMinute = CatalogReader.Integer(o, "reportMinute", 0, 1439, 0),
                Culmination = regroup ? CatalogReader.Number(o, "culmination", 0, 1000, 0) : 0,
                Effects = regroup ? CatalogReader.Modifiers(o, "effects") : new StatModifier[0],
                Measures = regroup ? CatalogReader.Label(o, "measures") : string.Empty,
                Counter = regroup ? string.Empty : o.GetString("counter"),
                Per = CatalogReader.Number(o, "per", 0, 1e12, 1),
                Curve = o.Has("curve") ? o.GetEnum<MeritCurve>("curve") : MeritCurve.Linear,
                Weight = CatalogReader.Number(o, "weight", -1000, 1000, 1),
                Cap = CatalogReader.Number(o, "cap", 0, 100000, 0),
                Label = regroup ? string.Empty : CatalogReader.Label(o, "label"),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static MoraleDefinition ParseMorale(JsonObject o)
        {
            MoraleKind kind = o.GetEnum<MoraleKind>("kind");
            bool level = kind == MoraleKind.Level;
            return new MoraleDefinition
            {
                Id = CatalogReader.Id(o, "mor."),
                Name = CatalogReader.Label(o, "name"),
                Abbr = level ? CatalogReader.Label(o, "abbr") : o.GetString("abbr", string.Empty),
                Kind = kind,
                Level = level ? o.GetEnum<MoraleLevel>("level") : MoraleLevel.Steady,
                From = CatalogReader.Number(o, "from", 0, 100, 0),
                Margin = CatalogReader.Number(o, "margin", 0, 20, 0),
                Fire = CatalogReader.Number(o, "fire", 0.1, 2, 1),
                Risk = CatalogReader.Number(o, "risk", 0.1, 3, 1),
                Efficiency = CatalogReader.Number(o, "efficiency", 0.1, 2, 1),
                Accidents = CatalogReader.Number(o, "accidents", 0, 5, 1),
                Learning = CatalogReader.Number(o, "learning", 0.1, 3, 1),
                Start = CatalogReader.Number(o, "start", 0, 100, 0),
                Base = CatalogReader.Number(o, "base", 0, 100, 0),
                Rise = CatalogReader.Number(o, "rise", 0, 50, 0),
                Fall = CatalogReader.Number(o, "fall", 0, 50, 0),
                HalfLife = CatalogReader.Number(o, "halfLife", 0, 720, 0),
                ShockCap = CatalogReader.Number(o, "shockCap", 0, 100, 0),
                LiftCap = CatalogReader.Number(o, "liftCap", 0, 100, 0),
                Killed = CatalogReader.Number(o, "killed", 0, 100, 0),
                Wounded = CatalogReader.Number(o, "wounded", 0, 100, 0),
                Comrade = CatalogReader.Number(o, "comrade", 0, 100, 0),
                Repelled = CatalogReader.Number(o, "repelled", 0, 100, 0),
                Fatigue = Numbers(o, "fatigue"),
                Ammo = Numbers(o, "ammo"),
                Acting = CatalogReader.Number(o, "acting", -100, 0, 0),
                Leaderless = CatalogReader.Number(o, "leaderless", -100, 0, 0),
                SupplyDays = CatalogReader.Number(o, "supplyDays", 0, 30, 0),
                Supply = CatalogReader.Number(o, "supply", -100, 0, 0),
                CriticalDays = CatalogReader.Number(o, "criticalDays", 0, 30, 0),
                Critical = CatalogReader.Number(o, "critical", -100, 0, 0),
                Ration = Numbers(o, "ration"),
                Orders = Numbers(o, "orders"),
                Accident = CatalogReader.Number(o, "accident", 0, 100, 0),
                Evacuated = CatalogReader.Number(o, "evacuated", 0, 100, 0),
                FrontKilled = CatalogReader.Number(o, "frontKilled", 0, 100, 0),
                SectorFall = CatalogReader.Number(o, "sectorFall", 0, 100, 0),
                Recapture = CatalogReader.Number(o, "recapture", 0, 100, 0),
                Understaffed = CatalogReader.Number(o, "understaffed", -100, 0, 0),
                UnderstaffedCap = CatalogReader.Number(o, "understaffedCap", -100, 0, 0),
                Share = CatalogReader.Number(o, "share", 0, 5, 0),
                Minute = CatalogReader.Integer(o, "minute", 0, 1439, 0),
                Hours = CatalogReader.Integer(o, "hours", 0, 240, 0),
                Bonus = CatalogReader.Number(o, "bonus", 0, 100, 0),
                Precedence = o.Has("precedence") ? o.GetEnum<Precedence>("precedence") : Precedence.Routine,
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        /// <summary>Lista de números de una entrada (vacía si falta la clave).</summary>
        private static double[] Numbers(JsonObject o, string key)
        {
            JsonArray array = o.GetArray(key, true);
            if (array == null) return new double[0];
            var values = new double[array.Count];
            for (int i = 0; i < array.Count; i++) values[i] = array[i].AsDouble();
            return values;
        }

        private static RationingDefinition ParseRationing(JsonObject o)
        {
            RationingKind kind = o.GetEnum<RationingKind>("kind");
            var meals = new int[0];
            if (kind == RationingKind.Commissary)
            {
                JsonArray array = o.GetArray("meals");
                meals = new int[array.Count];
                for (int i = 0; i < array.Count; i++)
                {
                    int m = array[i].AsInt();
                    if (m < 0 || m >= 1440) throw new JsonException(o.Path + ".meals[" + i + "]: " + m + " fuera del día [0, 1439].");
                    meals[i] = m;
                }
            }

            return new RationingDefinition
            {
                Id = CatalogReader.Id(o, "rat."),
                Name = CatalogReader.Label(o, "name"),
                Kind = kind,
                Level = CatalogReader.Integer(o, "level", 0, 10, 0),
                Share = CatalogReader.Number(o, "share", 0.1, 2, 1),
                From = CatalogReader.Number(o, "from", 0, 1, 0),
                Efficiency = CatalogReader.Number(o, "efficiency", 0.1, 1, 1),
                Precedence = o.Has("precedence") ? o.GetEnum<Precedence>("precedence") : Precedence.Routine,
                Allotment = CatalogReader.Integer(o, "allotment", 0, 10000, 0),
                AllotmentMinute = CatalogReader.Integer(o, "allotmentMinute", 0, 1439, 360),
                Quota = CatalogReader.Integer(o, "quota", 0, 100, 0),
                Meals = meals,
                WithdrawHours = CatalogReader.Integer(o, "withdrawHours", 0, 720, 0),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static FrontAssessmentDefinition ParseAssessment(JsonObject o)
        {
            return new FrontAssessmentDefinition
            {
                Id = CatalogReader.Id(o, "fas."),
                Name = CatalogReader.Label(o, "name"),
                Level = o.GetEnum<FrontAssessment>("level"),
                From = CatalogReader.Integer(o, "from", 0, 100),
                Precedence = o.GetEnum<Precedence>("precedence"),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static TensionFactorDefinition ParseTensionFactor(JsonObject o)
        {
            JsonArray array = o.GetArray("weights");
            var weights = new int[array.Count];
            for (int i = 0; i < array.Count; i++)
            {
                int w = array[i].AsInt();
                if (w < -1000 || w > 100) throw new JsonException(o.Path + ".weights[" + i + "]: " + w + " fuera de rango [0, 100].");
                weights[i] = w;
            }

            return new TensionFactorDefinition
            {
                Id = CatalogReader.Id(o, "ten."),
                Name = CatalogReader.Label(o, "name"),
                Factor = o.GetEnum<TensionFactor>("factor"),
                Weights = weights,
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static EvacuationPlanDefinition ParseEvacuationPlan(CatalogReader r, JsonObject o)
        {
            return new EvacuationPlanDefinition
            {
                Id = CatalogReader.Id(o, "evp."),
                Name = CatalogReader.Label(o, "name"),
                Short = CatalogReader.Label(o, "short"),
                Depot = o.GetBool("depot", false),
                LiftKgPerHour = CatalogReader.Number(o, "liftKgPerHour", 0, 100000, 0),
                AmmoReserve = CatalogReader.Number(o, "ammoReserve", 0, 1, 0),
                Withdraw = o.GetEnum<EvacuationScope>("withdraw"),
                EchelonMinutes = CatalogReader.Number(o, "echelonMinutes", 0, 240, 0),
                Rearguard = CatalogReader.Integer(o, "rearguard", 0, 6, 0),
                PressureLoss = CatalogReader.Number(o, "pressureLoss", 0, 0.5, 0),
                Cede = o.GetBool("cede", false),
                MinStatus = o.GetEnum<SectorStatus>("minStatus"),
                Cost = r.Bundle(o, "cost", true),
                Unlock = o.GetString("unlock", string.Empty),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static AlertRuleDefinition ParseAlertRule(JsonObject o)
        {
            return new AlertRuleDefinition
            {
                Id = CatalogReader.Id(o, "alr."),
                Name = CatalogReader.Label(o, "name"),
                Kind = o.GetEnum<AlertKind>("kind"),
                Threshold = CatalogReader.Integer(o, "threshold", 0, 100),
                Precedence = o.GetEnum<Precedence>("precedence"),
                EscalateMinutes = CatalogReader.Integer(o, "escalateMinutes", 0, 1440, 0),
                RepeatMinutes = CatalogReader.Integer(o, "repeatMinutes", 0, 1440, 0),
                HoldMinutes = CatalogReader.Integer(o, "holdMinutes", 0, 240, 0),
                Tone = o.GetEnum<AlertTone>("tone"),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static ThreatBandDefinition ParseThreatBand(JsonObject o)
        {
            return new ThreatBandDefinition
            {
                Id = CatalogReader.Id(o, "thb."),
                Name = CatalogReader.Label(o, "name"),
                Band = o.GetEnum<ThreatBand>("band"),
                PerHour = CatalogReader.Number(o, "perHour", 0, 100),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static HoldGradeDefinition ParseHoldGrade(JsonObject o)
        {
            return new HoldGradeDefinition
            {
                Id = CatalogReader.Id(o, "hld."),
                Name = CatalogReader.Label(o, "name"),
                Grade = o.GetEnum<HoldGrade>("grade"),
                Hours = CatalogReader.Number(o, "hours", 0, 24 * 30),
                Factor = CatalogReader.Number(o, "factor", 0.01, 1),
                Precedence = CatalogReader.Integer(o, "precedence", 0, 3, 0),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static ExploitationDefinition ParseExploitation(JsonObject o)
        {
            return new ExploitationDefinition
            {
                Id = CatalogReader.Id(o, "exp."),
                Name = CatalogReader.Label(o, "name"),
                Level = o.GetEnum<ExploitationLevel>("level"),
                Bonus = CatalogReader.Number(o, "bonus", 0.05, 3),
                Attraction = CatalogReader.Number(o, "attraction", 0.5, 2),
                WorstStatus = o.GetEnum("worstStatus", SectorStatus.Red),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static FatigueLevelDefinition ParseFatigueLevel(JsonObject o)
        {
            return new FatigueLevelDefinition
            {
                Id = CatalogReader.Id(o, "fat."),
                Name = CatalogReader.Label(o, "name"),
                Level = o.GetEnum<FatigueLevel>("level"),
                Floor = CatalogReader.Number(o, "floor", 0, 100),
                Margin = CatalogReader.Number(o, "margin", 0, 50, 0),
                Fire = CatalogReader.Number(o, "fire", 0.05, 1, 1),
                Ammo = CatalogReader.Number(o, "ammo", 1, 5, 1),
                Risk = CatalogReader.Number(o, "risk", 1, 5, 1),
                Collapse = CatalogReader.Number(o, "collapse", 0, 0.5, 0),
                Precedence = CatalogReader.Integer(o, "precedence", 0, 3, 0),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static FireMissionDefinition ParseFireMission(JsonObject o)
        {
            return new FireMissionDefinition
            {
                Id = CatalogReader.Id(o, "fms."),
                Name = CatalogReader.Label(o, "name"),
                Short = CatalogReader.Label(o, "short"),
                Kind = o.GetEnum<FireMissionKind>("kind"),
                Minutes = CatalogReader.Integer(o, "minutes", 0, 1440),
                Rate = CatalogReader.Number(o, "rate", 0, 60, 0),
                Salvo = CatalogReader.Integer(o, "salvo", 0, 16, 0),
                Tubes = CatalogReader.Integer(o, "tubes", 0, 8),
                Suppression = CatalogReader.Number(o, "suppression", 0, 1, 0),
                Attrition = CatalogReader.Number(o, "attrition", 0, 1, 0),
                Kill = CatalogReader.Number(o, "kill", 0, 10, 0),
                WearCut = CatalogReader.Number(o, "wearCut", 0, 1, 0),
                Reserve = CatalogReader.Integer(o, "reserve", 0, 100, 0),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static EnduranceLevelDefinition ParseEnduranceLevel(JsonObject o)
        {
            return new EnduranceLevelDefinition
            {
                Id = CatalogReader.Id(o, "trc."),
                Name = CatalogReader.Label(o, "name"),
                Level = o.GetEnum<EnduranceLevel>("level"),
                FloorHours = CatalogReader.Number(o, "floorHours", 0, 720),
                MarginHours = CatalogReader.Number(o, "marginHours", 0, 48, 0),
                Precedence = CatalogReader.Integer(o, "precedence", 0, 3, 0),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static RecoveryPlanDefinition ParseRecoveryPlan(CatalogReader r, JsonObject o)
        {
            return new RecoveryPlanDefinition
            {
                Id = CatalogReader.Id(o, "rcv."),
                Name = CatalogReader.Label(o, "name"),
                Short = CatalogReader.Label(o, "short"),
                MinSquads = CatalogReader.Integer(o, "minSquads", 1, 12),
                MaxSquads = CatalogReader.Integer(o, "maxSquads", 1, 12),
                PrepHours = CatalogReader.Number(o, "prepHours", 0, 48),
                AssaultHours = CatalogReader.Number(o, "assaultHours", 0.25, 24),
                Power = CatalogReader.Number(o, "power", 0.1, 1000),
                Cost = r.Bundle(o, "cost", true),
                AmmoShare = CatalogReader.Number(o, "ammoShare", 0, 1),
                SuccessLoss = CatalogReader.Number(o, "successLoss", 0, 0.9),
                FailLoss = CatalogReader.Number(o, "failLoss", 0, 0.9),
                Spread = CatalogReader.Number(o, "spread", 0.05, 0.95),
                Control = CatalogReader.Number(o, "control", 1, 100),
                ConsolidateHours = CatalogReader.Number(o, "consolidateHours", 0, 72, 0),
                ConsolidatePerHour = CatalogReader.Number(o, "consolidatePerHour", 0, 50, 0),
                Shield = CatalogReader.Number(o, "shield", 0, 0.9, 0),
                Restore = CatalogReader.Number(o, "restore", 0, 0.8, 0),
                Repulse = CatalogReader.Number(o, "repulse", 0, 1),
                MaxRepulse = CatalogReader.Number(o, "maxRepulse", 0, 1),
                Unlock = o.GetString("unlock", string.Empty),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static IntegrityFactorDefinition ParseIntegrityFactor(JsonObject o)
        {
            return new IntegrityFactorDefinition
            {
                Id = CatalogReader.Id(o, "int."),
                Name = CatalogReader.Label(o, "name"),
                Short = CatalogReader.Label(o, "short"),
                Factor = o.GetEnum<IntegrityFactor>("factor"),
                Weight = CatalogReader.Number(o, "weight", 0.01, 1),
                Reference = CatalogReader.Number(o, "reference", 0.01, 100),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static SectorStatusDefinition ParseSectorStatus(JsonObject o)
        {
            return new SectorStatusDefinition
            {
                Id = CatalogReader.Id(o, "sts."),
                Name = CatalogReader.Label(o, "name"),
                Status = o.GetEnum<SectorStatus>("status"),
                Floor = CatalogReader.Number(o, "floor", 0, 0.99),
                Margin = CatalogReader.Number(o, "margin", 0, 0.2, 0),
                ControlPerHour = CatalogReader.Number(o, "controlPerHour", 0, 100, 0),
                BreachLoss = CatalogReader.Number(o, "breachLoss", 0, 50, 0),
                BreachCap = CatalogReader.Number(o, "breachCap", 0, 100, 0),
                Precedence = CatalogReader.Integer(o, "precedence", 0, 3, 0),
                RoutLoss = CatalogReader.Number(o, "routLoss", 0, 0.9, 0),
                AbandonPerHour = CatalogReader.Number(o, "abandonPerHour", 0, 100, 0),
                Pressure = CatalogReader.Number(o, "pressure", 0, 3, 0),
                Flank = CatalogReader.Number(o, "flank", 1, 5, 1),
                InfestStart = CatalogReader.Number(o, "infestStart", 0, 10000, 0),
                InfestPerHour = CatalogReader.Number(o, "infestPerHour", 0, 1000, 0),
                InfestCap = CatalogReader.Number(o, "infestCap", 0, 100000, 0),
                Hold = CatalogReader.Number(o, "hold", 0, 1, 1),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static CargoDefinition ParseCargo(CatalogReader r, JsonObject o)
        {
            bool hasItem = o.Has("item");
            if (hasItem == o.Has("category"))
            {
                throw new JsonException(o.Path + ": un embalaje se aplica a un artículo (item) o a una categoría (category), no a ambos.");
            }

            var def = new CargoDefinition
            {
                Id = CatalogReader.Id(o, "crg."),
                Name = CatalogReader.Label(o, "name"),
                HasItem = hasItem,
                Item = hasItem ? r.Item(o, "item") : default(ItemId),
                Category = hasItem ? default(ItemCategory) : o.GetEnum<ItemCategory>("category"),
                PerPosition = CatalogReader.Number(o, "perPosition", 0.001, 1000000),
                MinutesPerUnit = CatalogReader.Number(o, "minutesPerUnit", 0, 1000),
                TareKgPerUnit = CatalogReader.Number(o, "tareKgPerUnit", 0, 100000, 0),
                Step = CatalogReader.Number(o, "step", 0.001, 1000000),
                Liquid = o.GetBool("liquid", false),
                Unit = CatalogReader.Label(o, "unit"),
                UnitOne = CatalogReader.Label(o, "unitOne"),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
            if (def.Liquid && !def.HasItem)
            {
                throw new JsonException(o.Path + ".liquid: la carga líquida se define por artículo.");
            }

            if (def.Discrete && (Math.Abs(def.PerPosition - Math.Round(def.PerPosition)) > 1e-9 || Math.Abs(def.Step - Math.Round(def.Step)) > 1e-9))
            {
                throw new JsonException(o.Path + ": una carga por unidades enteras exige posiciones y paso enteros.");
            }

            return def;
        }

        /// <summary>
        /// Embalajes de carga: como mucho una regla por artículo y una por categoría; la carga líquida
        /// solo para artículos de parque de combustibles o líquidos; las categorías con regla tienen artículos.
        /// </summary>
        private static void ValidateCargo(CatalogReader r, ItemCatalog items, List<CargoDefinition> cargo)
        {
            var itemRules = new HashSet<int>();
            var categories = new HashSet<ItemCategory>();
            foreach (CargoDefinition c in cargo)
            {
                string where = "cargo.json [" + c.Id + "]: ";
                if (c.HasItem)
                {
                    if (!itemRules.Add(c.Item.Index)) r.Error(where + "el artículo '" + items.KeyOf(c.Item) + "' ya tiene embalaje.");
                    StorageClass storage = items[c.Item].StorageClass;
                    if (c.Liquid && storage != StorageClass.Fuel && storage != StorageClass.Liquid)
                    {
                        r.Error(where + "la carga líquida exige un artículo de parque de combustibles o líquido.");
                    }

                    continue;
                }

                if (!categories.Add(c.Category)) r.Error(where + "la categoría " + c.Category + " ya tiene embalaje.");
                bool any = false;
                for (int i = 0; i < items.Count && !any; i++) any = items[i].Category == c.Category;
                if (!any) r.Error(where + "la categoría " + c.Category + " no tiene artículos.");
            }
        }

        private static RouteNodeDefinition ParseRouteNode(JsonObject o, List<SectorDefinition> sectors)
        {
            var def = new RouteNodeDefinition
            {
                Id = CatalogReader.Id(o, "node."),
                Name = CatalogReader.Label(o, "name"),
                Callsign = CatalogReader.Label(o, "callsign"),
                Kind = o.GetEnum<RouteNodeKind>("kind"),
                X = CatalogReader.Number(o, "x", -1000, 1000),
                Y = CatalogReader.Number(o, "y", -1000, 1000),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
            if (o.Has("sector"))
            {
                string sectorId = o.GetString("sector");
                def.Sector = sectors.Find(s => s.Id == sectorId);
                if (def.Sector == null) throw new JsonException(o.Path + ".sector: sector desconocido '" + sectorId + "'.");
            }

            if ((def.Kind == RouteNodeKind.Outpost) != (def.Sector != null))
            {
                throw new JsonException(o.Path + ": un puesto avanzado sirve a un sector, y solo un puesto avanzado declara sector.");
            }

            return def;
        }

        private static DepotDefinition ParseDepot(CatalogReader r, JsonObject o, List<RouteNodeDefinition> nodes)
        {
            string nodeId = o.GetString("node");
            RouteNodeDefinition node = nodes.Find(n => n.Id == nodeId);
            if (node == null) throw new JsonException(o.Path + ".node: nodo desconocido '" + nodeId + "'.");
            if (node.Kind != RouteNodeKind.Depot) throw new JsonException(o.Path + ".node: un depósito avanzado se levanta en un nodo de tipo depósito ('" + nodeId + "' es " + node.Kind + ").");
            return new DepotDefinition
            {
                Id = CatalogReader.Id(o, "dep."),
                Name = CatalogReader.Label(o, "name"),
                Node = node,
                PalletFactor = CatalogReader.Number(o, "palletFactor", 0, 100),
                SupplyFactor = CatalogReader.Number(o, "supplyFactor", 0, 100),
                FuelFactor = CatalogReader.Number(o, "fuelFactor", 0, 100),
                PartsFactor = CatalogReader.Number(o, "partsFactor", 0, 100),
                Garrison = CatalogReader.Integer(o, "garrison", 1, 24),
                PumpRate = CatalogReader.Number(o, "pumpRate", 1, 1000),
                Cost = r.Bundle(o, "cost"),
                BuildHours = CatalogReader.Number(o, "buildHours", 0.5, 1000),
                Unlock = o.GetString("unlock", string.Empty),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        /// <summary>
        /// Depósitos avanzados: uno por nodo, autorización existente, guardan gasóleo y algo de
        /// carga de convoy (palés o cajas) y la obra cuesta material.
        /// </summary>
        private static void ValidateDepots(CatalogReader r, List<UnlockDefinition> unlocks, List<DepotDefinition> depots)
        {
            var unlockIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (UnlockDefinition u in unlocks) unlockIds.Add(u.Id);
            var nodes = new HashSet<string>(StringComparer.Ordinal);
            foreach (DepotDefinition d in depots)
            {
                string where = "depots.json [" + d.Id + "]: ";
                if (!nodes.Add(d.Node.Id)) r.Error(where + "el nodo '" + d.Node.Id + "' ya tiene depósito avanzado.");
                if (d.Unlock.Length > 0 && !unlockIds.Contains(d.Unlock)) r.Error(where + "autorización desconocida '" + d.Unlock + "'.");
                if (d.Cost.IsEmpty) r.Error(where + "la obra exige material.");
                if (d.FuelFactor <= 0) r.Error(where + "sin capacidad de gasóleo la guarnición no puede repostar.");
                if (d.PalletFactor <= 0 && d.SupplyFactor <= 0) r.Error(where + "sin capacidad de palés ni de cajas no hay transbordo de suministros.");
            }
        }

        private static RouteDefinition ParseRoute(JsonObject o, List<RouteNodeDefinition> nodes)
        {
            string fromId = o.GetString("from");
            string toId = o.GetString("to");
            RouteNodeDefinition from = nodes.Find(n => n.Id == fromId);
            RouteNodeDefinition to = nodes.Find(n => n.Id == toId);
            if (from == null) throw new JsonException(o.Path + ".from: nodo desconocido '" + fromId + "'.");
            if (to == null) throw new JsonException(o.Path + ".to: nodo desconocido '" + toId + "'.");
            if (from == to) throw new JsonException(o.Path + ": la ruta une un nodo consigo mismo.");
            return new RouteDefinition
            {
                Id = CatalogReader.Id(o, "rt."),
                Name = CatalogReader.Label(o, "name"),
                From = from,
                To = to,
                DistanceKm = CatalogReader.Number(o, "distanceKm", 0.5, 2000),
                Road = o.GetEnum<RoadClass>("road"),
                BaseRisk = CatalogReader.Number(o, "risk", 0, 0.5),
                Secondary = o.GetBool("secondary", false),
                RadioShadow = CatalogReader.Number(o, "radioShadow", 0, 0.8, 0),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static RoadWorkDefinition ParseRoadWork(CatalogReader r, JsonObject o, List<RouteDefinition> routes)
        {
            string routeId = o.GetString("route");
            RouteDefinition route = routes.Find(x => x.Id == routeId);
            if (route == null) throw new JsonException(o.Path + ".route: ruta desconocida '" + routeId + "'.");
            RoadWorkKind kind = o.GetEnum<RoadWorkKind>("kind");
            return new RoadWorkDefinition
            {
                Id = CatalogReader.Id(o, "rw."),
                Name = CatalogReader.Label(o, "name"),
                Kind = kind,
                Route = route,
                RequiresId = o.GetString("requires", string.Empty),
                Cost = r.Bundle(o, "cost"),
                ReconHours = CatalogReader.Number(o, "reconHours", 0, 100, 0),
                BuildHours = CatalogReader.Number(o, "buildHours", 0.5, 500),
                RiskFactor = kind == RoadWorkKind.Fortify ? CatalogReader.Number(o, "riskFactor", 0.3, 0.95) : 1,
                Unlock = o.GetString("unlock", string.Empty),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static InfectedDefinition ParseInfected(JsonObject o)
        {
            return new InfectedDefinition
            {
                Id = CatalogReader.Id(o, "inf."),
                Name = CatalogReader.Label(o, "name"),
                Noun = CatalogReader.Label(o, "noun"),
                Kind = o.GetEnum<InfectedKind>("kind"),
                Size = CatalogReader.Number(o, "size", 0.1, 5),
                Detection = CatalogReader.Number(o, "detection", 0.1, 3),
                Evasion = CatalogReader.Number(o, "evasion", 0.1, 1),
                Armor = CatalogReader.Number(o, "armor", 0, 0.95),
                Wear = CatalogReader.Number(o, "wear", 0.1, 5),
                Lethality = CatalogReader.Number(o, "lethality", 0.1, 5),
                Compact = o.GetBool("compact", false),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static ThreatStageDefinition ParseThreatStage(CatalogReader r, JsonObject o, List<InfectedDefinition> infected)
        {
            JsonArray array = o.GetArray("mix");
            var mix = new List<ThreatMixEntry>(array.Count);
            double total = 0;
            for (int i = 0; i < array.Count; i++)
            {
                JsonObject m = array[i].AsObject();
                string id = m.GetString("infected");
                InfectedDefinition def = infected.Find(x => x.Id == id);
                if (def == null && r.Omitted(id)) return null;
                if (def == null) throw new JsonException(m.Path + ".infected: clase de infectado desconocida '" + id + "'.");
                double weight = CatalogReader.Number(m, "weight", 0.001, 100000);
                mix.Add(new ThreatMixEntry { Infected = def, Weight = weight });
                total += weight;
            }

            int hordeEvery = CatalogReader.Integer(o, "hordeEvery", 0, 30, 0);
            return new ThreatStageDefinition
            {
                Id = CatalogReader.Id(o, "thr."),
                Name = CatalogReader.Label(o, "name"),
                FromDay = CatalogReader.Integer(o, "fromDay", 0, 3650),
                Contacts = CatalogReader.Number(o, "contacts", 0.1, 10),
                Mix = mix,
                MixTotal = total,
                PeakEvery = CatalogReader.Number(o, "peakEvery", 0, 60, 0),
                PeakFactor = CatalogReader.Number(o, "peakFactor", 0, 10, 1),
                PeakHours = CatalogReader.Number(o, "peakHours", 0.5, 48, 6),
                HordeEvery = hordeEvery,
                HordeSize = hordeEvery > 0 ? CatalogReader.Number(o, "hordeSize", 1, 5000) : 0,
                HordeWaves = hordeEvery > 0 ? CatalogReader.Integer(o, "hordeWaves", 1, 12) : 0,
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static RankDefinition ParseRank(JsonObject o)
        {
            return new RankDefinition
            {
                Id = CatalogReader.Id(o, "rnk."),
                Name = CatalogReader.Label(o, "name"),
                Short = CatalogReader.Label(o, "short"),
                Grade = CatalogReader.Integer(o, "grade", 1, 30),
                Experience = CatalogReader.Number(o, "experience", 0, 1000),
                Command = o.GetBool("command", false),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
            };
        }

        private static NamePoolDefinition ParseNamePool(JsonObject o)
        {
            JsonArray array = o.GetArray("names");
            var list = new List<string>(array.Count);
            for (int i = 0; i < array.Count; i++)
            {
                string name = array[i].AsString();
                if (string.IsNullOrWhiteSpace(name)) throw new JsonException(o.Path + ".names[" + i + "]: nombre vacío.");
                list.Add(name.Trim());
            }

            return new NamePoolDefinition
            {
                Id = CatalogReader.Id(o, "nms."),
                Kind = o.GetEnum<NamePoolKind>("kind"),
                Names = list,
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
            };
        }

        private static SquadDefinition ParseSquad(CatalogReader r, JsonObject o, List<CaliberDefinition> calibers, List<RankDefinition> ranks)
        {
            string caliberId = o.GetString("caliber");
            CaliberDefinition caliber = calibers.Find(c => c.Id == caliberId);
            if (caliber == null && r.Omitted(caliberId)) return null;
            if (caliber == null) throw new JsonException(o.Path + ".caliber: calibre desconocido '" + caliberId + "'.");
            JsonObject ammo = o.Has("ammo") ? o.GetObject("ammo") : new JsonObject();
            string sideId = ammo.GetString("sidearm", string.Empty);
            CaliberDefinition sidearm = sideId.Length > 0 ? calibers.Find(c => c.Id == sideId) : null;
            // Arma personal de un calibre descartado por otro error: la escuadra se carga sin ella.
            bool sideLost = sideId.Length > 0 && sidearm == null && r.Omitted(sideId);
            if (sideId.Length > 0 && sidearm == null && !sideLost) throw new JsonException(ammo.Path + ".sidearm: calibre desconocido '" + sideId + "'.");
            JsonArray crewArray = o.GetArray("crew", true);
            var crew = new List<CrewSlotDefinition>(crewArray.Count);
            var slots = new List<CrewSlotDefinition>();
            int men = 0;
            for (int i = 0; i < crewArray.Count; i++)
            {
                JsonObject c = crewArray[i].AsObject();
                string rankId = c.GetString("rank");
                RankDefinition rank = ranks.Find(x => x.Id == rankId);
                if (rank == null && r.Omitted(rankId)) return null;
                if (rank == null) throw new JsonException(c.Path + ".rank: empleo desconocido '" + rankId + "'.");
                var slot = new CrewSlotDefinition
                {
                    Role = c.GetEnum<CrewRole>("role"),
                    Name = CatalogReader.Label(c, "name"),
                    Count = CatalogReader.Integer(c, "count", 1, 12, 1),
                    Rank = rank,
                    Index = i,
                };
                men += slot.Count;
                crew.Add(slot);
                for (int k = 0; k < slot.Count; k++) slots.Add(slot);
            }

            return new SquadDefinition
            {
                Id = CatalogReader.Id(o, "sqd."),
                Name = CatalogReader.Label(o, "name"),
                Short = CatalogReader.Label(o, "short"),
                Kind = o.GetEnum<SquadKind>("kind"),
                Weapon = CatalogReader.Label(o, "weapon"),
                Caliber = caliber,
                Crew = crew,
                Slots = slots,
                Men = men,
                Firepower = CatalogReader.Number(o, "firepower", 0.02, 0.95),
                MassFire = CatalogReader.Number(o, "massFire", 0, 0.95),
                ArmorFire = CatalogReader.Number(o, "armorFire", 0, 0.95, 0),
                Indirect = o.GetBool("indirect", false),
                AmmoLoad = CatalogReader.Integer(ammo, "load", 1, 100000, 1),
                Burst = CatalogReader.Integer(ammo, "burst", 1, 1000, 1),
                WatchRounds = CatalogReader.Number(ammo, "watch", 0, 10000, 0),
                DryFire = sideLost ? 0 : CatalogReader.Number(ammo, "dryFire", 0, 1, 0),
                HeavyOnly = ammo.GetBool("heavyOnly", false),
                Sidearm = sidearm,
                SideLoad = sidearm != null ? CatalogReader.Integer(ammo, "sideLoad", 1, 100000) : 0,
                SideBurst = sidearm != null ? CatalogReader.Integer(ammo, "sideBurst", 1, 1000) : 0,
                CrewPenalty = CatalogReader.Number(o, "crewPenalty", 0.1, 1, 1),
                FormCost = r.Bundle(o, "formCost", true),
                FormHours = CatalogReader.Number(o, "formHours", 0.5, 500),
                Unlock = o.GetString("unlock", string.Empty),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static PerimeterDefinition ParsePerimeter(CatalogReader r, JsonObject o, List<SectorDefinition> sectors, List<SquadDefinition> squads)
        {
            Func<string, SectorDefinition> sector = key =>
            {
                string id = o.GetString(key);
                SectorDefinition s = sectors.Find(x => x.Id == id);
                if (s == null) throw new JsonException(o.Path + "." + key + ": sector desconocido '" + id + "'.");
                return s;
            };

            JsonArray approachArray = o.GetArray("approaches", true);
            var approaches = new List<ApproachDefinition>(approachArray.Count);
            for (int i = 0; i < approachArray.Count; i++)
            {
                JsonObject a = approachArray[i].AsObject();
                approaches.Add(new ApproachDefinition
                {
                    Id = CatalogReader.Id(a, "app."),
                    Name = CatalogReader.Label(a, "name"),
                    Kind = a.GetEnum<ApproachKind>("kind"),
                    WidthM = CatalogReader.Number(a, "widthM", 1, 5000),
                    Cover = CatalogReader.Number(a, "cover", 0, 0.95),
                    Exposure = CatalogReader.Number(a, "exposure", 0.01, 1),
                    Flank = CatalogReader.Integer(a, "flank", -1, 1, 0),
                    Index = i,
                });
            }

            JsonArray positionArray = o.GetArray("positions", true);
            var positions = new List<FieldPositionDefinition>(positionArray.Count);
            for (int i = 0; i < positionArray.Count; i++)
            {
                JsonObject p = positionArray[i].AsObject();
                string approachId = p.GetString("approach");
                ApproachDefinition approach = approaches.Find(a => a.Id == approachId);
                if (approach == null) throw new JsonException(p.Path + ".approach: acceso desconocido '" + approachId + "' en este sector.");
                bool built = p.GetBool("built", true);
                positions.Add(new FieldPositionDefinition
                {
                    Id = CatalogReader.Id(p, "pos."),
                    Name = CatalogReader.Label(p, "name"),
                    Kind = p.GetEnum<FieldPositionKind>("kind"),
                    Approach = approach,
                    Integrity = CatalogReader.Number(p, "integrity", 50, 100000),
                    Rating = CatalogReader.Number(p, "rating", 0.05, 0.95),
                    Built = built,
                    Cost = r.Bundle(p, "cost", true),
                    BuildHours = CatalogReader.Number(p, "buildHours", 0, 500, 0),
                    Unlock = p.GetString("unlock", string.Empty),
                    Description = p.GetString("description", string.Empty),
                    Index = i,
                });
            }

            JsonArray garrisonArray = o.GetArray("garrison", true);
            var garrison = new List<GarrisonPostDefinition>(garrisonArray.Count);
            for (int i = 0; i < garrisonArray.Count; i++)
            {
                JsonObject g = garrisonArray[i].AsObject();
                string squadId = g.GetString("squad");
                SquadDefinition squad = squads.Find(s => s.Id == squadId);
                if (squad == null && r.Omitted(squadId)) continue;
                if (squad == null) throw new JsonException(g.Path + ".squad: escuadra desconocida '" + squadId + "'.");
                ApproachDefinition post = null;
                if (g.Has("approach"))
                {
                    string approachId = g.GetString("approach");
                    post = approaches.Find(a => a.Id == approachId);
                    if (post == null) throw new JsonException(g.Path + ".approach: acceso desconocido '" + approachId + "' en este sector.");
                }

                garrison.Add(new GarrisonPostDefinition { Squad = squad, Approach = post, Index = garrison.Count });
            }

            return new PerimeterDefinition
            {
                Id = CatalogReader.Id(o, "per."),
                Garrison = garrison,
                Sector = sector("sector"),
                Role = o.GetEnum<SectorRole>("role"),
                RoleText = CatalogReader.Label(o, "roleText"),
                FrontageM = CatalogReader.Number(o, "frontageM", 50, 20000),
                Left = sector("left"),
                Right = sector("right"),
                GarrisonSlots = CatalogReader.Integer(o, "garrisonSlots", 1, 20),
                Engineers = CatalogReader.Integer(o, "engineers", 0, 6),
                Approaches = approaches,
                Positions = positions,
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static RadioSiteDefinition ParseRadioSite(CatalogReader r, JsonObject o, List<RouteNodeDefinition> nodes)
        {
            RadioSiteKind kind = o.GetEnum<RadioSiteKind>("kind");
            RouteNodeDefinition node = null;
            if (o.Has("node"))
            {
                string nodeId = o.GetString("node");
                node = nodes.Find(n => n.Id == nodeId);
                if (node == null) throw new JsonException(o.Path + ".node: nodo desconocido '" + nodeId + "'.");
            }

            bool relay = kind == RadioSiteKind.Relay;
            return new RadioSiteDefinition
            {
                Id = CatalogReader.Id(o, "rad."),
                Name = CatalogReader.Label(o, "name"),
                Kind = kind,
                Node = node,
                X = node != null ? node.X : CatalogReader.Number(o, "x", -1000, 1000),
                Y = node != null ? node.Y : CatalogReader.Number(o, "y", -1000, 1000),
                RangeKm = CatalogReader.Number(o, "rangeKm", 3, 120),
                Cost = r.Bundle(o, "cost", !relay),
                InstallHours = CatalogReader.Number(o, "installHours", 0, 200, 0),
                RepairHours = CatalogReader.Number(o, "repairHours", 0, 200, 0),
                Unlock = o.GetString("unlock", string.Empty),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static SalvageKindDefinition ParseSalvageKind(CatalogReader r, JsonObject o)
        {
            JsonArray contents = o.GetArray("contents", true);
            var lines = new List<SalvageLineDefinition>(contents.Count);
            for (int i = 0; i < contents.Count; i++)
            {
                JsonObject entry = contents[i].AsObject();
                lines.Add(new SalvageLineDefinition(r.Item(entry, "item"), CatalogReader.Number(entry, "min", 0, 100000), CatalogReader.Number(entry, "max", 0, 100000)));
            }

            return new SalvageKindDefinition
            {
                Id = CatalogReader.Id(o, "slv."),
                Name = CatalogReader.Label(o, "name"),
                Source = o.GetEnum<SalvageSource>("source"),
                Contents = lines,
                CargoFraction = CatalogReader.Number(o, "cargoFraction", 0, 1, 0),
                TrapChance = CatalogReader.Number(o, "trapChance", 0, 0.6, 0),
                LifetimeHours = CatalogReader.Number(o, "lifetimeHours", 6, 336),
                LootPerHour = CatalogReader.Number(o, "lootPerHour", 0, 0.2),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static ItemDefinition ParseItem(JsonObject o)
        {
            string id = CatalogReader.Id(o, FirstSegment(o.GetString("id")));
            double capacity = CatalogReader.Number(o, "capacity", SafeNumber.Epsilon, SafeNumber.MaxAmount);
            return new ItemDefinition(
                id,
                CatalogReader.Label(o, "name"),
                CatalogReader.Label(o, "abbr"),
                o.GetString("unit", string.Empty),
                o.GetEnum<ItemCategory>("category"),
                o.GetEnum<StorageClass>("storage"),
                CatalogReader.Number(o, "massKg", 0, 1e6),
                capacity,
                CatalogReader.Number(o, "initial", 0, capacity, 0),
                o.GetBool("persistsOnRegroup", false),
                o.GetBool("topBar", false),
                CatalogReader.Integer(o, "order", -100000, 100000),
                o.GetString("description", string.Empty),
                CatalogReader.Number(o, "positions", 0.01, 100, 1));
        }

        private static string FirstSegment(string id)
        {
            int dot = id.IndexOf('.');
            if (dot <= 0) throw new JsonException("id '" + id + "': se requiere prefijo de familia (res., cmp., ammo., box., plt.).");
            string prefix = id.Substring(0, dot + 1);
            if (prefix != "res." && prefix != "cmp." && prefix != "ammo." && prefix != "box." && prefix != "plt." && prefix != "prov.")
            {
                throw new JsonException("id '" + id + "': prefijo de familia desconocido '" + prefix + "'.");
            }

            return prefix;
        }

        private static CaliberDefinition ParseCaliber(CatalogReader r, JsonObject o)
        {
            bool spent = o.Has("spentItem");
            return new CaliberDefinition
            {
                SpentItem = spent ? r.Item(o, "spentItem") : default(ItemId),
                HasSpent = spent,
                Remesa = spent ? CatalogReader.Number(o, "remesa", 0, 1e6, 0) : 0,
                Id = CatalogReader.Id(o, "cal."),
                Name = CatalogReader.Label(o, "name"),
                ShortName = CatalogReader.Label(o, "short"),
                WeaponClass = o.GetEnum<WeaponClass>("weaponClass"),
                RoundItem = r.Item(o, "roundItem"),
                BoxItem = r.Item(o, "boxItem"),
                RoundsPerBox = CatalogReader.Integer(o, "roundsPerBox", 1, 100000),
                DamagePerRound = CatalogReader.Number(o, "damage", 0.001, 10000),
                Penetration = CatalogReader.Number(o, "penetration", 0, 1),
                AreaFactor = CatalogReader.Number(o, "area", 1, 100, 1),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static VehicleDefinition ParseVehicle(CatalogReader r, JsonObject o)
        {
            var def = new VehicleDefinition
            {
                Id = CatalogReader.Id(o, "veh."),
                Name = CatalogReader.Label(o, "name"),
                Code = CatalogReader.Label(o, "code"),
                Role = o.GetEnum<VehicleRole>("role"),
                PayloadKg = CatalogReader.Number(o, "payloadKg", 0, 100000),
                CargoSlots = CatalogReader.Integer(o, "slots", 0, 100),
                SpeedKmh = CatalogReader.Number(o, "speedKmh", 1, 1000),
                FuelPer100Km = CatalogReader.Number(o, "fuelPer100Km", 0, 10000),
                TankLiters = CatalogReader.Number(o, "tankLiters", 1, 100000),
                Armor = CatalogReader.Number(o, "armor", 0, 0.9),
                Crew = CatalogReader.Integer(o, "crew", 1, 20),
                WearPer100Km = CatalogReader.Number(o, "wearPer100Km", 0, 1),
                Cargo = o.GetEnum("cargo", CargoRestriction.General),
                Airborne = o.GetBool("airborne", false),
                Cost = r.Bundle(o, "cost"),
                BuildHours = CatalogReader.Number(o, "buildHours", 0, 1000),
                AvailableAtStart = o.GetBool("availableAtStart", false),
                Issue = CatalogReader.Integer(o, "issue", 0, 10, 0),
                Unlock = o.GetString("unlock", string.Empty),
                ServiceKm = CatalogReader.Number(o, "serviceKm", 0, 100000, 0),
                ServiceCost = r.Bundle(o, "serviceCost", true),
                ServiceHours = CatalogReader.Number(o, "serviceHours", 0, 200, 2),
                RepairHours = CatalogReader.Number(o, "repairHours", 0.5, 1000),
                RepairCost = r.Bundle(o, "repairCost"),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
            if (o.Has("escort")) def.Escort = ParseEscort(r, o.GetObject("escort"));
            bool carrier = def.Cargo != CargoRestriction.None;
            if (carrier && (def.PayloadKg < 1 || def.CargoSlots < 1))
            {
                throw new JsonException(o.Path + ": un vehículo de carga exige carga útil (payloadKg ≥ 1) y posiciones (slots ≥ 1).");
            }

            if (!carrier && (def.PayloadKg > 0 || def.CargoSlots > 0 || def.Escort == null))
            {
                throw new JsonException(o.Path + ": un vehículo sin carga (cargo None) es de escolta: carga útil y posiciones 0 y armamento (escort).");
            }

            if ((def.Role == VehicleRole.Escort) != (def.Escort != null && !carrier))
            {
                throw new JsonException(o.Path + ".role: el rol Escort es el de los vehículos de escolta sin carga, y solo ellos.");
            }

            if (def.Escort != null && def.Airborne) throw new JsonException(o.Path + ".escort: las aeronaves no escoltan convoyes terrestres.");
            if (def.Code.Length != 3 || !IsUpperAscii(def.Code))
            {
                throw new JsonException(o.Path + ".code: el código de tipo son tres letras mayúsculas.");
            }

            if (def.AvailableAtStart == (def.Unlock.Length > 0))
            {
                throw new JsonException(o.Path + ": un tipo sin disponibilidad inicial exige autorización (unlock), y viceversa.");
            }

            if (def.Issue > 0 && !def.AvailableAtStart)
            {
                throw new JsonException(o.Path + ".issue: solo se reciben como dotación inicial tipos disponibles desde el inicio.");
            }

            if (def.NeedsService == def.ServiceCost.IsEmpty)
            {
                throw new JsonException(o.Path + ": un intervalo de revisión exige material de revisión, y viceversa.");
            }

            if (def.NeedsService && def.ServiceHours <= 0)
            {
                throw new JsonException(o.Path + ".serviceHours: un tipo con revisión periódica necesita horas de foso.");
            }

            if (def.RepairCost.IsEmpty)
            {
                throw new JsonException(o.Path + ".repairCost: la reparación de chasis exige material.");
            }

            return def;
        }

        /// <summary>Armamento de escolta (0.0.31): potencia de fuego y dotación en cajas de un calibre de suministro.</summary>
        private static EscortProfile ParseEscort(CatalogReader r, JsonObject o)
        {
            var escort = new EscortProfile
            {
                Firepower = CatalogReader.Number(o, "firepower", 0.1, 5),
                Ammo = r.Item(o, "ammo"),
                Loadout = CatalogReader.Integer(o, "loadout", 1, 200),
                BoxesPerContact = CatalogReader.Number(o, "boxesPerContact", 0.1, 50),
            };
            if (r.Items[escort.Ammo].Category != ItemCategory.Supply)
            {
                throw new JsonException(o.Path + ".ammo: la dotación de escolta son cajas de munición (artículo de suministro).");
            }

            if (escort.BoxesPerContact > escort.Loadout)
            {
                throw new JsonException(o.Path + ".boxesPerContact: un contacto no puede gastar más que la dotación completa.");
            }

            return escort;
        }

        /// <summary>
        /// Sostenimiento diario del sector. Los consumos nulos y los artículos repetidos se señalan
        /// sobre el documento: el lote de artículos los fusionaría o descartaría sin aviso.
        /// </summary>
        private static ItemBundle ParseUpkeep(CatalogReader r, JsonObject o)
        {
            JsonArray array = o.GetArray("upkeep", true);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            string id = o.GetString("id", string.Empty);
            for (int i = 0; i < array.Count; i++)
            {
                JsonObject entry = array[i].AsObject();
                string item = entry.GetString("item", string.Empty);
                if (!seen.Add(item)) r.Error("sectors.json [" + id + "]: artículo de sostenimiento repetido '" + item + "'.");
                if (entry.GetDouble("amount", 0) <= 0) r.Error("sectors.json [" + id + "]: consumo de sostenimiento nulo de '" + item + "'.");
            }

            return r.Bundle(o, "upkeep", true);
        }

        private static SectorDefinition ParseSector(CatalogReader r, JsonObject o)
        {
            return new SectorDefinition
            {
                Id = CatalogReader.Id(o, "sec."),
                Name = CatalogReader.Label(o, "name"),
                Callsign = CatalogReader.Label(o, "callsign"),
                Terrain = o.GetEnum<SectorTerrain>("terrain"),
                ThreatLevel = CatalogReader.Number(o, "threat", 0.1, 10),
                FortificationMax = CatalogReader.Number(o, "fortification", 1, 1e7),
                DistanceKm = CatalogReader.Number(o, "distanceKm", 0.1, 5000),
                StartsHeld = o.GetBool("startsHeld", true),
                HeldBonus = CatalogReader.Modifiers(o, "bonus"),
                HeldOutput = r.Bundle(o, "output", true),
                Upkeep = ParseUpkeep(r, o),
                Landing = o.GetEnum("landing", LandingZone.None),
                AirThreat = CatalogReader.Number(o, "airThreat", 0, 0.5, 0.05),
                DropAccuracy = CatalogReader.Number(o, "dropAccuracy", 0.3, 1, 0.85),
                BonusText = o.GetString("bonusText", string.Empty),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        private static UpgradeDefinition ParseUpgrade(CatalogReader r, JsonObject o)
        {
            JsonArray requires = o.GetArray("requires", true);
            var reqs = new List<UpgradeRequirement>(requires.Count);
            for (int i = 0; i < requires.Count; i++)
            {
                JsonObject req = requires[i].AsObject();
                reqs.Add(new UpgradeRequirement(req.GetString("upgrade"), CatalogReader.Integer(req, "level", 1, 10000)));
            }

            var def = new UpgradeDefinition
            {
                Id = CatalogReader.Id(o, "upg."),
                Name = CatalogReader.Label(o, "name"),
                Category = o.GetEnum<UpgradeCategory>("category"),
                MaxLevel = CatalogReader.Integer(o, "maxLevel", 1, 10000),
                BaseCost = r.Bundle(o, "cost"),
                CostGrowth = CatalogReader.Number(o, "costGrowth", 1, 10),
                EffectsPerLevel = CatalogReader.Modifiers(o, "effects"),
                Requires = reqs,
                RequiredUnlock = o.GetString("unlock", null),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
            if (def.BaseCost.IsEmpty) throw new JsonException(o.Path + ".cost: una mejora debe tener coste.");
            if (def.EffectsPerLevel.Count == 0) throw new JsonException(o.Path + ".effects: una mejora debe tener efectos.");
            return def;
        }

        private static FacilityDefinition ParseFacility(JsonObject o)
        {
            var def = new FacilityDefinition
            {
                Id = CatalogReader.Id(o, "fac."),
                Name = CatalogReader.Label(o, "name"),
                Abbreviation = CatalogReader.Label(o, "abbr"),
                LocationId = o.GetString("location"),
                StorageClass = o.GetEnum<StorageClass>("storage"),
                Measure = o.GetEnum<StorageMeasure>("measure"),
                BaseCapacity = CatalogReader.Number(o, "capacity", 0, SafeNumber.MaxAmount),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
            if (def.Measure != StorageMeasure.Unlimited && def.BaseCapacity <= 0)
            {
                throw new JsonException(o.Path + ".capacity: un depósito con límite necesita capacidad positiva.");
            }

            return def;
        }

        /// <summary>
        /// Árbol de almacenamiento: cada clase usada por artículos tiene exactamente un depósito
        /// en Base Central; un depósito por volumen solo admite artículos medidos en litros.
        /// </summary>
        private static void ValidateFacilities(CatalogReader r, ItemCatalog items, List<FacilityDefinition> facilities)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (FacilityDefinition f in facilities)
            {
                string key = f.LocationId + "/" + f.StorageClass;
                if (!seen.Add(key)) r.Error("storage.json [" + f.Id + "]: segunda instalación de clase " + f.StorageClass + " en " + f.LocationId + ".");
                for (int i = 0; i < items.Count; i++)
                {
                    ItemDefinition item = items[i];
                    if (item.StorageClass != f.StorageClass) continue;
                    if (f.Measure == StorageMeasure.Volume && !string.Equals(item.Unit, "L", StringComparison.OrdinalIgnoreCase))
                    {
                        r.Error("storage.json [" + f.Id + "]: depósito por volumen con artículo '" + item.Id + "' medido en '" + item.Unit + "'.");
                    }
                }
            }

            for (int i = 0; i < items.Count; i++)
            {
                string key = "loc.base/" + items[i].StorageClass;
                if (!seen.Contains(key))
                {
                    r.Error("storage.json: ningún depósito de Base Central admite la clase " + items[i].StorageClass + " ('" + items[i].Id + "').");
                    seen.Add(key);
                }
            }
        }

        private static LineDefinition ParseLine(CatalogReader r, JsonObject o)
        {
            var def = new LineDefinition
            {
                Id = CatalogReader.Id(o, "line."),
                Name = CatalogReader.Label(o, "name"),
                Abbreviation = CatalogReader.Label(o, "abbr"),
                Station = o.GetEnum<RecipeStation>("station"),
                BuildCost = r.Bundle(o, "buildCost"),
                MachineCost = r.Bundle(o, "machineCost"),
                MachineGrowth = CatalogReader.Number(o, "machineGrowth", 1, 10),
                MaxMachines = CatalogReader.Integer(o, "maxMachines", 1, 64),
                MaxInstances = CatalogReader.Integer(o, "maxInstances", 1, 16),
                StatPrefix = o.GetString("stats"),
                RetoolSeconds = CatalogReader.Number(o, "retoolSeconds", 0, 86400),
                WarmupSeconds = CatalogReader.Number(o, "warmupSeconds", 0, 86400, 0),
                CooldownSeconds = CatalogReader.Number(o, "cooldownSeconds", 0, 86400, 0),
                RejectRate = CatalogReader.Number(o, "rejectRate", 0, 0.5, 0),
                IncidentRate = CatalogReader.Number(o, "incidentRate", 0, 0.1, 0),
                SafetyHoldSeconds = CatalogReader.Number(o, "safetyHoldSeconds", 0, 86400, 0),
                PowerKw = CatalogReader.Number(o, "powerKw", 0, 10000, 0),
                WearPerCycle = CatalogReader.Number(o, "wearPerCycle", 0, 0.1, 0),
                BreakdownRate = CatalogReader.Number(o, "breakdownRate", 0, 1, 0),
                MaintenanceParts = CatalogReader.Integer(o, "maintenanceParts", 0, 50, 0),
                MaintenanceSeconds = CatalogReader.Number(o, "maintenanceSeconds", 0, 86400, 0),
                DefaultRecipe = o.GetString("defaultRecipe"),
                RequiredUnlock = o.GetString("unlock", null),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
            if (def.Station == RecipeStation.Manual) throw new JsonException(o.Path + ".station: una línea automática no opera recetas de puesto manual.");
            if (def.Station == RecipeStation.Dock) throw new JsonException(o.Path + ".station: el muelle de expedición lo operan los equipos de muelle, no una línea.");
            if (def.BuildCost.IsEmpty || def.MachineCost.IsEmpty) throw new JsonException(o.Path + ": una línea necesita coste de obra y de máquina.");
            if (def.WarmupSeconds > 0 && def.CooldownSeconds <= 0) throw new JsonException(o.Path + ".cooldownSeconds: una línea con precalentamiento necesita tiempo de enfriamiento.");
            if (def.IncidentRate > 0 && def.SafetyHoldSeconds <= 0) throw new JsonException(o.Path + ".safetyHoldSeconds: una línea con riesgo de accidente necesita parada de seguridad.");
            if (def.HasWear && (def.MaintenanceSeconds <= 0 || def.MaintenanceParts < 1))
            {
                throw new JsonException(o.Path + ": una línea con desgaste necesita tiempo de mantenimiento y repuestos.");
            }

            if (def.BreakdownRate > 0 && !def.HasWear) throw new JsonException(o.Path + ".breakdownRate: sin desgaste no hay averías.");
            if (!def.StatPrefix.StartsWith("ind.", StringComparison.Ordinal) || !StatKeys.IsKnown(def.StatPrefix + StatKeys.LineSpeedSuffix))
            {
                throw new JsonException(o.Path + ".stats: prefijo de estadísticas inválido '" + def.StatPrefix + "' (familia ind.).");
            }

            def.PowerStat = def.StatPrefix + StatKeys.LinePowerSuffix;
            def.WearStat = def.StatPrefix + StatKeys.LineWearSuffix;
            def.MachinesStat = def.StatPrefix + StatKeys.LineMachinesSuffix;
            return def;
        }

        /// <summary>
        /// Planta de un tipo de línea: curva de nivel y hitos con coste, minutos de reforma, efectos
        /// sobre las estadísticas propias del tipo y utillajes que autoriza.
        /// </summary>
        private static PlantDefinition ParsePlant(CatalogReader r, JsonObject o, List<LineDefinition> lines, List<RecipeDefinition> recipes)
        {
            string lineId = o.GetString("line");
            LineDefinition line = lines.Find(x => x.Id == lineId);
            if (line == null) throw new JsonException(o.Path + ".line: tipo de línea desconocido '" + lineId + "'.");
            var def = new PlantDefinition
            {
                Id = CatalogReader.Id(o, "plant."),
                Name = CatalogReader.Label(o, "name"),
                Line = line,
                BaseHours = CatalogReader.Number(o, "baseHours", 0.1, 1000),
                Growth = CatalogReader.Number(o, "growth", 1, 1.5),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
            JsonArray array = o.GetArray("milestones");
            var milestones = new List<PlantMilestone>(array.Count);
            int previous = 1;
            for (int i = 0; i < array.Count; i++)
            {
                JsonObject m = array[i].AsObject();
                var milestone = new PlantMilestone
                {
                    Level = CatalogReader.Integer(m, "level", 2, PlantDefinition.MaxLevel),
                    Name = CatalogReader.Label(m, "name"),
                    Minutes = CatalogReader.Number(m, "minutes", 0, 10000),
                    Cost = r.Bundle(m, "cost"),
                    Effects = CatalogReader.Modifiers(m, "effects"),
                    Description = m.GetString("description", string.Empty),
                };
                if (milestone.Level <= previous) throw new JsonException(m.Path + ".level: los hitos van en orden creciente de nivel.");
                previous = milestone.Level;
                if (milestone.Cost.IsEmpty) throw new JsonException(m.Path + ".cost: una reforma tiene coste.");
                for (int k = 0; k < milestone.Effects.Count; k++)
                {
                    string stat = milestone.Effects[k].Stat;
                    if (!stat.StartsWith(line.StatPrefix + ".", StringComparison.Ordinal) || !StatKeys.IsKnown(stat))
                    {
                        throw new JsonException(m.Path + ".effects: la reforma solo actúa sobre estadísticas de su línea (" + line.StatPrefix + ".*), no '" + stat + "'.");
                    }
                }

                JsonArray ids = m.GetArray("recipes", true);
                var unlocked = new List<RecipeDefinition>(ids.Count);
                for (int k = 0; k < ids.Count; k++)
                {
                    string id = ids[k].AsString();
                    RecipeDefinition recipe = recipes.Find(x => x.Id == id);
                    if (recipe == null) throw new JsonException(m.Path + ".recipes: receta desconocida '" + id + "'.");
                    if (recipe.Station != line.Station) throw new JsonException(m.Path + ".recipes: '" + id + "' es de otro puesto.");
                    if (recipe.RequiredPlant != null) throw new JsonException(m.Path + ".recipes: '" + id + "' ya la autoriza otra reforma.");
                    if (recipe.Id == line.DefaultRecipe) throw new JsonException(m.Path + ".recipes: la receta por defecto no depende de reforma.");
                    recipe.RequiredPlant = def;
                    recipe.RequiredPlantLevel = milestone.Level;
                    unlocked.Add(recipe);
                }

                milestone.Recipes = unlocked;
                if (milestone.Effects.Count == 0 && unlocked.Count == 0) throw new JsonException(m.Path + ": una reforma necesita efectos o utillajes.");
                milestones.Add(milestone);
            }

            if (milestones.Count == 0) throw new JsonException(o.Path + ".milestones: una planta necesita hitos.");
            def.Milestones = milestones;
            return def;
        }

        /// <summary>Una planta por tipo de línea, todas las líneas con planta.</summary>
        private static void ValidatePlants(CatalogReader r, List<LineDefinition> lines, List<PlantDefinition> plants)
        {
            foreach (PlantDefinition plant in plants)
            {
                if (plant.Line.Plant != null && plant.Line.Plant != plant) r.Error("plants.json [" + plant.Id + "]: la línea " + plant.Line.Id + " ya tiene planta.");
                else plant.Line.Plant = plant;
            }

            foreach (LineDefinition line in lines)
            {
                if (line.Plant == null) r.Error("plants.json: el tipo de línea " + line.Id + " no tiene planta.");
            }
        }

        private static MotorPoolDutyDefinition ParseDuty(JsonObject o, List<VehicleDefinition> vehicles)
        {
            string vehicleId = o.GetString("vehicle");
            VehicleDefinition vehicle = vehicles.Find(v => v.Id == vehicleId);
            if (vehicle == null) throw new JsonException(o.Path + ".vehicle: vehículo desconocido '" + vehicleId + "'.");
            if (vehicle.FuelPer100Km <= 0) throw new JsonException(o.Path + ".vehicle: el vehículo de un servicio de flota consume gasóleo.");
            var def = new MotorPoolDutyDefinition
            {
                Id = CatalogReader.Id(o, "duty."),
                Name = CatalogReader.Label(o, "name"),
                Vehicle = vehicle,
                DistanceKm = CatalogReader.Number(o, "distanceKm", 1, 2000),
                Service = o.GetEnum<DutyService>("service"),
                RequiredUnlock = o.GetString("unlock"),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
            if (def.Liters > vehicle.TankLiters + 1e-9)
            {
                throw new JsonException(o.Path + ".distanceKm: la salida gasta más que el depósito del vehículo (" + vehicle.TankLiters + " L).");
            }

            return def;
        }

        /// <summary>Un servicio por tipo y autorizaciones existentes.</summary>
        private static void ValidateDuties(CatalogReader r, List<UnlockDefinition> unlocks, List<MotorPoolDutyDefinition> duties)
        {
            var unlockIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (UnlockDefinition u in unlocks) unlockIds.Add(u.Id);
            var services = new HashSet<DutyService>();
            foreach (MotorPoolDutyDefinition d in duties)
            {
                string where = "motorpool.json [" + d.Id + "]: ";
                if (!unlockIds.Contains(d.RequiredUnlock)) r.Error(where + "autorización desconocida '" + d.RequiredUnlock + "'.");
                if (!services.Add(d.Service)) r.Error(where + "el servicio " + d.Service + " ya tiene salida asignada.");
            }
        }

        private static GeneratorDefinition ParseGenerator(CatalogReader r, JsonObject o)
        {
            var def = new GeneratorDefinition
            {
                Id = CatalogReader.Id(o, "gen."),
                Name = CatalogReader.Label(o, "name"),
                Abbreviation = CatalogReader.Label(o, "abbr"),
                CapacityKw = CatalogReader.Number(o, "capacityKw", 1, 100000),
                FuelPerKwh = CatalogReader.Number(o, "fuelPerKwh", 0, 10, 0),
                Fixed = o.GetBool("fixed", false),
                BuildCost = r.Bundle(o, "buildCost", true),
                MaxInstances = CatalogReader.Integer(o, "maxInstances", 0, 16, 0),
                RequiredUnlock = o.GetString("unlock", null),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
                RestrictedKw = CatalogReader.Number(o, "restrictedKw", 0, 100000, 0),
                RestrictedBy = o.GetString("restrictedBy", null),
                ServiceHours = CatalogReader.Number(o, "serviceHours", 0, 100000, 0),
                ServiceMinutes = CatalogReader.Number(o, "serviceMinutes", 0, 1440, 0),
                ServiceCost = r.Bundle(o, "serviceCost", true),
            };
            if (def.NeedsService == def.ServiceCost.IsEmpty || (def.ServiceMinutes > 0 && !def.NeedsService) || (def.Fixed && def.NeedsService))
            {
                throw new JsonException(o.Path + ": la revisión es de grupos construibles y exige intervalo y material; la parada solo con intervalo.");
            }
            if ((def.RestrictedKw > 0) != (def.RestrictedBy != null) || (def.HasRestriction && (!def.Fixed || def.RestrictedKw >= def.CapacityKw)))
            {
                throw new JsonException(o.Path + ": la restricción de capacidad es solo de fuentes fijas, inferior a su capacidad y ligada a una autorización.");
            }

            if (def.Fixed && (def.UsesFuel || !def.BuildCost.IsEmpty || def.MaxInstances > 0))
            {
                throw new JsonException(o.Path + ": una fuente fija no consume combustible ni se construye.");
            }

            if (!def.Fixed && (def.BuildCost.IsEmpty || def.MaxInstances < 1 || !def.UsesFuel))
            {
                throw new JsonException(o.Path + ": un grupo construible necesita coste de obra, plazas y consumo de combustible.");
            }

            return def;
        }

        /// <summary>Autorizaciones existentes y artículo de combustible en el catálogo si algún grupo lo consume.</summary>
        private static void ValidateGenerators(CatalogReader r, ItemCatalog items, List<UnlockDefinition> unlocks, List<GeneratorDefinition> generators)
        {
            var unlockIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (UnlockDefinition u in unlocks) unlockIds.Add(u.Id);
            ItemId fuel;
            bool hasFuel = items.TryGet(ItemKeys.Fuel, out fuel);
            foreach (GeneratorDefinition g in generators)
            {
                string where = "power.json [" + g.Id + "]: ";
                if (g.RequiredUnlock != null && !unlockIds.Contains(g.RequiredUnlock)) r.Error(where + "autorización desconocida '" + g.RequiredUnlock + "'.");
                if (g.RestrictedBy != null && !unlockIds.Contains(g.RestrictedBy)) r.Error(where + "restricción ligada a autorización desconocida '" + g.RestrictedBy + "'.");
                if (g.UsesFuel && !hasFuel) r.Error(where + "consume combustible y el catálogo no define '" + ItemKeys.Fuel + "'.");
            }
        }

        /// <summary>Cada línea tiene una receta por defecto de su puesto y autorizaciones existentes; no hay puestos sin línea.</summary>
        private static void ValidateLines(CatalogReader r, List<UnlockDefinition> unlocks, List<RecipeDefinition> recipes, List<LineDefinition> lines)
        {
            var unlockIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (UnlockDefinition u in unlocks) unlockIds.Add(u.Id);
            var stations = new HashSet<RecipeStation>();
            foreach (LineDefinition line in lines)
            {
                string where = "lines.json [" + line.Id + "]: ";
                if (line.RequiredUnlock != null && !unlockIds.Contains(line.RequiredUnlock)) r.Error(where + "autorización desconocida '" + line.RequiredUnlock + "'.");
                if (!stations.Add(line.Station)) r.Error(where + "el puesto " + line.Station + " ya tiene tipo de línea.");
                RecipeDefinition recipe = recipes.Find(x => x.Id == line.DefaultRecipe);
                if (recipe == null) r.Error(where + "receta por defecto desconocida '" + line.DefaultRecipe + "'.");
                else if (recipe.Station != line.Station) r.Error(where + "la receta por defecto '" + recipe.Id + "' es de otro puesto.");
                else if (recipe.RequiredUnlock != null) r.Error(where + "la receta por defecto no puede requerir autorización.");
            }

            foreach (RecipeDefinition recipe in recipes)
            {
                if (recipe.Station != RecipeStation.Manual && recipe.Station != RecipeStation.Dock && !stations.Contains(recipe.Station))
                {
                    r.Error("recipes.json [" + recipe.Id + "]: ningún tipo de línea opera el puesto " + recipe.Station + ".");
                }
            }
        }

        private static RecipeDefinition ParseRecipe(CatalogReader r, JsonObject o)
        {
            var def = new RecipeDefinition
            {
                Id = CatalogReader.Id(o, "rec."),
                Name = CatalogReader.Label(o, "name"),
                Group = CatalogReader.Label(o, "group"),
                Station = o.GetEnum<RecipeStation>("station"),
                Seconds = CatalogReader.Number(o, "seconds", 0.5, 86400),
                Inputs = r.Bundle(o, "inputs", true),
                Outputs = r.Bundle(o, "outputs"),
                SpeedStat = o.GetString("speedStat", null),
                YieldStat = o.GetString("yieldStat", null),
                RequiredUnlock = o.GetString("unlock", null),
                ShortLabel = o.Has("short") ? CatalogReader.Label(o, "short") : null,
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
            if (def.Outputs.IsEmpty) throw new JsonException(o.Path + ".outputs: una receta debe producir algo.");
            // El producto principal (topes, colas, rótulos) es la primera salida del lote, que se ordena por
            // artículo: la primera salida declarada debe seguir siéndolo y los subproductos ir detrás.
            JsonObject first = o.GetArray("outputs")[0].AsObject();
            if (def.Outputs[0].Item.Index != r.Item(first, "item").Index)
            {
                throw new JsonException(o.Path + ".outputs: el producto principal '" + first.GetString("item") + "' figura en items.json detrás de un subproducto; "
                    + "el subproducto pasaría a ser la salida principal. Retire el subproducto o reordene el catálogo de artículos.");
            }

            if (def.SpeedStat != null && !StatKeys.IsKnown(def.SpeedStat)) throw new JsonException(o.Path + ".speedStat: estadística desconocida '" + def.SpeedStat + "'.");
            if (def.YieldStat != null && !StatKeys.IsKnown(def.YieldStat)) throw new JsonException(o.Path + ".yieldStat: estadística desconocida '" + def.YieldStat + "'.");
            return def;
        }

        /// <summary>
        /// Ratios exactos: ninguna receta con entradas crea masa; una caja de calibre exige
        /// exactamente su dotación de cartuchos; sin artículos repetidos; autorizaciones existentes.
        /// </summary>
        private static void ValidateRecipes(CatalogReader r, ItemCatalog items, List<CaliberDefinition> calibers,
            List<UnlockDefinition> unlocks, List<RecipeDefinition> recipes)
        {
            var unlockIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (UnlockDefinition u in unlocks) unlockIds.Add(u.Id);
            foreach (RecipeDefinition rec in recipes)
            {
                string where = "recipes.json [" + rec.Id + "]: ";
                if (rec.RequiredUnlock != null && !unlockIds.Contains(rec.RequiredUnlock)) r.Error(where + "autorización desconocida '" + rec.RequiredUnlock + "'.");
                rec.UsesSalvage = false;
                for (int i = 0; i < rec.Inputs.Count; i++)
                {
                    if (items[rec.Inputs[i].Item].Category == ItemCategory.Salvage) rec.UsesSalvage = true;
                }

                for (int i = 0; i < rec.Outputs.Count; i++)
                {
                    if (items[rec.Outputs[i].Item].Category == ItemCategory.Salvage) r.Error(where + "el material recuperado solo llega del frente; ninguna receta lo produce.");
                }

                ValidateDockRecipe(r, items, rec, where);

                CheckDistinct(r, where + "entradas", rec.Inputs);
                CheckDistinct(r, where + "salidas", rec.Outputs);
                for (int i = 0; i < rec.Outputs.Count; i++)
                {
                    if (rec.Inputs.AmountOf(rec.Outputs[i].Item) > 0) r.Error(where + "el artículo '" + items.KeyOf(rec.Outputs[i].Item) + "' es entrada y salida a la vez.");
                }

                if (!rec.Inputs.IsEmpty)
                {
                    double inMass = rec.Inputs.TotalMassKg(items);
                    double outMass = rec.Outputs.TotalMassKg(items);
                    if (outMass > inMass * (1 + 1e-9) + 1e-12)
                    {
                        r.Error(where + "crea masa (" + outMass.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) + " kg de salida con "
                            + inMass.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) + " kg de entrada).");
                    }
                }

                foreach (CaliberDefinition c in calibers)
                {
                    double boxes = rec.Outputs.AmountOf(c.BoxItem);
                    if (boxes <= 0) continue;
                    double rounds = rec.Inputs.AmountOf(c.RoundItem);
                    if (Math.Abs(rounds - boxes * c.RoundsPerBox) > 1e-9)
                    {
                        r.Error(where + "una caja de " + c.ShortName + " lleva exactamente " + c.RoundsPerBox + " cartuchos; la receta usa " + rounds + " para " + boxes + " caja(s).");
                    }
                }
            }
        }

        /// <summary>
        /// Muelle de expedición: la carga paletizada solo sale del muelle, y un paletizado lleva
        /// una sola clase de caja sobre un palé vacío (un palé por receta, sin subproductos).
        /// </summary>
        private static void ValidateDockRecipe(CatalogReader r, ItemCatalog items, RecipeDefinition rec, string where)
        {
            bool cargo = false;
            for (int i = 0; i < rec.Outputs.Count; i++)
            {
                if (items[rec.Outputs[i].Item].Category == ItemCategory.Cargo) cargo = true;
            }

            if (cargo && rec.Station != RecipeStation.Dock) r.Error(where + "la carga paletizada solo sale del muelle de expedición.");
            if (rec.Station != RecipeStation.Dock) return;
            if (rec.Outputs.Count != 1) r.Error(where + "una receta de muelle entrega un único artículo.");
            if (items[rec.Outputs[0].Item].StorageClass != StorageClass.Dock) r.Error(where + "una receta de muelle entrega en el propio muelle.");
            if (!cargo) return;
            int boxes = 0, pallets = 0;
            for (int i = 0; i < rec.Inputs.Count; i++)
            {
                ItemDefinition input = items[rec.Inputs[i].Item];
                if (input.Category == ItemCategory.Supply) boxes++;
                else if (input.StorageClass == StorageClass.Dock && rec.Inputs[i].Amount == 1) pallets++;
                else r.Error(where + "un paletizado solo admite cajas cerradas y un palé vacío ('" + input.Id + "').");
            }

            if (boxes != 1 || pallets != 1 || rec.Outputs[0].Amount != 1) r.Error(where + "un paletizado monta una sola clase de caja sobre un palé vacío y entrega un palé.");
        }

        private static void CheckDistinct(CatalogReader r, string where, ItemBundle bundle)
        {
            for (int i = 0; i < bundle.Count; i++)
            {
                for (int j = i + 1; j < bundle.Count; j++)
                {
                    if (bundle[i].Item.Index == bundle[j].Item.Index) r.Error(where + ": artículo repetido.");
                }
            }
        }

        private static UnlockDefinition ParseUnlock(CatalogReader r, JsonObject o)
        {
            JsonArray array = o.GetArray("conditions", true);
            var conditions = new List<Condition>(array.Count);
            for (int i = 0; i < array.Count; i++)
            {
                conditions.Add(ParseCondition(r, array[i].AsObject()));
            }

            return new UnlockDefinition
            {
                Id = CatalogReader.Id(o, "unl."),
                Name = CatalogReader.Label(o, "name"),
                Kind = o.GetEnum("kind", UnlockKind.Feature),
                Conditions = conditions,
                Message = o.GetString("message", string.Empty),
                Order = CatalogReader.Integer(o, "order", -100000, 100000),
                Description = o.GetString("description", string.Empty),
            };
        }

        /// <summary>
        /// Condición con una sola clave de tipo: {"amount": art}, {"received": art}, {"counter": clave},
        /// {"day": n}, {"upgrade": id, "level": n}, {"unlock": id}; umbral en "atLeast" salvo day/level.
        /// </summary>
        public static Condition ParseCondition(CatalogReader r, JsonObject o)
        {
            var c = new Condition();
            if (o.Has("amount") || o.Has("received"))
            {
                string field = o.Has("amount") ? "amount" : "received";
                c.Kind = field == "amount" ? ConditionKind.Amount : ConditionKind.Received;
                r.Item(o, field);
                c.Key = o.GetString(field);
                c.AtLeast = CatalogReader.Number(o, "atLeast", 0, SafeNumber.MaxAmount);
            }
            else if (o.Has("counter"))
            {
                c.Kind = ConditionKind.Counter;
                c.Key = o.GetString("counter");
                if (c.Key.Length == 0 || c.Key.IndexOf(' ') >= 0) throw new JsonException(o.Path + ".counter: clave inválida.");
                c.AtLeast = CatalogReader.Number(o, "atLeast", 0, SafeNumber.MaxAmount);
            }
            else if (o.Has("day"))
            {
                c.Kind = ConditionKind.Day;
                c.Key = "day";
                c.AtLeast = CatalogReader.Integer(o, "day", 0, 100000);
            }
            else if (o.Has("upgrade"))
            {
                c.Kind = ConditionKind.UpgradeLevel;
                c.Key = o.GetString("upgrade");
                c.AtLeast = CatalogReader.Integer(o, "level", 1, 10000);
            }
            else if (o.Has("unlock"))
            {
                c.Kind = ConditionKind.Unlock;
                c.Key = o.GetString("unlock");
                c.AtLeast = 1;
            }
            else
            {
                throw new JsonException(o.Path + ": condición sin tipo reconocido (amount, received, counter, day, upgrade, unlock).");
            }

            return c;
        }

        /// <summary>Parque móvil (0.0.27): códigos de tipo únicos, autorizaciones existentes y dotación inicial.</summary>
        private static void ValidateFleet(CatalogReader r, List<UnlockDefinition> unlocks, List<VehicleDefinition> vehicles)
        {
            var unlockIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (UnlockDefinition u in unlocks) unlockIds.Add(u.Id);
            var codes = new HashSet<string>(StringComparer.Ordinal);
            int issue = 0;
            foreach (VehicleDefinition v in vehicles)
            {
                string where = "vehicles.json [" + v.Id + "]: ";
                if (!codes.Add(v.Code)) r.Error(where + "código de tipo duplicado '" + v.Code + "'.");
                if (v.Unlock.Length > 0 && !unlockIds.Contains(v.Unlock)) r.Error(where + "autorización desconocida '" + v.Unlock + "'.");
                issue += v.Issue;
            }

            if (vehicles.Count > 0 && issue == 0) r.Error("vehicles.json: el parque móvil no recibe dotación inicial.");
        }

        private static bool IsUpperAscii(string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] < 'A' || text[i] > 'Z') return false;
            }

            return true;
        }

        private static void ValidateUnlocks(CatalogReader r, List<UpgradeDefinition> upgrades, List<UnlockDefinition> unlocks)
        {
            var upgradeIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (UpgradeDefinition u in upgrades) upgradeIds.Add(u.Id);
            var unlockIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (UnlockDefinition u in unlocks) unlockIds.Add(u.Id);
            foreach (UnlockDefinition u in unlocks)
            {
                foreach (Condition c in u.Conditions)
                {
                    if (c.Kind == ConditionKind.UpgradeLevel && !upgradeIds.Contains(c.Key)) r.Error("unlocks.json [" + u.Id + "]: mejora desconocida '" + c.Key + "'.");
                    if (c.Kind == ConditionKind.Unlock && !unlockIds.Contains(c.Key)) r.Error("unlocks.json [" + u.Id + "]: autorización desconocida '" + c.Key + "'.");
                    if (c.Kind == ConditionKind.Unlock && c.Key == u.Id) r.Error("unlocks.json [" + u.Id + "]: condición sobre sí misma.");
                }
            }

            foreach (UpgradeDefinition u in upgrades)
            {
                if (u.RequiredUnlock != null && !unlockIds.Contains(u.RequiredUnlock))
                {
                    r.Error("upgrades.json [" + u.Id + "]: autorización desconocida '" + u.RequiredUnlock + "'.");
                }
            }
        }

        private static void CrossValidate(CatalogReader r, ItemCatalog items, List<CaliberDefinition> calibers,
            List<VehicleDefinition> vehicles, List<SectorDefinition> sectors, List<UpgradeDefinition> upgrades)
        {
            var boxes = new HashSet<int>();
            foreach (CaliberDefinition c in calibers)
            {
                ItemDefinition round = items[c.RoundItem];
                ItemDefinition box = items[c.BoxItem];
                if (round.Category != ItemCategory.Ammunition) r.Error("calibers.json [" + c.Id + "]: roundItem '" + round.Id + "' no es munición.");
                if (box.Category != ItemCategory.Supply) r.Error("calibers.json [" + c.Id + "]: boxItem '" + box.Id + "' no es caja de suministro.");
                if (c.HasSpent && items[c.SpentItem].Category != ItemCategory.Salvage) r.Error("calibers.json [" + c.Id + "]: spentItem '" + items[c.SpentItem].Id + "' no es material recuperado.");
                if (c.HasSpent && items[c.SpentItem].UnitMassKg > round.UnitMassKg + 1e-12) r.Error("calibers.json [" + c.Id + "]: la vaina servida pesa más que el cartucho.");
                if (!boxes.Add(c.BoxItem.Index)) r.Error("calibers.json [" + c.Id + "]: caja '" + box.Id + "' compartida con otro calibre.");
                double contents = c.RoundsPerBox * round.UnitMassKg;
                if (box.UnitMassKg + 1e-9 < contents)
                {
                    r.Error("calibers.json [" + c.Id + "]: la caja pesa " + box.UnitMassKg + " kg, menos que su contenido (" + contents.ToString("0.##") + " kg).");
                }
            }

            if (calibers.Count == 0) r.Error("calibers.json: se requiere al menos un calibre.");

            bool anyStart = false;
            foreach (VehicleDefinition v in vehicles)
            {
                anyStart |= v.AvailableAtStart;
                if (v.Role == VehicleRole.Tanker && v.Cargo != CargoRestriction.LiquidOnly) r.Error("vehicles.json [" + v.Id + "]: una cisterna debe declarar cargo LiquidOnly.");
                if (v.Role == VehicleRole.Air && !v.Airborne) r.Error("vehicles.json [" + v.Id + "]: un vehículo aéreo debe declarar airborne.");
                if (v.FuelPer100Km > 0 && v.TankLiters < v.FuelPer100Km * 0.5) r.Error("vehicles.json [" + v.Id + "]: autonomía inferior a 50 km.");
            }

            if (vehicles.Count > 0 && !anyStart) r.Error("vehicles.json: ningún vehículo disponible al inicio.");

            var callsigns = new HashSet<string>(StringComparer.Ordinal);
            bool anyHeld = false;
            foreach (SectorDefinition s in sectors)
            {
                anyHeld |= s.StartsHeld;
                if (!callsigns.Add(s.Callsign)) r.Error("sectors.json [" + s.Id + "]: indicativo duplicado '" + s.Callsign + "'.");
                for (int i = 0; i < s.Upkeep.Count; i++)
                {
                    ItemDefinition def = items[s.Upkeep[i].Item];
                    bool stockable = def.Category == ItemCategory.Supply || def.Category == ItemCategory.Parts || def.StorageClass == StorageClass.Fuel;
                    if (!stockable) r.Error("sectors.json [" + s.Id + "]: el sostenimiento solo admite cajas de suministro, combustible y repuestos ('" + def.Id + "').");
                }
            }

            if (sectors.Count > 0 && !anyHeld) r.Error("sectors.json: ningún sector en manos propias al inicio.");

            var byId = new Dictionary<string, UpgradeDefinition>(StringComparer.Ordinal);
            foreach (UpgradeDefinition u in upgrades) byId[u.Id] = u;
            foreach (UpgradeDefinition u in upgrades)
            {
                foreach (UpgradeRequirement req in u.Requires)
                {
                    UpgradeDefinition target;
                    if (!byId.TryGetValue(req.UpgradeId, out target)) r.Error("upgrades.json [" + u.Id + "]: requisito desconocido '" + req.UpgradeId + "'.");
                    else if (req.Level > target.MaxLevel) r.Error("upgrades.json [" + u.Id + "]: requiere nivel " + req.Level + " de '" + req.UpgradeId + "', máximo " + target.MaxLevel + ".");
                    else if (req.UpgradeId == u.Id) r.Error("upgrades.json [" + u.Id + "]: requisito sobre sí misma.");
                }
            }

            // Ciclos de requisitos: recorrido en profundidad con marcas.
            var state = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (UpgradeDefinition u in upgrades)
            {
                if (HasCycle(u.Id, byId, state)) r.Error("upgrades.json [" + u.Id + "]: ciclo de requisitos.");
            }
        }

        private static bool HasCycle(string id, Dictionary<string, UpgradeDefinition> byId, Dictionary<string, int> state)
        {
            int mark;
            if (state.TryGetValue(id, out mark)) return mark == 1;
            state[id] = 1;
            UpgradeDefinition def;
            if (byId.TryGetValue(id, out def))
            {
                foreach (UpgradeRequirement req in def.Requires)
                {
                    if (req.UpgradeId != id && HasCycle(req.UpgradeId, byId, state)) return true;
                }
            }

            state[id] = 2;
            return false;
        }
    }
}
