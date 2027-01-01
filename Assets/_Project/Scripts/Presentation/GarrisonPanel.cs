using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Combat.Ammunition;
using Retaguardia.Combat.Fatigue;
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

    /// <summary>Asiento de la relación de bajas en la pestaña FRENTE (0.0.43).</summary>
    public sealed class CasualtyRow
    {
        /// <summary>"D+2 03:14 · SDO. GARCÍA RUIZ, J. · FUSILERO DE FUS-1/HC · HC · RIBERA ESTE · MUERTO".</summary>
        public string Text { get; internal set; } = string.Empty;

        public CasualtyKind Kind { get; internal set; }

        /// <summary>Del sector seleccionado.</summary>
        public bool Local { get; internal set; }
    }

    /// <summary>Escuadra del sector seleccionado.</summary>
    public sealed class GarrisonSquadRow
    {
        /// <summary>0.0.79: escuadra a la que están ligados los textos fijos de la fila.</summary>
        internal Squad Squad;

        private readonly List<string> _slotNames = new List<string>();
        private readonly List<CrewSlotState> _slotStates = new List<CrewSlotState>();
        private readonly List<string> _slotMen = new List<string>();
        private readonly List<string> _slotHints = new List<string>();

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

        /// <summary>"MUNICIÓN: 7.62 840/1.200 · NORMAL · ARMA PERSONAL 9MM 90/90" (0.0.45).</summary>
        public string AmmoText { get; internal set; } = string.Empty;

        public AmmoStatus Ammo { get; internal set; }

        /// <summary>Munición del arma principal a mano respecto de la dotación (0–1).</summary>
        public double AmmoShare { get; internal set; }

        public double Manning { get; internal set; }

        public bool Indirect { get; internal set; }

        /// <summary>Plazas sin cubrir, arma sin servidores o escuadra sin hombres en posición.</summary>
        public bool Alert { get; internal set; }

        public bool CanRedeploy { get; internal set; }

        public bool CanWithdraw { get; internal set; }

        /// <summary>"AL MANDO: SGTO. MARTÍN LÓPEZ, A. · VETERANO" / "MANDO ACCIDENTAL: CBO. 1.º PÉREZ ..." / "SIN MANDO".</summary>
        public string CommandText { get; internal set; } = string.Empty;

        /// <summary>Mando accidental o escuadra sin mando.</summary>
        public bool CommandAlert { get; internal set; }

        /// <summary>"VETERANÍA: 3 VETERANOS · 4 FOGUEADOS · 1 NOVATO · RENDIMIENTO ×1.03".</summary>
        public string VeterancyText { get; internal set; } = string.Empty;

        /// <summary>"FATIGA 58 · CANSADA · FUEGO −10 %, CONSUMO DE MUNICIÓN +12 %, BAJAS EN CONTACTO +10 %" (0.0.50) o vacío sin control de fatiga.</summary>
        public string FatigueText { get; internal set; } = string.Empty;

        /// <summary>Fatiga de la escuadra (0–100).</summary>
        public double Fatigue { get; internal set; }

        public FatigueLevel FatigueLevel { get; internal set; }

        public bool Resting { get; internal set; }

        public IReadOnlyList<string> SlotNames => _slotNames;

        public IReadOnlyList<CrewSlotState> SlotStates => _slotStates;

        /// <summary>Empleo y primer apellido de quien ocupa cada plaza ("SGTO. MARTÍN"), o "VACANTE".</summary>
        public IReadOnlyList<string> SlotMen => _slotMen;

        /// <summary>Ficha de cada plaza: función, filiación, veteranía, experiencia, combates y situación.</summary>
        public IReadOnlyList<string> SlotHints => _slotHints;

        internal List<string> SlotNameList => _slotNames;

        internal List<CrewSlotState> SlotStateList => _slotStates;

        internal List<string> SlotMenList => _slotMen;

        internal List<string> SlotHintList => _slotHints;
    }

    /// <summary>Escuadra tipo que se puede formar para el sector seleccionado.</summary>
    public sealed class GarrisonFormRow
    {
        /// <summary>0.0.79: tipo, sector y puesto a los que están ligados los textos fijos de la fila.</summary>
        internal SquadDefinition Definition;
        internal FrontSector CostSector;
        internal FrontSector PostSector;
        internal FrontApproach Post;

        public string Id { get; internal set; } = string.Empty;

        /// <summary>"PIEZA DE AMETRALLADORA PESADA (AMP)".</summary>
        public string Title { get; internal set; } = string.Empty;

        /// <summary>"2 HOMBRES: TIRADOR, CARGADOR · AMETRALLADORA PESADA 12.7 SOBRE AFUSTE".</summary>
        public string SpecText { get; internal set; } = string.Empty;

        /// <summary>"EFICACIA 60 % · CONTRA MASAS 62 % · SIN CARGADOR 25 %".</summary>
        public string FireText { get; internal set; } = string.Empty;

        /// <summary>"MATERIAL: 40 REPUESTOS, 160 CHATARRA · INSTRUCCIÓN 14 H · MARCHA 64 MIN".</summary>
        public string CostText { get; internal set; } = string.Empty;

        /// <summary>"EMPLEO: MEJOR RENDIMIENTO CONTRA MASAS Y OLEADAS · …" de la tasación de armamento (0.0.91); vacío en fusileros.</summary>
        public string RoleText { get; internal set; } = string.Empty;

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
        /// <summary>Asientos de la relación de bajas que se muestran, del más reciente al más antiguo.</summary>
        public const int RegisterRows = 14;

        private readonly List<GarrisonSquadRow> _squads = new List<GarrisonSquadRow>();
        private readonly List<GarrisonFormRow> _forms = new List<GarrisonFormRow>();
        private readonly List<CasualtyRow> _register = new List<CasualtyRow>();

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

        /// <summary>"EN LA RESERVA: 1 CABO Y 11 SOLDADOS · 11 NOVATOS, 1 FOGUEADO · REEMPLAZOS CON EXPERIENCIA 0 Y 1 CABO POR REMESA".</summary>
        public string ReserveMenText { get; private set; } = string.Empty;

        /// <summary>"RELACIÓN DE BAJAS: 3 MUERTOS · 1 EVACUADO · 5 HERIDOS LEVES (2 DE ALTA) · 4 ASCENSOS EN CAMPAÑA · 1 RELEVO EN EL MANDO".</summary>
        public string RegisterText { get; private set; } = string.Empty;

        /// <summary>Asientos más recientes de la relación de bajas (hasta <see cref="RegisterRows"/>).</summary>
        public IReadOnlyList<CasualtyRow> Register => _register;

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
                _register.Clear();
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
            ReserveMenText = ReserveMen(state);
            BindRegister(state, s);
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
            FatigueState fatigue;
            if (!game.Context.Services.TryGet(out fatigue) || !fatigue.Active) fatigue = null;
            for (int i = 0; i < s.Squads.Count; i++) BindSquad(_squads[i], s.Squads[i], running, fatigue);

            IUnlockQuery unlocks;
            game.Context.Services.TryGet(out unlocks);
            var types = state.Catalog.Squads;
            ArmamentAppraisal appraisal;
            if (!game.Context.Services.TryGet(out appraisal)) appraisal = null;
            while (_forms.Count < types.Count) _forms.Add(new GarrisonFormRow());
            while (_forms.Count > types.Count) _forms.RemoveAt(_forms.Count - 1);
            FrontApproach post = GarrisonState.DefaultPost(s);
            bool slot = GarrisonState.HasFreeSlot(s);
            for (int i = 0; i < types.Count; i++)
            {
                SquadDefinition d = types[i];
                GarrisonFormRow row = _forms[i];
                if (!ReferenceEquals(row.Definition, d))
                {
                    // 0.0.79: los textos que solo dependen del tipo de escuadra se componen una vez por fila.
                    row.Definition = d;
                    row.Id = d.Id;
                    row.Title = d.Name + " (" + d.Short + ")";
                    row.SpecText = d.Men + (d.Men == 1 ? " HOMBRE: " : " HOMBRES: ") + Crew(d) + " · " + d.Weapon;
                    row.FireText = "EFICACIA " + PerimeterState.Percent(d.Firepower) + " · CONTRA MASAS " + PerimeterState.Percent(d.MassFire)
                        + (d.WeaponTeam ? " · SIN TIRADOR O CARGADOR " + PerimeterState.Percent(d.CrewPenalty) : string.Empty) + (d.Indirect ? " · FUEGO INDIRECTO SOBRE TODOS LOS ACCESOS" : string.Empty)
                        + " · DOTACIÓN " + AmmunitionState.Num(d.AmmoLoad) + " DE " + d.Caliber.ShortName + ", " + (d.Burst == 1 ? (d.Indirect ? "GRANADA A GRANADA" : "DISPARO A DISPARO") : (d.Indirect ? "SALVAS DE " : "RÁFAGAS DE ") + d.Burst)
                        + (d.Sidearm != null ? " · SIN ELLA, ARMAS CORTAS " + PerimeterState.Percent(d.DryFire) : string.Empty);
                    ArmamentRow appraised = appraisal != null ? appraisal.Of(d) : null;
                    row.RoleText = appraised != null ? appraised.RoleText : string.Empty;
                    row.CostSector = null;
                    row.PostSector = null;
                }

                if (!ReferenceEquals(row.CostSector, s))
                {
                    row.CostSector = s;
                    row.CostText = "MATERIAL: " + d.FormCost.Describe(economy.Catalog) + " · INSTRUCCIÓN " + GarrisonState.Minutes(d.FormHours * 60) + " · MARCHA "
                        + GarrisonState.Minutes(GarrisonState.TransitMinutes(s));
                }

                if (!ReferenceEquals(row.PostSector, s) || !ReferenceEquals(row.Post, post))
                {
                    row.PostSector = s;
                    row.Post = post;
                    row.PostText = d.Indirect ? "PUESTO PREVISTO: ASENTAMIENTO DE MORTEROS DEL SECTOR" : "PUESTO PREVISTO: " + (post != null ? post.Name : "—");
                }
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

        private static void BindSquad(GarrisonSquadRow row, Squad q, bool running, FatigueState fatigue)
        {
            SquadDefinition d = q.Definition;
            if (!ReferenceEquals(row.Squad, q))
            {
                // 0.0.79: indicativo, tipo y arma de la escuadra se componen una vez por fila.
                row.Squad = q;
                row.Id = q.Id;
                row.Callsign = q.Callsign;
                row.Title = q.Callsign + " · " + d.Name;
                row.WeaponText = d.Weapon + " · " + d.Caliber.Name;
            }

            row.Indirect = d.Indirect;
            row.PostId = q.Post != null ? q.Post.Definition.Id : string.Empty;
            row.PostText = q.Post != null ? "PUESTO: " + q.Post.Name : "PUESTO: ASENTAMIENTO DE MORTEROS DEL SECTOR · APOYA TODOS LOS ACCESOS";
            row.Status = q.Status;
            switch (q.Status)
            {
                case SquadStatus.Forming:
                    row.StatusText = q.InOperation
                        ? "FUERZA DE RECAPTURA EN ALISTAMIENTO EN BASE CENTRAL · " + GarrisonState.Minutes(q.Remaining)
                        : "EN FORMACIÓN EN BASE CENTRAL · INSTRUCCIÓN RESTANTE " + GarrisonState.Minutes(q.Remaining);
                    break;
                case SquadStatus.Moving:
                    row.StatusText = q.InOperation
                        ? "FUERZA DE RECAPTURA EN MARCHA · BASE DE PARTIDA EN " + GarrisonState.Minutes(q.Remaining)
                        : "EN MARCHA · EN POSICIÓN EN " + GarrisonState.Minutes(q.Remaining);
                    break;
                case SquadStatus.Withdrawing:
                    row.StatusText = "EN REPLIEGUE A BASE CENTRAL · " + GarrisonState.Minutes(q.Remaining);
                    break;
                case SquadStatus.Assaulting:
                    row.StatusText = "EN ASALTO DE RECAPTURA · RESOLUCIÓN EN " + GarrisonState.Minutes(q.Remaining);
                    break;
                case SquadStatus.Resting:
                    row.StatusText = "EN DESCANSO EN LA RETAGUARDIA DEL SECTOR" + (fatigue != null && q.RestSince >= 0 ? " · DESDE HACE " + FatigueState.Hours((fatigue.Now - q.RestSince) / 60.0) : string.Empty)
                        + " · SIN FUEGO EN EL PUESTO";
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
            row.SlotMenList.Clear();
            row.SlotHintList.Clear();
            Soldier commander = q.Commander;
            row.CommandText = commander == null
                ? "SIN MANDO: NADIE CON EMPLEO DE CABO O SUPERIOR EN LA ESCUADRA"
                : (q.ActingCommand ? "MANDO ACCIDENTAL: " : "AL MANDO: ") + commander.Name + " · " + Soldier.VeterancyText(commander.Veterancy) + (q.UnderRanked ? " · EN PLAZA DE " + LeaderRank(d) : string.Empty);
            row.CommandAlert = commander == null || q.ActingCommand;
            row.VeterancyText = q.Present == 0
                ? "VETERANÍA: SIN HOMBRES PRESENTES"
                : "VETERANÍA: " + Count(q.Veterans, " VETERANO", " VETERANOS") + " · " + Count(q.Seasoned, " FOGUEADO", " FOGUEADOS") + " · " + Count(q.Novices, " NOVATO", " NOVATOS")
                    + " · RENDIMIENTO ×" + q.VeteranFactor.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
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
                row.SlotMenList.Add(m == null ? "VACANTE" : (m.Rank != null ? m.Rank.Short + " " : string.Empty) + m.Surname);
                row.SlotHintList.Add(SlotHint(d.Slots[k], m, st));
                if (crew.Length > 0) crew.Append(" · ");
                crew.Append(d.Slots[k].Name).Append(' ').Append(m != null ? m.Name + " " : string.Empty).Append(SlotLabel(st));
            }

            row.CrewText = crew.ToString();
            row.CasualtiesText = q.Killed == 0 && q.Wounded == 0
                ? "SIN BAJAS"
                : "BAJAS: " + q.Killed + (q.Killed == 1 ? " MUERTO, " : " MUERTOS, ") + q.Wounded + (q.Wounded == 1 ? " HERIDO" : " HERIDOS");
            row.Ammo = q.Ammo;
            row.AmmoShare = d.AmmoLoad > 0 ? Math.Min(1, q.Rounds / (double)d.AmmoLoad) : 0;
            row.AmmoText = AmmoText(q);
            row.Alert = q.Absent > 0 || q.Silenced || q.Emptied || (q.Status == SquadStatus.Posted && q.Ammo == AmmoStatus.Dry);
            row.Resting = q.Status == SquadStatus.Resting;
            row.Fatigue = q.Fatigue;
            row.FatigueLevel = q.FatigueLevel;
            row.FatigueText = fatigue != null
                ? "FATIGA " + FatigueState.Points(q.Fatigue) + " · " + fatigue.LevelName(q) + " · " + FatigueSystem.Effects(fatigue.Def(q.FatigueLevel))
                : string.Empty;
            if (fatigue != null && q.FatigueLevel >= FatigueLevel.Exhausted && q.Status == SquadStatus.Posted) row.Alert = true;
            row.CanRedeploy = running && !d.Indirect && q.Status != SquadStatus.Withdrawing && !q.InOperation;
            row.CanWithdraw = running && q.Status != SquadStatus.Withdrawing && !q.InOperation;
        }

        private static string LeaderRank(SquadDefinition d)
        {
            for (int k = 0; k < d.Slots.Count; k++) if (d.Slots[k].Role == CrewRole.Leader && d.Slots[k].Rank != null) return d.Slots[k].Rank.Name;
            return string.Empty;
        }

        private static string Count(int n, string one, string many) => n + (n == 1 ? one : many);

        /// <summary>"MUNICIÓN: 7.62 840/1.200 · NORMAL · ARMA PERSONAL 9MM 90/90 · 1,4 DÍAS DE FUEGO DE POSICIÓN".</summary>
        public static string AmmoText(Squad q)
        {
            SquadDefinition d = q.Definition;
            var sb = new StringBuilder("MUNICIÓN: ").Append(AmmunitionState.LoadText(q)).Append(" · ");
            switch (q.Ammo)
            {
                case AmmoStatus.Scarce: sb.Append("ESCASA, FUEGO RACIONADO ").Append(PerimeterState.Percent(Squad.Rationed)); break;
                case AmmoStatus.Dry: sb.Append(AmmunitionState.DryText(q)); break;
                default: sb.Append("NORMAL"); break;
            }

            if (d.Sidearm != null) sb.Append(" · ARMA PERSONAL ").Append(d.Sidearm.ShortName).Append(' ').Append(AmmunitionState.Num(q.SideRounds)).Append('/').Append(AmmunitionState.Num(d.SideLoad));
            return sb.ToString();
        }

        /// <summary>Ficha de una plaza: "TIRADOR · CBO. PÉREZ LÓPEZ, M. (MIGUEL PÉREZ LÓPEZ, N.º 0042) · VETERANO, EXPERIENCIA 18.5, 6 COMBATES · PLAZA DE CABO · APTO".</summary>
        public static string SlotHint(CrewSlotDefinition slot, Soldier m, CrewSlotState st)
        {
            if (m == null) return slot.Name + " · VACANTE: LA CUBRE LA RESERVA" + (slot.Rank != null ? " · PLAZA DE " + slot.Rank.Name : string.Empty);
            return slot.Name + " · " + m.Name + " (" + m.FullName + ", N.º " + m.Serial.ToString("0000", System.Globalization.CultureInfo.InvariantCulture) + ") · "
                + Soldier.VeterancyText(m.Veterancy) + ", EXPERIENCIA " + m.Experience.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + ", " + m.Engagements
                + (m.Engagements == 1 ? " COMBATE" : " COMBATES") + (slot.Rank != null ? " · PLAZA DE " + slot.Rank.Name : string.Empty) + " · " + SlotLabel(st);
        }

        private static string ReserveMen(GarrisonState state)
        {
            int ncos = 0, men = 0, novices = 0, seasoned = 0, veterans = 0;
            for (int i = 0; i < state.Soldiers.Count; i++)
            {
                Soldier m = state.Soldiers[i];
                if (m.Status != SoldierStatus.Reserve) continue;
                men++;
                if (m.Rank != null && m.Rank.Command) ncos++;
                Veterancy v = m.Veterancy;
                if (v == Veterancy.Veteran) veterans++;
                else if (v == Veterancy.Seasoned) seasoned++;
                else novices++;
            }

            int ncoBatch = state.DailyNcos;
            string head = men == 0
                ? "EN LA RESERVA: NADIE"
                : "EN LA RESERVA: " + Count(ncos, " CABO O SUBOFICIAL", " CABOS O SUBOFICIALES") + " Y " + Count(men - ncos, " SOLDADO", " SOLDADOS") + " · "
                    + Count(novices, " NOVATO", " NOVATOS") + ", " + Count(seasoned, " FOGUEADO", " FOGUEADOS") + ", " + Count(veterans, " VETERANO", " VETERANOS");
            return head + " · REEMPLAZOS CON EXPERIENCIA " + state.ReplacementExperience.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " Y "
                + Count(ncoBatch, " CABO", " CABOS") + " POR REMESA";
        }

        private void BindRegister(GarrisonState state, FrontSector s)
        {
            int killed = 0, evacuated = 0, wounded = 0, returned = 0;
            IReadOnlyList<CasualtyRecord> list = state.Register;
            for (int i = 0; i < list.Count; i++)
            {
                CasualtyRecord r = list[i];
                if (r.Kind == CasualtyKind.Killed) killed++;
                else if (r.Kind == CasualtyKind.Evacuated) evacuated++;
                else
                {
                    wounded++;
                    if (r.Returned) returned++;
                }
            }

            RegisterText = "RELACIÓN DE BAJAS: " + Count(killed, " MUERTO", " MUERTOS") + " · " + Count(evacuated, " EVACUADO", " EVACUADOS") + " · "
                + Count(wounded, " HERIDO LEVE", " HERIDOS LEVES") + " (" + returned + " DE ALTA) · " + Count(state.TotalPromoted, " ASCENSO EN CAMPAÑA", " ASCENSOS EN CAMPAÑA")
                + " · " + Count(state.TotalSuccessions, " RELEVO EN EL MANDO", " RELEVOS EN EL MANDO");
            int rows = Math.Min(RegisterRows, list.Count);
            while (_register.Count < rows) _register.Add(new CasualtyRow());
            while (_register.Count > rows) _register.RemoveAt(_register.Count - 1);
            for (int i = 0; i < rows; i++)
            {
                CasualtyRecord r = list[list.Count - 1 - i];
                CasualtyRow row = _register[i];
                row.Kind = r.Kind;
                row.Local = r.Sector == s.Callsign;
                row.Text = r.When + " · " + r.Name + " · " + r.Role + " DE " + r.Squad + " · " + r.Place + " · "
                    + (r.Kind == CasualtyKind.Wounded ? (r.Returned ? "HERIDO, DE ALTA" : "HERIDO, EN EL PUESTO DE SOCORRO") : GarrisonState.KindText(r.Kind));
            }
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
            var sb = new StringBuilder(SectorId).Append('|').Append(_forms.Count).Append('|').Append(_register.Count);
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
