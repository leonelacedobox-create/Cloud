using Retaguardia.Data.Catalog;
using Retaguardia.Data.Items;

namespace Retaguardia.Data.Definitions
{
    /// <summary>Clase de emplazamiento de la red de radio de tránsito (0.0.39).</summary>
    public enum RadioSiteKind
    {
        /// <summary>Estación fija de un nodo de la red: en servicio desde el inicio.</summary>
        Station = 0,

        /// <summary>Repetidor de campaña: se instala por orden del mando en un punto del plano.</summary>
        Relay = 1,
    }

    /// <summary>
    /// Emplazamiento de radio (radio.json, 0.0.39): estación fija de un nodo (su situación es la del
    /// nodo) o repetidor de campaña en un punto del plano, con alcance, material, horas de instalación
    /// y de reparación y autorización.
    /// </summary>
    public sealed class RadioSiteDefinition : IDefinition
    {
        public string Id { get; internal set; }

        public string Name { get; internal set; }

        public RadioSiteKind Kind { get; internal set; }

        /// <summary>Nodo de la estación fija (null en un repetidor).</summary>
        public RouteNodeDefinition Node { get; internal set; }

        /// <summary>Situación en el plano (km): la del nodo en una estación.</summary>
        public double X { get; internal set; }

        public double Y { get; internal set; }

        /// <summary>Alcance nominal en km, sin sombra de radio ni mejoras.</summary>
        public double RangeKm { get; internal set; }

        /// <summary>Material de instalación (vacío en una estación fija).</summary>
        public ItemBundle Cost { get; internal set; }

        public double InstallHours { get; internal set; }

        public double RepairHours { get; internal set; }

        /// <summary>Autorización exigida para instalarlo (vacía: la de la red de tránsito).</summary>
        public string Unlock { get; internal set; }

        public int Order { get; internal set; }

        public string Description { get; internal set; }

        public int Index { get; internal set; }

        public bool Relay => Kind == RadioSiteKind.Relay;
    }
}
