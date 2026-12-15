using System.IO;
using UnityEngine;

namespace SwarmQueenMultiplayer.Sync
{
    internal enum EntityKind : byte
    {
        Queen = 1,
        Unit,
        SmartBug,
        Projectile
    }

    internal sealed class SpawnEntityData
    {
        internal int EntityId;
        internal int RequestId;
        internal EntityKind Kind;
        internal int UnitType;
        internal int OwnerId;
        internal int TeamId;
        internal Vector3 Position;
        internal float Health;
        internal float MaxHealth;
        internal int SourceEntityId;
        internal Vector3 TargetPosition;
        internal float Facing = 1f;
        internal Vector2 RandomOffset;

        internal void Write(BinaryWriter writer)
        {
            writer.Write(EntityId);
            writer.Write(RequestId);
            writer.Write((byte)Kind);
            writer.Write(UnitType);
            writer.Write(OwnerId);
            writer.Write(TeamId);
            writer.Write(Position.x);
            writer.Write(Position.y);
            writer.Write(Position.z);
            writer.Write(Health);
            writer.Write(MaxHealth);
            writer.Write(SourceEntityId);
            writer.Write(TargetPosition.x);
            writer.Write(TargetPosition.y);
            writer.Write(TargetPosition.z);
            writer.Write(Facing);
            writer.Write(RandomOffset.x);
            writer.Write(RandomOffset.y);
        }

        internal static SpawnEntityData Read(BinaryReader reader)
        {
            return new SpawnEntityData
            {
                EntityId = reader.ReadInt32(),
                RequestId = reader.ReadInt32(),
                Kind = (EntityKind)reader.ReadByte(),
                UnitType = reader.ReadInt32(),
                OwnerId = reader.ReadInt32(),
                TeamId = reader.ReadInt32(),
                Position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()),
                Health = reader.ReadSingle(),
                MaxHealth = reader.ReadSingle(),
                SourceEntityId = reader.ReadInt32(),
                TargetPosition = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()),
                Facing = reader.ReadSingle(),
                RandomOffset = new Vector2(reader.ReadSingle(), reader.ReadSingle())
            };
        }
    }
}
