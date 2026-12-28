using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;

namespace Retaguardia.Combat.Fatigue
{
    /// <summary>Etiquetas y comprobaciones de las órdenes de descanso y relevo (0.0.50).</summary>
    public static class FatigueCommands
    {
        public static string Label(RotationResult result)
        {
            switch (result)
            {
                case RotationResult.Locked: return "SIN ENLACE CON LOS SECTORES";
                case RotationResult.Fallen: return "SECTOR CAÍDO";
                case RotationResult.Operation: return "ESCUADRA EN OPERACIÓN DE RECAPTURA";
                case RotationResult.NotPosted: return "LA ESCUADRA NO ESTÁ EN SU PUESTO";
                case RotationResult.NotResting: return "LA ESCUADRA NO ESTÁ EN DESCANSO";
                case RotationResult.Busy: return "RELEVO YA EN CURSO";
                case RotationResult.NoReliever: return "SIN ESCUADRA EN DESCANSO MÁS FRESCA EN EL SECTOR";
                case RotationResult.NoChange: return "SIN CAMBIOS";
                case RotationResult.Done: return "ORDEN CURSADA";
                default: return "ORDEN NO VÁLIDA";
            }
        }

        internal static bool Ready(SimulationContext context, out FatigueState state, out RotationResult result)
        {
            if (!context.Services.TryGet(out state))
            {
                result = RotationResult.Invalid;
                return false;
            }

            bool ready = state.Active && state.Perimeter.Active;
            result = ready ? RotationResult.Done : RotationResult.Locked;
            return ready;
        }
    }

    /// <summary>Pasa una escuadra de su puesto a descanso en la retaguardia del sector, sin relevo (0.0.50).</summary>
    public sealed class RestSquadCommand : ISimCommand
    {
        public RestSquadCommand(int squadId)
        {
            SquadId = squadId;
        }

        public int SquadId { get; }

        public string Name => "DESCANSO DE ESCUADRA";

        public RotationResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            FatigueState state;
            RotationResult result;
            if (!FatigueCommands.Ready(context, out state, out result))
            {
                Result = result;
                return;
            }

            Squad q = state.Garrison.Find(SquadId);
            Result = state.CheckRest(q);
            if (Result != RotationResult.Done) return;
            string text = state.Rest(q, false);
            FrontApproach post = q.Post;
            if (!q.IsIndirect && post != null && post.Fire < PerimeterSystem.Unmanned) context.Log.Priority(LogChannel.Combat, FatigueState.Callsign, text);
            else context.Log.Routine(LogChannel.Combat, FatigueState.Callsign, text);
            state.Garrison.Touch();
        }
    }

    /// <summary>Devuelve a su puesto una escuadra en descanso (0.0.50).</summary>
    public sealed class ReturnSquadCommand : ISimCommand
    {
        public ReturnSquadCommand(int squadId)
        {
            SquadId = squadId;
        }

        public int SquadId { get; }

        public string Name => "VUELTA AL PUESTO";

        public RotationResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            FatigueState state;
            RotationResult result;
            if (!FatigueCommands.Ready(context, out state, out result))
            {
                Result = result;
                return;
            }

            Squad q = state.Garrison.Find(SquadId);
            Result = state.CheckReturn(q);
            if (Result != RotationResult.Done) return;
            context.Log.Routine(LogChannel.Combat, FatigueState.Callsign, state.Return(q, false));
            state.Garrison.Touch();
        }
    }

    /// <summary>
    /// Relevo en el puesto (0.0.50): una escuadra en descanso del sector, de la misma clase de fuego,
    /// ocupa el puesto de otra; al llegar, la relevada pasa a descanso. Sin relevo indicado, la más
    /// descansada que pueda.
    /// </summary>
    public sealed class RelieveSquadCommand : ISimCommand
    {
        public RelieveSquadCommand(int squadId, int relieverId = 0)
        {
            SquadId = squadId;
            RelieverId = relieverId;
        }

        public int SquadId { get; }

        public int RelieverId { get; }

        public string Name => "RELEVO EN EL PUESTO";

        public RotationResult Result { get; private set; }

        public ReliefOperation Relief { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            FatigueState state;
            RotationResult result;
            if (!FatigueCommands.Ready(context, out state, out result))
            {
                Result = result;
                return;
            }

            Squad q = state.Garrison.Find(SquadId);
            Squad by = RelieverId > 0 ? state.Garrison.Find(RelieverId) : state.BestReliever(q);
            Result = state.CheckRelief(q, by);
            if (Result != RotationResult.Done) return;
            Relief = state.Relieve(q, by, false);
            context.Log.Routine(LogChannel.Combat, FatigueState.Callsign, state.OrderText(Relief));
            state.Garrison.Touch();
        }
    }

    /// <summary>Rotación automática de un sector, o de todos con el sector vacío (0.0.50).</summary>
    public sealed class SetRotationCommand : ISimCommand
    {
        public SetRotationCommand(string sectorId, bool enabled)
        {
            SectorId = sectorId ?? string.Empty;
            Enabled = enabled;
        }

        public string SectorId { get; }

        public bool Enabled { get; }

        public string Name => "ROTACIÓN AUTOMÁTICA";

        public RotationResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            FatigueState state;
            if (!context.Services.TryGet(out state))
            {
                Result = RotationResult.Invalid;
                return;
            }

            int changed = 0;
            string names = string.Empty;
            for (int i = 0; i < state.Sectors.Count; i++)
            {
                SectorRotation r = state.Sectors[i];
                if (SectorId.Length > 0 && r.Front.Sector.Id != SectorId) continue;
                if (r.Auto == Enabled) continue;
                r.Auto = Enabled;
                changed++;
                names += (names.Length > 0 ? ", " : string.Empty) + r.Front.Callsign;
            }

            if (SectorId.Length > 0 && state.Find(SectorId) == null)
            {
                Result = RotationResult.Invalid;
                return;
            }

            if (changed == 0)
            {
                Result = RotationResult.NoChange;
                return;
            }

            state.Touch();
            context.Log.Routine(LogChannel.Combat, FatigueState.Callsign, Enabled
                ? "ROTACIÓN AUTOMÁTICA EN " + names + ": RELEVO DE LAS ESCUADRAS CANSADAS CON LAS DESCANSADAS DEL SECTOR, DESCANSO DE LAS CANSADAS CON EL PUESTO GUARNECIDO POR OTRA ESCUADRA Y DE LAS AGOTADAS CON EL SECTOR TRANQUILO, Y VUELTA A SUS PUESTOS AL QUEDAR DESCANSADAS O ANTE LA AMENAZA"
                : "ROTACIÓN AUTOMÁTICA SUSPENDIDA EN " + names + ": RELEVOS Y DESCANSOS A ORDEN DEL MANDO");
            Result = RotationResult.Done;
        }
    }
}
