using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Economy.Personnel;

namespace Retaguardia.Combat.Morale
{
    /// <summary>Resultado de las órdenes de moral (0.0.58).</summary>
    public enum MoraleResult : byte
    {
        Ok = 0,

        /// <summary>Sin moral operativa en la partida.</summary>
        NotReady = 1,

        Invalid = 2,

        /// <summary>La orden ya estaba en vigor.</summary>
        Unchanged = 3,

        /// <summary>Sector caído: no hay a quién servir.</summary>
        Fallen = 4,
    }

    public static class MoraleCommands
    {
        public static string Describe(MoraleResult r)
        {
            switch (r)
            {
                case MoraleResult.Ok: return "CURSADA";
                case MoraleResult.NotReady: return "SIN SECCIÓN DE PERSONAL";
                case MoraleResult.Unchanged: return "SIN CAMBIOS";
                case MoraleResult.Fallen: return "SECTOR CAÍDO";
                default: return "ORDEN NO VÁLIDA";
            }
        }

        internal static bool Ready(SimulationContext context, out MoraleState state, out MoraleResult result)
        {
            if (!context.Services.TryGet(out state) || !state.Configured)
            {
                result = MoraleResult.NotReady;
                return false;
            }

            result = MoraleResult.Ok;
            return true;
        }

        /// <summary>Texto de la orden de rancho de un sector: hombres y raciones diarias.</summary>
        internal static string Cost(MoraleState s, SectorMess m) => m.Callsign + " (" + s.MessMen(m.Front) + " HOMBRES, " + RearPersonnelState.Amount(s.MessCost(m.Front)) + " RACIONES DIARIAS)";
    }

    /// <summary>
    /// Ordena o suspende el rancho caliente al frente de un sector, o de todos los sectores sin caer si
    /// <see cref="SectorId"/> es nulo o vacío (0.0.58). La cocina central lo sirve a diario a la hora del
    /// rancho con raciones de la cámara de víveres.
    /// </summary>
    public sealed class SetHotMealCommand : ISimCommand
    {
        public SetHotMealCommand(string sectorId, bool on)
        {
            SectorId = sectorId;
            On = on;
        }

        public string SectorId { get; }

        public bool On { get; }

        public string Name => "RANCHO CALIENTE AL FRENTE";

        public MoraleResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            MoraleState s;
            MoraleResult result;
            if (!MoraleCommands.Ready(context, out s, out result))
            {
                Result = result;
                return;
            }

            bool all = string.IsNullOrEmpty(SectorId);
            SectorMess one = all ? null : s.FindMess(SectorId);
            if (!all && one == null)
            {
                Result = MoraleResult.Invalid;
                return;
            }

            if (one != null && On && one.Front.Fallen)
            {
                Result = MoraleResult.Fallen;
                return;
            }

            var names = new System.Text.StringBuilder();
            for (int i = 0; i < s.Mess.Count; i++)
            {
                SectorMess m = s.Mess[i];
                if (!all && m != one) continue;
                if (m.Ordered == On || (On && m.Front.Fallen)) continue;
                m.Ordered = On;
                if (names.Length > 0) names.Append(", ");
                names.Append(On ? MoraleCommands.Cost(s, m) : m.Callsign);
            }

            if (names.Length == 0)
            {
                Result = MoraleResult.Unchanged;
                return;
            }

            string clock = s.Catalog.Mess != null ? Threat.ThreatState.Clock(s.Catalog.Mess.Minute) : "1300";
            string text = On
                ? "RANCHO CALIENTE AL FRENTE ORDENADO PARA " + names + " A LAS " + clock + ", DE LA CÁMARA DE VÍVERES. TOTAL ORDENADO: " + RearPersonnelState.Amount(s.MessDaily)
                    + " RACIONES DIARIAS" + (s.Rear != null ? "; EXISTENCIAS " + RearPersonnelState.Amount(s.Rear.Stock) : string.Empty) + "."
                : "RANCHO CALIENTE AL FRENTE SUSPENDIDO PARA " + names + ". TOTAL ORDENADO: " + RearPersonnelState.Amount(s.MessDaily) + " RACIONES DIARIAS.";
            context.Log.Routine(LogChannel.Command, MoraleState.Callsign, text);
            s.Touch();
            Result = MoraleResult.Ok;
        }
    }
}
