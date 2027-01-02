using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Depots;
using Retaguardia.Logistics.Fleet;

namespace Retaguardia.Logistics.Repair
{
    public enum RepairResult
    {
        Invalid = 0,
        Locked = 1,
        NotInBase = 2,
        Stationed = 3,
        NothingToDo = 4,
        QueueFull = 5,
        NotQueued = 6,
        NoChange = 7,
        Done = 8,
    }

    public static class RepairResults
    {
        public static string Label(RepairResult result)
        {
            switch (result)
            {
                case RepairResult.Invalid: return "UNIDAD DESCONOCIDA";
                case RepairResult.Locked: return "PARQUE MÓVIL SIN CONSTITUIR";
                case RepairResult.NotInBase: return "LA UNIDAD NO ESTÁ EN EL PARQUE";
                case RepairResult.Stationed: return "UNIDAD DESTACADA EN UN DEPÓSITO AVANZADO";
                case RepairResult.NothingToDo: return "CHASIS ENTERO Y REVISIÓN AL DÍA";
                case RepairResult.QueueFull: return "TALLER COMPLETO";
                case RepairResult.NotQueued: return "LA UNIDAD NO ESTÁ EN EL TALLER";
                case RepairResult.NoChange: return "SIN CAMBIOS";
                default: return "CONFORME";
            }
        }

        public static string PolicyLabel(RepairPolicy policy)
        {
            switch (policy)
            {
                case RepairPolicy.Below40: return "CHASIS BAJO EL 40 %";
                case RepairPolicy.Below60: return "CHASIS BAJO EL 60 %";
                case RepairPolicy.Below80: return "CHASIS BAJO EL 80 %";
                default: return "SOLO POR ORDEN";
            }
        }
    }

    /// <summary>Plan de un trabajo de taller para una unidad: qué se hace, cuánto tarda y qué cuesta.</summary>
    public readonly struct RepairPlan
    {
        public RepairPlan(bool repair, bool service, double repairMinutes, double serviceMinutes, ItemBundle cost)
        {
            Repair = repair;
            Service = service;
            RepairMinutes = repairMinutes;
            ServiceMinutes = serviceMinutes;
            Cost = cost ?? ItemBundle.Empty;
        }

        public bool Repair { get; }

        public bool Service { get; }

        public double RepairMinutes { get; }

        public double ServiceMinutes { get; }

        public ItemBundle Cost { get; }

        public bool Any => Repair || Service;

        public double TotalMinutes => RepairMinutes + ServiceMinutes;
    }

    /// <summary>Por qué la política automática llama al taller a una unidad (0.0.96; antes, su texto).</summary>
    internal enum RepairReason
    {
        None,
        Unserviceable,
        Worn,
        Overdue,
    }

    /// <summary>Reglas del taller del parque compartidas por órdenes, sistema y presentación.</summary>
    public static class RepairOps
    {
        /// <summary>Taller operativo: parque constituido con su dotación.</summary>
        public static bool IsActive(SimulationContext context)
        {
            FleetState fleet;
            RepairState state;
            return context.Services.TryGet(out state) && context.Services.TryGet(out fleet) && fleet.HasFleet && fleet.Issued && FleetSystem.IsUnlocked(context);
        }

        /// <summary>
        /// Trabajo que corresponde a la unidad. Por orden: reparación si el chasis ha perdido al menos
        /// un 1 % y revisión si está vencida (o revisión anticipada si no hay nada que reparar). La
        /// política automática repara desde un 5 % de daño y revisa solo lo vencido.
        /// </summary>
        public static RepairPlan Plan(FleetUnit unit, bool auto) => Plan(unit, auto, true);

        /// <summary>Trabajo de la unidad; sin <paramref name="withService"/>, solo la reparación de chasis.</summary>
        public static RepairPlan Plan(FleetUnit unit, bool auto, bool withService)
        {
            if (unit == null) return new RepairPlan(false, false, 0, 0, ItemBundle.Empty);
            VehicleDefinition def = unit.Definition;
            Needs(unit, auto, withService, out double deficit, out bool repair, out bool service);
            double repairMinutes = repair ? Math.Max(RepairState.MinMinutes, Math.Ceiling(deficit * def.RepairHours * 60 - 1e-9)) : 0;
            double serviceMinutes = service ? Math.Max(RepairState.MinMinutes, Math.Ceiling(def.ServiceHours * 60 - 1e-9)) : 0;
            var parts = new List<ItemAmount>();
            if (repair)
            {
                ItemBundle r = def.RepairCost.Scale(deficit);
                for (int i = 0; i < r.Count; i++) parts.Add(r[i]);
            }

            if (service)
            {
                for (int i = 0; i < def.ServiceCost.Count; i++) parts.Add(def.ServiceCost[i]);
            }

            var rounded = new List<ItemAmount>();
            ItemBundle merged = parts.Count == 0 ? ItemBundle.Empty : new ItemBundle(parts);
            for (int i = 0; i < merged.Count; i++)
            {
                double amount = Math.Ceiling(merged[i].Amount - 1e-9);
                if (amount > 0) rounded.Add(new ItemAmount(merged[i].Item, amount));
            }

            return new RepairPlan(repair, service, repairMinutes, serviceMinutes, rounded.Count == 0 ? ItemBundle.Empty : new ItemBundle(rounded));
        }

        /// <summary>
        /// Qué trabajo daría <see cref="Plan(FleetUnit, bool, bool)"/> (daño, reparación y revisión) sin
        /// componer su material (0.0.96): el taller automático descarta así a las unidades sin trabajo.
        /// </summary>
        public static void Needs(FleetUnit unit, bool auto, bool withService, out double deficit, out bool repair, out bool service)
        {
            VehicleDefinition def = unit.Definition;
            deficit = Math.Max(0, 1 - unit.Condition);
            repair = deficit + 1e-9 >= (auto ? RepairState.AutoRepairMinimum : RepairState.MinRepair);
            service = withService && def.NeedsService && (unit.ServiceOverdue || (!auto && !repair));
        }

        /// <summary>
        /// Si Base Central cubre el material de un trabajo de una sola parte, sin componerlo (0.0.96):
        /// <paramref name="cost"/> escalado por <paramref name="scale"/> (reparación de chasis por el daño)
        /// o tal cual (revisión), con el mismo redondeo que el plan. Equivale a
        /// <c>plan.Cost.IsEmpty || stock.CanAfford(plan.Cost)</c>.
        /// </summary>
        public static bool Covers(Stockpile stock, ItemBundle cost, bool scaled, double scale)
        {
            for (int i = 0; i < cost.Count; i++)
            {
                double amount = scaled ? cost[i].Scale(scale).Amount : cost[i].Amount;
                if (!(amount > 0)) continue;
                double need = Math.Ceiling(amount - 1e-9);
                if (need > 0 && !stock.Has(cost[i].Item, need)) return false;
            }

            return true;
        }

        /// <summary>"REPARACIÓN DE CHASIS 54 % → 100 % Y REVISIÓN (1520/1500 KM)".</summary>
        public static string WorkText(bool repair, bool service, double fromCondition, FleetUnit unit)
        {
            var sb = new StringBuilder();
            if (repair) sb.Append("REPARACIÓN DE CHASIS ").Append(FleetSystem.Percent(fromCondition)).Append(" → 100 %");
            if (service)
            {
                if (sb.Length > 0) sb.Append(" Y ");
                sb.Append(unit != null && !unit.ServiceOverdue ? "REVISIÓN ANTICIPADA" : "REVISIÓN");
                if (unit != null) sb.Append(" (").Append(ServiceText(unit)).Append(')');
            }

            return sb.Length > 0 ? sb.ToString() : "SIN TRABAJO";
        }

        /// <summary>"1520/1500 KM".</summary>
        public static string ServiceText(FleetUnit unit)
        {
            if (unit == null || !unit.Definition.NeedsService) return "SIN REVISIÓN OBLIGATORIA";
            return Km(unit.SinceService) + "/" + Km(unit.Definition.ServiceKm) + " KM";
        }

        public static string Km(double km) => Math.Max(0, km).ToString("0", CultureInfo.InvariantCulture);

        /// <summary>Material del trabajo para partes: "11 REPUESTOS, 115 CHATARRA".</summary>
        public static string CostText(EconomyState economy, ItemBundle cost) => cost == null || cost.IsEmpty ? "SIN MATERIAL" : cost.Describe(economy.Catalog);

        /// <summary>El mismo texto que <see cref="WorkText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddWorkText(TextComposer into, bool repair, bool service, double fromCondition, FleetUnit unit)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            int start = into.Length;
            if (repair) FleetSystem.AddPercent(into.Add("REPARACIÓN DE CHASIS "), fromCondition).Add(" → 100 %");
            if (service)
            {
                if (into.Length > start) into.Add(" Y ");
                into.Add(unit != null && !unit.ServiceOverdue ? "REVISIÓN ANTICIPADA" : "REVISIÓN");
                if (unit != null) AddServiceText(into.Add(" ("), unit).Add(')');
            }

            return into.Length > start ? into : into.Add("SIN TRABAJO");
        }

        /// <summary>El mismo texto que <see cref="ServiceText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddServiceText(TextComposer into, FleetUnit unit)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            if (unit == null || !unit.Definition.NeedsService) return into.Add("SIN REVISIÓN OBLIGATORIA");
            return AddKm(AddKm(into, unit.SinceService).Add('/'), unit.Definition.ServiceKm).Add(" KM");
        }

        /// <summary>El mismo texto que <see cref="Km"/>, compuesto en <paramref name="into"/> (0.0.96).</summary>
        public static TextComposer AddKm(TextComposer into, double km) => into.Add(Math.Max(0, km), "0");

        /// <summary>El mismo texto que <see cref="CostText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static TextComposer AddCostText(TextComposer into, EconomyState economy, ItemBundle cost)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            return cost == null || cost.IsEmpty ? into.Add("SIN MATERIAL") : cost.AddDescribe(into, economy.Catalog);
        }

        /// <summary>Lo que falta en Base Central para el material (vacío si alcanza).</summary>
        public static string Missing(EconomyState economy, ItemBundle cost)
        {
            if (cost == null || cost.IsEmpty || economy.Base.CanAfford(cost)) return string.Empty;
            return BuildDepotCommand.Missing(economy, cost);
        }

        /// <summary><see cref="Missing"/> compuesto en <paramref name="into"/> (0.0.96).</summary>
        public static TextComposer AddMissing(TextComposer into, EconomyState economy, ItemBundle cost)
        {
            if (cost == null || cost.IsEmpty || economy.Base.CanAfford(cost)) return into;
            return BuildDepotCommand.AddMissing(into, economy, cost);
        }

        /// <summary>Tiempo real de foso al ritmo actual del taller.</summary>
        public static double RealMinutes(RepairState state, double nominal) => nominal / Math.Max(0.1, state.Speed);

        /// <summary>
        /// Abre un trabajo y pasa la unidad al taller. Las comprobaciones de orden ya están hechas.
        /// </summary>
        internal static RepairJob Enter(SimulationContext context, RepairState state, FleetState fleet, EconomyState economy, FleetUnit unit, RepairPlan plan, bool auto,
            RepairReason reason = RepairReason.None, double threshold = 0)
        {
            // El parte se empieza antes de abrir el trabajo, con el chasis con que se decidió la entrada (0.0.96).
            TextComposer t = state.Draft().Add(unit.Callsign).Add(" ENTRA EN EL TALLER");
            if (reason != RepairReason.None) AddReason(t.Add(" ("), reason, unit.Condition, threshold).Add(')');
            RepairJob job = state.Open(unit);
            job.Repair = plan.Repair;
            job.Service = plan.Service;
            job.Auto = auto;
            job.FromCondition = unit.Condition;
            job.RepairMinutes = plan.RepairMinutes;
            job.ServiceMinutes = plan.ServiceMinutes;
            job.Cost = plan.Cost;
            fleet.EnterWorkshop(unit);
            if (auto) state.AutoJobs++;
            AddCostText(AddWorkText(t.Add(": "), plan.Repair, plan.Service, unit.Condition, unit).Add(". MATERIAL: "), economy, plan.Cost);
            FleetSystem.AddHours(t.Add(" · "), RealMinutes(state, plan.TotalMinutes)).Add(" DE FOSO");
            context.Log.Post(LogChannel.Logistics, Precedence.Routine, RepairState.Callsign, t);
            return job;
        }

        /// <summary>
        /// Motivo de una entrada automática (0.0.96): "AUTOMÁTICO: FUERA DE SERVICIO, CHASIS 20 %", "AUTOMÁTICO: CHASIS 50 %
        /// BAJO EL 60 %" o "AUTOMÁTICO: REVISIÓN VENCIDA".
        /// </summary>
        internal static TextComposer AddReason(TextComposer into, RepairReason reason, double condition, double threshold)
        {
            switch (reason)
            {
                case RepairReason.Unserviceable:
                    return FleetSystem.AddPercent(into.Add("AUTOMÁTICO: FUERA DE SERVICIO, CHASIS "), condition);
                case RepairReason.Worn:
                    return FleetSystem.AddPercent(FleetSystem.AddPercent(into.Add("AUTOMÁTICO: CHASIS "), condition).Add(" BAJO EL "), threshold);
                case RepairReason.Overdue:
                    return into.Add("AUTOMÁTICO: REVISIÓN VENCIDA");
                default:
                    return into;
            }
        }

        /// <summary>Por qué la unidad no puede entrar en el taller (vacío si puede).</summary>
        public static RepairResult Check(RepairState state, FleetUnit unit, RepairPlan plan)
        {
            if (unit == null) return RepairResult.Invalid;
            if (unit.Status == FleetUnitStatus.Workshop) return RepairResult.NoChange;
            if (unit.Status != FleetUnitStatus.InBase) return RepairResult.NotInBase;
            if (unit.Stationed) return RepairResult.Stationed;
            if (!plan.Any) return RepairResult.NothingToDo;
            if (state.Jobs.Count >= RepairState.MaxJobs) return RepairResult.QueueFull;
            return RepairResult.Done;
        }
    }

    /// <summary>Base de las órdenes del taller del parque, con parte en la red MOVIMIENTOS.</summary>
    public abstract class RepairCommand : ISimCommand
    {
        public abstract string Name { get; }

        public RepairResult Result { get; protected set; }

        /// <summary>Detalle de la negativa o del trabajo.</summary>
        public string Detail { get; protected set; } = string.Empty;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            RepairState state;
            FleetState fleet;
            EconomyState economy;
            if (!context.Services.TryGet(out state) || !context.Services.TryGet(out fleet) || !context.Services.TryGet(out economy))
            {
                Result = RepairResult.Invalid;
                return;
            }

            if (!RepairOps.IsActive(context))
            {
                Result = RepairResult.Locked;
                Detail = RepairResults.Label(Result);
                return;
            }

            Result = Apply(context, state, fleet, economy);
        }

        protected abstract RepairResult Apply(SimulationContext context, RepairState state, FleetState fleet, EconomyState economy);

        protected static void Routine(SimulationContext context, string text) => context.Log.Routine(LogChannel.Logistics, RepairState.Callsign, text);
    }

    /// <summary>
    /// AL TALLER: pasa al taller una unidad del parque de Base Central con su trabajo (reparación del
    /// daño, revisión vencida o, si no hay nada que reparar, revisión anticipada).
    /// </summary>
    public sealed class SendToWorkshopCommand : RepairCommand
    {
        public SendToWorkshopCommand(int serial)
        {
            Serial = serial;
        }

        public int Serial { get; }

        public override string Name => "AL TALLER";

        protected override RepairResult Apply(SimulationContext context, RepairState state, FleetState fleet, EconomyState economy)
        {
            FleetUnit unit = fleet.Unit(Serial);
            RepairPlan plan = RepairOps.Plan(unit, false);
            RepairResult check = RepairOps.Check(state, unit, plan);
            if (check != RepairResult.Done)
            {
                Detail = unit != null ? unit.Callsign + ": " + RepairResults.Label(check) : RepairResults.Label(check);
                if (unit != null && check != RepairResult.NoChange) Routine(context, unit.Callsign + " NO PASA AL TALLER: " + RepairResults.Label(check));
                return check;
            }

            RepairOps.Enter(context, state, fleet, economy, unit, plan, false);
            Detail = RepairOps.WorkText(plan.Repair, plan.Service, unit.Condition, unit);
            return RepairResult.Done;
        }
    }

    /// <summary>
    /// RETIRAR: devuelve al parque una unidad del taller. En cola sale sin coste; en el foso conserva
    /// el chasis ya recuperado, pierde la revisión sin terminar y el material consumido no vuelve.
    /// </summary>
    public sealed class WithdrawFromWorkshopCommand : RepairCommand
    {
        public WithdrawFromWorkshopCommand(int serial)
        {
            Serial = serial;
        }

        public int Serial { get; }

        public override string Name => "RETIRAR DEL TALLER";

        protected override RepairResult Apply(SimulationContext context, RepairState state, FleetState fleet, EconomyState economy)
        {
            RepairJob job = state.Of(Serial);
            FleetUnit unit = fleet.Unit(Serial);
            if (job == null || unit == null) return RepairResult.NotQueued;
            bool started = job.Started;
            state.Close(job);
            fleet.LeaveWorkshop(unit);
            state.TotalWithdrawn++;
            Detail = started ? "CHASIS AL " + FleetSystem.Percent(unit.Condition) : "SIN COSTE";
            Routine(context, unit.Callsign + " RETIRADO DEL TALLER " + (started
                ? "CON EL CHASIS AL " + FleetSystem.Percent(unit.Condition) + (job.Service ? ". REVISIÓN SIN TERMINAR" : string.Empty) + ". EL MATERIAL CONSUMIDO NO SE RECUPERA"
                : "ANTES DE PASAR AL FOSO, SIN COSTE") + ". VUELVE AL PARQUE");
            return RepairResult.Done;
        }
    }

    /// <summary>PRIORIDAD: adelanta un trabajo en cola al primer puesto.</summary>
    public sealed class PrioritizeRepairCommand : RepairCommand
    {
        public PrioritizeRepairCommand(int serial)
        {
            Serial = serial;
        }

        public int Serial { get; }

        public override string Name => "PRIORIDAD DE TALLER";

        protected override RepairResult Apply(SimulationContext context, RepairState state, FleetState fleet, EconomyState economy)
        {
            RepairJob job = state.Of(Serial);
            if (job == null) return RepairResult.NotQueued;
            if (!state.Promote(job)) return RepairResult.NoChange;
            Routine(context, job.Callsign + " PASA AL PRIMER PUESTO DE LA COLA DEL TALLER");
            return RepairResult.Done;
        }
    }

    /// <summary>Política automática del taller: umbral de chasis y revisiones vencidas.</summary>
    public sealed class SetRepairPolicyCommand : RepairCommand
    {
        public SetRepairPolicyCommand(RepairPolicy policy, bool services)
        {
            Policy = policy;
            Services = services;
        }

        public RepairPolicy Policy { get; }

        public bool Services { get; }

        public override string Name => "POLÍTICA DE TALLER";

        protected override RepairResult Apply(SimulationContext context, RepairState state, FleetState fleet, EconomyState economy)
        {
            if (Policy < RepairPolicy.Off || Policy > RepairPolicy.Below80) return RepairResult.Invalid;
            if (state.Policy == Policy && state.Services == Services) return RepairResult.NoChange;
            state.Policy = Policy;
            state.Services = Services;
            state.Touch();
            Routine(context, "TALLER AUTOMÁTICO: REPARACIÓN " + RepairResults.PolicyLabel(Policy) + " · REVISIONES VENCIDAS " + (Services ? "AUTOMÁTICAS" : "POR ORDEN")
                + (Policy != RepairPolicy.Off || Services ? ". NO RETIRA LA ÚLTIMA UNIDAD LISTA DE CADA TIPO MIENTRAS SIGA EN SERVICIO" : string.Empty));
            return RepairResult.Done;
        }
    }
}
