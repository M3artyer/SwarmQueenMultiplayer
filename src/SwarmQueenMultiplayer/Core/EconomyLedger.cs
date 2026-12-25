namespace SwarmQueenMultiplayer.Core
{
    internal sealed class EconomyLedger
    {
        internal readonly PlayerState Host = new PlayerState(1);
        internal readonly PlayerState Client = new PlayerState(2);

        internal PlayerState ForPlayer(int playerId)
        {
            return playerId == 1 ? Host : Client;
        }

        internal void Reset()
        {
            Host.Reset();
            Client.Reset();
        }

        internal bool CanProduce(int playerId, CustomUnit unitType, out SpawnRejectionReason reason)
        {
            reason = SpawnRejectionReason.None;
            if (!System.Enum.IsDefined(typeof(CustomUnit), unitType) || unitType == CustomUnit.None)
            {
                reason = SpawnRejectionReason.InvalidUnit;
                return false;
            }
            var config = UnitConfigManager.GetConfig(unitType);
            if (config == null || config.GetBaseStats() == null)
            {
                reason = SpawnRejectionReason.InvalidUnit;
                return false;
            }
            var player = ForPlayer(playerId);
            var stats = config.GetBaseStats();
            if (PlayerState.IsHarvester(unitType))
            {
                var controller = EggController.Instance;
                var limit = controller == null ? 12 : controller.maxHarvesterUpNum;
                if (player.GetHarvesterLiveCount() + player.GetHarvesterPendingCount() >= limit)
                {
                    reason = SpawnRejectionReason.UnitLimit;
                    return false;
                }
            }
            else if (stats.Maxcost > 0 && player.GetCount(unitType) >= stats.Maxcost)
            {
                reason = SpawnRejectionReason.UnitLimit;
                return false;
            }
            if (player.Nectar < stats.cost)
            {
                reason = SpawnRejectionReason.InsufficientNectar;
                return false;
            }
            return true;
        }
    }

    internal enum SpawnRejectionReason : byte
    {
        None,
        NotReady,
        InvalidUnit,
        InsufficientNectar,
        UnitLimit,
        ProductionQueue,
        InternalError
    }
}
