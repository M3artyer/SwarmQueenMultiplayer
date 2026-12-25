using System.Collections;
using HarmonyLib;
using SwarmQueenMultiplayer.Core;
using UnityEngine;

namespace SwarmQueenMultiplayer.Patches
{
    [HarmonyPatch(typeof(UnitController), nameof(UnitController.CreateUnit),
        new[] { typeof(CustomUnit), typeof(Vector3), typeof(UnitStats), typeof(AttackConfig), typeof(bool) })]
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
            var hatch = runtime.Production.GetWorldHatchForHostUnit(__result);
            var requestId = hatch?.RequestId ?? 0;
            if (!runtime.Registry.RegisterHostUnit(__result, out var entityId, requestId))
            {
                MultiplayerPlugin.Log?.LogInfo($"unit not registered (already known or rejected): type={__result.unitType} friendly={__result.friendly}.");
                return;
            }
            MultiplayerPlugin.Log?.LogInfo($"host unit spawned: entityId={entityId} request={requestId} type={__result.unitType} friendly={__result.friendly}.");
            runtime.Production.HandleHostUnitCreated(__result, hatch);
            if (SessionContext.IsSceneReady)
            {
                runtime.BroadcastSpawn(entityId);
            }
        }
    }

    [HarmonyPatch(typeof(HatchedEgg), "EggLifeCycle",
        new[] { typeof(Vector3), typeof(Vector3), typeof(CustomUnit), typeof(UnitStats), typeof(AttackConfig), typeof(bool) })]
    internal static class WorldHatchCoroutinePatch
    {
        private static void Postfix(ref IEnumerator __result)
        {
            if (SessionContext.IsMatchActive && SessionContext.IsAuthority)
            {
                var production = MultiplayerPlugin.Instance?.Runtime?.Production;
                if (production != null)
                {
                    __result = production.AttachWorldHatch(__result);
                }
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
