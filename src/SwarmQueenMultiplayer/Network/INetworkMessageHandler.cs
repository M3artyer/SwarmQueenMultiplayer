using System.IO;
using System.Net;

namespace SwarmQueenMultiplayer.Network
{
    internal interface INetworkMessageHandler
    {
        PacketType Type { get; }
        void Handle(PacketEnvelope packet, IPEndPoint remoteEndPoint);
    }
}
