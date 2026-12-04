using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using static FoliaMachiAssets.SurfaceAtlas;

namespace FoliaMachiAssets;

internal sealed partial class TownPacker(TownScene scene)
{
    private readonly TownColors _colors = TownColors.For(scene.Id);
    private readonly List<TownDraw> _static = [];
    private readonly List<TownActor> _actors = [];
    private readonly List<string> _textures = [];

    internal byte[] Pack()
    {
        Collect(scene.Root, Matrix4x4.Identity, null);
        _actors.RemoveAll(actor => actor.Draws.Count == 0);
        List<SceneLight> lights = CollectLights();
        TransferFixtures(lights);
        var signs = new TownSignAtlas(scene, _textures, _colors.Saturation);
        return Write(signs, lights);
    }

    private void Collect(TownNode node, Matrix4x4 parent, TownActor? actor)
    {
        if ((!node.Visible && actor?.Kind != 5) || node.Name is "Steam" or "LightCones" or "ReflectionWindow" or "Hologram/beam" or "HeadlightPool" or "TaxiLamp" ||
            node.Name.StartsWith("Pool/", StringComparison.Ordinal) || (scene.Id == "kowloon" && node.Name is "Bar/ticker" or "TickerBox"))
            return;
        Matrix4x4 world = node.Local * parent;
        if (actor is null)
        {
            int id = node.Name switch
            {
                "Door/left" => 1,
                "Door/right" => 2,
                "Fan" => 3,
                "Traffic" => 5,
                "Hologram/panel" => 6,
                _ when IsBanner(node.Name) => 4,
                _ => 0,
            };
            if (id != 0)
            {
                Vector3 axis = Vector3.Normalize(new(world.M31, world.M32, world.M33));
                actor = new(id, world.Translation, axis, []);
                _actors.Add(actor);
            }
        }
        if (node.Geometry is { Positions.Length: > 0, Normals.Length: > 0 } mesh && node.Material is { AlphaMap: false } material &&
            node.Type is "Mesh" or "InstancedMesh")
            CollectMesh(node, mesh, material, world, actor);
        foreach (TownNode child in node.Children)
            Collect(child, world, actor);
    }

    private static bool IsBanner(string name)
    {
        if (!name.StartsWith("Nobori", StringComparison.Ordinal) || name.Length == 6)
            return false;
        foreach (char character in name.AsSpan(6))
            if (!char.IsAsciiDigit(character))
                return false;
        return true;
    }

    private void CollectMesh(TownNode node, TownGeometry mesh, TownMaterial material, Matrix4x4 world, TownActor? actor)
    {
        string role = material.Name[(material.Name.LastIndexOf(':') + 1)..];
        string? alternative = node.Name == "Motel/vacancy" ? scene.Signs.String("vacancy") : null;
        byte kind = material.Kind;
        if (material.Emission is not null)
            kind = 11;
        else if (node.Name == "Motel/bulbs")
            kind = 12;
        else if (material.Name == "machi:lyricScreen")
            kind = 2;
        else if (material.Name == "machi:led")
            kind = 6;
        else if (node.Name == "Hologram/panel")
            kind = 8;
        else if (material.Texture is not null)
            kind = alternative is null ? (byte)5 : (byte)10;
        else if (role == "glass")
        {
            kind = 1;
            if (mesh.PlaneSize is { } plane)
                mesh = TownPrimitives.Box(plane.X, plane.Y, 0.016);
        }
        else if (scene.Roads.Contains(node.Id))
            kind = 4;
        else if (scene.Lots.Contains(node.Id))
            kind = 9;
        else if (material.Name.StartsWith("machi:glow:", StringComparison.Ordinal) || node.Name is "Headlight" or "Taillight")
            kind = 3;
        else if (kind == 0 && material.Name.StartsWith("machi:", StringComparison.Ordinal))
            kind = role switch
            {
                "wallA" or "wallB" or "wallC" or "wallD" or "wallE" or "wall" => 14,
                "slab" or "concrete" or "curb" or "apron" or "interiorWall" => 15,
                "roof" => 16,
                _ => 0,
            };
        if (material.Shader && kind == 0)
            return;

        int count = node.Instances is null ? 1 : node.InstanceCount;
        if (count <= 0)
            return;
        if (material.Texture is not null)
            _textures.Add(material.Texture);
        if (alternative is not null)
            _textures.Add(alternative);
        byte surface = Surface(material);
        Vector3 baseColor = material.Color;
        if (kind == 12)
            baseColor = scene.StreetLight;
        else if (kind == 3 && _colors.Glow.TryGetValue(role, out var glow))
            baseColor = TownColors.LinearRgb(glow.Hex) * (float)glow.Gain;
        else if (material.Name.StartsWith(scene.Id + ":", StringComparison.Ordinal) && _colors.Paint.TryGetValue(role, out int hex))
            baseColor = TownColors.LinearRgb(hex);
        Vector2? cells = kind switch
        {
            2 => material.Cells,
            6 => material.Cells ?? new((float)Math.Floor(material.Dots * material.Aspect), (float)material.Dots),
            _ => null,
        };
        for (int i = 0; i < count; i++)
        {
            Matrix4x4 transform = node.Instances is null ? world : node.Instances[i] * world;
            if (actor?.Kind == 5)
                transform.M42 -= 30;
            Vector3 color = node.InstanceColors is null ? baseColor : baseColor * node.InstanceColors[i];
            double gain = kind switch
            {
                3 => Math.Max(1, Math.Max(color.X, Math.Max(color.Y, color.Z))),
                5 or 10 => material.Basic ? color.X : 0,
                _ => 1,
            };
            color = kind switch
            {
                3 => color / (float)gain,
                5 or 10 => new(0.03f, 0.035f, 0.05f),
                2 => TownColors.LinearRgb(0x1e1822),
                6 => TownColors.LinearRgb(0x201c1a),
                8 => TownColors.LinearRgb(0x79d9e8),
                _ => color,
            };
            (actor?.Draws ?? _static).Add(new(node.Name, material.Name, mesh, transform, kind, gain, color, material.Texture, alternative,
                cells, surface, material.Emission, kind == 12 ? i % 4 : 0));
        }
    }

    private static byte Surface(TownMaterial material)
    {
        (double roughness, double metalness) = (material.Roughness ?? 0.72, material.Metalness ?? 0);
        if (material.Roughness is null)
            (roughness, metalness) = material.Gloss switch
            {
                "paint" => (0.29, 0),
                "glass" => (0.18, 0),
                "ground" => (0.75, 0),
                "metal" => (0.35, 0.66),
                "chrome" => (0.16, 0.94),
                _ => (0.72, 0),
            };
        return (byte)(Round(15 * Clamp(roughness)) << 4 | Round(15 * Clamp(metalness)));
    }

    private List<SceneLight> CollectLights()
    {
        var result = new List<SceneLight>();
        foreach (TownNode node in scene.Root.Descendants())
        {
            if (node.Light is not { } light)
                continue;
            Vector3 position = node.World.Translation;
            Vector3 direction = light.Target is { } target ? Vector3.Normalize(target - position) : -Vector3.UnitY;
            result.Add(new(node.Name, position, direction, light.Color, light.Intensity, light.Distance, light.Inner, light.Outer));
        }
        return result;
    }

    private byte[] Write(TownSignAtlas signs, List<SceneLight> lights)
    {
        var vertexLookup = new Dictionary<PackedTownVertex, int>();
        var vertices = new List<PackedTownVertex>();
        var indices = new List<int>();
        int staticIndices = _static.Sum(draw => draw.Geometry.Indices.Length);
        MachiFile.ValidateTriangleCount(staticIndices + _actors.Sum(actor => actor.IndexCount));
        AddDraws(_static);
        foreach (TownActor actor in _actors)
            AddDraws(actor.Draws);

        using var data = new MemoryStream();
        using var output = new BinaryWriter(data);
        JsonElement view = scene.Framing.GetProperty("view");
        JsonElement points = scene.Framing.GetProperty("points");
        output.Write(MachiFile.Magic);
        output.Write(vertices.Count);
        output.Write(indices.Count);
        output.Write(signs.Image.Width);
        output.Write(signs.Image.Height);
        output.Write(points.GetArrayLength());
        output.Write(view.GetProperty("azimuth").GetSingle());
        output.Write(view.GetProperty("elevation").GetSingle());
        output.Write((float)(view.GetProperty("zoom").GetDouble() * (scene.Id == "station" ? 0.77 : 0.82)));
        output.Write(14f);
        output.Write(_actors.Count);
        output.Write(staticIndices);
        output.Write(lights.Count);
        foreach (JsonElement point in points.EnumerateArray())
            WriteVector(output, point.Vector());
        int firstIndex = staticIndices;
        foreach (TownActor actor in _actors)
        {
            output.Write(actor.Kind);
            output.Write(firstIndex);
            output.Write(actor.IndexCount);
            WriteVector(output, actor.Pivot);
            WriteVector(output, actor.Axis);
            firstIndex += actor.IndexCount;
        }
        foreach (SceneLight light in lights)
        {
            WriteVector(output, light.Position);
            WriteVector(output, light.Direction);
            WriteVector(output, _colors.Lights.TryGetValue(light.Name, out var tint) ? TownColors.Tint(light.Color, tint) : light.Color);
            output.Write((float)light.Intensity);
            output.Write((float)light.Distance);
            output.Write((float)light.Inner);
            output.Write((float)light.Outer);
        }
        output.Write(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(vertices)));
        output.Write(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(indices)));
        output.Write(signs.Image.Pixels);
        return data.ToArray();

        void AddDraws(List<TownDraw> draws)
        {
            foreach (TownDraw draw in draws)
            {
                TownGeometry mesh = draw.Geometry;
                var remap = new int[mesh.Positions.Length];
                if (!Matrix4x4.Invert(draw.Transform, out Matrix4x4 inverse))
                    throw new InvalidDataException($"Cannot transform Machi normals of {draw.Name}.");
                Matrix4x4 normalMatrix = Matrix4x4.Transpose(inverse);
                for (int i = 0; i < remap.Length; i++)
                {
                    PackedTownVertex vertex = PackVertex(draw, i, normalMatrix, signs);
                    if (!vertexLookup.TryGetValue(vertex, out int index))
                    {
                        index = vertices.Count;
                        vertexLookup.Add(vertex, index);
                        vertices.Add(vertex);
                    }
                    remap[i] = index;
                }
                bool mirrored = draw.Transform.GetDeterminant() < 0;
                for (int i = 0; i < mesh.Indices.Length; i += 3)
                {
                    indices.Add(remap[mesh.Indices[i]]);
                    indices.Add(remap[mesh.Indices[i + (mirrored ? 2 : 1)]]);
                    indices.Add(remap[mesh.Indices[i + (mirrored ? 1 : 2)]]);
                }
            }
        }
    }

    private static PackedTownVertex PackVertex(TownDraw draw, int i, Matrix4x4 normalMatrix, TownSignAtlas signs)
    {
        TownGeometry mesh = draw.Geometry;
        Vector3 point = Vector3.Transform(mesh.Positions[i], draw.Transform);
        Vector3 normal = Vector3.TransformNormal(mesh.Normals[i], normalMatrix);
        if (normal != Vector3.Zero)
            normal = Vector3.Normalize(normal);
        Vector2 uv = mesh.Uvs is not null && (draw.Texture is not null || draw.Kind is 2 or 6 or 8) ? mesh.Uvs[i] : Vector2.Zero;
        double u = uv.X;
        double v = uv.Y;
        double overlayU = draw.Cells?.X / 1024.0 ?? -1;
        double overlayV = draw.Cells?.Y / 1024.0 ?? -1;
        byte kind = draw.Kind;
        if (draw.Texture is not null)
        {
            (u, v, overlayU, overlayV, bool overlay) = signs.Apply(draw.Name, draw.Texture, draw.Alternative, u, v, overlayU, overlayV);
            if (overlay)
                kind = 7;
        }
        else
        {
            v = kind switch
            {
                2 => (0.5 + (1 - v) * 319) / 560,
                6 => (320.5 + (1 - v) * 79) / 560,
                8 => (480.5 + (1 - v) * 79) / 560,
                _ => 1 - v,
            };
        }
        Vector3 color = mesh.Colors is null ? draw.Color : draw.Color * mesh.Colors[i];
        ushort firstU = Unorm(u);
        ushort firstV = Unorm(v);
        ushort secondU = Unorm(overlayU * 0.25 + 0.5);
        if (draw.Emission is { } emission)
        {
            firstU = BitConverter.HalfToUInt16Bits((Half)emission.X);
            firstV = BitConverter.HalfToUInt16Bits((Half)emission.Y);
            secondU = BitConverter.HalfToUInt16Bits((Half)emission.Z);
        }
        if (kind == 12)
            firstU = (ushort)draw.BulbPhase;
        return new(BitConverter.SingleToUInt32Bits(point.X), BitConverter.SingleToUInt32Bits(point.Y), BitConverter.SingleToUInt32Bits(point.Z),
            Pair(Snorm(normal.X), Snorm(normal.Y)), Pair(Snorm(normal.Z), firstU), Pair(firstV, (ushort)(kind | Math.Min(255, Round(draw.Gain * 16)) << 8)),
            (uint)(SrgbByte(color.X) | SrgbByte(color.Y) << 8 | SrgbByte(color.Z) << 16 | draw.Surface << 24), Pair(secondU, Unorm(overlayV * 0.25 + 0.5)));
    }

    private static ushort Unorm(double value) => (ushort)Round(65535 * Clamp(value));

    private static ushort Snorm(double value) => unchecked((ushort)Round(32767 * value));

    private static uint Pair(ushort low, ushort high) => low | (uint)high << 16;

    private static void WriteVector(BinaryWriter output, Vector3 vector)
    {
        output.Write(vector.X);
        output.Write(vector.Y);
        output.Write(vector.Z);
    }

    private sealed record TownDraw(string Name, string MaterialName, TownGeometry Geometry, Matrix4x4 Transform, byte Kind, double Gain, Vector3 Color,
        string? Texture, string? Alternative, Vector2? Cells, byte Surface, Vector3? Emission, int BulbPhase);

    private sealed record TownActor(int Kind, Vector3 Pivot, Vector3 Axis, List<TownDraw> Draws)
    {
        internal int IndexCount => Draws.Sum(draw => draw.Geometry.Indices.Length);
    }

    private sealed record SceneLight(string Name, Vector3 Position, Vector3 Direction, Vector3 Color, double Intensity, double Distance, double Inner, double Outer);

    private readonly record struct PackedTownVertex(uint X, uint Y, uint Z, uint NormalXy, uint NormalZu, uint VKindGain, uint Color, uint Overlay);
}
