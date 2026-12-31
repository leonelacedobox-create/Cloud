using System;
using System.Collections.Generic;
using Retaguardia.Data.Catalog;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Qué hace una entrada de la paleta de órdenes.</summary>
    public enum PaletteKind
    {
        /// <summary>Orden de consola: la misma que su atajo (pestaña, reloj, paneles, guardado, acuse).</summary>
        Console = 0,

        /// <summary>Familia de órdenes de partida, una fila por asunto disponible (obra, receta, expediente...).</summary>
        Order = 1,
    }

    /// <summary>Órdenes de consola que admite la paleta: los nombres de las acciones de atajo de la consola.</summary>
    public static class PaletteActions
    {
        public const string Tab = "Tab";

        public static readonly string[] All =
        {
            Tab, "Pause", "Speed1", "Speed2", "Speed4", "Factory", "Acknowledge", "Save", "Settings", "Search", "Book", "Help",
            "Instruction", "Notices", "Window", "Inspect",
        };

        public static bool IsKnown(string action) => action != null && Array.IndexOf(All, action) >= 0;
    }

    /// <summary>Familias de órdenes de partida que expande la paleta con el estado de la campaña.</summary>
    public static class PaletteFamilies
    {
        /// <summary>Obra ofrecida por el Alto Mando: compra del nivel siguiente.</summary>
        public const string Upgrade = "upgrade";

        /// <summary>Puesto de producción manual autorizado: ciclos a la cola.</summary>
        public const string Manual = "manual";

        /// <summary>Expediente disponible de la Sección Técnica: abrirlo.</summary>
        public const string Research = "research";

        /// <summary>Contrato del pliego en vigor: aceptarlo.</summary>
        public const string Contract = "contract";

        /// <summary>Orden ejecutiva del gabinete: cursarla.</summary>
        public const string Executive = "executive";

        public static readonly string[] All = { Upgrade, Manual, Research, Contract, Executive };

        public static bool IsKnown(string family) => family != null && Array.IndexOf(All, family) >= 0;
    }

    /// <summary>Una entrada de palette.json (0.0.78).</summary>
    public sealed class PaletteDefinition : IDefinition
    {
        public string Id { get; internal set; }

        /// <summary>Rótulo de la entrada (de consola: el texto que se lista; de partida: la familia).</summary>
        public string Name { get; internal set; }

        /// <summary>Precedencia a igual coincidencia, de menor a mayor.</summary>
        public int Order { get; internal set; }

        public PaletteKind Kind { get; internal set; }

        /// <summary>Sección que se muestra a la izquierda de la fila ("PESTAÑA", "RELOJ", "OBRA"...).</summary>
        public string Section { get; internal set; } = string.Empty;

        /// <summary>Orden de consola (<see cref="PaletteActions"/>); vacío en las de partida.</summary>
        public string Action { get; internal set; } = string.Empty;

        /// <summary>Pestaña de la orden <c>Tab</c> (clave de <c>set.key.tab.*</c>).</summary>
        public string Tab { get; internal set; } = string.Empty;

        /// <summary>Familia de la orden de partida (<see cref="PaletteFamilies"/>); vacía en las de consola.</summary>
        public string Family { get; internal set; } = string.Empty;

        /// <summary>Plantilla del rótulo de cada fila de la familia, con las marcas de su familia.</summary>
        public string Title { get; internal set; } = string.Empty;

        /// <summary>Palabras que también la encuentran ("velocidad", "guardar partida"...).</summary>
        public IReadOnlyList<string> Keywords { get; internal set; } = Array.Empty<string>();

        public string Description { get; internal set; } = string.Empty;

        /// <summary>Cantidad de la orden (ciclos de producción manual); 0 en las demás.</summary>
        public int Amount { get; internal set; }

        /// <summary>Ajuste de la tecla de la orden de consola (<c>set.key.*</c>); vacío en las de partida.</summary>
        public string ShortcutId { get; internal set; } = string.Empty;

        public int Index { get; internal set; }

        /// <summary>Ajuste de tecla que corresponde a una orden de consola: la pestaña por su clave, las demás por su nombre.</summary>
        public static string ShortcutOf(string action, string tab)
        {
            if (string.IsNullOrEmpty(action)) return string.Empty;
            return action == PaletteActions.Tab ? "set.key.tab." + tab : "set.key." + action.ToLowerInvariant();
        }
    }

    /// <summary>Entradas de la paleta en orden de precedencia.</summary>
    public sealed class PaletteCatalog
    {
        public static readonly PaletteCatalog Empty = new PaletteCatalog(Array.Empty<PaletteDefinition>());

        private readonly List<PaletteDefinition> _console = new List<PaletteDefinition>();
        private readonly List<PaletteDefinition> _orders = new List<PaletteDefinition>();
        private readonly Dictionary<string, PaletteDefinition> _byId = new Dictionary<string, PaletteDefinition>(StringComparer.Ordinal);

        public PaletteCatalog(IReadOnlyList<PaletteDefinition> entries)
        {
            Entries = entries ?? Array.Empty<PaletteDefinition>();
            for (int i = 0; i < Entries.Count; i++)
            {
                PaletteDefinition d = Entries[i];
                d.Index = i;
                d.ShortcutId = d.Kind == PaletteKind.Console ? PaletteDefinition.ShortcutOf(d.Action, d.Tab) : string.Empty;
                _byId[d.Id] = d;
                if (d.Kind == PaletteKind.Console) _console.Add(d);
                else _orders.Add(d);
            }
        }

        public IReadOnlyList<PaletteDefinition> Entries { get; }

        public IReadOnlyList<PaletteDefinition> Console => _console;

        public IReadOnlyList<PaletteDefinition> Orders => _orders;

        public int Count => Entries.Count;

        public bool IsEmpty => Entries.Count == 0;

        public bool TryGet(string id, out PaletteDefinition definition) => _byId.TryGetValue(id ?? string.Empty, out definition);
    }
}
