using System;
using System.Collections.Generic;
using Retaguardia.Core;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Text;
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

        /// <summary>El depósito admite secciones (tiene capacidad compartida).</summary>
        public bool CanSection { get; internal set; }

        /// <summary>Fracción del depósito reservada al artículo (0.0.19).</summary>
        public double Section { get; internal set; }

        /// <summary>Máxima sección que admitiría con las demás secciones del depósito.</summary>
        public double MaxSection { get; internal set; }

        /// <summary>Ocupación de su sección [0, 1].</summary>
        public double SectionFill { get; internal set; }

        /// <summary>"SECCIÓN 30% · 360 KG" o "SIN SECCIÓN".</summary>
        public string SectionText { get; internal set; }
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

        /// <summary>Fracción reservada en secciones (0 sin secciones, 0.0.19).</summary>
        public double Reserved { get; internal set; }

        /// <summary>"SECCIONES 40% · ZONA COMÚN 720 KG, 82% OCUPADA" (vacío sin secciones).</summary>
        public string SectionsText { get; internal set; } = string.Empty;

        /// <summary>Alerta de la zona común (con secciones).</summary>
        public FillState CommonState { get; internal set; }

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
        private readonly RefreshGate _gate = new RefreshGate();

        // 0.0.95: los textos se componen aquí y solo se crea la cadena cuando dice otra cosa.
        private readonly TextComposer _text = new TextComposer();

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

                _gate.Reset();
                return;
            }

            StorageLayout layout = storage.LayoutOf(BaseLocation);
            if (layout == null)
            {
                _gate.Reset();
                return;
            }

            Stockpile stock = layout.Stock;
            // Puerta de refresco (0.0.95): las existencias y los flujos cambian en cada ciclo; los avisos, en el minuto.
            _gate.Begin(game);
            _gate.Add(game.CurrentTick);
            _gate.Add(stock.Revision);
            _gate.Add((int)Notation);
            if (!_gate.End()) return;
            LocationName = stock.DisplayName;
            bool structural = _facilities.Count != layout.Facilities.Count;
            while (_facilities.Count < layout.Facilities.Count) _facilities.Add(new FacilityPanel());
            if (_facilities.Count > layout.Facilities.Count) _facilities.RemoveRange(layout.Facilities.Count, _facilities.Count - layout.Facilities.Count);

            int warning = 0, full = 0, limits = 0, sections = 0;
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

                BindFacility(panel, facility, storage.AlertOf(StorageState.FacilityKey(facility)), storage.AlertOf(facility.CommonAlertKey), _text);
                if (panel.State == FillState.Full) full++;
                else if (panel.State == FillState.Warning) warning++;

                _scratch.Clear();
                IReadOnlyList<ItemId> items = facility.Items;
                for (int k = 0; k < items.Count; k++)
                {
                    ItemId item = items[k];
                    if (Visible(stock, item)) _scratch.Add(item);
                    if (stock.HasLimit(item)) limits++;
                    if (facility.SectionOf(item) > 0) sections++;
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
            _text.Begin().Add(LocationName).Add(" · DEPÓSITOS ").Add(layout.Facilities.Count)
                .Add(" · EN ALERTA ").Add(warning)
                .Add(" · COMPLETOS ").Add(full)
                .Add(" · LÍMITES DE EXISTENCIAS ").Add(limits)
                .Add(" · SECCIONES ").Add(sections)
                .Add(" · MERMA POR FALTA DE ESPACIO ");
            SummaryText = NumberFormatter.AddFormat(_text, WastedMass(stock), Notation).Add(" KG").Text(SummaryText);
        }

        /// <summary>Se muestran los artículos que existen o existieron en la ubicación, o que tienen órdenes de almacén.</summary>
        public static bool Visible(Stockpile stock, ItemId item)
        {
            ItemDefinition def = stock.Catalog[item];
            return def.ShowInTopBar
                || stock.Get(item) > 0
                || stock.LifetimeIn(item) > 0
                || stock.HasLimit(item)
                || (stock.Layout != null && (stock.Layout.PriorityOf(item) != StorageLayout.DefaultPriority(def) || stock.Layout.SectionOf(item) > 0));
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

        /// <summary>Sección resultante de un paso (+1/−1) del 5 %, entre 0 y la máxima admitida.</summary>
        public static double SteppedSection(StoredItemRow row, int direction)
        {
            double step = Facility.SectionStep;
            double next = Math.Round(row.Section / step + direction) * step;
            return Math.Max(0, Math.Min(row.MaxSection, next));
        }

        public static SetStorageSectionCommand SetSection(GameManager game, string itemKey, double fraction)
        {
            if (game == null || game.State != GameState.Running) return null;
            var cmd = new SetStorageSectionCommand(BaseLocation, itemKey, fraction);
            game.Enqueue(cmd);
            return cmd;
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

        private static void BindFacility(FacilityPanel panel, Facility facility, FillAlert alert, FillAlert commonAlert, TextComposer text)
        {
            string unit = facility.Definition.MeasureUnit;
            panel.Reserved = facility.TotalReserved;
            panel.CommonState = FillState.Normal;
            if (facility.Unlimited)
            {
                panel.SectionsText = string.Empty;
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
            panel.FillText = text.Begin().Add(used, "0").Add(" / ").Add(capacity, "0").Add(' ').AddUpperInvariant(unit)
                .Add(" (").Add(panel.Fill * 100, "0").Add(" %)").Text(panel.FillText);
            switch (alert)
            {
                case FillAlert.Full:
                    panel.StatusText = "COMPLETO · SOLO ADMITE SALIDAS";
                    break;
                case FillAlert.Warning:
                    panel.StatusText = "SOBRE EL 80 % · PRIORIDAD BAJA EN ESPERA";
                    break;
                default:
                    panel.StatusText = "OPERATIVO";
                    break;
            }

            if (!facility.HasSections)
            {
                panel.SectionsText = string.Empty;
                return;
            }

            double commonFill = facility.CommonFill;
            panel.CommonState = commonAlert == FillAlert.Full ? FillState.Full : commonAlert == FillAlert.Warning ? FillState.Warning : FillState.Normal;
            panel.SectionsText = text.Begin().Add("SECCIONES ").Add(facility.TotalReserved * 100, "0").Add(" % · ZONA COMÚN ")
                .Add(facility.CommonCapacity, "0").Add(' ').AddUpperInvariant(unit)
                .Add(", ").Add(Math.Min(999, commonFill * 100), "0").Add(" % OCUPADA").Text(panel.SectionsText);
            if (alert == FillAlert.Clear && commonAlert == FillAlert.Full) panel.StatusText = "ZONA COMÚN COMPLETA · SOLO ENTRAN ARTÍCULOS CON SECCIÓN";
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
            row.AmountText = NumberFormatter.AddFormat(_text.Begin(), amount, Notation).Text(row.AmountText);
            row.CeilingText = NumberFormatter.AddFormat(_text.Begin(), ceiling, Notation).Text(row.CeilingText);
            row.Fill = ceiling <= 0 ? 1 : SafeNumber.Clamp01(amount / ceiling);
            row.RateText = NumberFormatter.AddRate(_text.Begin(), rate).UpperInvariant(0).Text(row.RateText);
            row.RateSign = rate > 0.005 ? 1 : (rate < -0.005 ? -1 : 0);
            row.State = row.Fill >= 1 - 1e-9 ? FillState.Full
                : row.Fill >= TopBarModel.WarningFill ? FillState.Warning
                : amount <= 0 ? FillState.Empty
                : FillState.Normal;
            row.Priority = layout.PriorityOf(item);
            row.PriorityText = _text.Begin().Add("PRIORIDAD ").Add(row.Priority.ToLabel()).Text(row.PriorityText);
            row.BinCapacity = stock.Capacity(item);
            row.LimitStep = Math.Max(1, Math.Round(row.BinCapacity * 0.1));
            row.HasLimit = stock.HasLimit(item);
            row.Limit = row.HasLimit ? stock.Limit(item) : double.PositiveInfinity;
            row.LimitText = row.HasLimit
                ? NumberFormatter.AddFormat(_text.Begin().Add("LÍMITE "), row.Limit, Notation).Add(' ').Add(row.Unit).Text(row.LimitText)
                : "SIN LÍMITE";
            row.BlockText = stock.Free(item) > 1e-9 ? string.Empty : BlockText(stock, layout, item, row.BlockText);
            Facility facility = layout.FacilityOf(item);
            row.CanSection = facility != null && !facility.Unlimited;
            row.Section = facility != null ? facility.SectionOf(item) : 0;
            row.MaxSection = facility != null ? facility.MaxSectionFor(item) : 0;
            row.SectionFill = facility != null ? facility.SectionFill(item) : 0;
            row.SectionText = !row.CanSection ? string.Empty
                : row.Section <= 0 ? "SIN SECCIÓN"
                : _text.Begin().Add("SECCIÓN ").Add(row.Section * 100, "0").Add(" % · ").Add(row.Section * facility.Capacity, "0").Add(' ')
                    .AddUpperInvariant(facility.Definition.MeasureUnit).Text(row.SectionText);
        }

        private string BlockText(Stockpile stock, StorageLayout layout, ItemId item, string current)
        {
            switch (stock.NoRoomReason(item))
            {
                case RoomLimit.StockLimit:
                    return "LÍMITE DE EXISTENCIAS ALCANZADO";
                case RoomLimit.Facility:
                    return layout.AddFacilityBlockText(_text.Begin(), item).Text(current);
                case RoomLimit.Capacity:
                    return "CAPACIDAD MÁXIMA ALCANZADA";
                default:
                    return string.Empty;
            }
        }

        private static double WastedMass(Stockpile stock)
        {
            double kg = 0;
            IReadOnlyList<ItemId> order = stock.Catalog.DisplayOrder;
            for (int i = 0; i < order.Count; i++)
            {
                ItemId item = order[i];
                double wasted = stock.LifetimeWasted(item);
                if (wasted > 0) kg += wasted * stock.Catalog[item].UnitMassKg;
            }

            return kg;
        }
    }
}
