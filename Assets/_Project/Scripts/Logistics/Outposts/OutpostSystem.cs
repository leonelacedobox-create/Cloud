using System;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Text;
using Retaguardia.Data;
using Retaguardia.Data.Definitions;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Logistics.Convoys;
using Retaguardia.Logistics.Fleet;

namespace Retaguardia.Logistics.Outposts
{
    /// <summary>
    /// Sostenimiento de los puestos avanzados (0.0.33). Con el centro de convoyes en servicio, cada
    /// minuto cada puesto consume de su depósito el sostenimiento de catálogo por el factor
    /// <c>log.upkeep</c>: las cajas y los repuestos por unidades enteras, el combustible en continuo.
    /// La primera vez el Alto Mando entrega 3 días de sostenimiento. Avisa con prioridad cuando un
    /// artículo queda para menos de un día y cuando se agota (demanda desatendida), y da parte de
    /// la reposición y cada 12 h de la autonomía de los puestos. Desde 0.0.40 el combustible solo
    /// corre a cargo de Base Central con gasóleo propio autorizado (refinería y cisterna): hasta
    /// entonces lo repone el Alto Mando y el puesto no lo consume de su depósito.
    /// </summary>
    public sealed class OutpostSystem : SimulationSystemBase
    {
        public const string SystemId = "log.outposts";

        private OutpostState _state;
        private FleetState _fleet;

        public override string Id => SystemId;

        public override string DisplayName => "SOSTENIMIENTO DE PUESTOS";

        public override SimulationPhase Phase => SimulationPhase.Logistics;

        public override int Order => 9;

        protected override string Callsign => OutpostState.Callsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<OutpostState>();
            Context.Services.TryGet(out _fleet);
            ISectorExpenditure expenditure;
            if (Context.Services.TryGet(out expenditure)) _state.Expenditure = expenditure;
            _state.Counters = Context.Counters;
        }

        /// <summary>Factor de consumo vigente (modificador <c>log.upkeep</c>).</summary>
        public static double Factor(SimulationContext context) => Math.Max(0, context.Modifiers.Factor(StatKeys.OutpostUpkeep));

        /// <summary>El sostenimiento corre: centro de convoyes en servicio.</summary>
        public static bool IsActive(SimulationContext context)
        {
            FleetState fleet;
            return context.Services.TryGet(out fleet) && ConvoySystem.IsUnlocked(context, fleet);
        }

        public override void Tick(in TickContext tick)
        {
            if (!_state.HasUpkeep) return;
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            if (_fleet == null || !ConvoySystem.IsUnlocked(Context, _fleet)) return;
            double factor = Factor(Context);
            _state.Minute++;
            bool own = FleetSystem.OwnFuel(Context);
            if (own != _state.FuelCharged) ChargeFuel(own, factor);
            if (!_state.Initialized) Endow(factor);
            if (!_state.CombatSeeded && factor > 0 && _state.Expenditure != null && _state.Expenditure.ExpenditureActive) SeedCombat();

            for (int i = 0; i < _state.Outposts.Count; i++) if (!_state.Outposts[i].Fallen) Consume(_state.Outposts[i], factor);
            if (_state.Minute % OutpostState.ReportMinutes == 0) PeriodicReport(factor);
        }

        /// <summary>
        /// Con el enlace con las guarniciones el Alto Mando entrega a los puestos la munición de las armas
        /// de dotación que no figura en su sostenimiento: tres días al gasto previsto de la guarnición.
        /// </summary>
        private void SeedCombat()
        {
            _state.CombatSeeded = true;
            _state.Touch();
            var sb = new StringBuilder();
            for (int i = 0; i < _state.Outposts.Count; i++)
            {
                Outpost o = _state.Outposts[i];
                int before = sb.Length;
                for (int k = 0; k < o.Lines.Count; k++)
                {
                    OutpostUpkeepLine line = o.Lines[k];
                    if (!line.CombatOnly) continue;
                    double amount = Math.Ceiling(line.CombatPerDay * OutpostState.InitialDays - 1e-9);
                    if (amount <= 0) continue;
                    o.Stock.Add(line.Item, amount);
                    sb.Append(sb.Length > before ? ", " : sb.Length > 0 ? "; " + o.Callsign + " " : o.Callsign + " ").Append(Amount(_state.Catalog, line, amount));
                }
            }

            if (sb.Length == 0) return;
            Report(LogChannel.Logistics, Precedence.Routine, "ENLACE CON LAS GUARNICIONES: LAS ESCUADRAS RETIRAN DE LOS PUESTOS LA MUNICIÓN QUE DISPARAN. EL ALTO MANDO ENTREGA LA DE LAS ARMAS DE DOTACIÓN"
                + " SIN SOSTENIMIENTO ASIGNADO, " + Days(OutpostState.InitialDays) + " AL GASTO PREVISTO: " + sb + ". SU REPOSICIÓN CORRE A CARGO DE BASE CENTRAL");
        }

        private void Endow(double factor)
        {
            _state.Initialized = true;
            _state.Touch();
            var sb = new StringBuilder();
            for (int i = 0; i < _state.Outposts.Count; i++)
            {
                Outpost o = _state.Outposts[i];
                if (o.Lines.Count == 0) continue;
                for (int k = 0; k < o.Lines.Count; k++)
                {
                    OutpostUpkeepLine line = o.Lines[k];
                    double amount = o.RateOf(line, factor) * OutpostState.InitialDays;
                    if (line.Discrete) amount = Math.Floor(amount + 1e-9);
                    if (amount > 0) o.Stock.Add(line.Item, amount);
                }

                if (sb.Length > 0) sb.Append(", ");
                sb.Append(o.Callsign).Append(' ').Append(DailyText(_state.Catalog, o, factor));
            }

            Report(LogChannel.Logistics, Precedence.Routine, "EL ALTO MANDO ENTREGA LOS PUESTOS AVANZADOS CON " + Days(OutpostState.InitialDays)
                + " DE SOSTENIMIENTO. CONSUMO DIARIO: " + sb + ". MANTENGA LOS PUESTOS ABASTECIDOS POR CONVOY");
        }

        /// <summary>
        /// Con la refinería de gasóleo autorizada el combustible de los puestos pasa a cargo de Base
        /// Central: desde ese minuto lo consumen de su depósito y hay que llevarlo en cisterna.
        /// </summary>
        private void ChargeFuel(bool charged, double factor)
        {
            _state.SetFuelCharged(charged);
            if (!charged || !_state.Initialized) return;
            var sb = new StringBuilder();
            for (int i = 0; i < _state.Outposts.Count; i++)
            {
                Outpost o = _state.Outposts[i];
                for (int k = 0; k < o.Lines.Count; k++)
                {
                    OutpostUpkeepLine line = o.Lines[k];
                    if (!line.Fuel) continue;
                    if (sb.Length > 0) sb.Append(", ");
                    sb.Append(o.Callsign).Append(' ').Append(Days(o.DaysOf(line, factor)));
                }
            }

            if (sb.Length == 0) return;
            Report(LogChannel.Logistics, Precedence.Priority, "GASÓLEO PROPIO AUTORIZADO: EL ALTO MANDO DEJA DE REPONER EL COMBUSTIBLE DE LOS PUESTOS. DESDE AHORA CORRE A CARGO DE BASE CENTRAL"
                + " Y SE ABASTECE EN CISTERNA. AUTONOMÍA EN COMBUSTIBLE: " + sb);
        }

        private void Consume(Outpost o, double factor)
        {
            bool dryMinute = false;
            for (int k = 0; k < o.Lines.Count; k++)
            {
                OutpostUpkeepLine line = o.Lines[k];
                if (!line.Charged) continue;
                double demand = line.PerDay * factor / 1440.0;
                if (line.Credit > 0)
                {
                    // Cajas que ya retiraron las escuadras a cuenta de la asignación (0.0.45).
                    double offset = Math.Min(line.Credit, demand);
                    line.Credit -= offset;
                    demand -= offset;
                }

                double want;
                if (line.Discrete)
                {
                    line.Pending += demand;
                    want = Math.Floor(line.Pending + 1e-9);
                    line.Pending = Math.Max(0, line.Pending - want);
                }
                else
                {
                    want = demand;
                }

                double got = want > 0 ? o.Stock.Remove(line.Item, want) : 0;
                double unmet = Math.Max(0, want - got);
                bool shortDraw = line.ShortDraw > 0;
                if (shortDraw)
                {
                    // Cajas que las escuadras no encontraron (ya asentadas como desatendidas por el puesto).
                    dryMinute = true;
                    line.ShortDraw = 0;
                }

                if (got > 0)
                {
                    line.Consumed += got;
                    Account(line, got);
                }

                if (unmet > 1e-9)
                {
                    line.Unmet += unmet;
                    dryMinute = true;
                    Context.Counters.Add(LogisticsCounters.OutpostUnmet, unmet);
                }

                Alerts(o, line, factor, unmet > 1e-9 || shortDraw);
            }

            if (dryMinute) _state.DryDays += 1.0 / 1440.0;
        }

        private void Account(OutpostUpkeepLine line, double got)
        {
            ItemDefinition def = _state.Catalog.Items[line.Item];
            if (def.StorageClass == StorageClass.Fuel)
            {
                _state.TotalLiters += got;
                Context.Counters.Add(LogisticsCounters.OutpostFuel, got);
            }
            else if (def.Category == ItemCategory.Parts)
            {
                _state.TotalParts += got;
            }
            else
            {
                _state.TotalBoxes += got;
                Context.Counters.Add(LogisticsCounters.OutpostBoxes, got);
            }
        }

        private void Alerts(Outpost o, OutpostUpkeepLine line, double factor, bool unmet)
        {
            GameCatalog catalog = _state.Catalog;
            double stock = o.Stock.Get(line.Item);
            double days = o.DaysOf(line, factor);
            if (unmet && !line.Dry)
            {
                line.Dry = true;
                line.Low = true;
                _state.Touch();
                Report(LogChannel.Logistics, Precedence.Priority, "PUESTO " + o.Callsign + " (" + o.Sector.Name + ") AGOTA " + catalog.Items[line.Item].Name
                    + ": CONSUMO DE " + Amount(catalog, line, o.RateOf(line, factor)) + " POR DÍA DESATENDIDO. DESPACHE CONVOY DE INMEDIATO");
                return;
            }

            if (line.Dry && stock >= Math.Max(1, o.RateOf(line, factor) / 1440.0))
            {
                line.Dry = false;
                line.Low = days < OutpostState.RecoverDays;
                _state.Touch();
                Report(LogChannel.Logistics, Precedence.Routine, "PUESTO " + o.Callsign + " REPUESTO: " + Amount(catalog, line, stock) + ", " + Days(days) + " DE CONSUMO");
                return;
            }

            if (!line.Low && !line.Dry && days < OutpostState.LowDays)
            {
                line.Low = true;
                _state.Touch();
                Report(LogChannel.Logistics, Precedence.Priority, "PUESTO " + o.Callsign + " (" + o.Sector.Name + ") CON " + Amount(catalog, line, stock)
                    + ": MENOS DE " + Days(OutpostState.LowDays) + " AL CONSUMO DE " + Amount(catalog, line, o.RateOf(line, factor)) + " POR DÍA");
                return;
            }

            if (line.Low && !line.Dry && days >= OutpostState.RecoverDays)
            {
                line.Low = false;
                _state.Touch();
            }
        }

        private void PeriodicReport(double factor)
        {
            var sb = new StringBuilder("PARTE DE SOSTENIMIENTO DE PUESTOS: ");
            var risk = new StringBuilder();
            bool alarm = false;
            bool first = true;
            for (int i = 0; i < _state.Outposts.Count; i++)
            {
                Outpost o = _state.Outposts[i];
                OutpostUpkeepLine critical = o.Critical(factor);
                if (critical == null) continue;
                double days = o.DaysOf(critical, factor);
                sb.Append(first ? string.Empty : ", ").Append(o.Callsign).Append(' ').Append(Days(days))
                    .Append(" (").Append(_state.Catalog.Items[critical.Item].Name).Append(')');
                first = false;
                if (days >= OutpostState.LowDays) continue;
                alarm = true;
                risk.Append(risk.Length > 0 ? ", " : string.Empty).Append(o.Callsign);
            }

            if (risk.Length > 0) sb.Append(". BAJO MÍNIMO: ").Append(risk);
            sb.Append(". CONSUMIDO EN CAMPAÑA: ").Append(Count(_state.TotalBoxes)).Append(" CAJAS, ").Append(FleetSystem.L(_state.TotalLiters)).Append(" L, ")
                .Append(Count(_state.TotalParts)).Append(" LOTES DE REPUESTOS");
            Report(LogChannel.Logistics, alarm ? Precedence.Priority : Precedence.Routine, sb.ToString());
        }

        /// <summary>"48 CAJAS 7.62MM · 300 L · 2 LOTES DE REPUESTOS": consumo diario del puesto.</summary>
        public static string DailyText(GameCatalog catalog, Outpost o, double factor)
        {
            var sb = new StringBuilder();
            for (int k = 0; k < o.Lines.Count; k++)
            {
                double rate = o.RateOf(o.Lines[k], factor);
                if (o.Lines[k].CombatOnly && rate <= 1e-9) continue;
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(Amount(catalog, o.Lines[k], rate));
            }

            return sb.ToString();
        }

        /// <summary>"40 CAJAS 7.62MM", "1200 L": cantidad de un artículo de sostenimiento (las cajas por unidades enteras).</summary>
        public static string Amount(GameCatalog catalog, OutpostUpkeepLine line, double amount)
            => ConvoyPlanner.AmountText(catalog, line.Item, line.Discrete ? Math.Floor(amount + 1e-9) : amount);

        /// <summary>El mismo texto que <see cref="DailyText"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.89).</summary>
        public static TextComposer AddDailyText(TextComposer into, GameCatalog catalog, Outpost o, double factor)
        {
            bool first = true;
            for (int k = 0; k < o.Lines.Count; k++)
            {
                double rate = o.RateOf(o.Lines[k], factor);
                if (o.Lines[k].CombatOnly && rate <= 1e-9) continue;
                if (!first) into.Add(" · ");
                AddAmount(into, catalog, o.Lines[k], rate);
                first = false;
            }

            return into;
        }

        /// <summary>El mismo texto que <see cref="Amount"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.89).</summary>
        public static TextComposer AddAmount(TextComposer into, GameCatalog catalog, OutpostUpkeepLine line, double amount)
            => ConvoyPlanner.AddAmountText(into, catalog, line.Item, line.Discrete ? Math.Floor(amount + 1e-9) : amount);

        /// <summary>"2.5 DÍAS", "1 DÍA", "MÁS DE 99 DÍAS".</summary>
        public static string Days(double days)
        {
            if (double.IsInfinity(days) || days > 99) return "MÁS DE 99 DÍAS";
            double d = Math.Max(0, days);
            string text = d.ToString(d < 10 ? "0.#" : "0", CultureInfo.InvariantCulture);
            return text + (text == "1" ? " DÍA" : " DÍAS");
        }

        /// <summary>El mismo texto que <see cref="Days"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.89).</summary>
        public static TextComposer AddDays(TextComposer into, double days)
        {
            if (double.IsInfinity(days) || days > 99) return into.Add("MÁS DE 99 DÍAS");
            double d = Math.Max(0, days);
            int start = into.Length;
            into.Add(d, d < 10 ? "0.#" : "0");
            bool one = into.Length == start + 1 && into[start] == '1';
            return into.Add(one ? " DÍA" : " DÍAS");
        }

        private static string Count(double n) => Math.Max(0, n).ToString("0", CultureInfo.InvariantCulture);
    }
}
