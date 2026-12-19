using System;
using System.Collections.Generic;
using Retaguardia.Core.Stats;
using Retaguardia.Data.Items;
using Retaguardia.Economy;
using Retaguardia.Industry.Lines;

namespace Retaguardia.Industry.Telemetry
{
    /// <summary>
    /// Telemetría de producción de Base Central: una muestra por minuto de campaña de las
    /// entradas y salidas acumuladas de cada artículo y de los contadores de producción, en un
    /// anillo de una hora. Da ritmos por hora sin asignar memoria tras el arranque. Es estado
    /// derivado: no se guarda (tras cargar, la ventana vuelve a llenarse).
    /// Desde 0.0.20 también guarda por minuto el estado y la carga (máquinas activas / máquinas)
    /// de cada línea automática, por su posición en <see cref="LineState.Lines"/>.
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
            ProductionCounters.FuelBurned,
            ProductionCounters.FleetFuel,
            ProductionCounters.RationLiters,
        };

        private readonly Stockpile _stock;
        private readonly int _items;
        private readonly double[] _in;
        private readonly double[] _out;
        private readonly double[] _counters;
        private readonly long[] _ticks;
        private int _head = -1;
        private int _lineSlots;
        private byte[] _lineStatus = Array.Empty<byte>();
        private float[] _lineLoad = Array.Empty<float>();

        /// <summary>Muestra de una línea que aún no existía en ese minuto.</summary>
        public const byte Absent = 255;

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

        /// <summary>Ciclo de la muestra más reciente (−1 sin muestras): firma de refresco de los paneles.</summary>
        public long LastTick => _head >= 0 && Samples > 0 ? _ticks[_head] : -1;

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

        /// <summary>
        /// Estado y carga de cada línea en la muestra más reciente (llamar justo después de
        /// <see cref="Record"/>). Solo asigna memoria cuando se construye una línea nueva.
        /// </summary>
        public void RecordLines(IReadOnlyList<ProductionLine> lines)
        {
            if (_head < 0 || lines == null) return;
            if (lines.Count > _lineSlots) GrowLines(lines.Count);
            int baseIndex = _head * _lineSlots;
            for (int i = 0; i < _lineSlots; i++)
            {
                if (i >= lines.Count)
                {
                    _lineStatus[baseIndex + i] = Absent;
                    _lineLoad[baseIndex + i] = 0;
                    continue;
                }

                ProductionLine line = lines[i];
                _lineStatus[baseIndex + i] = (byte)line.Status;
                _lineLoad[baseIndex + i] = (line.Status == LineStatus.Running || line.Status == LineStatus.Partial) && line.Machines > 0
                    ? (float)Math.Min(1.0, (double)line.ActiveMachines / line.Machines)
                    : 0f;
            }
        }

        /// <summary>Minutos de la ventana en que existía la línea de esa posición.</summary>
        public int LineSamples(int slot)
        {
            if (slot < 0 || slot >= _lineSlots) return 0;
            int n = 0;
            for (int k = 0; k < Samples; k++)
            {
                if (_lineStatus[((_head - k + Window) % Window) * _lineSlots + slot] != Absent) n++;
            }

            return n;
        }

        /// <summary>Carga media de la línea en la ventana (0–1): máquinas trabajando sobre máquinas instaladas.</summary>
        public double LineLoad(int slot)
        {
            if (slot < 0 || slot >= _lineSlots || Samples == 0) return 0;
            double sum = 0;
            int n = 0;
            for (int k = 0; k < Samples; k++)
            {
                int index = ((_head - k + Window) % Window) * _lineSlots + slot;
                if (_lineStatus[index] == Absent) continue;
                sum += _lineLoad[index];
                n++;
            }

            return n > 0 ? sum / n : 0;
        }

        /// <summary>Fracción de los minutos de la ventana que la línea pasó en ese estado.</summary>
        public double LineShare(int slot, LineStatus status)
        {
            if (slot < 0 || slot >= _lineSlots || Samples == 0) return 0;
            int hits = 0, n = 0;
            for (int k = 0; k < Samples; k++)
            {
                int index = ((_head - k + Window) % Window) * _lineSlots + slot;
                byte s = _lineStatus[index];
                if (s == Absent) continue;
                n++;
                if (s == (byte)status) hits++;
            }

            return n > 0 ? (double)hits / n : 0;
        }

        private void GrowLines(int needed)
        {
            int slots = Math.Max(8, _lineSlots);
            while (slots < needed) slots *= 2;
            var status = new byte[Window * slots];
            var load = new float[Window * slots];
            for (int s = 0; s < Window; s++)
            {
                for (int i = 0; i < slots; i++)
                {
                    bool kept = i < _lineSlots;
                    status[s * slots + i] = kept ? _lineStatus[s * _lineSlots + i] : Absent;
                    load[s * slots + i] = kept ? _lineLoad[s * _lineSlots + i] : 0f;
                }
            }

            _lineStatus = status;
            _lineLoad = load;
            _lineSlots = slots;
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
