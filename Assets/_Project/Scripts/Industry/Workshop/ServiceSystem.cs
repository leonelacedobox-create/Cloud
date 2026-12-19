using System;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Power;

namespace Retaguardia.Industry.Workshop
{
    /// <summary>
    /// Servicio técnico (0.0.23). Después de la red (5) y del jefe de combustibles (6), con la
    /// potencia del ciclo ya repartida: da de alta en el taller los grupos nuevos, suma las horas
    /// de marcha de los que han entregado potencia, avanza las revisiones en curso, avisa de las
    /// vencidas y de las averías, programa en rotación (un grupo cada vez) las revisiones debidas
    /// si el material está en almacén y deja en cada grupo su estado para el ciclo siguiente.
    /// Los kilómetros de los vehículos los anota el parque móvil en cada salida.
    /// </summary>
    public sealed class ServiceSystem : SimulationSystemBase, IRestoreFinalizer
    {
        public const string SystemId = "ind.service";

        private ServiceState _state;
        private PowerGridState _grid;
        private EconomyState _economy;
        private int _synced = -1;

        public override string Id => SystemId;

        public override string DisplayName => "TALLER Y SERVICIO TÉCNICO";

        public override SimulationPhase Phase => SimulationPhase.Production;

        /// <summary>Después del combustible (6) y antes de las plantas (8) y las líneas (10).</summary>
        public override int Order => 7;

        protected override string Callsign => ServiceState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<ServiceState>();
            _grid = Context.Services.Get<PowerGridState>();
            _economy = Context.Services.Get<EconomyState>();
            Sync(true);
        }

        public void OnRestoreCompleted(RestoreContext context)
        {
            Sync(true);
            _state.Apply(ServiceState.IsActive(Context));
        }

        public override void Tick(in TickContext tick)
        {
            Sync(false);
            if (!ServiceState.IsActive(Context))
            {
                _state.Apply(false);
                return;
            }

            double dt = tick.DeltaSeconds;
            double hours = dt / 60.0;
            for (int i = 0; i < _state.GeneratorRecords; i++)
            {
                ServiceRecord r = _state.Records[i];
                if (r.InService)
                {
                    r.Remaining -= dt;
                    if (r.Remaining <= 1e-9) Complete(Context, _state, r);
                    continue;
                }

                Generator g = r.Generator;
                if (r.Broken || g == null || g.OutputKw <= 1e-9) continue;
                r.Usage += hours;
                r.TotalUsage += hours;
                Check(Context, _state, r);
            }

            if (_state.Auto) Schedule();
            _state.Apply(true);
        }

        /// <summary>Enlaza cada grupo construible de la red con su ficha de taller.</summary>
        private void Sync(bool force)
        {
            int count = _grid.Generators.Count;
            if (!force && !_state.Relink && count == _synced) return;
            _synced = count;
            _state.Relink = false;
            for (int i = 0; i < count; i++)
            {
                Generator g = _grid.Generators[i];
                if (!g.Fixed && g.Definition.NeedsService) _state.Track(g);
            }
        }

        /// <summary>
        /// Programa las revisiones debidas: los grupos de uno en uno para no dejar la red sin
        /// reserva (las reparaciones de grupos ya parados no esperan turno) y los vehículos entre
        /// salidas.
        /// </summary>
        private void Schedule()
        {
            bool generatorBusy = false;
            for (int i = 0; i < _state.GeneratorRecords; i++)
            {
                if (_state.Records[i].InService && !_state.Records[i].Repair) generatorBusy = true;
            }

            for (int i = 0; i < _state.Records.Count; i++)
            {
                ServiceRecord r = _state.Records[i];
                if (r.InService || r.Condition == ServiceCondition.Serviceable) continue;
                if (r.IsGenerator && !r.Broken && generatorBusy) continue;
                if (Start(Context, _state, _economy, r, false) && r.IsGenerator && !r.Repair) generatorBusy = true;
            }
        }

        /// <summary>Abre la revisión (o reparación) con el material del almacén; falso si falta.</summary>
        internal static bool Start(SimulationContext context, ServiceState state, EconomyState economy, ServiceRecord r, bool ordered)
        {
            ItemBundle cost = r.NextCost;
            if (!economy.Base.TrySpend(cost))
            {
                if (ordered || !r.ShortReported)
                {
                    r.ShortReported = true;
                    state.Touch();
                    context.Log.Priority(Channel(r), ServiceState.Callsign, (r.Broken ? "REPARACIÓN DE " : "REVISIÓN DE ") + Who(r) + " APLAZADA: FALTA MATERIAL ("
                        + cost.Describe(economy.Catalog) + ")");
                }

                return false;
            }

            bool repair = r.Broken;
            r.ShortReported = false;
            r.Repair = repair;
            r.Broken = false;
            context.Counters.Increment(ProductionCounters.ServiceOrders);
            if (r.ServiceMinutes > 0)
            {
                r.Remaining = repair ? r.ServiceMinutes * ServiceState.RepairFactor : r.ServiceMinutes;
                state.Touch();
                context.Log.Routine(Channel(r), ServiceState.Callsign, Who(r) + (repair ? " EN REPARACIÓN: " : " EN REVISIÓN: ") + ServiceState.Num(r.Remaining)
                    + " MIN FUERA DE SERVICIO A " + ServiceState.Usage(r, r.Usage) + ". MATERIAL: " + cost.Describe(economy.Catalog));
                return true;
            }

            Complete(context, state, r);
            return true;
        }

        /// <summary>Cierra la intervención: contador a cero y activo disponible.</summary>
        internal static void Complete(SimulationContext context, ServiceState state, ServiceRecord r)
        {
            double usage = r.Usage;
            bool repair = r.Repair;
            r.Remaining = 0;
            r.Usage = 0;
            r.Repair = false;
            r.Broken = false;
            r.OverdueReported = false;
            r.Services++;
            state.ServicesDone++;
            if (repair) state.Repairs++;
            state.Touch();
            context.Counters.Increment(ProductionCounters.ServicesDone);
            context.Log.Routine(Channel(r), ServiceState.Callsign, Who(r) + (repair ? " REPARADO" : " REVISADO") + " A " + ServiceState.Usage(r, usage)
                + ". EN SERVICIO; PRÓXIMA REVISIÓN A " + ServiceState.Usage(r, r.Interval));
        }

        /// <summary>Avisa al vencer la revisión y declara la avería al pasar 1.5 intervalos.</summary>
        internal static void Check(SimulationContext context, ServiceState state, ServiceRecord r)
        {
            if (!r.OverdueReported && r.Usage + 1e-9 >= r.Interval)
            {
                r.OverdueReported = true;
                state.Touch();
                context.Counters.Increment(ProductionCounters.ServiceOverdue);
                double extra = (r.IsGenerator ? ServiceState.GeneratorOverdueFuel : ServiceState.VehicleOverdueFuel) - 1;
                context.Log.Priority(Channel(r), ServiceState.Callsign, "REVISIÓN VENCIDA: " + Who(r) + " A " + ServiceState.Usage(r, r.Usage) + ". CONSUMO DE GASÓLEO +"
                    + ServiceState.Num(extra * 100) + " %. AVERÍA SEGURA A " + ServiceState.Usage(r, r.BreakdownAt));
            }

            if (r.Broken || r.Usage + 1e-9 < r.BreakdownAt) return;
            r.Broken = true;
            r.Usage = Math.Min(r.Usage, r.BreakdownAt);
            r.Breakdowns++;
            state.Breakdowns++;
            state.Touch();
            context.Counters.Increment(ProductionCounters.ServiceBreakdowns);
            context.Log.Flash(Channel(r), ServiceState.Callsign, "AVERÍA GRAVE POR FALTA DE REVISIÓN: " + Who(r) + " FUERA DE SERVICIO"
                + (r.IsGenerator ? string.Empty : ". " + r.Name + " SUSPENDIDO") + ". REPARACIÓN CON EL DOBLE DE MATERIAL");
        }

        /// <summary>Kilómetros de una salida del parque móvil (los anota el servicio de flota).</summary>
        internal static void Drive(SimulationContext context, ServiceState state, ServiceRecord r, double km)
        {
            if (km <= 0 || r.Broken) return;
            r.Usage += km;
            r.TotalUsage += km;
            state.Touch();
            Check(context, state, r);
        }

        internal static string Who(ServiceRecord r) => r.IsGenerator ? r.Callsign + " (" + r.Name + ")" : r.Callsign + " DE " + r.Name;

        private static LogChannel Channel(ServiceRecord r) => r.IsGenerator ? LogChannel.Industry : LogChannel.Logistics;
    }
}
