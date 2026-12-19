using System.Collections.Generic;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Industry.Manual;

namespace Retaguardia.Industry.Planning
{
    /// <summary>
    /// Despachador de cadenas: al inicio de cada ciclo de producción pasa a las colas de los
    /// puestos los ciclos que esperaban turno, por orden de llegada y de la materia prima al
    /// producto. Corre antes que los puestos para que el hueco liberado se aproveche ya.
    /// </summary>
    public sealed class ChainDispatchSystem : SimulationSystemBase
    {
        public const string SystemId = "ind.chain.dispatch";

        private ChainOrderBook _book;
        private ManualProductionState _manual;

        public override string Id => SystemId;

        public override string DisplayName => "DESPACHO DE CADENAS";

        public override SimulationPhase Phase => SimulationPhase.Production;

        public override int Order => -10;

        protected override string Callsign => PlanOrderCommand.Callsign;

        protected override void OnInitialize()
        {
            _book = Context.Services.Get<ChainOrderBook>();
            _manual = Context.Services.Get<ManualProductionState>();
        }

        public override void Tick(in TickContext tick)
        {
            if (_book.Orders.Count == 0) return;
            Dispatch(_book, _manual, Context);
        }

        /// <summary>Despacha lo que quepa; cierra las órdenes sin ciclos pendientes. Devuelve los ciclos despachados.</summary>
        internal static int Dispatch(ChainOrderBook book, ManualProductionState manual, SimulationContext context)
        {
            int dispatched = 0;
            List<ChainOrder> done = null;
            IReadOnlyList<ChainOrder> orders = book.Orders;
            for (int o = 0; o < orders.Count; o++)
            {
                ChainOrder order = orders[o];
                for (int s = 0; s < order.StageList.Count; s++)
                {
                    ChainStage stage = order.StageList[s];
                    if (stage.Remaining == 0) continue;
                    ManualStation station;
                    if (!manual.TryGet(stage.RecipeId, out station))
                    {
                        stage.Remaining = 0;
                        continue;
                    }

                    int room = ManualProductionState.QueueLimit(context.Modifiers) - station.Pending;
                    if (room <= 0) continue;
                    int accepted;
                    ManualOperations.Order(station, stage.Remaining < room ? stage.Remaining : room, context, out accepted);
                    stage.Remaining -= accepted;
                    dispatched += accepted;
                }

                if (order.Backlog == 0) (done ?? (done = new List<ChainOrder>())).Add(order);
            }

            if (done == null) return dispatched;
            foreach (ChainOrder order in done)
            {
                book.Close(order);
                if (order.CreatedTick != context.Clock.CurrentTick)
                {
                    context.Log.Routine(LogChannel.Industry, PlanOrderCommand.Callsign,
                        "CADENA " + order.Serial + ": TODOS LOS CICLOS EN COLA DE PUESTO");
                }
            }

            return dispatched;
        }
    }
}
