using System;
using System.Diagnostics;
using System.IO;
using System.Net;

namespace SwarmQueenMultiplayer.Network
{
    internal sealed class ConnectionPeer : IDisposable
    {
        private const double HeartbeatInterval = 1.0;
        private const double ConnectionTimeout = 10.0;
        private const double HandshakeTimeout = 20.0;
        private const double ResendDelay = 0.5;
        private const int MaximumReliableAttempts = 12;

        private readonly bool _isHost;
        private readonly string _pluginVersion;
        private readonly ReliableChannel _reliable = new ReliableChannel();
        private UdpTransport _transport;
        private IPEndPoint _remoteEndPoint;
        private uint _sessionId;
        private uint _clientNonce;
        private bool _connected;
        private bool _stopped;
        private double _startedAt;
        private double _lastReceivedAt;
        private double _lastHeartbeatAt;
        private double _lastHandshakeAt;
        private int _diagCount;

        internal event Action<int> Connected;
        internal event Action<string> Disconnected;
        internal event Action<PacketEnvelope> MessageReceived;

        internal ConnectionPeer(bool isHost, string pluginVersion)
        {
            _isHost = isHost;
            _pluginVersion = pluginVersion;
        }

        internal bool IsConnected => _connected;
        internal double RttMilliseconds { get; private set; }
        internal int PendingReliableCount => _reliable.PendingCount;
        internal long RetransmitCount => _reliable.RetransmitCount;
        internal long DuplicateCount => _reliable.DuplicateCount;
        internal string LastError { get; private set; }
        internal int LocalPort => _transport?.LocalPort ?? 0;
        internal IPEndPoint RemoteEndPoint => _remoteEndPoint;

        internal void StartHost(int port)
        {
            _transport = UdpTransport.Listen(port);
            BeginSocket();
        }

        internal void StartClient(IPAddress hostAddress, int port)
        {
            _remoteEndPoint = new IPEndPoint(hostAddress, port);
            _clientNonce = NonzeroId();
            _transport = UdpTransport.ConnectSocket();
            BeginSocket();
            SendHandshake();
        }

        internal void SendReliable(PacketType type, Action<BinaryWriter> writePayload = null)
        {
            if (!_connected)
            {
                throw new InvalidOperationException("Cannot send a reliable game packet before connection.");
            }
            var sequence = _reliable.NextSequence;
            var data = PacketWriter.Create(type, DeliveryChannel.Reliable, _sessionId, sequence, 0, writePayload, Core.SessionContext.MatchId);
            _reliable.Track(sequence, data, Now());
            _transport.SendTo(data, _remoteEndPoint);
        }

        internal void SendUnreliable(PacketType type, Action<BinaryWriter> writePayload = null)
        {
            if (!_connected)
            {
                return;
            }
            var data = PacketWriter.Create(type, DeliveryChannel.Unreliable, _sessionId, 0, 0, writePayload, Core.SessionContext.MatchId);
            _transport.SendTo(data, _remoteEndPoint);
        }

        internal void Tick()
        {
            if (_stopped)
            {
                return;
            }
            if (_transport.ReceiveFailed)
            {
                Fail("网络接收已中断，请重新连接。");
                return;
            }
            var now = Now();
            if (!_connected)
            {
                if (!_isHost && now - _lastHandshakeAt >= 1.0)
                {
                    SendHandshake();
                }
                if (!_isHost && now - _startedAt >= HandshakeTimeout)
                {
                    Fail("连接超时，请核对房主地址和端口。");
                }
                return;
            }

            if (now - _lastReceivedAt >= ConnectionTimeout)
            {
                Fail("连接已超时，请重新加入房间。");
                return;
            }
            if (now - _lastHeartbeatAt >= HeartbeatInterval)
            {
                SendControl(PacketType.Heartbeat, writer => writer.Write(NowMilliseconds()));
                _lastHeartbeatAt = now;
            }
            if (!_reliable.Advance(now, ResendDelay, MaximumReliableAttempts, data => _transport.SendTo(data, _remoteEndPoint), out var failedSequence))
            {
                Fail($"Reliable packet {failedSequence} exceeded the retransmission limit.");
            }
        }

        internal void Disconnect(string reason, bool notifyRemote = true)
        {
            if (_stopped)
            {
                return;
            }
            try
            {
                if (notifyRemote && _connected)
                {
                    var notice = System.Text.Encoding.UTF8.GetByteCount(reason ?? "") <= PacketReader.MaximumStringBytes
                        ? reason : "对方已结束对战，请查看日志。";
                    SendControl(PacketType.Disconnect, writer => PacketWriter.WriteString(writer, notice));
                }
            }
            finally
            {
                Stop();
            }
            Disconnected?.Invoke(reason);
        }

        internal void Stop()
        {
            if (_stopped)
            {
                return;
            }
            _stopped = true;
            _connected = false;
            _transport?.Dispose();
        }

        public void Dispose()
        {
            Stop();
        }

        private void BeginSocket()
        {
            _stopped = false;
            _startedAt = Now();
            _lastReceivedAt = _startedAt;
            _lastHeartbeatAt = _startedAt;
            _transport.DatagramReceived += OnDatagram;
            _transport.Start();
        }

        private void OnDatagram(Datagram datagram)
        {
            if (_stopped)
            {
                return;
            }
            if (!PacketReader.TryParse(datagram.Data, datagram.Data.Length, out var packet, out var error))
            {
                if (!string.IsNullOrEmpty(error))
                {
                    LastError = error;
                    Diag($"parse failed: {error} (len={datagram.Data.Length})");
                }
                return;
            }
            if (_diagCount < 12)
            {
                _diagCount++;
                Diag($"recv {packet.Type}/{packet.Channel} session={packet.SessionId} len={datagram.Data.Length} from {datagram.RemoteEndPoint}");
            }
            packet.RemoteEndPoint = datagram.RemoteEndPoint;
            try
            {
                if (_isHost && packet.Type == PacketType.Handshake && packet.Channel == DeliveryChannel.Control)
                {
                    AcceptHandshake(packet);
                    return;
                }
                if (!_isHost && !_connected && packet.Type == PacketType.HandshakeAck && packet.Channel == DeliveryChannel.Control)
                {
                    AcceptHandshakeAck(packet);
                    return;
                }
                if (!_isHost && !_connected && packet.Channel == DeliveryChannel.Control &&
                    packet.Type == PacketType.Disconnect && packet.SessionId == 0 && _remoteEndPoint.Equals(datagram.RemoteEndPoint))
                {
                    using (var reader = packet.CreateReader())
                    {
                        var reason = PacketReader.ReadString(reader);
                        PacketReader.RequireEnd(reader);
                        Disconnect(reason, false);
                    }
                    return;
                }
                if (!_connected || packet.SessionId != _sessionId || !_remoteEndPoint.Equals(datagram.RemoteEndPoint))
                {
                    return;
                }

                _lastReceivedAt = Now();
                if (packet.Channel == DeliveryChannel.Reliable)
                {
                    try
                    {
                        if (_reliable.Accept(packet, DeliverMessage) && !_stopped)
                        {
                            SendControl(PacketType.Ack, null, 0, packet.Sequence);
                        }
                    }
                    catch (Exception exception)
                    {
                        Diag(exception.ToString());
                        Fail("对局消息处理失败，请重新建立房间。");
                    }
                    return;
                }
                if (packet.Channel == DeliveryChannel.Unreliable)
                {
                    MessageReceived?.Invoke(packet);
                    return;
                }

                switch (packet.Type)
                {
                    case PacketType.Ack:
                        _reliable.Acknowledge(packet.AckSequence);
                        break;
                    case PacketType.Heartbeat:
                        using (var reader = packet.CreateReader())
                        {
                            var timestamp = reader.ReadInt64();
                            PacketReader.RequireEnd(reader);
                            SendControl(PacketType.HeartbeatAck, writer => writer.Write(timestamp));
                        }
                        break;
                    case PacketType.HeartbeatAck:
                        using (var reader = packet.CreateReader())
                        {
                            var timestamp = reader.ReadInt64();
                            PacketReader.RequireEnd(reader);
                            var sample = Math.Max(0, NowMilliseconds() - timestamp);
                            RttMilliseconds = RttMilliseconds <= 0 ? sample : RttMilliseconds * 0.8 + sample * 0.2;
                        }
                        break;
                    case PacketType.Disconnect:
                        using (var reader = packet.CreateReader())
                        {
                            var reason = PacketReader.ReadString(reader);
                            PacketReader.RequireEnd(reader);
                            Disconnect(reason, false);
                        }
                        break;
                    default:
                        return;
                }
            }
            catch (Exception exception) when (exception is IOException || exception is ArgumentException || exception is InvalidOperationException)
            {
                LastError = "Packet handling failed: " + exception.Message;
            }
        }

        private void DeliverMessage(PacketEnvelope packet)
        {
            MessageReceived?.Invoke(packet);
        }

        private void AcceptHandshake(PacketEnvelope packet)
        {
            using (var reader = packet.CreateReader())
            {
                var version = PacketReader.ReadString(reader);
                var nonce = reader.ReadUInt32();
                PacketReader.RequireEnd(reader);
                if (version != _pluginVersion)
                {
                    SendTo(PacketWriter.Create(PacketType.Disconnect, DeliveryChannel.Control, 0, 0, 0,
                        writer => PacketWriter.WriteString(writer, "插件版本不一致，请双方安装同一版本。")), packet.RemoteEndPoint);
                    return;
                }
                if (_connected && (!_remoteEndPoint.Equals(packet.RemoteEndPoint) || nonce != _clientNonce))
                {
                    SendTo(PacketWriter.Create(PacketType.Disconnect, DeliveryChannel.Control, 0, 0, 0,
                        writer => PacketWriter.WriteString(writer, "房间已满。")), packet.RemoteEndPoint);
                    return;
                }
                if (!_connected)
                {
                    _remoteEndPoint = packet.RemoteEndPoint;
                    _clientNonce = nonce;
                    _sessionId = NonzeroId();
                    _reliable.Reset();
                    _connected = true;
                    _lastReceivedAt = Now();
                    SendControl(PacketType.HandshakeAck, writer =>
                    {
                        writer.Write(2);
                        PacketWriter.WriteString(writer, _pluginVersion);
                    });
                    Connected?.Invoke(1);
                    return;
                }
                SendControl(PacketType.HandshakeAck, writer =>
                {
                    writer.Write(2);
                    PacketWriter.WriteString(writer, _pluginVersion);
                });
            }
        }

        private void AcceptHandshakeAck(PacketEnvelope packet)
        {
            if (packet.SessionId == 0 || !_remoteEndPoint.Equals(packet.RemoteEndPoint))
            {
                return;
            }
            using (var reader = packet.CreateReader())
            {
                var playerId = reader.ReadInt32();
                var version = PacketReader.ReadString(reader);
                PacketReader.RequireEnd(reader);
                if (playerId != 2 || version != _pluginVersion)
                {
                    Fail("Host rejected the handshake or uses another plugin version.");
                    return;
                }
                _sessionId = packet.SessionId;
                _reliable.Reset();
                _connected = true;
                _lastReceivedAt = Now();
                Connected?.Invoke(2);
                SendControl(PacketType.Heartbeat, writer => writer.Write(NowMilliseconds()));
            }
        }

        private void SendHandshake()
        {
            if (_stopped)
            {
                return;
            }
            SendControl(PacketType.Handshake, writer =>
            {
                PacketWriter.WriteString(writer, _pluginVersion);
                writer.Write(_clientNonce);
            }, 0, 0, 0);
            _lastHandshakeAt = Now();
        }

        private void SendControl(PacketType type, Action<BinaryWriter> writePayload, uint sessionId = 0, uint ackSequence = 0, uint sequence = 0)
        {
            var session = sessionId == 0 && type != PacketType.Handshake ? _sessionId : sessionId;
            var data = PacketWriter.Create(type, DeliveryChannel.Control, session, sequence, ackSequence, writePayload);
            _transport.SendTo(data, _remoteEndPoint);
        }

        private void SendTo(byte[] data, IPEndPoint remoteEndPoint)
        {
            _transport.SendTo(data, remoteEndPoint);
        }

        private void Fail(string reason)
        {
            LastError = reason;
            Disconnect(reason);
        }

        private static uint NonzeroId()
        {
            var value = (uint)Guid.NewGuid().GetHashCode();
            return value == 0 ? 1u : value;
        }

        private static double Now()
        {
            return Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        }
        private static long NowMilliseconds()
        {
            return (long)(Now() * 1000.0);
        }

        private void Diag(string message)
        {
            MultiplayerPlugin.Log?.LogInfo($"[{(_isHost ? "host" : "client")}] {message}");
        }
    }
}
