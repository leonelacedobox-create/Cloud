using Retaguardia.Core.Commands;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Events;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Items;

namespace Retaguardia.Economy
{
    /// <summary>
    /// Ingreso directo de material en una ubicación (asignaciones del Alto Mando, hallazgos,
    /// recompensas). Lo que no cabe se pierde y se informa.
    /// </summary>
    public sealed class GrantItemsCommand : ISimCommand
    {
        private readonly string _locationId;
        private readonly ItemBundle _bundle;
        private readonly string _reason;

        public GrantItemsCommand(string locationId, ItemBundle bundle, string reason)
        {
            _locationId = Guard.NotNullOrWhiteSpace(locationId, nameof(locationId));
            _bundle = Guard.NotNull(bundle, nameof(bundle));
            _reason = string.IsNullOrWhiteSpace(reason) ? "ASIGNACIÓN" : reason;
        }

        public string Name => "INGRESO DE MATERIAL";

        public double Wasted { get; private set; }

        public void Execute(SimulationContext context, in TickContext tick)
        {
            EconomyState economy = context.Services.Get<EconomyState>();
            Stockpile target;
            if (!economy.TryGetLocation(_locationId, out target))
            {
                context.Log.Priority(LogChannel.Logistics, EconomySystem.QuartermasterCallsign,
                    _reason + " RECHAZADA: UBICACIÓN DESCONOCIDA " + _locationId);
                return;
            }

            for (int i = 0; i < _bundle.Count; i++)
            {
                if (economy.Catalog.Contains(_bundle[i].Item)) continue;
                context.Log.Priority(LogChannel.Logistics, EconomySystem.QuartermasterCallsign,
                    _reason + " RECHAZADA: ARTÍCULO FUERA DE CATÁLOGO (" + _bundle[i].Item.Index + ")");
                return;
            }

            Wasted = target.AddAll(_bundle);
            string text = _reason + " EN " + target.DisplayName + ": " + _bundle.Describe(economy.Catalog);
            if (Wasted > 0)
            {
                context.Events.Publish(new ResourceWasted(_locationId, _bundle.Count == 1 ? economy.Catalog.KeyOf(_bundle[0].Item) : "*", Wasted, "CAPACIDAD"));
                text += ". EXCEDENTE PERDIDO POR FALTA DE CAPACIDAD";
                context.Log.Priority(LogChannel.Logistics, EconomySystem.QuartermasterCallsign, text);
            }
            else
            {
                context.Log.Routine(LogChannel.Logistics, EconomySystem.QuartermasterCallsign, text);
            }
        }
    }
}
