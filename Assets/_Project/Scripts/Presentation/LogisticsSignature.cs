using Retaguardia.Core;
using Retaguardia.Core.Systems;
using Retaguardia.Economy;
using Retaguardia.Industry.Fuel;
using Retaguardia.Logistics.Air;
using Retaguardia.Logistics.Chain;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Depots;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Orders;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Radio;
using Retaguardia.Logistics.Repair;
using Retaguardia.Logistics.Routes;
using Retaguardia.Logistics.Salvage;
using Retaguardia.Logistics.Works;
using Retaguardia.Progression.Unlocks;

namespace Retaguardia.Presentation
{
    /// <summary>
    /// Firma común de los paneles de logística (0.0.92): las revisiones de todos los estados de la pestaña.
    /// </summary>
    /// <remarks>
    /// Los sistemas de logística corren en el minuto, salvo el muelle, que avanza en cada ciclo y no entra aquí:
    /// el panel que lo lea firma el ciclo. Entre minutos cambian además las existencias de Base Central. Las
    /// revisiones cubren lo que cambie fuera de un ciclo (las pruebas y los escenarios lo hacen), con las
    /// existencias de cada depósito de sector, puesto y depósito avanzado, las autorizaciones y los contadores. Lo
    /// que cambia sin revisión por un método público (el combustible, el chasis y los kilómetros de cada vehículo, la
    /// actividad enemiga de cada tramo) entra con su valor. Base Central y los contadores se declaran con <c>Watch</c>: cuentan
    /// los artículos y las claves que cada panel lee, y el panel compone dentro de <see cref="RefreshGate.Record"/>.
    /// Firmar de más solo hace recomponer antes; por eso todos los paneles de la pestaña comparten la misma.
    /// </remarks>
    internal static class LogisticsSignature
    {
        public static void Add(RefreshGate gate, SimulationContext context)
        {
            EconomyState economy;
            UnlockState unlocks;
            RouteNetworkState network;
            ConvoyState convoys;
            AirliftState air;
            OutpostState outposts;
            DepotState depots;
            RoadWorksState works;
            SalvageState salvage;
            TransitRadioState radio;
            FleetState fleet;
            FuelState fuel;
            RouteOrderState orders;
            RepairState repair;
            SupplyChainState chain;
            LogisticsStaffState staff;
            ServiceRegistry services = context.Services;
            gate.Watch(services.TryGet(out economy) ? economy.Base : null);
            gate.Add(services.TryGet(out unlocks) ? unlocks.GrantedCount : -1);
            gate.Watch(context.Counters);
            if (services.TryGet(out network))
            {
                // La actividad enemiga de un tramo sube sin revisión (la de la red rehace los planes de la simulación).
                gate.Add(network.Revision);
                for (int i = 0; i < network.Edges.Count; i++) gate.Add(network.Edges[i].Activity);
            }
            else
            {
                gate.Add(-1);
            }

            gate.Add(services.TryGet(out air) ? air.Revision : -1);
            gate.Add(services.TryGet(out works) ? works.Revision : -1);
            gate.Add(services.TryGet(out salvage) ? salvage.Revision : -1);
            gate.Add(services.TryGet(out radio) ? radio.Revision : -1);
            if (services.TryGet(out fleet))
            {
                // La revisión del parque es estructural: el combustible, el chasis y los kilómetros de cada vehículo entran
                // aparte (los kilómetros deciden la revisión vencida, y FleetState.Drive los suma sin revisión, también sin
                // desgaste).
                gate.Add(fleet.Revision);
                for (int i = 0; i < fleet.Units.Count; i++)
                {
                    gate.Add(fleet.Units[i].Fuel);
                    gate.Add(fleet.Units[i].Condition);
                    gate.Add(fleet.Units[i].Odometer);
                }
            }
            else
            {
                gate.Add(-1);
            }

            gate.Add(services.TryGet(out orders) ? orders.Revision : -1);
            gate.Add(services.TryGet(out repair) ? repair.Revision : -1);
            gate.Add(services.TryGet(out chain) ? chain.Revision : -1);
            gate.Add(services.TryGet(out staff) ? staff.Revision : -1);
            if (services.TryGet(out fuel))
            {
                gate.Add(fuel.Revision);
                gate.Add(fuel.FleetReserve);
            }
            else
            {
                gate.Add(-1);
            }

            if (services.TryGet(out convoys))
            {
                gate.Add(convoys.Revision);
                var sectors = convoys.Catalog.Sectors;
                for (int i = 0; i < sectors.Count; i++)
                {
                    Stockpile depot = convoys.Depot(sectors[i]);
                    gate.Add(depot != null ? depot.Revision : -1);
                }
            }

            if (services.TryGet(out outposts))
            {
                gate.Add(outposts.Revision);
                for (int i = 0; i < outposts.Outposts.Count; i++) gate.Add(outposts.Outposts[i].Stock.Revision);
            }

            if (services.TryGet(out depots))
            {
                gate.Add(depots.Revision);
                for (int i = 0; i < depots.Depots.Count; i++) gate.Add(depots.Depots[i].Stock.Revision);
            }
        }
    }
}
