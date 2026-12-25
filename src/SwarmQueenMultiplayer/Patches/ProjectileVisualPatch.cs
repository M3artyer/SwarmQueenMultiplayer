using HarmonyLib;
using SwarmQueenMultiplayer.Core;
using SwarmQueenMultiplayer.Sync;
using UnityEngine;

namespace SwarmQueenMultiplayer.Patches
{
    [HarmonyPatch(typeof(SmartBugPool), nameof(SmartBugPool.SpawnBug),
        new[] { typeof(UnitController.UnitData), typeof(Transform), typeof(bool), typeof(float), typeof(float), typeof(GameObject) })]
    internal static class SmartBugCreationPatch
    {
        private static bool Prefix(SmartBugPool __instance, out int __state)
        {
            __state = -1;
            if (!SessionContext.IsMatchActive)
            {
                return true;
            }
            if (SessionContext.IsAuthority)
            {
                __state = __instance.activeBugs.Count;
                return true;
            }
            return RemoteSpawnScope.IsActive;
        }

        private static void Postfix(SmartBugPool __instance, int __state)
        {
            if (!SessionContext.IsAuthority || !SessionContext.IsMatchActive || __state < 0 || __instance.activeBugs.Count <= __state)
            {
                return;
            }
            var bug = __instance.activeBugs[__state];
            var runtime = MultiplayerPlugin.Instance.Runtime;
            if (runtime.Registry.RegisterHostSmartBug(bug, out var entityId) && SessionContext.IsSceneReady)
            {
                runtime.BroadcastSpawn(entityId);
            }
        }
    }

    [HarmonyPatch(typeof(SmartBugPool), nameof(SmartBugPool.ReturnBug), new[] { typeof(SmartBug) })]
    internal static class SmartBugRecyclePatch
    {
        private static void Prefix(SmartBug bug)
        {
            if (SessionContext.IsMatchActive && !SessionContext.IsAuthority && bug != null)
            {
                bug.GetComponent<NetworkPuppet>()?.RestoreSimulation();
            }
        }

        private static void Postfix(SmartBug bug)
        {
            if (!SessionContext.IsMatchActive || bug == null)
            {
                return;
            }
            var runtime = MultiplayerPlugin.Instance.Runtime;
            if (SessionContext.IsAuthority)
            {
                runtime.Combat.BroadcastDeath(bug.gameObject);
            }
            else
            {
                runtime.Registry.Remove(bug.gameObject);
            }
        }
    }

    [HarmonyPatch(typeof(ProjectileController), nameof(ProjectileController.SpawnProjectile),
        new[] { typeof(UnitController.UnitData), typeof(Vector3), typeof(AttackConfig), typeof(float), typeof(Vector2) })]
    internal static class ProjectileCreationPatch
    {
        private static bool Prefix(ProjectileController __instance, out int __state)
        {
            __state = -1;
            if (!SessionContext.IsMatchActive)
            {
                return true;
            }
            if (SessionContext.IsAuthority)
            {
                __state = __instance.activeProjectiles.Count;
                return true;
            }
            return RemoteSpawnScope.IsActive;
        }

        private static void Postfix(ProjectileController __instance, float attackerFacing, Vector2 randomOffset, int __state)
        {
            if (!SessionContext.IsAuthority || !SessionContext.IsMatchActive || __state < 0 || __instance.activeProjectiles.Count <= __state)
            {
                return;
            }
            var projectile = __instance.activeProjectiles[__state];
            var runtime = MultiplayerPlugin.Instance.Runtime;
            if (runtime.Registry.RegisterHostProjectile(projectile, attackerFacing, randomOffset, out var entityId) && SessionContext.IsSceneReady)
            {
                runtime.BroadcastSpawn(entityId);
            }
        }
    }

    [HarmonyPatch(typeof(ProjectileController), "FixedUpdate")]
    internal static class ProjectileUpdateAuthorityPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority;
        }
    }

    [HarmonyPatch(typeof(ProjectileController), "HitTarget", new[] { typeof(ProjectileData) })]
    internal static class ProjectileHitAuthorityPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority;
        }
    }

    [HarmonyPatch(typeof(ProjectileController), nameof(ProjectileController.RecycleToPool), new[] { typeof(ProjectileData) })]
    internal static class ProjectileRecyclePatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority || SnapshotApplicationScope.IsActive;
        }

        private static void Postfix(ProjectileData data)
        {
            if (SessionContext.IsAuthority && SessionContext.IsMatchActive && data?.projectileObj != null)
            {
                MultiplayerPlugin.Instance.Runtime.Combat.BroadcastDeath(data.projectileObj);
            }
        }
    }

    [HarmonyPatch(typeof(ProjectileController), nameof(ProjectileController.DestroyProjectile), new[] { typeof(GameObject) })]
    internal static class ProjectileDestroyPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority;
        }

        private static void Postfix(GameObject projectileObj)
        {
            if (SessionContext.IsAuthority && SessionContext.IsMatchActive && projectileObj != null)
            {
                MultiplayerPlugin.Instance.Runtime.Combat.BroadcastDeath(projectileObj);
            }
        }
    }
}
