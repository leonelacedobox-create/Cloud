using System.Collections.Generic;
using Retaguardia.Core.Numerics;
using Retaguardia.Data.Items;
using Retaguardia.Economy;

namespace Retaguardia.Presentation
{
    public enum FillState
    {
        Normal = 0,
        Warning = 1,
        Full = 2,
        Empty = 3,
    }

    /// <summary>Indicador de recurso de la barra superior.</summary>
    public sealed class ResourceChip
    {
        public string ItemKey { get; internal set; }

        public string Abbreviation { get; internal set; }

        public string Name { get; internal set; }

        public string AmountText { get; internal set; }

        public string CapacityText { get; internal set; }

        public string RateText { get; internal set; }

        public string Tooltip { get; internal set; }

        public double Amount { get; internal set; }

        public double Fill { get; internal set; }

        public bool Unbounded { get; internal set; }

        public FillState State { get; internal set; }

        public int RateSign { get; internal set; }
    }

    /// <summary>Barra superior: existencias de Base Central de los artículos marcados "topBar".</summary>
    public sealed class TopBarModel
    {
        public const double WarningFill = 0.8;
        public const double UnboundedCapacity = 1e100;

        private readonly List<ResourceChip> _chips = new List<ResourceChip>();
        private readonly List<ItemId> _items = new List<ItemId>();

        public IReadOnlyList<ResourceChip> Chips => _chips;

        public NotationStyle Notation { get; set; } = NotationStyle.SiPrefix;

        public void Refresh(EconomyState economy)
        {
            if (_items.Count == 0)
            {
                foreach (ItemId item in economy.Catalog.DisplayOrder)
                {
                    ItemDefinition def = economy.Catalog[item];
                    if (!def.ShowInTopBar) continue;
                    _items.Add(item);
                    _chips.Add(new ResourceChip
                    {
                        ItemKey = def.Id,
                        Abbreviation = def.Abbreviation,
                        Name = def.Name,
                    });
                }
            }

            Stockpile stock = economy.Base;
            for (int i = 0; i < _items.Count; i++)
            {
                ItemId item = _items[i];
                ResourceChip chip = _chips[i];
                ItemDefinition def = economy.Catalog[item];
                double amount = stock.Get(item);
                double capacity = stock.EffectiveCapacity(item);
                double rate = stock.Rate(item).Net;
                chip.Amount = amount;
                chip.Unbounded = stock.Capacity(item) >= UnboundedCapacity;
                chip.Fill = chip.Unbounded || capacity <= 0 ? 0 : SafeNumber.Clamp01(amount / capacity);
                chip.AmountText = NumberFormatter.Format(amount, Notation);
                chip.CapacityText = chip.Unbounded ? "—" : NumberFormatter.Format(capacity, Notation);
                chip.RateText = NumberFormatter.FormatRate(rate).ToUpperInvariant();
                chip.RateSign = rate > 0.005 ? 1 : (rate < -0.005 ? -1 : 0);
                chip.State = chip.Unbounded ? FillState.Normal
                    : chip.Fill >= 1 - 1e-9 ? FillState.Full
                    : chip.Fill >= WarningFill ? FillState.Warning
                    : amount <= 0 ? FillState.Empty
                    : FillState.Normal;
                chip.Tooltip = def.Name + ": " + chip.AmountText + (chip.Unbounded ? string.Empty : " / " + chip.CapacityText)
                    + " " + def.Unit.ToUpperInvariant() + ". " + chip.RateText + ". " + def.Description;
            }
        }
    }
}
