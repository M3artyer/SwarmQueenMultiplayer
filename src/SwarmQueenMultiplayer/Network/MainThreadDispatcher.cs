using System;
using System.Collections.Concurrent;

namespace SwarmQueenMultiplayer.Network
{
    internal static class MainThreadDispatcher
    {
        private static readonly ConcurrentQueue<Action> Actions = new ConcurrentQueue<Action>();

        internal static event Action<Exception> Error;

        internal static void Enqueue(Action action)
        {
            if (action != null)
            {
                Actions.Enqueue(action);
            }
        }

        internal static void Drain(int maximumActions = 256)
        {
            for (var i = 0; i < maximumActions && Actions.TryDequeue(out var action); i++)
            {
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
            }
        }
    }
}
