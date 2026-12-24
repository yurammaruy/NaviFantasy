using System;
using System.Buffers.Binary;
using System.Text;

namespace NaviFantasy;

/// <summary>
/// Hides a short text inside a game material (.mtrl) without breaking it. The text goes at the end of the string
/// table, and both sizes in the header grow with it. Bytes simply glued after the end make the game reject the file.
/// Header: version (4), file size (2), data size (2), string table size (2), shader name offset (2),
/// texture, UV set, colour set and extra data counts (1 each).
/// </summary>
public static class MtrlTag
{
    private const int HeaderSize = 16;

    /// <summary>A copy of the material carrying the tag (length must be a multiple of 4). Null if it cannot take it.</summary>
    public static byte[]? Embed(byte[] material, byte[] tag)
    {
        if (!TryStrings(material, out var end, out var stringSize))
            return null;

        var size = BinaryPrimitives.ReadUInt16LittleEndian(material.AsSpan(4));
        if (size < end || size > material.Length || size + tag.Length > ushort.MaxValue)
            return null;

        var result = new byte[size + tag.Length];
        material.AsSpan(0, end).CopyTo(result);
        tag.CopyTo(result.AsSpan(end));
        material.AsSpan(end, size - end).CopyTo(result.AsSpan(end + tag.Length));
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(4), (ushort)(size + tag.Length));
        BinaryPrimitives.WriteUInt16LittleEndian(result.AsSpan(8), (ushort)(stringSize + tag.Length));
        return result;
    }

    /// <summary>The last <paramref name="length"/> bytes of the string table, as text.</summary>
    public static string? Read(byte[] material, int length)
        => TryStrings(material, out var end, out var stringSize) && stringSize >= length
            ? Encoding.ASCII.GetString(material, end - length, length)
            : null;

    private static bool TryStrings(byte[] material, out int end, out int size)
    {
        end = size = 0;
        if (material.Length < HeaderSize)
            return false;

        size = BinaryPrimitives.ReadUInt16LittleEndian(material.AsSpan(8));
        end = HeaderSize + 4 * (material[12] + material[13] + material[14]) + size;
        return end <= material.Length;
    }
}
