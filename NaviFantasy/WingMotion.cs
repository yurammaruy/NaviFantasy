using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text;

namespace NaviFantasy;

/// <summary>
/// Gives the fairy her own wing beat. The sparrow flaps up and down; here the rotation of its four wing bones is written
/// again, inside the game's own animation file, as a steady forwards-and-backwards flutter. The file keeps its size and
/// layout: only the wing bones' rotation and scale values change.
/// </summary>
public static class WingMotion
{
    // ------------------------------------------------------------------ tune the beat here

    private const float BeatsPerSecond = 6.5f;
    private const float Swing = 32f;    // degrees to each side
    private const float Back = 18f;     // degrees the wings rest swept back
    private const float TipSwing = 11f; // extra bend of the outer half, a little late
    private const float TipDelay = 0.9f;

    private static readonly string[] WingBones = { "j_ude_a_l", "j_ude_a_r", "j_ude_b_l", "j_ude_b_r" };

    /// <summary>The animation file with the new wing beat, or null if the files are not what was expected.</summary>
    public static byte[]? Apply(byte[] animation, byte[] skeleton, float speed = 1f)
    {
        try
        {
            var bones = Skeleton(skeleton);
            var file = new Tagfile(animation);
            var data = (byte[])animation.Clone();
            var changed = 0;

            foreach (var binding in file.Objects.Where(o => o.Class == "hkaAnimationBinding"))
            {
                var anim = file.Objects[((Reference)binding.Fields["animation"]).Index - 1];
                if (anim.Class != "hkaSplineCompressedAnimation" || (int)anim.Fields["numBlocks"] != 1)
                    return null;

                var map = binding.Fields.TryGetValue("transformTrackToBoneIndices", out var list)
                    ? (int[])list
                    : Array.Empty<int>();
                changed += Rewrite(data, anim, map, bones, BeatsPerSecond * speed);
            }

            return changed > 0 ? data : null;
        }
        catch (Exception)
        {
            return null; // the game changed the format: better the old beat than a broken file
        }
    }

    private sealed record Bones(string[] Names, int[] Parents, Quaternion[] Local)
    {
        public Quaternion World(int bone) => bone < 0 ? Quaternion.Identity : World(Parents[bone]) * Local[bone];
    }

    private static Bones Skeleton(byte[] file)
    {
        var skeleton = new Tagfile(file).Objects.First(o => o.Class == "hkaSkeleton");
        var names = ((Node[])skeleton.Fields["bones"]).Select(b => (string)b.Fields["name"]).ToArray();
        var pose = ((float[][])skeleton.Fields["referencePose"]).Select(t => new Quaternion(t[4], t[5], t[6], t[7])).ToArray();
        return new Bones(names, (int[])skeleton.Fields["parentIndices"], pose);
    }

    private static int Rewrite(byte[] file, Node anim, int[] map, Bones bones, float beats)
    {
        var bytes = (Bytes)anim.Fields["data"];
        var data = file.AsSpan(bytes.Start, bytes.Length);
        var tracks = (int)anim.Fields["numberOfTransformTracks"];
        var duration = (float)anim.Fields["duration"];
        var frame = (float)anim.Fields["frameDuration"];
        var cycles = Math.Max(1, (int)MathF.Round(duration * beats)); // whole beats, so the loop has no jump

        var changed = 0;
        var p = Align((int)anim.Fields["maskAndQuantizationSize"], 4);
        for (var track = 0; track < tracks; track++)
        {
            var quantisation = data[4 * track];
            var positionFlags = data[4 * track + 1];
            var rotationFlags = data[4 * track + 2];
            var scaleFlags = data[4 * track + 3];
            var bone = map.Length > track ? map[track] : track;
            var name = bone >= 0 && bone < bones.Names.Length ? bones.Names[bone] : string.Empty;
            var wing = WingBones.Contains(name);

            p = Vector(data, p, positionFlags, quantisation & 3, false);

            if ((rotationFlags & 0xFF) != 0)
            {
                if ((quantisation >> 2 & 15) != 1)
                    throw new NotSupportedException("rotation format");

                var points = 1;
                var degree = 0;
                var knots = 0;
                if ((rotationFlags & 0xF0) != 0)
                {
                    points = BinaryPrimitives.ReadUInt16LittleEndian(data[p..]) + 1;
                    degree = data[p + 2];
                    knots = p + 3;
                    p += 3 + points + degree + 1;
                }

                if (wing)
                {
                    var previous = Quaternion.Identity;
                    for (var i = 0; i < points; i++)
                    {
                        // When this control point acts: the average of its knots.
                        var time = 0f;
                        for (var k = 1; k <= degree; k++)
                            time += data[knots + i + k];
                        time = degree > 0 ? time / degree * frame : 0f;

                        var rotation = Beat(bones, bone, name, MathF.Tau * cycles * time / duration);
                        if (i > 0 && Quaternion.Dot(rotation, previous) < 0f)
                            rotation = Quaternion.Negate(rotation);
                        previous = rotation;
                        Pack(data.Slice(p + 5 * i, 5), rotation);
                    }

                    changed++;
                }

                p += 5 * points;
            }

            p = Align(p, 4);
            p = Vector(data, p, scaleFlags, quantisation >> 6 & 3, wing);
        }

        return changed;
    }

    /// <summary>The local rotation of a wing bone at this point of the beat.</summary>
    private static Quaternion Beat(Bones bones, int bone, string name, float phase)
    {
        var side = name.EndsWith("_l", StringComparison.Ordinal) ? 1f : -1f; // left wing points to +x
        var outer = name.StartsWith("j_ude_b", StringComparison.Ordinal);
        var parent = bones.Parents[bone];
        var degrees = outer ? TipSwing * MathF.Sin(phase - TipDelay) : Back + Swing * MathF.Sin(phase);
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, side * degrees * MathF.PI / 180f); // about the upright axis

        // Inner bone: turned as seen from the body. Outer bone: an extra turn on top of the inner one.
        var from = bones.World(parent);
        return Quaternion.Normalize(Quaternion.Inverse(from) * turn * bones.World(bone));
    }

    /// <summary>Three 12-bit values; the largest component is left out and only its sign kept.</summary>
    private static void Pack(Span<byte> at, Quaternion q)
    {
        var c = new[] { q.X, q.Y, q.Z, q.W };
        var largest = 0;
        for (var i = 1; i < 4; i++)
        {
            if (MathF.Abs(c[i]) > MathF.Abs(c[largest]))
                largest = i;
        }

        const float Unit = 0.70710678f / 2047f;
        var value = 0UL;
        var shift = 0;
        for (var i = 0; i < 4; i++)
        {
            if (i == largest)
                continue;
            value |= (ulong)Math.Clamp((int)MathF.Round(c[i] / Unit) + 2047, 0, 4095) << shift;
            shift += 12;
        }

        value |= (ulong)largest << 36;
        if (c[largest] < 0f)
            value |= 1UL << 38;
        for (var i = 0; i < 5; i++)
            at[i] = (byte)(value >> (8 * i));
    }

    /// <summary>Steps over a position or scale track; if asked, sets its values to one (a wing must keep its size).</summary>
    private static int Vector(Span<byte> data, int p, int flags, int quantisation, bool setToOne)
    {
        if ((flags & 0x70) == 0)
        {
            for (var axis = 0; axis < 3; axis++)
            {
                if ((flags & (1 << axis)) == 0)
                    continue;
                if (setToOne)
                    BinaryPrimitives.WriteSingleLittleEndian(data[p..], 1f);
                p += 4;
            }

            return Align(p, 4);
        }

        var points = BinaryPrimitives.ReadUInt16LittleEndian(data[p..]) + 1;
        var degree = data[p + 2];
        p = Align(p + 3 + points + degree + 1, 4);
        var moving = 0;
        for (var axis = 0; axis < 3; axis++)
        {
            if ((flags & (16 << axis)) != 0)
            {
                if (setToOne)
                {
                    BinaryPrimitives.WriteSingleLittleEndian(data[p..], 1f);       // lowest
                    BinaryPrimitives.WriteSingleLittleEndian(data[(p + 4)..], 1f); // highest
                }

                p += 8;
                moving++;
            }
            else if ((flags & (1 << axis)) != 0)
            {
                if (setToOne)
                    BinaryPrimitives.WriteSingleLittleEndian(data[p..], 1f);
                p += 4;
            }
        }

        var size = quantisation == 0 ? 1 : 2;
        if (size == 2)
            p = Align(p, 2);
        return Align(p + points * size * moving, 4);
    }

    private static int Align(int p, int to) => (p + to - 1) / to * to;

    // ------------------------------------------------------------------ the Havok "tagfile" inside .pap and .sklb

    private sealed record Node(string Class, Dictionary<string, object> Fields);
    private readonly record struct Reference(int Index);
    private readonly record struct Bytes(int Start, int Length);
    private sealed record Member(string Name, int Type, int Count, string Class);
    private sealed record TypeInfo(string Name, int Parent, List<Member> Members);

    private sealed class Tagfile
    {
        private readonly byte[] data;
        private readonly List<string> strings = new() { "string", string.Empty };
        private readonly List<TypeInfo> types = new() { new TypeInfo("object", 0, new List<Member>()) };
        private int p, version;

        public readonly List<Node> Objects = new();

        public Tagfile(byte[] file)
        {
            data = file;
            ReadOnlySpan<byte> magic = new byte[] { 0x1E, 0x0D, 0xB0, 0xCA, 0xCE, 0xFA, 0x11, 0xD0 };
            var start = file.AsSpan().IndexOf(magic);
            if (start < 0)
                throw new FormatException("no Havok data");

            p = start + magic.Length;
            while (p < data.Length)
            {
                var tag = Int();
                if (tag == 1)
                {
                    version = Int();
                }
                else if (tag == 2)
                {
                    var name = Text();
                    Int(); // type version
                    var parent = Int();
                    var members = new List<Member>();
                    for (var n = Int(); n > 0; n--)
                    {
                        var member = Text();
                        var type = Int();
                        var count = (type & 32) != 0 ? Int() : 0;
                        var of = (type & 15) is 8 or 9 ? Text() : string.Empty;
                        members.Add(new Member(member, type, count, of));
                    }

                    types.Add(new TypeInfo(name, parent, members));
                }
                else if (tag is 3 or 4)
                {
                    Objects.Add(Struct(types[Int()].Name));
                }
                else if (tag == 7)
                {
                    break;
                }
                else
                {
                    throw new FormatException("unknown tag");
                }
            }
        }

        private int Int()
        {
            int b = data[p++];
            var negative = (b & 1) != 0;
            var value = (b >> 1) & 0x3F;
            for (var shift = 6; (b & 0x80) != 0; shift += 7)
            {
                b = data[p++];
                value |= (b & 0x7F) << shift;
            }

            return negative ? -value : value;
        }

        private string Text()
        {
            var length = Int();
            if (length <= 0)
                return strings[-length];

            var text = Encoding.UTF8.GetString(data, p, length);
            p += length;
            strings.Add(text);
            return text;
        }

        private float Float()
        {
            var value = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(p));
            p += 4;
            return value;
        }

        private float[] Floats(int count)
        {
            var values = new float[count];
            for (var i = 0; i < count; i++)
                values[i] = Float();
            return values;
        }

        private List<Member> Members(TypeInfo type)
        {
            var all = type.Parent > 0 ? Members(types[type.Parent]) : new List<Member>();
            all.AddRange(type.Members);
            return all;
        }

        private List<Member> Present(string type, out bool[] present)
        {
            var members = Members(types.First(t => t.Name == type));
            present = new bool[members.Count];
            for (var i = 0; i < members.Count; i++)
                present[i] = (data[p + i / 8] >> (i % 8) & 1) != 0;
            p += (members.Count + 7) / 8;
            return members;
        }

        private Node Struct(string type)
        {
            var members = Present(type, out var present);
            var node = new Node(type, new Dictionary<string, object>());
            for (var i = 0; i < members.Count; i++)
            {
                if (present[i])
                    node.Fields[members[i].Name] = Value(members[i]);
            }

            return node;
        }

        private object Value(Member m)
        {
            var kind = m.Type & 15;
            if ((m.Type & 16) != 0)
                return Array(kind, Int(), m.Class);
            if ((m.Type & 32) != 0)
                return Array(kind, m.Count, m.Class);

            switch (kind)
            {
                case 1: return (int)data[p++];
                case 2: return Int();
                case 3: return Float();
                case >= 4 and <= 7: return Floats((kind - 3) * 4);
                case 8: return new Reference(Int());
                case 9: return Struct(m.Class);
                case 10: return Text();
                default: throw new FormatException("unknown value");
            }
        }

        private object Array(int kind, int count, string type)
        {
            switch (kind)
            {
                case 1:
                    var bytes = new Bytes(p, count);
                    p += count;
                    return bytes;
                case 2:
                    if (version >= 3)
                        Int();
                    return Enumerable.Range(0, count).Select(_ => Int()).ToArray();
                case 3: return Floats(count);
                case >= 4 and <= 7: return Enumerable.Range(0, count).Select(_ => Floats((kind - 3) * 4)).ToArray();
                case 8: return Enumerable.Range(0, count).Select(_ => new Reference(Int())).ToArray();
                case 10: return Enumerable.Range(0, count).Select(_ => Text()).ToArray();
                case 9: return Rows(count, type);
                default: throw new FormatException("unknown array");
            }
        }

        /// <summary>An array of structures is stored column by column.</summary>
        private Node[] Rows(int count, string type)
        {
            var members = Present(type, out var present);
            var rows = Enumerable.Range(0, count).Select(_ => new Node(type, new Dictionary<string, object>())).ToArray();
            for (var i = 0; i < members.Count; i++)
            {
                if (!present[i])
                    continue;

                var m = members[i];
                if ((m.Type & 48) == 0 && (m.Type & 15) == 4)
                {
                    var size = version >= 3 ? Int() : 4;
                    foreach (var row in rows)
                        row.Fields[m.Name] = Floats(size);
                }
                else if ((m.Type & 48) == 0 && (m.Type & 15) is not (1 or 9))
                {
                    var column = (System.Array)Array(m.Type & 15, count, m.Class);
                    for (var r = 0; r < count; r++)
                        rows[r].Fields[m.Name] = column.GetValue(r)!;
                }
                else
                {
                    foreach (var row in rows)
                        row.Fields[m.Name] = Value(m);
                }
            }

            return rows;
        }
    }
}
