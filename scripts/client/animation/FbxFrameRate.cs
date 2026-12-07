using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Xianxia.Client.MotionEditing;

/// <summary>读取 FBX 的全局时间模式，兼容文本和二进制属性编码。</summary>
internal static class FbxFrameRate
{
    internal static float Read(string path)
    {
        // GlobalSettings 在常规 FBX 的头部。读取上限避免再复制整份动作文件。
        using var stream = System.IO.File.OpenRead(path);
        var header = new byte[Math.Min(stream.Length, 1024 * 1024)];
        stream.ReadExactly(header);
        double mode = ReadProperty(header, "TimeMode");
        return mode switch
        {
            1 => 120, 2 => 100, 3 => 60, 4 => 50, 5 => 48, 6 or 7 => 30,
            8 or 9 => 29.97f, 10 => 25, 11 or 13 => 24, 12 => 1000,
            14 => ReadProperty(header, "CustomFrameRate") is > 0 and <= 1000 and var custom ? (float)custom : 30,
            15 => 96, 16 => 72, 17 => 59.94f, 18 => 119.88f, _ => 30
        };
    }

    private static double ReadProperty(byte[] header, string name)
    {
        if (!header.AsSpan().StartsWith("Kaydara FBX Binary"u8))
        {
            var match = Regex.Match(Encoding.UTF8.GetString(header),
                $"(?m)^\\s*P:\\s*\"{name}\"[^\\r\\n]*,\\s*([-+0-9.]+)\\s*$");
            return match.Success && double.TryParse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture, out double value)
                ? value : 0;
        }
        var bytes = header.AsSpan();
        int at = bytes.IndexOf(Encoding.ASCII.GetBytes(name));
        if (at < 0) return 0;
        bytes = bytes[(at + name.Length)..];
        for (int field = 0; field < 3; field++)
        {
            if (bytes.Length < 5 || bytes[0] != 'S') return 0;
            int length = BinaryPrimitives.ReadInt32LittleEndian(bytes[1..]);
            if (length < 0 || length > bytes.Length - 5) return 0;
            bytes = bytes[(5 + length)..];
        }
        if (bytes.Length >= 5 && bytes[0] == 'I') return BinaryPrimitives.ReadInt32LittleEndian(bytes[1..]);
        return bytes.Length >= 9 && bytes[0] == 'D' ? BinaryPrimitives.ReadDoubleLittleEndian(bytes[1..]) : 0;
    }
}
