using System;
using Retaguardia.Core.Stats;
using Retaguardia.Data.Items;
using Retaguardia.Economy;

namespace Retaguardia.Industry.Telemetry
{
    /// <summary>
    /// Telemetría de producción de Base Central: una muestra por minuto de campaña de las
    /// entradas y salidas acumuladas de cada artículo y de los contadores de producción, en un
    /// anillo de una hora. Da ritmos por hora sin asignar memoria tras el arranque. Es estado
    /// derivado: no se guarda (tras cargar, la ventana vuelve a llenarse).
    /// </summary>
    public sealed class ProductionTelemetry
    {
        /// <summary>Muestras retenidas: 60 minutos de campaña más la de referencia.</summary>
        public const int Window = 61;

        public static readonly string[] TrackedCounters =
        {
            ProductionCounters.Rounds,
            ProductionCounters.Boxes,
            ProductionCounters.ScrapCollected,
            ProductionCounters.ManualCycles,
            ProductionCounters.Wasted,
        };

        private readonly Stockpile _stock;
        private readonly int _items;
        private readonly double[] _in;
        private readonly double[] _out;
        private readonly double[] _counters;
        private readonly long[] _ticks;
        private int _head = -1;

        public ProductionTelemetry(Stockpile stock)
        {
            _stock = stock ?? throw new ArgumentNullException(nameof(stock));
            _items = stock.Catalog.Count;
            _in = new double[Window * _items];
            _out = new double[Window * _items];
            _counters = new double[Window * TrackedCounters.Length];
            _ticks = new long[Window];
        }

        /// <summary>Muestras disponibles (como máximo <see cref="Window"/>).</summary>
        public int Samples { get; private set; }

        /// <summary>Minutos de campaña que cubre la ventana actual.</summary>
        public int WindowMinutes => Samples > 0 ? Samples - 1 : 0;

        public void Record(long tick, CampaignCounters counters)
        {
            _head = (_head + 1) % Window;
            _ticks[_head] = tick;
            int baseIndex = _head * _items;
            for (int i = 0; i < _items; i++)
            {
                var id = new ItemId(i);
                _in[baseIndex + i] = _stock.LifetimeIn(id);
                _out[baseIndex + i] = _stock.LifetimeOut(id);
            }

            int cBase = _head * TrackedCounters.Length;
            for (int c = 0; c < TrackedCounters.Length; c++) _counters[cBase + c] = counters.Get(TrackedCounters[c]);
            if (Samples < Window) Samples++;
        }

        /// <summary>Entradas por hora de campaña en Base Central (extrapoladas si la ventana es menor).</summary>
        public double InflowPerHour(ItemId item) => PerHour(_in, _items, item.Index);

        public double OutflowPerHour(ItemId item) => PerHour(_out, _items, item.Index);

        public double CounterPerHour(string counterKey)
        {
            int index = Array.IndexOf(TrackedCounters, counterKey);
            return index < 0 ? 0 : PerHour(_counters, TrackedCounters.Length, index);
        }

        public void Clear()
        {
            _head = -1;
            Samples = 0;
        }

        private double PerHour(double[] data, int stride, int index)
        {
            if (Samples < 2) return 0;
            int oldest = (_head - (Samples - 1) + Window) % Window;
            double delta = data[_head * stride + index] - data[oldest * stride + index];
            return delta * 60.0 / (Samples - 1);
        }
    }
}
