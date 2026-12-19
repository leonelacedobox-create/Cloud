using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;

namespace Retaguardia.Industry.Planning
{
    /// <summary>Ciclos de una fase de la cadena que aún no han entrado en la cola de su puesto.</summary>
    public sealed class ChainStage
    {
        internal ChainStage(string recipeId, int cycles, int remaining)
        {
            RecipeId = recipeId;
            Cycles = cycles;
            Remaining = remaining;
        }

        public string RecipeId { get; }

        /// <summary>Ciclos totales de la fase en el plan.</summary>
        public int Cycles { get; }

        /// <summary>Ciclos aún sin despachar a la cola del puesto.</summary>
        public int Remaining { get; internal set; }
    }

    /// <summary>
    /// Orden de cadena viva: fases de la materia prima al producto, con los ciclos que esperan
    /// turno porque la cola de su puesto estaba llena. Se despachan en cuanto hay hueco.
    /// </summary>
    public sealed class ChainOrder
    {
        internal readonly List<ChainStage> StageList = new List<ChainStage>();

        internal ChainOrder(int serial, string itemKey, double amount, long createdTick)
        {
            Serial = serial;
            ItemKey = itemKey;
            Amount = amount;
            CreatedTick = createdTick;
        }

        public int Serial { get; }

        public string ItemKey { get; }

        public double Amount { get; }

        public long CreatedTick { get; }

        /// <summary>Fases en orden de despacho (de la materia prima al producto).</summary>
        public IReadOnlyList<ChainStage> Stages => StageList;

        public int TotalCycles
        {
            get
            {
                int total = 0;
                for (int i = 0; i < StageList.Count; i++) total += StageList[i].Cycles;
                return total;
            }
        }

        public int Backlog
        {
            get
            {
                int total = 0;
                for (int i = 0; i < StageList.Count; i++) total += StageList[i].Remaining;
                return total;
            }
        }
    }

    /// <summary>Libro de órdenes de cadena de Base Central (guardado y en la huella).</summary>
    public sealed class ChainOrderBook : ISaveParticipant, IStateHashContributor
    {
        public const int Capacity = 8;

        private readonly List<ChainOrder> _orders = new List<ChainOrder>();

        public IReadOnlyList<ChainOrder> Orders => _orders;

        /// <summary>Último número de orden asignado.</summary>
        public int LastSerial { get; private set; }

        public bool IsFull => _orders.Count >= Capacity;

        public string SaveKey => "ind.chains";

        internal ChainOrder Open(string itemKey, double amount, long tick)
        {
            var order = new ChainOrder(++LastSerial, itemKey, amount, tick);
            _orders.Add(order);
            return order;
        }

        internal void Close(ChainOrder order) => _orders.Remove(order);

        public ChainOrder Find(int serial)
        {
            for (int i = 0; i < _orders.Count; i++)
            {
                if (_orders[i].Serial == serial) return _orders[i];
            }

            return null;
        }

        /// <summary>Ciclos de una receta que esperan turno en todas las órdenes.</summary>
        public int BacklogOf(string recipeId)
        {
            int total = 0;
            for (int o = 0; o < _orders.Count; o++)
            {
                List<ChainStage> stages = _orders[o].StageList;
                for (int s = 0; s < stages.Count; s++)
                {
                    if (string.Equals(stages[s].RecipeId, recipeId, StringComparison.Ordinal)) total += stages[s].Remaining;
                }
            }

            return total;
        }

        public JsonObject CaptureState()
        {
            var orders = new JsonArray();
            foreach (ChainOrder order in _orders)
            {
                var stages = new JsonArray();
                foreach (ChainStage s in order.StageList)
                {
                    stages.Add(new JsonObject().Set("recipe", s.RecipeId).Set("cycles", s.Cycles).Set("remaining", s.Remaining));
                }

                orders.Add(new JsonObject()
                    .Set("serial", order.Serial)
                    .Set("item", order.ItemKey)
                    .Set("amount", order.Amount)
                    .Set("tick", order.CreatedTick)
                    .Set("stages", stages));
            }

            return new JsonObject().Set("last", LastSerial).Set("orders", orders);
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            _orders.Clear();
            LastSerial = Math.Max(0, state.GetInt("last", 0));
            JsonArray orders = state.GetArray("orders", true);
            if (orders == null) return;
            foreach (JsonValue v in orders.Items)
            {
                var o = v.AsObject();
                var order = new ChainOrder(o.GetInt("serial", 0), o.GetString("item", string.Empty), o.GetDouble("amount", 0), o.GetLong("tick", 0));
                JsonArray stages = o.GetArray("stages", true);
                if (stages != null)
                {
                    foreach (JsonValue sv in stages.Items)
                    {
                        var s = sv.AsObject();
                        int cycles = Math.Max(0, s.GetInt("cycles", 0));
                        order.StageList.Add(new ChainStage(s.GetString("recipe", string.Empty), cycles, Math.Max(0, Math.Min(cycles, s.GetInt("remaining", 0)))));
                    }
                }

                if (order.Backlog > 0 && _orders.Count < Capacity) _orders.Add(order);
                else context.Warn("Orden de cadena " + order.Serial + " descartada al cargar (sin ciclos pendientes o libro completo).");
                LastSerial = Math.Max(LastSerial, order.Serial);
            }
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(LastSerial).Add(_orders.Count);
            foreach (ChainOrder order in _orders)
            {
                hasher.Add(order.Serial).Add(order.ItemKey).Add(order.Amount);
                foreach (ChainStage s in order.StageList) hasher.Add(s.RecipeId).Add(s.Cycles).Add(s.Remaining);
            }
        }
    }

    /// <summary>Anula los ciclos que esperan turno de una orden de cadena; lo ya en cola sigue.</summary>
    public sealed class ChainCancelCommand : Core.Commands.ISimCommand
    {
        public ChainCancelCommand(int serial)
        {
            Serial = serial;
        }

        public int Serial { get; }

        public string Name => "ANULACIÓN DE CADENA";

        public int Dropped { get; private set; }

        public bool Succeeded { get; private set; }

        public void Execute(Core.Systems.SimulationContext context, in Core.Systems.TickContext tick)
        {
            ChainOrderBook book = context.Services.Get<ChainOrderBook>();
            ChainOrder order = book.Find(Serial);
            if (order == null) return;
            Dropped = order.Backlog;
            book.Close(order);
            Succeeded = true;
            context.Log.Routine(Core.Logging.LogChannel.Industry, PlanOrderCommand.Callsign,
                "CADENA " + Serial + " ANULADA. " + Dropped + " CICLOS SIN DESPACHAR RETIRADOS; LOS YA EN COLA CONTINÚAN");
        }
    }
}
