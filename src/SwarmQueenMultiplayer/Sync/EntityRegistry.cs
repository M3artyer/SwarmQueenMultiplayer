using System.Collections.Generic;
using System.Linq;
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
        internal int SourceEntityId;
        internal Vector3 TargetPosition;
        internal float Facing = 1f;
        internal Vector2 RandomOffset;
    }

    internal sealed class EntityRegistry
    {
        private sealed class PendingEntityState
        {
            internal Vector3? Position;
            internal float? Health;
            internal bool IsDead;
            internal uint DeathVersion;
        }

        private readonly Dictionary<int, EntityRecord> _records = new Dictionary<int, EntityRecord>();
        private readonly Dictionary<int, PendingEntityState> _pendingUpdates = new Dictionary<int, PendingEntityState>();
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
                TeamId = unit.friendly ? 1 : 0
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
                TeamId = queen.isFriendly ? 1 : 0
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
            if (projectile?.projectileObj == null || projectile.attacker == null)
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
            TryGetEntityId(projectile.attacker.unitObject, out var sourceEntityId);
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

        internal bool RegisterClientEntity(SpawnEntityData data, GameObject entity)
        {
            if (entity == null || data.EntityId <= 0)
            {
                return false;
            }
            if (IdToEntity.TryGetValue(data.EntityId, out var existing))
            {
                return existing == entity;
            }
            if (_records.ContainsKey(data.EntityId))
            {
                return false;
            }
            var record = new EntityRecord
            {
                EntityId = data.EntityId,
                RequestId = data.RequestId,
                Kind = data.Kind,
                UnitType = (CustomUnit)data.UnitType,
                OwnerId = data.OwnerId,
                TeamId = data.TeamId,
                IsDead = false,
                SourceEntityId = data.SourceEntityId,
                TargetPosition = data.TargetPosition,
                Facing = data.Facing,
                RandomOffset = data.RandomOffset
            };
            Register(data.EntityId, entity, record);
            ReplayPending(data.EntityId, entity);
            return true;
        }

        internal SpawnEntityData CreateSpawnData(int entityId)
        {
            if (!IdToEntity.TryGetValue(entityId, out var entity) || entity == null || !_records.TryGetValue(entityId, out var record))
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
            if (record.Kind == EntityKind.Queen)
            {
                var queen = entity.GetComponent<QueenUnit>();
                if (queen != null)
                {
                    data.Health = queen.currentHealth;
                    data.MaxHealth = queen.maxHealth;
                }
            }
            else
            {
                var unit = UnitController.Instance?.allUnits.FirstOrDefault(item => item != null && item.unitObject == entity);
                if (unit != null && unit.state != null)
                {
                    data.Health = unit.state.currentHealth;
                    data.MaxHealth = unit.baseStats.maxHealth;
                }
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

        internal void QueuePosition(int entityId, Vector3 position)
        {
            Pending(entityId).Position = position;
        }

        internal void QueueHealth(int entityId, float health)
        {
            Pending(entityId).Health = health;
        }

        internal void QueueDeath(int entityId, uint version)
        {
            var pending = Pending(entityId);
            pending.IsDead = true;
            pending.DeathVersion = version;
        }

        internal void Remove(GameObject entity)
        {
            if (entity != null && EntityToId.TryGetValue(entity, out var entityId))
            {
                EntityToId.Remove(entity);
                IdToEntity.Remove(entityId);
                _records.Remove(entityId);
                _pendingUpdates.Remove(entityId);
            }
        }

        internal void Update()
        {
            foreach (var pair in IdToEntity.ToArray())
            {
                if (pair.Value == null)
                {
                    EntityToId.Remove(pair.Value);
                    IdToEntity.Remove(pair.Key);
                    _records.Remove(pair.Key);
                    _pendingUpdates.Remove(pair.Key);
                }
            }
        }

        internal void Clear()
        {
            IdToEntity.Clear();
            EntityToId.Clear();
            _records.Clear();
            _pendingUpdates.Clear();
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

        private PendingEntityState Pending(int entityId)
        {
            if (!_pendingUpdates.TryGetValue(entityId, out var pending))
            {
                if (_pendingUpdates.Count >= 2048)
                {
                    _pendingUpdates.Remove(_pendingUpdates.Keys.First());
                }
                pending = new PendingEntityState();
                _pendingUpdates[entityId] = pending;
            }
            return pending;
        }

        private void ReplayPending(int entityId, GameObject entity)
        {
            if (!_pendingUpdates.TryGetValue(entityId, out var pending))
            {
                return;
            }
            var puppet = entity.GetComponent<NetworkPuppet>();
            if (puppet != null)
            {
                if (pending.Position.HasValue)
                {
                    puppet.ApplyPosition(pending.Position.Value);
                }
                if (pending.Health.HasValue)
                {
                    puppet.ApplyHealth(pending.Health.Value);
                }
                if (pending.IsDead)
                {
                    var record = _records[entityId];
                    record.IsDead = true;
                    record.StateVersion = System.Math.Max(record.StateVersion, pending.DeathVersion);
                    puppet.PlayDeath();
                }
            }
            _pendingUpdates.Remove(entityId);
        }
    }
}
