using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;

namespace Retaguardia.Presentation
{
    /// <summary>Situación de una plaza de la plantilla en la ficha de escuadra.</summary>
    public enum CrewSlotState : byte
    {
        Fit = 0,
        Inbound = 1,
        Wounded = 2,
        Vacant = 3,
    }

    /// <summary>Escuadra del sector seleccionado.</summary>
    public sealed class GarrisonSquadRow
    {
        private readonly List<string> _slotNames = new List<string>();
        private readonly List<CrewSlotState> _slotStates = new List<CrewSlotState>();

        public int Id { get; internal set; }

        public string Callsign { get; internal set; } = string.Empty;

        /// <summary>"AMP-1/PN · PIEZA DE AMETRALLADORA PESADA".</summary>
        public string Title { get; internal set; } = string.Empty;

        /// <summary>"AMETRALLADORA PESADA 12.7 SOBRE AFUSTE · 12.7X99MM".</summary>
        public string WeaponText { get; internal set; } = string.Empty;

        /// <summary>"PUESTO: TABLERO DEL PUENTE" / "ASENTAMIENTO DE MORTEROS DEL SECTOR".</summary>
        public string PostText { get; internal set; } = string.Empty;

        public string PostId { get; internal set; } = string.Empty;

        public SquadStatus Status { get; internal set; }

        /// <summary>"EN POSICIÓN" / "EN MARCHA · LLEGA EN 20 MIN" / "EN FORMACIÓN EN BASE CENTRAL · 12 H".</summary>
        public string StatusText { get; internal set; } = string.Empty;

        /// <summary>"2 DE 2 HOMBRES · EFICACIA 60 % · CONTRA MASAS 62 %".</summary>
        public string StrengthText { get; internal set; } = string.Empty;

        /// <summary>"JEFE DE EQUIPO APTO · TIRADOR HERIDO · CARGADOR VACANTE".</summary>
        public string CrewText { get; internal set; } = string.Empty;

        /// <summary>"BAJAS: 1 MUERTO, 2 HERIDOS" / "SIN BAJAS".</summary>
        public string CasualtiesText { get; internal set; } = string.Empty;

        public double Manning { get; internal set; }

        public bool Indirect { get; internal set; }

        /// <summary>Plazas sin cubrir, arma sin servidores o escuadra sin hombres en posición.</summary>
        public bool Alert { get; internal set; }

        public bool CanRedeploy { get; internal set; }

        public bool CanWithdraw { get; internal set; }

        public IReadOnlyList<string> SlotNames => _slotNames;

        public IReadOnlyList<CrewSlotState> SlotStates => _slotStates;

        internal List<string> SlotNameList => _slotNames;

        internal List<CrewSlotState> SlotStateList => _slotStates;
    }

    /// <summary>Escuadra tipo que se puede formar para el sector seleccionado.</summary>
    public sealed class GarrisonFormRow
    {
        public string Id { get; internal set; } = string.Empty;

        /// <summary>"PIEZA DE AMETRALLADORA PESADA (AMP)".</summary>
        public string Title { get; internal set; } = string.Empty;

        /// <summary>"2 HOMBRES: TIRADOR, CARGADOR · AMETRALLADORA PESADA 12.7 SOBRE AFUSTE".</summary>
        public string SpecText { get; internal set; } = string.Empty;

        /// <summary>"EFICACIA 60 % · CONTRA MASAS 62 % · SIN CARGADOR 25 %".</summary>
        public string FireText { get; internal set; } = string.Empty;

        /// <summary>"MATERIAL: 40 REPUESTOS, 160 CHATARRA · INSTRUCCIÓN 14 H · MARCHA 64 MIN".</summary>
        public string CostText { get; internal set; } = string.Empty;

        /// <summary>"PUESTO PREVISTO: PARQUE DEL PABELLÓN ESTE".</summary>
        public string PostText { get; internal set; } = string.Empty;

        public bool CanForm { get; internal set; }

        public string Block { get; internal set; } = string.Empty;
    }

    /// <summary>
    /// Guarnición del sector seleccionado en la pestaña FRENTE (0.0.42): reserva de reemplazos y
    /// bajas del perímetro, cobertura automática y prioridad de reemplazos, escuadras del sector con su
    /// puesto, plantilla por plazas y eficacia (CAMBIAR PUESTO, REPLEGAR), CUBRIR BAJAS y escuadras
    /// tipo que se pueden formar.
    /// </summary>
    public sealed class GarrisonPanel
    {
        private readonly List<GarrisonSquadRow> _squads = new List<GarrisonSquadRow>();
        private readonly List<GarrisonFormRow> _forms = new List<GarrisonFormRow>();

        public bool Visible { get; private set; }

        /// <summary>"RESERVA DE REEMPLAZOS: 12 DE 40 HOMBRES · LLEGAN 4 DIARIOS A LAS 0600 · 3 EN EL PUESTO DE SOCORRO · 2 EN CAMINO".</summary>
        public string ReserveText { get; private set; } = string.Empty;

        /// <summary>"BAJAS DESDE EL ENLACE: 3 MUERTOS · 5 HERIDOS (1 GRAVE) · 4 ALTAS · 8 REEMPLAZOS ENVIADOS".</summary>
        public string TotalsText { get; private set; } = string.Empty;

        public bool AutoReplace { get; private set; }

        public string AutoText { get; private set; } = string.Empty;

        /// <summary>El sector seleccionado es el prioritario para los reemplazos.</summary>
        public bool IsPriority { get; private set; }

        public string PriorityText { get; private set; } = string.Empty;

        public string SectorId { get; private set; } = string.Empty;

        /// <summary>"ESCUADRAS 4 DE 4 PLAZAS · 26 DE 26 HOMBRES EN POSICIÓN · 0 PLAZAS SIN CUBRIR".</summary>
        public string SectorText { get; private set; } = string.Empty;

        public int Vacancies { get; private set; }

        public bool CanReplace { get; private set; }

        public string ReplaceBlock { get; private set; } = string.Empty;

        public IReadOnlyList<GarrisonSquadRow> Squads => _squads;

        public IReadOnlyList<GarrisonFormRow> Forms => _forms;

        internal void Refresh(GameManager game, FrontSector s)
        {
            GarrisonState state;
            EconomyState economy;
            if (game == null || s == null || !game.Context.Services.TryGet(out state) || !game.Context.Services.TryGet(out economy))
            {
                Visible = false;
                _squads.Clear();
                _forms.Clear();
                return;
            }

            Visible = true;
            bool running = game.State == GameState.Running;
            int reserve = state.ReserveCount, wounded = state.WoundedCount, inTransit = state.InTransitCount;
            ReserveText = "RESERVA DE REEMPLAZOS: " + reserve + " DE " + state.ReserveCap + " HOMBRES · LLEGAN " + state.DailyReplacements + " DIARIOS A LAS 0600 · "
                + wounded + " EN EL PUESTO DE SOCORRO (ALTA EN " + GarrisonState.Minutes(state.RecoveryMinutes) + ") · " + inTransit + " EN CAMINO";
            TotalsText = "BAJAS DESDE EL ENLACE: " + state.TotalKilled + (state.TotalKilled == 1 ? " MUERTO · " : " MUERTOS · ") + (state.TotalWounded + state.TotalEvacuated)
                + " HERIDOS (" + state.TotalEvacuated + (state.TotalEvacuated == 1 ? " GRAVE EVACUADO" : " GRAVES EVACUADOS") + " A RETAGUARDIA) · " + state.TotalRecovered
                + (state.TotalRecovered == 1 ? " ALTA · " : " ALTAS · ") + state.TotalDispatched + " REEMPLAZOS ENVIADOS · " + state.TotalFormed + " ESCUADRAS FORMADAS · "
                + state.TotalWithdrawn + " REPLEGADAS";
            AutoReplace = state.AutoReplace;
            AutoText = state.AutoReplace
                ? "COBERTURA AUTOMÁTICA: LA RESERVA CUBRE LAS PLAZAS VACANTES CADA " + GarrisonState.AllocateEvery + " MIN"
                : "COBERTURA AUTOMÁTICA SUSPENDIDA: LA RESERVA QUEDA RETENIDA";
            SectorId = s.Sector.Id;
            IsPriority = state.Priority == s;
            PriorityText = state.Priority == null
                ? "PRIORIDAD DE REEMPLAZOS: POR CRITICIDAD Y ORDEN DEL PERÍMETRO"
                : "PRIORIDAD DE REEMPLAZOS: " + state.Priority.Callsign + (IsPriority ? " (ESTE SECTOR)" : string.Empty);
            Vacancies = GarrisonState.Vacancies(s);
            SectorText = "ESCUADRAS " + GarrisonState.SlotsUsed(s) + " DE " + s.Definition.GarrisonSlots + " PLAZAS · " + s.Manned + " DE " + s.Establishment + " HOMBRES EN POSICIÓN · "
                + Vacancies + (Vacancies == 1 ? " PLAZA SIN CUBRIR" : " PLAZAS SIN CUBRIR");
            ReplaceBlock = !running ? "SIMULACIÓN DETENIDA" : Vacancies == 0 ? "SIN PLAZAS VACANTES" : reserve == 0 ? "RESERVA AGOTADA" : string.Empty;
            CanReplace = ReplaceBlock.Length == 0;

            while (_squads.Count < s.Squads.Count) _squads.Add(new GarrisonSquadRow());
            while (_squads.Count > s.Squads.Count) _squads.RemoveAt(_squads.Count - 1);
            for (int i = 0; i < s.Squads.Count; i++) BindSquad(_squads[i], s.Squads[i], running);

            IUnlockQuery unlocks;
            game.Context.Services.TryGet(out unlocks);
            var types = state.Catalog.Squads;
            while (_forms.Count < types.Count) _forms.Add(new GarrisonFormRow());
            while (_forms.Count > types.Count) _forms.RemoveAt(_forms.Count - 1);
            FrontApproach post = GarrisonState.DefaultPost(s);
            bool slot = GarrisonState.HasFreeSlot(s);
            for (int i = 0; i < types.Count; i++)
            {
                SquadDefinition d = types[i];
                GarrisonFormRow row = _forms[i];
                row.Id = d.Id;
                row.Title = d.Name + " (" + d.Short + ")";
                row.SpecText = d.Men + (d.Men == 1 ? " HOMBRE: " : " HOMBRES: ") + Crew(d) + " · " + d.Weapon;
                row.FireText = "EFICACIA " + PerimeterState.Percent(d.Firepower) + " · CONTRA MASAS " + PerimeterState.Percent(d.MassFire)
                    + (d.WeaponTeam ? " · SIN TIRADOR O CARGADOR " + PerimeterState.Percent(d.CrewPenalty) : string.Empty) + (d.Indirect ? " · FUEGO INDIRECTO SOBRE TODOS LOS ACCESOS" : string.Empty);
                row.CostText = "MATERIAL: " + d.FormCost.Describe(economy.Catalog) + " · INSTRUCCIÓN " + GarrisonState.Minutes(d.FormHours * 60) + " · MARCHA "
                    + GarrisonState.Minutes(GarrisonState.TransitMinutes(s));
                row.PostText = d.Indirect ? "PUESTO PREVISTO: ASENTAMIENTO DE MORTEROS DEL SECTOR" : "PUESTO PREVISTO: " + (post != null ? post.Name : "—");
                string block = string.Empty;
                if (!running) block = "SIMULACIÓN DETENIDA";
                else if (d.Unlock.Length > 0 && (unlocks == null || !unlocks.IsUnlocked(d.Unlock))) block = "REQUIERE AUTORIZACIÓN";
                else if (!slot) block = "SIN PLAZA DE ESCUADRA EN EL SECTOR (" + s.Definition.GarrisonSlots + ")";
                else if (reserve < d.Men) block = "RESERVA INSUFICIENTE: " + reserve + " DE " + d.Men + " HOMBRES";
                else if (!economy.Base.CanAfford(d.FormCost)) block = "FALTA EN BASE CENTRAL: " + OrderFortificationCommand.MissingText(economy, d.FormCost);
                row.Block = block;
                row.CanForm = block.Length == 0;
            }
        }

        private static void BindSquad(GarrisonSquadRow row, Squad q, bool running)
        {
            SquadDefinition d = q.Definition;
            row.Id = q.Id;
            row.Callsign = q.Callsign;
            row.Title = q.Callsign + " · " + d.Name;
            row.WeaponText = d.Weapon + " · " + d.Caliber.Name;
            row.Indirect = d.Indirect;
            row.PostId = q.Post != null ? q.Post.Definition.Id : string.Empty;
            row.PostText = q.Post != null ? "PUESTO: " + q.Post.Name : "PUESTO: ASENTAMIENTO DE MORTEROS DEL SECTOR · APOYA TODOS LOS ACCESOS";
            row.Status = q.Status;
            switch (q.Status)
            {
                case SquadStatus.Forming:
                    row.StatusText = "EN FORMACIÓN EN BASE CENTRAL · INSTRUCCIÓN RESTANTE " + GarrisonState.Minutes(q.Remaining);
                    break;
                case SquadStatus.Moving:
                    row.StatusText = "EN MARCHA · EN POSICIÓN EN " + GarrisonState.Minutes(q.Remaining);
                    break;
                case SquadStatus.Withdrawing:
                    row.StatusText = "EN REPLIEGUE A BASE CENTRAL · " + GarrisonState.Minutes(q.Remaining);
                    break;
                default:
                    row.StatusText = q.Emptied ? "SIN EFECTIVOS EN POSICIÓN" : q.Silenced ? "EN POSICIÓN · ARMA SIN TIRADOR NI CARGADOR" : "EN POSICIÓN";
                    break;
            }

            row.Manning = q.Manning;
            row.StrengthText = q.Present + " DE " + d.Men + " HOMBRES" + (q.Inbound > 0 ? " (" + q.Inbound + " EN CAMINO)" : string.Empty) + " · EFICACIA "
                + PerimeterState.Percent(q.Status == SquadStatus.Posted ? q.Effective : d.Firepower) + " · CONTRA MASAS "
                + PerimeterState.Percent(q.Status == SquadStatus.Posted ? q.MassEffective : d.MassFire) + (q.Status == SquadStatus.Posted ? string.Empty : " AL LLEGAR");
            row.SlotNameList.Clear();
            row.SlotStateList.Clear();
            var crew = new StringBuilder();
            for (int k = 0; k < d.Men; k++)
            {
                Soldier m = q.MemberAt(k);
                CrewSlotState st = m == null ? CrewSlotState.Vacant
                    : m.Status == SoldierStatus.Fit ? CrewSlotState.Fit
                    : m.Status == SoldierStatus.InTransit ? CrewSlotState.Inbound
                    : CrewSlotState.Wounded;
                row.SlotNameList.Add(d.Slots[k].Name);
                row.SlotStateList.Add(st);
                if (crew.Length > 0) crew.Append(" · ");
                crew.Append(d.Slots[k].Name).Append(' ').Append(SlotLabel(st));
            }

            row.CrewText = crew.ToString();
            row.CasualtiesText = q.Killed == 0 && q.Wounded == 0
                ? "SIN BAJAS"
                : "BAJAS: " + q.Killed + (q.Killed == 1 ? " MUERTO, " : " MUERTOS, ") + q.Wounded + (q.Wounded == 1 ? " HERIDO" : " HERIDOS");
            row.Alert = q.Absent > 0 || q.Silenced || q.Emptied;
            row.CanRedeploy = running && !d.Indirect && q.Status != SquadStatus.Withdrawing;
            row.CanWithdraw = running && q.Status != SquadStatus.Withdrawing;
        }

        public static string SlotLabel(CrewSlotState state)
        {
            switch (state)
            {
                case CrewSlotState.Inbound: return "EN CAMINO";
                case CrewSlotState.Wounded: return "HERIDO";
                case CrewSlotState.Vacant: return "VACANTE";
                default: return "APTO";
            }
        }

        private static string Crew(SquadDefinition d)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < d.Crew.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                CrewSlotDefinition c = d.Crew[i];
                if (c.Count > 1) sb.Append(c.Count).Append(' ');
                sb.Append(c.Name);
            }

            return sb.ToString();
        }

        /// <summary>Forma de la estructura para reconstruir la vista.</summary>
        internal string Shape()
        {
            var sb = new StringBuilder(SectorId).Append('|').Append(_forms.Count);
            for (int i = 0; i < _squads.Count; i++) sb.Append('|').Append(_squads[i].Id).Append(':').Append(_squads[i].SlotNames.Count);
            return sb.ToString();
        }

        // ---------------------------------------------------------------- Órdenes

        public static FormSquadCommand Form(GameManager game, GarrisonPanel panel, GarrisonFormRow row)
        {
            if (game == null || panel == null || row == null || !row.CanForm || game.State != GameState.Running) return null;
            var cmd = new FormSquadCommand(panel.SectorId, row.Id);
            game.Enqueue(cmd);
            return cmd;
        }

        public static RedeploySquadCommand Redeploy(GameManager game, GarrisonSquadRow row, string approachId)
        {
            if (game == null || row == null || !row.CanRedeploy || string.IsNullOrEmpty(approachId) || approachId == row.PostId || game.State != GameState.Running) return null;
            var cmd = new RedeploySquadCommand(row.Id, approachId);
            game.Enqueue(cmd);
            return cmd;
        }

        public static WithdrawSquadCommand Withdraw(GameManager game, GarrisonSquadRow row)
        {
            if (game == null || row == null || !row.CanWithdraw || game.State != GameState.Running) return null;
            var cmd = new WithdrawSquadCommand(row.Id);
            game.Enqueue(cmd);
            return cmd;
        }

        public static ReplaceCasualtiesCommand Replace(GameManager game, GarrisonPanel panel)
        {
            if (game == null || panel == null || !panel.CanReplace || game.State != GameState.Running) return null;
            var cmd = new ReplaceCasualtiesCommand(panel.SectorId);
            game.Enqueue(cmd);
            return cmd;
        }

        public static SetAutoReplaceCommand ToggleAuto(GameManager game, GarrisonPanel panel)
        {
            if (game == null || panel == null || game.State != GameState.Running) return null;
            var cmd = new SetAutoReplaceCommand(!panel.AutoReplace);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Hace prioritario el sector seleccionado, o retira la prioridad si ya lo era.</summary>
        public static SetReplacementPriorityCommand TogglePriority(GameManager game, GarrisonPanel panel)
        {
            if (game == null || panel == null || game.State != GameState.Running) return null;
            var cmd = new SetReplacementPriorityCommand(panel.IsPriority ? string.Empty : panel.SectorId);
            game.Enqueue(cmd);
            return cmd;
        }
    }
}
