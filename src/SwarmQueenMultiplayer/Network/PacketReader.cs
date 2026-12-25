using System;
using System.IO;
using System.Text;

namespace SwarmQueenMultiplayer.Network
{
    internal static class PacketReader
    {
        internal const ushort Magic = 0x514D;
        internal const byte ProtocolVersion = 2;
        internal const int HeaderSize = 21;
        internal const int MaximumStringBytes = 256;

        internal static bool TryParse(byte[] data, int length, out PacketEnvelope envelope, out string error)
        {
            envelope = null;
            error = null;
            if (data == null || length > data.Length || length < HeaderSize || length > PacketWriter.MaximumPacketSize)
            {
                error = "Invalid datagram length.";
                return false;
            }

            try
            {
                using (var stream = new MemoryStream(data, 0, length, false))
                using (var reader = new BinaryReader(stream))
                {
                    if (reader.ReadUInt16() != Magic || reader.ReadByte() != ProtocolVersion)
                    {
                        error = "Protocol mismatch.";
                        return false;
                    }

                    var typeValue = reader.ReadByte();
                    var channelValue = reader.ReadByte();
                    if (!Enum.IsDefined(typeof(PacketType), typeValue) || !Enum.IsDefined(typeof(DeliveryChannel), channelValue))
                    {
                        error = "Unknown packet type or channel.";
                        return false;
                    }

                    var type = (PacketType)typeValue;
                    var expectedChannel = DeliveryChannel.Reliable;
                    if (type <= PacketType.Ack || type == PacketType.Disconnect)
                    {
                        expectedChannel = DeliveryChannel.Control;
                    }
                    else if (type == PacketType.TransformSnapshot || type == PacketType.ProductionProgress)
                    {
                        expectedChannel = DeliveryChannel.Unreliable;
                    }
                    if ((DeliveryChannel)channelValue != expectedChannel)
                    {
                        error = "Unexpected delivery channel.";
                        return false;
                    }

                    envelope = new PacketEnvelope
                    {
                        Type = (PacketType)typeValue,
                        Channel = (DeliveryChannel)channelValue,
                        SessionId = reader.ReadUInt32(),
                        MatchId = reader.ReadUInt32(),
                        Sequence = reader.ReadUInt32(),
                        AckSequence = reader.ReadUInt32(),
                        Payload = reader.ReadBytes(length - HeaderSize)
                    };
                    return envelope.Payload.Length == length - HeaderSize;
                }
            }
            catch (Exception exception) when (exception is EndOfStreamException || exception is IOException || exception is ArgumentException)
            {
                error = "Malformed packet: " + exception.Message;
                envelope = null;
                return false;
            }
        }

        internal static string ReadString(BinaryReader reader)
        {
            var length = reader.ReadUInt16();
            if (length > MaximumStringBytes)
            {
                throw new InvalidDataException("String exceeds the protocol limit.");
            }
            var bytes = reader.ReadBytes(length);
            if (bytes.Length != length)
            {
                throw new EndOfStreamException();
            }
            return Encoding.UTF8.GetString(bytes);
        }

        internal static void RequireEnd(BinaryReader reader)
        {
            if (reader.BaseStream.Position != reader.BaseStream.Length)
            {
                throw new InvalidDataException("Unexpected trailing packet data.");
            }
        }
    }
}
