using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Commands;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Air;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Orders;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Logistics.Convoys
{
    /// <summary>Medio del reabastecimiento urgente de un puesto (0.0.52).</summary>
    public enum ResupplyMeans : byte
    {
        /// <summary>Convoy terrestre con los palés de munición que faltan.</summary>
        Road = 0,

        /// <summary>Vuelo del puente aéreo con lo que más falta al puesto.</summary>
        Air = 1,
    }

    /// <summary>Resultado de una orden de reabastecimiento urgente.</summary>
    public enum ResupplyResult : byte
    {
        /// <summary>Orden en cola: todavía no ha pasado por la simulación.</summary>
        Pending = 0,

        /// <summary>Orden mal formada o destino desconocido.</summary>
        Invalid = 1,

        /// <summary>Centro de convoyes o puente aéreo sin constituir.</summary>
        Locked = 2,

        /// <summary>El puesto del sector se perdió con su caída.</summary>
        SectorLost = 3,

        /// <summary>El puesto tiene munición para el horizonte con lo que va en camino.</summary>
        NoNeed = 4,

        /// <summary>El centro de convoyes o el puente aéreo rechazó el despacho (detalle en la orden).</summary>
        Rejected = 5,

        /// <summary>Convoy o vuelo despachado.</summary>
        Done = 6,
    }

    /// <summary>Línea del plan de reabastecimiento urgente: una caja de munición del puesto.</summary>
    public struct ResupplyLine
    {
        /// <summary>Regla del muelle de la caja.</summary>
        public int Rule;

        public ItemId Box;

        /// <summary>Cajas que faltan para el horizonte, contando lo que va en camino.</summary>
        public double Missing;

        /// <summary>Palés que pide el plan (enteros, sin pasar de la capacidad del puesto).</summary>
        public int Pallets;

        /// <summary>Palés de la caja en el muelle de Base Central.</summary>
        public double OnDock;
    }

    /// <summary>
    /// Reabastecimiento urgente de munición (0.0.52): las cajas que faltan a un puesto avanzado para
    /// <see cref="TargetHours"/> horas de su gasto vigente (sostenimiento por la postura o gasto de combate
    /// medido, el mayor), descontando lo que va en camino, en palés enteros que quepan en el depósito.
    /// </summary>
    public static class UrgentResupply
    {
        /// <summary>Horas de gasto que repone la orden urgente (el horizonte del tiempo restante de combate).</summary>
        public const double TargetHours = 72;

        /// <summary>Plan de palés de munición para el puesto del sector (vacío si no hay muelle o puesto).</summary>
        public static List<ResupplyLine> Plan(SimulationContext context, SectorDefinition sector) => Plan(context, sector, new List<ResupplyLine>());

        /// <summary>El plan de <see cref="Plan(SimulationContext, SectorDefinition)"/>, en la lista dada (la vacía antes; 0.0.92).</summary>
        public static List<ResupplyLine> Plan(SimulationContext context, SectorDefinition sector, List<ResupplyLine> lines)
        {
            lines.Clear();
            ConvoyState convoys;
            DockState dock;
            OutpostState outposts;
            EconomyState economy;
            if (sector == null || !context.Services.TryGet(out convoys) || !context.Services.TryGet(out dock) || !context.Services.TryGet(out outposts)
                || !context.Services.TryGet(out economy))
            {
                return lines;
            }

            RouteNodeDefinition target = convoys.Catalog.OutpostOf(sector);
            Stockpile stock = convoys.Depot(sector);
            Outpost outpost = outposts.Of(sector);
            if (target == null || stock == null || outpost == null) return lines;
            double factor = OutpostSystem.Factor(context);
            for (int r = 0; r < dock.Rules.Count; r++)
            {
                PalletRule rule = dock.Rules[r];
                if (rule.BoxesPerPallet <= 0 || !IsAmmo(convoys.Catalog, rule.Box)) continue;
                OutpostUpkeepLine line = outpost.LineOf(rule.Box);
                double perDay = line != null ? outpost.RateOf(line, factor) : 0;
                if (perDay <= 1e-9) continue;
                double have = stock.Get(rule.Box) + RouteOrderSystem.Gauge.Incoming(convoys, dock, target, rule.Box);
                double missing = Math.Max(0, perDay * TargetHours / 24 - have);
                double room = stock.Capacity(rule.Box) - have;
                int pallets = missing > 1e-9 ? (int)Math.Ceiling(missing / rule.BoxesPerPallet - 1e-9) : 0;
                pallets = Math.Max(0, Math.Min(pallets, (int)Math.Floor(room / rule.BoxesPerPallet + 1e-9)));
                lines.Add(new ResupplyLine { Rule = r, Box = rule.Box, Missing = missing, Pallets = pallets, OnDock = economy.Base.Get(rule.Pallet) });
            }

            return lines;
        }

        /// <summary>Palés que pide el plan.</summary>
        public static int Pallets(List<ResupplyLine> plan)
        {
            int n = 0;
            for (int i = 0; i < plan.Count; i++) n += plan[i].Pallets;
            return n;
        }

        /// <summary>Palés del plan que hay en el muelle (los que el convoy puede llevar ya).</summary>
        public static int Available(List<ResupplyLine> plan)
        {
            int n = 0;
            for (int i = 0; i < plan.Count; i++) n += Math.Min(plan[i].Pallets, (int)Math.Floor(plan[i].OnDock + 1e-9));
            return n;
        }

        /// <summary>"3 PALÉS: 2 DE CAJAS 7.62MM, 1 DE CAJAS COHETES AT" (vacío sin palés).</summary>
        public static string PlanText(GameCatalog catalog, List<ResupplyLine> plan)
        {
            int total = Pallets(plan);
            if (total == 0) return string.Empty;
            var sb = new StringBuilder(PalletsText(total)).Append(": ");
            bool first = true;
            for (int i = 0; i < plan.Count; i++)
            {
                if (plan[i].Pallets == 0) continue;
                if (!first) sb.Append(", ");
                first = false;
                sb.Append(plan[i].Pallets.ToString(CultureInfo.InvariantCulture)).Append(" DE ").Append(catalog.Items[plan[i].Box].Name.ToUpperInvariant());
            }

            return sb.ToString();
        }

        public static string PalletsText(int n) => n.ToString(CultureInfo.InvariantCulture) + (n == 1 ? " PALÉ" : " PALÉS");

        /// <summary>El mismo texto que <see cref="PalletsText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.92).</summary>
        public static TextComposer AddPalletsText(TextComposer into, int n) => into.Add((long)n, "0").Add(n == 1 ? " PALÉ" : " PALÉS");

        /// <summary>El mismo texto que <see cref="PlanText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.92).</summary>
        public static TextComposer AddPlanText(TextComposer into, GameCatalog catalog, List<ResupplyLine> plan)
        {
            int total = Pallets(plan);
            if (total == 0) return into;
            AddPalletsText(into, total).Add(": ");
            bool first = true;
            for (int i = 0; i < plan.Count; i++)
            {
                if (plan[i].Pallets == 0) continue;
                if (!first) into.Add(", ");
                first = false;
                into.Add((long)plan[i].Pallets, "0").Add(" DE ").AddUpperInvariant(catalog.Items[plan[i].Box].Name);
            }

            return into;
        }

        /// <summary>La caja es la de un calibre del catálogo.</summary>
        public static bool IsAmmo(GameCatalog catalog, ItemId box)
        {
            foreach (CaliberDefinition c in catalog.Calibers)
            {
                if (c.BoxItem == box) return true;
            }

            return false;
        }

        public static string Label(ResupplyResult result)
        {
            switch (result)
            {
                case ResupplyResult.Locked: return "SIN MEDIOS CONSTITUIDOS";
                case ResupplyResult.SectorLost: return "SECTOR CAÍDO";
                case ResupplyResult.NoNeed: return "PUESTO CUBIERTO";
                case ResupplyResult.Rejected: return "DESPACHO RECHAZADO";
                case ResupplyResult.Done: return "CUMPLIDA";
                case ResupplyResult.Pending: return "EN COLA";
                default: return "ORDEN NO VÁLIDA";
            }
        }

        public static string MeansText(ResupplyMeans means) => means == ResupplyMeans.Air ? "PUENTE AÉREO" : "CONVOY";
    }

    /// <summary>
    /// Orden de reabastecimiento urgente de un puesto avanzado (0.0.52), desde el monitor del frente. Por
    /// carretera, despacha desde Base Central un convoy con los palés de munición del plan de
    /// <see cref="UrgentResupply"/> (hasta <see cref="ConvoyState.MaxPallets"/>), con la escolta de la
    /// política vigente; por aire, un vuelo del puente aéreo que aterriza si el puesto tiene zona de toma o
    /// lanza la carga si no, compuesta según lo que más falta al puesto. Deja parte PRIORITARIO.
    /// </summary>
    public sealed class UrgentResupplyCommand : ISimCommand
    {
        public UrgentResupplyCommand(string sectorId, ResupplyMeans means)
        {
            SectorId = sectorId;
            Means = means;
        }

        public string SectorId { get; }

        public ResupplyMeans Means { get; }

        public string Name => "REABASTECIMIENTO URGENTE";

        public ResupplyResult Result { get; private set; }

        /// <summary>Número del convoy o vuelo despachado (0 si no salió).</summary>
        public int Number { get; private set; }

        /// <summary>Palés del convoy despachado.</summary>
        public int Pallets { get; private set; }

        /// <summary>Motivo del rechazo o resumen del despacho.</summary>
        public string Detail { get; private set; } = string.Empty;

        public void Execute(SimulationContext context, in TickContext tick)
        {
            ConvoyState convoys;
            FleetState fleet;
            RouteNodeDefinition node = context.Services.TryGet(out convoys) ? ConvoyNodes.Resolve(convoys.Catalog, SectorId, false) : null;
            if (node == null || node.Kind != RouteNodeKind.Outpost || node.Sector == null || !context.Services.TryGet(out fleet) || Means > ResupplyMeans.Air)
            {
                Result = ResupplyResult.Invalid;
                return;
            }

            SectorDefinition sector = node.Sector;
            if (ConvoyNodes.Lost(context, node))
            {
                Result = ResupplyResult.SectorLost;
                Detail = "PUESTO " + sector.Callsign + " PERDIDO CON LA CAÍDA DEL SECTOR";
                return;
            }

            if (Means == ResupplyMeans.Air) Fly(context, node);
            else Drive(context, convoys, fleet, node);
            if (Result != ResupplyResult.Done) return;
            context.Counters.Increment(Means == ResupplyMeans.Air ? LogisticsCounters.UrgentFlights : LogisticsCounters.UrgentConvoys);
            context.Log.Priority(LogChannel.Logistics, ConvoyState.Callsign, "REABASTECIMIENTO URGENTE A " + sector.Callsign + ": " + Detail);
        }

        private void Drive(SimulationContext context, ConvoyState convoys, FleetState fleet, RouteNodeDefinition node)
        {
            if (!ConvoySystem.IsUnlocked(context, fleet))
            {
                Result = ResupplyResult.Locked;
                Detail = "CENTRO DE CONVOYES SIN CONSTITUIR";
                return;
            }

            List<ResupplyLine> plan = UrgentResupply.Plan(context, node.Sector);
            int want = UrgentResupply.Pallets(plan);
            if (want == 0)
            {
                Result = ResupplyResult.NoNeed;
                Detail = "PUESTO " + node.Sector.Callsign + " CON MUNICIÓN PARA " + UrgentResupply.TargetHours.ToString("0", CultureInfo.InvariantCulture)
                    + " H CON LO QUE VA EN CAMINO";
                return;
            }

            DockState dock;
            context.Services.TryGet(out dock);
            var quota = new int[dock.Rules.Count];
            for (int i = 0; i < plan.Count; i++) quota[plan[i].Rule] = plan[i].Pallets;
            var order = new QuickConvoyCommand(node.Sector.Id, ConvoyKind.Pallets) { PalletQuota = quota, Pallets = Math.Min(ConvoyState.MaxPallets, want) };
            order.Execute(context, default(TickContext));
            if (order.Result != ConvoyOrderResult.Done)
            {
                Result = ResupplyResult.Rejected;
                Detail = order.Result == ConvoyOrderResult.NoStock
                    ? (DockSystem.IsUnlocked(context) ? "SIN PALÉS NI CAJAS DE " + UrgentResupply.PlanText(convoys.Catalog, plan) + " EN EL MUELLE DE BASE CENTRAL"
                        : "SIN CAJAS EN EL POLVORÍN DE BASE CENTRAL PARA " + UrgentResupply.PlanText(convoys.Catalog, plan) + " (MUELLE DE EXPEDICIÓN SIN HABILITAR)")
                    : ConvoyOrderResults.Label(order.Result) + (order.Detail.Length > 0 ? ": " + order.Detail : string.Empty);
                return;
            }

            Number = order.Number;
            Convoy c = null;
            for (int i = 0; i < convoys.Convoys.Count && c == null; i++) if (convoys.Convoys[i].Number == order.Number) c = convoys.Convoys[i];
            Pallets = 0;
            for (int i = 0; c != null && i < c.Cargo.Count; i++)
            {
                for (int r = 0; r < dock.Rules.Count; r++) if (dock.Rules[r].Pallet == c.Cargo[i].Item) Pallets += (int)Math.Round(c.Cargo[i].Amount);
            }

            Result = ResupplyResult.Done;
            Detail = ConvoyState.ConvoyPrefix + Number.ToString(CultureInfo.InvariantCulture) + " CON " + (c != null ? ConvoySystem.CargoText(convoys.Catalog, c) : UrgentResupply.PalletsText(Pallets))
                + (order.LooseBoxes > 0 ? (DockSystem.IsUnlocked(context) ? " (CAJAS SUELTAS: SIN PALÉS FORMADOS EN EL MUELLE)" : " (CAJAS SUELTAS: MUELLE DE EXPEDICIÓN SIN HABILITAR)")
                    : Pallets < want ? " (" + UrgentResupply.PalletsText(want - Pallets) + " DEL PLAN SIN EXISTENCIAS EN EL MUELLE)" : string.Empty);
        }

        private void Fly(SimulationContext context, RouteNodeDefinition node)
        {
            if (!AirOps.IsActive(context))
            {
                Result = ResupplyResult.Locked;
                Detail = "PUENTE AÉREO SIN CONSTITUIR";
                return;
            }

            AirMode mode = node.Sector.Landing != LandingZone.None ? AirMode.Land : AirMode.Drop;
            AirSortie sortie;
            string detail;
            AirliftResult result = AirOps.Launch(context, node, mode, 0, null, out sortie, out detail);
            if (result == AirliftResult.NoNeed)
            {
                Result = ResupplyResult.NoNeed;
                Detail = detail ?? string.Empty;
                return;
            }

            if (result != AirliftResult.Done || sortie == null)
            {
                Result = ResupplyResult.Rejected;
                Detail = AirliftResults.Label(result) + (!string.IsNullOrEmpty(detail) ? ": " + detail : string.Empty);
                return;
            }

            Number = sortie.Number;
            Result = ResupplyResult.Done;
            Detail = sortie.Label + (mode == AirMode.Land ? " CON TOMA EN EL PUESTO" : " CON LANZAMIENTO SOBRE EL PUESTO");
        }
    }
}
