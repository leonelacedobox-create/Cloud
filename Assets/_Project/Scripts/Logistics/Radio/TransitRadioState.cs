using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Logistics.Radio
{
    /// <summary>Clase de unidad seguida por la red de tránsito.</summary>
    public enum TransitUnitKind
    {
        Convoy = 0,
        Salvage = 1,
    }

    /// <summary>Estado del enlace de una unidad con la red (lo que la unidad tiene, no lo que sabe el mando).</summary>
    public enum TransitContact
    {
        /// <summary>Dentro de cobertura con señal suficiente.</summary>
        Contact = 0,

        /// <summary>Señal débil: cada parte ocupa el doble de tiempo de la red.</summary>
        Weak = 1,

        /// <summary>Fuera de cobertura: los partes quedan diferidos hasta recuperar el enlace.</summary>
        Lost = 2,
    }

    public static class TransitContacts
    {
        public static string Label(TransitContact contact)
        {
            switch (contact)
            {
                case TransitContact.Contact: return "EN CONTACTO";
                case TransitContact.Weak: return "SEÑAL DÉBIL";
                default: return "SIN CONTACTO";
            }
        }
    }

    /// <summary>Clase de parte de la red de tránsito.</summary>
    public enum TransitReportKind
    {
        Departure = 0,
        Checkpoint = 1,
        Position = 2,
        Delay = 3,
        Incident = 4,
        Arrival = 5,
        Restored = 6,
        Warning = 7,
        Request = 8,
    }

    public static class TransitReportKinds
    {
        public static string Label(TransitReportKind kind)
        {
            switch (kind)
            {
                case TransitReportKind.Departure: return "SALIDA";
                case TransitReportKind.Checkpoint: return "PASO";
                case TransitReportKind.Position: return "POSICIÓN";
                case TransitReportKind.Delay: return "RETRASO";
                case TransitReportKind.Incident: return "INCIDENCIA";
                case TransitReportKind.Arrival: return "LLEGADA";
                case TransitReportKind.Restored: return "ENLACE";
                case TransitReportKind.Warning: return "AVISO";
                default: return "PETICIÓN";
            }
        }
    }

    /// <summary>Trabajo de una sección de transmisiones sobre un repetidor.</summary>
    public enum RelayWork
    {
        None = 0,
        Install = 1,
        Repair = 2,
    }

    /// <summary>Estado de un emplazamiento de radio: las estaciones fijas siempre en servicio; los repetidores se instalan, caen y se reparan.</summary>
    public sealed class RadioSiteState
    {
        internal RadioSiteState(RadioSiteDefinition definition)
        {
            Definition = definition;
        }

        public RadioSiteDefinition Definition { get; }

        /// <summary>Repetidor instalado (las estaciones fijas lo están siempre).</summary>
        public bool Installed { get; internal set; }

        /// <summary>Fuera de servicio por la actividad hostil: espera reparación.</summary>
        public bool Down { get; internal set; }

        /// <summary>Trabajo pendiente o en curso (instalación ordenada o reparación).</summary>
        public RelayWork Work { get; internal set; }

        /// <summary>Horas de trabajo que faltan.</summary>
        public double WorkLeft { get; internal set; }

        /// <summary>Puesto en la cola de trabajos de las secciones de transmisiones (0 sin trabajo).</summary>
        public int Queue { get; internal set; }

        /// <summary>Caídas en campaña.</summary>
        public int Outages { get; internal set; }

        public bool Operational => !Definition.Relay || (Installed && !Down);

        /// <summary>Avance del trabajo en curso [0, 1].</summary>
        public double WorkFraction
        {
            get
            {
                double total = Work == RelayWork.Install ? Definition.InstallHours : Work == RelayWork.Repair ? Definition.RepairHours : 0;
                return total <= 1e-9 ? 0 : Math.Max(0, Math.Min(1, 1 - WorkLeft / total));
            }
        }
    }

    /// <summary>Parte de la red: de una unidad al mando o del mando a una unidad (aviso de amenaza, petición de posición).</summary>
    public sealed class TransitMessage
    {
        public int Number { get; internal set; }

        /// <summary>Minuto de campaña en que se redactó (la información que lleva es de ese minuto).</summary>
        public long Created { get; internal set; }

        /// <summary>Minuto en que la red lo cursó (−1 pendiente).</summary>
        public long Delivered { get; internal set; } = -1;

        /// <summary>Clave de la unidad ("C3", "R1").</summary>
        public string Key { get; internal set; } = string.Empty;

        /// <summary>Indicativo de la unidad.</summary>
        public string Unit { get; internal set; } = string.Empty;

        /// <summary>Del mando a la unidad.</summary>
        public bool Outbound { get; internal set; }

        public TransitReportKind Kind { get; internal set; }

        public Precedence Precedence { get; internal set; }

        public string Text { get; internal set; } = string.Empty;

        /// <summary>Retenido fuera de cobertura y cursado al recuperar el enlace.</summary>
        public bool Deferred { get; internal set; }

        /// <summary>Minutos de operador que faltan para cursarlo.</summary>
        public double Airtime { get; internal set; }

        /// <summary>Situación que comunica (con <see cref="HasPosition"/>).</summary>
        public double X { get; internal set; }

        public double Y { get; internal set; }

        public bool HasPosition { get; internal set; }

        /// <summary>Ruta en que se encuentra la unidad ("" en un nodo).</summary>
        public string Route { get; internal set; } = string.Empty;

        /// <summary>Estado breve que comunica ("EN MARCHA", "DETENIDO: CONTACTO").</summary>
        public string Status { get; internal set; } = string.Empty;

        /// <summary>Hora prevista de llegada que comunica (minuto de campaña; −1 sin ella).</summary>
        public long Eta { get; internal set; } = -1;

        /// <summary>Ruta del aviso de amenaza (índice de catálogo; −1 sin aviso).</summary>
        public int WarnEdge { get; internal set; } = -1;
    }

    /// <summary>
    /// Seguimiento de una unidad en tránsito: su enlace real con la red, los partes que la unidad
    /// redacta (y retiene fuera de cobertura) y lo que el mando sabe de ella por los partes cursados.
    /// </summary>
    public sealed class TransitTrack
    {
        internal TransitTrack(string key, TransitUnitKind kind, int number, string callsign)
        {
            Key = key;
            Kind = kind;
            Number = number;
            Callsign = callsign;
        }

        public string Key { get; }

        public TransitUnitKind Kind { get; }

        /// <summary>Número de convoy o índice de equipo.</summary>
        public int Number { get; }

        public string Callsign { get; }

        /// <summary>Enlace real de la unidad en este minuto.</summary>
        public TransitContact Contact { get; internal set; }

        /// <summary>Señal [−∞, 1]: positiva dentro de cobertura.</summary>
        public double Signal { get; internal set; }

        /// <summary>Minuto en que perdió el enlace (−1 en contacto).</summary>
        public long LostSince { get; internal set; } = -1;

        /// <summary>Fase de la unidad en el minuto anterior (para detectar salidas y llegadas).</summary>
        public int LastPhase { get; internal set; } = -1;

        /// <summary>Último nodo por el que pasó.</summary>
        public string LastNode { get; internal set; } = string.Empty;

        /// <summary>Detención del minuto anterior (motivo de convoy o 1 si el equipo estaba detenido).</summary>
        public int LastHalt { get; internal set; }

        /// <summary>Minuto del último parte de posición, paso o salida redactado por la unidad.</summary>
        public long LastOwnReport { get; internal set; } = long.MinValue / 4;

        /// <summary>Hora prevista de llegada al salir (minuto de campaña; −1 sin ella).</summary>
        public long EtaPlanned { get; internal set; } = -1;

        /// <summary>Última hora prevista comunicada.</summary>
        public long EtaReported { get; internal set; } = -1;

        /// <summary>Destino de la fase en curso.</summary>
        public string Destination { get; internal set; } = string.Empty;

        /// <summary>Minuto de la información del último parte cursado (−1 sin partes).</summary>
        public long KnownMinute { get; internal set; } = -1;

        public double KnownX { get; internal set; }

        public double KnownY { get; internal set; }

        public bool KnownPosition { get; internal set; }

        public string KnownRoute { get; internal set; } = string.Empty;

        public string KnownStatus { get; internal set; } = string.Empty;

        public long KnownEta { get; internal set; } = -1;

        /// <summary>Último parte cursado de la unidad.</summary>
        public string KnownText { get; internal set; } = string.Empty;

        /// <summary>Nivel de alarma por falta de noticias (0 ninguna, 1 prioritaria, 2 inmediata).</summary>
        public int NoNews { get; internal set; }

        /// <summary>Rutas sobre las que la unidad ha recibido aviso de amenaza (índices de catálogo).</summary>
        public List<int> Warned { get; } = new List<int>();

        /// <summary>Rutas con aviso de amenaza en cola.</summary>
        public List<int> WarnQueued { get; } = new List<int>();

        /// <summary>Partes retenidos fuera de cobertura.</summary>
        public List<TransitMessage> Pending { get; } = new List<TransitMessage>();

        /// <summary>Petición de posición en cola o pendiente de respuesta.</summary>
        public bool Requested { get; internal set; }

        /// <summary>Visto en el último barrido (las unidades que desaparecen dan parte de fin de misión).</summary>
        internal bool Seen;

        public bool Warns(int edge) => Warned.Contains(edge);
    }

    /// <summary>
    /// Red de radio de tránsito (0.0.39): emplazamientos de radio, seguimiento de convoyes y equipos de
    /// recuperación, cola de partes con sus operadores, tráfico cursado, cadencia de posición y
    /// totales de campaña. Lo escribe <see cref="TransitRadioSystem"/>; se guarda y entra en la huella.
    /// </summary>
    public sealed class TransitRadioState : ISaveParticipant, IStateHashContributor
    {
        public const string Unlock = "unl.transit";
        public const string Callsign = "RED DE TRÁNSITO";
        public const string Command = "RETAGUARDIA";

        /// <summary>Cadencias de parte de posición admitidas (minutos).</summary>
        public static readonly int[] Cadences = { 15, 30, 60 };
        public const int DefaultCadence = 30;

        /// <summary>Señal bajo la que el enlace es débil y cada parte ocupa el doble.</summary>
        public const double WeakSignal = 0.2;

        /// <summary>Minutos de operador de un parte ordinario o prioritario.</summary>
        public const double RoutineAirtime = 2;

        /// <summary>Minutos de operador de un parte inmediato o de un aviso (fórmula breve).</summary>
        public const double BriefAirtime = 1;

        /// <summary>Partes en cola por encima de los cuales se descartan los de posición más antiguos.</summary>
        public const int MaxQueue = 40;

        /// <summary>Partes cursados que se conservan en el tráfico.</summary>
        public const int TrafficSize = 48;

        /// <summary>Partes que una unidad retiene fuera de cobertura (se descartan los de posición más antiguos).</summary>
        public const int MaxPending = 12;

        /// <summary>Minutos sin partes cursados de una unidad en tránsito para la alarma prioritaria e inmediata.</summary>
        public const int NoNewsMinutes = 90;
        public const int NoNewsImmediateMinutes = 180;

        /// <summary>Retraso sobre la última hora prevista comunicada que obliga a dar parte de retraso.</summary>
        public const int DelayMinutes = 20;

        /// <summary>Actividad hostil de una ruta desde la que el mando avisa a las unidades en contacto.</summary>
        public const double WarningActivity = 0.25;

        /// <summary>Reducción del contacto de un convoy avisado (base de <c>log.radio.warning</c>).</summary>
        public const double WarningBase = 0.3;
        public const double MaxWarning = 0.8;

        /// <summary>Caída de un repetidor por hora: base y peso de la actividad de las rutas que cubre.</summary>
        public const double OutagePerHour = 0.004;
        public const double OutageActivity = 4;

        public const int ReportMinutes = 360;

        private readonly GameCatalog _catalog;
        private readonly RouteNetworkState _network;
        private readonly List<RadioSiteState> _sites = new List<RadioSiteState>();
        private readonly List<TransitTrack> _tracks = new List<TransitTrack>();
        private readonly List<TransitMessage> _queue = new List<TransitMessage>();
        private readonly List<TransitMessage> _traffic = new List<TransitMessage>();

        public TransitRadioState(GameCatalog catalog, RouteNetworkState network)
        {
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _network = network;
            foreach (RadioSiteDefinition d in catalog.RadioSites) _sites.Add(new RadioSiteState(d) { Installed = !d.Relay });
        }

        public GameCatalog Catalog => _catalog;

        /// <summary>Catálogo con emplazamientos de radio (sin ellos la red de tránsito no existe).</summary>
        public bool HasCatalog => _sites.Count > 0;

        public RouteNetworkState Network => _network;

        public string SaveKey => "log.radio";

        public IReadOnlyList<RadioSiteState> Sites => _sites;

        public IReadOnlyList<TransitTrack> Tracks => _tracks;

        /// <summary>Partes en cola, en orden de redacción.</summary>
        public IReadOnlyList<TransitMessage> Queue => _queue;

        /// <summary>Partes cursados más recientes, del más antiguo al más reciente.</summary>
        public IReadOnlyList<TransitMessage> Traffic => _traffic;

        public long Minute { get; internal set; }

        public bool Announced { get; internal set; }

        public int Cadence { get; internal set; } = DefaultCadence;

        public int NextNumber { get; internal set; } = 1;

        /// <summary>Reducción vigente del contacto para las unidades avisadas (de <c>log.radio.warning</c>).</summary>
        public double WarningReduction { get; internal set; } = WarningBase;

        /// <summary>Fracción de los km de la red abierta con cobertura (se recalcula al cambiar la red de radio).</summary>
        public double Coverage { get; internal set; }

        public int TotalReports { get; internal set; }

        public int TotalDeferred { get; internal set; }

        public int TotalWarnings { get; internal set; }

        public int TotalDropped { get; internal set; }

        public int TotalNoNews { get; internal set; }

        public int TotalRelays { get; internal set; }

        public int TotalOutages { get; internal set; }

        public int TotalRequests { get; internal set; }

        /// <summary>Suma de minutos de demora (redacción → cursado) de los partes de las unidades.</summary>
        public double TotalLatency { get; internal set; }

        public int PeriodReports { get; internal set; }

        public int PeriodDeferred { get; internal set; }

        public int PeriodWarnings { get; internal set; }

        public double PeriodLatency { get; internal set; }

        public int PeriodDropped { get; internal set; }

        public int Revision { get; private set; }

        internal List<RadioSiteState> SiteList => _sites;

        internal List<TransitTrack> TrackList => _tracks;

        internal List<TransitMessage> QueueList => _queue;

        internal void Touch() => Revision++;

        public double MeanLatency => TotalReports > 0 ? TotalLatency / TotalReports : 0;

        public RadioSiteState Site(string id)
        {
            for (int i = 0; i < _sites.Count; i++)
            {
                if (_sites[i].Definition.Id == id) return _sites[i];
            }

            return null;
        }

        public TransitTrack Track(string key)
        {
            for (int i = 0; i < _tracks.Count; i++)
            {
                if (_tracks[i].Key == key) return _tracks[i];
            }

            return null;
        }

        public static string ConvoyKey(int number) => "C" + number.ToString(CultureInfo.InvariantCulture);

        public static string TeamKey(int index) => "R" + index.ToString(CultureInfo.InvariantCulture);

        /// <summary>Seguimiento del convoy (null si la red no lo sigue). Sin componer la clave: se consulta cada minuto.</summary>
        public TransitTrack ConvoyTrack(int number) => Track(ConvoyPrefix, number);

        /// <summary>Seguimiento del equipo de recuperación (null si la red no lo sigue). Sin componer la clave.</summary>
        public TransitTrack TeamTrack(int index) => Track(TeamPrefix, index);

        private const char ConvoyPrefix = 'C';
        private const char TeamPrefix = 'R';

        /// <summary>Lo mismo que <c>Track(prefix + number)</c> (ver <see cref="ConvoyKey"/>), sin asignar memoria.</summary>
        private TransitTrack Track(char prefix, int number)
        {
            for (int i = 0; i < _tracks.Count; i++)
            {
                if (IsKey(_tracks[i].Key, prefix, number)) return _tracks[i];
            }

            return null;
        }

        /// <summary>
        /// La clave es <paramref name="prefix"/> seguido de <paramref name="number"/> en cultura
        /// invariante (cifras decimales, '-' si es negativo), comparada carácter a carácter.
        /// </summary>
        private static bool IsKey(string key, char prefix, int number)
        {
            if (key == null || key.Length < 2 || key[0] != prefix) return false;
            long n = number;
            bool negative = n < 0;
            if (negative) n = -n;
            int i = key.Length - 1;
            do
            {
                if (i < 1 || key[i] != (char)('0' + (int)(n % 10))) return false;
                n /= 10;
                i--;
            }
            while (n > 0);

            if (negative)
            {
                if (i < 1 || key[i] != '-') return false;
                i--;
            }

            return i == 0;
        }

        /// <summary>Factor sobre el contacto de un convoy en su tramo: menor si la red le avisó de la amenaza de esa ruta.</summary>
        public double ContactFactor(int convoyNumber, RouteEdgeState leg)
        {
            if (leg == null || !Announced) return 1;
            TransitTrack t = ConvoyTrack(convoyNumber);
            return t != null && t.Warns(leg.Definition.Index) ? 1 - WarningReduction : 1;
        }

        /// <summary>Factor sobre la exposición a ataques de un equipo de recuperación en su tramo.</summary>
        public double TeamFactor(int teamIndex, RouteEdgeState leg)
        {
            if (leg == null || !Announced) return 1;
            TransitTrack t = TeamTrack(teamIndex);
            return t != null && t.Warns(leg.Definition.Index) ? 1 - WarningReduction : 1;
        }

        public int InTransit => _tracks.Count;

        public int LostCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _tracks.Count; i++)
                {
                    if (_tracks[i].Contact == TransitContact.Lost) n++;
                }

                return n;
            }
        }

        /// <summary>Unidades con alarma por falta de noticias.</summary>
        public int NoNewsCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _tracks.Count; i++)
                {
                    if (_tracks[i].NoNews > 0) n++;
                }

                return n;
            }
        }

        public int RelaysInstalled
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _sites.Count; i++)
                {
                    if (_sites[i].Definition.Relay && _sites[i].Installed) n++;
                }

                return n;
            }
        }

        public int RelaysDown
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _sites.Count; i++)
                {
                    if (_sites[i].Definition.Relay && _sites[i].Installed && _sites[i].Down) n++;
                }

                return n;
            }
        }

        public int OperationalSites
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _sites.Count; i++)
                {
                    if (_sites[i].Operational) n++;
                }

                return n;
            }
        }

        /// <summary>Minutos de operador que esperan en cola.</summary>
        public double QueuedAirtime
        {
            get
            {
                double m = 0;
                for (int i = 0; i < _queue.Count; i++) m += _queue[i].Airtime;
                return m;
            }
        }

        internal int NextQueue()
        {
            int max = 0;
            for (int i = 0; i < _sites.Count; i++) max = Math.Max(max, _sites[i].Queue);
            return max + 1;
        }

        /// <summary>Repetidores con trabajo, por orden de cola.</summary>
        internal void Jobs(List<RadioSiteState> into)
        {
            into.Clear();
            for (int i = 0; i < _sites.Count; i++)
            {
                if (_sites[i].Work != RelayWork.None) into.Add(_sites[i]);
            }

            into.Sort((a, b) => a.Queue != b.Queue ? a.Queue.CompareTo(b.Queue) : a.Definition.Index.CompareTo(b.Definition.Index));
        }

        internal void AddTraffic(TransitMessage m)
        {
            _traffic.Add(m);
            while (_traffic.Count > TrafficSize) _traffic.RemoveAt(0);
        }

        // ------------------------------------------------------------------ Guardado

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            root.Set("minute", Minute);
            root.Set("announced", Announced);
            root.Set("cadence", Cadence);
            root.Set("next", NextNumber);
            root.Set("coverage", Coverage);
            root.Set("warning", WarningReduction);
            root.Set("reports", TotalReports);
            root.Set("deferred", TotalDeferred);
            root.Set("warnings", TotalWarnings);
            root.Set("dropped", TotalDropped);
            root.Set("nonews", TotalNoNews);
            root.Set("relays", TotalRelays);
            root.Set("outages", TotalOutages);
            root.Set("requests", TotalRequests);
            root.Set("latency", TotalLatency);
            root.Set("periodReports", PeriodReports);
            root.Set("periodDeferred", PeriodDeferred);
            root.Set("periodWarnings", PeriodWarnings);
            root.Set("periodLatency", PeriodLatency);
            root.Set("periodDropped", PeriodDropped);
            var sites = new JsonArray();
            foreach (RadioSiteState s in _sites)
            {
                if (!s.Definition.Relay) continue;
                sites.Add(new JsonObject().Set("id", s.Definition.Id).Set("installed", s.Installed).Set("down", s.Down).Set("work", (int)s.Work)
                    .Set("left", s.WorkLeft).Set("queue", s.Queue).Set("outages", s.Outages));
            }

            root.Set("sites", sites);
            var tracks = new JsonArray();
            foreach (TransitTrack t in _tracks)
            {
                var pending = new JsonArray();
                foreach (TransitMessage m in t.Pending) pending.Add(Write(m));
                tracks.Add(new JsonObject().Set("key", t.Key).Set("kind", (int)t.Kind).Set("n", t.Number).Set("callsign", t.Callsign)
                    .Set("contact", (int)t.Contact).Set("signal", t.Signal).Set("lost", t.LostSince).Set("phase", t.LastPhase).Set("node", t.LastNode)
                    .Set("halt", t.LastHalt).Set("own", t.LastOwnReport).Set("etaPlanned", t.EtaPlanned).Set("etaReported", t.EtaReported)
                    .Set("dest", t.Destination).Set("kMinute", t.KnownMinute).Set("kx", t.KnownX).Set("ky", t.KnownY).Set("kPos", t.KnownPosition)
                    .Set("kRoute", t.KnownRoute).Set("kStatus", t.KnownStatus).Set("kEta", t.KnownEta).Set("kText", t.KnownText).Set("nonews", t.NoNews)
                    .Set("requested", t.Requested).Set("warned", Ints(t.Warned)).Set("warnQueued", Ints(t.WarnQueued)).Set("pending", pending));
            }

            root.Set("tracks", tracks);
            var queue = new JsonArray();
            foreach (TransitMessage m in _queue) queue.Add(Write(m));
            root.Set("queue", queue);
            var traffic = new JsonArray();
            foreach (TransitMessage m in _traffic) traffic.Add(Write(m));
            root.Set("traffic", traffic);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            Minute = Math.Max(0, state.GetLong("minute", 0));
            Announced = state.GetBool("announced", false);
            int cadence = state.GetInt("cadence", DefaultCadence);
            Cadence = Array.IndexOf(Cadences, cadence) >= 0 ? cadence : DefaultCadence;
            NextNumber = Math.Max(1, state.GetInt("next", 1));
            Coverage = Math.Max(0, Math.Min(1, Finite(state.GetDouble("coverage", 0), 0)));
            WarningReduction = Math.Max(0, Math.Min(MaxWarning, Finite(state.GetDouble("warning", WarningBase), WarningBase)));
            TotalReports = Math.Max(0, state.GetInt("reports", 0));
            TotalDeferred = Math.Max(0, state.GetInt("deferred", 0));
            TotalWarnings = Math.Max(0, state.GetInt("warnings", 0));
            TotalDropped = Math.Max(0, state.GetInt("dropped", 0));
            TotalNoNews = Math.Max(0, state.GetInt("nonews", 0));
            TotalRelays = Math.Max(0, state.GetInt("relays", 0));
            TotalOutages = Math.Max(0, state.GetInt("outages", 0));
            TotalRequests = Math.Max(0, state.GetInt("requests", 0));
            TotalLatency = Positive(state.GetDouble("latency", 0));
            PeriodReports = Math.Max(0, state.GetInt("periodReports", 0));
            PeriodDeferred = Math.Max(0, state.GetInt("periodDeferred", 0));
            PeriodWarnings = Math.Max(0, state.GetInt("periodWarnings", 0));
            PeriodLatency = Positive(state.GetDouble("periodLatency", 0));
            PeriodDropped = Math.Max(0, state.GetInt("periodDropped", 0));
            foreach (RadioSiteState s in _sites)
            {
                s.Installed = !s.Definition.Relay;
                s.Down = false;
                s.Work = RelayWork.None;
                s.WorkLeft = 0;
                s.Queue = 0;
                s.Outages = 0;
            }

            JsonArray sites = state.GetArray("sites", true);
            for (int i = 0; i < sites.Count; i++)
            {
                JsonObject o = sites[i].AsObject();
                RadioSiteState s = Site(o.GetString("id", string.Empty));
                if (s == null || !s.Definition.Relay)
                {
                    context.Warn("REPETIDOR RETIRADO DEL CATÁLOGO EN LA RED DE TRÁNSITO: " + o.GetString("id", "?"));
                    continue;
                }

                s.Installed = o.GetBool("installed", false);
                s.Down = s.Installed && o.GetBool("down", false);
                int work = o.GetInt("work", 0);
                s.Work = work >= 0 && work <= (int)RelayWork.Repair ? (RelayWork)work : RelayWork.None;
                if (s.Work == RelayWork.Install && s.Installed) s.Work = RelayWork.None;
                if (s.Work == RelayWork.Repair && !s.Down) s.Work = RelayWork.None;
                double total = s.Work == RelayWork.Install ? s.Definition.InstallHours : s.Definition.RepairHours;
                s.WorkLeft = s.Work == RelayWork.None ? 0 : Math.Max(0, Math.Min(total, Finite(o.GetDouble("left", total), total)));
                s.Queue = s.Work == RelayWork.None ? 0 : Math.Max(1, o.GetInt("queue", 1));
                s.Outages = Math.Max(0, o.GetInt("outages", 0));
            }

            _tracks.Clear();
            JsonArray tracks = state.GetArray("tracks", true);
            for (int i = 0; i < tracks.Count; i++)
            {
                JsonObject o = tracks[i].AsObject();
                string key = o.GetString("key", string.Empty);
                int kind = o.GetInt("kind", 0);
                if (key.Length == 0 || kind < 0 || kind > (int)TransitUnitKind.Salvage || Track(key) != null) continue;
                var t = new TransitTrack(key, (TransitUnitKind)kind, Math.Max(0, o.GetInt("n", 0)), o.GetString("callsign", key));
                int contact = o.GetInt("contact", 0);
                t.Contact = contact >= 0 && contact <= (int)TransitContact.Lost ? (TransitContact)contact : TransitContact.Contact;
                t.Signal = Finite(o.GetDouble("signal", 1), 1);
                t.LostSince = o.GetLong("lost", -1);
                t.LastPhase = o.GetInt("phase", -1);
                t.LastNode = o.GetString("node", string.Empty);
                t.LastHalt = o.GetInt("halt", 0);
                t.LastOwnReport = o.GetLong("own", long.MinValue / 4);
                t.EtaPlanned = o.GetLong("etaPlanned", -1);
                t.EtaReported = o.GetLong("etaReported", -1);
                t.Destination = o.GetString("dest", string.Empty);
                t.KnownMinute = o.GetLong("kMinute", -1);
                t.KnownX = Finite(o.GetDouble("kx", 0), 0);
                t.KnownY = Finite(o.GetDouble("ky", 0), 0);
                t.KnownPosition = o.GetBool("kPos", false);
                t.KnownRoute = o.GetString("kRoute", string.Empty);
                t.KnownStatus = o.GetString("kStatus", string.Empty);
                t.KnownEta = o.GetLong("kEta", -1);
                t.KnownText = o.GetString("kText", string.Empty);
                t.NoNews = Math.Max(0, Math.Min(2, o.GetInt("nonews", 0)));
                t.Requested = o.GetBool("requested", false);
                ReadInts(o.GetArray("warned", true), t.Warned);
                ReadInts(o.GetArray("warnQueued", true), t.WarnQueued);
                JsonArray pending = o.GetArray("pending", true);
                for (int k = 0; k < pending.Count && t.Pending.Count < MaxPending; k++) t.Pending.Add(Read(pending[k].AsObject()));
                _tracks.Add(t);
            }

            _queue.Clear();
            JsonArray queue = state.GetArray("queue", true);
            for (int i = 0; i < queue.Count; i++) _queue.Add(Read(queue[i].AsObject()));
            _traffic.Clear();
            JsonArray traffic = state.GetArray("traffic", true);
            for (int i = 0; i < traffic.Count; i++) AddTraffic(Read(traffic[i].AsObject()));
            foreach (TransitMessage m in _queue) NextNumber = Math.Max(NextNumber, m.Number + 1);
            foreach (TransitTrack t in _tracks)
            {
                foreach (TransitMessage m in t.Pending) NextNumber = Math.Max(NextNumber, m.Number + 1);
            }

            Revision++;
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Minute).Add(Announced).Add(Cadence).Add(NextNumber).Add(Coverage).Add(WarningReduction).Add(TotalReports).Add(TotalDeferred).Add(TotalWarnings)
                .Add(TotalDropped).Add(TotalNoNews).Add(TotalRelays).Add(TotalOutages).Add(TotalRequests).Add(TotalLatency).Add(PeriodReports)
                .Add(PeriodDeferred).Add(PeriodWarnings).Add(PeriodLatency).Add(PeriodDropped);
            hasher.Add(_sites.Count);
            foreach (RadioSiteState s in _sites) hasher.Add(s.Installed).Add(s.Down).Add((int)s.Work).Add(s.WorkLeft).Add(s.Queue).Add(s.Outages);
            hasher.Add(_tracks.Count);
            foreach (TransitTrack t in _tracks)
            {
                hasher.Add(t.Key).Add((int)t.Kind).Add(t.Number).Add((int)t.Contact).Add(t.Signal).Add(t.LostSince).Add(t.LastPhase).Add(t.LastNode)
                    .Add(t.LastHalt).Add(t.LastOwnReport).Add(t.EtaPlanned).Add(t.EtaReported).Add(t.Destination).Add(t.KnownMinute).Add(t.KnownX)
                    .Add(t.KnownY).Add(t.KnownPosition).Add(t.KnownRoute).Add(t.KnownStatus).Add(t.KnownEta).Add(t.KnownText).Add(t.NoNews).Add(t.Requested)
                    .Add(t.Warned.Count).Add(t.WarnQueued.Count).Add(t.Pending.Count);
                foreach (int e in t.Warned) hasher.Add(e);
                foreach (int e in t.WarnQueued) hasher.Add(e);
                foreach (TransitMessage m in t.Pending) Hash(hasher, m);
            }

            hasher.Add(_queue.Count);
            foreach (TransitMessage m in _queue) Hash(hasher, m);
            hasher.Add(_traffic.Count);
            foreach (TransitMessage m in _traffic) Hash(hasher, m);
        }

        private static void Hash(StateHasher hasher, TransitMessage m)
        {
            hasher.Add(m.Number).Add(m.Created).Add(m.Delivered).Add(m.Key).Add(m.Unit).Add(m.Outbound).Add((int)m.Kind).Add((int)m.Precedence).Add(m.Text)
                .Add(m.Deferred).Add(m.Airtime).Add(m.X).Add(m.Y).Add(m.HasPosition).Add(m.Route).Add(m.Status).Add(m.Eta).Add(m.WarnEdge);
        }

        private static JsonObject Write(TransitMessage m)
        {
            return new JsonObject().Set("n", m.Number).Set("created", m.Created).Set("delivered", m.Delivered).Set("key", m.Key).Set("unit", m.Unit)
                .Set("out", m.Outbound).Set("kind", (int)m.Kind).Set("prec", (int)m.Precedence).Set("text", m.Text).Set("deferred", m.Deferred)
                .Set("air", m.Airtime).Set("x", m.X).Set("y", m.Y).Set("pos", m.HasPosition).Set("route", m.Route).Set("status", m.Status)
                .Set("eta", m.Eta).Set("warn", m.WarnEdge);
        }

        private static TransitMessage Read(JsonObject o)
        {
            int kind = o.GetInt("kind", 0);
            int prec = o.GetInt("prec", 0);
            return new TransitMessage
            {
                Number = Math.Max(1, o.GetInt("n", 1)),
                Created = o.GetLong("created", 0),
                Delivered = o.GetLong("delivered", -1),
                Key = o.GetString("key", string.Empty),
                Unit = o.GetString("unit", string.Empty),
                Outbound = o.GetBool("out", false),
                Kind = kind >= 0 && kind <= (int)TransitReportKind.Request ? (TransitReportKind)kind : TransitReportKind.Position,
                Precedence = prec >= 0 && prec <= (int)Precedence.Flash ? (Precedence)prec : Precedence.Routine,
                Text = o.GetString("text", string.Empty),
                Deferred = o.GetBool("deferred", false),
                Airtime = Positive(o.GetDouble("air", RoutineAirtime)),
                X = Finite(o.GetDouble("x", 0), 0),
                Y = Finite(o.GetDouble("y", 0), 0),
                HasPosition = o.GetBool("pos", false),
                Route = o.GetString("route", string.Empty),
                Status = o.GetString("status", string.Empty),
                Eta = o.GetLong("eta", -1),
                WarnEdge = o.GetInt("warn", -1),
            };
        }

        private static JsonArray Ints(List<int> values)
        {
            var array = new JsonArray();
            foreach (int v in values) array.Add(v);
            return array;
        }

        private void ReadInts(JsonArray array, List<int> into)
        {
            into.Clear();
            for (int i = 0; i < array.Count; i++)
            {
                int v = array[i].AsInt();
                if (v >= 0 && v < _catalog.Routes.Count && !into.Contains(v)) into.Add(v);
            }
        }

        private static double Positive(double value) => double.IsNaN(value) || double.IsInfinity(value) ? 0 : Math.Max(0, value);

        private static double Finite(double value, double fallback) => double.IsNaN(value) || double.IsInfinity(value) ? fallback : value;
    }
}
