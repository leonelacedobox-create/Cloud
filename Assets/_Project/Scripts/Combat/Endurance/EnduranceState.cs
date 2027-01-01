using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Combat.Ammunition;
using Retaguardia.Combat.Garrison;
using Retaguardia.Combat.Perimeter;
using Retaguardia.Core.Determinism;
using Retaguardia.Core.Json;
using Retaguardia.Core.Persistence;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;

namespace Retaguardia.Combat.Endurance
{
    /// <summary>
    /// Tiempo restante de combate de un calibre en un sector (0.0.48): munición a mano de las escuadras
    /// en posición, en el depósito del puesto y en camino, consumo actual y horas de fuego.
    /// </summary>
    public sealed class EnduranceLine
    {
        internal EnduranceLine(AmmoCaliber caliber)
        {
            Caliber = caliber;
            Buckets = new double[EnduranceState.Buckets];
        }

        public AmmoCaliber Caliber { get; }

        public CaliberDefinition Definition => Caliber.Definition;

        /// <summary>Arma principal de alguna escuadra en posición (si no, solo arma personal).</summary>
        public bool Main { get; internal set; }

        /// <summary>Escuadras en posición que tiran con el calibre (arma principal o personal).</summary>
        public int Squads { get; internal set; }

        public bool InUse => Squads > 0;

        /// <summary>Disparos a mano de las escuadras en posición.</summary>
        public double OnHand { get; internal set; }

        /// <summary>Disparos en el depósito del puesto (infinito si la munición la repone el Alto Mando).</summary>
        public double Depot { get; internal set; }

        /// <summary>Disparos en camino en convoyes y vuelos.</summary>
        public double Inbound { get; internal set; }

        /// <summary>Lotes en camino con el calibre.</summary>
        public int InboundLots { get; internal set; }

        /// <summary>Minutos hasta el primer lote en camino (−1 sin ninguno).</summary>
        public double FirstEta { get; internal set; } = -1;

        /// <summary>Número del convoy o vuelo del primer lote.</summary>
        public int FirstNumber { get; internal set; }

        /// <summary>El primer lote viaja por aire.</summary>
        public bool FirstAir { get; internal set; }

        /// <summary>Disparos por minuto medidos en la ventana de las últimas 3 h.</summary>
        public double Measured { get; internal set; }

        /// <summary>Disparos en la última hora (seis tramos de 10 min).</summary>
        public double LastHour { get; internal set; }

        /// <summary>Disparos por minuto del fuego de posición vigente (suelo del consumo).</summary>
        public double Floor { get; internal set; }

        /// <summary>Consumo actual: el medido, como mínimo el fuego de posición (disparos por minuto).</summary>
        public double Rate { get; internal set; }

        /// <summary>Horas de fuego con lo que hay en el sector (a mano y en el depósito).</summary>
        public double OnSiteHours { get; internal set; } = double.PositiveInfinity;

        /// <summary>Horas de fuego contando lo que llega a su hora estimada.</summary>
        public double Hours { get; internal set; } = double.PositiveInfinity;

        /// <summary>Horas de fuego previstas con el consumo de cada hora de las últimas 24 h (infinito más allá del horizonte).</summary>
        public double ForecastHours { get; internal set; } = double.PositiveInfinity;

        /// <summary>Disparos en cada tramo de 10 minutos de las últimas 3 h (ventana circular).</summary>
        internal double[] Buckets { get; }

        /// <summary>Disparos de campaña del calibre en el sector en la última medida.</summary>
        internal long LastFired { get; set; }

        internal void Clear()
        {
            Main = false;
            Squads = 0;
            OnHand = Depot = Inbound = 0;
            InboundLots = 0;
            FirstEta = -1;
            FirstNumber = 0;
            FirstAir = false;
            Measured = LastHour = Floor = Rate = 0;
            OnSiteHours = Hours = ForecastHours = double.PositiveInfinity;
        }
    }

    /// <summary>Tiempo restante de combate de un sector (0.0.48).</summary>
    public sealed class SectorEndurance
    {
        internal SectorEndurance(FrontSector front, IReadOnlyList<AmmoCaliber> calibers)
        {
            Front = front;
            Lines = new EnduranceLine[calibers.Count];
            for (int i = 0; i < calibers.Count; i++) Lines[i] = new EnduranceLine(calibers[i]);
            Trend = new double[EnduranceState.TrendHours];
            for (int i = 0; i < Trend.Length; i++) Trend[i] = -1;
        }

        public FrontSector Front { get; }

        /// <summary>Una línea por calibre del catálogo (las que no se usan, vacías).</summary>
        public EnduranceLine[] Lines { get; }

        /// <summary>El sector tiene escuadras en posición: su tiempo de fuego está en seguimiento.</summary>
        public bool Tracked { get; internal set; }

        /// <summary>Calibre que antes se agota contando lo que llega (null sin consumo).</summary>
        public EnduranceLine Limiting { get; internal set; }

        /// <summary>Calibre que antes se agota en la previsión.</summary>
        public EnduranceLine ForecastLimiting { get; internal set; }

        /// <summary>Tiempo restante de combate: horas del calibre que limita, contando lo que llega.</summary>
        public double Hours { get; internal set; } = double.NaN;

        /// <summary>Horas con lo que hay en el sector, sin lo que llega.</summary>
        public double OnSiteHours { get; internal set; } = double.NaN;

        /// <summary>Horas previstas con el perfil de consumo de las últimas 24 h.</summary>
        public double ForecastHours { get; internal set; } = double.NaN;

        public EnduranceLevel Level { get; internal set; }

        /// <summary>Minuto de campaña en que entró en el nivel.</summary>
        public long LevelSince { get; internal set; }

        /// <summary>Minuto desde el que el tiempo permite volver a un nivel mejor (−1 si no).</summary>
        internal long PendingSince { get; set; } = -1;

        /// <summary>Horas de fuego al cierre de cada una de las últimas 24 h (−1 sin dato; ventana circular).</summary>
        internal double[] Trend { get; }

        /// <summary>Partes de empeoramiento dados.</summary>
        public int Alerts { get; internal set; }

        /// <summary>Entradas en tiempo crítico o agotándose.</summary>
        public int CriticalEntries { get; internal set; }

        /// <summary>Peor nivel desde el enlace.</summary>
        public EnduranceLevel Worst { get; internal set; }
    }

    /// <summary>
    /// Tiempo restante de combate (0.0.48). Cada minuto, para cada sector y cada calibre que usan sus
    /// escuadras en posición, mide el consumo actual (los disparos de las últimas 3 h, en tramos de
    /// 10 min, y como mínimo el fuego de posición vigente), suma la munición a mano y la del depósito del
    /// puesto y proyecta su agotamiento con los lotes que llegan a su hora; el calibre que antes se agota
    /// fija el tiempo del sector y su nivel (endurance.json), con histéresis. La previsión repite el
    /// consumo de cada hora de las últimas 24 h, como mínimo el actual, hasta 72 h. Publica el tiempo
    /// por <see cref="ISectorEndurance"/>.
    /// </summary>
    public sealed class EnduranceState : ISaveParticipant, IStateHashContributor, ISectorEndurance
    {
        public const string Callsign = "MUNICIONAMIENTO";

        /// <summary>Minutos de cada tramo de la ventana de consumo.</summary>
        public const int BucketMinutes = 10;

        /// <summary>Tramos de la ventana de consumo (3 h).</summary>
        public const int Buckets = 18;

        /// <summary>Minutos de la ventana de consumo.</summary>
        public const int WindowMinutes = BucketMinutes * Buckets;

        /// <summary>Minutos mínimos sobre los que se reparte lo medido al empezar (un contacto aislado no dispara el consumo).</summary>
        public const int MinWindow = 30;

        /// <summary>Horizonte de la previsión.</summary>
        public const int HorizonHours = 72;

        /// <summary>Minutos con el tiempo en un nivel mejor antes de volver a él.</summary>
        public const int ImproveMinutes = 60;

        /// <summary>
        /// Minutos de asentamiento tras el enlace: los depósitos de los puestos se dotan y la ventana de
        /// consumo se llena; los niveles cambian sin parte y al final se da el resumen.
        /// </summary>
        public const int SettleMinutes = 60;

        /// <summary>Horas del historial del tiempo restante.</summary>
        public const int TrendHours = 24;

        /// <summary>Tope de horas que guarda el historial.</summary>
        public const double TrendCap = 96;

        private readonly List<SectorEndurance> _sectors = new List<SectorEndurance>();
        private readonly List<InboundLot> _lots = new List<InboundLot>();
        private readonly List<InboundLot> _mine = new List<InboundLot>();

        public EnduranceState(GameCatalog catalog, PerimeterState perimeter, AmmunitionState ammo)
        {
            Catalog = catalog;
            Perimeter = perimeter;
            Ammo = ammo;
            for (int i = 0; i < perimeter.Sectors.Count; i++) _sectors.Add(new SectorEndurance(perimeter.Sectors[i], ammo.Calibers));
            _saved = new double[_sectors.Count];
            _savedLimit = new string[_sectors.Count];
            for (int i = 0; i < _saved.Length; i++)
            {
                _saved[i] = double.NaN;
                _savedLimit[i] = string.Empty;
            }
        }

        public GameCatalog Catalog { get; }

        public PerimeterState Perimeter { get; }

        public AmmunitionState Ammo { get; }

        /// <summary>Depósitos de los puestos (Logística), si los hay.</summary>
        public ISectorSupply Supply { get; internal set; }

        /// <summary>Lo que va en camino a los puestos (Logística), si lo hay.</summary>
        public ISectorInbound Inbound { get; internal set; }

        public IReadOnlyList<SectorEndurance> Sectors => _sectors;

        public bool Active { get; internal set; }

        /// <summary>Minutos de seguimiento.</summary>
        public long Minute { get; internal set; }

        /// <summary>Minuto de campaña de la última medida.</summary>
        public long Now { get; internal set; }

        /// <summary>La última medida se hizo de noche (fuego de posición nocturno).</summary>
        public bool Night { get; internal set; }

        public int Revision { get; private set; }

        public void Touch() => Revision++;

        public int TotalAlerts { get; internal set; }

        public int TotalCritical { get; internal set; }

        public int TotalExhausted { get; internal set; }

        public SectorEndurance Of(FrontSector s) => s != null && s.Index >= 0 && s.Index < _sectors.Count ? _sectors[s.Index] : null;

        public SectorEndurance Find(string sectorId)
        {
            for (int i = 0; i < _sectors.Count; i++) if (_sectors[i].Front.Sector.Id == sectorId) return _sectors[i];
            return null;
        }

        public EnduranceLevelDefinition LevelDefinition(EnduranceLevel level) => Catalog.LevelOf(level);

        public string Label(EnduranceLevel level)
        {
            EnduranceLevelDefinition d = Catalog.LevelOf(level);
            return d != null ? d.Name : level.ToString().ToUpperInvariant();
        }

        // ---------------------------------------------------------------- Contrato

        /// <summary>En seguimiento y asentado: durante la primera hora la ventana de consumo aún es corta.</summary>
        public bool EnduranceActive => Active && Minute > SettleMinutes;

        public double HoursOf(SectorDefinition sector)
        {
            SectorEndurance e = sector != null ? Find(sector.Id) : null;
            return e != null && e.Tracked ? e.Hours : double.NaN;
        }

        public string CriticalOf(SectorDefinition sector)
        {
            SectorEndurance e = sector != null ? Find(sector.Id) : null;
            return e != null && e.Tracked && e.Limiting != null ? e.Limiting.Definition.ShortName : string.Empty;
        }

        // ---------------------------------------------------------------- Medida

        /// <summary>Anota los disparos del minuto en la ventana de cada calibre de cada sector.</summary>
        internal void Record()
        {
            int bucket = (int)(Minute / BucketMinutes % Buckets);
            bool fresh = Minute % BucketMinutes == 0;
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorEndurance e = _sectors[i];
                for (int k = 0; k < e.Lines.Length; k++)
                {
                    EnduranceLine l = e.Lines[k];
                    if (fresh) l.Buckets[bucket] = 0;
                    long fired = l.Caliber.FiredIn(e.Front);
                    long delta = fired - l.LastFired;
                    l.LastFired = fired;
                    if (delta > 0) l.Buckets[bucket] += delta;
                }
            }
        }

        /// <summary>Iguala los contadores de disparos con los del municionamiento (al enlazar o al cargar).</summary>
        internal void Sync()
        {
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorEndurance e = _sectors[i];
                for (int k = 0; k < e.Lines.Length; k++) e.Lines[k].LastFired = e.Lines[k].Caliber.FiredIn(e.Front);
            }
        }

        /// <summary>Mide el tiempo restante de todos los sectores.</summary>
        internal void Measure(bool night)
        {
            Night = night;
            for (int i = 0; i < _sectors.Count; i++) Measure(_sectors[i], night);
        }

        private void Measure(SectorEndurance e, bool night)
        {
            FrontSector s = e.Front;
            for (int k = 0; k < e.Lines.Length; k++) e.Lines[k].Clear();
            e.Limiting = e.ForecastLimiting = null;
            int posted = 0;
            double posture = PerimeterState.UpkeepFactor(s.Posture);
            for (int i = 0; i < s.SquadList.Count; i++)
            {
                Squad q = s.SquadList[i];
                if (q.Status != SquadStatus.Posted) continue;
                posted++;
                SquadDefinition def = q.Definition;
                EnduranceLine main = LineOf(e, def.Caliber);
                if (main != null)
                {
                    main.Main = true;
                    main.Squads++;
                    main.OnHand += q.Rounds;
                    // Con munición escasa la escuadra raciona el fuego de posición; sin munición sigue pidiéndolo racionado
                    // (si no, un sector sin munición no consumiría nada y su tiempo sería ilimitado).
                    double share = q.Ammo == AmmoStatus.Normal ? 1 : AmmunitionState.ScarceWatch;
                    main.Floor += def.WatchRounds / 60.0 * (night ? AmmunitionState.NightWatch : 1) * posture * q.Manning * share;
                }

                EnduranceLine side = def.Sidearm != null ? LineOf(e, def.Sidearm) : null;
                if (side != null)
                {
                    side.Squads++;
                    side.OnHand += q.SideRounds;
                }
            }

            e.Tracked = posted > 0 && !s.Fallen;
            if (!e.Tracked)
            {
                e.Hours = e.OnSiteHours = e.ForecastHours = double.NaN;
                return;
            }

            bool depots = Supply != null && Supply.SupplyActive;
            Stockpile depot = depots ? Supply.DepotOf(s.Sector) : null;
            _mine.Clear();
            if (depots && Inbound != null) Inbound.InboundTo(s.Sector, _mine);
            if (_mine.Count > 1) _mine.Sort((a, b) => a.EtaMinutes != b.EtaMinutes ? a.EtaMinutes.CompareTo(b.EtaMinutes) : a.Number.CompareTo(b.Number));
            long covered = Math.Max(MinWindow, Math.Min(WindowMinutes - BucketMinutes + Minute % BucketMinutes + 1, Minute));
            int current = (int)(Minute / BucketMinutes % Buckets);
            for (int k = 0; k < e.Lines.Length; k++)
            {
                EnduranceLine l = e.Lines[k];
                if (!l.InUse) continue;
                CaliberDefinition c = l.Definition;
                double sum = 0, hour = 0;
                for (int b = 0; b < Buckets; b++)
                {
                    sum += l.Buckets[b];
                    int age = (current - b + Buckets) % Buckets;
                    if (age < 6) hour += l.Buckets[b];
                }

                l.Measured = sum / covered;
                l.LastHour = hour;
                l.Rate = Math.Max(l.Measured, l.Floor);
                l.Depot = !depots ? double.PositiveInfinity : depot != null ? depot.Get(c.BoxItem) * c.RoundsPerBox : 0;
                _lots.Clear();
                for (int i = 0; i < _mine.Count; i++)
                {
                    InboundLot lot = _mine[i];
                    if (lot.Item.Index != c.BoxItem.Index || lot.Units <= 1e-9) continue;
                    var rounds = new InboundLot(lot.Item, lot.Units * c.RoundsPerBox, lot.EtaMinutes, lot.Air, lot.Number);
                    _lots.Add(rounds);
                    l.Inbound += rounds.Units;
                    if (l.InboundLots++ == 0)
                    {
                        l.FirstEta = lot.EtaMinutes;
                        l.FirstNumber = lot.Number;
                        l.FirstAir = lot.Air;
                    }
                }

                double stock = l.OnHand + l.Depot;
                l.OnSiteHours = l.Rate > 1e-12 ? stock / l.Rate / 60 : double.PositiveInfinity;
                l.Hours = Project(stock, l.Rate, _lots);
                l.ForecastHours = Forecast(e, l, stock, _lots);
                if (e.Limiting == null || l.Hours < e.Limiting.Hours) e.Limiting = l;
                if (e.ForecastLimiting == null || l.ForecastHours < e.ForecastLimiting.ForecastHours) e.ForecastLimiting = l;
            }

            e.Hours = e.Limiting != null ? e.Limiting.Hours : double.PositiveInfinity;
            e.OnSiteHours = double.PositiveInfinity;
            for (int k = 0; k < e.Lines.Length; k++) if (e.Lines[k].InUse) e.OnSiteHours = Math.Min(e.OnSiteHours, e.Lines[k].OnSiteHours);
            e.ForecastHours = e.ForecastLimiting != null ? e.ForecastLimiting.ForecastHours : double.PositiveInfinity;
        }

        private static EnduranceLine LineOf(SectorEndurance e, CaliberDefinition caliber)
        {
            if (caliber == null) return null;
            for (int k = 0; k < e.Lines.Length; k++) if (e.Lines[k].Definition == caliber) return e.Lines[k];
            return null;
        }

        /// <summary>
        /// Horas hasta agotar <paramref name="stock"/> al consumo <paramref name="rate"/> (disparos por
        /// minuto) con los lotes que llegan a su hora (ordenados por llegada); infinito sin consumo.
        /// </summary>
        public static double Project(double stock, double rate, IReadOnlyList<InboundLot> lots)
        {
            if (rate <= 1e-12 || double.IsInfinity(stock)) return double.PositiveInfinity;
            double t = 0;
            for (int i = 0; i < lots.Count; i++)
            {
                double eta = Math.Max(t, lots[i].EtaMinutes);
                if (stock - rate * (eta - t) <= 0) break;
                stock -= rate * (eta - t);
                t = eta;
                stock += lots[i].Units;
            }

            return (t + stock / rate) / 60;
        }

        /// <summary>
        /// Previsión: hora a hora hasta el horizonte, el consumo de cada hora es el mayor entre el actual
        /// y el de esa misma hora en las últimas 24 h; los lotes entran a su hora. Infinito si no se
        /// agota dentro del horizonte.
        /// </summary>
        private double Forecast(SectorEndurance e, EnduranceLine l, double stock, List<InboundLot> lots)
        {
            if (l.Rate <= 1e-12 || double.IsInfinity(stock)) return double.PositiveInfinity;
            int window = AmmunitionState.Window;
            int b = e.Front.Index * window;
            long hours = Ammo.Hours;
            double t = 0;
            int next = 0;
            double end = 60 - Ammo.Minute % 60;
            for (int h = 0; h <= HorizonHours; h++)
            {
                double rate = l.Rate;
                if (h > 0) rate = Math.Max(rate, l.Caliber.Hourly[b + (int)((hours + h) % window)] / 60.0);
                while (next < lots.Count && lots[next].EtaMinutes < end)
                {
                    double eta = Math.Max(t, lots[next].EtaMinutes);
                    if (stock - rate * (eta - t) <= 0) return (t + stock / rate) / 60;
                    stock -= rate * (eta - t);
                    t = eta;
                    stock += lots[next].Units;
                    next++;
                }

                if (stock - rate * (end - t) <= 0) return (t + stock / rate) / 60;
                stock -= rate * (end - t);
                t = end;
                end += 60;
            }

            return double.PositiveInfinity;
        }

        /// <summary>
        /// Minutos de fuego de la dotación a mano de una escuadra en posición: su parte del consumo actual
        /// de su arma principal en el sector, repartido por dotación entre las escuadras del calibre.
        /// </summary>
        public double SquadMinutes(Squad q)
        {
            SectorEndurance e = q != null ? Of(q.Sector) : null;
            EnduranceLine l = e != null ? LineOf(e, q.Definition.Caliber) : null;
            if (l == null || q.Status != SquadStatus.Posted || l.Rate <= 1e-12) return double.PositiveInfinity;
            double loads = 0;
            for (int i = 0; i < q.Sector.SquadList.Count; i++)
            {
                Squad o = q.Sector.SquadList[i];
                if (o.Status == SquadStatus.Posted && o.Definition.Caliber == q.Definition.Caliber) loads += o.Definition.AmmoLoad;
            }

            double share = loads > 0 ? q.Definition.AmmoLoad / loads : 1;
            return q.Rounds / (l.Rate * share);
        }

        // ---------------------------------------------------------------- Niveles

        /// <summary>Nivel que corresponde a unas horas de fuego, sin histéresis.</summary>
        public EnduranceLevel LevelFor(double hours)
        {
            if (double.IsNaN(hours) || double.IsPositiveInfinity(hours)) return EnduranceLevel.Sustained;
            for (int i = 0; i < Catalog.EnduranceLevels.Count; i++)
            {
                EnduranceLevelDefinition d = Catalog.EnduranceLevels[i];
                if (hours >= d.FloorHours) return d.Level;
            }

            return EnduranceLevel.Exhausted;
        }

        /// <summary>Mejor nivel, mejor que el vigente, al que permite volver el tiempo con su margen (o el vigente).</summary>
        public EnduranceLevel ImproveTo(double hours, EnduranceLevel current)
        {
            if (double.IsNaN(hours)) return current;
            for (int i = 0; i < Catalog.EnduranceLevels.Count; i++)
            {
                EnduranceLevelDefinition d = Catalog.EnduranceLevels[i];
                if (d.Level >= current) break;
                if (double.IsPositiveInfinity(hours) || hours >= d.FloorHours + d.MarginHours) return d.Level;
            }

            return current;
        }

        /// <summary>Anota las horas de fuego del sector al cierre de la hora.</summary>
        internal void Sample(long hour)
        {
            int slot = (int)(hour % TrendHours);
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorEndurance e = _sectors[i];
                // En décimas de hora: es la resolución con que se guarda el historial.
                e.Trend[slot] = !e.Tracked ? -1 : Math.Round(Math.Min(TrendCap, double.IsInfinity(e.Hours) ? TrendCap : e.Hours) * 10) / 10;
            }
        }

        /// <summary>Horas de fuego al cierre de cada una de las últimas 24 h, de la más antigua a la última (−1 sin dato).</summary>
        /// <summary>La serie de <see cref="TrendOf(SectorEndurance, long)"/>, escrita en <paramref name="into"/> (0.0.91).</summary>
        public double[] TrendOf(SectorEndurance e, long hour, double[] into)
        {
            for (int i = 0; i < TrendHours; i++) into[i] = e.Trend[(int)((hour + 1 + i) % TrendHours)];
            return into;
        }

        public double[] TrendOf(SectorEndurance e, long hour)
        {
            var values = new double[TrendHours];
            for (int i = 0; i < TrendHours; i++) values[i] = e.Trend[(int)((hour + 1 + i) % TrendHours)];
            return values;
        }

        // ---------------------------------------------------------------- Textos

        /// <summary>"3 H 20 MIN", "45 MIN", "31 H", "SIN CONSUMO".</summary>
        public static string Duration(double hours)
        {
            if (double.IsNaN(hours)) return "SIN ESCUADRAS EN POSICIÓN";
            if (double.IsPositiveInfinity(hours)) return "SIN LÍMITE";
            double minutes = Math.Max(0, Math.Floor(hours * 60));
            if (minutes < 60) return minutes.ToString("0", CultureInfo.InvariantCulture) + " MIN";
            if (hours >= 10) return Math.Floor(hours).ToString("0", CultureInfo.InvariantCulture) + " H";
            long h = (long)(minutes / 60), m = (long)(minutes % 60);
            return h.ToString(CultureInfo.InvariantCulture) + " H" + (m > 0 ? " " + m.ToString(CultureInfo.InvariantCulture) + " MIN" : string.Empty);
        }

        /// <summary>El mismo texto que <see cref="Duration"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.91).</summary>
        public static TextComposer AddDuration(TextComposer into, double hours)
        {
            if (double.IsNaN(hours)) return into.Add("SIN ESCUADRAS EN POSICIÓN");
            if (double.IsPositiveInfinity(hours)) return into.Add("SIN LÍMITE");
            double minutes = Math.Max(0, Math.Floor(hours * 60));
            if (minutes < 60) return into.Add(minutes, "0").Add(" MIN");
            if (hours >= 10) return into.Add(Math.Floor(hours), "0").Add(" H");
            double h = Math.Floor(minutes / 60), m = minutes % 60;
            into.Add(h, "0").Add(" H");
            return m > 0 ? into.Add(' ').Add(m, "0").Add(" MIN") : into;
        }

        /// <summary>Previsión: "31 H" o "MÁS DE 72 H".</summary>
        /// <summary>El mismo texto que <see cref="ForecastText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.91).</summary>
        public static TextComposer AddForecastText(TextComposer into, double hours)
            => double.IsPositiveInfinity(hours) ? into.Add("MÁS DE ").Add(HorizonHours).Add(" H") : AddDuration(into, hours);

        public static string ForecastText(double hours)
            => double.IsPositiveInfinity(hours) ? "MÁS DE " + HorizonHours + " H" : Duration(hours);

        /// <summary>Disparos con separador de millares ("1.480").</summary>
        public static string Rounds(double value) => double.IsInfinity(value) ? "SIN LÍMITE" : AmmunitionState.Num(value);

        /// <summary>El mismo texto que <see cref="Rounds"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.91).</summary>
        public static TextComposer AddRounds(TextComposer into, double value) => double.IsInfinity(value) ? into.Add("SIN LÍMITE") : AmmunitionState.AddNum(into, value);

        /// <summary>El mismo texto que <see cref="CaliberText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.91).</summary>
        public static TextComposer AddCaliberText(TextComposer into, CaliberDefinition c)
        {
            string s = c.ShortName;
            if (s.Length == 0 || !char.IsDigit(s[0])) return into.Add(c.Name);
            return (s.EndsWith("MM", StringComparison.Ordinal) ? into.Add(s.AsSpan(0, s.Length - 2)) : into.Add(s)).Add(" MM");
        }

        /// <summary>El mismo texto que <see cref="RoundsWord(CaliberDefinition, double)"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.91).</summary>
        public static TextComposer AddRoundsWord(TextComposer into, CaliberDefinition c, double amount)
        {
            string word = RoundsWord(c);
            // Rounds(amount) == "1": la cantidad redondeada es exactamente uno.
            return !double.IsInfinity(amount) && Math.Round(amount) == 1 ? into.Add(word.AsSpan(0, word.Length - 1)) : into.Add(word);
        }

        /// <summary>El mismo texto que <see cref="CarrierText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.91).</summary>
        public static TextComposer AddCarrierText(TextComposer into, EnduranceLine l) => into.Add(l.FirstAir ? "EL VUELO " : "EL CONVOY ").Add((long)l.FirstNumber, "0");

        /// <summary>"7.62 MM" a partir del nombre corto; el mortero y el contracarro, por su nombre.</summary>
        public static string CaliberText(CaliberDefinition c)
            => c.ShortName.Length > 0 && char.IsDigit(c.ShortName[0]) ? (c.ShortName.EndsWith("MM", StringComparison.Ordinal) ? c.ShortName.Substring(0, c.ShortName.Length - 2) : c.ShortName) + " MM" : c.Name;

        /// <summary>"DISPAROS", "GRANADAS", "COHETES".</summary>
        public static string RoundsWord(CaliberDefinition c)
            => c.WeaponClass == WeaponClass.Mortar ? "GRANADAS" : c.WeaponClass == WeaponClass.AntiTank ? "COHETES" : "DISPAROS";

        /// <summary>La palabra en singular para una cantidad que se lee "1": "DISPARO", "GRANADA", "COHETE".</summary>
        public static string RoundsWord(CaliberDefinition c, double amount)
        {
            string word = RoundsWord(c);
            return Rounds(amount) == "1" ? word.Substring(0, word.Length - 1) : word;
        }

        /// <summary>"EL CONVOY 14", "EL VUELO 3".</summary>
        public static string CarrierText(EnduranceLine l) => (l.FirstAir ? "EL VUELO " : "EL CONVOY ") + l.FirstNumber.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// Detalle del calibre que limita: "LIMITA 7.62 MM: 1.480 DISPAROS A MANO Y 800 EN EL DEPÓSITO
        /// DEL PUESTO, 290 DISPAROS/H EN LAS ÚLTIMAS 3 H. EN CAMINO: 4.800 EN EL CONVOY 14, LLEGADA EN 1 H 40 MIN".
        /// </summary>
        /// <summary>El mismo texto que <see cref="DetailText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.91).</summary>
        public TextComposer AddDetailText(TextComposer into, SectorEndurance e)
        {
            EnduranceLine l = e.Limiting;
            if (l == null) return into.Add("SIN CONSUMO DE MUNICIÓN");
            string word = RoundsWord(l.Definition);
            AddRounds(AddCaliberText(into.Add("LIMITA "), l.Definition).Add(": "), l.OnHand).Add(' ').Add(word).Add(" A MANO Y ");
            if (double.IsInfinity(l.Depot)) into.Add("REPOSICIÓN DEL ALTO MANDO");
            else AddRounds(into, l.Depot).Add(" EN EL DEPÓSITO DEL PUESTO");
            AddRounds(into.Add(", "), l.Rate * 60).Add(' ').Add(word).Add("/H ").Add(l.Measured >= l.Floor ? "EN LAS ÚLTIMAS 3 H" : "DE FUEGO DE POSICIÓN");
            return AddInboundText(into.Add(". "), l);
        }

        public string DetailText(SectorEndurance e)
        {
            EnduranceLine l = e.Limiting;
            if (l == null) return "SIN CONSUMO DE MUNICIÓN";
            var sb = new StringBuilder(160);
            string word = RoundsWord(l.Definition);
            sb.Append("LIMITA ").Append(CaliberText(l.Definition)).Append(": ").Append(Rounds(l.OnHand)).Append(' ').Append(word).Append(" A MANO Y ");
            sb.Append(double.IsInfinity(l.Depot) ? "REPOSICIÓN DEL ALTO MANDO" : Rounds(l.Depot) + " EN EL DEPÓSITO DEL PUESTO");
            sb.Append(", ").Append(Rounds(l.Rate * 60)).Append(' ').Append(word).Append("/H ").Append(l.Measured >= l.Floor ? "EN LAS ÚLTIMAS 3 H" : "DE FUEGO DE POSICIÓN");
            sb.Append(". ").Append(InboundText(l));
            return sb.ToString();
        }

        /// <summary>"EN CAMINO: 4.800 EN EL CONVOY 14, LLEGADA EN 1 H 40 MIN" o "NADA EN CAMINO".</summary>
        /// <summary>El mismo texto que <see cref="InboundText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.91).</summary>
        public static TextComposer AddInboundText(TextComposer into, EnduranceLine l)
        {
            if (l.InboundLots == 0) return into.Add("NADA EN CAMINO");
            AddRounds(into.Add("EN CAMINO: "), l.Inbound).Add(" EN ");
            if (l.InboundLots == 1) AddCarrierText(into, l);
            else AddCarrierText(into.Add(l.InboundLots).Add(" LOTES, EL PRIMERO EN "), l);
            return AddDuration(into.Add(", LLEGADA EN "), l.FirstEta / 60);
        }

        public static string InboundText(EnduranceLine l)
        {
            if (l.InboundLots == 0) return "NADA EN CAMINO";
            string text = "EN CAMINO: " + Rounds(l.Inbound) + " EN " + (l.InboundLots == 1 ? CarrierText(l) : l.InboundLots + " LOTES, EL PRIMERO EN " + CarrierText(l));
            return text + ", LLEGADA EN " + Duration(l.FirstEta / 60);
        }

        /// <summary>Cláusula del parte de situación: "TIEMPO RESTANTE DE COMBATE: PN 61 H, DF 30 H AJUSTADO (5.56), …".</summary>
        public string SitrepClause()
        {
            if (!Active) return string.Empty;
            var sb = new StringBuilder("TIEMPO RESTANTE DE COMBATE: ");
            int n = 0;
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorEndurance e = _sectors[i];
                if (!e.Tracked) continue;
                if (n++ > 0) sb.Append(", ");
                sb.Append(e.Front.Callsign).Append(' ').Append(Duration(e.Hours));
                if (e.Level == EnduranceLevel.Sustained) continue;
                sb.Append(' ').Append(Label(e.Level));
                if (e.Limiting != null) sb.Append(" (").Append(e.Limiting.Definition.ShortName).Append(')');
            }

            return n > 0 ? sb.ToString() : string.Empty;
        }

        // ---------------------------------------------------------------- Persistencia

        public string SaveKey => "cmb.endurance";

        public JsonObject CaptureState()
        {
            var root = new JsonObject();
            root.Set("active", Active).Set("minute", Minute).Set("now", Now).Set("night", Night);
            if (TotalAlerts > 0) root.Set("alerts", TotalAlerts).Set("critical", TotalCritical).Set("exhausted", TotalExhausted);
            var list = new JsonArray();
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorEndurance e = _sectors[i];
                var buckets = new double[e.Lines.Length * Buckets];
                for (int k = 0; k < e.Lines.Length; k++) Array.Copy(e.Lines[k].Buckets, 0, buckets, k * Buckets, Buckets);
                var trend = new double[TrendHours];
                for (int k = 0; k < TrendHours; k++) trend[k] = e.Trend[k] < 0 ? 0 : Math.Round(e.Trend[k] * 10) + 1;
                var o = new JsonObject().Set("sector", e.Front.Sector.Id).Set("level", (int)e.Level).Set("since", e.LevelSince).Set("pending", e.PendingSince)
                    .Set("worst", (int)e.Worst).Set("buckets", AmmunitionState.Pack(buckets)).Set("trend", AmmunitionState.Pack(trend));
                if (e.Alerts > 0) o.Set("alerts", e.Alerts).Set("critical", e.CriticalEntries);
                // Lo que lee la logística se guarda tal cual: lo que cambie después de la medida en el mismo minuto no lo altera al cargar.
                if (e.Tracked) o.Set("hours", double.IsPositiveInfinity(e.Hours) ? -1 : e.Hours).Set("limit", e.Limiting != null ? e.Limiting.Definition.Id : string.Empty);
                list.Add(o);
            }

            root.Set("sectors", list);
            return root;
        }

        public void RestoreState(JsonObject state, RestoreContext context)
        {
            Active = state.GetBool("active", false);
            Minute = Math.Max(0, state.GetLong("minute", 0));
            Now = Math.Max(0, state.GetLong("now", 0));
            Night = state.GetBool("night", false);
            TotalAlerts = Math.Max(0, state.GetInt("alerts", 0));
            TotalCritical = Math.Max(0, state.GetInt("critical", 0));
            TotalExhausted = Math.Max(0, state.GetInt("exhausted", 0));
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorEndurance e = _sectors[i];
                e.Level = e.Worst = EnduranceLevel.Sustained;
                e.LevelSince = 0;
                e.PendingSince = -1;
                e.Alerts = e.CriticalEntries = 0;
                _saved[i] = double.NaN;
                _savedLimit[i] = string.Empty;
                for (int k = 0; k < e.Lines.Length; k++) Array.Clear(e.Lines[k].Buckets, 0, Buckets);
                for (int k = 0; k < TrendHours; k++) e.Trend[k] = -1;
            }

            JsonArray list = state.GetArray("sectors", true);
            for (int i = 0; i < list.Count; i++)
            {
                JsonObject o = list[i].AsObject();
                SectorEndurance e = Find(o.GetString("sector", string.Empty));
                if (e == null)
                {
                    context?.Warn("SECTOR DESCARTADO DEL TIEMPO RESTANTE DE COMBATE: " + o.GetString("sector", string.Empty));
                    continue;
                }

                e.Level = Clamp(o.GetInt("level", 0));
                e.Worst = Clamp(o.GetInt("worst", 0));
                e.LevelSince = Math.Max(-1, o.GetLong("since", -1));
                e.PendingSince = Math.Max(-1, o.GetLong("pending", -1));
                e.Alerts = Math.Max(0, o.GetInt("alerts", 0));
                e.CriticalEntries = Math.Max(0, o.GetInt("critical", 0));
                if (o.Has("hours"))
                {
                    double h = o.GetDouble("hours", -1);
                    _saved[e.Front.Index] = h < 0 ? double.PositiveInfinity : h;
                    _savedLimit[e.Front.Index] = o.GetString("limit", string.Empty);
                }

                var buckets = new double[e.Lines.Length * Buckets];
                AmmunitionState.Unpack(o.GetString("buckets", string.Empty), buckets);
                for (int k = 0; k < e.Lines.Length; k++) Array.Copy(buckets, k * Buckets, e.Lines[k].Buckets, 0, Buckets);
                var trend = new double[TrendHours];
                AmmunitionState.Unpack(o.GetString("trend", string.Empty), trend);
                for (int k = 0; k < TrendHours; k++) e.Trend[k] = trend[k] < 0.5 ? -1 : (trend[k] - 1) / 10;
            }

            Touch();
        }

        /// <summary>Tras cargar: contadores de disparos al día y medida con la munición, los depósitos y lo que va en camino ya restaurados.</summary>
        internal void Resume()
        {
            Sync();
            if (!Active) return;
            Measure(Night);
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorEndurance e = _sectors[i];
                if (!e.Tracked || double.IsNaN(_saved[i])) continue;
                e.Hours = _saved[i];
                EnduranceLine limit = null;
                for (int k = 0; k < e.Lines.Length; k++) if (e.Lines[k].Definition.Id == _savedLimit[i]) limit = e.Lines[k];
                if (limit != null) e.Limiting = limit;
            }
        }

        private readonly double[] _saved;
        private readonly string[] _savedLimit;

        private static EnduranceLevel Clamp(int value) => (EnduranceLevel)Math.Max(0, Math.Min((int)EnduranceLevel.Exhausted, value));

        public void WriteStateHash(StateHasher hasher)
        {
            hasher.Add(Active).Add(Minute).Add(Now).Add(Night).Add(TotalAlerts).Add(TotalCritical).Add(TotalExhausted).Add(_sectors.Count);
            for (int i = 0; i < _sectors.Count; i++)
            {
                SectorEndurance e = _sectors[i];
                hasher.Add(e.Front.Sector.Id).Add((int)e.Level).Add((int)e.Worst).Add(e.LevelSince).Add(e.PendingSince).Add(e.Alerts).Add(e.CriticalEntries);
                for (int k = 0; k < e.Lines.Length; k++)
                {
                    double[] b = e.Lines[k].Buckets;
                    for (int j = 0; j < b.Length; j++) hasher.Add(b[j]);
                }

                for (int k = 0; k < TrendHours; k++) hasher.Add(Math.Round(e.Trend[k] * 10));
            }
        }
    }
}
