using System.Text;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;

namespace Retaguardia.Combat.Garrison
{
    /// <summary>Resultado de una orden a la jefatura de personal del perímetro.</summary>
    public enum GarrisonResult : byte
    {
        Invalid = 0,
        Locked = 1,
        NoChange = 2,
        NoSlot = 3,
        NoMen = 4,
        NoMaterial = 5,
        Done = 6,

        /// <summary>El sector ha caído (0.0.46): no admite guarnición hasta su recuperación.</summary>
        Fallen = 7,
    }

    public static class GarrisonResults
    {
        public static string Label(GarrisonResult result)
        {
            switch (result)
            {
                case GarrisonResult.Locked: return "SIN ENLACE CON LOS SECTORES";
                case GarrisonResult.NoChange: return "SIN CAMBIOS";
                case GarrisonResult.NoSlot: return "SIN PLAZA DE ESCUADRA EN EL SECTOR";
                case GarrisonResult.NoMen: return "RESERVA INSUFICIENTE EN BASE CENTRAL";
                case GarrisonResult.NoMaterial: return "MATERIAL INSUFICIENTE EN BASE CENTRAL";
                case GarrisonResult.Done: return "ORDEN CURSADA";
                case GarrisonResult.Fallen: return "SECTOR CAÍDO";
                default: return "ORDEN NO VÁLIDA";
            }
        }

        internal static bool Ready(SimulationContext context, out GarrisonState state, out GarrisonResult result)
        {
            if (!context.Services.TryGet(out state))
            {
                result = GarrisonResult.Invalid;
                return false;
            }

            result = state.Perimeter.Active ? GarrisonResult.Done : GarrisonResult.Locked;
            return state.Perimeter.Active;
        }

        internal static FrontApproach Approach(FrontSector sector, string approachId)
        {
            if (string.IsNullOrEmpty(approachId)) return null;
            for (int i = 0; i < sector.Approaches.Count; i++) if (sector.Approaches[i].Definition.Id == approachId) return sector.Approaches[i];
            return null;
        }
    }

    /// <summary>
    /// Forma una escuadra para un sector (0.0.42): exige plaza libre en la guarnición del sector,
    /// hombres de plantilla en la reserva y el material de la escuadra en Base Central. La escuadra se
    /// instruye en Base Central, marcha al sector y ocupa su puesto: el acceso indicado o, si no se
    /// indica, el de menos fuego de escuadras; los morteros, el asentamiento del sector.
    /// </summary>
    public sealed class FormSquadCommand : ISimCommand
    {
        public FormSquadCommand(string sectorId, string squadId, string approachId = null)
        {
            SectorId = sectorId ?? string.Empty;
            SquadId = squadId ?? string.Empty;
            ApproachId = approachId ?? string.Empty;
        }

        public string SectorId { get; }

        public string SquadId { get; }

        public string ApproachId { get; }

        public string Name => "FORMACIÓN DE ESCUADRA";

        public GarrisonResult Result { get; private set; }

        /// <summary>Escuadra formada (null si no se cursó).</summary>
        public Squad Squad { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            GarrisonState state;
            GarrisonResult result;
            EconomyState economy;
            if (!GarrisonResults.Ready(context, out state, out result))
            {
                Result = result;
                return;
            }

            FrontSector sector = state.Perimeter.Find(SectorId);
            if (sector == null || !state.Catalog.Squads.Contains(SquadId) || !context.Services.TryGet(out economy))
            {
                Result = GarrisonResult.Invalid;
                return;
            }

            if (sector.Fallen)
            {
                Result = GarrisonResult.Fallen;
                return;
            }

            SquadDefinition def = state.Catalog.Squads.Require(SquadId);
            IUnlockQuery unlocks;
            if (def.Unlock.Length > 0 && (!context.Services.TryGet(out unlocks) || !unlocks.IsUnlocked(def.Unlock)))
            {
                Result = GarrisonResult.Locked;
                return;
            }

            FrontApproach post = null;
            if (!def.Indirect)
            {
                post = ApproachId.Length > 0 ? GarrisonResults.Approach(sector, ApproachId) : GarrisonState.DefaultPost(sector);
                if (post == null)
                {
                    Result = GarrisonResult.Invalid;
                    return;
                }
            }

            if (!GarrisonState.HasFreeSlot(sector))
            {
                Result = GarrisonResult.NoSlot;
                return;
            }

            if (state.ReserveCount < def.Men)
            {
                Result = GarrisonResult.NoMen;
                return;
            }

            if (!economy.Base.TrySpend(def.FormCost))
            {
                Result = GarrisonResult.NoMaterial;
                return;
            }

            Squad q = state.Create(def, sector, post, SquadStatus.Forming, def.FormHours * 60);
            for (int k = 0; k < def.Men; k++) state.Place(state.TakeReserve(def.Slots[k]), q, k, SoldierStatus.Fit, 0);
            q.Evaluate();
            state.TotalFormed++;
            state.Touch();
            state.Perimeter.Evaluate();
            context.Counters.Increment(CombatCounters.SquadsFormed);
            Squad = q;
            context.Log.Routine(LogChannel.Combat, GarrisonState.Callsign, "ORDEN DE FORMACIÓN: " + q.Callsign + " (" + def.Name + ", " + def.Weapon + ") CON " + def.Men
                + " HOMBRES DE LA RESERVA Y " + def.FormCost.Describe(state.Catalog.Items) + ". INSTRUCCIÓN " + GarrisonState.Minutes(def.FormHours * 60) + " EN BASE CENTRAL Y MARCHA DE "
                + GarrisonState.Minutes(GarrisonState.TransitMinutes(sector)) + ". PUESTO: " + (post != null ? post.Name : "ASENTAMIENTO DE MORTEROS DEL SECTOR") + ". RESERVA: "
                + state.ReserveCount + " HOMBRES");
            Result = GarrisonResult.Done;
        }
    }

    /// <summary>
    /// Cambia el puesto de una escuadra de tiro directo a otro acceso de su sector (0.0.42). En
    /// posición, deja su acceso y tarda 20 min en ocupar el nuevo; en formación o en marcha, solo cambia
    /// el destino.
    /// </summary>
    public sealed class RedeploySquadCommand : ISimCommand
    {
        public RedeploySquadCommand(int squadId, string approachId)
        {
            SquadId = squadId;
            ApproachId = approachId ?? string.Empty;
        }

        public int SquadId { get; }

        public string ApproachId { get; }

        public string Name => "CAMBIO DE PUESTO";

        public GarrisonResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            GarrisonState state;
            GarrisonResult result;
            if (!GarrisonResults.Ready(context, out state, out result))
            {
                Result = result;
                return;
            }

            Squad q = state.Find(SquadId);
            FrontApproach post = q != null ? GarrisonResults.Approach(q.Sector, ApproachId) : null;
            if (q == null || post == null || q.IsIndirect || q.Status == SquadStatus.Withdrawing)
            {
                Result = GarrisonResult.Invalid;
                return;
            }

            if (q.Post == post)
            {
                Result = GarrisonResult.NoChange;
                return;
            }

            FrontApproach before = q.Post;
            state.SetPost(q, post);
            if (q.Status == SquadStatus.Posted)
            {
                q.Status = SquadStatus.Moving;
                q.Remaining = GarrisonState.RedeployMinutes;
            }

            q.Evaluate();
            state.Touch();
            state.Perimeter.Evaluate();
            string text = q.Sector.Callsign + ": " + q.Callsign + " CAMBIA DE PUESTO: DE " + (before != null ? before.Name : "SIN PUESTO") + " A " + post.Name
                + (q.Status == SquadStatus.Moving && q.Remaining <= GarrisonState.RedeployMinutes ? ", EN POSICIÓN EN " + GarrisonState.Minutes(q.Remaining) : string.Empty)
                + (before != null ? ". FUEGO EN " + before.Name + ": " + PerimeterState.Percent(before.Fire) : string.Empty);
            if (before != null && before.Fire < 0.02) context.Log.Priority(LogChannel.Combat, GarrisonState.Callsign, text + ". ACCESO SIN GUARNECER");
            else context.Log.Routine(LogChannel.Combat, GarrisonState.Callsign, text);
            Result = GarrisonResult.Done;
        }
    }

    /// <summary>
    /// Repliega una escuadra a Base Central y la disuelve (0.0.42): deja libre su plaza en el sector;
    /// al llegar, sus hombres pasan a la reserva y su armamento vuelve al parque. Una escuadra aún en
    /// formación se disuelve en el acto. Los reemplazos en camino vuelven a la reserva.
    /// </summary>
    public sealed class WithdrawSquadCommand : ISimCommand
    {
        public WithdrawSquadCommand(int squadId)
        {
            SquadId = squadId;
        }

        public int SquadId { get; }

        public string Name => "REPLIEGUE DE ESCUADRA";

        public GarrisonResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            GarrisonState state;
            GarrisonResult result;
            if (!GarrisonResults.Ready(context, out state, out result))
            {
                Result = result;
                return;
            }

            Squad q = state.Find(SquadId);
            if (q == null)
            {
                Result = GarrisonResult.Invalid;
                return;
            }

            if (q.Status == SquadStatus.Withdrawing)
            {
                Result = GarrisonResult.NoChange;
                return;
            }

            FrontApproach post = q.Post;
            EconomyState economy;
            if (q.Status == SquadStatus.Forming)
            {
                state.Disband(q);
                state.TotalWithdrawn++;
                if (context.Services.TryGet(out economy)) economy.Base.AddAll(q.Definition.FormCost);
                state.Touch();
                state.Perimeter.Evaluate();
                context.Log.Routine(LogChannel.Combat, GarrisonState.Callsign, q.Callsign + " DISUELTA EN FORMACIÓN: " + q.Definition.Men + " HOMBRES A LA RESERVA, MATERIAL DEVUELTO AL PARQUE");
                Result = GarrisonResult.Done;
                return;
            }

            int recalled = 0;
            for (int k = 0; k < q.Definition.Men; k++)
            {
                Soldier m = q.MemberAt(k);
                if (m == null) continue;
                if (m.Status == SoldierStatus.InTransit)
                {
                    state.ToReserve(m);
                    recalled++;
                }
                else if (m.Status == SoldierStatus.Wounded)
                {
                    // El herido recibe el alta en la reserva.
                    m.Squad = null;
                    m.Slot = -1;
                    state.ClearSlot(q, k);
                }
            }

            state.Detach(q);
            q.Post = post;
            q.Status = SquadStatus.Withdrawing;
            q.Remaining = GarrisonState.TransitMinutes(q.Sector);
            q.Evaluate();
            state.Touch();
            state.Perimeter.Evaluate();
            string text = q.Sector.Callsign + ": " + q.Callsign + " SE REPLIEGA A BASE CENTRAL CON " + q.Present + (q.Present == 1 ? " HOMBRE" : " HOMBRES") + ", LLEGADA EN "
                + GarrisonState.Minutes(q.Remaining) + (recalled > 0 ? ". " + recalled + " REEMPLAZOS EN CAMINO VUELVEN A LA RESERVA" : string.Empty)
                + (post != null ? ". FUEGO EN " + post.Name + ": " + PerimeterState.Percent(post.Fire) : string.Empty);
            if (post != null && post.Fire < 0.02) context.Log.Priority(LogChannel.Combat, GarrisonState.Callsign, text + ". ACCESO SIN GUARNECER");
            else context.Log.Routine(LogChannel.Combat, GarrisonState.Callsign, text);
            Result = GarrisonResult.Done;
        }
    }

    /// <summary>Envía en el acto la reserva a cubrir las plazas vacantes de un sector (0.0.42).</summary>
    public sealed class ReplaceCasualtiesCommand : ISimCommand
    {
        public ReplaceCasualtiesCommand(string sectorId)
        {
            SectorId = sectorId ?? string.Empty;
        }

        public string SectorId { get; }

        public string Name => "CUBRIR BAJAS";

        public GarrisonResult Result { get; private set; }

        public int Sent { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            GarrisonState state;
            GarrisonResult result;
            if (!GarrisonResults.Ready(context, out state, out result))
            {
                Result = result;
                return;
            }

            FrontSector sector = state.Perimeter.Find(SectorId);
            if (sector == null)
            {
                Result = GarrisonResult.Invalid;
                return;
            }

            if (sector.Fallen)
            {
                Result = GarrisonResult.Fallen;
                return;
            }

            if (GarrisonState.Vacancies(sector) == 0)
            {
                Result = GarrisonResult.NoChange;
                return;
            }

            if (state.ReserveCount == 0)
            {
                Result = GarrisonResult.NoMen;
                return;
            }

            var text = new StringBuilder();
            Sent = state.Allocate(sector, state.Perimeter.Minute, text);
            state.Perimeter.Evaluate();
            context.Counters.Add(CombatCounters.Dispatched, Sent);
            context.Log.Routine(LogChannel.Combat, GarrisonState.Callsign, text.ToString());
            Result = Sent > 0 ? GarrisonResult.Done : GarrisonResult.NoChange;
        }
    }

    /// <summary>Cobertura automática de bajas con la reserva (0.0.42).</summary>
    public sealed class SetAutoReplaceCommand : ISimCommand
    {
        public SetAutoReplaceCommand(bool enabled)
        {
            Enabled = enabled;
        }

        public bool Enabled { get; }

        public string Name => "COBERTURA AUTOMÁTICA DE BAJAS";

        public GarrisonResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            GarrisonState state;
            if (!context.Services.TryGet(out state))
            {
                Result = GarrisonResult.Invalid;
                return;
            }

            if (state.AutoReplace == Enabled)
            {
                Result = GarrisonResult.NoChange;
                return;
            }

            state.AutoReplace = Enabled;
            state.Touch();
            context.Log.Routine(LogChannel.Combat, GarrisonState.Callsign, Enabled
                ? "COBERTURA AUTOMÁTICA DE BAJAS: LA RESERVA CUBRE LAS PLAZAS VACANTES CADA 15 MIN"
                : "COBERTURA AUTOMÁTICA DE BAJAS SUSPENDIDA: LA RESERVA QUEDA RETENIDA EN BASE CENTRAL HASTA NUEVA ORDEN");
            Result = GarrisonResult.Done;
        }
    }

    /// <summary>Sector que recibe primero los reemplazos; vacío para el orden del perímetro (0.0.42).</summary>
    public sealed class SetReplacementPriorityCommand : ISimCommand
    {
        public SetReplacementPriorityCommand(string sectorId)
        {
            SectorId = sectorId ?? string.Empty;
        }

        public string SectorId { get; }

        public string Name => "PRIORIDAD DE REEMPLAZOS";

        public GarrisonResult Result { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            GarrisonState state;
            if (!context.Services.TryGet(out state))
            {
                Result = GarrisonResult.Invalid;
                return;
            }

            FrontSector sector = SectorId.Length > 0 ? state.Perimeter.Find(SectorId) : null;
            if (SectorId.Length > 0 && sector == null)
            {
                Result = GarrisonResult.Invalid;
                return;
            }

            if (state.Priority == sector)
            {
                Result = GarrisonResult.NoChange;
                return;
            }

            state.Priority = sector;
            state.Touch();
            context.Log.Routine(LogChannel.Combat, GarrisonState.Callsign, sector != null
                ? "PRIORIDAD DE REEMPLAZOS: " + sector.Callsign + " (" + sector.Sector.Name + ") RECIBE PRIMERO LA RESERVA"
                : "PRIORIDAD DE REEMPLAZOS RETIRADA: LA RESERVA SE REPARTE POR CRITICIDAD Y ORDEN DEL PERÍMETRO");
            Result = GarrisonResult.Done;
        }
    }
}
