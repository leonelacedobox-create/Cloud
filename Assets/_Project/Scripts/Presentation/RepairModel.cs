using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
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

            // Puerta de refresco (0.0.90): la firma común de la logística.
            _gate.Begin(game);
            LogisticsSignature.Add(_gate, game.Context);
            if (!_gate.End()) return;
            using RefreshGate.Reading reads = _gate.Record();
            Policy = state.Policy;
            Services = state.Services;
            PolicyText = "REPARACIÓN AUTOMÁTICA: " + RepairResults.PolicyLabel(state.Policy);
            ServicesText = "REVISIONES VENCIDAS: " + (state.Services ? "AUTOMÁTICAS" : "POR ORDEN");
            BaysText = "FOSOS " + state.Bays + " · RITMO DE TRABAJO " + (state.Speed * 100).ToString("0", CultureInfo.InvariantCulture) + " %";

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
            var sb = new StringBuilder("TALLER DEL PARQUE: FOSOS ").Append(state.Working).Append('/').Append(state.Bays).Append(" · EN COLA ").Append(state.Waiting);
            if (fleet.Units.Count > 0) sb.Append(" · CHASIS MEDIO ").Append(FleetSystem.Percent(sum / fleet.Units.Count));
            if (worn > 0) sb.Append(" · ").Append(worn).Append(worn == 1 ? " DESGASTADA" : " DESGASTADAS");
            if (overdue > 0) sb.Append(" · ").Append(overdue).Append(" FUERA DE REVISIÓN");
            if (down > 0) sb.Append(" · ").Append(down).Append(" FUERA DE SERVICIO");
            if (shortage) sb.Append(" · FALTA MATERIAL");
            StatusText = sb.ToString();
            Alert = down > 0 || shortage;
            EmptyText = state.Jobs.Count == 0 ? "SIN TRABAJOS EN EL TALLER" : string.Empty;
            SummaryText = Summary(state, economy);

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
                r.Serial = j.Serial;
                r.Title = j.Callsign + (unit != null ? " · " + unit.Definition.Name : string.Empty) + (j.Auto ? " · AUTOMÁTICO" : string.Empty);
                r.WorkText = RepairOps.WorkText(j.Repair, j.Service, j.FromCondition, unit);
                r.Working = j.Started;
                r.Auto = j.Auto;
                r.Progress = j.Progress;
                r.Short = !j.Started && j.Hold.StartsWith("SIN MATERIAL", StringComparison.Ordinal);
                r.CanPromote = !j.Started && state.QueuePosition(j) > 1;
                double left = RepairOps.RealMinutes(state, j.Remaining);
                if (j.Started)
                {
                    r.StateText = "EN FOSO" + (j.Repair && unit != null ? " · CHASIS " + FleetSystem.Percent(unit.Condition) : string.Empty) + " · FALTAN " + FleetSystem.Hours(left);
                }
                else
                {
                    r.StateText = (j.Hold.Length > 0 ? j.Hold : "EN COLA") + " · " + FleetSystem.Hours(left) + " DE FOSO";
                }

                r.CostText = "MATERIAL: " + RepairOps.CostText(economy, j.Cost) + (j.Started ? " (CONSUMIDO)" : string.Empty);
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
                r.Serial = u.Serial;
                r.Title = u.Callsign + " · " + u.Definition.Name;
                r.StateText = FleetModel.StatusOf(u);
                r.Condition = Math.Max(0, Math.Min(1, u.Condition));
                r.ServiceFraction = Math.Max(0, Math.Min(1, u.ServiceFraction));
                r.Overdue = u.ServiceOverdue;
                r.Down = u.Unserviceable;
                r.Worn = !u.Unserviceable && u.Condition < WornThreshold;
                r.WearText = WearText(u);
                RepairPlan plan = RepairOps.Plan(u, false);
                RepairResult check = RepairOps.Check(state, u, plan);
                r.CanSend = check == RepairResult.Done;
                r.Block = r.CanSend ? string.Empty : RepairResults.Label(check);
                if (r.CanSend)
                {
                    string missing = RepairOps.Missing(economy, plan.Cost);
                    r.EstimateText = RepairOps.WorkText(plan.Repair, plan.Service, u.Condition, u) + " · " + FleetSystem.Hours(RepairOps.RealMinutes(state, plan.TotalMinutes))
                        + " DE FOSO · " + RepairOps.CostText(economy, plan.Cost) + (missing.Length > 0 ? " · FALTAN " + missing : string.Empty);
                }
                else
                {
                    r.EstimateText = "AL TALLER NO DISPONIBLE: " + r.Block;
                }
            }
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

        private static string Summary(RepairState state, EconomyState economy)
        {
            if (state.TotalJobs == 0 && state.Jobs.Count == 0) return "SIN TRABAJOS TERMINADOS EN CAMPAÑA";
            var sb = new StringBuilder("EN CAMPAÑA: ").Append(state.TotalJobs).Append(state.TotalJobs == 1 ? " TRABAJO (" : " TRABAJOS (")
                .Append(state.TotalRepairs).Append(state.TotalRepairs == 1 ? " REPARACIÓN, " : " REPARACIONES, ").Append(state.TotalServices)
                .Append(state.TotalServices == 1 ? " REVISIÓN" : " REVISIONES");
            if (state.AutoJobs > 0) sb.Append("; ").Append(state.AutoJobs).Append(state.AutoJobs == 1 ? " ENTRADA AUTOMÁTICA" : " ENTRADAS AUTOMÁTICAS");
            sb.Append(") · ").Append((state.TotalRestored * 100).ToString("0", CultureInfo.InvariantCulture)).Append(" PUNTOS DE CHASIS RECUPERADOS · ")
                .Append(FleetSystem.Hours(state.TotalMinutes)).Append(" DE FOSO");
            var spent = new StringBuilder();
            for (int i = 0; i < economy.Catalog.Count; i++)
            {
                var item = new ItemId(i);
                double amount = state.Spent(item);
                if (amount <= 1e-9) continue;
                if (spent.Length > 0) spent.Append(", ");
                ItemDefinition def = economy.Catalog[item];
                spent.Append(amount.ToString("0", CultureInfo.InvariantCulture)).Append(' ');
                if (def.Unit.Length > 0) spent.Append(def.Unit.ToUpper(CultureInfo.InvariantCulture)).Append(' ');
                spent.Append(def.Name);
            }

            if (spent.Length > 0) sb.Append(" · MATERIAL CONSUMIDO: ").Append(spent);
            if (state.TotalWithdrawn > 0) sb.Append(" · ").Append(state.TotalWithdrawn).Append(" RETIRADAS");
            return sb.ToString();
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

        /// <summary>El mismo texto que <see cref="DashboardText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.90).</summary>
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
