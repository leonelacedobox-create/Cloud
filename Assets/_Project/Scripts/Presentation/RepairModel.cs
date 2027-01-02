using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Repair;

namespace Retaguardia.Presentation
{
    /// <summary>Trabajo del taller del parque, en el foso o en cola.</summary>
    public sealed class RepairJobRow
    {
        public int Serial { get; internal set; }

        public string Title { get; internal set; } = string.Empty;

        public string WorkText { get; internal set; } = string.Empty;

        public string StateText { get; internal set; } = string.Empty;

        public string CostText { get; internal set; } = string.Empty;

        public double Progress { get; internal set; }

        public bool Working { get; internal set; }

        public bool Short { get; internal set; }

        public bool Auto { get; internal set; }

        public bool CanPromote { get; internal set; }
    }

    /// <summary>Unidad del parque fuera del taller con su desgaste y el trabajo que le corresponde.</summary>
    public sealed class RepairUnitRow
    {
        public int Serial { get; internal set; }

        public string Title { get; internal set; } = string.Empty;

        public string StateText { get; internal set; } = string.Empty;

        public string WearText { get; internal set; } = string.Empty;

        public string EstimateText { get; internal set; } = string.Empty;

        public double Condition { get; internal set; }

        public double ServiceFraction { get; internal set; }

        public bool Overdue { get; internal set; }

        public bool Down { get; internal set; }

        public bool Worn { get; internal set; }

        public bool CanSend { get; internal set; }

        public string Block { get; internal set; } = string.Empty;
    }

    /// <summary>
    /// Panel TALLER DEL PARQUE MÓVIL (0.0.35): fosos y ritmo, política automática, trabajos con su
    /// avance, espera y material, y las unidades del parque con chasis, revisión, efectos del
    /// desgaste y el trabajo que les toca o su bloqueo.
    /// </summary>
    public sealed class RepairModel
    {
        /// <summary>Chasis por debajo del cual una unidad se marca como desgastada.</summary>
        public const double WornThreshold = 0.6;

        private readonly List<RepairJobRow> _jobs = new List<RepairJobRow>();
        private readonly List<RepairUnitRow> _units = new List<RepairUnitRow>();
        private readonly List<FleetUnit> _sorted = new List<FleetUnit>();
        private int _shape = -1;
        private readonly RefreshGate _gate = new RefreshGate();
        private readonly TextComposer _text = new TextComposer(256);

        // El plan de cada unidad (0.0.93): solo depende de su tipo, su chasis y si la revisión está vencida, así que se
        // guarda por indicativo mientras no cambian, sin volver a crear sus listas y su lote en cada recomposición.
        private readonly Dictionary<int, PlanEntry> _plans = new Dictionary<int, PlanEntry>();

        private sealed class PlanEntry
        {
            public VehicleDefinition Definition;
            public double Condition;
            public bool Overdue;
            public RepairPlan Plan;
        }

        /// <summary>Veces que el panel ha recompuesto sus textos (0.0.93): la puerta de refresco lo deja en su sitio si nada cambia.</summary>
        public int Compositions { get; private set; }

        public bool Visible { get; private set; }

        public bool Alert { get; private set; }

        public string StatusText { get; private set; } = string.Empty;

        public string BaysText { get; private set; } = string.Empty;

        public string PolicyText { get; private set; } = string.Empty;

        public string ServicesText { get; private set; } = string.Empty;

        public RepairPolicy Policy { get; private set; }

        public bool Services { get; private set; }

        public string SummaryText { get; private set; } = string.Empty;

        public string EmptyText { get; private set; } = string.Empty;

        public IReadOnlyList<RepairJobRow> Jobs => _jobs;

        public IReadOnlyList<RepairUnitRow> Units => _units;

        public int StructureRevision { get; private set; }

        public void Refresh(GameManager game)
        {
            RepairState state;
            FleetState fleet;
            EconomyState economy;
            if (game == null || !game.Context.Services.TryGet(out state) || !game.Context.Services.TryGet(out fleet) || !game.Context.Services.TryGet(out economy))
            {
                Visible = false;
                _gate.Reset();
                return;
            }

            SimulationContext context = game.Context;
            Visible = RepairOps.IsActive(context);
            if (!Visible)
            {
                _gate.Reset();
                return;
            }

            // Puerta de refresco (0.0.93): la firma común de la logística.
            _gate.Begin(game);
            LogisticsSignature.Add(_gate, game.Context);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            Compositions++;
            // Al recomponer, los textos se componen en un búfer y conservan la cadena que dice lo mismo (0.0.93).
            TextComposer t = _text;
            Policy = state.Policy;
            Services = state.Services;
            PolicyText = t.Begin().Add("REPARACIÓN AUTOMÁTICA: ").Add(RepairResults.PolicyLabel(state.Policy)).Text(PolicyText);
            ServicesText = t.Begin().Add("REVISIONES VENCIDAS: ").Add(state.Services ? "AUTOMÁTICAS" : "POR ORDEN").Text(ServicesText);
            BaysText = t.Begin().Add("FOSOS ").Add(state.Bays).Add(" · RITMO DE TRABAJO ").Add(state.Speed * 100, "0").Add(" %").Text(BaysText);

            BindJobs(state, fleet, economy);
            BindUnits(state, fleet, economy);

            int overdue = 0, down = 0, worn = 0;
            double sum = 0;
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                FleetUnit u = fleet.Units[i];
                sum += u.Condition;
                if (u.Status == FleetUnitStatus.Workshop) continue;
                if (u.ServiceOverdue) overdue++;
                if (u.Unserviceable) down++;
                else if (u.Condition < WornThreshold) worn++;
            }

            bool shortage = false;
            for (int i = 0; i < _jobs.Count; i++) shortage |= _jobs[i].Short;
            t.Begin().Add("TALLER DEL PARQUE: FOSOS ").Add(state.Working).Add('/').Add(state.Bays).Add(" · EN COLA ").Add(state.Waiting);
            if (fleet.Units.Count > 0) FleetSystem.AddPercent(t.Add(" · CHASIS MEDIO "), sum / fleet.Units.Count);
            if (worn > 0) t.Add(" · ").Add(worn).Add(worn == 1 ? " DESGASTADA" : " DESGASTADAS");
            if (overdue > 0) t.Add(" · ").Add(overdue).Add(" FUERA DE REVISIÓN");
            if (down > 0) t.Add(" · ").Add(down).Add(" FUERA DE SERVICIO");
            if (shortage) t.Add(" · FALTA MATERIAL");
            StatusText = t.Text(StatusText);
            Alert = down > 0 || shortage;
            EmptyText = state.Jobs.Count == 0 ? "SIN TRABAJOS EN EL TALLER" : string.Empty;
            SummaryText = AddSummary(t.Begin(), state, economy).Text(SummaryText);

            int shape = _jobs.Count * 1000 + _units.Count;
            if (shape == _shape) return;
            _shape = shape;
            StructureRevision++;
        }

        private void BindJobs(RepairState state, FleetState fleet, EconomyState economy)
        {
            Resize(_jobs, state.Jobs.Count);
            for (int i = 0; i < state.Jobs.Count; i++)
            {
                RepairJob j = state.Jobs[i];
                FleetUnit unit = fleet.Unit(j.Serial);
                RepairJobRow r = _jobs[i];
                TextComposer t = _text;
                r.Serial = j.Serial;
                t.Begin().Add(j.Callsign);
                if (unit != null) t.Add(" · ").Add(unit.Definition.Name);
                if (j.Auto) t.Add(" · AUTOMÁTICO");
                r.Title = t.Text(r.Title);
                r.WorkText = RepairOps.AddWorkText(t.Begin(), j.Repair, j.Service, j.FromCondition, unit).Text(r.WorkText);
                r.Working = j.Started;
                r.Auto = j.Auto;
                r.Progress = j.Progress;
                r.Short = !j.Started && j.Hold.StartsWith("SIN MATERIAL", StringComparison.Ordinal);
                r.CanPromote = !j.Started && state.QueuePosition(j) > 1;
                double left = RepairOps.RealMinutes(state, j.Remaining);
                if (j.Started)
                {
                    t.Begin().Add("EN FOSO");
                    if (j.Repair && unit != null) FleetSystem.AddPercent(t.Add(" · CHASIS "), unit.Condition);
                    FleetSystem.AddHours(t.Add(" · FALTAN "), left);
                }
                else
                {
                    FleetSystem.AddHours(t.Begin().Add(j.Hold.Length > 0 ? j.Hold : "EN COLA").Add(" · "), left).Add(" DE FOSO");
                }

                r.StateText = t.Text(r.StateText);
                RepairOps.AddCostText(t.Begin().Add("MATERIAL: "), economy, j.Cost);
                if (j.Started) t.Add(" (CONSUMIDO)");
                r.CostText = t.Text(r.CostText);
            }
        }

        private void BindUnits(RepairState state, FleetState fleet, EconomyState economy)
        {
            _sorted.Clear();
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                if (fleet.Units[i].Status != FleetUnitStatus.Workshop) _sorted.Add(fleet.Units[i]);
            }

            _sorted.Sort((a, b) =>
            {
                double ka = Math.Min(a.Condition, a.ServiceOverdue ? 0.5 : 1);
                double kb = Math.Min(b.Condition, b.ServiceOverdue ? 0.5 : 1);
                return ka != kb ? ka.CompareTo(kb) : a.Serial.CompareTo(b.Serial);
            });
            Resize(_units, _sorted.Count);
            for (int i = 0; i < _sorted.Count; i++)
            {
                FleetUnit u = _sorted[i];
                RepairUnitRow r = _units[i];
                TextComposer t = _text;
                r.Serial = u.Serial;
                r.Title = t.Begin().Add(u.Callsign).Add(" · ").Add(u.Definition.Name).Text(r.Title);
                r.StateText = FleetModel.AddStatusOf(t.Begin(), u).Text(r.StateText);
                r.Condition = Math.Max(0, Math.Min(1, u.Condition));
                r.ServiceFraction = Math.Max(0, Math.Min(1, u.ServiceFraction));
                r.Overdue = u.ServiceOverdue;
                r.Down = u.Unserviceable;
                r.Worn = !u.Unserviceable && u.Condition < WornThreshold;
                r.WearText = AddWearText(t.Begin(), u).Text(r.WearText);
                // RepairOps.Check mira la situación de la unidad antes que el plan: fuera del parque o destacada, el plan no
                // cuenta, y no se calcula.
                RepairPlan plan = u.Status == FleetUnitStatus.InBase && !u.Stationed ? PlanOf(u) : default;
                RepairResult check = RepairOps.Check(state, u, plan);
                r.CanSend = check == RepairResult.Done;
                r.Block = r.CanSend ? string.Empty : RepairResults.Label(check);
                if (r.CanSend)
                {
                    RepairOps.AddWorkText(t.Begin(), plan.Repair, plan.Service, u.Condition, u).Add(" · ");
                    RepairOps.AddCostText(FleetSystem.AddHours(t, RepairOps.RealMinutes(state, plan.TotalMinutes)).Add(" DE FOSO · "), economy, plan.Cost);
                    int mark = t.Length;
                    int missing = t.Add(" · FALTAN ").Length;
                    if (RepairOps.AddMissing(t, economy, plan.Cost).Length == missing) t.Truncate(mark);
                    r.EstimateText = t.Text(r.EstimateText);
                }
                else
                {
                    r.EstimateText = t.Begin().Add("AL TALLER NO DISPONIBLE: ").Add(r.Block).Text(r.EstimateText);
                }
            }

            if (_plans.Count > 2 * fleet.Units.Count + 8) _plans.Clear();
        }

        /// <summary>El plan por orden de la unidad, como <c>RepairOps.Plan(u, false)</c>, guardado mientras no cambian su tipo, su chasis ni su revisión.</summary>
        private RepairPlan PlanOf(FleetUnit u)
        {
            PlanEntry entry;
            if (!_plans.TryGetValue(u.Serial, out entry))
            {
                entry = new PlanEntry();
                _plans.Add(u.Serial, entry);
            }
            else if (entry.Definition == u.Definition && entry.Condition.Equals(u.Condition) && entry.Overdue == u.ServiceOverdue)
            {
                return entry.Plan;
            }

            entry.Definition = u.Definition;
            entry.Condition = u.Condition;
            entry.Overdue = u.ServiceOverdue;
            entry.Plan = RepairOps.Plan(u, false);
            return entry.Plan;
        }

        /// <summary>"CHASIS 62 % · REVISIÓN 1320/1500 KM · MARCHA −10 % · CONSUMO +11 %".</summary>
        public static string WearText(FleetUnit u)
        {
            var sb = new StringBuilder("CHASIS ").Append(FleetSystem.Percent(u.Condition)).Append(" · REVISIÓN ").Append(RepairOps.ServiceText(u));
            double speed = 1 - u.SpeedFactor;
            double fuel = u.FuelFactor - 1;
            if (speed >= 0.005) sb.Append(" · MARCHA −").Append(FleetSystem.Percent(speed));
            if (fuel >= 0.005) sb.Append(" · CONSUMO +").Append(FleetSystem.Percent(fuel));
            if (u.ServiceOverdue) sb.Append(" · FUERA DE REVISIÓN: DESGASTE Y AVERÍAS ×1.5");
            return sb.ToString();
        }

        /// <summary>El mismo texto que <see cref="WearText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.93).</summary>
        public static TextComposer AddWearText(TextComposer into, FleetUnit u)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            RepairOps.AddServiceText(FleetSystem.AddPercent(into.Add("CHASIS "), u.Condition).Add(" · REVISIÓN "), u);
            double speed = 1 - u.SpeedFactor;
            double fuel = u.FuelFactor - 1;
            if (speed >= 0.005) FleetSystem.AddPercent(into.Add(" · MARCHA −"), speed);
            if (fuel >= 0.005) FleetSystem.AddPercent(into.Add(" · CONSUMO +"), fuel);
            if (u.ServiceOverdue) into.Add(" · FUERA DE REVISIÓN: DESGASTE Y AVERÍAS ×1.5");
            return into;
        }

        /// <summary>El resumen de la campaña, compuesto en <paramref name="into"/> (0.0.93).</summary>
        private static TextComposer AddSummary(TextComposer into, RepairState state, EconomyState economy)
        {
            if (state.TotalJobs == 0 && state.Jobs.Count == 0) return into.Add("SIN TRABAJOS TERMINADOS EN CAMPAÑA");
            into.Add("EN CAMPAÑA: ").Add(state.TotalJobs).Add(state.TotalJobs == 1 ? " TRABAJO (" : " TRABAJOS (")
                .Add(state.TotalRepairs).Add(state.TotalRepairs == 1 ? " REPARACIÓN, " : " REPARACIONES, ").Add(state.TotalServices)
                .Add(state.TotalServices == 1 ? " REVISIÓN" : " REVISIONES");
            if (state.AutoJobs > 0) into.Add("; ").Add(state.AutoJobs).Add(state.AutoJobs == 1 ? " ENTRADA AUTOMÁTICA" : " ENTRADAS AUTOMÁTICAS");
            FleetSystem.AddHours(into.Add(") · ").Add(state.TotalRestored * 100, "0").Add(" PUNTOS DE CHASIS RECUPERADOS · "), state.TotalMinutes).Add(" DE FOSO");
            bool spent = false;
            for (int i = 0; i < economy.Catalog.Count; i++)
            {
                var item = new ItemId(i);
                double amount = state.Spent(item);
                if (amount <= 1e-9) continue;
                into.Add(spent ? ", " : " · MATERIAL CONSUMIDO: ");
                spent = true;
                ItemDefinition def = economy.Catalog[item];
                into.Add(amount, "0").Add(' ');
                if (def.Unit.Length > 0) into.AddUpperInvariant(def.Unit).Add(' ');
                into.Add(def.Name);
            }

            if (state.TotalWithdrawn > 0) into.Add(" · ").Add(state.TotalWithdrawn).Add(" RETIRADAS");
            return into;
        }

        private static void Resize<T>(List<T> list, int n) where T : new()
        {
            while (list.Count < n) list.Add(new T());
            if (list.Count > n) list.RemoveRange(n, list.Count - n);
        }

        /// <summary>AL TALLER para la unidad de la fila.</summary>
        public static SendToWorkshopCommand Send(GameManager game, RepairUnitRow row)
        {
            if (game == null || row == null || !row.CanSend || game.State != GameState.Running) return null;
            var cmd = new SendToWorkshopCommand(row.Serial);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>RETIRAR del taller la unidad de la fila.</summary>
        public static WithdrawFromWorkshopCommand Withdraw(GameManager game, RepairJobRow row)
        {
            if (game == null || row == null || game.State != GameState.Running) return null;
            var cmd = new WithdrawFromWorkshopCommand(row.Serial);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Adelanta el trabajo de la fila al primer puesto de la cola.</summary>
        public static PrioritizeRepairCommand Promote(GameManager game, RepairJobRow row)
        {
            if (game == null || row == null || !row.CanPromote || game.State != GameState.Running) return null;
            var cmd = new PrioritizeRepairCommand(row.Serial);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Umbral siguiente: SOLO POR ORDEN → 40 % → 60 % → 80 %.</summary>
        public static SetRepairPolicyCommand CyclePolicy(GameManager game, RepairModel model)
        {
            if (game == null || model == null || game.State != GameState.Running) return null;
            var cmd = new SetRepairPolicyCommand((RepairPolicy)(((int)model.Policy + 1) % 4), model.Services);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>Revisiones vencidas automáticas o por orden.</summary>
        public static SetRepairPolicyCommand ToggleServices(GameManager game, RepairModel model)
        {
            if (game == null || model == null || game.State != GameState.Running) return null;
            var cmd = new SetRepairPolicyCommand(model.Policy, !model.Services);
            game.Enqueue(cmd);
            return cmd;
        }

        /// <summary>"TALLER: 1 EN FOSO · 2 EN COLA · CHASIS MEDIO 81 % · 1 FUERA DE SERVICIO · AUTOMÁTICO" (vacío sin parque).</summary>
        public static string DashboardText(GameManager game) => AddDashboardText(new TextComposer(), game).ToString();

        /// <summary>El mismo texto que <see cref="DashboardText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.93).</summary>
        public static TextComposer AddDashboardText(TextComposer into, GameManager game)
        {
            RepairState state;
            FleetState fleet;
            if (game == null || !game.Context.Services.TryGet(out state) || !game.Context.Services.TryGet(out fleet) || !RepairOps.IsActive(game.Context) || fleet.Units.Count == 0)
            {
                return into;
            }

            double sum = 0;
            int down = 0, overdue = 0;
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                FleetUnit u = fleet.Units[i];
                sum += u.Condition;
                if (u.Status == FleetUnitStatus.Workshop) continue;
                if (u.Unserviceable) down++;
                if (u.ServiceOverdue) overdue++;
            }

            FleetSystem.AddPercent(into.Add("TALLER: ").Add(state.Working).Add(" EN FOSO · ").Add(state.Waiting).Add(" EN COLA · CHASIS MEDIO "), sum / fleet.Units.Count);
            if (overdue > 0) into.Add(" · ").Add(overdue).Add(" FUERA DE REVISIÓN");
            if (down > 0) into.Add(" · ").Add(down).Add(" FUERA DE SERVICIO");
            if (state.Policy != RepairPolicy.Off || state.Services) into.Add(" · AUTOMÁTICO");
            return into;
        }

        /// <summary>Alerta: unidades fuera de servicio fuera del taller o trabajos detenidos por falta de material.</summary>
        public static bool DashboardAlert(GameManager game)
        {
            RepairState state;
            FleetState fleet;
            if (game == null || !game.Context.Services.TryGet(out state) || !game.Context.Services.TryGet(out fleet) || !RepairOps.IsActive(game.Context)) return false;
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                if (fleet.Units[i].Status != FleetUnitStatus.Workshop && fleet.Units[i].Unserviceable) return true;
            }

            for (int i = 0; i < state.Jobs.Count; i++)
            {
                if (!state.Jobs[i].Started && state.Jobs[i].Hold.StartsWith("SIN MATERIAL", StringComparison.Ordinal)) return true;
            }

            return false;
        }
    }
}
