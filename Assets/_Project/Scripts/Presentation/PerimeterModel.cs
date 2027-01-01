using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Ammunition;
using Retaguardia.Combat.Endurance;
using Retaguardia.Combat.Evacuation;
using Retaguardia.Combat.Fatigue;
using Retaguardia.Combat.Strategic;
using Retaguardia.Combat.FireSupport;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Morale;
using Retaguardia.Combat.Operations;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Recon;
using Retaguardia.Combat.Recovery;
using Retaguardia.Combat.Threat;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Economy;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Outposts;

namespace Retaguardia.Presentation
{
    /// <summary>Tarjeta de sector de la pestaña FRENTE.</summary>
    public sealed class PerimeterSectorRow
    {
        public string Id { get; internal set; } = string.Empty;

        public string Callsign { get; internal set; } = string.Empty;

        /// <summary>"PN · PUENTE NORTE".</summary>
        public string Title { get; internal set; } = string.Empty;

        /// <summary>"PASO FLUVIAL · FRENTE 420 M · 3 ACCESOS · 6 DE 7 POSICIONES · 1 SECCIÓN DE ZAPADORES".</summary>
        public string SpecText { get; internal set; } = string.Empty;

        public double Solidity { get; internal set; }

        public double Integrity { get; internal set; }

        /// <summary>"SOLIDEZ 37 % · INTEGRIDAD 85 %".</summary>
        public string SolidityText { get; internal set; } = string.Empty;

        /// <summary>"SECTOR DÉBIL: EXPONE LOS FLANCOS DE AD Y DF" / "FLANCO IZQUIERDO EXPUESTO (AD)".</summary>
        public string FlankText { get; internal set; } = string.Empty;

        public bool Weak { get; internal set; }

        public bool FlankExposed { get; internal set; }

        public SectorPosture Posture { get; internal set; }

        public string PostureText { get; internal set; } = string.Empty;

        /// <summary>"CONSUMO DEL SECTOR ×1.25, DESGASTE ×0.75, VIGILANCIA +8 PUNTOS, OBRAS AL 85 %".</summary>
        public string PostureEffects { get; internal set; } = string.Empty;

        public bool AutoRepair { get; internal set; }

        public string AutoText { get; internal set; } = string.Empty;

        /// <summary>"AUTONOMÍA 3.2 DÍAS · CRÍTICO: MUNICIÓN 7.62 MM" / "SIN SERVICIO DE ABASTECIMIENTO".</summary>
        public string SupplyText { get; internal set; } = string.Empty;

        public bool SupplyCritical { get; internal set; }

        /// <summary>"CONTACTOS 12 (8 A CORTA DISTANCIA) · 160 INFECTADOS ABATIDOS · ÚLTIMO HACE 40 MIN".</summary>
        public string ContactsText { get; internal set; } = string.Empty;

        /// <summary>"OBRAS 2: 1 EN CURSO, 1 EN COLA" / "SIN OBRAS".</summary>
        public string JobsText { get; internal set; } = string.Empty;

        /// <summary>"AMENAZA 1.4 · CONTACTO PREVISTO CADA 5.2 H DE DÍA, 2.9 H DE NOCHE".</summary>
        public string ThreatText { get; internal set; } = string.Empty;

        public int Disabled { get; internal set; }

        /// <summary>"GUARNICIÓN 4/4 ESCUADRAS · 26 DE 26 HOMBRES EN POSICIÓN · 1 PLAZA SIN CUBRIR" (0.0.42).</summary>
        public string GarrisonText { get; internal set; } = string.Empty;

        /// <summary>Plazas sin cubrir o algún acceso sin guarnecer.</summary>
        public bool Undermanned { get; internal set; }

        /// <summary>Marca de inteligencia: pico de actividad, horda o plan de alerta sobre el sector (0.0.44).</summary>
        public string IntelText { get; internal set; } = string.Empty;

        /// <summary>"MUNICIÓN: 1 SIN MUNICIÓN · 2 ESCASAS" (vacío con las dotaciones en orden; 0.0.45).</summary>
        public string AmmoText { get; internal set; } = string.Empty;

        /// <summary>Alguna escuadra del sector sin munición.</summary>
        public bool AmmoAlert { get; internal set; }

        /// <summary>Estado del sector (0.0.46).</summary>
        public SectorStatus Status { get; internal set; }

        /// <summary>"ÁMBAR" (vacío sin seguimiento de integridad).</summary>
        public string StatusLabel { get; internal set; } = string.Empty;

        /// <summary>"INTEGRIDAD 62 % · CONTROL 100 %" / "CAÍDO EL DÍA 9 A LAS 03:12".</summary>
        public string StatusLine { get; internal set; } = string.Empty;

        /// <summary>Sector caído.</summary>
        public bool Fallen { get; internal set; }

        public bool UnderPeak { get; internal set; }

        public bool UnderHorde { get; internal set; }

        /// <summary>Marca del tiempo restante de combate (0.0.48): "TRC 40 H · AJUSTADO" o vacío sin seguimiento.</summary>
        public string EnduranceText { get; internal set; } = string.Empty;

        /// <summary>Nivel del tiempo restante de combate del sector.</summary>
        public EnduranceLevel Endurance { get; internal set; }

        /// <summary>Marca del apoyo de fuegos (0.0.49): "EMERGENCIA · BARRERA" o vacío si la presión es normal y no hay fuego sobre el sector.</summary>
        public string FireText { get; internal set; } = string.Empty;

        /// <summary>Nivel de presión del sector.</summary>
        public PressureLevel Pressure { get; internal set; }

        /// <summary>Marca de fatiga (0.0.50): "CANSADA 58" de la peor escuadra en posición, o vacío si todas están operativas o mejor.</summary>
        public string FatigueText { get; internal set; } = string.Empty;

        /// <summary>Nivel de la peor escuadra en posición del sector.</summary>
        public FatigueLevel FatigueLevel { get; internal set; }

        /// <summary>Marca del sector sostenido (0.0.51): "CONSOLIDADO 100 %", "ESTABLECIDO 53 % · INTENSIVA", o vacío si el sector ha caído.</summary>
        public string HoldText { get; internal set; } = string.Empty;

        public HoldGrade HoldGrade { get; internal set; }

        /// <summary>Bonificación en vigor del sector (0–1,5).</summary>
        public double HoldFactor { get; internal set; }

        public bool Selected { get; internal set; }
    }

    /// <summary>Acceso del sector seleccionado.</summary>
    public sealed class PerimeterApproachRow
    {
        public string Id { get; internal set; } = string.Empty;

        /// <summary>"TABLERO DEL PUENTE".</summary>
        public string Name { get; internal set; } = string.Empty;

        /// <summary>"TABLERO DEL PUENTE · PUENTE · FLANCO IZQUIERDO".</summary>
        public string Title { get; internal set; } = string.Empty;

        /// <summary>"ANCHO 40 M · EXPOSICIÓN 50 % · CUBIERTA 20 %".</summary>
        public string SpecText { get; internal set; } = string.Empty;

        /// <summary>"FUEGO 62 % (ESCUADRAS 80 %, PROTECCIÓN 55 %) · CONTRA MASAS 50 % · OBSTÁCULO 40 % · VIGILANCIA 56 % DÍA / 25 % NOCHE".</summary>
        public string ValuesText { get; internal set; } = string.Empty;

        /// <summary>"GUARNECIDO POR AMP-1/PN, AMT-2/PN · 6 HOMBRES" / "SIN GUARNECER" (0.0.42).</summary>
        public string GarrisonText { get; internal set; } = string.Empty;

        /// <summary>Sin escuadra en posición en el acceso.</summary>
        public bool Unmanned { get; internal set; }

        public double Strength { get; internal set; }

        /// <summary>"SOLIDEZ 53 % · CONTACTOS 6 (4 A CORTA DISTANCIA)".</summary>
        public string StrengthText { get; internal set; } = string.Empty;

        public bool Weakest { get; internal set; }

        public bool FlankExposed { get; internal set; }

        public bool Breached { get; internal set; }
    }

    /// <summary>Posición de fortificación del sector seleccionado.</summary>
    public sealed class PerimeterPositionRow
    {
        public string Id { get; internal set; } = string.Empty;

        /// <summary>"BÚNKER DEL ESTRIBO NORTE".</summary>
        public string Name { get; internal set; } = string.Empty;

        /// <summary>"BÚNKER · FUEGO · TABLERO DEL PUENTE · VALOR 70 %".</summary>
        public string SpecText { get; internal set; } = string.Empty;

        /// <summary>"INTEGRIDAD 1 350/1 500 (90 %)" / "SIN CONSTRUIR" / "INUTILIZADA".</summary>
        public string StateText { get; internal set; } = string.Empty;

        /// <summary>"CONSTRUCCIÓN 40 % · RESTAN 6 H" / "REPARACIÓN EN COLA (AUTOMÁTICA)" / vacío.</summary>
        public string JobText { get; internal set; } = string.Empty;

        /// <summary>"MATERIAL: 4 PALÉS VACÍOS, 20 CHATARRA · 10 H DE TRABAJO".</summary>
        public string CostText { get; internal set; } = string.Empty;

        public double Condition { get; internal set; }

        public double JobFraction { get; internal set; }

        public bool Built { get; internal set; }

        public bool Disabled { get; internal set; }

        public bool HasJob { get; internal set; }

        public bool Working { get; internal set; }

        public bool InTransit { get; internal set; }

        public int JobId { get; internal set; }

        public bool CanOrder { get; internal set; }

        /// <summary>"CONSTRUIR" / "REPARAR" / "PRIORIZAR".</summary>
        public string OrderLabel { get; internal set; } = string.Empty;

        public string OrderBlock { get; internal set; } = string.Empty;

        public bool CanCancel { get; internal set; }
    }

    /// <summary>
    /// Pestaña FRENTE (0.0.41): estructura del perímetro. Tarjetas de los seis sectores con solidez,
    /// integridad, flancos, postura, abastecimiento, contactos, obras y guarnición; detalle del sector
    /// seleccionado con sus accesos (fuego de las escuadras y protección de las posiciones, obstáculos,
    /// vigilancia de día y de noche, quién los guarnece) y sus posiciones (integridad, obras,
    /// CONSTRUIR / REPARAR / ANULAR); guarnición del sector (0.0.42, <see cref="GarrisonPanel"/>);
    /// parte de situación y contactos recientes con sus bajas.
    /// </summary>
    public sealed class PerimeterModel
    {
        public const int ContactLines = 12;

        private readonly List<PerimeterSectorRow> _sectors = new List<PerimeterSectorRow>();
        private readonly List<PerimeterApproachRow> _approaches = new List<PerimeterApproachRow>();
        private readonly List<PerimeterPositionRow> _positions = new List<PerimeterPositionRow>();
        private readonly List<string> _contacts = new List<string>();
        private readonly List<bool> _contactClose = new List<bool>();
        private string _shape = string.Empty;
        private readonly RefreshGate _gate = new RefreshGate();
        private readonly TextComposer _text = new TextComposer(512);
        private readonly int[] _levels = new int[5];

        public bool Visible { get; private set; }

        public bool Alert { get; private set; }

        /// <summary>"PERÍMETRO: 6 SECTORES · 5 550 M DE FRENTE · 32 DE 44 POSICIONES · MÁS DÉBIL HC (23 %)".</summary>
        public string StatusText { get; private set; } = string.Empty;

        public string SitrepText { get; private set; } = string.Empty;

        public string SummaryText { get; private set; } = string.Empty;

        /// <summary>Sector seleccionado en el detalle (identificador de sector).</summary>
        public string SelectedId { get; private set; } = string.Empty;

        public PerimeterSectorRow Selected { get; private set; }

        public IReadOnlyList<PerimeterSectorRow> Sectors => _sectors;

        public IReadOnlyList<PerimeterApproachRow> Approaches => _approaches;

        public IReadOnlyList<PerimeterPositionRow> Positions => _positions;

        /// <summary>Contactos recientes en texto: "HACE 40 MIN · HC · PARQUE DEL PABELLÓN ESTE · GRUPO DE 12 · CORTA DISTANCIA · DAÑOS: ...".</summary>
        public IReadOnlyList<string> Contacts => _contacts;

        public IReadOnlyList<bool> ContactClose => _contactClose;

        /// <summary>Guarnición del sector seleccionado (0.0.42).</summary>
        public GarrisonPanel Garrison { get; } = new GarrisonPanel();

        /// <summary>Inteligencia y amenaza (0.0.44).</summary>
        public ThreatPanel Threat { get; } = new ThreatPanel();

        /// <summary>Munición del sector seleccionado (0.0.45).</summary>
        public AmmunitionPanel Ammunition { get; } = new AmmunitionPanel();

        /// <summary>Estado e integridad del sector seleccionado (0.0.46).</summary>
        public SectorStatusPanel SectorStatus { get; } = new SectorStatusPanel();

        /// <summary>Recaptura del sector seleccionado si cayó, operación en curso o consolidación (0.0.47).</summary>
        public RecoveryPanel Recovery { get; } = new RecoveryPanel();

        /// <summary>Panel del tiempo restante de combate del sector seleccionado (0.0.48).</summary>
        public EndurancePanel Endurance { get; } = new EndurancePanel();

        /// <summary>Panel del apoyo de fuegos del sector seleccionado (0.0.49).</summary>
        public FireSupportPanel FireSupport { get; } = new FireSupportPanel();

        /// <summary>Panel de fatiga y rotación de las escuadras del sector seleccionado (0.0.50).</summary>
        public FatiguePanel Fatigue { get; } = new FatiguePanel();

        /// <summary>Panel del sector sostenido y sus bonificaciones estratégicas (0.0.51).</summary>
        public StrategicPanel Strategic { get; } = new StrategicPanel();

        /// <summary>Evacuación del sector seleccionado (0.0.54).</summary>
        public EvacuationPanel Evacuation { get; } = new EvacuationPanel();

        /// <summary>Jefatura de Operaciones: valoración del frente, competencias, propuestas y parte diario (0.0.55).</summary>
        public FrontOperationsPanel Operations { get; } = new FrontOperationsPanel();

        /// <summary>Monitor del frente: una tarjeta por sector (0.0.52).</summary>
        public FrontMonitorPanel Monitor { get; } = new FrontMonitorPanel();

        /// <summary>Sección de Reconocimiento (0.0.67).</summary>
        public ReconPanel Recon { get; } = new ReconPanel();

        /// <summary>"SECTORES SOSTENIDOS: 6 DE 6 · 2 CONSOLIDADOS · BONIFICACIÓN MEDIA 83 % · 312 KG DE CHATARRA DE ZI ENTREGADOS" o vacío.</summary>
        public string StrategicSummary { get; private set; } = string.Empty;

        /// <summary>"FATIGA: 18 OPERATIVAS O MEJOR · 3 CANSADAS · 1 AGOTADA · 2 EN DESCANSO · PEOR HC 74 · ROTACIÓN EN 4 SECTORES" o vacío.</summary>
        public string FatigueSummary { get; private set; } = string.Empty;

        /// <summary>"APOYO DE FUEGOS: 1 PIEZA EN 1 SECCIÓN, 17 GRANADAS · 1 MISIÓN EN CURSO · EMERGENCIA EN CE · PLAN AUTOMÁTICO" o vacío.</summary>
        public string FireSummary { get; private set; } = string.Empty;

        /// <summary>"TIEMPO RESTANTE DE COMBATE: 4 SOSTENIDO · 1 AJUSTADO · MENOR TIEMPO CE 31 H" o vacío.</summary>
        public string EnduranceSummary { get; private set; } = string.Empty;

        /// <summary>"ESTADO DE LOS SECTORES: 4 VERDE · 1 ÁMBAR · 1 ROJO · 0 CAÍDOS · PEOR ZI (ROJO, 38 %)" (vacío sin seguimiento).</summary>
        public string StatusSummary { get; private set; } = string.Empty;

        public int StructureRevision { get; private set; }

        /// <summary>
        /// Veces que el frente ha recompuesto (0.0.91): sus textos conservan la cadena mientras dicen lo mismo, así que
        /// la vista lo mira para saber si hay algo nuevo que pintar.
        /// </summary>
        public int Compositions { get; private set; }

        /// <summary>Selecciona el sector del detalle (solo presentación).</summary>
        public void Select(string sectorId)
        {
            if (string.IsNullOrEmpty(sectorId) || sectorId == SelectedId) return;
            SelectedId = sectorId;
        }

        /// <summary>
        /// Puerta de refresco (0.0.91): el frente cambia en el minuto o por una orden, y entre minutos solo
        /// cambian las existencias de la base central (material de obras, formación, recuperación y evacuación).
        /// La firma lleva además las revisiones de los estados que leen el panel y sus subpaneles, los depósitos
        /// de los sectores y las elecciones del jugador. Sin cambio, se conserva lo compuesto.
        /// </summary>
        private bool Unchanged(GameManager game, PerimeterState state, EconomyState economy, ISectorSupply supply)
        {
            ServiceRegistry services = game.Context.Services;
            AmmunitionState ammunition;
            SectorIntegrityState integrity;
            GarrisonState garrison;
            FatigueState fatigue;
            EnduranceState endurance;
            StrategicState strategic;
            FireSupportState fires;
            RecoveryState recovery;
            EvacuationState evacuation;
            ReconState recon;
            MoraleState morale;
            FrontOperationsState operations;
            FleetState fleet;
            OutpostState outposts;
            _gate.Begin(game);
            _gate.Add(state.Revision);
            _gate.Watch(economy.Base);
            _gate.Add(services.TryGet(out ammunition) ? ammunition.Revision : -1);
            _gate.Add(services.TryGet(out integrity) ? integrity.Revision : -1);
            _gate.Add(services.TryGet(out garrison) ? garrison.Revision : -1);
            _gate.Add(services.TryGet(out fatigue) ? fatigue.Revision : -1);
            _gate.Add(services.TryGet(out endurance) ? endurance.Revision : -1);
            _gate.Add(services.TryGet(out strategic) ? strategic.Revision : -1);
            _gate.Add(services.TryGet(out fires) ? fires.Revision : -1);
            _gate.Add(services.TryGet(out recovery) ? recovery.Revision : -1);
            _gate.Add(services.TryGet(out evacuation) ? evacuation.Revision : -1);
            _gate.Add(services.TryGet(out recon) ? recon.Revision : -1);
            _gate.Add(services.TryGet(out morale) ? morale.Revision : -1);
            _gate.Add(services.TryGet(out operations) ? operations.Revision : -1);
            _gate.Add(services.TryGet(out fleet) ? fleet.Revision : -1);
            _gate.Add(services.TryGet(out outposts) ? outposts.Revision : -1);
            for (int i = 0; i < state.Sectors.Count; i++)
            {
                Stockpile depot = supply != null ? supply.DepotOf(state.Sectors[i].Sector) : null;
                _gate.Add(depot != null ? depot.Revision : -1);
            }

            _gate.Add(SelectedId);
            _gate.Add(Recovery.LocalRevision);
            _gate.Add(FireSupport.LocalRevision);
            _gate.Add((int)Monitor.Sort);
            return !_gate.End();
        }

        public void Refresh(GameManager game)
        {
            PerimeterState state;
            EconomyState economy;
            if (game == null || !game.Context.Services.TryGet(out state) || !game.Context.Services.TryGet(out economy) || state.Sectors.Count == 0 || !state.Active)
            {
                Visible = false;
                _gate.Reset();
                return;
            }

            Visible = true;

            ISectorSupply supply;
            game.Context.Services.TryGet(out supply);
            if (Unchanged(game, state, economy, supply)) return;
            using RefreshGate.Reading reads = _gate.Record();
            Compositions++;

            if (state.Find(SelectedId) == null) SelectedId = state.Sectors[0].Sector.Id;

            int weak = 0, exposed = 0, disabled = 0;
            FrontSector weakest = state.Weakest;
            for (int i = 0; i < state.Sectors.Count; i++)
            {
                FrontSector s = state.Sectors[i];
                if (s.Weak) weak++;
                if (s.FlankExposed) exposed++;
                for (int k = 0; k < s.Positions.Count; k++) if (s.Positions[k].Disabled) disabled++;
            }

            // 0.0.91: los textos se componen en un búfer y conservan su cadena mientras dicen lo mismo.
            TextComposer t = _text;
            AddThousands(t.Begin().Add("PERÍMETRO: ").Add(state.Sectors.Count).Add(" SECTORES · "), state.FrontageM).Add(" M DE FRENTE · ").Add(state.BuiltCount).Add(" DE ")
                .Add(state.PositionCount).Add(" POSICIONES CONSTRUIDAS · MÁS DÉBIL ").Add(weakest.Callsign).Add(" (");
            PerimeterState.AddPercent(t, weakest.Solidity).Add(')');
            if (weak > 0) t.Add(" · ").Add(weak).Add(weak == 1 ? " SECTOR DÉBIL" : " SECTORES DÉBILES");
            if (exposed > 0) t.Add(" · ").Add(exposed).Add(exposed == 1 ? " CON FLANCO EXPUESTO" : " CON FLANCOS EXPUESTOS");
            if (disabled > 0) t.Add(" · ").Add(disabled).Add(disabled == 1 ? " POSICIÓN INUTILIZADA" : " POSICIONES INUTILIZADAS");
            StatusText = t.Text(StatusText);
            Alert = weak > 0 || exposed > 0 || disabled > 0;
            SectorIntegrityState integrity;
            if (game.Context.Services.TryGet(out integrity) && integrity.Active)
            {
                SectorIntegrity worst = integrity.Worst;
                integrity.AddCountsText(t.Begin().Add("ESTADO DE LOS SECTORES: "));
                if (worst != null) SectorIntegrityState.AddIndexPercent(t.Add(" · PEOR ").Add(worst.Callsign).Add(" (").Add(integrity.Label(worst.Status)).Add(", "), worst.Index).Add(')');
                StatusSummary = t.Text(StatusSummary);
                if (integrity.CountOf(Data.Definitions.SectorStatus.Red) + integrity.CountOf(Data.Definitions.SectorStatus.Fallen) > 0) Alert = true;
            }
            else
            {
                integrity = null;
                StatusSummary = string.Empty;
            }
            SitrepText = state.LastSitrep.Length > 0 ? state.LastSitrep : "SIN PARTE DE SITUACIÓN: EL PRIMERO SE EMITE A LAS 0600 O A LAS 1800";
            t.Begin().Add("DESDE EL ENLACE: ").Add(state.TotalContacts).Add(state.TotalContacts == 1 ? " CONTACTO" : " CONTACTOS").Add(" (").Add(state.TotalClose).Add(" A CORTA DISTANCIA) · ")
                .Add(state.TotalInfected).Add(" INFECTADOS ABATIDOS · ");
            AddThousands(AddThousands(t, state.TotalWear).Add(" PUNTOS DE INTEGRIDAD PERDIDOS · "), state.TotalRepaired).Add(" REPUESTOS · ")
                .Add(state.TotalBuilt).Add(state.TotalBuilt == 1 ? " POSICIÓN CONSTRUIDA · " : " POSICIONES CONSTRUIDAS · ").Add(state.TotalDisabled)
                .Add(state.TotalDisabled == 1 ? " INUTILIZADA · " : " INUTILIZADAS · ").Add(state.TotalSitreps).Add(state.TotalSitreps == 1 ? " PARTE DE SITUACIÓN" : " PARTES DE SITUACIÓN");
            SummaryText = t.Text(SummaryText);

            double threat = Math.Max(0, game.Context.Modifiers.Factor(StatKeys.CombatThreat));
            ThreatState intel;
            game.Context.Services.TryGet(out intel);
            RecoveryState recovery;
            game.Context.Services.TryGet(out recovery);
            EnduranceState endurance;
            if (!game.Context.Services.TryGet(out endurance) || !endurance.Active) endurance = null;
            EnduranceSummary = endurance != null ? AddCombat(t.Begin(), endurance, _levels).Text(EnduranceSummary) : string.Empty;
            if (endurance != null && Worst(endurance) >= EnduranceLevel.Critical) Alert = true;
            FireSupportState fires;
            if (!game.Context.Services.TryGet(out fires) || !fires.Active) fires = null;
            FireSummary = fires != null ? AddFires(t.Begin(), fires).Text(FireSummary) : string.Empty;
            FatigueState fatigue;
            if (!game.Context.Services.TryGet(out fatigue) || !fatigue.Active) fatigue = null;
            FatigueSummary = fatigue != null ? AddFatigueLine(t.Begin(), fatigue).Text(FatigueSummary) : string.Empty;
            StrategicState strategic;
            if (!game.Context.Services.TryGet(out strategic) || !strategic.Active) strategic = null;
            StrategicSummary = strategic != null ? AddStrategicLine(t.Begin(), strategic).Text(StrategicSummary) : string.Empty;
            while (_sectors.Count < state.Sectors.Count) _sectors.Add(new PerimeterSectorRow());
            while (_sectors.Count > state.Sectors.Count) _sectors.RemoveAt(_sectors.Count - 1);
            FrontSector selected = null;
            for (int i = 0; i < state.Sectors.Count; i++)
            {
                FrontSector s = state.Sectors[i];
                PerimeterSectorRow row = _sectors[i];
                BindSector(t, row, s, state, supply, threat, intel);
                BindStatus(t, row, integrity != null ? integrity.Of(s) : null, integrity, recovery);
                BindEndurance(t, row, endurance != null ? endurance.Of(s) : null, endurance);
                BindFire(t, row, fires != null ? fires.Of(s) : null, fires);
                BindFatigue(t, row, s, fatigue);
                BindHold(t, row, strategic != null ? strategic.Of(s) : null, strategic);
                row.Selected = s.Sector.Id == SelectedId;
                if (row.Selected)
                {
                    selected = s;
                    Selected = row;
                }
            }

            BindDetail(t, game, state, economy, selected);
            BindContacts(t, state);
            Garrison.Refresh(game, selected);
            Threat.Refresh(game);
            if (Threat.Alert) Alert = true;
            Ammunition.Refresh(game, selected);
            SectorStatus.Refresh(game, selected);
            Recovery.Refresh(game, selected);
            Endurance.Refresh(game, selected);
            FireSupport.Refresh(game, selected);
            Fatigue.Refresh(game, selected);
            Strategic.Refresh(game, selected);
            Evacuation.Refresh(game, selected);
            Recon.Refresh(game, selected);
            Monitor.Refresh(game, SelectedId);
            Operations.Refresh(game);

            // La forma se compone en el búfer; solo crea su cadena cuando cambia (0.0.91).
            t.Begin().Add(SelectedId).Add('|').Add(state.Sectors.Count).Add('|').Add(_approaches.Count).Add('|').Add(_positions.Count).Add('|').Add(_contacts.Count).Add('|');
            Garrison.AddShape(t).Add('|');
            Threat.AddShape(t).Add('|');
            Ammunition.AddShape(t).Add('|');
            SectorStatus.AddShape(t).Add('|');
            Recovery.AddShape(t).Add('|');
            Endurance.AddShape(t).Add('|');
            FireSupport.AddShape(t).Add('|');
            Fatigue.AddShape(t).Add('|');
            Strategic.AddShape(t).Add('|');
            Evacuation.AddShape(t).Add('|').Add(Operations.Shape()).Add('|');
            Recon.AddShape(t);
            if (t.Matches(_shape)) return;
            _shape = t.ToString();
            StructureRevision++;
        }

        private static void BindSector(TextComposer t, PerimeterSectorRow row, FrontSector s, PerimeterState state, ISectorSupply supply, double threat, ThreatState intel)
        {
            PerimeterDefinition d = s.Definition;
            row.Id = s.Sector.Id;
            row.Callsign = s.Callsign;
            row.Title = t.Begin().Add(s.Callsign).Add(" · ").Add(s.Sector.Name).Text(row.Title);
            int engineers = d.Engineers + state.ExtraCrews;
            AddThousands(t.Begin().Add(d.RoleText).Add(" · FRENTE "), d.FrontageM).Add(" M · ").Add(s.Approaches.Count).Add(" ACCESOS · ").Add(s.BuiltCount).Add(" DE ").Add(s.Positions.Count)
                .Add(" POSICIONES · ").Add(engineers).Add(engineers == 1 ? " SECCIÓN DE ZAPADORES" : " SECCIONES DE ZAPADORES");
            row.SpecText = t.Text(row.SpecText);
            row.Solidity = s.Solidity;
            row.Integrity = s.Integrity;
            row.SolidityText = PerimeterState.AddPercent(PerimeterState.AddPercent(t.Begin().Add("SOLIDEZ "), s.Solidity).Add(" · INTEGRIDAD "), s.Integrity).Text(row.SolidityText);
            row.Weak = s.Weak;
            row.FlankExposed = s.FlankExposed;
            t.Begin();
            if (s.Weak) t.Add("SECTOR DÉBIL: EXPONE LOS FLANCOS DE ").Add(s.Left.Callsign).Add(" Y ").Add(s.Right.Callsign);
            if (s.Left != null && s.Left.Weak)
            {
                if (t.Length > 0) t.Add(" · ");
                t.Add("FLANCO IZQUIERDO EXPUESTO (").Add(s.Left.Callsign).Add(')');
            }

            if (s.Right != null && s.Right.Weak)
            {
                if (t.Length > 0) t.Add(" · ");
                t.Add("FLANCO DERECHO EXPUESTO (").Add(s.Right.Callsign).Add(')');
            }

            if (t.Length == 0) t.Add("FLANCOS CUBIERTOS (").Add(s.Left.Callsign).Add(" · ").Add(s.Right.Callsign).Add(')');
            row.FlankText = t.Text(row.FlankText);
            row.Posture = s.Posture;
            row.PostureText = PerimeterState.Label(s.Posture);
            row.PostureEffects = SetSectorPostureCommand.AddEffects(t.Begin(), s.Posture).Text(row.PostureEffects);
            row.AutoRepair = s.AutoRepair;
            row.AutoText = s.AutoRepair
                ? PerimeterState.AddPercent(t.Begin().Add("MANTENIMIENTO AUTOMÁTICO: REPARA POR DEBAJO DEL "), PerimeterState.AutoRepairBelow).Text(row.AutoText)
                : "MANTENIMIENTO AUTOMÁTICO SUSPENDIDO";
            if (supply != null && supply.SupplyActive)
            {
                double days = supply.AutonomyOf(s.Sector);
                string critical = supply.CriticalOf(s.Sector) ?? string.Empty;
                t.Begin().Add("AUTONOMÍA ");
                if (double.IsInfinity(days) || days > 99) t.Add("SIN CONSUMO");
                else t.Add(days, "0.0").Add(" DÍAS");
                if (critical.Length > 0) t.Add(" · CRÍTICO: ").Add(critical);
                row.SupplyText = t.Text(row.SupplyText);
                row.SupplyCritical = critical.Length > 0 || days < 1;
            }
            else
            {
                row.SupplyText = "SIN SERVICIO DE ABASTECIMIENTO DE PUESTOS";
                row.SupplyCritical = false;
            }

            t.Begin().Add("CONTACTOS ").Add(s.Contacts);
            if (s.Contacts > 0)
            {
                t.Add(" (").Add(s.CloseContacts).Add(" A CORTA DISTANCIA) · ").Add(s.Infected).Add(" INFECTADOS ABATIDOS");
                if (s.LastContact >= 0) AddAgo(t.Add(" · ÚLTIMO HACE "), state.Minute - s.LastContact);
            }

            row.ContactsText = t.Text(row.ContactsText);
            int working = 0;
            for (int k = 0; k < s.Jobs.Count; k++) if (s.Jobs[k].Working || s.Jobs[k].InTransit) working++;
            row.JobsText = s.Jobs.Count == 0
                ? "SIN OBRAS"
                : t.Begin().Add("OBRAS ").Add(s.Jobs.Count).Add(": ").Add(working).Add(" EN CURSO, ").Add(s.Jobs.Count - working).Add(" EN COLA").Text(row.JobsText);
            double factor = intel != null && intel.Active ? intel.SectorFactor(s) : 1;
            double day = PerimeterSystem.ContactChance(s, Core.Timing.DayPhase.Day, threat) * factor;
            double night = PerimeterSystem.ContactChance(s, Core.Timing.DayPhase.Night, threat) * factor;
            bool peak, horde;
            row.IntelText = ThreatPanel.AddSectorMark(t.Begin(), intel, s, out peak, out horde).Text(row.IntelText);
            row.UnderPeak = peak;
            row.UnderHorde = horde;
            AddEvery(t.Begin().Add("AMENAZA ").Add(s.Sector.ThreatLevel, "0.0#").Add(" · CONTACTO PREVISTO CADA "), day).Add(" DE DÍA, ");
            row.ThreatText = AddEvery(t, night).Add(" DE NOCHE").Text(row.ThreatText);
            int disabled = 0;
            for (int k = 0; k < s.Positions.Count; k++) if (s.Positions[k].Disabled) disabled++;
            row.Disabled = disabled;
            int vacancies = GarrisonState.Vacancies(s), unmanned = 0;
            for (int k = 0; k < s.Approaches.Count; k++) if (s.Approaches[k].Manned == 0) unmanned++;
            t.Begin().Add("GUARNICIÓN ").Add(s.Squads.Count).Add('/').Add(d.GarrisonSlots).Add(" ESCUADRAS · ").Add(s.Manned).Add(" DE ").Add(s.Establishment).Add(" HOMBRES EN POSICIÓN");
            if (vacancies > 0) t.Add(" · ").Add(vacancies).Add(vacancies == 1 ? " PLAZA SIN CUBRIR" : " PLAZAS SIN CUBRIR");
            if (unmanned > 0) t.Add(" · ").Add(unmanned).Add(unmanned == 1 ? " ACCESO SIN GUARNECER" : " ACCESOS SIN GUARNECER");
            row.GarrisonText = t.Text(row.GarrisonText);
            row.Undermanned = vacancies > 0 || unmanned > 0;
            int scarce = 0, dry = 0;
            for (int k = 0; k < s.Squads.Count; k++)
            {
                Squad q = s.Squads[k];
                if (q.Status != SquadStatus.Posted) continue;
                if (q.Ammo == AmmoStatus.Scarce) scarce++;
                else if (q.Ammo == AmmoStatus.Dry) dry++;
            }

            if (scarce + dry == 0)
            {
                row.AmmoText = string.Empty;
            }
            else
            {
                t.Begin().Add("MUNICIÓN: ");
                if (dry > 0) t.Add(dry).Add(" SIN MUNICIÓN");
                if (dry > 0 && scarce > 0) t.Add(" · ");
                if (scarce > 0) t.Add(scarce).Add(scarce == 1 ? " ESCASA" : " ESCASAS");
                row.AmmoText = t.Text(row.AmmoText);
            }
            row.AmmoAlert = dry > 0;
        }

        private static void BindEndurance(TextComposer t, PerimeterSectorRow row, SectorEndurance e, EnduranceState state)
        {
            if (e == null || !e.Tracked)
            {
                row.EnduranceText = string.Empty;
                row.Endurance = EnduranceLevel.Sustained;
                return;
            }

            row.Endurance = e.Level;
            row.EnduranceText = EnduranceState.AddDuration(t.Begin().Add("TRC "), e.Hours).Add(" · ").Add(state.Label(e.Level)).Text(row.EnduranceText);
        }

        private static void BindFire(TextComposer t, PerimeterSectorRow row, SectorFires f, FireSupportState state)
        {
            row.Pressure = f != null ? f.Level : PressureLevel.Normal;
            if (f == null || f.Front.Fallen)
            {
                row.FireText = string.Empty;
                return;
            }

            FireMission on = null;
            for (int i = 0; i < state.Missions.Count && on == null; i++) if (state.Missions[i].Target == f.Front) on = state.Missions[i];
            if (f.Level == PressureLevel.Normal && on == null)
            {
                row.FireText = string.Empty;
                return;
            }

            row.FireText = on == null ? FireSupportState.Label(f.Level) : t.Begin().Add(FireSupportState.Label(f.Level)).Add(" · ").Add(on.Definition.Short).Text(row.FireText);
        }

        private static void BindFatigue(TextComposer t, PerimeterSectorRow row, FrontSector s, FatigueState state)
        {
            Squad worst = state != null && !s.Fallen ? FatigueState.Worst(s) : null;
            row.FatigueLevel = worst != null ? worst.FatigueLevel : FatigueLevel.Rested;
            row.FatigueText = worst != null && worst.FatigueLevel >= FatigueLevel.Tired
                ? FatigueState.AddPoints(t.Begin().Add(state.LevelName(worst)).Add(' '), worst.Fatigue).Text(row.FatigueText)
                : string.Empty;
        }

        private static void BindHold(TextComposer t, PerimeterSectorRow row, SectorHold h, StrategicState state)
        {
            if (h == null || h.Front.Fallen)
            {
                row.HoldText = string.Empty;
                row.HoldGrade = HoldGrade.Initial;
                row.HoldFactor = 0;
                return;
            }

            row.HoldGrade = h.Grade;
            row.HoldFactor = h.Factor;
            HoldGradeDefinition g = state.Def(h.Grade);
            StrategicState.AddPercent(t.Begin().Add(g != null ? g.Name : h.Grade.ToString()).Add(' '), h.Factor);
            if (h.Effective != ExploitationLevel.Normal) t.Add(" · ").Add(state.Def(h.Effective)?.Name);
            else if (h.Exploitation != ExploitationLevel.Normal) t.Add(" · ").Add(state.Def(h.Exploitation)?.Name).Add(" SUSPENDIDA");
            row.HoldText = t.Text(row.HoldText);
        }

        private static TextComposer AddStrategicLine(TextComposer into, StrategicState state)
        {
            int n = state.Sectors.Count, consolidated = state.CountGrade(HoldGrade.Consolidated);
            into.Add("SECTORES SOSTENIDOS: ").Add(state.CountHeld()).Add(" DE ").Add(n);
            if (consolidated > 0) into.Add(" · ").Add(consolidated).Add(consolidated == 1 ? " CONSOLIDADO" : " CONSOLIDADOS");
            StrategicState.AddPercent(into.Add(" · BONIFICACIÓN MEDIA "), state.MeanFactor());
            int mark = into.Add(" · ").Length;
            state.AddDeliveredText(into);
            if (into.Length > mark) into.Add(" ENTREGADOS");
            else into.Truncate(mark - 3); // sin entregas, sin su separador
            if (state.Saved > 0) into.Add(" · ").Add(state.Saved).Add(state.Saved == 1 ? " VIDA SALVADA" : " VIDAS SALVADAS");
            return into;
        }

        private static TextComposer AddFatigueLine(TextComposer into, FatigueState state)
        {
            int good = state.CountPosted(FatigueLevel.Rested) + state.CountPosted(FatigueLevel.Fit), tired = state.CountPosted(FatigueLevel.Tired),
                exhausted = state.CountPosted(FatigueLevel.Exhausted) + state.CountPosted(FatigueLevel.Spent), resting = state.CountResting(), auto = 0;
            Squad worst = null;
            for (int i = 0; i < state.Sectors.Count; i++)
            {
                SectorRotation r = state.Sectors[i];
                if (r.Auto) auto++;
                if (r.Front.Fallen) continue;
                Squad w = FatigueState.Worst(r.Front);
                if (w != null && (worst == null || w.Fatigue > worst.Fatigue + 1e-9)) worst = w;
            }

            into.Add("FATIGA: ").Add(good).Add(good == 1 ? " OPERATIVA O MEJOR · " : " OPERATIVAS O MEJOR · ").Add(tired).Add(tired == 1 ? " CANSADA · " : " CANSADAS · ").Add(exhausted)
                .Add(exhausted == 1 ? " AGOTADA O PEOR · " : " AGOTADAS O PEOR · ").Add(resting).Add(" EN DESCANSO");
            if (worst != null) FatigueState.AddPoints(into.Add(" · PEOR ").Add(worst.Sector.Callsign).Add(' '), worst.Fatigue);
            return into.Add(" · ROTACIÓN EN ").Add(auto).Add(auto == 1 ? " SECTOR" : " SECTORES");
        }

        private static TextComposer AddFires(TextComposer into, FireSupportState state)
        {
            int tubes = 0, units = 0, rounds = 0;
            SectorFires worst = null;
            for (int i = 0; i < state.Sectors.Count; i++)
            {
                SectorFires f = state.Sectors[i];
                if (f.Unit.Tubes > 0)
                {
                    units++;
                    tubes += f.Unit.Tubes;
                    rounds += f.Unit.Rounds;
                }

                if (!f.Front.Fallen && f.Level > PressureLevel.Normal && (worst == null || f.Level > worst.Level || (f.Level == worst.Level && f.Pressure > worst.Pressure))) worst = f;
            }

            into.Add("APOYO DE FUEGOS: ").Add(tubes).Add(tubes == 1 ? " PIEZA EN " : " PIEZAS EN ").Add(units).Add(units == 1 ? " SECCIÓN, " : " SECCIONES, ").Add(rounds).Add(" GRANADAS · ")
                .Add(state.Missions.Count).Add(state.Missions.Count == 1 ? " MISIÓN EN CURSO" : " MISIONES EN CURSO");
            if (worst != null) into.Add(" · ").Add(FireSupportState.Label(worst.Level)).Add(" EN ").Add(worst.Front.Callsign);
            return into.Add(state.Automatic ? " · PLAN AUTOMÁTICO" : " · A ORDEN DEL MANDO");
        }

        private static EnduranceLevel Worst(EnduranceState state)
        {
            EnduranceLevel worst = EnduranceLevel.Sustained;
            for (int i = 0; i < state.Sectors.Count; i++)
            {
                SectorEndurance e = state.Sectors[i];
                if (e.Tracked && e.Level > worst) worst = e.Level;
            }

            return worst;
        }

        /// <summary>Resumen del tiempo restante de combate en la cabecera de la pestaña.</summary>
        private static TextComposer AddCombat(TextComposer into, EnduranceState state, int[] levels)
        {
            Array.Clear(levels, 0, levels.Length);
            SectorEndurance least = null;
            int tracked = 0;
            for (int i = 0; i < state.Sectors.Count; i++)
            {
                SectorEndurance e = state.Sectors[i];
                if (!e.Tracked) continue;
                tracked++;
                levels[(int)e.Level]++;
                if (least == null || e.Hours < least.Hours) least = e;
            }

            if (tracked == 0) return into.Add("TIEMPO RESTANTE DE COMBATE: SIN ESCUADRAS EN POSICIÓN");
            into.Add("TIEMPO RESTANTE DE COMBATE:");
            int parts = 0;
            for (int l = 0; l < levels.Length; l++)
            {
                if (levels[l] == 0) continue;
                into.Add(parts++ == 0 ? " " : " · ").Add(levels[l]).Add(' ').Add(state.Label((EnduranceLevel)l));
            }

            if (least != null && !double.IsInfinity(least.Hours)) EnduranceState.AddDuration(into.Add(" · MENOR TIEMPO ").Add(least.Front.Callsign).Add(' '), least.Hours);
            return into;
        }

        private static void BindStatus(TextComposer t, PerimeterSectorRow row, SectorIntegrity s, SectorIntegrityState state, RecoveryState recovery)
        {
            if (s == null)
            {
                row.Status = Data.Definitions.SectorStatus.Green;
                row.StatusLabel = string.Empty;
                row.StatusLine = string.Empty;
                row.Fallen = false;
                return;
            }

            row.Status = s.Status;
            row.Fallen = s.Fallen;
            row.StatusLabel = state.Label(s.Status);
            if (s.Fallen)
            {
                t.Begin();
                if (s.FallText.Length > 0) t.Add(s.FallText.AsSpan(0, Math.Max(0, s.FallText.IndexOf('.'))));
                else t.Add(row.StatusLabel);
                SectorInfestation inf = recovery != null && recovery.Configured ? recovery.Of(s.Front) : null;
                if (inf != null && inf.Active)
                {
                    RecaptureOperation op = recovery.OperationIn(s.Front);
                    RecoveryState.AddCount(t.Add(" · "), inf.Infected).Add(" INFECTADOS EN EL INTERIOR · ");
                    if (op != null) t.Add("RECAPTURA: ").Add(RecoveryState.PhaseText(op.Phase));
                    else t.Add("SIN OPERACIÓN DE RECAPTURA");
                }

                row.StatusLine = t.Text(row.StatusLine);
                row.FlankText = t.Begin().Add("SECTOR CAÍDO: FLANCOS DE ").Add(s.Front.Left.Callsign).Add(" Y ").Add(s.Front.Right.Callsign).Add(" EXPUESTOS").Text(row.FlankText);
                return;
            }

            SectorIntegrityState.AddIndexPercent(t.Begin().Add("INTEGRIDAD "), s.Index).Add(" · CONTROL ");
            SectorIntegrityState.AddPoints(t, s.Control);
            SectorInfestation held = recovery != null && recovery.Configured ? recovery.Of(s.Front) : null;
            if (held != null && held.Consolidating(state.Minute)) t.Add(" · EN CONSOLIDACIÓN");
            row.StatusLine = t.Text(row.StatusLine);
        }

        private void BindDetail(TextComposer t, GameManager game, PerimeterState state, EconomyState economy, FrontSector s)
        {
            if (s == null)
            {
                _approaches.Clear();
                _positions.Clear();
                return;
            }

            while (_approaches.Count < s.Approaches.Count) _approaches.Add(new PerimeterApproachRow());
            while (_approaches.Count > s.Approaches.Count) _approaches.RemoveAt(_approaches.Count - 1);
            for (int i = 0; i < s.Approaches.Count; i++)
            {
                FrontApproach a = s.Approaches[i];
                PerimeterApproachRow row = _approaches[i];
                ApproachDefinition d = a.Definition;
                row.Id = d.Id;
                row.Name = a.Name;
                row.Title = t.Begin().Add(a.Name).Add(" · ").Add(KindLabel(d.Kind)).Add(d.Flank < 0 ? " · FLANCO IZQUIERDO" : d.Flank > 0 ? " · FLANCO DERECHO" : string.Empty).Text(row.Title);
                AddThousands(t.Begin().Add("ANCHO "), d.WidthM).Add(" M · EXPOSICIÓN ");
                PerimeterState.AddPercent(PerimeterState.AddPercent(t, d.Exposure).Add(" · CUBIERTA PARA EL ENEMIGO "), d.Cover);
                row.SpecText = t.Text(row.SpecText);
                PerimeterState.AddPercent(PerimeterState.AddPercent(PerimeterState.AddPercent(t.Begin().Add("FUEGO "), a.Fire).Add(" (ESCUADRAS "), a.SquadFire).Add(", PROTECCIÓN "), a.Defense)
                    .Add(") · CONTRA MASAS ");
                PerimeterState.AddPercent(PerimeterState.AddPercent(PerimeterState.AddPercent(t, a.MassFire).Add(" · CONTRA ACORAZADOS "), a.ArmorFire).Add(" · OBSTÁCULO "), a.Obstacle)
                    .Add(" · VIGILANCIA ");
                PerimeterState.AddPercent(PerimeterState.AddPercent(t, a.Watch).Add(" DÍA / "), a.NightWatch).Add(" NOCHE");
                if (a.Lighting > 0) PerimeterState.AddPercent(t.Add(" · ILUMINACIÓN "), a.Lighting);
                else t.Add(" · SIN ILUMINACIÓN");
                row.ValuesText = t.Text(row.ValuesText);
                row.Unmanned = a.Manned == 0;
                t.Begin();
                for (int k = 0; k < a.Squads.Count; k++)
                {
                    t.Add(k == 0 ? "GUARNECIDO POR " : ", ").Add(a.Squads[k].Callsign);
                    if (a.Squads[k].Status != SquadStatus.Posted) t.Add(" (EN MARCHA)");
                }

                if (t.Length == 0) t.Add("SIN GUARNECER");
                t.Add(" · ").Add(a.Manned).Add(a.Manned == 1 ? " HOMBRE EN POSICIÓN" : " HOMBRES EN POSICIÓN");
                if (s.IndirectFire > 0) PerimeterState.AddPercent(t.Add(" · APOYO DE MORTERO "), s.IndirectFire);
                row.GarrisonText = t.Text(row.GarrisonText);
                row.Strength = a.Strength;
                row.Weakest = a == s.Weakest;
                row.FlankExposed = a.FlankExposed;
                row.Breached = a.Fire < PerimeterSystem.Unmanned && a.Obstacle < PerimeterSystem.Unmanned;
                PerimeterState.AddPercent(t.Begin().Add("SOLIDEZ "), a.Strength);
                if (row.Breached) t.Add(row.Unmanned ? " · SIN DEFENSA: ACCESO SIN GUARNECER" : " · SIN DEFENSA: SIN POSICIONES EN SERVICIO");
                t.Add(" · CONTACTOS ").Add(a.Contacts);
                if (a.Contacts > 0) t.Add(" (").Add(a.CloseContacts).Add(" A CORTA DISTANCIA)");
                if (a.FlankExposed) t.Add(" · FLANCO EXPUESTO: MÁS PRESIÓN");
                row.StrengthText = t.Text(row.StrengthText);
            }

            IUnlockQuery unlocks;
            game.Context.Services.TryGet(out unlocks);
            while (_positions.Count < s.Positions.Count) _positions.Add(new PerimeterPositionRow());
            while (_positions.Count > s.Positions.Count) _positions.RemoveAt(_positions.Count - 1);
            bool running = game.State == GameState.Running;
            for (int i = 0; i < s.Positions.Count; i++)
            {
                FieldPosition p = s.Positions[i];
                PerimeterPositionRow row = _positions[i];
                FieldPositionDefinition d = p.Definition;
                row.Id = d.Id;
                row.Name = p.Name;
                row.SpecText = PerimeterState.AddPercent(t.Begin().Add(KindLabel(d.Kind)).Add(" · ").Add(RoleLabel(p.Role)).Add(" · ").Add(p.Approach.Name).Add(" · VALOR "), d.Rating).Text(row.SpecText);
                row.Built = p.Built;
                row.Disabled = p.Disabled;
                row.Condition = p.Condition;
                if (!p.Built) row.StateText = "SIN CONSTRUIR";
                else if (p.Disabled) row.StateText = AddThousands(t.Begin().Add("INUTILIZADA · INTEGRIDAD 0/"), p.MaxIntegrity).Text(row.StateText);
                else row.StateText = PerimeterState.AddPercent(AddThousands(AddThousands(t.Begin().Add("INTEGRIDAD "), p.Integrity).Add('/'), p.MaxIntegrity).Add(" ("), p.Condition).Add(')').Text(row.StateText);
                row.CostText = p.Built
                    ? string.Empty
                    : OrderFortificationCommand.AddHours(d.Cost.AddDescribe(t.Begin().Add("MATERIAL: "), economy.Catalog).Add(" · "), d.BuildHours * 60).Add(" DE TRABAJO").Text(row.CostText);
                FortificationJob job = p.Job;
                row.HasJob = job != null;
                row.JobId = job != null ? job.Id : 0;
                row.Working = job != null && job.Working;
                row.InTransit = job != null && job.InTransit;
                row.JobFraction = job != null ? job.Fraction : 0;
                row.JobText = job == null ? string.Empty : AddJobText(t.Begin(), s, job).Text(row.JobText);
                row.CanCancel = running && job != null;

                string block = string.Empty;
                if (!running) block = "SIMULACIÓN DETENIDA";
                else if (d.Unlock.Length > 0 && (unlocks == null || !unlocks.IsUnlocked(d.Unlock))) block = "REQUIERE AUTORIZACIÓN";
                else if (!p.Built && job != null) block = "CONSTRUCCIÓN YA ORDENADA";
                else if (!p.Built && !economy.Base.CanAfford(d.Cost)) block = OrderFortificationCommand.AddMissingText(t.Begin().Add("FALTA EN BASE CENTRAL: "), economy, d.Cost).Text(row.OrderBlock);
                else if (p.Built && job == null && p.Condition >= 1 - 1e-9) block = "POSICIÓN INTACTA";
                else if (p.Built && job != null && s.Jobs.Count > 0 && s.Jobs[0] == job) block = "YA ES LA PRIMERA OBRA DEL SECTOR";
                row.OrderBlock = block;
                row.CanOrder = block.Length == 0;
                row.OrderLabel = !p.Built ? "CONSTRUIR" : job != null ? "PRIORIZAR" : "REPARAR";
            }
        }

        private static TextComposer AddJobText(TextComposer into, FrontSector s, FortificationJob job)
        {
            int index = 0;
            for (int k = 0; k < s.Jobs.Count; k++) if (s.Jobs[k] == job) index = k;
            string auto = job.Auto ? " (AUTOMÁTICA)" : string.Empty;
            if (job.Kind == FortificationJobKind.Build)
            {
                if (job.InTransit) return OrderFortificationCommand.AddHours(into.Add("CONSTRUCCIÓN: MATERIAL EN CAMINO, LLEGA EN "), job.TransitMinutes);
                PerimeterState.AddPercent(into.Add("CONSTRUCCIÓN AL "), job.Fraction);
                if (!job.Working) return into.Add(" · EN COLA (").Add(index + 1).Add("ª OBRA DEL SECTOR)");
                return OrderFortificationCommand.AddHours(into.Add(" · RESTAN "), Math.Max(0, job.Total - job.Progress)).Add(" DE TRABAJO");
            }

            return job.Working
                ? AddThousands(into.Add("REPARACIÓN EN CURSO").Add(auto).Add(" · RESTAN "), Math.Max(0, job.Position.MaxIntegrity - job.Position.Integrity)).Add(" PUNTOS")
                : into.Add("REPARACIÓN EN COLA").Add(auto).Add(" (").Add(index + 1).Add("ª OBRA DEL SECTOR)");
        }

        private void BindContacts(TextComposer t, PerimeterState state)
        {
            int n = 0;
            for (int i = 0; i < state.RecentContacts.Count && i < ContactLines; i++, n++)
            {
                PerimeterContact c = state.RecentContacts[i];
                AddAgo(t.Begin().Add("HACE "), state.Minute - c.Minute).Add(" · ").Add(c.Sector).Add(" · ").Add(c.Approach);
                if (c.Wave > 0) t.Add(" · HORDA, OLEADA ").Add(c.Wave);
                t.Add(" · ");
                if (c.What.Length > 0) t.Add(c.What);
                else t.Add(c.Size >= PerimeterSystem.MassSize ? "MASA DE " : "GRUPO DE ").Add(c.Size).Add(" INFECTADOS");
                t.Add(c.Close ? " · CORTA DISTANCIA" : " · DETECTADO A DISTANCIA").Add(" · ").Add(c.Damage);
                if (c.Losses.Length > 0) t.Add(" · BAJAS: ").Add(c.Losses);

                // Cada línea conserva su cadena mientras dice lo mismo (0.0.91).
                if (i < _contacts.Count)
                {
                    _contacts[i] = t.Text(_contacts[i]);
                    _contactClose[i] = c.Close;
                }
                else
                {
                    _contacts.Add(t.ToString());
                    _contactClose.Add(c.Close);
                }
            }

            if (_contacts.Count > n) _contacts.RemoveRange(n, _contacts.Count - n);
            if (_contactClose.Count > n) _contactClose.RemoveRange(n, _contactClose.Count - n);
        }

        // ---------------------------------------------------------------- Órdenes

        public static SetSectorPostureCommand SetPosture(GameManager game, PerimeterSectorRow row, SectorPosture posture)
        {
            if (game == null || row == null || row.Posture == posture || game.State != GameState.Running) return null;
            var cmd = new SetSectorPostureCommand(row.Id, posture);
            game.Enqueue(cmd);
            return cmd;
        }

        public static SetAutoRepairCommand ToggleAuto(GameManager game, PerimeterSectorRow row)
        {
            if (game == null || row == null || game.State != GameState.Running) return null;
            var cmd = new SetAutoRepairCommand(row.Id, !row.AutoRepair);
            game.Enqueue(cmd);
            return cmd;
        }

        public static OrderFortificationCommand Order(GameManager game, PerimeterPositionRow row)
        {
            if (game == null || row == null || !row.CanOrder || game.State != GameState.Running) return null;
            var cmd = new OrderFortificationCommand(row.Id);
            game.Enqueue(cmd);
            return cmd;
        }

        public static CancelFortificationCommand Cancel(GameManager game, PerimeterPositionRow row)
        {
            if (game == null || row == null || !row.CanCancel || row.JobId <= 0 || game.State != GameState.Running) return null;
            var cmd = new CancelFortificationCommand(row.JobId);
            game.Enqueue(cmd);
            return cmd;
        }

        // ---------------------------------------------------------------- Textos

        public static string KindLabel(FieldPositionKind kind)
        {
            switch (kind)
            {
                case FieldPositionKind.Trench: return "TRINCHERA";
                case FieldPositionKind.Sandbags: return "PARAPETO DE SACOS";
                case FieldPositionKind.Bunker: return "BÚNKER";
                case FieldPositionKind.Wire: return "ALAMBRADA";
                case FieldPositionKind.Barricade: return "BARRICADA";
                case FieldPositionKind.Wall: return "MURO";
                case FieldPositionKind.Tower: return "TORRE DE VIGILANCIA";
                default: return "PROYECTOR";
            }
        }

        public static string KindLabel(ApproachKind kind)
        {
            switch (kind)
            {
                case ApproachKind.Road: return "CARRETERA";
                case ApproachKind.Bridge: return "PUENTE";
                case ApproachKind.Riverbank: return "RIBERA";
                case ApproachKind.Rail: return "VÍA FÉRREA";
                case ApproachKind.Street: return "CALLE";
                case ApproachKind.Building: return "EDIFICACIÓN";
                case ApproachKind.Sewer: return "ALCANTARILLADO";
                case ApproachKind.Runway: return "PISTA";
                case ApproachKind.Fence: return "VALLADO";
                default: return "CAMPO ABIERTO";
            }
        }

        public static string RoleLabel(FieldPositionRole role)
        {
            switch (role)
            {
                case FieldPositionRole.Obstacle: return "OBSTÁCULO";
                case FieldPositionRole.Watch: return "VIGILANCIA";
                default: return "FUEGO";
            }
        }

        private static TextComposer AddEvery(TextComposer into, double chancePerMinute)
        {
            if (chancePerMinute <= 1e-12) return into.Add('—');
            double hours = 1 / chancePerMinute / 60;
            return into.Add(hours, hours < 10 ? "0.0" : "0").Add(" H");
        }

        /// <summary>El mismo texto que <see cref="Ago"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.91).</summary>
        public static TextComposer AddAgo(TextComposer into, long minutes)
        {
            minutes = Math.Max(0, minutes);
            if (minutes < 60) return into.Add(minutes).Add(" MIN");
            long h = minutes / 60, m = minutes % 60;
            into.Add(h).Add(" H");
            return m == 0 ? into : into.Add(' ').Add(m).Add(" MIN");
        }

        /// <summary>El mismo texto que <see cref="Thousands"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.91).</summary>
        public static TextComposer AddThousands(TextComposer into, double value)
        {
            int start = into.Length;
            return into.Add(Math.Round(value), "#,0").Replace(start, ',', ' ');
        }

        public static string Ago(long minutes)
        {
            minutes = Math.Max(0, minutes);
            if (minutes < 60) return minutes + " MIN";
            long h = minutes / 60, m = minutes % 60;
            return m == 0 ? h + " H" : h + " H " + m + " MIN";
        }

        public static string Thousands(double value) => Math.Round(value).ToString("#,0", CultureInfo.InvariantCulture).Replace(",", " ");
    }
}
