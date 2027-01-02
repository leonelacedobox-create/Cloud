using System;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Logistics.Map;

namespace Retaguardia.Logistics.Routes
{
    /// <summary>
    /// Incidencias sobre una ruta (0.0.26): avistamiento, bloqueo y daño del firme, con su parte
    /// de radio y sus contadores. Las origina el centro de control con su flujo de azar; desde
    /// 0.0.28–0.0.30 también los convoyes que encuentran la ruta cortada o sufren contacto. Solo se
    /// invocan desde la simulación (sistemas u órdenes) o entre ciclos, nunca desde la vista. Desde
    /// 0.0.36 cada incidencia queda situada en el plano de operaciones (<see cref="MapIncidentLog"/>)
    /// a la fracción del trazado <c>at</c> (de <c>From</c> a <c>To</c>).
    /// </summary>
    public static class RouteIncidents
    {
        /// <summary>Avistamiento: sube la actividad hostil y avisa al cruzar el umbral de alerta.</summary>
        public static void Sighting(SimulationContext context, RouteNetworkState state, RouteEdgeState edge, double activity, double at = 0.5, bool chart = true)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (edge == null) throw new ArgumentNullException(nameof(edge));
            state.RaiseActivity(edge, activity);
            state.PeriodSightings++;
            state.TotalSightings++;
            context.Counters.Increment(LogisticsCounters.RouteSightings);
            if (chart)
            {
                // 0.0.96: el rótulo es siempre el mismo para la ruta; se compone con el primer avistamiento y lo comparten todos.
                string text = edge.SightingText ??= RouteNetworkSystem.AddLabel(state.Draft().Add("AVISTAMIENTO EN "), edge.Definition).ToString();
                MapIncidents.Record(context, MapIncidentKind.Sighting, MapGeometry.OnRoute(edge.Definition, at), edge.Definition.Id, string.Empty, text, Precedence.Routine);
            }

            if (!edge.Alerted && edge.Activity + 1e-9 >= RouteNetworkState.ActivityAlert)
            {
                edge.Alerted = true;
                TextComposer t = RouteNetworkSystem.AddLabel(state.Draft().Add("ACTIVIDAD HOSTIL ELEVADA EN "), edge.Definition).Add(": AVISTAMIENTOS REPETIDOS. RIESGO EN RUTA ");
                context.Log.Post(LogChannel.Logistics, Precedence.Priority, RouteNetworkSystem.ControlCallsign, RouteNetworkSystem.AddPercent(t, state.Risk(edge)));
            }
        }

        /// <summary>Corta la ruta hasta que los zapadores completen <paramref name="workMinutes"/> de trabajo. Falso si ya estaba bloqueada.</summary>
        public static bool Block(SimulationContext context, RouteNetworkState state, RouteEdgeState edge, double workMinutes, int cause, double at = 0.5)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (edge == null) throw new ArgumentNullException(nameof(edge));
            if (edge.Status == RouteStatus.Blocked) return false;
            double work = double.IsNaN(workMinutes) ? RouteNetworkState.MinClearMinutes : Math.Max(10, Math.Min(RouteNetworkState.MaxClearMinutes, workMinutes));
            edge.Status = RouteStatus.Blocked;
            edge.Since = state.Minute;
            edge.RepairMinutes = 0;
            edge.ClearTotal = work;
            edge.ClearMinutes = work;
            edge.Cause = Math.Max(0, Math.Min(RouteNetworkState.BlockCauses.Length - 1, cause));
            edge.BlockAt = double.IsNaN(at) ? 0.5 : Math.Max(0, Math.Min(1, at));
            edge.Clearing = false;
            state.PeriodBlocks++;
            state.TotalBlocks++;
            state.Touch();
            context.Counters.Increment(LogisticsCounters.RouteBlocks);
            int ahead = 0;
            for (int i = 0; i < state.Edges.Count; i++)
            {
                if (state.Edges[i] != edge && state.Edges[i].Status == RouteStatus.Blocked) ahead++;
            }

            int waiting = Math.Max(0, ahead - state.Engineers + 1);
            // 0.0.96: el rótulo del plano es el principio del parte; los dos se componen en el búfer de la red.
            TextComposer t = RouteNetworkSystem.AddLabel(state.Draft().Add("BLOQUEO EN "), edge.Definition).Add(": ").Add(RouteNetworkState.BlockCauses[edge.Cause]);
            string chart = t.ToString();
            RouteNetworkSystem.AddHours(t.Add(". DESPEJE ESTIMADO "), work).Add(" DE ZAPADORES");
            if (waiting > 0) t.Add(" · ZAPADORES OCUPADOS: ").Add(waiting).Add(" BLOQUEO(S) POR DELANTE");
            context.Log.Post(LogChannel.Logistics, Precedence.Priority, RouteNetworkSystem.ControlCallsign, t);
            MapIncidents.Record(context, MapIncidentKind.Block, MapGeometry.OnRoute(edge.Definition, at), edge.Definition.Id, string.Empty, chart, Precedence.Priority);
            return true;
        }

        /// <summary>Daña el firme de una ruta abierta durante <paramref name="repairMinutes"/>. Falso si no estaba abierta.</summary>
        public static bool Degrade(SimulationContext context, RouteNetworkState state, RouteEdgeState edge, double repairMinutes, int cause, double at = 0.5)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (edge == null) throw new ArgumentNullException(nameof(edge));
            if (edge.Status != RouteStatus.Open) return false;
            double repair = double.IsNaN(repairMinutes) ? RouteNetworkState.MinRepairMinutes : Math.Max(10, Math.Min(RouteNetworkState.MaxRepairMinutes, repairMinutes));
            edge.Status = RouteStatus.Degraded;
            edge.Since = state.Minute;
            edge.RepairMinutes = repair;
            edge.Cause = Math.Max(0, Math.Min(RouteNetworkState.DamageCauses.Length - 1, cause));
            state.PeriodDamage++;
            state.TotalDamage++;
            state.Touch();
            context.Counters.Increment(LogisticsCounters.RouteDamage);
            // 0.0.96: el rótulo del plano es el principio del parte; los dos se componen en el búfer de la red.
            TextComposer t = RouteNetworkSystem.AddLabel(state.Draft().Add("FIRME DAÑADO EN "), edge.Definition).Add(": ").Add(RouteNetworkState.DamageCauses[edge.Cause]);
            string chart = t.ToString();
            context.Log.Post(LogChannel.Logistics, Precedence.Routine, RouteNetworkSystem.ControlCallsign, RouteNetworkSystem.AddHours(t.Add(". CIRCULACIÓN LENTA DURANTE "), repair));
            MapIncidents.Record(context, MapIncidentKind.Damage, MapGeometry.OnRoute(edge.Definition, at), edge.Definition.Id, string.Empty, chart, Precedence.Routine);
            return true;
        }
    }
}
