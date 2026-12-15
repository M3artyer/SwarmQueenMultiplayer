using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SwarmQueenMultiplayer.Core;
using SwarmQueenMultiplayer.Sync;

namespace SwarmQueenMultiplayer.Patches
{
    [HarmonyPatch(typeof(SmartBugPool), nameof(SmartBugPool.SpawnBug))]
    internal static class SmartBugCreationPatch
    {
        private static bool Prefix(ref HashSet<SmartBug> __state)
        {
            if (!SessionContext.IsMatchActive)
            {
                return true;
            }
            if (SessionContext.IsAuthority)
            {
                __state = new HashSet<SmartBug>(SmartBugPool.Instance.activeBugs);
                return true;
            }
            return RemoteSpawnScope.IsActive;
        }

        private static void Postfix(HashSet<SmartBug> __state)
        {
            if (!SessionContext.IsAuthority || !SessionContext.IsMatchActive || __state == null)
            {
                return;
            }
            var bug = SmartBugPool.Instance.activeBugs.FirstOrDefault(item => !__state.Contains(item));
            if (bug == null)
            {
                return;
            }
            var runtime = MultiplayerPlugin.Instance.Runtime;
            if (runtime.Registry.RegisterHostSmartBug(bug, out var entityId) && SessionContext.IsSceneReady)
            {
                runtime.BroadcastSpawn(entityId);
            }
        }
    }

    [HarmonyPatch(typeof(SmartBugPool), nameof(SmartBugPool.ReturnBug))]
    internal static class SmartBugRecyclePatch
    {
        private static void Postfix(SmartBug bug)
        {
            if (SessionContext.IsAuthority && SessionContext.IsMatchActive && bug != null)
            {
                MultiplayerPlugin.Instance.Runtime.Combat.BroadcastDeath(bug.gameObject);
            }
        }
    }

    [HarmonyPatch(typeof(ProjectileController), nameof(ProjectileController.SpawnProjectile))]
    internal static class ProjectileCreationPatch
    {
        private static bool Prefix(ref HashSet<ProjectileData> __state)
        {
            if (!SessionContext.IsMatchActive)
            {
                return true;
            }
            if (SessionContext.IsAuthority)
            {
                __state = new HashSet<ProjectileData>(ProjectileController.Instance.activeProjectiles);
                return true;
            }
            return RemoteSpawnScope.IsActive;
        }

        private static void Postfix(UnitController.UnitData attacker, UnityEngine.Vector3 targetPos, AttackConfig attack, float attackerFacing, UnityEngine.Vector2 randomOffset, HashSet<ProjectileData> __state)
        {
            if (!SessionContext.IsAuthority || !SessionContext.IsMatchActive || __state == null)
            {
                return;
            }
            var projectile = ProjectileController.Instance.activeProjectiles.FirstOrDefault(item => !__state.Contains(item));
            if (projectile == null)
            {
                return;
            }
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

    [HarmonyPatch(typeof(ProjectileController), "HitTarget")]
    internal static class ProjectileHitAuthorityPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority;
        }
    }

    [HarmonyPatch(typeof(ProjectileController), nameof(ProjectileController.RecycleToPool))]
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

    [HarmonyPatch(typeof(ProjectileController), nameof(ProjectileController.DestroyProjectile))]
    internal static class ProjectileDestroyPatch
    {
        private static bool Prefix()
        {
            return !SessionContext.IsMatchActive || SessionContext.IsAuthority;
        }

        private static void Postfix(UnityEngine.GameObject projectileObj)
        {
            if (SessionContext.IsAuthority && SessionContext.IsMatchActive && projectileObj != null)
            {
                MultiplayerPlugin.Instance.Runtime.Combat.BroadcastDeath(projectileObj);
            }
        }
    }
}
