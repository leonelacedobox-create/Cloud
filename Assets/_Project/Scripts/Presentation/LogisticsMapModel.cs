using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Core.Timing;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Logistics;
using Retaguardia.Logistics.Air;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Depots;
using Retaguardia.Logistics.Map;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;
using Retaguardia.Logistics.Radio;
using Retaguardia.Logistics.Salvage;
using Retaguardia.Logistics.Works;
using Retaguardia.Economy;
using Retaguardia.Simulation.Weather;

namespace Retaguardia.Presentation
{
    /// <summary>Capas conmutables del plano de operaciones.</summary>
    public enum MapLayer
    {
        Convoys = 0,
        Air = 1,
        Threat = 2,
        Sustainment = 3,

        /// <summary>Restos en ruta y equipos de recuperación (0.0.38).</summary>
        Salvage = 4,

        /// <summary>Alcance de estaciones y repetidores de la red de tránsito (0.0.39).</summary>
        Radio = 5,
    }

    /// <summary>Criterio con que se colorean las rutas del plano (0.0.81).</summary>
    public enum MapRouteShade
    {
        /// <summary>Riesgo por tránsito: verde, ámbar, rojo.</summary>
        Risk = 0,

        /// <summary>Saturación: convoyes en la ruta frente a la capacidad de su firme.</summary>
        Load = 1,

        /// <summary>Exposición al tiempo en curso: pérdida de marcha y riesgo añadido.</summary>
        Weather = 2,
    }

    /// <summary>Carga de una ruta frente a su capacidad (0.0.81).</summary>
    public enum MapLoadBand
    {
        /// <summary>Por debajo de la mitad de la capacidad.</summary>
        Free = 0,

        /// <summary>De la mitad a la capacidad.</summary>
        Dense = 1,

        /// <summary>Por encima de la capacidad: la marcha cae por congestión.</summary>
        Saturated = 2,
    }

    /// <summary>Clase del elemento seleccionado en el plano.</summary>
    public enum MapSelectionKind
    {
        None = 0,
        Node = 1,
        Edge = 2,
        Convoy = 3,
        Sortie = 4,
        Incident = 5,

        /// <summary>Restos en ruta (0.0.38).</summary>
        Site = 6,

        /// <summary>Equipo de recuperación fuera de Base Central (0.0.38).</summary>
        Team = 7,
    }

    /// <summary>Banda de sostenimiento de un puesto: color del anillo de autonomía.</summary>
    public enum MapBand
    {
        Neutral = 0,
        Ok = 1,
        Low = 2,
        Critical = 3,
    }

    /// <summary>Nodo del plano con su anillo de autonomía y los convoyes y vuelos que van hacia él.</summary>
    public sealed class MapNodeMark
    {
        public string Id { get; internal set; } = string.Empty;

        public string Callsign { get; internal set; } = string.Empty;

        public string Name { get; internal set; } = string.Empty;

        public RouteNodeKind Kind { get; internal set; }

        /// <summary>Coordenadas normalizadas [0, 1] (Y hacia abajo; norte arriba).</summary>
        public double X { get; internal set; }

        public double Y { get; internal set; }

        /// <summary>"PN · 2.1 D", "DIN · DEPÓSITO" o "BC".</summary>
        public string Label { get; internal set; } = string.Empty;

        public MapBand Band { get; internal set; }

        /// <summary>Fracción del anillo de autonomía (días / 3, tope 1).</summary>
        public double Ring { get; internal set; }

        public bool HasRing { get; internal set; }

        /// <summary>Sector del puesto avanzado (vacío en base y depósitos), para el destaque de sectores rojos (0.0.82).</summary>
        public string SectorId { get; internal set; } = string.Empty;

        public bool Isolated { get; internal set; }

        /// <summary>Convoyes y vuelos en camino hacia el nodo.</summary>
        public int Inbound { get; internal set; }

        public bool Selected { get; internal set; }

        public string Hint { get; internal set; } = string.Empty;
    }

    /// <summary>Ruta del plano con su banda de riesgo, situación, actividad hostil y tráfico.</summary>
    public sealed class MapEdgeMark
    {
        public string Id { get; internal set; } = string.Empty;

        public string Name { get; internal set; } = string.Empty;

        public double X1 { get; internal set; }

        public double Y1 { get; internal set; }

        public double X2 { get; internal set; }

        public double Y2 { get; internal set; }

        public RiskBand Band { get; internal set; }

        public bool Blocked { get; internal set; }

        public bool Degraded { get; internal set; }

        public bool Closed { get; internal set; }

        /// <summary>Actividad hostil [0, 1].</summary>
        public double Activity { get; internal set; }

        /// <summary>Convoyes que recorren la ruta ahora.</summary>
        public int Traffic { get; internal set; }

        /// <summary>Forma parte del itinerario elegido a algún puesto.</summary>
        public bool OnRoute { get; internal set; }

        /// <summary>Vía secundaria sin abrir (0.0.37): punteado tenue, sin tráfico.</summary>
        public bool Unopened { get; internal set; }

        /// <summary>Hay una obra de vías ordenada sobre la ruta (0.0.37).</summary>
        public bool Works { get; internal set; }

        /// <summary>Avance de la obra en curso [0, 1].</summary>
        public double WorksFraction { get; internal set; }

        /// <summary>Convoyes que admite la vía sin estorbarse (0.0.81).</summary>
        public int Capacity { get; internal set; }

        /// <summary>Carga: convoyes en marcha por la ruta entre su capacidad.</summary>
        public double Load { get; internal set; }

        public MapLoadBand LoadBand { get; internal set; }

        /// <summary>Factor de marcha por congestión (1 sin saturar).</summary>
        public double Congestion { get; internal set; } = 1;

        /// <summary>Pista de tierra: el barro y el hielo le pesan más.</summary>
        public bool Track { get; internal set; }

        /// <summary>Fracción de la marcha que quita el tiempo en curso en esta ruta [0, 1).</summary>
        public double WeatherSlow { get; internal set; }

        /// <summary>Riesgo que añade el tiempo en curso (fracción).</summary>
        public double WeatherRisk { get; internal set; }

        /// <summary>Exposición al tiempo: 0 sin efecto, 1 moderada, 2 seria.</summary>
        public int WeatherLevel { get; internal set; }

        /// <summary>Nivel de color del criterio en vigor: 0 verde, 1 ámbar, 2 rojo.</summary>
        public int Shade { get; internal set; }

        public bool Selected { get; internal set; }

        public string Hint { get; internal set; } = string.Empty;
    }

    /// <summary>Convoy situado sobre su tramo con su rumbo.</summary>
    public sealed class MapConvoyMark
    {
        public int Number { get; internal set; }

        /// <summary>"C7".</summary>
        public string Label { get; internal set; } = string.Empty;

        public double X { get; internal set; }

        public double Y { get; internal set; }

        /// <summary>Rumbo en coordenadas normalizadas (cero parado).</summary>
        public double Dx { get; internal set; }

        public double Dy { get; internal set; }

        public ConvoyPhase Phase { get; internal set; }

        public bool Halted { get; internal set; }

        public bool Contact { get; internal set; }

        public bool Escorted { get; internal set; }

        public bool Hit { get; internal set; }

        public bool Returning { get; internal set; }

        /// <summary>Sin enlace con la red de tránsito: situado en su última posición conocida (0.0.39).</summary>
        public bool Lost { get; internal set; }

        /// <summary>Alarma por falta de noticias (0.0.39).</summary>
        public bool NoNews { get; internal set; }

        public bool Selected { get; internal set; }

        public string Hint { get; internal set; } = string.Empty;
    }

    /// <summary>Estación o repetidor de la red de tránsito con su alcance (0.0.39).</summary>
    public sealed class MapRadioMark
    {
        public string Id { get; internal set; } = string.Empty;

        /// <summary>"RPT" en los repetidores; vacío en las estaciones de los nodos.</summary>
        public string Label { get; internal set; } = string.Empty;

        public double X { get; internal set; }

        public double Y { get; internal set; }

        /// <summary>Alcance nominal en fracción del ancho del plano.</summary>
        public double R { get; internal set; }

        public bool Relay { get; internal set; }

        public bool Operational { get; internal set; }

        public bool Down { get; internal set; }

        public bool Working { get; internal set; }

        public string Hint { get; internal set; } = string.Empty;
    }

    /// <summary>Vuelo situado sobre la recta Base Central–puesto.</summary>
    public sealed class MapSortieMark
    {
        public int Number { get; internal set; }

        /// <summary>"V3".</summary>
        public string Label { get; internal set; } = string.Empty;

        public double X { get; internal set; }

        public double Y { get; internal set; }

        public double X1 { get; internal set; }

        public double Y1 { get; internal set; }

        public double X2 { get; internal set; }

        public double Y2 { get; internal set; }

        public AirPhase Phase { get; internal set; }

        public bool Drop { get; internal set; }

        public bool Hit { get; internal set; }

        public bool Selected { get; internal set; }

        public string Hint { get; internal set; } = string.Empty;
    }

    /// <summary>Restos en ruta situados sobre su ruta (0.0.38).</summary>
    public sealed class MapSalvageMark
    {
        public int Number { get; internal set; }

        /// <summary>"R4".</summary>
        public string Label { get; internal set; } = string.Empty;

        public double X { get; internal set; }

        public double Y { get; internal set; }

        public SalvageSource Source { get; internal set; }

        public bool Cargo { get; internal set; }

        /// <summary>Hay un equipo en camino o cargando.</summary>
        public bool Assigned { get; internal set; }

        /// <summary>Fracción de vida consumida antes del saqueo total.</summary>
        public double Elapsed { get; internal set; }

        public bool Selected { get; internal set; }

        public string Hint { get; internal set; } = string.Empty;
    }

    /// <summary>Equipo de recuperación situado sobre su itinerario (0.0.38).</summary>
    public sealed class MapTeamMark
    {
        public int Index { get; internal set; }

        /// <summary>"RC1".</summary>
        public string Label { get; internal set; } = string.Empty;

        public double X { get; internal set; }

        public double Y { get; internal set; }

        public SalvageTeamPhase Phase { get; internal set; }

        public bool Halted { get; internal set; }

        /// <summary>Sin enlace con la red de tránsito: situado en su última posición conocida (0.0.39).</summary>
        public bool Lost { get; internal set; }

        public bool Selected { get; internal set; }

        public string Hint { get; internal set; } = string.Empty;
    }

    /// <summary>Incidencia situada con su antigüedad.</summary>
    public sealed class MapIncidentMark
    {
        public int Number { get; internal set; }

        public MapIncidentKind Kind { get; internal set; }

        public double X { get; internal set; }

        public double Y { get; internal set; }

        /// <summary>Antigüedad relativa a la permanencia (0 recién ocurrida, 1 a punto de retirarse).</summary>
        public double Age { get; internal set; }

        /// <summary>"D+1 14:20 · EMBOSCADA · HACE 2 H 10 MIN".</summary>
        public string Title { get; internal set; } = string.Empty;

        public string Text { get; internal set; } = string.Empty;

        public Precedence Precedence { get; internal set; }

        public bool Selected { get; internal set; }
    }

    /// <summary>
    /// Plano de operaciones de la pestaña MAPA (0.0.36): red de rutas con riesgo, situación y
    /// tráfico; convoyes situados sobre su tramo con rumbo y detenciones; vuelos sobre su recta;
    /// incidencias situadas de las últimas 24 h; anillos de autonomía de los puestos; capas
    /// conmutables, selección con ficha de detalle y órdenes desde el plano (convoy de palés o de
    /// combustible, aterrizaje o lanzamiento, cerrar o reabrir ruta y priorizar despeje).
    /// </summary>
    public sealed class LogisticsMapModel
    {
        /// <summary>Días de autonomía que llenan el anillo.</summary>
        public const double RingDays = 3;

        public const double LowDays = 1.5;

        public const double CriticalDays = 0.75;

        /// <summary>Margen del plano alrededor de los nodos, en km de catálogo.</summary>
        public const double MarginKm = 4;

        public const int MaxRows = 12;

        private readonly List<MapNodeMark> _nodes = new List<MapNodeMark>();
        private readonly List<MapEdgeMark> _edges = new List<MapEdgeMark>();
        private readonly List<MapConvoyMark> _convoys = new List<MapConvoyMark>();
        private readonly List<MapSortieMark> _sorties = new List<MapSortieMark>();
        private readonly List<MapIncidentMark> _incidents = new List<MapIncidentMark>();
        private readonly List<MapIncidentMark> _rows = new List<MapIncidentMark>();
        private readonly List<MapSalvageMark> _salvage = new List<MapSalvageMark>();
        private readonly List<MapTeamMark> _teams = new List<MapTeamMark>();
        private readonly List<string> _selection = new List<string>();
        private readonly bool[] _layers = { true, true, true, true, true, true };
        private readonly List<MapRadioMark> _radio = new List<MapRadioMark>();
        private SimulationContext _context;
        private readonly SalvageModel _salvageModel = new SalvageModel();
        private SalvageSiteRow _siteRow;
        private SalvageTeamRow _teamRow;
        private readonly RouteMapModel _routes = new RouteMapModel();
        private readonly ConvoyModel _convoyModel = new ConvoyModel();
        private readonly AirliftModel _air = new AirliftModel();
        private double _minX, _maxY, _spanX = 1, _spanY = 1;
        private int _shape = -1;
        private ConvoySectorRow _sectorRow;
        private AirTargetRow _targetRow;
        private RouteEdgeState _edgeState;
        private RoadWork _work;
        private readonly List<RoadWork> _routeWorks = new List<RoadWork>();
        private readonly RefreshGate _gate = new RefreshGate();
        private readonly TextComposer _text = new TextComposer();
        private int _localRevision;
        private int _lines;

        // Lo último que compuso la acción de obra (0.0.95): la ficha los vacía al empezar y así conservan su cadena.
        private string _workAction, _workBlock;

        public bool Visible { get; private set; }

        /// <summary>Veces que ha recompuesto (0.0.95): la puerta decide cuándo; los textos que no cambian conservan su cadena.</summary>
        public int Compositions { get; private set; }

        public bool Alert { get; private set; }

        public bool Night { get; private set; }

        /// <summary>Ancho / alto del plano en km: la vista conserva la escala.</summary>
        public double Aspect { get; private set; } = 1;

        /// <summary>"SITUACIÓN: 3 CONVOYES EN MARCHA (1 DETENIDO) · 1 VUELO · …".</summary>
        public string StatusText { get; private set; } = string.Empty;

        /// <summary>"D+1 14:20 · DÍA · RIESGO ×1".</summary>
        public string ClockText { get; private set; } = string.Empty;

        /// <summary>"ESCALA: 10 KM".</summary>
        public string ScaleText { get; private set; } = string.Empty;

        /// <summary>Fracción del ancho del plano que representan 10 km.</summary>
        public double ScaleFraction { get; private set; }

        public IReadOnlyList<MapNodeMark> Nodes => _nodes;

        public IReadOnlyList<MapEdgeMark> Edges => _edges;

        public IReadOnlyList<MapConvoyMark> Convoys => _convoys;

        public IReadOnlyList<MapSortieMark> Sorties => _sorties;

        public IReadOnlyList<MapIncidentMark> Incidents => _incidents;

        /// <summary>Restos en ruta (capa SALVAMENTO, 0.0.38).</summary>
        public IReadOnlyList<MapSalvageMark> Salvage => _salvage;

        /// <summary>Estaciones y repetidores de la red de tránsito (capa RADIO, 0.0.39).</summary>
        public IReadOnlyList<MapRadioMark> Radio => _radio;

        /// <summary>Equipos de recuperación fuera de Base Central (capa SALVAMENTO, 0.0.38).</summary>
        public IReadOnlyList<MapTeamMark> Teams => _teams;

        /// <summary>Incidencias recientes, de la más nueva a la más antigua (como mucho 12).</summary>
        public IReadOnlyList<MapIncidentMark> IncidentRows => _rows;

        public string IncidentsText { get; private set; } = string.Empty;

        public MapSelectionKind SelectionKind { get; private set; }

        public string SelectionId { get; private set; } = string.Empty;

        public string SelectionTitle { get; private set; } = string.Empty;

        public IReadOnlyList<string> SelectionLines => _selection;

        public bool HasSectorActions { get; private set; }

        public bool CanPallets { get; private set; }

        public bool CanFuel { get; private set; }

        public bool CanLand { get; private set; }

        public bool CanDrop { get; private set; }

        public string PalletBlock { get; private set; } = string.Empty;

        public string FuelBlock { get; private set; } = string.Empty;

        public string LandBlock { get; private set; } = string.Empty;

        public string DropBlock { get; private set; } = string.Empty;

        public bool HasRouteActions { get; private set; }

        /// <summary>"CERRAR RUTA" o "REABRIR RUTA".</summary>
        public string CloseText { get; private set; } = string.Empty;

        public bool CanPrioritize { get; private set; }

        public string PrioritizeBlock { get; private set; } = string.Empty;

        /// <summary>La ruta seleccionada tiene una obra de vías por ordenar o en la cola (0.0.37).</summary>
        public bool HasWorkAction { get; private set; }

        /// <summary>"ORDENAR APERTURA" / "PRIORIZAR OBRA".</summary>
        public string WorkActionText { get; private set; } = string.Empty;

        public bool CanWork { get; private set; }

        /// <summary>Motivo por el que no se puede ordenar (o detalle de la obra).</summary>
        public string WorkBlock { get; private set; } = string.Empty;

        /// <summary>Restos o equipo de recuperación seleccionado (0.0.38).</summary>
        public bool HasSalvageAction { get; private set; }

        /// <summary>"RECUPERAR RESTOS" o "REPLEGAR EQUIPO".</summary>
        public string SalvageActionText { get; private set; } = string.Empty;

        public bool CanSalvage { get; private set; }

        public string SalvageBlock { get; private set; } = string.Empty;

        /// <summary>Cambia cuando cambia el número de marcas de algún tipo.</summary>
        public int StructureRevision { get; private set; }

        /// <summary>Cambia cuando el dibujo del plano debe repintarse.</summary>
        public int PaintRevision { get; private set; }

        private long _paintKey = long.MinValue;

        public bool IsOn(MapLayer layer) => _layers[(int)layer];

        public void Toggle(MapLayer layer)
        {
            _layers[(int)layer] = !_layers[(int)layer];
            _localRevision++;
            PaintRevision++;
            StructureRevision++;
        }

        public static string LayerLabel(MapLayer layer)
        {
            switch (layer)
            {
                case MapLayer.Convoys: return "CONVOYES";
                case MapLayer.Air: return "PUENTE AÉREO";
                case MapLayer.Threat: return "AMENAZA E INCIDENCIAS";
                case MapLayer.Sustainment: return "SOSTENIMIENTO";
                case MapLayer.Salvage: return "SALVAMENTO";
                default: return "RADIO";
            }
        }

        /// <summary>Leyenda del plano.</summary>
        public static readonly string[] Legend =
        {
            "RUTA: VERDE RIESGO BAJO · ÁMBAR MEDIO · ROJO ALTO · GRUESA: ITINERARIO ELEGIDO",
            "DISCONTINUA: FIRME DAÑADO · ROJA CON ASPAS: BLOQUEADA · GRIS: CERRADA POR EL MANDO",
            "HALO ROJO: ACTIVIDAD HOSTIL EN LA RUTA",
            "ANILLO DEL PUESTO: AUTONOMÍA SOBRE 3 DÍAS · ÁMBAR BAJO 1.5 DÍAS · ROJO BAJO 0.75",
            "▲ CONVOY EN MARCHA (ÁMBAR DE REGRESO, ROJO DETENIDO POR CONTACTO) · ■ DETENIDO",
            "◆ CELESTE: VUELO SOBRE SU RECTA · × INCIDENCIA (SE DESVANECE EN 24 H)",
            "PUNTEADO TENUE: VÍA SECUNDARIA SIN ABRIR · ◆ ÁMBAR: OBRA DE VÍAS EN CURSO",
            "R: RESTOS EN RUTA (ÁMBAR CON CARGA DE CONVOY) · RC: EQUIPO DE RECUPERACIÓN",
            "RADIO: ANILLO DE ALCANCE (DISCONTINUO: REPETIDOR SIN INSTALAR O CAÍDO) · C3?: SIN ENLACE, ÚLTIMA POSICIÓN CONOCIDA",
            "COLOR POR SATURACIÓN: VERDE FLUIDA (BAJO LA MITAD DE SU CAPACIDAD) · ÁMBAR DENSA · ROJO SATURADA, LA MARCHA CAE POR CONGESTIÓN",
            "COLOR POR CLIMA: VERDE SIN EFECTO · ÁMBAR MARCHA −10 % O RIESGO AÑADIDO · ROJO MARCHA −30 % O RIESGO +25 %; TRAMA SOBRE EL PLANO: LLUVIA, NIEBLA, TEMPORAL",
        };

        /// <summary>Carga a partir de la cual una ruta se marca DENSA.</summary>
        public const double DenseLoad = 0.5;

        /// <summary>Criterio de color de las rutas en vigor (0.0.81).</summary>
        public MapRouteShade RouteShade { get; private set; }

        public void SetRouteShade(MapRouteShade shade)
        {
            if (RouteShade == shade) return;
            RouteShade = shade;
            for (int i = 0; i < _edges.Count; i++) _edges[i].Shade = ShadeOf(_edges[i], shade);
            PaintRevision++;
        }

        public static string ShadeLabel(MapRouteShade shade)
        {
            switch (shade)
            {
                case MapRouteShade.Load: return "SATURACIÓN";
                case MapRouteShade.Weather: return "CLIMA";
                default: return "RIESGO";
            }
        }

        public static string LoadLabel(MapLoadBand band)
        {
            switch (band)
            {
                case MapLoadBand.Dense: return "DENSA";
                case MapLoadBand.Saturated: return "SATURADA";
                default: return "FLUIDA";
            }
        }

        /// <summary>Banda de carga de una ruta: fluida bajo la mitad de su capacidad, saturada al superarla.</summary>
        public static MapLoadBand LoadBandOf(double load) => load > 1 + 1e-9 ? MapLoadBand.Saturated : load >= DenseLoad - 1e-9 ? MapLoadBand.Dense : MapLoadBand.Free;

        /// <summary>Nivel de color de una ruta según el criterio: 0 verde, 1 ámbar, 2 rojo (3 cortada en riesgo).</summary>
        public static int ShadeOf(MapEdgeMark m, MapRouteShade shade)
        {
            if (m == null) return 0;
            switch (shade)
            {
                case MapRouteShade.Load: return (int)m.LoadBand;
                case MapRouteShade.Weather: return m.WeatherLevel;
                default: return (int)m.Band;
            }
        }

        /// <summary>Exposición de una ruta al tiempo: 2 si pierde un 30 % de marcha o suma un 25 % de riesgo, 1 con cualquier efecto.</summary>
        public static int WeatherLevelOf(double slow, double risk)
        {
            if (slow >= 0.30 - 1e-9 || risk >= 0.25 - 1e-9) return 2;
            if (slow >= 0.05 - 1e-9 || risk > 1e-9) return 1;
            return 0;
        }

        /// <summary>Fracción de marcha que quita un estado del tiempo en una vía (las pistas suman su efecto propio).</summary>
        public static double WeatherSlowOf(WeatherDefinition d, bool track)
        {
            if (d == null) return 0;
            double factor = Math.Max(0, 1 + d.Effect(StatKeys.LogisticsSpeed));
            if (track) factor *= Math.Max(0.05, 1 + d.Effect(StatKeys.TrackSpeed));
            return Math.Max(0, Math.Min(1, 1 - factor));
        }

        /// <summary>Hay parte meteorológico (catálogo de tiempo cargado y servicio en marcha).</summary>
        public bool HasWeather { get; private set; }

        public string WeatherName { get; private set; } = string.Empty;

        public string WeatherCode { get; private set; } = string.Empty;

        /// <summary>Gravedad del tiempo en curso (0 a 3).</summary>
        public int WeatherSeverity { get; private set; }

        public WeatherVisual WeatherVisual { get; private set; }

        /// <summary>Intensidad de la trama del tiempo sobre el plano [0, 1].</summary>
        public double WeatherIntensity { get; private set; }

        /// <summary>Línea del tiempo en curso: nombre, resumen y desde cuándo.</summary>
        public string WeatherText { get; private set; } = string.Empty;

        public string WeatherEffectsText { get; private set; } = string.Empty;

        /// <summary>Previsión: próximo estado y hora, o SIN CAMBIOS PREVISTOS.</summary>
        public string ForecastText { get; private set; } = string.Empty;

        /// <summary>El próximo estado es grave y llega en menos de una hora.</summary>
        public bool WeatherWarning { get; private set; }

        /// <summary>Despegues suspendidos por el tiempo.</summary>
        public bool Grounded { get; private set; }

        /// <summary>Estados anteriores, el más reciente primero.</summary>
        public IReadOnlyList<string> WeatherHistory => _weatherHistory;

        /// <summary>Rutas densas y saturadas en la última lectura.</summary>
        public int DenseRoutes { get; private set; }

        public int SaturatedRoutes { get; private set; }

        public string LoadText { get; private set; } = string.Empty;

        private readonly List<string> _weatherHistory = new List<string>();
        private WeatherDefinition _weather;

        /// <summary>Máximo de estados anteriores que se muestran.</summary>
        public const int HistoryRows = 6;

        public void Select(MapSelectionKind kind, string id)
        {
            SelectionKind = id == null ? MapSelectionKind.None : kind;
            SelectionId = id ?? string.Empty;
            _localRevision++;
            PaintRevision++;
        }

        public void ClearSelection() => Select(MapSelectionKind.None, null);

        public void Refresh(GameManager game)
        {
            RouteNetworkState network;
            if (game == null || !game.Context.Services.TryGet(out network) || !network.HasNetwork || !RouteNetworkSystem.IsUnlocked(game.Context))
            {
                Visible = false;
                _gate.Reset();
                return;
            }

            Visible = true;
            SimulationContext context = game.Context;
            _context = context;
            if (Unchanged(game, network))
            {
                AgeIncidents(context);
                return;
            }

            using RefreshGate.Reading reads = _gate.Record();
            Compositions++;
            _routes.Refresh(game);
            _convoyModel.Refresh(game);
            _air.Refresh(game);
            _salvageModel.Refresh(game);
            ConvoyState convoys;
            AirliftState air;
            OutpostState outposts;
            DepotState depots;
            MapIncidentLog log;
            RoadWorksState works;
            EconomyState economy;
            SalvageState salvage;
            context.Services.TryGet(out salvage);
            TransitRadioState radio;
            if (!context.Services.TryGet(out radio) || !radio.HasCatalog || !TransitRadio.IsUnlocked(context)) radio = null;
            context.Services.TryGet(out works);
            context.Services.TryGet(out economy);
            context.Services.TryGet(out convoys);
            context.Services.TryGet(out air);
            context.Services.TryGet(out outposts);
            context.Services.TryGet(out depots);
            context.Services.TryGet(out log);

            Project(network.Catalog);
            Night = network.Phase == DayPhase.Night;
            long tick = context.Clock.CurrentTick;
            int tps = context.Clock.TicksPerSecond;
            WeatherState weather;
            if (!context.Services.TryGet(out weather) || !weather.Started) weather = null;
            BindWeather(weather, network.Minute);
            // Textos compuestos (0.0.95): los mismos que antes, y la misma cadena si no cambian.
            context.Calendar.TimeAtTick(tick).AddTo(_text.Begin()).Add(" · ").Add(network.Phase.ToLabel()).Add(" · RIESGO ×")
                .Add(RouteNetworkState.PhaseRisk(network.Phase), "0.0#");
            if (HasWeather) _text.Add(" · ").Add(WeatherName);
            ClockText = _text.Text(ClockText);

            BindEdges(network, convoys, works);
            BindNodes(context, network, convoys, air, outposts, depots);
            BindConvoys(convoys, radio);
            BindSorties(network, air);
            BindSalvage(network, salvage, radio);
            BindRadio(context, network, radio);
            BindIncidents(context, log, tick, tps);
            Status(network, convoys, air, outposts, context, log, tick, tps);
            BindSelection(context, network, convoys, air, outposts, depots, log, tick, tps, works, economy, salvage);
            if (_selection.Count > _lines) _selection.RemoveRange(_lines, _selection.Count - _lines);

            int shape = _nodes.Count * 1000000 + _edges.Count * 10000 + _convoys.Count * 1000 + _sorties.Count * 100 + _incidents.Count
                + _salvage.Count * 7919 + _teams.Count * 104729 + _radio.Count * 1299709;
            if (shape != _shape)
            {
                _shape = shape;
                StructureRevision++;
            }

            long key = PaintKey();
            if (key != _paintKey)
            {
                _paintKey = key;
                PaintRevision++;
            }
        }

        // Puerta de refresco (0.0.95): la firma común de la logística (los estados de la pestaña, que cambian en el
        // minuto o por una orden, y entre minutos las existencias de Base Central), las capas y la selección. De cada
        // incidencia firma lo que el plano escribe de su edad: si sigue a la vista y sus minutos enteros («HACE …»,
        // «SE RETIRA … EN …»). La edad continua de las marcas corre con cada ciclo y se pone al día sin recomponer.
        private bool Unchanged(GameManager game, RouteNetworkState network)
        {
            SimulationContext context = game.Context;
            MapIncidentLog log;
            WeatherState weather;
            _gate.Begin(game);
            _gate.Add(network.Revision);
            _gate.Add(_localRevision);
            LogisticsSignature.Add(_gate, context);
            // El parte del tiempo y su historial, por si cambian fuera de un ciclo (una partida cargada encima, una prueba).
            _gate.Add(context.Services.TryGet(out weather) ? weather.Revision : -1);
            if (context.Services.TryGet(out log))
            {
                _gate.Add(log.Revision);
                long tick = context.Clock.CurrentTick;
                int tps = context.Clock.TicksPerSecond;
                for (int i = 0; i < log.Incidents.Count; i++)
                {
                    double age = MapIncidentLog.AgeMinutes(log.Incidents[i], tick, tps);
                    _gate.Add(age <= MapIncidentLog.RetentionMinutes ? Math.Floor(age) : -1);
                }
            }

            return !_gate.End();
        }

        // Con el plano sin cambios, la edad continua de las marcas y las filas de incidencias, con la cuenta de Fill
        // (0.0.95). Son las de la última composición y en el mismo orden: las incidencias a la vista no han cambiado.
        private void AgeIncidents(SimulationContext context)
        {
            MapIncidentLog log;
            if ((_incidents.Count == 0 && _rows.Count == 0) || !context.Services.TryGet(out log)) return;
            long tick = context.Clock.CurrentTick;
            int tps = context.Clock.TicksPerSecond;
            int k = 0, r = 0;
            for (int i = log.Incidents.Count - 1; i >= 0 && (k < _incidents.Count || r < _rows.Count); i--)
            {
                double age = MapIncidentLog.AgeMinutes(log.Incidents[i], tick, tps);
                if (age > MapIncidentLog.RetentionMinutes) continue;
                double relative = Math.Max(0, Math.Min(1, age / MapIncidentLog.RetentionMinutes));
                if (k < _incidents.Count) _incidents[k++].Age = relative;
                if (r < _rows.Count) _rows[r++].Age = relative;
            }

            long key = PaintKey();
            if (key != _paintKey)
            {
                _paintKey = key;
                PaintRevision++;
            }
        }

        private void Project(GameCatalog catalog)
        {
            var nodes = catalog.RouteNodes;
            double minX = double.PositiveInfinity, maxX = double.NegativeInfinity, minY = double.PositiveInfinity, maxY = double.NegativeInfinity;
            for (int i = 0; i < nodes.Count; i++)
            {
                minX = Math.Min(minX, nodes[i].X);
                maxX = Math.Max(maxX, nodes[i].X);
                minY = Math.Min(minY, nodes[i].Y);
                maxY = Math.Max(maxY, nodes[i].Y);
            }

            if (nodes.Count == 0) minX = maxX = minY = maxY = 0;
            _minX = minX - MarginKm;
            _maxY = maxY + MarginKm;
            _spanX = Math.Max(1, maxX - minX + 2 * MarginKm);
            _spanY = Math.Max(1, maxY - minY + 2 * MarginKm);
            Aspect = _spanX / _spanY;
            ScaleFraction = 10 / _spanX;
            ScaleText = "10 KM";
        }

        /// <summary>Punto del plano en coordenadas normalizadas (Y hacia abajo).</summary>
        public double NX(MapPoint p) => (p.X - _minX) / _spanX;

        public double NY(MapPoint p) => (_maxY - p.Y) / _spanY;

        private void BindEdges(RouteNetworkState network, ConvoyState convoys, RoadWorksState works)
        {
            Resize(_edges, network.Edges.Count);
            int dense = 0, saturated = 0;
            for (int i = 0; i < network.Edges.Count; i++)
            {
                RouteEdgeState e = network.Edges[i];
                RouteEdgeView view = i < _routes.Edges.Count ? _routes.Edges[i] : null;
                MapEdgeMark m = _edges[i];
                RouteDefinition d = e.Definition;
                m.Id = d.Id;
                m.Name = d.Name;
                MapPoint a = MapGeometry.Of(d.From), b = MapGeometry.Of(d.To);
                m.X1 = NX(a);
                m.Y1 = NY(a);
                m.X2 = NX(b);
                m.Y2 = NY(b);
                m.Blocked = e.Status == RouteStatus.Blocked;
                m.Degraded = e.Status == RouteStatus.Degraded;
                m.Closed = e.Closed;
                m.Activity = Math.Max(0, Math.Min(1, e.Activity));
                m.Band = view != null ? view.Band : RiskBand.Low;
                m.OnRoute = view != null && view.OnRoute;
                int traffic = 0;
                if (convoys != null)
                {
                    for (int k = 0; k < convoys.Convoys.Count; k++)
                    {
                        if (convoys.Convoys[k].Leg == e) traffic++;
                    }
                }

                m.Traffic = traffic;
                m.Unopened = !e.Opened;
                m.Works = false;
                m.WorksFraction = 0;
                if (works != null)
                {
                    for (int k = 0; k < works.Works.Count; k++)
                    {
                        RoadWork w = works.Works[k];
                        if (!w.Ordered || w.Definition.Route != d) continue;
                        m.Works = true;
                        m.WorksFraction = Math.Max(m.WorksFraction, w.Fraction);
                    }
                }

                m.Capacity = e.Capacity;
                m.Load = e.Load;
                m.LoadBand = LoadBandOf(m.Load);
                m.Congestion = e.Congestion;
                if (m.LoadBand == MapLoadBand.Dense) dense++;
                else if (m.LoadBand == MapLoadBand.Saturated) saturated++;
                m.Track = e.Road == RoadClass.Track;
                m.WeatherSlow = WeatherSlowOf(_weather, m.Track);
                m.WeatherRisk = _weather != null ? Math.Max(0, _weather.Effect(StatKeys.LogisticsRisk)) : 0;
                m.WeatherLevel = WeatherLevelOf(m.WeatherSlow, m.WeatherRisk);
                m.Shade = ShadeOf(m, RouteShade);
                m.Selected = SelectionKind == MapSelectionKind.Edge && SelectionId == d.Id;
                RouteNetworkSystem.AddLabel(_text.Begin(), d).Add(" · ").Add(RoadClasses.Label(e.Road)).Add(" · ");
                RouteNetworkSystem.AddKm(_text, d.DistanceKm).Add(" · ");
                RouteMapModel.AddStatusOf(_text, e).Add(" · RIESGO ");
                RouteNetworkSystem.AddPercent(_text, network.Risk(e));
                if (traffic > 0) _text.Add(" · ").Add(traffic).Add(traffic == 1 ? " CONVOY EN LA RUTA" : " CONVOYES EN LA RUTA");
                if (m.LoadBand != MapLoadBand.Free) _text.Add(" · ").Add(LoadLabel(m.LoadBand)).Add(" (").Add(e.Traffic).Add('/').Add(m.Capacity).Add(')');
                if (m.WeatherLevel > 0) WeatherEffects.AddPercent(_text.Add(" · ").Add(WeatherCode).Add(" MARCHA "), -m.WeatherSlow);
                if (m.Works) _text.Add(" · OBRA DE VÍAS ").Add(m.WorksFraction * 100, "0").Add(" %");
                m.Hint = _text.Text(m.Hint);
            }

            DenseRoutes = dense;
            SaturatedRoutes = saturated;
            if (saturated + dense == 0)
            {
                LoadText = "RED FLUIDA";
                return;
            }

            _text.Begin();
            if (saturated > 0) _text.Add(saturated).Add(saturated == 1 ? " RUTA SATURADA" : " RUTAS SATURADAS");
            if (saturated > 0 && dense > 0) _text.Add(" · ");
            if (dense > 0) _text.Add(dense).Add(dense == 1 ? " RUTA DENSA" : " RUTAS DENSAS");
            LoadText = _text.Text(LoadText);
        }

        /// <summary>Parte meteorológico del plano (0.0.81): estado en curso, efectos, previsión e historial.</summary>
        private void BindWeather(WeatherState weather, long minute)
        {
            _weather = weather != null ? weather.Current : null;
            HasWeather = _weather != null;
            if (!HasWeather)
            {
                _weatherHistory.Clear();
                WeatherName = WeatherCode = WeatherText = WeatherEffectsText = ForecastText = string.Empty;
                WeatherSeverity = 0;
                WeatherVisual = WeatherVisual.Clear;
                WeatherIntensity = 0;
                WeatherWarning = Grounded = false;
                return;
            }

            WeatherDefinition d = _weather;
            WeatherName = d.Name;
            WeatherCode = d.Abbreviation;
            WeatherSeverity = d.Severity;
            WeatherVisual = d.Visual;
            WeatherIntensity = Math.Max(0, Math.Min(1, d.Intensity));
            Grounded = weather.Grounded;
            WeatherState.AddClock(_text.Begin().Add(d.Name).Add(" · ").Add(d.Summary).Add(" · DESDE LAS "), weather.Since).Add(" (");
            WeatherText = WeatherState.AddSpan(_text, Math.Max(0, minute - weather.Since)).Add(')').Text(WeatherText);
            WeatherEffects.AddText(_text.Begin(), d);
            if (_text.Length == 0) _text.Add("SIN EFECTO SOBRE LAS OPERACIONES");
            if (Grounded) _text.Add(" · DESPEGUES DEL PUENTE AÉREO SUSPENDIDOS");
            WeatherEffectsText = _text.Text(WeatherEffectsText);
            WeatherWarning = false;
            if (!weather.HasForecast || weather.Next == null)
            {
                ForecastText = "SIN CAMBIOS PREVISTOS";
            }
            else
            {
                long left = Math.Max(0, weather.Until - minute);
                WeatherWarning = weather.Next.Severity >= WeatherState.WarningSeverity && left <= WeatherState.WarningMinutes;
                WeatherState.AddClock(_text.Begin().Add("PREVISTO ").Add(weather.Next.Name).Add(" HACIA LAS "), weather.Until).Add(" (EN ");
                WeatherState.AddSpan(_text, left).Add(')');
                if (weather.Next.Grounded) _text.Add(" · SUSPENDERÁ LOS DESPEGUES");
                ForecastText = _text.Text(ForecastText);
            }

            int rows = 0;
            for (int i = weather.History.Count - 1; i >= 0 && rows < HistoryRows; i--)
            {
                WeatherSpell spell = weather.History[i];
                if (spell.Definition == null) continue;
                WeatherState.AddClock(WeatherState.AddStamp(_text.Begin(), spell.From).Add('–'), spell.To).Add(" · ").Add(spell.Definition.Name).Add(" (");
                WeatherState.AddSpan(_text, spell.Minutes).Add(')');
                if (rows < _weatherHistory.Count) _weatherHistory[rows] = _text.Text(_weatherHistory[rows]);
                else _weatherHistory.Add(_text.ToString());
                rows++;
            }

            if (_weatherHistory.Count > rows) _weatherHistory.RemoveRange(rows, _weatherHistory.Count - rows);
        }

        private void BindNodes(SimulationContext context, RouteNetworkState network, ConvoyState convoys, AirliftState air, OutpostState outposts, DepotState depots)
        {
            var nodes = network.Catalog.RouteNodes;
            Resize(_nodes, nodes.Count);
            double factor = OutpostSystem.Factor(context);
            for (int i = 0; i < nodes.Count; i++)
            {
                RouteNodeDefinition d = nodes[i];
                MapNodeMark m = _nodes[i];
                MapPoint p = MapGeometry.Of(d);
                m.Id = d.Id;
                m.Callsign = d.Callsign;
                m.Name = d.Name;
                m.Kind = d.Kind;
                m.SectorId = d.Kind == RouteNodeKind.Outpost && d.Sector != null ? d.Sector.Id : string.Empty;
                m.X = NX(p);
                m.Y = NY(p);
                m.Selected = SelectionKind == MapSelectionKind.Node && SelectionId == d.Id;
                OutpostLink link = d.Kind == RouteNodeKind.Outpost ? network.Outpost(d) : null;
                m.Isolated = link != null && link.Isolated;
                m.Inbound = Inbound(d, convoys, air);
                m.HasRing = false;
                m.Ring = 0;
                m.Band = MapBand.Neutral;
                Outpost o = d.Kind == RouteNodeKind.Outpost && outposts != null ? outposts.At(d) : null;
                bool ring = o != null && o.Lines.Count > 0;
                double days = ring ? o.Autonomy(factor) : 0;
                if (ring)
                {
                    m.HasRing = true;
                    m.Ring = double.IsInfinity(days) ? 1 : Math.Max(0, Math.Min(1, days / RingDays));
                    m.Band = days < CriticalDays ? MapBand.Critical : days < LowDays ? MapBand.Low : MapBand.Ok;
                }

                ForwardDepot depot = d.Kind == RouteNodeKind.Depot ? DepotAt(depots, d) : null;
                if (depot != null) m.Band = depot.Operational ? MapBand.Ok : MapBand.Neutral;

                // La etiqueta de siempre (el depósito sobre el aislamiento, y este sobre la autonomía), compuesta una vez.
                _text.Begin().Add(d.Callsign);
                if (depot != null)
                {
                    if (depot.Operational) _text.Add(" · DEPÓSITO");
                    else Retaguardia.Logistics.Fleet.FleetSystem.AddPercent(_text.Add(" · EN OBRA "), depot.Progress);
                }
                else if (m.Isolated) _text.Add(" · AISLADO");
                else if (ring)
                {
                    _text.Add(" · ");
                    if (double.IsInfinity(days)) _text.Add('∞');
                    else _text.Add(days, "0.0");
                    _text.Add(" D");
                }

                m.Label = _text.Text(m.Label);
                _text.Begin().Add(d.Name);
                if (!string.IsNullOrEmpty(d.Description)) _text.Add(": ").AddUpperInvariant(d.Description);
                if (m.Inbound > 0) _text.Add(" · ").Add(m.Inbound).Add(" EN CAMINO");
                m.Hint = _text.Text(m.Hint);
            }
        }

        private static ForwardDepot DepotAt(DepotState depots, RouteNodeDefinition node)
        {
            if (depots == null) return null;
            for (int i = 0; i < depots.Depots.Count; i++)
            {
                if (depots.Depots[i].Node == node && depots.Depots[i].Status != DepotStatus.Planned) return depots.Depots[i];
            }

            return null;
        }

        private static int Inbound(RouteNodeDefinition node, ConvoyState convoys, AirliftState air)
        {
            int n = 0;
            if (convoys != null)
            {
                for (int i = 0; i < convoys.Convoys.Count; i++)
                {
                    Convoy c = convoys.Convoys[i];
                    if (c.Target == node && (c.Phase == ConvoyPhase.Loading || c.Phase == ConvoyPhase.Outbound)) n++;
                }
            }

            if (air != null)
            {
                for (int i = 0; i < air.Sorties.Count; i++)
                {
                    if (air.Sorties[i].Target == node && air.Sorties[i].Inbound) n++;
                }
            }

            return n;
        }

        private void BindConvoys(ConvoyState convoys, TransitRadioState radio)
        {
            int n = convoys != null && IsOn(MapLayer.Convoys) ? convoys.Convoys.Count : 0;
            Resize(_convoys, n);
            for (int i = 0; i < n; i++)
            {
                Convoy c = convoys.Convoys[i];
                MapConvoyMark m = _convoys[i];
                MapPoint p = MapGeometry.Of(c);
                MapPoint h = MapGeometry.Heading(c);
                m.Number = c.Number;
                m.X = NX(p);
                m.Y = NY(p);
                double dx = h.X / _spanX, dy = -h.Y / _spanY;
                double len = Math.Sqrt(dx * dx + dy * dy);
                m.Dx = len > 1e-12 ? dx / len : 0;
                m.Dy = len > 1e-12 ? dy / len : 0;
                m.Phase = c.Phase;
                m.Halted = c.Halt != ConvoyHalt.None;
                m.Contact = c.Halt == ConvoyHalt.Contact;
                m.Hit = c.Ambushes > 0 || c.Breakdowns > 0;
                m.Returning = c.Phase == ConvoyPhase.Return;
                m.Selected = SelectionKind == MapSelectionKind.Convoy && SelectionId == Id(c.Number);
                ConvoyRow row = ConvoyRowOf(c.Number);
                m.Escorted = row != null && row.Escorted;
                TransitTrack t = radio != null ? radio.ConvoyTrack(c.Number) : null;
                m.Lost = t != null && t.Contact == TransitContact.Lost;
                m.NoNews = t != null && t.NoNews > 0;
                _text.Begin().Add('C').Add(c.Number);
                if (m.Lost) _text.Add('?');
                m.Label = _text.Text(m.Label);
                if (m.Lost)
                {
                    Fog(m, t);
                    AddLost(_text.Begin(), t.Callsign, t);
                    if (t.NoNews > 0) _text.Add(" · SIN NOTICIAS");
                }
                else if (row != null) _text.Begin().Add(row.Title).Add(" · ").Add(row.PhaseText);
                else _text.Begin().Add(c.Label);

                m.Hint = _text.Text(m.Hint);
            }
        }

        /// <summary>Niebla de guerra (0.0.39): sin enlace, el plano muestra lo último que se sabe del convoy.</summary>
        private void Fog(MapConvoyMark m, TransitTrack t)
        {
            if (t.KnownPosition)
            {
                var known = new MapPoint(t.KnownX, t.KnownY);
                m.X = NX(known);
                m.Y = NY(known);
            }

            m.Dx = m.Dy = 0;
            m.Halted = true;
            m.Contact = false;
        }

        /// <summary>"C12 · SIN ENLACE DESDE LAS 1420 · ÚLTIMO PARTE: …" de un convoy o un equipo sin enlace (0.0.95: compuesto).</summary>
        private TextComposer AddLost(TextComposer into, string callsign, TransitTrack t)
        {
            into.Add(callsign).Add(" · SIN ENLACE DESDE LAS ");
            if (t.LostSince >= 0 && _context != null) TransitRadio.AddClock(into, _context, t.LostSince);
            else into.Add('—');
            return into.Add(" · ÚLTIMO PARTE: ").Add(t.KnownText.Length > 0 ? t.KnownText : "SIN PARTES");
        }

        /// <summary>Estaciones y repetidores con su alcance (capa RADIO, 0.0.39).</summary>
        private void BindRadio(SimulationContext context, RouteNetworkState network, TransitRadioState radio)
        {
            bool on = radio != null && IsOn(MapLayer.Radio);
            int n = on ? radio.Sites.Count : 0;
            Resize(_radio, n);
            double range = on ? TransitRadio.RangeFactor(context) : 1;
            for (int i = 0; i < n; i++)
            {
                RadioSiteState s = radio.Sites[i];
                MapRadioMark m = _radio[i];
                var p = new MapPoint(s.Definition.X, s.Definition.Y);
                m.Id = s.Definition.Id;
                m.Relay = s.Definition.Relay;
                m.Label = s.Definition.Relay ? "RPT" : string.Empty;
                m.X = NX(p);
                m.Y = NY(p);
                m.R = s.Definition.RangeKm * range / _spanX;
                m.Operational = s.Operational;
                m.Down = s.Down;
                m.Working = s.Work != RelayWork.None;
                string state = !s.Definition.Relay ? "ESTACIÓN FIJA" : s.Down ? "FUERA DE SERVICIO" : s.Installed ? "EN SERVICIO" : s.Work == RelayWork.Install ? "INSTALACIÓN EN CURSO" : "SIN INSTALAR";
                TransitRadio.AddKm(_text.Begin().Add(s.Definition.Name).Add(" · ").Add(state).Add(" · ALCANCE "), s.Definition.RangeKm * range);
                m.Hint = _text.Add(" KM").Text(m.Hint);
            }
        }

        private ConvoyRow ConvoyRowOf(int number)
        {
            for (int i = 0; i < _convoyModel.Convoys.Count; i++)
            {
                if (_convoyModel.Convoys[i].Number == number) return _convoyModel.Convoys[i];
            }

            return null;
        }

        private SortieRow SortieRowOf(int number)
        {
            for (int i = 0; i < _air.Sorties.Count; i++)
            {
                if (_air.Sorties[i].Number == number) return _air.Sorties[i];
            }

            return null;
        }

        private void BindSorties(RouteNetworkState network, AirliftState air)
        {
            int n = air != null && IsOn(MapLayer.Air) ? air.Sorties.Count : 0;
            Resize(_sorties, n);
            MapPoint home = MapGeometry.Of(network.Base);
            for (int i = 0; i < n; i++)
            {
                AirSortie s = air.Sorties[i];
                MapSortieMark m = _sorties[i];
                MapPoint p = MapGeometry.Of(s, network.Base);
                MapPoint target = MapGeometry.Of(s.Target);
                m.Number = s.Number;
                m.Label = _text.Begin().Add('V').Add(s.Number).Text(m.Label);
                m.X = NX(p);
                m.Y = NY(p);
                m.X1 = NX(home);
                m.Y1 = NY(home);
                m.X2 = NX(target);
                m.Y2 = NY(target);
                m.Phase = s.Phase;
                m.Drop = s.Mode == AirMode.Drop;
                m.Hit = s.Hit;
                m.Selected = SelectionKind == MapSelectionKind.Sortie && SelectionId == Id(s.Number);
                SortieRow row = SortieRowOf(s.Number);
                if (row != null) _text.Begin().Add(row.Title).Add(" · ").Add(row.PhaseText);
                else _text.Begin().Add(s.Label);
                m.Hint = _text.Text(m.Hint);
            }
        }

        /// <summary>Restos en ruta y equipos fuera de Base Central (capa SALVAMENTO, 0.0.38).</summary>
        private void BindSalvage(RouteNetworkState network, SalvageState salvage, TransitRadioState radio)
        {
            bool on = salvage != null && _salvageModel.Visible && IsOn(MapLayer.Salvage);
            int n = on ? salvage.Sites.Count : 0;
            Resize(_salvage, n);
            for (int i = 0; i < n; i++)
            {
                SalvageSite s = salvage.Sites[i];
                MapSalvageMark m = _salvage[i];
                MapPoint p = s.Point;
                SalvageSiteRow row = SiteRowOf(s.Number);
                m.Number = s.Number;
                m.Label = _text.Begin().Add('R').Add(s.Number).Text(m.Label);
                m.X = NX(p);
                m.Y = NY(p);
                m.Source = s.Kind.Source;
                m.Cargo = row != null && row.Cargo;
                m.Assigned = s.Team != 0;
                m.Elapsed = row != null ? row.Elapsed : 0;
                m.Selected = SelectionKind == MapSelectionKind.Site && SelectionId == Id(s.Number);
                if (row != null) _text.Begin().Add(row.Title).Add(" · ").Add(row.StateText);
                else _text.Begin().Add(s.Title);
                m.Hint = _text.Text(m.Hint);
            }

            int away = 0;
            if (on)
            {
                for (int i = 0; i < salvage.Teams.Count; i++)
                {
                    if (salvage.Teams[i].Away) away++;
                }
            }

            Resize(_teams, away);
            int k = 0;
            for (int i = 0; on && i < salvage.Teams.Count; i++)
            {
                SalvageTeam t = salvage.Teams[i];
                if (!t.Away) continue;
                MapTeamMark m = _teams[k++];
                MapPoint p = t.PointOn(network);
                SalvageTeamRow row = TeamRowOf(t.Index);
                m.Index = t.Index;
                m.X = NX(p);
                m.Y = NY(p);
                m.Phase = t.Phase;
                m.Halted = row != null && row.Halted;
                m.Selected = SelectionKind == MapSelectionKind.Team && SelectionId == Id(t.Index);
                TransitTrack track = radio != null ? radio.Track(TransitRadioState.TeamKey(t.Index)) : null;
                m.Lost = track != null && track.Contact == TransitContact.Lost;
                _text.Begin().Add("RC").Add(t.Index);
                if (m.Lost) _text.Add('?');
                m.Label = _text.Text(m.Label);
                if (m.Lost)
                {
                    if (track.KnownPosition)
                    {
                        var known = new MapPoint(track.KnownX, track.KnownY);
                        m.X = NX(known);
                        m.Y = NY(known);
                    }

                    // Con el indicativo del equipo, no el de la pista, como antes.
                    AddLost(_text.Begin(), t.Callsign, track);
                }
                else if (row != null) _text.Begin().Add(row.Callsign).Add(" · ").Add(row.PhaseText).Add(" · ").Add(row.DetailText);
                else _text.Begin().Add(t.Callsign);

                m.Hint = _text.Text(m.Hint);
            }
        }

        private SalvageSiteRow SiteRowOf(int number)
        {
            for (int i = 0; i < _salvageModel.Sites.Count; i++)
            {
                if (_salvageModel.Sites[i].Number == number) return _salvageModel.Sites[i];
            }

            return null;
        }

        private SalvageTeamRow TeamRowOf(int index)
        {
            for (int i = 0; i < _salvageModel.Teams.Count; i++)
            {
                if (_salvageModel.Teams[i].Index == index) return _salvageModel.Teams[i];
            }

            return null;
        }

        private void BindIncidents(SimulationContext context, MapIncidentLog log, long tick, int tps)
        {
            int live = 0;
            if (log != null)
            {
                for (int i = 0; i < log.Incidents.Count; i++)
                {
                    if (MapIncidentLog.AgeMinutes(log.Incidents[i], tick, tps) <= MapIncidentLog.RetentionMinutes) live++;
                }
            }

            int n = IsOn(MapLayer.Threat) ? live : 0;
            Resize(_incidents, n);
            int rows = Math.Min(MaxRows, live);
            Resize(_rows, rows);
            int k = 0, r = 0;
            if (log == null) return;
            for (int i = log.Incidents.Count - 1; i >= 0; i--)
            {
                MapIncident inc = log.Incidents[i];
                double age = MapIncidentLog.AgeMinutes(inc, tick, tps);
                if (age > MapIncidentLog.RetentionMinutes) continue;
                if (k >= n && r >= rows) continue;
                context.Calendar.TimeAtTick(inc.Tick).AddTo(_text.Begin()).Add(" · ").Add(MapIncidents.Label(inc.Kind)).Add(" · HACE ");
                RouteNetworkSystem.AddHours(_text, Math.Floor(age));
                bool selected = SelectionKind == MapSelectionKind.Incident && SelectionId == Id(inc.Number);
                string title = null;
                if (k < n)
                {
                    MapIncidentMark m = _incidents[k++];
                    title = _text.Text(m.Title);
                    Fill(m, inc, age, title, selected);
                }

                if (r < rows)
                {
                    MapIncidentMark m = _rows[r++];
                    Fill(m, inc, age, _text.Matches(m.Title) ? m.Title : title ?? _text.ToString(), selected);
                }
            }

            if (live == 0)
            {
                IncidentsText = "SIN INCIDENCIAS EN LAS ÚLTIMAS 24 H";
                return;
            }

            _text.Begin().Add(live).Add(live == 1 ? " INCIDENCIA EN LAS ÚLTIMAS 24 H" : " INCIDENCIAS EN LAS ÚLTIMAS 24 H");
            if (live > rows) _text.Add(" · LAS ").Add(rows).Add(" MÁS RECIENTES");
            IncidentsText = _text.Text(IncidentsText);
        }

        private void Fill(MapIncidentMark m, MapIncident inc, double age, string title, bool selected)
        {
            m.Number = inc.Number;
            m.Kind = inc.Kind;
            m.X = NX(inc.Point);
            m.Y = NY(inc.Point);
            m.Age = Math.Max(0, Math.Min(1, age / MapIncidentLog.RetentionMinutes));
            m.Title = title;
            m.Text = inc.Text;
            m.Precedence = inc.Precedence;
            m.Selected = selected;
        }

        private void Status(RouteNetworkState network, ConvoyState convoys, AirliftState air, OutpostState outposts, SimulationContext context, MapIncidentLog log, long tick, int tps)
        {
            int moving = 0, halted = 0, loading = 0;
            if (convoys != null)
            {
                for (int i = 0; i < convoys.Convoys.Count; i++)
                {
                    Convoy c = convoys.Convoys[i];
                    if (c.Halt != ConvoyHalt.None) halted++;
                    if (c.Moving) moving++;
                    else loading++;
                }
            }

            int flights = air != null ? air.Sorties.Count : 0;
            int low = 0, critical = 0;
            for (int i = 0; i < _nodes.Count; i++)
            {
                if (_nodes[i].Band == MapBand.Critical && _nodes[i].HasRing) critical++;
                else if (_nodes[i].Band == MapBand.Low && _nodes[i].HasRing) low++;
            }

            int cut = network.Count(RouteStatus.Blocked);
            int isolated = network.IsolatedCount;
            int recent = 0;
            if (log != null)
            {
                for (int i = 0; i < log.Incidents.Count; i++)
                {
                    if (MapIncidentLog.AgeMinutes(log.Incidents[i], tick, tps) <= MapIncidentLog.RetentionMinutes) recent++;
                }
            }

            _text.Begin().Add("SITUACIÓN: ").Add(moving).Add(moving == 1 ? " CONVOY EN MARCHA" : " CONVOYES EN MARCHA");
            if (halted > 0) _text.Add(" (").Add(halted).Add(halted == 1 ? " DETENIDO)" : " DETENIDOS)");
            if (loading > 0) _text.Add(" · ").Add(loading).Add(" EN CARGA O DESCARGA");
            _text.Add(" · ").Add(flights).Add(flights == 1 ? " VUELO" : " VUELOS");
            if (critical > 0) _text.Add(" · ").Add(critical).Add(critical == 1 ? " PUESTO EN RESERVA CRÍTICA" : " PUESTOS EN RESERVA CRÍTICA");
            if (low > 0) _text.Add(" · ").Add(low).Add(low == 1 ? " PUESTO BAJO MÍNIMOS" : " PUESTOS BAJO MÍNIMOS");
            if (cut > 0) _text.Add(" · ").Add(cut).Add(cut == 1 ? " RUTA CORTADA" : " RUTAS CORTADAS");
            if (isolated > 0) _text.Add(" · ").Add(isolated).Add(isolated == 1 ? " PUESTO AISLADO" : " PUESTOS AISLADOS");
            _text.Add(" · ").Add(recent).Add(" INCIDENCIAS EN 24 H");
            if (_salvageModel.Visible && _salvageModel.Sites.Count > 0)
            {
                _text.Add(" · ").Add(_salvageModel.Sites.Count).Add(_salvageModel.Sites.Count == 1 ? " PUNTO CON RESTOS" : " PUNTOS CON RESTOS");
            }

            StatusText = _text.Text(StatusText);
            Alert = critical > 0 || isolated > 0 || cut > 0;
        }

        private void BindSelection(SimulationContext context, RouteNetworkState network, ConvoyState convoys, AirliftState air, OutpostState outposts, DepotState depots,
            MapIncidentLog log, long tick, int tps, RoadWorksState works, EconomyState economy, SalvageState salvage)
        {
            _lines = 0;
            HasSalvageAction = CanSalvage = false;
            SalvageActionText = SalvageBlock = string.Empty;
            _siteRow = null;
            _teamRow = null;
            HasSectorActions = HasRouteActions = HasWorkAction = CanWork = false;
            WorkActionText = WorkBlock = string.Empty;
            _work = null;
            CanPallets = CanFuel = CanLand = CanDrop = CanPrioritize = false;
            PalletBlock = FuelBlock = LandBlock = DropBlock = PrioritizeBlock = CloseText = string.Empty;
            _sectorRow = null;
            _targetRow = null;
            _edgeState = null;
            switch (SelectionKind)
            {
                case MapSelectionKind.Node:
                    if (SelectNode(context, network, convoys, air, outposts, depots)) return;
                    break;
                case MapSelectionKind.Edge:
                    if (SelectEdge(context, network, log, tick, tps, works, economy)) return;
                    break;
                case MapSelectionKind.Convoy:
                    if (SelectConvoy(convoys)) return;
                    break;
                case MapSelectionKind.Sortie:
                    if (SelectSortie(network, air)) return;
                    break;
                case MapSelectionKind.Incident:
                    if (SelectIncident(context, network, log, tick, tps)) return;
                    break;
                case MapSelectionKind.Site:
                    if (SelectSite()) return;
                    break;
                case MapSelectionKind.Team:
                    if (SelectTeam()) return;
                    break;
            }

            if (SelectionKind != MapSelectionKind.None)
            {
                SelectionKind = MapSelectionKind.None;
                SelectionId = string.Empty;
                PaintRevision++;
            }

            SelectionTitle = "SIN SELECCIÓN";
            Line("SELECCIONE UN NODO, UNA RUTA, UN CONVOY, UN VUELO, UNOS RESTOS, UN EQUIPO DE RECUPERACIÓN O UNA INCIDENCIA EN EL PLANO.");
        }

        /// <summary>La siguiente línea de la ficha, tal cual (0.0.95: las filas se reutilizan al recomponer).</summary>
        private void Line(string text)
        {
            if (_lines < _selection.Count) _selection[_lines] = text;
            else _selection.Add(text);
            _lines++;
        }

        /// <summary>La siguiente línea de la ficha con lo compuesto: la misma cadena si dice lo mismo que la de la misma fila.</summary>
        private void Composed()
        {
            if (_lines < _selection.Count) _selection[_lines] = _text.Text(_selection[_lines]);
            else _selection.Add(_text.ToString());
            _lines++;
        }

        private bool SelectNode(SimulationContext context, RouteNetworkState network, ConvoyState convoys, AirliftState air, OutpostState outposts, DepotState depots)
        {
            RouteNodeDefinition node = null;
            var nodes = network.Catalog.RouteNodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].Id == SelectionId) node = nodes[i];
            }

            if (node == null) return false;
            SelectionTitle = _text.Begin().Add(node.Name).Add(" (").Add(node.Callsign).Add(')').Text(SelectionTitle);
            if (!string.IsNullOrEmpty(node.Description))
            {
                _text.Begin().AddUpperInvariant(node.Description);
                Composed();
            }

            int inbound = Inbound(node, convoys, air);
            if (node.Kind == RouteNodeKind.Base)
            {
                int loading = 0, returning = 0;
                if (convoys != null)
                {
                    for (int i = 0; i < convoys.Convoys.Count; i++)
                    {
                        if (convoys.Convoys[i].Phase == ConvoyPhase.Loading) loading++;
                        if (convoys.Convoys[i].Phase == ConvoyPhase.Return) returning++;
                    }
                }

                _text.Begin().Add("ORIGEN DE CONVOYES Y VUELOS: ").Add(loading).Add(" EN FORMACIÓN · ").Add(returning).Add(" DE REGRESO");
                Composed();
                return true;
            }

            if (node.Kind == RouteNodeKind.Depot)
            {
                ForwardDepot depot = DepotAt(depots, node);
                if (depot == null) Line("SIN DEPÓSITO AVANZADO: NODO DE PASO");
                else
                {
                    if (depot.Operational) _text.Begin().Add("DEPÓSITO AVANZADO OPERATIVO · ").Add(depot.ConvoysIn).Add(" CONVOYES RECIBIDOS · ").Add(depot.ConvoysOut).Add(" DESPACHADOS");
                    else Retaguardia.Logistics.Fleet.FleetSystem.AddPercent(_text.Begin().Add("DEPÓSITO AVANZADO EN OBRA: "), depot.Progress);
                    Composed();
                }

                if (inbound > 0)
                {
                    _text.Begin().Add(inbound).Add(" CONVOYES EN CAMINO");
                    Composed();
                }

                return true;
            }

            OutpostLink link = network.Outpost(node);
            Outpost o = outposts != null ? outposts.At(node) : null;
            if (link != null && link.Isolated)
            {
                RouteNetworkSystem.AddHours(_text.Begin().Add("SIN RUTA TERRESTRE DESDE BASE CENTRAL DESDE HACE "), network.Minute - link.IsolatedSince);
                Composed();
            }

            if (o != null && o.Lines.Count > 0)
            {
                double factor = OutpostSystem.Factor(context);
                double days = o.Autonomy(factor);
                OutpostUpkeepLine critical = o.Critical(factor);
                OutpostSystem.AddDays(_text.Begin().Add("AUTONOMÍA "), days);
                if (critical != null) _text.Add(" · LIMITA ").Add(network.Catalog.Items[critical.Item].Name);
                Composed();
                _text.Begin().Add("EXISTENCIAS: ");
                for (int i = 0; i < o.Lines.Count; i++)
                {
                    OutpostUpkeepLine line = o.Lines[i];
                    if (i > 0) _text.Add(" · ");
                    OutpostSystem.AddDays(_text.Add(network.Catalog.Items[line.Item].Name).Add(' '), o.DaysOf(line, factor));
                }

                Composed();
            }

            if (inbound > 0)
            {
                _text.Begin().Add(inbound).Add(inbound == 1 ? " CONVOY O VUELO EN CAMINO" : " CONVOYES O VUELOS EN CAMINO");
                Composed();
            }

            string sectorId = node.Sector != null ? node.Sector.Id : string.Empty;
            for (int i = 0; i < _convoyModel.Sectors.Count; i++)
            {
                if (_convoyModel.Sectors[i].SectorId == sectorId) _sectorRow = _convoyModel.Sectors[i];
            }

            for (int i = 0; i < _air.Targets.Count; i++)
            {
                if (_air.Targets[i].SectorId == sectorId) _targetRow = _air.Targets[i];
            }

            if (_sectorRow != null)
            {
                _text.Begin().Add("POR TIERRA: ").Add(_sectorRow.RouteText);
                Composed();
                Line(_sectorRow.DepotText);
                HasSectorActions = true;
                CanPallets = _sectorRow.CanPallets;
                CanFuel = _sectorRow.CanFuel;
                PalletBlock = _sectorRow.PalletBlock;
                FuelBlock = _sectorRow.FuelBlock;
            }

            if (_targetRow != null && _air.Visible)
            {
                _text.Begin().Add("POR AIRE: ").Add(_targetRow.RouteText).Add(" · ").Add(_targetRow.ThreatText);
                Composed();
                HasSectorActions = true;
                CanLand = _targetRow.CanLand;
                CanDrop = _targetRow.CanDrop;
                LandBlock = _targetRow.LandBlock;
                DropBlock = _targetRow.DropBlock;
            }
            else
            {
                LandBlock = DropBlock = "PUENTE AÉREO NO DISPONIBLE";
            }

            return true;
        }

        private bool SelectEdge(SimulationContext context, RouteNetworkState network, MapIncidentLog log, long tick, int tps, RoadWorksState works, EconomyState economy)
        {
            RouteEdgeState e = network.Edge(SelectionId);
            if (e == null) return false;
            _edgeState = e;
            RouteDefinition d = e.Definition;
            SelectionTitle = RouteNetworkSystem.AddLabel(_text.Begin(), d).Text(SelectionTitle);
            RouteNetworkSystem.AddKm(_text.Begin().Add(RoadClasses.Label(e.Road)).Add(" · "), d.DistanceKm);
            if (d.Secondary) _text.Add(" · VÍA SECUNDARIA");
            if (e.Fortification < 1 - 1e-9) _text.Add(" · PUESTOS DE CONTROL");
            Composed();
            RouteMapModel.AddStatusOf(_text.Begin(), e);
            Composed();
            RouteNetworkSystem.AddPercent(_text.Begin().Add("RIESGO "), network.Risk(e)).Add(" · ACTIVIDAD HOSTIL ").Add(e.Activity * 100, "0").Add(" %");
            Composed();
            MapLoadBand band = LoadBandOf(e.Load);
            _text.Begin().Add("CARGA ").Add(e.Traffic).Add('/').Add(e.Capacity).Add(e.Capacity == 1 ? " CONVOY · " : " CONVOYES · ").Add(LoadLabel(band));
            if (e.Congestion < 1 - 1e-9) _text.Add(" · MARCHA ×").Add(e.Congestion, "0.00").Add(" POR CONGESTIÓN");
            Composed();
            if (_weather != null)
            {
                double slow = WeatherSlowOf(_weather, e.Road == RoadClass.Track);
                double risk = _weather.Effect(StatKeys.LogisticsRisk);
                _text.Begin().Add("TIEMPO: ").Add(_weather.Name);
                if (slow > 1e-9) WeatherEffects.AddPercent(_text.Add(" · MARCHA "), -slow);
                else _text.Add(" · SIN PÉRDIDA DE MARCHA");
                if (Math.Abs(risk) > 1e-9) WeatherEffects.AddPercent(_text.Add(" · RIESGO "), risk);
                Composed();
            }
            for (int i = 0; i < _edges.Count; i++)
            {
                if (_edges[i].Id != d.Id || _edges[i].Traffic <= 0) continue;
                _text.Begin().Add(_edges[i].Traffic).Add(_edges[i].Traffic == 1 ? " CONVOY EN LA RUTA" : " CONVOYES EN LA RUTA");
                Composed();
            }

            int incidents = 0;
            if (log != null)
            {
                for (int i = 0; i < log.Incidents.Count; i++)
                {
                    if (log.Incidents[i].EdgeId == d.Id && MapIncidentLog.AgeMinutes(log.Incidents[i], tick, tps) <= MapIncidentLog.RetentionMinutes) incidents++;
                }
            }

            if (incidents == 0) Line("SIN INCIDENCIAS EN 24 H");
            else
            {
                _text.Begin().Add(incidents).Add(incidents == 1 ? " INCIDENCIA EN 24 H" : " INCIDENCIAS EN 24 H");
                Composed();
            }

            int remains = 0;
            for (int i = 0; i < _salvageModel.Sites.Count; i++)
            {
                if (_salvageModel.Sites[i].RouteId == d.Id) remains++;
            }

            if (remains > 0)
            {
                _text.Begin().Add(remains).Add(remains == 1 ? " PUNTO CON RESTOS EN LA RUTA" : " PUNTOS CON RESTOS EN LA RUTA");
                Composed();
            }

            SelectWorks(context, d, works, economy);
            HasRouteActions = e.Opened;
            CloseText = e.Closed ? "REABRIR RUTA" : "CERRAR RUTA";
            CanPrioritize = e.Status == RouteStatus.Blocked && network.ClearingPriority != e;
            PrioritizeBlock = e.Status != RouteStatus.Blocked ? "LA RUTA NO ESTÁ BLOQUEADA" : network.ClearingPriority == e ? "YA ES EL DESPEJE PRIORITARIO" : string.Empty;
            return true;
        }

        /// <summary>
        /// Obras de vías de la ruta (0.0.37): una línea por obra y una acción para la primera pendiente:
        /// PRIORIZAR si ya está en la cola, ORDENAR si está en el catálogo.
        /// </summary>
        private void SelectWorks(SimulationContext context, RouteDefinition route, RoadWorksState works, EconomyState economy)
        {
            if (works == null || economy == null || !RoadWorksSystem.IsUnlocked(context)) return;
            works.OnRoute(route, _routeWorks);
            for (int i = 0; i < _routeWorks.Count; i++)
            {
                RoadWork w = _routeWorks[i];
                string block = w.Status == RoadWorkStatus.Planned ? RoadWorksModel.BlockOf(context, works, economy, w) : string.Empty;
                RoadWorksModel.AddStateOf(_text.Begin().Add("OBRA ").Add(RoadWorkKinds.Label(w.Definition.Kind)).Add(": "), works, w, block);
                Composed();
                if (_work != null || w.Done) continue;
                _work = w;
                HasWorkAction = true;
                if (w.Ordered)
                {
                    WorkActionText = "PRIORIZAR OBRA";
                    CanWork = works.PositionOf(w) > 1;
                    WorkBlock = CanWork ? _workBlock = _text.Begin().Add(w.Name).Add(": PASA AL PRIMER PUESTO DE LA COLA DE OBRAS").Text(_workBlock) : "YA ES LA PRIMERA DE LA COLA";
                }
                else
                {
                    WorkActionText = _workAction = _text.Begin().Add("ORDENAR ").Add(RoadWorkKinds.Label(w.Definition.Kind)).Text(_workAction);
                    CanWork = block.Length == 0;
                    if (CanWork) w.Definition.AddEffect(w.Definition.Cost.AddDescribe(_text.Begin().Add(w.Name).Add(": "), economy.Catalog).Add(". "));
                    WorkBlock = CanWork ? _workBlock = _text.Text(_workBlock) : block;
                }
            }
        }

        private bool SelectConvoy(ConvoyState convoys)
        {
            if (convoys == null) return false;
            Convoy c = null;
            for (int i = 0; i < convoys.Convoys.Count; i++)
            {
                if (Id(convoys.Convoys[i].Number) == SelectionId) c = convoys.Convoys[i];
            }

            if (c == null) return false;
            ConvoyRow row = ConvoyRowOf(c.Number);
            SelectionTitle = row != null ? row.Title : c.Label;
            if (row != null)
            {
                Line(row.PhaseText);
                Line(row.LoadText);
                Line(row.RiskText);
                if (row.IncidentText.Length > 0)
                {
                    _text.Begin().Add("INCIDENCIAS: ").Add(row.IncidentText);
                    Composed();
                }
            }

            if (c.Leg != null)
            {
                RouteNetworkSystem.AddKm(_text.Begin().Add("SITUACIÓN: ").Add(c.Leg.Definition.Name).Add(" A "), c.LegKm).Add(" DE ").Add(c.At != null ? c.At.Callsign : "ORIGEN");
                Composed();
            }

            return true;
        }

        private bool SelectSortie(RouteNetworkState network, AirliftState air)
        {
            if (air == null) return false;
            AirSortie s = null;
            for (int i = 0; i < air.Sorties.Count; i++)
            {
                if (Id(air.Sorties[i].Number) == SelectionId) s = air.Sorties[i];
            }

            if (s == null) return false;
            SortieRow row = SortieRowOf(s.Number);
            SelectionTitle = row != null ? row.Title : s.Label;
            if (row != null)
            {
                Line(row.PhaseText);
                Line(row.CargoText);
                Line(row.RiskText);
            }

            RouteNetworkSystem.AddKm(_text.Begin().Add("RECTA BASE CENTRAL–").Add(s.Target.Callsign).Add(": "), s.DistanceKm);
            Composed();
            return true;
        }

        /// <summary>Restos en ruta: contenido, saqueo, itinerario, riesgo y RECUPERAR (0.0.38).</summary>
        private bool SelectSite()
        {
            int number;
            if (!int.TryParse(SelectionId, NumberStyles.Integer, CultureInfo.InvariantCulture, out number)) return false;
            SalvageSiteRow row = SiteRowOf(number);
            if (row == null) return false;
            _siteRow = row;
            SelectionTitle = row.Title;
            Line(row.WhereText);
            _text.Begin().Add("APROVECHABLE: ").Add(row.ContentsText);
            Composed();
            Line(row.StateText);
            _text.Begin().Add("ITINERARIO: ").Add(row.TripText);
            Composed();
            Line(row.RiskText);
            HasSalvageAction = true;
            SalvageActionText = "RECUPERAR RESTOS";
            CanSalvage = row.CanDispatch;
            SalvageBlock = row.CanDispatch ? "SALE EL PRIMER EQUIPO DE RECUPERACIÓN EN BASE CENTRAL" : row.DispatchBlock;
            return true;
        }

        /// <summary>Equipo de recuperación: fase, trayecto o carga y REPLEGAR (0.0.38).</summary>
        private bool SelectTeam()
        {
            int index;
            if (!int.TryParse(SelectionId, NumberStyles.Integer, CultureInfo.InvariantCulture, out index)) return false;
            SalvageTeamRow row = TeamRowOf(index);
            if (row == null || (row.Phase != SalvageTeamPhase.Outbound && row.Phase != SalvageTeamPhase.Working && row.Phase != SalvageTeamPhase.Return)) return false;
            _teamRow = row;
            SelectionTitle = _text.Begin().Add("EQUIPO ").Add(row.Callsign).Text(SelectionTitle);
            Line(row.PhaseText);
            Line(row.DetailText);
            _text.Begin().Add("AVANCE ").Add(row.Progress * 100, "0").Add(" %");
            Composed();
            HasSalvageAction = true;
            SalvageActionText = "REPLEGAR EQUIPO";
            CanSalvage = row.CanRecall;
            SalvageBlock = row.CanRecall ? "DA MEDIA VUELTA Y REGRESA A BASE CENTRAL; LOS RESTOS QUEDAN LIBRES" : "YA REGRESA A BASE CENTRAL";
            return true;
        }

        private bool SelectIncident(SimulationContext context, RouteNetworkState network, MapIncidentLog log, long tick, int tps)
        {
            if (log == null) return false;
            MapIncident inc = null;
            for (int i = 0; i < log.Incidents.Count; i++)
            {
                if (Id(log.Incidents[i].Number) == SelectionId) inc = log.Incidents[i];
            }

            double age = inc != null ? MapIncidentLog.AgeMinutes(inc, tick, tps) : 0;
            if (inc == null || age > MapIncidentLog.RetentionMinutes) return false;
            SelectionTitle = context.Calendar.TimeAtTick(inc.Tick).AddTo(_text.Begin().Add(MapIncidents.Label(inc.Kind)).Add(" · ")).Text(SelectionTitle);
            Line(inc.Text);
            RouteEdgeState e = inc.EdgeId.Length > 0 ? network.Edge(inc.EdgeId) : null;
            if (e != null)
            {
                RouteMapModel.AddStatusOf(_text.Begin().Add("RUTA: ").Add(e.Definition.Name).Add(" · "), e);
                Composed();
            }

            if (inc.NodeId.Length > 0)
            {
                var nodes = network.Catalog.RouteNodes;
                for (int i = 0; i < nodes.Count; i++)
                {
                    if (nodes[i].Id != inc.NodeId) continue;
                    _text.Begin().Add("NODO: ").Add(nodes[i].Name);
                    Composed();
                }
            }

            RouteNetworkSystem.AddHours(_text.Begin().Add("HACE "), Math.Floor(age)).Add(" · SE RETIRA DEL PLANO EN ");
            RouteNetworkSystem.AddHours(_text, Math.Ceiling(MapIncidentLog.RetentionMinutes - age));
            Composed();
            return true;
        }

        private long PaintKey()
        {
            unchecked
            {
                long h = 17;
                for (int i = 0; i < _edges.Count; i++)
                {
                    MapEdgeMark e = _edges[i];
                    h = h * 31 + (int)e.Band * 7 + (e.Blocked ? 1 : 0) + (e.Degraded ? 2 : 0) + (e.Closed ? 4 : 0) + (e.OnRoute ? 8 : 0) + e.Traffic * 16 + (e.Selected ? 1024 : 0);
                    h = h * 31 + (long)(e.Activity * 20);
                }

                for (int i = 0; i < _nodes.Count; i++)
                {
                    MapNodeMark n = _nodes[i];
                    h = h * 31 + (long)(n.Ring * 60) + (int)n.Band * 1000 + (n.Isolated ? 5000 : 0) + (n.Selected ? 10000 : 0);
                }

                for (int i = 0; i < _sorties.Count; i++) h = h * 31 + (long)(_sorties[i].X * 2000) * 7 + (long)(_sorties[i].Y * 2000) + (_sorties[i].Selected ? 3 : 0);
                for (int i = 0; i < _incidents.Count; i++) h = h * 31 + _incidents[i].Number * 97 + (long)(_incidents[i].Age * 12);
                for (int i = 0; i < _radio.Count; i++) h = h * 31 + (long)(_radio[i].R * 4000) + (_radio[i].Operational ? 1 : 0) + (_radio[i].Down ? 2 : 0);
                for (int i = 0; i < _convoys.Count; i++) h = h * 7 + (_convoys[i].Lost ? 1 : 0) + (_convoys[i].NoNews ? 2 : 0);
                h = h * 31 + (Night ? 1 : 0);
                h = h * 31 + (int)RouteShade * 7 + (HasWeather ? (int)WeatherVisual + 1 : 0) * 97 + (long)(WeatherIntensity * 50);
                for (int i = 0; i < _edges.Count; i++) h = h * 13 + _edges[i].Shade;
                for (int i = 0; i < _layers.Length; i++) h = h * 3 + (_layers[i] ? 1 : 0);
                return h;
            }
        }

        private static void Resize<T>(List<T> list, int n) where T : new()
        {
            while (list.Count < n) list.Add(new T());
            if (list.Count > n) list.RemoveRange(n, list.Count - n);
        }

        public static string Id(int number) => number.ToString(CultureInfo.InvariantCulture);

        // ------------------------------------------------------------ Órdenes desde el plano

        /// <summary>Convoy rápido de palés al puesto seleccionado.</summary>
        public static QuickConvoyCommand DispatchPallets(GameManager game, LogisticsMapModel model) =>
            model == null || !model.CanPallets ? null : ConvoyModel.DispatchPallets(game, model._sectorRow);

        /// <summary>Convoy rápido de combustible al puesto seleccionado.</summary>
        public static QuickConvoyCommand DispatchFuel(GameManager game, LogisticsMapModel model) =>
            model == null || !model.CanFuel ? null : ConvoyModel.DispatchFuel(game, model._sectorRow);

        /// <summary>Vuelo de aterrizaje o lanzamiento al puesto seleccionado.</summary>
        public static LaunchAirliftCommand Fly(GameManager game, LogisticsMapModel model, AirMode mode)
        {
            if (model == null || (mode == AirMode.Land ? !model.CanLand : !model.CanDrop)) return null;
            return AirliftModel.Launch(game, model._targetRow, mode);
        }

        /// <summary>Cierra o reabre la ruta seleccionada.</summary>
        public static SetRouteClosedCommand ToggleRoute(GameManager game, LogisticsMapModel model)
        {
            if (game == null || model == null || model._edgeState == null || game.State != GameState.Running) return null;
            var cmd = new SetRouteClosedCommand(model._edgeState.Definition.Id, !model._edgeState.Closed);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Ordena o prioriza la obra de vías pendiente de la ruta seleccionada (0.0.37).</summary>
        public static ISimCommand Work(GameManager game, LogisticsMapModel model)
        {
            if (game == null || model == null || model._work == null || !model.CanWork || game.State != GameState.Running) return null;
            ISimCommand cmd = model._work.Ordered ? (ISimCommand)new PrioritizeRoadWorkCommand(model._work.Id) : new OrderRoadWorkCommand(model._work.Id);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>RECUPERAR los restos seleccionados o REPLEGAR el equipo seleccionado (0.0.38).</summary>
        public static ISimCommand Recover(GameManager game, LogisticsMapModel model)
        {
            if (game == null || model == null || !model.CanSalvage || game.State != GameState.Running) return null;
            if (model._siteRow != null) return SalvageModel.Dispatch(game, model._siteRow);
            if (model._teamRow != null) return SalvageModel.Recall(game, model._teamRow);
            return null;
        }

        /// <summary>Prioriza el despeje de la ruta seleccionada.</summary>
        public static PrioritizeClearingCommand Prioritize(GameManager game, LogisticsMapModel model)
        {
            if (game == null || model == null || model._edgeState == null || !model.CanPrioritize || game.State != GameState.Running) return null;
            var cmd = new PrioritizeClearingCommand(model._edgeState.Definition.Id);
            game.Enqueue(cmd);
            return cmd;
        }
    }
}
