using System;
using System.Collections.Generic;
using System.Linq;
using SwarmQueenMultiplayer.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SwarmQueenMultiplayer.Sync
{
    internal sealed class RemoteEntityFactory
    {
        private sealed class PendingSpawn
        {
            internal SpawnEntityData Data;
            internal float ExpiresAt;
        }

        private const float RetryInterval = 0.1f;
        private const float VisualSpawnTimeout = 3f;
        private const float EssentialSpawnTimeout = 10f;
        private const int PendingSpawnLimit = 1024;

        private readonly MultiplayerRuntime _runtime;
        private readonly Dictionary<int, PendingSpawn> _pendingSpawns = new Dictionary<int, PendingSpawn>();
        private readonly List<PendingSpawn> _retrySpawns = new List<PendingSpawn>();
        private float _nextRetryAt;

        internal RemoteEntityFactory(MultiplayerRuntime runtime)
        {
            _runtime = runtime;
        }

        internal void HandleSpawn(SpawnEntityData data)
        {
            if (SessionContext.IsAuthority || _runtime.Registry.KnowsClientEntity(data.EntityId) || _pendingSpawns.ContainsKey(data.EntityId))
            {
                return;
            }
            if (!IsValid(data))
            {
                MultiplayerPlugin.Log?.LogWarning($"Rejected invalid SpawnEntity packet for entity {data.EntityId}.");
                return;
            }
            if (_pendingSpawns.Count >= PendingSpawnLimit)
            {
                FailSpawn(data, "Too many entity spawns waiting for dependencies.");
                return;
            }
            var pending = new PendingSpawn
            {
                Data = data,
                ExpiresAt = Time.unscaledTime + (IsEssential(data) ? EssentialSpawnTimeout : VisualSpawnTimeout)
            };
            _pendingSpawns.Add(data.EntityId, pending);
            TryPendingSpawn(pending);
        }

        internal void Tick()
        {
            if (_pendingSpawns.Count == 0 || Time.unscaledTime < _nextRetryAt)
            {
                return;
            }
            _nextRetryAt = Time.unscaledTime + RetryInterval;
            _retrySpawns.AddRange(_pendingSpawns.Values);
            for (var i = 0; i < _retrySpawns.Count; i++)
            {
                TryPendingSpawn(_retrySpawns[i]);
            }
            _retrySpawns.Clear();
        }

        internal void Clear()
        {
            _pendingSpawns.Clear();
            _retrySpawns.Clear();
            _nextRetryAt = 0f;
        }

        internal void DestroyAllPuppets()
        {
            foreach (var pair in _runtime.Registry.IdToEntity.ToArray())
            {
                var record = _runtime.Registry.GetRecord(pair.Key);
                if (pair.Value == null || record?.IsClient != true)
                {
                    continue;
                }
                if (record.Kind == EntityKind.Queen)
                {
                    Object.Destroy(record.Puppet);
                }
                else if (record.Kind == EntityKind.Projectile && ProjectileController.Instance != null)
                {
                    RecycleProjectile(record, pair.Value);
                }
                else if (record.Kind == EntityKind.SmartBug && SmartBugPool.Instance != null)
                {
                    SmartBugPool.Instance.ReturnBug(pair.Value.GetComponent<SmartBug>());
                }
                else
                {
                    Object.Destroy(pair.Value);
                }
            }
            Clear();
        }

        private void TryPendingSpawn(PendingSpawn pending)
        {
            var data = pending.Data;
            if (data.Kind == EntityKind.Projectile && _runtime.Registry.HasPendingDeath(data.EntityId))
            {
                DiscardSpawn(data.EntityId);
                return;
            }
            try
            {
                if (TrySpawn(data))
                {
                    _pendingSpawns.Remove(data.EntityId);
                    return;
                }
            }
            catch (Exception exception)
            {
                FailSpawn(data, exception.Message);
                return;
            }
            if (Time.unscaledTime >= pending.ExpiresAt)
            {
                FailSpawn(data, "Timed out waiting for entity dependencies.");
            }
        }

        private bool TrySpawn(SpawnEntityData data)
        {
            var controller = UnitController.Instance;
            if (controller == null)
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
                var puppet = GetPuppet(queen.gameObject);
                puppet.Configure(data.EntityId, null, queen);
                FinishSpawn(data, queen.gameObject, puppet);
                return true;
            }
            if (data.Kind == EntityKind.SmartBug)
            {
                var pool = SmartBugPool.Instance;
                var target = HatchedEgg.Instance?.parent1;
                if (pool == null || target == null)
                {
                    return false;
                }
                var previousCount = pool.activeBugs.Count;
                using (RemoteSpawnScope.Enter())
                {
                    pool.SpawnBug(null, target.transform, data.TeamId == 1, data.Position.y, 1f, target);
                }
                var bug = pool.activeBugs.Count > previousCount ? pool.activeBugs[previousCount] : null;
                if (bug == null)
                {
                    throw new InvalidOperationException("The game did not create a SmartBug.");
                }
                var puppet = GetPuppet(bug.gameObject);
                puppet.ConfigureSmartBug(data.EntityId, bug);
                FinishSpawn(data, bug.gameObject, puppet);
                return true;
            }
            if (data.Kind == EntityKind.Projectile)
            {
                return TrySpawnProjectile(data);
            }
            var unitType = (CustomUnit)data.UnitType;
            var config = UnitConfigManager.GetConfig(unitType);
            if (config == null)
            {
                throw new InvalidOperationException($"Missing unit configuration for {unitType}.");
            }
            UnitController.UnitData unit;
            using (RemoteSpawnScope.Enter())
            {
                unit = controller.CreateUnit(unitType, data.Position, config.GetBaseStats(), config.GetAttacks(), data.TeamId == 1);
            }
            if (unit?.unitObject == null)
            {
                throw new InvalidOperationException($"The game did not create a unit for {unitType}.");
            }
            var unitPuppet = GetPuppet(unit.unitObject);
            unitPuppet.Configure(data.EntityId, unit, null);
            FinishSpawn(data, unit.unitObject, unitPuppet, unit);
            MultiplayerPlugin.Log?.LogInfo($"client spawned puppet entityId={data.EntityId} request={data.RequestId} type={unitType} team={data.TeamId}.");
            return true;
        }

        private bool TrySpawnProjectile(SpawnEntityData data)
        {
            var controller = ProjectileController.Instance;
            var source = _runtime.Registry.GetRecord(data.SourceEntityId)?.Unit;
            if (controller == null || source?.unitObject == null)
            {
                return false;
            }
            var previousCount = controller.activeProjectiles.Count;
            using (RemoteSpawnScope.Enter())
            {
                controller.SpawnProjectile(source, data.TargetPosition, source.attacks, data.Facing, data.RandomOffset);
            }
            var projectile = controller.activeProjectiles.Count > previousCount ? controller.activeProjectiles[previousCount] : null;
            if (projectile?.projectileObj == null)
            {
                throw new InvalidOperationException("The game did not create a projectile.");
            }
            var puppet = GetPuppet(projectile.projectileObj);
            puppet.Configure(data.EntityId, null, null);
            FinishSpawn(data, projectile.projectileObj, puppet, projectile: projectile);
            return true;
        }

        private void FinishSpawn(SpawnEntityData data, GameObject entity, NetworkPuppet puppet,
            UnitController.UnitData unit = null, ProjectileData projectile = null)
        {
            puppet.ApplyPosition(data.Position);
            puppet.ApplyHealth(data.Health);
            var record = _runtime.Registry.RegisterClientEntity(data, entity, puppet, unit, projectile);
            if (record == null)
            {
                throw new InvalidOperationException("The entity could not be registered.");
            }
            if (record.IsDead)
            {
                PlayDeath(data.EntityId);
            }
        }

        internal void PlayDeath(int entityId)
        {
            var record = _runtime.Registry.GetRecord(entityId);
            if (record == null || !_runtime.Registry.IdToEntity.TryGetValue(entityId, out var entity) || entity == null)
            {
                return;
            }
            record.Puppet.PlayDeath();
            if (record.Kind == EntityKind.Projectile)
            {
                RecycleProjectile(record, entity);
            }
        }

        private void RecycleProjectile(EntityRecord record, GameObject entity)
        {
            var controller = ProjectileController.Instance;
            var projectile = record.Projectile;
            record.Puppet.RestoreSimulation();
            _runtime.Registry.Remove(entity);
            if (controller != null && projectile != null)
            {
                controller.activeProjectiles.Remove(projectile);
                using (SnapshotApplicationScope.Enter())
                {
                    controller.RecycleToPool(projectile);
                }
            }
        }

        private void FailSpawn(SpawnEntityData data, string reason)
        {
            DiscardSpawn(data.EntityId);
            var message = $"Failed to create remote {data.Kind} {data.EntityId}. {reason}";
            MultiplayerPlugin.Log?.LogWarning(message);
            if (IsEssential(data))
            {
                _runtime.Peer?.Disconnect(message);
            }
        }

        private void DiscardSpawn(int entityId)
        {
            _pendingSpawns.Remove(entityId);
            _runtime.Registry.DiscardClientEntity(entityId);
        }

        private static NetworkPuppet GetPuppet(GameObject entity)
        {
            return entity.GetComponent<NetworkPuppet>() ?? entity.AddComponent<NetworkPuppet>();
        }

        private static bool IsEssential(SpawnEntityData data)
        {
            return data.Kind == EntityKind.Unit || data.Kind == EntityKind.Queen;
        }

        private static bool IsValid(SpawnEntityData data)
        {
            if (data.EntityId <= 0 || data.RequestId < 0 || (data.OwnerId != 1 && data.OwnerId != 2) ||
                data.TeamId != (data.OwnerId == 1 ? 1 : 0) || !IsFinite(data.Position.x) || !IsFinite(data.Position.y) ||
                !IsFinite(data.Position.z) || !IsFinite(data.Health))
            {
                return false;
            }
            if (data.Kind == EntityKind.Queen || data.Kind == EntityKind.SmartBug)
            {
                return true;
            }
            if (data.Kind == EntityKind.Projectile)
            {
                return data.SourceEntityId > 0 && IsFinite(data.TargetPosition.x) && IsFinite(data.TargetPosition.y) &&
                    IsFinite(data.TargetPosition.z) && IsFinite(data.Facing) && IsFinite(data.RandomOffset.x) && IsFinite(data.RandomOffset.y);
            }
            return data.Kind == EntityKind.Unit && UnitConfigManager.GetConfig((CustomUnit)data.UnitType) != null;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
