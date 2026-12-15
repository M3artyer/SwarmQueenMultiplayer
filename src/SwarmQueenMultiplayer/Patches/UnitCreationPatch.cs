using HarmonyLib;
using SwarmQueenMultiplayer.Core;

namespace SwarmQueenMultiplayer.Patches
{
    [HarmonyPatch(typeof(UnitController), nameof(UnitController.CreateUnit))]
    internal static class UnitCreationPatch
    {
        private static void Postfix(UnitController.UnitData __result)
        {
            if (!SessionContext.IsMatchActive || !SessionContext.IsAuthority || __result == null)
            {
                return;
            }
            var runtime = MultiplayerPlugin.Instance?.Runtime;
            if (runtime == null)
            {
                return;
            }
            var requestId = runtime.Production.GetRequestIdForHostUnit(__result);
            if (!runtime.Registry.RegisterHostUnit(__result, out var entityId, requestId))
            {
                MultiplayerPlugin.Log?.LogInfo($"unit not registered (already known or rejected): type={__result.unitType} friendly={__result.friendly}.");
                return;
            }
            MultiplayerPlugin.Log?.LogInfo($"host unit spawned: entityId={entityId} request={requestId} type={__result.unitType} friendly={__result.friendly}.");
            runtime.Production.HandleHostUnitCreated(__result);
            if (SessionContext.IsSceneReady)
            {
                runtime.BroadcastSpawn(entityId);
            }
        }
    }

    [HarmonyPatch(typeof(QueenUnit), "Start")]
    internal static class QueenCreationPatch
    {
        private static void Postfix(QueenUnit __instance)
        {
            if (!SessionContext.IsAuthority || !SessionContext.IsMatchActive)
            {
                return;
            }
            var runtime = MultiplayerPlugin.Instance?.Runtime;
            if (runtime != null && runtime.Registry.RegisterHostQueen(__instance, out var entityId) && SessionContext.IsSceneReady)
            {
                runtime.BroadcastSpawn(entityId);
            }
        }
    }
}
