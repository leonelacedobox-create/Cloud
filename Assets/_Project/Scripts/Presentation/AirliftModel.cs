using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Air;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Presentation
{
    /// <summary>Helicóptero de carga del parque: situación, depósito y chasis.</summary>
    public sealed class AircraftRow
    {
        public int Serial { get; internal set; }

        public string Callsign { get; internal set; } = string.Empty;

        /// <summary>"LISTO", "EN VUELO 3", "REPOSTANDO (40 %)", "FUERA DE SERVICIO"…</summary>
        public string StateText { get; internal set; } = string.Empty;

        public double Fuel { get; internal set; }

        public double Condition { get; internal set; }

        /// <summary>"DEPÓSITO 3900/3900 L · AUTONOMÍA 1218 KM · CHASIS 92 % · 4 SALIDAS".</summary>
        public string DetailText { get; internal set; } = string.Empty;

        public bool Ready { get; internal set; }

        public bool Flying { get; internal set; }

        /// <summary>Chasis por debajo del mínimo de servicio.</summary>
        public bool Damaged { get; internal set; }
    }

    /// <summary>Puesto avanzado visto desde el puente aéreo: zona de toma, distancia, amenaza y carga del próximo vuelo.</summary>
    public sealed class AirTargetRow
    {
        public string SectorId { get; internal set; } = string.Empty;

        /// <summary>"PN · PUENTE NORTE".</summary>
        public string Name { get; internal set; } = string.Empty;

        /// <summary>"ZONA DE TOMA IMPROVISADA · 16 KM EN LÍNEA RECTA · 5 MIN DE VUELO".</summary>
        public string RouteText { get; internal set; } = string.Empty;

        /// <summary>"POR TIERRA: 18 KM" o "AISLADO POR TIERRA DESDE HACE 3 H".</summary>
        public string GroundText { get; internal set; } = string.Empty;

        /// <summary>"FUEGO ANTIAÉREO: ATERRIZAJE 6 % · LANZAMIENTO 2 % · PRECISIÓN 80 %".</summary>
        public string ThreatText { get; internal set; } = string.Empty;

        /// <summary>"AUTONOMÍA 1.2 DÍAS · CON LO QUE VA EN CAMINO 2.4 DÍAS".</summary>
        public string AutonomyText { get; internal set; } = string.Empty;

        /// <summary>"PRÓXIMO VUELO: 4 PALÉS 7.62MM, 600 L DE COMBUSTIBLE" o el motivo.</summary>
        public string LoadText { get; internal set; } = string.Empty;

        /// <summary>Vuelos en curso al puesto y espera del puente automático.</summary>
        public string FlightsText { get; internal set; } = string.Empty;

        public double Cover { get; internal set; }

        public bool Isolated { get; internal set; }

        public bool Low { get; internal set; }

        public bool HasLanding { get; internal set; }

        public bool CanLand { get; internal set; }

        public bool CanDrop { get; internal set; }

        public string LandBlock { get; internal set; } = string.Empty;

        public string DropBlock { get; internal set; } = string.Empty;

        /// <summary>El puente automático no puede volar al puesto (motivo en <see cref="FlightsText"/>).</summary>
        public bool AutoHeld { get; internal set; }
    }

    /// <summary>Vuelo en curso del puente aéreo.</summary>
    public sealed class SortieRow
    {
        public int Number { get; internal set; }

        /// <summary>"VUELO 3 · HEL-01 · BC › PN · ATERRIZAJE".</summary>
        public string Title { get; internal set; } = string.Empty;

        /// <summary>"EN VUELO A PN · LLEGADA EN 3 MIN".</summary>
        public string PhaseText { get; internal set; } = string.Empty;

        public string CargoText { get; internal set; } = string.Empty;

        /// <summary>"FUEGO ANTIAÉREO 6 %" o la incidencia sufrida.</summary>
        public string RiskText { get; internal set; } = string.Empty;

        public double Progress { get; internal set; }

        public bool Hit { get; internal set; }

        public bool Auto { get; internal set; }
    }

    /// <summary>
    /// Puente aéreo (0.0.34): helicópteros, equipos de lanzamiento, política automática, puestos
    /// con zona de toma, amenaza y carga del próximo vuelo con sus motivos de bloqueo y vuelos en
    /// curso con fase y avance.
    /// </summary>
    public sealed class AirliftModel
    {
        private readonly List<AircraftRow> _aircraft = new List<AircraftRow>();
        private readonly List<AirTargetRow> _targets = new List<AirTargetRow>();
        private readonly List<SortieRow> _sorties = new List<SortieRow>();
        private int _shape = -1;
        private readonly RefreshGate _gate = new RefreshGate();

        /// <summary>Panel visible: helicóptero autorizado o en el parque y centro de convoyes en servicio.</summary>
        public bool Visible { get; private set; }

        public bool DropUnlocked { get; private set; }

        public bool Alert { get; private set; }

        /// <summary>"PUENTE AÉREO: 1 HELICÓPTERO LISTO DE 2 · 1 VUELO EN CURSO · EQUIPOS DE LANZAMIENTO 18/24".</summary>
        public string StatusText { get; private set; } = string.Empty;

        /// <summary>"PUENTE AÉREO AUTOMÁTICO: PUESTOS AISLADOS".</summary>
        public string PolicyText { get; private set; } = string.Empty;

        public AirPolicy Policy { get; private set; }

        /// <summary>"EQUIPOS DE LANZAMIENTO 18/24 · PRÓXIMO EN 2 H 10 MIN" o la autorización pendiente.</summary>
        public string RigsText { get; private set; } = string.Empty;

        /// <summary>"EN CAMPAÑA: 12 VUELOS · 9.4 T ENTREGADAS · 3 POSICIONES DISPERSAS · 2 IMPACTOS · 1 ABORTADO · 0 DERRIBADOS".</summary>
        public string SummaryText { get; private set; } = string.Empty;

        /// <summary>Sin helicópteros en el parque: cómo conseguirlos.</summary>
        public string EmptyText { get; private set; } = string.Empty;

        public IReadOnlyList<AircraftRow> Aircraft => _aircraft;

        public IReadOnlyList<AirTargetRow> Targets => _targets;

        public IReadOnlyList<SortieRow> Sorties => _sorties;

        public int StructureRevision { get; private set; }

        public void Refresh(GameManager game)
        {
            AirliftState air;
            FleetState fleet;
            ConvoyState convoys;
            RouteNetworkState network;
            EconomyState economy;
            if (game == null || !game.Context.Services.TryGet(out air) || !game.Context.Services.TryGet(out fleet) || !game.Context.Services.TryGet(out convoys)
                || !game.Context.Services.TryGet(out network) || !game.Context.Services.TryGet(out economy))
            {
                Visible = false;
                _gate.Reset();
                return;
            }

            SimulationContext context = game.Context;
            IUnlockQuery unlocks;
            bool authorized = context.Services.TryGet(out unlocks) && unlocks.IsUnlocked(AirliftState.Unlock);
            Visible = AirOps.IsActive(context) && (authorized || CountAircraft(fleet) > 0);
            if (!Visible)
            {
                _gate.Reset();
                return;
            }

            // Puerta de refresco (0.0.91): la firma común de la logística.
            _gate.Begin(game);
            LogisticsSignature.Add(_gate, game.Context);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            DockState dock;
            OutpostState outposts;
            context.Services.TryGet(out dock);
            context.Services.TryGet(out outposts);
            DropUnlocked = AirOps.DropUnlocked(context);
            Policy = air.Policy;
            BindShape(air, fleet, outposts);
            int ready = BindAircraft(air, fleet);
            bool alert = BindTargets(context, air, fleet, convoys, network, economy, dock, outposts, ready);
            BindSorties(air, fleet, network);
            Alert = alert;
            int total = _aircraft.Count;
            StatusText = "PUENTE AÉREO: " + (total == 0 ? "SIN HELICÓPTERO EN EL PARQUE" : ready + (ready == 1 ? " HELICÓPTERO LISTO DE " : " HELICÓPTEROS LISTOS DE ") + total)
                + " · " + air.Sorties.Count + (air.Sorties.Count == 1 ? " VUELO EN CURSO" : " VUELOS EN CURSO")
                + (DropUnlocked ? " · EQUIPOS DE LANZAMIENTO " + air.Rigs + "/" + AirliftState.MaxRigs : string.Empty);
            PolicyText = "PUENTE AÉREO AUTOMÁTICO: " + AirliftResults.PolicyLabel(air.Policy);
            RigsText = DropUnlocked
                ? "EQUIPOS DE LANZAMIENTO " + air.Rigs + "/" + AirliftState.MaxRigs + (air.Rigs < AirliftState.MaxRigs ? " · PRÓXIMO EN " + FleetSystem.Hours(AirliftState.RigMinutes - air.RigClock) : string.Empty)
                : "LANZAMIENTO SIN AUTORIZAR: " + F0(Math.Min(context.Counters.Get(LogisticsCounters.AirSorties), DropRequirement)) + "/" + F0(DropRequirement) + " VUELOS DEL PUENTE AÉREO";
            SummaryText = "EN CAMPAÑA: " + air.TotalSorties + (air.TotalSorties == 1 ? " VUELO" : " VUELOS") + " (" + air.AutoSorties + " AUTOMÁTICOS) · "
                + FleetSystem.Tonnes(air.TotalKg) + " ENTREGADAS · " + FleetSystem.L(air.TotalFuel) + " L EN VUELO · " + air.TotalScattered + " DE " + air.TotalDropped
                + " POSICIONES LANZADAS DISPERSAS · " + air.TotalHits + (air.TotalHits == 1 ? " IMPACTO" : " IMPACTOS") + " · " + air.TotalAborted
                + (air.TotalAborted == 1 ? " ATERRIZAJE ABORTADO" : " ATERRIZAJES ABORTADOS") + " · " + air.TotalLost + (air.TotalLost == 1 ? " DERRIBADO" : " DERRIBADOS");
            EmptyText = total > 0 ? string.Empty
                : authorized ? "SIN HELICÓPTEROS EN EL PARQUE: DÉ DE ALTA UN HELICÓPTERO DE CARGA EN EL PARQUE MÓVIL"
                : "HELICÓPTERO DE CARGA SIN AUTORIZAR";
        }

        /// <summary>Vuelos que exige la autorización del lanzamiento.</summary>
        public const double DropRequirement = 3;

        private static int CountAircraft(FleetState fleet)
        {
            int n = 0;
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                if (AirPlanner.IsAircraft(fleet.Units[i])) n++;
            }

            return n;
        }

        private void BindShape(AirliftState air, FleetState fleet, OutpostState outposts)
        {
            int a = CountAircraft(fleet);
            int t = 0;
            if (outposts != null)
            {
                for (int i = 0; i < outposts.Outposts.Count; i++)
                {
                    if (outposts.Outposts[i].Node != null) t++;
                }
            }

            int s = air.Sorties.Count;
            Resize(_aircraft, a);
            Resize(_targets, t);
            Resize(_sorties, s);
            int shape = a * 10000 + t * 100 + s;
            if (shape == _shape) return;
            _shape = shape;
            StructureRevision++;
        }

        private static void Resize<T>(List<T> list, int n) where T : new()
        {
            while (list.Count < n) list.Add(new T());
            if (list.Count > n) list.RemoveRange(n, list.Count - n);
        }

        private int BindAircraft(AirliftState air, FleetState fleet)
        {
            int row = 0, ready = 0;
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                FleetUnit u = fleet.Units[i];
                if (!AirPlanner.IsAircraft(u)) continue;
                AircraftRow r = _aircraft[row++];
                AirSortie s = air.Of(u.Serial);
                r.Serial = u.Serial;
                r.Callsign = u.Callsign;
                r.Ready = u.Ready && !u.Stationed;
                r.Flying = s != null;
                r.Damaged = u.Unserviceable;
                r.Fuel = u.FuelFraction;
                r.Condition = Math.Max(0, Math.Min(1, u.Condition));
                string state = AirPlanner.UnitState(air, u);
                r.StateText = state.Length > u.Callsign.Length ? state.Substring(u.Callsign.Length + 1) : state;
                r.DetailText = "DEPÓSITO " + FleetSystem.L(u.Fuel) + "/" + FleetSystem.L(u.TankLiters) + " L · AUTONOMÍA " + ConvoySystem.Km(u.RangeKm) + " KM · CHASIS "
                    + FleetSystem.Percent(u.Condition) + " · " + u.Trips + (u.Trips == 1 ? " SALIDA" : " SALIDAS");
                if (r.Ready) ready++;
            }

            return ready;
        }

        private bool BindTargets(SimulationContext context, AirliftState air, FleetState fleet, ConvoyState convoys, RouteNetworkState network, EconomyState economy,
            DockState dock, OutpostState outposts, int ready)
        {
            if (outposts == null) return false;
            GameCatalog catalog = air.Catalog;
            double factor = OutpostSystem.Factor(context);
            double threatFactor = AirPlanner.ThreatFactor(context, network);
            double scatter = AirPlanner.ScatterFactor(context);
            bool grounded = AirPlanner.Grounded(context);
            DayPhase phase = network.Phase;
            FleetUnit reference = null;
            for (int i = 0; i < fleet.Units.Count && reference == null; i++)
            {
                if (AirPlanner.IsAircraft(fleet.Units[i]) && fleet.Units[i].Ready && !fleet.Units[i].Stationed) reference = fleet.Units[i];
            }

            VehicleDefinition type = reference != null ? reference.Definition : AircraftType(catalog);
            bool alert = false;
            int row = 0;
            for (int i = 0; i < outposts.Outposts.Count; i++)
            {
                Outpost o = outposts.Outposts[i];
                RouteNodeDefinition node = o.Node;
                if (node == null) continue;
                AirTargetRow r = _targets[row++];
                SectorDefinition sector = o.Sector;
                r.SectorId = sector.Id;
                r.Name = sector.Callsign + " · " + sector.Name;
                double km = AirPlanner.DistanceKm(network, node);
                r.HasLanding = sector.Landing != LandingZone.None;
                r.RouteText = AirliftResults.LandingLabel(sector.Landing) + " · " + ConvoySystem.Km(km) + " KM EN LÍNEA RECTA"
                    + (type != null ? " · " + FleetSystem.Hours(AirPlanner.FlightMinutes(type, km)) + " DE VUELO" : string.Empty);
                OutpostLink link = network.Outpost(node);
                r.Isolated = link != null && link.Isolated;
                if (r.Isolated)
                {
                    r.GroundText = "AISLADO POR TIERRA" + (link.IsolatedSince >= 0 && network.Minute >= link.IsolatedSince
                        ? " DESDE HACE " + FleetSystem.Hours(network.Minute - link.IsolatedSince) : string.Empty);
                }
                else
                {
                    RoutePlan plan = RoutePlanner.Plan(network, network.Base, node, type != null ? type.SpeedKmh : 60);
                    r.GroundText = plan.Reachable ? "POR TIERRA: " + ConvoySystem.Km(plan.DistanceKm) + " KM" : "SIN RUTA TERRESTRE";
                }

                double land = AirPlanner.Threat(sector, AirMode.Land, phase, threatFactor);
                double drop = AirPlanner.Threat(sector, AirMode.Drop, phase, threatFactor);
                r.ThreatText = "FUEGO ANTIAÉREO AHORA: " + (r.HasLanding ? "ATERRIZAJE " + FleetSystem.Percent(land) + " · " : string.Empty) + "LANZAMIENTO "
                    + FleetSystem.Percent(drop) + " · PRECISIÓN DE LANZAMIENTO " + FleetSystem.Percent(AirPlanner.Accuracy(sector, phase, false, scatter));
                double autonomy = o.Autonomy(factor);
                r.Cover = AirPlanner.Cover(o, convoys, air, dock, factor);
                r.Low = autonomy < OutpostState.LowDays;
                r.AutonomyText = "AUTONOMÍA " + OutpostSystem.Days(autonomy) + (r.Cover > autonomy + 0.05 ? " · CON LO QUE VA EN CAMINO " + OutpostSystem.Days(r.Cover) : string.Empty);
                int inbound = air.InboundTo(node);
                string hold = air.AutoHold(node);
                r.AutoHeld = hold.Length > 0;
                r.FlightsText = (inbound > 0 ? inbound + (inbound == 1 ? " VUELO EN CAMINO" : " VUELOS EN CAMINO") : "SIN VUELOS EN CAMINO")
                    + (r.AutoHeld ? " · AUTOMÁTICO EN ESPERA: " + hold : string.Empty);
                r.LandBlock = grounded ? AirliftResults.Label(AirliftResult.Grounded) : Block(air, fleet, sector, AirMode.Land, km, ready);
                r.DropBlock = grounded ? AirliftResults.Label(AirliftResult.Grounded) : Block(air, fleet, sector, AirMode.Drop, km, ready);
                AirMode preview = r.HasLanding ? AirMode.Land : AirMode.Drop;
                string load = Preview(context, air, fleet, convoys, economy, dock, node, preview, reference, type);
                r.LoadText = load;
                if (load.StartsWith("PUESTO ", StringComparison.Ordinal) || load.StartsWith("BASE CENTRAL", StringComparison.Ordinal))
                {
                    if (r.LandBlock.Length == 0) r.LandBlock = load;
                    if (r.DropBlock.Length == 0) r.DropBlock = load;
                }

                r.CanLand = r.LandBlock.Length == 0;
                r.CanDrop = r.DropBlock.Length == 0;
                if ((r.Isolated && autonomy < AirliftState.AutoDays) || r.AutoHeld) alert = true;
            }

            return alert;
        }

        private static VehicleDefinition AircraftType(GameCatalog catalog)
        {
            for (int i = 0; i < catalog.Vehicles.Count; i++)
            {
                VehicleDefinition v = catalog.Vehicles[i];
                if (v.Airborne && v.Cargo == CargoRestriction.General) return v;
            }

            return null;
        }

        /// <summary>Motivo por el que no se puede ordenar el vuelo en el modo (vacío si se puede).</summary>
        private string Block(AirliftState air, FleetState fleet, SectorDefinition sector, AirMode mode, double km, int ready)
        {
            if (mode == AirMode.Land && sector.Landing == LandingZone.None) return "SIN ZONA DE TOMA: SOLO LANZAMIENTO";
            if (mode == AirMode.Drop)
            {
                if (!DropUnlocked) return "LANZAMIENTO SIN AUTORIZAR";
                if (air.Rigs < 1) return "SIN EQUIPOS DE LANZAMIENTO";
            }

            if (air.Sorties.Count >= AirliftState.MaxSorties) return AirliftResults.Label(AirliftResult.TooMany);
            FleetUnit unit;
            string detail;
            AirliftResult pick = AirPlanner.PickAircraft(fleet, air, 0, AirPlanner.RangeNeed(km), out unit, out detail);
            if (pick != AirliftResult.Done) return detail.Length > 0 ? detail : AirliftResults.Label(pick);
            return string.Empty;
        }

        private static string Preview(SimulationContext context, AirliftState air, FleetState fleet, ConvoyState convoys, EconomyState economy, DockState dock,
            RouteNodeDefinition node, AirMode mode, FleetUnit unit, VehicleDefinition type)
        {
            if (type == null) return "SIN HELICÓPTERO DE CARGA EN EL CATÁLOGO";
            int positions = mode == AirMode.Drop ? Math.Min(type.CargoSlots, Math.Max(0, air.Rigs)) : type.CargoSlots;
            if (mode == AirMode.Drop && positions == 0) positions = type.CargoSlots;
            bool needed;
            OutpostState outposts;
            context.Services.TryGet(out outposts);
            var loads = AirPlanner.Compose(air.Catalog, dock, convoys, air, fleet, economy.Base, node, OutpostSystem.Factor(context), positions, type.PayloadKg, out needed,
                outposts != null && node.Sector != null ? outposts.Of(node.Sector) : null);
            if (loads.Count > 0) return "PRÓXIMO VUELO (" + AirliftResults.ModeLabel(mode) + "): " + AirPlanner.CargoText(air.Catalog, loads);
            return needed ? "BASE CENTRAL SIN EXISTENCIAS DE LO QUE CONSUME EL PUESTO" : "PUESTO CUBIERTO PARA " + OutpostSystem.Days(AirliftState.TargetDays);
        }

        private void BindSorties(AirliftState air, FleetState fleet, RouteNetworkState network)
        {
            GameCatalog catalog = air.Catalog;
            for (int i = 0; i < air.Sorties.Count; i++)
            {
                AirSortie s = air.Sorties[i];
                SortieRow r = _sorties[i];
                FleetUnit unit = fleet.Unit(s.Serial);
                r.Number = s.Number;
                r.Auto = s.Auto;
                r.Hit = s.Hit;
                r.Title = s.Label + " · " + (unit != null ? unit.Callsign : "—") + " · BC › " + s.Sector.Callsign + " · " + AirliftResults.ModeLabel(s.Mode)
                    + (s.Auto ? " · AUTOMÁTICO" : string.Empty);
                double speed = unit != null && unit.Definition.SpeedKmh > 0 ? unit.Definition.SpeedKmh : 1;
                double flight = s.DistanceKm / speed * 60;
                switch (s.Phase)
                {
                    case AirPhase.Loading:
                        r.PhaseText = "CARGANDO EN BASE CENTRAL · DESPEGUE EN " + FleetSystem.Hours(s.PhaseMinutes);
                        r.Progress = 0;
                        break;
                    case AirPhase.Outbound:
                        r.PhaseText = "EN VUELO A " + s.Sector.Callsign + " · LLEGADA EN " + FleetSystem.Hours(s.LegKm / speed * 60);
                        r.Progress = s.DistanceKm > 1e-9 ? 0.45 * (1 - s.LegKm / s.DistanceKm) : 0.45;
                        break;
                    case AirPhase.OverTarget:
                        r.PhaseText = (s.Mode == AirMode.Drop ? "PASADA DE LANZAMIENTO SOBRE " : "DESCARGANDO EN ") + s.Sector.Callsign + " · " + FleetSystem.Hours(s.PhaseMinutes);
                        r.Progress = 0.45 + (s.HandlingMinutes > 1e-9 ? 0.1 * (1 - s.PhaseMinutes / s.HandlingMinutes) : 0.1);
                        break;
                    default:
                        r.PhaseText = (s.Aborted ? "ABORTADO, REGRESO A BASE CENTRAL" : "REGRESO A BASE CENTRAL") + " · LLEGADA EN " + FleetSystem.Hours(s.LegKm / speed * 60);
                        r.Progress = 0.55 + (s.DistanceKm > 1e-9 ? 0.45 * (1 - s.LegKm / s.DistanceKm) : 0.45);
                        break;
                }

                r.Progress = Math.Max(0, Math.Min(1, r.Progress));
                r.CargoText = s.Phase == AirPhase.Return
                    ? (s.Backload.Count > 0 ? "DE VUELTA: " + AirPlanner.CargoText(catalog, s.Backload) : "VACÍO")
                    : AirPlanner.CargoText(catalog, s.Cargo) + (s.Mode == AirMode.Drop ? " · " + s.Rigs + (s.Rigs == 1 ? " EQUIPO" : " EQUIPOS") : string.Empty);
                if (s.Hit) r.RiskText = "ALCANZADO POR FUEGO ANTIAÉREO · DAÑOS " + FleetSystem.Percent(s.Damage) + (s.Aborted ? " · ATERRIZAJE ABORTADO" : string.Empty);
                else if (s.Phase == AirPhase.Return && s.Mode == AirMode.Drop) r.RiskText = "LANZADO: " + s.Recovered + " DE " + (s.Recovered + s.Scattered) + " POSICIONES RECUPERADAS";
                else if (s.Phase == AirPhase.Return) r.RiskText = "ENTREGADO: " + FleetSystem.Tonnes(s.DeliveredKg);
                else r.RiskText = "FUEGO ANTIAÉREO PREVISTO " + FleetSystem.Percent(s.Threat) + " · " + ConvoySystem.Km(s.DistanceKm) + " KM, " + FleetSystem.Hours(flight) + " DE VUELO";
            }
        }

        /// <summary>Ordena un vuelo al puesto de la fila.</summary>
        public static LaunchAirliftCommand Launch(GameManager game, AirTargetRow row, AirMode mode)
        {
            if (game == null || row == null || game.State != GameState.Running) return null;
            if (mode == AirMode.Land ? !row.CanLand : !row.CanDrop) return null;
            var cmd = new LaunchAirliftCommand(row.SectorId, mode);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Pasa a la siguiente política: SOLO POR ORDEN → PUESTOS AISLADOS → AISLADOS Y EN RESERVA CRÍTICA.</summary>
        public static SetAirPolicyCommand CyclePolicy(GameManager game, AirliftModel model)
        {
            if (game == null || model == null || game.State != GameState.Running) return null;
            var next = (AirPolicy)(((int)model.Policy + 1) % 3);
            var cmd = new SetAirPolicyCommand(next);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>"PUENTE AÉREO: 1 VUELO EN CURSO · 2 HELICÓPTEROS LISTOS · AISLADOS: PN" (vacío sin puente aéreo).</summary>
        public static string DashboardText(GameManager game) => AddDashboardText(new TextComposer(), game).ToString();

        /// <summary>El mismo texto que <see cref="DashboardText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.91).</summary>
        public static TextComposer AddDashboardText(TextComposer into, GameManager game)
        {
            AirliftState air;
            FleetState fleet;
            RouteNetworkState network;
            if (game == null || !game.Context.Services.TryGet(out air) || !game.Context.Services.TryGet(out fleet) || !game.Context.Services.TryGet(out network)
                || !AirOps.IsActive(game.Context)) return into;
            int total = 0, ready = 0;
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                FleetUnit u = fleet.Units[i];
                if (!AirPlanner.IsAircraft(u)) continue;
                total++;
                if (u.Ready && !u.Stationed) ready++;
            }

            if (total == 0 && air.TotalSorties == 0) return into;
            into.Add("PUENTE AÉREO: ").Add(air.Sorties.Count).Add(air.Sorties.Count == 1 ? " VUELO EN CURSO · " : " VUELOS EN CURSO · ")
                .Add(ready).Add('/').Add(total).Add(" HELICÓPTEROS LISTOS");
            int mark = into.Length;
            into.Add(" · AISLADOS: ");
            int isolated = into.Length;
            for (int i = 0; i < network.Outposts.Count; i++)
            {
                if (!network.Outposts[i].Isolated) continue;
                if (into.Length > isolated) into.Add(", ");
                into.Add(network.Outposts[i].Node.Callsign);
            }

            if (into.Length == isolated) into.Truncate(mark);
            if (air.Policy != AirPolicy.Off) into.Add(" · AUTOMÁTICO");
            return into;
        }

        /// <summary>Alerta: algún puesto con el puente automático en espera o aislado con poca autonomía.</summary>
        public static bool DashboardAlert(GameManager game)
        {
            AirliftState air;
            OutpostState outposts;
            RouteNetworkState network;
            if (game == null || !game.Context.Services.TryGet(out air) || !game.Context.Services.TryGet(out outposts) || !game.Context.Services.TryGet(out network)
                || !AirOps.IsActive(game.Context)) return false;
            double factor = OutpostSystem.Factor(game.Context);
            for (int i = 0; i < outposts.Outposts.Count; i++)
            {
                Outpost o = outposts.Outposts[i];
                if (o.Node == null) continue;
                if (air.AutoHold(o.Node).Length > 0) return true;
                OutpostLink link = network.Outpost(o.Node);
                if (link != null && link.Isolated && o.Lines.Count > 0 && o.Autonomy(factor) < AirliftState.AutoDays && air.InboundTo(o.Node) == 0) return true;
            }

            return false;
        }

        private static string F0(double v) => v.ToString("0", CultureInfo.InvariantCulture);
    }
}
