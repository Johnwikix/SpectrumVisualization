using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace FoliaMachiAssets;

internal sealed class TownScene
{
    internal string Id { get; }
    internal TownNode Root { get; }
    internal JsonElement Framing { get; }
    internal JsonElement Weather { get; }
    internal JsonElement Signs { get; }
    internal HashSet<string> Roads { get; }
    internal HashSet<string> Lots { get; }
    internal Dictionary<string, TownTexture> Textures { get; }
    internal Dictionary<string, TownMaterial> NamedMaterials { get; }
    internal Vector3[] Products { get; }
    internal Vector3 StreetLight { get; }

    internal TownScene(string id, JsonElement data)
    {
        Id = id;
        Framing = data.GetProperty("framing");
        Weather = data.GetProperty("weather");
        Signs = data.GetProperty("signs");
        Roads = StringSet(data.GetProperty("road"));
        Lots = StringSet(data.GetProperty("lot"));
        Products = data.GetProperty("products").EnumerateArray()
            .Select(value => TownColors.LinearRgb(Convert.ToInt32(value.GetString()![1..], 16))).ToArray();
        StreetLight = data.GetProperty("streetLight").Vector();
        Textures = data.GetProperty("textures").EnumerateObject().ToDictionary(property => property.Name,
            property => TownTexture.Read(property.Value), StringComparer.Ordinal);
        var materials = data.GetProperty("materials").EnumerateObject().ToDictionary(property => property.Name,
            property => TownMaterial.Read(property.Value), StringComparer.Ordinal);
        var geometry = data.GetProperty("geometries").EnumerateObject().ToDictionary(property => property.Name,
            property => TownGeometry.Read(property.Value), StringComparer.Ordinal);
        NamedMaterials = data.GetProperty("namedMaterials").EnumerateObject().Where(property => property.Value.ValueKind == JsonValueKind.String)
            .ToDictionary(property => property.Name, property => materials[property.Value.GetString()!], StringComparer.Ordinal);
        JsonElement root = data.GetProperty("root");
        Root = data.TryGetProperty("nodes", out JsonElement nodes)
            ? TownNode.ReadTree(root.GetString()!, nodes, materials, geometry)
            : TownNode.ReadTree(root, materials, geometry);
    }

    private static HashSet<string> StringSet(JsonElement array) => array.EnumerateArray().Select(value => value.GetString()!).ToHashSet(StringComparer.Ordinal);
}

internal sealed class TownNode(string name, string type)
{
    internal string Name { get; set; } = name;
    internal string Type { get; } = type;
    internal string Id { get; init; } = "";
    internal Matrix4x4 Local { get; set; } = Matrix4x4.Identity;
    internal Matrix4x4 World => Parent is null ? Local : Local * Parent.World;
    internal TownGeometry? Geometry { get; set; }
    internal TownMaterial? Material { get; set; }
    internal TownLight? Light { get; init; }
    internal Matrix4x4[]? Instances { get; init; }
    internal Vector3[]? InstanceColors { get; init; }
    internal int InstanceCount { get; init; }
    internal bool Visible { get; init; } = true;
    internal TownNode? Parent { get; private set; }
    internal List<TownNode> Children { get; } = [];

    internal IEnumerable<TownNode> Descendants()
    {
        yield return this;
        foreach (TownNode child in Children)
        foreach (TownNode node in child.Descendants())
            yield return node;
    }

    internal TownNode Require(string name) => Descendants().FirstOrDefault(node => node.Name == name)
        ?? throw new InvalidDataException($"Cannot find Machi node {name} under {Name}.");

    internal TownNode RequireChild(string name) => Children.FirstOrDefault(node => node.Name == name)
        ?? throw new InvalidDataException($"Cannot find Machi part {Name}/{name}.");

    internal void Add(TownNode node)
    {
        node.Remove();
        Children.Add(node);
        node.Parent = this;
    }

    internal void Remove()
    {
        Parent?.Children.Remove(this);
        Parent = null;
    }

    internal void Keep(params string[] names)
    {
        foreach (TownNode node in Children.Where(child => !names.Contains(child.Name)).ToArray())
            node.Remove();
    }

    internal (Vector3 Min, Vector3 Max) Bounds(bool local = false)
    {
        Vector3 min = new(float.PositiveInfinity);
        Vector3 max = new(float.NegativeInfinity);
        Matrix4x4 inverse = Matrix4x4.Identity;
        if (local && Parent is not null && !Matrix4x4.Invert(Parent.World, out inverse))
            throw new InvalidDataException($"Cannot invert parent transform of {Name}.");
        foreach (TownNode node in Descendants())
        {
            if (node.Geometry is null)
                continue;
            Matrix4x4 world = node.World * inverse;
            foreach (Vector3 point in node.Geometry.Positions)
            {
                Vector3 transformed = Vector3.Transform(point, world);
                min = Vector3.Min(min, transformed);
                max = Vector3.Max(max, transformed);
            }
        }
        if (!float.IsFinite(min.X))
            throw new InvalidDataException($"Cannot measure a node without a mesh: {Name}.");
        return (min, max);
    }

    internal static TownNode ReadTree(string rootId, JsonElement nodes, Dictionary<string, TownMaterial> materials,
        Dictionary<string, TownGeometry> geometries)
    {
        var seen = new Dictionary<string, TownNode>(StringComparer.Ordinal);
        foreach (JsonElement item in nodes.EnumerateArray())
        {
            TownNode node = ReadNode(item, materials, geometries);
            string? parent = item.String("parent");
            if (parent is not null)
            {
                if (!seen.TryGetValue(parent, out TownNode? group))
                    throw new InvalidDataException($"Missing upstream parent {parent} for {node.Name}.");
                group.Add(node);
            }
            else if (node.Id != rootId)
                throw new InvalidDataException($"Unexpected upstream root {node.Name}.");
            seen.Add(node.Id, node);
        }
        return seen.TryGetValue(rootId, out TownNode? root) ? root : throw new InvalidDataException("The upstream scene has no root.");
    }

    internal static TownNode ReadTree(JsonElement node, Dictionary<string, TownMaterial> materials, Dictionary<string, TownGeometry> geometries)
    {
        TownNode result = ReadNode(node, materials, geometries);
        foreach (JsonElement child in node.GetProperty("children").EnumerateArray())
            result.Add(ReadTree(child, materials, geometries));
        return result;
    }

    private static TownNode ReadNode(JsonElement node, Dictionary<string, TownMaterial> materials, Dictionary<string, TownGeometry> geometries)
    {
        string? material = node.String("material");
        string? geometry = node.String("geometry");
        string type = node.String("type")!;
        var result = new TownNode(node.String("name")!, type)
        {
            Id = node.String("uuid")!,
            Local = node.GetProperty("matrix").Matrix(),
            Visible = node.GetProperty("visible").GetBoolean(),
            Geometry = geometry is null ? null : geometries[geometry],
            Material = material is null ? null : materials[material],
            Light = node.GetProperty("light") is { ValueKind: JsonValueKind.Object } source ? TownLight.Read(source, type == "SpotLight") : null,
            Instances = node.TryGetProperty("instances", out JsonElement instances) ? instances.Floats<Matrix4x4>() : null,
            InstanceColors = node.TryGetProperty("instanceColors", out JsonElement colors) ? colors.Floats<Vector3>() : null,
            InstanceCount = node.TryGetProperty("count", out JsonElement count) ? count.GetInt32() : 0,
        };
        return result;
    }
}

internal sealed record TownGeometry(Vector3[] Positions, Vector3[] Normals, Vector2[]? Uvs, Vector3[]? Colors, int[] Indices,
    Vector2? PlaneSize, double? Height)
{
    internal static TownGeometry Read(JsonElement data)
    {
        Vector3[] positions = data.GetProperty("position").Floats<Vector3>() ?? [];
        Vector3[] normals = data.GetProperty("normal").Floats<Vector3>() ?? [];
        Vector2[]? uv = data.GetProperty("uv").Floats<Vector2>();
        Vector3[]? colors = data.GetProperty("color").Floats<Vector3>();
        int[] indices = data.GetProperty("indices").Indices() ?? Enumerable.Range(0, positions.Length).ToArray();
        Vector2? plane = data.TryGetProperty("plane", out JsonElement size) ? size.Vector2() : null;
        double? height = data.TryGetProperty("height", out JsonElement dimension) ? dimension.GetDouble() : null;
        return new(positions, normals, uv, colors, indices, plane, height);
    }
}

internal sealed record TownMaterial(string Name, Vector3 Color, string? Texture, string? Gloss, double? Roughness, double? Metalness,
    bool Shader, bool Basic, bool AlphaMap, Vector2? Cells, double Dots, double Aspect, byte Kind = 0, Vector3? Emission = null)
{
    internal static TownMaterial Read(JsonElement value)
    {
        string name = value.String("name")!;
        return new(name, value.GetProperty("color").VectorOr(Vector3.One), value.String("texture"),
            UpstreamTown.MaterialGloss(name), value.Number("roughness"), value.Number("metalness"),
            value.Flag("shader"), value.Flag("basic"), value.Flag("alphaMap"), value.GetProperty("cells").Vector2OrNull(),
            value.Number("dots") ?? 0, value.Number("aspect") ?? 0);
    }
}

internal sealed record TownTexture(PixelAtlas Image, double[] Matrix, int WrapS, int WrapT, bool FlipY)
{
    internal static TownTexture Read(JsonElement value) => new(
        new PixelAtlas(value.GetProperty("width").GetInt32(), value.GetProperty("height").GetInt32(), value.GetProperty("rgba").GetBytesFromBase64()),
        value.GetProperty("matrix").EnumerateArray().Select(number => number.GetDouble()).ToArray(),
        value.GetProperty("wrapS").GetInt32(), value.GetProperty("wrapT").GetInt32(), value.GetProperty("flipY").GetBoolean());
}

internal sealed record TownLight(Vector3 Color, Vector3? Target, double Intensity, double Distance, double Inner, double Outer)
{
    internal static TownLight Read(JsonElement value, bool spot)
    {
        double angle = value.Number("angle") ?? 0;
        return new(value.GetProperty("color").Vector(), spot ? value.GetProperty("target").Vector() : null,
            value.Number("intensity") ?? 0, value.Number("distance") ?? 0,
            spot ? Math.Cos(angle * (1 - (value.Number("penumbra") ?? 0))) : 1, spot ? Math.Cos(angle) : -1);
    }
}

internal static class TownJson
{
    internal static string? String(this JsonElement value, string key) => value.TryGetProperty(key, out JsonElement result) &&
        result.ValueKind == JsonValueKind.String ? result.GetString() : null;

    internal static double? Number(this JsonElement value, string key) => value.TryGetProperty(key, out JsonElement result) &&
        result.ValueKind == JsonValueKind.Number ? result.GetDouble() : null;

    internal static bool Flag(this JsonElement value, string key) => value.TryGetProperty(key, out JsonElement result) && result.ValueKind == JsonValueKind.True;

    internal static Vector3 Vector(this JsonElement value) => value.ValueKind == JsonValueKind.Array
        ? new(value[0].GetSingle(), value[1].GetSingle(), value[2].GetSingle())
        : new(value.GetProperty("x").GetSingle(), value.GetProperty("y").GetSingle(), value.GetProperty("z").GetSingle());

    internal static Vector3 VectorOr(this JsonElement value, Vector3 defaultValue) => value.ValueKind == JsonValueKind.Null ? defaultValue : value.Vector();

    internal static Vector2 Vector2(this JsonElement value) => new(value[0].GetSingle(), value[1].GetSingle());

    internal static Vector2? Vector2OrNull(this JsonElement value) => value.ValueKind == JsonValueKind.Null ? null : value.Vector2();

    internal static Matrix4x4 Matrix(this JsonElement values) => new(values[0].GetSingle(), values[1].GetSingle(), values[2].GetSingle(), values[3].GetSingle(),
        values[4].GetSingle(), values[5].GetSingle(), values[6].GetSingle(), values[7].GetSingle(), values[8].GetSingle(), values[9].GetSingle(), values[10].GetSingle(),
        values[11].GetSingle(), values[12].GetSingle(), values[13].GetSingle(), values[14].GetSingle(), values[15].GetSingle());

    internal static T[]? Buffer<T>(this JsonElement value) where T : struct => value.ValueKind == JsonValueKind.Null ? null
        : MemoryMarshal.Cast<byte, T>(value.GetBytesFromBase64()).ToArray();
}
