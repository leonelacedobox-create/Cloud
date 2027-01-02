using System.Collections.Generic;
using System.Globalization;
using Retaguardia.Core.Events;
using Retaguardia.Core.Logging;
using Retaguardia.Core.Numerics;
using Retaguardia.Core.Systems;
using Retaguardia.Data.Items;

namespace Retaguardia.Economy.Storage
{
    /// <summary>
    /// Vigilancia de ocupación cada segundo: depósitos y artículos al 80 % y al 100 % (con
    /// histéresis para no repetir partes), con parte de radio y <see cref="StorageThresholdCrossed"/>.
    /// </summary>
    public sealed class StorageMonitorSystem : SimulationSystemBase
    {
        public const string SystemId = "eco.storage.monitor";

        private StorageState _state;

        public override string Id => SystemId;

        public override string DisplayName => "VIGILANCIA DE ALMACENES";

        public override SimulationPhase Phase => SimulationPhase.Reporting;

        public override int Order => 10;

        protected override string Callsign => EconomySystem.QuartermasterCallsign;

        protected override void OnInitialize()
        {
            _state = Context.Services.Get<StorageState>();
            Scan(false);
        }

        public override void Tick(in TickContext tick)
        {
            if (tick.Tick % Context.Clock.TicksPerSecond != 0) return;
            Scan(true);
        }

        /// <summary>Evalúa todos los niveles; sin informar, solo los sincroniza (inicio de campaña).</summary>
        public void Scan(bool report)
        {
            // Bucles por índice: sin enumeradores en montículo (se ejecuta cada segundo).
            IReadOnlyList<StorageLayout> layouts = _state.Layouts;
            for (int l = 0; l < layouts.Count; l++)
            {
                StorageLayout layout = layouts[l];
                IReadOnlyList<Facility> facilities = layout.Facilities;
                for (int fi = 0; fi < facilities.Count; fi++)
                {
                    Facility f = facilities[fi];
                    if (f.Unlimited) continue;
                    string key = StorageState.FacilityKey(f);
                    FillAlert before = _state.AlertOf(key);
                    double fill = f.Fill;
                    FillAlert after = StorageState.Next(before, fill);
                    if (after != before)
                    {
                        _state.SetAlert(key, after);
                        if (report) ReportFacility(f, before, after, fill);
                    }

                    // Zona común (0.0.19): solo se vigila con secciones; al suprimirlas se limpia sin parte.
                    string common = f.CommonAlertKey;
                    FillAlert commonBefore = _state.AlertOf(common);
                    if (!f.HasSections)
                    {
                        if (commonBefore != FillAlert.Clear) _state.SetAlert(common, FillAlert.Clear);
                        continue;
                    }

                    double commonFill = f.CommonFill;
                    FillAlert commonAfter = StorageState.Next(commonBefore, commonFill);
                    if (commonAfter == commonBefore) continue;
                    _state.SetAlert(common, commonAfter);
                    if (report) ReportCommon(f, commonBefore, commonAfter, commonFill);
                }

                Stockpile stock = layout.Stock;
                ItemCatalog catalog = stock.Catalog;
                for (int i = 0; i < catalog.Count; i++)
                {
                    var item = new ItemId(i);
                    double ceiling = stock.Ceiling(item);
                    if (ceiling <= 0 || ceiling >= 1e100) continue;
                    string key = StorageState.ItemKey(stock, item);
                    FillAlert before = _state.AlertOf(key);
                    double fill = stock.Get(item) / ceiling;
                    FillAlert after = StorageState.Next(before, fill);
                    if (after == before) continue;
                    _state.SetAlert(key, after);
                    if (report) ReportItem(stock, item, before, after, fill);
                }
            }
        }

        private void ReportFacility(Facility f, FillAlert before, FillAlert after, double fill)
        {
            bool rising = after > before;
            Context.Events.Publish(new StorageThresholdCrossed(f.Stock.LocationId, f.Id, fill, Threshold(rising ? after : before), rising));
            string amounts = "(" + NumberFormatter.Format(f.Used) + "/" + NumberFormatter.Format(f.Capacity) + " " + f.Definition.MeasureUnit + ")";
            if (after == FillAlert.Full)
            {
                Report(LogChannel.Logistics, Precedence.Priority, f.Name + " COMPLETO " + amounts + ". SOLO ADMITE SALIDAS");
            }
            else if (after == FillAlert.Warning && rising)
            {
                Report(LogChannel.Logistics, Precedence.Routine, f.Name + " AL " + Percent(fill) + " " + amounts + ". PRIORIDAD BAJA EN ESPERA");
            }
            else if (after == FillAlert.Clear)
            {
                Report(LogChannel.Logistics, Precedence.Routine, f.Name + " POR DEBAJO DEL 75 % " + amounts + ". ENTRADAS NORMALIZADAS");
            }
        }

        private void ReportCommon(Facility f, FillAlert before, FillAlert after, double fill)
        {
            bool rising = after > before;
            string amounts = "(" + NumberFormatter.Format(f.CommonUsed) + "/" + NumberFormatter.Format(f.CommonCapacity) + " " + f.Definition.MeasureUnit + ")";
            if (after == FillAlert.Full)
            {
                Report(LogChannel.Logistics, Precedence.Priority, "ZONA COMÚN DE " + f.Name + " COMPLETA " + amounts + ". LOS ARTÍCULOS SIN SECCIÓN SOLO ADMITEN SALIDAS");
            }
            else if (after == FillAlert.Warning && rising)
            {
                Report(LogChannel.Logistics, Precedence.Routine, "ZONA COMÚN DE " + f.Name + " AL " + Percent(fill) + " " + amounts);
            }
            else if (after == FillAlert.Clear)
            {
                Report(LogChannel.Logistics, Precedence.Routine, "ZONA COMÚN DE " + f.Name + " POR DEBAJO DEL 75 % " + amounts + ". ENTRADAS NORMALIZADAS");
            }
        }

        private void ReportItem(Stockpile stock, ItemId item, FillAlert before, FillAlert after, double fill)
        {
            bool rising = after > before;
            string key = stock.Catalog.KeyOf(item);
            Context.Events.Publish(new StorageThresholdCrossed(stock.LocationId, key, fill, Threshold(rising ? after : before), rising));
            if (!rising) return;
            ItemDefinition def = stock.Catalog[item];
            string unit = def.Unit.Length > 0 ? " " + def.Unit.ToUpperInvariant() : string.Empty;
            string what = stock.HasLimit(item) && stock.Limit(item) < stock.Capacity(item) ? "DE SU LÍMITE DE EXISTENCIAS" : "DE SU CAPACIDAD";
            string amounts = "(" + NumberFormatter.Format(stock.Get(item)) + "/" + NumberFormatter.Format(stock.Ceiling(item)) + unit + ")";
            if (after == FillAlert.Full)
            {
                Report(LogChannel.Logistics, Precedence.Priority, def.Name + " AL 100 % " + what + " " + amounts + " EN " + stock.DisplayName + ". NUEVAS ENTRADAS DETENIDAS O PERDIDAS");
            }
            else
            {
                Report(LogChannel.Logistics, Precedence.Routine, def.Name + " AL " + Percent(fill) + " " + what + " " + amounts + " EN " + stock.DisplayName);
            }
        }

        private static double Threshold(FillAlert level) => level == FillAlert.Full ? 1.0 : StorageState.WarningThreshold;

        private static string Percent(double fill) => (fill * 100).ToString("0", CultureInfo.InvariantCulture) + " %";
    }
}
