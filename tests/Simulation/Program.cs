using System;
using System.Collections;
using System.Linq;
using SwarmQueenMultiplayer;
using SwarmQueenMultiplayer.Core;
using SwarmQueenMultiplayer.Network;
using SwarmQueenMultiplayer.Sync;
using UnityEngine;

ProductionLimitsAndBalances();
ProductionRefundsAndCorrelatesTheWorldHatch();
RemoteRequestsRemainIdempotentAfterProduction();
StartedHatchTimeoutDoesNotRefund();
SnapshotsAreOrderedPerEntity();
ProjectilesRecycleAndStopRetrying();
Console.WriteLine("6 simulation regressions passed.");

static void ProductionRefundsAndCorrelatesTheWorldHatch()
{
    var runtime = BeginSession(true);
    var production = new ProductionCoordinator(runtime);
    var player = production.Ledger.Host;
    production.RequestSpawn(CustomUnit.Soldier);
    Equal(75f, player.Nectar);
    Equal(1, player.GetPendingCount(CustomUnit.Soldier));
    production.Tick();
    Equal(100f, player.Nectar);
    Equal(0, player.GetPendingCount(CustomUnit.Soldier));

    var hatch = CaptureHatch(production, true);
    production.RequestSpawn(CustomUnit.Soldier);
    production.Tick();
    var unrelated = new UnitController.UnitData { friendly = true };
    Equal<ProductionEntry>(null, production.GetWorldHatchForHostUnit(unrelated));
    production.HandleHostUnitCreated(unrelated, null);
    Equal(1, player.GetLiveCount(CustomUnit.Soldier));
    Equal(1, player.GetPendingCount(CustomUnit.Soldier));
    Equal(true, hatch().MoveNext());
    Equal(false, hatch().MoveNext());
    Equal(2, player.GetLiveCount(CustomUnit.Soldier));
    Equal(0, player.GetPendingCount(CustomUnit.Soldier));
    Equal(75f, player.Nectar);
    Equal(false, production.LocalProduction.Any());
}

static void RemoteRequestsRemainIdempotentAfterProduction()
{
    var runtime = BeginSession(true);
    var production = new ProductionCoordinator(runtime);
    var player = production.Ledger.Client;
    var hatch = CaptureHatch(production, false);
    var first = Request(1);
    production.HandleSpawnRequest(first);
    production.HandleSpawnRequest(first);
    Equal(75f, player.Nectar);
    Equal(1, player.GetPendingCount(CustomUnit.Soldier));
    Equal(2, runtime.Peer.Packets.Count(packet => packet.Type == PacketType.ProductionAccepted));
    production.Tick();
    Equal(true, hatch().MoveNext());
    Equal(false, hatch().MoveNext());
    production.HandleSpawnRequest(first);
    Equal(75f, player.Nectar);
    Equal(1, player.GetLiveCount(CustomUnit.Soldier));
    Equal(0, player.GetPendingCount(CustomUnit.Soldier));
    Equal(2, runtime.Peer.Packets.Count(packet => packet.Type == PacketType.ProductionAccepted));
    Equal(0, runtime.Peer.Packets.Count(packet => packet.Type == PacketType.SpawnRejected));

    HatchedEgg.Instance = null;
    production.HandleSpawnRequest(Request(2));
    production.Tick();
    production.HandleSpawnRequest(Request(2));
    Equal(75f, player.Nectar);
    Equal(0, player.GetPendingCount(CustomUnit.Soldier));
    var rejections = runtime.Peer.Packets.Where(packet => packet.Type == PacketType.SpawnRejected).ToArray();
    Equal(2, rejections.Length);
    foreach (var rejection in rejections)
    {
        using var reader = rejection.CreateReader();
        Equal(2, reader.ReadInt32());
        Equal((int)CustomUnit.Soldier, reader.ReadInt32());
        Equal(SpawnRejectionReason.InternalError, (SpawnRejectionReason)reader.ReadByte());
    }
    Equal(100f, production.Ledger.Host.Nectar);
}

static void StartedHatchTimeoutDoesNotRefund()
{
    var runtime = BeginSession(true);
    var production = new ProductionCoordinator(runtime);
    var hatch = CaptureHatch(production, true);
    production.RequestSpawn(CustomUnit.Soldier);
    production.Tick();
    Equal(true, hatch().MoveNext());
    Time.deltaTime = 0;
    production.Tick();
    Equal(true, runtime.Peer.IsConnected);
    Time.deltaTime = 30;
    production.Tick();
    Equal(false, runtime.Peer.IsConnected);
    Equal(true, runtime.Peer.DisconnectReason.Contains("timed out"));
    Equal(75f, production.Ledger.Host.Nectar);
    Equal(1, production.Ledger.Host.GetPendingCount(CustomUnit.Soldier));
}

static void SnapshotsAreOrderedPerEntity()
{
    var registry = new EntityRegistry();
    registry.ApplyPosition(1, new Vector3(10, 0, 0), uint.MaxValue);
    registry.ApplyPosition(2, new Vector3(20, 0, 0), 540);
    registry.ApplyPosition(1, new Vector3(11, 0, 0), 0);
    registry.ApplyPosition(1, new Vector3(9, 0, 0), uint.MaxValue - 1);
    registry.ApplyHealth(1, 8f, 3);
    registry.ApplyHealth(1, 90f, 2);
    var first = RegisterClientUnit(registry, 1);
    var second = RegisterClientUnit(registry, 2);
    Equal(11f, first.Puppet.Position.x);
    Equal(20f, second.Puppet.Position.x);
    Equal(8f, first.Puppet.Health);
    registry.ApplyPosition(1, new Vector3(12, 0, 0), 1);
    registry.ApplyPosition(1, new Vector3(11, 0, 0), 0);
    Equal(12f, first.Puppet.Position.x);
    Equal(false, registry.ApplyDeath(1, 2));
    Equal(true, registry.ApplyDeath(1, 4));
    Equal(false, registry.ApplyDeath(1, 4));
    registry.ApplyPosition(1, new Vector3(13, 0, 0), 2);
    registry.ApplyHealth(1, 90f, 5);
    Equal(12f, first.Puppet.Position.x);
    Equal(8f, first.Puppet.Health);

    registry.ApplyDeath(3, 2);
    registry.ApplyPosition(3, new Vector3(50, 0, 0), 30);
    registry.ApplyHealth(3, 80f, 3);
    var third = RegisterClientUnit(registry, 3);
    Equal(true, third.IsDead);
    Equal(2u, third.StateVersion);
    Equal(0f, third.Puppet.Position.x);
    Equal(0f, third.Puppet.Health);
}

static void ProjectilesRecycleAndStopRetrying()
{
    var runtime = BeginSession(false);
    var controller = ProjectileController.Instance = new ProjectileController();
    var factory = new RemoteEntityFactory(runtime);
    RegisterClientUnit(runtime.Registry, 1);
    factory.HandleSpawn(Projectile(2));
    Equal(1, controller.activeProjectiles.Count);
    Equal(true, runtime.Registry.ApplyDeath(2, 1));
    factory.PlayDeath(2);
    factory.PlayDeath(2);
    factory.HandleSpawn(Projectile(2));
    Equal(0, controller.activeProjectiles.Count);
    Equal(1, controller.Recycles);
    Equal(1, controller.SpawnAttempts);

    runtime.Registry.ApplyDeath(3, 1);
    factory.HandleSpawn(Projectile(3));
    Equal(1, controller.SpawnAttempts);

    controller.CanSpawn = false;
    factory.HandleSpawn(Projectile(4));
    Time.unscaledTime += 1f;
    factory.Tick();
    factory.HandleSpawn(Projectile(4));
    Equal(2, controller.SpawnAttempts);

    controller.CanSpawn = true;
    factory.HandleSpawn(Projectile(5, 99));
    Time.unscaledTime += 4f;
    factory.Tick();
    RegisterClientUnit(runtime.Registry, 99);
    factory.HandleSpawn(Projectile(5, 99));
    Equal(2, controller.SpawnAttempts);
}

static MultiplayerRuntime BeginSession(bool authority)
{
    SessionContext.IsAuthority = authority;
    Time.deltaTime = 2f;
    Time.unscaledTime = 0f;
    UnitController.Instance = new UnitController();
    EggController.Instance = new EggController();
    HatchedEgg.Instance = null;
    return new MultiplayerRuntime();
}

static Func<IEnumerator> CaptureHatch(ProductionCoordinator production, bool friendly)
{
    IEnumerator hatch = null;
    HatchedEgg.Instance = new HatchedEgg { Create = () => hatch = production.AttachWorldHatch(Birth()) };
    return () => hatch;

    IEnumerator Birth()
    {
        yield return null;
        var newborn = new UnitController.UnitData { friendly = friendly };
        var entry = production.GetWorldHatchForHostUnit(newborn);
        Equal(true, entry != null);
        production.HandleHostUnitCreated(newborn, entry);
    }
}

static PacketEnvelope Request(int id)
{
    return ConnectionPeer.Pack(PacketType.RequestSpawn, writer =>
    {
        writer.Write(id);
        writer.Write((int)CustomUnit.Soldier);
    });
}

static EntityRecord RegisterClientUnit(EntityRegistry registry, int id)
{
    var unit = new UnitController.UnitData { friendly = true };
    return registry.RegisterClientEntity(
        new SpawnEntityData { EntityId = id, Kind = EntityKind.Unit, OwnerId = 1, TeamId = 1 },
        unit.unitObject, unit.unitObject.AddComponent<NetworkPuppet>(), unit);
}

static SpawnEntityData Projectile(int id, int sourceId = 1)
{
    return new SpawnEntityData { EntityId = id, Kind = EntityKind.Projectile, OwnerId = 1, TeamId = 1, SourceEntityId = sourceId };
}

static void Equal<T>(T expected, T actual)
{
    if (!Equals(expected, actual))
    {
        throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }
}

static void ProductionLimitsAndBalances()
{
    BeginSession(true);
    var ledger = new EconomyLedger();
    Equal(false, ledger.CanProduce(2, (CustomUnit)9999, out var invalid));
    Equal(SpawnRejectionReason.InvalidUnit, invalid);
    ledger.Client.Nectar = 24;
    Equal(false, ledger.CanProduce(2, CustomUnit.Harvester, out var broke));
    Equal(SpawnRejectionReason.InsufficientNectar, broke);
    ledger.Client.Nectar = 25;
    for (int i = 0; i < 11; i++) ledger.Client.MarkProduced(CustomUnit.Harvester);
    Equal(true, ledger.CanProduce(2, CustomUnit.Harvester, out _));
    ledger.Client.MarkAccepted(CustomUnit.Harvester);
    Equal(false, ledger.CanProduce(2, CustomUnit.Harvester, out var limit));
    Equal(SpawnRejectionReason.UnitLimit, limit);
    Equal(true, ledger.CanProduce(1, CustomUnit.Harvester, out _));
    ledger.Client.MarkCancelled(CustomUnit.Harvester);
    Equal(true, ledger.CanProduce(2, CustomUnit.Harvester, out _));
}
