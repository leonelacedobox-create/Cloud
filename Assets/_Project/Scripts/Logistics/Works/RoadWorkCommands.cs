using System;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Depots;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Logistics.Works
{
    public enum RoadWorkOrderResult
    {
        Invalid = 0,

        Locked = 1,

        /// <summary>Falta terminar la obra previa.</summary>
        NotReady = 2,

        /// <summary>Ya ordenada o terminada.</summary>
        AlreadyOrdered = 3,

        QueueFull = 4,

        NoMaterial = 5,

        NoChange = 6,

        Done = 7,
    }

    public static class RoadWorkOrderResults
    {
        public static string Label(RoadWorkOrderResult result)
        {
            switch (result)
            {
                case RoadWorkOrderResult.Locked: return "OBRA SIN AUTORIZAR";
                case RoadWorkOrderResult.NotReady: return "FALTA LA OBRA PREVIA";
                case RoadWorkOrderResult.AlreadyOrdered: return "OBRA YA ORDENADA O TERMINADA";
                case RoadWorkOrderResult.QueueFull: return "COLA DE OBRAS COMPLETA (" + RoadWorksState.MaxOrdered + ")";
                case RoadWorkOrderResult.NoMaterial: return "MATERIAL INSUFICIENTE";
                case RoadWorkOrderResult.NoChange: return "SIN CAMBIOS";
                case RoadWorkOrderResult.Done: return "CUMPLIDA";
                default: return "ORDEN NO VÁLIDA";
            }
        }
    }

    /// <summary>Base de las órdenes de obras de vías: servicios, autorización y obra del catálogo.</summary>
    public abstract class RoadWorkOrder : ISimCommand
    {
        protected RoadWorkOrder(string workId)
        {
            WorkId = workId;
        }

        public string WorkId { get; }

        public abstract string Name { get; }

        public RoadWorkOrderResult Result { get; private set; }

        public string Detail { get; protected set; } = string.Empty;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            RoadWorksState state;
            RouteNetworkState network;
            EconomyState economy;
            if (!context.Services.TryGet(out state) || !context.Services.TryGet(out network) || !context.Services.TryGet(out economy) || !network.HasNetwork)
            {
                Result = RoadWorkOrderResult.Invalid;
                return;
            }

            RoadWork work = state.Find(WorkId);
            if (work == null)
            {
                Result = RoadWorkOrderResult.Invalid;
                return;
            }

            if (!RoadWorksSystem.Authorized(context, work.Definition))
            {
                Result = RoadWorkOrderResult.Locked;
                return;
            }

            Result = Apply(context, state, network, economy, work);
        }

        protected abstract RoadWorkOrderResult Apply(SimulationContext context, RoadWorksState state, RouteNetworkState network, EconomyState economy, RoadWork work);

        protected static void Routine(SimulationContext context, string text) => context.Log.Routine(LogChannel.Logistics, RoadWorksState.Callsign, text);
    }

    /// <summary>
    /// Ordena una obra de vías: exige la obra previa terminada y sitio en la cola, entrega el
    /// material al ordenarla y la pone al final de la cola.
    /// </summary>
    public sealed class OrderRoadWorkCommand : RoadWorkOrder
    {
        public OrderRoadWorkCommand(string workId) : base(workId)
        {
        }

        public override string Name => "ORDENAR OBRA DE VÍAS";

        protected override RoadWorkOrderResult Apply(SimulationContext context, RoadWorksState state, RouteNetworkState network, EconomyState economy, RoadWork work)
        {
            if (work.Status != RoadWorkStatus.Planned)
            {
                Detail = work.Done ? "YA TERMINADA" : "YA EN LA COLA";
                return RoadWorkOrderResult.AlreadyOrdered;
            }

            RoadWorkDefinition d = work.Definition;
            RoadWork previous = state.Find(d.Requires);
            if (previous != null && !previous.Done)
            {
                Detail = "EXIGE ANTES " + previous.Name;
                return RoadWorkOrderResult.NotReady;
            }

            if (state.OrderedCount >= RoadWorksState.MaxOrdered) return RoadWorkOrderResult.QueueFull;
            ItemBundle cost = d.Cost;
            if (!economy.Base.TrySpend(cost))
            {
                Detail = "FALTAN " + BuildDepotCommand.Missing(economy, cost);
                return RoadWorkOrderResult.NoMaterial;
            }

            work.Reset();
            work.Status = RoadWorkStatus.Ordered;
            work.Sequence = state.NextSequence++;
            work.OrderedAt = state.Minute;
            work.Hold = RoadWorkHold.NoSection;
            work.ReconDone = d.ReconMinutes <= 0;
            state.Touch();
            Routine(context, "OBRA ORDENADA: " + d.Name + " (" + RoadWorkKinds.Label(d.Kind) + ") EN " + RouteNetworkSystem.Label(d.Route) + ". MATERIAL ENTREGADO: "
                + cost.Describe(economy.Catalog) + ". PLAZO " + (d.ReconMinutes > 0 ? RouteNetworkSystem.Hours(d.ReconMinutes) + " DE RECONOCIMIENTO Y " : string.Empty)
                + RouteNetworkSystem.Hours(d.BuildMinutes) + " DE OBRA DE SECCIÓN. PUESTO " + state.PositionOf(work) + " EN LA COLA");
            return RoadWorkOrderResult.Done;
        }
    }

    /// <summary>
    /// Cancela una obra de la cola. Sin empezar devuelve todo el material; empezada, la mitad
    /// (el resto quedó en la traza). La obra vuelve al catálogo.
    /// </summary>
    public sealed class CancelRoadWorkCommand : RoadWorkOrder
    {
        public CancelRoadWorkCommand(string workId) : base(workId)
        {
        }

        public override string Name => "CANCELAR OBRA DE VÍAS";

        /// <summary>Fracción del material devuelta.</summary>
        public double Refunded { get; private set; }

        /// <summary>Material devuelto que no cupo en Base Central.</summary>
        public double Wasted { get; private set; }

        protected override RoadWorkOrderResult Apply(SimulationContext context, RoadWorksState state, RouteNetworkState network, EconomyState economy, RoadWork work)
        {
            if (!work.Ordered) return RoadWorkOrderResult.Invalid;
            bool started = work.Progress > 1e-9 || work.LostMinutes > 1e-9;
            Refunded = started ? RoadWorksState.StartedRefund : 1;
            ItemBundle back = work.Definition.Cost.Scale(Refunded);
            double wasted = economy.Base.AddAll(back);
            string name = work.Name;
            work.Reset();
            state.TotalCanceled++;
            state.Touch();
            Routine(context, "OBRA CANCELADA: " + name + ". " + (started ? "MATERIAL RECUPERADO DE LA TRAZA: " : "MATERIAL DEVUELTO A BASE CENTRAL: ")
                + back.Describe(economy.Catalog) + (wasted > 1e-6 ? ". SIN CAPACIDAD EN ALMACÉN PARA " + Math.Round(wasted).ToString(System.Globalization.CultureInfo.InvariantCulture) + " UNIDADES: SE PIERDEN" : string.Empty));
            Wasted = wasted;
            return RoadWorkOrderResult.Done;
        }
    }

    /// <summary>Pasa una obra ordenada al primer puesto de la cola: toma la próxima sección libre.</summary>
    public sealed class PrioritizeRoadWorkCommand : RoadWorkOrder
    {
        public PrioritizeRoadWorkCommand(string workId) : base(workId)
        {
        }

        public override string Name => "PRIORIZAR OBRA DE VÍAS";

        protected override RoadWorkOrderResult Apply(SimulationContext context, RoadWorksState state, RouteNetworkState network, EconomyState economy, RoadWork work)
        {
            if (!work.Ordered) return RoadWorkOrderResult.Invalid;
            if (state.PositionOf(work) == 1) return RoadWorkOrderResult.NoChange;
            int first = work.Sequence;
            for (int i = 0; i < state.Works.Count; i++)
            {
                RoadWork o = state.Works[i];
                if (o.Ordered && o.Sequence < first) first = o.Sequence;
            }

            work.Sequence = first - 1;
            state.Touch();
            Routine(context, "EL MANDO PRIORIZA " + work.Name + ": PRIMERA EN LA COLA DE OBRAS");
            return RoadWorkOrderResult.Done;
        }
    }
}
