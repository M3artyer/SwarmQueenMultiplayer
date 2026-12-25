using System;
using System.Linq;
using SwarmQueenMultiplayer.Network;
using UnityEngine;

namespace SwarmQueenMultiplayer.Core
{
    internal sealed class SkillCoordinator
    {
        private const byte NeurotoxinSkillId = 1;
        private const float NeurotoxinCost = 15f;
        private const float NeurotoxinCooldown = 60f;

        private readonly MultiplayerRuntime _runtime;
        private int _nextRequestId;
        private int _lastRemoteRequestId;
        private float _remoteReadyAt;
        private bool _executingRemote;
        private bool _remoteVisual;

        internal SkillCoordinator(MultiplayerRuntime runtime)
        {
            _runtime = runtime;
        }

        internal string LastMessage { get; private set; }
        internal bool IsExecutingRemote => _executingRemote;
        internal bool IsApplyingRemoteVisual => _remoteVisual;

        internal void Reset()
        {
            _nextRequestId = 0;
            _lastRemoteRequestId = 0;
            _remoteReadyAt = 0f;
            _executingRemote = false;
            _remoteVisual = false;
            LastMessage = null;
        }

        internal bool RequestNeurotoxin(Vector2 target)
        {
            if (!SessionContext.IsMatchActive || SessionContext.IsAuthority || !SessionContext.IsSceneReady ||
                _runtime.Peer == null || !_runtime.Peer.IsConnected || _runtime.Combat.MatchEnded)
            {
                return false;
            }
            var requestId = ++_nextRequestId;
            _runtime.Peer.SendReliable(PacketType.RequestSkill, writer =>
            {
                writer.Write(NeurotoxinSkillId);
                writer.Write(requestId);
                writer.Write(target.x);
                writer.Write(target.y);
            });
            LastMessage = $"Neurotoxin request #{requestId} sent for the right side.";
            MultiplayerPlugin.Log?.LogInfo($"skill request: neurotoxin #{requestId} target=({target.x:F2},{target.y:F2}).");
            return true;
        }

        internal void HandleSkillRequest(PacketEnvelope packet)
        {
            if (!SessionContext.IsAuthority)
            {
                return;
            }
            using (var reader = packet.CreateReader())
            {
                var skillId = reader.ReadByte();
                var requestId = reader.ReadInt32();
                var target = new Vector2(reader.ReadSingle(), reader.ReadSingle());
                PacketReader.RequireEnd(reader);
                if (requestId <= _lastRemoteRequestId)
                {
                    return;
                }
                _lastRemoteRequestId = requestId;
                if (skillId != NeurotoxinSkillId || float.IsNaN(target.x) || float.IsNaN(target.y) ||
                    float.IsInfinity(target.x) || float.IsInfinity(target.y) || Mathf.Abs(target.x) > 100f || Mathf.Abs(target.y) > 50f)
                {
                    SendSkillRejected(requestId, skillId, 1);
                    return;
                }
                if (!SessionContext.IsSceneReady || _runtime.Combat.MatchEnded)
                {
                    SendSkillRejected(requestId, skillId, 2);
                    return;
                }
                if (_runtime.Production.Ledger.Client.Nectar < NeurotoxinCost)
                {
                    SendSkillRejected(requestId, skillId, 3);
                    return;
                }
                if (Time.time < _remoteReadyAt)
                {
                    SendSkillRejected(requestId, skillId, 4);
                    return;
                }
                var show = NeurotoxinShow.Instance;
                var queenAi = UnityEngine.Object.FindObjectOfType<Queen_E_AI>();
                if (show == null || queenAi == null)
                {
                    SendSkillRejected(requestId, skillId, 2);
                    return;
                }

                PlayRightAnimation(queenAi);
                try
                {
                    _executingRemote = true;
                    show.SpawnAndMoveDirectly(new Vector2(80f, 4.8f), target, false, 12f, 1f);
                }
                catch (Exception exception)
                {
                    MultiplayerPlugin.Log.LogError(exception);
                    SendSkillRejected(requestId, skillId, 2);
                    return;
                }
                finally
                {
                    // The original cast debits its static display field. Only the ledger settles the cost.
                    _executingRemote = false;
                    _runtime.Production.ApplyHostDisplay();
                }
                _remoteReadyAt = Time.time + NeurotoxinCooldown;
                _runtime.Production.Ledger.Client.Nectar -= NeurotoxinCost;
                _runtime.Production.ApplyHostDisplay();
                _runtime.Production.BroadcastEconomy();
                BroadcastRemoteEffect(target, false);
                LastMessage = $"Right neurotoxin accepted (#{requestId}).";
                MultiplayerPlugin.Log?.LogInfo($"right neurotoxin accepted: request={requestId}, nectar={_runtime.Production.Ledger.Client.Nectar}, target=({target.x:F2},{target.y:F2}).");
            }
        }

        internal void HandleSkillRejected(PacketEnvelope packet)
        {
            if (SessionContext.IsAuthority)
            {
                return;
            }
            using (var reader = packet.CreateReader())
            {
                var requestId = reader.ReadInt32();
                var skillId = reader.ReadByte();
                var reason = reader.ReadByte();
                PacketReader.RequireEnd(reader);
                if (skillId == NeurotoxinSkillId && NeurotoxinShow.Instance != null)
                {
                    NeurotoxinShow.Instance.Cooldown = 0f;
                    NeurotoxinShow.Instance.CanMove = true;
                }
                LastMessage = $"Skill #{requestId} rejected, reason={reason}.";
                MultiplayerPlugin.Log?.LogInfo(LastMessage);
            }
        }

        internal void HandleRemoteEffect(Vector2 target, bool friendly)
        {
            var show = NeurotoxinShow.Instance;
            var queenAi = UnityEngine.Object.FindObjectOfType<Queen_E_AI>();
            if (show == null || queenAi == null)
            {
                return;
            }
            if (friendly)
            {
                if (show.QueenHead != null)
                {
                    show.QueenHead.enabled = true;
                    show.QueenHead.Play("queen_toxin");
                }
            }
            else
            {
                PlayRightAnimation(queenAi);
            }
            try
            {
                _remoteVisual = true;
                show.SpawnAndMoveDirectly(new Vector2(friendly ? -10f : 80f, 4.8f), target, friendly, 12f, 1f);
            }
            finally
            {
                _remoteVisual = false;
                _runtime.Production.ApplyHostDisplay();
            }
        }

        internal bool CanCastLeft => SessionContext.IsSceneReady && !_runtime.Combat.MatchEnded &&
            _runtime.Production.Ledger.Host.Nectar >= NeurotoxinCost;

        internal void CompleteHostLeftCast(Vector2 target)
        {
            _runtime.Production.Ledger.Host.Nectar -= NeurotoxinCost;
            _runtime.Production.ApplyHostDisplay();
            _runtime.Production.BroadcastEconomy();
            BroadcastRemoteEffect(target, true);
        }

        private void BroadcastRemoteEffect(Vector2 target, bool friendly)
        {
            var queen = UnitController.Instance.allQueens.FirstOrDefault(item => item != null && item.isFriendly == friendly);
            var sourceId = 0;
            if (queen != null)
            {
                _runtime.Registry.TryGetEntityId(queen.gameObject, out sourceId);
            }
            _runtime.Peer.SendReliable(PacketType.PlayEffect, writer =>
            {
                writer.Write(sourceId);
                writer.Write(target.x);
                writer.Write(target.y);
                writer.Write(0f);
                writer.Write((byte)(friendly ? 3 : 2));
            });
        }

        private static void PlayRightAnimation(Queen_E_AI queenAi)
        {
            var queen = queenAi.GetComponent<QueenUnit>();
            if (queen?.Headanim != null)
            {
                queen.Headanim.enabled = true;
                queen.Headanim.Play("queen_toxin_E");
            }
        }

        private void SendSkillRejected(int requestId, byte skillId, byte reason)
        {
            _runtime.Peer.SendReliable(PacketType.SkillRejected, writer =>
            {
                writer.Write(requestId);
                writer.Write(skillId);
                writer.Write(reason);
            });
        }
    }
}
