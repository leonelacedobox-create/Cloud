using System;

namespace Retaguardia.Core.Diagnostics
{
    /// <summary>Medidas de un cuadro del host: simulación (ciclos ejecutados y su coste) e interfaz.</summary>
    public struct FrameSample
    {
        /// <summary>Ciclos ejecutados en el cuadro.</summary>
        public int Ticks;

        /// <summary>Tiempo real de la simulación en el cuadro (ms).</summary>
        public double SimulationMs;

        /// <summary>Tiempo real de la interfaz en el cuadro (ms), si el host lo notifica.</summary>
        public double InterfaceMs;

        /// <summary>Memoria asignada en el cuadro (bytes), si hay sonda de asignaciones.</summary>
        public long AllocatedBytes;

        /// <summary>Recolecciones de basura de generación 0 durante el cuadro.</summary>
        public int Collections;

        /// <summary>Ciclos que quedaron esperando al cuadro siguiente por presupuesto agotado.</summary>
        public int Backlog;
    }

    /// <summary>Resumen de una ventana de cuadros: medias y picos.</summary>
    public struct PerformanceWindow
    {
        public int Frames;
        public double Seconds;
        public long Ticks;
        public double SimulationMs;
        public double PeakSimulationMs;
        public double InterfaceMs;
        public double PeakInterfaceMs;
        public long AllocatedBytes;
        public long PeakAllocatedBytes;
        public int Collections;
        public int PeakBacklog;
        public int FramesOverBudget;

        public double AverageSimulationMs => Frames > 0 ? SimulationMs / Frames : 0;

        public double AverageInterfaceMs => Frames > 0 ? InterfaceMs / Frames : 0;

        public double TicksPerSecond => Seconds > 0 ? Ticks / Seconds : 0;

        public double BytesPerSecond => Seconds > 0 ? AllocatedBytes / Seconds : 0;

        public double BytesPerFrame => Frames > 0 ? AllocatedBytes / (double)Frames : 0;
    }

    /// <summary>
    /// 0.0.79: monitor de rendimiento del núcleo. Registra por cuadro del host los ciclos ejecutados, el tiempo real de
    /// simulación, el de interfaz, la memoria asignada y las recolecciones de basura, en una ventana circular de
    /// <see cref="WindowFrames"/> cuadros, y acumula totales desde el arranque. No asigna memoria al registrar ni al
    /// resumir. Las sondas de memoria y recolecciones son opcionales y las fija el host: el núcleo no depende de ninguna
    /// API de motor. Las medidas no influyen en el estado de simulación.
    /// </summary>
    public sealed class PerformanceMonitor
    {
        public const int WindowFrames = 600;

        private readonly FrameSample[] _window = new FrameSample[WindowFrames];
        private readonly double[] _deltas = new double[WindowFrames];
        private int _next;
        private int _count;
        private bool _open;
        private FrameSample _current;
        private double _currentDelta;
        private long _allocStart;
        private int _collectStart;
        private Func<long> _allocationProbe;
        private Func<int> _collectionProbe;
        private Func<long> _heapProbe;
        private Func<int> _fullCollectionProbe;
        private int _lastFull = -1;
        private HeapWatch _heap = new HeapWatch();

        /// <summary>
        /// Sonda de memoria asignada en el hilo principal (bytes acumulados), p. ej.
        /// <c>GC.GetAllocatedBytesForCurrentThread</c>. Si falla, se desactiva sola.
        /// </summary>
        public Func<long> AllocationProbe
        {
            get => _allocationProbe;
            set => _allocationProbe = value;
        }

        /// <summary>Sonda de recolecciones de basura (contador acumulado), p. ej. <c>() =&gt; GC.CollectionCount(0)</c>.</summary>
        public Func<int> CollectionProbe
        {
            get => _collectionProbe;
            set => _collectionProbe = value;
        }

        /// <summary>
        /// 0.0.90: sonda de memoria ocupada (bytes, sin forzar recolección), p. ej. <c>() =&gt; GC.GetTotalMemory(false)</c>.
        /// Se lee solo al cerrar un cuadro en que hubo recolección, y la lectura alimenta <see cref="Heap"/>. Si falla, se
        /// desactiva sola.
        /// </summary>
        public Func<long> HeapProbe
        {
            get => _heapProbe;
            set => _heapProbe = value;
        }

        /// <summary>
        /// 0.0.90: sonda de recolecciones completas (contador acumulado), p. ej. <c>() =&gt; GC.CollectionCount(GC.MaxGeneration)</c>.
        /// Con ella la memoria ocupada solo se lee tras una recolección completa, la única que deja la memoria retenida (en
        /// un recolector por generaciones, tras una parcial queda la basura de las generaciones viejas); en un recolector
        /// sin generaciones toda recolección es completa. Sin ella, se lee tras cualquier recolección del cuadro.
        /// </summary>
        public Func<int> FullCollectionProbe
        {
            get => _fullCollectionProbe;
            set
            {
                _fullCollectionProbe = value;
                _lastFull = -1;
            }
        }

        /// <summary>
        /// 0.0.90: vigilancia de la memoria retenida. El anfitrión puede dar la misma a cada núcleo que abre (repliegue,
        /// carga), para que la tendencia abarque toda la sesión y no solo la campaña en curso.
        /// </summary>
        public HeapWatch Heap
        {
            get => _heap;
            set => _heap = value ?? new HeapWatch();
        }

        /// <summary>Presupuesto de simulación por cuadro (ms) con que se cuentan los cuadros que lo exceden.</summary>
        public double BudgetMs { get; set; }

        public long TotalFrames { get; private set; }

        public long TotalTicks { get; private set; }

        public double TotalSimulationMs { get; private set; }

        public double TotalInterfaceMs { get; private set; }

        public long TotalAllocatedBytes { get; private set; }

        public long TotalCollections { get; private set; }

        public double PeakSimulationMs { get; private set; }

        public double PeakInterfaceMs { get; private set; }

        public long PeakAllocatedBytes { get; private set; }

        public long FramesOverBudget { get; private set; }

        public double TotalSeconds { get; private set; }

        /// <summary>Cuadros retenidos en la ventana.</summary>
        public int Count => _count;

        /// <summary>Último cuadro cerrado.</summary>
        public FrameSample Last { get; private set; }

        /// <summary>
        /// Abre un cuadro: toma las sondas de memoria y recolecciones. Si había uno abierto, lo cierra antes: así la
        /// memoria de cada cuadro es la de todo el hilo entre dos aperturas (simulación, interfaz y el resto del host).
        /// </summary>
        public void BeginFrame(double realDeltaSeconds)
        {
            if (_open) EndFrame();
            _open = true;
            _current = default;
            _currentDelta = double.IsNaN(realDeltaSeconds) || realDeltaSeconds < 0 ? 0 : Math.Min(realDeltaSeconds, 60);
            _allocStart = ReadAllocations();
            _collectStart = ReadCollections();
        }

        /// <summary>Anota la parte de simulación del cuadro abierto.</summary>
        public void NoteSimulation(int ticks, double ms, int backlog)
        {
            if (!_open) return;
            _current.Ticks += ticks;
            _current.SimulationMs += Math.Max(0, ms);
            if (backlog > _current.Backlog) _current.Backlog = backlog;
        }

        /// <summary>Hay un cuadro abierto que admite anotaciones.</summary>
        public bool FrameOpen => _open;

        /// <summary>Anota la parte de interfaz del cuadro abierto.</summary>
        public void NoteInterface(double ms)
        {
            if (!_open) return;
            _current.InterfaceMs += Math.Max(0, ms);
        }

        /// <summary>Cierra el cuadro abierto y lo incorpora a la ventana y a los totales.</summary>
        public void EndFrame()
        {
            if (!_open) return;
            _open = false;
            long alloc = ReadAllocations();
            int collections = ReadCollections();
            _current.AllocatedBytes = alloc > _allocStart ? alloc - _allocStart : 0;
            _current.Collections = collections > _collectStart ? collections - _collectStart : 0;
            _window[_next] = _current;
            _deltas[_next] = _currentDelta;
            _next = (_next + 1) % WindowFrames;
            if (_count < WindowFrames) _count++;
            Last = _current;
            TotalFrames++;
            TotalTicks += _current.Ticks;
            TotalSimulationMs += _current.SimulationMs;
            TotalInterfaceMs += _current.InterfaceMs;
            TotalAllocatedBytes += _current.AllocatedBytes;
            TotalCollections += _current.Collections;
            TotalSeconds += _currentDelta;
            _heap.Advance(_currentDelta);
            if (_heapProbe != null && CollectedFully())
            {
                long heap = ReadHeap();
                if (heap > 0) _heap.Observe(heap);
            }

            if (_current.SimulationMs > PeakSimulationMs) PeakSimulationMs = _current.SimulationMs;
            if (_current.InterfaceMs > PeakInterfaceMs) PeakInterfaceMs = _current.InterfaceMs;
            if (_current.AllocatedBytes > PeakAllocatedBytes) PeakAllocatedBytes = _current.AllocatedBytes;
            if (BudgetMs > 0 && _current.SimulationMs > BudgetMs) FramesOverBudget++;
        }

        /// <summary>Resumen de la ventana retenida (como mucho los últimos <see cref="WindowFrames"/> cuadros).</summary>
        public PerformanceWindow Window()
        {
            var w = new PerformanceWindow();
            for (int i = 0; i < _count; i++)
            {
                FrameSample f = _window[i];
                w.Frames++;
                w.Seconds += _deltas[i];
                w.Ticks += f.Ticks;
                w.SimulationMs += f.SimulationMs;
                w.InterfaceMs += f.InterfaceMs;
                w.AllocatedBytes += f.AllocatedBytes;
                w.Collections += f.Collections;
                if (f.SimulationMs > w.PeakSimulationMs) w.PeakSimulationMs = f.SimulationMs;
                if (f.InterfaceMs > w.PeakInterfaceMs) w.PeakInterfaceMs = f.InterfaceMs;
                if (f.AllocatedBytes > w.PeakAllocatedBytes) w.PeakAllocatedBytes = f.AllocatedBytes;
                if (f.Backlog > w.PeakBacklog) w.PeakBacklog = f.Backlog;
                if (BudgetMs > 0 && f.SimulationMs > BudgetMs) w.FramesOverBudget++;
            }

            return w;
        }

        /// <summary>Vacía la ventana y los totales (nueva medición).</summary>
        public void Reset()
        {
            _next = 0;
            _count = 0;
            _open = false;
            Last = default;
            TotalFrames = 0;
            TotalTicks = 0;
            TotalSimulationMs = 0;
            TotalInterfaceMs = 0;
            TotalAllocatedBytes = 0;
            TotalCollections = 0;
            TotalSeconds = 0;
            PeakSimulationMs = 0;
            PeakInterfaceMs = 0;
            PeakAllocatedBytes = 0;
            FramesOverBudget = 0;
        }

        private long ReadAllocations()
        {
            Func<long> probe = _allocationProbe;
            if (probe == null) return 0;
            try
            {
                return probe();
            }
            catch (Exception)
            {
                _allocationProbe = null;
                return 0;
            }
        }

        /// <summary>Hubo una recolección completa desde el cierre anterior (o, sin sonda de completas, una en el cuadro).</summary>
        private bool CollectedFully()
        {
            Func<int> probe = _fullCollectionProbe;
            if (probe == null) return _current.Collections > 0;
            int full;
            try
            {
                full = probe();
            }
            catch (Exception)
            {
                _fullCollectionProbe = null;
                return false;
            }

            bool fresh = _lastFull >= 0 && full > _lastFull;
            _lastFull = full;
            return fresh;
        }

        private long ReadHeap()
        {
            Func<long> probe = _heapProbe;
            if (probe == null) return 0;
            try
            {
                return probe();
            }
            catch (Exception)
            {
                _heapProbe = null;
                return 0;
            }
        }

        private int ReadCollections()
        {
            Func<int> probe = _collectionProbe;
            if (probe == null) return 0;
            try
            {
                return probe();
            }
            catch (Exception)
            {
                _collectionProbe = null;
                return 0;
            }
        }
    }
}
