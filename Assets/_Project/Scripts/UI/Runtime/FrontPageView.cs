using System;
using System.Collections.Generic;
using Retaguardia.Combat.Ammunition;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Threat;
using Retaguardia.Data.Definitions;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Presentation;
using UnityEngine.UIElements;

namespace Retaguardia.UI
{
    /// <summary>Órdenes de la pestaña FRENTE (las conecta el anfitrión).</summary>
    internal sealed class FrontActions
    {
        public Action<PerimeterSectorRow> Select;

        public Action<PerimeterSectorRow, SectorPosture> SetPosture;

        public Action<PerimeterSectorRow> ToggleAuto;

        public Action<PerimeterPositionRow> Order;

        public Action<PerimeterPositionRow> Cancel;

        public Action<GarrisonFormRow> FormSquad;

        public Action<GarrisonSquadRow, string> Redeploy;

        public Action<GarrisonSquadRow> Withdraw;

        public Action Replace;

        public Action ToggleAutoReplace;

        public Action TogglePriority;

        public Action<AlertPlan> SetPlan;

        public Action<RecoveryPlanRow> SelectRecoveryPlan;

        public Action<RecoveryForceRow> AddToForce;

        public Action<RecoveryForceRow> RemoveFromForce;

        public Action SuggestForce;

        public Action OrderRecapture;

        public Action CancelRecapture;

        public Action<FireChoiceRow> SelectFireMission;

        public Action<FireSourceRow> SelectFireSource;

        public Action OrderFireMission;

        public Action<FireMissionRow> CancelFireMission;

        public Action ToggleFirePlan;

        public Action<FatigueSquadRow> RestSquad;

        public Action<FatigueSquadRow> ReturnSquad;

        public Action<FatigueSquadRow> RelieveSquad;

        public Action ToggleRotation;

        public Action<StrategicExploitationRow> SetExploitation;

        /// <summary>Ordena la evacuación del sector seleccionado con el plan de la fila (0.0.54).</summary>
        public Action<EvacuationPlanRow> OrderEvacuation;

        /// <summary>Suspende la evacuación en curso del sector seleccionado.</summary>
        public Action SuspendEvacuation;

        /// <summary>Ordena la misión de reconocimiento de la fila sobre el sector seleccionado (0.0.67).</summary>
        public Action<ReconChoiceRow> OrderRecon;

        /// <summary>Pone o retira la misión de la fila como plan de reconocimiento del sector seleccionado.</summary>
        public Action<ReconChoiceRow> ToggleReconPlan;

        /// <summary>Repliega una misión de reconocimiento en curso.</summary>
        public Action<ReconMissionRow> RecallRecon;

        /// <summary>Delega o retira una competencia en la Jefatura de Operaciones (0.0.55).</summary>
        public Action<OperationsDelegationRow> ToggleDelegation;

        /// <summary>Aprueba una propuesta de la Jefatura de Operaciones.</summary>
        public Action<OperationsProposalRow> ApproveProposal;

        /// <summary>Desestima una propuesta de la Jefatura de Operaciones.</summary>
        public Action<OperationsProposalRow> DeclineProposal;

        /// <summary>Pide el parte inmediato de operaciones.</summary>
        public Action RequestOperationsReport;

        /// <summary>Reabastecimiento urgente del sector de una tarjeta del monitor (0.0.52).</summary>
        public Action<MonitorCard, ResupplyMeans> Resupply;

        /// <summary>Convoyes urgentes a todos los sectores en alerta con palés que pedir.</summary>
        public Action ResupplyAlerted;

        public Action ToggleMonitorSort;

        /// <summary>FICHA TÉCNICA del sector de la tarjeta (0.0.85).</summary>
        public Action<string> Inspect;

        /// <summary>Selecciona el sector de una tarjeta del monitor para el detalle.</summary>
        public Action<MonitorCard> OpenSector;
    }

    /// <summary>
    /// Pestaña FRENTE (0.0.41): a la izquierda, las tarjetas de los seis sectores del perímetro con su
    /// solidez e integridad; a la derecha, el detalle del sector seleccionado: flancos, amenaza,
    /// abastecimiento, contactos y obras; POSTURA de la guarnición y MANTENIMIENTO; accesos con
    /// fuego, obstáculo y vigilancia; posiciones con su integridad y CONSTRUIR / REPARAR / ANULAR;
    /// guarnición del sector (0.0.42): reserva de reemplazos, COBERTURA AUTOMÁTICA, PRIORIDAD, CUBRIR
    /// BAJAS, escuadras con su plantilla por plazas, CAMBIAR PUESTO y REPLEGAR, y FORMAR ESCUADRA;
    /// relación de bajas (0.0.43); inteligencia y amenaza (0.0.44): fase, composición, picos de
    /// actividad y hordas anunciadas o en curso, preaviso, PLAN DE ALERTA, abatidos por clase, registro
    /// de la Sección de Inteligencia y archivo de hordas; parte de situación, contactos recientes y totales.
    /// </summary>
    internal sealed class FrontPageView
    {
        private static readonly SectorPosture[] Postures = { SectorPosture.Normal, SectorPosture.Reinforced, SectorPosture.Maximum };
        private static readonly AlertPlan[] Plans = { AlertPlan.Off, AlertPlan.Reinforced, AlertPlan.Maximum };

        private readonly PerimeterModel _model;
        private readonly HintLine _hints;
        private readonly FrontActions _actions;
        private readonly Label _status;
        private readonly Label _inactive;
        private readonly VisualElement _body;
        private readonly VisualElement _sectorHost;
        private readonly Label _title;
        private readonly Label _spec;
        private readonly Label _solidity;
        private readonly VisualElement _solidityFill;
        private readonly Label _flank;
        private readonly Label _threat;
        private readonly Label _supply;
        private readonly Label _contacts;
        private readonly Label _jobs;
        private readonly Button[] _posture = new Button[3];
        private readonly Label _postureEffects;
        private readonly Button _auto;
        private readonly Label _autoText;
        private readonly VisualElement _approachHost;
        private readonly VisualElement _positionHost;
        private readonly Label _sitrep;
        private readonly VisualElement _contactHost;
        private readonly Label _noContacts;
        private readonly Label _summary;
        private readonly Label _gReserve;
        private readonly Label _gTotals;
        private readonly Label _gReserveMen;
        private readonly Label _registerText;
        private readonly Label _noRegister;
        private readonly VisualElement _registerHost;
        private readonly List<Label> _registerLines = new List<Label>();
        private readonly Button _gAuto;
        private readonly Button _gPriority;
        private readonly Button _gReplace;
        private readonly Label _gAutoText;
        private readonly Label _gPriorityText;
        private readonly Label _gSector;
        private readonly VisualElement _squadHost;
        private readonly VisualElement _formHost;
        private readonly List<SquadBlock> _squads = new List<SquadBlock>();
        private readonly List<FormBlock> _forms = new List<FormBlock>();
        private readonly List<SectorCard> _cards = new List<SectorCard>();
        private readonly List<ApproachBlock> _approaches = new List<ApproachBlock>();
        private readonly List<PositionBlock> _positions = new List<PositionBlock>();
        private readonly List<Label> _contactLines = new List<Label>();
        private readonly Label _statusSummary;
        private readonly VisualElement _stsPanel;
        private readonly Label _sStatus;
        private readonly VisualElement _sIndexFill;
        private readonly VisualElement _sGreenMark;
        private readonly VisualElement _sAmberMark;
        private readonly Label _sThresholds;
        private readonly VisualElement _factorHost;
        private readonly List<FactorBlock> _factorBlocks = new List<FactorBlock>();
        private readonly Label _sControl;
        private readonly VisualElement _sControlFill;
        private readonly Label _sBreach;
        private readonly Label _sHistory;
        private readonly Label _sHours;
        private readonly VisualElement[] _hourCells = new VisualElement[Retaguardia.Combat.Integrity.SectorIntegrityState.Window];
        private readonly Label _sFall;
        private readonly Label _sTotals;
        private readonly VisualElement _rcvPanel;
        private readonly Label _enduranceSummary;
        private readonly Label _fireSummary;
        private readonly FirePanelView _fires;
        private readonly ReconPanelView _recon;
        private readonly FatiguePanelView _fatigue;
        private readonly Label _fatigueSummary;
        private readonly StrategicPanelView _strategic;
        private readonly EvacuationPanelView _evacuation;
        private readonly Label _strategicSummary;
        private readonly VisualElement _trcPanel;
        private readonly Label _tLevel;
        private readonly Label _tHeader;
        private readonly VisualElement _tFill;
        private readonly VisualElement _tTightMark;
        private readonly VisualElement _tLowMark;
        private readonly VisualElement _tCriticalMark;
        private readonly Label _tThresholds;
        private readonly Label _tLimit;
        private readonly Label _tForecast;
        private readonly VisualElement _tCaliberHost;
        private readonly List<EnduranceBlock> _tCalibers = new List<EnduranceBlock>();
        private readonly Label _tSquadHeading;
        private readonly VisualElement _tSquadHost;
        private readonly List<Label> _tSquads = new List<Label>();
        private readonly VisualElement[] _tTrendCells = new VisualElement[Retaguardia.Combat.Endurance.EnduranceState.TrendHours];
        private readonly Label _tTrend;
        private readonly Label _tHistory;
        private readonly Label _tMethod;
        private readonly VisualElement _tFrontHost;
        private readonly List<Label> _tFront = new List<Label>();
        private readonly Label _tFrontText;
        private readonly Label _rInfest;
        private readonly VisualElement _rInfestBar;
        private readonly VisualElement _rInfestFill;
        private readonly VisualElement _rPlanning;
        private readonly VisualElement _rPlanHost;
        private readonly List<Button> _planButtons = new List<Button>();
        private readonly Label _rPlanText;
        private readonly VisualElement _rForceHost;
        private readonly List<ForceBlock> _forceBlocks = new List<ForceBlock>();
        private readonly Label _rForce;
        private readonly VisualElement _rChanceFill;
        private readonly Label _rOdds;
        private readonly Label _rGuide;
        private readonly Label _rCost;
        private readonly Label _rOutcome;
        private readonly Label _rBlock;
        private readonly Button _rOrder;
        private readonly VisualElement _rOperation;
        private readonly Label _rOpText;
        private readonly VisualElement _rProgressFill;
        private readonly Label _rOpForce;
        private readonly Button _rCancel;
        private readonly Label _rConsolidation;
        private readonly Label _rRecovery;
        private readonly VisualElement _rHistoryHost;
        private readonly List<Label> _rHistoryLines = new List<Label>();
        private readonly Label _rTotals;
        private readonly VisualElement _ammoPanel;
        private readonly Label _aStatus;
        private readonly Label _aSource;
        private readonly Label _aTotals;
        private readonly VisualElement _ammoHost;
        private readonly Label _armText;
        private readonly Label _armProfile;
        private readonly VisualElement _armHost;
        private readonly List<ArmamentBlock> _armBlocks = new List<ArmamentBlock>();
        private readonly List<AmmoBlock> _ammoBlocks = new List<AmmoBlock>();
        private readonly VisualElement _intelPanel;
        private readonly Label _iStage;
        private readonly Label _iMix;
        private readonly Label _iNext;
        private readonly Label _iPeak;
        private readonly Label _iHorde;
        private readonly Label _iWarning;
        private readonly Button[] _plans = new Button[3];
        private readonly Label _iPlan;
        private readonly Label _iTotals;
        private readonly Label _iKills;
        private readonly VisualElement _intelHost;
        private readonly Label _noHordes;
        private readonly VisualElement _hordeHost;
        private readonly List<Label> _intelLines = new List<Label>();
        private readonly List<Label> _hordeLines = new List<Label>();
        private int _structure = -1;
        private readonly FrontMonitorView _monitor;
        private readonly Button _modeMonitor;
        private readonly Button _modeDetail;
        private bool _detail;
        private bool _staff;
        private readonly Button _modeStaff;
        private readonly FrontOperationsView _operations;

        public FrontPageView(PerimeterModel model, HintLine hints, FrontActions actions)
        {
            _model = model;
            _hints = hints;
            _actions = actions ?? new FrontActions();
            Root = Ui.Box("front");
            _status = Ui.Text(string.Empty, "front__status");
            hints.Attach(_status, () => "SOLIDEZ: FUEGO PROTEGIDO (60 %) Y OBSTÁCULOS (40 %) DE CADA ACCESO, PONDERADOS POR SU EXPOSICIÓN. UN SECTOR POR DEBAJO DEL "
                + PerimeterState.Percent(PerimeterState.WeakSolidity) + " EXPONE LOS FLANCOS DE SUS VECINOS.");
            Root.Add(_status);
            _statusSummary = Ui.Text(string.Empty, "front__status", "front__status--sectors");
            hints.Attach(_statusSummary, () => "ESTADO DE CADA SECTOR POR SU ÍNDICE DE INTEGRIDAD: SOLIDEZ, POSICIONES, DOTACIÓN, MUNICIÓN Y AUTONOMÍA DEL PUESTO. UN SECTOR CAE AL PERDER EL CONTROL"
                + " DE SU INTERIOR: LAS INFILTRACIONES LO REBAJAN SEGÚN EL ESTADO Y SOLO SE RECUPERA TRAS UNA HORA SIN ELLAS.");
            Root.Add(_statusSummary);
            _enduranceSummary = Ui.Text(string.Empty, "front__status", "front__status--sectors");
            hints.Attach(_enduranceSummary, () => "HORAS DE FUEGO QUE LE QUEDAN A CADA SECTOR AL CONSUMO ACTUAL, CONTANDO LA MUNICIÓN A MANO, EL DEPÓSITO DEL PUESTO Y LO QUE VA EN CAMINO."
                + " LIMITA EL CALIBRE QUE ANTES SE AGOTA.");
            Root.Add(_enduranceSummary);
            _fireSummary = Ui.Text(string.Empty, "front__status", "front__status--sectors");
            hints.Attach(_fireSummary, () => "PIEZAS DE MORTERO DE 81 MM EN POSICIÓN, SUS GRANADAS A MANO Y LAS MISIONES DE FUEGO EN CURSO. CADA SECCIÓN BATE SU SECTOR Y LOS VECINOS.");
            Root.Add(_fireSummary);
            _fatigueSummary = Ui.Text(string.Empty, "front__status", "front__status--sectors");
            hints.Attach(_fatigueSummary, () => "FATIGA DE LAS ESCUADRAS EN POSICIÓN EN TODO EL PERÍMETRO, LAS QUE ESTÁN EN DESCANSO Y LOS SECTORES CON ROTACIÓN AUTOMÁTICA.");
            Root.Add(_fatigueSummary);
            _strategicSummary = Ui.Text(string.Empty, "front__status", "front__status--sectors");
            hints.Attach(_strategicSummary, () => "SECTORES EN NUESTRAS MANOS Y LA BONIFICACIÓN QUE DAN A LA RETAGUARDIA SEGÚN SU GRADO DE SOSTENIMIENTO, SU ESTADO Y SU EXPLOTACIÓN; LA PRODUCCIÓN ENTREGADA Y LAS VIDAS SALVADAS.");
            Root.Add(_strategicSummary);
            _inactive = Ui.Text("SIN ENLACE CON LAS GUARNICIONES DEL PERÍMETRO", "front__note");
            Root.Add(_inactive);

            // 0.0.52: monitor del frente (todas las tarjetas) o detalle del sector seleccionado.
            VisualElement modes = Ui.Box("front__modes");
            _modeMonitor = Ui.Command("MONITOR DEL FRENTE", () => SetDetail(false), "front__button", "front__mode");
            hints.Attach(_modeMonitor, () => "UNA TARJETA POR SECTOR: ESTADO, AMENAZA, RESERVA DE MUNICIÓN POR CALIBRE, ESCUADRAS Y REABASTECIMIENTO URGENTE.");
            modes.Add(_modeMonitor);
            _modeDetail = Ui.Command("DETALLE DEL SECTOR", () => SetDetail(true), "front__button", "front__mode");
            hints.Attach(_modeDetail, () => "POSICIONES, GUARNICIÓN, MUNICIÓN, FUEGOS, FATIGA, RECAPTURA Y SOSTENIMIENTO DEL SECTOR SELECCIONADO.");
            modes.Add(_modeDetail);
            _modeStaff = Ui.Command("JEFATURA DE OPERACIONES", SetStaff, "front__button", "front__mode");
            hints.Attach(_modeStaff, () => "VALORACIÓN Y TENSIÓN DEL FRENTE, COMPETENCIAS DELEGADAS, PROPUESTAS AL MANDO Y PARTE DIARIO DE OPERACIONES.");
            modes.Add(_modeStaff);
            Root.Add(modes);
            _monitor = new FrontMonitorView(_model, hints, _actions) { Opened = _ => SetDetail(true) };
            Root.Add(_monitor.Root);
            _operations = new FrontOperationsView(_model, hints, _actions);
            Root.Add(_operations.Root);

            _body = Ui.Box("front__body");
            Root.Add(_body);
            ScrollView left = Ui.Scroll("front__sectors");
            _sectorHost = left.contentContainer;
            _body.Add(left);

            ScrollView right = Ui.Scroll("front__detail");
            _body.Add(right);
            VisualElement sector;
            VisualElement panel = Ui.Panel("SECTOR", out sector, "front__panel");
            right.Add(panel);
            _title = Ui.Text(string.Empty, "front__title");
            sector.Add(_title);
            _spec = Ui.Text(string.Empty, "front__line");
            sector.Add(_spec);
            _solidity = Ui.Text(string.Empty, "front__solidity");
            hints.Attach(_solidity, () => "INTEGRIDAD: PUNTOS QUE CONSERVAN LAS POSICIONES CONSTRUIDAS. UNA POSICIÓN DAÑADA APORTA EN PROPORCIÓN; INUTILIZADA NO APORTA NADA.");
            sector.Add(_solidity);
            VisualElement bar = Ui.Box("front__bar");
            _solidityFill = Ui.Box("front__fill");
            bar.Add(_solidityFill);
            sector.Add(bar);
            _flank = Ui.Text(string.Empty, "front__flank");
            sector.Add(_flank);
            _threat = Ui.Text(string.Empty, "front__line");
            hints.Attach(_threat, () => "LOS CONTACTOS SON MÁS FRECUENTES Y NUMEROSOS DE NOCHE (×1.8), AL ALBA Y AL ANOCHECER (×1.3) Y CON UN FLANCO EXPUESTO (×1.15).");
            sector.Add(_threat);
            _supply = Ui.Text(string.Empty, "front__line");
            hints.Attach(_supply, () => "AUTONOMÍA DEL PUESTO DEL SECTOR CON SU CONSUMO ACTUAL. LA POSTURA DE LA GUARNICIÓN MULTIPLICA EL CONSUMO.");
            sector.Add(_supply);
            _contacts = Ui.Text(string.Empty, "front__line");
            sector.Add(_contacts);
            _jobs = Ui.Text(string.Empty, "front__line");
            sector.Add(_jobs);

            sector.Add(Ui.Text("POSTURA DE LA GUARNICIÓN", "front__heading"));
            VisualElement postures = Ui.Box("front__postures");
            for (int i = 0; i < Postures.Length; i++)
            {
                SectorPosture posture = Postures[i];
                Button b = Ui.Command(PerimeterState.Label(posture), () =>
                {
                    PerimeterSectorRow row = _model.Selected;
                    if (row != null && row.Posture != posture) _actions.SetPosture?.Invoke(row, posture);
                }, "front__button", "front__posture");
                hints.Attach(b, () => PerimeterState.Label(posture) + ": " + SetSectorPostureCommand.Effects(posture) + ".");
                _posture[i] = b;
                postures.Add(b);
            }

            sector.Add(postures);
            _postureEffects = Ui.Text(string.Empty, "front__note");
            sector.Add(_postureEffects);
            VisualElement auto = Ui.Box("front__postures");
            _auto = Ui.Command(string.Empty, () =>
            {
                PerimeterSectorRow row = _model.Selected;
                if (row != null) _actions.ToggleAuto?.Invoke(row);
            }, "front__button", "front__button--wide");
            hints.Attach(_auto, () => "CON EL MANTENIMIENTO AUTOMÁTICO LOS ZAPADORES ABREN UNA REPARACIÓN EN CUANTO UNA POSICIÓN BAJA DEL "
                + PerimeterState.Percent(PerimeterState.AutoRepairBelow) + ", PRIMERO LAS INUTILIZADAS. SUSPENDIDO, SOLO REPARAN POR ORDEN.");
            auto.Add(_auto);
            _autoText = Ui.Text(string.Empty, "front__note");
            auto.Add(_autoText);
            sector.Add(auto);

            sector.Add(Ui.Text("ACCESOS", "front__heading"));
            _approachHost = Ui.Box("front__rows");
            sector.Add(_approachHost);
            sector.Add(Ui.Text("POSICIONES DE FORTIFICACIÓN", "front__heading"));
            _positionHost = Ui.Box("front__rows");
            sector.Add(_positionHost);

            VisualElement garrison;
            VisualElement garrisonPanel = Ui.Panel("GUARNICIÓN DEL SECTOR", out garrison, "front__panel");
            right.Add(garrisonPanel);
            _gReserve = Ui.Text(string.Empty, "front__line");
            hints.Attach(_gReserve, () => "EL ALTO MANDO ENVÍA LOS REEMPLAZOS A BASE CENTRAL A LAS 0600 HASTA EL TOPE DE LA RESERVA. LOS HERIDOS LEVES VUELVEN A SU ESCUADRA AL RECIBIR EL ALTA; SI SU PLAZA YA SE CUBRIÓ, PASAN A LA RESERVA. LOS GRAVES SON EVACUADOS A RETAGUARDIA.");
            garrison.Add(_gReserve);
            _gReserveMen = Ui.Text(string.Empty, "front__note");
            hints.Attach(_gReserveMen, () => "A LAS PLAZAS DE JEFE, DE TIRADOR Y DE EMPLEO DE CABO VA EL HOMBRE DE MÁS EMPLEO Y EXPERIENCIA DE LA RESERVA; AL RESTO, LOS SOLDADOS. LOS NOVATOS RINDEN UN 10 % MENOS Y LOS VETERANOS UN 10 % MÁS.");
            garrison.Add(_gReserveMen);
            _gTotals = Ui.Text(string.Empty, "front__note");
            garrison.Add(_gTotals);
            VisualElement policy = Ui.Box("front__postures");
            _gAuto = Ui.Command(string.Empty, () => _actions.ToggleAutoReplace?.Invoke(), "front__button", "front__button--wide");
            hints.Attach(_gAuto, () => "CON LA COBERTURA AUTOMÁTICA, CADA " + GarrisonState.AllocateEvery + " MIN LA RESERVA CUBRE LAS PLAZAS VACANTES DE TODO EL PERÍMETRO: TIRADORES, CARGADORES Y JEFES PRIMERO. SUSPENDIDA, LA RESERVA QUEDA RETENIDA PARA FORMAR ESCUADRAS.");
            policy.Add(_gAuto);
            _gPriority = Ui.Command(string.Empty, () => _actions.TogglePriority?.Invoke(), "front__button", "front__button--wide");
            hints.Attach(_gPriority, () => "EL SECTOR PRIORITARIO RECIBE PRIMERO LOS REEMPLAZOS DE CADA NIVEL DE CRITICIDAD.");
            policy.Add(_gPriority);
            _gReplace = Ui.Command("CUBRIR BAJAS", () => _actions.Replace?.Invoke(), "front__button");
            hints.Attach(_gReplace, () => _model.Garrison.CanReplace ? "ENVÍA EN EL ACTO LA RESERVA A LAS PLAZAS VACANTES DE ESTE SECTOR." : _model.Garrison.ReplaceBlock + ".");
            policy.Add(_gReplace);
            garrison.Add(policy);
            _gAutoText = Ui.Text(string.Empty, "front__note");
            garrison.Add(_gAutoText);
            _gPriorityText = Ui.Text(string.Empty, "front__note");
            garrison.Add(_gPriorityText);
            _gSector = Ui.Text(string.Empty, "front__solidity");
            garrison.Add(_gSector);
            garrison.Add(Ui.Text("ESCUADRAS", "front__heading"));
            _squadHost = Ui.Box("front__rows");
            garrison.Add(_squadHost);
            garrison.Add(Ui.Text("FORMAR ESCUADRA", "front__heading"));
            _formHost = Ui.Box("front__rows");
            garrison.Add(_formHost);

            VisualElement sts;
            _stsPanel = Ui.Panel("ESTADO DEL SECTOR", out sts, "front__panel");
            right.Add(_stsPanel);
            _sStatus = Ui.Text(string.Empty, "front__title");
            hints.Attach(_sStatus, () => "VERDE, ÁMBAR O ROJO SEGÚN EL ÍNDICE DE INTEGRIDAD, CON MARGEN PARA VOLVER A UN ESTADO MEJOR. EL ESTADO FIJA LO QUE CUESTA CADA INFECTADO QUE SE INFILTRA"
                + " Y LO DEPRISA QUE SE RECUPERA EL CONTROL DEL INTERIOR.");
            sts.Add(_sStatus);
            VisualElement indexBar = Ui.Box("front__bar", "front__bar--index");
            _sIndexFill = Ui.Box("front__fill", "front__fill--index");
            indexBar.Add(_sIndexFill);
            _sAmberMark = Ui.Box("front__mark", "front__mark--amber");
            indexBar.Add(_sAmberMark);
            _sGreenMark = Ui.Box("front__mark", "front__mark--green");
            indexBar.Add(_sGreenMark);
            sts.Add(indexBar);
            _sThresholds = Ui.Text(string.Empty, "front__note");
            sts.Add(_sThresholds);
            sts.Add(Ui.Text("FACTORES DEL ÍNDICE", "front__heading"));
            _factorHost = Ui.Box("front__rows");
            sts.Add(_factorHost);
            sts.Add(Ui.Text("CONTROL DEL INTERIOR", "front__heading"));
            VisualElement controlBar = Ui.Box("front__bar");
            _sControlFill = Ui.Box("front__fill", "front__fill--control");
            controlBar.Add(_sControlFill);
            sts.Add(controlBar);
            _sControl = Ui.Text(string.Empty, "front__state");
            hints.Attach(_sControl, () => "CON EL CONTROL DEL INTERIOR A CERO EL SECTOR CAE: LA GUARNICIÓN SE REPLIEGA BAJO PRESIÓN Y ABANDONA SUS ARMAS DE DOTACIÓN, LAS POSICIONES QUEDAN ARRASADAS"
                + " Y EL DEPÓSITO DEL PUESTO SE PIERDE.");
            sts.Add(_sControl);
            _sBreach = Ui.Text(string.Empty, "front__note");
            sts.Add(_sBreach);
            _sHistory = Ui.Text(string.Empty, "front__note");
            sts.Add(_sHistory);
            VisualElement hours = Ui.Box("front__hours");
            for (int i = 0; i < _hourCells.Length; i++)
            {
                _hourCells[i] = Ui.Box("front__hour");
                hours.Add(_hourCells[i]);
            }

            sts.Add(hours);
            _sHours = Ui.Text(string.Empty, "front__note");
            sts.Add(_sHours);
            _sFall = Ui.Text(string.Empty, "front__note");
            sts.Add(_sFall);
            _sTotals = Ui.Text(string.Empty, "front__note");
            sts.Add(_sTotals);

            // Tiempo restante de combate (0.0.48).
            VisualElement trc;
            _trcPanel = Ui.Panel("TIEMPO RESTANTE DE COMBATE", out trc, "front__panel", "front__panel--endurance");
            right.Add(_trcPanel);
            _tLevel = Ui.Text(string.Empty, "front__title");
            hints.Attach(_tLevel, () => "HORAS DE FUEGO AL CONSUMO DE LAS ÚLTIMAS 3 H, Y COMO MÍNIMO AL FUEGO DE POSICIÓN DE LAS ESCUADRAS, CONTANDO LA MUNICIÓN A MANO, LA DEL DEPÓSITO DEL PUESTO"
                + " Y LA QUE VA EN CAMINO A SU HORA DE LLEGADA. UNA ORDEN PERMANENTE DE PALÉS A UN PUESTO PUEDE DISPARAR POR ESTE TIEMPO.");
            trc.Add(_tLevel);
            _tHeader = Ui.Text(string.Empty, "front__note");
            trc.Add(_tHeader);
            VisualElement trcBar = Ui.Box("front__bar", "front__bar--index");
            _tFill = Ui.Box("front__fill", "front__fill--endurance");
            trcBar.Add(_tFill);
            _tCriticalMark = Ui.Box("front__mark", "front__mark--red");
            trcBar.Add(_tCriticalMark);
            _tLowMark = Ui.Box("front__mark", "front__mark--amber");
            trcBar.Add(_tLowMark);
            _tTightMark = Ui.Box("front__mark", "front__mark--green");
            trcBar.Add(_tTightMark);
            trc.Add(trcBar);
            _tThresholds = Ui.Text(string.Empty, "front__note");
            trc.Add(_tThresholds);
            _tLimit = Ui.Text(string.Empty, "front__state");
            trc.Add(_tLimit);
            _tForecast = Ui.Text(string.Empty, "front__note");
            hints.Attach(_tForecast, () => "LA PREVISIÓN APLICA EL PERFIL HORARIO DE FUEGO DE LAS ÚLTIMAS 24 H: LAS HORAS DE MÁS CONSUMO, COMO LA NOCHE, ADELANTAN EL AGOTAMIENTO.");
            trc.Add(_tForecast);
            trc.Add(Ui.Text("CALIBRES", "front__heading"));
            _tCaliberHost = Ui.Box("front__rows");
            trc.Add(_tCaliberHost);
            _tSquadHeading = Ui.Text("FUEGO A MANO DE LAS ESCUADRAS", "front__heading");
            trc.Add(_tSquadHeading);
            _tSquadHost = Ui.Box("front__contacts");
            trc.Add(_tSquadHost);
            trc.Add(Ui.Text("ÚLTIMAS 24 H", "front__heading"));
            VisualElement trend = Ui.Box("front__hours");
            for (int i = 0; i < _tTrendCells.Length; i++)
            {
                _tTrendCells[i] = Ui.Box("front__hour");
                trend.Add(_tTrendCells[i]);
            }

            trc.Add(trend);
            _tTrend = Ui.Text(string.Empty, "front__note");
            trc.Add(_tTrend);
            _tHistory = Ui.Text(string.Empty, "front__note");
            trc.Add(_tHistory);
            trc.Add(Ui.Text("FRENTE", "front__heading"));
            _tFrontHost = Ui.Box("front__contacts");
            trc.Add(_tFrontHost);
            _tFrontText = Ui.Text(string.Empty, "front__note");
            trc.Add(_tFrontText);
            _tMethod = Ui.Text(string.Empty, "front__note");
            trc.Add(_tMethod);

            // Apoyo de fuegos (0.0.49).
            _fires = new FirePanelView(_model, hints, _actions);
            right.Add(_fires.Root);

            // Sección de Reconocimiento (0.0.67).
            _recon = new ReconPanelView(_model, hints, _actions);
            right.Add(_recon.Root);

            // Fatiga y rotación (0.0.50).
            _fatigue = new FatiguePanelView(_model, hints, _actions);
            right.Add(_fatigue.Root);

            // Sector sostenido y bonificaciones estratégicas (0.0.51).
            _strategic = new StrategicPanelView(_model, hints, _actions);
            right.Add(_strategic.Root);

            // Evacuación del sector (0.0.54).
            _evacuation = new EvacuationPanelView(_model, hints, _actions);
            right.Add(_evacuation.Root);

            // Recaptura del sector (0.0.47).
            VisualElement rcv;
            _rcvPanel = Ui.Panel("RECAPTURA DEL SECTOR", out rcv, "front__panel", "front__panel--recovery");
            right.Add(_rcvPanel);
            _rInfest = Ui.Text(string.Empty, "front__title");
            hints.Attach(_rInfest, () => "UN SECTOR CAÍDO SE INFESTA: CADA HORA ENTRAN INFECTADOS SEGÚN LA AMENAZA, LA FASE DE LA CAMPAÑA Y LA HORA DEL DÍA, HASTA UN TOPE. CUANTO MÁS SE TARDA,"
                + " MÁS FUERZA EXIGE LA RECAPTURA. DURANTE EL ASALTO NO ENTRA NADIE MÁS.");
            rcv.Add(_rInfest);
            _rInfestBar = Ui.Box("front__bar");
            _rInfestFill = Ui.Box("front__fill", "front__fill--infest");
            _rInfestBar.Add(_rInfestFill);
            rcv.Add(_rInfestBar);
            _rConsolidation = Ui.Text(string.Empty, "front__state");
            hints.Attach(_rConsolidation, () => "TRAS LA RECAPTURA, LA FUERZA LIMPIA Y ASEGURA EL INTERIOR: EL CONTROL SUBE CADA HORA AUNQUE HAYA INFILTRACIONES RECIENTES.");
            rcv.Add(_rConsolidation);

            _rPlanning = Ui.Box("front__rows");
            _rPlanning.Add(Ui.Text("PLAN DE RECAPTURA", "front__heading"));
            _rPlanHost = Ui.Box("front__buttons");
            _rPlanning.Add(_rPlanHost);
            _rPlanText = Ui.Text(string.Empty, "front__note");
            _rPlanning.Add(_rPlanText);
            VisualElement forceHead = Ui.Box("front__head");
            forceHead.Add(Ui.Text("FUERZA DE RECAPTURA", "front__heading"));
            Button suggest = Ui.Command("FUERZA PROPUESTA", () => _actions.SuggestForce?.Invoke(), "front__button");
            hints.Attach(suggest, () => "LA MENOR FUERZA QUE ALCANZA EL " + PerimeterState.Percent(RecoveryPanel.SuggestedChance) + " DE ÉXITO CON LA INFESTACIÓN PREVISTA AL ASALTO,"
                + " DENTRO DE LAS PLAZAS DEL SECTOR Y DE LA RESERVA.");
            forceHead.Add(suggest);
            _rPlanning.Add(forceHead);
            _rForceHost = Ui.Box("front__rows");
            _rPlanning.Add(_rForceHost);
            _rForce = Ui.Text(string.Empty, "front__state");
            _rPlanning.Add(_rForce);
            VisualElement chanceBar = Ui.Box("front__bar");
            _rChanceFill = Ui.Box("front__fill", "front__fill--chance");
            chanceBar.Add(_rChanceFill);
            _rPlanning.Add(chanceBar);
            _rOdds = Ui.Text(string.Empty, "front__state");
            hints.Attach(_rOdds, () => "RELACIÓN DE FUERZAS: INFECTADOS QUE BATE LA FUERZA ENTRE LOS QUE OCUPAN EL SECTOR AL ASALTO. LA FORTUNA DEL COMBATE LA APARTA HASTA LA DISPERSIÓN DEL PLAN:"
                + " CON UNA RELACIÓN ALTA EL ÉXITO ES SEGURO; CON UNA BAJA, EL RECHAZO.");
            _rPlanning.Add(_rOdds);
            _rGuide = Ui.Text(string.Empty, "front__note");
            _rPlanning.Add(_rGuide);
            _rCost = Ui.Text(string.Empty, "front__note");
            _rPlanning.Add(_rCost);
            _rOutcome = Ui.Text(string.Empty, "front__note");
            _rPlanning.Add(_rOutcome);
            VisualElement orderRow = Ui.Box("front__head");
            _rBlock = Ui.Text(string.Empty, "front__note");
            orderRow.Add(_rBlock);
            _rOrder = Ui.Command("ORDENAR RECAPTURA", () =>
            {
                if (_model.Recovery.CanOrder) _actions.OrderRecapture?.Invoke();
            }, "front__button", "front__button--wide");
            hints.Attach(_rOrder, () => _model.Recovery.CanOrder
                ? "FORMA LA FUERZA CON HOMBRES DE LA RESERVA Y MATERIAL DE BASE CENTRAL: SE ALISTA, MARCHA AL SECTOR Y ASALTA. " + _model.Recovery.OddsText + "."
                : _model.Recovery.OrderBlock + ".");
            orderRow.Add(_rOrder);
            _rPlanning.Add(orderRow);
            rcv.Add(_rPlanning);

            _rOperation = Ui.Box("front__rows");
            _rOperation.Add(Ui.Text("OPERACIÓN EN CURSO", "front__heading"));
            _rOpText = Ui.Text(string.Empty, "front__state");
            _rOperation.Add(_rOpText);
            VisualElement progressBar = Ui.Box("front__bar");
            _rProgressFill = Ui.Box("front__fill", "front__fill--chance");
            progressBar.Add(_rProgressFill);
            _rOperation.Add(progressBar);
            _rOpForce = Ui.Text(string.Empty, "front__note");
            _rOperation.Add(_rOpForce);
            _rCancel = Ui.Command("SUSPENDER", () =>
            {
                if (_model.Recovery.CanCancel) _actions.CancelRecapture?.Invoke();
            }, "front__button");
            hints.Attach(_rCancel, () => _model.Recovery.CanCancel
                ? "EN ALISTAMIENTO, LA FUERZA SE DISUELVE Y TODO EL MATERIAL VUELVE AL PARQUE. EN MARCHA, DA LA VUELTA CON SUS ARMAS: EL MATERIAL DEL PLAN SE DA POR CONSUMIDO."
                : _model.Recovery.CancelBlock + ".");
            _rOperation.Add(_rCancel);
            rcv.Add(_rOperation);

            _rRecovery = Ui.Text(string.Empty, "front__note");
            rcv.Add(_rRecovery);
            rcv.Add(Ui.Text("OPERACIONES DE RECAPTURA", "front__heading"));
            _rHistoryHost = Ui.Box("front__contacts");
            rcv.Add(_rHistoryHost);
            _rTotals = Ui.Text(string.Empty, "front__note");
            rcv.Add(_rTotals);

            VisualElement register;
            VisualElement ammo;
            _ammoPanel = Ui.Panel("MUNICIÓN DEL SECTOR", out ammo, "front__panel");
            right.Add(_ammoPanel);
            _aStatus = Ui.Text(string.Empty, "front__title");
            hints.Attach(_aStatus, () => "CON MENOS DE LA CUARTA PARTE DE SU DOTACIÓN UNA ESCUADRA RACIONA EL FUEGO (" + PerimeterState.Percent(Squad.Rationed)
                + "). SIN MUNICIÓN DEL ARMA PRINCIPAL, LAS DOTACIONES DE ARMA SIGUEN CON SUS ARMAS CORTAS Y LOS FUSILEROS SE QUEDAN SIN FUEGO.");
            ammo.Add(_aStatus);
            _aSource = Ui.Text(string.Empty, "front__note");
            hints.Attach(_aSource, () => "CADA ESCUADRA REPONE SU DOTACIÓN A MANO POR CAJAS ENTERAS. LAS CAJAS QUE RETIRAN DEL DEPÓSITO DEL PUESTO SE DESCUENTAN DE SU ASIGNACIÓN DIARIA:"
                + " EL PUESTO GASTA LO MAYOR ENTRE LA ASIGNACIÓN Y EL FUEGO REAL. LA MUNICIÓN DE LAS ARMAS SIN ASIGNACIÓN LA LLEVA EL CONVOY SEGÚN EL GASTO MEDIDO.");
            ammo.Add(_aSource);
            _ammoHost = Ui.Box("front__contacts");
            ammo.Add(_ammoHost);
            _aTotals = Ui.Text(string.Empty, "front__note");
            ammo.Add(_aTotals);
            ammo.Add(Ui.Text("RENDIMIENTO POR CALIBRE", "front__heading"));
            _armText = Ui.Text(string.Empty, "front__note");
            hints.Attach(_armText, () => "(R) MEJOR RENDIMIENTO: MÁS FUEGO POR INFECTADO POR CADA MINUTO DE MÁQUINA, ENTRE LAS ARMAS QUE AÑADEN AL MENOS UN "
                + PerimeterState.Percent(ArmamentAppraisal.MinGain) + " DE FUEGO. (P) MÁS FUEGO POR PUESTO DE GUARNICIÓN: EL MORTERO BATE TODOS LOS ACCESOS DEL SECTOR DESDE UN PUESTO;"
                + " CUENTA SI SU RENDIMIENTO LLEGA A LA MITAD DEL MEJOR.");
            ammo.Add(_armText);
            _armProfile = Ui.Text(string.Empty, "front__note");
            ammo.Add(_armProfile);
            _armHost = Ui.Box("front__contacts");
            ammo.Add(_armHost);

            VisualElement registerPanel = Ui.Panel("RELACIÓN DE BAJAS", out register, "front__panel");
            right.Add(registerPanel);
            _registerText = Ui.Text(string.Empty, "front__line");
            hints.Attach(_registerText, () => "CADA BAJA QUEDA ASENTADA CON SU FILIACIÓN, PLAZA, ESCUADRA, LUGAR Y GRUPO FECHA-HORA. LA JEFATURA DE PERSONAL DA LA RELACIÓN DE LAS ÚLTIMAS 24 H A LAS 0600 Y LA JUNTA DE ASCENSOS SE REÚNE A LAS 1800.");
            register.Add(_registerText);
            _noRegister = Ui.Text("SIN BAJAS DESDE EL ENLACE", "front__note");
            register.Add(_noRegister);
            _registerHost = Ui.Box("front__contacts");
            register.Add(_registerHost);

            VisualElement intel;
            _intelPanel = Ui.Panel("INTELIGENCIA Y AMENAZA", out intel, "front__panel");
            right.Add(_intelPanel);
            _iStage = Ui.Text(string.Empty, "front__title");
            hints.Attach(_iStage, () => "LA AMENAZA PROGRESA POR FASES SEGÚN LOS DÍAS DE CAMPAÑA: CADA FASE MULTIPLICA LA FRECUENCIA DE LOS CONTACTOS, CAMBIA LA COMPOSICIÓN DE LOS GRUPOS Y FIJA PICOS Y HORDAS.");
            intel.Add(_iStage);
            _iMix = Ui.Text(string.Empty, "front__line");
            hints.Attach(_iMix, () => "CORREDORES: MÁS DIFÍCILES DE DETECTAR Y DE BATIR, MÁS LETALES. MASA: GRUPOS COMPACTOS QUE SE BATEN CON FUEGO CONTRA MASAS Y DESGASTAN LOS OBSTÁCULOS. ACORAZADOS: POCOS, LENTOS Y RESISTENTES; SOLO LOS DETIENE EL FUEGO PESADO Y CONTRACARRO.");
            intel.Add(_iMix);
            _iNext = Ui.Text(string.Empty, "front__note");
            intel.Add(_iNext);
            _iPeak = Ui.Text(string.Empty, "front__line");
            hints.Attach(_iPeak, () => "UN PICO DE ACTIVIDAD MULTIPLICA LOS CONTACTOS DEL SECTOR DURANTE VARIAS HORAS Y, EN MENOR MEDIDA, LOS DE SUS VECINOS.");
            intel.Add(_iPeak);
            _iHorde = Ui.Text(string.Empty, "front__line");
            hints.Attach(_iHorde, () => "LAS HORDAS LLEGAN DE NOCHE EN OLEADAS SOBRE EL SECTOR MÁS AMENAZADO Y DÉBIL Y CARGAN SOBRE SUS ACCESOS MÁS FLOJOS. CADA GRUPO DE UNA MISMA OLEADA QUE ALCANZA UN ACCESO SATURA SU FUEGO UN "
                + Math.Round(ThreatState.Saturation * 100) + " %.");
            intel.Add(_iHorde);
            _iWarning = Ui.Text(string.Empty, "front__note");
            hints.Attach(_iWarning, () => "LOS PUESTOS DE ESCUCHA AVANZADOS ADELANTAN LOS PREAVISOS DE PICOS Y HORDAS Y DAN TIEMPO AL PLAN DE ALERTA.");
            intel.Add(_iWarning);
            intel.Add(Ui.Text("PLAN DE ALERTA", "front__heading"));
            VisualElement plans = Ui.Box("front__postures");
            for (int i = 0; i < Plans.Length; i++)
            {
                AlertPlan plan = Plans[i];
                Button b = Ui.Command(plan == AlertPlan.Off ? "SUSPENDIDO" : plan == AlertPlan.Reinforced ? "REFORZADA" : "MÁXIMA", () =>
                {
                    if (_model.Threat.Plan != plan) _actions.SetPlan?.Invoke(plan);
                }, "front__button", "front__posture");
                hints.Attach(b, () => plan == AlertPlan.Off
                    ? "SIN PLAN DE ALERTA: LOS PREAVISOS NO CAMBIAN LA POSTURA DE LOS SECTORES."
                    : "CON CADA PREAVISO, EL SECTOR AMENAZADO PASA A " + ThreatState.Label(plan) + " Y VUELVE A SU POSTURA AL CESAR LA AMENAZA, SALVO QUE SE HAYA CAMBIADO A MANO.");
                _plans[i] = b;
                plans.Add(b);
            }

            intel.Add(plans);
            _iPlan = Ui.Text(string.Empty, "front__note");
            intel.Add(_iPlan);
            _iTotals = Ui.Text(string.Empty, "front__note");
            intel.Add(_iTotals);
            _iKills = Ui.Text(string.Empty, "front__note");
            intel.Add(_iKills);
            intel.Add(Ui.Text("REGISTRO DE LA SECCIÓN", "front__heading"));
            _intelHost = Ui.Box("front__contacts");
            intel.Add(_intelHost);
            intel.Add(Ui.Text("HORDAS RECHAZADAS", "front__heading"));
            _noHordes = Ui.Text("SIN HORDAS DESDE EL ENLACE", "front__note");
            intel.Add(_noHordes);
            _hordeHost = Ui.Box("front__contacts");
            intel.Add(_hordeHost);

            VisualElement report;
            VisualElement reportPanel = Ui.Panel("PARTE DE SITUACIÓN DEL PERÍMETRO", out report, "front__panel");
            right.Add(reportPanel);
            _sitrep = Ui.Text(string.Empty, "front__sitrep");
            report.Add(_sitrep);
            report.Add(Ui.Text("CONTACTOS RECIENTES", "front__heading"));
            _noContacts = Ui.Text("SIN CONTACTOS DESDE EL ENLACE", "front__note");
            report.Add(_noContacts);
            _contactHost = Ui.Box("front__contacts");
            report.Add(_contactHost);
            _summary = Ui.Text(string.Empty, "front__summary");
            report.Add(_summary);
        }

        /// <summary>
        /// Destaque de los sectores rojos en el cuadro (0.0.82): tarjetas de la lista y del monitor; intermitente con
        /// alertas sin acuse, fijo después.
        /// </summary>
        public void Animate(EmergencyFeedback e)
        {
            for (int i = 0; i < _cards.Count; i++) _cards[i].Animate(e);
            if (_monitor.Root.style.display.value != DisplayStyle.None) _monitor.Animate(e);
        }

        public VisualElement Root { get; }

        /// <summary>Muestra el detalle del sector seleccionado (o el monitor del frente).</summary>
        /// <summary>Pasa al modo JEFATURA DE OPERACIONES (0.0.55).</summary>
        public void SetStaff()
        {
            _staff = true;
            _detail = false;
            Refresh();
        }

        public void SetDetail(bool detail)
        {
            _detail = detail;
            _staff = false;
            Refresh();
        }

        public void Refresh()
        {
            bool staff = _model.Visible && _model.Operations.Visible && _staff;
            bool monitor = _model.Visible && _model.Monitor.Visible && !_detail && !staff;
            _inactive.style.display = _model.Visible ? DisplayStyle.None : DisplayStyle.Flex;
            _body.style.display = _model.Visible && !monitor && !staff ? DisplayStyle.Flex : DisplayStyle.None;
            _status.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            _modeMonitor.parent.style.display = _model.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.Toggle(_modeMonitor, "front__button--active", monitor);
            Ui.Toggle(_modeDetail, "front__button--active", !monitor && !staff);
            Ui.Toggle(_modeStaff, "front__button--active", staff);
            Ui.Toggle(_modeStaff, "front__button--warning", !staff && _model.Operations.Alert);
            _modeStaff.style.display = _model.Operations.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.Toggle(_modeMonitor, "front__button--warning", !monitor && _model.Monitor.Alerts > 0);
            if (!monitor) _monitor.Root.style.display = DisplayStyle.None;
            if (!staff) _operations.Root.style.display = DisplayStyle.None;
            if (!_model.Visible) return;
            if (monitor) _monitor.Bind();
            if (staff) _operations.Bind();
            Ui.SetText(_status, _model.StatusText);
            Ui.Toggle(_status, "front__status--alert", _model.Alert);
            Ui.SetText(_statusSummary, _model.StatusSummary);
            _statusSummary.style.display = _model.StatusSummary.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_enduranceSummary, _model.EnduranceSummary);
            _enduranceSummary.style.display = _model.EnduranceSummary.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_fireSummary, _model.FireSummary);
            _fireSummary.style.display = _model.FireSummary.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_fatigueSummary, _model.FatigueSummary);
            _fatigueSummary.style.display = _model.FatigueSummary.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetText(_strategicSummary, _model.StrategicSummary);
            _strategicSummary.style.display = _model.StrategicSummary.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (_structure != _model.StructureRevision) Rebuild();
            BindStatusPanel();
            BindEndurancePanel();
            _fires.Bind();
            _recon.Bind();
            _fatigue.Bind();
            _strategic.Bind();
            _evacuation.Bind();
            BindRecoveryPanel();
            for (int i = 0; i < _cards.Count && i < _model.Sectors.Count; i++) _cards[i].Bind(_model.Sectors[i]);

            PerimeterSectorRow s = _model.Selected;
            if (s != null)
            {
                Ui.SetText(_title, s.Title);
                Ui.SetText(_spec, s.SpecText);
                Ui.SetText(_solidity, s.SolidityText);
                Ui.SetWidthPercent(_solidityFill, s.Solidity);
                Ui.Toggle(_solidityFill, "front__fill--weak", s.Weak);
                Ui.SetText(_flank, s.FlankText);
                Ui.Toggle(_flank, "front__flank--exposed", s.Weak || s.FlankExposed);
                Ui.SetText(_threat, s.ThreatText);
                Ui.SetText(_supply, s.SupplyText);
                Ui.Toggle(_supply, "front__line--critical", s.SupplyCritical);
                Ui.SetText(_contacts, s.ContactsText);
                Ui.SetText(_jobs, s.JobsText);
                for (int i = 0; i < _posture.Length; i++)
                {
                    bool on = s.Posture == Postures[i];
                    Ui.Toggle(_posture[i], "front__posture--on", on);
                    _posture[i].SetEnabled(!on);
                }

                Ui.SetText(_postureEffects, s.PostureEffects);
                string auto = s.AutoRepair ? "SUSPENDER MANTENIMIENTO" : "REANUDAR MANTENIMIENTO";
                if (_auto.text != auto) _auto.text = auto;
                Ui.SetText(_autoText, s.AutoText);
            }

            for (int i = 0; i < _approaches.Count && i < _model.Approaches.Count; i++) _approaches[i].Bind(_model.Approaches[i]);
            for (int i = 0; i < _positions.Count && i < _model.Positions.Count; i++) _positions[i].Bind(_model.Positions[i]);
            GarrisonPanel g = _model.Garrison;
            if (g.Visible)
            {
                Ui.SetText(_gReserve, g.ReserveText);
                Ui.SetText(_gTotals, g.TotalsText);
                Ui.SetText(_gReserveMen, g.ReserveMenText);
                string auto = g.AutoReplace ? "SUSPENDER COBERTURA AUTOMÁTICA" : "REANUDAR COBERTURA AUTOMÁTICA";
                if (_gAuto.text != auto) _gAuto.text = auto;
                string priority = g.IsPriority ? "RETIRAR PRIORIDAD" : "PRIORIZAR REEMPLAZOS AQUÍ";
                if (_gPriority.text != priority) _gPriority.text = priority;
                _gReplace.SetEnabled(g.CanReplace);
                Ui.SetText(_gAutoText, g.AutoText);
                Ui.SetText(_gPriorityText, g.PriorityText);
                Ui.SetText(_gSector, g.SectorText);
                Ui.Toggle(_gSector, "front__line--critical", g.Vacancies > 0);
                for (int i = 0; i < _squads.Count && i < g.Squads.Count; i++) _squads[i].Bind(g.Squads[i]);
                for (int i = 0; i < _forms.Count && i < g.Forms.Count; i++) _forms[i].Bind(g.Forms[i]);
                Ui.SetText(_registerText, g.RegisterText);
                _noRegister.style.display = g.Register.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
                for (int i = 0; i < _registerLines.Count && i < g.Register.Count; i++)
                {
                    CasualtyRow r = g.Register[i];
                    Ui.SetText(_registerLines[i], r.Text);
                    Ui.Toggle(_registerLines[i], "front__msg--killed", r.Kind == CasualtyKind.Killed);
                    Ui.Toggle(_registerLines[i], "front__msg--close", r.Kind == CasualtyKind.Evacuated);
                    Ui.Toggle(_registerLines[i], "front__msg--local", r.Local);
                }
            }

            AmmunitionPanel am = _model.Ammunition;
            _ammoPanel.style.display = am.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (am.Visible)
            {
                Ui.SetText(_aStatus, am.StatusText);
                Ui.Toggle(_aStatus, "front__line--critical", am.Alert);
                Ui.SetText(_aSource, am.SourceText);
                Ui.SetText(_aTotals, am.TotalsText);
                for (int i = 0; i < _ammoBlocks.Count && i < am.Rows.Count; i++) _ammoBlocks[i].Bind(am.Rows[i]);
                Ui.SetText(_armText, am.ArmamentText);
                Ui.SetText(_armProfile, am.ProfileText);
                for (int i = 0; i < _armBlocks.Count && i < am.Armament.Count; i++) _armBlocks[i].Bind(am.Armament[i]);
            }

            ThreatPanel t = _model.Threat;
            _intelPanel.style.display = t.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (t.Visible)
            {
                Ui.SetText(_iStage, t.StageText);
                Ui.SetText(_iMix, t.MixText);
                Ui.SetText(_iNext, t.NextStageText);
                Ui.SetText(_iPeak, t.PeakText);
                Ui.Toggle(_iPeak, "front__line--warning", t.Alert && !t.HordeAlert);
                Ui.SetText(_iHorde, t.HordeText);
                Ui.Toggle(_iHorde, "front__line--critical", t.HordeAlert);
                Ui.SetText(_iWarning, t.WarningText);
                for (int i = 0; i < _plans.Length; i++)
                {
                    bool on = t.Plan == Plans[i];
                    Ui.Toggle(_plans[i], "front__posture--on", on);
                    _plans[i].SetEnabled(!on && t.CanSetPlan);
                }

                Ui.SetText(_iPlan, t.PlanText);
                Ui.SetText(_iTotals, t.TotalsText);
                Ui.SetText(_iKills, t.KillsText);
                for (int i = 0; i < _intelLines.Count && i < t.Reports.Count; i++)
                {
                    Ui.SetText(_intelLines[i], t.Reports[i].Text);
                    Ui.Toggle(_intelLines[i], "front__msg--close", t.Reports[i].Warning);
                }

                _noHordes.style.display = t.Hordes.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
                for (int i = 0; i < _hordeLines.Count && i < t.Hordes.Count; i++)
                {
                    Ui.SetText(_hordeLines[i], t.Hordes[i].Text);
                    Ui.Toggle(_hordeLines[i], "front__msg--killed", t.Hordes[i].Costly);
                }
            }

            Ui.SetText(_sitrep, _model.SitrepText);
            _noContacts.style.display = _model.Contacts.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _contactLines.Count && i < _model.Contacts.Count; i++)
            {
                Ui.SetText(_contactLines[i], _model.Contacts[i]);
                Ui.Toggle(_contactLines[i], "front__msg--close", _model.ContactClose[i]);
            }

            Ui.SetText(_summary, _model.SummaryText);
        }

        private void Rebuild()
        {
            _structure = _model.StructureRevision;
            _sectorHost.Clear();
            _cards.Clear();
            for (int i = 0; i < _model.Sectors.Count; i++)
            {
                int index = i;
                var card = new SectorCard(() => index < _model.Sectors.Count ? _model.Sectors[index] : null, _actions);
                _cards.Add(card);
                _sectorHost.Add(card.Root);
            }

            _approachHost.Clear();
            _approaches.Clear();
            for (int i = 0; i < _model.Approaches.Count; i++)
            {
                var block = new ApproachBlock();
                _approaches.Add(block);
                _approachHost.Add(block.Root);
            }

            _positionHost.Clear();
            _positions.Clear();
            for (int i = 0; i < _model.Positions.Count; i++)
            {
                int index = i;
                var block = new PositionBlock(() => index < _model.Positions.Count ? _model.Positions[index] : null, _actions, _hints);
                _positions.Add(block);
                _positionHost.Add(block.Root);
            }

            _squadHost.Clear();
            _squads.Clear();
            GarrisonPanel g = _model.Garrison;
            for (int i = 0; i < g.Squads.Count; i++)
            {
                int index = i;
                var block = new SquadBlock(() => index < _model.Garrison.Squads.Count ? _model.Garrison.Squads[index] : null, g.Squads[i].SlotNames.Count, _model.Approaches, _actions, _hints);
                _squads.Add(block);
                _squadHost.Add(block.Root);
            }

            _formHost.Clear();
            _forms.Clear();
            for (int i = 0; i < g.Forms.Count; i++)
            {
                int index = i;
                var block = new FormBlock(() => index < _model.Garrison.Forms.Count ? _model.Garrison.Forms[index] : null, _actions, _hints);
                _forms.Add(block);
                _formHost.Add(block.Root);
            }

            _registerHost.Clear();
            _registerLines.Clear();
            for (int i = 0; i < g.Register.Count; i++)
            {
                Label line = Ui.Text(string.Empty, "front__msg");
                _registerLines.Add(line);
                _registerHost.Add(line);
            }

            _factorHost.Clear();
            _factorBlocks.Clear();
            for (int i = 0; i < _model.SectorStatus.Factors.Count; i++)
            {
                var block = new FactorBlock();
                _factorBlocks.Add(block);
                _factorHost.Add(block.Root);
            }

            EndurancePanel ep = _model.Endurance;
            _tCaliberHost.Clear();
            _tCalibers.Clear();
            for (int i = 0; i < ep.Calibers.Count; i++)
            {
                var block = new EnduranceBlock();
                _tCalibers.Add(block);
                _tCaliberHost.Add(block.Root);
            }

            _tSquadHost.Clear();
            _tSquads.Clear();
            for (int i = 0; i < ep.Squads.Count; i++)
            {
                Label line = Ui.Text(string.Empty, "front__line");
                _tSquads.Add(line);
                _tSquadHost.Add(line);
            }

            _tFrontHost.Clear();
            _tFront.Clear();
            for (int i = 0; i < ep.Front.Count; i++)
            {
                Label line = Ui.Text(string.Empty, "front__line");
                _tFront.Add(line);
                _tFrontHost.Add(line);
            }

            _fires.Rebuild();
            _fatigue.Rebuild();
            _strategic.Rebuild();
            _evacuation.Rebuild();
            RecoveryPanel rp = _model.Recovery;
            _rPlanHost.Clear();
            _planButtons.Clear();
            for (int i = 0; i < rp.Plans.Count; i++)
            {
                int index = i;
                Button b = Ui.Command(rp.Plans[i].Name, () =>
                {
                    if (index < _model.Recovery.Plans.Count) _actions.SelectRecoveryPlan?.Invoke(_model.Recovery.Plans[index]);
                }, "front__button");
                _hints.Attach(b, () => index < _model.Recovery.Plans.Count ? _model.Recovery.Plans[index].Description : string.Empty);
                _planButtons.Add(b);
                _rPlanHost.Add(b);
            }

            _rForceHost.Clear();
            _forceBlocks.Clear();
            for (int i = 0; i < rp.Force.Count; i++)
            {
                int index = i;
                var block = new ForceBlock(() => index < _model.Recovery.Force.Count ? _model.Recovery.Force[index] : null, _actions, _hints);
                _forceBlocks.Add(block);
                _rForceHost.Add(block.Root);
            }

            _rHistoryHost.Clear();
            _rHistoryLines.Clear();
            for (int i = 0; i < rp.History.Count; i++)
            {
                Label line = Ui.Text(string.Empty, "front__contact");
                _rHistoryLines.Add(line);
                _rHistoryHost.Add(line);
            }

            _ammoHost.Clear();
            _ammoBlocks.Clear();
            for (int i = 0; i < _model.Ammunition.Rows.Count; i++)
            {
                var block = new AmmoBlock();
                _ammoBlocks.Add(block);
                _ammoHost.Add(block.Root);
            }

            _armHost.Clear();
            _armBlocks.Clear();
            for (int i = 0; i < _model.Ammunition.Armament.Count; i++)
            {
                var block = new ArmamentBlock();
                _armBlocks.Add(block);
                _armHost.Add(block.Root);
            }

            _intelHost.Clear();
            _intelLines.Clear();
            for (int i = 0; i < _model.Threat.Reports.Count; i++)
            {
                Label line = Ui.Text(string.Empty, "front__msg");
                _intelLines.Add(line);
                _intelHost.Add(line);
            }

            _hordeHost.Clear();
            _hordeLines.Clear();
            for (int i = 0; i < _model.Threat.Hordes.Count; i++)
            {
                Label line = Ui.Text(string.Empty, "front__msg");
                _hordeLines.Add(line);
                _hordeHost.Add(line);
            }

            _contactHost.Clear();
            _contactLines.Clear();
            for (int i = 0; i < _model.Contacts.Count; i++)
            {
                Label line = Ui.Text(string.Empty, "front__msg");
                _contactLines.Add(line);
                _contactHost.Add(line);
            }
        }

        /// <summary>Clase de estilo del estado de sector (0.0.46): una sola de las cuatro.</summary>
        internal static void SetStatusClass(VisualElement e, SectorStatus status, bool on)
        {
            Ui.Toggle(e, "front__sts--green", on && status == SectorStatus.Green);
            Ui.Toggle(e, "front__sts--amber", on && status == SectorStatus.Amber);
            Ui.Toggle(e, "front__sts--red", on && status == SectorStatus.Red);
            Ui.Toggle(e, "front__sts--fallen", on && status == SectorStatus.Fallen);
        }

        private void BindStatusPanel()
        {
            SectorStatusPanel p = _model.SectorStatus;
            _stsPanel.style.display = p.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!p.Visible) return;
            Ui.SetText(_sStatus, p.StatusText);
            SetStatusClass(_sStatus, p.Status, true);
            Ui.SetWidthPercent(_sIndexFill, p.Index);
            SetStatusClass(_sIndexFill, p.Status, true);
            _sAmberMark.style.left = new Length((float)(p.AmberFloor * 100), LengthUnit.Percent);
            _sGreenMark.style.left = new Length((float)(p.GreenFloor * 100), LengthUnit.Percent);
            Ui.SetText(_sThresholds, p.ThresholdText);
            for (int i = 0; i < _factorBlocks.Count && i < p.Factors.Count; i++) _factorBlocks[i].Bind(p.Factors[i]);
            Ui.SetWidthPercent(_sControlFill, p.Control);
            Ui.Toggle(_sControlFill, "front__fill--weak", p.Control < 0.4);
            Ui.SetText(_sControl, p.ControlText);
            Ui.Toggle(_sControl, "front__card-line--alert", p.Control < 0.4);
            Ui.SetText(_sBreach, p.BreachText);
            Ui.SetText(_sHistory, p.HistoryText);
            for (int i = 0; i < _hourCells.Length && i < p.Hours.Count; i++)
            {
                int h = p.Hours[i];
                SetStatusClass(_hourCells[i], (SectorStatus)Math.Max(0, h), h >= 0);
                Ui.Toggle(_hourCells[i], "front__hour--empty", h < 0);
            }

            Ui.SetText(_sHours, p.HoursText);
            Ui.SetText(_sFall, p.FallText);
            Ui.Toggle(_sFall, "front__card-line--alert", p.Fallen);
            Ui.SetText(_sTotals, p.TotalsText);
        }

        internal static void SetEnduranceClass(VisualElement e, EnduranceLevel level, bool on)
        {
            Ui.Toggle(e, "front__sts--green", on && level == EnduranceLevel.Sustained);
            Ui.Toggle(e, "front__trc--tight", on && level == EnduranceLevel.Tight);
            Ui.Toggle(e, "front__sts--amber", on && level == EnduranceLevel.Low);
            Ui.Toggle(e, "front__sts--red", on && level == EnduranceLevel.Critical);
            Ui.Toggle(e, "front__sts--fallen", on && level == EnduranceLevel.Exhausted);
        }

        private void BindEndurancePanel()
        {
            EndurancePanel p = _model.Endurance;
            _trcPanel.style.display = p.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!p.Visible) return;
            Ui.Toggle(_trcPanel, "front__panel--alert", p.Alert);
            Ui.SetText(_tLevel, p.Tracked ? p.HoursText + " · " + p.LevelLabel : p.HoursText);
            SetEnduranceClass(_tLevel, p.Level, p.Tracked);
            Ui.SetText(_tHeader, p.HeaderText);
            Ui.SetWidthPercent(_tFill, p.Fill);
            SetEnduranceClass(_tFill, p.Level, p.Tracked);
            _tCriticalMark.style.left = new Length((float)(p.CriticalMark * 100), LengthUnit.Percent);
            _tLowMark.style.left = new Length((float)(p.LowMark * 100), LengthUnit.Percent);
            _tTightMark.style.left = new Length((float)(p.TightMark * 100), LengthUnit.Percent);
            Ui.SetText(_tThresholds, p.ThresholdText);
            Ui.SetText(_tLimit, p.LimitText);
            _tLimit.style.display = p.LimitText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.Toggle(_tLimit, "front__card-line--alert", p.Alert);
            Ui.SetText(_tForecast, p.ForecastText);
            _tForecast.style.display = p.ForecastText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _tCalibers.Count && i < p.Calibers.Count; i++) _tCalibers[i].Bind(p.Calibers[i]);
            _tSquadHeading.style.display = p.Squads.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _tSquads.Count && i < p.Squads.Count; i++)
            {
                EnduranceSquadRow row = p.Squads[i];
                Ui.SetText(_tSquads[i], row.Callsign + " · " + row.Text);
                Ui.Toggle(_tSquads[i], "front__card-line--alert", row.Low);
            }

            double tight = p.TightMark * Retaguardia.Combat.Endurance.EnduranceState.HorizonHours;
            double low = p.LowMark * Retaguardia.Combat.Endurance.EnduranceState.HorizonHours;
            double critical = p.CriticalMark * Retaguardia.Combat.Endurance.EnduranceState.HorizonHours;
            for (int i = 0; i < _tTrendCells.Length && i < p.Trend.Count; i++)
            {
                double h = p.Trend[i];
                EnduranceLevel level = h >= tight ? EnduranceLevel.Sustained : h >= low ? EnduranceLevel.Tight : h >= critical ? EnduranceLevel.Low : h > 0 ? EnduranceLevel.Critical : EnduranceLevel.Exhausted;
                SetEnduranceClass(_tTrendCells[i], level, h >= 0);
                Ui.Toggle(_tTrendCells[i], "front__hour--empty", h < 0);
            }

            Ui.SetText(_tTrend, p.TrendText);
            Ui.SetText(_tHistory, p.HistoryText);
            for (int i = 0; i < _tFront.Count && i < p.Front.Count; i++)
            {
                EnduranceSectorRow row = p.Front[i];
                Ui.SetText(_tFront[i], row.Callsign + " · " + row.Text);
                SetEnduranceClass(_tFront[i], row.Level, !row.Idle && row.Level != EnduranceLevel.Sustained);
                Ui.Toggle(_tFront[i], "front__line--selected", row.Selected);
                Ui.Toggle(_tFront[i], "front__line--idle", row.Idle);
            }

            Ui.SetText(_tFrontText, p.FrontText);
            Ui.SetText(_tMethod, p.MethodText);
        }

        private void BindRecoveryPanel()
        {
            RecoveryPanel p = _model.Recovery;
            bool history = p.History.Count > 0;
            bool show = p.Visible || history || p.RecoveryText.Length > 0;
            _rcvPanel.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show) return;
            Ui.Toggle(_rcvPanel, "front__panel--alert", p.Alert);
            bool infested = p.InfestationText.Length > 0;
            Ui.SetText(_rInfest, infested ? p.InfestationText : p.Visible ? string.Empty : "SIN SECTORES CAÍDOS EN ESTE TRAMO DEL PERÍMETRO");
            _rInfest.style.display = infested || !p.Visible ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.Toggle(_rInfest, "front__card-line--alert", infested);
            _rInfestBar.style.display = infested ? DisplayStyle.Flex : DisplayStyle.None;
            Ui.SetWidthPercent(_rInfestFill, p.Infestation);
            Ui.SetText(_rConsolidation, p.ConsolidationText);
            _rConsolidation.style.display = p.ConsolidationText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;

            bool planning = p.Visible && p.Mode == RecoveryMode.Planning;
            _rPlanning.style.display = planning ? DisplayStyle.Flex : DisplayStyle.None;
            if (planning)
            {
                string planText = string.Empty;
                for (int i = 0; i < _planButtons.Count && i < p.Plans.Count; i++)
                {
                    RecoveryPlanRow row = p.Plans[i];
                    Ui.Toggle(_planButtons[i], "front__button--active", row.Selected);
                    _planButtons[i].SetEnabled(!row.Locked);
                    if (row.Selected) planText = row.Text;
                }

                Ui.SetText(_rPlanText, planText);
                for (int i = 0; i < _forceBlocks.Count && i < p.Force.Count; i++) _forceBlocks[i].Bind(p.Force[i]);
                Ui.SetText(_rForce, p.ForceText);
                Ui.SetWidthPercent(_rChanceFill, p.Chance);
                Ui.Toggle(_rChanceFill, "front__fill--weak", p.Chance < 0.5);
                Ui.SetText(_rOdds, p.OddsText);
                Ui.Toggle(_rOdds, "front__card-line--alert", p.Chance < 0.5);
                Ui.SetText(_rGuide, p.GuideText);
                Ui.SetText(_rCost, p.CostText);
                Ui.SetText(_rOutcome, p.OutcomeText);
                Ui.SetText(_rBlock, p.OrderBlock);
                _rBlock.style.display = p.OrderBlock.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                _rOrder.SetEnabled(p.CanOrder);
            }

            bool operation = p.Visible && p.Mode == RecoveryMode.Operation;
            _rOperation.style.display = operation ? DisplayStyle.Flex : DisplayStyle.None;
            if (operation)
            {
                Ui.SetText(_rOpText, p.OperationText);
                Ui.SetWidthPercent(_rProgressFill, p.Progress);
                Ui.SetText(_rOpForce, p.OperationForce);
                _rCancel.SetEnabled(p.CanCancel);
            }

            Ui.SetText(_rRecovery, p.RecoveryText);
            _rRecovery.style.display = p.RecoveryText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            for (int i = 0; i < _rHistoryLines.Count && i < p.History.Count; i++) Ui.SetText(_rHistoryLines[i], p.History[i]);
            Ui.SetText(_rTotals, p.TotalsText);
        }

        private sealed class ForceBlock
        {
            private readonly Label _title;
            private readonly Label _count;
            private readonly Button _add;
            private readonly Button _remove;

            public ForceBlock(Func<RecoveryForceRow> current, FrontActions actions, HintLine hints)
            {
                Root = Ui.Box("front__head", "front__force");
                _title = Ui.Text(string.Empty, "front__name");
                Root.Add(_title);
                _remove = Ui.Command("−", () =>
                {
                    RecoveryForceRow row = current();
                    if (row != null && row.CanRemove) actions.RemoveFromForce?.Invoke(row);
                }, "front__button", "front__button--step");
                Root.Add(_remove);
                _count = Ui.Text(string.Empty, "front__count");
                Root.Add(_count);
                _add = Ui.Command("+", () =>
                {
                    RecoveryForceRow row = current();
                    if (row != null && row.CanAdd) actions.AddToForce?.Invoke(row);
                }, "front__button", "front__button--step");
                hints.Attach(_add, () =>
                {
                    RecoveryForceRow row = current();
                    return row == null ? string.Empty : row.CanAdd ? "AÑADE UNA ESCUADRA DE ESTE TIPO A LA FUERZA." : row.AddBlock + ".";
                });
                Root.Add(_add);
            }

            public VisualElement Root { get; }

            public void Bind(RecoveryForceRow row)
            {
                Ui.SetText(_title, row.Title);
                Ui.SetText(_count, row.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
                _add.SetEnabled(row.CanAdd);
                _remove.SetEnabled(row.CanRemove);
            }
        }

        private sealed class FactorBlock
        {
            private readonly Label _title;
            private readonly VisualElement _fill;
            private readonly Label _value;

            public FactorBlock()
            {
                Root = Ui.Box("front__row");
                _title = Ui.Text(string.Empty, "front__name");
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill", "front__fill--factor");
                bar.Add(_fill);
                _value = Ui.Text(string.Empty, "front__note");
                Root.Add(_title);
                Root.Add(bar);
                Root.Add(_value);
            }

            public VisualElement Root { get; }

            public void Bind(IntegrityFactorRow row)
            {
                Ui.SetText(_title, row.Title + (row.Limiting ? " · LIMITA" : string.Empty));
                Ui.SetWidthPercent(_fill, row.Value);
                Ui.Toggle(_fill, "front__fill--weak", row.Low);
                Ui.SetText(_value, row.ValueText);
                Ui.Toggle(Root, "front__row--weak", row.Limiting);
            }
        }

        private sealed class EnduranceBlock
        {
            private readonly Label _title;
            private readonly VisualElement _fill;
            private readonly Label _stock;
            private readonly Label _rate;
            private readonly Label _hours;

            public EnduranceBlock()
            {
                Root = Ui.Box("front__row");
                _title = Ui.Text(string.Empty, "front__name");
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill", "front__fill--endurance");
                bar.Add(_fill);
                _hours = Ui.Text(string.Empty, "front__state");
                _stock = Ui.Text(string.Empty, "front__note");
                _rate = Ui.Text(string.Empty, "front__note");
                Root.Add(_title);
                Root.Add(bar);
                Root.Add(_hours);
                Root.Add(_stock);
                Root.Add(_rate);
            }

            public VisualElement Root { get; }

            public void Bind(EnduranceCaliberRow row)
            {
                Ui.SetText(_title, row.Title);
                Ui.SetWidthPercent(_fill, row.Fill);
                SetEnduranceClass(_fill, row.Level, true);
                Ui.SetText(_hours, row.HoursText);
                Ui.Toggle(_hours, "front__card-line--alert", row.Alert);
                Ui.SetText(_stock, row.StockText);
                Ui.SetText(_rate, row.RateText);
                Ui.Toggle(Root, "front__row--weak", row.Limiting);
            }
        }

        private sealed class SectorCard
        {
            private readonly Label _title;
            private readonly Label _solidity;
            private readonly VisualElement _fill;
            private readonly Label _state;
            private readonly Label _garrison;
            private readonly Label _intel;
            private readonly Label _ammo;
            private readonly Label _chip;
            private readonly Label _trc;
            private readonly Label _fire;
            private readonly Label _fatigue;
            private readonly Label _held;
            private readonly Label _statusLine;
            private readonly VisualElement _pulse = EmergencyCue.Overlay();
            private string _sector = string.Empty;

            public SectorCard(Func<PerimeterSectorRow> current, FrontActions actions)
            {
                Root = Ui.Box("front__card");
                VisualElement head = Ui.Box("front__card-head");
                _title = Ui.Text(string.Empty, "front__card-title");
                _chip = Ui.Text(string.Empty, "front__sts");
                _trc = Ui.Text(string.Empty, "front__sts", "front__sts--trc");
                head.Add(_title);
                head.Add(_chip);
                head.Add(_trc);
                _fire = Ui.Text(string.Empty, "front__sts", "front__sts--fire");
                head.Add(_fire);
                _fatigue = Ui.Text(string.Empty, "front__sts", "front__sts--fatigue");
                head.Add(_fatigue);
                _held = Ui.Text(string.Empty, "front__sts", "front__sts--held");
                head.Add(_held);
                _statusLine = Ui.Text(string.Empty, "front__card-line");
                _solidity = Ui.Text(string.Empty, "front__card-line");
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill");
                bar.Add(_fill);
                _state = Ui.Text(string.Empty, "front__card-line");
                _garrison = Ui.Text(string.Empty, "front__card-line");
                _intel = Ui.Text(string.Empty, "front__card-line", "front__card-line--intel");
                Root.Add(head);
                Root.Add(_statusLine);
                Root.Add(_solidity);
                Root.Add(bar);
                Root.Add(_state);
                Root.Add(_garrison);
                Root.Add(_intel);
                _ammo = Ui.Text(string.Empty, "front__card-line");
                Root.Add(_ammo);
                Root.Add(_pulse);
                Root.RegisterCallback<ClickEvent>(e =>
                {
                    PerimeterSectorRow row = current();
                    if (row != null) actions.Select?.Invoke(row);
                });
            }

            public VisualElement Root { get; }

            public void Animate(EmergencyFeedback e) => EmergencyCue.Apply(_pulse, e != null ? e.LevelOf(_sector) : 0f);

            public void Bind(PerimeterSectorRow row)
            {
                _sector = row.Id;
                Ui.SetText(_title, row.Title);
                Ui.SetText(_solidity, row.SolidityText);
                Ui.SetWidthPercent(_fill, row.Solidity);
                Ui.Toggle(_fill, "front__fill--weak", row.Weak);
                Ui.SetText(_state, row.PostureText + (row.Disabled > 0 ? " · " + row.Disabled + (row.Disabled == 1 ? " INUTILIZADA" : " INUTILIZADAS") : string.Empty) + " · " + row.JobsText);
                Ui.SetText(_garrison, row.GarrisonText);
                Ui.Toggle(_garrison, "front__card-line--alert", row.Undermanned);
                Ui.Toggle(Root, "front__card--selected", row.Selected);
                Ui.Toggle(Root, "front__card--weak", row.Weak);
                Ui.Toggle(Root, "front__card--flank", !row.Weak && row.FlankExposed);
                Ui.SetText(_intel, row.IntelText);
                _intel.style.display = row.IntelText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.Toggle(_intel, "front__card-line--horde", row.UnderHorde);
                Ui.Toggle(Root, "front__card--peak", row.UnderPeak && !row.UnderHorde);
                Ui.Toggle(Root, "front__card--horde", row.UnderHorde);
                Ui.SetText(_ammo, row.AmmoText);
                _ammo.style.display = row.AmmoText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.Toggle(_ammo, "front__card-line--alert", row.AmmoAlert);
                Ui.Toggle(_ammo, "front__card-line--ammo", !row.AmmoAlert);
                bool tracked = row.StatusLabel.Length > 0;
                Ui.SetText(_chip, row.StatusLabel);
                _chip.style.display = tracked ? DisplayStyle.Flex : DisplayStyle.None;
                SetStatusClass(_chip, row.Status, tracked);
                Ui.SetText(_statusLine, row.StatusLine);
                _statusLine.style.display = tracked ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.Toggle(_statusLine, "front__card-line--alert", row.Status >= SectorStatus.Red);
                Ui.Toggle(Root, "front__card--fallen", row.Fallen);
                bool trc = row.EnduranceText.Length > 0;
                Ui.SetText(_trc, row.EnduranceText);
                _trc.style.display = trc ? DisplayStyle.Flex : DisplayStyle.None;
                SetEnduranceClass(_trc, row.Endurance, trc);
                bool fire = row.FireText.Length > 0;
                Ui.SetText(_fire, row.FireText);
                _fire.style.display = fire ? DisplayStyle.Flex : DisplayStyle.None;
                FirePanelView.SetPressureClass(_fire, row.Pressure, fire);
                bool tired = row.FatigueText.Length > 0;
                Ui.SetText(_fatigue, row.FatigueText);
                _fatigue.style.display = tired ? DisplayStyle.Flex : DisplayStyle.None;
                FatiguePanelView.SetLevelClass(_fatigue, row.FatigueLevel, tired);
                bool held = row.HoldText.Length > 0;
                Ui.SetText(_held, row.HoldText);
                _held.style.display = held ? DisplayStyle.Flex : DisplayStyle.None;
                StrategicPanelView.SetGradeClass(_held, row.HoldGrade, held);
            }
        }

        private sealed class ApproachBlock
        {
            private readonly Label _title;
            private readonly Label _spec;
            private readonly Label _values;
            private readonly Label _garrison;
            private readonly Label _strength;
            private readonly VisualElement _fill;

            public ApproachBlock()
            {
                Root = Ui.Box("front__row");
                _title = Ui.Text(string.Empty, "front__name");
                _spec = Ui.Text(string.Empty, "front__spec");
                _values = Ui.Text(string.Empty, "front__spec");
                _garrison = Ui.Text(string.Empty, "front__spec");
                _strength = Ui.Text(string.Empty, "front__state");
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill");
                bar.Add(_fill);
                Root.Add(_title);
                Root.Add(_spec);
                Root.Add(_values);
                Root.Add(_garrison);
                Root.Add(_strength);
                Root.Add(bar);
            }

            public VisualElement Root { get; }

            public void Bind(PerimeterApproachRow row)
            {
                Ui.SetText(_title, row.Title + (row.Weakest ? " · ACCESO MÁS DÉBIL" : string.Empty));
                Ui.SetText(_spec, row.SpecText);
                Ui.SetText(_values, row.ValuesText);
                Ui.SetText(_garrison, row.GarrisonText);
                Ui.Toggle(_garrison, "front__line--critical", row.Unmanned);
                Ui.SetText(_strength, row.StrengthText);
                Ui.SetWidthPercent(_fill, row.Strength);
                Ui.Toggle(Root, "front__row--weak", row.Weakest || row.FlankExposed);
                Ui.Toggle(Root, "front__row--breach", row.Breached);
            }
        }

        private sealed class SquadBlock
        {
            private readonly Label _title;
            private readonly Label _weapon;
            private readonly Label _post;
            private readonly Label _status;
            private readonly Label _strength;
            private readonly Label _command;
            private readonly Label _veterancy;
            private readonly Label _fatigue;
            private readonly VisualElement _fill;
            private readonly Label _casualties;
            private readonly Label _ammo;
            private readonly VisualElement _ammoFill;
            private readonly Button _withdraw;
            private readonly VisualElement _redeployRow;
            private readonly List<Label> _chips = new List<Label>();
            private readonly List<Button> _moves = new List<Button>();
            private readonly List<string> _moveIds = new List<string>();

            public SquadBlock(Func<GarrisonSquadRow> current, int slots, IReadOnlyList<PerimeterApproachRow> approaches, FrontActions actions, HintLine hints)
            {
                Root = Ui.Box("front__row");
                VisualElement head = Ui.Box("front__head");
                _title = Ui.Text(string.Empty, "front__name");
                head.Add(_title);
                _withdraw = Ui.Command("REPLEGAR", () =>
                {
                    GarrisonSquadRow row = current();
                    if (row != null && row.CanWithdraw) actions.Withdraw?.Invoke(row);
                }, "front__button");
                hints.Attach(_withdraw, () => "REPLIEGA LA ESCUADRA A BASE CENTRAL Y LA DISUELVE: DEJA LIBRE SU PLAZA; AL LLEGAR, SUS HOMBRES PASAN A LA RESERVA Y SU ARMAMENTO VUELVE AL PARQUE.");
                head.Add(_withdraw);
                Root.Add(head);
                _weapon = Ui.Text(string.Empty, "front__spec");
                _post = Ui.Text(string.Empty, "front__spec");
                _status = Ui.Text(string.Empty, "front__state");
                _strength = Ui.Text(string.Empty, "front__state");
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill");
                bar.Add(_fill);
                _command = Ui.Text(string.Empty, "front__state");
                hints.Attach(_command, () => "SI CAE EL JEFE DE LA ESCUADRA, ASUME EL MANDO EL HOMBRE APTO DE MÁS EMPLEO DESDE CABO QUE NO SIRVE EL ARMA. CON MANDO ACCIDENTAL LA ESCUADRA RINDE "
                    + PerimeterState.Percent(Squad.ActingLead) + "; SIN NADIE QUE LA MANDE, " + PerimeterState.Percent(Squad.NoLead) + ".");
                _veterancy = Ui.Text(string.Empty, "front__note");
                hints.Attach(_veterancy, () => "EXPERIENCIA: " + GarrisonState.CloseGain.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " POR COMBATE A CORTA DISTANCIA, "
                    + GarrisonState.DistantGain.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " POR CONTACTO A DISTANCIA Y "
                    + GarrisonState.DailyGain.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " POR JORNADA EN LÍNEA. FOGUEADO DESDE "
                    + Soldier.SeasonedAt.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + ", VETERANO DESDE " + Soldier.VeteranAt.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + ".");
                _fatigue = Ui.Text(string.Empty, "front__note");
                hints.Attach(_fatigue, () => "FATIGA DE LA ESCUADRA (0.0.50): CANSADA DESDE 50, AGOTADA DESDE 70, EXTENUADA DESDE 85. LA FATIGADA TIRA PEOR, GASTA MÁS MUNICIÓN Y SUFRE MÁS BAJAS;"
                    + " LA EXTENUADA PIERDE HOMBRES POR AGOTAMIENTO. DESCANSO Y RELEVO EN EL PANEL FATIGA Y ROTACIÓN.");
                VisualElement crew = Ui.Box("front__crew");
                for (int i = 0; i < slots; i++)
                {
                    int slot = i;
                    Label chip = Ui.Text(string.Empty, "front__chip");
                    hints.Attach(chip, () =>
                    {
                        GarrisonSquadRow row = current();
                        return row != null && slot < row.SlotHints.Count ? row.SlotHints[slot] : string.Empty;
                    });
                    _chips.Add(chip);
                    crew.Add(chip);
                }

                _casualties = Ui.Text(string.Empty, "front__note");
                _ammo = Ui.Text(string.Empty, "front__state");
                hints.Attach(_ammo, () => "DOTACIÓN A MANO DEL ARMA PRINCIPAL Y, EN LAS DOTACIONES DE ARMA, DEL ARMA PERSONAL. SE GASTA UNA RÁFAGA POR INFECTADO EN CADA CONTACTO (×1.5 A CORTA DISTANCIA,"
                    + " MÁS CONTRA ACORAZADOS) Y EN EL FUEGO DE POSICIÓN, MAYOR DE NOCHE Y EN ALERTA. EL CONTRACARRO RESERVA SUS COHETES PARA MASAS Y ACORAZADOS.");
                VisualElement ammoBar = Ui.Box("front__bar");
                _ammoFill = Ui.Box("front__fill", "front__fill--ammo");
                ammoBar.Add(_ammoFill);
                Root.Add(_weapon);
                Root.Add(_post);
                Root.Add(_status);
                Root.Add(_strength);
                Root.Add(bar);
                Root.Add(_command);
                Root.Add(_veterancy);
                Root.Add(_fatigue);
                Root.Add(_ammo);
                Root.Add(ammoBar);
                Root.Add(crew);
                Root.Add(_casualties);
                _redeployRow = Ui.Box("front__redeploy");
                for (int i = 0; i < approaches.Count; i++)
                {
                    string id = approaches[i].Id;
                    string name = approaches[i].Name;
                    Button b = Ui.Command(name, () =>
                    {
                        GarrisonSquadRow row = current();
                        if (row != null && row.CanRedeploy && row.PostId != id) actions.Redeploy?.Invoke(row, id);
                    }, "front__button", "front__move");
                    hints.Attach(b, () => "CAMBIA EL PUESTO DE LA ESCUADRA A " + name + ". EN POSICIÓN TARDA " + GarrisonState.Minutes(GarrisonState.RedeployMinutes)
                        + " EN OCUPARLO Y SU ACCESO ACTUAL PIERDE SU FUEGO DE INMEDIATO.");
                    _moves.Add(b);
                    _moveIds.Add(id);
                    _redeployRow.Add(b);
                }

                Root.Add(_redeployRow);
            }

            public VisualElement Root { get; }

            public void Bind(GarrisonSquadRow row)
            {
                Ui.SetText(_title, row.Title);
                Ui.SetText(_weapon, row.WeaponText);
                Ui.SetText(_post, row.PostText);
                Ui.SetText(_status, row.StatusText);
                Ui.SetText(_strength, row.StrengthText);
                Ui.SetWidthPercent(_fill, row.Manning);
                Ui.SetText(_command, row.CommandText);
                Ui.Toggle(_command, "front__card-line--alert", row.CommandAlert);
                Ui.SetText(_veterancy, row.VeterancyText);
                Ui.SetText(_fatigue, row.FatigueText);
                _fatigue.style.display = row.FatigueText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                FatiguePanelView.SetLevelClass(_fatigue, row.FatigueLevel, row.FatigueText.Length > 0 && row.FatigueLevel >= Retaguardia.Data.Definitions.FatigueLevel.Tired);
                Ui.Toggle(_fill, "front__fill--weak", row.Status == SquadStatus.Posted && row.Manning < 0.5);
                for (int i = 0; i < _chips.Count && i < row.SlotNames.Count; i++)
                {
                    CrewSlotState st = row.SlotStates[i];
                    Ui.SetText(_chips[i], i < row.SlotMen.Count ? row.SlotMen[i] : row.SlotNames[i]);
                    Ui.Toggle(_chips[i], "front__chip--inbound", st == CrewSlotState.Inbound);
                    Ui.Toggle(_chips[i], "front__chip--wounded", st == CrewSlotState.Wounded);
                    Ui.Toggle(_chips[i], "front__chip--vacant", st == CrewSlotState.Vacant);
                }

                Ui.SetText(_casualties, row.CasualtiesText);
                Ui.SetText(_ammo, row.AmmoText);
                Ui.SetWidthPercent(_ammoFill, row.AmmoShare);
                bool posted = row.Status == SquadStatus.Posted;
                Ui.Toggle(_ammo, "front__card-line--alert", posted && row.Ammo == AmmoStatus.Dry);
                Ui.Toggle(_ammo, "front__line--warning", posted && row.Ammo == AmmoStatus.Scarce);
                Ui.Toggle(_ammoFill, "front__fill--weak", row.Ammo != AmmoStatus.Normal);
                _withdraw.SetEnabled(row.CanWithdraw);
                _redeployRow.style.display = row.Indirect ? DisplayStyle.None : DisplayStyle.Flex;
                for (int i = 0; i < _moves.Count; i++)
                {
                    bool here = _moveIds[i] == row.PostId;
                    Ui.Toggle(_moves[i], "front__posture--on", here);
                    _moves[i].SetEnabled(row.CanRedeploy && !here);
                }

                Ui.Toggle(Root, "front__row--weak", row.Alert);
                Ui.Toggle(Root, "front__row--work", row.Status != SquadStatus.Posted);
            }
        }

        private sealed class AmmoBlock
        {
            private readonly Label _title;
            private readonly VisualElement _fill;
            private readonly Label _hand;
            private readonly Label _fire;
            private readonly Label _depot;

            public AmmoBlock()
            {
                Root = Ui.Box("front__row");
                _title = Ui.Text(string.Empty, "front__name");
                VisualElement bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill", "front__fill--ammo");
                bar.Add(_fill);
                _hand = Ui.Text(string.Empty, "front__state");
                _fire = Ui.Text(string.Empty, "front__note");
                _depot = Ui.Text(string.Empty, "front__note");
                Root.Add(_title);
                Root.Add(bar);
                Root.Add(_hand);
                Root.Add(_fire);
                Root.Add(_depot);
            }

            public VisualElement Root { get; }

            public void Bind(AmmoCaliberRow row)
            {
                Ui.SetText(_title, row.Title);
                Ui.SetWidthPercent(_fill, row.Share);
                Ui.Toggle(_fill, "front__fill--weak", row.Alert || row.Warning);
                Ui.SetText(_hand, row.HandText);
                Ui.SetText(_fire, row.FireText);
                Ui.SetText(_depot, row.DepotText);
                Ui.Toggle(_depot, "front__card-line--alert", row.Alert);
                Ui.Toggle(Root, "front__row--weak", row.Alert);
            }
        }

        private sealed class ArmamentBlock
        {
            private readonly Label _title;
            private readonly Label _cost;
            private readonly Label _raw;
            private readonly Label _classes;
            private readonly Label _role;
            private readonly Label _spend;

            public ArmamentBlock()
            {
                Root = Ui.Box("front__row");
                _title = Ui.Text(string.Empty, "front__name");
                _cost = Ui.Text(string.Empty, "front__spec");
                _raw = Ui.Text(string.Empty, "front__note");
                _classes = Ui.Text(string.Empty, "front__spec");
                _role = Ui.Text(string.Empty, "front__state");
                _spend = Ui.Text(string.Empty, "front__note");
                Root.Add(_title);
                Root.Add(_cost);
                Root.Add(_raw);
                Root.Add(_classes);
                Root.Add(_role);
                Root.Add(_spend);
            }

            public VisualElement Root { get; }

            public void Bind(ArmamentLine row)
            {
                Ui.SetText(_title, row.Title);
                Ui.SetText(_cost, row.CostText);
                Ui.SetText(_raw, row.RawText);
                Ui.SetText(_classes, row.ClassText);
                Ui.SetText(_role, row.RoleText);
                Ui.Toggle(_role, "front__line--warning", !row.Useful);
                Ui.SetText(_spend, row.SpendText);
                Ui.Toggle(Root, "front__row--unbuilt", !row.InSector);
            }
        }

        private sealed class FormBlock
        {
            private readonly Label _title;
            private readonly Label _spec;
            private readonly Label _fire;
            private readonly Label _cost;
            private readonly Label _role;
            private readonly Label _post;
            private readonly Label _block;
            private readonly Button _form;

            public FormBlock(Func<GarrisonFormRow> current, FrontActions actions, HintLine hints)
            {
                Root = Ui.Box("front__row");
                VisualElement head = Ui.Box("front__head");
                _title = Ui.Text(string.Empty, "front__name");
                head.Add(_title);
                _form = Ui.Command("FORMAR", () =>
                {
                    GarrisonFormRow row = current();
                    if (row != null && row.CanForm) actions.FormSquad?.Invoke(row);
                }, "front__button");
                hints.Attach(_form, () =>
                {
                    GarrisonFormRow row = current();
                    if (row == null) return string.Empty;
                    return row.CanForm ? "TOMA LOS HOMBRES DE LA RESERVA Y EL MATERIAL DE BASE CENTRAL. LA ESCUADRA SE INSTRUYE, MARCHA AL SECTOR Y OCUPA SU PUESTO. " + row.CostText + "." : row.Block + ".";
                });
                head.Add(_form);
                Root.Add(head);
                _spec = Ui.Text(string.Empty, "front__spec");
                _fire = Ui.Text(string.Empty, "front__spec");
                _cost = Ui.Text(string.Empty, "front__note");
                _role = Ui.Text(string.Empty, "front__note");
                _post = Ui.Text(string.Empty, "front__note");
                _block = Ui.Text(string.Empty, "front__note");
                Root.Add(_spec);
                Root.Add(_fire);
                Root.Add(_cost);
                Root.Add(_role);
                Root.Add(_post);
                Root.Add(_block);
            }

            public VisualElement Root { get; }

            public void Bind(GarrisonFormRow row)
            {
                Ui.SetText(_title, row.Title);
                Ui.SetText(_spec, row.SpecText);
                Ui.SetText(_fire, row.FireText);
                Ui.SetText(_cost, row.CostText);
                Ui.SetText(_role, row.RoleText);
                _role.style.display = row.RoleText.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.SetText(_post, row.PostText);
                Ui.SetText(_block, row.Block);
                _block.style.display = row.CanForm ? DisplayStyle.None : DisplayStyle.Flex;
                _form.SetEnabled(row.CanForm);
                Ui.Toggle(Root, "front__row--unbuilt", !row.CanForm);
            }
        }

        private sealed class PositionBlock
        {
            private readonly Label _name;
            private readonly Label _spec;
            private readonly Label _state;
            private readonly Label _job;
            private readonly Label _cost;
            private readonly VisualElement _bar;
            private readonly VisualElement _fill;
            private readonly VisualElement _jobBar;
            private readonly VisualElement _jobFill;
            private readonly Button _order;
            private readonly Button _cancel;

            public PositionBlock(Func<PerimeterPositionRow> current, FrontActions actions, HintLine hints)
            {
                Root = Ui.Box("front__row");
                VisualElement head = Ui.Box("front__head");
                _name = Ui.Text(string.Empty, "front__name");
                head.Add(_name);
                _order = Ui.Command("REPARAR", () =>
                {
                    PerimeterPositionRow row = current();
                    if (row != null && row.CanOrder) actions.Order?.Invoke(row);
                }, "front__button");
                hints.Attach(_order, () =>
                {
                    PerimeterPositionRow row = current();
                    if (row == null) return string.Empty;
                    if (!row.CanOrder) return row.OrderBlock + ".";
                    if (!row.Built) return "ENTREGA EL MATERIAL DE BASE CENTRAL. SALE CON UN DESTACAMENTO DE ZAPADORES Y LA OBRA EMPIEZA AL LLEGAR AL SECTOR. " + row.CostText + ".";
                    return "PONE LA REPARACIÓN AL FRENTE DE LAS OBRAS DEL SECTOR. SOLO MANO DE OBRA: SIN COSTE DE MATERIAL.";
                });
                head.Add(_order);
                _cancel = Ui.Command("ANULAR", () =>
                {
                    PerimeterPositionRow row = current();
                    if (row != null && row.CanCancel) actions.Cancel?.Invoke(row);
                }, "front__button");
                hints.Attach(_cancel, () =>
                {
                    PerimeterPositionRow row = current();
                    if (row == null) return string.Empty;
                    if (!row.Built) return row.JobFraction > 0 ? "ANULA LA CONSTRUCCIÓN: EL MATERIAL EMPLEADO SE PIERDE." : "ANULA LA CONSTRUCCIÓN: EL MATERIAL VUELVE A BASE CENTRAL.";
                    return "ANULA LA REPARACIÓN. SI ERA AUTOMÁTICA, SE SUSPENDE EL MANTENIMIENTO DEL SECTOR.";
                });
                head.Add(_cancel);
                Root.Add(head);
                _spec = Ui.Text(string.Empty, "front__spec");
                _state = Ui.Text(string.Empty, "front__state");
                _bar = Ui.Box("front__bar");
                _fill = Ui.Box("front__fill");
                _bar.Add(_fill);
                _job = Ui.Text(string.Empty, "front__job");
                _jobBar = Ui.Box("front__bar", "front__bar--job");
                _jobFill = Ui.Box("front__fill", "front__fill--job");
                _jobBar.Add(_jobFill);
                _cost = Ui.Text(string.Empty, "front__note");
                Root.Add(_spec);
                Root.Add(_state);
                Root.Add(_bar);
                Root.Add(_job);
                Root.Add(_jobBar);
                Root.Add(_cost);
            }

            public VisualElement Root { get; }

            public void Bind(PerimeterPositionRow row)
            {
                Ui.SetText(_name, row.Name);
                Ui.SetText(_spec, row.SpecText);
                Ui.SetText(_state, row.StateText);
                Ui.SetWidthPercent(_fill, row.Condition);
                _bar.style.display = row.Built ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.SetText(_job, row.JobText);
                _job.style.display = row.HasJob ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.SetWidthPercent(_jobFill, row.JobFraction);
                _jobBar.style.display = row.HasJob && !row.Built ? DisplayStyle.Flex : DisplayStyle.None;
                Ui.SetText(_cost, row.CostText);
                _cost.style.display = row.Built ? DisplayStyle.None : DisplayStyle.Flex;
                if (_order.text != row.OrderLabel) _order.text = row.OrderLabel;
                bool showOrder = !(row.Built && row.Condition >= 1 - 1e-9 && !row.HasJob) && !(!row.Built && row.HasJob);
                _order.style.display = showOrder ? DisplayStyle.Flex : DisplayStyle.None;
                _order.SetEnabled(row.CanOrder);
                _cancel.style.display = row.HasJob ? DisplayStyle.Flex : DisplayStyle.None;
                _cancel.SetEnabled(row.CanCancel);
                Ui.Toggle(Root, "front__row--unbuilt", !row.Built);
                Ui.Toggle(Root, "front__row--weak", row.Built && !row.Disabled && row.Condition < 0.5);
                Ui.Toggle(Root, "front__row--breach", row.Disabled);
                Ui.Toggle(Root, "front__row--work", row.Working || row.InTransit);
            }
        }
    }
}
