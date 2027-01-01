using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Map;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Logistics.Air
{
    /// <summary>
    /// Puente aéreo (0.0.34). Cada minuto de campaña:
    /// <list type="bullet">
    /// <item>los vuelos cargan en Base Central, vuelan en línea recta al puesto (consumo y desgaste
    /// del helicóptero), pasan sobre él (descarga en tierra o pasada de lanzamiento) y regresan;</item>
    /// <item>al llegar sobre el puesto, fuego antiaéreo según la amenaza del sector, el modo, la
    /// zona de toma y la fase del día: daño de chasis, aterrizaje abortado o aparato derribado;</item>
    /// <item>el lanzamiento entrega cada posición si la guarnición la recupera (precisión del sector,
    /// peor de noche y bajo fuego); el aterrizaje descarga como un convoy y trae los palés vacíos;</item>
    /// <item>el Alto Mando repone un equipo de lanzamiento cada 3 h hasta 24;</item>
    /// <item>el puente automático vuela a los puestos aislados o en reserva crítica según la política;</item>
    /// <item>cada 12 h, PARTE DEL PUENTE AÉREO si hubo vuelos.</item>
    /// </list>
    /// </summary>
    public sealed class AirliftSystem : SimulationSystemBase
    {
        public const string SystemId = "log.air";

        private AirliftState _state;
        private FleetState _fleet;
        private ConvoyState _convoys;
        private RouteNetworkState _network;
        private EconomyState _economy;
        private DockState _dock;
        private OutpostState _outposts;
        private double _fuelFactor = 1;
        private double _wearFactor = 1;
        private readonly List<AirSortie> _active = new List<AirSortie>(AirliftState.MaxSorties);
        private readonly List<Outpost> _due = new List<Outpost>();
        private readonly List<double> _dueCover = new List<double>();

        /// <summary>Motivo de espera del automático (0.0.90): se compone aquí y solo crea la cadena si cambia.</summary>
        private readonly TextComposer _hold = new TextComposer();

        /// <summary>
        /// Último motivo de vuelo automático por nodo (0.0.90): mientras el lanzamiento no sale se pide
        /// en cada evaluación con el mismo texto; se compone en <see cref="_hold"/> y solo crea la cadena si cambia.
        /// </summary>
        private string[] _reasons;

        public override string Id => SystemId;

        public override string DisplayName => "PUENTE AÉREO";

        public override SimulationPhase Phase => SimulationPhase.Logistics;

        public override int Order => 12;

        protected override string Callsign => AirliftState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<AirliftState>();
            _fleet = Context.Services.Get<FleetState>();
            _convoys = Context.Services.Get<ConvoyState>();
            _network = Context.Services.Get<RouteNetworkState>();
            _economy = Context.Services.Get<EconomyState>();
            Context.Services.TryGet(out _dock);
            Context.Services.TryGet(out _outposts);
            _reasons = new string[_state.Catalog.RouteNodes.Count];
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!AirOps.IsActive(Context)) return;
            _state.Minute++;
            Rigs();
            if (_state.Sorties.Count > 0)
            {
                _fuelFactor = Math.Max(0, Context.Modifiers.Factor(StatKeys.AirliftFuelUse));
                _wearFactor = Math.Max(0, Context.Modifiers.Factor(StatKeys.FleetWear));
                _active.Clear();
                for (int i = 0; i < _state.Sorties.Count; i++) _active.Add(_state.Sorties[i]);
                for (int i = 0; i < _active.Count; i++) Step(_active[i]);
            }

            if (_state.Policy != AirPolicy.Off && _state.Minute % AirliftState.AutoEvaluateMinutes == 0) Auto();
            if (_state.Minute % AirliftState.ReportMinutes == 0 && _state.PeriodSorties > 0) PeriodicReport();
        }

        private void Rigs()
        {
            if (!_state.RigsIssued)
            {
                if (!AirOps.DropUnlocked(Context)) return;
                _state.RigsIssued = true;
                _state.Rigs = AirliftState.MaxRigs;
                _state.RigClock = 0;
                _state.Touch();
                Report(LogChannel.Logistics, Precedence.Routine, "EL ALTO MANDO ENTREGA " + AirliftState.MaxRigs + " EQUIPOS DE LANZAMIENTO EN BASE CENTRAL: UNO POR POSICIÓN DE CARGA LANZADA. REPOSICIÓN DE UN EQUIPO CADA "
                    + FleetSystem.Hours(AirliftState.RigMinutes) + " HASTA " + AirliftState.MaxRigs);
                return;
            }

            if (_state.Rigs >= AirliftState.MaxRigs)
            {
                _state.RigClock = 0;
                return;
            }

            _state.RigClock++;
            if (_state.RigClock < AirliftState.RigMinutes) return;
            _state.RigClock = 0;
            _state.Rigs++;
            _state.Touch();
        }

        private void Step(AirSortie s)
        {
            switch (s.Phase)
            {
                case AirPhase.Loading:
                    s.PhaseMinutes = Math.Max(0, s.PhaseMinutes - 1);
                    if (s.PhaseMinutes > 1e-9) break;
                    s.Phase = AirPhase.Outbound;
                    s.LegKm = s.DistanceKm;
                    _state.Touch();
                    if (s.LegKm <= 1e-9) ArriveOver(s);
                    break;
                case AirPhase.OverTarget:
                    s.PhaseMinutes = Math.Max(0, s.PhaseMinutes - 1);
                    if (s.PhaseMinutes > 1e-9) break;
                    if (s.Mode == AirMode.Drop) Drop(s);
                    else Land(s);
                    StartReturn(s);
                    break;
                default:
                    Fly(s);
                    break;
            }
        }

        private void Fly(AirSortie s)
        {
            FleetUnit unit = _fleet.Unit(s.Serial);
            if (unit == null)
            {
                _state.Close(s);
                Report(LogChannel.Logistics, Precedence.Priority, s.Label + " ANULADO: HELICÓPTERO FUERA DEL PARQUE");
                return;
            }

            VehicleDefinition def = unit.Definition;
            double km = Math.Min(s.LegKm, def.SpeedKmh / 60.0);
            if (km > 0)
            {
                double load = def.PayloadKg > 1e-9 ? Math.Max(0, Math.Min(1, (s.Phase == AirPhase.Return ? s.BackKg : s.LoadKg) / def.PayloadKg)) : 0;
                double liters = km * def.FuelPer100Km / 100 * (ConvoyState.EmptyFuelFactor + (1 - ConvoyState.EmptyFuelFactor) * load) * _fuelFactor;
                double used = _fleet.Burn(unit, liters);
                _fleet.Drive(unit, km, _wearFactor);
                s.Km += km;
                s.Fuel += used;
                s.LegKm = Math.Max(0, s.LegKm - km);
                _state.TotalKm += km;
                _state.TotalFuel += used;
                if (used > 0) Context.Counters.Add(LogisticsCounters.AirFuel, used);
            }

            if (s.LegKm > 1e-9) return;
            if (s.Phase == AirPhase.Outbound) ArriveOver(s);
            else Complete(s);
        }

        /// <summary>Llega sobre el puesto: tirada de fuego antiaéreo y comienzo de la descarga o de la pasada.</summary>
        private void ArriveOver(AirSortie s)
        {
            if (ConvoyNodes.Lost(Context, s.Target))
            {
                // Puesto perdido con la caída del sector durante el vuelo (0.0.46): sin toma ni pasada, regresa con la carga.
                s.Arrived = _state.Minute;
                s.Aborted = true;
                _state.TotalAborted++;
                Context.Counters.Increment(LogisticsCounters.AirAborted);
                s.Backload.AddRange(s.Cargo);
                s.BackKg = s.LoadKg;
                Report(LogChannel.Logistics, Precedence.Priority, s.Label + " SOBRE " + s.Sector.Name + " (" + s.Sector.Callsign + "): SECTOR CAÍDO, SIN GUARNICIÓN QUE RECIBA. REGRESA CON LA CARGA");
                StartReturn(s);
                return;
            }

            s.Arrived = _state.Minute;
            s.Phase = AirPhase.OverTarget;
            s.PhaseMinutes = s.HandlingMinutes;
            s.Threat = AirPlanner.Threat(s.Sector, s.Mode, _network.Phase, AirPlanner.ThreatFactor(Context, _network));
            _state.Touch();
            DeterministicRandom rng = Context.GetRandomStream(AirliftState.RandomStream);
            if (rng.NextDouble() >= s.Threat) return;
            FleetUnit unit = _fleet.Unit(s.Serial);
            double roll = rng.NextDouble();
            bool down = rng.NextDouble() < AirliftState.DownChance;
            s.Hit = true;
            _state.TotalHits++;
            Context.Counters.Increment(LogisticsCounters.AirHits);
            if (down || unit == null)
            {
                Lose(s, unit);
                return;
            }

            double armor = Math.Max(0, Math.Min(0.9, unit.Definition.Armor));
            double damage = (AirliftState.MinDamage + (AirliftState.MaxDamage - AirliftState.MinDamage) * roll) * (1 - armor) * (s.Mode == AirMode.Drop ? 0.7 : 1);
            s.Damage += _fleet.Damage(unit, damage);
            string place = s.Mode == AirMode.Drop ? " SOBRE " : " EN LA ZONA DE TOMA DE ";
            MapIncidents.Record(Context, MapIncidentKind.AirHit, MapGeometry.Of(s.Target), string.Empty, s.Target.Id,
                s.Label + " ALCANZADO SOBRE " + s.Sector.Callsign + ": " + unit.Callsign + " CON DAÑOS DEL " + FleetSystem.Percent(s.Damage)
                + (s.Mode == AirMode.Land ? ", ATERRIZAJE ABORTADO" : ", MANTIENE LA PASADA"), Precedence.Priority);
            if (s.Mode == AirMode.Land)
            {
                s.Aborted = true;
                _state.TotalAborted++;
                Context.Counters.Increment(LogisticsCounters.AirAborted);
                s.Backload.AddRange(s.Cargo);
                s.BackKg = s.LoadKg;
                Report(LogChannel.Logistics, Precedence.Priority, s.Label + " BAJO FUEGO ANTIAÉREO" + place + s.Sector.Name + " (" + s.Sector.Callsign + "): " + unit.Callsign
                    + " CON DAÑOS DEL " + FleetSystem.Percent(s.Damage) + ". ABORTA EL ATERRIZAJE Y REGRESA CON LA CARGA");
                StartReturn(s);
                return;
            }

            Report(LogChannel.Logistics, Precedence.Priority, s.Label + " BAJO FUEGO ANTIAÉREO" + place + s.Sector.Name + " (" + s.Sector.Callsign + "): " + unit.Callsign
                + " CON DAÑOS DEL " + FleetSystem.Percent(s.Damage) + ". MANTIENE LA PASADA DE LANZAMIENTO CON PRECISIÓN REDUCIDA");
        }

        private void Lose(AirSortie s, FleetUnit unit)
        {
            _state.TotalLost++;
            Context.Counters.Increment(LogisticsCounters.AirLost);
            s.Lost.AddRange(s.Cargo);
            for (int i = 0; i < s.Cargo.Count; i++) _state.Custody.Lose(s.Cargo[i].Item, s.Cargo[i].Amount);
            string what = AirPlanner.CargoText(_state.Catalog, s.Cargo);
            string callsign = unit != null ? unit.Callsign : "EL HELICÓPTERO";
            if (unit != null) _fleet.Remove(unit);
            _state.Close(s);
            MapIncidents.Record(Context, MapIncidentKind.Shootdown, MapGeometry.Of(s.Target), string.Empty, s.Target.Id,
                s.Label + " DERRIBADO SOBRE " + s.Sector.Callsign + ": " + callsign + " PERDIDO CON " + what, Precedence.Flash);
            Report(LogChannel.Logistics, Precedence.Flash, s.Label + " DERRIBADO POR FUEGO ANTIAÉREO SOBRE " + s.Sector.Name + " (" + s.Sector.Callsign + "): " + callsign
                + " PERDIDO CON " + what + ". LA GUARNICIÓN DEL PUESTO RECOGE A LA TRIPULACIÓN");
        }

        /// <summary>Descarga en tierra: palés despaletizados y el resto al depósito del puesto; vuelven los palés vacíos y lo que no cupo.</summary>
        private void Land(AirSortie s)
        {
            Stockpile post = _convoys.Depot(s.Sector);
            GameCatalog catalog = _state.Catalog;
            ItemCatalog items = catalog.Items;
            s.Backload.Clear();
            double palletBoxes = 0, pallets = 0;
            var other = new StringBuilder();
            var returned = new StringBuilder();
            for (int i = 0; i < s.Cargo.Count; i++)
            {
                ConvoyLoad line = s.Cargo[i];
                PalletRule rule = ConvoyPlanner.RuleOf(_dock, line.Item);
                if (rule != null && rule.BoxesPerPallet > 0)
                {
                    double room = post != null ? Math.Max(0, post.Capacity(rule.Box) - post.Get(rule.Box)) : 0;
                    double unload = Math.Min(line.Amount, Math.Floor(room / rule.BoxesPerPallet + 1e-9));
                    if (unload > 0)
                    {
                        double added = post.Add(rule.Box, unload * rule.BoxesPerPallet);
                        palletBoxes += added;
                        pallets += unload;
                        s.DeliveredBoxes += added;
                        _state.Custody.Deliver(line.Item, unload);
                        if (_dock.HasFrames)
                        {
                            Add(s.Backload, _dock.EmptyPallet, unload);
                            _state.Custody.Pick(_dock.EmptyPallet, unload);
                        }
                    }

                    if (line.Amount - unload > 1e-9)
                    {
                        Add(s.Backload, line.Item, line.Amount - unload);
                        Append(returned, ConvoyPlanner.AmountText(catalog, line.Item, line.Amount - unload));
                    }

                    continue;
                }

                double put = Put(post, line.Item, line.Amount, catalog.CargoOf(line.Item));
                _state.Custody.Deliver(line.Item, put);
                if (put > 1e-9) Tally(s, line.Item, put, other);
                if (line.Amount - put > 1e-6)
                {
                    Add(s.Backload, line.Item, line.Amount - put);
                    Append(returned, ConvoyPlanner.AmountText(catalog, line.Item, line.Amount - put));
                }
            }

            double backMass = ConvoySystem.MassOf(items, s.Backload);
            double frameMass = _dock != null && _dock.HasFrames ? Amount(s.Backload, _dock.EmptyPallet) * items[_dock.EmptyPallet].UnitMassKg : 0;
            s.DeliveredKg = Math.Max(0, ConvoySystem.MassOf(items, s.Cargo) - (backMass - frameMass));
            s.BackKg = backMass;
            Delivered(s);
            var sb = new StringBuilder(s.Label).Append(" ATERRIZA EN ").Append(s.Sector.Name).Append(" (").Append(s.Sector.Callsign).Append(") Y DESCARGA: ");
            int head = sb.Length;
            if (palletBoxes > 0) sb.Append(ConvoySystem.Count(palletBoxes)).Append(" CAJAS (").Append(ConvoySystem.Count(pallets)).Append(pallets == 1 ? " PALÉ)" : " PALÉS)");
            if (other.Length > 0) sb.Append(sb.Length > head ? ", " : string.Empty).Append(other);
            if (sb.Length == head) sb.Append("NADA");
            double frames = _dock != null && _dock.HasFrames ? Amount(s.Backload, _dock.EmptyPallet) : 0;
            if (frames > 0) sb.Append(". VUELVE CON ").Append(ConvoySystem.Count(frames)).Append(frames == 1 ? " PALÉ VACÍO" : " PALÉS VACÍOS");
            bool full = returned.Length > 0;
            if (full) sb.Append(". DEPÓSITO DEL PUESTO LLENO, REGRESA CON: ").Append(returned);
            Report(LogChannel.Logistics, full ? Precedence.Priority : Precedence.Routine, sb.ToString());
        }

        /// <summary>
        /// Pasada de lanzamiento: cada posición (un palé, o una posición de cajas sueltas, repuestos o
        /// bidones) llega a la guarnición con la precisión del sector; lo disperso se pierde.
        /// </summary>
        private void Drop(AirSortie s)
        {
            Stockpile post = _convoys.Depot(s.Sector);
            GameCatalog catalog = _state.Catalog;
            ItemCatalog items = catalog.Items;
            double accuracy = AirPlanner.Accuracy(s.Sector, _network.Phase, s.Hit, AirPlanner.ScatterFactor(Context));
            DeterministicRandom rng = Context.GetRandomStream(AirliftState.RandomStream);
            double palletBoxes = 0, pallets = 0;
            int positions = 0, recovered = 0;
            var other = new StringBuilder();
            var overflow = new StringBuilder();
            var got = new List<ConvoyLoad>();
            s.Backload.Clear();
            for (int i = 0; i < s.Cargo.Count; i++)
            {
                ConvoyLoad line = s.Cargo[i];
                PalletRule rule = ConvoyPlanner.RuleOf(_dock, line.Item);
                if (rule != null && rule.BoxesPerPallet > 0)
                {
                    int count = (int)Math.Round(line.Amount);
                    for (int k = 0; k < count; k++)
                    {
                        positions++;
                        if (rng.NextDouble() >= accuracy)
                        {
                            Add(s.Lost, line.Item, 1);
                            _state.Custody.Lose(line.Item, 1);
                            continue;
                        }

                        recovered++;
                        _state.Custody.Deliver(line.Item, 1);
                        double added = post != null ? post.Add(rule.Box, rule.BoxesPerPallet) : 0;
                        if (added > 0)
                        {
                            palletBoxes += added;
                            pallets += 1;
                            s.DeliveredBoxes += added;
                            s.DeliveredKg += added * items[rule.Box].UnitMassKg;
                        }

                        if (rule.BoxesPerPallet - added > 1e-6) Append(overflow, ConvoyPlanner.AmountText(catalog, rule.Box, rule.BoxesPerPallet - added));
                    }

                    continue;
                }

                CargoDefinition packing = catalog.CargoOf(line.Item);
                double per = packing != null && packing.PerPosition > 0 ? packing.PerPosition : line.Amount;
                double left = line.Amount;
                while (left > 1e-9)
                {
                    double chunk = Math.Min(per, left);
                    left -= chunk;
                    positions++;
                    if (rng.NextDouble() >= accuracy)
                    {
                        Add(s.Lost, line.Item, chunk);
                        _state.Custody.Lose(line.Item, chunk);
                        continue;
                    }

                    recovered++;
                    double put = Put(post, line.Item, chunk, packing);
                    _state.Custody.Deliver(line.Item, put);
                    _state.Custody.Discard(line.Item, chunk - put);
                    if (put > 1e-9)
                    {
                        Tally(s, line.Item, put, null);
                        Add(got, line.Item, put);
                        s.DeliveredKg += put * items[line.Item].UnitMassKg;
                    }

                    if (chunk - put > 1e-6) Append(overflow, ConvoyPlanner.AmountText(catalog, line.Item, chunk - put));
                }
            }

            for (int i = 0; i < got.Count; i++) Append(other, ConvoyPlanner.AmountText(catalog, got[i].Item, got[i].Amount));
            s.Recovered = recovered;
            s.Scattered = positions - recovered;
            s.Rigs = 0;
            s.BackKg = 0;
            _state.TotalDropped += positions;
            _state.TotalScattered += s.Scattered;
            Context.Counters.Add(LogisticsCounters.AirDropped, positions);
            if (s.Scattered > 0) Context.Counters.Add(LogisticsCounters.AirScattered, s.Scattered);
            Delivered(s);
            var sb = new StringBuilder(s.Label).Append(" LANZA SOBRE ").Append(s.Sector.Name).Append(" (").Append(s.Sector.Callsign).Append("): LA GUARNICIÓN RECUPERA ")
                .Append(recovered).Append(" DE ").Append(positions).Append(positions == 1 ? " POSICIÓN" : " POSICIONES");
            if (recovered > 0)
            {
                sb.Append(": ");
                int head = sb.Length;
                if (palletBoxes > 0) sb.Append(ConvoySystem.Count(palletBoxes)).Append(" CAJAS (").Append(ConvoySystem.Count(pallets)).Append(pallets == 1 ? " PALÉ)" : " PALÉS)");
                if (other.Length > 0) sb.Append(sb.Length > head ? ", " : string.Empty).Append(other);
            }

            if (s.Lost.Count > 0) sb.Append(". DISPERSO FUERA DE ALCANCE: ").Append(AirPlanner.CargoText(catalog, s.Lost));
            if (overflow.Length > 0) sb.Append(". SIN HUECO EN EL DEPÓSITO DEL PUESTO, ABANDONADO: ").Append(overflow);
            Report(LogChannel.Logistics, overflow.Length > 0 || s.Scattered * 2 > positions ? Precedence.Priority : Precedence.Routine, sb.ToString());
            if (s.Scattered > 0)
            {
                MapIncidents.Record(Context, MapIncidentKind.Scatter, MapGeometry.Of(s.Target), string.Empty, s.Target.Id,
                    s.Label + ": " + s.Scattered + " DE " + positions + (positions == 1 ? " POSICIÓN DISPERSA" : " POSICIONES DISPERSAS") + " SOBRE " + s.Sector.Callsign,
                    s.Scattered * 2 > positions ? Precedence.Priority : Precedence.Routine);
            }
        }

        private void Delivered(AirSortie s)
        {
            _state.TotalKg += s.DeliveredKg;
            _state.PeriodKg += s.DeliveredKg;
            if (s.DeliveredKg > 0) Context.Counters.Add(LogisticsCounters.AirDeliveredKg, s.DeliveredKg);
            _state.Touch();
        }

        private void StartReturn(AirSortie s)
        {
            s.Phase = AirPhase.Return;
            s.PhaseMinutes = 0;
            s.LegKm = s.DistanceKm;
            _state.Touch();
            if (s.LegKm <= 1e-9) Complete(s);
        }

        /// <summary>Regreso a Base Central: lo que vuelve al almacén y el helicóptero al parque.</summary>
        private void Complete(AirSortie s)
        {
            Stockpile stock = _economy.Base;
            ItemCatalog items = _economy.Catalog;
            var lost = new StringBuilder();
            for (int i = 0; i < s.Backload.Count; i++)
            {
                ConvoyLoad line = s.Backload[i];
                double accepted = stock.Add(line.Item, line.Amount);
                _state.Custody.Return(line.Item, accepted);
                _state.Custody.Discard(line.Item, line.Amount - accepted);
                if (line.Amount - accepted > 1e-6) Append(lost, ConvoySystem.Count(line.Amount - accepted) + " " + items[line.Item].Unit + " DE " + items[line.Item].Name);
            }

            if (s.Rigs > 0) _state.Rigs = Math.Min(AirliftState.MaxRigs, _state.Rigs + s.Rigs);
            s.Backload.Clear();
            FleetUnit unit = _fleet.Unit(s.Serial);
            if (unit != null) _fleet.Release(unit, !s.Aborted);
            _state.Close(s);
            var sb = new StringBuilder(s.Label).Append(" DE REGRESO EN BASE CENTRAL TRAS ").Append(FleetSystem.Hours(_state.Minute - s.Dispatched)).Append(": ")
                .Append(ConvoySystem.Km(s.Km)).Append(" KM, ").Append(FleetSystem.L(s.Fuel)).Append(" L CONSUMIDOS. ");
            if (s.Aborted) sb.Append("CARGA DEVUELTA AL ALMACÉN");
            else if (s.Mode == AirMode.Drop) sb.Append("LANZADO SOBRE ").Append(s.Sector.Callsign).Append(": ").Append(s.Recovered).Append(" DE ").Append(s.Recovered + s.Scattered).Append(" POSICIONES RECUPERADAS");
            else sb.Append("ENTREGADO EN ").Append(s.Sector.Callsign).Append(": ").Append(FleetSystem.Tonnes(s.DeliveredKg));
            sb.Append(". ").Append(unit != null ? unit.Callsign : "HELICÓPTERO").Append(" AL PARQUE PARA REPOSTAJE");
            if (s.Damage > 1e-9) sb.Append(". DAÑOS POR FUEGO ANTIAÉREO: ").Append(FleetSystem.Percent(s.Damage));
            if (lost.Length > 0) sb.Append(". SIN ESPACIO EN BASE CENTRAL, PERDIDO: ").Append(lost);
            Report(LogChannel.Logistics, lost.Length > 0 || s.Damage > 1e-9 ? Precedence.Priority : Precedence.Routine, sb.ToString());
        }

        /// <summary>
        /// Puente automático: puestos aislados por tierra bajo <see cref="AirliftState.AutoDays"/> de
        /// autonomía (con lo que va en camino) y, con la política de reserva crítica, puestos bajo un
        /// día sin convoy en camino; por autonomía creciente, aterrizaje si hay zona de toma y
        /// lanzamiento si no.
        /// </summary>
        private void Auto()
        {
            if (_outposts == null) return;
            double factor = OutpostSystem.Factor(Context);
            _due.Clear();
            _dueCover.Clear();
            for (int i = 0; i < _outposts.Outposts.Count; i++)
            {
                Outpost o = _outposts.Outposts[i];
                RouteNodeDefinition node = o.Node;
                if (node == null || o.Lines.Count == 0) continue;
                if (o.Fallen)
                {
                    _state.SetAutoHold(node, string.Empty);
                    continue;
                }

                if (_state.InboundTo(node) > 0)
                {
                    _state.SetAutoHold(node, string.Empty);
                    continue;
                }

                OutpostLink link = _network.Outpost(node);
                bool isolated = link != null && link.Isolated;
                double cover = AirPlanner.Cover(o, _convoys, _state, _dock, factor);
                bool due = (isolated && cover < AirliftState.AutoDays)
                    || (_state.Policy == AirPolicy.Critical && cover < OutpostState.LowDays && !AirPlanner.GroundInbound(_convoys, node));
                if (!due)
                {
                    _state.SetAutoHold(node, string.Empty);
                    continue;
                }

                long last = _state.LastAuto(node);
                if (last >= 0 && _state.Minute - last < AirliftState.AutoCooldownMinutes) continue;
                int at = _due.Count;
                while (at > 0 && _dueCover[at - 1] > cover) at--;
                _due.Insert(at, o);
                _dueCover.Insert(at, cover);
            }

            for (int i = 0; i < _due.Count; i++)
            {
                Outpost o = _due[i];
                RouteNodeDefinition node = o.Node;
                SectorDefinition sector = o.Sector;
                OutpostLink link = _network.Outpost(node);
                bool isolated = link != null && link.Isolated;
                AirMode mode = sector.Landing != LandingZone.None ? AirMode.Land : AirMode.Drop;
                AirliftResult result;
                string detail;
                AirSortie sortie = null;
                if (mode == AirMode.Drop && !AirOps.DropUnlocked(Context))
                {
                    result = AirliftResult.NoLanding;
                    detail = "SIN ZONA DE TOMA Y LANZAMIENTO SIN AUTORIZAR";
                }
                else
                {
                    _hold.Begin().Add(sector.Callsign).Add(isolated ? " AISLADO POR TIERRA" : " SIN CONVOY EN CAMINO").Add(", AUTONOMÍA ");
                    OutpostSystem.AddDays(_hold, _dueCover[i]);
                    string reason = _reasons[node.Index] = _hold.Text(_reasons[node.Index]);
                    result = AirOps.Launch(Context, node, mode, 0, reason, out sortie, out detail);
                }

                if (result == AirliftResult.Done)
                {
                    _state.SetLastAuto(node, _state.Minute);
                    _state.SetAutoHold(node, string.Empty);
                    continue;
                }

                string label = AirliftResults.Label(result);
                string previous = _state.AutoHold(node);
                _hold.Begin().Add(label);
                if (!string.IsNullOrEmpty(detail)) _hold.Add(" (").Add(detail).Add(')');
                if (!_hold.Matches(previous)) _state.SetAutoHold(node, _hold.ToString());
                if (!previous.StartsWith(label, StringComparison.Ordinal))
                {
                    _state.Touch();
                    Report(LogChannel.Logistics, Precedence.Priority, "PUENTE AÉREO AUTOMÁTICO A " + sector.Callsign + " EN ESPERA: " + _state.AutoHold(node));
                }
            }
        }

        private void PeriodicReport()
        {
            int ready = 0, total = 0;
            for (int i = 0; i < _fleet.Units.Count; i++)
            {
                FleetUnit u = _fleet.Units[i];
                if (!AirPlanner.IsAircraft(u)) continue;
                total++;
                if (u.Ready && !u.Stationed) ready++;
            }

            var sb = new StringBuilder("PARTE DEL PUENTE AÉREO: ").Append(_state.PeriodSorties).Append(_state.PeriodSorties == 1 ? " VUELO EN " : " VUELOS EN ")
                .Append(FleetSystem.Hours(AirliftState.ReportMinutes)).Append(", ").Append(FleetSystem.Tonnes(_state.PeriodKg)).Append(" ENTREGADAS · ")
                .Append(total).Append(total == 1 ? " HELICÓPTERO (" : " HELICÓPTEROS (").Append(ready).Append(ready == 1 ? " LISTO)" : " LISTOS)");
            if (_state.RigsIssued) sb.Append(" · EQUIPOS DE LANZAMIENTO ").Append(_state.Rigs).Append('/').Append(AirliftState.MaxRigs);
            sb.Append(" · AUTOMÁTICO: ").Append(AirliftResults.PolicyLabel(_state.Policy));
            _state.PeriodSorties = 0;
            _state.PeriodKg = 0;
            _state.Touch();
            Report(LogChannel.Logistics, Precedence.Routine, sb.ToString());
        }

        private double Put(Stockpile post, ItemId item, double amount, CargoDefinition packing)
        {
            if (post == null) return 0;
            double space = Math.Max(0, post.Capacity(item) - post.Get(item));
            double put = Math.Min(amount, space);
            if (packing == null || packing.Discrete) put = Math.Floor(put + 1e-9);
            return put > 0 ? post.Add(item, put) : 0;
        }

        private void Tally(AirSortie s, ItemId item, double put, StringBuilder text)
        {
            ItemDefinition def = _state.Catalog.Items[item];
            CargoDefinition packing = _state.Catalog.CargoOf(item);
            if (packing != null && packing.Liquid) s.DeliveredFuel += put;
            else if (def.Category == ItemCategory.Supply) s.DeliveredBoxes += put;
            else if (def.Category == ItemCategory.Parts) s.DeliveredParts += put;
            if (text != null) Append(text, ConvoyPlanner.AmountText(_state.Catalog, item, put));
        }

        private static void Add(List<ConvoyLoad> loads, ItemId item, double amount)
        {
            if (amount <= 0) return;
            for (int i = 0; i < loads.Count; i++)
            {
                if (loads[i].Item.Index != item.Index) continue;
                loads[i] = new ConvoyLoad(item, loads[i].Amount + amount);
                return;
            }

            loads.Add(new ConvoyLoad(item, amount));
        }

        private static double Amount(List<ConvoyLoad> loads, ItemId item)
        {
            double n = 0;
            for (int i = 0; i < loads.Count; i++)
            {
                if (loads[i].Item.Index == item.Index) n += loads[i].Amount;
            }

            return n;
        }

        private static void Append(StringBuilder sb, string text)
        {
            if (sb.Length > 0) sb.Append(", ");
            sb.Append(text);
        }
    }
}
