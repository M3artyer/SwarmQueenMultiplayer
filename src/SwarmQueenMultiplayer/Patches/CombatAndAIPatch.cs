using System;
using HarmonyLib;
using SwarmQueenMultiplayer.Core;
using SwarmQueenMultiplayer.Sync;

namespace SwarmQueenMultiplayer.Patches
{
    [HarmonyPatch(typeof(UnitController), nameof(UnitController.ApplyDamage),
        new[] { typeof(UnitController.UnitData), typeof(UnitController.UnitData), typeof(AttackConfig) })]
    internal static class ApplyDamageAuthorityPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority;
        }
    }

    [HarmonyPatch(typeof(UnitController), nameof(UnitController.ApplyPoison),
        new[] { typeof(UnitController.UnitData), typeof(float), typeof(float) })]
    internal static class ApplyPoisonAuthorityPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority;
        }
    }

    [HarmonyPatch(typeof(QueenUnit), nameof(QueenUnit.TakeDamage), new[] { typeof(float), typeof(UnitController.UnitData) })]
    internal static class QueenDamageAuthorityPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority;
        }
    }

    [HarmonyPatch(typeof(QueenUnit), nameof(QueenUnit.TakeDamageE), new[] { typeof(float), typeof(UnitController.UnitData) })]
    internal static class QueenDamageEAuthorityPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority;
        }
    }

    [HarmonyPatch(typeof(QueenUnit), nameof(QueenUnit.ApplyPoison), new[] { typeof(float), typeof(float) })]
    internal static class QueenPoisonAuthorityPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority;
        }
    }

    [HarmonyPatch(typeof(UnitController.UnitData), "Die", new Type[] { })]
    internal static class UnitDeathPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority;
        }

        private static void Postfix(UnitController.UnitData __instance)
        {
            if (!SessionContext.IsAuthority || !SessionContext.IsMatchActive || __instance.state?.isAlive != false)
            {
                return;
            }
            var runtime = MultiplayerPlugin.Instance.Runtime;
            runtime.Combat.BroadcastDeath(__instance.unitObject);
        }
    }

    [HarmonyPatch(typeof(QueenUnit), nameof(QueenUnit.Die), new Type[] { })]
    internal static class QueenDeathPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority || SnapshotApplicationScope.IsActive;
        }

        private static void Postfix(QueenUnit __instance)
        {
            if (!SessionContext.IsAuthority || !SessionContext.IsMatchActive)
            {
                return;
            }
            var runtime = MultiplayerPlugin.Instance.Runtime;
            runtime.Combat.BroadcastDeath(__instance.gameObject);
            runtime.Combat.BroadcastMatchResult(__instance.isFriendly ? 2 : 1);
        }
    }

    [HarmonyPatch(typeof(SmartBug), nameof(SmartBug.DealDamage), new Type[] { })]
    internal static class SmartBugDamageAuthorityPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority;
        }
    }

    [HarmonyPatch(typeof(SmartBug), nameof(SmartBug.Die), new[] { typeof(bool) })]
    internal static class SmartBugDeathPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority || SnapshotApplicationScope.IsActive;
        }

        private static void Postfix(SmartBug __instance)
        {
            if (SessionContext.IsAuthority && SessionContext.IsMatchActive)
            {
                MultiplayerPlugin.Instance.Runtime.Combat.BroadcastDeath(__instance.gameObject);
            }
        }
    }

    [HarmonyPatch(typeof(UnitController.UnitData), nameof(UnitController.UnitData.FireProjectile), new[] { typeof(AttackConfig) })]
    internal static class RangedAttackAuthorityPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority;
        }

        private static void Postfix(UnitController.UnitData __instance)
        {
            if (SessionContext.IsAuthority && SessionContext.IsMatchActive)
            {
                MultiplayerPlugin.Instance.Runtime.Combat.BroadcastAttack(__instance);
            }
        }
    }

    [HarmonyPatch(typeof(UnitController.UnitData), nameof(UnitController.UnitData.ProcessMeleeAttack), new[] { typeof(AttackConfig) })]
    internal static class MeleeAttackAuthorityPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority;
        }

        private static void Postfix(UnitController.UnitData __instance)
        {
            if (SessionContext.IsAuthority && SessionContext.IsMatchActive)
            {
                MultiplayerPlugin.Instance.Runtime.Combat.BroadcastAttack(__instance);
            }
        }
    }

    [HarmonyPatch(typeof(HatchedEgg), nameof(HatchedEgg.CreateEgg),
        new[] { typeof(UnityEngine.Vector3), typeof(UnityEngine.Vector3), typeof(CustomUnit), typeof(UnitStats), typeof(AttackConfig), typeof(bool) })]
    internal static class EggCreationAuthorityPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority;
        }
    }
}
