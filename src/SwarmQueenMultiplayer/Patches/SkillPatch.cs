using System.Reflection;
using HarmonyLib;
using SwarmQueenMultiplayer.Core;
using UnityEngine;

namespace SwarmQueenMultiplayer.Patches
{
    [HarmonyPatch(typeof(NeurotoxinShow), "DropNeurotoxin")]
    internal static class NeurotoxinDropPatch
    {
        private static readonly MethodInfo LateTask = AccessTools.Method(typeof(NeurotoxinShow), "LateTask");

        private static bool Prefix(NeurotoxinShow __instance)
        {
            if (!SessionContext.IsMatchActive || SessionContext.IsAuthority)
            {
                return true;
            }
            if (!__instance.InHold || __instance.Cooldown > 0f || __instance.Neurotoxin == null)
            {
                return false;
            }
            var rect = __instance.Neurotoxin.GetComponent<RectTransform>();
            if (rect == null)
            {
                return false;
            }
            Vector2 target = rect.TransformPoint(Vector2.zero);
            if (!MultiplayerPlugin.Instance.Runtime.Skills.RequestNeurotoxin(target))
            {
                return false;
            }

            __instance.InHold = false;
            __instance.Neurotoxin.gameObject.SetActive(false);
            __instance.Neurotoxin1.gameObject.SetActive(true);
            var targetAnimator = __instance.Neurotoxin1.GetComponent<Animator>();
            if (targetAnimator != null)
            {
                targetAnimator.enabled = true;
                targetAnimator.Play("Target_Toxin");
            }
            __instance.CanMove = false;
            __instance.Cooldown = 60f;
            __instance.Warning.SetActive(false);
            __instance.StartCoroutine((System.Collections.IEnumerator)LateTask.Invoke(__instance, null));
            return false;
        }
    }

    [HarmonyPatch(typeof(NeurotoxinShow), "SpawnAndMoveDirectly")]
    internal static class NeurotoxinSpawnPatch
    {
        private static bool Prefix(Vector2 startPos, Vector2 targetPos, bool friend, out bool __state)
        {
            __state = false;
            if (!SessionContext.IsMatchActive)
            {
                return true;
            }
            var skills = MultiplayerPlugin.Instance.Runtime.Skills;
            if (SessionContext.IsAuthority)
            {
                if (skills.IsExecutingRemote || !friend || !Mathf.Approximately(startPos.x, -10f))
                {
                    return true;
                }
                __state = skills.CanCastLeft;
                return __state;
            }
            if (skills.IsApplyingRemoteVisual)
            {
                return true;
            }
            skills.RequestNeurotoxin(targetPos);
            return false;
        }

        private static void Postfix(Vector2 targetPos, bool __state)
        {
            if (__state)
            {
                MultiplayerPlugin.Instance.Runtime.Skills.CompleteHostLeftCast(targetPos);
            }
        }
    }
}
