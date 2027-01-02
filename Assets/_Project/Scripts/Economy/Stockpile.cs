using System;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Json;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Persistence;
using Retaguardia.Data.Items;
using Retaguardia.Economy.Storage;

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

    /// <summary>Qué impide que entre más de un artículo.</summary>
    public enum RoomLimit
    {
        None = 0,

        /// <summary>Capacidad propia del artículo (estanterías, tanques asignados).</summary>
        Capacity = 1,

        /// <summary>Límite de stock fijado por el mando.</summary>
        StockLimit = 2,

        /// <summary>Depósito compartido lleno para la prioridad del artículo.</summary>
        Facility = 3,
    }

    /// <summary>
    /// Existencias de una ubicación (Base Central, depósito, sector): cantidad, capacidad y
    /// límite de stock por artículo, contabilidad de flujos (ventana móvil para tasas por
    /// segundo) y totales de vida (producido, consumido, perdido por desbordamiento). Con un
    /// <see cref="StorageLayout"/> adjunto, el espacio libre respeta además el depósito
    /// compartido y la prioridad de llenado. Toda entrada pasa por <see cref="SafeNumber"/>.
    /// </summary>
    public sealed class Stockpile : IStateHashContributor
    {
        public const int RateWindowSeconds = 10;

        private readonly double[] _amount;
        private readonly double[] _capacity;
        private readonly double[] _limit;
        private readonly double[] _secondIn;
        private readonly double[] _secondOut;
        private readonly double[] _windowIn;
        private readonly double[] _windowOut;
        private readonly double[] _lifetimeIn;
        private readonly double[] _lifetimeOut;
        private readonly double[] _lifetimeWasted;
        private readonly long[] _itemRevision;
        private int _windowCursor;
        private int _windowFilled;
        private StockReads _reads;

        public Stockpile(string locationId, string displayName, ItemCatalog catalog)
        {
            LocationId = Guard.NotNullOrWhiteSpace(locationId, nameof(locationId));
            DisplayName = Guard.NotNullOrWhiteSpace(displayName, nameof(displayName));
            Catalog = Guard.NotNull(catalog, nameof(catalog));
            int n = catalog.Count;
            _amount = new double[n];
            _capacity = new double[n];
            _limit = new double[n];
            for (int i = 0; i < n; i++) _limit[i] = double.PositiveInfinity;
            _secondIn = new double[n];
            _secondOut = new double[n];
            _windowIn = new double[n * RateWindowSeconds];
            _windowOut = new double[n * RateWindowSeconds];
            _lifetimeIn = new double[n];
            _lifetimeOut = new double[n];
            _lifetimeWasted = new double[n];
            _itemRevision = new long[n];
        }

        public string LocationId { get; }

        public string DisplayName { get; }

        public ItemCatalog Catalog { get; }

        /// <summary>Se incrementa en cada cambio de cantidad o capacidad (refresco de vistas).</summary>
        public long Revision { get; private set; }

        /// <summary>
        /// Revisión del artículo (0.0.92): el valor de <see cref="Revision"/> la última vez que cambió su cantidad,
        /// capacidad, límite o desperdicio. Las tasas cambian además al cerrar cada segundo de simulación. No entra
        /// en la huella ni en el guardado.
        /// </summary>
        public long RevisionOf(ItemId item) => _itemRevision[item.Index];

        /// <summary>Verdadero mientras hay una lectura abierta (<see cref="BeginReads"/>).</summary>
        public bool Reading => _reads != null;

        public double Get(ItemId item) => Read(item.Index, _amount[item.Index]);

        /// <summary>Árbol de depósitos de la ubicación (null = solo capacidad por artículo).</summary>
        public StorageLayout Layout { get; private set; }

        /// <summary>Capacidad propia del artículo (catálogo × obras), sin límite de stock ni depósito.</summary>
        public double Capacity(ItemId item) => Read(item.Index, _capacity[item.Index]);

        /// <summary>Límite de stock fijado por el mando (+∞ si no hay).</summary>
        public double Limit(ItemId item) => Read(item.Index, _limit[item.Index]);

        public bool HasLimit(ItemId item) => Read(item.Index, !double.IsPositiveInfinity(_limit[item.Index]));

        /// <summary>Tope del artículo: mínimo entre su capacidad y su límite de stock.</summary>
        public double Ceiling(ItemId item) => Read(item.Index, Math.Min(_capacity[item.Index], _limit[item.Index]));

        /// <summary>Hueco propio del artículo (capacidad y límite), sin contar el depósito compartido.</summary>
        public double BinFree(ItemId item) => Read(item.Index, Math.Max(0, Ceiling(item) - _amount[item.Index]));

        /// <summary>Lo que aún puede entrar: hueco propio y, si hay depósitos, hueco que la prioridad deja en el suyo.</summary>
        public double Free(ItemId item)
        {
            double free = BinFree(item);
            if (Layout != null && free > 0)
            {
                free = Math.Min(free, Layout.Room(item));
            }

            return free;
        }

        /// <summary>Existencias más lo que aún cabe: el tope real en este momento.</summary>
        public double EffectiveCapacity(ItemId item) => Read(item.Index, _amount[item.Index] + Free(item));

        /// <summary>Ocupación [0,1] respecto del tope propio (0 si no hay capacidad).</summary>
        public double FillRatio(ItemId item) => Read(item.Index, SafeNumber.Clamp01(SafeNumber.SafeDivide(_amount[item.Index], Ceiling(item))));

        /// <summary>Motivo por el que no cabe más (None si hay hueco).</summary>
        public RoomLimit NoRoomReason(ItemId item)
        {
            if (Free(item) > SafeNumber.Epsilon) return RoomLimit.None;
            if (_amount[item.Index] + SafeNumber.Epsilon >= _limit[item.Index] && _limit[item.Index] < _capacity[item.Index]) return RoomLimit.StockLimit;
            if (BinFree(item) <= SafeNumber.Epsilon) return RoomLimit.Capacity;
            return RoomLimit.Facility;
        }

        /// <summary>Fija el límite de stock (no destruye existencias: solo frena entradas). +∞ o negativo lo retira.</summary>
        public void SetLimit(ItemId item, double limit)
        {
            double value = double.IsNaN(limit) || limit < 0 || double.IsPositiveInfinity(limit)
                ? double.PositiveInfinity
                : SafeNumber.SanitizeNonNegative(limit);
            if (value == _limit[item.Index]) return;
            _limit[item.Index] = value;
            Changed(item.Index);
        }

        public void AttachLayout(StorageLayout layout)
        {
            if (layout != null && !ReferenceEquals(layout.Stock, this))
            {
                throw new ArgumentException("El árbol de depósitos pertenece a otra ubicación.", nameof(layout));
            }

            Layout = layout;
            ChangedAll();
        }

        /// <summary>
        /// Verdadero si hay al menos <paramref name="amount"/> del artículo. Una lectura abierta anota la comprobación,
        /// no el artículo (0.0.92): solo cuenta como cambio que la respuesta sea otra.
        /// </summary>
        public bool Has(ItemId item, double amount)
        {
            int i = item.Index;
            bool has = _amount[i] + SafeNumber.Epsilon >= amount;
            if (_reads != null) Check(i, amount, has);
            return has;
        }

        /// <summary>Unidades enteras que hay del artículo, con el margen de <see cref="Has"/>: <c>⌊cantidad + ε⌋</c>.</summary>
        public static readonly StockView Whole = (amount, unusedA, unusedB) => Math.Floor(amount + SafeNumber.Epsilon);

        /// <summary>
        /// Lo que <paramref name="view"/> muestra del artículo, con sus parámetros <paramref name="a"/> y
        /// <paramref name="b"/>. Una lectura abierta anota la vista y su resultado, no el artículo (0.0.92): solo cuenta
        /// como cambio que la vista dé otro resultado. La vista ha de ser una función pura de lo que hay y de sus
        /// parámetros.
        /// </summary>
        public double View(ItemId item, StockView view, double a = 0, double b = 0)
        {
            Guard.NotNull(view, nameof(view));
            int i = item.Index;
            double result = view(_amount[i], a, b);
            if (_reads != null) View(i, view, a, b, result);
            return result;
        }

        public double LifetimeIn(ItemId item) => Read(item.Index, _lifetimeIn[item.Index]);

        public double LifetimeOut(ItemId item) => Read(item.Index, _lifetimeOut[item.Index]);

        public double LifetimeWasted(ItemId item) => Read(item.Index, _lifetimeWasted[item.Index]);

        /// <summary>Ingresa hasta llenar la capacidad. Devuelve lo aceptado; el resto se pierde y se contabiliza.</summary>
        public double Add(ItemId item, double amount)
        {
            amount = SafeNumber.SanitizeNonNegative(amount);
            if (amount <= 0)
            {
                return 0;
            }

            int i = item.Index;
            double accepted = Math.Min(amount, Free(item));
            double wasted = amount - accepted;
            if (accepted > 0)
            {
                _amount[i] = SafeNumber.SanitizeNonNegative(_amount[i] + accepted);
                _secondIn[i] += accepted;
                _lifetimeIn[i] = SafeNumber.SaturatingAdd(_lifetimeIn[i], accepted);
            }

            if (wasted > 0)
            {
                _lifetimeWasted[i] = SafeNumber.SaturatingAdd(_lifetimeWasted[i], wasted);
            }

            // El desperdicio también cambia lo que se muestra (0.0.92): antes no subía la revisión.
            Changed(i);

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
            Changed(i);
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
        /// como desperdicio): un almacén demolido no conserva su contenido. Devuelve lo perdido.
        /// </summary>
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

            Changed(i);
            return lost;
        }

        /// <summary>Fija la cantidad sin registrar flujo (inicialización y carga de partida).</summary>
        public void SetAmount(ItemId item, double amount)
        {
            _amount[item.Index] = Math.Min(SafeNumber.SanitizeNonNegative(amount), _capacity[item.Index]);
            Changed(item.Index);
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
                bool limited = !double.IsPositiveInfinity(_limit[i]);
                if (_amount[i] == 0 && _lifetimeIn[i] == 0 && _lifetimeOut[i] == 0 && _lifetimeWasted[i] == 0 && _capacity[i] == 0 && !limited)
                {
                    continue;
                }

                // [cantidad, capacidad, entrada, salida, desperdicio, límite (-1 = sin límite)]
                items.Set(Catalog.KeyOf(new ItemId(i)), new JsonArray()
                    .Add(_amount[i]).Add(_capacity[i]).Add(_lifetimeIn[i]).Add(_lifetimeOut[i]).Add(_lifetimeWasted[i])
                    .Add(limited ? _limit[i] : -1));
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
                _limit[i] = double.PositiveInfinity;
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
                if (v.Count >= 6 && v[5].AsDouble() >= 0) _limit[item.Index] = SafeNumber.SanitizeNonNegative(v[5].AsDouble());
            }

            ChangedAll();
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
            Read(item.Index, 0.0);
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

        /// <summary>
        /// Abre una lectura (0.0.92): hasta <see cref="EndReads"/>, cada consulta de un artículo queda anotada en
        /// <paramref name="reads"/> y en las lecturas abiertas antes. Se cierran en orden inverso.
        /// </summary>
        public void BeginReads(StockReads reads)
        {
            Guard.NotNull(reads, nameof(reads));
            if (reads.Open != null) throw new InvalidOperationException("La lectura ya está abierta.");
            reads.Clear(_amount.Length);
            reads.Open = this;
            reads.Outer = _reads;
            _reads = reads;
        }

        /// <summary>Cierra la última lectura abierta y guarda la revisión con la que se leyó.</summary>
        public void EndReads(StockReads reads)
        {
            Guard.NotNull(reads, nameof(reads));
            if (!ReferenceEquals(_reads, reads)) throw new InvalidOperationException("Las lecturas se cierran en orden inverso.");
            _reads = reads.Outer;
            reads.Outer = null;
            reads.Open = null;
            reads.Source = this;
            reads.Revision = Revision;
        }

        /// <summary>
        /// Verdadero si alguno de los artículos leídos ha cambiado desde que se cerró la lectura, alguna comprobación
        /// daría ahora otro resultado, o la lectura no se hizo en estas existencias. No anota nada.
        /// </summary>
        public bool ChangedSince(StockReads reads)
        {
            Guard.NotNull(reads, nameof(reads));
            if (!ReferenceEquals(reads.Source, this)) return true;
            for (int i = 0; i < reads.Count; i++)
            {
                if (_itemRevision[reads[i]] > reads.Revision) return true;
            }

            for (int k = 0; k < reads.CheckCount; k++)
            {
                int i = reads.CheckAt(k);
                if (reads.IsMarked(i)) continue;

                // La misma cuenta que Has: lo que había sigue habiendo y lo que faltaba sigue faltando.
                double have = _amount[i] + SafeNumber.Epsilon;
                if (!(have >= reads.AtLeast(i)) || !(have < reads.Below(i))) return true;
            }

            for (int k = 0; k < reads.ViewCount; k++)
            {
                int i = reads.ViewItem(k);
                if (reads.IsMarked(i)) continue;
                double now = reads.ViewOf(k)(_amount[i], reads.ViewA(k), reads.ViewB(k));
                if (BitConverter.DoubleToInt64Bits(now) != BitConverter.DoubleToInt64Bits(reads.ViewResult(k))) return true;
            }

            return false;
        }

        /// <summary>
        /// Anota en las lecturas abiertas los artículos de una lectura anterior: un panel que no recompone dentro de
        /// otro sigue mostrando lo que leyó, y el de fuera depende de ello.
        /// </summary>
        public void Replay(StockReads reads)
        {
            Guard.NotNull(reads, nameof(reads));
            if (_reads == null || !ReferenceEquals(reads.Source, this)) return;
            for (int i = 0; i < reads.Count; i++) Mark(reads[i]);
            for (int k = 0; k < reads.CheckCount; k++)
            {
                int i = reads.CheckAt(k);
                for (StockReads r = _reads; r != null; r = r.Outer) r.Merge(i, reads.AtLeast(i), reads.Below(i));
            }

            for (int k = 0; k < reads.ViewCount; k++)
            {
                View(reads.ViewItem(k), reads.ViewOf(k), reads.ViewA(k), reads.ViewB(k), reads.ViewResult(k));
            }
        }

        private double Read(int index, double value)
        {
            if (_reads != null) Mark(index);
            return value;
        }

        private bool Read(int index, bool value)
        {
            if (_reads != null) Mark(index);
            return value;
        }

        private void Mark(int index)
        {
            for (StockReads r = _reads; r != null; r = r.Outer) r.Mark(index);
        }

        private void Check(int index, double amount, bool reached)
        {
            for (StockReads r = _reads; r != null; r = r.Outer) r.Check(index, amount, reached);
        }

        private void View(int index, StockView view, double a, double b, double result)
        {
            for (StockReads r = _reads; r != null; r = r.Outer) r.View(index, view, a, b, result);
        }

        private void Changed(int index)
        {
            Revision++;
            _itemRevision[index] = Revision;
        }

        private void ChangedAll()
        {
            Revision++;
            for (int i = 0; i < _itemRevision.Length; i++) _itemRevision[i] = Revision;
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(LocationId);
            for (int i = 0; i < _amount.Length; i++)
            {
                hasher.Add(_amount[i]).Add(_capacity[i]).Add(_lifetimeIn[i]).Add(_lifetimeOut[i]).Add(_lifetimeWasted[i])
                    .Add(double.IsPositiveInfinity(_limit[i]) ? -1.0 : _limit[i]);
            }
        }
    }
}
