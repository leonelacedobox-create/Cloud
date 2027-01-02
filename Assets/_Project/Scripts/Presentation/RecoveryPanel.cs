using System;
using System.Collections.Generic;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Integrity;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Combat.Recovery;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;

namespace Retaguardia.Presentation
{
    /// <summary>Fase del panel de recaptura del sector seleccionado.</summary>
    public enum RecoveryMode : byte
    {
        /// <summary>Sector caído sin operación: se prepara la fuerza.</summary>
        Planning = 0,

        /// <summary>Operación de recaptura en curso.</summary>
        Operation = 1,

        /// <summary>Sector recuperado en consolidación del interior.</summary>
        Consolidating = 2,
    }

    /// <summary>Plan de recaptura que se puede elegir.</summary>
    public sealed class RecoveryPlanRow
    {
        public string Id { get; internal set; } = string.Empty;

        /// <summary>"ASALTO INMEDIATO".</summary>
        public string Name { get; internal set; } = string.Empty;

        /// <summary>"ALISTAMIENTO 1 H · ASALTO 1 H 30 MIN · 10 INFECTADOS POR PUNTO · BAJAS 12 % · VUELVE CON EL 25 % DE CONTROL".</summary>
        public string Text { get; internal set; } = string.Empty;

        public string Description { get; internal set; } = string.Empty;

        public bool Selected { get; internal set; }

        public bool Locked { get; internal set; }
    }

    /// <summary>Escuadra tipo de tiro directo para la fuerza de recaptura.</summary>
    public sealed class RecoveryForceRow
    {
        public string Id { get; internal set; } = string.Empty;

        /// <summary>"FUSILEROS · 8 HOMBRES · POTENCIA 4.3".</summary>
        public string Title { get; internal set; } = string.Empty;

        /// <summary>Escuadras de este tipo en la fuerza.</summary>
        public int Count { get; internal set; }

        public bool CanAdd { get; internal set; }

        public bool CanRemove { get; internal set; }

        /// <summary>Por qué no se puede añadir otra (vacío si se puede).</summary>
        public string AddBlock { get; internal set; } = string.Empty;
    }

    /// <summary>
    /// Panel "RECAPTURA DEL SECTOR" de la pestaña FRENTE (0.0.47). Sector caído: infestación con su
    /// ritmo y su tope, planes de recaptura, composición de la fuerza por escuadra tipo (con FUERZA
    /// PROPUESTA), estimación de la relación de fuerzas y de la probabilidad de éxito con la
    /// infestación prevista al asalto, potencia necesaria para el 50 % y el 90 %, material y hombres de
    /// la reserva, y ORDENAR RECAPTURA. Con una operación en curso: fase, avance, fuerza, relación de
    /// fuerzas y SUSPENDER (salvo en pleno asalto). Tras la recaptura: consolidación del interior.
    /// Siempre: último balance de recaptura, asientos de operaciones y totales.
    /// </summary>
    public sealed class RecoveryPanel
    {
        /// <summary>Probabilidad que busca la fuerza propuesta.</summary>
        public const double SuggestedChance = 0.85;

        private readonly List<RecoveryPlanRow> _plans = new List<RecoveryPlanRow>();
        private readonly List<RecoveryForceRow> _force = new List<RecoveryForceRow>();
        private readonly List<string> _history = new List<string>();
        private readonly Dictionary<string, int> _counts = new Dictionary<string, int>(StringComparer.Ordinal);

        // 0.0.94: los textos se componen aquí y solo se crea la cadena cuando dice otra cosa; las listas de trabajo y el
        // material de la fuerza (con su firma: plan y escuadras) se conservan entre refrescos.
        private readonly TextComposer _text = new TextComposer(256);
        private readonly List<SquadDefinition> _types = new List<SquadDefinition>();
        private readonly List<SquadDefinition> _ids = new List<SquadDefinition>();
        private readonly List<SquadDefinition> _order = new List<SquadDefinition>();
        private readonly TextKey _costKey = new TextKey();
        private ItemBundle _cost = ItemBundle.Empty;
        private string _sectorId = string.Empty;
        private bool _suggested;

        private static readonly Comparison<SquadDefinition> ByPower = (a, b) =>
        {
            double pa = RecoveryState.PowerOf(a, 1), pb = RecoveryState.PowerOf(b, 1);
            return pa != pb ? pb.CompareTo(pa) : string.CompareOrdinal(a.Id, b.Id);
        };

        public bool Visible { get; private set; }

        public RecoveryMode Mode { get; private set; }

        /// <summary>Sector del panel.</summary>
        public string SectorId => _sectorId;

        /// <summary>Plan elegido (solo presentación).</summary>
        public string PlanId { get; private set; } = string.Empty;

        /// <summary>"118 INFECTADOS EN EL INTERIOR · +4 POR HORA · TOPE 240 · OCUPADO DESDE HACE 6 H 20 MIN".</summary>
        public string InfestationText { get; private set; } = string.Empty;

        /// <summary>Infestación frente a su tope (0–1).</summary>
        public double Infestation { get; private set; }

        public IReadOnlyList<RecoveryPlanRow> Plans => _plans;

        public IReadOnlyList<RecoveryForceRow> Force => _force;

        /// <summary>"FUERZA: 3 ESCUADRAS, 20 HOMBRES · POTENCIA 13.4 · INFESTACIÓN AL ASALTO 126 (EN 1 H 36 MIN)".</summary>
        public string ForceText { get; private set; } = string.Empty;

        /// <summary>"RELACIÓN DE FUERZAS 1.1 · PROBABILIDAD DE ÉXITO 57 %".</summary>
        public string OddsText { get; private set; } = string.Empty;

        /// <summary>Probabilidad estimada de éxito (0–1).</summary>
        public double Chance { get; private set; }

        /// <summary>"PARA EL 50 %: POTENCIA 12.6 · PARA EL 90 %: 19.4 · SEGURO DESDE 31.5".</summary>
        public string GuideText { get; private set; } = string.Empty;

        /// <summary>"MATERIAL: 120 L DE COMBUSTIBLE, 48 REPUESTOS, 180 CHATARRA · RESERVA 24 HOMBRES".</summary>
        public string CostText { get; private set; } = string.Empty;

        /// <summary>"SI TIENE ÉXITO: …  SI SE RECHAZA: …".</summary>
        public string OutcomeText { get; private set; } = string.Empty;

        public bool CanOrder { get; private set; }

        /// <summary>Por qué no se puede ordenar (vacío si se puede).</summary>
        public string OrderBlock { get; private set; } = string.Empty;

        /// <summary>"ASALTO INMEDIATO · MARCHA A LA BASE DE PARTIDA · ASALTO EN 25 MIN".</summary>
        public string OperationText { get; private set; } = string.Empty;

        /// <summary>Avance de la operación desde la orden hasta la resolución (0–1).</summary>
        public double Progress { get; private set; }

        /// <summary>"PN-1, PN-2, PN-3 · 24 HOMBRES · POTENCIA 13.4".</summary>
        public string OperationForce { get; private set; } = string.Empty;

        public bool CanCancel { get; private set; }

        /// <summary>Por qué no se puede suspender (vacío si se puede).</summary>
        public string CancelBlock { get; private set; } = string.Empty;

        /// <summary>"CONSOLIDACIÓN DEL INTERIOR: +3 PUNTOS/H · QUEDAN 5 H 10 MIN · GANADOS 9".</summary>
        public string ConsolidationText { get; private set; } = string.Empty;

        /// <summary>Balance de la última recaptura del sector (vacío si nunca se ha recuperado).</summary>
        public string RecoveryText { get; private set; } = string.Empty;

        /// <summary>Asientos de las últimas operaciones, de la más reciente a la más antigua.</summary>
        public IReadOnlyList<string> History => _history;

        /// <summary>"DESDE EL ENLACE: 2 OPERACIONES · 1 SECTOR RECUPERADO · 1 ASALTO RECHAZADO · …".</summary>
        public string TotalsText { get; private set; } = string.Empty;

        public bool Alert { get; private set; }

        /// <summary>Escuadras tipo de la fuerza elegida, repetidas por su número.</summary>
        public IReadOnlyList<string> ForceIds()
        {
            var ids = new List<string>();
            for (int i = 0; i < _force.Count; i++)
            {
                for (int k = 0; k < _force[i].Count; k++) ids.Add(_force[i].Id);
            }

            return ids;
        }

        internal string Shape()
        {
            if (!Visible) return "-";
            return "R" + (int)Mode + "/" + _plans.Count + "/" + _force.Count + "/" + _history.Count;
        }

        /// <summary>El mismo texto que <see cref="Shape"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.94).</summary>
        internal TextComposer AddShape(TextComposer into)
        {
            if (!Visible) return into.Add('-');
            return into.Add('R').Add((int)Mode).Add('/').Add(_plans.Count).Add('/').Add(_force.Count).Add('/').Add(_history.Count);
        }

        // ---------------------------------------------------------------- Elección (solo presentación)

        public void SelectPlan(string planId)
        {
            if (string.IsNullOrEmpty(planId)) return;
            PlanId = planId;
            LocalRevision++;
        }

        public void Add(string squadId)
        {
            int n;
            _counts.TryGetValue(squadId, out n);
            _counts[squadId] = n + 1;
            _suggested = true;
            LocalRevision++;
        }

        public void Remove(string squadId)
        {
            int n;
            if (!_counts.TryGetValue(squadId, out n) || n <= 0) return;
            _counts[squadId] = n - 1;
            _suggested = true;
            LocalRevision++;
        }

        /// <summary>Vuelve a proponer la fuerza en el próximo refresco.</summary>
        public void Suggest()
        {
            _suggested = false;
            LocalRevision++;
        }

        /// <summary>Cuenta las elecciones del jugador (plan, fuerza): entra en la firma de refresco del frente.</summary>
        internal int LocalRevision { get; private set; }

        // ---------------------------------------------------------------- Refresco

        internal void Refresh(GameManager game, FrontSector front)
        {
            RecoveryState state;
            SectorInfestation inf;
            if (game == null || front == null || !game.Context.Services.TryGet(out state) || !state.Configured || !state.Integrity.Active || (inf = state.Of(front)) == null)
            {
                Hide();
                return;
            }

            if (front.Sector.Id != _sectorId)
            {
                _sectorId = front.Sector.Id;
                _counts.Clear();
                _suggested = false;
            }

            long minute = state.Perimeter.Minute;
            RecaptureOperation op = state.OperationIn(front);
            SectorIntegrity s = state.Integrity.Of(front);
            bool consolidating = !front.Fallen && inf.Consolidating(minute);
            Visible = front.Fallen || op != null || consolidating;
            BindHistory(state, minute);
            RecoveryText = s != null ? s.RecoveryText : string.Empty;
            if (!Visible)
            {
                Clear();
                return;
            }

            Alert = front.Fallen;
            Mode = op != null ? RecoveryMode.Operation : front.Fallen ? RecoveryMode.Planning : RecoveryMode.Consolidating;
            TextComposer t = _text;
            if (inf.Active)
            {
                RecoveryState.AddCount(t.Begin(), inf.Infected).Add(" INFECTADOS EN EL INTERIOR · ");
                if (inf.Infected >= inf.Cap - 1e-9) t.Add("EN SU TOPE");
                else RecoveryState.AddCount(AddRate(t.Add('+'), inf.Rate).Add(" POR HORA · TOPE "), inf.Cap);
                SectorStatusPanel.AddAgo(t.Add(" · OCUPADO DESDE HACE "), minute - Math.Max(0, inf.Since));
                if (inf.Repulses > 0) t.Add(" · ").Add(inf.Repulses).Add(inf.Repulses == 1 ? " ASALTO RECHAZADO" : " ASALTOS RECHAZADOS");
                InfestationText = t.Text(InfestationText);
            }
            else
            {
                InfestationText = string.Empty;
            }

            Infestation = inf.Active && inf.Cap > 0 ? Math.Min(1, inf.Infected / inf.Cap) : 0;
            if (consolidating)
            {
                AddRate(t.Begin().Add("CONSOLIDACIÓN DEL INTERIOR: +"), inf.ConsolidateRate).Add(" PUNTOS DE CONTROL/H · QUEDAN ");
                RecoveryState.AddCount(SectorStatusPanel.AddAgo(t, inf.ConsolidateUntil - minute).Add(" · GANADOS "), inf.Consolidated).Add(" · CONTROL ");
                if (s != null) SectorIntegrityState.AddPoints(t, s.Control);
                else t.Add('-');
                if (s != null && s.Shielding(minute))
                {
                    SectorIntegrityState.AddPercent(t.Add(" · INFILTRACIONES −"), s.Shield).Add(" DE CONTROL");
                    if (s.Shielded > 0) RecoveryState.AddCount(t.Add(" ("), s.Shielded).Add(" PUNTOS CONTENIDOS)");
                }

                ConsolidationText = t.Text(ConsolidationText);
            }
            else
            {
                ConsolidationText = string.Empty;
            }

            if (op != null) BindOperation(state, op);
            else ClearOperation();
            if (Mode == RecoveryMode.Planning) BindPlanning(game, state, front, inf);
            else ClearPlanning();
        }

        private void BindPlanning(GameManager game, RecoveryState state, FrontSector front, SectorInfestation inf)
        {
            IUnlockQuery unlocks;
            bool hasUnlocks = game.Context.Services.TryGet(out unlocks);
            while (_plans.Count < state.Catalog.RecoveryPlans.Count) _plans.Add(new RecoveryPlanRow());
            while (_plans.Count > state.Catalog.RecoveryPlans.Count) _plans.RemoveAt(_plans.Count - 1);
            RecoveryPlanDefinition plan = null;
            if (PlanId.Length == 0 || !state.Catalog.RecoveryPlans.TryGet(PlanId, out plan)) plan = state.Catalog.RecoveryPlans[0];
            PlanId = plan.Id;
            TextComposer t = _text;
            for (int i = 0; i < _plans.Count; i++)
            {
                RecoveryPlanDefinition p = state.Catalog.RecoveryPlans[i];
                RecoveryPlanRow row = _plans[i];
                row.Id = p.Id;
                row.Name = p.Name;
                row.Description = p.Description;
                row.Selected = p == plan;
                row.Locked = p.Unlock.Length > 0 && (!hasUnlocks || !unlocks.IsUnlocked(p.Unlock));
                SectorStatusPanel.AddAgo(SectorStatusPanel.AddAgo(t.Begin().Add("ALISTAMIENTO "), (long)Math.Round(p.PrepHours * 60)).Add(" · ASALTO "), (long)Math.Round(p.AssaultHours * 60)).Add(" · ");
                SectorIntegrityState.AddPercent(AddRate(t, p.Power).Add(" INFECTADOS POR PUNTO · FORTUNA ±"), p.Spread).Add(" · ").Add(p.MinSquads).Add('–').Add(p.MaxSquads).Add(" ESCUADRAS · VUELVE CON EL ");
                row.Text = SectorIntegrityState.AddPercent(t, p.Control / 100).Add(" DE CONTROL").Text(row.Text);
            }

            GarrisonState garrison = state.Garrison;
            int slots = Math.Max(0, front.Definition.GarrisonSlots - front.Squads.Count);
            int limit = Math.Min(plan.MaxSquads, slots);
            double veteran = garrison.ReserveFactor;
            double lead = RecoveryState.LeadMinutes(plan, front);
            double expected = state.Projected(inf, lead);
            List<SquadDefinition> types = _types;
            types.Clear();
            foreach (SquadDefinition d in state.Catalog.Squads)
            {
                if (d.Indirect) continue;
                if (d.Unlock.Length > 0 && (!hasUnlocks || !unlocks.IsUnlocked(d.Unlock))) continue;
                types.Add(d);
            }

            if (!_suggested) Propose(types, plan, expected, veteran, limit, garrison.ReserveCount);
            int squads = 0, men = 0;
            double power = 0;
            for (int i = 0; i < types.Count; i++)
            {
                int n;
                _counts.TryGetValue(types[i].Id, out n);
                squads += n;
                men += n * types[i].Men;
                power += n * RecoveryState.PowerOf(types[i], veteran);
            }

            while (_force.Count < types.Count) _force.Add(new RecoveryForceRow());
            while (_force.Count > types.Count) _force.RemoveAt(_force.Count - 1);
            for (int i = 0; i < types.Count; i++)
            {
                SquadDefinition d = types[i];
                RecoveryForceRow row = _force[i];
                int n;
                _counts.TryGetValue(d.Id, out n);
                row.Id = d.Id;
                row.Count = n;
                row.Title = AddRate(t.Begin().Add(d.Name).Add(" · ").Add(d.Men).Add(" HOMBRES · POTENCIA "), RecoveryState.PowerOf(d, veteran)).Text(row.Title);
                row.CanRemove = n > 0;
                if (squads >= limit)
                {
                    if (limit < plan.MaxSquads) t.Begin().Add("SIN MÁS PLAZAS EN EL SECTOR (").Add(front.Definition.GarrisonSlots).Add(')');
                    else t.Begin().Add("EL PLAN ADMITE ").Add(plan.MaxSquads).Add(" ESCUADRAS");
                    row.AddBlock = t.Text(row.AddBlock);
                }
                else if (men + d.Men > garrison.ReserveCount)
                {
                    row.AddBlock = t.Begin().Add("RESERVA INSUFICIENTE (").Add(garrison.ReserveCount).Add(" HOMBRES)").Text(row.AddBlock);
                }
                else
                {
                    row.AddBlock = string.Empty;
                }

                row.CanAdd = row.AddBlock.Length == 0;
            }

            // El material de la fuerza, con su firma: el plan y cuántas escuadras de cada tipo (0.0.94).
            List<SquadDefinition> ids = _ids;
            ids.Clear();
            _costKey.Begin().AddRef(plan);
            for (int i = 0; i < types.Count; i++)
            {
                int n;
                _counts.TryGetValue(types[i].Id, out n);
                _costKey.AddRef(types[i]).Add(n);
                for (int k = 0; k < n; k++) ids.Add(types[i]);
            }

            if (_costKey.Changed()) _cost = RecoveryResults.CostOf(plan, ids);

            double ratio = RecoveryState.RatioOf(power, plan, expected);
            Chance = squads > 0 ? RecoveryState.ChanceOf(ratio, plan) : 0;
            t.Begin().Add("FUERZA: ").Add(squads).Add(squads == 1 ? " ESCUADRA, " : " ESCUADRAS, ").Add(men).Add(" HOMBRES · POTENCIA ");
            RecoveryState.AddCount(AddRate(t, power).Add(" · INFESTACIÓN PREVISTA AL ASALTO "), expected).Add(" (EN ");
            ForceText = SectorStatusPanel.AddAgo(t, (long)Math.Round(lead)).Add(')').Text(ForceText);
            if (squads > 0)
            {
                RecoveryState.AddRatio(t.Begin().Add("RELACIÓN DE FUERZAS "), ratio).Add(" · PROBABILIDAD DE ÉXITO ");
                OddsText = SectorIntegrityState.AddPercent(t, Chance).Text(OddsText);
            }
            else
            {
                OddsText = "SIN FUERZA: AÑADA ESCUADRAS";
            }

            AddRate(AddRate(t.Begin().Add("PARA EL 50 %: POTENCIA "), RecoveryState.PowerFor(0.5, plan, expected)).Add(" · PARA EL 90 %: "), RecoveryState.PowerFor(0.9, plan, expected));
            GuideText = AddRate(t.Add(" · ÉXITO SEGURO DESDE "), RecoveryState.PowerFor(1, plan, expected)).Text(GuideText);
            ItemBundle cost = _cost;
            EconomyState economy;
            bool material = game.Context.Services.TryGet(out economy) && economy.Base.CanAfford(cost);
            t.Begin().Add("MATERIAL: ");
            if (cost.IsEmpty) t.Add("NINGUNO");
            else cost.AddDescribe(t, state.Catalog.Items);
            t.Add(" · RESERVA ").Add(garrison.ReserveCount).Add(" HOMBRES");
            if (men > 0) t.Add(" (LA FUERZA TOMA ").Add(men).Add(')');
            CostText = t.Text(CostText);
            SectorStatusDefinition red = state.Integrity.Definition(SectorStatus.Red);
            t.Begin().Add("SI TIENE ÉXITO: EL SECTOR VUELVE EN ").Add(red != null ? red.Name : "ROJO").Add(" CON EL ");
            SectorIntegrityState.AddPercent(t, plan.Control / 100).Add(" DE CONTROL, LA FUERZA QUEDA DE GUARNICIÓN, ");
            if (plan.ConsolidateHours > 0)
            {
                AddRate(SectorStatusPanel.AddAgo(t.Add("CONSOLIDA "), (long)Math.Round(plan.ConsolidateHours * 60)).Add(" A +"), plan.ConsolidatePerHour).Add("/H");
                if (plan.Shield > 0) SectorIntegrityState.AddPercent(t.Add(" CONTENIENDO EL "), plan.Shield).Add(" DE CADA INFILTRACIÓN");
                t.Add(", ");
            }

            if (plan.Restore > 0) SectorIntegrityState.AddPercent(t.Add("LAS RUINAS QUEDAN EN SERVICIO AL "), plan.Restore).Add(", ");
            SectorIntegrityState.AddPercent(t.Add("LOS ZAPADORES REHACEN LAS POSICIONES Y EL PUESTO SE REABRE VACÍO. SI SE RECHAZA: LA FUERZA SE REPLIEGA CON MÁS BAJAS ("), plan.FailLoss)
                .Add(" POR HOMBRE CON R 1) Y LA INFESTACIÓN BAJA HASTA UN ");
            OutcomeText = SectorIntegrityState.AddPercent(t, plan.MaxRepulse).Text(OutcomeText);

            RecoveryPlanRow selected = null;
            for (int i = 0; i < _plans.Count; i++) if (_plans[i].Selected) selected = _plans[i];
            OrderBlock = game.State != GameState.Running ? "SIMULACIÓN DETENIDA"
                : selected != null && selected.Locked ? "PLAN SIN AUTORIZAR"
                : squads < plan.MinSquads ? t.Begin().Add("EL PLAN EXIGE AL MENOS ").Add(plan.MinSquads).Add(" ESCUADRAS").Text(OrderBlock)
                : squads > limit ? "DEMASIADAS ESCUADRAS PARA EL PLAN O EL SECTOR"
                : men > garrison.ReserveCount ? "RESERVA INSUFICIENTE EN BASE CENTRAL"
                : !material ? "MATERIAL INSUFICIENTE EN BASE CENTRAL"
                : string.Empty;
            CanOrder = OrderBlock.Length == 0;
        }

        /// <summary>
        /// Fuerza propuesta: la menor que alcanza <see cref="SuggestedChance"/>, escuadras de más potencia
        /// primero (las plazas del sector son el límite) y, si la reserva no da para ellas, las de menos
        /// hombres que quepan; dentro de las plazas, del plan y de la reserva. Si no llega, la mayor posible.
        /// </summary>
        private void Propose(List<SquadDefinition> types, RecoveryPlanDefinition plan, double expected, double veteran, int limit, int reserve)
        {
            _counts.Clear();
            _suggested = true;
            List<SquadDefinition> order = _order;
            order.Clear();
            order.AddRange(types);
            order.Sort(ByPower);
            double target = RecoveryState.PowerFor(SuggestedChance, plan, expected), power = 0;
            int squads = 0, men = 0;
            while (squads < limit && (power < target || squads < plan.MinSquads))
            {
                SquadDefinition pick = null;
                for (int i = 0; i < order.Count && pick == null; i++) if (men + order[i].Men <= reserve) pick = order[i];
                if (pick == null) break;
                int n;
                _counts.TryGetValue(pick.Id, out n);
                _counts[pick.Id] = n + 1;
                squads++;
                men += pick.Men;
                power += RecoveryState.PowerOf(pick, veteran);
            }
        }

        private void BindOperation(RecoveryState state, RecaptureOperation op)
        {
            double total = op.Plan.PrepHours * 60 + GarrisonState.TransitMinutes(op.Sector) + op.Plan.AssaultHours * 60;
            double done;
            switch (op.Phase)
            {
                case RecapturePhase.Staging:
                    done = op.Plan.PrepHours * 60 - op.Remaining;
                    break;
                case RecapturePhase.March:
                    done = op.Plan.PrepHours * 60 + GarrisonState.TransitMinutes(op.Sector) - op.Remaining;
                    break;
                default:
                    done = total - op.Remaining;
                    break;
            }

            Progress = total > 0 ? Math.Max(0, Math.Min(1, done / total)) : 0;
            string next = op.Phase == RecapturePhase.Staging ? "MARCHA EN " : op.Phase == RecapturePhase.March ? "ASALTO EN " : "RESOLUCIÓN EN ";
            TextComposer t = _text;
            t.Begin().Add(op.Plan.Name).Add(" · ").Add(RecoveryState.PhaseText(op.Phase)).Add(" · ").Add(next);
            OperationText = SectorStatusPanel.AddAgo(t, (long)Math.Ceiling(op.Remaining)).Text(OperationText);
            int men = 0;
            t.Begin();
            for (int k = 0; k < op.Squads.Count; k++)
            {
                if (k > 0) t.Add(", ");
                t.Add(op.Squads[k].Callsign);
                men += op.Squads[k].Present;
            }

            bool assault = op.Phase == RecapturePhase.Assault;
            AddRate(t.Add(" · ").Add(men).Add(" HOMBRES · POTENCIA "), op.Power).Add(" · ");
            if (assault) RecoveryState.AddCount(t.Add("CONTRA "), op.Engaged).Add(" INFECTADOS · ");
            SectorIntegrityState.AddPercent(RecoveryState.AddRatio(t.Add("RELACIÓN DE FUERZAS "), op.Ratio).Add(" · ÉXITO "), op.Chance).Add(assault ? " AL INICIO DEL ASALTO" : " ESTIMADO AL ORDENAR");
            OperationForce = t.Text(OperationForce);
            CanCancel = !assault;
            CancelBlock = assault ? "ASALTO EN CURSO: NO SE PUEDE SUSPENDER" : string.Empty;
        }

        private void BindHistory(RecoveryState state, long minute)
        {
            // Cada asiento conserva su cadena mientras dice lo mismo (0.0.94).
            TextComposer t = _text;
            int n = 0;
            for (int i = state.History.Count - 1; i >= 0 && n < 6; i--, n++)
            {
                RecaptureRecord r = state.History[i];
                SectorStatusPanel.AddAgo(t.Begin().Add("HACE "), minute - r.Resolved).Add(" · ").Add(r.Sector).Add(" · ").Add(r.Plan).Add(" · ").Add(RecoveryState.OutcomeText(r.Outcome));
                if (r.Outcome != RecaptureOutcome.Cancelled)
                {
                    SectorIntegrityState.AddPercent(RecoveryState.AddRatio(t.Add(" · R "), r.Ratio).Add(" ("), r.Chance).Add(") · ").Add(r.Squads).Add(" ESCUADRAS, ")
                        .Add(r.Men).Add(" HOMBRES · BAJAS ").Add(r.Killed).Add(" MUERTOS, ").Add(r.Evacuated + r.Wounded).Add(" HERIDOS · ");
                    RecoveryState.AddCount(t, r.Cleared).Add(" INFECTADOS BATIDOS");
                    if (r.Outcome == RecaptureOutcome.Repulsed) RecoveryState.AddCount(t.Add(", QUEDAN "), r.Left);
                }

                if (n < _history.Count) _history[n] = t.Text(_history[n]);
                else _history.Add(t.ToString());
            }

            if (_history.Count > n) _history.RemoveRange(n, _history.Count - n);
            t.Begin().Add("DESDE EL ENLACE: ").Add(state.TotalOrdered).Add(state.TotalOrdered == 1 ? " OPERACIÓN DE RECAPTURA · " : " OPERACIONES DE RECAPTURA · ").Add(state.TotalRecaptured)
                .Add(state.TotalRecaptured == 1 ? " SECTOR RECUPERADO · " : " SECTORES RECUPERADOS · ").Add(state.TotalRepulsed).Add(state.TotalRepulsed == 1 ? " ASALTO RECHAZADO · " : " ASALTOS RECHAZADOS · ")
                .Add(state.TotalCancelled).Add(state.TotalCancelled == 1 ? " SUSPENDIDA · " : " SUSPENDIDAS · ").Add("BAJAS ").Add(state.TotalKilled).Add(" MUERTOS, ").Add(state.TotalEvacuated + state.TotalWounded)
                .Add(" HERIDOS · ");
            TotalsText = RecoveryState.AddCount(t, state.TotalCleared).Add(" INFECTADOS BATIDOS").Text(TotalsText);
        }

        private void Hide()
        {
            Visible = false;
            _history.Clear();
            RecoveryText = string.Empty;
            TotalsText = string.Empty;
            Clear();
        }

        private void Clear()
        {
            Alert = false;
            InfestationText = ConsolidationText = string.Empty;
            Infestation = 0;
            ClearOperation();
            ClearPlanning();
        }

        private void ClearOperation()
        {
            OperationText = OperationForce = CancelBlock = string.Empty;
            Progress = 0;
            CanCancel = false;
        }

        private void ClearPlanning()
        {
            _plans.Clear();
            _force.Clear();
            ForceText = OddsText = GuideText = CostText = OutcomeText = OrderBlock = string.Empty;
            Chance = 0;
            CanOrder = false;
        }

        /// <summary>Una cadencia o una potencia: sin decimales desde 100, con uno como mucho por debajo (0.0.94: compuesta en <paramref name="into"/>).</summary>
        private static TextComposer AddRate(TextComposer into, double v) => into.Add(v, v >= 100 ? "0" : "0.#");

        // ---------------------------------------------------------------- Órdenes

        public static OrderRecaptureCommand Order(GameManager game, RecoveryPanel panel)
        {
            if (game == null || panel == null || !panel.Visible || panel.Mode != RecoveryMode.Planning || !panel.CanOrder || game.State != GameState.Running) return null;
            var cmd = new OrderRecaptureCommand(panel.SectorId, panel.PlanId, panel.ForceIds());
            game.Enqueue(cmd);
            return cmd;
        }

        public static CancelRecaptureCommand Cancel(GameManager game, RecoveryPanel panel)
        {
            if (game == null || panel == null || !panel.Visible || panel.Mode != RecoveryMode.Operation || !panel.CanCancel || game.State != GameState.Running) return null;
            var cmd = new CancelRecaptureCommand(panel.SectorId);
            game.Enqueue(cmd);
            return cmd;
        }
    }
}
