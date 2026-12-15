using HarmonyLib;
using SwarmQueenMultiplayer.Core;

namespace SwarmQueenMultiplayer.Patches
{
    /// <summary>
    /// The retail game credits every harvested deposit into one shared wallet
    /// (nectar.NectarNum). In a 1v1 both sides harvest, so the shared wallet can never be the
    /// authoritative balance of either player. The deposit is allowed to run once so the value
    /// is produced by the original code, then the delta is taken out again and routed to the
    /// owner's ledger and to that owner's display field.
    /// </summary>
    [HarmonyPatch(typeof(Unit_Harvester), "DepositNectar")]
    internal static class EconomyIncomePatch
    {
        internal struct WalletSnapshot
        {
            internal int Shared;
            internal float Enemy;
        }

        private static bool Prefix(Unit_Harvester __instance, out WalletSnapshot __state)
        {
            __state = new WalletSnapshot();
            if (!SessionContext.IsMatchActive || !SessionContext.IsAuthority || __instance.unitData == null)
            {
                return true;
            }
            __state.Shared = GameEconomy.NectarNum;
            __state.Enemy = Queen_E_AI.Nectar;
            return true;
        }

        private static void Postfix(Unit_Harvester __instance, WalletSnapshot __state)
        {
            if (!SessionContext.IsMatchActive || !SessionContext.IsAuthority || __instance.unitData == null)
            {
                return;
            }
            var sharedDelta = GameEconomy.NectarNum - __state.Shared;
            var enemyDelta = Queen_E_AI.Nectar - __state.Enemy;
            if (sharedDelta == 0 && enemyDelta == 0)
            {
                return;
            }

            // Undo the game's own credit before routing it to the owning player's ledger.
            GameEconomy.NectarNum = __state.Shared;
            Queen_E_AI.Nectar = __state.Enemy;

            var runtime = MultiplayerPlugin.Instance?.Runtime;
            if (runtime == null)
            {
                return;
            }
            var friendly = __instance.unitData.friendly;
            var ownerId = friendly ? 1 : 2;
            var ledger = runtime.Production.Ledger.ForPlayer(ownerId);
            ledger.Nectar += sharedDelta + enemyDelta;
            runtime.Production.ApplyHostDisplay();
            runtime.Production.BroadcastEconomy();
            MultiplayerPlugin.Log?.LogInfo(
                $"nectar income routed: side={SideName(ownerId)} owner={ownerId} delta={sharedDelta + enemyDelta} ledger={ledger.Nectar}.");
        }

        private static string SideName(int ownerId)
        {
            return ownerId == 1 ? "host" : "client";
        }
    }
}
