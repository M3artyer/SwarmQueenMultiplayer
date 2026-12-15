using HarmonyLib;
using SwarmQueenMultiplayer.Core;
using SwarmQueenMultiplayer.Sync;

namespace SwarmQueenMultiplayer.Patches
{
    [HarmonyPatch(typeof(UnitController), nameof(UnitController.ApplyDamage))]
    internal static class ApplyDamageAuthorityPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority;
        }
    }

    [HarmonyPatch(typeof(UnitController), nameof(UnitController.ApplyPoison))]
    internal static class ApplyPoisonAuthorityPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority;
        }
    }

    [HarmonyPatch(typeof(QueenUnit), nameof(QueenUnit.TakeDamage))]
    internal static class QueenDamageAuthorityPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority;
        }
    }

    [HarmonyPatch(typeof(QueenUnit), nameof(QueenUnit.TakeDamageE))]
    internal static class QueenDamageEAuthorityPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority;
        }
    }

    [HarmonyPatch(typeof(QueenUnit), nameof(QueenUnit.ApplyPoison))]
    internal static class QueenPoisonAuthorityPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority;
        }
    }

    [HarmonyPatch(typeof(UnitController.UnitData), "Die")]
    internal static class UnitDeathPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority;
        }

        private static void Postfix(UnitController.UnitData __instance)
        {
            if (!SessionContext.IsAuthority || !SessionContext.IsMatchActive)
            {
                return;
            }
            var runtime = MultiplayerPlugin.Instance.Runtime;
            runtime.Combat.BroadcastDeath(__instance.unitObject);
            runtime.Production.MarkDied(__instance.friendly ? 1 : 2, __instance.unitType);
        }
    }

    [HarmonyPatch(typeof(QueenUnit), nameof(QueenUnit.Die))]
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

    [HarmonyPatch(typeof(SmartBug), nameof(SmartBug.DealDamage))]
    internal static class SmartBugDamageAuthorityPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority;
        }
    }

    [HarmonyPatch(typeof(SmartBug), nameof(SmartBug.Die))]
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

    [HarmonyPatch(typeof(UnitController.UnitData), nameof(UnitController.UnitData.FireProjectile))]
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

    [HarmonyPatch(typeof(UnitController.UnitData), nameof(UnitController.UnitData.ProcessMeleeAttack))]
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

    [HarmonyPatch(typeof(HatchedEgg), nameof(HatchedEgg.CreateEgg))]
    internal static class EggCreationAuthorityPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority;
        }
    }
}
