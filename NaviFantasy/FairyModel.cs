using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;

namespace NaviFantasy;

/// <summary>
/// Turns the Road Sparrow into the fairy: the wings of the 2D fairy, traced from its picture, written into a copy of the minion's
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
    public const string IdPath = Body + "texture/v01_m8217b0001_id.tex";
    public const string SkeletonPath = Root + "skeleton/base/b0001/skl_m8217b0001.sklb";
    public const string AnimationPath = Root + "animation/a0001/bt_common/resident/monster.pap";

    /// <summary>Movement animations the minion may also have: their wing beat is replaced too, if they exist.</summary>
    public static readonly string[] MovementPaths =
    {
        Root + "animation/a0001/bt_common/resident/move.pap",
        Root + "animation/a0001/bt_common/resident/move_a.pap",
        Root + "animation/a0001/bt_common/resident/move_b.pap",
    };

    /// <summary>How many animations the sparrow has: any of them can be used all the time.</summary>
    public const int Animations = 3;

    // Of the glowing body: exactly the sparrow's "n_hara" point, where the game hangs the magic effect.
    private static readonly Vector3 Centre = new(0f, 0.06f, 0f);
    private const float BodyRadius = 0.020f;
    private const float LitBodyRadius = 0.030f; // inside the magic effect: the wings come out of it

    /// <summary>Side of the 2D sprite in the world: its wings (90% of it) span what the sparrow's did.</summary>
    private const float Sprite = 0.30f;
    private const float OrbOffset = 0.109f; // as in the 2D fairy: the orb sits a bit below the sprite's centre

    private const int AtlasWidth = 1024, AtlasHeight = 512;
    private const int VeinAlpha = 100; // lower keeps more of the wing, higher cuts more

    // ------------------------------------------------------------------ model

    private struct Point
    {
        public Vector3 Position, Normal;
        public Vector2 Uv;
        public float Wing; // signed x of a wing point, moved by the sparrow's wing bones; 0 = the body
    }

    private sealed class Shape
    {
        public readonly List<Point> Points = new();
        public readonly List<ushort> Triangles = new();
    }

    /// <summary>The minion's model reshaped into the fairy, at this size (1 = about the sparrow's wingspan).</summary>
    public static byte[]? BuildModel(byte[] original, float size, bool glow = false)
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

            var shape = Fairy(lod, glow);
            var first = (int)U32(span, submeshes + 16 * firstSub);
            var room = (int)U32(span, submeshes + 16 * firstSub + 4);
            if (shape.Points.Count > vertices || shape.Triangles.Count > room)
                return null;

            for (var v = 0; v < vertices; v++)
            {
                var point = v < shape.Points.Count ? shape.Points[v] : new Point { Position = Centre, Normal = Vector3.UnitZ };
                var donor = body;
                var skin = BodySkin;
                if (point.Wing != 0f)
                {
                    // The wing's far end names the two bones: mostly the outer one, a little the inner one.
                    donor = wings.Where(o => o.Position.X * point.Wing > 0f).OrderByDescending(o => MathF.Abs(o.Position.X)).First();
                    skin = WingSkin(donor.Skin, MathF.Abs(point.Wing));
                }

                var position = Centre + (point.Position - Centre) * size;
                Half4(span, At(0, v), position.X, position.Y, position.Z, 1f);
                skin.AsSpan(0, 4).CopyTo(span[At(1, v)..]);
                skin.AsSpan(4, 4).CopyTo(span[At(2, v)..]);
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

    /// <summary>
    /// The outline of the four wings in the 2D fairy's first frame, as columns of (x, top, bottom), in fractions of the
    /// picture. The model is cut to this shape, so it never depends on the game showing see-through textures.
    /// </summary>
    private static readonly Vector3[][] Outlines =
    {
        // left upper wing
        new[] { new Vector3(0.4658f, 0.5098f, 0.5332f), new Vector3(0.4424f, 0.4688f, 0.5605f), new Vector3(0.4189f, 0.4102f, 0.5957f), new Vector3(0.3955f, 0.3711f, 0.5762f), new Vector3(0.3721f, 0.3379f, 0.5723f), new Vector3(0.3486f, 0.3105f, 0.5664f), new Vector3(0.3252f, 0.2852f, 0.5801f), new Vector3(0.3018f, 0.2617f, 0.5742f), new Vector3(0.2783f, 0.2383f, 0.5645f), new Vector3(0.2549f, 0.2227f, 0.5547f), new Vector3(0.2314f, 0.2012f, 0.543f), new Vector3(0.208f, 0.1875f, 0.5293f), new Vector3(0.1846f, 0.1699f, 0.5098f), new Vector3(0.1611f, 0.1562f, 0.4844f), new Vector3(0.1377f, 0.1445f, 0.4453f), new Vector3(0.1143f, 0.1328f, 0.4023f), new Vector3(0.0908f, 0.123f, 0.3164f), new Vector3(0.0674f, 0.1172f, 0.2227f), new Vector3(0.0439f, 0.1395f, 0.1515f) },
        // left lower wing
        new[] { new Vector3(0.4482f, 0.668f, 0.7051f), new Vector3(0.4329f, 0.6484f, 0.7148f), new Vector3(0.4176f, 0.5781f, 0.7344f), new Vector3(0.4023f, 0.5742f, 0.7422f), new Vector3(0.387f, 0.5723f, 0.7422f), new Vector3(0.3717f, 0.5684f, 0.748f), new Vector3(0.3564f, 0.5645f, 0.7559f), new Vector3(0.3411f, 0.5625f, 0.7617f), new Vector3(0.3258f, 0.5605f, 0.7695f), new Vector3(0.3105f, 0.5977f, 0.7812f), new Vector3(0.2952f, 0.5996f, 0.791f), new Vector3(0.2799f, 0.6035f, 0.8086f), new Vector3(0.2646f, 0.6113f, 0.8281f), new Vector3(0.2493f, 0.6172f, 0.8574f), new Vector3(0.234f, 0.627f, 0.8594f), new Vector3(0.2188f, 0.6387f, 0.8555f), new Vector3(0.2035f, 0.6543f, 0.8398f), new Vector3(0.1882f, 0.6719f, 0.8223f), new Vector3(0.1729f, 0.7391f, 0.7511f) },
        // right upper wing
        new[] { new Vector3(0.5225f, 0.5195f, 0.5293f), new Vector3(0.546f, 0.5117f, 0.5469f), new Vector3(0.5696f, 0.4355f, 0.5801f), new Vector3(0.5931f, 0.3867f, 0.5781f), new Vector3(0.6166f, 0.3496f, 0.5742f), new Vector3(0.6402f, 0.3203f, 0.5684f), new Vector3(0.6637f, 0.2891f, 0.5742f), new Vector3(0.6873f, 0.2617f, 0.5723f), new Vector3(0.7108f, 0.2422f, 0.5605f), new Vector3(0.7344f, 0.2227f, 0.5508f), new Vector3(0.7579f, 0.2031f, 0.5391f), new Vector3(0.7815f, 0.1875f, 0.5254f), new Vector3(0.805f, 0.1719f, 0.5059f), new Vector3(0.8286f, 0.1582f, 0.4824f), new Vector3(0.8521f, 0.1465f, 0.4551f), new Vector3(0.8757f, 0.1367f, 0.4062f), new Vector3(0.8992f, 0.125f, 0.3223f), new Vector3(0.9227f, 0.123f, 0.2656f), new Vector3(0.9463f, 0.1443f, 0.1563f) },
        // right lower wing
        new[] { new Vector3(0.5596f, 0.6582f, 0.6875f), new Vector3(0.5747f, 0.6289f, 0.7129f), new Vector3(0.5897f, 0.5762f, 0.7207f), new Vector3(0.6048f, 0.5723f, 0.7324f), new Vector3(0.6199f, 0.5703f, 0.7402f), new Vector3(0.635f, 0.5664f, 0.748f), new Vector3(0.6501f, 0.5645f, 0.7539f), new Vector3(0.6651f, 0.5605f, 0.7598f), new Vector3(0.6802f, 0.5918f, 0.7676f), new Vector3(0.6953f, 0.5918f, 0.7793f), new Vector3(0.7104f, 0.5977f, 0.7891f), new Vector3(0.7255f, 0.6016f, 0.8008f), new Vector3(0.7406f, 0.6074f, 0.8184f), new Vector3(0.7556f, 0.6152f, 0.8477f), new Vector3(0.7707f, 0.623f, 0.8535f), new Vector3(0.7858f, 0.6309f, 0.8535f), new Vector3(0.8009f, 0.6445f, 0.8398f), new Vector3(0.816f, 0.6621f, 0.8242f), new Vector3(0.8311f, 0.7343f, 0.7463f) },
    };

    private static Vector2 Atlas(float x, float y) => new(x / AtlasWidth, y / AtlasHeight);

    private static Shape Fairy(int lod, bool glow)
    {
        var shape = new Shape();
        var (rings, segments, step, middle) = lod switch { 0 => (8, 10, 1, true), 1 => (5, 8, 2, true), _ => (3, 5, 3, false) };
        foreach (var outline in Outlines)
            Wing(shape, outline, step, middle);

        Sphere(shape, rings, segments, glow ? LitBodyRadius : BodyRadius);
        if (lod < 2 && !glow)
        {
            // The cross-shaped sparkle of the 2D fairy, also seen from the side.
            var half = Sprite * 0.2f;
            Spike(shape, Vector3.UnitX, Vector3.UnitY, half, 0.0035f);
            Spike(shape, Vector3.UnitY, -Vector3.UnitX, half, 0.0035f);
            Spike(shape, Vector3.UnitZ, Vector3.UnitY, half * 0.6f, 0.0035f);
            Spike(shape, Vector3.UnitY, -Vector3.UnitZ, half, 0.0035f);
        }

        return shape;
    }

    /// <summary>One wing as a flat strip between its top and bottom edges; its outer part follows the sparrow's wing bones.</summary>
    private static void Wing(Shape shape, Vector3[] outline, int step, bool middle)
    {
        var columns = (outline.Length - 1) / step;
        var rows = middle ? 2 : 1;
        var leftward = outline[^1].X < outline[0].X; // listed from the body outwards: turn it to read left to right
        Grid(shape, columns, rows, Vector3.UnitZ, (s, t) =>
        {
            var i = (int)MathF.Round((leftward ? 1f - s : s) * columns) * step;
            var point = outline[i];
            var v = point.Y + (point.Z - point.Y) * t;
            var x = (point.X - 0.5f) * Sprite;
            var y = Centre.Y - (v - 0.5f - OrbOffset) * Sprite;
            var wing = MathF.Abs(x) < 0.025f ? 0f : x;
            return (new Vector3(x, y, Centre.Z - 0.004f), Atlas(point.X * 512f, v * 512f), wing);
        });
    }

    // All on the model's first bone, "j_sebo": it sits on "n_hara" and only turns, so the ball and the magic effect
    // move as one. (Borrowing the nearest vertex had put the ball on a wing bone.)
    private static readonly byte[] BodySkin = { 255, 0, 0, 0, 0, 0, 0, 0 };

    /// <summary>
    /// Weights (4 bytes) then bone numbers (4 bytes): the inner half follows the inner wing bone and passes smoothly to
    /// the outer one, so the wing keeps its shape while it beats.
    /// </summary>
    private static byte[] WingSkin(byte[] tip, float x)
    {
        var order = Enumerable.Range(0, 4).OrderByDescending(i => tip[i]).ToArray();
        byte outer = tip[4 + order[0]], inner = tip[4 + order[1]];
        var t = Math.Clamp((x - 0.06f) / 0.05f, 0f, 1f);
        var share = (byte)MathF.Round(255f * t * t * (3f - 2f * t));
        return new byte[] { (byte)(255 - share), share, 0, 0, inner, outer, 0, 0 };
    }

    /// <summary>A thin diamond seen from both sides.</summary>
    private static void Spike(Shape shape, Vector3 along, Vector3 across, float half, float width)
    {
        var corners = new[] { Centre + along * half, Centre + across * width, Centre - along * half, Centre - across * width };
        foreach (var face in new[] { 1f, -1f })
        {
            var start = shape.Points.Count;
            foreach (var corner in corners)
                shape.Points.Add(new Point { Position = corner, Normal = Vector3.Cross(along, across) * face, Uv = Atlas(896f, 384f) });

            var (b, d) = face > 0f ? (1, 3) : (3, 1);
            Triangle(shape, start, start + b, start + 2);
            Triangle(shape, start, start + 2, start + d);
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

    private static void Sphere(Shape shape, int rings, int segments, float radius)
    {
        var start = shape.Points.Count;
        for (var r = 0; r <= rings; r++)
        {
            var lat = MathF.PI * r / rings;
            for (var s = 0; s <= segments; s++)
            {
                var lon = MathF.Tau * s / segments;
                var n = new Vector3(MathF.Sin(lat) * MathF.Cos(lon), MathF.Cos(lat), MathF.Sin(lat) * MathF.Sin(lon));
                shape.Points.Add(new Point { Position = Centre + n * radius, Normal = n, Uv = Atlas(896f, 384f) });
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

    /// <summary>
    /// The sparrow's material, painted white (the colours are in the texture). The first colour row is the soft light of
    /// her centre; every other row barely glows. The id texture blends between the two.
    /// </summary>
    public static byte[]? BuildMaterial(byte[] original, Vector3 color)
    {
        if (original.Length < 16 || BinaryPrimitives.ReadUInt16LittleEndian(original.AsSpan(6)) != 2048)
            return null;

        var data = (byte[])original.Clone();
        var table = 16 + 4 * (data[12] + data[13] + data[14]) + BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(8)) + data[15];
        if (table + 2048 > data.Length)
            return null;

        for (var row = 0; row < 32; row++)
        {
            var at = table + row * 64;
            Colour(data, at, Vector3.One);       // diffuse
            Colour(data, at + 8, Vector3.Zero);  // no shine
            var glow = row == 0 ? Vector3.Lerp(color, Vector3.One, 0.2f) * 0.8f : color * 0.12f;
            Colour(data, at + 16, glow);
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
    public static (byte[] Diffuse, byte[] Normal, byte[] Mask, byte[] Id)? BuildTextures(byte[] atlas, Vector3 tint)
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
        var membrane = new Vector3(62f, 92f, 128f) * tint; // what shows between the veins, where 2D is see-through
        var diffuse = Texture(AtlasWidth, AtlasHeight, (x, y) =>
        {
            if (x >= 512)
                return ((byte)(255f * core.X), (byte)(255f * core.Y), (byte)(255f * core.Z));

            var at = (y * AtlasWidth + x) * 4;
            var alpha = rgba[at + 3] / 255f;
            var color = Vector3.Lerp(membrane, new Vector3(rgba[at], rgba[at + 1], rgba[at + 2]) * tint, alpha);
            color = Vector3.Lerp(color, core * 255f, Light(x, y) * 0.6f); // the light washes out the detail around it
            return ((byte)color.X, (byte)color.Y, (byte)color.Z);
        });

        var flat = Texture(4, 4, (_, _) => (128, 128, 255)); // flat, and fully opaque
        // In the normal map blue is opacity: only the veins and rims of the picture stay, the rest is cut away, so the
        // wings are lines with see-through gaps, as in 2D. The right half (her orb and sparkle) stays whole.
        var normal = Texture(AtlasWidth, AtlasHeight, (x, y) =>
            ((byte)128, (byte)128, (byte)(x >= 512 || rgba[(y * AtlasWidth + x) * 4 + 3] >= VeinAlpha ? 255 : 0)));
        // Red picks the pair of colour rows (always the first); green blends from the dim row (0) to the light (255).
        var id = Texture(AtlasWidth, AtlasHeight, (x, y) => ((byte)0, (byte)(x >= 512 ? 255 : 255f * Light(x, y)), (byte)0));
        return (diffuse, normal, flat, id);
    }

    /// <summary>How much of the central light reaches this point of the wings' picture: 1 at the orb, fading outwards.</summary>
    private static float Light(int x, int y)
    {
        var d = new Vector2(x / 512f - 0.5f, y / 512f - (0.5f + OrbOffset)).Length() / 0.14f;
        return MathF.Exp(-d * d);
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

    /// <summary>Makes all the sparrow's animations play one of them (1 to 3), chosen for the body's movement.</summary>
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

    /// <summary>
    /// The sparrow's shoulder animation made to fly: its own timing and events, with the movement of the flying
    /// animation (the first one in that file) instead of the pecking.
    /// </summary>
    public static byte[]? FlyInstead(byte[] perch, byte[] flight)
    {
        if (perch.Length < 26 || flight.Length < 26 || U32(perch, 0) != 0x20706170 || U32(flight, 0) != 0x20706170)
            return null;

        int count = U16(perch, 8), flights = U16(flight, 8);
        int info = (int)U32(perch, 14), havok = (int)U32(perch, 18), footer = (int)U32(perch, 22);
        int flightInfo = (int)U32(flight, 14), from = (int)U32(flight, 18), to = (int)U32(flight, 22);
        if (count == 0 || flights == 0 || info + 40 * count > havok || havok > footer || footer > perch.Length
            || from >= to || to > flight.Length || flightInfo + 40 > from)
            return null;

        var newFooter = havok + (to - from + 3) / 4 * 4;
        var data = new byte[newFooter + perch.Length - footer];
        perch.AsSpan(0, havok).CopyTo(data);
        flight.AsSpan(from, to - from).CopyTo(data.AsSpan(havok));
        perch.AsSpan(footer).CopyTo(data.AsSpan(newFooter));
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(22), (uint)newFooter);
        var index = U16(flight, flightInfo + 34);
        for (var i = 0; i < count; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(info + 40 * i + 34), index);
        return data;
    }

    /// <summary>The animations the minion plays while it rests on your shoulder.</summary>
    public static readonly string[] PerchPaths =
    {
        Root + "animation/a0001/bt_common/idle_sp/normal_idle_sp_1.pap",
        Root + "animation/a0001/bt_common/idle_sp/normal_idle_sp_2.pap",
    };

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
