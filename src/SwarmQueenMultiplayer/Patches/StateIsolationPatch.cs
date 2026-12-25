using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SwarmQueenMultiplayer.Core;

namespace SwarmQueenMultiplayer.Patches
{
    [HarmonyPatch]
    internal static class StateIsolationPatch
    {
        // UnitControl writes both slot data and global settings on scene unload.
        // Block progression at its source too, before it changes the in-memory slot.
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(UnitControl), "SaveCurrentSlotData", System.Type.EmptyTypes);
            yield return AccessTools.Method(typeof(UnitControl), "SaveGlobalSettings", System.Type.EmptyTypes);
            yield return AccessTools.Method(typeof(UnitControl), "SaveLevelProgress", new[] { typeof(int), typeof(int) });
            yield return AccessTools.Method(typeof(UnitControl), "UnlockAchievement", new[] { typeof(int) });
            yield return AccessTools.Method(typeof(EndlessWaveManager), "SaveEndlessData", System.Type.EmptyTypes);
        }

        private static bool Prefix()
        {
            return !SessionContext.IsMultiplayer;
        }
    }
}
