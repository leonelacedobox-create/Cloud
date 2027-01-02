using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;
using Retaguardia.Data.Definitions;
using Retaguardia.Logistics.Map;
using Retaguardia.Logistics.Routes;

namespace Retaguardia.Logistics.Radio
{
    /// <summary>
    /// Cálculos de la red de radio de tránsito (0.0.39) sin estado propio: señal en un punto del plano,
    /// cobertura de cada ruta y de la red abierta, rutas que cubre un repetidor y textos de hora.
    /// La señal de un emplazamiento en servicio es 1 − d/alcance, con el alcance reducido por la sombra
    /// de radio de la ruta en que está la unidad y multiplicado por <c>log.radio.range</c>; la de un
    /// punto es la mejor de todas. Positiva: dentro de cobertura; bajo 0.2: señal débil.
    /// </summary>
    public static class TransitRadio
    {
        /// <summary>Muestras por km al medir la cobertura de una ruta.</summary>
        private const double SamplesPerKm = 1;

        public static bool IsUnlocked(SimulationContext context)
        {
            IUnlockQuery unlocks;
            return RouteNetworkSystem.IsUnlocked(context) && context.Services.TryGet(out unlocks) && unlocks.IsUnlocked(TransitRadioState.Unlock);
        }

        /// <summary>Multiplicador de alcance de toda la red (<c>log.radio.range</c>, al menos 0.1).</summary>
        public static double RangeFactor(SimulationContext context) => Math.Max(0.1, context.Modifiers.Apply(StatKeys.RadioRange, 1.0));

        /// <summary>Partes que la red cursa a la vez (<c>log.radio.operators</c>, al menos 1).</summary>
        public static int Operators(SimulationContext context) => Math.Max(1, (int)Math.Floor(context.Modifiers.Apply(StatKeys.RadioOperators, 1.0) + 1e-9));

        /// <summary>Secciones de transmisiones (<c>log.radio.crews</c>, al menos 1).</summary>
        public static int Crews(SimulationContext context) => Math.Max(1, (int)Math.Floor(context.Modifiers.Apply(StatKeys.RadioCrews, 1.0) + 1e-9));

        /// <summary>Reducción del contacto para las unidades avisadas (<c>log.radio.warning</c>).</summary>
        public static double Warning(SimulationContext context) =>
            Math.Max(0, Math.Min(TransitRadioState.MaxWarning, context.Modifiers.Apply(StatKeys.RadioWarning, TransitRadioState.WarningBase)));

        public static MapPoint PointOf(RadioSiteDefinition site) => new MapPoint(site.X, site.Y);

        /// <summary>Alcance efectivo de un emplazamiento sobre una ruta (sin ruta: en un nodo o en campo abierto).</summary>
        public static double Range(RadioSiteDefinition site, double rangeFactor, RouteDefinition route)
        {
            double shadow = route != null ? Math.Max(0, Math.Min(0.95, route.RadioShadow)) : 0;
            return site.RangeKm * rangeFactor * (1 - shadow);
        }

        /// <summary>Señal en un punto (−∞ sin emplazamientos en servicio).</summary>
        public static double Signal(IReadOnlyList<RadioSiteState> sites, double rangeFactor, MapPoint point, RouteDefinition route) =>
            Signal(sites, rangeFactor, point, route, null);

        /// <summary>Señal con el emplazamiento <paramref name="toggle"/> en el estado contrario al que tiene (supuestos del panel, sin tocar el estado).</summary>
        public static double Signal(IReadOnlyList<RadioSiteState> sites, double rangeFactor, MapPoint point, RouteDefinition route, RadioSiteState toggle)
        {
            double best = double.NegativeInfinity;
            for (int i = 0; i < sites.Count; i++)
            {
                RadioSiteState s = sites[i];
                if (s == toggle ? s.Operational : !s.Operational) continue;
                double range = Range(s.Definition, rangeFactor, route);
                if (range <= 1e-9) continue;
                double dx = point.X - s.Definition.X;
                double dy = point.Y - s.Definition.Y;
                double signal = 1 - Math.Sqrt(dx * dx + dy * dy) / range;
                if (signal > best) best = signal;
            }

            return best;
        }

        public static TransitContact ContactOf(double signal) =>
            signal <= 0 ? TransitContact.Lost : signal < TransitRadioState.WeakSignal ? TransitContact.Weak : TransitContact.Contact;

        /// <summary>Fracción [0, 1] de la ruta con cobertura.</summary>
        public static double RouteCoverage(IReadOnlyList<RadioSiteState> sites, double rangeFactor, RouteDefinition route) => RouteCoverage(sites, rangeFactor, route, null);

        public static double RouteCoverage(IReadOnlyList<RadioSiteState> sites, double rangeFactor, RouteDefinition route, RadioSiteState toggle)
        {
            int n = Samples(route);
            int covered = 0;
            for (int i = 0; i < n; i++)
            {
                if (Signal(sites, rangeFactor, MapGeometry.OnRoute(route, (i + 0.5) / n), route, toggle) > 0) covered++;
            }

            return n == 0 ? 1 : covered / (double)n;
        }

        /// <summary>Fracción [0, 1] de los km de la red abierta y no cerrada con cobertura.</summary>
        public static double NetworkCoverage(RouteNetworkState network, IReadOnlyList<RadioSiteState> sites, double rangeFactor) => NetworkCoverage(network, sites, rangeFactor, null);

        public static double NetworkCoverage(RouteNetworkState network, IReadOnlyList<RadioSiteState> sites, double rangeFactor, RadioSiteState toggle)
        {
            if (network == null) return 0;
            double total = 0, covered = 0;
            foreach (RouteEdgeState e in network.Edges)
            {
                if (!e.Opened) continue;
                double km = e.Definition.DistanceKm;
                total += km;
                covered += km * RouteCoverage(sites, rangeFactor, e.Definition, toggle);
            }

            return total <= 1e-9 ? 1 : covered / total;
        }

        /// <summary>Rutas abiertas con hueco de cobertura y sus km sin señal, de mayor a menor hueco.</summary>
        public static List<KeyValuePair<RouteEdgeState, double>> Gaps(RouteNetworkState network, IReadOnlyList<RadioSiteState> sites, double rangeFactor)
        {
            var gaps = new List<KeyValuePair<RouteEdgeState, double>>();
            if (network == null) return gaps;
            foreach (RouteEdgeState e in network.Edges)
            {
                if (!e.Opened) continue;
                double km = e.Definition.DistanceKm * (1 - RouteCoverage(sites, rangeFactor, e.Definition));
                if (km >= 0.5) gaps.Add(new KeyValuePair<RouteEdgeState, double>(e, km));
            }

            gaps.Sort((a, b) => a.Value != b.Value ? b.Value.CompareTo(a.Value) : a.Key.Definition.Index.CompareTo(b.Key.Definition.Index));
            return gaps;
        }

        /// <summary>Rutas (abiertas o no) con algún punto al alcance del emplazamiento, con el alcance nominal.</summary>
        public static List<RouteEdgeState> Covered(RouteNetworkState network, RadioSiteDefinition site, double rangeFactor)
        {
            var list = new List<RouteEdgeState>();
            if (network == null) return list;
            MapPoint at = PointOf(site);
            foreach (RouteEdgeState e in network.Edges)
            {
                double range = Range(site, rangeFactor, e.Definition);
                int n = Samples(e.Definition);
                for (int i = 0; i < n; i++)
                {
                    MapPoint p = MapGeometry.OnRoute(e.Definition, (i + 0.5) / n);
                    double dx = p.X - at.X, dy = p.Y - at.Y;
                    if (Math.Sqrt(dx * dx + dy * dy) < range)
                    {
                        list.Add(e);
                        break;
                    }
                }
            }

            return list;
        }

        /// <summary>
        /// Cobertura de la red abierta con un repetidor más instalado (o la actual si ya lo está):
        /// el efecto que el panel muestra antes de ordenar la instalación.
        /// </summary>
        public static double CoverageWith(RouteNetworkState network, IReadOnlyList<RadioSiteState> sites, double rangeFactor, RadioSiteState extra)
        {
            if (extra == null || extra.Operational) return NetworkCoverage(network, sites, rangeFactor);
            return NetworkCoverage(network, sites, rangeFactor, extra);
        }

        /// <summary>Cobertura de la red abierta sin el emplazamiento indicado (la actual si no está en servicio): lo que aporta un repetidor instalado.</summary>
        public static double CoverageWithout(RouteNetworkState network, IReadOnlyList<RadioSiteState> sites, double rangeFactor, RadioSiteState site)
        {
            if (site == null || !site.Operational) return NetworkCoverage(network, sites, rangeFactor);
            return NetworkCoverage(network, sites, rangeFactor, site);
        }

        /// <summary>"0814" (hora de campaña del minuto indicado).</summary>
        public static string Clock(SimulationContext context, long minute)
        {
            CampaignTime t = context.Calendar.TimeAtTick(Math.Max(0, minute) * context.Clock.TicksPerSecond);
            return t.Hour.ToString("00", CultureInfo.InvariantCulture) + t.Minute.ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>El mismo texto que <see cref="Clock"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static Core.Text.TextComposer AddClock(Core.Text.TextComposer into, SimulationContext context, long minute)
        {
            CampaignTime t = context.Calendar.TimeAtTick(Math.Max(0, minute) * context.Clock.TicksPerSecond);
            return into.Add((long)t.Hour, "00").Add((long)t.Minute, "00");
        }

        /// <summary>"D+1 0814".</summary>
        public static string Stamp(SimulationContext context, long minute)
        {
            CampaignTime t = context.Calendar.TimeAtTick(Math.Max(0, minute) * context.Clock.TicksPerSecond);
            return "D+" + t.Day.ToString(CultureInfo.InvariantCulture) + " " + t.Hour.ToString("00", CultureInfo.InvariantCulture)
                + t.Minute.ToString("00", CultureInfo.InvariantCulture);
        }

        public static string Percent(double fraction) => Math.Round(Math.Max(0, Math.Min(1, fraction)) * 100).ToString("0", CultureInfo.InvariantCulture) + " %";

        /// <summary>El mismo texto que <see cref="Percent"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static Core.Text.TextComposer AddPercent(Core.Text.TextComposer into, double fraction)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            return into.Add(Math.Round(Math.Max(0, Math.Min(1, fraction)) * 100), "0").Add(" %");
        }

        public static string Km(double km) => Math.Round(Math.Max(0, km), 1).ToString("0.#", CultureInfo.InvariantCulture);

        /// <summary>El mismo texto que <see cref="Km"/>, compuesto en <paramref name="into"/> sin crear cadenas (0.0.96).</summary>
        public static Core.Text.TextComposer AddKm(Core.Text.TextComposer into, double km) => into.Add(Math.Round(Math.Max(0, km), 1), "0.#");

        /// <summary>"HUECOS DE COBERTURA: PISTA DE LAS SALINAS 10 KM, …" (vacío sin huecos).</summary>
        public static string GapsText(List<KeyValuePair<RouteEdgeState, double>> gaps, int max)
        {
            if (gaps.Count == 0) return string.Empty;
            var sb = new StringBuilder("HUECOS DE COBERTURA: ");
            for (int i = 0; i < gaps.Count && i < max; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(gaps[i].Key.Definition.Name).Append(' ').Append(Km(gaps[i].Value)).Append(" KM");
            }

            if (gaps.Count > max) sb.Append(" Y ").Append(gaps.Count - max).Append(" MÁS");
            return sb.ToString();
        }

        private static int Samples(RouteDefinition route) => Math.Max(2, (int)Math.Ceiling(route.DistanceKm * SamplesPerKm));

        /// <summary>Indicativo del nodo de la red más próximo a un punto del plano.</summary>
        public static string NearestNode(Data.GameCatalog catalog, MapPoint p)
        {
            string best = "BC";
            double min = double.MaxValue;
            if (catalog == null) return best;
            foreach (RouteNodeDefinition node in catalog.RouteNodes)
            {
                MapPoint q = MapGeometry.Of(node);
                double d = (q.X - p.X) * (q.X - p.X) + (q.Y - p.Y) * (q.Y - p.Y);
                if (d < min)
                {
                    min = d;
                    best = node.Callsign;
                }
            }

            return best;
        }
    }
}
