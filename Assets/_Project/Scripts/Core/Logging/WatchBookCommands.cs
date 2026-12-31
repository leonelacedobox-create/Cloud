using Retaguardia.Core.Commands;
using Retaguardia.Core.Systems;

namespace Retaguardia.Core.Logging
{
    /// <summary>ANOTAR EN LIBRO (0.0.73): copia un parte del registro de radio al libro de guardia.</summary>
    public sealed class NoteLogEntryCommand : ISimCommand
    {
        public NoteLogEntryCommand(long sequence)
        {
            Sequence = sequence;
        }

        public long Sequence { get; }

        public string Name => "ANOTAR EN LIBRO DE GUARDIA";

        public WatchResult Result { get; private set; } = WatchResult.Unknown;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            Result = context.WatchBook.Note(Sequence, tick.CampaignTime);
            // La anotación correcta no se radia: se ve en el libro. La rechazada se informa al puesto.
            if (Result != WatchResult.Ok)
                context.Log.Routine(LogChannel.Command, WatchBook.Callsign, "LIBRO DE GUARDIA: " + WatchBook.Describe(Result, Sequence) + ".");
        }
    }

    /// <summary>RETIRAR DEL LIBRO (0.0.73).</summary>
    public sealed class StrikeWatchNoteCommand : ISimCommand
    {
        public StrikeWatchNoteCommand(long sequence)
        {
            Sequence = sequence;
        }

        public long Sequence { get; }

        public string Name => "RETIRAR DEL LIBRO DE GUARDIA";

        public WatchResult Result { get; private set; } = WatchResult.NotNoted;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            Result = context.WatchBook.Strike(Sequence);
            if (Result != WatchResult.Ok)
                context.Log.Routine(LogChannel.Command, WatchBook.Callsign, "LIBRO DE GUARDIA: " + WatchBook.Describe(Result, Sequence) + ".");
        }
    }

    /// <summary>CERRAR LIBRO (0.0.73): retira todas las anotaciones y lo deja constar en la red de mando.</summary>
    public sealed class ClearWatchBookCommand : ISimCommand
    {
        public string Name => "CERRAR LIBRO DE GUARDIA";

        public WatchResult Result { get; private set; } = WatchResult.Empty;

        public int Cleared { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            Cleared = context.WatchBook.Clear();
            Result = Cleared > 0 ? WatchResult.Ok : WatchResult.Empty;
            context.Log.Routine(LogChannel.Command, WatchBook.Callsign, Cleared > 0
                ? "LIBRO DE GUARDIA CERRADO A LAS " + tick.CampaignTime + ": " + Cleared + " ANOTACIONES RETIRADAS."
                : "LIBRO DE GUARDIA: " + WatchBook.Describe(WatchResult.Empty, 0) + ".");
        }
    }
}
