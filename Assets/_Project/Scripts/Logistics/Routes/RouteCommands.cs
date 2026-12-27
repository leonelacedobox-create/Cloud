using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;

namespace Retaguardia.Logistics.Routes
{
    /// <summary>Resultado de una orden al centro de control de rutas.</summary>
    public enum RouteOrderResult
    {
        /// <summary>Ruta o valor no válido.</summary>
        Invalid = 0,

        /// <summary>Centro de control sin constituir.</summary>
        Locked = 1,

        NoChange = 2,

        Done = 3,
    }

    /// <summary>Base común de las órdenes de rutas: autorización y acceso al estado.</summary>
    public abstract class RouteOrder : ISimCommand
    {
        public abstract string Name { get; }

        public RouteOrderResult Result { get; protected set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            RouteNetworkState state;
            if (!context.Services.TryGet(out state) || !state.HasNetwork)
            {
                Result = RouteOrderResult.Invalid;
                return;
            }

            if (!RouteNetworkSystem.IsUnlocked(context))
            {
                Result = RouteOrderResult.Locked;
                return;
            }

            Result = Apply(context, state);
        }

        protected abstract RouteOrderResult Apply(SimulationContext context, RouteNetworkState state);

        protected static void Routine(SimulationContext context, string text) => context.Log.Routine(LogChannel.Logistics, RouteNetworkSystem.ControlCallsign, text);
    }

    /// <summary>Cierra o reabre una ruta al tráfico (el estado físico sigue su curso).</summary>
    public sealed class SetRouteClosedCommand : RouteOrder
    {
        public SetRouteClosedCommand(string routeId, bool closed)
        {
            RouteId = routeId;
            Closed = closed;
        }

        public string RouteId { get; }

        public bool Closed { get; }

        public override string Name => Closed ? "CERRAR RUTA" : "REABRIR RUTA";

        protected override RouteOrderResult Apply(SimulationContext context, RouteNetworkState state)
        {
            RouteEdgeState edge = state.Edge(RouteId);
            // Una vía secundaria sin abrir no tiene tráfico que cerrar (0.0.37).
            if (edge == null || !edge.Opened) return RouteOrderResult.Invalid;
            if (edge.Closed == Closed) return RouteOrderResult.NoChange;
            edge.Closed = Closed;
            state.Touch();
            string label = RouteNetworkSystem.Label(edge);
            if (Closed)
            {
                Routine(context, "EL MANDO CIERRA AL TRÁFICO " + label + ". LOS ITINERARIOS SE CALCULAN SIN ELLA");
            }
            else
            {
                Routine(context, "EL MANDO REABRE AL TRÁFICO " + label
                    + (edge.Status == RouteStatus.Blocked ? ". SIGUE BLOQUEADA: DESPEJE PENDIENTE DE ZAPADORES" : string.Empty));
            }

            return RouteOrderResult.Done;
        }
    }

    /// <summary>
    /// Fija el bloqueo que despeja primero una sección de zapadores (null o vacío: sin prioridad,
    /// se atiende el bloqueo más antiguo).
    /// </summary>
    public sealed class PrioritizeClearingCommand : RouteOrder
    {
        public PrioritizeClearingCommand(string routeId)
        {
            RouteId = routeId;
        }

        public string RouteId { get; }

        public override string Name => "PRIORIDAD DE DESPEJE";

        protected override RouteOrderResult Apply(SimulationContext context, RouteNetworkState state)
        {
            if (string.IsNullOrEmpty(RouteId))
            {
                if (state.ClearingPriority == null) return RouteOrderResult.NoChange;
                state.ClearingPriority = null;
                Routine(context, "ZAPADORES SIN PRIORIDAD DEL MANDO: DESPEJE POR ORDEN DE BLOQUEO");
                return RouteOrderResult.Done;
            }

            RouteEdgeState edge = state.Edge(RouteId);
            if (edge == null || edge.Status != RouteStatus.Blocked) return RouteOrderResult.Invalid;
            if (state.ClearingPriority == edge) return RouteOrderResult.NoChange;
            state.ClearingPriority = edge;
            Routine(context, "EL MANDO ORDENA DESPEJAR PRIMERO " + RouteNetworkSystem.Label(edge) + ": RESTAN " + RouteNetworkSystem.Hours(edge.ClearMinutes) + " DE TRABAJO");
            return RouteOrderResult.Done;
        }
    }

    /// <summary>Cambia el criterio de elección de ruta del centro de control.</summary>
    public sealed class SetRouteCriterionCommand : RouteOrder
    {
        public SetRouteCriterionCommand(RouteCriterion criterion)
        {
            Criterion = criterion;
        }

        public RouteCriterion Criterion { get; }

        public override string Name => "CRITERIO DE RUTA";

        protected override RouteOrderResult Apply(SimulationContext context, RouteNetworkState state)
        {
            if (Criterion < RouteCriterion.Fastest || Criterion > RouteCriterion.Safest) return RouteOrderResult.Invalid;
            if (state.Criterion == Criterion) return RouteOrderResult.NoChange;
            state.Criterion = Criterion;
            state.Touch();
            Routine(context, "CRITERIO DE RUTA: " + RoutePlanner.Label(Criterion) + Explain(Criterion));
            return RouteOrderResult.Done;
        }

        private static string Explain(RouteCriterion criterion)
        {
            switch (criterion)
            {
                case RouteCriterion.Fastest: return ". SE PRIMA EL TIEMPO DE TRÁNSITO SOBRE EL RIESGO";
                case RouteCriterion.Safest: return ". SE EVITA EL RIESGO AUNQUE SE ALARGUE EL TRÁNSITO";
                default: return ". TIEMPO Y RIESGO PONDERADOS";
            }
        }
    }
}
