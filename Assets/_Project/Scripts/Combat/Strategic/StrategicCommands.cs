using Retaguardia.Combat.Threat;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Combat.Strategic
{
    /// <summary>Resultado de una orden de explotación de un sector sostenido (0.0.51).</summary>
    public enum ExploitationResult : byte
    {
        Done = 0,
        Invalid = 1,
        Locked = 2,
        Fallen = 3,
        NoChange = 4,
    }

    /// <summary>Fija la explotación de un sector sostenido (0.0.51): restringida, ordinaria o intensiva.</summary>
    public sealed class SetExploitationCommand : ISimCommand
    {
        public SetExploitationCommand(string sectorId, ExploitationLevel level)
        {
            SectorId = sectorId ?? string.Empty;
            Level = level;
        }

        public string SectorId { get; }

        public ExploitationLevel Level { get; }

        public string Name => "EXPLOTACIÓN DE SECTOR";

        public ExploitationResult Result { get; private set; }

        public static string Label(ExploitationResult result)
        {
            switch (result)
            {
                case ExploitationResult.Done: return "ORDEN CURSADA";
                case ExploitationResult.Locked: return "SIN ENLACE CON LOS SECTORES";
                case ExploitationResult.Fallen: return "SECTOR CAÍDO: SIN EXPLOTACIÓN";
                case ExploitationResult.NoChange: return "SIN CAMBIOS";
                default: return "ORDEN NO VÁLIDA";
            }
        }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            if (!context.Services.TryGet(out StrategicState state))
            {
                Result = ExploitationResult.Invalid;
                return;
            }

            if (!state.Active || !state.Perimeter.Active)
            {
                Result = ExploitationResult.Locked;
                return;
            }

            SectorHold h = state.Find(SectorId);
            ExploitationDefinition d = state.Def(Level);
            if (h == null || d == null)
            {
                Result = ExploitationResult.Invalid;
                return;
            }

            if (h.Front.Fallen)
            {
                Result = ExploitationResult.Fallen;
                return;
            }

            if (h.Exploitation == Level)
            {
                Result = ExploitationResult.NoChange;
                return;
            }

            h.Exploitation = Level;
            if (state.Measure(h))
            {
                state.Apply(h);
                state.Perimeter.Evaluate();
            }

            string text = h.Callsign + ": EXPLOTACIÓN " + d.Name + " ORDENADA; BONIFICACIÓN DEL SECTOR AL " + StrategicState.Percent(h.Factor)
                + ", ATRACCIÓN DE INFECTADOS ×" + h.Attraction.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                + (h.Effective != Level ? " (SUSPENDIDA MIENTRAS EL SECTOR SIGA EN " + (state.Catalog.StatusOf(h.Front.Status)?.Name ?? h.Front.Status.ToString()) + ")" : string.Empty) + ".";
            state.Record(HoldRecordKind.Exploitation, h, ThreatState.When(state.Now), text);
            context.Log.Routine(LogChannel.Combat, StrategicState.Callsign, text);
            state.Touch();
            Result = ExploitationResult.Done;
        }
    }
}
