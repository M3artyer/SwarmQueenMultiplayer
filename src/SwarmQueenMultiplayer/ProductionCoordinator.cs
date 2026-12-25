using System;
using System.Collections;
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
        }

        private const int RejectionHistoryLimit = 256;
        private static readonly CustomUnit[] UnitTypes = (CustomUnit[])Enum.GetValues(typeof(CustomUnit));
        private readonly MultiplayerRuntime _runtime;
        private readonly AuthoritativeProductionQueue _authorityQueue = new AuthoritativeProductionQueue();
        private readonly List<ProductionEntry> _replicated = new List<ProductionEntry>();
        private readonly Dictionary<int, RemoteRequestResult> _remoteRejections = new Dictionary<int, RemoteRequestResult>();
        private readonly Queue<int> _remoteRejectionOrder = new Queue<int>();
        private readonly ProductionPresenter _presenter;
        private ProductionEntry _startingHatch;
        private ProductionEntry _advancingHatch;
        private int _highestRemoteRequestId;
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
            _authorityQueue.WorldHatchTimedOut += entry => AbortHatch(entry, "World hatch timed out.");
        }

        internal EconomyLedger Ledger { get; } = new EconomyLedger();
        internal string LastMessage { get; private set; }

        internal IReadOnlyList<ProductionEntry> LocalProduction => SessionContext.IsAuthority
            ? _authorityQueue.ForPlayer(SessionContext.LocalPlayerId)
            : _replicated;

        internal event Action<SpawnRejectionReason> Rejected;

        internal void ResetSession()
        {
            _presenter.Clear();
            Ledger.Reset();
            _authorityQueue.Clear();
            _replicated.Clear();
            _remoteRejections.Clear();
            _remoteRejectionOrder.Clear();
            _startingHatch = null;
            _advancingHatch = null;
            _highestRemoteRequestId = 0;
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
                // The remote HUD only renders the client's active order.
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
                Rejected?.Invoke(SpawnRejectionReason.NotReady);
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
                    Rejected?.Invoke(result.Reason);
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
                if (requestId <= 0)
                {
                    SendRejection(requestId, unitType, SpawnRejectionReason.ProductionQueue);
                    return;
                }
                if (requestId <= _highestRemoteRequestId)
                {
                    BroadcastEconomy();
                    var active = _authorityQueue.Find(2, requestId);
                    if (active != null)
                    {
                        SendAccepted(active);
                    }
                    else if (_remoteRejections.TryGetValue(requestId, out var previous))
                    {
                        SendRejection(requestId, previous.UnitType, previous.Reason);
                    }
                    return;
                }
                _highestRemoteRequestId = requestId;
                var result = AcceptRequest(2, requestId, unitType);
                if (!result.Accepted)
                {
                    RememberRemoteRejection(requestId, result);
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
                Rejected?.Invoke(reason);
                MultiplayerPlugin.Log?.LogInfo($"spawn rejected: request #{requestId} {unitType} reason={reason}; no local queue was created.");
                _presenter.SyncVisuals();
            }
        }

        internal ProductionEntry GetWorldHatchForHostUnit(UnitController.UnitData unit)
        {
            var entry = _advancingHatch;
            return _authorityQueue.IsCurrentWorldHatch(entry) && entry.OwnerId == (unit.friendly ? 1 : 2) &&
                entry.UnitType == unit.unitType ? entry : null;
        }

        internal IEnumerator AttachWorldHatch(IEnumerator original)
        {
            var entry = _startingHatch;
            if (entry == null || entry.HatchAttached || original == null)
            {
                return original;
            }
            entry.HatchAttached = true;
            return AdvanceWorldHatch(original, entry);
        }

        internal void HandleHostUnitCreated(UnitController.UnitData unit, ProductionEntry hatch)
        {
            if (!SessionContext.IsAuthority || unit == null)
            {
                return;
            }
            var player = Ledger.ForPlayer(unit.friendly ? 1 : 2);
            if (_authorityQueue.Complete(hatch))
            {
                player.CompleteProduction(unit.unitType);
                LastMessage = $"Produced {unit.unitType} (#{hatch.RequestId}).";
            }
            else
            {
                player.MarkProduced(unit.unitType);
            }
            BroadcastEconomy();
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
                var totalSeconds = ProductionSeconds(player, unitType);
                var entry = new ProductionEntry
                {
                    OwnerId = ownerId,
                    RequestId = requestId,
                    UnitType = unitType,
                    Cost = stats.cost,
                    TotalSeconds = totalSeconds,
                    RemainingSeconds = totalSeconds,
                    State = ProductionEntryState.Queued
                };
                player.Nectar -= entry.Cost;
                player.MarkAccepted(unitType);
                player.LastRequestId = requestId;
                _authorityQueue.Add(entry);
                result = new RemoteRequestResult { Accepted = true, UnitType = unitType };
                LastMessage = $"Accepted {unitType} (#{requestId}) for player {ownerId}.";
                MultiplayerPlugin.Log?.LogInfo($"production accepted: owner={ownerId} request={requestId} type={unitType} nectar={player.Nectar} total={entry.TotalSeconds}.");
                SendAccepted(entry);
                BroadcastEconomy();
                _presenter.SyncVisuals();
            }
            return result;
        }

        private void BeginWorldHatch(ProductionEntry entry)
        {
            var config = UnitConfigManager.GetConfig(entry.UnitType);
            var hatchedEgg = HatchedEgg.Instance;
            var friendly = entry.OwnerId == 1;
            var queenAi = friendly ? null : UnityEngine.Object.FindObjectOfType<Queen_E_AI>();
            var stats = config?.GetBaseStats();
            if (stats == null || hatchedEgg == null || UnitController.Instance == null ||
                (friendly ? EggController.Instance == null : queenAi == null))
            {
                CancelHatch(entry, "Required scene objects or unit configuration are missing.");
                return;
            }
            var spawn = friendly ? EggController.Queenpos : (Vector3)queenAi.Queenpos;
            var target = friendly ? new Vector3(-6f, 2.31f, 0f) : new Vector3(76.31f, 0.85f, 0f);
            _startingHatch = entry;
            try
            {
                hatchedEgg.CreateEgg(spawn, target, entry.UnitType, stats, config.GetAttacks(), friendly);
            }
            catch (Exception exception)
            {
                AbortHatch(entry, exception.Message);
                return;
            }
            finally
            {
                _startingHatch = null;
            }
            if (!entry.HatchAttached)
            {
                AbortHatch(entry, "Could not attach the authoritative hatch to its coroutine.");
            }
        }

        private IEnumerator AdvanceWorldHatch(IEnumerator original, ProductionEntry entry)
        {
            while (_authorityQueue.IsCurrentWorldHatch(entry) && !_runtime.Combat.MatchEnded)
            {
                bool hasNext;
                object yielded;
                _advancingHatch = entry;
                try
                {
                    hasNext = original.MoveNext();
                    yielded = hasNext ? original.Current : null;
                }
                catch (Exception exception)
                {
                    AbortHatch(entry, exception.Message);
                    yield break;
                }
                finally
                {
                    _advancingHatch = null;
                }
                if (!hasNext)
                {
                    if (_authorityQueue.IsCurrentWorldHatch(entry))
                    {
                        AbortHatch(entry, "World hatch ended without registering the requested unit.");
                    }
                    yield break;
                }
                yield return yielded;
            }
        }

        private void CancelHatch(ProductionEntry entry, string reason)
        {
            if (!_authorityQueue.Complete(entry))
            {
                return;
            }
            var player = Ledger.ForPlayer(entry.OwnerId);
            player.MarkCancelled(entry.UnitType);
            player.Nectar += entry.Cost;
            LastMessage = $"Production failed for {entry.UnitType} (#{entry.RequestId}).";
            MultiplayerPlugin.Log?.LogWarning($"{LastMessage} {reason}");
            BroadcastEconomy();
            if (entry.OwnerId == 1)
            {
                Rejected?.Invoke(SpawnRejectionReason.InternalError);
            }
            else
            {
                RememberRemoteRejection(entry.RequestId, Reject(entry.UnitType, SpawnRejectionReason.InternalError));
            }
            _presenter.SyncVisuals();
        }

        private void AbortHatch(ProductionEntry entry, string reason)
        {
            var message = $"Authoritative hatch failed for player {entry.OwnerId}, request #{entry.RequestId}. {reason}";
            LastMessage = message;
            MultiplayerPlugin.Log?.LogError(message);
            _runtime.Peer?.Disconnect(message);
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
                if (entry.OwnerId != SessionContext.LocalPlayerId || _replicated.Any(item => item.RequestId == entry.RequestId))
                {
                    return;
                }
                _replicated.Add(entry);
                LastMessage = $"Request #{entry.RequestId} accepted.";
                _presenter.SyncVisuals();
            }
        }

        private void BroadcastProgress(int ownerId)
        {
            if (_runtime.Peer == null || !_runtime.Peer.IsConnected)
            {
                return;
            }
            var entries = _authorityQueue.ForPlayer(ownerId);
            if (entries.Count == 0)
            {
                return;
            }
            var entry = entries[0];
            _runtime.Peer.SendUnreliable(PacketType.ProductionProgress, writer =>
            {
                writer.Write(entry.OwnerId);
                writer.Write(entry.RequestId);
                writer.Write(entry.RemainingSeconds);
                writer.Write(entry.TotalSeconds);
                writer.Write((byte)entry.State);
            });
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
                if (entry == null || float.IsNaN(remaining) || float.IsInfinity(remaining) || total != entry.TotalSeconds ||
                    state < entry.State || state > ProductionEntryState.WorldHatching)
                {
                    return;
                }
                entry.RemainingSeconds = Mathf.Min(entry.RemainingSeconds, Mathf.Clamp(remaining, 0f, total));
                entry.State = state;
            }
        }

        private void SendRejection(int requestId, CustomUnit unitType, SpawnRejectionReason reason)
        {
            _runtime.Peer?.SendReliable(PacketType.SpawnRejected, writer =>
            {
                writer.Write(requestId);
                writer.Write((int)unitType);
                writer.Write((byte)reason);
            });
        }

        private void RememberRemoteRejection(int requestId, RemoteRequestResult result)
        {
            if (_remoteRejectionOrder.Count >= RejectionHistoryLimit)
            {
                _remoteRejections.Remove(_remoteRejectionOrder.Dequeue());
            }
            _remoteRejections.Add(requestId, result);
            _remoteRejectionOrder.Enqueue(requestId);
            SendRejection(requestId, result.UnitType, result.Reason);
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

        private static void WriteCounts(System.IO.BinaryWriter writer, PlayerState player)
        {
            foreach (var unitType in UnitTypes)
            {
                writer.Write(player.GetLiveCount(unitType));
                writer.Write(player.GetPendingCount(unitType));
            }
        }

        private static PlayerState ReadCounts(System.IO.BinaryReader reader)
        {
            var player = new PlayerState(0);
            foreach (var unitType in UnitTypes)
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
