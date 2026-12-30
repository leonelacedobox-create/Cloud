using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;

namespace Retaguardia.Combat.Recon
{
    /// <summary>
    /// Orden de misión a la Sección de Reconocimiento (0.0.67): la misión del catálogo sobre un sector, o sin sector si
    /// cubre todo el frente. Comprueba la autorización, el sector, las horas de salida, el enfriamiento, el equipo libre y
    /// el coste en Base Central; cobra el coste y la misión sale en el acto.
    /// </summary>
    public sealed class ReconMissionCommand : ISimCommand
    {
        public ReconMissionCommand(string missionId, string sectorId)
        {
            MissionId = missionId ?? string.Empty;
            SectorId = sectorId ?? string.Empty;
        }

        public string Name => "recon.mission";

        public string MissionId { get; }

        public string SectorId { get; }

        public ReconResult Result { get; private set; } = ReconResult.Inactive;

        public string Detail { get; private set; } = string.Empty;

        /// <summary>Misión que ha salido (null si se deniega).</summary>
        public ReconMission Mission { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ReconState s;
            if (!context.Services.TryGet(out s) || !s.Configured)
            {
                Result = ReconResult.Inactive;
                Detail = "SECCIÓN DE RECONOCIMIENTO FUERA DE SERVICIO";
                return;
            }

            long now = ThreatState.MinuteOf(tick.CampaignTime);
            ReconDefinition d = s.MissionOf(MissionId);
            FrontSector sector = SectorId.Length > 0 ? s.Perimeter.Find(SectorId) : null;
            string label = d != null ? d.Abbr + " SOBRE " + (sector != null ? sector.Callsign : SectorId.Length > 0 ? SectorId : "TODO EL FRENTE") : MissionId;
            if (SectorId.Length > 0 && sector == null)
            {
                Result = ReconResult.BadSector;
                Detail = "SECTOR NO PREVISTO";
            }
            else
            {
                IUnlockQuery unlocks;
                context.Services.TryGet(out unlocks);
                ReconTeam team;
                string detail;
                Result = s.Check(d, sector, unlocks, now, out detail, out team);
                Detail = detail;
                if (Result == ReconResult.Ok)
                {
                    Mission = s.Launch(d, sector, team, now, false);
                    context.Counters.Increment(ReconSystem.MissionsCounter);
                    string text = ReconSystem.LaunchText(s, Mission);
                    s.Note(now, text, false);
                    context.Log.Routine(LogChannel.Combat, ReconState.Callsign, text);
                    return;
                }
            }

            context.Log.Routine(LogChannel.Combat, ReconState.Callsign, "MISIÓN " + label + " DENEGADA, " + Detail + ".");
        }
    }

    /// <summary>Repliegue de una misión por orden del mando (0.0.67): vuelve en el acto con la parte de la información de lo recorrido.</summary>
    public sealed class RecallReconCommand : ISimCommand
    {
        public RecallReconCommand(int serial)
        {
            Serial = serial;
        }

        public string Name => "recon.recall";

        public int Serial { get; }

        public ReconResult Result { get; private set; } = ReconResult.Inactive;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ReconState s;
            if (!context.Services.TryGet(out s) || !s.Configured || !s.Active)
            {
                Result = ReconResult.Inactive;
                return;
            }

            long now = ThreatState.MinuteOf(tick.CampaignTime);
            ReconMission m = s.Find(Serial);
            if (m == null)
            {
                Result = ReconResult.Unknown;
                context.Log.Routine(LogChannel.Combat, ReconState.Callsign, "REPLIEGUE DENEGADO: SIN MISIÓN N.º " + Serial + " EN CURSO.");
                return;
            }

            Result = ReconResult.Ok;
            string text = ReconSystem.Return(s, m, now, context.GetRandomStream(ReconState.RandomStream), ReconEnd.Recalled);
            s.Note(now, text, false);
            context.Log.Routine(LogChannel.Combat, ReconState.Callsign, text);
        }
    }

    /// <summary>
    /// Plan de reconocimiento de un sector (0.0.67): la misión de equipo que sale sola, a la hora en punto, cuando la
    /// información del sector baja del umbral de la sección y hay equipo, horas de salida y coste. Sin misión, lo retira.
    /// </summary>
    public sealed class ReconPlanCommand : ISimCommand
    {
        public ReconPlanCommand(string sectorId, string missionId)
        {
            SectorId = sectorId ?? string.Empty;
            MissionId = missionId ?? string.Empty;
        }

        public string Name => "recon.plan";

        public string SectorId { get; }

        public string MissionId { get; }

        public ReconResult Result { get; private set; } = ReconResult.Inactive;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ReconState s;
            if (!context.Services.TryGet(out s) || !s.Configured)
            {
                Result = ReconResult.Inactive;
                return;
            }

            long now = ThreatState.MinuteOf(tick.CampaignTime);
            FrontSector sector = s.Perimeter.Find(SectorId);
            if (sector == null)
            {
                Result = ReconResult.BadSector;
                return;
            }

            ReconDefinition d = MissionId.Length > 0 ? s.MissionOf(MissionId) : null;
            if (MissionId.Length > 0 && d == null)
            {
                Result = ReconResult.Unknown;
                return;
            }

            if (d != null && !ReconState.Plannable(d))
            {
                Result = ReconResult.NotPlannable;
                context.Log.Routine(LogChannel.Combat, ReconState.Callsign, "PLAN DE RECONOCIMIENTO DENEGADO: " + d.Name + " NO ADMITE PLAN POR SECTOR.");
                return;
            }

            if (d != null && d.Unlock.Length > 0)
            {
                IUnlockQuery unlocks;
                if (!context.Services.TryGet(out unlocks) || !unlocks.IsUnlocked(d.Unlock))
                {
                    Result = ReconResult.Unauthorized;
                    context.Log.Routine(LogChannel.Combat, ReconState.Callsign, "PLAN DE RECONOCIMIENTO DENEGADO: " + d.Name + " SIN AUTORIZACIÓN DEL ALTO MANDO.");
                    return;
                }
            }

            Result = ReconResult.Ok;
            s.SetPlan(sector, d);
            string text = d != null
                ? "PLAN DE RECONOCIMIENTO SOBRE " + sector.Callsign + ": " + d.Name + " CADA VEZ QUE LA INFORMACIÓN BAJE DEL " + ReconState.Percent(s.Section.AutoBelow) + "."
                : "PLAN DE RECONOCIMIENTO SOBRE " + sector.Callsign + " RETIRADO.";
            s.Note(now, text, false);
            context.Log.Routine(LogChannel.Combat, ReconState.Callsign, text);
        }
    }
}
