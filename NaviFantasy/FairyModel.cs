using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;

namespace NaviFantasy;

/// <summary>
/// Turns the Road Sparrow into the fairy: the wings and glow of the 2D fairy, written into a copy of the minion's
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
    private const float BodyRadius = 0.014f;

    /// <summary>Side of the 2D sprite in the world: its wings (90% of it) span what the sparrow's did.</summary>
    private const float Sprite = 0.30f;
    private const float OrbOffset = 0.109f; // as in the 2D fairy: the orb sits a bit below the sprite's centre

    private const int AtlasWidth = 1024, AtlasHeight = 512;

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
        var (rings, segments, columns, rows) = lod switch { 0 => (8, 10, 10, 7), 1 => (6, 8, 6, 4), _ => (3, 5, 4, 3) };

        // Same order as the 2D drawing: halo, wings, bright heart, sparkle. See-through parts are painted in this order.
        Cross(shape, Sprite * 1.12f, new Vector2(768, 0), 256, planes: 3);
        Wing(shape, -1f, columns, rows);
        Wing(shape, 1f, columns, rows);
        Sphere(shape, rings, segments);
        Cross(shape, Sprite * 0.17f, new Vector2(512, 0), 256, planes: 3);
        Cross(shape, Sprite * 0.22f, new Vector2(512, 256), 256, planes: 2);
        return shape;
    }

    private static Vector2 Atlas(float x, float y) => new(x / AtlasWidth, y / AtlasHeight);

    /// <summary>One half of the 2D sprite's wings on a flat grid; the outer part follows the sparrow's wing bones.</summary>
    private static void Wing(Shape shape, float side, int columns, int rows)
    {
        var left = side < 0f ? 0f : 0.5f;
        Grid(shape, columns, rows, Vector3.UnitZ, (s, t) =>
        {
            var u = left + 0.5f * s;
            var x = (u - 0.5f) * Sprite;
            var y = Centre.Y - (t - 0.5f - OrbOffset) * Sprite;
            var wing = MathF.Abs(x) < 0.025f ? 0f : side * MathF.Max(MathF.Abs(x), 0.051f);
            return (new Vector3(x, y, Centre.Z - 0.004f), Atlas(u * 512f, t * 512f), wing);
        });
    }

    /// <summary>A soft round image on crossed planes, so the glow is there from every side.</summary>
    private static void Cross(Shape shape, float half, Vector2 origin, float side, int planes)
    {
        var axes = new[] { (Vector3.UnitX, Vector3.UnitY), (Vector3.UnitZ, Vector3.UnitY), (Vector3.UnitX, -Vector3.UnitZ) };
        foreach (var (right, up) in axes.Take(planes))
        {
            Grid(shape, 1, 1, Vector3.Cross(right, up), (s, t) =>
                (Centre + right * ((s - 0.5f) * 2f * half) + up * ((0.5f - t) * 2f * half),
                 Atlas(origin.X + 1f + s * (side - 2f), origin.Y + 1f + t * (side - 2f)), 0f));
        }
    }

    /// <summary>A flat grid seen from both sides. s runs to the right of its front, t downwards.</summary>
    private static void Grid(Shape shape, int columns, int rows, Vector3 normal, Func<float, float, (Vector3, Vector2, float)> at)
    {
        foreach (var face in new[] { 1f, -1f })
        {
            var start = shape.Points.Count;
            for (var i = 0; i <= columns; i++)
            {
                for (var j = 0; j <= rows; j++)
                {
                    var (position, uv, wing) = at((float)i / columns, (float)j / rows);
                    shape.Points.Add(new Point { Position = position, Normal = normal * face, Uv = uv, Wing = wing });
                }
            }

            for (var i = 0; i < columns; i++)
            {
                for (var j = 0; j < rows; j++)
                {
                    var a = start + i * (rows + 1) + j; // top left
                    var b = a + rows + 1;               // top right
                    if (face > 0f)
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
                shape.Points.Add(new Point { Position = Centre + n * BodyRadius, Normal = n, Uv = Atlas(896f, 384f) });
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

    private static void Triangle(Shape shape, int a, int b, int c)
    {
        shape.Triangles.Add((ushort)a);
        shape.Triangles.Add((ushort)b);
        shape.Triangles.Add((ushort)c);
    }

    // ------------------------------------------------------------------ colours and textures

    /// <summary>The sparrow's material made see-through and glowing in the fairy's colour.</summary>
    public static byte[]? BuildMaterial(byte[] original, Vector3 color)
    {
        if (original.Length < 16 || BinaryPrimitives.ReadUInt16LittleEndian(original.AsSpan(6)) != 2048)
            return null;

        var data = (byte[])original.Clone();
        var table = 16 + 4 * (data[12] + data[13] + data[14]) + BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(8)) + data[15];
        var shader = table + 2048; // value bytes, keys, constants, samplers, flags
        if (shader + 12 > data.Length)
            return null;

        for (var row = 0; row < 32; row++)
        {
            var at = table + row * 64;
            Colour(data, at, Vector3.One);       // diffuse: the colours are in the texture
            Colour(data, at + 8, Vector3.Zero);  // no shine
            Colour(data, at + 16, color * 0.6f); // glow
        }

        // Penumbra's "Enable Transparency" (0x10) and "Hide Backfaces" (0x1).
        var flags = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(shader + 8));
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(shader + 8), flags | 0x11);

        // g_AlphaThreshold: 0, or the faint parts of the glow would be cut away.
        int keys = U16(data, shader + 2), constants = U16(data, shader + 4), samplers = U16(data, shader + 6);
        var list = shader + 12 + 8 * keys;
        var values = list + 8 * constants + 12 * samplers;
        for (var i = 0; i < constants; i++)
        {
            if (U32(data, list + 8 * i) == 0x29AC0223)
                data.AsSpan(values + U16(data, list + 8 * i + 4), U16(data, list + 8 * i + 6)).Clear();
        }

        return data;
    }

    private static void Colour(byte[] data, int at, Vector3 c)
    {
        BinaryPrimitives.WriteHalfLittleEndian(data.AsSpan(at), (Half)c.X);
        BinaryPrimitives.WriteHalfLittleEndian(data.AsSpan(at + 2), (Half)c.Y);
        BinaryPrimitives.WriteHalfLittleEndian(data.AsSpan(at + 4), (Half)c.Z);
    }

    /// <summary>
    /// The colour, opacity and mask textures, from the atlas of the 2D fairy's images (gzip, RGBA). For a chosen colour
    /// the atlas is the grey one and <paramref name="tint"/> paints it, as the 2D fairy does.
    /// </summary>
    public static (byte[] Diffuse, byte[] Normal, byte[] Mask)? BuildTextures(byte[] atlas, Vector3 tint)
    {
        var rgba = new byte[AtlasWidth * AtlasHeight * 4];
        using (var gzip = new GZipStream(new MemoryStream(atlas), CompressionMode.Decompress))
        {
            var read = 0;
            for (int n; read < rgba.Length && (n = gzip.Read(rgba, read, rgba.Length - read)) > 0;)
                read += n;
            if (read != rgba.Length)
                return null;
        }

        var core = Vector3.Lerp(tint, Vector3.One, 0.5f); // the heart of the orb stays brighter
        var diffuse = Texture(AtlasWidth, AtlasHeight, (x, y) =>
        {
            var at = (y * AtlasWidth + x) * 4;
            var paint = x >= 512 && x < 768 || x >= 768 && y >= 256 ? core : tint;
            return ((byte)(rgba[at] * paint.X), (byte)(rgba[at + 1] * paint.Y), (byte)(rgba[at + 2] * paint.Z));
        });

        // Opacity is the blue channel of the normal map. The halo is as faint as in 2D.
        var normal = Texture(AtlasWidth, AtlasHeight, (x, y) =>
        {
            var alpha = rgba[(y * AtlasWidth + x) * 4 + 3];
            if (x >= 768 && y < 256)
                alpha = (byte)(alpha * 0.5f);
            return (128, 128, alpha);
        });

        return (diffuse, normal, Texture(4, 4, (_, _) => (128, 128, 255)));
    }

    /// <summary>An uncompressed game texture (B8G8R8A8, one level).</summary>
    private static byte[] Texture(int width, int height, Func<int, int, (byte R, byte G, byte B)> pixel)
    {
        var data = new byte[80 + width * height * 4];
        var span = data.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(span, 0x800000);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], 0x1450);
        BinaryPrimitives.WriteUInt16LittleEndian(span[8..], (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(span[10..], (ushort)height);
        BinaryPrimitives.WriteUInt16LittleEndian(span[12..], 1);
        data[14] = 1;
        BinaryPrimitives.WriteUInt32LittleEndian(span[28..], 80);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var (r, g, b) = pixel(x, y);
                var at = 80 + (y * width + x) * 4;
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
