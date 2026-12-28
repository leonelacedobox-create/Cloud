using System;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Combat.FireSupport
{
    /// <summary>Resultado de una orden a la central de fuegos (0.0.49).</summary>
    public enum FireResult : byte
    {
        Invalid = 0,
        Locked = 1,
        Fallen = 2,
        OutOfRange = 3,
        NoTubes = 4,
        NoRounds = 5,
        Busy = 6,
        NoHorde = 7,
        Full = 8,
        NoMission = 9,
        Done = 10,
    }

    public static class FireSupportCommands
    {
        public static string Label(FireResult result)
        {
            switch (result)
            {
                case FireResult.Locked: return "CENTRAL DE FUEGOS SIN ENLACE CON LAS SECCIONES";
                case FireResult.Fallen: return "SECTOR CAÍDO";
                case FireResult.OutOfRange: return "FUERA DEL ALCANCE DE LA SECCIÓN: SOLO SU SECTOR Y LOS VECINOS";
                case FireResult.NoTubes: return "SIN PIEZAS DE MORTERO EN POSICIÓN EN EL SECTOR";
                case FireResult.NoRounds: return "LA SECCIÓN NO TIENE GRANADAS";
                case FireResult.Busy: return "LA SECCIÓN YA TIRA OTRA MISIÓN";
                case FireResult.NoHorde: return "SIN HORDA ANUNCIADA SOBRE EL SECTOR";
                case FireResult.Full: return "DEMASIADAS MISIONES EN CURSO";
                case FireResult.NoMission: return "SIN ESA MISIÓN EN CURSO";
                case FireResult.Done: return "ORDEN CURSADA";
                default: return "ORDEN NO VÁLIDA";
            }
        }

        internal static bool Ready(SimulationContext context, out FireSupportState state, out FireResult result)
        {
            if (!context.Services.TryGet(out state) || !state.Configured)
            {
                result = FireResult.Invalid;
                return false;
            }

            result = state.Active ? FireResult.Done : FireResult.Locked;
            return state.Active;
        }

        /// <summary>
        /// Comprueba si la sección de <paramref name="source"/> puede tirar la misión sobre
        /// <paramref name="target"/> ahora: alcance, piezas, granadas, sección libre y, para la barrera,
        /// horda anunciada sobre el sector.
        /// </summary>
        public static FireResult Check(FireSupportState state, FireMissionDefinition def, FrontSector target, FrontSector source)
        {
            if (state == null || def == null || target == null || source == null) return FireResult.Invalid;
            if (!state.Active) return FireResult.Locked;
            if (target.Fallen || source.Fallen) return FireResult.Fallen;
            if (!FireSupportState.InRange(source, target)) return FireResult.OutOfRange;
            FireUnit u = state.Of(source).Unit;
            if (u.Tubes == 0) return FireResult.NoTubes;
            if (u.Rounds < 2) return FireResult.NoRounds;
            if (!u.Free) return FireResult.Busy;
            if (def.Kind == FireMissionKind.Barrage)
            {
                Horde h = state.Threat != null ? state.Threat.Horde : null;
                if (h == null || !h.Warned || h.Sector != target) return FireResult.NoHorde;
            }

            if (state.Missions.Count >= FireSupportState.MaxMissions) return FireResult.Full;
            return FireResult.Done;
        }

        /// <summary>
        /// Parte de la orden: "MISIÓN DE FUEGO 3, HOSTIGAMIENTO SOBRE CE DESDE LA SECCIÓN DE MORTEROS DE CE
        /// (1 PIEZA, 14 GRANADAS): 6 GRANADAS POR PIEZA Y HORA HASTA LAS 1420".
        /// </summary>
        public static string OrderText(FireSupportState state, FireMission m)
        {
            FireUnit u = state.Of(m.Source).Unit;
            FireMissionDefinition d = m.Definition;
            var sb = new StringBuilder(200);
            sb.Append("MISIÓN DE FUEGO ").Append(m.Number).Append(", ").Append(d.Short).Append(" SOBRE ").Append(m.Target.Callsign).Append(" DESDE LA SECCIÓN DE MORTEROS DE ")
                .Append(m.Source.Callsign).Append(" (").Append(u.Tubes).Append(u.Tubes == 1 ? " PIEZA, " : " PIEZAS, ").Append(u.Rounds).Append(" GRANADAS): ");
            switch (d.Kind)
            {
                case FireMissionKind.Harass:
                    sb.Append(Num(d.Rate)).Append(" GRANADAS POR PIEZA Y HORA HASTA LAS ").Append(ThreatState.Clock(m.EndAt));
                    break;
                case FireMissionKind.Barrage:
                    sb.Append(d.Salvo).Append(" GRANADAS POR PIEZA SOBRE CADA GRUPO DE LA HORDA EN SU APROXIMACIÓN");
                    break;
                default:
                    sb.Append(d.Salvo).Append(" GRANADAS POR PIEZA SOBRE CADA GRUPO A CORTA DISTANCIA HASTA LAS ").Append(ThreatState.Clock(m.EndAt));
                    break;
            }

            if (m.Flank) sb.Append(". FUEGO SOBRE EL VECINO: EFICACIA ").Append(Math.Round(FireSupportState.FlankEfficiency * 100).ToString(CultureInfo.InvariantCulture)).Append(" %");
            if (m.Auto) sb.Append(". SIN GASTAR LA RESERVA DE ").Append(d.Reserve).Append(" GRANADAS POR PIEZA");
            return sb.ToString();
        }

        private static string Num(double v) => Math.Abs(v - Math.Round(v)) < 1e-9 ? Math.Round(v).ToString(CultureInfo.InvariantCulture) : v.ToString("0.0", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Ordena una misión de fuego (0.0.49): la sección de morteros de <see cref="SourceId"/> tira la misión
    /// <see cref="MissionId"/> sobre <see cref="TargetId"/> (su sector o un vecino). La ordenada por el
    /// mando gasta todas las granadas de las piezas si hace falta.
    /// </summary>
    public sealed class OrderFireMissionCommand : ISimCommand
    {
        public OrderFireMissionCommand(string missionId, string targetId, string sourceId)
        {
            MissionId = missionId ?? string.Empty;
            TargetId = targetId ?? string.Empty;
            SourceId = sourceId ?? string.Empty;
        }

        public string MissionId { get; }

        public string TargetId { get; }

        public string SourceId { get; }

        public string Name => "MISIÓN DE FUEGO";

        public FireResult Result { get; private set; }

        public FireMission Mission { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            FireSupportState state;
            FireResult result;
            if (!FireSupportCommands.Ready(context, out state, out result))
            {
                Result = result;
                return;
            }

            FireMissionDefinition def;
            FrontSector target = state.Perimeter.Find(TargetId), source = state.Perimeter.Find(SourceId);
            if (!state.Catalog.FireMissions.TryGet(MissionId, out def) || target == null || source == null)
            {
                Result = FireResult.Invalid;
                return;
            }

            state.Sync();
            Result = FireSupportCommands.Check(state, def, target, source);
            if (Result != FireResult.Done) return;
            long now = ThreatState.MinuteOf(tick.CampaignTime);
            Mission = state.Open(def, target, source, now, now + def.Minutes, false);
            context.Log.Routine(LogChannel.Combat, FireSupportState.Callsign, FireSupportCommands.OrderText(state, Mission) + ".");
        }
    }

    /// <summary>Suspende una misión de fuego en curso (0.0.49).</summary>
    public sealed class CancelFireMissionCommand : ISimCommand
    {
        public CancelFireMissionCommand(int number)
        {
            Number = number;
        }

        public int Number { get; }

        public string Name => "SUSPENDER MISIÓN DE FUEGO";

        public FireResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            FireSupportState state;
            FireResult result;
            if (!FireSupportCommands.Ready(context, out state, out result))
            {
                Result = result;
                return;
            }

            FireMission m = state.MissionNumber(Number);
            if (m == null)
            {
                Result = FireResult.NoMission;
                return;
            }

            context.Log.Routine(LogChannel.Combat, FireSupportState.Callsign, state.Close(m, "SUSPENDIDA POR EL MANDO") + ".");
            Result = FireResult.Done;
        }
    }

    /// <summary>Plan de fuegos automático (0.0.49): con él, cada emergencia recibe su misión sin gastar la reserva de las piezas.</summary>
    public sealed class SetFirePlanCommand : ISimCommand
    {
        public SetFirePlanCommand(bool automatic)
        {
            Automatic = automatic;
        }

        public bool Automatic { get; }

        public string Name => "PLAN DE FUEGOS";

        public FireResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            FireSupportState state;
            if (!context.Services.TryGet(out state) || !state.Configured)
            {
                Result = FireResult.Invalid;
                return;
            }

            Result = FireResult.Done;
            if (state.Automatic == Automatic) return;
            state.Automatic = Automatic;
            state.Touch();
            context.Log.Routine(LogChannel.Combat, FireSupportState.Callsign, Automatic
                ? "PLAN DE FUEGOS AUTOMÁTICO: BARRERA ANTE CADA HORDA ANUNCIADA, HOSTIGAMIENTO EN CADA PICO DE ACTIVIDAD Y PROTECCIÓN FINAL AL PRIMER CONTACTO A CORTA DISTANCIA DE UNA EMERGENCIA, SIN GASTAR LA RESERVA DE LAS PIEZAS."
                : "PLAN DE FUEGOS SUSPENDIDO: LAS MISIONES SALEN A ORDEN DEL MANDO. LAS EN CURSO CONTINÚAN.");
        }
    }
}
