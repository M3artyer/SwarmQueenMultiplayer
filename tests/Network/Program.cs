using System.Diagnostics;
using System.Net;
using SwarmQueenMultiplayer.Core;
using SwarmQueenMultiplayer.Network;

static void Check(bool value, string name)
{
    if (!value) throw new InvalidOperationException(name);
}

static void Until(Func<bool> done, params ConnectionPeer[] peers)
{
    var elapsed = Stopwatch.StartNew();
    while (!done())
    {
        if (elapsed.Elapsed.TotalSeconds > 5) throw new TimeoutException();
        MainThreadDispatcher.Drain();
        foreach (var peer in peers) peer.Tick();
        Thread.Sleep(2);
    }
}

var channel = new ReliableChannel();
var delivered = new List<uint>();
bool Receive(uint seq) => channel.Accept(new PacketEnvelope { Sequence = seq }, p => delivered.Add(p.Sequence));
Check(!Receive(0) && !Receive(1026), "invalid or out-of-window sequence acknowledged");
Check(Receive(2) && Receive(2) && delivered.Count == 0, "buffered duplicate");
Check(Receive(1) && Receive(1) && delivered.SequenceEqual(new uint[] { 1, 2 }), "ordering");
Check(Receive(1026), "retry within window");
for (uint i = 1025; i > 2; i--) Check(Receive(i), "reverse order");
Check(delivered.Count == 1026 && delivered[^1] == 1026, "recovery after gap");
channel.Track(channel.NextSequence, new byte[] { 42 }, 0);
var retries = 0;
Check(channel.Advance(0.25, 0.5, 2, _ => retries++, out _) && retries == 0, "early retry");
Check(channel.Advance(0.5, 0.5, 2, _ => retries++, out _) && retries == 1, "lost datagram");
Check(!channel.Advance(1, 0.5, 2, _ => retries++, out var failed) && failed == 1, "retry cap");
channel.Acknowledge(1);
Check(channel.PendingCount == 0, "ack cleanup");
Console.WriteLine("PASS reliable delivery, duplicate, gap, window, retry cap");

// One simulated hour with a reproducible clock, loss in both directions and reordering.
var sender = new ReliableChannel();
var receiver = new ReliableChannel();
var random = new Random(27015);
var inFlight = new List<uint>();
var deliveredCount = 0;
var peakPending = 0;
void Send(byte[] bytes)
{
    if (random.NextDouble() >= 0.08) inFlight.Add(BitConverter.ToUInt32(bytes, 0));
}
for (int step = 0; step < 73000; step++)
{
    var now = step * 0.05;
    if (step < 72000)
    {
        var sequence = sender.NextSequence;
        var bytes = BitConverter.GetBytes(sequence);
        sender.Track(sequence, bytes, now);
        Send(bytes);
    }
    Check(sender.Advance(now, 0.5, 12, Send, out _), "retransmission limit");
    if (step % 7 == 0)
    {
        inFlight.Reverse();
        foreach (var sequence in inFlight)
        {
            var accepted = receiver.Accept(new PacketEnvelope { Sequence = sequence }, next =>
            {
                Check(++deliveredCount == next.Sequence, "long run sequence");
            });
            if (accepted && random.NextDouble() >= 0.08) sender.Acknowledge(sequence);
        }
        inFlight.Clear();
    }
    peakPending = Math.Max(peakPending, sender.PendingCount);
}
Check(deliveredCount == 72000 && sender.PendingCount == 0, "reliable drain");
Console.WriteLine($"PASS simulated hour: {deliveredCount} delivered, {sender.RetransmitCount} retries, peak {peakPending} pending");

var data = PacketWriter.Create(PacketType.RequestSpawn, DeliveryChannel.Reliable, 123, 1, matchId: 45);
Check(PacketReader.TryParse(data, data.Length, out var packet, out _) && packet.MatchId == 45, "match id");
Check(!PacketReader.TryParse(data, data.Length + 1, out _, out _), "length");
data[4] = (byte)DeliveryChannel.Unreliable;
Check(!PacketReader.TryParse(data, data.Length, out _, out _), "wrong channel");
data[2]++;
Check(!PacketReader.TryParse(data, data.Length, out _, out _), "wrong version");
int work = 0;
for (var i = 0; i < 5000; ++i) MainThreadDispatcher.Enqueue(() => work++);
MainThreadDispatcher.Drain(5000);
Check(work == 4096, "queue cap");
Console.WriteLine("PASS packet bounds, channel, version, queue capacity");

SessionContext.BeginClient();
SessionContext.SetConnected();
SessionContext.BeginMatch(45, 24);
SessionContext.SetLocalSceneReady(true);
Check(!SessionContext.IsSceneReady, "premature simulation");
SessionContext.SetRemoteSceneReady(true);
Check(SessionContext.Phase == MatchPhase.Playing && !SessionContext.IsSimulationAllowed, "client authority");
SessionContext.MarkMatchEnded();
SessionContext.MarkDisconnected();
Check(SessionContext.IsMultiplayer && !SessionContext.IsSceneReady, "save guard during teardown");
SessionContext.ReturnToOffline();
Check(SessionContext.IsSimulationAllowed && SessionContext.MatchId == 0, "offline");
Console.WriteLine("PASS session gates");

MainThreadDispatcher.Error += e => throw e;
for (int round = 0; round < 10; round++)
{
    using var host = new ConnectionPeer(true, "test");
    host.StartHost(0);
    using var wrong = new ConnectionPeer(false, "old");
    string rejection = null;
    wrong.Disconnected += message => rejection = message;
    wrong.StartClient(IPAddress.Loopback, host.LocalPort);
    Until(() => rejection != null, host, wrong);
    Check(rejection.Contains("版本") && !host.IsConnected, "version rejection");
    using var client = new ConnectionPeer(false, "test");
    client.StartClient(IPAddress.Loopback, host.LocalPort);
    Until(() => client.IsConnected && host.IsConnected, host, client);
    Check(host.LocalPort != client.LocalPort, "ports");
    using var extra = new ConnectionPeer(false, "test");
    rejection = null;
    extra.Disconnected += message => rejection = message;
    extra.StartClient(IPAddress.Loopback, host.LocalPort);
    Until(() => rejection != null, host, client, extra);
    Check(rejection.Contains("已满"), "room full");
    int received = 0;
    host.MessageReceived += p => {
        using var reader = p.CreateReader();
        Check(reader.ReadInt32() == received++, "order");
    };
    for (int i = 0; i < 100; ++i) client.SendReliable(PacketType.RequestSpawn, w => w.Write(i));
    Until(() => received == 100 && client.PendingReliableCount == 0, host, client);
    client.Disconnect("done");
    Until(() => !host.IsConnected, host);
}
Console.WriteLine("PASS 10 UDP loopback sessions, 1000 messages, rejection and teardown");

namespace SwarmQueenMultiplayer
{
    // Standalone tests have no BepInEx process.
    internal static class MultiplayerPlugin
    {
        internal static TestLogger Log => null;
    }
    internal class TestLogger
    {
        public void LogInfo(string text) { }
        public void LogWarning(string text) { }
    }
}
