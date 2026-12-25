using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using SwarmQueenMultiplayer.Network;
using SwarmQueenMultiplayer.Sync;
using UnityEngine;

internal enum CustomUnit
{
    None,
    Soldier,
    Harvester = 19
}

internal sealed class UnitStats
{
    internal int cost = 25;
    internal int Maxcost = 2;
    internal float maxHealth = 100;
}

internal sealed class AttackConfig
{
}

internal sealed class UnitConfigManager
{
    internal static UnitConfigManager GetConfig(CustomUnit unitType)
    {
        return unitType == CustomUnit.Soldier || unitType == CustomUnit.Harvester ? new UnitConfigManager() : null;
    }

    internal UnitStats GetBaseStats() => new UnitStats();
    internal AttackConfig GetAttacks() => new AttackConfig();
}

internal sealed class UnitController
{
    internal sealed class UnitData
    {
        internal CustomUnit unitType = CustomUnit.Soldier;
        internal readonly GameObject unitObject = new GameObject();
        internal readonly UnitHealth state = new UnitHealth();
        internal readonly UnitStats baseStats = new UnitStats();
        internal readonly AttackConfig attacks = new AttackConfig();
        internal bool friendly;
    }

    internal sealed class UnitHealth
    {
        internal float currentHealth = 100f;
    }

    internal static UnitController Instance;
    internal readonly List<QueenUnit> allQueens = new List<QueenUnit>();

    internal UnitData CreateUnit(CustomUnit type, Vector3 position, UnitStats stats, AttackConfig attack, bool friendly)
    {
        return new UnitData { unitType = type, friendly = friendly };
    }
}

internal sealed class QueenUnit : Component
{
    internal bool isFriendly;
    internal float currentHealth;
    internal float maxHealth;
}

internal sealed class Queen_E_AI
{
    internal Vector3 Queenpos;
}

internal sealed class EggController
{
    internal static EggController Instance;
    internal static Vector3 Queenpos;
    internal int maxHarvesterUpNum = 12;
}

internal sealed class HatchedEgg
{
    internal static HatchedEgg Instance;
    internal readonly GameObject parent1 = new GameObject();
    internal Action Create;

    internal void CreateEgg(Vector3 position, Vector3 target, CustomUnit type, UnitStats stats, AttackConfig attack, bool friendly)
    {
        Create?.Invoke();
    }
}

internal sealed class SmartBug : Component
{
    internal bool isFriendly;
}

internal sealed class SmartBugPool
{
    internal static SmartBugPool Instance;
    internal readonly List<SmartBug> activeBugs = new List<SmartBug>();

    internal void SpawnBug(UnitController.UnitData source, Transform target, bool friendly, float height, float speed, GameObject parent)
    {
        activeBugs.Add(new GameObject().AddComponent<SmartBug>());
    }

    internal void ReturnBug(SmartBug bug) => activeBugs.Remove(bug);
}

internal sealed class ProjectileData
{
    internal GameObject projectileObj;
    internal UnitController.UnitData attacker;
    internal Vector3 targetPos;
}

internal sealed class ProjectileController
{
    internal static ProjectileController Instance;
    internal readonly List<ProjectileData> activeProjectiles = new List<ProjectileData>();
    internal int SpawnAttempts;
    internal int Recycles;
    internal bool CanSpawn = true;

    internal void SpawnProjectile(UnitController.UnitData source, Vector3 target, AttackConfig attack, float facing, Vector2 offset)
    {
        SpawnAttempts++;
        if (CanSpawn)
        {
            activeProjectiles.Add(new ProjectileData { projectileObj = new GameObject(), attacker = source, targetPos = target });
        }
    }

    internal void RecycleToPool(ProjectileData _) => Recycles++;
}

namespace UnityEngine
{
    internal sealed class Object
    {
        internal static T FindObjectOfType<T>() where T : new() => new T();
        internal static void Destroy(object _)
        {
        }
    }

    internal class Component
    {
        internal GameObject gameObject;
    }

    internal sealed class GameObject
    {
        private readonly Dictionary<Type, Component> _components = new Dictionary<Type, Component>();
        internal readonly Transform transform = new Transform();

        internal T AddComponent<T>() where T : Component, new()
        {
            var component = new T { gameObject = this };
            _components.Add(typeof(T), component);
            return component;
        }

        internal T GetComponent<T>() where T : Component
        {
            return _components.TryGetValue(typeof(T), out var result) ? (T)result : null;
        }
    }

    internal sealed class Transform
    {
        internal Vector3 position;
    }

    internal struct Vector2
    {
        internal float x, y;
        internal Vector2(float x, float y) => (this.x, this.y) = (x, y);
    }

    internal struct Vector3
    {
        internal float x, y, z;
        internal Vector3(float x, float y, float z) => (this.x, this.y, this.z) = (x, y, z);
    }

    internal static class Time
    {
        internal static float deltaTime;
        internal static float unscaledTime;
    }

    internal static class Mathf
    {
        internal static float Min(float a, float b) => Math.Min(a, b);
        internal static float Clamp(float value, float min, float max) => Math.Clamp(value, min, max);
    }
}

namespace SwarmQueenMultiplayer.Core
{
    internal static class SessionContext
    {
        internal static bool IsAuthority;
        internal static bool IsMatchActive = true;
        internal static bool LocalSceneReady = true;
        internal static bool IsSceneReady = true;
        internal static int LocalPlayerId => IsAuthority ? 1 : 2;
        internal static uint MatchId = 1;
    }
}

namespace SwarmQueenMultiplayer
{
    internal sealed class MultiplayerRuntime
    {
        internal ConnectionPeer Peer = new ConnectionPeer();
        internal CombatSync Combat = new CombatSync();
        internal EntityRegistry Registry = new EntityRegistry();
    }

    internal sealed class CombatSync
    {
        internal bool MatchEnded;
    }

    internal static class MultiplayerPlugin
    {
        internal static Logger Log;
    }

    internal sealed class Logger
    {
        internal void LogInfo(string _) { }
        internal void LogWarning(string _) { }
        internal void LogError(string _) { }
    }
}

namespace SwarmQueenMultiplayer.Network
{
    internal sealed class ConnectionPeer
    {
        internal bool IsConnected = true;
        internal string DisconnectReason;
        internal readonly List<PacketEnvelope> Packets = new List<PacketEnvelope>();

        internal void SendReliable(PacketType type, Action<BinaryWriter> payload) => Packets.Add(Pack(type, payload));
        internal void SendUnreliable(PacketType type, Action<BinaryWriter> payload) => Packets.Add(Pack(type, payload, DeliveryChannel.Unreliable));

        internal void Disconnect(string reason)
        {
            DisconnectReason = reason;
            IsConnected = false;
        }

        internal static PacketEnvelope Pack(PacketType type, Action<BinaryWriter> payload, DeliveryChannel channel = DeliveryChannel.Reliable)
        {
            var datagram = PacketWriter.Create(type, channel, 1, writePayload: payload);
            if (!PacketReader.TryParse(datagram, datagram.Length, out var packet, out var error))
            {
                throw new InvalidOperationException(error);
            }
            return packet;
        }
    }
}

namespace SwarmQueenMultiplayer.Sync
{
    internal sealed class ProductionPresenter
    {
        internal ProductionPresenter(MultiplayerRuntime _) { }
        internal void Clear() { }
        internal void ApplyMirror() { }
        internal void SyncVisuals() { }
    }

    internal sealed class NetworkPuppet : Component
    {
        internal Vector3 Position;
        internal float Health;
        internal int Deaths;

        internal void Configure(int entityId, UnitController.UnitData unit, QueenUnit queen) => Deaths = 0;
        internal void ConfigureSmartBug(int entityId, SmartBug bug) => Deaths = 0;
        internal void ApplyPosition(Vector3 position) => Position = position;
        internal void ApplyHealth(float health) => Health = health;
        internal void PlayDeath() => Deaths++;
        internal void RestoreSimulation() { }
    }
}
