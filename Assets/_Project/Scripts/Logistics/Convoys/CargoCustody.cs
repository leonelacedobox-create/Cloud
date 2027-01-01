using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Json;
using Retaguardia.Data.Items;

namespace Retaguardia.Logistics.Convoys
{
    /// <summary>
    /// Libro de custodia de la carga en ruta (0.0.89): lo que sale de unas existencias hacia la ruta y cómo se descarga,
    /// por artículo. Cuadra en todo momento:
    /// apertura + cargado + recogido = entregado + devuelto + desechado + consumido + perdido + a bordo.
    /// Recogido es lo que sube en destino para la vuelta (palés vacíos del despaletizado o del depósito); desechado, lo que
    /// llega de vuelta sin sitio en el origen o se suelta sin sitio en la zona de lanzamiento; consumido, los repuestos
    /// de la carga gastados en reparaciones en ruta; perdido, lo saqueado en emboscadas, lo disperso en un lanzamiento y
    /// lo que cae con un aparato derribado. La apertura recoge lo que ya viajaba al restaurar una partida anterior al libro.
    /// Una carga que no cuadra es carga duplicada o desaparecida en ruta.
    /// </summary>
    public sealed class CargoCustody
    {
        private readonly List<ConvoyLoad> _opening = new List<ConvoyLoad>();
        private readonly List<ConvoyLoad> _loaded = new List<ConvoyLoad>();
        private readonly List<ConvoyLoad> _picked = new List<ConvoyLoad>();
        private readonly List<ConvoyLoad> _delivered = new List<ConvoyLoad>();
        private readonly List<ConvoyLoad> _returned = new List<ConvoyLoad>();
        private readonly List<ConvoyLoad> _discarded = new List<ConvoyLoad>();
        private readonly List<ConvoyLoad> _used = new List<ConvoyLoad>();
        private readonly List<ConvoyLoad> _lost = new List<ConvoyLoad>();

        public IReadOnlyList<ConvoyLoad> Opening => _opening;

        public IReadOnlyList<ConvoyLoad> Loaded => _loaded;

        public IReadOnlyList<ConvoyLoad> Picked => _picked;

        public IReadOnlyList<ConvoyLoad> Delivered => _delivered;

        public IReadOnlyList<ConvoyLoad> Returned => _returned;

        public IReadOnlyList<ConvoyLoad> Discarded => _discarded;

        public IReadOnlyList<ConvoyLoad> Used => _used;

        public IReadOnlyList<ConvoyLoad> Lost => _lost;

        private readonly List<ConvoyLoad> _onBoard = new List<ConvoyLoad>();

        internal void Load(IReadOnlyList<ConvoyLoad> loads)
        {
            for (int i = 0; i < loads.Count; i++) ConvoyState.AddTo(_loaded, loads[i].Item, loads[i].Amount);
        }

        internal void Load(ItemId item, double amount) => ConvoyState.AddTo(_loaded, item, amount);

        internal void Pick(ItemId item, double amount) => ConvoyState.AddTo(_picked, item, amount);

        internal void Deliver(ItemId item, double amount) => ConvoyState.AddTo(_delivered, item, amount);

        internal void Return(ItemId item, double amount) => ConvoyState.AddTo(_returned, item, amount);

        internal void Discard(ItemId item, double amount) => ConvoyState.AddTo(_discarded, item, amount);

        internal void Use(ItemId item, double amount) => ConvoyState.AddTo(_used, item, amount);

        internal void Lose(ItemId item, double amount) => ConvoyState.AddTo(_lost, item, amount);

        public static double Amount(IReadOnlyList<ConvoyLoad> loads, ItemId item)
        {
            double n = 0;
            for (int i = 0; i < loads.Count; i++)
            {
                if (loads[i].Item.Index == item.Index) n += loads[i].Amount;
            }

            return n;
        }

        /// <summary>Asiento de apertura de una partida anterior al libro: lo que ya viaja consta como abierto.</summary>
        internal void Seed<T>(List<T> carriers) where T : class, ICargoCarrier
        {
            Clear();
            for (int c = 0; c < carriers.Count; c++)
            {
                List<ConvoyLoad> loads = carriers[c].Aboard;
                for (int i = 0; i < loads.Count; i++) ConvoyState.AddTo(_opening, loads[i].Item, loads[i].Amount);
            }
        }

        internal void Clear()
        {
            _opening.Clear();
            _loaded.Clear();
            _picked.Clear();
            _delivered.Clear();
            _returned.Clear();
            _discarded.Clear();
            _used.Clear();
            _lost.Clear();
        }

        /// <summary>Cuadre por artículo con lo que va a bordo.</summary>
        public void Inspect<T>(IntegrityInspection inspection, string what, ItemCatalog items, List<T> carriers) where T : class, ICargoCarrier
        {
            List<ConvoyLoad> onBoard = _onBoard;
            onBoard.Clear();
            for (int c = 0; c < carriers.Count; c++)
            {
                List<ConvoyLoad> loads = carriers[c].Aboard;
                for (int i = 0; i < loads.Count; i++)
                {
                    inspection.NonNegative(new IntegrityLabel(what, "A BORDO", items[loads[i].Item].Id), loads[i].Amount);
                    ConvoyState.AddTo(onBoard, loads[i].Item, loads[i].Amount);
                }
            }

            for (int k = 0; k < items.Count; k++)
            {
                var item = new ItemId(k);
                double inflow = Amount(Opening, item) + Amount(Loaded, item) + Amount(Picked, item);
                double outflow = Amount(Delivered, item) + Amount(Returned, item) + Amount(Discarded, item) + Amount(Used, item)
                    + Amount(Lost, item) + Amount(onBoard, item);
                if (inflow <= 0 && outflow <= 0) continue;
                inspection.Balanced(new IntegrityLabel(what, "CUSTODIA", items[item].Id), inflow, outflow);
            }
        }

        public JsonObject Capture(ItemCatalog items)
        {
            return new JsonObject().Set("open", Write(items, Opening)).Set("load", Write(items, Loaded)).Set("pick", Write(items, Picked))
                .Set("dlv", Write(items, Delivered)).Set("ret", Write(items, Returned)).Set("dis", Write(items, Discarded)).Set("use", Write(items, Used)).Set("lost", Write(items, Lost));
        }

        internal void Restore(JsonObject o, ItemCatalog items)
        {
            Clear();
            Read(o.GetArray("open", true), _opening, items);
            Read(o.GetArray("load", true), _loaded, items);
            Read(o.GetArray("pick", true), _picked, items);
            Read(o.GetArray("dlv", true), _delivered, items);
            Read(o.GetArray("ret", true), _returned, items);
            Read(o.GetArray("dis", true), _discarded, items);
            Read(o.GetArray("use", true), _used, items);
            Read(o.GetArray("lost", true), _lost, items);
        }

        public void WriteStateHash(StateHasher hasher)
        {
            Hash(hasher, Opening);
            Hash(hasher, Loaded);
            Hash(hasher, Picked);
            Hash(hasher, Delivered);
            Hash(hasher, Returned);
            Hash(hasher, Discarded);
            Hash(hasher, Used);
            Hash(hasher, Lost);
        }

        private static void Hash(StateHasher hasher, IReadOnlyList<ConvoyLoad> loads)
        {
            hasher.Add(loads.Count);
            for (int i = 0; i < loads.Count; i++) hasher.Add(loads[i].Item.Index).Add(loads[i].Amount);
        }

        private static JsonArray Write(ItemCatalog items, IReadOnlyList<ConvoyLoad> loads)
        {
            var array = new JsonArray();
            for (int i = 0; i < loads.Count; i++) array.Add(new JsonObject().Set("item", items[loads[i].Item].Id).Set("amount", loads[i].Amount));
            return array;
        }

        private static void Read(JsonArray array, List<ConvoyLoad> into, ItemCatalog items)
        {
            for (int i = 0; array != null && i < array.Count; i++)
            {
                JsonObject o = array[i].AsObject();
                double amount = o.GetDouble("amount", 0);
                if (!items.TryGet(o.GetString("item", string.Empty), out ItemId item) || double.IsNaN(amount) || double.IsInfinity(amount) || amount <= 0) continue;
                ConvoyState.AddTo(into, item, amount);
            }
        }
    }
}
