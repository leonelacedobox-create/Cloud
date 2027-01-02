using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Combat.Ammunition;
using Retaguardia.Combat.Fatigue;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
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
        private readonly TextComposer _text = new TextComposer(256);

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

            // 0.0.93: los textos se componen en un búfer y conservan su cadena mientras dicen lo mismo.
            TextComposer t = _text;
            GarrisonState.AddMinutes(t.Begin().Add("RESERVA DE REEMPLAZOS: ").Add(reserve).Add(" DE ").Add(state.ReserveCap).Add(" HOMBRES · LLEGAN ").Add(state.DailyReplacements)
                .Add(" DIARIOS A LAS 0600 · ").Add(wounded).Add(" EN EL PUESTO DE SOCORRO (ALTA EN "), state.RecoveryMinutes).Add(") · ").Add(inTransit).Add(" EN CAMINO");
            ReserveText = t.Text(ReserveText);
            t.Begin().Add("BAJAS DESDE EL ENLACE: ").Add(state.TotalKilled).Add(state.TotalKilled == 1 ? " MUERTO · " : " MUERTOS · ").Add(state.TotalWounded + state.TotalEvacuated)
                .Add(" HERIDOS (").Add(state.TotalEvacuated).Add(state.TotalEvacuated == 1 ? " GRAVE EVACUADO" : " GRAVES EVACUADOS").Add(" A RETAGUARDIA) · ").Add(state.TotalRecovered)
                .Add(state.TotalRecovered == 1 ? " ALTA · " : " ALTAS · ").Add(state.TotalDispatched).Add(" REEMPLAZOS ENVIADOS · ").Add(state.TotalFormed).Add(" ESCUADRAS FORMADAS · ")
                .Add(state.TotalWithdrawn).Add(" REPLEGADAS");
            TotalsText = t.Text(TotalsText);
            ReserveMenText = AddReserveMen(t.Begin(), state).Text(ReserveMenText);
            BindRegister(t, state, s);
            AutoReplace = state.AutoReplace;
            AutoText = state.AutoReplace
                ? t.Begin().Add("COBERTURA AUTOMÁTICA: LA RESERVA CUBRE LAS PLAZAS VACANTES CADA ").Add(GarrisonState.AllocateEvery).Add(" MIN").Text(AutoText)
                : "COBERTURA AUTOMÁTICA SUSPENDIDA: LA RESERVA QUEDA RETENIDA";
            SectorId = s.Sector.Id;
            IsPriority = state.Priority == s;
            PriorityText = state.Priority == null
                ? "PRIORIDAD DE REEMPLAZOS: POR CRITICIDAD Y ORDEN DEL PERÍMETRO"
                : t.Begin().Add("PRIORIDAD DE REEMPLAZOS: ").Add(state.Priority.Callsign).Add(IsPriority ? " (ESTE SECTOR)" : string.Empty).Text(PriorityText);
            Vacancies = GarrisonState.Vacancies(s);
            t.Begin().Add("ESCUADRAS ").Add(GarrisonState.SlotsUsed(s)).Add(" DE ").Add(s.Definition.GarrisonSlots).Add(" PLAZAS · ").Add(s.Manned).Add(" DE ").Add(s.Establishment)
                .Add(" HOMBRES EN POSICIÓN · ").Add(Vacancies).Add(Vacancies == 1 ? " PLAZA SIN CUBRIR" : " PLAZAS SIN CUBRIR");
            SectorText = t.Text(SectorText);
            ReplaceBlock = !running ? "SIMULACIÓN DETENIDA" : Vacancies == 0 ? "SIN PLAZAS VACANTES" : reserve == 0 ? "RESERVA AGOTADA" : string.Empty;
            CanReplace = ReplaceBlock.Length == 0;

            while (_squads.Count < s.Squads.Count) _squads.Add(new GarrisonSquadRow());
            while (_squads.Count > s.Squads.Count) _squads.RemoveAt(_squads.Count - 1);
            FatigueState fatigue;
            if (!game.Context.Services.TryGet(out fatigue) || !fatigue.Active) fatigue = null;
            for (int i = 0; i < s.Squads.Count; i++) BindSquad(t, _squads[i], s.Squads[i], running, fatigue);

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
                else if (!slot) block = t.Begin().Add("SIN PLAZA DE ESCUADRA EN EL SECTOR (").Add(s.Definition.GarrisonSlots).Add(')').Text(row.Block);
                else if (reserve < d.Men) block = t.Begin().Add("RESERVA INSUFICIENTE: ").Add(reserve).Add(" DE ").Add(d.Men).Add(" HOMBRES").Text(row.Block);
                else if (!economy.Base.CanAfford(d.FormCost)) block = OrderFortificationCommand.AddMissingText(t.Begin().Add("FALTA EN BASE CENTRAL: "), economy, d.FormCost).Text(row.Block);
                row.Block = block;
                row.CanForm = block.Length == 0;
            }
        }

        private static void BindSquad(TextComposer t, GarrisonSquadRow row, Squad q, bool running, FatigueState fatigue)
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
            row.PostText = q.Post != null ? t.Begin().Add("PUESTO: ").Add(q.Post.Name).Text(row.PostText) : "PUESTO: ASENTAMIENTO DE MORTEROS DEL SECTOR · APOYA TODOS LOS ACCESOS";
            row.Status = q.Status;
            switch (q.Status)
            {
                case SquadStatus.Forming:
                    row.StatusText = GarrisonState.AddMinutes(t.Begin().Add(q.InOperation
                        ? "FUERZA DE RECAPTURA EN ALISTAMIENTO EN BASE CENTRAL · "
                        : "EN FORMACIÓN EN BASE CENTRAL · INSTRUCCIÓN RESTANTE "), q.Remaining).Text(row.StatusText);
                    break;
                case SquadStatus.Moving:
                    row.StatusText = GarrisonState.AddMinutes(t.Begin().Add(q.InOperation
                        ? "FUERZA DE RECAPTURA EN MARCHA · BASE DE PARTIDA EN "
                        : "EN MARCHA · EN POSICIÓN EN "), q.Remaining).Text(row.StatusText);
                    break;
                case SquadStatus.Withdrawing:
                    row.StatusText = GarrisonState.AddMinutes(t.Begin().Add("EN REPLIEGUE A BASE CENTRAL · "), q.Remaining).Text(row.StatusText);
                    break;
                case SquadStatus.Assaulting:
                    row.StatusText = GarrisonState.AddMinutes(t.Begin().Add("EN ASALTO DE RECAPTURA · RESOLUCIÓN EN "), q.Remaining).Text(row.StatusText);
                    break;
                case SquadStatus.Resting:
                    t.Begin().Add("EN DESCANSO EN LA RETAGUARDIA DEL SECTOR");
                    if (fatigue != null && q.RestSince >= 0) FatigueState.AddHours(t.Add(" · DESDE HACE "), (fatigue.Now - q.RestSince) / 60.0);
                    row.StatusText = t.Add(" · SIN FUEGO EN EL PUESTO").Text(row.StatusText);
                    break;
                default:
                    row.StatusText = q.Emptied ? "SIN EFECTIVOS EN POSICIÓN" : q.Silenced ? "EN POSICIÓN · ARMA SIN TIRADOR NI CARGADOR" : "EN POSICIÓN";
                    break;
            }

            row.Manning = q.Manning;
            bool posted = q.Status == SquadStatus.Posted;
            t.Begin().Add(q.Present).Add(" DE ").Add(d.Men).Add(" HOMBRES");
            if (q.Inbound > 0) t.Add(" (").Add(q.Inbound).Add(" EN CAMINO)");
            PerimeterState.AddPercent(t.Add(" · EFICACIA "), posted ? q.Effective : d.Firepower).Add(" · CONTRA MASAS ");
            PerimeterState.AddPercent(t, posted ? q.MassEffective : d.MassFire).Add(posted ? string.Empty : " AL LLEGAR");
            row.StrengthText = t.Text(row.StrengthText);
            Soldier commander = q.Commander;
            if (commander == null)
            {
                row.CommandText = "SIN MANDO: NADIE CON EMPLEO DE CABO O SUPERIOR EN LA ESCUADRA";
            }
            else
            {
                t.Begin().Add(q.ActingCommand ? "MANDO ACCIDENTAL: " : "AL MANDO: ").Add(commander.Name).Add(" · ").Add(Soldier.VeterancyText(commander.Veterancy));
                if (q.UnderRanked) t.Add(" · EN PLAZA DE ").Add(LeaderRank(d));
                row.CommandText = t.Text(row.CommandText);
            }

            row.CommandAlert = commander == null || q.ActingCommand;
            row.VeterancyText = q.Present == 0
                ? "VETERANÍA: SIN HOMBRES PRESENTES"
                : AddCount(AddCount(AddCount(t.Begin().Add("VETERANÍA: "), q.Veterans, " VETERANO", " VETERANOS").Add(" · "), q.Seasoned, " FOGUEADO", " FOGUEADOS").Add(" · "),
                    q.Novices, " NOVATO", " NOVATOS").Add(" · RENDIMIENTO ×").Add(q.VeteranFactor, "0.00").Text(row.VeterancyText);

            // Las plazas, en sus listas: cada texto conserva su cadena mientras dice lo mismo.
            for (int k = 0; k < d.Men; k++)
            {
                Soldier m = q.MemberAt(k);
                CrewSlotState st = SlotState(m);
                Set(row.SlotNameList, k, d.Slots[k].Name);
                Set(row.SlotStateList, k, st);
                string men = m == null ? "VACANTE" : t.Begin().Add(m.Rank != null ? m.Rank.Short : null).Add(m.Rank != null ? " " : null).Add(m.Surname).Text(At(row.SlotMenList, k));
                Set(row.SlotMenList, k, men);
                Set(row.SlotHintList, k, AddSlotHint(t.Begin(), d.Slots[k], m, st).Text(At(row.SlotHintList, k)));
            }

            Trim(row.SlotNameList, d.Men);
            Trim(row.SlotStateList, d.Men);
            Trim(row.SlotMenList, d.Men);
            Trim(row.SlotHintList, d.Men);
            t.Begin();
            for (int k = 0; k < d.Men; k++)
            {
                Soldier m = q.MemberAt(k);
                if (k > 0) t.Add(" · ");
                t.Add(d.Slots[k].Name).Add(' ');
                if (m != null) t.Add(m.Name).Add(' ');
                t.Add(SlotLabel(SlotState(m)));
            }

            row.CrewText = t.Text(row.CrewText);
            row.CasualtiesText = q.Killed == 0 && q.Wounded == 0
                ? "SIN BAJAS"
                : t.Begin().Add("BAJAS: ").Add(q.Killed).Add(q.Killed == 1 ? " MUERTO, " : " MUERTOS, ").Add(q.Wounded).Add(q.Wounded == 1 ? " HERIDO" : " HERIDOS").Text(row.CasualtiesText);
            row.Ammo = q.Ammo;
            row.AmmoShare = d.AmmoLoad > 0 ? Math.Min(1, q.Rounds / (double)d.AmmoLoad) : 0;
            row.AmmoText = AddAmmoText(t.Begin(), q).Text(row.AmmoText);
            row.Alert = q.Absent > 0 || q.Silenced || q.Emptied || (q.Status == SquadStatus.Posted && q.Ammo == AmmoStatus.Dry);
            row.Resting = q.Status == SquadStatus.Resting;
            row.Fatigue = q.Fatigue;
            row.FatigueLevel = q.FatigueLevel;
            row.FatigueText = fatigue != null
                ? FatigueSystem.AddEffects(FatigueState.AddPoints(t.Begin().Add("FATIGA "), q.Fatigue).Add(" · ").Add(fatigue.LevelName(q)).Add(" · "), fatigue.Def(q.FatigueLevel)).Text(row.FatigueText)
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

        private static TextComposer AddCount(TextComposer into, int n, string one, string many) => into.Add(n).Add(n == 1 ? one : many);

        private static CrewSlotState SlotState(Soldier m) => m == null ? CrewSlotState.Vacant
            : m.Status == SoldierStatus.Fit ? CrewSlotState.Fit
            : m.Status == SoldierStatus.InTransit ? CrewSlotState.Inbound
            : CrewSlotState.Wounded;

        private static T At<T>(List<T> list, int k) where T : class => k < list.Count ? list[k] : null;

        private static void Set<T>(List<T> list, int k, T value)
        {
            if (k < list.Count) list[k] = value;
            else list.Add(value);
        }

        private static void Trim<T>(List<T> list, int count)
        {
            if (list.Count > count) list.RemoveRange(count, list.Count - count);
        }

        /// <summary>El mismo texto que <see cref="AmmoText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.93).</summary>
        public static TextComposer AddAmmoText(TextComposer into, Squad q)
        {
            SquadDefinition d = q.Definition;
            AmmunitionState.AddLoadText(into.Add("MUNICIÓN: "), q).Add(" · ");
            switch (q.Ammo)
            {
                case AmmoStatus.Scarce: PerimeterState.AddPercent(into.Add("ESCASA, FUEGO RACIONADO "), Squad.Rationed); break;
                case AmmoStatus.Dry: AmmunitionState.AddDryText(into, q); break;
                default: into.Add("NORMAL"); break;
            }

            if (d.Sidearm != null)
            {
                AmmunitionState.AddNum(into.Add(" · ARMA PERSONAL ").Add(d.Sidearm.ShortName).Add(' '), q.SideRounds).Add('/');
                AmmunitionState.AddNum(into, d.SideLoad);
            }

            return into;
        }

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

        /// <summary>El mismo texto que <see cref="SlotHint"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.93).</summary>
        public static TextComposer AddSlotHint(TextComposer into, CrewSlotDefinition slot, Soldier m, CrewSlotState st)
        {
            if (m == null)
            {
                into.Add(slot.Name).Add(" · VACANTE: LA CUBRE LA RESERVA");
                return slot.Rank != null ? into.Add(" · PLAZA DE ").Add(slot.Rank.Name) : into;
            }

            into.Add(slot.Name).Add(" · ").Add(m.Name).Add(" (").Add(m.Given).Add(' ').Add(m.Surname).Add(' ').Add(m.Surname2).Add(", N.º ").Add(m.Serial, "0000").Add(") · ")
                .Add(Soldier.VeterancyText(m.Veterancy)).Add(", EXPERIENCIA ").Add(m.Experience, "0.#").Add(", ").Add(m.Engagements).Add(m.Engagements == 1 ? " COMBATE" : " COMBATES");
            if (slot.Rank != null) into.Add(" · PLAZA DE ").Add(slot.Rank.Name);
            return into.Add(" · ").Add(SlotLabel(st));
        }

        /// <summary>El mismo texto que <c>ReserveMen</c>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.93).</summary>
        private static TextComposer AddReserveMen(TextComposer into, GarrisonState state)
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

            if (men == 0)
            {
                into.Add("EN LA RESERVA: NADIE");
            }
            else
            {
                AddCount(AddCount(into.Add("EN LA RESERVA: "), ncos, " CABO O SUBOFICIAL", " CABOS O SUBOFICIALES").Add(" Y "), men - ncos, " SOLDADO", " SOLDADOS").Add(" · ");
                AddCount(AddCount(AddCount(into, novices, " NOVATO", " NOVATOS").Add(", "), seasoned, " FOGUEADO", " FOGUEADOS").Add(", "), veterans, " VETERANO", " VETERANOS");
            }

            return AddCount(into.Add(" · REEMPLAZOS CON EXPERIENCIA ").Add(state.ReplacementExperience, "0.#").Add(" Y "), state.DailyNcos, " CABO", " CABOS").Add(" POR REMESA");
        }

        private void BindRegister(TextComposer t, GarrisonState state, FrontSector s)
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

            AddCount(AddCount(t.Begin().Add("RELACIÓN DE BAJAS: "), killed, " MUERTO", " MUERTOS").Add(" · "), evacuated, " EVACUADO", " EVACUADOS").Add(" · ");
            AddCount(AddCount(t, wounded, " HERIDO LEVE", " HERIDOS LEVES").Add(" (").Add(returned).Add(" DE ALTA) · "), state.TotalPromoted, " ASCENSO EN CAMPAÑA", " ASCENSOS EN CAMPAÑA").Add(" · ");
            RegisterText = AddCount(t, state.TotalSuccessions, " RELEVO EN EL MANDO", " RELEVOS EN EL MANDO").Text(RegisterText);
            int rows = Math.Min(RegisterRows, list.Count);
            while (_register.Count < rows) _register.Add(new CasualtyRow());
            while (_register.Count > rows) _register.RemoveAt(_register.Count - 1);
            for (int i = 0; i < rows; i++)
            {
                CasualtyRecord r = list[list.Count - 1 - i];
                CasualtyRow row = _register[i];
                row.Kind = r.Kind;
                row.Local = r.Sector == s.Callsign;
                r.When.AddTo(t.Begin()).Add(" · ").Add(r.Name).Add(" · ").Add(r.Role).Add(" DE ").Add(r.Squad).Add(" · ").Add(r.Place).Add(" · ")
                    .Add(r.Kind == CasualtyKind.Wounded ? (r.Returned ? "HERIDO, DE ALTA" : "HERIDO, EN EL PUESTO DE SOCORRO") : GarrisonState.KindText(r.Kind));
                row.Text = t.Text(row.Text);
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

        /// <summary>El mismo texto que <see cref="Shape"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.93).</summary>
        internal TextComposer AddShape(TextComposer into)
        {
            into.Add(SectorId).Add('|').Add(_forms.Count).Add('|').Add(_register.Count);
            for (int i = 0; i < _squads.Count; i++) into.Add('|').Add(_squads[i].Id).Add(':').Add(_squads[i].SlotNames.Count);
            return into;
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
