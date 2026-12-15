using System;

namespace SwarmQueenMultiplayer.Sync
{
    internal static class RemoteSpawnScope
    {
        [ThreadStatic]
        private static int _depth;

        internal static bool IsActive => _depth > 0;

        internal static IDisposable Enter()
        {
            return new Scope();
        }

        private sealed class Scope : IDisposable
        {
            private bool _disposed;

            internal Scope()
            {
                _depth++;
            }

            public void Dispose()
            {
                if (_disposed)
                {
                    return;
                }
                _disposed = true;
                _depth--;
            }
        }
    }

    internal static class SnapshotApplicationScope
    {
        [ThreadStatic]
        private static int _depth;

        internal static bool IsActive => _depth > 0;

        internal static IDisposable Enter()
        {
            return new Scope();
        }

        private sealed class Scope : IDisposable
        {
            private bool _disposed;

            internal Scope()
            {
                _depth++;
            }

            public void Dispose()
            {
                if (_disposed)
                {
                    return;
                }
                _disposed = true;
                _depth--;
            }
        }
    }
}
