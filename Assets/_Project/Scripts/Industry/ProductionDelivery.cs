using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core.Events;
using Retaguardia.Core.Systems;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Storage;

namespace Retaguardia.Industry
{
    /// <summary>
    /// Entrega de producción en Base Central, común a puestos manuales y líneas automáticas:
    /// suma a existencias, publica <see cref="ProductionCompleted"/>, registra la merma por falta
    /// de espacio y mantiene los contadores de campaña (cartuchos, cajas, chatarra).
    /// </summary>
    internal static class ProductionDelivery
    {
        private static readonly List<ItemAmount> Scratch = new List<ItemAmount>();

        /// <summary>Entrega <paramref name="amount"/> y devuelve lo que entró en almacén.</summary>
        public static double Deliver(SimulationContext context, EconomyState economy, GameCatalog catalog,
            string recipeId, ItemId item, double amount, bool manual)
        {
            Stockpile stock = economy.Base;
            double accepted = stock.Add(item, amount);
            string key = economy.Catalog.KeyOf(item);
            if (accepted > 0) context.Events.Publish(new ProductionCompleted(recipeId, key, accepted, stock.LocationId, manual));
            if (amount - accepted > 1e-9)
            {
                context.Counters.Add(ProductionCounters.Wasted, amount - accepted);
                context.Events.Publish(new ResourceWasted(stock.LocationId, key, amount - accepted, "ALMACÉN LLENO"));
            }

            CaliberDefinition caliber;
            if (catalog != null && catalog.TryGetCaliberForBox(item, out caliber)) context.Counters.Add(ProductionCounters.Boxes, accepted);
            else if (catalog != null && catalog.TryGetCaliberForRound(item, out caliber))
            {
                context.Counters.Add(ProductionCounters.Rounds, accepted);
                if (caliber.WeaponClass == WeaponClass.AntiTank || caliber.WeaponClass == WeaponClass.Mortar) context.Counters.Add(ProductionCounters.Ordnance, accepted);
            }
            else if (key == ItemKeys.Scrap) context.Counters.Add(ProductionCounters.ScrapCollected, accepted);
            return accepted;
        }

        /// <summary>Devuelve a almacén material ya retirado (anulación de ciclo); lo que no cabe se pierde.</summary>
        public static void Refund(SimulationContext context, EconomyState economy, ItemId item, double amount)
        {
            if (amount <= 0) return;
            Stockpile stock = economy.Base;
            double accepted = stock.Add(item, amount);
            if (amount - accepted > 1e-9)
            {
                context.Counters.Add(ProductionCounters.Wasted, amount - accepted);
                context.Events.Publish(new ResourceWasted(stock.LocationId, economy.Catalog.KeyOf(item), amount - accepted, "ALMACÉN LLENO"));
            }
        }

        /// <summary>Lo que falta en <paramref name="stock"/> para <paramref name="multiplier"/> veces <paramref name="inputs"/>.</summary>
        public static ItemBundle Shortfall(Stockpile stock, ItemBundle inputs, double multiplier)
        {
            Scratch.Clear();
            for (int i = 0; i < inputs.Count; i++)
            {
                double missing = inputs[i].Amount * multiplier - stock.Get(inputs[i].Item);
                if (missing > 1e-9) Scratch.Add(new ItemAmount(inputs[i].Item, missing));
            }

            return new ItemBundle(Scratch);
        }

        /// <summary>Máscara de entradas que no alcanzan para <paramref name="multiplier"/> veces la receta (bit i = entrada i).</summary>
        public static long MissingMask(Stockpile stock, ItemBundle inputs, double multiplier)
        {
            long mask = 0;
            for (int i = 0; i < inputs.Count && i < 63; i++)
            {
                if (inputs[i].Amount * multiplier - stock.Get(inputs[i].Item) > 1e-9) mask |= 1L << i;
            }

            return mask;
        }

        /// <summary>Motivo legible de falta de espacio para un artículo.</summary>
        public static string NoRoomText(Stockpile stock, ItemId item)
        {
            string name = stock.Catalog[item].Name;
            switch (stock.NoRoomReason(item))
            {
                case RoomLimit.StockLimit:
                    return "LÍMITE DE EXISTENCIAS ALCANZADO EN " + name;
                case RoomLimit.Facility:
                    Facility f = stock.Layout.FacilityOf(item);
                    string where = !f.HasSections ? f.Name : f.SectionOf(item) > 0 ? "SECCIÓN Y ZONA COMÚN DE " + f.Name : "ZONA COMÚN DE " + f.Name;
                    return where + " SIN ESPACIO PARA " + name + " (PRIORIDAD " + stock.Layout.PriorityOf(item).ToLabel() + ")";
                default:
                    return "ALMACÉN LLENO PARA " + name;
            }
        }
    }
}
