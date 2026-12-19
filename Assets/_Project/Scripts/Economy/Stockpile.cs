using System;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Json;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Persistence;
using Retaguardia.Data.Items;

namespace Retaguardia.Economy
{
    /// <summary>Tasas medias por segundo de un artículo en una ubicación.</summary>
    public readonly struct FlowRate
    {
        public FlowRate(double inflow, double outflow)
        {
            Inflow = inflow;
            Outflow = outflow;
        }

        public double Inflow { get; }

        public double Outflow { get; }

        public double Net => Inflow - Outflow;
    }

    /// <summary>
    /// Existencias de una ubicación (Base Central, depósito, sector): cantidad y capacidad por
    /// artículo, contabilidad de flujos (ventana móvil para tasas por segundo) y totales de
    /// vida (producido, consumido, perdido por desbordamiento). Toda entrada pasa por
    /// <see cref="SafeNumber"/>: no hay negativos, NaN ni infinitos posibles.
    /// </summary>
    public sealed class Stockpile : IStateHashContributor
    {
        public const int RateWindowSeconds = 10;

        private readonly double[] _amount;
        private readonly double[] _capacity;
        private readonly double[] _secondIn;
        private readonly double[] _secondOut;
        private readonly double[] _windowIn;
        private readonly double[] _windowOut;
        private readonly double[] _lifetimeIn;
        private readonly double[] _lifetimeOut;
        private readonly double[] _lifetimeWasted;
        private int _windowCursor;
        private int _windowFilled;

        public Stockpile(string locationId, string displayName, ItemCatalog catalog)
        {
            LocationId = Guard.NotNullOrWhiteSpace(locationId, nameof(locationId));
            DisplayName = Guard.NotNullOrWhiteSpace(displayName, nameof(displayName));
            Catalog = Guard.NotNull(catalog, nameof(catalog));
            int n = catalog.Count;
            _amount = new double[n];
            _capacity = new double[n];
            _secondIn = new double[n];
            _secondOut = new double[n];
            _windowIn = new double[n * RateWindowSeconds];
            _windowOut = new double[n * RateWindowSeconds];
            _lifetimeIn = new double[n];
            _lifetimeOut = new double[n];
            _lifetimeWasted = new double[n];
        }

        public string LocationId { get; }

        public string DisplayName { get; }

        public ItemCatalog Catalog { get; }

        /// <summary>Se incrementa en cada cambio de cantidad o capacidad (refresco de vistas).</summary>
        public long Revision { get; private set; }

        public double Get(ItemId item) => _amount[item.Index];

        public double Capacity(ItemId item) => _capacity[item.Index];

        public double Free(ItemId item) => Math.Max(0, _capacity[item.Index] - _amount[item.Index]);

        /// <summary>Ocupación [0,1] (0 si no hay capacidad).</summary>
        public double FillRatio(ItemId item) => SafeNumber.Clamp01(SafeNumber.SafeDivide(_amount[item.Index], _capacity[item.Index]));

        public bool Has(ItemId item, double amount) => _amount[item.Index] + SafeNumber.Epsilon >= amount;

        public double LifetimeIn(ItemId item) => _lifetimeIn[item.Index];

        public double LifetimeOut(ItemId item) => _lifetimeOut[item.Index];

        public double LifetimeWasted(ItemId item) => _lifetimeWasted[item.Index];

        /// <summary>Ingresa hasta llenar la capacidad. Devuelve lo aceptado; el resto se pierde y se contabiliza.</summary>
        public double Add(ItemId item, double amount)
        {
            amount = SafeNumber.SanitizeNonNegative(amount);
            if (amount <= 0)
            {
                return 0;
            }

            int i = item.Index;
            double accepted = Math.Min(amount, Math.Max(0, _capacity[i] - _amount[i]));
            double wasted = amount - accepted;
            if (accepted > 0)
            {
                _amount[i] = SafeNumber.SanitizeNonNegative(_amount[i] + accepted);
                _secondIn[i] += accepted;
                _lifetimeIn[i] = SafeNumber.SaturatingAdd(_lifetimeIn[i], accepted);
                Revision++;
            }

            if (wasted > 0)
            {
                _lifetimeWasted[i] = SafeNumber.SaturatingAdd(_lifetimeWasted[i], wasted);
            }

            return accepted;
        }

        /// <summary>Retira hasta lo disponible. Devuelve lo retirado.</summary>
        public double Remove(ItemId item, double amount)
        {
            amount = SafeNumber.SanitizeNonNegative(amount);
            int i = item.Index;
            double removed = Math.Min(amount, _amount[i]);
            if (removed <= 0)
            {
                return 0;
            }

            _amount[i] = SafeNumber.SanitizeNonNegative(_amount[i] - removed);
            _secondOut[i] += removed;
            _lifetimeOut[i] = SafeNumber.SaturatingAdd(_lifetimeOut[i], removed);
            Revision++;
            return removed;
        }

        public bool CanAfford(ItemBundle cost)
        {
            Guard.NotNull(cost, nameof(cost));
            for (int i = 0; i < cost.Count; i++)
            {
                if (!Has(cost[i].Item, cost[i].Amount))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Gasto atómico: o se cubre todo el coste o no se retira nada.</summary>
        public bool TrySpend(ItemBundle cost)
        {
            if (!CanAfford(cost))
            {
                return false;
            }

            for (int i = 0; i < cost.Count; i++)
            {
                Remove(cost[i].Item, cost[i].Amount);
            }

            return true;
        }

        /// <summary>Ingreso de un lote completo. Devuelve el total perdido por falta de capacidad.</summary>
        public double AddAll(ItemBundle bundle)
        {
            double wasted = 0;
            for (int i = 0; i < bundle.Count; i++)
            {
                wasted += bundle[i].Amount - Add(bundle[i].Item, bundle[i].Amount);
            }

            return wasted;
        }

        /// <summary>Verdadero si el lote cabe completo.</summary>
        public bool CanStore(ItemBundle bundle)
        {
            for (int i = 0; i < bundle.Count; i++)
            {
                if (Free(bundle[i].Item) + SafeNumber.Epsilon < bundle[i].Amount)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Mueve hasta <paramref name="amount"/> a otra ubicación, limitado por existencias y espacio.</summary>
        public double TransferTo(Stockpile destination, ItemId item, double amount)
        {
            Guard.NotNull(destination, nameof(destination));
            if (ReferenceEquals(destination, this))
            {
                return 0;
            }

            double movable = Math.Min(SafeNumber.SanitizeNonNegative(amount), Math.Min(Get(item), destination.Free(item)));
            if (movable <= 0)
            {
                return 0;
            }

            Remove(item, movable);
            destination.Add(item, movable);
            return movable;
        }

        /// <summary>
        /// Fija la capacidad. Si las existencias la superan, el exceso se pierde (se contabiliza
        /// como desperdicio): un almacén demolido no conserva su contenido.
        /// </summary>
        /// <summary>Fija la capacidad; devuelve la cantidad que ya no cabe y se da por perdida.</summary>
        public double SetCapacity(ItemId item, double capacity)
        {
            int i = item.Index;
            double sanitized = SafeNumber.SanitizeNonNegative(capacity);
            if (sanitized == _capacity[i])
            {
                return 0;
            }

            _capacity[i] = sanitized;
            double lost = 0;
            if (_amount[i] > _capacity[i])
            {
                lost = _amount[i] - _capacity[i];
                _lifetimeWasted[i] = SafeNumber.SaturatingAdd(_lifetimeWasted[i], lost);
                _amount[i] = _capacity[i];
            }

            Revision++;
            return lost;
        }

        /// <summary>Fija la cantidad sin registrar flujo (inicialización y carga de partida).</summary>
        public void SetAmount(ItemId item, double amount)
        {
            _amount[item.Index] = Math.Min(SafeNumber.SanitizeNonNegative(amount), _capacity[item.Index]);
            Revision++;
        }

        /// <summary>
        /// Estado persistente: por artículo con algún valor no nulo, [cantidad, capacidad,
        /// entrada, salida, desperdicio]. Las claves son las del catálogo, no índices.
        /// </summary>
        public JsonObject CaptureState()
        {
            var items = new JsonObject();
            for (int i = 0; i < _amount.Length; i++)
            {
                if (_amount[i] == 0 && _lifetimeIn[i] == 0 && _lifetimeOut[i] == 0 && _lifetimeWasted[i] == 0 && _capacity[i] == 0)
                {
                    continue;
                }

                items.Set(Catalog.KeyOf(new ItemId(i)), new JsonArray()
                    .Add(_amount[i]).Add(_capacity[i]).Add(_lifetimeIn[i]).Add(_lifetimeOut[i]).Add(_lifetimeWasted[i]));
            }

            return new JsonObject().Set("id", LocationId).Set("items", items);
        }

        /// <summary>Restaura desde <see cref="CaptureState"/>. Artículos retirados del catálogo se omiten con aviso.</summary>
        public void RestoreState(JsonObject state, RestoreContext context)
        {
            JsonObject items = state.GetObject("items");
            for (int i = 0; i < _amount.Length; i++)
            {
                _amount[i] = 0;
                _lifetimeIn[i] = 0;
                _lifetimeOut[i] = 0;
                _lifetimeWasted[i] = 0;
            }

            foreach (string key in items.Keys)
            {
                ItemId item;
                if (!Catalog.TryGet(key, out item))
                {
                    context?.Warn("ARTÍCULO RETIRADO DEL CATÁLOGO EN " + DisplayName + ": " + key);
                    continue;
                }

                JsonArray v = items.GetArray(key);
                if (v.Count < 5) throw new JsonException(v.Path + ": se esperaban 5 valores.");
                _capacity[item.Index] = SafeNumber.SanitizeNonNegative(v[1].AsDouble());
                _amount[item.Index] = Math.Min(SafeNumber.SanitizeNonNegative(v[0].AsDouble()), _capacity[item.Index]);
                RestoreLifetime(item, v[2].AsDouble(), v[3].AsDouble(), v[4].AsDouble());
            }

            Revision++;
        }

        /// <summary>Restaura totales de vida (carga de partida).</summary>
        public void RestoreLifetime(ItemId item, double inflow, double outflow, double wasted)
        {
            _lifetimeIn[item.Index] = SafeNumber.SanitizeNonNegative(inflow);
            _lifetimeOut[item.Index] = SafeNumber.SanitizeNonNegative(outflow);
            _lifetimeWasted[item.Index] = SafeNumber.SanitizeNonNegative(wasted);
        }

        /// <summary>Tasa media de entrada/salida en la ventana móvil (por segundo de simulación).</summary>
        public FlowRate Rate(ItemId item)
        {
            if (_windowFilled == 0)
            {
                return new FlowRate(0, 0);
            }

            double totalIn = 0;
            double totalOut = 0;
            int baseIndex = item.Index * RateWindowSeconds;
            for (int s = 0; s < RateWindowSeconds; s++)
            {
                totalIn += _windowIn[baseIndex + s];
                totalOut += _windowOut[baseIndex + s];
            }

            return new FlowRate(totalIn / _windowFilled, totalOut / _windowFilled);
        }

        /// <summary>Cierra el segundo de simulación en curso y lo incorpora a la ventana de tasas.</summary>
        public void CloseFlowSecond()
        {
            for (int i = 0; i < _amount.Length; i++)
            {
                int slot = i * RateWindowSeconds + _windowCursor;
                _windowIn[slot] = _secondIn[i];
                _windowOut[slot] = _secondOut[i];
                _secondIn[i] = 0;
                _secondOut[i] = 0;
            }

            _windowCursor = (_windowCursor + 1) % RateWindowSeconds;
            if (_windowFilled < RateWindowSeconds)
            {
                _windowFilled++;
            }
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(LocationId);
            for (int i = 0; i < _amount.Length; i++)
            {
                hasher.Add(_amount[i]).Add(_capacity[i]).Add(_lifetimeIn[i]).Add(_lifetimeOut[i]).Add(_lifetimeWasted[i]);
            }
        }
    }
}
