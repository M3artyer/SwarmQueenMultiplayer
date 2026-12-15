using System;
using System.IO;
using System.Text;

namespace SwarmQueenMultiplayer.Network
{
    internal static class PacketWriter
    {
        internal const int MaximumPacketSize = 1200;

        internal static byte[] Create(
            PacketType type,
            DeliveryChannel channel,
            uint sessionId,
            uint sequence = 0,
            uint ackSequence = 0,
            Action<BinaryWriter> writePayload = null,
            uint matchId = 0)
        {
            using (var stream = new MemoryStream(256))
            using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                writer.Write(PacketReader.Magic);
                writer.Write(PacketReader.ProtocolVersion);
                writer.Write((byte)type);
                writer.Write((byte)channel);
                writer.Write(sessionId);
                writer.Write(matchId);
                writer.Write(sequence);
                writer.Write(ackSequence);
                writePayload?.Invoke(writer);
                writer.Flush();
                if (stream.Length > MaximumPacketSize)
                {
                    throw new InvalidOperationException($"Packet {type} is {stream.Length} bytes; the limit is {MaximumPacketSize}.");
                }
                return stream.ToArray();
            }
        }

        internal static void WriteString(BinaryWriter writer, string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value ?? string.Empty);
            if (bytes.Length > PacketReader.MaximumStringBytes)
            {
                throw new InvalidOperationException("String exceeds the protocol limit.");
            }
            writer.Write((ushort)bytes.Length);
            writer.Write(bytes);
        }
    }
}
