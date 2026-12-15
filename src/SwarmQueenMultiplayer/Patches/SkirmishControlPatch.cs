using HarmonyLib;
using SwarmQueenMultiplayer.Core;
using UnityEngine;

namespace SwarmQueenMultiplayer.Patches
{
    [HarmonyPatch(typeof(Queen_E_AI), "Update")]
    internal static class QueenAiDecisionPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive;
        }
    }

    [HarmonyPatch(typeof(SimpleLevelEnemySpawner), "Start")]
    internal static class LevelEnemySpawnerPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive;
        }
    }

    [HarmonyPatch(typeof(UnitController), "Update")]
    internal static class AuthoritativeUnitUpdatePatch
    {
        private static bool Prefix()
        {
            return SessionContext.IsSimulationAllowed;
        }
    }

    [HarmonyPatch(typeof(Unit_Harvester), "Update")]
    internal static class AuthoritativeHarvesterUpdatePatch
    {
        private static bool Prefix()
        {
            return SessionContext.IsSimulationAllowed;
        }
    }

    [HarmonyPatch(typeof(QueenUnit), "Update")]
    internal static class AuthoritativeQueenUpdatePatch
    {
        private static bool Prefix()
        {
            return SessionContext.IsSimulationAllowed || SessionContext.Phase == MatchPhase.Ended;
        }
    }

    [HarmonyPatch(typeof(QueenUnit), "Update")]
    internal static class MatchResultPresentationPatch
    {
        private static readonly AccessTools.FieldRef<QueenUnit, bool> IsFallMenuActive = AccessTools.FieldRefAccess<QueenUnit, bool>("isFallMenuActive");

        private static void Postfix(QueenUnit __instance)
        {
            if (!SessionContext.IsMatchActive || SessionContext.IsAuthority || SessionContext.Phase != MatchPhase.Ended || !IsFallMenuActive(__instance))
            {
                return;
            }
            var won = MultiplayerPlugin.Instance.Runtime.Combat.WinnerPlayerId == SessionContext.LocalPlayerId;
            __instance.text.text = won ? "胜利\n>:)" : "失败\n>:(";
            __instance.text.color = won ? Color.yellow : Color.red;
        }
    }

    [HarmonyPatch(typeof(UnitAir), "Update")]
    internal static class AuthoritativeAirUpdatePatch
    {
        private static bool Prefix()
        {
            return SessionContext.IsSimulationAllowed;
        }
    }

    [HarmonyPatch(typeof(SmartBug), "FixedUpdate")]
    internal static class AuthoritativeSmartBugUpdatePatch
    {
        private static bool Prefix()
        {
            return SessionContext.IsSimulationAllowed;
        }
    }
}
