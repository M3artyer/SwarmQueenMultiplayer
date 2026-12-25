using System;
using HarmonyLib;
using SwarmQueenMultiplayer.Core;
using UnityEngine;

namespace SwarmQueenMultiplayer.Patches
{
    [HarmonyPatch(typeof(Time), "set_timeScale")]
    internal static class AuthoritativeTimeScalePatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || TimeControlCoordinator.IsApplying;
        }
    }

    [HarmonyPatch(typeof(Button_Quick), "SetButtonState")]
    internal static class QuickSpeedVotePatch
    {
        private static bool Prefix(bool __0)
        {
            if (!SessionContext.IsMatchActive)
            {
                return true;
            }
            MultiplayerPlugin.Instance.Runtime.TimeControl.RequestQuickSpeed(__0);
            return false;
        }
    }

    [HarmonyPatch(typeof(EggController), "PauseGame", new Type[] { })]
    internal static class PauseVotePatch
    {
        private static bool Prefix()
        {
            if (!SessionContext.IsMatchActive || EggMenuMotion.Stepping)
            {
                return true;
            }
            MultiplayerPlugin.Instance.Runtime.TimeControl.RequestPause(true);
            return false;
        }
    }

    [HarmonyPatch(typeof(EggController), "PauseGame", new Type[] { typeof(bool), typeof(string), typeof(bool) })]
    internal static class PauseOverloadVotePatch
    {
        private static bool Prefix(bool __0)
        {
            if (!SessionContext.IsMatchActive)
            {
                return true;
            }
            MultiplayerPlugin.Instance.Runtime.TimeControl.RequestPause(__0);
            return false;
        }
    }

    [HarmonyPatch(typeof(EggController), "ResumeGame")]
    internal static class ResumeVotePatch
    {
        private static bool Prefix()
        {
            if (!SessionContext.IsMatchActive || EggMenuMotion.Stepping)
            {
                return true;
            }
            MultiplayerPlugin.Instance.Runtime.TimeControl.RequestPause(false);
            return false;
        }
    }
}
