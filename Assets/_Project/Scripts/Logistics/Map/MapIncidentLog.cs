using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;

namespace Retaguardia.Logistics.Map
{
    /// <summary>Clase de incidencia situada en el plano de operaciones.</summary>
    public enum MapIncidentKind
    {
        /// <summary>Avistamiento de infectados en una ruta.</summary>
        Sighting = 0,

        /// <summary>Ruta cortada (barricada, derrumbe, vehículos calcinados…).</summary>
        Block = 1,

        /// <summary>Firme dañado.</summary>
        Damage = 2,

        /// <summary>Emboscada a un convoy.</summary>
        Ambush = 3,

        /// <summary>Avería de un vehículo en ruta.</summary>
        Breakdown = 4,

        /// <summary>Helicóptero alcanzado por fuego antiaéreo.</summary>
        AirHit = 5,

        /// <summary>Helicóptero derribado.</summary>
        Shootdown = 6,

        /// <summary>Carga lanzada dispersa fuera de la zona.</summary>
        Scatter = 7,

        /// <summary>Puesto avanzado sin ruta terrestre desde Base Central.</summary>
        Isolated = 8,

        /// <summary>Ataque contra una obra de vías en curso (0.0.37).</summary>
        WorksAttack = 9,

        /// <summary>Restos recuperables en una ruta (0.0.38).</summary>
        Salvage = 10,

        /// <summary>Trampa explosiva en unos restos (0.0.38).</summary>
        Trap = 11,

        /// <summary>Ataque contra un equipo de recuperación (0.0.38).</summary>
        SalvageAttack = 12,

        /// <summary>Repetidor de la red de tránsito fuera de servicio (0.0.39).</summary>
        RelayDown = 13,

        /// <summary>Unidad en tránsito sin noticias: su última posición conocida (0.0.39).</summary>
        NoNews = 14,
    }

    /// <summary>Incidencia situada: clase, ciclo, punto del plano, ruta o nodo y texto del parte.</summary>
    public sealed class MapIncident
    {
        internal MapIncident(int number, MapIncidentKind kind, long tick, MapPoint point, string edgeId, string nodeId, string text, Precedence precedence)
        {
            Number = number;
            Kind = kind;
            Tick = tick;
            Point = point;
            EdgeId = edgeId ?? string.Empty;
            NodeId = nodeId ?? string.Empty;
            Text = text ?? string.Empty;
            Precedence = precedence;
        }

        public int Number { get; }

        public MapIncidentKind Kind { get; }

        /// <summary>Ciclo de simulación en que se produjo.</summary>
        public long Tick { get; }

        public MapPoint Point { get; }

        /// <summary>Ruta afectada (vacío si no la hay).</summary>
        public string EdgeId { get; }

        /// <summary>Nodo afectado (vacío si no lo hay).</summary>
        public string NodeId { get; }

        public string Text { get; }

        public Precedence Precedence { get; }
    }

    /// <summary>
    /// Registro de incidencias del plano de operaciones (0.0.36): cada emboscada, avería, bloqueo,
    /// daño de firme, avistamiento, impacto antiaéreo, derribo, dispersión de carga y aislamiento de
    /// puesto queda situado donde ocurrió, con su texto y precedencia, durante 24 h de campaña (como
    /// mucho 64). Lo alimentan los sistemas de logística en el mismo ciclo del suceso; se guarda y
    /// entra en la huella.
    /// </summary>
    public sealed class MapIncidentLog : ISaveParticipant, IStateHashContributor
    {
        /// <summary>Minutos de campaña que una incidencia permanece en el plano.</summary>
        public const int RetentionMinutes = 1440;

        public const int MaxIncidents = 64;

        public static readonly int KindCount = Enum.GetValues(typeof(MapIncidentKind)).Length;

        private readonly List<MapIncident> _incidents = new List<MapIncident>();
        private readonly int[] _totals = new int[KindCount];

        /// <summary>Incidencias vigentes, de la más antigua a la más reciente.</summary>
        public IReadOnlyList<MapIncident> Incidents => _incidents;

        public int NextNumber { get; private set; } = 1;

        /// <summary>Incidencias registradas en campaña.</summary>
        public int TotalAll { get; private set; }

        /// <summary>Cambia con cada alta o purga.</summary>
        public int Revision { get; private set; }

        public int Total(MapIncidentKind kind) => _totals[(int)kind];

        /// <summary>Incidencias vigentes de una clase en el ciclo dado.</summary>
        public int Active(MapIncidentKind kind, long tick, int ticksPerSecond)
        {
            int n = 0;
            for (int i = 0; i < _incidents.Count; i++)
            {
                if (_incidents[i].Kind == kind && AgeMinutes(_incidents[i], tick, ticksPerSecond) <= RetentionMinutes) n++;
            }

            return n;
        }

        public static double AgeMinutes(MapIncident incident, long tick, int ticksPerSecond) =>
            Math.Max(0, (tick - incident.Tick) / (double)Math.Max(1, ticksPerSecond));

        /// <summary>Anota una incidencia y purga las que superan la permanencia o el tope.</summary>
        internal MapIncident Record(long tick, int ticksPerSecond, MapIncidentKind kind, MapPoint point, string edgeId, string nodeId, string text, Precedence precedence)
        {
            Purge(tick, ticksPerSecond);
            if (_incidents.Count >= MaxIncidents) _incidents.RemoveRange(0, _incidents.Count - MaxIncidents + 1);
            var incident = new MapIncident(NextNumber++, kind, tick, point, edgeId, nodeId, text, precedence);
            _incidents.Add(incident);
            _totals[(int)kind]++;
            TotalAll++;
            Revision++;
            return incident;
        }

        private void Purge(long tick, int ticksPerSecond)
        {
            int stale = 0;
            while (stale < _incidents.Count && AgeMinutes(_incidents[stale], tick, ticksPerSecond) > RetentionMinutes) stale++;
            if (stale > 0) _incidents.RemoveRange(0, stale);
        }

        public string SaveKey => "log.map";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            root.Set("next", NextNumber);
            root.Set("total", TotalAll);
            var totals = new JsonArray();
            for (int i = 0; i < _totals.Length; i++) totals.Add(_totals[i]);
            root.Set("totals", totals);
            var list = new JsonArray();
            for (int i = 0; i < _incidents.Count; i++)
            {
                MapIncident m = _incidents[i];
                list.Add(new JsonObject().Set("n", m.Number).Set("kind", (int)m.Kind).Set("tick", m.Tick).Set("x", m.Point.X).Set("y", m.Point.Y)
                    .Set("edge", m.EdgeId).Set("node", m.NodeId).Set("text", m.Text).Set("prec", (int)m.Precedence));
            }

            root.Set("list", list);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            _incidents.Clear();
            Array.Clear(_totals, 0, _totals.Length);
            NextNumber = Math.Max(1, state.GetInt("next", 1));
            TotalAll = Math.Max(0, state.GetInt("total", 0));
            JsonArray totals = state.GetArray("totals", true);
            if (totals != null)
            {
                for (int i = 0; i < totals.Count && i < _totals.Length; i++) _totals[i] = Math.Max(0, totals[i].AsInt());
            }

            JsonArray list = state.GetArray("list", true);
            if (list != null)
            {
                for (int i = 0; i < list.Count && _incidents.Count < MaxIncidents; i++)
                {
                    if (!(list[i] is JsonObject o)) continue;
                    int kind = o.GetInt("kind", -1);
                    if (kind < 0 || kind >= KindCount)
                    {
                        context.Warn("INCIDENCIA DE MAPA DE CLASE DESCONOCIDA OMITIDA");
                        continue;
                    }

                    int prec = Math.Max(0, Math.Min(3, o.GetInt("prec", 0)));
                    int number = Math.Max(1, o.GetInt("n", NextNumber));
                    _incidents.Add(new MapIncident(number, (MapIncidentKind)kind, Math.Max(0, o.GetLong("tick", 0)), new MapPoint(o.GetDouble("x", 0), o.GetDouble("y", 0)),
                        o.GetString("edge", string.Empty), o.GetString("node", string.Empty), o.GetString("text", string.Empty), (Precedence)prec));
                    if (number >= NextNumber) NextNumber = number + 1;
                }
            }

            Revision++;
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(NextNumber).Add(TotalAll);
            for (int i = 0; i < _totals.Length; i++) hasher.Add(_totals[i]);
            hasher.Add(_incidents.Count);
            for (int i = 0; i < _incidents.Count; i++)
            {
                MapIncident m = _incidents[i];
                hasher.Add(m.Number).Add((int)m.Kind).Add(m.Tick).Add(m.Point.X).Add(m.Point.Y).Add(m.EdgeId).Add(m.NodeId).Add(m.Text).Add((int)m.Precedence);
            }
        }
    }

    /// <summary>Entrada de los sistemas al registro de incidencias del plano (sin efecto si no está registrado).</summary>
    public static class MapIncidents
    {
        public static MapIncident Record(SimulationContext context, MapIncidentKind kind, MapPoint point, string edgeId, string nodeId, string text, Precedence precedence)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            MapIncidentLog log;
            if (!context.Services.TryGet(out log)) return null;
            context.Counters.Increment(LogisticsCounters.MapIncidents);
            return log.Record(context.Clock.CurrentTick, context.Clock.TicksPerSecond, kind, point, edgeId, nodeId, text, precedence);
        }

        /// <summary>Rótulo corto de la clase, para el plano y la leyenda.</summary>
        public static string Label(MapIncidentKind kind)
        {
            switch (kind)
            {
                case MapIncidentKind.Sighting: return "AVISTAMIENTO";
                case MapIncidentKind.Block: return "BLOQUEO";
                case MapIncidentKind.Damage: return "FIRME DAÑADO";
                case MapIncidentKind.Ambush: return "EMBOSCADA";
                case MapIncidentKind.Breakdown: return "AVERÍA";
                case MapIncidentKind.AirHit: return "IMPACTO ANTIAÉREO";
                case MapIncidentKind.Shootdown: return "DERRIBO";
                case MapIncidentKind.Scatter: return "CARGA DISPERSA";
                case MapIncidentKind.Isolated: return "PUESTO AISLADO";
                case MapIncidentKind.WorksAttack: return "ATAQUE A OBRA";
                case MapIncidentKind.Salvage: return "RESTOS EN RUTA";
                case MapIncidentKind.Trap: return "TRAMPA EXPLOSIVA";
                case MapIncidentKind.SalvageAttack: return "ATAQUE A RECUPERACIÓN";
                case MapIncidentKind.RelayDown: return "REPETIDOR FUERA DE SERVICIO";
                default: return "SIN NOTICIAS";
            }
        }
    }
}
