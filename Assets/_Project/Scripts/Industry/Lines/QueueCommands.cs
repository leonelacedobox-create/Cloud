using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;

namespace Retaguardia.Industry.Lines
{
    /// <summary>Comprobaciones comunes de las órdenes sobre colas de fabricación.</summary>
    internal static class QueueOrders
    {
        public const string Action = "COLA DE FABRICACIÓN";

        public static bool FindEntry(SimulationContext context, ProductionLine line, int index)
        {
            if (index >= 0 && index < line.QueueEntries.Count) return true;
            context.Log.Routine(LogChannel.Industry, LineOperations.Callsign, Action + " DE " + line.Callsign + ": ORDEN "
                + (index + 1).ToString(CultureInfo.InvariantCulture) + " INEXISTENTE");
            return false;
        }

        public static string Position(int index, int count)
        {
            return (index + 1).ToString(CultureInfo.InvariantCulture) + "/" + count.ToString(CultureInfo.InvariantCulture);
        }

        public static string Describe(SimulationContext context, QueueEntry e)
        {
            return LineQueue.Describe(e, context.Services.Get<EconomyState>().Catalog);
        }
    }

    /// <summary>
    /// Añade una orden de fabricación a la cola de una línea (al final o en la posición dada). La
    /// primera orden fija como utillaje permanente el montado en ese momento.
    /// </summary>
    public sealed class QueueOrderCommand : ISimCommand
    {
        /// <param name="amount">Lote o nivel de existencias (se ignora en continua).</param>
        /// <param name="position">Posición de prioridad desde 0; negativa = al final.</param>
        public QueueOrderCommand(string lineKey, string recipeId, QueueMode mode, double amount, int position = -1)
        {
            LineKey = Guard.NotNullOrWhiteSpace(lineKey, nameof(lineKey));
            RecipeId = Guard.NotNullOrWhiteSpace(recipeId, nameof(recipeId));
            Mode = mode;
            Amount = amount;
            Position = position;
        }

        public string LineKey { get; }

        public string RecipeId { get; }

        public QueueMode Mode { get; }

        public double Amount { get; }

        public int Position { get; }

        public string Name => "ORDEN DE FABRICACIÓN";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ProductionLine line;
            if (!LineOrders.Find(context, LineKey, Name, out line))
            {
                Status = LineOrderStatus.Invalid;
                return;
            }

            LineState state = context.Services.Get<LineState>();
            RecipeDefinition recipe;
            if (!state.Recipes.TryGet(RecipeId, out recipe) || recipe.Station != line.Definition.Station)
            {
                Status = LineOrderStatus.Invalid;
                context.Log.Routine(LogChannel.Industry, LineOperations.Callsign, Name + " DENEGADA: " + line.Callsign + " NO ADMITE " + RecipeId.ToUpperInvariant());
                return;
            }

            bool sized = Mode != QueueMode.Continuous;
            double amount = sized ? Math.Ceiling(Amount - 1e-9) : 0;
            if (!Enum.IsDefined(typeof(QueueMode), Mode) || (sized && (double.IsNaN(Amount) || amount < 1 || amount > LineQueue.MaxAmount)))
            {
                Status = LineOrderStatus.Invalid;
                context.Log.Routine(LogChannel.Industry, LineOperations.Callsign, Name + " DENEGADA: CANTIDAD NO VÁLIDA PARA " + line.Callsign);
                return;
            }

            List<QueueEntry> q = line.QueueEntries;
            if (q.Count >= LineQueue.MaxEntries)
            {
                Status = LineOrderStatus.LimitReached;
                context.Log.Routine(LogChannel.Industry, LineOperations.Callsign, Name + " DENEGADA: COLA DE " + line.Callsign + " COMPLETA ("
                    + LineQueue.MaxEntries.ToString(CultureInfo.InvariantCulture) + " ÓRDENES)");
                return;
            }

            if (Mode != QueueMode.Lot)
            {
                // Una sola orden permanente por utillaje: la segunda se ajusta, no se duplica.
                for (int i = 0; i < q.Count; i++)
                {
                    if (!ReferenceEquals(q[i].Recipe, recipe) || q[i].Mode == QueueMode.Lot) continue;
                    Status = LineOrderStatus.NoChange;
                    context.Log.Routine(LogChannel.Industry, LineOperations.Callsign, Name + " DENEGADA: " + line.Callsign + " YA TIENE ORDEN PERMANENTE DE " + recipe.Name
                        + " EN POSICIÓN " + QueueOrders.Position(i, q.Count));
                    return;
                }
            }

            if (q.Count == 0) line.StandingRecipe = line.Recipe;
            int at = Position < 0 || Position > q.Count ? q.Count : Position;
            var entry = new QueueEntry(recipe, Mode, amount);
            q.Insert(at, entry);
            if (line.QueueActive >= at) line.QueueActive++;
            state.Touch();
            Status = LineOrderStatus.Done;
            bool locked = !LineOrders.IsUnlocked(context, recipe.RequiredUnlock);
            context.Log.Routine(LogChannel.Industry, LineOperations.Callsign, line.Callsign + ": ORDEN DE FABRICACIÓN EN COLA (" + QueueOrders.Position(at, q.Count) + "): "
                + QueueOrders.Describe(context, entry) + (locked ? ". UTILLAJE PENDIENTE DE AUTORIZACIÓN DEL ALTO MANDO" : string.Empty));
        }
    }

    /// <summary>Retira una orden de la cola (el ciclo cargado concluye; la línea vuelve a despachar entre ciclos).</summary>
    public sealed class RemoveQueueOrderCommand : ISimCommand
    {
        public RemoveQueueOrderCommand(string lineKey, int index)
        {
            LineKey = Guard.NotNullOrWhiteSpace(lineKey, nameof(lineKey));
            Index = index;
        }

        public string LineKey { get; }

        public int Index { get; }

        public string Name => "RETIRADA DE ORDEN DE FABRICACIÓN";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ProductionLine line;
            if (!LineOrders.Find(context, LineKey, Name, out line) || !QueueOrders.FindEntry(context, line, Index))
            {
                Status = LineOrderStatus.Invalid;
                return;
            }

            QueueEntry entry = line.QueueEntries[Index];
            line.QueueEntries.RemoveAt(Index);
            if (line.QueueActive == Index) line.QueueActive = -1;
            else if (line.QueueActive > Index) line.QueueActive--;
            line.ResetText();
            context.Services.Get<LineState>().Touch();
            Status = LineOrderStatus.Done;
            context.Log.Routine(LogChannel.Industry, LineOperations.Callsign, line.Callsign + ": ORDEN DE FABRICACIÓN RETIRADA: " + QueueOrders.Describe(context, entry)
                + (line.HasQueue ? string.Empty : ". COLA VACÍA"));
        }
    }

    /// <summary>Sube o baja una orden en la prioridad de la cola.</summary>
    public sealed class MoveQueueOrderCommand : ISimCommand
    {
        /// <param name="delta">−1 sube (más prioridad), +1 baja.</param>
        public MoveQueueOrderCommand(string lineKey, int index, int delta)
        {
            LineKey = Guard.NotNullOrWhiteSpace(lineKey, nameof(lineKey));
            Index = index;
            Delta = Math.Sign(delta);
        }

        public string LineKey { get; }

        public int Index { get; }

        public int Delta { get; }

        public string Name => "PRIORIDAD DE ORDEN DE FABRICACIÓN";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ProductionLine line;
            if (!LineOrders.Find(context, LineKey, Name, out line) || !QueueOrders.FindEntry(context, line, Index))
            {
                Status = LineOrderStatus.Invalid;
                return;
            }

            List<QueueEntry> q = line.QueueEntries;
            int to = Index + Delta;
            if (Delta == 0 || to < 0 || to >= q.Count)
            {
                Status = LineOrderStatus.NoChange;
                return;
            }

            QueueEntry entry = q[Index];
            q[Index] = q[to];
            q[to] = entry;
            if (line.QueueActive == Index) line.QueueActive = to;
            else if (line.QueueActive == to) line.QueueActive = Index;
            context.Services.Get<LineState>().Touch();
            Status = LineOrderStatus.Done;
            context.Log.Routine(LogChannel.Industry, LineOperations.Callsign, line.Callsign + ": " + QueueOrders.Describe(context, entry) + " PASA A PRIORIDAD "
                + QueueOrders.Position(to, q.Count));
        }
    }

    /// <summary>Ajusta el lote o el nivel de existencias de una orden.</summary>
    public sealed class SetQueueAmountCommand : ISimCommand
    {
        public SetQueueAmountCommand(string lineKey, int index, double amount)
        {
            LineKey = Guard.NotNullOrWhiteSpace(lineKey, nameof(lineKey));
            Index = index;
            Amount = amount;
        }

        public string LineKey { get; }

        public int Index { get; }

        public double Amount { get; }

        public string Name => "CANTIDAD DE ORDEN DE FABRICACIÓN";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ProductionLine line;
            if (!LineOrders.Find(context, LineKey, Name, out line) || !QueueOrders.FindEntry(context, line, Index))
            {
                Status = LineOrderStatus.Invalid;
                return;
            }

            QueueEntry entry = line.QueueEntries[Index];
            double amount = Math.Ceiling(Amount - 1e-9);
            if (entry.Mode == QueueMode.Continuous || double.IsNaN(Amount) || amount < 1 || amount > LineQueue.MaxAmount)
            {
                Status = LineOrderStatus.Invalid;
                return;
            }

            if (entry.Amount.Equals(amount))
            {
                Status = LineOrderStatus.NoChange;
                return;
            }

            entry.Amount = amount;
            line.ResetText();
            context.Services.Get<LineState>().Touch();
            Status = LineOrderStatus.Done;
            context.Log.Routine(LogChannel.Industry, LineOperations.Callsign, line.Callsign + ": ORDEN " + QueueOrders.Position(Index, line.QueueEntries.Count) + " AJUSTADA: "
                + QueueOrders.Describe(context, entry));
        }
    }

    /// <summary>Vacía la cola: entre ciclos la línea vuelve a su utillaje permanente.</summary>
    public sealed class ClearQueueCommand : ISimCommand
    {
        public ClearQueueCommand(string lineKey)
        {
            LineKey = Guard.NotNullOrWhiteSpace(lineKey, nameof(lineKey));
        }

        public string LineKey { get; }

        public string Name => "ANULACIÓN DE COLA DE FABRICACIÓN";

        public LineOrderStatus Status { get; private set; } = LineOrderStatus.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ProductionLine line;
            if (!LineOrders.Find(context, LineKey, Name, out line))
            {
                Status = LineOrderStatus.Invalid;
                return;
            }

            if (!line.HasQueue)
            {
                Status = LineOrderStatus.NoChange;
                return;
            }

            int n = line.QueueEntries.Count;
            line.QueueEntries.Clear();
            line.QueueActive = -1;
            line.ResetText();
            context.Services.Get<LineState>().Touch();
            Status = LineOrderStatus.Done;
            context.Log.Routine(LogChannel.Industry, LineOperations.Callsign, line.Callsign + ": COLA DE FABRICACIÓN ANULADA ("
                + n.ToString(CultureInfo.InvariantCulture) + (n == 1 ? " ORDEN)" : " ÓRDENES)"));
        }
    }
}
