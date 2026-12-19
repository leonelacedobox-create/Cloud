using System;
using System.Collections.Generic;
using Retaguardia.Core.Diagnostics;

namespace Retaguardia.Core.Events
{
    /// <summary>
    /// Bus de eventos tipado y sin asignaciones en estado estable. Los eventos son structs.
    /// Dos tipos de consumidor:
    ///  - Suscriptores de simulación (<see cref="Subscribe{T}"/>): se invocan en el acto,
    ///    dentro del ciclo, en orden de suscripción (determinista). Sus excepciones detienen
    ///    la simulación como cualquier falla de subsistema.
    ///  - Búferes de presentación (<see cref="CreateBuffer{T}"/>): la UI, el audio y la
    ///    telemetría los vacían a su ritmo de cuadro; nunca ejecutan código dentro del ciclo.
    /// </summary>
    public sealed class EventBus
    {
        public const int MaxCascadeDepth = 16;

        private readonly Dictionary<Type, IEventChannel> _channels = new Dictionary<Type, IEventChannel>();

        public long TotalPublished { get; private set; }

        public EventChannel<T> Channel<T>() where T : struct
        {
            IEventChannel channel;
            if (!_channels.TryGetValue(typeof(T), out channel))
            {
                channel = new EventChannel<T>(this);
                _channels.Add(typeof(T), channel);
            }

            return (EventChannel<T>)channel;
        }

        public void Subscribe<T>(Action<T> handler) where T : struct => Channel<T>().Subscribe(handler);

        public bool Unsubscribe<T>(Action<T> handler) where T : struct => Channel<T>().Unsubscribe(handler);

        public void Publish<T>(T gameEvent) where T : struct => Channel<T>().Publish(gameEvent);

        /// <summary>Búfer circular para la capa de presentación. Si se llena, descarta lo más antiguo.</summary>
        public EventBuffer<T> CreateBuffer<T>(int capacity = 256) where T : struct => Channel<T>().CreateBuffer(capacity);

        public long PublishedCount<T>() where T : struct
        {
            IEventChannel channel;
            return _channels.TryGetValue(typeof(T), out channel) ? channel.Published : 0;
        }

        internal void CountPublish() => TotalPublished++;
    }

    internal interface IEventChannel
    {
        long Published { get; }
    }

    public sealed class EventChannel<T> : IEventChannel where T : struct
    {
        private readonly EventBus _bus;
        private readonly List<Action<T>> _handlers = new List<Action<T>>();
        private readonly List<EventBuffer<T>> _buffers = new List<EventBuffer<T>>();
        private int _depth;

        internal EventChannel(EventBus bus)
        {
            _bus = bus;
        }

        public long Published { get; private set; }

        public int SubscriberCount => _handlers.Count;

        public void Subscribe(Action<T> handler)
        {
            Guard.NotNull(handler, nameof(handler));
            _handlers.Add(handler);
        }

        public bool Unsubscribe(Action<T> handler) => _handlers.Remove(handler);

        public EventBuffer<T> CreateBuffer(int capacity)
        {
            var buffer = new EventBuffer<T>(capacity, this);
            _buffers.Add(buffer);
            return buffer;
        }

        internal void RemoveBuffer(EventBuffer<T> buffer) => _buffers.Remove(buffer);

        public void Publish(T gameEvent)
        {
            if (_depth >= EventBus.MaxCascadeDepth)
            {
                throw new InvalidOperationException("Cascada de eventos " + typeof(T).Name + " supera " + EventBus.MaxCascadeDepth + " niveles.");
            }

            Published++;
            _bus.CountPublish();
            for (int i = 0; i < _buffers.Count; i++)
            {
                _buffers[i].Append(gameEvent);
            }

            _depth++;
            try
            {
                // Las suscripciones añadidas durante la difusión no reciben este evento.
                int count = _handlers.Count;
                for (int i = 0; i < count && i < _handlers.Count; i++)
                {
                    _handlers[i](gameEvent);
                }
            }
            finally
            {
                _depth--;
            }
        }
    }

    /// <summary>Cola circular de eventos para consumo por cuadro (presentación).</summary>
    public sealed class EventBuffer<T> where T : struct
    {
        private readonly T[] _items;
        private readonly EventChannel<T> _owner;
        private int _head;
        private int _count;

        internal EventBuffer(int capacity, EventChannel<T> owner)
        {
            Guard.InRange(capacity, 1, 1 << 20, nameof(capacity));
            _items = new T[capacity];
            _owner = owner;
        }

        public int Count => _count;

        public int Capacity => _items.Length;

        /// <summary>Eventos perdidos por desbordamiento (consumidor demasiado lento).</summary>
        public long Dropped { get; private set; }

        internal void Append(in T item)
        {
            int index = (_head + _count) % _items.Length;
            _items[index] = item;
            if (_count < _items.Length)
            {
                _count++;
            }
            else
            {
                _head = (_head + 1) % _items.Length;
                Dropped++;
            }
        }

        public bool TryDequeue(out T item)
        {
            if (_count == 0)
            {
                item = default;
                return false;
            }

            item = _items[_head];
            _items[_head] = default;
            _head = (_head + 1) % _items.Length;
            _count--;
            return true;
        }

        /// <summary>Vacía en la lista dada (que no se limpia) y devuelve cuántos añadió.</summary>
        public int Drain(List<T> into)
        {
            int n = 0;
            T item;
            while (TryDequeue(out item))
            {
                into.Add(item);
                n++;
            }

            return n;
        }

        public void Clear()
        {
            while (_count > 0) TryDequeue(out _);
        }

        /// <summary>Deja de recibir eventos.</summary>
        public void Detach() => _owner.RemoveBuffer(this);
    }
}
