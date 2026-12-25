using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SwarmQueenMultiplayer.Core;
using UnityEngine;

namespace SwarmQueenMultiplayer.Patches
{
    // These two animations call the same pause/resume methods as the game menu.
    // Only scope a single MoveNext, never the frames between yields.
    [HarmonyPatch]
    internal static class EggMenuMotion
    {
        private static readonly MethodInfo HoverClick = AccessTools.Method(typeof(EggController),
            "HoverClick", new[] { typeof(EggData) });
        private static EggController _moving;
        internal static bool Stepping { get; private set; }

        private static IEnumerable<MethodBase> TargetMethods()
        {
            var args = new[] { typeof(EggData), typeof(float) };
            yield return AccessTools.Method(typeof(EggController), nameof(EggController.EggMove), args);
            yield return AccessTools.Method(typeof(EggController), nameof(EggController.EggMoveAndroid), args);
        }

        private static void Postfix(EggController __instance, ref IEnumerator __result)
        {
            if (SessionContext.IsMatchActive)
                __result = Track(__instance, __result);
        }

        private static IEnumerator Track(EggController controller, IEnumerator animation)
        {
            _moving = controller;
            try
            {
                while (true)
                {
                    var previous = Stepping;
                    Stepping = true;
                    bool more;
                    try { more = animation.MoveNext(); }
                    finally { Stepping = previous; }
                    if (!more) yield break;
                    yield return animation.Current;
                }
            }
            finally
            {
                if (ReferenceEquals(_moving, controller)) _moving = null;
                (animation as System.IDisposable)?.Dispose();
            }
        }

        internal static bool IsMoving(EggController controller) => ReferenceEquals(_moving, controller);

        internal static void Close(EggController controller)
        {
            if (!SessionContext.IsMatchActive || controller == null || !controller.InOpen ||
                IsMoving(controller)) return;
            foreach (var egg in controller.eggList)
            {
                if (!egg.ITISOpen) continue;
                // Use the original collapse path, including its cleanup of children and input.
                HoverClick.Invoke(controller, new object[] { egg });
                return;
            }
        }
    }

    [HarmonyPatch(typeof(EggController), "HandleDragging", new[] { typeof(Vector3), typeof(EggData) })]
    internal static class EggDragPatch
    {
        private static bool Prefix(EggController __instance, EggData __1)
        {
            if (!SessionContext.IsMatchActive) return true;
            // CreatOtherEgg has neither cancel nor mutation choices during the initial hatch.
            return !__instance.InOpen && !EggMenuMotion.IsMoving(__instance) &&
                !(__1.InMutating && __1.Tag == "Harvester");
        }
    }

    [HarmonyPatch(typeof(EggController), "HoverClick", new[] { typeof(EggData) })]
    internal static class EggCollapsePatch
    {
        private static bool Prefix(EggController __instance)
        {
            return !SessionContext.IsMatchActive || !EggMenuMotion.IsMoving(__instance);
        }
    }
}
