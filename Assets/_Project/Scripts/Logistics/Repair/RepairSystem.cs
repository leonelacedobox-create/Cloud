using System;
using System.Collections.Generic;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Fleet;

namespace Retaguardia.Logistics.Repair
{
    /// <summary>
    /// TALLER DEL PARQUE MÓVIL (0.0.35). Cada minuto de campaña, con el parque constituido:
    /// <list type="bullet">
    /// <item>fosos y ritmo de trabajo de las mejoras (<c>fleet.repair.bays</c>, <c>fleet.repair.speed</c>);</item>
    /// <item>los trabajos del foso avanzan: el chasis se recupera minuto a minuto y la revisión se anota al terminar;</item>
    /// <item>los fosos libres pasan al primer trabajo de la cola con material en Base Central (que se consume);
    /// el que no lo tiene queda en espera con aviso PRIORITARIO;</item>
    /// <item>cada 5 min, la política automática llama al taller a las unidades del parque bajo el umbral de chasis,
    /// fuera de servicio o con la revisión vencida, sin retirar la última unidad lista de su tipo en servicio;</item>
    /// <item>cada 12 h, PARTE DEL TALLER DEL PARQUE.</item>
    /// </list>
    /// </summary>
    public sealed class RepairSystem : SimulationSystemBase
    {
        public const string SystemId = "log.repair";

        private RepairState _state;
        private FleetState _fleet;
        private EconomyState _economy;
        private readonly List<RepairJob> _working = new List<RepairJob>(RepairState.MaxBays);
        private readonly List<FleetUnit> _candidates = new List<FleetUnit>();
        private readonly TextComposer _hold = new TextComposer();

        public override string Id => SystemId;

        public override string DisplayName => "TALLER DEL PARQUE";

        public override SimulationPhase Phase => SimulationPhase.Logistics;

        public override int Order => 13;

        protected override string Callsign => RepairState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<RepairState>();
            _fleet = Context.Services.Get<FleetState>();
            _economy = Context.Services.Get<EconomyState>();
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!RepairOps.IsActive(Context)) return;
            _state.Minute++;
            int bays = Math.Max(1, Math.Min(RepairState.MaxBays, (int)Math.Round(Context.Modifiers.Apply(StatKeys.FleetRepairBays, RepairState.BaseBays))));
            double speed = Math.Max(0.1, Math.Min(10, Context.Modifiers.Factor(StatKeys.FleetRepairSpeed)));
            if (bays != _state.Bays || Math.Abs(speed - _state.Speed) > 1e-12)
            {
                _state.Bays = bays;
                _state.Speed = speed;
                _state.Touch();
            }

            if (_state.Jobs.Count > 0)
            {
                Work();
                Assign();
            }

            if ((_state.Policy != RepairPolicy.Off || _state.Services) && _state.Minute % RepairState.AutoEvaluateMinutes == 0)
            {
                Auto();
                Assign();
            }

            if (_state.Minute % RepairState.ReportMinutes == 0) PeriodicReport();
        }

        private void Work()
        {
            _working.Clear();
            for (int i = 0; i < _state.Jobs.Count; i++)
            {
                if (_state.Jobs[i].Started) _working.Add(_state.Jobs[i]);
            }

            for (int i = 0; i < _working.Count; i++)
            {
                RepairJob job = _working[i];
                FleetUnit unit = _fleet.Unit(job.Serial);
                if (unit == null || unit.Status != FleetUnitStatus.Workshop)
                {
                    _state.Close(job);
                    continue;
                }

                double step = Math.Min(_state.Speed, job.Remaining);
                job.Elapsed += step;
                _state.TotalMinutes += step;
                if (job.Repair)
                {
                    double gained = _fleet.Restore(unit, job.ConditionAt(job.Elapsed));
                    _state.TotalRestored += gained;
                    _state.PeriodRestored += gained;
                    if (gained > 0) Context.Counters.Add(LogisticsCounters.RepairRestored, gained);
                }

                if (job.Remaining <= 1e-9) Complete(job, unit);
            }
        }

        private void Complete(RepairJob job, FleetUnit unit)
        {
            if (job.Repair) _fleet.Restore(unit, 1);
            double km = unit.SinceService;
            if (job.Service) _fleet.Serviced(unit);
            _fleet.LeaveWorkshop(unit);
            _state.Close(job);
            _state.TotalJobs++;
            Context.Counters.Increment(LogisticsCounters.RepairJobs);
            if (job.Repair)
            {
                _state.TotalRepairs++;
                _state.PeriodRepairs++;
                Context.Counters.Increment(LogisticsCounters.RepairRepairs);
            }

            if (job.Service)
            {
                _state.TotalServices++;
                _state.PeriodServices++;
                Context.Counters.Increment(LogisticsCounters.RepairServices);
            }

            TextComposer t = FleetSystem.AddHours(Draft().Add(unit.Callsign).Add(" SALE DEL TALLER TRAS "), _state.Minute - job.Entered).Add(": ");
            if (job.Repair) FleetSystem.AddPercent(FleetSystem.AddPercent(t.Add("CHASIS "), job.FromCondition).Add(" → "), unit.Condition);
            if (job.Service)
            {
                if (job.Repair) t.Add(", ");
                RepairOps.AddKm(t.Add("REVISIÓN A LOS "), km).Add(" KM");
            }

            Report(LogChannel.Logistics, Precedence.Routine, t.Add(". VUELVE AL PARQUE"));
        }

        /// <summary>Fosos libres al primer trabajo de la cola con material disponible.</summary>
        private void Assign()
        {
            int working = _state.Working;
            int position = 0;
            for (int i = 0; i < _state.Jobs.Count; i++)
            {
                RepairJob job = _state.Jobs[i];
                if (job.Started) continue;
                position++;
                FleetUnit unit = _fleet.Unit(job.Serial);
                if (unit == null || unit.Status != FleetUnitStatus.Workshop)
                {
                    _state.Close(job);
                    position--;
                    i--;
                    continue;
                }

                if (working >= _state.Bays)
                {
                    // 0.0.90: el texto solo se recompone si cambia el puesto.
                    long queued = -1L - position;
                    if (job.HoldKey == queued) continue;
                    job.HoldKey = queued;
                    SetHold(job, _hold.Begin().Add("EN COLA, ").Add(position).Add(".º PARA FOSO"));
                    continue;
                }

                if (!job.Cost.IsEmpty && !_economy.Base.CanAfford(job.Cost))
                {
                    // 0.0.90: si lo que falta de cada material no ha cambiado desde el minuto anterior, tampoco cambia el
                    // aplazamiento de la revisión ni el motivo de la espera (los costes son enteros).
                    if (job.HoldKey == ShortKey(job.Cost)) continue;
                    if (job.Repair && job.Service) Defer(job, unit);
                }

                if (!job.Cost.IsEmpty && !_economy.Base.TrySpend(job.Cost))
                {
                    job.HoldKey = ShortKey(job.Cost);
                    SetHold(job, RepairOps.AddMissing(_hold.Begin().Add("SIN MATERIAL: FALTAN "), _economy, job.Cost));
                    if (!job.ShortReported)
                    {
                        job.ShortReported = true;
                        TextComposer t = Draft().Add(unit.Callsign).Add(" EN ESPERA EN EL TALLER POR FALTA DE MATERIAL: FALTAN ");
                        Report(LogChannel.Logistics, Precedence.Priority, RepairOps.AddMissing(t, _economy, job.Cost).Add(". LOS FOSOS PASAN AL SIGUIENTE TRABAJO"));
                    }

                    continue;
                }

                bool waited = job.Entered != _state.Minute;
                _state.Start(job);
                position--;
                working++;
                if (waited)
                {
                    TextComposer t = FleetSystem.AddHours(Draft().Add(unit.Callsign).Add(" PASA AL FOSO TRAS "), _state.Minute - job.Entered);
                    Report(LogChannel.Logistics, Precedence.Routine, RepairOps.AddCostText(t.Add(" DE ESPERA. MATERIAL CONSUMIDO: "), _economy, job.Cost));
                }
            }
        }

        /// <summary>
        /// Reparación con revisión sin material para las dos (0.0.40): si alcanza para el chasis, la
        /// revisión se aplaza y el foso hace solo la reparación; la unidad no queda parada en cola.
        /// </summary>
        private void Defer(RepairJob job, FleetUnit unit)
        {
            // Sin reparación de chasis o sin material para ella no hay aplazamiento: se ve sin componer el plan (0.0.96).
            RepairOps.Needs(unit, true, false, out double deficit, out bool repair, out _);
            if (!repair || !RepairOps.Covers(_economy.Base, unit.Definition.RepairCost, true, deficit)) return;
            RepairPlan chassis = RepairOps.Plan(unit, true, false);
            if (!chassis.Repair || !chassis.Cost.IsEmpty && !_economy.Base.CanAfford(chassis.Cost)) return;
            // Lo que falta se dice con el coste de las dos, antes de dejar solo el del chasis (0.0.96: compuesto en el búfer).
            TextComposer t = RepairOps.AddMissing(Draft().Add(unit.Callsign).Add(": REVISIÓN APLAZADA POR FALTA DE MATERIAL (FALTAN "), _economy, job.Cost)
                .Add("). EL FOSO HACE SOLO LA REPARACIÓN DE CHASIS");
            job.Service = false;
            job.ServiceMinutes = 0;
            job.RepairMinutes = chassis.RepairMinutes;
            job.Cost = chassis.Cost;
            _state.DeferredServices++;
            _state.Touch();
            Report(LogChannel.Logistics, Precedence.Routine, t);
        }

        /// <summary>
        /// 0.0.90: firma no negativa de lo que falta de cada material del coste, en unidades enteras como lo dice el parte;
        /// sin asignar memoria. Las firmas de puesto en cola son negativas y no se confunden con estas.
        /// </summary>
        private long ShortKey(ItemBundle cost)
        {
            unchecked
            {
                long key = (long)14695981039346656037UL;
                for (int i = 0; i < cost.Count; i++)
                {
                    double gap = cost[i].Amount - _economy.Base.Get(cost[i].Item);
                    long units = gap <= 1e-9 ? 0 : (long)Math.Ceiling(gap - 1e-9);
                    key = (key ^ (cost[i].Item.Index + 1)) * 1099511628211L;
                    key = (key ^ units) * 1099511628211L;
                }

                return key & long.MaxValue;
            }
        }

        /// <summary>Motivo de espera: compuesto en un búfer, solo crea la cadena si cambia (0.0.96).</summary>
        private void SetHold(RepairJob job, TextComposer hold)
        {
            if (hold.Matches(job.Hold)) return;
            job.Hold = hold.ToString();
            _state.Touch();
        }

        /// <summary>
        /// Política automática: unidades del parque de Base Central (no destacadas) bajo el umbral de
        /// chasis, fuera de servicio o con la revisión vencida, de peor a mejor chasis.
        /// </summary>
        private void Auto()
        {
            double threshold = RepairState.Threshold(_state.Policy);
            _candidates.Clear();
            for (int i = 0; i < _fleet.Units.Count; i++)
            {
                FleetUnit u = _fleet.Units[i];
                if (u.Status != FleetUnitStatus.InBase || u.Stationed) continue;
                bool overdue = _state.Services && u.ServiceOverdue;
                if (Worn(u, threshold) || overdue) _candidates.Add(u);
            }

            if (_candidates.Count == 0) return;
            _candidates.Sort((a, b) => a.Condition != b.Condition ? a.Condition.CompareTo(b.Condition) : a.Serial.CompareTo(b.Serial));
            for (int i = 0; i < _candidates.Count; i++)
            {
                if (_state.Jobs.Count >= RepairState.MaxJobs) return;
                FleetUnit u = _candidates[i];
                if (!u.Unserviceable && u.Ready && LastReady(u)) continue;
                // Sin trabajo (daño bajo el mínimo y revisión al día) o solo revisión sin material: se descarta
                // sin componer el plan, como lo descartarían las comprobaciones de abajo (0.0.96).
                RepairOps.Needs(u, true, true, out _, out bool repair, out bool service);
                if (!repair && !service) continue;
                if (!repair && !Worn(u, threshold) && !RepairOps.Covers(_economy.Base, u.Definition.ServiceCost, false, 1)) continue;
                RepairPlan plan = RepairOps.Plan(u, true);
                // Solo revisión y sin material para ella: no se retira del servicio una unidad en condiciones para tenerla en cola.
                if (!plan.Repair && plan.Service && !Worn(u, threshold) && !plan.Cost.IsEmpty && !_economy.Base.CanAfford(plan.Cost)) continue;
                if (RepairOps.Check(_state, u, plan) != RepairResult.Done) continue;
                RepairReason reason = u.Unserviceable ? RepairReason.Unserviceable
                    : plan.Repair && u.Condition < threshold - 1e-9 ? RepairReason.Worn : RepairReason.Overdue;
                RepairOps.Enter(Context, _state, _fleet, _economy, u, plan, true, reason, threshold);
            }
        }

        private bool Worn(FleetUnit u, double threshold) => _state.Policy != RepairPolicy.Off && (u.Condition < threshold - 1e-9 || u.Unserviceable);

        /// <summary>Única unidad lista de su tipo en el parque de Base Central.</summary>
        private bool LastReady(FleetUnit unit)
        {
            for (int i = 0; i < _fleet.Units.Count; i++)
            {
                FleetUnit u = _fleet.Units[i];
                if (u != unit && u.Definition == unit.Definition && u.Ready && !u.Stationed) return false;
            }

            return true;
        }

        private void PeriodicReport()
        {
            int overdue = 0, down = 0, units = 0;
            double sum = 0;
            for (int i = 0; i < _fleet.Units.Count; i++)
            {
                FleetUnit u = _fleet.Units[i];
                units++;
                sum += u.Condition;
                if (u.ServiceOverdue && u.Status != FleetUnitStatus.Workshop) overdue++;
                if (u.Unserviceable && u.Status != FleetUnitStatus.Workshop) down++;
            }

            bool active = _state.PeriodRepairs + _state.PeriodServices > 0 || _state.Jobs.Count > 0 || overdue > 0 || down > 0;
            if (!active || units == 0) return;
            bool shortage = false;
            for (int i = 0; i < _state.Jobs.Count; i++)
            {
                if (!_state.Jobs[i].Started && _state.Jobs[i].Hold.StartsWith("SIN MATERIAL", StringComparison.Ordinal)) shortage = true;
            }

            TextComposer sb = Draft().Add("PARTE DEL TALLER DEL PARQUE: ").Add(_state.PeriodRepairs).Add(_state.PeriodRepairs == 1 ? " REPARACIÓN Y " : " REPARACIONES Y ")
                .Add(_state.PeriodServices).Add(_state.PeriodServices == 1 ? " REVISIÓN EN 12 H" : " REVISIONES EN 12 H");
            if (_state.PeriodRestored > 1e-6)
            {
                FleetSystem.AddPercent(sb.Add(" ("), Math.Min(1, _state.PeriodRestored));
                if (_state.PeriodRestored > 1) sb.Add('+');
                sb.Add(" DE CHASIS RECUPERADO)");
            }

            FleetSystem.AddPercent(sb.Add(" · FOSOS ").Add(_state.Working).Add('/').Add(_state.Bays).Add(" · EN COLA ").Add(_state.Waiting)
                .Add(" · CHASIS MEDIO DEL PARQUE "), sum / units);
            if (overdue > 0) sb.Add(" · ").Add(overdue).Add(overdue == 1 ? " UNIDAD FUERA DE REVISIÓN" : " UNIDADES FUERA DE REVISIÓN");
            if (down > 0)
            {
                // Las paradas, en el orden del parque, sin lista aparte (0.0.96).
                sb.Add(" · FUERA DE SERVICIO: ");
                int start = sb.Length;
                for (int i = 0; i < _fleet.Units.Count; i++)
                {
                    FleetUnit u = _fleet.Units[i];
                    if (!u.Unserviceable || u.Status == FleetUnitStatus.Workshop) continue;
                    if (sb.Length > start) sb.Add(", ");
                    sb.Add(u.Callsign);
                }
            }

            if (shortage) sb.Add(" · TRABAJOS DETENIDOS POR FALTA DE MATERIAL");
            sb.Add(" · AUTOMÁTICO: ").Add(RepairResults.PolicyLabel(_state.Policy));
            if (_state.Services) sb.Add(", REVISIONES");
            Report(LogChannel.Logistics, down > 0 || shortage ? Precedence.Priority : Precedence.Routine, sb);
            _state.PeriodRepairs = 0;
            _state.PeriodServices = 0;
            _state.PeriodRestored = 0;
        }
    }
}
