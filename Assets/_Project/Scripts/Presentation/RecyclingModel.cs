using System;
using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Economy.Storage;
using Retaguardia.Industry;
using Retaguardia.Industry.Recycling;

namespace Retaguardia.Presentation
{
    /// <summary>Existencias de un tipo de vaina servida.</summary>
    public sealed class SpentRow
    {
        public string Name { get; internal set; }

        /// <summary>"4200 / 20000 VSL".</summary>
        public string StockText { get; internal set; }

        /// <summary>"PRÓXIMA REMESA 6150 · ÚLTIMA 6000 (0 PERDIDAS)".</summary>
        public string FlowText { get; internal set; }

        public double Fill { get; internal set; }

        /// <summary>La última remesa perdió vainas de este tipo o el depósito está lleno.</summary>
        public bool Alert { get; internal set; }
    }

    /// <summary>
    /// PROGRAMA DE RECUPERACIÓN DE VAINAS (0.0.18) en la pestaña INDUSTRIA: reloj y contenido de
    /// la siguiente remesa, existencias por tipo, ocupación del patio de acopio, balance de
    /// vainas recalibradas y latón recuperado, y la orden de aceptar o suspender remesas.
    /// </summary>
    public sealed class RecyclingModel
    {
        private readonly List<SpentRow> _rows = new List<SpentRow>();
        private readonly RefreshGate _gate = new RefreshGate();

        public bool Visible { get; private set; }

        /// <summary>Base Central acepta remesas.</summary>
        public bool Accepting { get; private set; }

        /// <summary>"PRÓXIMA REMESA EN 3 H 20 MIN · RECOGIDA ×1.08 · OBRAS +25%".</summary>
        public string NextText { get; private set; } = string.Empty;

        /// <summary>"REMESAS 3 RECIBIDAS · 0 RETENIDAS · VAINAS 32400 RECIBIDAS · 0 PERDIDAS".</summary>
        public string SummaryText { get; private set; } = string.Empty;

        /// <summary>"VAINAS RECALIBRADAS 8400 · LATÓN RECUPERADO 45.2 KG".</summary>
        public string YieldText { get; private set; } = string.Empty;

        /// <summary>"PATIO DE ACOPIO 62% · VAINAS SERVIDAS 30% DE LA CAPACIDAD".</summary>
        public string YardText { get; private set; } = string.Empty;

        /// <summary>Ocupación del patio de acopio (0..1).</summary>
        public double YardFill { get; private set; }

        /// <summary>Parte del patio ocupada por vainas servidas (0..1).</summary>
        public double SpentShare { get; private set; }

        /// <summary>Pérdidas en la última remesa o patio lleno: la vista lo resalta.</summary>
        public bool Alert { get; private set; }

        public IReadOnlyList<SpentRow> Rows => _rows;

        public void Refresh(GameManager game)
        {
            RecyclingState state;
            EconomyState economy;
            IUnlockQuery unlocks;
            if (!game.Context.Services.TryGet(out state) || !game.Context.Services.TryGet(out economy) || state.SpentCount == 0
                || !game.Context.Services.TryGet(out unlocks) || !unlocks.IsUnlocked(RecyclingState.Unlock))
            {
                Visible = false;
                _gate.Reset();
                return;
            }

            Visible = true;
            // Puerta de refresco (0.0.73): la recogida de vainas avanza en cada ciclo.
            _gate.Begin(game);
            _gate.Add(game.CurrentTick);
            _gate.Add(economy.Base.Revision);
            _gate.Add(game.Context.Counters.Revision);
            if (!_gate.End()) return;
            Accepting = state.Accepting;
            Stockpile stock = economy.Base;
            ItemCatalog items = economy.Catalog;
            double factor = game.Context.Modifiers.Factor(StatKeys.RecyclingReturn);
            NextText = (state.Accepting ? "PRÓXIMA REMESA EN " : "RECEPCIÓN SUSPENDIDA · REMESA RETENIDA EN ")
                + SetCasingReturnCommand.Minutes(state.NextRemesaIn)
                + " · RECOGIDA ×" + state.Intensity.ToString("0.00", CultureInfo.InvariantCulture)
                + (factor > 1 + 1e-9 ? " · ENLACE +" + NumberFormatter.FormatPercent(factor - 1) : string.Empty);
            SummaryText = "REMESAS " + state.Remesas + " RECIBIDAS · " + state.Withheld + " RETENIDAS · VAINAS "
                + CasingReturnSystem.Count(state.Received) + " RECIBIDAS · " + CasingReturnSystem.Count(state.Lost) + " PERDIDAS";
            Core.Stats.CampaignCounters counters = game.Context.Counters;
            YieldText = "VAINAS RECALIBRADAS " + CasingReturnSystem.Count(counters.Get(ProductionCounters.Reconditioned))
                + " · LATÓN RECUPERADO " + counters.Get(ProductionCounters.BrassRecovered).ToString("0.0", CultureInfo.InvariantCulture) + " KG";

            Facility yard = stock.Layout != null ? stock.Layout.FacilityOf(state.SpentItem(0)) : null;
            double spentMeasure = 0;
            bool anyLost = false, anyFull = false;
            for (int i = 0; i < state.SpentCount; i++)
            {
                if (i == _rows.Count) _rows.Add(new SpentRow());
                SpentRow row = _rows[i];
                ItemId item = state.SpentItem(i);
                ItemDefinition def = items[item];
                double amount = stock.Get(item), ceiling = stock.Ceiling(item);
                if (yard != null) spentMeasure += amount * yard.MeasureOf(item);
                row.Name = def.Name;
                row.Fill = stock.FillRatio(item);
                row.StockText = CasingReturnSystem.Count(amount) + " / " + CasingReturnSystem.Count(ceiling) + " " + def.Abbreviation;
                row.FlowText = "PRÓXIMA REMESA " + CasingReturnSystem.Count(state.Planned(i, factor))
                    + (state.Remesas > 0 ? " · ÚLTIMA " + CasingReturnSystem.Count(state.LastReceived(i)) + " (" + CasingReturnSystem.Count(state.LastLost(i)) + " PERDIDAS)" : string.Empty);
                row.Alert = state.LastLost(i) > 1e-9 || row.Fill >= 1 - 1e-9;
                anyLost |= state.LastLost(i) > 1e-9;
                anyFull |= row.Fill >= 1 - 1e-9;
            }

            if (_rows.Count > state.SpentCount) _rows.RemoveRange(state.SpentCount, _rows.Count - state.SpentCount);

            if (yard != null && !yard.Unlimited && yard.Capacity > 0)
            {
                YardFill = Math.Min(1, yard.Fill);
                SpentShare = Math.Min(1, spentMeasure / yard.Capacity);
                YardText = yard.Name + " " + NumberFormatter.FormatPercent(YardFill) + " · VAINAS SERVIDAS "
                    + NumberFormatter.FormatPercent(SpentShare) + " DE LA CAPACIDAD";
            }
            else
            {
                YardFill = 0;
                SpentShare = 0;
                YardText = string.Empty;
            }

            Alert = anyLost || anyFull || YardFill >= 1 - 1e-9;
        }

        public static SetCasingReturnCommand SetAccepting(GameManager game, bool accept)
        {
            if (game == null || game.State != GameState.Running) return null;
            var cmd = new SetCasingReturnCommand(accept);
            game.Enqueue(cmd);
            return cmd;
        }

        public static SetCasingReturnCommand ToggleAccepting(GameManager game)
        {
            RecyclingState state;
            if (game == null || !game.Context.Services.TryGet(out state)) return null;
            return SetAccepting(game, !state.Accepting);
        }
    }
}
