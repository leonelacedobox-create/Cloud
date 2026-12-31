using System;
using Retaguardia.Core;
using Retaguardia.Core.Stats;
using Retaguardia.Core.Timing;
using Retaguardia.Economy;

namespace Retaguardia.Presentation
{
    /// <summary>
    /// Puerta de refresco (0.0.89): firma de todo lo que un panel lee. Si la firma coincide con la del
    /// refresco anterior, el panel no recompone nada y conserva lo que ya mostraba, sin asignar memoria.
    /// </summary>
    /// <remarks>
    /// Uso: <see cref="Begin"/> con la partida, luego un <c>Add</c> por cada dato que pueda cambiar lo que
    /// se muestra, y <see cref="End"/> dice si hay que recomponer. La firma de base cubre lo que cambia en
    /// el minuto (los sistemas de minuto corren en los ciclos múltiplos de <c>TicksPerSecond</c>) y lo que
    /// cambia por una orden (las órdenes solo se ejecutan dentro de un ciclo y cada una cuenta). Entre
    /// minutos, sin orden, solo cambian las existencias de la base central y los estados de industria
    /// (líneas, plantas, combustible, servicio): el panel que los lea los añade con su revisión. Lo local del
    /// panel (selección, elecciones) entra con su valor o con un contador propio.
    /// <para>
    /// Las existencias de Base Central y los contadores de campaña cambian en casi cada ciclo con la producción en
    /// marcha (los grupos electrógenos queman gasóleo). El panel no los firma enteros: los declara con
    /// <see cref="Watch(Stockpile)"/> y <see cref="Watch(CampaignCounters)"/>, y compone dentro de
    /// <see cref="Record"/>. La firma cuenta entonces solo los artículos y las claves que leyó al componer.
    /// </para>
    /// </remarks>
    internal sealed class RefreshGate
    {
        private long[] _values = new long[16];
        private object[] _refs = new object[4];
        private int _count, _refCount, _previous = -1, _previousRefs = -1;
        private GameManager _game;
        private bool _changed, _recordDue;
        private Stockpile _stock, _recordedStock;
        private CampaignCounters _counters, _recordedCounters;
        private readonly StockReads _stockReads = new StockReads();
        private readonly CounterReads _counterReads = new CounterReads();

        /// <summary>
        /// Empieza una firma: partida, minuto de simulación, minuto de campaña, estado de la partida,
        /// órdenes ejecutadas y modificadores.
        /// </summary>
        public void Begin(GameManager game)
        {
            Start(game);
            Add(game.CurrentTick / game.TicksPerSecond);
            Add(game.CurrentTime.TotalSeconds / CampaignTime.SecondsPerMinute);
            Add((int)game.State);
            Add(game.Commands.ExecutedCount);
            Add(game.Context.Modifiers.Revision);
        }

        /// <summary>
        /// Empieza la firma de una parte de un panel (0.0.89): partida, estado de la partida y órdenes ejecutadas, sin el
        /// minuto ni los modificadores. La parte añade del tiempo y de los modificadores solo lo que muestra: una cuenta
        /// atrás mientras la hay, la hora, un factor por su valor.
        /// </summary>
        public void BeginPart(GameManager game)
        {
            Start(game);
            Add((int)game.State);
            Add(game.Commands.ExecutedCount);
        }

        private void Start(GameManager game)
        {
            // Si el panel recompuso sin Record() (o falló antes de abrirlo), no se sabe qué leyó: recompone.
            _changed = _recordDue || !ReferenceEquals(game, _game);
            _recordDue = false;
            _stock = null;
            _counters = null;
            _game = game;
            _count = 0;
            _refCount = 0;
        }

        public void Add(long value)
        {
            if (_count == _values.Length) Array.Resize(ref _values, _values.Length * 2);
            if (_count >= _previous || _values[_count] != value)
            {
                _values[_count] = value;
                _changed = true;
            }

            _count++;
        }

        public void Add(int value) => Add((long)value);

        public void Add(bool value) => Add(value ? 1L : 0L);

        public void Add(double value) => Add(BitConverter.DoubleToInt64Bits(value));

        /// <summary>Texto local del panel (selección): cuenta por su contenido.</summary>
        public void Add(string value)
        {
            if (_refCount == _refs.Length) Array.Resize(ref _refs, _refs.Length * 2);
            if (_refCount >= _previousRefs || !string.Equals(_refs[_refCount] as string, value, StringComparison.Ordinal))
            {
                _refs[_refCount] = value;
                _changed = true;
            }

            _refCount++;
        }

        /// <summary>
        /// Objeto por referencia (estado, propuesta, asiento ya escrito): cuenta por identidad. Nombre propio para que un
        /// valor no entre encajonado: compararía otra caja cada vez.
        /// </summary>
        public void AddRef(object value)
        {
            if (_refCount == _refs.Length) Array.Resize(ref _refs, _refs.Length * 2);
            if (_refCount >= _previousRefs || !ReferenceEquals(_refs[_refCount], value))
            {
                _refs[_refCount] = value;
                _changed = true;
            }

            _refCount++;
        }

        /// <summary>Existencias que lee el panel (Base Central): cuentan los artículos que leyó al componer.</summary>
        public void Watch(Stockpile stock) => _stock = stock;

        /// <summary>Contadores que lee el panel: cuentan las claves que leyó al componer, por su valor.</summary>
        public void Watch(CampaignCounters counters) => _counters = counters;

        /// <summary>
        /// Verdadero si la firma cambió desde el refresco anterior: hay que recomponer, dentro de <see cref="Record"/>
        /// si el panel declaró lo que lee. Si no cambió y el panel compone dentro de otro, lo que leyó pasa al de fuera.
        /// </summary>
        public bool End()
        {
            bool changed = _changed || _count != _previous || _refCount != _previousRefs || ReadsChanged();
            _previous = _count;
            _previousRefs = _refCount;
            if (changed)
            {
                _recordDue = _stock != null || _counters != null;
                if (!_recordDue)
                {
                    _recordedStock = null;
                    _recordedCounters = null;
                }
            }
            else
            {
                _stock?.Replay(_stockReads);
                _counters?.Replay(_counterReads);
            }

            return changed;
        }

        /// <summary>
        /// Abre la lectura de lo declarado con <c>Watch</c>: lo que el panel lea al componer, hasta que se cierre
        /// (<c>using</c>), es lo que contará el siguiente refresco.
        /// </summary>
        public Reading Record()
        {
            _recordDue = false;
            _recordedStock = _stock;
            _recordedCounters = _counters;
            _stock?.BeginReads(_stockReads);
            _counters?.BeginReads(_counterReads);
            return new Reading(this);
        }

        /// <summary>Olvida la firma: el siguiente refresco recompone.</summary>
        public void Reset()
        {
            _game = null;
            _recordDue = false;
        }

        private bool ReadsChanged()
        {
            if (!ReferenceEquals(_stock, _recordedStock) || !ReferenceEquals(_counters, _recordedCounters)) return true;
            return (_stock != null && _stock.ChangedSince(_stockReads)) || (_counters != null && _counters.ChangedSince(_counterReads));
        }

        private void Close()
        {
            _recordedCounters?.EndReads(_counterReads);
            _recordedStock?.EndReads(_stockReads);
        }

        /// <summary>Lectura abierta por <see cref="Record"/>; se cierra al salir del <c>using</c>.</summary>
        public readonly struct Reading : IDisposable
        {
            private readonly RefreshGate _gate;

            internal Reading(RefreshGate gate) => _gate = gate;

            public void Dispose() => _gate?.Close();
        }
    }
}
