using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace NaviFantasy;

/// <summary>
/// Turns the Road Sparrow into the fairy: a glowing body and four butterfly wings written into a copy of the minion's
/// own model, read from the user's game at run time. The file keeps its layout; only vertices, triangles, colours and
/// textures change. Every wing vertex borrows the bone weights of a sparrow wing vertex, so the sparrow's flapping
/// moves the fairy's wings.
/// </summary>
public static class FairyModel
{
    private const string Root = "chara/monster/m8217/";
    private const string Body = Root + "obj/body/b0001/";
    public const string ModelPath = Body + "model/m8217b0001.mdl";
    public const string MaterialPath = Body + "material/v0001/mt_m8217b0001_a.mtrl";
    public const string DiffusePath = Body + "texture/v01_m8217b0001_d.tex";
    public const string NormalPath = Body + "texture/v01_m8217b0001_n.tex";
    public const string MaskPath = Body + "texture/v01_m8217b0001_s.tex";
    public const string AnimationPath = Root + "animation/a0001/bt_common/resident/monster.pap";

    /// <summary>How many animations the sparrow has: any of them can be used all the time.</summary>
    public const int Animations = 3;

    private static readonly Vector3 Centre = new(0f, 0.078f, 0.004f); // of the glowing body
    private const float BodyRadius = 0.022f;

    // ------------------------------------------------------------------ model

    private struct Point
    {
        public Vector3 Position, Normal;
        public Vector2 Uv;
        public float Wing; // signed x whose sparrow bone moves it; 0 = the body
    }

    private sealed class Shape
    {
        public readonly List<Point> Points = new();
        public readonly List<ushort> Triangles = new();
    }

    /// <summary>The minion's model reshaped into the fairy, at this size (1 = about the sparrow's wingspan).</summary>
    public static byte[]? BuildModel(byte[] original, float size)
    {
        var data = (byte[])original.Clone();
        var span = data.AsSpan();
        if (data.Length < 68 || U32(span, 0) != 0x01000006)
            return null; // the game changed the format: better no model than a broken one

        var declarations = U16(span, 12);
        var vertexStart = new[] { (int)U32(span, 16), (int)U32(span, 20), (int)U32(span, 24) };
        var indexStart = new[] { (int)U32(span, 28), (int)U32(span, 32), (int)U32(span, 36) };

        var p = 68;
        var elements = new List<(int Stream, int Offset, int Type, int Usage)[]>();
        for (var i = 0; i < declarations; i++, p += 136)
        {
            var list = new List<(int, int, int, int)>();
            for (var j = 0; j < 17 && data[p + 8 * j] != 255; j++)
                list.Add((data[p + 8 * j], data[p + 8 * j + 1], data[p + 8 * j + 2], data[p + 8 * j + 3]));
            elements.Add(list.ToArray());
        }

        p += 8 + (int)U32(span, p + 4); // strings
        var header = p;
        var meshCount = U16(span, header + 4);
        var attributes = U16(span, header + 6);
        var submeshCount = U16(span, header + 8);
        int elementIds = U16(span, header + 24);
        int shadowMeshes = data[header + 26];
        var extraLods = (data[header + 27] & 0x10) != 0;
        if (meshCount != 3 || declarations != 3)
            return null; // one mesh for each level of detail is what the sparrow has

        p = header + 56 + 32 * elementIds + 3 * 60 + (extraLods ? 3 * 40 : 0);
        var meshes = p;
        var submeshes = meshes + 36 * meshCount + 4 * attributes + 20 * shadowMeshes;

        for (var lod = 0; lod < 3; lod++)
        {
            var mesh = meshes + 36 * lod;
            int vertices = U16(span, mesh);
            var indices = (int)U32(span, mesh + 4);
            int firstSub = U16(span, mesh + 10);
            int subs = U16(span, mesh + 12);
            var start = (int)U32(span, mesh + 16);
            if (firstSub + subs > submeshCount || subs == 0)
                return null;

            var streams = new[] { (int)U32(span, mesh + 20), (int)U32(span, mesh + 24), (int)U32(span, mesh + 28) };
            var strides = new[] { (int)data[mesh + 32], data[mesh + 33], data[mesh + 34] };
            int At(int usage, int vertex)
            {
                var e = elements[lod].First(x => x.Usage == usage);
                return vertexStart[lod] + streams[e.Stream] + vertex * strides[e.Stream] + e.Offset;
            }

            // Sparrow vertices whose weights the fairy borrows.
            var old = new List<(Vector3 Position, byte[] Skin, byte[] Color, byte[] Uv)>();
            for (var v = 0; v < vertices; v++)
            {
                var at = At(0, v);
                old.Add((new Vector3(F16(span, at), F16(span, at + 2), F16(span, at + 4)),
                    data.AsSpan(At(1, v), 4).ToArray().Concat(data.AsSpan(At(2, v), 4).ToArray()).ToArray(),
                    data.AsSpan(At(7, v), 4).ToArray(),
                    data.AsSpan(At(4, v), 8).ToArray()));
            }

            var body = old.OrderBy(o => Vector3.Distance(o.Position, Centre)).First();
            var wings = old.Where(o => MathF.Abs(o.Position.X) > 0.05f).ToList(); // only the wings reach that far out
            if (wings.Count == 0)
                return null;

            var shape = Fairy(lod);
            var first = (int)U32(span, submeshes + 16 * firstSub);
            var room = (int)U32(span, submeshes + 16 * firstSub + 4);
            if (shape.Points.Count > vertices || shape.Triangles.Count > room)
                return null;

            for (var v = 0; v < vertices; v++)
            {
                var point = v < shape.Points.Count ? shape.Points[v] : new Point { Position = Centre, Normal = Vector3.UnitZ };
                var donor = point.Wing == 0f
                    ? body
                    : wings.Where(o => o.Position.X * point.Wing > 0f).OrderBy(o => MathF.Abs(o.Position.X - point.Wing)).First();

                var position = Centre + (point.Position - Centre) * size;
                Half4(span, At(0, v), position.X, position.Y, position.Z, 1f);
                donor.Skin.AsSpan(0, 4).CopyTo(span[At(1, v)..]);
                donor.Skin.AsSpan(4, 4).CopyTo(span[At(2, v)..]);
                Half4(span, At(3, v), point.Normal.X, point.Normal.Y, point.Normal.Z, 0f);
                var tangent = Vector3.Cross(point.Normal, Vector3.UnitY);
                tangent = tangent.LengthSquared() < 1e-4f ? Vector3.UnitX : Vector3.Normalize(tangent);
                var t = At(6, v);
                data[t] = Unit(tangent.X);
                data[t + 1] = Unit(tangent.Y);
                data[t + 2] = Unit(tangent.Z);
                data[t + 3] = 255;
                donor.Color.CopyTo(span[At(7, v)..]);
                donor.Uv.CopyTo(span[At(4, v)..]); // keeps the second UV set
                BinaryPrimitives.WriteHalfLittleEndian(span[At(4, v)..], (Half)point.Uv.X);
                BinaryPrimitives.WriteHalfLittleEndian(span[(At(4, v) + 2)..], (Half)point.Uv.Y);
            }

            // The fairy goes in the first part of the mesh; every other triangle becomes empty.
            for (var i = 0; i < indices; i++)
                BinaryPrimitives.WriteUInt16LittleEndian(span[(indexStart[lod] + 2 * (start + i))..], 0);
            for (var i = 0; i < shape.Triangles.Count; i++)
                BinaryPrimitives.WriteUInt16LittleEndian(span[(indexStart[lod] + 2 * (first + i))..], shape.Triangles[i]);
        }

        return data;
    }

    private static Shape Fairy(int lod)
    {
        var shape = new Shape();
        var (rings, segments, steps) = lod switch { 0 => (10, 14, 16), 1 => (6, 8, 9), _ => (3, 5, 4) };
        Sphere(shape, rings, segments);
        foreach (var side in new[] { -1f, 1f })
        {
            // Upper wing: long, rising to a rounded tip. Lower wing: shorter, hanging with a little tail.
            Wing(shape, side, steps, new Vector2(0.012f, 0.084f),
                top: new[] { new Vector2(0.012f, 0.090f), new(0.050f, 0.135f), new(0.096f, 0.166f), new(0.135f, 0.160f) },
                bottom: new[] { new Vector2(0.012f, 0.078f), new(0.055f, 0.076f), new(0.108f, 0.096f), new(0.135f, 0.160f) },
                u0: 0.5f);
            Wing(shape, side, steps, new Vector2(0.012f, 0.072f),
                top: new[] { new Vector2(0.012f, 0.075f), new(0.040f, 0.078f), new(0.072f, 0.070f), new(0.092f, 0.042f) },
                bottom: new[] { new Vector2(0.012f, 0.066f), new(0.022f, 0.036f), new(0.048f, 0.000f), new(0.092f, 0.042f) },
                u0: 0.5f);
        }

        return shape;
    }

    private static void Sphere(Shape shape, int rings, int segments)
    {
        var start = shape.Points.Count;
        for (var r = 0; r <= rings; r++)
        {
            var lat = MathF.PI * r / rings;
            for (var s = 0; s <= segments; s++)
            {
                var lon = MathF.Tau * s / segments;
                var n = new Vector3(MathF.Sin(lat) * MathF.Cos(lon), MathF.Cos(lat), MathF.Sin(lat) * MathF.Sin(lon));
                shape.Points.Add(new Point { Position = Centre + n * BodyRadius, Normal = n, Uv = new(0.25f * s / segments + 0.12f, (float)r / rings) });
            }
        }

        for (var r = 0; r < rings; r++)
        {
            for (var s = 0; s < segments; s++)
            {
                var a = start + r * (segments + 1) + s;
                var b = a + segments + 1;
                Triangle(shape, a, a + 1, b);
                Triangle(shape, a + 1, b + 1, b);
            }
        }
    }

    private static Vector2 Curve(Vector2[] c, float t)
    {
        var u = 1f - t;
        return c[0] * (u * u * u) + c[1] * (3f * u * u * t) + c[2] * (3f * u * t * t) + c[3] * (t * t * t);
    }

    /// <summary>A flat wing between two curves, drawn from both sides (2.5D).</summary>
    private static void Wing(Shape shape, float side, int steps, Vector2 root, Vector2[] top, Vector2[] bottom, float u0)
    {
        foreach (var face in new[] { 1f, -1f })
        {
            var start = shape.Points.Count;
            for (var i = 0; i <= steps; i++)
            {
                var t = (float)i / steps;
                var a = Curve(top, t);
                var b = Curve(bottom, t);
                var row = 0;
                foreach (var edge in new[] { a, (a + b) * 0.5f, b })
                {
                    shape.Points.Add(new Point
                    {
                        Position = new Vector3(side * edge.X, edge.Y, -0.006f + face * 0.0004f - edge.X * 0.08f),
                        Normal = new Vector3(0f, 0f, face),
                        Uv = new(u0 + 0.5f * t, row * 0.5f),
                        Wing = side * MathF.Max(edge.X, 0.051f),
                    });
                    row++;
                }
            }

            for (var i = 0; i < steps; i++)
            {
                for (var row = 0; row < 2; row++)
                {
                    var a = start + i * 3 + row;
                    var b = a + 3;
                    if (side * face > 0f)
                    {
                        Triangle(shape, a, a + 1, b);
                        Triangle(shape, a + 1, b + 1, b);
                    }
                    else
                    {
                        Triangle(shape, a, b, a + 1);
                        Triangle(shape, a + 1, b, b + 1);
                    }
                }
            }
        }
    }

    private static void Triangle(Shape shape, int a, int b, int c)
    {
        shape.Triangles.Add((ushort)a);
        shape.Triangles.Add((ushort)b);
        shape.Triangles.Add((ushort)c);
    }

    // ------------------------------------------------------------------ colours and textures

    /// <summary>Every colour row of the sparrow's material in the fairy's colour, glowing.</summary>
    public static byte[]? BuildMaterial(byte[] original, Vector3 color)
    {
        if (original.Length < 16 || BinaryPrimitives.ReadUInt16LittleEndian(original.AsSpan(6)) < 2048)
            return null;

        var data = (byte[])original.Clone();
        var table = 16 + 4 * (data[12] + data[13] + data[14]) + BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(8)) + data[15];
        if (table + 2048 > data.Length)
            return null;

        var soft = Vector3.Lerp(color, Vector3.One, 0.25f);
        for (var row = 0; row < 32; row++)
        {
            var at = table + row * 64;
            Colour(data, at, soft);           // diffuse
            Colour(data, at + 8, color * 0.1f); // specular
            Colour(data, at + 16, color * 0.9f); // glow
        }

        return data;
    }

    private static void Colour(byte[] data, int at, Vector3 c)
    {
        BinaryPrimitives.WriteHalfLittleEndian(data.AsSpan(at), (Half)c.X);
        BinaryPrimitives.WriteHalfLittleEndian(data.AsSpan(at + 2), (Half)c.Y);
        BinaryPrimitives.WriteHalfLittleEndian(data.AsSpan(at + 4), (Half)c.Z);
    }

    private const int TextureSize = 128;

    /// <summary>Left half: the bright body. Right half: the wings, pale with darker veins and a bright rim.</summary>
    public static byte[] Diffuse() => Texture((x, y) =>
    {
        if (x < 0.5f)
            return (255, 255, 255);

        var t = (x - 0.5f) * 2f;
        var rim = MathF.Min(MathF.Min(y, 1f - y) / 0.08f, (1f - t) / 0.05f);
        if (rim < 1f)
            return (255, 255, 255);

        var vein = false;
        foreach (var end in new[] { 0.12f, 0.36f, 0.62f, 0.86f })
            vein |= MathF.Abs(y - (0.5f + (end - 0.5f) * MathF.Sqrt(t))) < 0.014f;
        var shade = vein ? 120f : 160f + 90f * MathF.Max(0f, 1f - t * 1.6f);
        return ((byte)shade, (byte)shade, (byte)MathF.Min(255f, shade + 20f));
    });

    public static byte[] Normal() => Texture((_, _) => (128, 128, 255)); // flat, and fully opaque

    public static byte[] Mask() => Texture((_, _) => (128, 128, 255));

    /// <summary>An uncompressed game texture (B8G8R8A8, one level).</summary>
    private static byte[] Texture(Func<float, float, (byte R, byte G, byte B)> pixel)
    {
        var data = new byte[80 + TextureSize * TextureSize * 4];
        var span = data.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(span, 0x800000);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], 0x1450);
        BinaryPrimitives.WriteUInt16LittleEndian(span[8..], TextureSize);
        BinaryPrimitives.WriteUInt16LittleEndian(span[10..], TextureSize);
        BinaryPrimitives.WriteUInt16LittleEndian(span[12..], 1);
        data[14] = 1;
        BinaryPrimitives.WriteUInt32LittleEndian(span[28..], 80);
        for (var y = 0; y < TextureSize; y++)
        {
            for (var x = 0; x < TextureSize; x++)
            {
                var (r, g, b) = pixel((x + 0.5f) / TextureSize, (y + 0.5f) / TextureSize);
                var at = 80 + (y * TextureSize + x) * 4;
                data[at] = b;
                data[at + 1] = g;
                data[at + 2] = r;
                data[at + 3] = 255;
            }
        }

        return data;
    }

    // ------------------------------------------------------------------ animation

    /// <summary>Makes all the sparrow's animations play one of them (1 to 3), so the wings can be kept flapping.</summary>
    public static byte[]? BuildAnimation(byte[] original, int choice)
    {
        if (original.Length < 26 || choice is < 1 or > Animations || U32(original, 0) != 0x20706170) // "pap "
            return null;

        var count = U16(original, 8);
        var info = (int)U32(original, 14);
        if (count != Animations || info + 40 * count > original.Length)
            return null;

        var data = (byte[])original.Clone();
        var source = U16(original, info + 40 * (choice - 1) + 34);
        for (var i = 0; i < count; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(info + 40 * i + 34), source);
        return data;
    }

    // ------------------------------------------------------------------ bytes

    private static ushort U16(ReadOnlySpan<byte> d, int at) => BinaryPrimitives.ReadUInt16LittleEndian(d[at..]);

    private static uint U32(ReadOnlySpan<byte> d, int at) => BinaryPrimitives.ReadUInt32LittleEndian(d[at..]);

    private static float F16(ReadOnlySpan<byte> d, int at) => (float)BinaryPrimitives.ReadHalfLittleEndian(d[at..]);

    private static void Half4(Span<byte> d, int at, float x, float y, float z, float w)
    {
        BinaryPrimitives.WriteHalfLittleEndian(d[at..], (Half)x);
        BinaryPrimitives.WriteHalfLittleEndian(d[(at + 2)..], (Half)y);
        BinaryPrimitives.WriteHalfLittleEndian(d[(at + 4)..], (Half)z);
        BinaryPrimitives.WriteHalfLittleEndian(d[(at + 6)..], (Half)w);
    }

    private static byte Unit(float v) => (byte)Math.Clamp((int)MathF.Round((v + 1f) * 127.5f), 0, 255);
}
