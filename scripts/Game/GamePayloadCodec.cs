using System.Collections.Generic;
using System.IO;
using System.Text;
using Godot;

namespace TankTrouble;

/// <summary>
/// 网络报文的二进制编解码。用 byte[]（PackedByteArray）传输，避免 Variant 对 64 位 id 的精度问题，
/// 也方便在测试里直接验证往返结果。
/// </summary>
public static class GamePayloadCodec
{
    public static byte[] EncodeRoster(IReadOnlyList<PlayerData> roster)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(roster.Count);
        for (int i = 0; i < roster.Count; i++)
        {
            PlayerData data = roster[i];
            writer.Write(data.ClientId);
            WriteName(writer, data.Name);
            writer.Write(data.Kills);
            writer.Write(data.Deaths);
            writer.Write(data.Survivals);
            writer.Write(data.IsBot);
        }
        return stream.ToArray();
    }

    public static List<PlayerData> DecodeRoster(byte[] payload)
    {
        var result = new List<PlayerData>();
        if (payload == null || payload.Length == 0) return result;

        using var stream = new MemoryStream(payload, false);
        using var reader = new BinaryReader(stream);
        int count = reader.ReadInt32();
        for (int i = 0; i < count; i++)
        {
            result.Add(new PlayerData
            {
                ClientId = reader.ReadUInt64(),
                Name = ReadName(reader),
                Kills = reader.ReadInt32(),
                Deaths = reader.ReadInt32(),
                Survivals = reader.ReadInt32(),
                IsBot = reader.ReadBoolean(),
            });
        }
        return result;
    }

    public static byte[] EncodeRoundStart(int roundId, MapDataContainer map, IReadOnlyList<TankSpawnInfo> spawns)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(roundId);
        WriteBytes(writer, MapCodec.Encode(map));
        writer.Write(spawns.Count);
        for (int i = 0; i < spawns.Count; i++)
        {
            TankSpawnInfo spawn = spawns[i];
            writer.Write(spawn.PlayerId);
            WriteName(writer, spawn.Name);
            writer.Write(spawn.IsBot);
            writer.Write(spawn.Cell.X);
            writer.Write(spawn.Cell.Y);
        }
        return stream.ToArray();
    }

    public static void DecodeRoundStart(byte[] payload, out int roundId, out MapDataContainer map, out List<TankSpawnInfo> spawns)
    {
        using var stream = new MemoryStream(payload, false);
        using var reader = new BinaryReader(stream);
        roundId = reader.ReadInt32();
        map = MapCodec.Decode(ReadBytes(reader));
        int count = reader.ReadInt32();
        spawns = new List<TankSpawnInfo>(count);
        for (int i = 0; i < count; i++)
        {
            spawns.Add(new TankSpawnInfo
            {
                PlayerId = reader.ReadUInt64(),
                Name = ReadName(reader),
                IsBot = reader.ReadBoolean(),
                Cell = new Vector2I(reader.ReadInt32(), reader.ReadInt32()),
            });
        }
    }

    public static byte[] EncodeFullState(FullStateInfo state)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        WriteBytes(writer, state.RosterPayload);
        writer.Write(state.GameStarted);
        writer.Write(state.RoundId);
        writer.Write(state.InRound);
        if (!state.InRound) return stream.ToArray();

        WriteBytes(writer, state.MapPayload);
        writer.Write(state.Tanks.Length);
        foreach (TankStateInfo tank in state.Tanks)
        {
            writer.Write(tank.PlayerId);
            WriteName(writer, tank.Name);
            writer.Write(tank.IsBot);
            writer.Write(tank.Position.X);
            writer.Write(tank.Position.Y);
            writer.Write(tank.Rotation);
            writer.Write(tank.TurretAngle);
            writer.Write(tank.Ammo);
        }

        writer.Write(state.Bullets.Length);
        foreach (BulletStateInfo bullet in state.Bullets)
        {
            writer.Write(bullet.NetId);
            writer.Write(bullet.ShooterId);
            writer.Write(bullet.Position.X);
            writer.Write(bullet.Position.Y);
            writer.Write(bullet.Velocity.X);
            writer.Write(bullet.Velocity.Y);
        }
        return stream.ToArray();
    }

    public static FullStateInfo DecodeFullState(byte[] payload)
    {
        using var stream = new MemoryStream(payload, false);
        using var reader = new BinaryReader(stream);
        var state = new FullStateInfo
        {
            RosterPayload = ReadBytes(reader),
            GameStarted = reader.ReadBoolean(),
            RoundId = reader.ReadInt32(),
            InRound = reader.ReadBoolean(),
        };
        if (!state.InRound) return state;

        state.MapPayload = ReadBytes(reader);
        int tankCount = reader.ReadInt32();
        state.Tanks = new TankStateInfo[tankCount];
        for (int i = 0; i < tankCount; i++)
        {
            state.Tanks[i] = new TankStateInfo
            {
                PlayerId = reader.ReadUInt64(),
                Name = ReadName(reader),
                IsBot = reader.ReadBoolean(),
                Position = new Vector2(reader.ReadSingle(), reader.ReadSingle()),
                Rotation = reader.ReadSingle(),
                TurretAngle = reader.ReadSingle(),
                Ammo = reader.ReadInt32(),
            };
        }

        int bulletCount = reader.ReadInt32();
        state.Bullets = new BulletStateInfo[bulletCount];
        for (int i = 0; i < bulletCount; i++)
        {
            state.Bullets[i] = new BulletStateInfo
            {
                NetId = reader.ReadInt32(),
                ShooterId = reader.ReadUInt64(),
                Position = new Vector2(reader.ReadSingle(), reader.ReadSingle()),
                Velocity = new Vector2(reader.ReadSingle(), reader.ReadSingle()),
            };
        }
        return state;
    }

    /// <summary>子弹快照：每颗 20 字节（netId、x、y、vx、vy），用 Unreliable 高频发送。</summary>
    public static byte[] EncodeBulletSnapshots(IReadOnlyList<BulletSnapshot> snapshots)
    {
        var bytes = new byte[snapshots.Count * 20];
        int offset = 0;
        for (int i = 0; i < snapshots.Count; i++)
        {
            BulletSnapshot snap = snapshots[i];
            WriteInt(bytes, ref offset, snap.NetId);
            WriteFloat(bytes, ref offset, snap.Position.X);
            WriteFloat(bytes, ref offset, snap.Position.Y);
            WriteFloat(bytes, ref offset, snap.Velocity.X);
            WriteFloat(bytes, ref offset, snap.Velocity.Y);
        }
        return bytes;
    }

    public static List<BulletSnapshot> DecodeBulletSnapshots(byte[] payload)
    {
        var result = new List<BulletSnapshot>();
        if (payload == null) return result;
        int offset = 0;
        while (offset + 20 <= payload.Length)
        {
            var snap = new BulletSnapshot
            {
                NetId = ReadInt(payload, ref offset),
                Position = new Vector2(ReadFloat(payload, ref offset), ReadFloat(payload, ref offset)),
                Velocity = new Vector2(ReadFloat(payload, ref offset), ReadFloat(payload, ref offset)),
            };
            result.Add(snap);
        }
        return result;
    }

    public struct BulletSnapshot
    {
        public int NetId;
        public Vector2 Position;
        public Vector2 Velocity;
    }

    private static void WriteName(BinaryWriter writer, string value)
    {
        byte[] bytes = TextUtil.TruncateUtf8(value, TextUtil.MaxNameBytes);
        writer.Write((ushort)bytes.Length);
        writer.Write(bytes);
    }

    private static string ReadName(BinaryReader reader)
    {
        ushort length = reader.ReadUInt16();
        byte[] bytes = reader.ReadBytes(length);
        return Encoding.UTF8.GetString(bytes);
    }

    private static void WriteBytes(BinaryWriter writer, byte[] bytes)
    {
        bytes ??= System.Array.Empty<byte>();
        writer.Write(bytes.Length);
        writer.Write(bytes);
    }

    private static byte[] ReadBytes(BinaryReader reader)
    {
        int length = reader.ReadInt32();
        return length <= 0 ? System.Array.Empty<byte>() : reader.ReadBytes(length);
    }

    private static void WriteInt(byte[] buffer, ref int offset, int value)
    {
        System.Buffer.BlockCopy(System.BitConverter.GetBytes(value), 0, buffer, offset, 4);
        offset += 4;
    }

    private static void WriteFloat(byte[] buffer, ref int offset, float value)
    {
        System.Buffer.BlockCopy(System.BitConverter.GetBytes(value), 0, buffer, offset, 4);
        offset += 4;
    }

    private static int ReadInt(byte[] buffer, ref int offset)
    {
        int value = System.BitConverter.ToInt32(buffer, offset);
        offset += 4;
        return value;
    }

    private static float ReadFloat(byte[] buffer, ref int offset)
    {
        float value = System.BitConverter.ToSingle(buffer, offset);
        offset += 4;
        return value;
    }
}
