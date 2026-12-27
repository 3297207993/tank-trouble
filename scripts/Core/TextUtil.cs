using System;
using System.Text;

namespace TankTrouble;

/// <summary>字符串与 UTF-8 字节相关的公共工具。</summary>
public static class TextUtil
{
    /// <summary>名字长度上限，和原项目 FixedString64Bytes / 发现报文的 64 字节上限一致。</summary>
    public const int MaxNameBytes = 64;

    /// <summary>按 UTF-8 截断字符串，保证不会把一个汉字的多个字节切开。</summary>
    public static byte[] TruncateUtf8(string value, int maxBytes)
    {
        if (string.IsNullOrEmpty(value) || maxBytes <= 0) return Array.Empty<byte>();

        var bytes = Encoding.UTF8.GetBytes(value);
        if (bytes.Length <= maxBytes) return bytes;

        // bytes[maxBytes] 是下一个字节：如果它是 10xxxxxx，说明正好切在一个字符中间，往回收。
        int count = maxBytes;
        while (count > 0 && (bytes[count] & 0xC0) == 0x80) count--;

        var truncated = new byte[count];
        Array.Copy(bytes, truncated, count);
        return truncated;
    }

    /// <summary>按 64 字节 UTF-8 上限截断名字，对应原项目 FixedString64Bytes 的行为。</summary>
    public static string ClampName(string value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        if (Encoding.UTF8.GetByteCount(value) <= MaxNameBytes) return value;
        return Encoding.UTF8.GetString(TruncateUtf8(value, MaxNameBytes));
    }
}
