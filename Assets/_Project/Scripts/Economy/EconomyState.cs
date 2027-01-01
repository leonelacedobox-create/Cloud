using System;
using System.Collections.Generic;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Modifiers;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Economy
{
    /// <summary>
    /// Estado económico de la partida: existencias por ubicación. La Base Central existe
    /// siempre; depósitos y sectores registran su ubicación al instalarse sus módulos.
    /// </summary>
    public sealed class EconomyState : IStateHashContributor, ISaveParticipant, IIntegrityParticipant
    {
        public const string BaseLocationId = "loc.base";

        private readonly List<Stockpile> _locations = new List<Stockpile>();
        private readonly Dictionary<string, Stockpile> _byId = new Dictionary<string, Stockpile>(StringComparer.Ordinal);

        public EconomyState(ItemCatalog catalog)
        {
            Catalog = Guard.NotNull(catalog, nameof(catalog));
            Base = RegisterLocation(BaseLocationId, "BASE CENTRAL");
            for (int i = 0; i < catalog.Count; i++)
            {
                var item = new ItemId(i);
                Base.SetCapacity(item, catalog[i].BaseCapacity);
                Base.SetAmount(item, catalog[i].InitialAmount);
            }
        }

        public ItemCatalog Catalog { get; }

        /// <summary>Existencias de la Base Central (retaguardia industrial).</summary>
        public Stockpile Base { get; }

        /// <summary>Ubicaciones en orden de registro.</summary>
        public IReadOnlyList<Stockpile> Locations => _locations;

        public string IntegrityKey => "eco.stock";

        /// <summary>
        /// Inspección (0.0.89): en cada ubicación y artículo, existencia finita entre cero y su capacidad, capacidad y techo no
        /// negativos y acumulados de entrada, salida y desperdicio finitos y no negativos.
        /// </summary>
        public void Inspect(IntegrityInspection inspection)
        {
            for (int l = 0; l < _locations.Count; l++)
            {
                Stockpile s = _locations[l];
                for (int i = 0; i < Catalog.Count; i++)
                {
                    var item = new ItemId(i);
                    string loc = s.LocationId, id = Catalog[i].Id;
                    double capacity = s.Capacity(item);
                    inspection.NonNegative(new IntegrityLabel(loc, id, "CAPACIDAD"), capacity);
                    inspection.Within(new IntegrityLabel(loc, id, "EXISTENCIA"), s.Get(item), 0, capacity);
                    double limit = s.Limit(item);
                    inspection.That(new IntegrityLabel(loc, id, "TOPE"), !double.IsNaN(limit) && limit >= 0, "TOPE NO VÁLIDO");
                    inspection.NonNegative(new IntegrityLabel(loc, id, "ENTRADAS"), s.LifetimeIn(item));
                    inspection.NonNegative(new IntegrityLabel(loc, id, "SALIDAS"), s.LifetimeOut(item));
                    inspection.NonNegative(new IntegrityLabel(loc, id, "DESPERDICIO"), s.LifetimeWasted(item));
                }
            }
        }

        public Stockpile RegisterLocation(string locationId, string displayName)
        {
            if (_byId.ContainsKey(locationId))
            {
                throw new InvalidOperationException("Ubicación ya registrada: '" + locationId + "'.");
            }

            var stockpile = new Stockpile(locationId, displayName, Catalog);
            _byId.Add(locationId, stockpile);
            _locations.Add(stockpile);
            return stockpile;
        }

        public Stockpile GetLocation(string locationId)
        {
            Stockpile stockpile;
            if (locationId == null || !_byId.TryGetValue(locationId, out stockpile))
            {
                throw new KeyNotFoundException("Ubicación no registrada: '" + locationId + "'.");
            }

            return stockpile;
        }

        public bool TryGetLocation(string locationId, out Stockpile stockpile)
        {
            if (locationId == null)
            {
                stockpile = null;
                return false;
            }

            return _byId.TryGetValue(locationId, out stockpile);
        }

        /// <summary>Cantidad total de un artículo en todas las ubicaciones.</summary>
        /// <summary>
        /// Recalcula la capacidad de Base Central: capacidad de catálogo modificada por la familia
        /// "storage.cap.&lt;clase&gt;". El excedente que ya no cabe se registra como perdido.
        /// </summary>
        public double ApplyBaseCapacities(ModifierRegistry modifiers)
        {
            if (_appliedCapacity == null || _appliedCapacity.Length != Catalog.Count)
            {
                _appliedCapacity = new double[Catalog.Count];
                for (int i = 0; i < _appliedCapacity.Length; i++) _appliedCapacity[i] = double.NaN;
            }

            double wasted = 0;
            for (int i = 0; i < Catalog.Count; i++)
            {
                ItemDefinition def = Catalog[i];
                double capacity = System.Math.Max(modifiers.Apply(StatKeys.StorageCapacity(def.StorageClass), def.BaseCapacity), def.BaseCapacity * 0.1);
                // Solo cambia la capacidad de los artículos cuya familia de almacenamiento ha cambiado (0.0.51): otros
                // modificadores (posturas, sectores sostenidos) no la tocan.
                if (System.Math.Abs(capacity - _appliedCapacity[i]) < 1e-9) continue;
                _appliedCapacity[i] = capacity;
                wasted += Base.SetCapacity(new ItemId(i), capacity);
            }

            return wasted;
        }

        private double[] _appliedCapacity;

        public double TotalOf(ItemId item)
        {
            double total = 0;
            for (int i = 0; i < _locations.Count; i++)
            {
                total += _locations[i].Get(item);
            }

            return total;
        }

        public string SaveKey => "eco.state";

        public JsonObject CaptureState()
        {
            var locations = new JsonArray();
            for (int i = 0; i < _locations.Count; i++)
            {
                locations.Add(_locations[i].CaptureState());
            }

            return new JsonObject().Set("locations", locations);
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            foreach (JsonValue value in state.GetArray("locations").Items)
            {
                JsonObject location = value.AsObject();
                string id = location.GetString("id");
                Stockpile stockpile;
                if (!TryGetLocation(id, out stockpile))
                {
                    context.Warn("UBICACIÓN NO OPERATIVA, EXISTENCIAS DESCARTADAS: " + id);
                    continue;
                }

                stockpile.RestoreState(location, context);
            }
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(_locations.Count);
            for (int i = 0; i < _locations.Count; i++)
            {
                _locations[i].WriteStateHash(hasher);
            }
        }
    }
}
