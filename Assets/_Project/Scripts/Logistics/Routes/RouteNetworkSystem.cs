using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Logistics.Map;
using Retaguardia.Logistics.Salvage;

namespace Retaguardia.Logistics.Routes
{
    /// <summary>
    /// Centro de control de rutas (0.0.26). Con su autorización, cada minuto de campaña:
    /// <list type="number">
    /// <item>fija las condiciones de la red (fase del día, log.risk, log.speed, secciones de zapadores);</item>
    /// <item>las secciones de zapadores trabajan en los bloqueos (primero el priorizado por el mando,
    /// después el más antiguo) y la cuadrilla de vías repara los firmes dañados;</item>
    /// <item>cada 10 minutos evalúa por ruta, con un flujo de azar propio, avistamientos (suben la
    /// actividad hostil, que decae con el tiempo), bloqueos y daños del firme, más probables cuanto
    /// mayor es el riesgo base, la amenaza del sector, la oscuridad y la actividad;</item>
    /// <item>si cambió la topología transitable, comprueba qué puestos avanzados quedan sin ruta
    /// terrestre desde Base Central;</item>
    /// <item>cada 6 h emite el PARTE DE RUTAS.</item>
    /// </list>
    /// </summary>
    public sealed class RouteNetworkSystem : SimulationSystemBase
    {
        public const string SystemId = "log.routes";

        public const string ControlCallsign = "CONTROL DE RUTAS";

        /// <summary>Flujo de azar de las incidencias en ruta.</summary>
        public const string RandomStream = "log.routes";

        /// <summary>
        /// Flujo de azar de las incidencias en las vías secundarias (0.0.37): abrir una vía no altera la
        /// secuencia de incidencias de la red principal.
        /// </summary>
        public const string SecondaryStream = "log.routes.secondary";

        private RouteNetworkState _state;
        private VehicleDefinition _reference;
        private readonly List<RouteEdgeState> _assigned = new List<RouteEdgeState>(RouteNetworkState.MaxEngineers);

        // Itinerarios del parte de rutas y de la ruta restablecida (0.0.96): sin crear el plan; el de mayor riesgo, copiado.
        private readonly List<RouteNodeDefinition> _nodes = new List<RouteNodeDefinition>(), _worst = new List<RouteNodeDefinition>();
        private readonly List<RouteEdgeState> _legs = new List<RouteEdgeState>();
        private int _checkedRevision = -1;

        public override string Id => SystemId;

        public override string DisplayName => "CENTRO DE CONTROL DE RUTAS";

        public override SimulationPhase Phase => SimulationPhase.Logistics;

        public override int Order => 5;

        protected override string Callsign => ControlCallsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<RouteNetworkState>();
            _reference = RoutePlanner.ReferenceVehicle(_state.Catalog.Vehicles);
        }

        public static bool IsUnlocked(SimulationContext context)
        {
            IUnlockQuery unlocks;
            return context.Services.TryGet(out unlocks) && unlocks.IsUnlocked(RouteNetworkState.Unlock);
        }

        /// <summary>Marcha de referencia del mapa (km/h): vehículo de referencia o 50 km/h.</summary>
        public static double ReferenceSpeed(RouteNetworkState state)
        {
            VehicleDefinition v = RoutePlanner.ReferenceVehicle(state.Catalog.Vehicles);
            return v != null ? v.SpeedKmh : 50;
        }

        public override void Tick(in TickContext tick)
        {
            if (!_state.HasNetwork) return;
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!IsUnlocked(Context)) return;
            if (!_state.Announced)
            {
                _state.Announced = true;
                _state.Touch();
                int unopened = _state.UnopenedCount;
                TextComposer t = Draft().Add("CENTRO DE CONTROL DE RUTAS EN SERVICIO: ").Add(_state.Edges.Count - unopened).Add(" RUTAS Y ").Add(_state.Outposts.Count)
                    .Add(" PUESTOS AVANZADOS BAJO VIGILANCIA");
                if (unopened > 0) t.Add(", ").Add(unopened).Add(" VÍAS SECUNDARIAS SIN ABRIR");
                Report(LogChannel.Logistics, Precedence.Routine, t.Add(". CRITERIO DE RUTA ").Add(RoutePlanner.Label(_state.Criterion)));
            }

            _state.Minute++;
            _state.Phase = tick.DayPhase;
            _state.RiskFactor = Math.Max(0, Context.Modifiers.Factor(StatKeys.LogisticsRisk));
            _state.SpeedFactor = Math.Max(0.05, Context.Modifiers.Factor(StatKeys.LogisticsSpeed));
            _state.TrackFactor = Math.Max(0.05, Context.Modifiers.Factor(StatKeys.TrackSpeed));
            _state.Engineers = Math.Max(1, Math.Min(RouteNetworkState.MaxEngineers, (int)Math.Round(Context.Modifiers.Apply(StatKeys.LogisticsEngineers, 1))));
            Engineers();
            Repairs();
            if (_state.Minute % RouteNetworkState.EventMinutes == 0) Incidents();
            if (_checkedRevision != _state.Revision)
            {
                _checkedRevision = _state.Revision;
                Isolation();
            }

            if (_state.Minute % RouteNetworkState.ReportMinutes == 0) PeriodicReport();
        }

        private void Engineers()
        {
            RouteEdgeState priority = _state.ClearingPriority;
            if (priority != null && priority.Status != RouteStatus.Blocked) _state.ClearingPriority = priority = null;
            int free = _state.Engineers;
            List<RouteEdgeState> assigned = _assigned;
            assigned.Clear();
            if (priority != null)
            {
                assigned.Add(priority);
                free--;
            }

            while (free > 0)
            {
                RouteEdgeState next = null;
                for (int i = 0; i < _state.Edges.Count; i++)
                {
                    RouteEdgeState e = _state.Edges[i];
                    if (e.Status != RouteStatus.Blocked || assigned.Contains(e)) continue;
                    if (next == null || e.Since < next.Since) next = e;
                }

                if (next == null) break;
                assigned.Add(next);
                free--;
            }

            _state.IdleEngineers = Math.Max(0, free);

            for (int i = 0; i < _state.Edges.Count; i++)
            {
                RouteEdgeState e = _state.Edges[i];
                bool working = assigned.Contains(e);
                if (working && !e.Clearing && _state.Minute - e.Since > 1)
                {
                    Report(LogChannel.Logistics, Precedence.Routine, AddHours(AddLabel(Draft().Add("SECCIÓN DE ZAPADORES PASA A "), e.Definition).Add(": RESTAN "), e.ClearMinutes).Add(" DE DESPEJE"));
                }

                e.Clearing = working;
                if (!working) continue;
                e.ClearMinutes -= 1;
                if (e.ClearMinutes > 1e-9) continue;
                long blockedMinutes = _state.Minute - e.Since;
                int cause = e.Cause;
                double at = e.BlockAt;
                e.Status = RouteStatus.Open;
                e.Since = _state.Minute;
                e.ClearMinutes = 0;
                e.ClearTotal = 0;
                e.Cause = 0;
                e.Clearing = false;
                if (_state.ClearingPriority == e) _state.ClearingPriority = null;
                _state.PeriodCleared++;
                _state.TotalCleared++;
                _state.Touch();
                Context.Counters.Increment(LogisticsCounters.RouteCleared);
                Report(LogChannel.Logistics, Precedence.Routine, AddHours(AddLabel(Draft().Add("ZAPADORES DESPEJAN "), e.Definition).Add(" TRAS "), blockedMinutes).Add(" DE CORTE. ")
                    .Add(e.Closed ? "LA RUTA SIGUE CERRADA POR EL MANDO" : "TRÁFICO RESTABLECIDO"));

                // Salvamento en ruta (0.0.38): los vehículos apartados de la calzada quedan en la cuneta.
                if (cause == RouteNetworkState.WreckCause) SalvageSites.Record(Context, SalvageSource.Wreck, e, at, "APARTADOS AL DESPEJAR EL CORTE");
                else if (cause == RouteNetworkState.AbandonedCause) SalvageSites.Record(Context, SalvageSource.Abandoned, e, at, "APARTADOS AL DESPEJAR EL CORTE");
            }
        }

        private void Repairs()
        {
            for (int i = 0; i < _state.Edges.Count; i++)
            {
                RouteEdgeState e = _state.Edges[i];
                if (e.Status != RouteStatus.Degraded) continue;
                e.RepairMinutes -= 1;
                if (e.RepairMinutes > 1e-9) continue;
                e.Status = RouteStatus.Open;
                e.Since = _state.Minute;
                e.RepairMinutes = 0;
                e.Cause = 0;
                _state.PeriodRepaired++;
                _state.Touch();
                Report(LogChannel.Logistics, Precedence.Routine, AddLabel(Draft().Add("CUADRILLA DE VÍAS REPARA EL FIRME DE "), e.Definition).Add(". CIRCULACIÓN NORMAL"));
            }
        }

        private void Incidents()
        {
            DeterministicRandom rng = Context.GetRandomStream(RandomStream);
            DeterministicRandom secondary = null;
            double decay = Math.Exp(-RouteNetworkState.EventMinutes / RouteNetworkState.ActivityDecayMinutes);
            double phase = RouteNetworkState.PhaseRisk(_state.Phase);
            for (int i = 0; i < _state.Edges.Count; i++)
            {
                RouteEdgeState e = _state.Edges[i];
                if (e.Definition.Secondary) continue;
                Evaluate(e, rng, decay, phase);
            }

            // Vías secundarias (0.0.37): flujo propio y tres tiradas fijas por vía, abierta o no.
            for (int i = 0; i < _state.Edges.Count; i++)
            {
                RouteEdgeState e = _state.Edges[i];
                if (!e.Definition.Secondary) continue;
                if (secondary == null) secondary = Context.GetRandomStream(SecondaryStream);
                Evaluate(e, secondary, decay, phase);
            }
        }

        private void Evaluate(RouteEdgeState e, DeterministicRandom rng, double decay, double phase)
        {
            RouteDefinition d = e.Definition;
            e.Activity *= decay;
            if (e.Activity < 1e-6) e.Activity = 0;
            if (e.Alerted && e.Activity < RouteNetworkState.ActivityCalm) e.Alerted = false;

            // Tres tiradas fijas por ruta y evaluación: el flujo no depende del estado.
            double sighting = rng.NextDouble();
            double block = rng.NextDouble();
            double damage = rng.NextDouble();
            if (!e.Opened) return;
            double exposure = e.BaseRisk / RouteNetworkState.ReferenceRisk * d.SectorThreat * phase;
            if (sighting < RouteNetworkState.SightingChance * exposure)
            {
                RouteIncidents.Sighting(Context, _state, e, RouteNetworkState.SightingActivity, MapGeometry.Spot(d, _state.TotalSightings));
            }

            double blockChance = RouteNetworkState.BlockChance * exposure * (1 + RouteNetworkState.ActivityRiskWeight * e.Activity)
                * (e.Status == RouteStatus.Degraded ? RouteNetworkState.DegradedBlockFactor : 1);
            if (e.Status != RouteStatus.Blocked && block < blockChance)
            {
                double work = Math.Round(rng.Range(RouteNetworkState.MinClearMinutes, RouteNetworkState.MaxClearMinutes) / 10.0) * 10.0;
                RouteIncidents.Block(Context, _state, e, work, rng.NextInt(RouteNetworkState.WreckCause), MapGeometry.Spot(d, _state.TotalBlocks + 7));
            }
            else if (e.Status == RouteStatus.Open && damage < RouteNetworkState.DegradeChance * RoadClasses.WearFactor(e.Road) * (1 + e.Activity))
            {
                double repair = Math.Round(rng.Range(RouteNetworkState.MinRepairMinutes, RouteNetworkState.MaxRepairMinutes) / 10.0) * 10.0;
                RouteIncidents.Degrade(Context, _state, e, repair, rng.NextInt(RouteNetworkState.DamageCauses.Length), MapGeometry.Spot(d, _state.TotalDamage + 13));
            }
        }

        private void Isolation()
        {
            for (int i = 0; i < _state.Outposts.Count; i++)
            {
                OutpostLink link = _state.Outposts[i];
                bool connected = RoutePlanner.Connected(_state, _state.Base, link.Node);
                if (!connected && !link.Isolated)
                {
                    link.Isolated = true;
                    link.IsolatedSince = _state.Minute;
                    Context.Counters.Increment(LogisticsCounters.RouteIsolations);
                    Report(LogChannel.Logistics, Precedence.Immediate, Draft().Add("SECTOR ").Add(link.Node.Sector.Name).Add(" (").Add(link.Node.Callsign)
                        .Add(") SIN RUTA TERRESTRE DESDE BASE CENTRAL. TODAS SUS RUTAS CORTADAS O CERRADAS"));
                    MapIncidents.Record(Context, MapIncidentKind.Isolated, MapGeometry.Of(link.Node), string.Empty, link.Node.Id,
                        Draft().Add(link.Node.Callsign).Add(" SIN RUTA TERRESTRE DESDE BASE CENTRAL").ToString(), Precedence.Immediate);
                }
                else if (connected && link.Isolated)
                {
                    long minutes = _state.Minute - link.IsolatedSince;
                    link.Isolated = false;
                    link.IsolatedSince = 0;
                    RoutePlanner.PlanInto(_state, _state.Base, link.Node, Speed, _state.Criterion, _nodes, _legs, out double km, out _, out _);
                    TextComposer t = AddHours(Draft().Add("RUTA TERRESTRE A ").Add(link.Node.Sector.Name).Add(" RESTABLECIDA TRAS "), minutes).Add(": ");
                    Report(LogChannel.Logistics, Precedence.Priority, AddKm(AddPath(t, _nodes).Add(", "), km));
                }
            }
        }

        private double Speed => _reference != null ? _reference.SpeedKmh : 50;

        /// <summary>
        /// 0.0.96: el parte se compone en el búfer del sistema y se publica con una sola cadena; el itinerario de cada puesto,
        /// sin crear el plan (las mismas sumas en el mismo orden), y el de mayor riesgo, copiado para decir su camino.
        /// </summary>
        private void PeriodicReport()
        {
            TextComposer sb = Draft().Add("PARTE DE RUTAS: ");
            sb.Add(_state.Count(RouteStatus.Open)).Add(" ABIERTAS, ")
                .Add(_state.Count(RouteStatus.Degraded)).Add(" DEGRADADAS, ")
                .Add(_state.Count(RouteStatus.Blocked)).Add(" BLOQUEADAS");
            int closed = _state.ClosedCount;
            if (closed > 0) sb.Add(", ").Add(closed).Add(" CERRADAS POR EL MANDO");
            sb.Add(". EN 6 H: ").Add(_state.PeriodBlocks).Add(" BLOQUEOS, ").Add(_state.PeriodCleared).Add(" DESPEJES, ")
                .Add(_state.PeriodDamage).Add(" DAÑOS EN FIRME, ").Add(_state.PeriodSightings).Add(" AVISTAMIENTOS");
            OutpostLink worst = null;
            double worstRisk = 0;
            bool isolated = false;
            for (int i = 0; i < _state.Outposts.Count; i++)
            {
                OutpostLink link = _state.Outposts[i];
                if (link.Isolated)
                {
                    isolated = true;
                    continue;
                }

                RoutePlanner.PlanInto(_state, _state.Base, link.Node, Speed, _state.Criterion, _nodes, _legs, out _, out _, out double risk);
                if (_nodes.Count == 0 || worst != null && !(risk > worstRisk)) continue;
                worst = link;
                worstRisk = risk;
                _worst.Clear();
                for (int k = 0; k < _nodes.Count; k++) _worst.Add(_nodes[k]);
            }

            if (worst != null) AddPath(AddPercent(sb.Add(". MAYOR RIESGO: ").Add(worst.Node.Callsign).Add(' '), worstRisk).Add(" POR "), _worst);
            if (isolated)
            {
                sb.Add(". SIN RUTA TERRESTRE: ");
                int start = sb.Length;
                for (int i = 0; i < _state.Outposts.Count; i++)
                {
                    OutpostLink link = _state.Outposts[i];
                    if (!link.Isolated) continue;
                    if (sb.Length > start) sb.Add(", ");
                    sb.Add(link.Node.Callsign);
                }
            }

            sb.Add(". CRITERIO ").Add(RoutePlanner.Label(_state.Criterion));
            bool alarm = isolated || _state.Count(RouteStatus.Blocked) > 0;
            Report(LogChannel.Logistics, alarm ? Precedence.Priority : Precedence.Routine, sb);
            _state.PeriodBlocks = 0;
            _state.PeriodCleared = 0;
            _state.PeriodDamage = 0;
            _state.PeriodRepaired = 0;
            _state.PeriodSightings = 0;
        }

        /// <summary>"NACIONAL NORTE (BC–DIN)".</summary>
        public static string Label(RouteEdgeState e) => Label(e.Definition);

        public static string Label(RouteDefinition d) => d.Name + " (" + d.From.Callsign + "–" + d.To.Callsign + ")";

        /// <summary>"3 H 20 MIN" a partir de minutos.</summary>
        public static string Hours(double minutes)
        {
            long total = (long)Math.Round(Math.Max(0, minutes));
            long h = total / 60;
            long m = total % 60;
            if (h == 0) return m + " MIN";
            return m == 0 ? h + " H" : h + " H " + m + " MIN";
        }

        public static string Percent(double fraction) => (fraction * 100).ToString("0.#", CultureInfo.InvariantCulture) + " %";

        public static string Km(double km) => km.ToString("0.#", CultureInfo.InvariantCulture) + " KM";

        /// <summary>El mismo texto que <see cref="Label(RouteDefinition)"/>, compuesto sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddLabel(TextComposer into, RouteDefinition d) => into.Add(d.Name).Add(" (").Add(d.From.Callsign).Add('–').Add(d.To.Callsign).Add(')');

        /// <summary>El mismo texto que <see cref="Hours"/>, compuesto sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddHours(TextComposer into, double minutes)
        {
            long total = (long)Math.Round(Math.Max(0, minutes));
            long h = total / 60;
            long m = total % 60;
            if (h == 0) return into.Add(m).Add(" MIN");
            return m == 0 ? into.Add(h).Add(" H") : into.Add(h).Add(" H ").Add(m).Add(" MIN");
        }

        /// <summary>El mismo texto que <see cref="Percent"/>, compuesto sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddPercent(TextComposer into, double fraction) => into.Add(fraction * 100, "0.#").Add(" %");

        /// <summary>El mismo texto que <see cref="Km"/>, compuesto sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddKm(TextComposer into, double km) => into.Add(km, "0.#").Add(" KM");

        /// <summary>El itinerario "BC › DIN › PN" de los nodos dados, como <see cref="RoutePlan.Path"/>; "SIN RUTA" si no hay ninguno (0.0.96).</summary>
        private static TextComposer AddPath(TextComposer into, List<RouteNodeDefinition> nodes)
        {
            if (nodes.Count == 0) return into.Add("SIN RUTA");
            for (int i = 0; i < nodes.Count; i++)
            {
                if (i > 0) into.Add(" › ");
                into.Add(nodes[i].Callsign);
            }

            return into;
        }
    }
}
