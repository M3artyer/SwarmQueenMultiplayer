using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace SwarmQueenMultiplayer.Network
{
    internal sealed class Datagram
    {
        internal byte[] Data;
        internal IPEndPoint RemoteEndPoint;
    }

    internal sealed class UdpTransport : IDisposable
    {
        private readonly UdpClient _client;
        private readonly CancellationTokenSource _shutdown = new CancellationTokenSource();
        private Task _receiveTask;
        private volatile bool _disposed;
        internal volatile bool ReceiveFailed;
        private int _sendDiagCount;

        internal event Action<Datagram> DatagramReceived;
        internal string LastError { get; private set; }
        internal int LocalPort { get; }

        private UdpTransport(IPEndPoint localEndPoint)
        {
            _client = new UdpClient(localEndPoint);
            LocalPort = ((IPEndPoint)_client.Client.LocalEndPoint).Port;
            _client.Client.ReceiveBufferSize = 256 * 1024;
            _client.Client.SendBufferSize = 256 * 1024;
        }

        internal static UdpTransport Listen(int port)
        {
            return new UdpTransport(new IPEndPoint(IPAddress.Any, port));
        }

        internal static UdpTransport ConnectSocket()
        {
            return new UdpTransport(new IPEndPoint(IPAddress.Any, 0));
        }

        internal void Start()
        {
            if (_receiveTask != null)
            {
                return;
            }
            _receiveTask = Task.Run(ReceiveLoopAsync);
            MultiplayerPlugin.Log?.LogInfo($"UDP receive loop started on port {LocalPort}.");
        }

        internal bool SendTo(byte[] data, IPEndPoint remoteEndPoint)
        {
            if (_disposed || remoteEndPoint == null || data == null || data.Length > PacketWriter.MaximumPacketSize)
            {
                MultiplayerPlugin.Log?.LogWarning(
                    $"UDP send skipped: disposed={_disposed} remoteNull={remoteEndPoint == null} len={(data == null ? -1 : data.Length)} port={LocalPort}");
                return false;
            }
            try
            {
                _client.Send(data, data.Length, remoteEndPoint);
                if (_sendDiagCount < 6)
                {
                    _sendDiagCount++;
                    MultiplayerPlugin.Log?.LogInfo($"UDP sent {data.Length} bytes to {remoteEndPoint} from port {LocalPort}.");
                }
                return true;
            }
            catch (Exception exception) when (exception is SocketException || exception is ObjectDisposedException || exception is InvalidOperationException)
            {
                LastError = exception.Message;
                MultiplayerPlugin.Log?.LogWarning($"UDP send failed to {remoteEndPoint}: {exception.GetType().Name}: {exception.Message}");
                return false;
            }
        }

        private async Task ReceiveLoopAsync()
        {
            try
            {
                while (!_shutdown.IsCancellationRequested)
                {
                    UdpReceiveResult result;
                    try
                    {
                        result = await _client.ReceiveAsync().ConfigureAwait(false);
                    }
                    catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionReset ||
                                                     ex.SocketErrorCode == SocketError.MessageSize)
                    {
                        // Windows may report an unreachable UDP peer on the next receive.
                        continue;
                    }
                    if (result.Buffer.Length > PacketWriter.MaximumPacketSize)
                    {
                        continue;
                    }
                    var datagram = new Datagram { Data = result.Buffer, RemoteEndPoint = result.RemoteEndPoint };
                    MainThreadDispatcher.Enqueue(() =>
                    {
                        if (!_disposed)
                        {
                            DatagramReceived?.Invoke(datagram);
                        }
                    });
                }
            }
            catch (Exception exception)
            {
                if (!_disposed)
                {
                    LastError = exception.Message;
                    ReceiveFailed = true;
                }
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            _shutdown.Cancel();
            _client.Close();
            try
            {
                _receiveTask?.Wait(250);
            }
            catch (AggregateException)
            {
            }
            _shutdown.Dispose();
        }
    }
}
