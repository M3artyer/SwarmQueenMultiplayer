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
        internal float TotalSeconds;
        internal float RemainingSeconds;
        internal ProductionEntryState State;
    }

    internal sealed class AuthoritativeProductionQueue
    {
        private readonly Dictionary<int, List<ProductionEntry>> _entries = new Dictionary<int, List<ProductionEntry>>
        {
            { 1, new List<ProductionEntry>() },
            { 2, new List<ProductionEntry>() }
        };

        internal event Action<ProductionEntry> WorldHatchRequested;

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

        internal void Complete(ProductionEntry entry)
        {
            if (entry != null && _entries.TryGetValue(entry.OwnerId, out var entries))
            {
                entries.Remove(entry);
            }
        }

        internal IReadOnlyList<ProductionEntry> ForPlayer(int playerId)
        {
            return _entries[playerId];
        }

        internal ProductionEntry Find(int ownerId, int requestId)
        {
            return _entries[ownerId].Find(item => item.RequestId == requestId);
        }

        internal ProductionEntry MatchWorldHatch(UnitController.UnitData unit)
        {
            if (unit == null)
            {
                return null;
            }
            var ownerId = unit.friendly ? 1 : 2;
            var entries = _entries[ownerId];
            return entries.Count > 0 && entries[0].State == ProductionEntryState.WorldHatching && entries[0].UnitType == unit.unitType
                ? entries[0]
                : null;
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
