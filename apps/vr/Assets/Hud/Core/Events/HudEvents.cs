using System;
using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>Something that happened in the app, published on <see cref="HudEvents"/>.</summary>
    public interface IHudEvent
    {
        /// <summary>The name the event has in the log.</summary>
        string Name { get; }

        /// <summary>Adds what may be logged about the event. Nothing else about it is recorded.</summary>
        void Describe(LogFields into);
    }

    /// <summary>Receives every event, whatever its type.</summary>
    public interface IHudEventSink
    {
        void On<T>(in T e) where T : struct, IHudEvent;
    }

    /// <summary>
    /// The typed in-app event bus, for the main thread only. Subscribing or disposing during a publish
    /// is safe: a new subscriber starts with the next publish, a disposed one is not called again.
    /// </summary>
    public sealed class HudEvents
    {
        /// <summary>Told of a handler or sink that threw: event name and exception, once for each of them.</summary>
        public Action<string, Exception> Fault;

        private readonly Dictionary<Type, object> _channels = new Dictionary<Type, object>();
        private readonly Channel<IHudEventSink> _sinks = new Channel<IHudEventSink>();

        public IDisposable Subscribe<T>(Action<T> handler) where T : struct, IHudEvent
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));

            Channel<Action<T>> channel;
            if (_channels.TryGetValue(typeof(T), out object found))
            {
                channel = (Channel<Action<T>>)found;
            }
            else
            {
                channel = new Channel<Action<T>>();
                _channels.Add(typeof(T), channel);
            }

            return channel.Add(handler);
        }

        public IDisposable SubscribeAll(IHudEventSink sink)
        {
            if (sink == null) throw new ArgumentNullException(nameof(sink));
            return _sinks.Add(sink);
        }

        /// <summary>Sinks first, so an event a handler publishes in answer is logged after its cause.</summary>
        public void Publish<T>(in T e) where T : struct, IHudEvent
        {
            // Both are read before anything runs: a subscription made during this publish waits for the next.
            Subscription<IHudEventSink>[] sinks = _sinks.Items;
            Subscription<Action<T>>[] handlers = _channels.TryGetValue(typeof(T), out object found)
                ? ((Channel<Action<T>>)found).Items
                : null;

            for (int i = 0; i < sinks.Length; i++)
            {
                Subscription<IHudEventSink> sink = sinks[i];
                if (sink.Disposed) continue;
                try { sink.Handler.On(in e); }
                catch (Exception error) { Report(sink, e.Name, error); }
            }

            if (handlers == null) return;
            for (int i = 0; i < handlers.Length; i++)
            {
                Subscription<Action<T>> handler = handlers[i];
                if (handler.Disposed) continue;
                try { handler.Handler(e); }
                catch (Exception error) { Report(handler, e.Name, error); }
            }
        }

        private void Report<THandler>(Subscription<THandler> subscription, string name, Exception error)
        {
            if (subscription.Faulted) return;
            subscription.Faulted = true;
            try { Fault?.Invoke(name, error); }
            catch (Exception) { /* A failing fault handler must not stop the other subscribers. */ }
        }

        /// <summary>The subscribers of one kind. The array is replaced on change, never written to.</summary>
        private sealed class Channel<THandler>
        {
            public Subscription<THandler>[] Items = Array.Empty<Subscription<THandler>>();

            public Subscription<THandler> Add(THandler handler)
            {
                var added = new Subscription<THandler>(this, handler);
                var next = new Subscription<THandler>[Items.Length + 1];
                Array.Copy(Items, next, Items.Length);
                next[Items.Length] = added;
                Items = next;
                return added;
            }

            public void Remove(Subscription<THandler> subscription)
            {
                int index = Array.IndexOf(Items, subscription);
                if (index < 0) return;

                var next = new Subscription<THandler>[Items.Length - 1];
                Array.Copy(Items, 0, next, 0, index);
                Array.Copy(Items, index + 1, next, index, next.Length - index);
                Items = next;
            }
        }

        private sealed class Subscription<THandler> : IDisposable
        {
            public readonly THandler Handler;
            public bool Faulted;
            public bool Disposed { get; private set; }

            private readonly Channel<THandler> _channel;

            public Subscription(Channel<THandler> channel, THandler handler)
            {
                _channel = channel;
                Handler = handler;
            }

            public void Dispose()
            {
                if (Disposed) return;
                Disposed = true;
                _channel.Remove(this);
            }
        }
    }
}
