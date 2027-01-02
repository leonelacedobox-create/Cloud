using System;
using System.Collections.Generic;
using System.Text;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Modifiers;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Stats;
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

        /// <summary>
        /// Gasto medido de las guarniciones del sector, en unidades por día (0.0.45; 0 sin enlace con el
        /// frente). Las escuadras retiran del depósito las cajas que disparan.
        /// </summary>
        public double CombatPerDay => _owner != null && _owner.Expenditure != null && _owner.Expenditure.ExpenditureActive ? Math.Max(0, _owner.Expenditure.PerDayOf(_owner.Sector, Item)) : 0;

        /// <summary>
        /// Cajas retiradas por las escuadras a cuenta de la asignación diaria (0.0.45): el sostenimiento
        /// fijo las descuenta, de modo que el puesto gasta lo mayor entre la asignación y el fuego real.
        /// </summary>
        public double Credit { get; internal set; }

        /// <summary>Unidades que pidieron las escuadras y no encontraron en el depósito, pendientes de aviso (0.0.45).</summary>
        public double ShortDraw { get; internal set; }

        /// <summary>Línea solo de combate: munición de las armas de dotación sin sostenimiento de catálogo (0.0.45).</summary>
        public bool CombatOnly { get; internal set; }

        /// <summary>Se consume por unidades enteras (cajas, lotes); el combustible es continuo.</summary>
        public bool Discrete { get; }

        /// <summary>Demanda acumulada que aún no completa una unidad.</summary>
        public double Pending { get; internal set; }

        /// <summary>Consumido en la campaña.</summary>
        public double Consumed { get; internal set; }

        /// <summary>Demanda desatendida por falta de existencias.</summary>
        public double Unmet { get; internal set; }

        /// <summary>
        /// Existencias del artículo perdidas con el depósito del puesto al caer el sector (0.0.95: balance de la cadena por
        /// artículo; lo entregado es lo consumido, lo perdido, lo evacuado y lo que queda).
        /// </summary>
        public double Lost { get; internal set; }

        /// <summary>Existencias del artículo sacadas del depósito del puesto por las evacuaciones (0.0.95).</summary>
        public double Evacuated { get; internal set; }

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

        /// <summary>Gasto de munición del frente (0.0.45; null sin módulo de combate).</summary>
        public ISectorExpenditure Expenditure { get; internal set; }

        /// <summary>
        /// Consumo por día de la línea: la asignación con el factor general <c>log.upkeep</c> o, si es
        /// mayor, el gasto medido de las guarniciones del sector (0.0.45).
        /// </summary>
        public double RateOf(OutpostUpkeepLine line, double factor) => factor > 0 && !Fallen ? Math.Max(line.PerDay * factor, line.CombatPerDay) : 0;

        /// <summary>
        /// El puesto se perdió con la caída de su sector (0.0.46): sin consumo, sin depósito y sin
        /// recepción de convoyes ni vuelos.
        /// </summary>
        public bool Fallen { get; internal set; }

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
            double rate = RateOf(line, factor);
            return rate > 1e-12 ? Stock.Get(line.Item) / rate : double.PositiveInfinity;
        }

        /// <summary>Autonomía del puesto: los días del artículo que antes se agota.</summary>
        public double Autonomy(double factor)
        {
            if (Fallen) return 0;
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

                // 0.0.45: munición de las armas de dotación de las guarniciones que no figura en el sostenimiento de catálogo.
                if (catalog.PerimeterOf(sector) != null)
                {
                    for (int i = 0; i < catalog.Squads.Count * 2; i++)
                    {
                        SquadDefinition squad = catalog.Squads[i / 2];
                        CaliberDefinition caliber = i % 2 == 0 ? squad.Caliber : squad.Sidearm;
                        if (caliber == null || outpost.LineOf(caliber.BoxItem) != null) continue;
                        outpost.LineList.Add(new OutpostUpkeepLine(outpost, caliber.BoxItem, 0, true) { CombatOnly = true });
                    }
                }

                _outposts.Add(outpost);
            }
        }

        public GameCatalog Catalog { get; }

        public IReadOnlyList<Outpost> Outposts => _outposts;

        /// <summary>Gasto de munición del frente (0.0.45): lo enlaza el sistema de sostenimiento al iniciarse.</summary>
        public ISectorExpenditure Expenditure
        {
            get => _outposts.Count > 0 ? _outposts[0].Expenditure : null;
            internal set
            {
                for (int i = 0; i < _outposts.Count; i++) _outposts[i].Expenditure = value;
            }
        }

        /// <summary>
        /// Contrato del frente: los puestos tienen dotación y sostenimiento. Con el consumo general anulado
        /// (<c>log.upkeep</c> a cero) los puestos no sostienen a nadie y las escuadras las abastece el Alto Mando.
        /// </summary>
        public bool SupplyActive => Initialized && HasUpkeep && LiveFactor > 0;

        /// <summary>Factor de consumo general vigente (<c>log.upkeep</c>).</summary>
        private double LiveFactor => _modifiers != null ? Math.Max(0, _modifiers.Factor(StatKeys.OutpostUpkeep)) : 1;

        public Stockpile DepotOf(SectorDefinition sector)
        {
            Outpost o = Of(sector);
            return o != null ? o.Stock : null;
        }

        /// <summary>
        /// Consumo diario vigente de una línea del puesto con el factor general <c>log.upkeep</c>: la asignación o,
        /// si es mayor, el gasto medido de las guarniciones (0.0.87, base de la cuota por días de las órdenes).
        /// </summary>
        public double DailyRate(Outpost outpost, OutpostUpkeepLine line) => outpost != null && line != null ? outpost.RateOf(line, LiveFactor) : 0;

        public double AutonomyOf(SectorDefinition sector)
        {
            Outpost o = Of(sector);
            return o != null ? o.Autonomy(LiveFactor) : double.PositiveInfinity;
        }

        /// <summary>Asignación diaria que el gasto de las escuadras puede descontar por adelantado (0.0.45).</summary>
        public const double CreditDays = 0.5;

        public int Draw(SectorDefinition sector, ItemId item, int units, int counted = 0)
        {
            Outpost o = Of(sector);
            OutpostUpkeepLine line = o != null && units > 0 && !o.Fallen ? o.LineOf(item) : null;
            if (line == null || !line.Charged) return 0;
            int take = Math.Min(units, (int)Math.Floor(o.Stock.Get(item) + 1e-9));
            if (take < units)
            {
                // Lo que las escuadras no encuentran en el depósito queda como consumo desatendido del puesto,
                // una sola vez: la falta ya anotada en una petición anterior no se vuelve a contar.
                int fresh = Math.Max(0, units - take - Math.Max(0, counted));
                line.Unmet += fresh;
                line.ShortDraw += units - take;
                if (fresh > 0) Counters?.Add(LogisticsCounters.OutpostUnmet, fresh);
                Revision++;
            }

            if (take <= 0) return 0;
            o.Stock.Remove(item, take);
            line.Consumed += take;
            line.Credit = Math.Min(line.PerDay * LiveFactor * CreditDays, line.Credit + take);
            TotalBoxes += take;
            CombatBoxes += take;
            Counters?.Add(LogisticsCounters.OutpostBoxes, take);
            Revision++;
            return take;
        }

        /// <summary>Cajas retiradas por las escuadras del frente (0.0.45).</summary>
        public double CombatBoxes { get; internal set; }

        /// <summary>Unidades perdidas con los depósitos de los puestos caídos (0.0.46).</summary>
        public double LostUnits { get; internal set; }

        /// <summary>Unidades sacadas de los depósitos de los puestos por las evacuaciones (0.0.54).</summary>
        public double EvacuatedUnits { get; internal set; }

        /// <summary>
        /// Evacuación del sector (0.0.54): retira del depósito del puesto hasta <paramref name="amount"/>
        /// del artículo (nada si el puesto ya se perdió). Devuelve lo retirado.
        /// </summary>
        public double Evacuate(SectorDefinition sector, ItemId item, double amount)
        {
            Outpost o = Of(sector);
            if (o == null || o.Fallen || o.Stock == null || !item.IsValid || amount <= 0) return 0;
            double take = Math.Min(amount, o.Stock.Get(item));
            if (take <= 1e-12) return 0;
            take = o.Stock.Remove(item, take);
            EvacuatedUnits += take;
            OutpostUpkeepLine line = o.LineOf(item);
            if (line != null) line.Evacuated += take;
            Revision++;
            return take;
        }

        public bool IsAbandoned(SectorDefinition sector)
        {
            Outpost o = Of(sector);
            return o != null && o.Fallen;
        }

        public int AbandonedCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _outposts.Count; i++) if (_outposts[i].Fallen) n++;
                return n;
            }
        }

        /// <summary>
        /// Caída del sector (0.0.46): el puesto queda abandonado y todo su depósito se pierde. Las
        /// líneas de sostenimiento quedan sin pendientes. Devuelve lo perdido.
        /// </summary>
        public ItemBundle Abandon(SectorDefinition sector)
        {
            Outpost o = Of(sector);
            if (o == null || o.Fallen) return ItemBundle.Empty;
            o.Fallen = true;
            var lost = new List<ItemAmount>();
            if (o.Stock != null)
            {
                for (int i = 0; i < Catalog.Items.Count; i++)
                {
                    var item = new ItemId(i);
                    double amount = o.Stock.Get(item);
                    if (amount <= 1e-9) continue;
                    lost.Add(new ItemAmount(item, amount));
                    amount = o.Stock.Remove(item, amount);
                    LostUnits += amount;
                    OutpostUpkeepLine line = o.LineOf(item);
                    if (line != null) line.Lost += amount;
                }
            }

            for (int k = 0; k < o.Lines.Count; k++)
            {
                OutpostUpkeepLine line = o.Lines[k];
                line.Pending = line.Credit = line.ShortDraw = 0;
                line.Low = line.Dry = false;
            }

            Revision++;
            return new ItemBundle(lost);
        }

        /// <summary>
        /// Recaptura del sector (0.0.47): el puesto se reabre con el depósito vacío; sus líneas de
        /// sostenimiento vuelven a consumir y a pedir desde cero.
        /// </summary>
        public bool Reopen(SectorDefinition sector)
        {
            Outpost o = Of(sector);
            if (o == null || !o.Fallen) return false;
            o.Fallen = false;
            for (int k = 0; k < o.Lines.Count; k++)
            {
                OutpostUpkeepLine line = o.Lines[k];
                line.Pending = line.Credit = line.ShortDraw = 0;
                line.Low = line.Dry = false;
            }

            Reopened++;
            Revision++;
            return true;
        }

        /// <summary>Puestos reabiertos tras la recaptura de su sector (0.0.47).</summary>
        public int Reopened { get; internal set; }

        /// <summary>Contadores de campaña (los enlaza el sistema de sostenimiento; no se guarda).</summary>
        internal CampaignCounters Counters { get; set; }

        /// <summary>El Alto Mando ya entregó la dotación inicial de la munición solo de combate (0.0.45).</summary>
        public bool CombatSeeded { get; internal set; }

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
            root.Set("combatBoxes", CombatBoxes);
            root.Set("combatSeeded", CombatSeeded);
            var fallen = new StringBuilder();
            for (int i = 0; i < _outposts.Count; i++)
            {
                if (!_outposts[i].Fallen) continue;
                if (fallen.Length > 0) fallen.Append(',');
                fallen.Append(_outposts[i].Sector.Id);
            }

            if (fallen.Length > 0) root.Set("fallen", fallen.ToString());
            // Lo perdido y los puestos reabiertos (0.0.47) se conservan aunque ya no quede ningún puesto abandonado.
            if (LostUnits > 0) root.Set("lostUnits", LostUnits);
            if (EvacuatedUnits > 0) root.Set("evacuatedUnits", EvacuatedUnits);
            if (Reopened > 0) root.Set("reopened", Reopened);
            var list = new JsonArray();
            for (int i = 0; i < _outposts.Count; i++)
            {
                Outpost o = _outposts[i];
                for (int k = 0; k < o.Lines.Count; k++)
                {
                    OutpostUpkeepLine line = o.Lines[k];
                    // Línea sin movimiento: la carga la deja en su estado inicial (0.0.45, archivo compacto).
                    if (line.Pending == 0 && line.Credit == 0 && line.ShortDraw == 0 && line.Consumed == 0 && line.Unmet == 0 && line.Lost == 0 && line.Evacuated == 0
                        && !line.Low && !line.Dry) continue;
                    var e = new JsonObject();
                    e.Set("sector", o.Sector.Id);
                    e.Set("item", Catalog.Items.KeyOf(line.Item));
                    e.Set("pending", line.Pending);
                    if (line.Credit != 0) e.Set("credit", line.Credit);
                    if (line.ShortDraw != 0) e.Set("short", line.ShortDraw);
                    e.Set("consumed", line.Consumed);
                    e.Set("unmet", line.Unmet);
                    if (line.Lost != 0) e.Set("lost", line.Lost);
                    if (line.Evacuated != 0) e.Set("evacuated", line.Evacuated);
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
            CombatBoxes = Math.Max(0, Finite(state.GetDouble("combatBoxes", 0)));
            CombatSeeded = state.GetBool("combatSeeded", false);
            LostUnits = Math.Max(0, Finite(state.GetDouble("lostUnits", 0)));
            EvacuatedUnits = Math.Max(0, Finite(state.GetDouble("evacuatedUnits", 0)));
            Reopened = Math.Max(0, state.GetInt("reopened", 0));
            string fallen = "," + state.GetString("fallen", string.Empty) + ",";
            for (int i = 0; i < _outposts.Count; i++)
            {
                _outposts[i].Fallen = fallen.IndexOf("," + _outposts[i].Sector.Id + ",", StringComparison.Ordinal) >= 0;
                foreach (OutpostUpkeepLine line in _outposts[i].Lines)
                {
                    line.Pending = line.Consumed = line.Unmet = line.Credit = line.ShortDraw = line.Lost = line.Evacuated = 0;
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
                line.Credit = Math.Max(0, Finite(e.GetDouble("credit", 0)));
                line.ShortDraw = Math.Max(0, Finite(e.GetDouble("short", 0)));
                line.Consumed = Math.Max(0, Finite(e.GetDouble("consumed", 0)));
                line.Unmet = Math.Max(0, Finite(e.GetDouble("unmet", 0)));
                line.Lost = Math.Max(0, Finite(e.GetDouble("lost", 0)));
                line.Evacuated = Math.Max(0, Finite(e.GetDouble("evacuated", 0)));
                line.Low = e.GetBool("low", false);
                line.Dry = e.GetBool("dry", false);
            }

            Revision++;
        }

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Initialized).Add(FuelCharged).Add(Minute).Add(TotalBoxes).Add(TotalLiters).Add(TotalParts).Add(DryDays).Add(CombatBoxes).Add(CombatSeeded).Add(LostUnits).Add(EvacuatedUnits).Add(Reopened).Add(_outposts.Count);
            for (int i = 0; i < _outposts.Count; i++)
            {
                Outpost o = _outposts[i];
                hasher.Add(o.Sector.Id).Add(o.Fallen).Add(o.Lines.Count);
                for (int k = 0; k < o.Lines.Count; k++)
                {
                    OutpostUpkeepLine line = o.Lines[k];
                    hasher.Add(line.Item.Index).Add(line.Pending).Add(line.Credit).Add(line.ShortDraw).Add(line.Consumed).Add(line.Unmet).Add(line.Lost).Add(line.Evacuated).Add(line.Low).Add(line.Dry);
                }
            }
        }

        private static double Finite(double value) => double.IsNaN(value) || double.IsInfinity(value) ? 0 : value;
    }
}
