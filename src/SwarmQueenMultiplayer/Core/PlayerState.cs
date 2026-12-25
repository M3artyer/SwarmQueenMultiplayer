using System.Collections.Generic;

namespace SwarmQueenMultiplayer.Core
{
    internal sealed class PlayerState
    {
        internal readonly int PlayerId;
        internal float Nectar = 100f;
        internal int LastRequestId;
        internal readonly Dictionary<CustomUnit, int> LiveUnits = new Dictionary<CustomUnit, int>();
        internal readonly Dictionary<CustomUnit, int> PendingUnits = new Dictionary<CustomUnit, int>();

        internal PlayerState(int playerId)
        {
            PlayerId = playerId;
        }

        internal int GetCount(CustomUnit unitType)
        {
            return Get(LiveUnits, unitType) + Get(PendingUnits, unitType);
        }

        internal int GetLiveCount(CustomUnit unitType)
        {
            return Get(LiveUnits, unitType);
        }

        internal int GetPendingCount(CustomUnit unitType)
        {
            return Get(PendingUnits, unitType);
        }

        internal int GetHarvesterLiveCount()
        {
            return GetHarvesterCount(LiveUnits);
        }

        internal int GetHarvesterPendingCount()
        {
            return GetHarvesterCount(PendingUnits);
        }

        internal static bool IsHarvester(CustomUnit unitType)
        {
            return unitType == (CustomUnit)19 || unitType == (CustomUnit)20 || unitType == (CustomUnit)21;
        }

        internal void MarkAccepted(CustomUnit unitType)
        {
            Set(PendingUnits, unitType, Get(PendingUnits, unitType) + 1);
        }

        internal void MarkProduced(CustomUnit unitType)
        {
            Set(LiveUnits, unitType, Get(LiveUnits, unitType) + 1);
        }

        internal void CompleteProduction(CustomUnit unitType)
        {
            MarkCancelled(unitType);
            MarkProduced(unitType);
        }

        internal void MarkCancelled(CustomUnit unitType)
        {
            Set(PendingUnits, unitType, System.Math.Max(0, Get(PendingUnits, unitType) - 1));
        }

        internal void MarkDied(CustomUnit unitType)
        {
            Set(LiveUnits, unitType, System.Math.Max(0, Get(LiveUnits, unitType) - 1));
        }

        internal void Reset()
        {
            Nectar = 100f;
            LastRequestId = 0;
            LiveUnits.Clear();
            PendingUnits.Clear();
        }

        private static int GetHarvesterCount(Dictionary<CustomUnit, int> counts)
        {
            return Get(counts, (CustomUnit)19) + Get(counts, (CustomUnit)20) + Get(counts, (CustomUnit)21);
        }

        private static int Get(Dictionary<CustomUnit, int> counts, CustomUnit unitType)
        {
            return counts.TryGetValue(unitType, out var count) ? count : 0;
        }

        private static void Set(Dictionary<CustomUnit, int> counts, CustomUnit unitType, int count)
        {
            counts[unitType] = count;
        }
    }
}
