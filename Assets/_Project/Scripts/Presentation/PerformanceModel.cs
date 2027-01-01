using System;
using System.Globalization;
using System.Text;
using Retaguardia.Core;
using Retaguardia.Core.Diagnostics;
using Retaguardia.Core.Systems;
using Retaguardia.Core.Timing;

namespace Retaguardia.Presentation
{
    /// <summary>
    /// 0.0.79: parte de rendimiento para AJUSTES DE MANDO · RENDIMIENTO: coste de simulación por cuadro y su presupuesto,
    /// ciclos aplazados y descartados, coste de la interfaz y cadencia de los paneles, memoria asignada y recolecciones en la
    /// ventana del monitor (los últimos 600 cuadros) y, con la medición por subsistema, los tres subsistemas más costosos.
    /// Se recompone como mucho una vez por segundo real.
    /// </summary>
    public sealed class PerformanceModel
    {
        public const double IntervalSeconds = 1;
        public const int TopSystems = 3;

        private readonly StringBuilder _sb = new StringBuilder(256);
        private readonly int[] _top = new int[TopSystems];
        private double _next = double.NegativeInfinity;
        private double _lastAt = double.NaN;
        private long _lastRefreshes;
        private long _lastSkipped;

        public string SimulationText { get; private set; } = string.Empty;

        public string InterfaceText { get; private set; } = string.Empty;

        public string MemoryText { get; private set; } = string.Empty;

        public string SystemsText { get; private set; } = string.Empty;

        /// <summary>Las cuatro líneas, una por renglón.</summary>
        public string Note { get; private set; } = string.Empty;

        /// <summary>Refrescos de paneles por segundo en el último intervalo.</summary>
        public double PanelRate { get; private set; }

        /// <summary>Plazos omitidos por segundo (sin ciclos nuevos) en el último intervalo.</summary>
        public double SkipRate { get; private set; }

        public long Builds { get; private set; }

        /// <summary>Pide recomponer en la siguiente consulta.</summary>
        public void Invalidate() => _next = double.NegativeInfinity;

        /// <summary>Recompone el parte si ha vencido el intervalo. Devuelve si cambió el texto.</summary>
        public bool Refresh(GameManager game, RefreshCadence cadence, double now)
        {
            if (game == null || now < _next) return false;
            _next = now + IntervalSeconds;
            if (cadence != null)
            {
                if (!double.IsNaN(_lastAt) && now > _lastAt)
                {
                    double span = now - _lastAt;
                    PanelRate = (cadence.Refreshes - _lastRefreshes) / span;
                    SkipRate = (cadence.Skipped - _lastSkipped) / span;
                }

                _lastAt = now;
                _lastRefreshes = cadence.Refreshes;
                _lastSkipped = cadence.Skipped;
            }

            Build(game, cadence);
            string note = SimulationText + "\n" + InterfaceText + "\n" + MemoryText + "\n" + SystemsText;
            Builds++;
            if (note == Note) return false;
            Note = note;
            return true;
        }

        private void Build(GameManager game, RefreshCadence cadence)
        {
            PerformanceMonitor m = game.Performance;
            PerformanceWindow w = m.Window();
            TickEngine e = game.Engine;
            CultureInfo c = CultureInfo.InvariantCulture;

            _sb.Clear();
            _sb.Append("SIMULACIÓN: ").Append(w.AverageSimulationMs.ToString("0.00", c)).Append(" MS POR CUADRO · PICO ")
                .Append(w.PeakSimulationMs.ToString("0.00", c)).Append(" MS · ").Append(w.TicksPerSecond.ToString("0", c)).Append(" CICLOS/S · ");
            if (e.FrameBudgetMs > 0)
            {
                _sb.Append("PRESUPUESTO ").Append(e.FrameBudgetMs.ToString("0", c)).Append(" MS");
                if (w.FramesOverBudget > 0) _sb.Append(" (").Append(w.FramesOverBudget).Append(w.FramesOverBudget == 1 ? " CUADRO EXCEDIDO)" : " CUADROS EXCEDIDOS)");
            }
            else
            {
                _sb.Append("SIN PRESUPUESTO");
            }

            _sb.Append(" · APLAZADOS ").Append(e.DeferredTicks).Append(" · DESCARTADOS ").Append(e.DroppedTicks);
            if (w.PeakBacklog > 0) _sb.Append(" · ESPERA MÁXIMA ").Append(w.PeakBacklog).Append(w.PeakBacklog == 1 ? " CICLO" : " CICLOS");
            SimulationText = _sb.ToString();

            _sb.Clear();
            _sb.Append("INTERFAZ: ").Append(w.AverageInterfaceMs.ToString("0.00", c)).Append(" MS POR CUADRO · PICO ")
                .Append(w.PeakInterfaceMs.ToString("0.00", c)).Append(" MS");
            if (cadence != null)
            {
                _sb.Append(" · PANELES ").Append(PanelRate.ToString("0.0", c)).Append(" REFRESCOS/S DE ").Append(cadence.Hz.ToString("0", c))
                    .Append(" · ").Append(SkipRate.ToString("0.0", c)).Append(" OMITIDOS/S SIN CICLOS NUEVOS");
            }

            InterfaceText = _sb.ToString();

            _sb.Clear();
            if (m.AllocationProbe == null)
            {
                _sb.Append("MEMORIA: SIN SONDA DE ASIGNACIONES EN ESTE ANFITRIÓN");
            }
            else
            {
                _sb.Append("MEMORIA: ").Append(Kilobytes(w.BytesPerSecond)).Append(" KB/S ASIGNADOS · PICO ").Append(Kilobytes(w.PeakAllocatedBytes))
                    .Append(" KB EN UN CUADRO");
            }

            if (m.CollectionProbe != null)
            {
                _sb.Append(" · ").Append(w.Collections).Append(w.Collections == 1 ? " RECOLECCIÓN EN " : " RECOLECCIONES EN ").Append(w.Seconds.ToString("0", c)).Append(" S");
            }

            if (m.HeapProbe != null) AppendHeap(m.Heap, c);
            MemoryText = _sb.ToString();

            _sb.Clear();
            SystemScheduler systems = game.Systems;
            if (!systems.ProfilingEnabled)
            {
                _sb.Append("SUBSISTEMAS: MEDICIÓN DESACTIVADA");
            }
            else
            {
                int found = TopByCost(systems);
                _sb.Append("SUBSISTEMAS MÁS COSTOSOS: ");
                for (int i = 0; i < found; i++)
                {
                    SystemTiming t = systems.GetTiming(_top[i]);
                    if (i > 0) _sb.Append(" · ");
                    _sb.Append(systems.Systems[_top[i]].DisplayName).Append(' ').Append(t.AverageMs.ToString("0.000", c)).Append(" MS");
                }

                if (found == 0) _sb.Append("SIN MUESTRAS");
                else _sb.Append(" · CICLO COMPLETO ").Append(systems.TotalAverageMs.ToString("0.000", c)).Append(" MS");
            }

            SystemsText = _sb.ToString();
        }

        /// <summary>
        /// 0.0.90: memoria retenida (suelo tras recolección del tramo más reciente) y su tendencia en la ventana de la
        /// vigilancia: en medición hasta reunir los tramos mínimos, estable, o crece o desciende tantos KB por minuto.
        /// </summary>
        private void AppendHeap(HeapWatch heap, CultureInfo c)
        {
            if (heap.Count == 0)
            {
                _sb.Append(" · RETENIDA SIN LECTURA TRAS RECOLECCIÓN");
                return;
            }

            _sb.Append(" · RETENIDA ").Append((heap.Floor / 1048576.0).ToString("0.0", c)).Append(" MB TRAS RECOLECCIÓN · ");
            string span = heap.SpanMinutes.ToString("0", c);
            switch (heap.Trend)
            {
                case HeapTrend.Stable:
                    _sb.Append("ESTABLE EN ").Append(span).Append(" MIN");
                    break;
                case HeapTrend.Rising:
                    _sb.Append("CRECE ").Append(Kilobytes(heap.SlopePerMinute)).Append(" KB/MIN EN ").Append(span).Append(" MIN");
                    break;
                case HeapTrend.Falling:
                    _sb.Append("DESCIENDE ").Append(Kilobytes(-heap.SlopePerMinute)).Append(" KB/MIN EN ").Append(span).Append(" MIN");
                    break;
                default:
                    _sb.Append("TENDENCIA EN MEDICIÓN (").Append(heap.Count).Append('/').Append(HeapWatch.MinBuckets).Append(" TRAMOS)");
                    break;
            }
        }

        private int TopByCost(SystemScheduler systems)
        {
            int found = 0;
            for (int i = 0; i < systems.Count; i++)
            {
                SystemTiming t = systems.GetTiming(i);
                if (t.Samples == 0) continue;
                int slot = found < TopSystems ? found++ : TopSystems;
                while (slot > 0 && systems.GetTiming(_top[slot - 1]).AverageMs < t.AverageMs)
                {
                    if (slot < TopSystems) _top[slot] = _top[slot - 1];
                    slot--;
                }

                if (slot < TopSystems) _top[slot] = i;
            }

            return found;
        }

        private static string Kilobytes(double bytes)
        {
            double kb = Math.Max(0, bytes) / 1024.0;
            return kb.ToString(kb >= 100 ? "0" : "0.0", CultureInfo.InvariantCulture);
        }
    }
}
