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

        /// <summary>Selecciona el sector del detalle (solo presentación).</summary>
        public void Select(string sectorId)
        {
            if (string.IsNullOrEmpty(sectorId) || sectorId == SelectedId) return;
            SelectedId = sectorId;
        }

        /// <summary>
        /// Puerta de refresco (0.0.75): el frente cambia en el minuto o por una orden, y entre minutos solo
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

            var sb = new StringBuilder("PERÍMETRO: ");
            sb.Append(state.Sectors.Count).Append(" SECTORES · ").Append(Thousands(state.FrontageM)).Append(" M DE FRENTE · ").Append(state.BuiltCount).Append(" DE ")
                .Append(state.PositionCount).Append(" POSICIONES CONSTRUIDAS · MÁS DÉBIL ").Append(weakest.Callsign).Append(" (").Append(PerimeterState.Percent(weakest.Solidity)).Append(')');
            if (weak > 0) sb.Append(" · ").Append(weak).Append(weak == 1 ? " SECTOR DÉBIL" : " SECTORES DÉBILES");
            if (exposed > 0) sb.Append(" · ").Append(exposed).Append(exposed == 1 ? " CON FLANCO EXPUESTO" : " CON FLANCOS EXPUESTOS");
            if (disabled > 0) sb.Append(" · ").Append(disabled).Append(disabled == 1 ? " POSICIÓN INUTILIZADA" : " POSICIONES INUTILIZADAS");
            StatusText = sb.ToString();
            Alert = weak > 0 || exposed > 0 || disabled > 0;
            SectorIntegrityState integrity;
            if (game.Context.Services.TryGet(out integrity) && integrity.Active)
            {
                SectorIntegrity worst = integrity.Worst;
                StatusSummary = "ESTADO DE LOS SECTORES: " + integrity.CountsText()
                    + (worst != null ? " · PEOR " + worst.Callsign + " (" + integrity.Label(worst.Status) + ", " + SectorIntegrityState.IndexPercent(worst.Index) + ")" : string.Empty);
                if (integrity.CountOf(Data.Definitions.SectorStatus.Red) + integrity.CountOf(Data.Definitions.SectorStatus.Fallen) > 0) Alert = true;
            }
            else
            {
                integrity = null;
                StatusSummary = string.Empty;
            }
            SitrepText = state.LastSitrep.Length > 0 ? state.LastSitrep : "SIN PARTE DE SITUACIÓN: EL PRIMERO SE EMITE A LAS 0600 O A LAS 1800";
            SummaryText = "DESDE EL ENLACE: " + state.TotalContacts + (state.TotalContacts == 1 ? " CONTACTO" : " CONTACTOS") + " (" + state.TotalClose + " A CORTA DISTANCIA) · "
                + state.TotalInfected + " INFECTADOS ABATIDOS · " + Thousands(state.TotalWear) + " PUNTOS DE INTEGRIDAD PERDIDOS · " + Thousands(state.TotalRepaired) + " REPUESTOS · "
                + state.TotalBuilt + (state.TotalBuilt == 1 ? " POSICIÓN CONSTRUIDA · " : " POSICIONES CONSTRUIDAS · ") + state.TotalDisabled
                + (state.TotalDisabled == 1 ? " INUTILIZADA · " : " INUTILIZADAS · ") + state.TotalSitreps + (state.TotalSitreps == 1 ? " PARTE DE SITUACIÓN" : " PARTES DE SITUACIÓN");

            double threat = Math.Max(0, game.Context.Modifiers.Factor(StatKeys.CombatThreat));
            ThreatState intel;
            game.Context.Services.TryGet(out intel);
            RecoveryState recovery;
            game.Context.Services.TryGet(out recovery);
            EnduranceState endurance;
            if (!game.Context.Services.TryGet(out endurance) || !endurance.Active) endurance = null;
            EnduranceSummary = endurance != null ? Combat(endurance) : string.Empty;
            if (endurance != null && Worst(endurance) >= EnduranceLevel.Critical) Alert = true;
            FireSupportState fires;
            if (!game.Context.Services.TryGet(out fires) || !fires.Active) fires = null;
            FireSummary = fires != null ? Fires(fires) : string.Empty;
            FatigueState fatigue;
            if (!game.Context.Services.TryGet(out fatigue) || !fatigue.Active) fatigue = null;
            FatigueSummary = fatigue != null ? FatigueLine(fatigue) : string.Empty;
            StrategicState strategic;
            if (!game.Context.Services.TryGet(out strategic) || !strategic.Active) strategic = null;
            StrategicSummary = strategic != null ? StrategicLine(strategic) : string.Empty;
            while (_sectors.Count < state.Sectors.Count) _sectors.Add(new PerimeterSectorRow());
            while (_sectors.Count > state.Sectors.Count) _sectors.RemoveAt(_sectors.Count - 1);
            FrontSector selected = null;
            for (int i = 0; i < state.Sectors.Count; i++)
            {
                FrontSector s = state.Sectors[i];
                PerimeterSectorRow row = _sectors[i];
                BindSector(row, s, state, supply, threat, intel);
                BindStatus(row, integrity != null ? integrity.Of(s) : null, integrity, recovery);
                BindEndurance(row, endurance != null ? endurance.Of(s) : null, endurance);
                BindFire(row, fires != null ? fires.Of(s) : null, fires);
                BindFatigue(row, s, fatigue);
                BindHold(row, strategic != null ? strategic.Of(s) : null, strategic);
                row.Selected = s.Sector.Id == SelectedId;
                if (row.Selected)
                {
                    selected = s;
                    Selected = row;
                }
            }

            BindDetail(game, state, economy, selected);
            BindContacts(state);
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

            string shape = SelectedId + "|" + state.Sectors.Count + "|" + _approaches.Count + "|" + _positions.Count + "|" + _contacts.Count + "|" + Garrison.Shape() + "|" + Threat.Shape() + "|" + Ammunition.Shape()
                + "|" + SectorStatus.Shape() + "|" + Recovery.Shape() + "|" + Endurance.Shape() + "|" + FireSupport.Shape() + "|" + Fatigue.Shape() + "|" + Strategic.Shape() + "|" + Evacuation.Shape() + "|" + Operations.Shape() + "|" + Recon.Shape();
            if (shape == _shape) return;
            _shape = shape;
            StructureRevision++;
        }

        private static void BindSector(PerimeterSectorRow row, FrontSector s, PerimeterState state, ISectorSupply supply, double threat, ThreatState intel)
        {
            PerimeterDefinition d = s.Definition;
            row.Id = s.Sector.Id;
            row.Callsign = s.Callsign;
            row.Title = s.Callsign + " · " + s.Sector.Name;
            int engineers = d.Engineers + state.ExtraCrews;
            row.SpecText = d.RoleText + " · FRENTE " + Thousands(d.FrontageM) + " M · " + s.Approaches.Count + " ACCESOS · " + s.BuiltCount + " DE " + s.Positions.Count
                + " POSICIONES · " + engineers + (engineers == 1 ? " SECCIÓN DE ZAPADORES" : " SECCIONES DE ZAPADORES");
            row.Solidity = s.Solidity;
            row.Integrity = s.Integrity;
            row.SolidityText = "SOLIDEZ " + PerimeterState.Percent(s.Solidity) + " · INTEGRIDAD " + PerimeterState.Percent(s.Integrity);
            row.Weak = s.Weak;
            row.FlankExposed = s.FlankExposed;
            var flank = new StringBuilder();
            if (s.Weak) flank.Append("SECTOR DÉBIL: EXPONE LOS FLANCOS DE ").Append(s.Left.Callsign).Append(" Y ").Append(s.Right.Callsign);
            if (s.Left != null && s.Left.Weak)
            {
                if (flank.Length > 0) flank.Append(" · ");
                flank.Append("FLANCO IZQUIERDO EXPUESTO (").Append(s.Left.Callsign).Append(')');
            }

            if (s.Right != null && s.Right.Weak)
            {
                if (flank.Length > 0) flank.Append(" · ");
                flank.Append("FLANCO DERECHO EXPUESTO (").Append(s.Right.Callsign).Append(')');
            }

            row.FlankText = flank.Length > 0 ? flank.ToString() : "FLANCOS CUBIERTOS (" + s.Left.Callsign + " · " + s.Right.Callsign + ")";
            row.Posture = s.Posture;
            row.PostureText = PerimeterState.Label(s.Posture);
            row.PostureEffects = SetSectorPostureCommand.Effects(s.Posture);
            row.AutoRepair = s.AutoRepair;
            row.AutoText = s.AutoRepair
                ? "MANTENIMIENTO AUTOMÁTICO: REPARA POR DEBAJO DEL " + PerimeterState.Percent(PerimeterState.AutoRepairBelow)
                : "MANTENIMIENTO AUTOMÁTICO SUSPENDIDO";
            if (supply != null && supply.SupplyActive)
            {
                double days = supply.AutonomyOf(s.Sector);
                string critical = supply.CriticalOf(s.Sector) ?? string.Empty;
                row.SupplyText = "AUTONOMÍA " + (double.IsInfinity(days) || days > 99 ? "SIN CONSUMO" : days.ToString("0.0", CultureInfo.InvariantCulture) + " DÍAS")
                    + (critical.Length > 0 ? " · CRÍTICO: " + critical : string.Empty);
                row.SupplyCritical = critical.Length > 0 || days < 1;
            }
            else
            {
                row.SupplyText = "SIN SERVICIO DE ABASTECIMIENTO DE PUESTOS";
                row.SupplyCritical = false;
            }

            var contacts = new StringBuilder("CONTACTOS ").Append(s.Contacts);
            if (s.Contacts > 0)
            {
                contacts.Append(" (").Append(s.CloseContacts).Append(" A CORTA DISTANCIA) · ").Append(s.Infected).Append(" INFECTADOS ABATIDOS");
                if (s.LastContact >= 0) contacts.Append(" · ÚLTIMO HACE ").Append(Ago(state.Minute - s.LastContact));
            }

            row.ContactsText = contacts.ToString();
            int working = 0;
            for (int k = 0; k < s.Jobs.Count; k++) if (s.Jobs[k].Working || s.Jobs[k].InTransit) working++;
            row.JobsText = s.Jobs.Count == 0
                ? "SIN OBRAS"
                : "OBRAS " + s.Jobs.Count + ": " + working + " EN CURSO, " + (s.Jobs.Count - working) + " EN COLA";
            double factor = intel != null && intel.Active ? intel.SectorFactor(s) : 1;
            double day = PerimeterSystem.ContactChance(s, Core.Timing.DayPhase.Day, threat) * factor;
            double night = PerimeterSystem.ContactChance(s, Core.Timing.DayPhase.Night, threat) * factor;
            bool peak, horde;
            row.IntelText = ThreatPanel.SectorMark(intel, s, out peak, out horde);
            row.UnderPeak = peak;
            row.UnderHorde = horde;
            row.ThreatText = "AMENAZA " + s.Sector.ThreatLevel.ToString("0.0#", CultureInfo.InvariantCulture) + " · CONTACTO PREVISTO CADA " + Every(day) + " DE DÍA, " + Every(night) + " DE NOCHE";
            int disabled = 0;
            for (int k = 0; k < s.Positions.Count; k++) if (s.Positions[k].Disabled) disabled++;
            row.Disabled = disabled;
            int vacancies = GarrisonState.Vacancies(s), unmanned = 0;
            for (int k = 0; k < s.Approaches.Count; k++) if (s.Approaches[k].Manned == 0) unmanned++;
            row.GarrisonText = "GUARNICIÓN " + s.Squads.Count + "/" + d.GarrisonSlots + " ESCUADRAS · " + s.Manned + " DE " + s.Establishment + " HOMBRES EN POSICIÓN"
                + (vacancies > 0 ? " · " + vacancies + (vacancies == 1 ? " PLAZA SIN CUBRIR" : " PLAZAS SIN CUBRIR") : string.Empty)
                + (unmanned > 0 ? " · " + unmanned + (unmanned == 1 ? " ACCESO SIN GUARNECER" : " ACCESOS SIN GUARNECER") : string.Empty);
            row.Undermanned = vacancies > 0 || unmanned > 0;
            int scarce = 0, dry = 0;
            for (int k = 0; k < s.Squads.Count; k++)
            {
                Squad q = s.Squads[k];
                if (q.Status != SquadStatus.Posted) continue;
                if (q.Ammo == AmmoStatus.Scarce) scarce++;
                else if (q.Ammo == AmmoStatus.Dry) dry++;
            }

            row.AmmoText = scarce + dry == 0
                ? string.Empty
                : "MUNICIÓN: " + (dry > 0 ? dry + " SIN MUNICIÓN" : string.Empty) + (dry > 0 && scarce > 0 ? " · " : string.Empty) + (scarce > 0 ? scarce + (scarce == 1 ? " ESCASA" : " ESCASAS") : string.Empty);
            row.AmmoAlert = dry > 0;
        }

        private static void BindEndurance(PerimeterSectorRow row, SectorEndurance e, EnduranceState state)
        {
            if (e == null || !e.Tracked)
            {
                row.EnduranceText = string.Empty;
                row.Endurance = EnduranceLevel.Sustained;
                return;
            }

            row.Endurance = e.Level;
            row.EnduranceText = "TRC " + EnduranceState.Duration(e.Hours) + " · " + state.Label(e.Level);
        }

        private static void BindFire(PerimeterSectorRow row, SectorFires f, FireSupportState state)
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

            row.FireText = FireSupportState.Label(f.Level) + (on != null ? " · " + on.Definition.Short : string.Empty);
        }

        private static void BindFatigue(PerimeterSectorRow row, FrontSector s, FatigueState state)
        {
            Squad worst = state != null && !s.Fallen ? FatigueState.Worst(s) : null;
            row.FatigueLevel = worst != null ? worst.FatigueLevel : FatigueLevel.Rested;
            row.FatigueText = worst != null && worst.FatigueLevel >= FatigueLevel.Tired ? state.LevelName(worst) + " " + FatigueState.Points(worst.Fatigue) : string.Empty;
        }

        private static void BindHold(PerimeterSectorRow row, SectorHold h, StrategicState state)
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
            string text = (g != null ? g.Name : h.Grade.ToString()) + " " + StrategicState.Percent(h.Factor);
            if (h.Effective != ExploitationLevel.Normal) text += " · " + state.Def(h.Effective)?.Name;
            else if (h.Exploitation != ExploitationLevel.Normal) text += " · " + state.Def(h.Exploitation)?.Name + " SUSPENDIDA";
            row.HoldText = text;
        }

        private static string StrategicLine(StrategicState state)
        {
            int n = state.Sectors.Count, consolidated = state.CountGrade(HoldGrade.Consolidated);
            var sb = new StringBuilder("SECTORES SOSTENIDOS: ", 200);
            sb.Append(state.CountHeld()).Append(" DE ").Append(n);
            if (consolidated > 0) sb.Append(" · ").Append(consolidated).Append(consolidated == 1 ? " CONSOLIDADO" : " CONSOLIDADOS");
            sb.Append(" · BONIFICACIÓN MEDIA ").Append(StrategicState.Percent(state.MeanFactor()));
            string delivered = state.DeliveredText();
            if (delivered.Length > 0) sb.Append(" · ").Append(delivered).Append(" ENTREGADOS");
            if (state.Saved > 0) sb.Append(" · ").Append(state.Saved).Append(state.Saved == 1 ? " VIDA SALVADA" : " VIDAS SALVADAS");
            return sb.ToString();
        }

        private static string FatigueLine(FatigueState state)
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

            var sb = new StringBuilder("FATIGA: ", 160);
            sb.Append(good).Append(good == 1 ? " OPERATIVA O MEJOR · " : " OPERATIVAS O MEJOR · ").Append(tired).Append(tired == 1 ? " CANSADA · " : " CANSADAS · ").Append(exhausted)
                .Append(exhausted == 1 ? " AGOTADA O PEOR · " : " AGOTADAS O PEOR · ").Append(resting).Append(" EN DESCANSO");
            if (worst != null) sb.Append(" · PEOR ").Append(worst.Sector.Callsign).Append(' ').Append(FatigueState.Points(worst.Fatigue));
            sb.Append(" · ROTACIÓN EN ").Append(auto).Append(auto == 1 ? " SECTOR" : " SECTORES");
            return sb.ToString();
        }

        private static string Fires(FireSupportState state)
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

            var sb = new StringBuilder("APOYO DE FUEGOS: ");
            sb.Append(tubes).Append(tubes == 1 ? " PIEZA EN " : " PIEZAS EN ").Append(units).Append(units == 1 ? " SECCIÓN, " : " SECCIONES, ").Append(rounds).Append(" GRANADAS · ")
                .Append(state.Missions.Count).Append(state.Missions.Count == 1 ? " MISIÓN EN CURSO" : " MISIONES EN CURSO");
            if (worst != null) sb.Append(" · ").Append(FireSupportState.Label(worst.Level)).Append(" EN ").Append(worst.Front.Callsign);
            sb.Append(state.Automatic ? " · PLAN AUTOMÁTICO" : " · A ORDEN DEL MANDO");
            return sb.ToString();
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
        private static string Combat(EnduranceState state)
        {
            var levels = new int[5];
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

            if (tracked == 0) return "TIEMPO RESTANTE DE COMBATE: SIN ESCUADRAS EN POSICIÓN";
            var sb = new StringBuilder("TIEMPO RESTANTE DE COMBATE:");
            int parts = 0;
            for (int l = 0; l < levels.Length; l++)
            {
                if (levels[l] == 0) continue;
                sb.Append(parts++ == 0 ? " " : " · ").Append(levels[l]).Append(' ').Append(state.Label((EnduranceLevel)l));
            }

            if (least != null && !double.IsInfinity(least.Hours)) sb.Append(" · MENOR TIEMPO ").Append(least.Front.Callsign).Append(' ').Append(EnduranceState.Duration(least.Hours));
            return sb.ToString();
        }

        private static void BindStatus(PerimeterSectorRow row, SectorIntegrity s, SectorIntegrityState state, RecoveryState recovery)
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
                row.StatusLine = s.FallText.Length > 0 ? s.FallText.Substring(0, Math.Max(0, s.FallText.IndexOf('.'))) : row.StatusLabel;
                SectorInfestation inf = recovery != null && recovery.Configured ? recovery.Of(s.Front) : null;
                if (inf != null && inf.Active)
                {
                    RecaptureOperation op = recovery.OperationIn(s.Front);
                    row.StatusLine += " · " + RecoveryState.Count(inf.Infected) + " INFECTADOS EN EL INTERIOR · "
                        + (op != null ? "RECAPTURA: " + RecoveryState.PhaseText(op.Phase) : "SIN OPERACIÓN DE RECAPTURA");
                }

                row.FlankText = "SECTOR CAÍDO: FLANCOS DE " + s.Front.Left.Callsign + " Y " + s.Front.Right.Callsign + " EXPUESTOS";
                return;
            }

            row.StatusLine = "INTEGRIDAD " + SectorIntegrityState.IndexPercent(s.Index) + " · CONTROL " + SectorIntegrityState.Points(s.Control);
            SectorInfestation held = recovery != null && recovery.Configured ? recovery.Of(s.Front) : null;
            if (held != null && held.Consolidating(state.Minute)) row.StatusLine += " · EN CONSOLIDACIÓN";
        }

        private void BindDetail(GameManager game, PerimeterState state, EconomyState economy, FrontSector s)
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
                row.Title = a.Name + " · " + KindLabel(d.Kind) + (d.Flank < 0 ? " · FLANCO IZQUIERDO" : d.Flank > 0 ? " · FLANCO DERECHO" : string.Empty);
                row.SpecText = "ANCHO " + Thousands(d.WidthM) + " M · EXPOSICIÓN " + PerimeterState.Percent(d.Exposure) + " · CUBIERTA PARA EL ENEMIGO " + PerimeterState.Percent(d.Cover);
                row.ValuesText = "FUEGO " + PerimeterState.Percent(a.Fire) + " (ESCUADRAS " + PerimeterState.Percent(a.SquadFire) + ", PROTECCIÓN " + PerimeterState.Percent(a.Defense)
                    + ") · CONTRA MASAS " + PerimeterState.Percent(a.MassFire) + " · CONTRA ACORAZADOS " + PerimeterState.Percent(a.ArmorFire) + " · OBSTÁCULO " + PerimeterState.Percent(a.Obstacle) + " · VIGILANCIA " + PerimeterState.Percent(a.Watch)
                    + " DÍA / " + PerimeterState.Percent(a.NightWatch) + " NOCHE" + (a.Lighting > 0 ? " · ILUMINACIÓN " + PerimeterState.Percent(a.Lighting) : " · SIN ILUMINACIÓN");
                row.Unmanned = a.Manned == 0;
                var post = new StringBuilder();
                for (int k = 0; k < a.Squads.Count; k++)
                {
                    post.Append(k == 0 ? "GUARNECIDO POR " : ", ").Append(a.Squads[k].Callsign);
                    if (a.Squads[k].Status != SquadStatus.Posted) post.Append(" (EN MARCHA)");
                }

                if (post.Length == 0) post.Append("SIN GUARNECER");
                post.Append(" · ").Append(a.Manned).Append(a.Manned == 1 ? " HOMBRE EN POSICIÓN" : " HOMBRES EN POSICIÓN");
                if (s.IndirectFire > 0) post.Append(" · APOYO DE MORTERO ").Append(PerimeterState.Percent(s.IndirectFire));
                row.GarrisonText = post.ToString();
                row.Strength = a.Strength;
                row.Weakest = a == s.Weakest;
                row.FlankExposed = a.FlankExposed;
                row.Breached = a.Fire < PerimeterSystem.Unmanned && a.Obstacle < PerimeterSystem.Unmanned;
                row.StrengthText = "SOLIDEZ " + PerimeterState.Percent(a.Strength) + (row.Breached ? (row.Unmanned ? " · SIN DEFENSA: ACCESO SIN GUARNECER" : " · SIN DEFENSA: SIN POSICIONES EN SERVICIO") : string.Empty)
                    + " · CONTACTOS " + a.Contacts
                    + (a.Contacts > 0 ? " (" + a.CloseContacts + " A CORTA DISTANCIA)" : string.Empty) + (a.FlankExposed ? " · FLANCO EXPUESTO: MÁS PRESIÓN" : string.Empty);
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
                row.SpecText = KindLabel(d.Kind) + " · " + RoleLabel(p.Role) + " · " + p.Approach.Name + " · VALOR " + PerimeterState.Percent(d.Rating);
                row.Built = p.Built;
                row.Disabled = p.Disabled;
                row.Condition = p.Condition;
                row.StateText = !p.Built
                    ? "SIN CONSTRUIR"
                    : p.Disabled
                        ? "INUTILIZADA · INTEGRIDAD 0/" + Thousands(p.MaxIntegrity)
                        : "INTEGRIDAD " + Thousands(p.Integrity) + "/" + Thousands(p.MaxIntegrity) + " (" + PerimeterState.Percent(p.Condition) + ")";
                row.CostText = p.Built ? string.Empty : "MATERIAL: " + d.Cost.Describe(economy.Catalog) + " · " + OrderFortificationCommand.Hours(d.BuildHours * 60) + " DE TRABAJO";
                FortificationJob job = p.Job;
                row.HasJob = job != null;
                row.JobId = job != null ? job.Id : 0;
                row.Working = job != null && job.Working;
                row.InTransit = job != null && job.InTransit;
                row.JobFraction = job != null ? job.Fraction : 0;
                row.JobText = job == null ? string.Empty : JobText(s, job);
                row.CanCancel = running && job != null;

                string block = string.Empty;
                if (!running) block = "SIMULACIÓN DETENIDA";
                else if (d.Unlock.Length > 0 && (unlocks == null || !unlocks.IsUnlocked(d.Unlock))) block = "REQUIERE AUTORIZACIÓN";
                else if (!p.Built && job != null) block = "CONSTRUCCIÓN YA ORDENADA";
                else if (!p.Built && !economy.Base.CanAfford(d.Cost)) block = "FALTA EN BASE CENTRAL: " + OrderFortificationCommand.MissingText(economy, d.Cost);
                else if (p.Built && job == null && p.Condition >= 1 - 1e-9) block = "POSICIÓN INTACTA";
                else if (p.Built && job != null && s.Jobs.Count > 0 && s.Jobs[0] == job) block = "YA ES LA PRIMERA OBRA DEL SECTOR";
                row.OrderBlock = block;
                row.CanOrder = block.Length == 0;
                row.OrderLabel = !p.Built ? "CONSTRUIR" : job != null ? "PRIORIZAR" : "REPARAR";
            }
        }

        private static string JobText(FrontSector s, FortificationJob job)
        {
            int index = 0;
            for (int k = 0; k < s.Jobs.Count; k++) if (s.Jobs[k] == job) index = k;
            string auto = job.Auto ? " (AUTOMÁTICA)" : string.Empty;
            if (job.Kind == FortificationJobKind.Build)
            {
                if (job.InTransit) return "CONSTRUCCIÓN: MATERIAL EN CAMINO, LLEGA EN " + OrderFortificationCommand.Hours(job.TransitMinutes);
                if (!job.Working) return "CONSTRUCCIÓN AL " + PerimeterState.Percent(job.Fraction) + " · EN COLA (" + (index + 1) + "ª OBRA DEL SECTOR)";
                return "CONSTRUCCIÓN AL " + PerimeterState.Percent(job.Fraction) + " · RESTAN " + OrderFortificationCommand.Hours(Math.Max(0, job.Total - job.Progress)) + " DE TRABAJO";
            }

            return job.Working
                ? "REPARACIÓN EN CURSO" + auto + " · RESTAN " + Thousands(Math.Max(0, job.Position.MaxIntegrity - job.Position.Integrity)) + " PUNTOS"
                : "REPARACIÓN EN COLA" + auto + " (" + (index + 1) + "ª OBRA DEL SECTOR)";
        }

        private void BindContacts(PerimeterState state)
        {
            _contacts.Clear();
            _contactClose.Clear();
            for (int i = 0; i < state.RecentContacts.Count && i < ContactLines; i++)
            {
                PerimeterContact c = state.RecentContacts[i];
                string what = c.What.Length > 0 ? c.What : (c.Size >= PerimeterSystem.MassSize ? "MASA DE " : "GRUPO DE ") + c.Size + " INFECTADOS";
                _contacts.Add("HACE " + Ago(state.Minute - c.Minute) + " · " + c.Sector + " · " + c.Approach + (c.Wave > 0 ? " · HORDA, OLEADA " + c.Wave : string.Empty) + " · " + what
                    + (c.Close ? " · CORTA DISTANCIA" : " · DETECTADO A DISTANCIA") + " · " + c.Damage + (c.Losses.Length > 0 ? " · BAJAS: " + c.Losses : string.Empty));
                _contactClose.Add(c.Close);
            }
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

        private static string Every(double chancePerMinute)
        {
            if (chancePerMinute <= 1e-12) return "—";
            double hours = 1 / chancePerMinute / 60;
            return hours.ToString(hours < 10 ? "0.0" : "0", CultureInfo.InvariantCulture) + " H";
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
