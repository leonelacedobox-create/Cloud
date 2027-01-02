using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;

namespace Retaguardia.Economy.Storage
{
    /// <summary>Nivel de alerta de ocupación (con histéresis).</summary>
    public enum FillAlert
    {
        Clear = 0,

        /// <summary>≥ 80 %.</summary>
        Warning = 1,

        /// <summary>≥ 100 % (completo).</summary>
        Full = 2,
    }

    /// <summary>
    /// Estado del almacenamiento: árboles de depósitos por ubicación, prioridades de llenado y
    /// secciones de depósito (decisiones del mando, persistentes) y niveles de alerta vigentes
    /// por depósito, zona común y artículo.
    /// </summary>
    public sealed class StorageState : ISaveParticipant, IStateHashContributor
    {
        public const double WarningThreshold = 0.80;
        public const double FullThreshold = 0.999;
        public const double WarningClear = 0.75;
        public const double FullClear = 0.97;

        private readonly List<StorageLayout> _layouts = new List<StorageLayout>();
        private readonly SortedDictionary<string, FillAlert> _alerts = new SortedDictionary<string, FillAlert>(StringComparer.Ordinal);

        private readonly ModifierRegistry _modifiers;

        public StorageState(EconomyState economy, IEnumerable<FacilityDefinition> facilities, ModifierRegistry modifiers = null)
        {
            Economy = economy;
            _modifiers = modifiers;
            var defs = new List<FacilityDefinition>(facilities);
            foreach (Stockpile stock in economy.Locations)
            {
                AttachIfDefined(stock, defs);
            }

            Definitions = defs;
        }

        public EconomyState Economy { get; }

        public IReadOnlyList<FacilityDefinition> Definitions { get; }

        public IReadOnlyList<StorageLayout> Layouts => _layouts;

        public IReadOnlyDictionary<string, FillAlert> Alerts => _alerts;

        /// <summary>Árbol de la ubicación (null si no tiene depósitos definidos).</summary>
        public StorageLayout LayoutOf(string locationId)
        {
            for (int i = 0; i < _layouts.Count; i++)
            {
                if (_layouts[i].Stock.LocationId == locationId) return _layouts[i];
            }

            return null;
        }

        /// <summary>Adjunta depósitos a una ubicación registrada después (depósitos avanzados).</summary>
        public StorageLayout AttachIfDefined(Stockpile stock, IEnumerable<FacilityDefinition> facilities)
        {
            foreach (FacilityDefinition def in facilities)
            {
                if (def.LocationId != stock.LocationId) continue;
                var layout = new StorageLayout(stock, facilities, _modifiers);
                stock.AttachLayout(layout);
                _layouts.Add(layout);
                return layout;
            }

            return null;
        }

        public FillAlert AlertOf(string key)
        {
            FillAlert level;
            return _alerts.TryGetValue(key, out level) ? level : FillAlert.Clear;
        }

        internal void SetAlert(string key, FillAlert level)
        {
            if (level == FillAlert.Clear) _alerts.Remove(key);
            else _alerts[key] = level;
        }

        /// <summary>Nivel siguiente con histéresis: sube al 80 %/100 %, baja por debajo del 75 %/97 %.</summary>
        public static FillAlert Next(FillAlert current, double fill)
        {
            if (fill >= FullThreshold) return FillAlert.Full;
            if (current == FillAlert.Full && fill >= FullClear) return FillAlert.Full;
            if (fill >= WarningThreshold) return FillAlert.Warning;
            if (current >= FillAlert.Warning && fill >= WarningClear) return FillAlert.Warning;
            return FillAlert.Clear;
        }

        public static string FacilityKey(Facility f) => f.AlertKey;

        public static string ItemKey(Stockpile stock, ItemId item)
            => stock.Layout != null ? stock.Layout.ItemAlertKey(item) : stock.LocationId + "/" + stock.Catalog.KeyOf(item);

        public string SaveKey => "eco.storage";

        public JsonObject CaptureState()
        {
            var priorities = new JsonObject();
            foreach (StorageLayout layout in _layouts)
            {
                ItemCatalog catalog = layout.Stock.Catalog;
                var custom = new JsonObject();
                for (int i = 0; i < catalog.Count; i++)
                {
                    var item = new ItemId(i);
                    FillPriority p = layout.PriorityOf(item);
                    if (p != StorageLayout.DefaultPriority(catalog[i])) custom.Set(catalog.KeyOf(item), p.ToString());
                }

                priorities.Set(layout.Stock.LocationId, custom);
            }

            var sections = new JsonObject();
            foreach (StorageLayout layout in _layouts)
            {
                var reserved = new JsonObject();
                foreach (Facility f in layout.Facilities)
                {
                    foreach (ItemId item in f.Items)
                    {
                        double fraction = f.SectionOf(item);
                        if (fraction > 0) reserved.Set(layout.Stock.Catalog.KeyOf(item), fraction);
                    }
                }

                if (reserved.Count > 0) sections.Set(layout.Stock.LocationId, reserved);
            }

            var alerts = new JsonObject();
            foreach (KeyValuePair<string, FillAlert> pair in _alerts) alerts.Set(pair.Key, (int)pair.Value);
            return new JsonObject().Set("priorities", priorities).Set("sections", sections).Set("alerts", alerts);
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            foreach (StorageLayout layout in _layouts)
            {
                ItemCatalog catalog = layout.Stock.Catalog;
                for (int i = 0; i < catalog.Count; i++) layout.SetPriority(new ItemId(i), StorageLayout.DefaultPriority(catalog[i]));
            }

            JsonObject priorities = state.GetObject("priorities");
            foreach (string locationId in priorities.Keys)
            {
                StorageLayout layout = LayoutOf(locationId);
                if (layout == null)
                {
                    context.Warn("PRIORIDADES DE UBICACIÓN SIN DEPÓSITOS DESCARTADAS: " + locationId);
                    continue;
                }

                JsonObject custom = priorities.GetObject(locationId);
                foreach (string key in custom.Keys)
                {
                    ItemId item;
                    if (!layout.Stock.Catalog.TryGet(key, out item))
                    {
                        context.Warn("PRIORIDAD DE ARTÍCULO RETIRADO DESCARTADA: " + key);
                        continue;
                    }

                    layout.SetPriority(item, custom.GetEnum(key, FillPriority.Normal));
                }
            }

            foreach (StorageLayout layout in _layouts)
            {
                foreach (Facility f in layout.Facilities)
                {
                    foreach (ItemId item in f.Items) f.SetSection(item, 0);
                }
            }

            // Partidas anteriores a 0.0.19: sin secciones.
            JsonObject sections = state.Has("sections") ? state.GetObject("sections") : new JsonObject();
            foreach (string locationId in sections.Keys)
            {
                StorageLayout layout = LayoutOf(locationId);
                if (layout == null)
                {
                    context.Warn("SECCIONES DE UBICACIÓN SIN DEPÓSITOS DESCARTADAS: " + locationId);
                    continue;
                }

                JsonObject reserved = sections.GetObject(locationId);
                foreach (string key in reserved.Keys)
                {
                    ItemId item;
                    Facility f;
                    if (!layout.Stock.Catalog.TryGet(key, out item) || (f = layout.FacilityOf(item)) == null || f.Unlimited)
                    {
                        context.Warn("SECCIÓN DE ARTÍCULO RETIRADO O SIN DEPÓSITO DESCARTADA: " + key);
                        continue;
                    }

                    double fraction = reserved.GetDouble(key, 0);
                    if (double.IsNaN(fraction) || fraction <= 0) continue;
                    double granted = Math.Min(fraction, f.MaxSectionFor(item));
                    if (granted < fraction - 1e-9) context.Warn("SECCIÓN DE " + key + " RECORTADA AL " + (granted * 100).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " %");
                    f.SetSection(item, granted);
                }
            }

            _alerts.Clear();
            JsonObject alerts = state.GetObject("alerts");
            foreach (string key in alerts.Keys)
            {
                int level = alerts.GetInt(key, 0);
                if (level > 0 && level <= (int)FillAlert.Full) _alerts[key] = (FillAlert)level;
            }
        }

        public void WriteStateHash(StateHasher hasher)
        {
            foreach (StorageLayout layout in _layouts)
            {
                hasher.Add(layout.Stock.LocationId);
                ItemCatalog catalog = layout.Stock.Catalog;
                for (int i = 0; i < catalog.Count; i++) hasher.Add((int)layout.PriorityOf(new ItemId(i)));
                foreach (Facility f in layout.Facilities)
                {
                    if (!f.HasSections) continue;
                    hasher.Add(f.Id);
                    foreach (ItemId item in f.Items) hasher.Add(f.SectionOf(item));
                }
            }

            foreach (KeyValuePair<string, FillAlert> pair in _alerts) hasher.Add(pair.Key).Add((int)pair.Value);
        }
    }
}
