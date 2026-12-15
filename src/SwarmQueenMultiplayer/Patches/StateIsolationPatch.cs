using HarmonyLib;
using SwarmQueenMultiplayer.Core;

namespace SwarmQueenMultiplayer.Patches
{
    [HarmonyPatch(typeof(UnitControl), nameof(UnitControl.SaveCurrentSlotData))]
    internal static class SaveCurrentSlotDataPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMultiplayer;
        }
    }

    [HarmonyPatch(typeof(EndlessWaveManager), nameof(EndlessWaveManager.SaveEndlessData))]
    internal static class SaveEndlessDataPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMultiplayer;
        }
    }
}
