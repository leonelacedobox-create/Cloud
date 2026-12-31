using System;
using System.Collections.Generic;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Directorate;
using Retaguardia.Industry.Fuel;
using Retaguardia.Industry.Lines;
using Retaguardia.Industry.Manual;
using Retaguardia.Industry.Plants;
using Retaguardia.Industry.Power;
using Retaguardia.Industry.Recycling;
using Retaguardia.Industry.Planning;
using Retaguardia.Logistics.Dock;
using Retaguardia.Progression.Upgrades;

namespace Retaguardia.Headless
{
    /// <summary>Obra de línea prevista por el operador: tipo, utillaje y tope de su salida principal.</summary>
    internal sealed class PlannedLine
    {
        public PlannedLine(string type, string recipe, double target = double.PositiveInfinity, string alternate = null,
            double alternateTarget = double.PositiveInfinity)
        {
            Type = type;
            Recipe = recipe;
            Target = target;
            Alternate = alternate;
            AlternateTarget = alternateTarget;
        }

        public string Type { get; }

        public string Recipe { get; }

        public double Target { get; }

        /// <summary>Utillaje alternativo: el operador cambia a él cuando el principal se queda sin material y el alternativo tiene para varios ciclos.</summary>
        public string Alternate { get; }

        public double AlternateTarget { get; }

        /// <summary>
        /// Tope dinámico de cajas cerradas: sin tope mientras el polvorín está por debajo del umbral
        /// de riesgo; al alcanzarlo, la línea se topa en sus existencias (y no alterna a producir más).
        /// </summary>
        public bool DynamicCap { get; set; }

        /// <summary>Tope como fracción de la capacidad del artículo (0 = usar <see cref="Target"/>).</summary>
        public double TargetFraction { get; set; }

        /// <summary>
        /// Utillaje con vaina recuperada (0.0.18): con reciclaje, la línea trabaja con cola
        /// [recuperada, principal], ambas con el tope principal.
        /// </summary>
        public string Recovered { get; set; }

        /// <summary>Tercera orden de la cola (0.0.18: recalibrado de vaina pesada).</summary>
        public string Extra { get; set; }

        public double ExtraTarget { get; set; } = double.PositiveInfinity;

        /// <summary>
        /// Obra a demanda de combustible (0.0.22): se levanta solo cuando el racionamiento autorizado
        /// pide gasóleo (régimen distinto de LIBRE o parque por debajo de la mitad); hasta entonces
        /// no detiene el resto del plan ni las reformas.
        /// </summary>
        public bool OnFuelDemand { get; set; }
    }

    /// <summary>
    /// Jugador sin cabeza de la fase 2. Cada minuto de campaña: mantiene los puestos manuales de
    /// materia prima mientras ninguna línea los sustituya, construye las líneas de su plan en
    /// orden en cuanto hay autorización y material, fija sus topes, amplía la línea que produce
    /// el cuello de botella principal, compra obras de producción y de almacén con margen, y
    /// hasta tener empaquetadora pide cadenas de cajas al planificador. Solo emite órdenes que
    /// el jugador puede dar desde la interfaz.
    /// </summary>
    internal sealed class IndustryOperator
    {
        private readonly List<PlannedLine> _plan;
        private readonly List<Bottleneck> _bottlenecks = new List<Bottleneck>();
        private readonly int _maxMachines;
        private readonly HashSet<string> _paused = new HashSet<string>();
        private int _savingMinutes;
        private bool _capsActive;

        public IndustryOperator(IEnumerable<PlannedLine> plan, int maxMachines = 4)
        {
            _plan = new List<PlannedLine>(plan);
            _maxMachines = maxMachines;
        }

        public int Builds { get; private set; }

        public int Expansions { get; private set; }

        public int Upgrades { get; private set; }

        public int StorageWorks { get; private set; }

        /// <summary>Paradas ordenadas para ahorrar material para una obra.</summary>
        public int Rationed { get; private set; }

        /// <summary>Cambios de utillaje ordenados para alternar productos en una misma línea.</summary>
        public int Retools { get; private set; }

        /// <summary>Llenado del polvorín a partir del cual se amplía (0.75 en las fases sin explosivos).</summary>
        public double MagazineThreshold { get; set; } = 0.75;

        /// <summary>Llenado del polvorín al que se topan las cajas con tope dinámico (umbral de riesgo de la planta).</summary>
        public double BoxCapFill { get; set; } = LineDefinition.HazardFillThreshold - 0.05;

        /// <summary>Obras de producción que el operador compra (si están autorizadas).</summary>
        public string[] ProductionUpgrades { get; set; } = { "upg.press.tooling", "upg.foundry.refractory", "upg.refinery.catalyst", "upg.heavy.proof", "upg.explosives.safety" };

        /// <summary>
        /// Jefe de red: prioridades eléctricas, cuadro de deslastre, grupos según la carga instalada
        /// y gasóleo en reserva. Sin él la red queda como la deja la obra (control de 0.0.15).
        /// </summary>
        public bool ManagePower { get; set; } = true;

        /// <summary>
        /// Jefe de taller: repuestos fabricados a mano con antelación a los mantenimientos y
        /// reparaciones que se avecinan (0.0.16). Las líneas mantienen su política por defecto.
        /// </summary>
        public bool ManageMaintenance { get; set; } = true;

        /// <summary>
        /// Umbral de mantenimiento impuesto a todas las líneas con desgaste (0 = solo por orden del
        /// mando); negativo conserva la política por defecto de cada línea.
        /// </summary>
        public double MaintenancePolicy { get; set; } = -1;

        /// <summary>Órdenes de política de mantenimiento dadas.</summary>
        public int PolicyOrders { get; private set; }

        /// <summary>
        /// Colas de fabricación (0.0.17): las líneas del plan con utillaje alternativo reciben una
        /// cola de dos órdenes (existencias con su tope o continua) al construirse y el operador deja
        /// de cambiarles el utillaje y el tope; el tope dinámico de cajas se aplica parando la línea.
        /// </summary>
        public bool UseQueues { get; set; }

        /// <summary>
        /// Programa de recuperación de vainas (0.0.18): acepta remesas, levanta la línea de
        /// reciclaje del plan y monta colas con vaina recuperada. Sin él, el operador suspende
        /// las remesas en cuanto llega la autorización (escenarios anteriores intactos).
        /// </summary>
        public bool Recycle { get; set; }


        /// <summary>Órdenes de aceptar o suspender remesas dadas.</summary>
        public int RemesaOrders { get; private set; }

        /// <summary>
        /// Muelle de expedición (0.0.19): paletiza las cajas cerradas y amplía el muelle por encima
        /// del 75 %. Sin él, el operador suspende el paletizado en cuanto llega la autorización
        /// (escenarios anteriores intactos).
        /// </summary>
        public bool Palletize { get; set; }

        /// <summary>
        /// Jefe de plantas (0.0.21): ordena la reforma pendiente de cada planta en cuanto alcanza su
        /// nivel y puede pagarla dejando 120 kg de chatarra de margen, de una en una, y monta en las
        /// líneas del plan el utillaje que autorizan las reformas. Sin él, ninguna reforma (escenarios
        /// anteriores intactos).
        /// </summary>
        public bool Reform { get; set; }

        /// <summary>Reformas de planta ordenadas.</summary>
        public int ReformOrders { get; private set; }

        /// <summary>Colas rehechas o líneas reequipadas con utillaje autorizado por reforma.</summary>
        public int ToolingSwaps { get; private set; }

        private int _reformedSum;

        /// <summary>Secciones de depósito que el operador fija al arrancar (clave de artículo → fracción).</summary>
        public Dictionary<string, double> Sections { get; } = new Dictionary<string, double>(StringComparer.Ordinal);

        /// <summary>Órdenes de muelle y de sección dadas.</summary>
        public int DockOrders { get; private set; }

        private bool _sectionsSet;

        /// <summary>Órdenes de fabricación puestas en cola por el operador.</summary>
        public int QueueOrders { get; private set; }

        private readonly HashSet<string> _capPaused = new HashSet<string>();

        /// <summary>Líneas de empaquetado paradas por el tope dinámico de llenado del polvorín.</summary>
        public int CapPaused => _capPaused.Count;

        /// <summary>Grupos electrógenos instalados por el operador.</summary>
        public int Generators { get; private set; }

        /// <summary>Órdenes de prioridad eléctrica dadas.</summary>
        public int PriorityOrders { get; private set; }

        /// <summary>
        /// Con el polvorín por encima del 60 % (riesgo de accidente creciente) su ampliación pasa
        /// delante de cualquier obra. Desde 0.0.15: los escenarios anteriores conservan su operador.
        /// </summary>
        public bool SaveForMagazine { get; set; }

        /// <summary>Minutos ahorrando para ampliar el polvorín en zona de riesgo.</summary>
        public int StorageSavingMinutes { get; private set; }

        /// <summary>Minutos en que la obra de un grupo pendiente detuvo el resto de obras.</summary>
        public int PowerSavingMinutes { get; private set; }

        /// <summary>
        /// Reserva de flota que el operador ordena con el racionamiento autorizado (0.0.22); NaN deja
        /// la reserva por defecto. Con refinería en el plan, además, la refinería entra en la barra
        /// prioritaria si cabe en la acometida y se amplía según el balance de crudo y gasóleo.
        /// </summary>
        public double FuelReserve { get; set; } = double.NaN;

        /// <summary>Órdenes de combustible dadas (reserva y régimen).</summary>
        public int FuelOrders { get; private set; }

        /// <summary>Máquinas añadidas a la refinería de diésel.</summary>
        public int RefineryExpansions { get; private set; }

        /// <summary>
        /// Modo delegado (0.0.25): con la dirección de producción constituida el operador le delega
        /// órdenes del diagnóstico, obras con acopio y equilibrio de existencias, le traspasa los topes
        /// de los productos intermedios y deja de ampliar líneas, levantar grupos y fijar prioridades.
        /// Conserva lo que no se delega: obras del plan, reformas, mejoras, polvorín, topes de cajas
        /// cerradas, colas, remesas, muelle, gasóleo, repuestos y puestos manuales.
        /// </summary>
        public bool Delegate { get; set; }

        /// <summary>Minuto (decisión del operador) en que delegó en la dirección de producción; −1 si aún no.</summary>
        public int DelegatedAt { get; private set; } = -1;

        /// <summary>Topes de línea fijados o retirados por el operador.</summary>
        public int TargetOrders { get; private set; }

        /// <summary>Decisiones del operador que la dirección asume en modo delegado (ampliaciones, grupos, prioridades y topes).</summary>
        public int ManagedDecisions => Expansions + RefineryExpansions + Generators + PriorityOrders + TargetOrders;

        private int _decisions;

        public void Decide(GameManager game)
        {
            _decisions++;
            _batch = ManualBatch;
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            ManualProductionState manual = game.Context.Services.Get<ManualProductionState>();
            LineState lines = game.Context.Services.Get<LineState>();
            Stockpile b = eco.Base;
            double scrap = Get(eco, ItemKeys.Scrap);
            double brass = Get(eco, ItemKeys.Brass);
            double chem = Get(eco, ItemKeys.Chemicals);
            double powder = Get(eco, ItemKeys.Powder);
            double crates = Get(eco, ItemKeys.EmptyCrate);

            // Materia prima a mano mientras ninguna línea la cubra.
            if (b.FillRatio(eco.Catalog.Require(ItemKeys.Scrap)) < 0.85 && !Produces(lines, "rec.auto.salvage")) Keep(game, manual, "rec.manual.scrap", 3);
            // Desguace averiado sin chatarra para sus repuestos: recogida manual hasta repararlo.
            else if (scrap < 24 && SalvageBroken(lines)) Keep(game, manual, "rec.manual.scrap", 2);
            if (brass < 120 && scrap >= 24 && !Produces(lines, "rec.auto.smelt.brass")) Keep(game, manual, "rec.manual.smelt.brass", 2);
            if (chem < 40 && !Produces(lines, "rec.auto.reagents")) Keep(game, manual, "rec.manual.reagents", 2);
            if (powder < 10 && chem >= 3 && !Produces(lines, "rec.auto.powder")) Keep(game, manual, "rec.manual.powder", 2);
            bool hasPack = lines.CountOf("line.pack") > 0;
            if (hasPack && crates < 6 && scrap >= 10) Keep(game, manual, "rec.manual.crate", 3);
            if (lines.Lines.Count > 0 && !Produces(lines, "rec.auto.primer")) Keep(game, manual, "rec.manual.primer", 2);

            Remesas(game);
            Dock(game);
            FuelPolicy(game);
            if (MaintenancePolicy >= 0) Policies(game, lines);
            if (ManageMaintenance) Parts(game, eco, lines, manual);
            bool delegated = Delegate && Directorate(game);
            ItemBundle powerSaving, storageSaving;
            if (Power(game, eco, lines, manual, delegated, out powerSaving)) return;
            if (StorageWork(game, eco, out storageSaving)) return;
            ItemBundle saving = null;
            if (storageSaving != null)
            {
                // Polvorín en zona de riesgo de accidente: su ampliación va antes que cualquier obra.
                StorageSavingMinutes++;
                saving = storageSaving;
            }
            else if (powerSaving != null)
            {
                // Sin capacidad para la carga instalada no se levantan más obras hasta pagar el grupo.
                PowerSavingMinutes++;
                saving = powerSaving;
            }
            else if (BuildNext(game, lines, b, delegated, out saving))
            {
                return;
            }
            else if (saving == null && !_commissioned && Reform && OrderReform(game, eco, out saving))
            {
                // Tras las obras del plan y antes que ampliaciones y mejoras; si no alcanza, se ahorra para ella.
                return;
            }

            _savingMinutes = saving != null ? _savingMinutes + 1 : 0;

            if (saving != null)
            {
                // Lo que falta para la obra se pide a los puestos manuales.
                if (Get(eco, ItemKeys.Chemicals) < saving.AmountOf(eco.Catalog.Require(ItemKeys.Chemicals))) Keep(game, manual, "rec.manual.reagents", 3);
                if (brass < saving.AmountOf(eco.Catalog.Require(ItemKeys.Brass)) && scrap >= 24) Keep(game, manual, "rec.manual.smelt.brass", 3);
                if (scrap < saving.AmountOf(eco.Catalog.Require(ItemKeys.Scrap))) Keep(game, manual, "rec.manual.scrap", 3);
            }

            // El ahorro para líneas consumidoras dura como mucho 6 h de campaña seguidas.
            Ration(game, lines, eco, _savingMinutes <= 360 ? saving : null);
            if (Reform) Tooling(game, lines);
            SetTargets(game, lines, delegated);
            Alternate(game, lines, b);
            if (saving != null) return;
            if (!delegated && Expand(game, eco, lines, manual)) return;
            if (!delegated && ExpandRefinery(game, eco, lines)) return;
            if (BuyUpgrade(game, eco, scrap)) return;
            if (hasPack) return;

            // Sin empaquetadora: cadenas de cajas del planificador cuando los subcomponentes están libres.
            if (game.Context.Services.Get<ChainOrderBook>().Orders.Count > 0 || !FeedersIdle(manual)) return;
            if (lines.CountOf("line.press") > 0)
            {
                Keep(game, manual, "rec.manual.crate", crates < 2 ? 1 : 0);
                if (Get(eco, ItemKeys.Ammo9) >= 1000) Keep(game, manual, "rec.manual.pack.9mm", 1);
                return;
            }

            game.Enqueue(new PlanOrderCommand(ItemKeys.Box9, 1));
        }

        /// <summary>
        /// Remesas de vainas: sin reciclaje, suspendidas; con reciclaje, aceptadas mientras el patio
        /// de acopio tiene sitio (se suspenden con un tipo de vaina por encima del 60 % de su depósito
        /// o el patio por encima del 85 %, y se reanudan por debajo del 30 % y del 70 %).
        /// </summary>
        private void Remesas(GameManager game)
        {
            RecyclingState state;
            if (!game.Context.Services.TryGet(out state) || !Unlocked(game, RecyclingState.Unlock)) return;
            bool accept = Recycle;
            if (Recycle)
            {
                Stockpile b = game.Context.Services.Get<EconomyState>().Base;
                double spentFill = 0, yardFill = 0;
                for (int i = 0; i < state.SpentCount; i++)
                {
                    ItemId item = state.SpentItem(i);
                    spentFill = Math.Max(spentFill, b.FillRatio(item));
                    yardFill = Math.Max(yardFill, b.Layout.FacilityOf(item).Fill);
                }

                accept = state.Accepting ? spentFill < 0.6 && yardFill < 0.85 : spentFill < 0.3 && yardFill < 0.7;
            }

            if (state.Accepting == accept) return;
            game.Enqueue(new SetCasingReturnCommand(accept));
            RemesaOrders++;
        }

        /// <summary>Reserva de flota ordenada una vez autorizado el racionamiento.</summary>
        private void FuelPolicy(GameManager game)
        {
            FuelState state;
            if (double.IsNaN(FuelReserve) || !game.Context.Services.TryGet(out state) || !FuelState.IsActive(game.Context)) return;
            // La reserva ampliada se fija con la refinería en servicio: antes restaría autonomía a los grupos.
            if (game.Context.Services.Get<LineState>().CountOf(DieselLine) < 2) return;
            if (Math.Abs(state.FleetReserve - FuelReserve) < 1e-9) return;
            game.Enqueue(new SetFleetReserveCommand(FuelReserve));
            FuelOrders++;
        }

        /// <summary>
        /// Refinería de diésel: amplía el bombeo cuando la destilación espera crudo y la columna
        /// cuando hay crudo de sobra y el gasóleo está por debajo de la mitad de su tope.
        /// </summary>
        private bool ExpandRefinery(GameManager game, EconomyState eco, LineState lines)
        {
            ProductionLine pump = null, still = null;
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                ProductionLine l = lines.Lines[i];
                if (l.Definition.Id != DieselLine) continue;
                if (l.Recipe.Inputs.Count == 0) pump = l;
                else still = l;
            }

            if (pump == null || still == null) return false;
            double crude = Get(eco, ItemKeys.Crude), fuel = Get(eco, ItemKeys.Fuel);
            ProductionLine pick = null;
            if (still.Status == LineStatus.Starved && crude < 0.25 * pump.TargetStock) pick = pump;
            else if (fuel < 0.5 * still.TargetStock && crude >= 0.5 * pump.TargetStock) pick = still;
            if (pick == null || !pick.CanExpand || pick.Machines >= _maxMachines) return false;
            ItemBundle cost = pick.Definition.CostForMachine(pick.Machines);
            if (!eco.Base.CanAfford(cost) || Get(eco, ItemKeys.Scrap) < cost.AmountOf(eco.Catalog.Require(ItemKeys.Scrap)) + 120) return false;
            game.Enqueue(new ExpandLineCommand(pick.Key));
            RefineryExpansions++;
            return true;
        }

        private const string DieselLine = "line.diesel";

        private const string WorkshopLine = "line.workshop";

        /// <summary>El racionamiento autorizado pide gasóleo: régimen distinto de LIBRE o parque por debajo de la mitad.</summary>
        private bool FuelDemand(GameManager game)
        {
            FuelState state;
            if (!game.Context.Services.TryGet(out state) || !FuelState.IsActive(game.Context)) return false;
            if (state.Effective != FuelRegime.Free) _fuelDemand = true;
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            ItemId fuel = eco.Catalog.Require(ItemKeys.Fuel);
            if (eco.Base.Get(fuel) < 0.5 * eco.Base.Capacity(fuel)) _fuelDemand = true;
            return _fuelDemand;
        }

        private bool _fuelDemand;

        private static bool ReformPending(GameManager game)
        {
            PlantState plants = game.Context.Services.Get<PlantState>();
            for (int i = 0; i < plants.Plants.Count; i++)
            {
                PlantRecord r = plants.Plants[i];
                if (r.Line.Id == DieselLine || r.Line.Id == WorkshopLine) continue;
                if (r.InReform || (r.ReformAvailable && Unlocked(game, r.Line.RequiredUnlock))) return true;
            }

            return false;
        }

        /// <summary>Gasóleo por debajo del 40 % del parque o grupos en régimen distinto de LIBRE.</summary>
        private static bool FuelShort(GameManager game)
        {
            FuelState state;
            if (game.Context.Services.TryGet(out state) && state.Effective != FuelRegime.Free) return true;
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            ItemId fuel = eco.Catalog.Require(ItemKeys.Fuel);
            return eco.Base.Get(fuel) < 0.4 * eco.Base.Capacity(fuel);
        }

        /// <summary>Muelle: paletizado según <see cref="Palletize"/> y secciones de depósito una vez.</summary>
        private void Dock(GameManager game)
        {
            if (!_sectionsSet)
            {
                _sectionsSet = true;
                foreach (KeyValuePair<string, double> s in Sections)
                {
                    game.Enqueue(new Economy.Storage.SetStorageSectionCommand("loc.base", s.Key, s.Value));
                    DockOrders++;
                }
            }

            DockState state;
            if (!game.Context.Services.TryGet(out state) || !Unlocked(game, DockState.Unlock) || state.Active == Palletize) return;
            game.Enqueue(new SetDockActiveCommand(Palletize));
            DockOrders++;
        }

        private void Policies(GameManager game, LineState lines)
        {
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                ProductionLine l = lines.Lines[i];
                if (!l.Definition.HasWear || System.Math.Abs(l.MaintenancePolicy - MaintenancePolicy) < 1e-9) continue;
                game.Enqueue(new SetMaintenancePolicyCommand(l.Key, MaintenancePolicy));
                PolicyOrders++;
            }
        }

        /// <summary>
        /// Repuestos: reserva para los servicios de las líneas a menos de 15 puntos de su umbral
        /// (o averiadas) más un colchón de 4; el puesto de taller trabaja mientras falten.
        /// </summary>
        private static void Parts(GameManager game, EconomyState eco, LineState lines, ManualProductionState manual)
        {
            ItemId parts;
            if (lines.Lines.Count == 0 || !eco.Catalog.TryGet(ItemKeys.SpareParts, out parts)) return;
            int needed = 4;
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                ProductionLine l = lines.Lines[i];
                if (!l.Definition.HasWear || l.InService) continue;
                if (l.Broken || l.MaintenanceOrdered || (l.MaintenancePolicy > 0 && l.Wear >= l.MaintenancePolicy - 0.15)) needed += l.PartsForService;
            }

            if (eco.Base.Get(parts) < needed && Get(eco, ItemKeys.Scrap) >= 5) Keep(game, manual, "rec.manual.parts", 3);
        }

        /// <summary>
        /// Red eléctrica: prensas en barra ALTA (si caben en la acometida), materia prima con
        /// reserva en barra BAJA; con la red autorizada, cuadro de deslastre, un grupo por cada
        /// tramo de carga instalada que supere la capacidad y trasvase de gasóleo por debajo del 60 %.
        /// </summary>
        /// <summary>
        /// Con la dirección autorizada, le delega las tres competencias (una vez); devuelve si ya
        /// las ejerce. Retirar la delegación desde la interfaz devuelve al operador el control.
        /// </summary>
        private bool Directorate(GameManager game)
        {
            DirectorateState dir;
            if (!game.Context.Services.TryGet(out dir) || !Unlocked(game, DirectorateState.Unlock)) return false;
            if (DelegatedAt < 0)
            {
                DelegatedAt = _decisions;
                foreach (Delegation d in new[] { Delegation.Orders, Delegation.Works, Delegation.Balance })
                {
                    if (!dir.IsDelegated(d)) game.Enqueue(new SetDelegationCommand(d, true));
                }

                return true;
            }

            return dir.IsDelegated(Delegation.Works) && dir.IsDelegated(Delegation.Balance);
        }

        private bool Power(GameManager game, EconomyState eco, LineState lines, ManualProductionState manual, bool delegated, out ItemBundle saving)
        {
            saving = null;
            PowerGridState grid;
            if (!ManagePower || !game.Context.Services.TryGet(out grid)) return false;
            double fixedKw = 0;
            for (int i = 0; i < grid.Generators.Count; i++)
            {
                if (grid.Generators[i].Fixed) fixedKw += grid.Generators[i].Definition.CapacityKw;
            }

            double potential = 0, high = 0;
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                ProductionLine l = lines.Lines[i];
                double kw = l.Machines * l.Definition.PowerKw;
                potential += kw;
                // Delegado: las prioridades de la barra las fija la dirección con las órdenes del diagnóstico.
                if (delegated) continue;
                PowerPriority want = PowerPriority.Normal;
                if ((l.Definition.Id == "line.press" || l.Definition.Id == DieselLine) && high + kw <= fixedKw) want = PowerPriority.High;
                else if (l.Recipe.Id == "rec.auto.salvage" || l.Recipe.Id == "rec.auto.reagents" || l.Definition.Id == "line.pack" || l.Definition.Id == RecyclingLine) want = PowerPriority.Low;
                if (want == PowerPriority.High) high += kw;
                if (l.Priority == want) continue;
                game.Enqueue(new SetLinePriorityCommand(l.Key, want));
                PriorityOrders++;
            }

            if (!Unlocked(game, PowerGridState.GridUnlock)) return false;

            double fuelFill = Get(eco, ItemKeys.Fuel) / eco.Base.Capacity(eco.Catalog.Require(ItemKeys.Fuel));
            // Con refinería en servicio el trasvase manual queda para emergencias y libera cuadrillas.
            bool refinery = lines.CountOf(DieselLine) >= 2;
            if (fuelFill < (refinery ? 0.25 : 0.6)) Keep(game, manual, "rec.manual.fuel", 2);

            // El cuadro de deslastre y los inyectores solo se pagan cuando la red los necesita.
            if (potential > fixedKw && TryBuy(game, eco, "upg.power.shedding", 100))
            {
                Upgrades++;
                return true;
            }

            if (grid.FuelPerHour > 8 && fuelFill < 0.4 && TryBuy(game, eco, "upg.power.injectors", 250))
            {
                Upgrades++;
                return true;
            }

            // Delegado: los grupos los levanta la dirección cuando la potencia es el cuello de botella.
            if (delegated) return false;
            // Simultaneidad del 80 %: no todas las líneas cargan ciclo a la vez.
            double deficit = 0.8 * potential - grid.InstalledKw;
            if (deficit <= 0) return false;
            // El grupo más barato que cubre el déficit; si ninguno basta, el de más potencia.
            GeneratorDefinition pick = null;
            ItemId scrapId = eco.Catalog.Require(ItemKeys.Scrap);
            foreach (GeneratorDefinition def in grid.Definitions)
            {
                if (def.Fixed || !Unlocked(game, def.RequiredUnlock) || grid.CountOf(def.Id) >= def.MaxInstances) continue;
                if (pick == null) pick = def;
                else if (def.CapacityKw >= deficit && (pick.CapacityKw < deficit || def.BuildCost.AmountOf(scrapId) < pick.BuildCost.AmountOf(scrapId))) pick = def;
                else if (pick.CapacityKw < deficit && def.CapacityKw > pick.CapacityKw) pick = def;
            }

            if (pick == null) return false;
            if (!eco.Base.CanAfford(pick.BuildCost))
            {
                saving = pick.BuildCost;
                return false;
            }

            game.Enqueue(new BuildGeneratorCommand(pick.Id));
            Generators++;
            return true;
        }

        /// <summary>
        /// Obras de almacén. Con el polvorín en zona de riesgo (por encima del 60 %) la ampliación
        /// se paga sin margen y, si no hay material, se devuelve su coste en <paramref name="saving"/>
        /// para que el operador ahorre antes que cualquier otra obra.
        /// </summary>
        private bool StorageWork(GameManager game, EconomyState eco, out ItemBundle saving)
        {
            saving = null;
            Stockpile b = eco.Base;
            // Con cajas topadas por llenado, la obra de polvorín se adelanta por debajo del nivel que las libera:
            // si no, el polvorín queda entre ambos umbrales y la producción se detiene.
            double threshold = _capsActive ? Math.Min(MagazineThreshold, BoxCapFill - 0.12) : MagazineThreshold;
            double magazineFill = b.Layout.FacilityOf(eco.Catalog.Require(ItemKeys.Box9)).Fill;
            bool hazard = SaveForMagazine && magazineFill > LineDefinition.HazardFillThreshold;
            if (magazineFill > threshold)
            {
                if (TryBuy(game, eco, "upg.magazine", hazard ? 0 : 150))
                {
                    StorageWorks++;
                    return true;
                }

                // Si la obra de polvorín no cabe en el patio, primero se amplía el patio.
                PurchaseCheck magazine = game.Context.Services.Get<UpgradeState>().Evaluate("upg.magazine", b);
                ItemId scrapId = eco.Catalog.Require(ItemKeys.Scrap);
                bool overYard = magazine.Cost != null && magazine.Cost.AmountOf(scrapId) + 150 > 0.9 * b.EffectiveCapacity(scrapId);
                if (overYard && TryBuy(game, eco, "upg.yard.bulk", 100))
                {
                    StorageWorks++;
                    return true;
                }

                if (hazard && magazine.Status == PurchaseStatus.InsufficientResources && !overYard) saving = magazine.Cost;
            }

            if (b.Layout.FacilityOf(eco.Catalog.Require(ItemKeys.Scrap)).Fill > 0.85 && TryBuy(game, eco, "upg.yard.bulk", 100))
            {
                StorageWorks++;
                return true;
            }

            ItemId pallet;
            if (Palletize && eco.Catalog.TryGet(ItemKeys.Pallet9, out pallet) && b.Layout.FacilityOf(pallet).Fill > 0.75 && TryBuy(game, eco, "upg.storage.dock", 100))
            {
                StorageWorks++;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Construye la siguiente obra del plan. Si está autorizada pero no hay material, devuelve
        /// su coste en <paramref name="saving"/>: el operador ahorra (para las líneas que consumen
        /// lo que falta y no compra otras obras) hasta poder pagarla.
        /// </summary>
        /// <summary>Siguiente obra del plan y por qué espera (vacío si el plan está completo).</summary>
        public string PendingBuild { get; private set; } = string.Empty;

        /// <summary>Obras del plan encargadas a la dirección de producción (con las obras delegadas).</summary>
        public int Commissions { get; private set; }

        private bool _commissioned;

        private bool BuildNext(GameManager game, LineState lines, Stockpile b, bool delegated, out ItemBundle saving)
        {
            saving = null;
            _commissioned = false;
            PendingBuild = string.Empty;
            var seen = new Dictionary<string, int>();
            foreach (PlannedLine p in _plan)
            {
                int n;
                seen.TryGetValue(p.Type, out n);
                seen[p.Type] = n + 1;
                if (lines.CountOf(p.Type) > n) continue;
                if (p.Type == RecyclingLine && !Recycle) continue;
                // A demanda de gasóleo y detrás de las reformas pendientes, que rinden antes.
                if (p.OnFuelDemand && (!FuelDemand(game) || (Reform && ReformPending(game)))) continue;
                LineDefinition def = lines.Definitions.Require(p.Type);
                IUnlockQuery unlocks;
                game.Context.Services.TryGet(out unlocks);
                if (def.RequiredUnlock != null && (unlocks == null || !unlocks.IsUnlocked(def.RequiredUnlock)))
                {
                    PendingBuild = p.Type + " " + p.Recipe + ": SIN AUTORIZAR";
                    return false;
                }

                RecipeDefinition recipe;
                // Una obra cuyo utillaje espera autorización no bloquea las siguientes del plan.
                if (p.Recipe != null && lines.Recipes.TryGet(p.Recipe, out recipe) && recipe.RequiredUnlock != null
                    && (unlocks == null || !unlocks.IsUnlocked(recipe.RequiredUnlock))) continue;
                if (!b.CanAfford(def.BuildCost))
                {
                    // Con las obras delegadas, la obra se encarga a la dirección, que acopia y la levanta.
                    DirectorateState dir;
                    if (delegated && game.Context.Services.TryGet(out dir) && dir.IsDelegated(Delegation.Works))
                    {
                        _commissioned = true;
                        PendingBuild = p.Type + " " + p.Recipe + ": ENCARGADA A LA DIRECCIÓN";
                        if (dir.CommissionType == p.Type && dir.CommissionRecipe == p.Recipe) return false;
                        var order = new CommissionBuildCommand(p.Type, p.Recipe);
                        game.Enqueue(order);
                        Commissions++;
                        return false;
                    }

                    saving = def.BuildCost;
                    PendingBuild = p.Type + " " + p.Recipe + ": SIN MATERIAL";
                    return false;
                }

                game.Enqueue(new BuildLineCommand(p.Type, p.Recipe));
                Builds++;
                return true;
            }

            return false;
        }

        /// <summary>Para las líneas que consumen lo que falta para la obra prevista; las reanuda después.</summary>
        private void Ration(GameManager game, LineState lines, EconomyState eco, ItemBundle saving)
        {
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                ProductionLine l = lines.Lines[i];
                bool consumesShort = false;
                if (saving != null)
                {
                    for (int k = 0; k < saving.Count; k++)
                    {
                        if (l.Recipe.Inputs.AmountOf(saving[k].Item) > 0 && eco.Base.Get(saving[k].Item) < saving[k].Amount) consumesShort = true;
                    }
                }

                if (consumesShort && l.Enabled)
                {
                    game.Enqueue(new ToggleLineCommand(l.Key, false));
                    _paused.Add(l.Key);
                    Rationed++;
                }
                else if (!consumesShort && !l.Enabled && _paused.Remove(l.Key))
                {
                    game.Enqueue(new ToggleLineCommand(l.Key, true));
                }
            }
        }

        /// <summary>
        /// Reformas tras las obras del plan, antes que ampliaciones y mejoras: una a la vez; la de la
        /// planta con más horas-máquina va primero y, si no se puede pagar, se espera a ella.
        /// </summary>
        private bool OrderReform(GameManager game, EconomyState eco, out ItemBundle saving)
        {
            saving = null;
            PlantState plants = game.Context.Services.Get<PlantState>();
            PlantRecord due = null;
            for (int i = 0; i < plants.Plants.Count; i++)
            {
                PlantRecord record = plants.Plants[i];
                if (record.InReform) return false;
                if (!record.ReformAvailable || !Unlocked(game, record.Line.RequiredUnlock)) continue;
                // La planta de combustibles solo se reforma si el gasóleo escasea: en su tope no es cuello de botella.
                if (record.Line.Id == DieselLine && !FuelShort(game)) continue;
                // El taller trabaja a topes de existencias: no es cuello de botella de la producción.
                if (record.Line.Id == WorkshopLine) continue;
                if (due == null || record.Hours > due.Hours) due = record;
            }

            if (due == null) return false;
            if (PlantReformCommand.Check(game.Context, due.Definition.Id, false) != ReformOrderStatus.Done)
            {
                saving = due.PendingMilestone.Cost;
                return false;
            }

            game.Enqueue(new PlantReformCommand(due.Definition.Id));
            ReformOrders++;
            return true;
        }

        /// <summary>
        /// Utillaje autorizado por reforma: al concluir una, las colas que contienen un utillaje con
        /// sustituto se vacían para rehacerse con él y las líneas sin cola se reequipan.
        /// </summary>
        private void Tooling(GameManager game, LineState lines)
        {
            PlantState plants = game.Context.Services.Get<PlantState>();
            int sum = 0;
            for (int i = 0; i < plants.Plants.Count; i++) sum += plants.Plants[i].ReformedLevel;
            if (sum == _reformedSum) return;
            _reformedSum = sum;
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                ProductionLine l = lines.Lines[i];
                if (l.HasQueue)
                {
                    foreach (QueueEntry e in l.Queue)
                    {
                        if (Preferred(game, e.Recipe.Id) == e.Recipe.Id) continue;
                        game.Enqueue(new ClearQueueCommand(l.Key));
                        ToolingSwaps++;
                        break;
                    }

                    continue;
                }

                string better = Preferred(game, l.Recipe.Id);
                if (better == l.Recipe.Id || l.Status == LineStatus.Retooling) continue;
                game.Enqueue(new RetoolLineCommand(l.Key, better));
                ToolingSwaps++;
            }
        }

        /// <summary>
        /// Con <see cref="Reform"/>: el utillaje autorizado por reforma que sustituye a uno base
        /// (misma estación, mismo producto, mismos materiales en otra proporción).
        /// </summary>
        private string Preferred(GameManager game, string recipeId)
        {
            if (!Reform || recipeId == null) return recipeId;
            LineState lines = game.Context.Services.Get<LineState>();
            PlantState plants = game.Context.Services.Get<PlantState>();
            RecipeDefinition r;
            if (!lines.Recipes.TryGet(recipeId, out r) || r.RequiredPlant != null) return recipeId;
            foreach (RecipeDefinition alt in lines.Recipes)
            {
                if (alt.RequiredPlant == null || alt.Station != r.Station || alt.Outputs[0].Item != r.Outputs[0].Item || !plants.IsAvailable(alt)) continue;
                if (SameMaterials(alt.Inputs, r.Inputs)) return alt.Id;
            }

            return recipeId;
        }

        private static bool SameMaterials(ItemBundle a, ItemBundle b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (b.AmountOf(a[i].Item) <= 0) return false;
            }

            return true;
        }

        private void SetTargets(GameManager game, LineState lines, bool delegated)
        {
            EconomyState economy = game.Context.Services.Get<EconomyState>();
            Stockpile b = economy.Base;
            var seen = new Dictionary<string, int>();
            _capsActive = false;
            foreach (PlannedLine p in _plan)
            {
                int n;
                seen.TryGetValue(p.Type, out n);
                seen[p.Type] = n + 1;
                ProductionLine line = Nth(lines, p.Type, n);
                if (line == null) continue;
                if (UseQueues && (p.Alternate != null || UsesRecovered(game, p)))
                {
                    Queue(game, line, p, b);
                    continue;
                }

                if (line.Status == LineStatus.Retooling) continue;
                if (p.DynamicCap)
                {
                    if (line.HasTarget) _capsActive = true;
                    double fill = MagazineFill(game);
                    if (fill >= BoxCapFill && !line.HasTarget)
                    {
                        game.Enqueue(new SetLineTargetCommand(line.Key, Math.Max(1, Math.Floor(b.Get(line.Recipe.Outputs[0].Item) + 1e-9))));
                    }
                    else if (fill < BoxCapFill - 0.1 && line.HasTarget)
                    {
                        game.Enqueue(new SetLineTargetCommand(line.Key, -1));
                    }

                    continue;
                }

                if (delegated && Intermediate(economy, line))
                {
                    // Los topes de los productos intermedios pasan a la dirección: se retira el del mando.
                    if (line.HasTarget && !line.DirectedTarget)
                    {
                        game.Enqueue(new SetLineTargetCommand(line.Key, -1));
                        TargetOrders++;
                    }

                    continue;
                }

                bool primary = line.Recipe.Id == p.Recipe || line.Recipe.Id == Preferred(game, p.Recipe);
                double target = primary ? p.Target : line.Recipe.Id == p.Alternate ? p.AlternateTarget : double.PositiveInfinity;
                if (p.TargetFraction > 0 && primary) target = Math.Floor(p.TargetFraction * b.Capacity(line.Recipe.Outputs[0].Item));
                if (double.IsPositiveInfinity(target)) continue;
                if (line.TargetStock.Equals(target)) continue;
                game.Enqueue(new SetLineTargetCommand(line.Key, target));
                TargetOrders++;
            }
        }

        /// <summary>
        /// Alterna el utillaje de las líneas con alternativa prevista: cambia cuando el producto
        /// actual no tiene material para un ciclo (o está en su tope) y el otro tiene material para
        /// tres ciclos y está por debajo de su tope.
        /// </summary>
        /// <summary>Cola de dos órdenes para una línea con alternativa; el tope dinámico de cajas para la línea.</summary>
        private void Queue(GameManager game, ProductionLine line, PlannedLine p, Stockpile b)
        {
            if (!line.HasQueue)
            {
                if (UsesRecovered(game, p))
                {
                    game.Enqueue(Order(line, Preferred(game, p.Recovered), p.Target));
                    QueueOrders++;
                }

                game.Enqueue(Order(line, Preferred(game, p.Recipe), p.Target));
                QueueOrders++;
                if (p.Alternate != null)
                {
                    game.Enqueue(Order(line, Preferred(game, p.Alternate), p.AlternateTarget));
                    QueueOrders++;
                }

                if (p.Extra != null)
                {
                    game.Enqueue(Order(line, Preferred(game, p.Extra), p.ExtraTarget));
                    QueueOrders++;
                }
            }

            if (!p.DynamicCap) return;
            double fill = MagazineFill(game);
            if (fill >= BoxCapFill && line.Enabled)
            {
                game.Enqueue(new ToggleLineCommand(line.Key, false));
                _capPaused.Add(line.Key);
            }
            else if (fill < BoxCapFill - 0.1 && !line.Enabled && _capPaused.Remove(line.Key))
            {
                game.Enqueue(new ToggleLineCommand(line.Key, true));
            }

            if (_capPaused.Contains(line.Key)) _capsActive = true;
        }

        private bool UsesRecovered(GameManager game, PlannedLine p) => Recycle && p.Recovered != null && Unlocked(game, RecyclingState.Unlock);

        private const string RecyclingLine = "line.recycling";

        /// <summary>Producto intermedio que equilibra la dirección: receta con entradas cuya salida no es combustible ni de taller.</summary>
        private static bool Intermediate(EconomyState eco, ProductionLine line)
        {
            if (line.Recipe.Inputs.Count == 0 || line.Recipe.Outputs.Count == 0) return false;
            string key = eco.Catalog.KeyOf(line.Recipe.Outputs[0].Item);
            return key != ItemKeys.Fuel && key != ItemKeys.SpareParts && key != ItemKeys.Bearings && key != ItemKeys.Filters;
        }

        private static QueueOrderCommand Order(ProductionLine line, string recipe, double target)
        {
            return double.IsPositiveInfinity(target)
                ? new QueueOrderCommand(line.Key, recipe, QueueMode.Continuous, 0)
                : new QueueOrderCommand(line.Key, recipe, QueueMode.Stock, target);
        }

        private void Alternate(GameManager game, LineState lines, Stockpile b)
        {
            if (UseQueues) return;
            var seen = new Dictionary<string, int>();
            foreach (PlannedLine p in _plan)
            {
                int n;
                seen.TryGetValue(p.Type, out n);
                seen[p.Type] = n + 1;
                if (p.Alternate == null) continue;
                ProductionLine line = Nth(lines, p.Type, n);
                if (line == null || line.Running || (line.Status != LineStatus.Starved && line.Status != LineStatus.AtTarget)) continue;
                bool onPrimary = line.Recipe.Id == p.Recipe;
                string other = onPrimary ? p.Alternate : p.Recipe;
                double otherTarget = onPrimary ? p.AlternateTarget : p.Target;
                if (p.DynamicCap && MagazineFill(game) >= BoxCapFill) continue;
                RecipeDefinition next;
                if (!lines.Recipes.TryGet(other, out next) || !Unlocked(game, next.RequiredUnlock)) continue;
                if (!Has(b, next.Inputs, 3 * line.Machines)) continue;
                if (b.Get(next.Outputs[0].Item) + next.Outputs[0].Amount * line.Machines > otherTarget) continue;
                game.Enqueue(new RetoolLineCommand(line.Key, other));
                Retools++;
            }
        }

        private static double MagazineFill(GameManager game)
        {
            EconomyState eco = game.Context.Services.Get<EconomyState>();
            return eco.Base.Layout.FacilityOf(eco.Catalog.Require(ItemKeys.Explosive)).Fill;
        }

        private static bool Has(Stockpile b, ItemBundle inputs, double multiplier)
        {
            for (int k = 0; k < inputs.Count; k++)
            {
                if (b.Get(inputs[k].Item) < inputs[k].Amount * multiplier) return false;
            }

            return true;
        }

        private static bool Unlocked(GameManager game, string unlockId)
        {
            if (unlockId == null) return true;
            IUnlockQuery unlocks;
            return game.Context.Services.TryGet(out unlocks) && unlocks.IsUnlocked(unlockId);
        }

        /// <summary>Amplía la línea cuya salida principal es el cuello de botella principal.</summary>
        private bool Expand(GameManager game, EconomyState eco, LineState lines, ManualProductionState manual)
        {
            ProductionPlanning planning = game.Context.Services.Get<ProductionPlanning>();
            BottleneckAnalysis.Analyze(manual, lines, eco.Base, planning.Graph, _bottlenecks);
            for (int k = 0; k < _bottlenecks.Count && k < 3; k++)
            {
                if (!_bottlenecks[k].Shortage) continue;
                ItemId item = _bottlenecks[k].Item;
                for (int i = 0; i < lines.Lines.Count; i++)
                {
                    ProductionLine l = lines.Lines[i];
                    if (l.Recipe.Outputs[0].Item != item || !l.CanExpand || l.Machines >= _maxMachines || !l.Enabled) continue;
                    ItemBundle cost = l.Definition.CostForMachine(l.Machines);
                    if (!eco.Base.CanAfford(cost) || Get(eco, ItemKeys.Scrap) < cost.AmountOf(eco.Catalog.Require(ItemKeys.Scrap)) + 120) continue;
                    game.Enqueue(new ExpandLineCommand(l.Key));
                    Expansions++;
                    return true;
                }
            }

            return false;
        }

        private bool BuyUpgrade(GameManager game, EconomyState eco, double scrap)
        {
            foreach (string id in ProductionUpgrades)
            {
                if (TryBuy(game, eco, id, 250))
                {
                    Upgrades++;
                    return true;
                }
            }

            return false;
        }

        /// <summary>Compra la obra si está ofertada y, tras pagarla, quedan <paramref name="scrapMargin"/> kg de chatarra.</summary>
        private static bool TryBuy(GameManager game, EconomyState eco, string upgradeId, double scrapMargin)
        {
            UpgradeState upgrades = game.Context.Services.Get<UpgradeState>();
            PurchaseCheck check = upgrades.Evaluate(upgradeId, eco.Base);
            if (!check.CanPurchase) return false;
            if (Get(eco, ItemKeys.Scrap) < check.Cost.AmountOf(eco.Catalog.Require(ItemKeys.Scrap)) + scrapMargin) return false;
            game.Enqueue(new PurchaseUpgradeCommand(upgradeId));
            return true;
        }

        private static ProductionLine Nth(LineState lines, string type, int n)
        {
            int seen = 0;
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                if (lines.Lines[i].Definition.Id != type) continue;
                if (seen++ == n) return lines.Lines[i];
            }

            return null;
        }

        /// <summary>Alguna línea lleva el utillaje, o el que lo sustituye tras una reforma (mismo producto y estación).</summary>
        /// <summary>Hay líneas de desguace y todas están averiadas.</summary>
        private static bool SalvageBroken(LineState lines)
        {
            bool any = false;
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                ProductionLine l = lines.Lines[i];
                if (l.Recipe.Id != "rec.auto.salvage") continue;
                if (l.Status != LineStatus.Broken) return false;
                any = true;
            }

            return any;
        }

        public static bool Produces(LineState lines, string recipeId)
        {
            RecipeDefinition r;
            lines.Recipes.TryGet(recipeId, out r);
            for (int i = 0; i < lines.Lines.Count; i++)
            {
                RecipeDefinition l = lines.Lines[i].Recipe;
                if (l.Id == recipeId) return true;
                if (r != null && l.RequiredPlant != null && l.Station == r.Station && l.Outputs[0].Item == r.Outputs[0].Item) return true;
            }

            return false;
        }

        private static double Get(EconomyState eco, string key) => eco.Base.Get(eco.Catalog.Require(key));

        /// <summary>
        /// Lote de las órdenes manuales (0.0.86): el mando que revisa la base con menos frecuencia encola más ciclos de
        /// cada vez (×1, ×2, ×3 del objetivo, hasta el tope de la cola del puesto).
        /// </summary>
        public int ManualBatch { get; set; } = 1;

        [System.ThreadStatic]
        private static int _batch;

        private static void Keep(GameManager game, ManualProductionState manual, string id, int target)
        {
            ManualStation s;
            if (target > 0 && _batch > 1) target = System.Math.Min(10, target * _batch);
            if (target <= 0 || !manual.TryGet(id, out s) || s.Pending >= target) return;
            game.Enqueue(new ManualOrderCommand(id, target - s.Pending));
        }

        private static bool FeedersIdle(ManualProductionState manual)
        {
            foreach (ManualStation s in manual.Stations)
            {
                string id = s.Id;
                if ((id.Contains(".casing.") || id.Contains(".bullet.") || id.EndsWith(".primer", System.StringComparison.Ordinal)) && s.Pending > 0) return false;
            }

            return true;
        }

        /// <summary>Plan de la fase 2 hasta la versión indicada (0.0.11 prensa, cebadora y empaquetadora; 0.0.12 fundición y refinería; 0.0.13 calibre pesado y encintado; 0.0.14 planta de explosivos, cohetes AT y granadas de 81 mm; 0.0.18 reciclaje; 0.0.22 refinería de diésel; 0.0.23 taller de fabricación).</summary>
        public static List<PlannedLine> PlanUpTo(int version)
        {
            // Desde 0.0.14 el polvorín compartido con la planta de explosivos obliga a topar las cajas
            // cerradas por llenado (no hay convoyes que las retiren hasta la fase 3): el riesgo de
            // accidente crece por encima del 60 %.
            bool capBoxes = version >= 14;
            var plan = new List<PlannedLine>
            {
                new PlannedLine("line.press", "rec.auto.press.9mm", 5000),
                new PlannedLine("line.press", "rec.auto.primer", 6000),
                new PlannedLine("line.pack", "rec.auto.pack.9mm") { DynamicCap = capBoxes },
            };
            if (version >= 12)
            {
                // Desde 0.0.14 el desguace llena el patio: las obras de polvorín de nivel alto superan los 400 kg.
                plan.Add(new PlannedLine("line.foundry", "rec.auto.salvage", 400) { TargetFraction = capBoxes ? 0.95 : 0 });
                plan.Add(new PlannedLine("line.refinery", "rec.auto.reagents", 200));
                plan.Add(new PlannedLine("line.foundry", "rec.auto.smelt.brass", 160));
                plan.Add(new PlannedLine("line.refinery", "rec.auto.powder", 90));
            }

            if (version >= 13)
            {
                plan.Add(new PlannedLine("line.foundry", "rec.auto.link", 3000));
                plan.Add(new PlannedLine("line.heavy", "rec.auto.press.762", 3000));
                plan.Add(new PlannedLine("line.pack", "rec.auto.pack.762", double.PositiveInfinity, "rec.auto.pack.127") { DynamicCap = capBoxes });
                plan.Add(new PlannedLine("line.heavy", "rec.auto.press.127", 600));
            }

            if (version >= 14)
            {
                plan.Add(new PlannedLine("line.explosives", "rec.auto.tnt", 30));
                plan.Add(new PlannedLine("line.explosives", "rec.auto.warhead", 9));
                plan.Add(new PlannedLine("line.explosives", "rec.auto.rocket.motor", 9));
                plan.Add(new PlannedLine("line.explosives", "rec.auto.at", 12, "rec.auto.mortar", 16));
                plan.Add(new PlannedLine("line.pack", "rec.auto.pack.at", 10, "rec.auto.pack.mortar", 8));
                plan.Add(new PlannedLine("line.foundry", "rec.auto.mortar.body", 12));
            }

            if (version >= 18)
            {
                // Reciclaje (solo con Recycle): prensas con vaina recuperada en cabeza de cola y línea de recalibrado.
                plan[0].Recovered = "rec.auto.press.9mm.rc";
                foreach (PlannedLine p in plan)
                {
                    if (p.Recipe == "rec.auto.press.762") p.Recovered = "rec.auto.press.762.rc";
                    if (p.Recipe == "rec.auto.press.127") p.Recovered = "rec.auto.press.127.rc";
                }

                // Tras el calibre pesado: la autorización (40 000 cartuchos) llega antes que la de explosivos y la
                // línea debe estar en marcha antes de la primera remesa, o las vainas llenan el patio de acopio.
                int at = plan.FindIndex(p => p.Recipe == "rec.auto.press.127");
                plan.Insert(at < 0 ? plan.Count : at + 1, new PlannedLine(RecyclingLine, "rec.auto.recondition.light", 8000, "rec.auto.recondition.rifle", 4000)
                {
                    Extra = "rec.auto.recondition.heavy",
                    ExtraTarget = 600,
                });
            }

            if (version >= 22)
            {
                // Refinería de diésel: una línea bombea crudo hasta su tope y otra lo destila a gasóleo.
                plan.Add(new PlannedLine(DieselLine, "rec.auto.crude.pump", 300) { OnFuelDemand = true });
                plan.Add(new PlannedLine(DieselLine, "rec.auto.diesel", 340) { OnFuelDemand = true });
            }

            if (version >= 23)
            {
                // Taller de fabricación: cola de rodamientos y filtros con tope y repuestos detrás.
                plan.Add(new PlannedLine(WorkshopLine, "rec.auto.bearings", 24, "rec.auto.filters", 12)
                {
                    Extra = "rec.auto.parts",
                    ExtraTarget = 20,
                });
            }

            return plan;
        }
    }
}
