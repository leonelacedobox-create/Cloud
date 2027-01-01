using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Air;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Depots;
using Retaguardia.Logistics.Dock;
using Retaguardia.Logistics.Outposts;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Logistics.Chain
{
    /// <summary>
    /// Cadena de suministro (0.0.40, fase Reporting, orden 24): con los puestos avanzados en
    /// servicio, cada minuto lee los acumulados de cada eslabón (entradas en Base Central, cajas
    /// paletizadas, entregas en los puestos, consumo atendido y desatendido); cada hora guarda una
    /// muestra; cada 10 minutos calcula caudales de 24 h, existencias por tramo, eslabón más débil y
    /// estado logístico; cada 24 h emite el parte logístico diario. No altera la partida: solo
    /// observa y la Jefatura de Logística actúa sobre lo que mide.
    /// </summary>
    public sealed class SupplyChainSystem : SimulationSystemBase
    {
        public const string SystemId = "log.chain";

        private SupplyChainState _state;
        private OutpostState _outposts;
        private EconomyState _economy;
        private DockState _dock;
        private ConvoyState _convoys;
        private DepotState _depots;
        private AirliftState _air;
        private RouteNetworkState _network;

        // Motivo del estado logístico, recalculado cada 10 minutos: solo se crea la cadena si cambia (0.0.91).
        private readonly TextComposer _why = new TextComposer();
        private PalletRule[] _rules = Array.Empty<PalletRule>();

        public override string Id => SystemId;

        public override string DisplayName => "CADENA DE SUMINISTRO";

        public override SimulationPhase Phase => SimulationPhase.Reporting;

        public override int Order => 24;

        protected override string Callsign => SupplyChainState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<SupplyChainState>();
            Context.Services.TryGet(out _outposts);
            Context.Services.TryGet(out _economy);
            Context.Services.TryGet(out _dock);
            Context.Services.TryGet(out _convoys);
            Context.Services.TryGet(out _depots);
            Context.Services.TryGet(out _air);
            Context.Services.TryGet(out _network);
            _rules = new PalletRule[_state.Items.Count];
            for (int i = 0; i < _state.Items.Count; i++) _rules[i] = _dock != null ? _dock.RuleForBox(_state.Items[i].Item) : null;
        }

        /// <summary>La cadena corre: puestos avanzados con sostenimiento y centro de convoyes en servicio.</summary>
        public static bool IsActive(SimulationContext context)
        {
            OutpostState outposts;
            SupplyChainState chain;
            return context.Services.TryGet(out chain) && chain.Items.Count > 0 && context.Services.TryGet(out outposts) && outposts.HasUpkeep
                && outposts.Initialized && OutpostSystem.IsActive(context);
        }

        public override void Tick(in TickContext tick)
        {
            if (_state.Items.Count == 0 || _outposts == null || _economy == null) return;
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (!IsActive(Context)) return;
            double factor = OutpostSystem.Factor(Context);
            if (!_state.Started)
            {
                Start(factor);
                return;
            }

            _state.Minute++;
            Read();
            Account();
            if (_state.Minute % 60 == 0) Sample();
            if (_state.Minute % SupplyChainState.AnalysisMinutes == 0) Analyze(factor, true);
            if (_state.Minute % SupplyChainState.DayMinutes == 0) Daily(false);
            if (_state.ReportRequested)
            {
                // Parte inmediato del mando: balance desde la apertura del día, sin cerrarlo.
                _state.ReportRequested = false;
                Analyze(factor, true);
                Daily(true);
            }
        }

        private void Start(double factor)
        {
            _state.Started = true;
            _state.Minute = 0;
            Read();
            for (int kC = 0; kC < _state.Items.Count; kC++)
            {
                ChainItem c = _state.Items[kC];
                Array.Copy(c.Raw, c.DayStart, ChainItem.Probes);
                Array.Copy(c.Raw, 0, c.Hourly, 0, ChainItem.Probes);
            }

            _state.Samples = 1;
            OpenDay();
            Analyze(factor, false);
            _state.DayWorst = _state.Readiness;
            _state.Touch();
            var sb = new StringBuilder();
            for (int kC = 0; kC < _state.Items.Count; kC++)
            {
                ChainItem c = _state.Items[kC];
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(c.Label).Append(' ').Append(c.Charged ? Amount(c, c.Demand) + "/DÍA" : "A CARGO DEL ALTO MANDO");
            }

            Report(LogChannel.Logistics, Precedence.Routine, "CADENA DE SUMINISTRO EN SERVICIO: BASE CENTRAL › MUELLE › CONVOY › " + PostCount() + " PUESTOS AVANZADOS. DEMANDA: "
                + sb + ". ESTADO LOGÍSTICO " + SupplyChainState.Label(_state.Readiness) + ". PARTE LOGÍSTICO CADA 24 H");
        }

        private int PostCount()
        {
            int n = 0;
            for (int kO = 0; kO < _outposts.Outposts.Count; kO++)
            {
                Outpost o = _outposts.Outposts[kO];
                if (o.Lines.Count > 0) n++;
            }
            return n;
        }

        /// <summary>Lecturas acumuladas de cada eslabón.</summary>
        private void Read()
        {
            Stockpile stock = _economy.Base;
            for (int i = 0; i < _state.Items.Count; i++)
            {
                ChainItem c = _state.Items[i];
                double[] raw = c.Raw;
                raw[ChainItem.Made] = stock.LifetimeIn(c.Item);
                PalletRule rule = _rules[i];
                raw[ChainItem.PalletProbe] = rule != null ? rule.Built * rule.BoxesPerPallet : 0;
                double delivered = 0, consumed = 0, unmet = 0;
                for (int kO = 0; kO < _outposts.Outposts.Count; kO++)
                {
                    Outpost o = _outposts.Outposts[kO];
                    OutpostUpkeepLine line = o.LineOf(c.Item);
                    if (line == null) continue;
                    delivered += o.Stock.LifetimeIn(c.Item);
                    consumed += line.Consumed;
                    unmet += line.Unmet;
                }

                raw[ChainItem.Delivered] = delivered;
                raw[ChainItem.Consumed] = consumed;
                raw[ChainItem.Unmet] = unmet;
            }
        }

        private void Account()
        {
            switch (_state.Readiness)
            {
                case LogisticsReadiness.Red:
                    _state.RedMinutes++;
                    Context.Counters.Increment(LogisticsCounters.ChainRedMinutes);
                    break;
                case LogisticsReadiness.Amber:
                    _state.AmberMinutes++;
                    Context.Counters.Increment(LogisticsCounters.ChainAmberMinutes);
                    break;
                default:
                    _state.GreenMinutes++;
                    _state.DayGreen++;
                    break;
            }

            _state.DayMinutesRun++;
            if (_state.Readiness > _state.DayWorst) _state.DayWorst = _state.Readiness;
        }

        private void Sample()
        {
            int slot = _state.Samples % SupplyChainState.HourlySlots;
            for (int kC = 0; kC < _state.Items.Count; kC++)
            {
                ChainItem c = _state.Items[kC];
                Array.Copy(c.Raw, 0, c.Hourly, slot * ChainItem.Probes, ChainItem.Probes);
            }
            _state.Samples++;
            _state.Touch();
        }

        /// <summary>Muestra horaria más antigua dentro de las últimas 24 h: número de muestra (minuto = número × 60).</summary>
        internal static int OldestSample(long minute, int samples)
        {
            int newest = samples - 1;
            int oldest = Math.Max(0, samples - SupplyChainState.HourlySlots);
            long since = minute - SupplyChainState.DayMinutes;
            if (since > 0) oldest = Math.Max(oldest, (int)Math.Min(newest, (since + 59) / 60));
            return Math.Max(0, Math.Min(oldest, Math.Max(0, newest)));
        }

        internal void Analyze(double factor, bool announce)
        {
            int oldest = OldestSample(_state.Minute, _state.Samples);
            long window = _state.Minute - oldest * 60L;
            int slot = oldest % SupplyChainState.HourlySlots;
            Stockpile stock = _economy.Base;
            for (int kC = 0; kC < _state.Items.Count; kC++)
            {
                ChainItem c = _state.Items[kC];
                c.WindowMinutes = Math.Max(0, window);
                double scale = window >= 60 ? 1440.0 / window : 0;
                int b = slot * ChainItem.Probes;
                c.MadePerDay = Math.Max(0, c.Raw[ChainItem.Made] - c.Hourly[b + ChainItem.Made]) * scale;
                c.PalletizedPerDay = Math.Max(0, c.Raw[ChainItem.PalletProbe] - c.Hourly[b + ChainItem.PalletProbe]) * scale;
                c.DeliveredPerDay = Math.Max(0, c.Raw[ChainItem.Delivered] - c.Hourly[b + ChainItem.Delivered]) * scale;
                c.ConsumedPerDay = Math.Max(0, c.Raw[ChainItem.Consumed] - c.Hourly[b + ChainItem.Consumed]) * scale;
                c.UnmetPerDay = Math.Max(0, c.Raw[ChainItem.Unmet] - c.Hourly[b + ChainItem.Unmet]) * scale;

                double demand = 0;
                double atOutposts = 0;
                bool charged = false;
                for (int kO = 0; kO < _outposts.Outposts.Count; kO++)
                {
                    Outpost o = _outposts.Outposts[kO];
                    OutpostUpkeepLine line = o.LineOf(c.Item);
                    if (line == null) continue;
                    atOutposts += o.Stock.Get(c.Item);
                    if (!line.Charged) continue;
                    charged = true;
                    demand += o.RateOf(line, factor);
                }

                c.Charged = charged;
                c.Demand = demand;
                c.AtOutposts = atOutposts;
                double loose = stock.Get(c.Item);
                c.AtBase = loose + (c.Palletized ? stock.Get(c.Pallet) * c.PerPallet : 0);
                c.AtDepots = DepotStock(c);
                c.InTransit = Transit(c);

                ChainStage weakest = ChainStage.Factory;
                double cover = c.Coverage(ChainStage.Factory);
                if (c.Palletized && c.Coverage(ChainStage.Dock) < cover - 1e-12)
                {
                    weakest = ChainStage.Dock;
                    cover = c.Coverage(ChainStage.Dock);
                }

                if (c.Coverage(ChainStage.Convoy) < cover - 1e-12)
                {
                    weakest = ChainStage.Convoy;
                    cover = c.Coverage(ChainStage.Convoy);
                }

                c.Weakest = weakest;
                double ahead = weakest == ChainStage.Factory ? c.Inventory : weakest == ChainStage.Dock ? c.Inventory - loose : c.InTransit + c.AtOutposts;
                double aheadDays = c.Demand > 1e-9 ? ahead / c.Demand : double.PositiveInfinity;
                c.Critical = window >= 60 && c.Demand > 1e-9 && cover < SupplyChainState.WeakCoverage && aheadDays < SupplyChainState.ForwardSafeDays;
            }

            Readiness(factor, announce);
        }

        private double DepotStock(ChainItem c)
        {
            if (_depots == null) return 0;
            double sum = 0;
            for (int kD = 0; kD < _depots.Depots.Count; kD++)
            {
                ForwardDepot d = _depots.Depots[kD];
                if (!d.Operational) continue;
                sum += d.Stock.Get(c.Item) + (c.Palletized ? d.Stock.Get(c.Pallet) * c.PerPallet : 0);
            }

            return sum;
        }

        private double Transit(ChainItem c)
        {
            double sum = 0;
            if (_convoys != null)
            {
                for (int kV = 0; kV < _convoys.Convoys.Count; kV++)
                {
                    Convoy v = _convoys.Convoys[kV];
                    if (v.Phase != ConvoyPhase.Outbound && v.Phase != ConvoyPhase.Unloading) continue;
                    if (v.Target == null || v.Target.Kind == Data.Definitions.RouteNodeKind.Base) continue;
                    sum += Aboard(v.Cargo, c);
                }
            }

            if (_air != null)
            {
                for (int kS = 0; kS < _air.Sorties.Count; kS++)
                {
                    AirSortie s = _air.Sorties[kS];
                    if (s.Phase != AirPhase.Outbound && s.Phase != AirPhase.OverTarget) continue;
                    sum += Aboard(s.Cargo, c);
                }
            }

            return sum;
        }

        private static double Aboard(List<ConvoyLoad> cargo, ChainItem c)
        {
            double sum = 0;
            for (int i = 0; i < cargo.Count; i++)
            {
                ConvoyLoad l = cargo[i];
                if (l.Item == c.Item) sum += l.Amount;
                else if (c.Palletized && l.Item == c.Pallet) sum += l.Amount * c.PerPallet;
            }

            return sum;
        }

        private void Readiness(double factor, bool announce)
        {
            LogisticsReadiness current = _state.Readiness;
            double redDays = SupplyChainState.RedDays + (current == LogisticsReadiness.Red ? 0.25 : 0);
            double amberDays = OutpostState.RecoverDays + (current >= LogisticsReadiness.Amber ? 0.25 : 0);
            Outpost worst = null;
            double worstDays = double.PositiveInfinity;
            Outpost dry = null;
            OutpostUpkeepLine dryLine = null;
            int isolated = 0;
            string isolatedName = string.Empty;
            for (int kO = 0; kO < _outposts.Outposts.Count; kO++)
            {
                Outpost o = _outposts.Outposts[kO];
                if (o.Lines.Count == 0) continue;
                double days = o.Autonomy(factor);
                if (worst == null || days < worstDays - 1e-12)
                {
                    worst = o;
                    worstDays = days;
                }

                if (dry == null)
                {
                    for (int kLine = 0; kLine < o.Lines.Count; kLine++)
                    {
                        OutpostUpkeepLine line = o.Lines[kLine];
                        if (!line.Dry) continue;
                        dry = o;
                        dryLine = line;
                        break;
                    }
                }

                OutpostLink link = _network != null ? _network.Outpost(o.Node) : null;
                if (link != null && link.Isolated)
                {
                    if (isolated == 0) isolatedName = o.Callsign;
                    isolated++;
                }
            }

            _state.WorstOutpost = worst != null ? worst.Callsign : string.Empty;
            _state.WorstDays = worst != null && !double.IsInfinity(worstDays) ? worstDays : 0;
            _state.Isolated = isolated;
            ChainItem critical = _state.CriticalItem;
            LogisticsReadiness next;
            TextComposer why = _why.Begin();
            if (dry != null)
            {
                next = LogisticsReadiness.Red;
                why.Add(dry.Callsign).Add(" DESABASTECIDO DE ").Add(_state.Catalog.Items[dryLine.Item].Name);
            }
            else if (worst != null && worstDays < redDays)
            {
                next = LogisticsReadiness.Red;
                OutpostSystem.AddDays(why.Add(worst.Callsign).Add(" CON "), worstDays).Add(" DE AUTONOMÍA");
            }
            else if (worst != null && worstDays < amberDays)
            {
                next = LogisticsReadiness.Amber;
                OutpostSystem.AddDays(why.Add(worst.Callsign).Add(" CON "), worstDays).Add(" DE AUTONOMÍA");
            }
            else if (critical != null)
            {
                next = LogisticsReadiness.Amber;
                AddWeakText(why.Add("ESLABÓN CRÍTICO: "), critical);
            }
            else if (isolated > 0)
            {
                next = LogisticsReadiness.Amber;
                if (isolated == 1) why.Add(isolatedName).Add(" SIN RUTA TERRESTRE");
                else why.Add(isolated).Add(" PUESTOS SIN RUTA TERRESTRE");
            }
            else
            {
                next = LogisticsReadiness.Green;
                if (worst != null) OutpostSystem.AddDays(why.Add("AUTONOMÍA MÍNIMA "), worstDays).Add(" (").Add(worst.Callsign).Add("); CADENA CUBIERTA");
                else why.Add("CADENA CUBIERTA");
            }

            bool changed = next != current;
            _state.Readiness = next;
            _state.ReadinessText = why.Text(_state.ReadinessText);
            _state.Touch();
            if (!changed || !announce) return;
            Context.Counters.Increment(LogisticsCounters.ChainAlerts);
            Precedence p = next > current ? (next == LogisticsReadiness.Red ? Precedence.Immediate : Precedence.Priority) : Precedence.Routine;
            Report(LogChannel.Logistics, p, "ESTADO LOGÍSTICO " + SupplyChainState.Label(next) + " (ANTES " + SupplyChainState.Label(current) + "): " + _state.ReadinessText);
        }

        /// <summary>"MUELLE (CAJAS 7.62MM AL 72 %)".</summary>
        public static string WeakText(ChainItem c)
            => SupplyChainState.Label(c.Weakest) + " (" + c.Label + " AL " + Percent(c.Coverage(c.Weakest)) + ")";

        /// <summary>El mismo texto que <see cref="WeakText"/>, compuesto en <paramref name="into"/> sin crear cadenas.</summary>
        public static TextComposer AddWeakText(TextComposer into, ChainItem c)
            => into.Add(SupplyChainState.Label(c.Weakest)).Add(" (").Add(c.Label).Add(" AL ").Add(Pct(c.Coverage(c.Weakest)), "0").Add(" %").Add(')');

        private void OpenDay()
        {
            _state.DayGreen = 0;
            _state.DayMinutesRun = 0;
            _state.DayWorst = _state.Readiness;
            _state.DayConvoys = _convoys != null ? _convoys.TotalCompleted : 0;
            _state.DayBreakdowns = _convoys != null ? _convoys.TotalBreakdowns : 0;
            _state.DayAmbushes = _convoys != null ? _convoys.TotalAmbushes : 0;
            _state.DayKg = _convoys != null ? _convoys.TotalKg : 0;
            _state.DayLostKg = _convoys != null ? _convoys.TotalLostKg : 0;
            _state.DayAirlifts = _air != null ? _air.TotalSorties : 0;
            for (int kC = 0; kC < _state.Items.Count; kC++)
            {
                ChainItem c = _state.Items[kC];
                Array.Copy(c.Raw, c.DayStart, ChainItem.Probes);
            }
        }

        private DailyLogisticsReport Daily(bool immediate)
        {
            var lines = new List<DailyItemLine>(_state.Items.Count);
            for (int kC = 0; kC < _state.Items.Count; kC++)
            {
                ChainItem c = _state.Items[kC];
                lines.Add(new DailyItemLine(c.Item, c.Label, Delta(c, ChainItem.Made), Delta(c, ChainItem.PalletProbe), Delta(c, ChainItem.Delivered),
                    Delta(c, ChainItem.Consumed), Delta(c, ChainItem.Unmet)));
            }

            int convoys = _convoys != null ? Math.Max(0, _convoys.TotalCompleted - _state.DayConvoys) : 0;
            int breakdowns = _convoys != null ? Math.Max(0, _convoys.TotalBreakdowns - _state.DayBreakdowns) : 0;
            int ambushes = _convoys != null ? Math.Max(0, _convoys.TotalAmbushes - _state.DayAmbushes) : 0;
            double kg = _convoys != null ? Math.Max(0, _convoys.TotalKg - _state.DayKg) : 0;
            double lostKg = _convoys != null ? Math.Max(0, _convoys.TotalLostKg - _state.DayLostKg) : 0;
            int air = _air != null ? Math.Max(0, _air.TotalSorties - _state.DayAirlifts) : 0;
            LogisticsReadiness worst = _state.DayWorst > _state.Readiness ? _state.DayWorst : _state.Readiness;
            double green = _state.DayMinutesRun > 0 ? (double)_state.DayGreen / _state.DayMinutesRun : (_state.Readiness == LogisticsReadiness.Green ? 1 : 0);
            ChainItem critical = _state.CriticalItem;
            string weak = critical != null ? WeakText(critical) : "NINGUNO";
            int day = immediate ? (int)(_state.Minute / SupplyChainState.DayMinutes) + 1 : (int)(_state.Minute / SupplyChainState.DayMinutes);
            string text = Compose(day, immediate, worst, green, convoys, breakdowns, ambushes, kg, lostKg, air, lines, weak);
            var report = new DailyLogisticsReport(day, _state.Minute, immediate, worst, green, convoys, breakdowns, ambushes, kg, lostKg, air, _state.WorstOutpost,
                _state.WorstDays, weak, lines, text);
            _state.AddReport(report);
            Context.Counters.Increment(LogisticsCounters.ChainReports);
            Report(LogChannel.Logistics, worst == LogisticsReadiness.Green ? Precedence.Routine : Precedence.Priority, text);
            if (!immediate) OpenDay();
            return report;
        }

        private static double Delta(ChainItem c, int probe) => Math.Max(0, c.Raw[probe] - c.DayStart[probe]);

        private string Compose(int day, bool immediate, LogisticsReadiness worst, double green, int convoys, int breakdowns, int ambushes, double kg, double lostKg,
            int air, List<DailyItemLine> lines, string weak)
        {
            var sb = new StringBuilder();
            sb.Append(immediate ? "PARTE LOGÍSTICO INMEDIATO (DÍA " + day + " EN CURSO)" : "PARTE LOGÍSTICO DIARIO N.º " + day);
            sb.Append(". ESTADO ").Append(SupplyChainState.Label(worst));
            sb.Append(" (VERDE ").Append(Percent(green)).Append(immediate ? " DEL DÍA EN CURSO" : " DEL DÍA").Append(")");
            sb.Append(". CONVOYES: ").Append(convoys).Append(convoys == 1 ? " CUMPLIDO" : " CUMPLIDOS").Append(", ").Append(ambushes)
                .Append(ambushes == 1 ? " EMBOSCADA" : " EMBOSCADAS").Append(", ").Append(breakdowns).Append(breakdowns == 1 ? " AVERÍA" : " AVERÍAS");
            sb.Append("; ").Append(Tons(kg)).Append(" ENTREGADAS");
            if (lostKg > 0.5) sb.Append(", ").Append(Tons(lostKg)).Append(" PERDIDAS");
            if (air > 0) sb.Append("; ").Append(air).Append(air == 1 ? " VUELO DE PUENTE AÉREO" : " VUELOS DE PUENTE AÉREO");
            for (int i = 0; i < lines.Count; i++)
            {
                DailyItemLine l = lines[i];
                ChainItem c = _state.Items[i];
                sb.Append(". ").Append(l.Label).Append(": ENTRADAS ").Append(Amount(c, l.Made));
                if (c.Palletized) sb.Append(" · PALETIZADO ").Append(Amount(c, l.Palletized));
                sb.Append(" · ENTREGADO ").Append(Amount(c, l.Delivered)).Append(" · CONSUMO ").Append(Amount(c, l.Consumed));
                if (l.Unmet > 1e-6) sb.Append(" · DESATENDIDO ").Append(Amount(c, l.Unmet));
                if (!c.Charged) sb.Append(" (A CARGO DEL ALTO MANDO)");
            }

            if (_state.WorstOutpost.Length > 0) sb.Append(". PUESTO MÁS COMPROMETIDO: ").Append(_state.WorstOutpost).Append(" (").Append(OutpostSystem.Days(_state.WorstDays)).Append(")");
            sb.Append(". ESLABÓN CRÍTICO: ").Append(weak);
            return sb.ToString();
        }

        /// <summary>Cantidad de un artículo de la cadena ("240 CAJAS 7.62MM", "1200 L").</summary>
        public static string Amount(GameCatalog catalog, ChainItem c, double amount)
        {
            if (c.Liquid) return Math.Max(0, amount).ToString("0", CultureInfo.InvariantCulture) + " L";
            return Math.Max(0, amount).ToString(c.Discrete ? "0" : "0.#", CultureInfo.InvariantCulture);
        }

        private string Amount(ChainItem c, double amount) => Amount(_state.Catalog, c, amount);

        /// <summary>La misma cantidad que <see cref="Amount"/>, compuesta en <paramref name="into"/> (0.0.91).</summary>
        public static TextComposer AddAmount(TextComposer into, ChainItem c, double amount)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            if (c.Liquid) return into.Add(Math.Max(0, amount), "0").Add(" L");
            return into.Add(Math.Max(0, amount), c.Discrete ? "0" : "0.#");
        }

        public static string Percent(double v) => Pct(v).ToString("0", CultureInfo.InvariantCulture) + " %";

        /// <summary>El mismo porcentaje que <see cref="Percent"/>, compuesto en <paramref name="into"/> (0.0.91).</summary>
        public static TextComposer AddPercent(TextComposer into, double v)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            return into.Add(Pct(v), "0").Add(" %");
        }

        /// <summary>La cifra de <see cref="Percent"/>: cobertura redondeada, entre 0 y 999.</summary>
        private static double Pct(double v) => Math.Round(Math.Max(0, Math.Min(9.99, v)) * 100);

        public static string Tons(double kg) => (Math.Max(0, kg) / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " T";
    }
}
