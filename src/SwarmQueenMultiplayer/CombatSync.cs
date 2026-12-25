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
        private const int SnapshotEntityBytes = sizeof(int) + 3 * sizeof(float);
        private readonly MultiplayerRuntime _runtime;
        private readonly List<EntityRecord> _snapshotBatch = new List<EntityRecord>(EntitiesPerSnapshot);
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
            _snapshotBatch.Clear();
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
            if (version == 0)
            {
                return;
            }
            if (SessionContext.IsSceneReady && _runtime.Peer != null && _runtime.Peer.IsConnected)
            {
                _runtime.Peer.SendReliable(PacketType.EntityDeath, writer =>
                {
                    writer.Write(entityId);
                    writer.Write(version);
                });
            }
            var record = _runtime.Registry.GetRecord(entityId);
            if (record?.Kind == EntityKind.Unit)
            {
                _runtime.Production.MarkDied(record.OwnerId, record.UnitType);
            }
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
            if (!SessionContext.IsAuthority || !SessionContext.IsSceneReady || attacker?.currentTarget == null ||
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
                var tick = reader.ReadUInt32();
                var count = reader.ReadUInt16();
                if (count > 32 || reader.BaseStream.Length - reader.BaseStream.Position != count * SnapshotEntityBytes)
                {
                    throw new InvalidOperationException("Invalid snapshot entity count or payload length.");
                }
                for (var i = 0; i < count; i++)
                {
                    var entityId = reader.ReadInt32();
                    var position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    if (IsFinite(position.x) && IsFinite(position.y) && IsFinite(position.z))
                    {
                        _runtime.Registry.ApplyPosition(entityId, position, tick);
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
                if (IsFinite(health))
                {
                    _runtime.Registry.ApplyHealth(entityId, health, version);
                }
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
                if (_runtime.Registry.ApplyDeath(entityId, version))
                {
                    _runtime.RemoteFactory.PlayDeath(entityId);
                }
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
                    var losingQueen = UnitController.Instance?.allQueens?.FirstOrDefault(item => item != null && item.isFriendly == (loserPlayerId == 1));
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
                _runtime.Registry.GetRecord(sourceId)?.Puppet?.PlayAttack();
                if (IsFinite(targetPosition.x) && IsFinite(targetPosition.y) && IsFinite(targetPosition.z) &&
                    ElectricSparkController.Instance != null && UnitControl.CanDrawBlood)
                {
                    ElectricSparkController.Instance.CreateBlood(targetPosition, Vector2.up, Color.white, 10, 1f);
                }
            }
        }

        private void BroadcastChangedHealth()
        {
            foreach (var record in _runtime.Registry.Records)
            {
                if (record.IsDead || !record.TryGetHealth(out var health) || !IsFinite(health))
                {
                    continue;
                }
                if (record.LastBroadcastHealth.HasValue && Mathf.Approximately(record.LastBroadcastHealth.Value, health))
                {
                    continue;
                }
                record.LastBroadcastHealth = health;
                var version = ++record.StateVersion;
                _runtime.Peer.SendReliable(PacketType.HealthUpdate, writer =>
                {
                    writer.Write(record.EntityId);
                    writer.Write(health);
                    writer.Write(0f);
                    writer.Write(version);
                });
            }
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private void BroadcastSnapshots()
        {
            _snapshotTick++;
            foreach (var record in _runtime.Registry.Records)
            {
                if (record.IsDead || !_runtime.Registry.IdToEntity.TryGetValue(record.EntityId, out var entity) || entity == null || !entity.activeSelf)
                {
                    continue;
                }
                _snapshotBatch.Add(record);
                if (_snapshotBatch.Count == EntitiesPerSnapshot)
                {
                    SendSnapshotBatch();
                }
            }
            if (_snapshotBatch.Count > 0)
            {
                SendSnapshotBatch();
            }
        }

        private void SendSnapshotBatch()
        {
            try
            {
                _runtime.Peer.SendUnreliable(PacketType.TransformSnapshot, writer =>
                {
                    writer.Write(_snapshotTick);
                    writer.Write((ushort)_snapshotBatch.Count);
                    foreach (var record in _snapshotBatch)
                    {
                        writer.Write(record.EntityId);
                        var position = _runtime.Registry.IdToEntity[record.EntityId].transform.position;
                        writer.Write(position.x);
                        writer.Write(position.y);
                        writer.Write(position.z);
                    }
                });
            }
            finally
            {
                _snapshotBatch.Clear();
            }
        }
    }
}
