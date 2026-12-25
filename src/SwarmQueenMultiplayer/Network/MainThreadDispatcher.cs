using System;
using System.Collections.Concurrent;
using System.Threading;

namespace SwarmQueenMultiplayer.Network
{
    internal static class MainThreadDispatcher
    {
        private static readonly ConcurrentQueue<Action> Actions = new ConcurrentQueue<Action>();

        private const int Capacity = 4096;
        private static int _pending;

        internal static event Action<Exception> Error;

        internal static void Enqueue(Action action)
        {
            if (action == null)
            {
                return;
            }
            // Drop before acknowledgement. Reliable datagrams will be retried by the sender.
            if (Interlocked.Increment(ref _pending) > Capacity)
            {
                Interlocked.Decrement(ref _pending);
                return;
            }
            Actions.Enqueue(action);
        }

        internal static void Drain(int maximumActions = 256)
        {
            for (var i = 0; i < maximumActions && Actions.TryDequeue(out var action); i++)
            {
                Interlocked.Decrement(ref _pending);
                try
                {
                    action();
                }
                catch (Exception exception)
                {
                    Error?.Invoke(exception);
                }
            }
        }

        internal static void Clear()
        {
            while (Actions.TryDequeue(out _))
            {
                Interlocked.Decrement(ref _pending);
            }
        }
    }
}
