using System;
using System.Collections.Generic;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Convoys;

namespace Retaguardia.Logistics.Outposts
{
    /// <summary>Artículo del sostenimiento diario de un puesto avanzado.</summary>
    public sealed class OutpostUpkeepLine
    {
        private readonly Outpost _owner;

        internal OutpostUpkeepLine(Outpost owner, ItemId item, double perDay, bool discrete)
        {
            _owner = owner;
            Item = item;
            CatalogPerDay = perDay;
            Discrete = discrete;
            Charged = discrete;
        }

        public ItemId Item { get; }

        /// <summary>Consumo de catálogo por día del sector.</summary>
        public double CatalogPerDay { get; }

        /// <summary>
        /// Consumo por día del sector: el de catálogo por la intensidad del sector (postura de la
        /// guarnición, 0.0.41). Sin el factor de consumo general (<c>log.upkeep</c>).
        /// </summary>
        public double PerDay => _owner != null ? CatalogPerDay * _owner.Intensity : CatalogPerDay;

        /// <summary>Se consume por unidades enteras (cajas, lotes); el combustible es continuo.</summary>
        public bool Discrete { get; }

        /// <summary>Demanda acumulada que aún no completa una unidad.</summary>
        public double Pending { get; internal set; }

        /// <summary>Consumido en la campaña.</summary>
        public double Consumed { get; internal set; }

        /// <summary>Demanda desatendida por falta de existencias.</summary>
        public double Unmet { get; internal set; }

        /// <summary>Aviso de existencias para menos de un día emitido.</summary>
        public bool Low { get; internal set; }

        /// <summary>Aviso de existencias agotadas emitido.</summary>
        public bool Dry { get; internal set; }

        /// <summary>Combustible (línea continua): corre a cargo de Base Central solo con gasóleo propio autorizado.</summary>
        public bool Fuel => !Discrete;

        /// <summary>
        /// La línea corre a cargo de Base Central (0.0.40). Las cajas y los repuestos siempre; el
        /// combustible solo con la refinería de gasóleo (y la cisterna) autorizada: hasta entonces lo
        /// repone el Alto Mando con sus propios medios y el puesto no lo consume de su depósito.
        /// </summary>
        public bool Charged { get; internal set; }
    }

    /// <summary>Puesto avanzado con su depósito y su sostenimiento.</summary>
    public sealed class Outpost
    {
        private readonly List<OutpostUpkeepLine> _lines = new List<OutpostUpkeepLine>();
        private readonly ModifierRegistry _modifiers;
        private readonly string _intensityStat;

        internal Outpost(SectorDefinition sector, RouteNodeDefinition node, Stockpile stock, ModifierRegistry modifiers)
        {
            Sector = sector;
            Node = node;
            Stock = stock;
            _modifiers = modifiers;
            _intensityStat = StatKeys.SectorUpkeep(sector.Id);
        }

        /// <summary>
        /// Intensidad de consumo del sector (modificador <c>sector.upkeep.&lt;sector&gt;</c>, 1 por
        /// defecto): la fija la postura de su guarnición (0.0.41).
        /// </summary>
        public double Intensity => _modifiers != null ? Math.Max(0, _modifiers.Factor(_intensityStat)) : 1;

        public SectorDefinition Sector { get; }

        /// <summary>Nodo del mapa del puesto (null si el sector no tiene puesto en la red).</summary>
        public RouteNodeDefinition Node { get; }

        public Stockpile Stock { get; }

        public string Callsign => Sector.Callsign;

        public IReadOnlyList<OutpostUpkeepLine> Lines => _lines;

        internal List<OutpostUpkeepLine> LineList => _lines;

        /// <summary>Días de existencias del artículo al consumo actual (infinito sin consumo).</summary>
        public double DaysOf(OutpostUpkeepLine line, double factor)
        {
            if (!line.Charged) return double.PositiveInfinity;
            double rate = line.PerDay * Math.Max(0, factor);
            return rate > 1e-12 ? Stock.Get(line.Item) / rate : double.PositiveInfinity;
        }

        /// <summary>Autonomía del puesto: los días del artículo que antes se agota.</summary>
        public double Autonomy(double factor)
        {
            double min = double.PositiveInfinity;
            for (int i = 0; i < _lines.Count; i++) min = Math.Min(min, DaysOf(_lines[i], factor));
            return min;
        }

        /// <summary>Artículo que antes se agota (null sin sostenimiento).</summary>
        public OutpostUpkeepLine Critical(double factor)
        {
            OutpostUpkeepLine best = null;
            double min = double.PositiveInfinity;
            for (int i = 0; i < _lines.Count; i++)
            {
                double days = DaysOf(_lines[i], factor);
                if (best != null && days >= min) continue;
                best = _lines[i];
                min = days;
            }

            return best;
        }

        public OutpostUpkeepLine LineOf(ItemId item)
        {
            for (int i = 0; i < _lines.Count; i++)
            {
                if (_lines[i].Item == item) return _lines[i];
            }

            return null;
        }
    }

    /// <summary>
    /// Sostenimiento de los puestos avanzados (0.0.33): consumo diario de catálogo de cada puesto
    /// (cajas de suministro, combustible y repuestos) sobre su depósito, con la demanda desatendida,
    /// los avisos de existencias y la dotación inicial que entrega el Alto Mando.
    /// </summary>
    public sealed class OutpostState : ISaveParticipant, IStateHashContributor, ISectorSupply
    {
        public const string Callsign = "SOSTENIMIENTO";

        /// <summary>Días de sostenimiento de la dotación inicial de los puestos.</summary>
        public const double InitialDays = 3;

        /// <summary>Aviso PRIORITARIO por debajo de este número de días de un artículo.</summary>
        public const double LowDays = 1;

        /// <summary>El aviso de existencias bajas se rearma por encima de este número de días.</summary>
        public const double RecoverDays = 1.5;

        /// <summary>Minutos entre partes de sostenimiento.</summary>
        public const int ReportMinutes = 720;

        private readonly List<Outpost> _outposts = new List<Outpost>();
        private readonly ModifierRegistry _modifiers;

        public OutpostState(GameCatalog catalog, ConvoyState convoys, ModifierRegistry modifiers = null)
        {
            _modifiers = modifiers;
            Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            if (convoys == null) throw new ArgumentNullException(nameof(convoys));
            foreach (SectorDefinition sector in catalog.Sectors)
            {
                Stockpile stock = convoys.Depot(sector);
                if (stock == null) continue;
                var outpost = new Outpost(sector, catalog.OutpostOf(sector), stock, modifiers);
                for (int i = 0; i < sector.Upkeep.Count; i++)
                {
                    ItemAmount line = sector.Upkeep[i];
                    ItemDefinition def = catalog.Items[line.Item];
                    outpost.LineList.Add(new OutpostUpkeepLine(outpost, line.Item, line.Amount, def.StorageClass != StorageClass.Fuel));
                }

                _outposts.Add(outpost);
            }
        }

        public GameCatalog Catalog { get; }

        public IReadOnlyList<Outpost> Outposts => _outposts;

        /// <summary>Contrato del frente: los puestos tienen dotación y sostenimiento.</summary>
        public bool SupplyActive => Initialized && HasUpkeep;

        /// <summary>Factor de consumo general vigente (<c>log.upkeep</c>).</summary>
        private double LiveFactor => _modifiers != null ? Math.Max(0, _modifiers.Factor(StatKeys.OutpostUpkeep)) : 1;

        public Stockpile DepotOf(SectorDefinition sector)
        {
            Outpost o = Of(sector);
            return o != null ? o.Stock : null;
        }

        public double AutonomyOf(SectorDefinition sector)
        {
            Outpost o = Of(sector);
            return o != null ? o.Autonomy(LiveFactor) : double.PositiveInfinity;
        }

        public string CriticalOf(SectorDefinition sector)
        {
            Outpost o = Of(sector);
            OutpostUpkeepLine line = o != null ? o.Critical(LiveFactor) : null;
            return line != null && line.Charged ? Catalog.Items[line.Item].Name : string.Empty;
        }

        public bool HasUpkeep
        {
            get
            {
                for (int i = 0; i < _outposts.Count; i++)
                {
                    if (_outposts[i].Lines.Count > 0) return true;
                }

                return false;
            }
        }

        /// <summary>El Alto Mando ya entregó la dotación inicial.</summary>
        public bool Initialized { get; internal set; }

        /// <summary>El combustible de los puestos corre a cargo de Base Central (gasóleo propio autorizado, 0.0.40).</summary>
        public bool FuelCharged { get; private set; }

        /// <summary>Pasa el combustible de los puestos a cargo de Base Central o lo devuelve al Alto Mando.</summary>
        internal void SetFuelCharged(bool charged)
        {
            FuelCharged = charged;
            for (int i = 0; i < _outposts.Count; i++)
            {
                foreach (OutpostUpkeepLine line in _outposts[i].Lines)
                {
                    if (!line.Fuel) continue;
                    line.Charged = charged;
                    if (charged) continue;
                    line.Low = line.Dry = false;
                }
            }

            Revision++;
        }

        /// <summary>Minutos de sostenimiento corridos.</summary>
        public long Minute { get; internal set; }

        /// <summary>Cajas de suministro consumidas en la campaña.</summary>
        public double TotalBoxes { get; internal set; }

        /// <summary>Litros de combustible consumidos en la campaña.</summary>
        public double TotalLiters { get; internal set; }

        /// <summary>Lotes de repuestos consumidos en la campaña.</summary>
        public double TotalParts { get; internal set; }

        /// <summary>Días-puesto con algún artículo agotado (minutos con demanda desatendida / 1440).</summary>
        public double DryDays { get; internal set; }

        /// <summary>Cambia con cada aviso o dotación (paneles).</summary>
        public int Revision { get; private set; }

        internal void Touch() => Revision++;

        public Outpost Of(SectorDefinition sector)
        {
            for (int i = 0; i < _outposts.Count; i++)
            {
                if (_outposts[i].Sector == sector) return _outposts[i];
            }

            return null;
        }

        public Outpost At(RouteNodeDefinition node)
        {
            if (node == null) return null;
            for (int i = 0; i < _outposts.Count; i++)
            {
                if (_outposts[i].Node == node) return _outposts[i];
            }

            return null;
        }

        /// <summary>Puestos con algún artículo por debajo del umbral de aviso o agotado.</summary>
        public int AtRisk(double factor)
        {
            int n = 0;
            for (int i = 0; i < _outposts.Count; i++)
            {
                if (_outposts[i].Autonomy(factor) < LowDays) n++;
            }

            return n;
        }

        public string SaveKey => "log.outposts";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            root.Set("initialized", Initialized);
            root.Set("fuelCharged", FuelCharged);
            root.Set("minute", Minute);
            root.Set("boxes", TotalBoxes);
            root.Set("liters", TotalLiters);
            root.Set("parts", TotalParts);
            root.Set("dryDays", DryDays);
            var list = new JsonArray();
            for (int i = 0; i < _outposts.Count; i++)
            {
                Outpost o = _outposts[i];
                for (int k = 0; k < o.Lines.Count; k++)
                {
                    OutpostUpkeepLine line = o.Lines[k];
                    var e = new JsonObject();
                    e.Set("sector", o.Sector.Id);
                    e.Set("item", Catalog.Items.KeyOf(line.Item));
                    e.Set("pending", line.Pending);
                    e.Set("consumed", line.Consumed);
                    e.Set("unmet", line.Unmet);
                    e.Set("low", line.Low);
                    e.Set("dry", line.Dry);
                    list.Add(e);
                }
            }

            root.Set("lines", list);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            Initialized = state.GetBool("initialized", false);
            SetFuelCharged(state.GetBool("fuelCharged", false));
            Minute = Math.Max(0, state.GetLong("minute", 0));
            TotalBoxes = Math.Max(0, Finite(state.GetDouble("boxes", 0)));
            TotalLiters = Math.Max(0, Finite(state.GetDouble("liters", 0)));
            TotalParts = Math.Max(0, Finite(state.GetDouble("parts", 0)));
            DryDays = Math.Max(0, Finite(state.GetDouble("dryDays", 0)));
            for (int i = 0; i < _outposts.Count; i++)
            {
                foreach (OutpostUpkeepLine line in _outposts[i].Lines)
                {
                    line.Pending = line.Consumed = line.Unmet = 0;
                    line.Low = line.Dry = false;
                }
            }

            JsonArray list = state.GetArray("lines", true);
            for (int i = 0; i < list.Count; i++)
            {
                JsonObject e = list[i].AsObject();
                SectorDefinition sector;
                ItemId item;
                if (!Catalog.Sectors.TryGet(e.GetString("sector", string.Empty), out sector) || !Catalog.Items.TryGet(e.GetString("item", string.Empty), out item)) continue;
                Outpost outpost = Of(sector);
                OutpostUpkeepLine line = outpost != null ? outpost.LineOf(item) : null;
                if (line == null) continue;
                line.Pending = Math.Max(0, Math.Min(1, Finite(e.GetDouble("pending", 0))));
                line.Consumed = Math.Max(0, Finite(e.GetDouble("consumed", 0)));
                line.Unmet = Math.Max(0, Finite(e.GetDouble("unmet", 0)));
                line.Low = e.GetBool("low", false);
                line.Dry = e.GetBool("dry", false);
            }

            Revision++;
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Initialized).Add(FuelCharged).Add(Minute).Add(TotalBoxes).Add(TotalLiters).Add(TotalParts).Add(DryDays).Add(_outposts.Count);
            for (int i = 0; i < _outposts.Count; i++)
            {
                Outpost o = _outposts[i];
                hasher.Add(o.Sector.Id).Add(o.Lines.Count);
                for (int k = 0; k < o.Lines.Count; k++)
                {
                    OutpostUpkeepLine line = o.Lines[k];
                    hasher.Add(line.Item.Index).Add(line.Pending).Add(line.Consumed).Add(line.Unmet).Add(line.Low).Add(line.Dry);
                }
            }
        }

        private static double Finite(double value) => double.IsNaN(value) || double.IsInfinity(value) ? 0 : value;
    }
}
