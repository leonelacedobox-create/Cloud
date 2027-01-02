using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Map;
using Retaguardia.Logistics.Routes;
using Retaguardia.Logistics.Salvage;

namespace Retaguardia.Logistics.Radio
{
    /// <summary>
    /// Red de radio de tránsito (0.0.39). Con su autorización, cada minuto de campaña:
    /// <list type="number">
    /// <item>sigue cada convoy fuera del muelle y cada equipo de recuperación fuera de Base Central:
    /// su señal en el punto en que está (estaciones fijas y repetidores en servicio, sombra de radio de
    /// la ruta, alcance de la red) decide si tiene enlace, débil o ninguno;</item>
    /// <item>las unidades redactan sus partes: salida, paso por nodo, posición cada <see cref="TransitRadioState.Cadence"/>
    /// minutos, incidencia al detenerse, retraso cuando la llegada se aleja 20 minutos de lo comunicado,
    /// llegada y fin de misión. Sin enlace los retienen y los dan, diferidos, al recuperarlo;</item>
    /// <item>el mando avisa de la amenaza a las unidades con enlace que recorren o van a recorrer una
    /// ruta con actividad hostil: el convoy o el equipo avisado reduce su riesgo de contacto en ella;</item>
    /// <item>los operadores cursan la cola por precedencia (inmediatos antes que ordinarios), un parte a
    /// la vez por operador; con la cola llena se descartan los partes de posición más antiguos. Lo que
    /// el mando sabe de cada unidad es lo que dicen sus partes cursados;</item>
    /// <item>sin partes de una unidad en 90 minutos, alarma prioritaria; en 180, inmediata;</item>
    /// <item>las secciones de transmisiones instalan los repetidores ordenados y reparan los caídos;
    /// cada hora un repetidor puede caer por la actividad hostil de las rutas que cubre;</item>
    /// <item>cada 6 h, PARTE DE LA RED DE TRÁNSITO.</item>
    /// </list>
    /// </summary>
    public sealed class TransitRadioSystem : SimulationSystemBase
    {
        public const string SystemId = "log.radio";
        public const string RandomStream = "log.radio";

        private static readonly string[] OutageCauses =
        {
            "MÁSTIL DERRIBADO", "GRUPO ELECTRÓGENO DESTRUIDO", "CABLEADO ARRANCADO", "CASETA DE EQUIPOS ASALTADA",
        };

        private TransitRadioState _state;
        private RouteNetworkState _network;
        private ConvoyState _convoys;
        private SalvageState _salvage;
        private readonly List<RadioSiteState> _jobs = new List<RadioSiteState>();
        private readonly Dictionary<string, RouteEdgeState[]> _covered = new Dictionary<string, RouteEdgeState[]>();
        private readonly List<int> _edges = new List<int>(4);
        private readonly List<TransitTrack> _gone = new List<TransitTrack>();
        private readonly Dictionary<string, string> _loadingText = new Dictionary<string, string>(StringComparer.Ordinal);
        private long _coverageKey = long.MinValue;
        private double _rangeFactor = 1;

        public override string Id => SystemId;

        public override string DisplayName => "RED DE RADIO DE TRÁNSITO";

        public override SimulationPhase Phase => SimulationPhase.Logistics;

        /// <summary>Tras convoyes (6) y salvamento (15): sigue a las unidades después de que se muevan.</summary>
        public override int Order => 16;

        protected override string Callsign => TransitRadioState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<TransitRadioState>();
            _network = Context.Services.Get<RouteNetworkState>();
            _convoys = Context.Services.Get<ConvoyState>();
            Context.Services.TryGet(out _salvage);
            if (_network == null || !_network.HasNetwork) return;
            foreach (RadioSiteState s in _state.Sites)
            {
                if (!s.Definition.Relay) continue;
                _covered[s.Definition.Id] = TransitRadio.Covered(_network, s.Definition, 1).ToArray();
            }
        }

        public static bool IsUnlocked(SimulationContext context) => TransitRadio.IsUnlocked(context);

        public override void Tick(in TickContext tick)
        {
            if (!_state.HasCatalog || _network == null || !_network.HasNetwork) return;
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            _state.Minute = tick.Tick / Context.Clock.TicksPerSecond;
            if (!IsUnlocked(Context)) return;
            _rangeFactor = TransitRadio.RangeFactor(Context);
            _state.WarningReduction = TransitRadio.Warning(Context);
            UpdateCoverage();
            if (!_state.Announced) Announce();
            Relays();
            Sweep();
            Deliver();
            NoNews();
            if (_state.Minute % TransitRadioState.ReportMinutes == 0) PeriodicReport();
        }

        // ------------------------------------------------------------------ Cobertura

        private void UpdateCoverage()
        {
            long key = (long)Math.Round(_rangeFactor * 1000);
            for (int i = 0; i < _state.SiteList.Count; i++)
            {
                if (_state.SiteList[i].Operational) key = key * 31 + i + 1;
            }

            // Cada minuto: recorrido por índice (el enumerador de una lista de solo lectura asigna memoria).
            IReadOnlyList<RouteEdgeState> edges = _network.Edges;
            for (int i = 0; i < edges.Count; i++)
            {
                if (edges[i].Opened) key = key * 7 + edges[i].Definition.Index + 1;
            }

            if (key == _coverageKey) return;
            _coverageKey = key;
            double coverage = TransitRadio.NetworkCoverage(_network, _state.Sites, _rangeFactor);
            if (Math.Abs(coverage - _state.Coverage) > 1e-12)
            {
                _state.Coverage = coverage;
                _state.Touch();
            }
        }

        private void Announce()
        {
            _state.Announced = true;
            _state.Touch();
            int stations = 0;
            foreach (RadioSiteState s in _state.Sites)
            {
                if (!s.Definition.Relay) stations++;
            }

            string gaps = TransitRadio.GapsText(TransitRadio.Gaps(_network, _state.Sites, _rangeFactor), 3);
            Report(LogChannel.Logistics, Precedence.Routine, "RED DE RADIO DE TRÁNSITO EN SERVICIO: " + stations + " ESTACIONES FIJAS, COBERTURA "
                + TransitRadio.Percent(_state.Coverage) + " DE LA RED ABIERTA, " + TransitRadio.Operators(Context) + (TransitRadio.Operators(Context) == 1 ? " OPERADOR" : " OPERADORES") + ". PARTE DE POSICIÓN CADA "
                + _state.Cadence + " MIN" + (gaps.Length > 0 ? ". " + gaps : string.Empty));
        }

        // ------------------------------------------------------------------ Repetidores

        private void Relays()
        {
            _state.Jobs(_jobs);
            int crews = TransitRadio.Crews(Context);
            for (int i = 0; i < _jobs.Count && i < crews; i++)
            {
                RadioSiteState s = _jobs[i];
                s.WorkLeft = Math.Max(0, s.WorkLeft - 1.0 / 60);
                if (s.WorkLeft > 1e-9) continue;
                double before = _state.Coverage;
                RelayWork work = s.Work;
                s.Work = RelayWork.None;
                s.Queue = 0;
                s.WorkLeft = 0;
                if (work == RelayWork.Install)
                {
                    s.Installed = true;
                    s.Down = false;
                    _state.TotalRelays++;
                    Context.Counters.Increment(LogisticsCounters.RadioRelays);
                }
                else
                {
                    s.Down = false;
                }

                _state.Touch();
                UpdateCoverage();
                Report(LogChannel.Logistics, work == RelayWork.Install ? Precedence.Priority : Precedence.Routine,
                    (work == RelayWork.Install ? "REPETIDOR INSTALADO Y EN SERVICIO: " : "REPETIDOR REPARADO Y EN SERVICIO: ") + s.Definition.Name + ". COBERTURA DE LA RED "
                    + TransitRadio.Percent(before) + " → " + TransitRadio.Percent(_state.Coverage));
            }

            if (_state.Minute % 60 != 0) return;
            DeterministicRandom rng = Context.GetRandomStream(RandomStream);
            List<RadioSiteState> sites = _state.SiteList;
            for (int i = 0; i < sites.Count; i++)
            {
                RadioSiteState s = sites[i];
                if (!s.Definition.Relay || !s.Installed || s.Down) continue;
                double activity = 0;
                RouteEdgeState[] edges;
                if (_covered.TryGetValue(s.Definition.Id, out edges))
                {
                    for (int k = 0; k < edges.Length; k++) activity = Math.Max(activity, edges[k].Activity);
                }

                double chance = TransitRadioState.OutagePerHour * (1 + TransitRadioState.OutageActivity * activity);
                if (rng.NextDouble() >= chance) continue;
                string cause = OutageCauses[rng.NextInt(OutageCauses.Length)];
                double before = _state.Coverage;
                s.Down = true;
                s.Work = RelayWork.Repair;
                s.WorkLeft = s.Definition.RepairHours;
                s.Queue = _state.NextQueue();
                s.Outages++;
                _state.TotalOutages++;
                Context.Counters.Increment(LogisticsCounters.RadioOutages);
                _state.Touch();
                UpdateCoverage();
                MapIncidents.Record(Context, MapIncidentKind.RelayDown, TransitRadio.PointOf(s.Definition), string.Empty, string.Empty,
                    s.Definition.Name + ": " + cause, Precedence.Priority);
                Report(LogChannel.Logistics, Precedence.Priority, "REPETIDOR FUERA DE SERVICIO: " + s.Definition.Name + ", " + cause
                    + ". COBERTURA DE LA RED " + TransitRadio.Percent(before) + " → " + TransitRadio.Percent(_state.Coverage)
                    + ". LA SECCIÓN DE TRANSMISIONES LO REPARA EN " + RouteNetworkSystem.Hours(s.Definition.RepairHours * 60) + " DE TRABAJO");
            }
        }

        // ------------------------------------------------------------------ Seguimiento

        private void Sweep()
        {
            List<TransitTrack> tracks = _state.TrackList;
            for (int i = 0; i < tracks.Count; i++) tracks[i].Seen = false;
            IReadOnlyList<Convoy> convoys = _convoys.Convoys;
            for (int i = 0; i < convoys.Count; i++) SweepConvoy(convoys[i]);
            if (_salvage != null)
            {
                IReadOnlyList<SalvageTeam> teams = _salvage.Teams;
                for (int i = 0; i < teams.Count; i++) SweepTeam(teams[i]);
            }

            _gone.Clear();
            for (int i = 0; i < tracks.Count; i++)
            {
                if (!tracks[i].Seen) _gone.Add(tracks[i]);
            }

            foreach (TransitTrack t in _gone)
            {
                if (t.Kind == TransitUnitKind.Convoy)
                {
                    // Convoy dado de baja de la lista al terminar en su destino: allí hay estación.
                    Restore(t, 1);
                    Post(t, TransitReportKind.Arrival, Precedence.Routine, "FIN DE MISIÓN EN " + (t.Destination.Length > 0 ? t.Destination : "DESTINO") + ". SIN NOVEDAD",
                        default(MapPoint), false, null, "FIN DE MISIÓN", -1);
                }

                tracks.Remove(t);
                _state.Touch();
            }
        }

        private TransitTrack Begin(string key, TransitUnitKind kind, int number, string callsign, MapPoint at, int phase, string node)
        {
            var t = new TransitTrack(key, kind, number, callsign)
            {
                LastPhase = phase,
                LastNode = node ?? string.Empty,
                KnownMinute = _state.Minute,
                KnownX = at.X,
                KnownY = at.Y,
                KnownPosition = true,
                KnownStatus = "EN BASE",
            };
            _state.TrackList.Add(t);
            _state.Touch();
            return t;
        }

        private void SweepConvoy(Convoy c)
        {
            MapPoint p = MapGeometry.Of(c);
            if (c.Phase == ConvoyPhase.Loading)
            {
                TransitTrack loading = _state.ConvoyTrack(c.Number);
                if (loading != null)
                {
                    // En el muelle de un depósito: la estación del nodo restablece el enlace y el mando lo ve directamente.
                    loading.Seen = true;
                    string status = LoadingText(c.Origin);
                    Link(loading, p, null, status);
                    Known(loading, p, string.Empty, status, -1);
                }

                return;
            }

            TransitTrack t = _state.ConvoyTrack(c.Number);
            bool fresh = t == null;
            if (fresh)
            {
                // Recién salido del muelle (o la red empieza a seguirlo en marcha): parte de salida o de posición inmediato.
                bool justLeft = c.Phase == ConvoyPhase.Outbound && c.Km <= c.SpeedKmh / 60 + 1e-6;
                t = Begin(TransitRadioState.ConvoyKey(c.Number), TransitUnitKind.Convoy, c.Number, c.Label, p, justLeft ? (int)ConvoyPhase.Loading : (int)c.Phase, (c.At ?? c.Origin).Id);
                t.LastHalt = (int)c.Halt;
                t.Destination = c.Destination.Callsign;
            }

            t.Seen = true;
            RouteDefinition route = c.Moving && c.Leg != null ? c.Leg.Definition : null;
            Link(t, p, route, StatusOf(c));
            long eta = c.Phase == ConvoyPhase.Unloading ? -1 : _state.Minute + (long)Math.Round(ConvoySystem.EtaMinutes(_network, c));
            int phase = (int)c.Phase;
            if (phase != t.LastPhase)
            {
                if (c.Phase == ConvoyPhase.Outbound)
                {
                    t.Destination = c.Target.Callsign;
                    t.EtaPlanned = t.EtaReported = eta;
                    t.LastOwnReport = _state.Minute;
                    Post(t, TransitReportKind.Departure, Precedence.Routine, "SALIDA DE " + c.Origin.Callsign + " HACIA " + c.Target.Callsign + " CON " + c.Serials.Length
                        + (c.Serials.Length == 1 ? " VEHÍCULO" : " VEHÍCULOS") + ". LLEGADA " + TransitRadio.Clock(Context, eta), p, true, route, "EN MARCHA", eta);
                }
                else if (c.Phase == ConvoyPhase.Unloading)
                {
                    long late = t.EtaPlanned >= 0 ? _state.Minute - t.EtaPlanned : 0;
                    t.EtaPlanned = t.EtaReported = -1;
                    t.LastOwnReport = _state.Minute;
                    Post(t, TransitReportKind.Arrival, Precedence.Routine, "LLEGADA A " + c.Target.Callsign + (late >= 5 ? " CON " + late + " MIN DE RETRASO" : string.Empty)
                        + ". DESCARGA EN CURSO", p, true, null, "DESCARGA EN " + c.Target.Callsign, -1);
                }
                else if (c.Phase == ConvoyPhase.Return)
                {
                    t.Destination = c.Origin.Callsign;
                    t.EtaPlanned = t.EtaReported = eta;
                    t.LastOwnReport = _state.Minute;
                    Post(t, TransitReportKind.Departure, Precedence.Routine, "SALIDA DE " + c.Target.Callsign + " DE REGRESO A " + c.Origin.Callsign + ". LLEGADA "
                        + TransitRadio.Clock(Context, eta), p, true, route, "DE REGRESO", eta);
                }

                t.LastPhase = phase;
                t.LastNode = (c.At ?? c.Origin).Id;
            }

            if (c.Moving)
            {
                string node = c.At != null ? c.At.Id : t.LastNode;
                if (node != t.LastNode)
                {
                    t.LastNode = node;
                    t.LastOwnReport = _state.Minute;
                    Post(t, TransitReportKind.Checkpoint, Precedence.Routine, "PASO POR " + c.At.Callsign + ". LLEGADA " + TransitRadio.Clock(Context, eta), p, true, route, StatusOf(c), eta);
                }

                int halt = (int)c.Halt;
                if (halt != t.LastHalt)
                {
                    int was = t.LastHalt;
                    t.LastHalt = halt;
                    if (c.Halt != ConvoyHalt.None) Incident(t, c, p, route, eta);
                    else if (was == (int)ConvoyHalt.Contact || was == (int)ConvoyHalt.Repair)
                    {
                        Post(t, TransitReportKind.Incident, Precedence.Routine, "REANUDA LA MARCHA" + (c.Towing ? " CON UNA UNIDAD A REMOLQUE" : string.Empty) + ". LLEGADA "
                            + TransitRadio.Clock(Context, eta), p, true, route, StatusOf(c), eta);
                    }
                }

                if (eta >= 0 && t.EtaReported >= 0 && eta - t.EtaReported >= TransitRadioState.DelayMinutes)
                {
                    long over = t.EtaPlanned >= 0 ? eta - t.EtaPlanned : eta - t.EtaReported;
                    t.EtaReported = eta;
                    Post(t, TransitReportKind.Delay, Precedence.Priority, "RETRASO: LLEGADA " + TransitRadio.Clock(Context, eta) + " (+" + over + " MIN SOBRE LO PREVISTO)"
                        + DelayCause(c), p, true, route, StatusOf(c), eta);
                }
            }

            if (_state.Minute - t.LastOwnReport >= _state.Cadence)
            {
                t.LastOwnReport = _state.Minute;
                Post(t, TransitReportKind.Position, Precedence.Routine, "POSICIÓN: " + WhereOf(c) + ". " + StatusOf(c) + (eta >= 0 ? ". LLEGADA " + TransitRadio.Clock(Context, eta) : string.Empty),
                    p, true, route, StatusOf(c), eta);
            }

            if (c.Moving) Warn(t, c.Leg, c.Path.Count > 0 ? c.Path[0] : null);
        }

        private void Incident(TransitTrack t, Convoy c, MapPoint p, RouteDefinition route, long eta)
        {
            string where = WhereOf(c);
            switch (c.Halt)
            {
                case ConvoyHalt.Contact:
                    Post(t, TransitReportKind.Incident, Precedence.Immediate, "CONTACTO EN " + where + ". DETENIDO " + Math.Round(c.HaltMinutes) + " MIN PARA REAGRUPAR", p, true, route,
                        "DETENIDO POR CONTACTO", eta);
                    break;
                case ConvoyHalt.Repair:
                    Post(t, TransitReportKind.Incident, Precedence.Priority, "AVERÍA EN " + where + ". REPARACIÓN EN RUTA, " + Math.Round(c.HaltMinutes) + " MIN", p, true, route,
                        "EN REPARACIÓN", eta);
                    break;
                case ConvoyHalt.LegBlocked:
                    Post(t, TransitReportKind.Incident, Precedence.Priority, "DETENIDO EN " + where + ": VÍA CORTADA. ESPERA AL DESPEJE", p, true, route, "DETENIDO: VÍA CORTADA", eta);
                    break;
                default:
                    Post(t, TransitReportKind.Incident, Precedence.Priority, "DETENIDO EN " + where + ": SIN RUTA TRANSITABLE. ESPERA ÓRDENES", p, true, route, "DETENIDO: SIN RUTA", eta);
                    break;
            }
        }

        /// <summary>"EN CARGA EN BC", compuesto una vez por nudo (el convoy en el muelle se sigue cada minuto).</summary>
        private string LoadingText(RouteNodeDefinition origin)
        {
            string text;
            if (_loadingText.TryGetValue(origin.Id, out text)) return text;
            text = "EN CARGA EN " + origin.Callsign;
            _loadingText[origin.Id] = text;
            return text;
        }

        private static string WhereOf(Convoy c)
        {
            if (c.Phase == ConvoyPhase.Unloading) return "EN " + c.Target.Callsign;
            if (c.Leg == null) return "EN " + (c.At ?? c.Origin).Callsign;
            RouteNodeDefinition at = c.At ?? (c.Phase == ConvoyPhase.Return ? c.Target : c.Origin);
            return c.Leg.Definition.Name + " A " + TransitRadio.Km(Math.Min(c.Leg.Definition.DistanceKm, c.LegKm)) + " KM DE " + at.Callsign;
        }

        private static string StatusOf(Convoy c)
        {
            if (c.Phase == ConvoyPhase.Unloading) return "DESCARGA EN CURSO";
            switch (c.Halt)
            {
                case ConvoyHalt.Contact: return "DETENIDO POR CONTACTO";
                case ConvoyHalt.Repair: return "EN REPARACIÓN";
                case ConvoyHalt.LegBlocked: return "DETENIDO: VÍA CORTADA";
                case ConvoyHalt.NoRoute: return "DETENIDO: SIN RUTA";
            }

            return c.Towing ? "EN MARCHA CON UNA UNIDAD A REMOLQUE" : "SIN NOVEDAD";
        }

        private static string DelayCause(Convoy c)
        {
            switch (c.Halt)
            {
                case ConvoyHalt.Contact: return " POR CONTACTO";
                case ConvoyHalt.Repair: return " POR AVERÍA";
                case ConvoyHalt.LegBlocked: return " POR CORTE DE VÍA";
                case ConvoyHalt.NoRoute: return " SIN RUTA TRANSITABLE";
            }

            return c.Towing ? " POR REMOLQUE" : " POR EL ESTADO DE LA VÍA";
        }

        private void SweepTeam(SalvageTeam team)
        {
            TransitTrack t = _state.TeamTrack(team.Index);
            if (t == null && !team.Away) return;
            MapPoint p = team.PointOn(_network);
            if (t == null)
            {
                bool justLeft = team.Phase == SalvageTeamPhase.Outbound && _state.Minute - team.Departed <= 1;
                t = Begin(TransitRadioState.TeamKey(team.Index), TransitUnitKind.Salvage, team.Index, team.Callsign, p, justLeft ? (int)SalvageTeamPhase.Idle : (int)team.Phase, string.Empty);
                t.Destination = "BC";
            }

            t.Seen = true;
            SalvageLeg leg = team.Current;
            if (leg == null && team.Phase == SalvageTeamPhase.Working && team.Legs.Count > 0) leg = team.Legs[team.Legs.Count - 1];
            RouteDefinition route = leg != null ? leg.Edge.Definition : null;
            Link(t, p, team.Away ? route : null, TeamStatus(team));
            SalvageSite site = _salvage.Site(team.Site);
            string target = site != null ? site.Title : "LOS RESTOS";
            long eta = team.Phase == SalvageTeamPhase.Outbound || team.Phase == SalvageTeamPhase.Return
                ? _state.Minute + (long)Math.Round(team.RemainingKm / SalvageState.TeamKmh * 60) + Math.Max(0, team.HaltUntil - _state.Minute)
                : -1;
            int phase = (int)team.Phase;
            if (phase != t.LastPhase)
            {
                var was = (SalvageTeamPhase)Math.Max(0, t.LastPhase);
                t.LastPhase = phase;
                t.LastOwnReport = _state.Minute;
                switch (team.Phase)
                {
                    case SalvageTeamPhase.Outbound:
                        t.Destination = target;
                        Post(t, TransitReportKind.Departure, Precedence.Routine, "SALIDA DE BC HACIA " + target + ". LLEGADA " + TransitRadio.Clock(Context, eta), p, true, route, "HACIA LOS RESTOS", eta);
                        break;
                    case SalvageTeamPhase.Working:
                        Post(t, TransitReportKind.Arrival, Precedence.Routine, "EN " + target + ". INICIA LA CARGA", p, true, route, "CARGANDO", -1);
                        break;
                    case SalvageTeamPhase.Return:
                        t.Destination = "BC";
                        Post(t, was == SalvageTeamPhase.Working ? TransitReportKind.Departure : TransitReportKind.Incident,
                            was == SalvageTeamPhase.Working ? Precedence.Routine : Precedence.Priority,
                            (was == SalvageTeamPhase.Working ? "CARGA TERMINADA: " + _salvage.Describe(team.Load) + ". REGRESA A BC" : "SE REPLIEGA SIN CARGA HACIA BC" + (team.Casualties ? " CON BAJAS" : string.Empty))
                            + ". LLEGADA " + TransitRadio.Clock(Context, eta), p, true, route, "DE REGRESO", eta);
                        break;
                    default:
                        Restore(t, 1);
                        Post(t, TransitReportKind.Arrival, Precedence.Routine, "EN BASE CENTRAL" + (team.Casualties ? " CON BAJAS: FUERA DE SERVICIO" : ". SIN NOVEDAD"), p, true, null, "EN BASE", -1);
                        t.Seen = false;
                        return;
                }
            }

            int halt = team.RouteCut ? 2 : team.HaltUntil > _state.Minute ? 1 : 0;
            if (halt != t.LastHalt)
            {
                t.LastHalt = halt;
                string where = route != null ? route.Name : "RUTA";
                if (halt == 1)
                {
                    Post(t, TransitReportKind.Incident, Precedence.Immediate, "CONTACTO EN " + where + ". DETENIDO HASTA LAS " + TransitRadio.Clock(Context, team.HaltUntil), p, true, route,
                        "DETENIDO POR CONTACTO", eta);
                }
                else if (halt == 2)
                {
                    Post(t, TransitReportKind.Incident, Precedence.Priority, "DETENIDO EN " + where + ": VÍA CORTADA", p, true, route, "DETENIDO: VÍA CORTADA", eta);
                }
            }

            if (_state.Minute - t.LastOwnReport >= _state.Cadence)
            {
                t.LastOwnReport = _state.Minute;
                string status = team.Phase == SalvageTeamPhase.Working
                    ? "CARGANDO EN " + target + ", " + TransitRadio.Percent(team.WorkTotal > 0 ? 1 - team.WorkLeft / team.WorkTotal : 0)
                    : (team.Phase == SalvageTeamPhase.Return ? "DE REGRESO" : "HACIA " + target) + ", " + TransitRadio.Km(team.RemainingKm) + " KM POR RECORRER";
                Post(t, TransitReportKind.Position, Precedence.Routine, "POSICIÓN: " + (route != null ? route.Name : "BC") + ". " + status
                    + (eta >= 0 ? ". LLEGADA " + TransitRadio.Clock(Context, eta) : string.Empty), p, true, route, status, eta);
            }

            if (team.Phase == SalvageTeamPhase.Outbound || team.Phase == SalvageTeamPhase.Return || team.Phase == SalvageTeamPhase.Working)
            {
                RouteEdgeState next = team.Leg + 1 < team.Legs.Count ? team.Legs[team.Leg + 1].Edge : null;
                Warn(t, leg != null ? leg.Edge : null, team.Phase == SalvageTeamPhase.Working ? null : next);
            }
        }

        /// <summary>Actualiza el enlace de la unidad; al recuperarlo da parte de enlace y los partes retenidos.</summary>
        private static string TeamStatus(SalvageTeam team)
        {
            switch (team.Phase)
            {
                case SalvageTeamPhase.Outbound: return team.HaltUntil > 0 ? "DETENIDO EN RUTA" : "HACIA LOS RESTOS";
                case SalvageTeamPhase.Working: return "CARGANDO";
                case SalvageTeamPhase.Return: return "DE REGRESO";
                default: return "EN BASE";
            }
        }

        private void Link(TransitTrack t, MapPoint p, RouteDefinition route, string status)
        {
            double signal = TransitRadio.Signal(_state.Sites, _rangeFactor, p, route);
            if (double.IsNegativeInfinity(signal)) signal = -1;
            TransitContact contact = TransitRadio.ContactOf(signal);
            t.Signal = Math.Round(signal, 6);
            if (contact == TransitContact.Lost)
            {
                if (t.Contact != TransitContact.Lost)
                {
                    t.Contact = TransitContact.Lost;
                    t.LostSince = _state.Minute;
                    _state.Touch();
                }

                return;
            }

            if (t.Contact == TransitContact.Lost) Restore(t, contact == TransitContact.Weak ? 2 : 1, p, route, status);
            if (t.Contact != contact)
            {
                t.Contact = contact;
                _state.Touch();
            }
        }

        private void Restore(TransitTrack t, int weak) => Restore(t, weak, default(MapPoint), null, string.Empty);

        private void Restore(TransitTrack t, int weak, MapPoint p, RouteDefinition route, string status)
        {
            if (t.Contact != TransitContact.Lost) return;
            long lost = t.LostSince >= 0 ? _state.Minute - t.LostSince : 0;
            t.Contact = weak == 2 ? TransitContact.Weak : TransitContact.Contact;
            t.LostSince = -1;
            // El parte de enlace da la posición actual: deja sin objeto los partes de posición retenidos.
            for (int i = t.Pending.Count - 1; i >= 0; i--)
            {
                if (t.Pending[i].Kind == TransitReportKind.Position) t.Pending.RemoveAt(i);
            }

            int held = t.Pending.Count;
            var restored = NewMessage(t, TransitReportKind.Restored, Precedence.Priority, "ENLACE RESTABLECIDO TRAS " + lost + " MIN FUERA DE COBERTURA"
                + (held > 0 ? ". " + held + (held == 1 ? " PARTE DIFERIDO" : " PARTES DIFERIDOS") : ". SIN PARTES PENDIENTES"));
            restored.HasPosition = route != null || p.X != 0 || p.Y != 0;
            restored.X = p.X;
            restored.Y = p.Y;
            restored.Route = route != null ? route.Id : string.Empty;
            restored.Status = status ?? string.Empty;
            Enqueue(restored, weak);
            foreach (TransitMessage m in t.Pending)
            {
                m.Deferred = true;
                m.Airtime *= weak;
                Enqueue(m, 1);
            }

            t.Pending.Clear();
            _state.Touch();
        }

        /// <summary>Lo que el mando ve directamente (convoy en el muelle): no necesita parte.</summary>
        private void Known(TransitTrack t, MapPoint p, string route, string status, long eta)
        {
            t.KnownMinute = _state.Minute;
            t.KnownX = p.X;
            t.KnownY = p.Y;
            t.KnownPosition = true;
            t.KnownRoute = route;
            t.KnownStatus = status;
            t.KnownEta = eta;
            t.NoNews = 0;
        }

        // ------------------------------------------------------------------ Avisos de amenaza

        private void Warn(TransitTrack t, RouteEdgeState current, RouteEdgeState next)
        {
            _edges.Clear();
            if (current != null) _edges.Add(current.Definition.Index);
            if (next != null) _edges.Add(next.Definition.Index);
            for (int i = t.Warned.Count - 1; i >= 0; i--)
            {
                if (!_edges.Contains(t.Warned[i]))
                {
                    t.Warned.RemoveAt(i);
                    _state.Touch();
                }
            }

            if (t.Contact == TransitContact.Lost) return;
            for (int k = 0; k < 2; k++)
            {
                RouteEdgeState e = k == 0 ? current : next;
                if (e == null || e.Activity < TransitRadioState.WarningActivity) continue;
                int idx = e.Definition.Index;
                if (t.Warned.Contains(idx) || t.WarnQueued.Contains(idx)) continue;
                t.WarnQueued.Add(idx);
                TransitMessage m = NewMessage(t, TransitReportKind.Warning, Precedence.Immediate, "AVISO DE AMENAZA A " + t.Callsign + ": ACTIVIDAD HOSTIL EN "
                    + e.Definition.Name + " (" + TransitRadio.Percent(e.Activity) + "). EXTREMAR LA VIGILANCIA Y MANTENER LAS DISTANCIAS");
                m.Outbound = true;
                m.WarnEdge = idx;
                m.Airtime = TransitRadioState.BriefAirtime;
                Enqueue(m, 1);
            }
        }

        // ------------------------------------------------------------------ Partes y cola

        private TransitMessage NewMessage(TransitTrack t, TransitReportKind kind, Precedence precedence, string text)
        {
            return new TransitMessage
            {
                Number = _state.NextNumber++,
                Created = _state.Minute,
                Key = t.Key,
                Unit = t.Callsign,
                Kind = kind,
                Precedence = precedence,
                Text = text,
                Airtime = precedence >= Precedence.Immediate ? TransitRadioState.BriefAirtime : TransitRadioState.RoutineAirtime,
            };
        }

        /// <summary>Redacta un parte de la unidad: a la cola con enlace (el doble de tiempo con señal débil) o retenido sin él.</summary>
        private void Post(TransitTrack t, TransitReportKind kind, Precedence precedence, string text, MapPoint p, bool hasPosition, RouteDefinition route, string status, long eta)
        {
            TransitMessage m = NewMessage(t, kind, precedence, text);
            m.HasPosition = hasPosition;
            m.X = p.X;
            m.Y = p.Y;
            m.Route = route != null ? route.Id : string.Empty;
            m.Status = status ?? string.Empty;
            m.Eta = eta;
            _state.Touch();
            if (t.Contact == TransitContact.Lost)
            {
                m.Deferred = true;
                // Sin enlace, cada parte de posición o de retraso sustituye al anterior retenido de su clase: solo vale el último.
                if (kind == TransitReportKind.Position || kind == TransitReportKind.Delay)
                {
                    for (int i = t.Pending.Count - 1; i >= 0; i--)
                    {
                        if (t.Pending[i].Kind == kind) t.Pending.RemoveAt(i);
                    }
                }

                t.Pending.Add(m);
                while (t.Pending.Count > TransitRadioState.MaxPending)
                {
                    int drop = OldestPosition(t.Pending);
                    t.Pending.RemoveAt(drop < 0 ? 0 : drop);
                    Dropped(1);
                }

                return;
            }

            Enqueue(m, t.Contact == TransitContact.Weak ? 2 : 1);
        }

        private void Enqueue(TransitMessage m, int factor)
        {
            if (factor > 1) m.Airtime *= factor;
            List<TransitMessage> queue = _state.QueueList;
            queue.Add(m);
            while (queue.Count > TransitRadioState.MaxQueue)
            {
                int drop = OldestPosition(queue);
                if (drop < 0) break;
                queue.RemoveAt(drop);
                Dropped(1);
            }

            _state.Touch();
        }

        private static int OldestPosition(List<TransitMessage> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (!list[i].Outbound && list[i].Kind == TransitReportKind.Position) return i;
            }

            return -1;
        }

        private void Dropped(int n)
        {
            _state.TotalDropped += n;
            _state.PeriodDropped += n;
            Context.Counters.Add(LogisticsCounters.RadioDropped, n);
        }

        /// <summary>Los operadores cursan la cola: el parte de mayor precedencia y más antiguo primero.</summary>
        private void Deliver()
        {
            List<TransitMessage> queue = _state.QueueList;
            double budget = TransitRadio.Operators(Context);
            while (budget > 1e-9 && queue.Count > 0)
            {
                int best = 0;
                for (int i = 1; i < queue.Count; i++)
                {
                    TransitMessage a = queue[i], b = queue[best];
                    if (Ahead(a, b)) best = i;
                }

                TransitMessage m = queue[best];
                double take = Math.Min(budget, m.Airtime);
                m.Airtime = Math.Max(0, m.Airtime - take);
                budget -= take;
                if (m.Airtime > 1e-9) continue;
                queue.RemoveAt(best);
                Delivered(m);
            }
        }

        /// <summary>
        /// Orden de la cola: el parte de enlace de una unidad, delante de sus partes diferidos (da su
        /// situación actual); después, precedencia; a igual precedencia, el tráfico al día antes que
        /// los diferidos; por último, por número.
        /// </summary>
        internal static bool Ahead(TransitMessage a, TransitMessage b)
        {
            if (a.Key == b.Key && a.Kind == TransitReportKind.Restored && b.Deferred) return true;
            if (a.Key == b.Key && b.Kind == TransitReportKind.Restored && a.Deferred) return false;
            if (a.Precedence != b.Precedence) return a.Precedence > b.Precedence;
            if (a.Deferred != b.Deferred) return !a.Deferred;
            return a.Number < b.Number;
        }

        private void Delivered(TransitMessage m)
        {
            m.Delivered = _state.Minute;
            m.Airtime = 0;
            TransitTrack t = _state.Track(m.Key);
            _state.Touch();
            if (m.Outbound)
            {
                bool received = t != null && t.Contact != TransitContact.Lost;
                if (m.Kind == TransitReportKind.Warning)
                {
                    if (t != null) t.WarnQueued.Remove(m.WarnEdge);
                    if (received)
                    {
                        if (!t.Warned.Contains(m.WarnEdge)) t.Warned.Add(m.WarnEdge);
                        _state.TotalWarnings++;
                        _state.PeriodWarnings++;
                        Context.Counters.Increment(LogisticsCounters.RadioWarnings);
                    }
                }
                else if (m.Kind == TransitReportKind.Request && t != null)
                {
                    t.Requested = false;
                    if (received) t.LastOwnReport = long.MinValue / 4;
                    else Report(LogChannel.Logistics, Precedence.Routine, t.Callsign + " NO RESPONDE A LA PETICIÓN DE POSICIÓN: FUERA DE COBERTURA. SE REPETIRÁ AL RECUPERAR EL ENLACE");
                }

                if (!received) m.Text += ". SIN ACUSE DE RECIBO";
                _state.AddTraffic(m);
                return;
            }

            double latency = Math.Max(0, m.Delivered - m.Created);
            _state.TotalReports++;
            _state.PeriodReports++;
            _state.TotalLatency += latency;
            _state.PeriodLatency += latency;
            Context.Counters.Increment(LogisticsCounters.RadioReports);
            if (m.Deferred)
            {
                _state.TotalDeferred++;
                _state.PeriodDeferred++;
                Context.Counters.Increment(LogisticsCounters.RadioDeferred);
            }

            if (t != null && m.Created >= t.KnownMinute)
            {
                long age = _state.Minute - t.KnownMinute;
                int alarm = t.NoNews;
                t.KnownMinute = m.Created;
                if (m.HasPosition)
                {
                    t.KnownX = m.X;
                    t.KnownY = m.Y;
                    t.KnownPosition = true;
                    t.KnownRoute = m.Route;
                }

                if (m.Status.Length > 0) t.KnownStatus = m.Status;
                if (m.Eta >= 0 || m.Kind == TransitReportKind.Arrival) t.KnownEta = m.Eta;
                t.KnownText = m.Text;
                if (alarm > 0 && _state.Minute - t.KnownMinute < TransitRadioState.NoNewsMinutes)
                {
                    t.NoNews = 0;
                    Report(LogChannel.Logistics, Precedence.Routine, "RESTABLECIDO EL CONTACTO CON " + t.Callsign + " TRAS " + age + " MIN SIN NOTICIAS: " + m.Text);
                }
            }

            _state.AddTraffic(m);
        }

        // ------------------------------------------------------------------ Alarmas

        private void NoNews()
        {
            List<TransitTrack> tracks = _state.TrackList;
            for (int i = 0; i < tracks.Count; i++)
            {
                TransitTrack t = tracks[i];
                long age = _state.Minute - t.KnownMinute;
                int level = age >= TransitRadioState.NoNewsImmediateMinutes ? 2 : age >= TransitRadioState.NoNewsMinutes ? 1 : 0;
                if (level <= t.NoNews) continue;
                if (t.NoNews == 0)
                {
                    _state.TotalNoNews++;
                    Context.Counters.Increment(LogisticsCounters.RadioNoNews);
                }

                t.NoNews = level;
                _state.Touch();
                string where = KnownWhere(t);
                var point = new MapPoint(t.KnownX, t.KnownY);
                if (level == 2 || t.KnownPosition)
                {
                    MapIncidents.Record(Context, MapIncidentKind.NoNews, point, t.KnownRoute, string.Empty, t.Callsign + ": SIN NOTICIAS DESDE LAS "
                        + TransitRadio.Clock(Context, t.KnownMinute), level == 2 ? Precedence.Immediate : Precedence.Priority);
                }

                Report(LogChannel.Logistics, level == 2 ? Precedence.Immediate : Precedence.Priority, "SIN NOTICIAS DE " + t.Callsign + " DESDE LAS "
                    + TransitRadio.Clock(Context, t.KnownMinute) + " (" + age + " MIN). ÚLTIMA POSICIÓN CONOCIDA: " + where
                    + (level == 2 ? ". SE MANTIENE LA ESCUCHA EN TODAS LAS ESTACIONES" : ". SE INTENTA RESTABLECER EL ENLACE"));
            }
        }

        private string KnownWhere(TransitTrack t)
        {
            if (!t.KnownPosition) return "DESCONOCIDA";
            RouteEdgeState e = t.KnownRoute.Length > 0 ? _network.Edge(t.KnownRoute) : null;
            string status = t.KnownStatus.Length > 0 ? " (" + t.KnownStatus + ")" : string.Empty;
            if (e != null) return e.Definition.Name + status;
            return "EN " + TransitRadio.NearestNode(_state.Catalog, new MapPoint(t.KnownX, t.KnownY)) + status;
        }

        private void PeriodicReport()
        {
            if (_state.PeriodReports == 0 && _state.PeriodWarnings == 0 && _state.InTransit == 0) return;
            double latency = _state.PeriodReports > 0 ? _state.PeriodLatency / _state.PeriodReports : 0;
            var sb = new StringBuilder("PARTE DE LA RED DE TRÁNSITO: ").Append(_state.InTransit).Append(_state.InTransit == 1 ? " UNIDAD" : " UNIDADES").Append(" EN RUTA");
            int lost = _state.LostCount;
            if (lost > 0) sb.Append(", ").Append(lost).Append(" SIN CONTACTO");
            sb.Append(". EN 6 H: ").Append(_state.PeriodReports).Append(" PARTES CURSADOS (").Append(_state.PeriodDeferred).Append(" DIFERIDOS), DEMORA MEDIA ")
                .Append(Math.Round(latency, 1).ToString("0.#", CultureInfo.InvariantCulture)).Append(" MIN, ").Append(_state.PeriodWarnings).Append(" AVISOS DE AMENAZA");
            if (_state.PeriodDropped > 0) sb.Append(", ").Append(_state.PeriodDropped).Append(" PARTES DE POSICIÓN DESCARTADOS POR SATURACIÓN");
            sb.Append(". COBERTURA ").Append(TransitRadio.Percent(_state.Coverage));
            int down = _state.RelaysDown;
            if (down > 0) sb.Append(", ").Append(down).Append(down == 1 ? " REPETIDOR CAÍDO" : " REPETIDORES CAÍDOS");
            Report(LogChannel.Logistics, lost > 0 || _state.PeriodDropped > 0 || down > 0 ? Precedence.Priority : Precedence.Routine, sb.ToString());
            _state.PeriodReports = 0;
            _state.PeriodDeferred = 0;
            _state.PeriodWarnings = 0;
            _state.PeriodLatency = 0;
            _state.PeriodDropped = 0;
            _state.Touch();
        }
    }
}
