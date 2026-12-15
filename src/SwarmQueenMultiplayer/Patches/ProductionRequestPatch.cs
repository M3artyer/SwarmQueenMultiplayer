using HarmonyLib;
using SwarmQueenMultiplayer.Core;

namespace SwarmQueenMultiplayer.Patches
{
    [HarmonyPatch(typeof(EggController), nameof(EggController.AddNewUnitInQueue))]
    internal static class ProductionRequestPatch
    {
        private static bool Prefix(CustomUnit unit)
        {
            if (!SessionContext.IsMatchActive)
            {
                return true;
            }
            MultiplayerPlugin.Instance.Runtime.Production.RequestSpawn(unit);
            return false;
        }
    }
}
