using System.IO;
using System.Net;

namespace SwarmQueenMultiplayer.Network
{
    internal enum DeliveryChannel : byte
    {
        Control,
        Reliable,
        Unreliable
    }

    internal enum PacketType : byte
    {
        Handshake = 1,
        HandshakeAck,
        Heartbeat,
        HeartbeatAck,
        Ack,
        SceneReady,
        RequestSpawn,
        SpawnRejected,
        SpawnEntity,
        TransformSnapshot,
        HealthUpdate,
        PlayEffect,
        EntityDeath,
        EconomyState,
        WaveState,
        MatchResult,
        TimeControlVote,
        TimeControlResult,
        Disconnect,
        MatchStart,
        ProductionAccepted,
        ProductionProgress,
        RequestSkill,
        SkillRejected
    }

    internal sealed class PacketEnvelope
    {
        internal PacketType Type;
        internal DeliveryChannel Channel;
        internal uint SessionId;
        internal uint MatchId;
        internal uint Sequence;
        internal uint AckSequence;
        internal byte[] Payload;
        internal IPEndPoint RemoteEndPoint;

        internal BinaryReader CreateReader()
        {
            return new BinaryReader(new MemoryStream(Payload, false));
        }
    }
}
