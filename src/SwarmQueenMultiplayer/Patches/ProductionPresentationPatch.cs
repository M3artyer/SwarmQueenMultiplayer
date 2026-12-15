using HarmonyLib;
using SwarmQueenMultiplayer.Core;

namespace SwarmQueenMultiplayer.Patches
{
    [HarmonyPatch(typeof(EggController), "LateUpdate")]
    internal static class ProductionHudPatch
    {
        private static void Prefix()
        {
            if (SessionContext.IsMatchActive)
            {
                MultiplayerPlugin.Instance.Runtime.Production.BeforeHudUpdate();
            }
        }

        private static void Postfix()
        {
            if (SessionContext.IsMatchActive)
            {
                MultiplayerPlugin.Instance.Runtime.Production.AfterHudUpdate();
            }
        }
    }

    [HarmonyPatch(typeof(EggController), "hatch")]
    internal static class OriginalHatchQueuePatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive;
        }
    }

    [HarmonyPatch(typeof(nectar), "AddNectar")]
    internal static class PassiveIncomePatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive;
        }
    }

    [HarmonyPatch(typeof(nectar), "Start")]
    internal static class NectarStartMirrorPatch
    {
        private static void Postfix()
        {
            if (SessionContext.IsMatchActive)
            {
                MultiplayerPlugin.Instance.Runtime.Production.ApplyHostDisplay();
            }
        }
    }
}
