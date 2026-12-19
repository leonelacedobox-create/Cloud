using System;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;

namespace Retaguardia.Logistics.Routes
{
    /// <summary>
    /// Incidencias sobre una ruta (0.0.26): avistamiento, bloqueo y daño del firme, con su parte
    /// de radio y sus contadores. Las origina el centro de control con su flujo de azar; desde
    /// 0.0.28–0.0.30 también los convoyes que encuentran la ruta cortada o sufren contacto. Solo se
    /// invocan desde la simulación (sistemas u órdenes) o entre ciclos, nunca desde la vista.
    /// </summary>
    public static class RouteIncidents
    {
        /// <summary>Avistamiento: sube la actividad hostil y avisa al cruzar el umbral de alerta.</summary>
        public static void Sighting(SimulationContext context, RouteNetworkState state, RouteEdgeState edge, double activity)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (edge == null) throw new ArgumentNullException(nameof(edge));
            state.RaiseActivity(edge, activity);
            state.PeriodSightings++;
            state.TotalSightings++;
            context.Counters.Increment(LogisticsCounters.RouteSightings);
            if (!edge.Alerted && edge.Activity + 1e-9 >= RouteNetworkState.ActivityAlert)
            {
                edge.Alerted = true;
                context.Log.Priority(LogChannel.Logistics, RouteNetworkSystem.ControlCallsign, "ACTIVIDAD HOSTIL ELEVADA EN " + RouteNetworkSystem.Label(edge)
                    + ": AVISTAMIENTOS REPETIDOS. RIESGO EN RUTA " + RouteNetworkSystem.Percent(state.Risk(edge)));
            }
        }

        /// <summary>Corta la ruta hasta que los zapadores completen <paramref name="workMinutes"/> de trabajo. Falso si ya estaba bloqueada.</summary>
        public static bool Block(SimulationContext context, RouteNetworkState state, RouteEdgeState edge, double workMinutes, int cause)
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
            context.Log.Priority(LogChannel.Logistics, RouteNetworkSystem.ControlCallsign, "BLOQUEO EN " + RouteNetworkSystem.Label(edge) + ": "
                + RouteNetworkState.BlockCauses[edge.Cause] + ". DESPEJE ESTIMADO " + RouteNetworkSystem.Hours(work) + " DE ZAPADORES"
                + (waiting > 0 ? " · ZAPADORES OCUPADOS: " + waiting + " BLOQUEO(S) POR DELANTE" : string.Empty));
            return true;
        }

        /// <summary>Daña el firme de una ruta abierta durante <paramref name="repairMinutes"/>. Falso si no estaba abierta.</summary>
        public static bool Degrade(SimulationContext context, RouteNetworkState state, RouteEdgeState edge, double repairMinutes, int cause)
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
            context.Log.Routine(LogChannel.Logistics, RouteNetworkSystem.ControlCallsign, "FIRME DAÑADO EN " + RouteNetworkSystem.Label(edge) + ": "
                + RouteNetworkState.DamageCauses[edge.Cause] + ". CIRCULACIÓN LENTA DURANTE " + RouteNetworkSystem.Hours(repair));
            return true;
        }
    }
}
