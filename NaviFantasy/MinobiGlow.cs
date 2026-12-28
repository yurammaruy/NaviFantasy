using System;
using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace NaviFantasy;

/// <summary>
/// The fairy's centre: the Minobi's own magic effect (a ball of light with dust), read from the user's game at run
/// time, shrunk to the sparrow's size and repainted with her colour. Nothing of the game is kept in the plugin.
/// </summary>
public static class MinobiGlow
{
    public const string SourcePath = "chara/monster/m0020/obj/body/b0001/vfx/eff/vm0001.avfx";
    public const string TargetPath = "chara/monster/m8217/obj/body/b0001/vfx/eff/vm0001.avfx";

    // ------------------------------------------------------------------ tune the look here

    private const float Size = 0.7f;       // the whole effect, compared with the Minobi's
    private const float LightReach = 0.5f; // how far its light falls on the ground and on you
    private const float LightPower = 1f;   // and how strong it is

    /// <summary>The effect painted with this colour, or null if the file is not what was expected.</summary>
    public static byte[]? Build(byte[] original, Vector3 color)
    {
        if (original.Length < 16 || Tag(original, 0) != "AVFX")
            return null;

        var data = (byte[])original.Clone();
        var peak = MathF.Max(0.01f, MathF.Max(color.X, MathF.Max(color.Y, color.Z)));
        var changed = 0;
        Walk(data, 0, data.Length, string.Empty, string.Empty, color / peak, ref changed);
        return changed > 0 ? data : null;
    }

    // The file is a tree of blocks: a four-letter name (written backwards), a length, the content, padded to 4 bytes.
    private static void Walk(byte[] data, int from, int to, string parent, string grandparent, Vector3 hue, ref int changed)
    {
        for (var at = from; at + 8 <= to;)
        {
            var tag = Tag(data, at);
            var length = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at + 4));
            var body = at + 8;
            if (length < 0 || body + length > to)
                return;

            if (tag is "RvSx" or "RvSy" or "RvSz" && length == 4)
            {
                Multiply(data, body, Size);
                changed++;
            }
            else if (tag == "Keys" && length % 16 == 0)
            {
                for (var key = body; key < body + length; key += 16)
                {
                    if (parent == "RGB")
                        Paint(data, key + 4, hue);
                    else if (parent == "DstS")
                        Multiply(data, key + 12, LightReach);
                    else if (parent == "Bri" && grandparent == "Data")
                        Multiply(data, key + 12, LightPower);
                    else
                        continue;
                    changed++;
                }
            }
            else if (IsBlock(data, body, length))
            {
                Walk(data, body, body + length, tag, parent, hue, ref changed);
            }

            at = body + ((length + 3) & ~3);
        }
    }

    /// <summary>Keeps how bright and how pale a colour is, and changes which colour it is.</summary>
    private static void Paint(byte[] data, int at, Vector3 hue)
    {
        var r = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(at));
        var g = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(at + 4));
        var b = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(at + 8));
        var value = MathF.Max(r, MathF.Max(g, b));
        if (value <= 0f)
            return;

        var strength = 1f - MathF.Min(r, MathF.Min(g, b)) / value; // 0 = white or grey
        var painted = Vector3.Lerp(Vector3.One, hue, strength) * value;
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at), painted.X);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at + 4), painted.Y);
        BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at + 8), painted.Z);
    }

    private static void Multiply(byte[] data, int at, float by)
        => BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at), BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(at)) * by);

    private static string Tag(byte[] data, int at)
    {
        Span<byte> name = stackalloc byte[4] { data[at + 3], data[at + 2], data[at + 1], data[at] };
        return Encoding.ASCII.GetString(name).Trim('\0');
    }

    private static bool IsBlock(byte[] data, int from, int length)
    {
        if (length < 8)
            return false;

        var at = from;
        var to = from + length;
        while (at < to)
        {
            if (at + 8 > to)
                return false;

            var named = false;
            for (var i = 0; i < 4; i++)
            {
                var c = data[at + i];
                if (c == 0)
                    continue;
                if (!char.IsAsciiLetterOrDigit((char)c))
                    return false;
                named = true;
            }

            var size = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at + 4));
            if (!named || size < 0 || at + 8 + size > to)
                return false;

            at += 8 + ((size + 3) & ~3);
        }

        return true;
    }
}
