using System;
using Retaguardia.Core;
using Retaguardia.Core.Timing;

namespace Retaguardia.Presentation
{
    /// <summary>
    /// Puerta de refresco (0.0.71): firma de todo lo que un panel lee. Si la firma coincide con la del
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
    /// </remarks>
    internal sealed class RefreshGate
    {
        private long[] _values = new long[16];
        private object[] _refs = new object[4];
        private int _count, _refCount, _previous = -1, _previousRefs = -1;
        private GameManager _game;
        private bool _changed;

        /// <summary>
        /// Empieza una firma: partida, minuto de simulación, minuto de campaña, estado de la partida,
        /// órdenes ejecutadas y modificadores.
        /// </summary>
        public void Begin(GameManager game)
        {
            _changed = !ReferenceEquals(game, _game);
            _game = game;
            _count = 0;
            _refCount = 0;
            Add(game.CurrentTick / game.TicksPerSecond);
            Add(game.CurrentTime.TotalSeconds / CampaignTime.SecondsPerMinute);
            Add((int)game.State);
            Add(game.Commands.ExecutedCount);
            Add(game.Context.Modifiers.Revision);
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

        /// <summary>Verdadero si la firma cambió desde el refresco anterior: hay que recomponer.</summary>
        public bool End()
        {
            bool changed = _changed || _count != _previous || _refCount != _previousRefs;
            _previous = _count;
            _previousRefs = _refCount;
            return changed;
        }

        /// <summary>Olvida la firma: el siguiente refresco recompone.</summary>
        public void Reset() => _game = null;
    }
}
