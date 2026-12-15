using System;
using System.Collections.Generic;
using System.Linq;
using SwarmQueenMultiplayer.Core;
using SwarmQueenMultiplayer.Network;
using SwarmQueenMultiplayer.Sync;
using UnityEngine;

namespace SwarmQueenMultiplayer
{
    internal sealed class CombatSync
    {
        private const int EntitiesPerSnapshot = 20;
        private readonly MultiplayerRuntime _runtime;
        private readonly Dictionary<int, float> _lastHealth = new Dictionary<int, float>();
        private float _nextSnapshotAt;
        private float _nextHealthAt;
        private uint _snapshotTick;

        internal CombatSync(MultiplayerRuntime runtime)
        {
            _runtime = runtime;
        }

        internal bool MatchEnded { get; private set; }
        internal int WinnerPlayerId { get; private set; }

        internal void Reset()
        {
            _lastHealth.Clear();
            _nextSnapshotAt = 0;
            _nextHealthAt = 0;
            _snapshotTick = 0;
            MatchEnded = false;
            WinnerPlayerId = 0;
        }

        internal void Tick()
        {
            if (!SessionContext.IsAuthority || !SessionContext.IsSceneReady || _runtime.Peer == null || !_runtime.Peer.IsConnected)
            {
                return;
            }
            var now = Time.unscaledTime;
            if (now >= _nextHealthAt)
            {
                _nextHealthAt = now + 0.1f;
                BroadcastChangedHealth();
            }
            if (now >= _nextSnapshotAt)
            {
                _nextSnapshotAt = now + 0.05f;
                BroadcastSnapshots();
            }
        }

        internal void BroadcastDeath(GameObject entity)
        {
            if (!SessionContext.IsAuthority || entity == null || !_runtime.Registry.TryGetEntityId(entity, out var entityId))
            {
                return;
            }
            var version = _runtime.Registry.MarkDead(entityId);
            if (version == 0 || _runtime.Peer == null || !_runtime.Peer.IsConnected)
            {
                return;
            }
            _runtime.Peer.SendReliable(PacketType.EntityDeath, writer =>
            {
                writer.Write(entityId);
                writer.Write(version);
            });
        }

        internal void BroadcastMatchResult(int winnerPlayerId)
        {
            if (!SessionContext.IsAuthority || MatchEnded)
            {
                return;
            }
            MatchEnded = true;
            WinnerPlayerId = winnerPlayerId;
            SessionContext.MarkMatchEnded();
            MultiplayerPlugin.Log?.LogInfo($"Host match result: winner={winnerPlayerId}, match={SessionContext.MatchId}.");
            if (_runtime.Peer != null && _runtime.Peer.IsConnected)
            {
                _runtime.Peer.SendReliable(PacketType.MatchResult, writer =>
                {
                    writer.Write(winnerPlayerId);
                    writer.Write((byte)1);
                });
            }
        }

        internal void BroadcastAttack(UnitController.UnitData attacker)
        {
            if (!SessionContext.IsAuthority || attacker?.currentTarget == null ||
                !_runtime.Registry.TryGetEntityId(attacker.unitObject, out var entityId) ||
                _runtime.Peer == null || !_runtime.Peer.IsConnected)
            {
                return;
            }
            var targetPosition = attacker.currentTarget.transform.position;
            _runtime.Peer.SendReliable(PacketType.PlayEffect, writer =>
            {
                writer.Write(entityId);
                writer.Write(targetPosition.x);
                writer.Write(targetPosition.y);
                writer.Write(targetPosition.z);
                writer.Write((byte)1);
            });
        }

        internal void HandleTransformSnapshot(PacketEnvelope packet)
        {
            if (SessionContext.IsAuthority)
            {
                return;
            }
            using (var reader = packet.CreateReader())
            {
                reader.ReadUInt32();
                var count = reader.ReadUInt16();
                if (count > 32)
                {
                    throw new InvalidOperationException("Snapshot entity count exceeds the protocol limit.");
                }
                for (var i = 0; i < count; i++)
                {
                    var entityId = reader.ReadInt32();
                    var position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    if (!_runtime.Registry.IdToEntity.TryGetValue(entityId, out var entity) || entity == null)
                    {
                        _runtime.Registry.QueuePosition(entityId, position);
                        continue;
                    }
                    var record = _runtime.Registry.GetRecord(entityId);
                    if (record != null && record.IsDead)
                    {
                        continue;
                    }
                    var puppet = entity.GetComponent<NetworkPuppet>();
                    if (puppet != null)
                    {
                        puppet.ApplyPosition(position);
                    }
                    else
                    {
                        _runtime.Registry.QueuePosition(entityId, position);
                    }
                }
                PacketReader.RequireEnd(reader);
            }
        }

        internal void HandleHealthUpdate(PacketEnvelope packet)
        {
            if (SessionContext.IsAuthority)
            {
                return;
            }
            using (var reader = packet.CreateReader())
            {
                var entityId = reader.ReadInt32();
                var health = reader.ReadSingle();
                reader.ReadSingle();
                var version = reader.ReadUInt32();
                PacketReader.RequireEnd(reader);
                if (float.IsNaN(health) || float.IsInfinity(health))
                {
                    return;
                }
                if (!_runtime.Registry.IdToEntity.TryGetValue(entityId, out var entity) || entity == null)
                {
                    _runtime.Registry.QueueHealth(entityId, health);
                    return;
                }
                var record = _runtime.Registry.GetRecord(entityId);
                if (record == null || record.IsDead || version < record.StateVersion)
                {
                    return;
                }
                record.StateVersion = version;
                entity.GetComponent<NetworkPuppet>()?.ApplyHealth(health);
            }
        }

        internal void HandleEntityDeath(PacketEnvelope packet)
        {
            if (SessionContext.IsAuthority)
            {
                return;
            }
            using (var reader = packet.CreateReader())
            {
                var entityId = reader.ReadInt32();
                var version = reader.ReadUInt32();
                PacketReader.RequireEnd(reader);
                if (!_runtime.Registry.IdToEntity.ContainsKey(entityId))
                {
                    _runtime.Registry.QueueDeath(entityId, version);
                    return;
                }
                var record = _runtime.Registry.GetRecord(entityId);
                if (record == null || record.IsDead || version < record.StateVersion)
                {
                    return;
                }
                record.IsDead = true;
                record.StateVersion = version;
                _runtime.RemoteFactory.PlayDeath(entityId);
            }
        }

        internal void HandleMatchResult(PacketEnvelope packet)
        {
            if (SessionContext.IsAuthority)
            {
                return;
            }
            using (var reader = packet.CreateReader())
            {
                WinnerPlayerId = reader.ReadInt32();
                reader.ReadByte();
                PacketReader.RequireEnd(reader);
                MatchEnded = WinnerPlayerId == 1 || WinnerPlayerId == 2;
                if (MatchEnded)
                {
                    SessionContext.MarkMatchEnded();
                    var loserPlayerId = WinnerPlayerId == 1 ? 2 : 1;
                    var losingQueen = UnitController.Instance.allQueens.FirstOrDefault(item => item != null && item.isFriendly == (loserPlayerId == 1));
                    if (losingQueen != null)
                    {
                        losingQueen.GetComponent<NetworkPuppet>()?.PlayDeath();
                    }
                    MultiplayerPlugin.Log?.LogInfo($"Client match result: winner={WinnerPlayerId}, match={SessionContext.MatchId}.");
                }
            }
        }

        internal void HandlePlayEffect(PacketEnvelope packet)
        {
            if (SessionContext.IsAuthority)
            {
                return;
            }
            using (var reader = packet.CreateReader())
            {
                var sourceId = reader.ReadInt32();
                var targetPosition = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                var effect = reader.ReadByte();
                PacketReader.RequireEnd(reader);
                if (effect == 2 || effect == 3)
                {
                    _runtime.Skills.HandleRemoteEffect(new Vector2(targetPosition.x, targetPosition.y), effect == 3);
                    return;
                }
                if (_runtime.Registry.IdToEntity.TryGetValue(sourceId, out var source) && source != null)
                {
                    source.GetComponent<NetworkPuppet>()?.PlayAttack();
                }
                if (ElectricSparkController.Instance != null && UnitControl.CanDrawBlood)
                {
                    ElectricSparkController.Instance.CreateBlood(targetPosition, Vector2.up, Color.white, 10, 1f);
                }
            }
        }

        private void BroadcastChangedHealth()
        {
            foreach (var record in _runtime.Registry.Records.ToArray())
            {
                if (record.IsDead || !TryGetHealth(record, out var health))
                {
                    continue;
                }
                if (_lastHealth.TryGetValue(record.EntityId, out var previous) && Mathf.Approximately(previous, health))
                {
                    continue;
                }
                _lastHealth[record.EntityId] = health;
                _runtime.Peer.SendReliable(PacketType.HealthUpdate, writer =>
                {
                    writer.Write(record.EntityId);
                    writer.Write(health);
                    writer.Write(0f);
                    writer.Write(record.StateVersion);
                });
            }
        }

        private bool TryGetHealth(EntityRecord record, out float health)
        {
            health = 0;
            if (!_runtime.Registry.IdToEntity.TryGetValue(record.EntityId, out var entity) || entity == null)
            {
                return false;
            }
            if (record.Kind == EntityKind.Queen)
            {
                var queen = entity.GetComponent<QueenUnit>();
                if (queen == null)
                {
                    return false;
                }
                health = queen.currentHealth;
                return true;
            }
            if (record.Kind != EntityKind.Unit || UnitController.Instance == null)
            {
                return false;
            }
            var unit = UnitController.Instance.allUnits.FirstOrDefault(item => item != null && item.unitObject == entity && item.state != null);
            if (unit == null)
            {
                return false;
            }
            health = unit.state.currentHealth;
            return true;
        }

        private void BroadcastSnapshots()
        {
            _snapshotTick++;
            var batch = new List<EntityRecord>(EntitiesPerSnapshot);
            foreach (var record in _runtime.Registry.Records)
            {
                if (record.IsDead || !_runtime.Registry.IdToEntity.TryGetValue(record.EntityId, out var entity) || entity == null || !entity.activeSelf)
                {
                    continue;
                }
                batch.Add(record);
                if (batch.Count == EntitiesPerSnapshot)
                {
                    SendSnapshotBatch(batch);
                    batch.Clear();
                }
            }
            if (batch.Count > 0)
            {
                SendSnapshotBatch(batch);
            }
        }

        private void SendSnapshotBatch(List<EntityRecord> batch)
        {
            _runtime.Peer.SendUnreliable(PacketType.TransformSnapshot, writer =>
            {
                writer.Write(_snapshotTick);
                writer.Write((ushort)batch.Count);
                foreach (var record in batch)
                {
                    writer.Write(record.EntityId);
                    var position = _runtime.Registry.IdToEntity[record.EntityId].transform.position;
                    writer.Write(position.x);
                    writer.Write(position.y);
                    writer.Write(position.z);
                }
            });
        }
    }
}
