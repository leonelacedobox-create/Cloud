using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Fleet;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Logistics.Convoys
{
    /// <summary>Fase de un convoy en marcha.</summary>
    public enum ConvoyPhase
    {
        /// <summary>Formación y carga en el muelle de Base Central.</summary>
        Loading = 0,

        /// <summary>En tránsito hacia el puesto avanzado.</summary>
        Outbound = 1,

        /// <summary>Descarga en el puesto avanzado.</summary>
        Unloading = 2,

        /// <summary>De regreso a Base Central.</summary>
        Return = 3,
    }

    /// <summary>Motivo por el que un convoy está detenido.</summary>
    public enum ConvoyHalt
    {
        None = 0,

        /// <summary>El tramo que recorre quedó cortado: espera al despeje.</summary>
        LegBlocked = 1,

        /// <summary>Sin ruta transitable desde el nodo en que se encuentra.</summary>
        NoRoute = 2,

        /// <summary>Contacto con infectados (0.0.30): se repliega y reagrupa durante <see cref="Convoy.HaltMinutes"/>.</summary>
        Contact = 3,

        /// <summary>Avería mecánica (0.0.30): reparación en ruta durante <see cref="Convoy.HaltMinutes"/>.</summary>
        Repair = 4,
    }

    /// <summary>Unidad que lleva carga bajo custodia (convoy o vuelo, 0.0.89): lo que va a bordo en su fase actual.</summary>
    public interface ICargoCarrier
    {
        List<ConvoyLoad> Aboard { get; }
    }

    /// <summary>Línea de carga de un convoy: artículo y cantidad (palés o litros).</summary>
    public struct ConvoyLoad
    {
        public ConvoyLoad(ItemId item, double amount)
        {
            Item = item;
            Amount = amount;
        }

        public ItemId Item;

        public double Amount;
    }

    /// <summary>
    /// Convoy despachado desde Base Central o un depósito avanzado (0.0.32) a un puesto avanzado,
    /// a un depósito avanzado (tronco de transbordo) o de vuelta a Base Central. Un convoy de
    /// traslado (<see cref="Relocate"/>) destaca o repliega sus unidades y no regresa.
    /// </summary>
    public sealed class Convoy : ICargoCarrier
    {
        internal Convoy(int number, RouteNodeDefinition origin, RouteNodeDefinition target, int[] serials, bool relocate)
        {
            Number = number;
            Origin = origin;
            Target = target;
            Sector = target.Sector;
            Serials = serials;
            Relocate = relocate;
            UnitLoadKg = new double[serials.Length];
        }

        public int Number { get; }

        /// <summary>Nodo de salida y de regreso: Base Central o un depósito avanzado.</summary>
        public RouteNodeDefinition Origin { get; }

        /// <summary>Nodo de destino: un puesto avanzado, un depósito avanzado o Base Central.</summary>
        public RouteNodeDefinition Target { get; }

        /// <summary>Sector servido (null si el destino no es un puesto avanzado).</summary>
        public SectorDefinition Sector { get; }

        /// <summary>Traslado de unidades (0.0.32): quedan en el destino con su nuevo parque y el convoy no regresa.</summary>
        public bool Relocate { get; }

        /// <summary>El destino es un depósito avanzado o Base Central: la carga se almacena sin desembalar.</summary>
        public bool Transfer => Sector == null;

        /// <summary>Registros de las unidades del parque móvil asignadas.</summary>
        public int[] Serials { get; }

        /// <summary>Masa de carga por unidad (mismo orden que <see cref="Serials"/>).</summary>
        public double[] UnitLoadKg { get; }

        /// <summary>Carga de ida (palés cargados y litros de combustible).</summary>
        public List<ConvoyLoad> Cargo { get; } = new List<ConvoyLoad>();

        /// <summary>Carga de vuelta (palés vacíos y lo que no cupo en el puesto).</summary>
        public List<ConvoyLoad> Backload { get; } = new List<ConvoyLoad>();

        public ConvoyPhase Phase { get; internal set; }

        /// <summary>Minutos restantes de carga o descarga.</summary>
        public double PhaseMinutes { get; internal set; }

        /// <summary>Marcha del convoy: la del vehículo más lento (km/h).</summary>
        public double SpeedKmh { get; internal set; }

        /// <summary>Último nodo alcanzado.</summary>
        public RouteNodeDefinition At { get; internal set; }

        /// <summary>Tramo que recorre (null si está en un nodo).</summary>
        public RouteEdgeState Leg { get; internal set; }

        /// <summary>Kilómetros recorridos del tramo en curso.</summary>
        public double LegKm { get; internal set; }

        /// <summary>Tramos previstos desde el nodo o el tramo en curso hasta el destino de la fase.</summary>
        public List<RouteEdgeState> Path { get; } = new List<RouteEdgeState>();

        public ConvoyHalt Halt { get; internal set; }

        /// <summary>Alguna unidad agotó el depósito: marcha a remolque (mitad de velocidad).</summary>
        public bool Towing { get; internal set; }

        /// <summary>Kilómetros recorridos por el convoy.</summary>
        public double Km { get; internal set; }

        /// <summary>Kilómetros de la ida (fijados a la llegada al puesto).</summary>
        public double OutboundKm { get; internal set; }

        /// <summary>Litros quemados por todas sus unidades.</summary>
        public double Fuel { get; internal set; }

        /// <summary>Minuto de convoyes del despacho.</summary>
        public long Dispatched { get; internal set; }

        /// <summary>Minuto de convoyes de la llegada al puesto (−1 si no ha llegado).</summary>
        public long Arrived { get; internal set; } = -1;

        /// <summary>Cajas entregadas en el puesto.</summary>
        public double DeliveredBoxes { get; internal set; }

        /// <summary>Palés cargados almacenados en el destino de un transbordo (0.0.32).</summary>
        public double DeliveredPallets { get; internal set; }

        /// <summary>Litros entregados en el puesto.</summary>
        public double DeliveredFuel { get; internal set; }

        /// <summary>Lotes de repuestos entregados en el puesto avanzado.</summary>
        public double DeliveredParts { get; internal set; }

        /// <summary>Tara de los embalajes (bidones) que viaja con el convoy y vuelve vacía.</summary>
        public double TareKg { get; internal set; }

        /// <summary>Posiciones de carga ocupadas a la salida.</summary>
        public int Positions { get; internal set; }

        /// <summary>Minutos que faltan para reanudar la marcha tras un contacto o una avería (0.0.30).</summary>
        public double HaltMinutes { get; internal set; }

        /// <summary>Minutos totales de la detención en curso por contacto o avería.</summary>
        public double HaltTotal { get; internal set; }

        /// <summary>Emboscadas sufridas por el convoy.</summary>
        public int Ambushes { get; internal set; }

        /// <summary>Averías sufridas por sus unidades.</summary>
        public int Breakdowns { get; internal set; }

        /// <summary>Masa de carga perdida en emboscadas (kg).</summary>
        public double LostKg { get; internal set; }

        /// <summary>Carga perdida en emboscadas, por artículo.</summary>
        public List<ConvoyLoad> Lost { get; } = new List<ConvoyLoad>();

        /// <summary>Lotes de repuestos de la carga consumidos en reparaciones en ruta.</summary>
        public double PartsUsed { get; internal set; }

        /// <summary>Cajas de munición gastadas por sus escoltas en contactos (0.0.31).</summary>
        public double EscortBoxes { get; internal set; }

        /// <summary>Lista de carga que viaja en la fase en curso: la de ida hasta la descarga, la de vuelta después.</summary>
        public List<ConvoyLoad> Aboard => Phase == ConvoyPhase.Return ? Backload : Cargo;

        /// <summary>Detenido por contacto o avería con cuenta atrás.</summary>
        public bool Holding => Halt == ConvoyHalt.Contact || Halt == ConvoyHalt.Repair;

        /// <summary>Destino de la fase en curso: el de la orden a la ida, el nodo de salida a la vuelta.</summary>
        public RouteNodeDefinition Destination => Phase == ConvoyPhase.Return ? Origin : Target;

        public bool Moving => Phase == ConvoyPhase.Outbound || Phase == ConvoyPhase.Return;

        /// <summary>Kilómetros que faltan hasta el destino de la fase por el itinerario previsto.</summary>
        public double RemainingKm
        {
            get
            {
                double km = Leg != null ? Math.Max(0, Leg.Definition.DistanceKm - LegKm) : 0;
                for (int i = 0; i < Path.Count; i++) km += Path[i].Definition.DistanceKm;
                return km;
            }
        }

        /// <summary>Palés de la carga de ida.</summary>
        public double Pallets { get; internal set; }

        /// <summary>Litros de combustible de la carga de ida.</summary>
        public double Liters { get; internal set; }

        /// <summary>Masa de la carga de ida.</summary>
        public double MassKg { get; internal set; }

        /// <summary>Minutos de carga en el muelle y de descarga en el puesto.</summary>
        public double HandlingMinutes { get; internal set; }

        public string Label => ConvoyState.ConvoyPrefix + Number;

        /// <summary>El mismo texto que <see cref="Label"/>, compuesto sin crear cadenas (0.0.96).</summary>
        public Core.Text.TextComposer AddLabel(Core.Text.TextComposer into) => into.Add(ConvoyState.ConvoyPrefix).Add(Number);
    }

    /// <summary>
    /// Convoyes en marcha (0.0.28) y depósitos de los puestos avanzados: una ubicación de
    /// existencias por sector que recibe las entregas (cajas despaletizadas y combustible).
    /// </summary>
    public sealed class ConvoyState : ISaveParticipant, IStateHashContributor, IRestoreFinalizer, IIntegrityParticipant
    {
        public const string Callsign = "CENTRO DE CONVOYES";

        /// <summary>Minutos de formación de un convoy antes de cargar.</summary>
        public const double FormMinutes = 10;

        /// <summary>Minutos de carga o descarga por palé y vehículo (los vehículos cargan en paralelo).</summary>
        public const double PalletMinutes = 2;

        /// <summary>Caudal de trasiego de las cisternas (L/min).</summary>
        public const double PumpLitersPerMinute = 100;

        /// <summary>Mínimo de minutos de carga o descarga de un convoy.</summary>
        public const double MinHandlingMinutes = 5;

        /// <summary>Consumo en vacío respecto al de plena carga.</summary>
        public const double EmptyFuelFactor = 0.7;

        /// <summary>Margen de autonomía exigido para el viaje de ida y vuelta.</summary>
        public const double RangeMargin = 1.2;

        /// <summary>Velocidad relativa de un convoy con unidades a remolque.</summary>
        public const double TowSpeed = 0.5;

        /// <summary>Capacidad de los depósitos de puesto: múltiplo de la de catálogo para suministros.</summary>
        public const double OutpostSupplyFactor = 8;

        /// <summary>Capacidad de los depósitos de puesto: múltiplo de la de catálogo para combustible.</summary>
        public const double OutpostFuelFactor = 10;

        /// <summary>Capacidad de los depósitos de puesto para repuestos (0.0.29): talleres y fortificaciones del frente.</summary>
        public const double OutpostPartsFactor = 4;

        /// <summary>Convoyes simultáneos como máximo.</summary>
        public const int MaxConvoys = 12;

        public const int DefaultPallets = 12;

        public const int MaxPallets = 48;

        public const double DefaultLiters = 2000;

        public const double MaxLiters = 7000;

        public const double LitersStep = 500;

        /// <summary>Líneas máximas del manifiesto de carga.</summary>
        public const int MaxManifestLines = 8;

        /// <summary>Cantidad máxima por línea del manifiesto.</summary>
        public const double MaxManifestAmount = 100000;

        /// <summary>Tope de una detención por contacto o avería (minutos).</summary>
        public const double MaxHaltMinutes = 240;

        /// <summary>Escoltas por convoy de la política automática (0.0.31).</summary>
        public const int DefaultEscorts = 1;

        public const int MaxEscorts = 3;

        /// <summary>Palés vacíos apilados por posición de carga que recoge un tronco en el depósito avanzado (0.0.32).</summary>
        public const double FramesPerPosition = 10;

        private readonly List<Convoy> _convoys = new List<Convoy>();
        private readonly Stockpile[] _depots;

        public ConvoyState(GameCatalog catalog, EconomyState economy)
        {
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            if (economy == null) throw new ArgumentNullException(nameof(economy));
            _depots = new Stockpile[catalog.Sectors.Count];
            for (int s = 0; s < catalog.Sectors.Count; s++)
            {
                SectorDefinition sector = catalog.Sectors[s];
                Stockpile depot;
                if (!economy.TryGetLocation(LocationOf(sector), out depot)) depot = economy.RegisterLocation(LocationOf(sector), "PUESTO AVANZADO " + sector.Name);
                for (int i = 0; i < catalog.Items.Count; i++)
                {
                    ItemDefinition def = catalog.Items[i];
                    double factor = def.Category == ItemCategory.Supply ? OutpostSupplyFactor : def.StorageClass == StorageClass.Fuel ? OutpostFuelFactor
                        : def.Category == ItemCategory.Parts ? OutpostPartsFactor : 1;
                    depot.SetCapacity(new ItemId(i), def.BaseCapacity * factor);
                }

                _depots[s] = depot;
            }
        }

        public GameCatalog Catalog { get; }

        public IReadOnlyList<Convoy> Convoys => _convoys;

        /// <summary>Minutos del centro de convoyes desde que se constituyó.</summary>
        public long Minute { get; internal set; }

        public int NextNumber { get; internal set; } = 1;

        /// <summary>Palés por convoy de la orden rápida de despacho.</summary>
        public int PalletsPerConvoy { get; internal set; } = DefaultPallets;

        /// <summary>Litros por cisterna de la orden rápida de despacho.</summary>
        public double LitersPerTanker { get; internal set; } = DefaultLiters;

        /// <summary>Política de escolta automática de los despachos rápidos y por manifiesto (0.0.31).</summary>
        public EscortPolicy EscortPolicy { get; internal set; } = EscortPolicy.HighRisk;

        /// <summary>Escoltas que la política asigna a cada convoy.</summary>
        public int EscortsPerConvoy { get; internal set; } = DefaultEscorts;

        public int TotalDispatched { get; internal set; }

        public int TotalCompleted { get; internal set; }

        public double TotalKm { get; internal set; }

        public double TotalFuel { get; internal set; }

        public double TotalBoxes { get; internal set; }

        public double TotalLiters { get; internal set; }

        public double TotalPallets { get; internal set; }

        public double TotalParts { get; internal set; }

        /// <summary>Masa entregada en los puestos avanzados (kg).</summary>
        public double TotalKg { get; internal set; }

        /// <summary>Emboscadas sufridas por los convoyes (0.0.30).</summary>
        public int TotalAmbushes { get; internal set; }

        /// <summary>Emboscadas rechazadas por la escolta sin pérdida de carga.</summary>
        public int TotalRepelled { get; internal set; }

        /// <summary>Emboscadas contenidas por la escolta con pérdida reducida (0.0.31).</summary>
        public int TotalContained { get; internal set; }

        /// <summary>Cajas de munición gastadas por las escoltas en contactos.</summary>
        public double TotalEscortBoxes { get; internal set; }

        /// <summary>Munición gastada por las escoltas en toda la campaña, por artículo.</summary>
        public List<ConvoyLoad> Expended { get; } = new List<ConvoyLoad>();

        /// <summary>Cantidad gastada de un artículo por las escoltas en la campaña.</summary>
        public double ExpendedAmount(ItemId item)
        {
            double n = 0;
            for (int i = 0; i < Expended.Count; i++)
            {
                if (Expended[i].Item.Index == item.Index) n += Expended[i].Amount;
            }

            return n;
        }

        /// <summary>Averías mecánicas en ruta.</summary>
        public int TotalBreakdowns { get; internal set; }

        /// <summary>Masa de carga perdida en emboscadas (kg).</summary>
        public double TotalLostKg { get; internal set; }

        /// <summary>Lotes de repuestos de la carga consumidos en reparaciones en ruta.</summary>
        public double TotalPartsUsed { get; internal set; }

        /// <summary>Carga perdida en emboscadas en toda la campaña, por artículo.</summary>
        public List<ConvoyLoad> Lost { get; } = new List<ConvoyLoad>();

        /// <summary>Libro de custodia de la carga de los convoyes (0.0.89).</summary>
        public CargoCustody Custody { get; } = new CargoCustody();

        /// <summary>Cantidad perdida de un artículo en la campaña.</summary>
        public double LostAmount(ItemId item)
        {
            double n = 0;
            for (int i = 0; i < Lost.Count; i++)
            {
                if (Lost[i].Item.Index == item.Index) n += Lost[i].Amount;
            }

            return n;
        }

        /// <summary>Suma una cantidad a una lista de carga agrupada por artículo.</summary>
        internal static void AddTo(List<ConvoyLoad> loads, ItemId item, double amount)
        {
            if (amount <= 1e-9) return;
            for (int i = 0; i < loads.Count; i++)
            {
                if (loads[i].Item.Index != item.Index) continue;
                loads[i] = new ConvoyLoad(item, loads[i].Amount + amount);
                return;
            }

            loads.Add(new ConvoyLoad(item, amount));
        }

        /// <summary>
        /// Manifiesto de carga del mando (0.0.29): plantilla de carga mixta por artículo que despacha
        /// la orden de manifiesto con los vehículos listos que hagan falta.
        /// </summary>
        public List<ConvoyLoad> Manifest { get; } = new List<ConvoyLoad>();

        /// <summary>Cantidad de un artículo en el manifiesto.</summary>
        public double ManifestAmount(ItemId item)
        {
            for (int i = 0; i < Manifest.Count; i++)
            {
                if (Manifest[i].Item.Index == item.Index) return Manifest[i].Amount;
            }

            return 0;
        }

        /// <summary>Fija la cantidad de un artículo (0 retira la línea). Devuelve false si no hay hueco para una línea nueva.</summary>
        internal bool SetManifest(ItemId item, double amount)
        {
            for (int i = 0; i < Manifest.Count; i++)
            {
                if (Manifest[i].Item.Index != item.Index) continue;
                if (amount <= 0) Manifest.RemoveAt(i);
                else Manifest[i] = new ConvoyLoad(item, amount);
                Touch();
                return true;
            }

            if (amount <= 0) return true;
            if (Manifest.Count >= MaxManifestLines) return false;
            Manifest.Add(new ConvoyLoad(item, amount));
            Touch();
            return true;
        }

        /// <summary>Se incrementa con cada despacho, llegada o regreso.</summary>
        public int Revision { get; private set; }

        internal void Touch() => Revision++;

        /// <summary>Identificador de la ubicación del puesto avanzado de un sector.</summary>
        public static string LocationOf(SectorDefinition sector) => "loc." + sector.Id;

        /// <summary>Depósito del puesto avanzado del sector.</summary>
        public Stockpile Depot(SectorDefinition sector)
        {
            int index = Catalog.Sectors.IndexOf(sector.Id);
            return index < 0 ? null : _depots[index];
        }

        public Convoy Find(int number)
        {
            for (int i = 0; i < _convoys.Count; i++)
            {
                if (_convoys[i].Number == number) return _convoys[i];
            }

            return null;
        }

        /// <summary>Convoy al que pertenece la unidad (null si ninguno).</summary>
        public Convoy Of(int serial)
        {
            for (int i = 0; i < _convoys.Count; i++)
            {
                if (Array.IndexOf(_convoys[i].Serials, serial) >= 0) return _convoys[i];
            }

            return null;
        }

        public int Count(ConvoyPhase phase)
        {
            int n = 0;
            for (int i = 0; i < _convoys.Count; i++)
            {
                if (_convoys[i].Phase == phase) n++;
            }

            return n;
        }

        public int HaltedCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _convoys.Count; i++)
                {
                    if (_convoys[i].Halt != ConvoyHalt.None) n++;
                }

                return n;
            }
        }

        internal Convoy Open(RouteNodeDefinition origin, RouteNodeDefinition target, int[] serials, bool relocate)
        {
            var convoy = new Convoy(NextNumber++, origin, target, serials, relocate) { Dispatched = Minute };
            _convoys.Add(convoy);
            TotalDispatched++;
            Touch();
            return convoy;
        }

        internal void Close(Convoy convoy)
        {
            if (_convoys.Remove(convoy))
            {
                TotalCompleted++;
                Touch();
            }
        }

        public string SaveKey => "log.convoys";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            root.Set("minute", Minute);
            root.Set("next", NextNumber);
            root.Set("pallets", PalletsPerConvoy);
            root.Set("liters", LitersPerTanker);
            root.Set("escortPolicy", (int)EscortPolicy);
            root.Set("escorts", EscortsPerConvoy);
            root.Set("dispatched", TotalDispatched);
            root.Set("completed", TotalCompleted);
            root.Set("km", TotalKm);
            root.Set("fuel", TotalFuel);
            root.Set("boxes", TotalBoxes);
            root.Set("litersDelivered", TotalLiters);
            root.Set("palletsDelivered", TotalPallets);
            root.Set("partsDelivered", TotalParts);
            root.Set("kgDelivered", TotalKg);
            root.Set("ambushes", TotalAmbushes);
            root.Set("repelled", TotalRepelled);
            root.Set("breakdowns", TotalBreakdowns);
            root.Set("lostKg", TotalLostKg);
            root.Set("partsUsed", TotalPartsUsed);
            root.Set("contained", TotalContained);
            root.Set("escortBoxes", TotalEscortBoxes);
            ItemCatalog items = Catalog.Items;
            root.Set("lost", Loads(items, Lost));
            root.Set("expended", Loads(items, Expended));
            root.Set("manifest", Loads(items, Manifest));
            root.Set("custody", Custody.Capture(items));
            var list = new JsonArray();
            for (int i = 0; i < _convoys.Count; i++)
            {
                Convoy c = _convoys[i];
                var o = new JsonObject();
                o.Set("number", c.Number);
                o.Set("origin", c.Origin.Id);
                o.Set("target", c.Target.Id);
                if (c.Sector != null) o.Set("sector", c.Sector.Id);
                o.Set("relocate", c.Relocate);
                var serials = new JsonArray();
                for (int k = 0; k < c.Serials.Length; k++)
                {
                    serials.Add(new JsonObject().Set("serial", c.Serials[k]).Set("load", c.UnitLoadKg[k]));
                }

                o.Set("units", serials);
                o.Set("cargo", Loads(items, c.Cargo));
                o.Set("backload", Loads(items, c.Backload));
                o.Set("phase", (int)c.Phase);
                o.Set("phaseMinutes", c.PhaseMinutes);
                o.Set("speed", c.SpeedKmh);
                o.Set("at", c.At != null ? c.At.Id : null);
                o.Set("leg", c.Leg != null ? c.Leg.Definition.Id : null);
                o.Set("legKm", c.LegKm);
                var path = new JsonArray();
                for (int k = 0; k < c.Path.Count; k++) path.Add(new JsonObject().Set("id", c.Path[k].Definition.Id));
                o.Set("path", path);
                o.Set("halt", (int)c.Halt);
                o.Set("towing", c.Towing);
                o.Set("km", c.Km);
                o.Set("outboundKm", c.OutboundKm);
                o.Set("fuel", c.Fuel);
                o.Set("dispatchedAt", c.Dispatched);
                o.Set("arrived", c.Arrived);
                o.Set("deliveredBoxes", c.DeliveredBoxes);
                o.Set("deliveredFuel", c.DeliveredFuel);
                o.Set("deliveredParts", c.DeliveredParts);
                o.Set("deliveredPallets", c.DeliveredPallets);
                o.Set("tare", c.TareKg);
                o.Set("positions", c.Positions);
                o.Set("haltMinutes", c.HaltMinutes);
                o.Set("haltTotal", c.HaltTotal);
                o.Set("ambushes", c.Ambushes);
                o.Set("breakdowns", c.Breakdowns);
                o.Set("lostKg", c.LostKg);
                o.Set("lost", Loads(items, c.Lost));
                o.Set("partsUsed", c.PartsUsed);
                o.Set("escortBoxes", c.EscortBoxes);
                o.Set("palletCount", c.Pallets);
                o.Set("literCount", c.Liters);
                o.Set("mass", c.MassKg);
                o.Set("handling", c.HandlingMinutes);
                list.Add(o);
            }

            root.Set("convoys", list);
            return root;
        }

        private static JsonArray Loads(ItemCatalog items, List<ConvoyLoad> loads)
        {
            var array = new JsonArray();
            for (int i = 0; i < loads.Count; i++) array.Add(new JsonObject().Set("item", items[loads[i].Item].Id).Set("amount", loads[i].Amount));
            return array;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            Minute = Math.Max(0, state.GetLong("minute", 0));
            PalletsPerConvoy = Math.Max(1, Math.Min(MaxPallets, state.GetInt("pallets", DefaultPallets)));
            LitersPerTanker = Math.Max(LitersStep, Math.Min(MaxLiters, Finite(state.GetDouble("liters", DefaultLiters), DefaultLiters)));
            int policy = state.GetInt("escortPolicy", (int)EscortPolicy.HighRisk);
            EscortPolicy = policy >= (int)EscortPolicy.Never && policy <= (int)EscortPolicy.Always ? (EscortPolicy)policy : EscortPolicy.HighRisk;
            EscortsPerConvoy = Math.Max(1, Math.Min(MaxEscorts, state.GetInt("escorts", DefaultEscorts)));
            TotalDispatched = Math.Max(0, state.GetInt("dispatched", 0));
            TotalCompleted = Math.Max(0, state.GetInt("completed", 0));
            TotalKm = Math.Max(0, Finite(state.GetDouble("km", 0), 0));
            TotalFuel = Math.Max(0, Finite(state.GetDouble("fuel", 0), 0));
            TotalBoxes = Math.Max(0, Finite(state.GetDouble("boxes", 0), 0));
            TotalLiters = Math.Max(0, Finite(state.GetDouble("litersDelivered", 0), 0));
            TotalPallets = Math.Max(0, Finite(state.GetDouble("palletsDelivered", 0), 0));
            TotalParts = Math.Max(0, Finite(state.GetDouble("partsDelivered", 0), 0));
            TotalKg = Math.Max(0, Finite(state.GetDouble("kgDelivered", 0), 0));
            TotalAmbushes = Math.Max(0, state.GetInt("ambushes", 0));
            TotalRepelled = Math.Max(0, Math.Min(TotalAmbushes, state.GetInt("repelled", 0)));
            TotalBreakdowns = Math.Max(0, state.GetInt("breakdowns", 0));
            TotalLostKg = Math.Max(0, Finite(state.GetDouble("lostKg", 0), 0));
            TotalPartsUsed = Math.Max(0, Finite(state.GetDouble("partsUsed", 0), 0));
            TotalContained = Math.Max(0, Math.Min(TotalAmbushes - TotalRepelled, state.GetInt("contained", 0)));
            TotalEscortBoxes = Math.Max(0, Finite(state.GetDouble("escortBoxes", 0), 0));
            Lost.Clear();
            ReadLoads(state.GetArray("lost", true), Lost, context);
            Expended.Clear();
            ReadLoads(state.GetArray("expended", true), Expended, context);
            Manifest.Clear();
            var manifest = new List<ConvoyLoad>();
            ReadLoads(state.GetArray("manifest", true), manifest, context);
            for (int i = 0; i < manifest.Count; i++)
            {
                if (Catalog.CargoOf(manifest[i].Item) == null)
                {
                    context.Warn("LÍNEA DE MANIFIESTO SIN EMBALAJE DE CONVOY DESCARTADA: " + Catalog.Items[manifest[i].Item].Name);
                    continue;
                }

                if (Manifest.Count < MaxManifestLines && ManifestAmount(manifest[i].Item) <= 0) Manifest.Add(new ConvoyLoad(manifest[i].Item, Math.Min(MaxManifestAmount, manifest[i].Amount)));
            }
            _convoys.Clear();
            RouteNetworkState network;
            context.Simulation.Services.TryGet(out network);
            int maxNumber = 0;
            JsonArray list = state.GetArray("convoys", true);
            for (int i = 0; i < list.Count; i++)
            {
                JsonObject o = list[i].AsObject();
                RouteNodeDefinition target = null;
                RouteNodeDefinition origin = null;
                SectorDefinition sector;
                if (!Catalog.RouteNodes.TryGet(o.GetString("target", string.Empty), out target) && Catalog.Sectors.TryGet(o.GetString("sector", string.Empty), out sector))
                {
                    target = Catalog.OutpostOf(sector);
                }

                string originId = o.GetString("origin", string.Empty);
                if (originId.Length == 0) origin = Catalog.BaseNode;
                else Catalog.RouteNodes.TryGet(originId, out origin);
                if (network == null || target == null || origin == null || origin == target || origin.Kind == RouteNodeKind.Outpost)
                {
                    context.Warn("CONVOY CON DESTINO RETIRADO DEL MAPA DESCARTADO: " + o.GetString("target", o.GetString("sector", "?")));
                    continue;
                }

                JsonArray units = o.GetArray("units", true);
                var serials = new int[units.Count];
                var loads = new double[units.Count];
                for (int k = 0; k < units.Count; k++)
                {
                    JsonObject u = units[k].AsObject();
                    serials[k] = u.GetInt("serial", 0);
                    loads[k] = Math.Max(0, Finite(u.GetDouble("load", 0), 0));
                }

                var c = new Convoy(Math.Max(1, o.GetInt("number", 1)), origin, target, serials, o.GetBool("relocate", false) && target.Kind != RouteNodeKind.Outpost);
                Array.Copy(loads, c.UnitLoadKg, loads.Length);
                ReadLoads(o.GetArray("cargo", true), c.Cargo, context);
                ReadLoads(o.GetArray("backload", true), c.Backload, context);
                int phase = o.GetInt("phase", 0);
                c.Phase = phase >= 0 && phase <= (int)ConvoyPhase.Return ? (ConvoyPhase)phase : ConvoyPhase.Loading;
                c.PhaseMinutes = Math.Max(0, Finite(o.GetDouble("phaseMinutes", 0), 0));
                c.SpeedKmh = Math.Max(1, Finite(o.GetDouble("speed", 50), 50));
                RouteNodeDefinition at;
                c.At = Catalog.RouteNodes.TryGet(o.GetString("at", string.Empty), out at) ? at : origin;
                RouteEdgeState leg = network.Edge(o.GetString("leg", null));
                if (leg != null && leg.Definition.Touches(c.At))
                {
                    c.Leg = leg;
                    c.LegKm = Math.Max(0, Math.Min(leg.Definition.DistanceKm, Finite(o.GetDouble("legKm", 0), 0)));
                }

                JsonArray path = o.GetArray("path", true);
                for (int k = 0; k < path.Count; k++)
                {
                    RouteEdgeState e = network.Edge(path[k].AsObject().GetString("id", string.Empty));
                    if (e != null) c.Path.Add(e);
                }

                int halt = o.GetInt("halt", 0);
                c.Halt = halt >= 0 && halt <= (int)ConvoyHalt.Repair ? (ConvoyHalt)halt : ConvoyHalt.None;
                c.HaltTotal = Math.Max(0, Math.Min(MaxHaltMinutes, Finite(o.GetDouble("haltTotal", 0), 0)));
                c.HaltMinutes = Math.Max(0, Math.Min(c.HaltTotal, Finite(o.GetDouble("haltMinutes", 0), 0)));
                if (c.Holding && c.HaltMinutes <= 1e-9) c.HaltMinutes = c.HaltTotal = 1;
                if (!c.Holding) c.HaltMinutes = c.HaltTotal = 0;
                c.Ambushes = Math.Max(0, o.GetInt("ambushes", 0));
                c.Breakdowns = Math.Max(0, o.GetInt("breakdowns", 0));
                c.LostKg = Math.Max(0, Finite(o.GetDouble("lostKg", 0), 0));
                ReadLoads(o.GetArray("lost", true), c.Lost, context);
                c.PartsUsed = Math.Max(0, Finite(o.GetDouble("partsUsed", 0), 0));
                c.EscortBoxes = Math.Max(0, Finite(o.GetDouble("escortBoxes", 0), 0));
                c.Towing = o.GetBool("towing", false);
                c.Km = Math.Max(0, Finite(o.GetDouble("km", 0), 0));
                c.OutboundKm = Math.Max(0, Math.Min(c.Km, Finite(o.GetDouble("outboundKm", 0), 0)));
                c.Fuel = Math.Max(0, Finite(o.GetDouble("fuel", 0), 0));
                c.Dispatched = Math.Max(0, Math.Min(Minute, o.GetLong("dispatchedAt", 0)));
                c.Arrived = Math.Max(-1, Math.Min(Minute, o.GetLong("arrived", -1)));
                c.DeliveredBoxes = Math.Max(0, Finite(o.GetDouble("deliveredBoxes", 0), 0));
                c.DeliveredFuel = Math.Max(0, Finite(o.GetDouble("deliveredFuel", 0), 0));
                c.DeliveredParts = Math.Max(0, Finite(o.GetDouble("deliveredParts", 0), 0));
                c.DeliveredPallets = Math.Max(0, Finite(o.GetDouble("deliveredPallets", 0), 0));
                c.TareKg = Math.Max(0, Finite(o.GetDouble("tare", 0), 0));
                c.Positions = Math.Max(0, o.GetInt("positions", 0));
                c.Pallets = Math.Max(0, Finite(o.GetDouble("palletCount", 0), 0));
                c.Liters = Math.Max(0, Finite(o.GetDouble("literCount", 0), 0));
                c.MassKg = Math.Max(0, Finite(o.GetDouble("mass", 0), 0));
                c.HandlingMinutes = Math.Max(MinHandlingMinutes, Finite(o.GetDouble("handling", MinHandlingMinutes), MinHandlingMinutes));
                maxNumber = Math.Max(maxNumber, c.Number);
                _convoys.Add(c);
            }

            NextNumber = Math.Max(maxNumber + 1, Math.Max(1, state.GetInt("next", 1)));
            if (state.Has("custody")) Custody.Restore(state.GetObject("custody"), Catalog.Items);
            else Custody.Seed(_convoys);
            Revision++;
        }

        public string IntegrityKey => "log.convoys";

        private static readonly string Word = ConvoyPrefix.TrimEnd();

        private readonly HashSet<int> _inspected = new HashSet<int>();

        /// <summary>
        /// Inspección (0.0.89): cantidades a bordo y perdidas finitas y no negativas, magnitudes de cada convoy, ninguna unidad en
        /// dos convoyes y el cuadre del libro de custodia por artículo.
        /// </summary>
        public void Inspect(IntegrityInspection inspection)
        {
            _inspected.Clear();
            for (int i = 0; i < _convoys.Count; i++)
            {
                Convoy c = _convoys[i];
                int n = c.Number;
                for (int k = 0; k < c.Cargo.Count; k++) inspection.Positive(new IntegrityLabel(Word, n, "CARGA"), c.Cargo[k].Amount);
                for (int k = 0; k < c.Backload.Count; k++) inspection.Positive(new IntegrityLabel(Word, n, "VUELTA"), c.Backload[k].Amount);
                inspection.NonNegative(new IntegrityLabel(Word, n, "MASA"), c.MassKg);
                inspection.NonNegative(new IntegrityLabel(Word, n, "LITROS"), c.Liters);
                inspection.NonNegative(new IntegrityLabel(Word, n, "PALÉS"), c.Pallets);
                inspection.NonNegative(new IntegrityLabel(Word, n, "TARA"), c.TareKg);
                inspection.NonNegative(new IntegrityLabel(Word, n, "KM"), c.Km);
                inspection.NonNegative(new IntegrityLabel(Word, n, "GASÓLEO"), c.Fuel);
                inspection.NonNegative(new IntegrityLabel(Word, n, "MANIOBRA"), c.PhaseMinutes);
                for (int k = 0; k < c.Serials.Length; k++) inspection.That(new IntegrityLabel("UNIDAD", c.Serials[k], "EN CONVOY"), _inspected.Add(c.Serials[k]), "ASIGNADA A DOS CONVOYES");
            }

            for (int i = 0; i < Lost.Count; i++) inspection.NonNegative(new IntegrityLabel("PERDIDO", Catalog.Items[Lost[i].Item].Id), Lost[i].Amount);
            inspection.NonNegative("KG ENTREGADOS", TotalKg);
            inspection.NonNegative("KG PERDIDOS", TotalLostKg);
            Custody.Inspect(inspection, "CONVOYES", Catalog.Items, _convoys);
        }

        private void ReadLoads(JsonArray array, List<ConvoyLoad> into, RestoreContext context)
        {
            for (int i = 0; i < array.Count; i++)
            {
                JsonObject o = array[i].AsObject();
                ItemId item;
                string key = o.GetString("item", string.Empty);
                if (!Catalog.Items.TryGet(key, out item))
                {
                    context.Warn("CARGA DE ARTÍCULO RETIRADO DEL CATÁLOGO DESCARTADA: " + key);
                    continue;
                }

                double amount = Math.Max(0, Finite(o.GetDouble("amount", 0), 0));
                if (amount > 0) into.Add(new ConvoyLoad(item, amount));
            }
        }

        /// <summary>Devuelve al parque las unidades asignadas a convoyes que no se restauraron.</summary>
        public void OnRestoreCompleted(RestoreContext context)
        {
            FleetState fleet;
            if (!context.Simulation.Services.TryGet(out fleet)) return;
            for (int i = 0; i < fleet.Units.Count; i++)
            {
                FleetUnit unit = fleet.Units[i];
                if (unit.Status != FleetUnitStatus.Assigned || !unit.Assignment.StartsWith(ConvoyPrefix, StringComparison.Ordinal) || Of(unit.Serial) != null) continue;
                context.Warn("UNIDAD " + unit.Callsign + " ASIGNADA A UN CONVOY INEXISTENTE: VUELVE AL PARQUE");
                fleet.Release(unit, false);
            }
        }

        /// <summary>Prefijo de la asignación de las unidades en convoy.</summary>
        public const string ConvoyPrefix = "CONVOY ";

        private Core.Text.TextComposer _drafting;

        /// <summary>
        /// Búfer de los partes de las órdenes de despacho (0.0.96), vacío: cada orden compone en él su parte y lo publica
        /// enseguida. No se guarda ni entra en la huella.
        /// </summary>
        internal Core.Text.TextComposer Drafting => (_drafting ??= new Core.Text.TextComposer(256)).Begin();

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Minute).Add(NextNumber).Add(PalletsPerConvoy).Add(LitersPerTanker).Add(TotalDispatched).Add(TotalCompleted)
                .Add(TotalKm).Add(TotalFuel).Add(TotalBoxes).Add(TotalLiters).Add(TotalPallets).Add(TotalParts).Add(TotalKg).Add(Manifest.Count)
                .Add(TotalAmbushes).Add(TotalRepelled).Add(TotalBreakdowns).Add(TotalLostKg).Add(TotalPartsUsed).Add(Lost.Count);
            for (int i = 0; i < Lost.Count; i++) hasher.Add(Lost[i].Item.Index).Add(Lost[i].Amount);
            Custody.WriteStateHash(hasher);
            hasher.Add((int)EscortPolicy).Add(EscortsPerConvoy).Add(TotalContained).Add(TotalEscortBoxes).Add(Expended.Count);
            for (int i = 0; i < Expended.Count; i++) hasher.Add(Expended[i].Item.Index).Add(Expended[i].Amount);
            for (int i = 0; i < Manifest.Count; i++) hasher.Add(Manifest[i].Item.Index).Add(Manifest[i].Amount);
            hasher.Add(_convoys.Count);
            for (int i = 0; i < _convoys.Count; i++)
            {
                Convoy c = _convoys[i];
                hasher.Add(c.Number).Add(c.Origin.Id).Add(c.Target.Id).Add(c.Relocate).Add(c.DeliveredPallets).Add(c.Serials.Length);
                for (int k = 0; k < c.Serials.Length; k++) hasher.Add(c.Serials[k]).Add(c.UnitLoadKg[k]);
                hasher.Add(c.Cargo.Count);
                for (int k = 0; k < c.Cargo.Count; k++) hasher.Add(c.Cargo[k].Item.Index).Add(c.Cargo[k].Amount);
                hasher.Add(c.Backload.Count);
                for (int k = 0; k < c.Backload.Count; k++) hasher.Add(c.Backload[k].Item.Index).Add(c.Backload[k].Amount);
                hasher.Add((int)c.Phase).Add(c.PhaseMinutes).Add(c.SpeedKmh).Add(c.At != null ? c.At.Id : string.Empty)
                    .Add(c.Leg != null ? c.Leg.Definition.Id : string.Empty).Add(c.LegKm).Add(c.Path.Count);
                for (int k = 0; k < c.Path.Count; k++) hasher.Add(c.Path[k].Definition.Index);
                hasher.Add((int)c.Halt).Add(c.Towing).Add(c.Km).Add(c.OutboundKm).Add(c.Fuel).Add(c.Dispatched).Add(c.Arrived).Add(c.DeliveredBoxes)
                    .Add(c.DeliveredFuel).Add(c.Pallets).Add(c.Liters).Add(c.MassKg).Add(c.HandlingMinutes).Add(c.DeliveredParts).Add(c.TareKg).Add(c.Positions)
                    .Add(c.HaltMinutes).Add(c.HaltTotal).Add(c.Ambushes).Add(c.Breakdowns).Add(c.LostKg).Add(c.PartsUsed).Add(c.EscortBoxes).Add(c.Lost.Count);
                for (int k = 0; k < c.Lost.Count; k++) hasher.Add(c.Lost[k].Item.Index).Add(c.Lost[k].Amount);
            }
        }

        private static double Finite(double value, double fallback) => double.IsNaN(value) || double.IsInfinity(value) ? fallback : value;
    }
}
