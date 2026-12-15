using System;
using System.Collections.Generic;
using System.Linq;
using SwarmQueenMultiplayer.Core;
using SwarmQueenMultiplayer.Network;
using SwarmQueenMultiplayer.Sync;
using UnityEngine;

namespace SwarmQueenMultiplayer
{
    internal sealed class ProductionCoordinator
    {
        private sealed class RemoteRequestResult
        {
            internal bool Accepted;
            internal CustomUnit UnitType;
            internal SpawnRejectionReason Reason;
            internal ProductionEntry Entry;
        }

        private readonly MultiplayerRuntime _runtime;
        private readonly AuthoritativeProductionQueue _authorityQueue = new AuthoritativeProductionQueue();
        private readonly List<ProductionEntry> _replicated = new List<ProductionEntry>();
        private readonly Dictionary<long, RemoteRequestResult> _requests = new Dictionary<long, RemoteRequestResult>();
        private readonly ProductionPresenter _presenter;
        private int _nextRequestId;
        private uint _economyRevision;
        private uint _lastEconomyRevision;
        private float _nextProgressAt;
        private int _economyLogs;

        internal ProductionCoordinator(MultiplayerRuntime runtime)
        {
            _runtime = runtime;
            _presenter = new ProductionPresenter(runtime);
            _authorityQueue.WorldHatchRequested += BeginWorldHatch;
        }

        internal EconomyLedger Ledger { get; } = new EconomyLedger();
        internal string LastMessage { get; private set; }

        internal IEnumerable<ProductionEntry> LocalProduction => SessionContext.IsAuthority
            ? _authorityQueue.ForPlayer(SessionContext.LocalPlayerId)
            : _replicated.Where(item => item.OwnerId == SessionContext.LocalPlayerId);

        internal void ResetSession()
        {
            _presenter.Clear();
            Ledger.Reset();
            _authorityQueue.Clear();
            _replicated.Clear();
            _requests.Clear();
            _nextRequestId = 0;
            _economyRevision = 0;
            _lastEconomyRevision = 0;
            _nextProgressAt = 0;
            _economyLogs = 0;
            LastMessage = null;
        }

        internal void Tick()
        {
            if (!SessionContext.IsMatchActive)
            {
                return;
            }
            _presenter.ApplyMirror();
            if (!SessionContext.IsAuthority || !SessionContext.IsSceneReady || _runtime.Combat.MatchEnded)
            {
                return;
            }
            _authorityQueue.Tick(Time.deltaTime);
            if (Time.unscaledTime >= _nextProgressAt)
            {
                _nextProgressAt = Time.unscaledTime + 0.1f;
                BroadcastProgress(1);
                BroadcastProgress(2);
            }
        }

        internal void BeforeHudUpdate()
        {
            _presenter.ApplyMirror();
        }

        internal void AfterHudUpdate()
        {
            _presenter.SyncVisuals();
        }

        internal void ClearPresentation()
        {
            _presenter.Clear();
        }

        internal void RequestSpawn(CustomUnit unitType)
        {
            if (!SessionContext.IsMatchActive || !SessionContext.LocalSceneReady || _runtime.Combat.MatchEnded)
            {
                LastMessage = "Waiting for the multiplayer match to be ready.";
                return;
            }
            var requestId = ++_nextRequestId;
            Ledger.ForPlayer(SessionContext.LocalPlayerId).LastRequestId = requestId;
            if (SessionContext.IsAuthority)
            {
                var result = AcceptRequest(1, requestId, unitType);
                if (!result.Accepted)
                {
                    LastMessage = $"Request #{requestId} {unitType}: {result.Reason}";
                }
                return;
            }
            if (_runtime.Peer == null || !_runtime.Peer.IsConnected)
            {
                LastMessage = "Not connected.";
                return;
            }
            LastMessage = $"Requesting {unitType} (#{requestId}).";
            MultiplayerPlugin.Log?.LogInfo($"sending production request #{requestId} type={unitType} match={SessionContext.MatchId}.");
            _runtime.Peer.SendReliable(PacketType.RequestSpawn, writer =>
            {
                writer.Write(requestId);
                writer.Write((int)unitType);
            });
        }

        internal void HandleSpawnRequest(PacketEnvelope packet)
        {
            if (!SessionContext.IsAuthority)
            {
                return;
            }
            using (var reader = packet.CreateReader())
            {
                var requestId = reader.ReadInt32();
                var unitType = (CustomUnit)reader.ReadInt32();
                PacketReader.RequireEnd(reader);
                if (_requests.TryGetValue(Key(2, requestId), out var previous))
                {
                    if (previous.Accepted && _authorityQueue.Find(2, requestId) != null)
                    {
                        SendAccepted(previous.Entry);
                    }
                    else
                    {
                        SendRejection(requestId, previous.UnitType, previous.Reason);
                    }
                    BroadcastEconomy();
                    return;
                }
                var result = AcceptRequest(2, requestId, unitType);
                if (!result.Accepted)
                {
                    SendRejection(requestId, unitType, result.Reason);
                }
            }
        }

        internal void HandleSpawnRejected(PacketEnvelope packet)
        {
            if (SessionContext.IsAuthority)
            {
                return;
            }
            using (var reader = packet.CreateReader())
            {
                var requestId = reader.ReadInt32();
                var unitType = (CustomUnit)reader.ReadInt32();
                var reason = (SpawnRejectionReason)reader.ReadByte();
                PacketReader.RequireEnd(reader);
                _replicated.RemoveAll(item => item.OwnerId == SessionContext.LocalPlayerId && item.RequestId == requestId);
                LastMessage = $"Request #{requestId} {unitType}: {reason}";
                MultiplayerPlugin.Log?.LogInfo($"spawn rejected: request #{requestId} {unitType} reason={reason}; no local queue was created.");
                _presenter.SyncVisuals();
            }
        }

        internal int GetRequestIdForHostUnit(UnitController.UnitData unit)
        {
            return _authorityQueue.MatchWorldHatch(unit)?.RequestId ?? 0;
        }

        internal void HandleHostUnitCreated(UnitController.UnitData unit)
        {
            if (!SessionContext.IsAuthority || unit == null)
            {
                return;
            }
            var entry = _authorityQueue.MatchWorldHatch(unit);
            if (entry != null)
            {
                _authorityQueue.Complete(entry);
                LastMessage = $"Produced {unit.unitType} (#{entry.RequestId}).";
            }
            MarkProduced(unit.friendly ? 1 : 2, unit.unitType);
            _presenter.SyncVisuals();
        }

        internal void HandleEntitySpawned(SpawnEntityData data)
        {
            if (SessionContext.IsAuthority || data.RequestId <= 0)
            {
                return;
            }
            _replicated.RemoveAll(item => item.OwnerId == data.OwnerId && item.RequestId == data.RequestId);
            _presenter.SyncVisuals();
        }

        internal void MarkProduced(int ownerId, CustomUnit unitType)
        {
            if (!SessionContext.IsAuthority)
            {
                return;
            }
            Ledger.ForPlayer(ownerId).MarkProduced(unitType);
            ApplyHostDisplay();
            BroadcastEconomy();
        }

        internal void MarkDied(int ownerId, CustomUnit unitType)
        {
            if (!SessionContext.IsAuthority || ownerId == 0)
            {
                return;
            }
            Ledger.ForPlayer(ownerId).MarkDied(unitType);
            ApplyHostDisplay();
            BroadcastEconomy();
        }

        internal void ApplyHostDisplay()
        {
            _presenter.ApplyMirror();
        }

        internal void BroadcastEconomy()
        {
            var peer = _runtime.Peer;
            if (!SessionContext.IsAuthority || peer == null || !peer.IsConnected)
            {
                return;
            }
            var revision = ++_economyRevision;
            peer.SendReliable(PacketType.EconomyState, writer =>
            {
                writer.Write(revision);
                writer.Write(Ledger.Host.Nectar);
                writer.Write(Ledger.Client.Nectar);
                writer.Write(Ledger.Client.LastRequestId);
                WriteCounts(writer, Ledger.Host);
                WriteCounts(writer, Ledger.Client);
            });
            _presenter.ApplyMirror();
        }

        internal void ApplyEconomyState(PacketEnvelope packet)
        {
            if (SessionContext.IsAuthority)
            {
                return;
            }
            using (var reader = packet.CreateReader())
            {
                var revision = reader.ReadUInt32();
                var hostNectar = reader.ReadSingle();
                var clientNectar = reader.ReadSingle();
                var lastRequestId = reader.ReadInt32();
                var host = ReadCounts(reader);
                var client = ReadCounts(reader);
                PacketReader.RequireEnd(reader);
                if (revision <= _lastEconomyRevision)
                {
                    return;
                }
                _lastEconomyRevision = revision;
                Ledger.Host.Nectar = hostNectar;
                Ledger.Client.Nectar = clientNectar;
                Ledger.Client.LastRequestId = lastRequestId;
                CopyCounts(host, Ledger.Host);
                CopyCounts(client, Ledger.Client);
                _presenter.ApplyMirror();
                LastMessage = $"Economic state confirmed for request #{Ledger.Client.LastRequestId}.";
                if (_economyLogs < 8)
                {
                    _economyLogs++;
                    MultiplayerPlugin.Log?.LogInfo($"economy state revision={revision} host={Ledger.Host.Nectar} client={Ledger.Client.Nectar} local={Ledger.ForPlayer(SessionContext.LocalPlayerId).Nectar}.");
                }
            }
        }

        private RemoteRequestResult AcceptRequest(int ownerId, int requestId, CustomUnit unitType)
        {
            RemoteRequestResult result;
            if (!SessionContext.IsSceneReady || _runtime.Combat.MatchEnded)
            {
                result = Reject(unitType, SpawnRejectionReason.NotReady);
            }
            else if (!Ledger.CanProduce(ownerId, unitType, out var reason))
            {
                result = Reject(unitType, reason);
            }
            else
            {
                var player = Ledger.ForPlayer(ownerId);
                var stats = UnitConfigManager.GetConfig(unitType).GetBaseStats();
                var entry = new ProductionEntry
                {
                    OwnerId = ownerId,
                    RequestId = requestId,
                    UnitType = unitType,
                    TotalSeconds = ProductionSeconds(player, unitType),
                    RemainingSeconds = ProductionSeconds(player, unitType),
                    State = ProductionEntryState.Queued
                };
                player.Nectar -= stats.cost;
                player.MarkAccepted(unitType);
                player.LastRequestId = requestId;
                _authorityQueue.Add(entry);
                result = new RemoteRequestResult { Accepted = true, UnitType = unitType, Entry = entry };
                LastMessage = $"Accepted {unitType} (#{requestId}) for player {ownerId}.";
                MultiplayerPlugin.Log?.LogInfo($"production accepted: owner={ownerId} request={requestId} type={unitType} nectar={player.Nectar} total={entry.TotalSeconds}.");
                SendAccepted(entry);
                BroadcastEconomy();
                _presenter.SyncVisuals();
            }
            _requests[Key(ownerId, requestId)] = result;
            return result;
        }

        private void BeginWorldHatch(ProductionEntry entry)
        {
            var config = UnitConfigManager.GetConfig(entry.UnitType);
            var hatchedEgg = HatchedEgg.Instance;
            var queenAi = UnityEngine.Object.FindObjectOfType<Queen_E_AI>();
            if (config == null || hatchedEgg == null || queenAi == null)
            {
                MultiplayerPlugin.Log?.LogError($"Cannot hatch authoritative request #{entry.RequestId}: scene objects are missing.");
                return;
            }
            var friendly = entry.OwnerId == 1;
            var spawn = friendly ? EggController.Queenpos : (Vector3)queenAi.Queenpos;
            var target = friendly ? new Vector3(-6f, 2.31f, 0f) : new Vector3(76.31f, 0.85f, 0f);
            MultiplayerPlugin.Log?.LogInfo($"world hatch started: owner={entry.OwnerId} request={entry.RequestId} type={entry.UnitType}.");
            hatchedEgg.CreateEgg(spawn, target, entry.UnitType, config.GetBaseStats(), config.GetAttacks(), friendly);
        }

        private void SendAccepted(ProductionEntry entry)
        {
            if (entry == null || _runtime.Peer == null || !_runtime.Peer.IsConnected)
            {
                return;
            }
            _runtime.Peer.SendReliable(PacketType.ProductionAccepted, writer =>
            {
                writer.Write(entry.OwnerId);
                writer.Write(entry.RequestId);
                writer.Write((int)entry.UnitType);
                writer.Write(entry.TotalSeconds);
            });
        }

        internal void HandleAccepted(PacketEnvelope packet)
        {
            if (SessionContext.IsAuthority)
            {
                return;
            }
            using (var reader = packet.CreateReader())
            {
                var entry = new ProductionEntry
                {
                    OwnerId = reader.ReadInt32(),
                    RequestId = reader.ReadInt32(),
                    UnitType = (CustomUnit)reader.ReadInt32(),
                    TotalSeconds = reader.ReadSingle(),
                    State = ProductionEntryState.Queued
                };
                entry.RemainingSeconds = entry.TotalSeconds;
                PacketReader.RequireEnd(reader);
                if ((entry.OwnerId != 1 && entry.OwnerId != 2) || entry.RequestId <= 0 || entry.TotalSeconds <= 0f ||
                    float.IsNaN(entry.TotalSeconds) || float.IsInfinity(entry.TotalSeconds) || UnitConfigManager.GetConfig(entry.UnitType) == null)
                {
                    return;
                }
                if (_replicated.All(item => item.OwnerId != entry.OwnerId || item.RequestId != entry.RequestId))
                {
                    _replicated.Add(entry);
                }
                if (entry.OwnerId == SessionContext.LocalPlayerId)
                {
                    LastMessage = $"Request #{entry.RequestId} accepted.";
                }
                _presenter.SyncVisuals();
            }
        }

        private void BroadcastProgress(int ownerId)
        {
            if (_runtime.Peer == null || !_runtime.Peer.IsConnected)
            {
                return;
            }
            foreach (var entry in _authorityQueue.ForPlayer(ownerId))
            {
                _runtime.Peer.SendUnreliable(PacketType.ProductionProgress, writer =>
                {
                    writer.Write(entry.OwnerId);
                    writer.Write(entry.RequestId);
                    writer.Write(entry.RemainingSeconds);
                    writer.Write(entry.TotalSeconds);
                    writer.Write((byte)entry.State);
                });
            }
        }

        internal void HandleProgress(PacketEnvelope packet)
        {
            if (SessionContext.IsAuthority)
            {
                return;
            }
            using (var reader = packet.CreateReader())
            {
                var ownerId = reader.ReadInt32();
                var requestId = reader.ReadInt32();
                var remaining = reader.ReadSingle();
                var total = reader.ReadSingle();
                var state = (ProductionEntryState)reader.ReadByte();
                PacketReader.RequireEnd(reader);
                var entry = _replicated.FirstOrDefault(item => item.OwnerId == ownerId && item.RequestId == requestId);
                if (entry == null || float.IsNaN(remaining) || float.IsInfinity(remaining) || total <= 0f ||
                    !Enum.IsDefined(typeof(ProductionEntryState), state))
                {
                    return;
                }
                entry.RemainingSeconds = Mathf.Clamp(remaining, 0f, total);
                entry.TotalSeconds = total;
                entry.State = state;
            }
        }

        private void SendRejection(int requestId, CustomUnit unitType, SpawnRejectionReason reason)
        {
            _runtime.Peer.SendReliable(PacketType.SpawnRejected, writer =>
            {
                writer.Write(requestId);
                writer.Write((int)unitType);
                writer.Write((byte)reason);
            });
        }

        private static RemoteRequestResult Reject(CustomUnit unitType, SpawnRejectionReason reason)
        {
            return new RemoteRequestResult { Accepted = false, UnitType = unitType, Reason = reason };
        }

        private static float ProductionSeconds(PlayerState player, CustomUnit unitType)
        {
            if (PlayerState.IsHarvester(unitType))
            {
                return player.GetHarvesterLiveCount() < 4 ? 2f : 8f;
            }
            return unitType == (CustomUnit)22 ? 8f : 2f;
        }

        private static long Key(int ownerId, int requestId)
        {
            return ((long)ownerId << 32) | (uint)requestId;
        }

        private static void WriteCounts(System.IO.BinaryWriter writer, PlayerState player)
        {
            foreach (CustomUnit unitType in Enum.GetValues(typeof(CustomUnit)))
            {
                writer.Write(player.GetLiveCount(unitType));
                writer.Write(player.GetPendingCount(unitType));
            }
        }

        private static PlayerState ReadCounts(System.IO.BinaryReader reader)
        {
            var player = new PlayerState(0);
            foreach (CustomUnit unitType in Enum.GetValues(typeof(CustomUnit)))
            {
                player.LiveUnits[unitType] = reader.ReadInt32();
                player.PendingUnits[unitType] = reader.ReadInt32();
            }
            return player;
        }

        private static void CopyCounts(PlayerState source, PlayerState target)
        {
            target.LiveUnits.Clear();
            target.PendingUnits.Clear();
            foreach (var pair in source.LiveUnits)
            {
                target.LiveUnits[pair.Key] = pair.Value;
            }
            foreach (var pair in source.PendingUnits)
            {
                target.PendingUnits[pair.Key] = pair.Value;
            }
        }
    }
}
