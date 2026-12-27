using System;
using System.IO;

namespace TankTrouble;

/// <summary>地图边数据的紧凑二进制编解码，用于把服务器生成的地图同步给所有客户端。</summary>
public static class MapCodec
{
    public static byte[] Encode(MapDataContainer map)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((ushort)map.XCount);
        writer.Write((ushort)map.YCount);

        int rows = map.XCount * 2 + 1;
        for (int i = 0; i < rows; i++)
        {
            bool[] row = map.GetRow(i);
            int byteCount = (row.Length + 7) / 8;
            for (int b = 0; b < byteCount; b++)
            {
                byte value = 0;
                for (int bit = 0; bit < 8; bit++)
                {
                    int index = b * 8 + bit;
                    if (index < row.Length && row[index]) value |= (byte)(1 << bit);
                }
                writer.Write(value);
            }
        }
        return stream.ToArray();
    }

    public static MapDataContainer Decode(byte[] data)
    {
        using var stream = new MemoryStream(data, false);
        using var reader = new BinaryReader(stream);
        int xCount = reader.ReadUInt16();
        int yCount = reader.ReadUInt16();
        var map = new MapDataContainer(xCount, yCount);

        int rows = xCount * 2 + 1;
        for (int i = 0; i < rows; i++)
        {
            bool[] row = map.GetRow(i);
            int byteCount = (row.Length + 7) / 8;
            for (int b = 0; b < byteCount; b++)
            {
                byte value = reader.ReadByte();
                for (int bit = 0; bit < 8; bit++)
                {
                    int index = b * 8 + bit;
                    if (index < row.Length) row[index] = (value & (1 << bit)) != 0;
                }
            }
        }
        return map;
    }
}
