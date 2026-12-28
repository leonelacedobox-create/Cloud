using System;
using System.Collections.Generic;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Air;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Logistics.Outposts
{
    /// <summary>
    /// Lo que va en camino a cada puesto avanzado (0.0.48), publicado para el frente por
    /// <see cref="ISectorInbound"/>: la carga de ida de los convoyes en formación, en marcha o en
    /// descarga y la de los vuelos en carga, en vuelo o sobre el puesto, con su llegada estimada. Los
    /// palés cuentan como las cajas que entran en el depósito al desembalarlos. Los convoyes de
    /// traslado y los vuelos abortados no cuentan.
    /// </summary>
    public sealed class OutpostInbound : ISectorInbound
    {
        private readonly ConvoyState _convoys;
        private readonly AirliftState _air;
        private readonly RouteNetworkState _network;
        private readonly DockState _dock;
        private readonly FleetState _fleet;

        public OutpostInbound(ConvoyState convoys, AirliftState air, RouteNetworkState network, DockState dock, FleetState fleet)
        {
            _convoys = convoys;
            _air = air;
            _network = network;
            _dock = dock;
            _fleet = fleet;
        }

        public int InboundTo(SectorDefinition sector, List<InboundLot> into)
        {
            if (sector == null || into == null) return 0;
            int added = 0;
            if (_convoys != null)
            {
                for (int i = 0; i < _convoys.Convoys.Count; i++)
                {
                    Convoy c = _convoys.Convoys[i];
                    if (c.Sector != sector || c.Relocate || c.Phase == ConvoyPhase.Return) continue;
                    double eta = ConvoySystem.EtaMinutes(_network, c);
                    added += Add(c.Cargo, eta, false, c.Number, into);
                }
            }

            if (_air != null)
            {
                for (int i = 0; i < _air.Sorties.Count; i++)
                {
                    AirSortie s = _air.Sorties[i];
                    if (s.Sector != sector || s.Aborted || s.Phase == AirPhase.Return) continue;
                    added += Add(s.Cargo, EtaOf(s), true, s.Number, into);
                }
            }

            return added;
        }

        /// <summary>Minutos hasta la entrega de un vuelo: carga pendiente, vuelo y descarga o pasada.</summary>
        public double EtaOf(AirSortie s)
        {
            FleetUnit unit = _fleet != null ? _fleet.Unit(s.Serial) : null;
            double kmh = unit != null ? unit.Definition.SpeedKmh : 0;
            double fly(double km) => kmh > 1e-9 ? km / kmh * 60 : 0;
            switch (s.Phase)
            {
                case AirPhase.Loading:
                    return s.PhaseMinutes + fly(s.DistanceKm) + s.HandlingMinutes;
                case AirPhase.Outbound:
                    return fly(s.LegKm) + s.HandlingMinutes;
                default:
                    return s.PhaseMinutes;
            }
        }

        private int Add(List<ConvoyLoad> cargo, double eta, bool air, int number, List<InboundLot> into)
        {
            int added = 0;
            for (int k = 0; k < cargo.Count; k++)
            {
                ConvoyLoad line = cargo[k];
                if (line.Amount <= 1e-9) continue;
                PalletRule rule = ConvoyPlanner.RuleOf(_dock, line.Item);
                ItemId item = rule != null && rule.BoxesPerPallet > 0 ? rule.Box : line.Item;
                double units = rule != null && rule.BoxesPerPallet > 0 ? line.Amount * rule.BoxesPerPallet : line.Amount;
                into.Add(new InboundLot(item, units, Math.Max(0, eta), air, number));
                added++;
            }

            return added;
        }
    }
}
