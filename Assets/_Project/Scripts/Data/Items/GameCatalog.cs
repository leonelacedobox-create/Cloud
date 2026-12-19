using Retaguardia.Core.Diagnostics;

namespace Retaguardia.Data
{
    /// <summary>
    /// Conjunto de catálogos estáticos de una partida. Inmutable; se registra como servicio
    /// en el núcleo para que módulos y presentación resuelvan definiciones por clave.
    /// </summary>
    public sealed class GameCatalog
    {
        public GameCatalog(Items.ItemCatalog items)
        {
            Items = Guard.NotNull(items, nameof(items));
        }

        public Items.ItemCatalog Items { get; }

        /// <summary>Catálogo mínimo en código: solo los recursos estratégicos.</summary>
        public static GameCatalog CreateBuiltIn()
        {
            return new GameCatalog(new Items.ItemCatalog(Retaguardia.Data.Items.BuiltInItems.Resources()));
        }
    }
}
