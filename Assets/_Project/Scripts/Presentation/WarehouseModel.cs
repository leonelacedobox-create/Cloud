using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Numerics;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Storage;

namespace Retaguardia.Presentation
{
    /// <summary>Artículo dentro de un depósito, tal como lo muestra LOGÍSTICA › ALMACENES.</summary>
    public sealed class StoredItemRow
    {
        public string ItemKey { get; internal set; }

        public string Name { get; internal set; }

        public string Unit { get; internal set; }

        public string AmountText { get; internal set; }

        /// <summary>Lo que podría llegar a haber ahora: existencias más hueco real (cubeta, límite y depósito).</summary>
        public string CeilingText { get; internal set; }

        public string RateText { get; internal set; }

        public int RateSign { get; internal set; }

        public double Fill { get; internal set; }

        public FillState State { get; internal set; }

        public FillPriority Priority { get; internal set; }

        public string PriorityText { get; internal set; }

        public bool HasLimit { get; internal set; }

        public double Limit { get; internal set; }

        public string LimitText { get; internal set; }

        /// <summary>Paso del ajuste de límite: 10 % de la capacidad de su cubeta, redondeado.</summary>
        public double LimitStep { get; internal set; }

        /// <summary>Capacidad de la cubeta del artículo (sin límite ni depósito).</summary>
        public double BinCapacity { get; internal set; }

        /// <summary>Motivo por el que no entra más (vacío si hay hueco).</summary>
        public string BlockText { get; internal set; }

        public string Description { get; internal set; }
    }

    /// <summary>Depósito de una ubicación con su ocupación y sus artículos.</summary>
    public sealed class FacilityPanel
    {
        internal readonly List<StoredItemRow> ItemRows = new List<StoredItemRow>();

        public string Id { get; internal set; }

        public string Name { get; internal set; }

        public string Abbreviation { get; internal set; }

        public string Description { get; internal set; }

        public bool Unlimited { get; internal set; }

        public string FillText { get; internal set; }

        public string StatusText { get; internal set; }

        public double Fill { get; internal set; }

        public FillState State { get; internal set; }

        public IReadOnlyList<StoredItemRow> Items => ItemRows;
    }

    /// <summary>
    /// LOGÍSTICA › ALMACENES (0.0.8): árbol Base Central → depósito → artículo, con ocupación,
    /// prioridad de llenado y límite de stock. Solo lectura de estado; las órdenes salen como
    /// comandos de simulación.
    /// </summary>
    public sealed class WarehouseModel
    {
        public const string BaseLocation = "loc.base";

        private static readonly FillPriority[] PriorityCycle = { FillPriority.Normal, FillPriority.High, FillPriority.Low };

        private readonly List<FacilityPanel> _facilities = new List<FacilityPanel>();
        private readonly List<ItemId> _scratch = new List<ItemId>();

        public IReadOnlyList<FacilityPanel> Facilities => _facilities;

        public string LocationName { get; private set; } = string.Empty;

        public string SummaryText { get; private set; } = string.Empty;

        /// <summary>Cambia cuando cambia la estructura (depósitos o artículos visibles), no los valores.</summary>
        public int StructureRevision { get; private set; }

        public NotationStyle Notation { get; set; } = NotationStyle.SiPrefix;

        public void Refresh(GameManager game)
        {
            StorageState storage;
            if (!game.Context.Services.TryGet(out storage))
            {
                if (_facilities.Count > 0)
                {
                    _facilities.Clear();
                    StructureRevision++;
                }

                return;
            }

            StorageLayout layout = storage.LayoutOf(BaseLocation);
            if (layout == null) return;
            Stockpile stock = layout.Stock;
            LocationName = stock.DisplayName;
            bool structural = _facilities.Count != layout.Facilities.Count;
            while (_facilities.Count < layout.Facilities.Count) _facilities.Add(new FacilityPanel());
            if (_facilities.Count > layout.Facilities.Count) _facilities.RemoveRange(layout.Facilities.Count, _facilities.Count - layout.Facilities.Count);

            int warning = 0, full = 0, limits = 0;
            for (int f = 0; f < layout.Facilities.Count; f++)
            {
                Facility facility = layout.Facilities[f];
                FacilityPanel panel = _facilities[f];
                if (panel.Id != facility.Id)
                {
                    structural = true;
                    panel.Id = facility.Id;
                    panel.Name = facility.Name;
                    panel.Abbreviation = facility.Definition.Abbreviation;
                    panel.Description = facility.Definition.Description;
                    panel.Unlimited = facility.Unlimited;
                }

                BindFacility(panel, facility, storage.AlertOf(StorageState.FacilityKey(facility)));
                if (panel.State == FillState.Full) full++;
                else if (panel.State == FillState.Warning) warning++;

                _scratch.Clear();
                foreach (ItemId item in facility.Items)
                {
                    if (Visible(stock, item)) _scratch.Add(item);
                    if (stock.HasLimit(item)) limits++;
                }

                if (_scratch.Count != panel.ItemRows.Count) structural = true;
                while (panel.ItemRows.Count < _scratch.Count) panel.ItemRows.Add(new StoredItemRow());
                if (panel.ItemRows.Count > _scratch.Count) panel.ItemRows.RemoveRange(_scratch.Count, panel.ItemRows.Count - _scratch.Count);
                for (int i = 0; i < _scratch.Count; i++)
                {
                    StoredItemRow row = panel.ItemRows[i];
                    string key = stock.Catalog.KeyOf(_scratch[i]);
                    if (row.ItemKey != key) structural = true;
                    BindItem(row, stock, layout, _scratch[i]);
                }
            }

            if (structural) StructureRevision++;
            SummaryText = LocationName + " · DEPÓSITOS " + layout.Facilities.Count
                + " · EN ALERTA " + warning
                + " · COMPLETOS " + full
                + " · LÍMITES DE STOCK " + limits
                + " · MERMA POR FALTA DE ESPACIO " + NumberFormatter.Format(WastedMass(stock), Notation) + " KG";
        }

        /// <summary>Se muestran los artículos que existen o existieron en la ubicación, o que tienen órdenes de almacén.</summary>
        public static bool Visible(Stockpile stock, ItemId item)
        {
            ItemDefinition def = stock.Catalog[item];
            return def.ShowInTopBar
                || stock.Get(item) > 0
                || stock.LifetimeIn(item) > 0
                || stock.HasLimit(item)
                || (stock.Layout != null && stock.Layout.PriorityOf(item) != StorageLayout.DefaultPriority(def));
        }

        /// <summary>Siguiente prioridad del ciclo NORMAL → ALTA → BAJA → NORMAL.</summary>
        public static FillPriority NextPriority(FillPriority current)
        {
            int index = Array.IndexOf(PriorityCycle, current);
            return PriorityCycle[(index + 1) % PriorityCycle.Length];
        }

        /// <summary>
        /// Límite resultante de un paso (+1/-1) sobre la fila. Sin límite, bajar fija el límite un
        /// paso por debajo de la capacidad de la cubeta; subir por encima de ella lo retira (∞).
        /// </summary>
        public static double SteppedLimit(StoredItemRow row, int direction)
        {
            double step = row.LimitStep;
            double current = row.HasLimit ? row.Limit : row.BinCapacity;
            double next = Math.Round((current + direction * step) / step) * step;
            if (next >= row.BinCapacity - 1e-9) return double.PositiveInfinity;
            return Math.Max(0, next);
        }

        public static SetFillPriorityCommand SetPriority(GameManager game, string itemKey, FillPriority priority)
        {
            if (game == null || game.State != GameState.Running) return null;
            var cmd = new SetFillPriorityCommand(BaseLocation, itemKey, priority);
            game.Enqueue(cmd);
            return cmd;
        }

        public static SetStockLimitCommand SetLimit(GameManager game, string itemKey, double limit)
        {
            if (game == null || game.State != GameState.Running) return null;
            var cmd = new SetStockLimitCommand(BaseLocation, itemKey, limit);
            game.Enqueue(cmd);
            return cmd;
        }

        private static void BindFacility(FacilityPanel panel, Facility facility, FillAlert alert)
        {
            string unit = facility.Definition.MeasureUnit.ToUpperInvariant();
            if (facility.Unlimited)
            {
                panel.Fill = 0;
                panel.State = FillState.Normal;
                panel.FillText = "SIN LÍMITE DE CAPACIDAD";
                panel.StatusText = "OPERATIVO";
                return;
            }

            double used = facility.Used;
            double capacity = facility.Capacity;
            panel.Fill = SafeNumber.Clamp01(SafeNumber.SafeDivide(used, capacity));
            panel.State = alert == FillAlert.Full ? FillState.Full
                : alert == FillAlert.Warning ? FillState.Warning
                : used <= 0 ? FillState.Empty
                : FillState.Normal;
            panel.FillText = F0(used) + " / " + F0(capacity) + " " + unit + " (" + F0(panel.Fill * 100) + "%)";
            switch (alert)
            {
                case FillAlert.Full:
                    panel.StatusText = "COMPLETO · SOLO ADMITE SALIDAS";
                    break;
                case FillAlert.Warning:
                    panel.StatusText = "SOBRE EL 80% · PRIORIDAD BAJA EN ESPERA";
                    break;
                default:
                    panel.StatusText = "OPERATIVO";
                    break;
            }
        }

        private void BindItem(StoredItemRow row, Stockpile stock, StorageLayout layout, ItemId item)
        {
            ItemDefinition def = stock.Catalog[item];
            string key = def.Id;
            if (row.ItemKey != key)
            {
                row.ItemKey = key;
                row.Name = def.Name;
                row.Unit = def.Unit.ToUpperInvariant();
                row.Description = def.Description;
            }

            double amount = stock.Get(item);
            double ceiling = stock.EffectiveCapacity(item);
            double rate = stock.Rate(item).Net;
            row.AmountText = NumberFormatter.Format(amount, Notation);
            row.CeilingText = NumberFormatter.Format(ceiling, Notation);
            row.Fill = ceiling <= 0 ? 1 : SafeNumber.Clamp01(amount / ceiling);
            row.RateText = NumberFormatter.FormatRate(rate).ToUpperInvariant();
            row.RateSign = rate > 0.005 ? 1 : (rate < -0.005 ? -1 : 0);
            row.State = row.Fill >= 1 - 1e-9 ? FillState.Full
                : row.Fill >= TopBarModel.WarningFill ? FillState.Warning
                : amount <= 0 ? FillState.Empty
                : FillState.Normal;
            row.Priority = layout.PriorityOf(item);
            row.PriorityText = "PRIORIDAD " + row.Priority.ToLabel();
            row.BinCapacity = stock.Capacity(item);
            row.LimitStep = Math.Max(1, Math.Round(row.BinCapacity * 0.1));
            row.HasLimit = stock.HasLimit(item);
            row.Limit = row.HasLimit ? stock.Limit(item) : double.PositiveInfinity;
            row.LimitText = row.HasLimit ? "LÍMITE " + NumberFormatter.Format(row.Limit, Notation) + " " + row.Unit : "SIN LÍMITE";
            row.BlockText = stock.Free(item) > 1e-9 ? string.Empty : BlockText(stock, layout, item);
        }

        private static string BlockText(Stockpile stock, StorageLayout layout, ItemId item)
        {
            switch (stock.NoRoomReason(item))
            {
                case RoomLimit.StockLimit:
                    return "LÍMITE DE STOCK ALCANZADO";
                case RoomLimit.Facility:
                    return layout.FacilityOf(item).Name + " SIN ESPACIO PARA PRIORIDAD " + layout.PriorityOf(item).ToLabel();
                case RoomLimit.Capacity:
                    return "CAPACIDAD MÁXIMA ALCANZADA";
                default:
                    return string.Empty;
            }
        }

        private static double WastedMass(Stockpile stock)
        {
            double kg = 0;
            foreach (ItemId item in stock.Catalog.DisplayOrder)
            {
                double wasted = stock.LifetimeWasted(item);
                if (wasted > 0) kg += wasted * stock.Catalog[item].UnitMassKg;
            }

            return kg;
        }

        private static string F0(double v) => v.ToString("0", CultureInfo.InvariantCulture);
    }
}
