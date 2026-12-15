using System.Collections.Generic;
using System.Linq;
using SwarmQueenMultiplayer.Core;
using UnityEngine;

namespace SwarmQueenMultiplayer.Sync
{
    internal sealed class RemoteEntityFactory
    {
        private readonly MultiplayerRuntime _runtime;
        private readonly Dictionary<int, SpawnEntityData> _pendingSpawns = new Dictionary<int, SpawnEntityData>();

        internal RemoteEntityFactory(MultiplayerRuntime runtime)
        {
            _runtime = runtime;
        }

        internal void HandleSpawn(SpawnEntityData data)
        {
            if (SessionContext.IsAuthority || _runtime.Registry.IdToEntity.ContainsKey(data.EntityId) || _pendingSpawns.ContainsKey(data.EntityId))
            {
                return;
            }
            if (!IsValid(data))
            {
                MultiplayerPlugin.Log.LogWarning($"Rejected invalid SpawnEntity packet for entity {data.EntityId}.");
                return;
            }
            _pendingSpawns[data.EntityId] = data;
            TrySpawn(data);
        }

        internal void Tick()
        {
            foreach (var data in _pendingSpawns.Values.ToArray())
            {
                TrySpawn(data);
            }
        }

        internal void Clear()
        {
            _pendingSpawns.Clear();
        }

        internal void DestroyAllPuppets()
        {
            foreach (var pair in _runtime.Registry.IdToEntity.ToArray())
            {
                if (pair.Value == null)
                {
                    continue;
                }
                var record = _runtime.Registry.GetRecord(pair.Key);
                if (record != null && record.Kind == EntityKind.Queen)
                {
                    var puppet = pair.Value.GetComponent<NetworkPuppet>();
                    if (puppet != null)
                    {
                        Object.Destroy(puppet);
                    }
                }
                else
                {
                    Object.Destroy(pair.Value);
                }
            }
            _pendingSpawns.Clear();
        }

        private bool TrySpawn(SpawnEntityData data)
        {
            var controller = UnitController.Instance;
            if (controller == null || HatchedEgg.Instance == null)
            {
                return false;
            }
            if (data.Kind == EntityKind.Queen)
            {
                var queen = controller.allQueens?.FirstOrDefault(item => item != null && item.isFriendly == (data.TeamId == 1));
                if (queen == null)
                {
                    return false;
                }
                var queenPuppet = queen.GetComponent<NetworkPuppet>() ?? queen.gameObject.AddComponent<NetworkPuppet>();
                queenPuppet.Configure(data.EntityId, null, queen);
                queenPuppet.ApplyPosition(data.Position);
                queenPuppet.ApplyHealth(data.Health);
                _runtime.Registry.RegisterClientEntity(data, queen.gameObject);
                _pendingSpawns.Remove(data.EntityId);
                return true;
            }
            if (data.Kind == EntityKind.SmartBug)
            {
                var pool = SmartBugPool.Instance;
                var target = HatchedEgg.Instance.parent1;
                if (pool == null || target == null)
                {
                    return false;
                }
                using (RemoteSpawnScope.Enter())
                {
                    pool.SpawnBug(null, target.transform, data.TeamId == 1, data.Position.y, 1f, target);
                }
                var bug = pool.activeBugs.LastOrDefault();
                if (bug == null)
                {
                    return true;
                }
                _runtime.Registry.Remove(bug.gameObject);
                var bugPuppet = bug.GetComponent<NetworkPuppet>() ?? bug.gameObject.AddComponent<NetworkPuppet>();
                bugPuppet.ConfigureSmartBug(data.EntityId, bug);
                bugPuppet.ApplyPosition(data.Position);
                _runtime.Registry.RegisterClientEntity(data, bug.gameObject);
                _pendingSpawns.Remove(data.EntityId);
                return true;
            }
            if (data.Kind == EntityKind.Projectile)
            {
                var projectileController = ProjectileController.Instance;
                if (projectileController == null)
                {
                    return false;
                }
                var sourceUnit = controller.allUnits.FirstOrDefault(item => item != null && item.unitObject != null &&
                    _runtime.Registry.TryGetEntityId(item.unitObject, out var sourceId) && sourceId == data.SourceEntityId);
                if (sourceUnit == null)
                {
                    return false;
                }
                var previous = new HashSet<ProjectileData>(projectileController.activeProjectiles);
                using (RemoteSpawnScope.Enter())
                {
                    projectileController.SpawnProjectile(sourceUnit, data.TargetPosition, sourceUnit.attacks, data.Facing, data.RandomOffset);
                }
                var projectile = projectileController.activeProjectiles.FirstOrDefault(item => !previous.Contains(item));
                if (projectile?.projectileObj == null)
                {
                    return true;
                }
                _runtime.Registry.Remove(projectile.projectileObj);
                var projectilePuppet = projectile.projectileObj.GetComponent<NetworkPuppet>() ?? projectile.projectileObj.AddComponent<NetworkPuppet>();
                projectilePuppet.Configure(data.EntityId, null, null);
                projectilePuppet.ApplyPosition(data.Position);
                _runtime.Registry.RegisterClientEntity(data, projectile.projectileObj);
                _pendingSpawns.Remove(data.EntityId);
                return true;
            }
            if (data.Kind != EntityKind.Unit)
            {
                return true;
            }

            var unitType = (CustomUnit)data.UnitType;
            var config = UnitConfigManager.GetConfig(unitType);
            if (config == null)
            {
                return true;
            }
            UnitController.UnitData unit;
            using (RemoteSpawnScope.Enter())
            {
                unit = controller.CreateUnit(unitType, data.Position, config.GetBaseStats(), config.GetAttacks(), data.TeamId == 1);
            }
            if (unit == null || unit.unitObject == null)
            {
                MultiplayerPlugin.Log.LogWarning($"Remote unit creation returned null for {unitType}.");
                return true;
            }
            var puppet = unit.unitObject.GetComponent<NetworkPuppet>() ?? unit.unitObject.AddComponent<NetworkPuppet>();
            puppet.Configure(data.EntityId, unit, null);
            puppet.ApplyPosition(data.Position);
            puppet.ApplyHealth(data.Health);
            _runtime.Registry.RegisterClientEntity(data, unit.unitObject);
            _pendingSpawns.Remove(data.EntityId);
            MultiplayerPlugin.Log?.LogInfo($"client spawned puppet entityId={data.EntityId} request={data.RequestId} type={unitType} team={data.TeamId}.");
            return true;
        }

        internal void PlayDeath(int entityId)
        {
            var record = _runtime.Registry.GetRecord(entityId);
            if (record == null || !_runtime.Registry.IdToEntity.TryGetValue(entityId, out var entity) || entity == null)
            {
                return;
            }
            entity.GetComponent<NetworkPuppet>()?.PlayDeath();
            if (record.Kind == EntityKind.Projectile && ProjectileController.Instance != null)
            {
                var projectile = ProjectileController.Instance.activeProjectiles.FirstOrDefault(item => item != null && item.projectileObj == entity);
                if (projectile != null)
                {
                    using (SnapshotApplicationScope.Enter())
                    {
                        ProjectileController.Instance.RecycleToPool(projectile);
                    }
                }
            }
        }

        private static bool IsValid(SpawnEntityData data)
        {
            if (data.EntityId <= 0 || data.RequestId < 0 || (data.OwnerId != 1 && data.OwnerId != 2) || (data.TeamId != 0 && data.TeamId != 1))
            {
                return false;
            }
            if (float.IsNaN(data.Position.x) || float.IsNaN(data.Position.y) || float.IsNaN(data.Position.z) ||
                float.IsInfinity(data.Position.x) || float.IsInfinity(data.Position.y) || float.IsInfinity(data.Position.z))
            {
                return false;
            }
            if (data.Kind == EntityKind.Queen || data.Kind == EntityKind.SmartBug)
            {
                return true;
            }
            if (data.Kind == EntityKind.Projectile)
            {
                return data.SourceEntityId > 0;
            }
            return data.Kind == EntityKind.Unit && UnitConfigManager.GetConfig((CustomUnit)data.UnitType) != null;
        }
    }
}
