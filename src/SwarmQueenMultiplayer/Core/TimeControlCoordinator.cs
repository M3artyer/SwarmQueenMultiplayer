using System;
using SwarmQueenMultiplayer.Network;
using UnityEngine;

namespace SwarmQueenMultiplayer.Core
{
    internal enum TimeControlResultState : byte
    {
        Pending,
        Applied,
        Rejected,
        Expired,
        Busy
    }

    internal sealed class TimeControlCoordinator
    {
        internal sealed class PendingVote
        {
            internal int RequestId;
            internal int InitiatorId;
            internal int SpeedIndex;
            internal bool Paused;
            internal float ExpiresAt;
        }

        [ThreadStatic]
        private static bool _applying;

        private readonly MultiplayerRuntime _runtime;
        private int _nextRequestId;

        internal TimeControlCoordinator(MultiplayerRuntime runtime)
        {
            _runtime = runtime;
        }

        internal static bool IsApplying => _applying;
        internal PendingVote Pending { get; private set; }
        internal int CurrentSpeedIndex { get; private set; }
        internal float CurrentTimeScale { get; private set; } = 1f;
        internal string LastMessage { get; private set; }
        internal bool CanAccept => Pending != null && Pending.InitiatorId != SessionContext.LocalPlayerId;

        internal void Reset()
        {
            Pending = null;
            _nextRequestId = 0;
            CurrentSpeedIndex = 0;
            CurrentTimeScale = 1f;
            LastMessage = null;
            if (SessionContext.IsMatchActive)
            {
                ApplyScale(1f);
            }
        }

        internal void Tick()
        {
            if (SessionContext.Phase != MatchPhase.Playing || _runtime.Peer == null || !_runtime.Peer.IsConnected)
            {
                return;
            }
            if (SessionContext.IsAuthority && Pending != null && Time.unscaledTime >= Pending.ExpiresAt)
            {
                var expired = Pending;
                Pending = null;
                SendResult(TimeControlResultState.Expired, expired);
            }
        }

        internal void RequestPause(bool paused)
        {
            RequestChange(CurrentSpeedIndex, paused);
        }

        internal void RequestSpeed(int speedIndex)
        {
            RequestChange(speedIndex, false);
        }

        internal void RequestQuickSpeed(bool pressed)
        {
            if (pressed)
            {
                RequestSpeed(Math.Min(CurrentSpeedIndex + 1, UnitControl.GameSpeedValues.Count - 1));
            }
            else
            {
                RequestSpeed(0);
            }
        }

        internal void AcceptPending()
        {
            if (!CanAccept)
            {
                return;
            }
            if (SessionContext.IsAuthority)
            {
                ApplyPending();
            }
            else
            {
                SendVote(1, Pending);
            }
        }

        internal void RejectPending()
        {
            if (Pending == null)
            {
                return;
            }
            if (SessionContext.IsAuthority)
            {
                var rejected = Pending;
                Pending = null;
                SendResult(TimeControlResultState.Rejected, rejected);
            }
            else
            {
                SendVote(2, Pending);
            }
        }

        internal void HandleVote(PacketEnvelope packet)
        {
            if (!SessionContext.IsAuthority)
            {
                return;
            }
            using (var reader = packet.CreateReader())
            {
                var kind = reader.ReadByte();
                var requestId = reader.ReadInt32();
                var speedIndex = reader.ReadInt32();
                var paused = reader.ReadBoolean();
                PacketReader.RequireEnd(reader);
                if (SessionContext.Phase != MatchPhase.Playing || requestId <= 0)
                {
                    return;
                }
                if (kind == 0)
                {
                    if (Pending != null)
                    {
                        SendResult(TimeControlResultState.Busy, new PendingVote { RequestId = requestId, InitiatorId = 2, SpeedIndex = speedIndex, Paused = paused });
                        return;
                    }
                    if (!IsValidSpeedIndex(speedIndex))
                    {
                        return;
                    }
                    Pending = new PendingVote
                    {
                        RequestId = requestId,
                        InitiatorId = 2,
                        SpeedIndex = speedIndex,
                        Paused = paused,
                        ExpiresAt = Time.unscaledTime + 15f
                    };
                    SendResult(TimeControlResultState.Pending, Pending);
                    return;
                }
                if (Pending == null || Pending.RequestId != requestId)
                {
                    return;
                }
                if (kind == 1 && Pending.InitiatorId != 2)
                {
                    ApplyPending();
                }
                else if (kind == 2)
                {
                    var rejected = Pending;
                    Pending = null;
                    SendResult(TimeControlResultState.Rejected, rejected);
                }
            }
        }

        internal void HandleResult(PacketEnvelope packet)
        {
            if (SessionContext.IsAuthority)
            {
                return;
            }
            using (var reader = packet.CreateReader())
            {
                var state = (TimeControlResultState)reader.ReadByte();
                var vote = new PendingVote
                {
                    RequestId = reader.ReadInt32(),
                    InitiatorId = reader.ReadInt32(),
                    SpeedIndex = reader.ReadInt32(),
                    Paused = reader.ReadBoolean()
                };
                var scale = reader.ReadSingle();
                PacketReader.RequireEnd(reader);
                if (state == TimeControlResultState.Pending)
                {
                    vote.ExpiresAt = Time.unscaledTime + 15f;
                    Pending = vote;
                    return;
                }
                if (Pending != null && (Pending.RequestId != vote.RequestId || Pending.InitiatorId != vote.InitiatorId))
                {
                    return;
                }
                Pending = null;
                LastMessage = state.ToString();
                if (state == TimeControlResultState.Applied && IsValidSpeedIndex(vote.SpeedIndex) && !float.IsNaN(scale) && !float.IsInfinity(scale) && scale >= 0f && scale <= 10f)
                {
                    CurrentSpeedIndex = vote.SpeedIndex;
                    CurrentTimeScale = scale;
                    ApplyScale(scale);
                }
            }
        }

        private void RequestChange(int speedIndex, bool paused)
        {
            if (SessionContext.Phase != MatchPhase.Playing || _runtime.Peer == null || !_runtime.Peer.IsConnected || _runtime.Combat.MatchEnded || Pending != null || !IsValidSpeedIndex(speedIndex))
            {
                return;
            }
            var vote = new PendingVote
            {
                // Distinct IDs also disambiguate crossed cancellation and acceptance packets.
                RequestId = 2 * ++_nextRequestId + (SessionContext.IsAuthority ? 0 : 1),
                InitiatorId = SessionContext.LocalPlayerId,
                SpeedIndex = speedIndex,
                Paused = paused,
                ExpiresAt = Time.unscaledTime + 15f
            };
            Pending = vote;
            if (SessionContext.IsAuthority)
            {
                SendResult(TimeControlResultState.Pending, vote);
            }
            else
            {
                SendVote(0, vote);
            }
        }

        private void ApplyPending()
        {
            if (Pending == null)
            {
                return;
            }
            if (SessionContext.Phase != MatchPhase.Playing || Time.unscaledTime >= Pending.ExpiresAt)
            {
                Tick();
                return;
            }
            var applied = Pending;
            Pending = null;
            CurrentSpeedIndex = applied.SpeedIndex;
            CurrentTimeScale = applied.Paused ? 0f : UnitControl.GameSpeedValues[applied.SpeedIndex];
            ApplyScale(CurrentTimeScale);
            SendResult(TimeControlResultState.Applied, applied);
        }

        private void SendVote(byte kind, PendingVote vote)
        {
            _runtime.Peer.SendReliable(PacketType.TimeControlVote, writer =>
            {
                writer.Write(kind);
                writer.Write(vote.RequestId);
                writer.Write(vote.SpeedIndex);
                writer.Write(vote.Paused);
            });
        }

        private void SendResult(TimeControlResultState state, PendingVote vote)
        {
            LastMessage = state.ToString();
            var scale = IsValidSpeedIndex(vote.SpeedIndex) ? vote.Paused ? 0f : UnitControl.GameSpeedValues[vote.SpeedIndex] : CurrentTimeScale;
            _runtime.Peer.SendReliable(PacketType.TimeControlResult, writer =>
            {
                writer.Write((byte)state);
                writer.Write(vote.RequestId);
                writer.Write(vote.InitiatorId);
                writer.Write(vote.SpeedIndex);
                writer.Write(vote.Paused);
                writer.Write(scale);
            });
        }

        private static bool IsValidSpeedIndex(int speedIndex)
        {
            return speedIndex >= 0 && speedIndex < UnitControl.GameSpeedValues.Count;
        }

        private static void ApplyScale(float scale)
        {
            var previous = _applying;
            _applying = true;
            try
            {
                Time.timeScale = scale;
            }
            finally
            {
                _applying = previous;
            }
        }
    }
}
