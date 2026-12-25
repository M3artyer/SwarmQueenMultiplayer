using System.Collections.Generic;
using UnityEngine;

namespace SwarmQueenMultiplayer.Sync
{
    internal sealed class EntityRecord
    {
        internal int EntityId;
        internal int RequestId;
        internal EntityKind Kind;
        internal CustomUnit UnitType;
        internal int OwnerId;
        internal int TeamId;
        internal bool IsDead;
        internal uint StateVersion;
        internal uint? LastSnapshotTick;
        internal float? LastBroadcastHealth;
        internal UnitController.UnitData Unit;
        internal QueenUnit Queen;
        internal ProjectileData Projectile;
        internal NetworkPuppet Puppet;
        internal bool IsClient;
        internal int SourceEntityId;
        internal Vector3 TargetPosition;
        internal float Facing = 1f;
        internal Vector2 RandomOffset;

        internal bool TryGetHealth(out float health)
        {
            if (Queen != null)
            {
                health = Queen.currentHealth;
                return true;
            }
            if (Unit?.state != null)
            {
                health = Unit.state.currentHealth;
                return true;
            }
            health = 0f;
            return false;
        }
    }

    internal sealed class EntityRegistry
    {
        private sealed class PendingEntityState
        {
            internal Vector3? Position;
            internal uint? SnapshotTick;
            internal float? Health;
            internal uint HealthVersion;
        }

        private readonly Dictionary<int, EntityRecord> _records = new Dictionary<int, EntityRecord>();
        private readonly Dictionary<int, PendingEntityState> _pendingUpdates = new Dictionary<int, PendingEntityState>();
        private readonly Dictionary<int, uint> _pendingDeaths = new Dictionary<int, uint>();
        private readonly HashSet<int> _retiredClientIds = new HashSet<int>();
        private readonly List<int> _destroyedEntities = new List<int>();
        private int _nextEntityId = 1;

        internal readonly Dictionary<int, GameObject> IdToEntity = new Dictionary<int, GameObject>();
        internal readonly Dictionary<GameObject, int> EntityToId = new Dictionary<GameObject, int>();
        internal int Count => IdToEntity.Count;
        internal IEnumerable<EntityRecord> Records => _records.Values;

        internal bool RegisterHostUnit(UnitController.UnitData unit, out int entityId, int requestId = 0)
        {
            entityId = 0;
            if (unit == null || unit.unitObject == null)
            {
                return false;
            }
            if (EntityToId.TryGetValue(unit.unitObject, out entityId))
            {
                var previous = GetRecord(entityId);
                if (previous != null && previous.IsDead)
                {
                    Remove(unit.unitObject);
                }
                else
                {
                    return false;
                }
            }
            entityId = AllocateId();
            var record = new EntityRecord
            {
                EntityId = entityId,
                RequestId = requestId,
                Kind = EntityKind.Unit,
                UnitType = unit.unitType,
                OwnerId = unit.friendly ? 1 : 2,
                TeamId = unit.friendly ? 1 : 0,
                Unit = unit
            };
            Register(entityId, unit.unitObject, record);
            return true;
        }

        internal bool RegisterHostQueen(QueenUnit queen, out int entityId)
        {
            entityId = 0;
            if (queen == null || EntityToId.TryGetValue(queen.gameObject, out entityId))
            {
                return false;
            }
            entityId = AllocateId();
            var record = new EntityRecord
            {
                EntityId = entityId,
                Kind = EntityKind.Queen,
                UnitType = CustomUnit.None,
                OwnerId = queen.isFriendly ? 1 : 2,
                TeamId = queen.isFriendly ? 1 : 0,
                Queen = queen
            };
            Register(entityId, queen.gameObject, record);
            return true;
        }

        internal bool RegisterHostSmartBug(SmartBug bug, out int entityId)
        {
            entityId = 0;
            if (bug == null)
            {
                return false;
            }
            if (EntityToId.TryGetValue(bug.gameObject, out entityId))
            {
                var previous = GetRecord(entityId);
                if (previous != null && previous.IsDead)
                {
                    Remove(bug.gameObject);
                }
                else
                {
                    return false;
                }
            }
            entityId = AllocateId();
            var record = new EntityRecord
            {
                EntityId = entityId,
                Kind = EntityKind.SmartBug,
                UnitType = CustomUnit.None,
                OwnerId = bug.isFriendly ? 1 : 2,
                TeamId = bug.isFriendly ? 1 : 0
            };
            Register(entityId, bug.gameObject, record);
            return true;
        }

        internal bool RegisterHostProjectile(ProjectileData projectile, float facing, Vector2 randomOffset, out int entityId)
        {
            entityId = 0;
            if (projectile?.projectileObj == null || projectile.attacker == null ||
                !TryGetEntityId(projectile.attacker.unitObject, out var sourceEntityId))
            {
                return false;
            }
            if (EntityToId.TryGetValue(projectile.projectileObj, out entityId))
            {
                var previous = GetRecord(entityId);
                if (previous != null && previous.IsDead)
                {
                    Remove(projectile.projectileObj);
                }
                else
                {
                    return false;
                }
            }
            entityId = AllocateId();
            var record = new EntityRecord
            {
                EntityId = entityId,
                Kind = EntityKind.Projectile,
                UnitType = projectile.attacker.unitType,
                OwnerId = projectile.attacker.friendly ? 1 : 2,
                TeamId = projectile.attacker.friendly ? 1 : 0,
                SourceEntityId = sourceEntityId,
                TargetPosition = projectile.targetPos,
                Facing = facing,
                RandomOffset = randomOffset
            };
            Register(entityId, projectile.projectileObj, record);
            return true;
        }

        internal EntityRecord RegisterClientEntity(SpawnEntityData data, GameObject entity, NetworkPuppet puppet,
            UnitController.UnitData unit = null, ProjectileData projectile = null)
        {
            if (entity == null || data.EntityId <= 0 || KnowsClientEntity(data.EntityId) || EntityToId.ContainsKey(entity))
            {
                return null;
            }
            var record = new EntityRecord
            {
                EntityId = data.EntityId,
                RequestId = data.RequestId,
                Kind = data.Kind,
                UnitType = (CustomUnit)data.UnitType,
                OwnerId = data.OwnerId,
                TeamId = data.TeamId,
                IsClient = true,
                Puppet = puppet,
                Unit = unit,
                Projectile = projectile,
                SourceEntityId = data.SourceEntityId,
                TargetPosition = data.TargetPosition,
                Facing = data.Facing,
                RandomOffset = data.RandomOffset
            };
            Register(data.EntityId, entity, record);
            ReplayPending(record);
            return record;
        }

        internal SpawnEntityData CreateSpawnData(int entityId)
        {
            if (!IdToEntity.TryGetValue(entityId, out var entity) || entity == null ||
                !_records.TryGetValue(entityId, out var record) || record.IsDead)
            {
                return null;
            }
            var data = new SpawnEntityData
            {
                EntityId = entityId,
                RequestId = record.RequestId,
                Kind = record.Kind,
                UnitType = (int)record.UnitType,
                OwnerId = record.OwnerId,
                TeamId = record.TeamId,
                Position = entity.transform.position,
                SourceEntityId = record.SourceEntityId,
                TargetPosition = record.TargetPosition,
                Facing = record.Facing,
                RandomOffset = record.RandomOffset
            };
            if (record.TryGetHealth(out var health))
            {
                data.Health = health;
                data.MaxHealth = record.Queen != null ? record.Queen.maxHealth : record.Unit.baseStats.maxHealth;
            }
            return data;
        }

        internal EntityRecord GetRecord(int entityId)
        {
            return _records.TryGetValue(entityId, out var record) ? record : null;
        }

        internal bool TryGetEntityId(GameObject entity, out int entityId)
        {
            if (entity != null && EntityToId.TryGetValue(entity, out entityId))
            {
                return true;
            }
            entityId = 0;
            return false;
        }

        internal int OwnerOf(GameObject entity)
        {
            return TryGetEntityId(entity, out var entityId) && _records.TryGetValue(entityId, out var record) ? record.OwnerId : 0;
        }

        internal uint MarkDead(int entityId)
        {
            if (!_records.TryGetValue(entityId, out var record) || record.IsDead)
            {
                return 0;
            }
            record.IsDead = true;
            record.StateVersion++;
            return record.StateVersion;
        }

        internal bool KnowsClientEntity(int entityId)
        {
            return _records.ContainsKey(entityId) || _retiredClientIds.Contains(entityId);
        }

        internal bool HasPendingDeath(int entityId)
        {
            return _pendingDeaths.ContainsKey(entityId);
        }

        internal void DiscardClientEntity(int entityId)
        {
            _retiredClientIds.Add(entityId);
            _pendingUpdates.Remove(entityId);
            _pendingDeaths.Remove(entityId);
        }

        internal void ApplyPosition(int entityId, Vector3 position, uint tick)
        {
            if (_records.TryGetValue(entityId, out var record))
            {
                if (!record.IsDead && IsNewerTick(tick, record.LastSnapshotTick))
                {
                    record.LastSnapshotTick = tick;
                    record.Puppet?.ApplyPosition(position);
                }
            }
            else if (CanQueueUpdate(entityId) && !_pendingDeaths.ContainsKey(entityId))
            {
                var pending = Pending(entityId);
                if (IsNewerTick(tick, pending.SnapshotTick))
                {
                    pending.Position = position;
                    pending.SnapshotTick = tick;
                }
            }
        }

        internal void ApplyHealth(int entityId, float health, uint version)
        {
            if (_records.TryGetValue(entityId, out var record))
            {
                if (!record.IsDead && version >= record.StateVersion)
                {
                    record.StateVersion = version;
                    record.Puppet?.ApplyHealth(health);
                }
            }
            else if (CanQueueUpdate(entityId) && !_pendingDeaths.ContainsKey(entityId))
            {
                var pending = Pending(entityId);
                if (version >= pending.HealthVersion)
                {
                    pending.Health = health;
                    pending.HealthVersion = version;
                }
            }
        }

        internal bool ApplyDeath(int entityId, uint version)
        {
            if (_records.TryGetValue(entityId, out var record))
            {
                if (!record.IsDead && version >= record.StateVersion)
                {
                    record.IsDead = true;
                    record.StateVersion = version;
                    return true;
                }
            }
            else if (CanQueueUpdate(entityId) &&
                (!_pendingUpdates.TryGetValue(entityId, out var pending) || version >= pending.HealthVersion) &&
                (!_pendingDeaths.TryGetValue(entityId, out var existing) || version >= existing))
            {
                _pendingDeaths[entityId] = version;
            }
            return false;
        }

        internal void Remove(GameObject entity)
        {
            if (!ReferenceEquals(entity, null) && EntityToId.TryGetValue(entity, out var entityId))
            {
                Remove(entityId, entity);
            }
        }

        internal void Update()
        {
            foreach (var pair in IdToEntity)
            {
                if (pair.Value == null)
                {
                    _destroyedEntities.Add(pair.Key);
                }
            }
            foreach (var entityId in _destroyedEntities)
            {
                Remove(entityId, IdToEntity[entityId]);
            }
            _destroyedEntities.Clear();
        }

        internal void Clear()
        {
            IdToEntity.Clear();
            EntityToId.Clear();
            _records.Clear();
            _pendingUpdates.Clear();
            _pendingDeaths.Clear();
            _retiredClientIds.Clear();
            _destroyedEntities.Clear();
            _nextEntityId = 1;
        }

        private int AllocateId()
        {
            while (IdToEntity.ContainsKey(_nextEntityId))
            {
                _nextEntityId++;
            }
            return _nextEntityId++;
        }

        private void Register(int entityId, GameObject entity, EntityRecord record)
        {
            IdToEntity[entityId] = entity;
            EntityToId[entity] = entityId;
            _records[entityId] = record;
        }

        private void Remove(int entityId, GameObject entity)
        {
            if (_records.TryGetValue(entityId, out var record) && record.IsClient)
            {
                DiscardClientEntity(entityId);
            }
            EntityToId.Remove(entity);
            IdToEntity.Remove(entityId);
            _records.Remove(entityId);
        }

        private bool CanQueueUpdate(int entityId)
        {
            return entityId > 0 && !_retiredClientIds.Contains(entityId);
        }

        private static bool IsNewerTick(uint tick, uint? previous)
        {
            return !previous.HasValue || unchecked((int)(tick - previous.Value)) > 0;
        }

        private PendingEntityState Pending(int entityId)
        {
            if (!_pendingUpdates.TryGetValue(entityId, out var pending))
            {
                if (_pendingUpdates.Count >= 2048)
                {
                    using (var keys = _pendingUpdates.Keys.GetEnumerator())
                    {
                        if (keys.MoveNext())
                        {
                            _pendingUpdates.Remove(keys.Current);
                        }
                    }
                }
                pending = new PendingEntityState();
                _pendingUpdates[entityId] = pending;
            }
            return pending;
        }

        private void ReplayPending(EntityRecord record)
        {
            var entityId = record.EntityId;
            if (_pendingUpdates.TryGetValue(entityId, out var pending))
            {
                if (pending.Position.HasValue)
                {
                    record.LastSnapshotTick = pending.SnapshotTick;
                    record.Puppet.ApplyPosition(pending.Position.Value);
                }
                if (pending.Health.HasValue)
                {
                    record.StateVersion = pending.HealthVersion;
                    record.Puppet.ApplyHealth(pending.Health.Value);
                }
                _pendingUpdates.Remove(entityId);
            }
            if (_pendingDeaths.TryGetValue(entityId, out var deathVersion))
            {
                record.IsDead = true;
                record.StateVersion = deathVersion;
                _pendingDeaths.Remove(entityId);
            }
        }
    }
}
