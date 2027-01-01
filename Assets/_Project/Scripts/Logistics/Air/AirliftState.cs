using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Fleet;

namespace Retaguardia.Logistics.Air
{
    /// <summary>Forma de entrega de un vuelo del puente aéreo.</summary>
    public enum AirMode
    {
        /// <summary>Aterriza en la zona de toma del puesto y descarga; vuelven los palés vacíos.</summary>
        Land = 0,

        /// <summary>Lanza la carga en paracaídas sin aterrizar.</summary>
        Drop = 1,
    }

    /// <summary>Fase de un vuelo.</summary>
    public enum AirPhase
    {
        /// <summary>Carga y preparación en el helipuerto de Base Central.</summary>
        Loading = 0,

        /// <summary>En vuelo hacia el puesto.</summary>
        Outbound = 1,

        /// <summary>Sobre el puesto: descarga en tierra o pasada de lanzamiento.</summary>
        OverTarget = 2,

        /// <summary>De regreso a Base Central.</summary>
        Return = 3,
    }

    /// <summary>Política del puente aéreo automático.</summary>
    public enum AirPolicy
    {
        /// <summary>Solo vuelos ordenados por el mando.</summary>
        Off = 0,

        /// <summary>Vuela a los puestos aislados por tierra con poca autonomía.</summary>
        Isolated = 1,

        /// <summary>Además, a los puestos con menos de un día de autonomía sin convoy en camino.</summary>
        Critical = 2,
    }

    /// <summary>Vuelo del puente aéreo: un helicóptero de Base Central a un puesto avanzado y vuelta.</summary>
    public sealed class AirSortie : ICargoCarrier
    {
        internal AirSortie(int number, int serial, RouteNodeDefinition target, AirMode mode, bool auto)
        {
            Number = number;
            Serial = serial;
            Target = target;
            Mode = mode;
            Auto = auto;
        }

        public int Number { get; }

        /// <summary>Número de serie del helicóptero.</summary>
        public int Serial { get; }

        /// <summary>Nudo del puesto avanzado de destino.</summary>
        public RouteNodeDefinition Target { get; }

        public SectorDefinition Sector => Target.Sector;

        public AirMode Mode { get; }

        /// <summary>Lo despachó el puente aéreo automático.</summary>
        public bool Auto { get; }

        public AirPhase Phase { get; internal set; }

        /// <summary>Minutos que quedan de la fase de carga o de la fase sobre el puesto.</summary>
        public double PhaseMinutes { get; internal set; }

        /// <summary>Distancia en línea recta de Base Central al puesto (km).</summary>
        public double DistanceKm { get; internal set; }

        /// <summary>Kilómetros que quedan del tramo de vuelo en curso.</summary>
        public double LegKm { get; internal set; }

        /// <summary>Kilómetros volados.</summary>
        public double Km { get; internal set; }

        /// <summary>Litros consumidos en vuelo.</summary>
        public double Fuel { get; internal set; }

        /// <summary>Masa a bordo (carga y tara) a la ida.</summary>
        public double LoadKg { get; internal set; }

        /// <summary>Masa a bordo a la vuelta (carga devuelta y palés vacíos).</summary>
        public double BackKg { get; internal set; }

        /// <summary>Posiciones de carga ocupadas a la ida.</summary>
        public int Positions { get; internal set; }

        /// <summary>Minutos de descarga en tierra o de pasada de lanzamiento.</summary>
        public double HandlingMinutes { get; internal set; }

        /// <summary>Equipos de lanzamiento a bordo (uno por posición en un lanzamiento).</summary>
        public int Rigs { get; internal set; }

        public List<ConvoyLoad> Cargo { get; } = new List<ConvoyLoad>();

        /// <summary>Lo que vuelve: carga no entregada y palés vacíos.</summary>
        public List<ConvoyLoad> Backload { get; } = new List<ConvoyLoad>();

        /// <summary>Carga perdida: dispersa en el lanzamiento o con el aparato derribado.</summary>
        public List<ConvoyLoad> Lost { get; } = new List<ConvoyLoad>();

        public long Dispatched { get; internal set; }

        public long Arrived { get; internal set; } = -1;

        /// <summary>Alcanzado por fuego antiaéreo sobre el puesto.</summary>
        public bool Hit { get; internal set; }

        /// <summary>Daño de chasis recibido.</summary>
        public double Damage { get; internal set; }

        /// <summary>Aterrizaje abortado: regresa con la carga.</summary>
        public bool Aborted { get; internal set; }

        /// <summary>Probabilidad de fuego antiaéreo calculada al despachar.</summary>
        public double Threat { get; internal set; }

        public double DeliveredBoxes { get; internal set; }

        public double DeliveredFuel { get; internal set; }

        public double DeliveredParts { get; internal set; }

        public double DeliveredKg { get; internal set; }

        /// <summary>Posiciones lanzadas que recuperó la guarnición.</summary>
        public int Recovered { get; internal set; }

        /// <summary>Posiciones lanzadas que se dispersaron.</summary>
        public int Scattered { get; internal set; }

        public string Label => AirliftState.SortiePrefix + Number;

        /// <summary>Lo que va a bordo: la carga de ida hasta la toma o la pasada y la de vuelta después.</summary>
        public List<ConvoyLoad> Aboard => Phase == AirPhase.Return ? Backload : Cargo;

        /// <summary>El vuelo aún no ha entregado: su carga cuenta como en camino.</summary>
        public bool Inbound => Phase == AirPhase.Loading || Phase == AirPhase.Outbound || Phase == AirPhase.OverTarget;

        public bool Flying => Phase == AirPhase.Outbound || Phase == AirPhase.Return;
    }

    /// <summary>
    /// Puente aéreo (0.0.34): vuelos de helicóptero de Base Central a los puestos avanzados en
    /// línea recta, sin depender de la red viaria, con aterrizaje en la zona de toma o lanzamiento
    /// en paracaídas; equipos de lanzamiento, política automática y registro.
    /// </summary>
    public sealed class AirliftState : ISaveParticipant, IStateHashContributor, IRestoreFinalizer, IIntegrityParticipant
    {
        public const string Callsign = "PUENTE AÉREO";

        /// <summary>Autorización del helicóptero de carga: habilita el puente aéreo.</summary>
        public const string Unlock = "unl.fleet.air";

        /// <summary>Autorización del lanzamiento en paracaídas.</summary>
        public const string DropUnlock = "unl.airdrop";

        public const string SortiePrefix = "VUELO ";

        public const string RandomStream = "log.air";

        /// <summary>Vuelos simultáneos como máximo.</summary>
        public const int MaxSorties = 4;

        /// <summary>Minutos de preparación del vuelo antes de la carga.</summary>
        public const double FormMinutes = 10;

        /// <summary>Minutos mínimos en tierra sobre una zona de toma.</summary>
        public const double LandMinutes = 4;

        /// <summary>Factor de tiempo en tierra y de exposición de una zona de toma improvisada.</summary>
        public const double FieldFactor = 1.5;

        /// <summary>Minutos de la pasada de lanzamiento.</summary>
        public const double DropMinutes = 3;

        /// <summary>Exposición al fuego antiaéreo de un lanzamiento respecto a un aterrizaje.</summary>
        public const double DropThreatFactor = 0.5;

        /// <summary>Exposición de noche (sin luz, el tirador no ve el aparato).</summary>
        public const double NightThreatFactor = 0.6;

        /// <summary>Exposición al alba y al anochecer.</summary>
        public const double TwilightThreatFactor = 0.8;

        /// <summary>De noche la carga lanzada se dispersa el doble.</summary>
        public const double NightScatterFactor = 2;

        /// <summary>Precisión que pierde un lanzamiento bajo fuego.</summary>
        public const double HitScatter = 0.25;

        public const double MinDamage = 0.08;

        public const double MaxDamage = 0.30;

        /// <summary>Probabilidad de derribo de un aparato alcanzado.</summary>
        public const double DownChance = 0.1;

        /// <summary>Días de consumo que compone un vuelo según necesidad.</summary>
        public const double TargetDays = 3;

        /// <summary>Autonomía (con lo que va en camino) bajo la que vuela el puente automático a un puesto aislado.</summary>
        public const double AutoDays = 1.5;

        /// <summary>Minutos entre vuelos automáticos al mismo puesto.</summary>
        public const int AutoCooldownMinutes = 60;

        /// <summary>Minutos entre evaluaciones del puente automático.</summary>
        public const int AutoEvaluateMinutes = 5;

        /// <summary>Equipos de lanzamiento que entrega el Alto Mando con la autorización (y tope).</summary>
        public const int MaxRigs = 24;

        /// <summary>Minutos por equipo de lanzamiento repuesto por el Alto Mando.</summary>
        public const int RigMinutes = 180;

        /// <summary>Gasóleo que el puente aéreo deja siempre en Base Central (L); la mitad del depósito inicial (0.0.40).</summary>
        public const double BaseFuelReserve = 200;

        /// <summary>Litros de un bidón: el combustible por aire va en bidones de 20 L (0.0.40).</summary>
        public const double FuelStep = 20;

        public const int ReportMinutes = 720;

        private readonly List<AirSortie> _sorties = new List<AirSortie>(MaxSorties);
        private readonly long[] _lastAuto;
        private readonly string[] _autoHold;

        public AirliftState(GameCatalog catalog)
        {
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _lastAuto = new long[catalog.RouteNodes.Count];
            _autoHold = new string[catalog.RouteNodes.Count];
            for (int i = 0; i < _lastAuto.Length; i++)
            {
                _lastAuto[i] = -1;
                _autoHold[i] = string.Empty;
            }

            for (int i = 0; i < catalog.Vehicles.Count; i++) HasAircraftType |= catalog.Vehicles[i].Airborne && catalog.Vehicles[i].Cargo == CargoRestriction.General;
        }

        public GameCatalog Catalog { get; }

        /// <summary>El catálogo tiene algún helicóptero de carga.</summary>
        public bool HasAircraftType { get; }

        public IReadOnlyList<AirSortie> Sorties => _sorties;

        /// <summary>Libro de custodia de la carga aerotransportada (0.0.89).</summary>
        public CargoCustody Custody { get; } = new CargoCustody();

        public string IntegrityKey => "log.air";

        private static readonly string Word = SortiePrefix.TrimEnd();

        private readonly HashSet<int> _inspected = new HashSet<int>();

        /// <summary>Inspección (0.0.89): carga a bordo positiva, magnitudes de cada vuelo, un aparato por vuelo y el cuadre de custodia.</summary>
        public void Inspect(IntegrityInspection inspection)
        {
            _inspected.Clear();
            for (int i = 0; i < _sorties.Count; i++)
            {
                AirSortie s = _sorties[i];
                int n = s.Number;
                List<ConvoyLoad> aboard = s.Aboard;
                for (int k = 0; k < aboard.Count; k++) inspection.Positive(new IntegrityLabel(Word, n, "CARGA"), aboard[k].Amount);
                inspection.NonNegative(new IntegrityLabel(Word, n, "MASA"), s.LoadKg);
                inspection.NonNegative(new IntegrityLabel(Word, n, "MASA DE VUELTA"), s.BackKg);
                inspection.NonNegative(new IntegrityLabel(Word, n, "KM"), s.Km);
                inspection.NonNegative(new IntegrityLabel(Word, n, "TRAMO"), s.LegKm);
                inspection.NonNegative(new IntegrityLabel(Word, n, "QUEROSENO"), s.Fuel);
                inspection.NonNegative(new IntegrityLabel(Word, n, "MANIOBRA"), s.PhaseMinutes);
                inspection.Within(new IntegrityLabel(Word, n, "AMENAZA"), s.Threat, 0, 1);
                inspection.That(new IntegrityLabel("APARATO", s.Serial, "EN VUELO"), _inspected.Add(s.Serial), "ASIGNADO A DOS VUELOS");
            }

            inspection.Within("EQUIPOS DE LANZAMIENTO", Rigs, 0, MaxRigs);
            inspection.NonNegative("KG TRANSPORTADOS", TotalKg);
            Custody.Inspect(inspection, "PUENTE AÉREO", Catalog.Items, _sorties);
        }

        public long Minute { get; internal set; }

        public int NextNumber { get; internal set; } = 1;

        public AirPolicy Policy { get; internal set; }

        /// <summary>Equipos de lanzamiento en Base Central.</summary>
        public int Rigs { get; internal set; }

        /// <summary>El Alto Mando ya entregó la dotación de equipos de lanzamiento.</summary>
        public bool RigsIssued { get; internal set; }

        /// <summary>Minutos acumulados hacia el próximo equipo repuesto.</summary>
        public int RigClock { get; internal set; }

        public int TotalSorties { get; internal set; }

        public int AutoSorties { get; internal set; }

        public double TotalKg { get; internal set; }

        public double TotalFuel { get; internal set; }

        public double TotalKm { get; internal set; }

        public int TotalDropped { get; internal set; }

        public int TotalScattered { get; internal set; }

        public int TotalHits { get; internal set; }

        public int TotalAborted { get; internal set; }

        public int TotalLost { get; internal set; }

        public int PeriodSorties { get; internal set; }

        public double PeriodKg { get; internal set; }

        public int Revision { get; private set; }

        internal void Touch() => Revision++;

        public AirSortie Find(int number)
        {
            for (int i = 0; i < _sorties.Count; i++)
            {
                if (_sorties[i].Number == number) return _sorties[i];
            }

            return null;
        }

        /// <summary>Vuelo del helicóptero (null si no vuela).</summary>
        public AirSortie Of(int serial)
        {
            for (int i = 0; i < _sorties.Count; i++)
            {
                if (_sorties[i].Serial == serial) return _sorties[i];
            }

            return null;
        }

        /// <summary>Vuelos que aún no han entregado en el puesto.</summary>
        public int InboundTo(RouteNodeDefinition target)
        {
            int n = 0;
            for (int i = 0; i < _sorties.Count; i++)
            {
                if (_sorties[i].Target == target && _sorties[i].Inbound) n++;
            }

            return n;
        }

        /// <summary>Último minuto de vuelo automático al puesto (−1 si ninguno).</summary>
        public long LastAuto(RouteNodeDefinition node) => node != null ? _lastAuto[node.Index] : -1;

        /// <summary>Motivo por el que el puente automático no puede volar al puesto (vacío si no espera).</summary>
        public string AutoHold(RouteNodeDefinition node) => node != null ? _autoHold[node.Index] : string.Empty;

        internal void SetLastAuto(RouteNodeDefinition node, long minute) => _lastAuto[node.Index] = minute;

        internal void SetAutoHold(RouteNodeDefinition node, string reason) => _autoHold[node.Index] = reason ?? string.Empty;

        internal AirSortie Open(int serial, RouteNodeDefinition target, AirMode mode, bool auto)
        {
            var s = new AirSortie(NextNumber++, serial, target, mode, auto);
            s.Dispatched = Minute;
            _sorties.Add(s);
            Touch();
            return s;
        }

        internal void Close(AirSortie sortie)
        {
            _sorties.Remove(sortie);
            Touch();
        }

        public string SaveKey => "log.air";

        public JsonObject CaptureState()
        {
            ItemCatalog items = Catalog.Items;
            var root = new JsonObject();
            root.Set("minute", Minute);
            root.Set("next", NextNumber);
            root.Set("policy", (int)Policy);
            root.Set("rigs", Rigs);
            root.Set("rigsIssued", RigsIssued);
            root.Set("rigClock", RigClock);
            root.Set("sorties", TotalSorties);
            root.Set("auto", AutoSorties);
            root.Set("kg", TotalKg);
            root.Set("fuel", TotalFuel);
            root.Set("km", TotalKm);
            root.Set("dropped", TotalDropped);
            root.Set("scattered", TotalScattered);
            root.Set("hits", TotalHits);
            root.Set("aborted", TotalAborted);
            root.Set("lost", TotalLost);
            root.Set("periodSorties", PeriodSorties);
            root.Set("periodKg", PeriodKg);
            var nodes = new JsonArray();
            for (int i = 0; i < _lastAuto.Length; i++)
            {
                if (_lastAuto[i] < 0 && _autoHold[i].Length == 0) continue;
                nodes.Add(new JsonObject().Set("node", Catalog.RouteNodes[i].Id).Set("last", _lastAuto[i]).Set("hold", _autoHold[i]));
            }

            root.Set("nodes", nodes);
            root.Set("custody", Custody.Capture(Catalog.Items));
            var list = new JsonArray();
            for (int i = 0; i < _sorties.Count; i++)
            {
                AirSortie s = _sorties[i];
                var o = new JsonObject();
                o.Set("number", s.Number);
                o.Set("serial", s.Serial);
                o.Set("target", s.Target.Id);
                o.Set("mode", (int)s.Mode);
                o.Set("auto", s.Auto);
                o.Set("phase", (int)s.Phase);
                o.Set("phaseMinutes", s.PhaseMinutes);
                o.Set("distance", s.DistanceKm);
                o.Set("leg", s.LegKm);
                o.Set("km", s.Km);
                o.Set("fuel", s.Fuel);
                o.Set("loadKg", s.LoadKg);
                o.Set("backKg", s.BackKg);
                o.Set("positions", s.Positions);
                o.Set("handling", s.HandlingMinutes);
                o.Set("rigs", s.Rigs);
                o.Set("dispatched", s.Dispatched);
                o.Set("arrived", s.Arrived);
                o.Set("hit", s.Hit);
                o.Set("damage", s.Damage);
                o.Set("aborted", s.Aborted);
                o.Set("threat", s.Threat);
                o.Set("boxes", s.DeliveredBoxes);
                o.Set("liters", s.DeliveredFuel);
                o.Set("parts", s.DeliveredParts);
                o.Set("deliveredKg", s.DeliveredKg);
                o.Set("recovered", s.Recovered);
                o.Set("scatteredPos", s.Scattered);
                o.Set("cargo", Loads(items, s.Cargo));
                o.Set("backload", Loads(items, s.Backload));
                o.Set("lostCargo", Loads(items, s.Lost));
                list.Add(o);
            }

            root.Set("list", list);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            _sorties.Clear();
            for (int i = 0; i < _lastAuto.Length; i++)
            {
                _lastAuto[i] = -1;
                _autoHold[i] = string.Empty;
            }

            Minute = Math.Max(0, state.GetLong("minute", 0));
            NextNumber = Math.Max(1, state.GetInt("next", 1));
            int policy = state.GetInt("policy", 0);
            Policy = policy >= (int)AirPolicy.Off && policy <= (int)AirPolicy.Critical ? (AirPolicy)policy : AirPolicy.Off;
            Rigs = Math.Max(0, Math.Min(MaxRigs, state.GetInt("rigs", 0)));
            RigsIssued = state.GetBool("rigsIssued", false);
            RigClock = Math.Max(0, Math.Min(RigMinutes, state.GetInt("rigClock", 0)));
            TotalSorties = Math.Max(0, state.GetInt("sorties", 0));
            AutoSorties = Math.Max(0, state.GetInt("auto", 0));
            TotalKg = Positive(state.GetDouble("kg", 0));
            TotalFuel = Positive(state.GetDouble("fuel", 0));
            TotalKm = Positive(state.GetDouble("km", 0));
            TotalDropped = Math.Max(0, state.GetInt("dropped", 0));
            TotalScattered = Math.Max(0, state.GetInt("scattered", 0));
            TotalHits = Math.Max(0, state.GetInt("hits", 0));
            TotalAborted = Math.Max(0, state.GetInt("aborted", 0));
            TotalLost = Math.Max(0, state.GetInt("lost", 0));
            PeriodSorties = Math.Max(0, state.GetInt("periodSorties", 0));
            PeriodKg = Positive(state.GetDouble("periodKg", 0));
            JsonArray nodes = state.GetArray("nodes", true);
            for (int i = 0; i < nodes.Count; i++)
            {
                JsonObject o = nodes[i].AsObject();
                RouteNodeDefinition node;
                if (!Catalog.RouteNodes.TryGet(o.GetString("node", string.Empty), out node)) continue;
                _lastAuto[node.Index] = Math.Max(-1, o.GetLong("last", -1));
                _autoHold[node.Index] = o.GetString("hold", string.Empty);
            }

            JsonArray list = state.GetArray("list", true);
            for (int i = 0; i < list.Count && _sorties.Count < MaxSorties; i++)
            {
                JsonObject o = list[i].AsObject();
                int number = o.GetInt("number", 0);
                int serial = o.GetInt("serial", 0);
                RouteNodeDefinition target;
                Catalog.RouteNodes.TryGet(o.GetString("target", string.Empty), out target);
                int mode = o.GetInt("mode", 0);
                int phase = o.GetInt("phase", 0);
                if (number <= 0 || serial <= 0 || target == null || target.Kind != RouteNodeKind.Outpost || target.Sector == null || Find(number) != null
                    || Of(serial) != null || mode < 0 || mode > (int)AirMode.Drop || phase < 0 || phase > (int)AirPhase.Return)
                {
                    context.Warn("VUELO DEL PUENTE AÉREO NO VÁLIDO DESCARTADO: " + number);
                    continue;
                }

                var s = new AirSortie(number, serial, target, (AirMode)mode, o.GetBool("auto", false));
                s.Phase = (AirPhase)phase;
                s.PhaseMinutes = Positive(o.GetDouble("phaseMinutes", 0));
                s.DistanceKm = Positive(o.GetDouble("distance", 0));
                s.LegKm = Positive(o.GetDouble("leg", 0));
                s.Km = Positive(o.GetDouble("km", 0));
                s.Fuel = Positive(o.GetDouble("fuel", 0));
                s.LoadKg = Positive(o.GetDouble("loadKg", 0));
                s.BackKg = Positive(o.GetDouble("backKg", 0));
                s.Positions = Math.Max(0, o.GetInt("positions", 0));
                s.HandlingMinutes = Positive(o.GetDouble("handling", 0));
                s.Rigs = Math.Max(0, o.GetInt("rigs", 0));
                s.Dispatched = Math.Max(0, o.GetLong("dispatched", 0));
                s.Arrived = Math.Max(-1, o.GetLong("arrived", -1));
                s.Hit = o.GetBool("hit", false);
                s.Damage = Positive(o.GetDouble("damage", 0));
                s.Aborted = o.GetBool("aborted", false);
                s.Threat = Math.Min(1, Positive(o.GetDouble("threat", 0)));
                s.DeliveredBoxes = Positive(o.GetDouble("boxes", 0));
                s.DeliveredFuel = Positive(o.GetDouble("liters", 0));
                s.DeliveredParts = Positive(o.GetDouble("parts", 0));
                s.DeliveredKg = Positive(o.GetDouble("deliveredKg", 0));
                s.Recovered = Math.Max(0, o.GetInt("recovered", 0));
                s.Scattered = Math.Max(0, o.GetInt("scatteredPos", 0));
                ReadLoads(o.GetArray("cargo", true), s.Cargo, context);
                ReadLoads(o.GetArray("backload", true), s.Backload, context);
                ReadLoads(o.GetArray("lostCargo", true), s.Lost, context);
                _sorties.Add(s);
                NextNumber = Math.Max(NextNumber, number + 1);
            }

            if (state.Has("custody")) Custody.Restore(state.GetObject("custody"), Catalog.Items);
            else Custody.Seed(_sorties);
            Revision++;
        }

        /// <summary>
        /// Comprueba los helicópteros de los vuelos restaurados (siguen asignados a su vuelo) y
        /// devuelve al parque los que quedaron asignados a un vuelo que no se restauró.
        /// </summary>
        public void OnRestoreCompleted(RestoreContext context)
        {
            FleetState fleet;
            if (!context.Simulation.Services.TryGet(out fleet)) return;
            for (int i = _sorties.Count - 1; i >= 0; i--)
            {
                AirSortie s = _sorties[i];
                FleetUnit unit = fleet.Unit(s.Serial);
                if (unit != null && unit.Definition.Airborne && unit.Status == FleetUnitStatus.Assigned && unit.Assignment == s.Label) continue;
                context.Warn(s.Label + " SIN SU HELICÓPTERO EN EL PARQUE: VUELO ANULADO");
                _sorties.RemoveAt(i);
            }

            for (int i = 0; i < fleet.Units.Count; i++)
            {
                FleetUnit unit = fleet.Units[i];
                if (unit.Status != FleetUnitStatus.Assigned || !unit.Assignment.StartsWith(SortiePrefix, StringComparison.Ordinal) || Of(unit.Serial) != null) continue;
                context.Warn(unit.Callsign + " ASIGNADO A UN VUELO INEXISTENTE: VUELVE AL PARQUE");
                fleet.Release(unit, false);
            }

            Revision++;
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Minute).Add(NextNumber).Add((int)Policy).Add(Rigs).Add(RigsIssued).Add(RigClock).Add(TotalSorties).Add(AutoSorties).Add(TotalKg)
                .Add(TotalFuel).Add(TotalKm).Add(TotalDropped).Add(TotalScattered).Add(TotalHits).Add(TotalAborted).Add(TotalLost).Add(PeriodSorties).Add(PeriodKg);
            for (int i = 0; i < _lastAuto.Length; i++) hasher.Add(_lastAuto[i]).Add(_autoHold[i]);
            hasher.Add(_sorties.Count);
            for (int i = 0; i < _sorties.Count; i++)
            {
                AirSortie s = _sorties[i];
                hasher.Add(s.Number).Add(s.Serial).Add(s.Target.Id).Add((int)s.Mode).Add(s.Auto).Add((int)s.Phase).Add(s.PhaseMinutes).Add(s.DistanceKm)
                    .Add(s.LegKm).Add(s.Km).Add(s.Fuel).Add(s.LoadKg).Add(s.BackKg).Add(s.Positions).Add(s.HandlingMinutes).Add(s.Rigs).Add(s.Dispatched)
                    .Add(s.Arrived).Add(s.Hit).Add(s.Damage).Add(s.Aborted).Add(s.Threat).Add(s.DeliveredBoxes).Add(s.DeliveredFuel).Add(s.DeliveredParts)
                    .Add(s.DeliveredKg).Add(s.Recovered).Add(s.Scattered);
                Hash(hasher, s.Cargo);
                Hash(hasher, s.Backload);
                Hash(hasher, s.Lost);
            }

            Custody.WriteStateHash(hasher);
        }

        private static void Hash(StateHasher hasher, List<ConvoyLoad> loads)
        {
            hasher.Add(loads.Count);
            for (int i = 0; i < loads.Count; i++) hasher.Add(loads[i].Item.Index).Add(loads[i].Amount);
        }

        private static JsonArray Loads(ItemCatalog items, List<ConvoyLoad> loads)
        {
            var array = new JsonArray();
            for (int i = 0; i < loads.Count; i++) array.Add(new JsonObject().Set("item", items[loads[i].Item].Id).Set("amount", loads[i].Amount));
            return array;
        }

        private void ReadLoads(JsonArray array, List<ConvoyLoad> into, RestoreContext context)
        {
            for (int i = 0; i < array.Count; i++)
            {
                JsonObject o = array[i].AsObject();
                ItemId item;
                string key = o.GetString("item", string.Empty);
                if (!Catalog.Items.TryGet(key, out item))
                {
                    context.Warn("CARGA AÉREA DE ARTÍCULO RETIRADO DEL CATÁLOGO DESCARTADA: " + key);
                    continue;
                }

                double amount = Positive(o.GetDouble("amount", 0));
                if (amount > 0) into.Add(new ConvoyLoad(item, amount));
            }
        }

        private static double Positive(double value) => double.IsNaN(value) || double.IsInfinity(value) ? 0 : Math.Max(0, value);
    }
}
