using System;
using System.Collections.Generic;

namespace SwarmQueenMultiplayer.Core
{
    internal enum ProductionEntryState : byte
    {
        Queued = 1,
        Producing,
        WorldHatching
    }

    internal sealed class ProductionEntry
    {
        internal int OwnerId;
        internal int RequestId;
        internal CustomUnit UnitType;
        internal float Cost;
        internal float TotalSeconds;
        internal float RemainingSeconds;
        internal ProductionEntryState State;
        internal bool HatchAttached;
        internal float WorldHatchElapsed;
    }

    internal sealed class AuthoritativeProductionQueue
    {
        private readonly Dictionary<int, List<ProductionEntry>> _entries = new Dictionary<int, List<ProductionEntry>>
        {
            { 1, new List<ProductionEntry>() },
            { 2, new List<ProductionEntry>() }
        };

        internal event Action<ProductionEntry> WorldHatchRequested;
        internal event Action<ProductionEntry> WorldHatchTimedOut;

        private const float WorldHatchTimeoutSeconds = 30f;

        internal void Add(ProductionEntry entry)
        {
            entry.State = ProductionEntryState.Queued;
            _entries[entry.OwnerId].Add(entry);
        }

        internal void Tick(float deltaTime)
        {
            TickPlayer(1, deltaTime);
            TickPlayer(2, deltaTime);
        }

        internal bool Complete(ProductionEntry entry)
        {
            return IsCurrentWorldHatch(entry) && _entries[entry.OwnerId].Remove(entry);
        }

        internal IReadOnlyList<ProductionEntry> ForPlayer(int playerId)
        {
            return _entries[playerId];
        }

        internal ProductionEntry Find(int ownerId, int requestId)
        {
            return _entries[ownerId].Find(item => item.RequestId == requestId);
        }

        internal bool IsCurrentWorldHatch(ProductionEntry entry)
        {
            if (entry == null || !_entries.TryGetValue(entry.OwnerId, out var entries))
            {
                return false;
            }
            return entries.Count > 0 && ReferenceEquals(entries[0], entry) && entry.State == ProductionEntryState.WorldHatching;
        }

        internal void Clear()
        {
            _entries[1].Clear();
            _entries[2].Clear();
        }

        private void TickPlayer(int playerId, float deltaTime)
        {
            var entries = _entries[playerId];
            if (entries.Count == 0)
            {
                return;
            }
            var current = entries[0];
            if (current.State == ProductionEntryState.Queued)
            {
                current.State = ProductionEntryState.Producing;
            }
            if (current.State == ProductionEntryState.WorldHatching)
            {
                current.WorldHatchElapsed += deltaTime;
                if (current.WorldHatchElapsed >= WorldHatchTimeoutSeconds)
                {
                    WorldHatchTimedOut?.Invoke(current);
                }
                return;
            }
            if (current.State != ProductionEntryState.Producing)
            {
                return;
            }
            current.RemainingSeconds = Math.Max(0f, current.RemainingSeconds - deltaTime);
            if (current.RemainingSeconds > 0f)
            {
                return;
            }
            current.State = ProductionEntryState.WorldHatching;
            WorldHatchRequested?.Invoke(current);
        }
    }
}
