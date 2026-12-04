using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Value = FoliaMachiAssets.TownDevTools.Value;

namespace FoliaMachiAssets;

internal sealed class TownBrowserCapture(TownDevTools browser)
{
    private readonly JsonObject _geometries = [];
    private readonly JsonObject _materials = [];
    private readonly JsonObject _textures = [];

    internal static JsonDocument Read(TownDevTools browser, string request)
    {
        using var definitions = JsonDocument.Parse(request);
        JsonElement settings = definitions.RootElement;
        Value source = default;
        var wait = Stopwatch.StartNew();
        while (!source.HasObject && wait.Elapsed < TimeSpan.FromSeconds(30))
        {
            source = browser.Evaluate("globalThis.spectrumMachiSource");
            if (!source.HasObject)
                Thread.Sleep(25);
        }
        if (!source.HasObject)
            throw new InvalidDataException("Chromium did not load the upstream Machi source module.");

        var towns = new JsonObject();
        foreach (JsonElement town in settings.GetProperty("scenes").EnumerateArray())
            towns.Add(town.GetProperty("id").GetString()!, new TownBrowserCapture(browser).Scene(source, settings, town));
        return JsonDocument.Parse(towns.ToJsonString(), new() { MaxDepth = 128 });
    }

    private JsonObject Scene(Value source, JsonElement settings, JsonElement town)
    {
        string id = town.GetProperty("id").GetString()!;
        JsonObject song = JsonNode.Parse(settings.GetProperty("song").GetRawText())!.AsObject();
        song["album"] = town.GetProperty("album").GetString();
        JsonNode theme = JsonNode.Parse(settings.GetProperty("theme").GetRawText())!;
        JsonNode font = JsonNode.Parse(settings.GetProperty("font").GetRawText())!;

        browser.Invoke(source, "function(seed) { Math.random = this.createVisualizerRng(seed); }",
            arguments: [TownDevTools.Argument(town.GetProperty("randomSeed").GetString())]);
        Value definition = browser.Invoke(source, "function(id) { return this.scenes[id]; }",
            arguments: [TownDevTools.Argument(id)]);
        Value palette = browser.Invoke(source, "function(theme, seed, definition) { return this.resolveMachiPalette(theme, seed, definition.resolveArt); }",
            arguments: [TownDevTools.Argument(theme), TownDevTools.Argument(song["seed"]), definition.Reference()]);
        Value blend = browser.Invoke(source, "function(palette) { return new this.MachiColorBlend(palette); }",
            arguments: [palette.Reference()]);
        Value materials = browser.Invoke(source, "function(blend, id) { return new this.MachiMaterials(blend, this.createMachiSnowUniforms(), id); }",
            arguments: [blend.Reference(), TownDevTools.Argument(id)]);
        Value scene = browser.Invoke(definition,
            "function(song, blend, materials) { return this.create({ song, blend, materials, geometryCache: new Map(), previewMode: false, invalidateShadows() {} }); }",
            arguments: [TownDevTools.Argument(song), blend.Reference(), materials.Reference()]);
        browser.Invoke(scene, "function(song, theme, palette, font) { this.setContent({ song, theme, palette, font, icons: [], fallbacks: [] }); }",
            arguments: [TownDevTools.Argument(song), TownDevTools.Argument(theme), palette.Reference(), TownDevTools.Argument(font)]);
        Dictionary<string, Value> sceneValues = browser.Properties(scene);
        Value signSource = sceneValues["signs"];
        if (town.TryGetProperty("pylon", out JsonElement pylon))
            browser.Invoke(signSource, "function(args) { this.paintPylon(...args); }",
                arguments: [TownDevTools.Argument(JsonNode.Parse(pylon.GetRawText()))]);
        Value root = sceneValues["root"];
        browser.Invoke(root, "function() { this.updateMatrixWorld(true); }");

        JsonObject named = ReadNamedMaterials(materials, town);
        (JsonArray nodes, string rootId) = ReadNodes(root);
        Dictionary<string, Value> surfaces = browser.Properties(sceneValues["surfaces"]);
        var result = new JsonObject
        {
            ["root"] = rootId,
            ["nodes"] = nodes,
            ["geometries"] = _geometries,
            ["materials"] = _materials,
            ["textures"] = _textures,
            ["namedMaterials"] = named,
            ["products"] = browser.Invoke(palette, "function() { return this.products; }", byValue: true).Read(),
            ["streetLight"] = browser.Invoke(blend, "function() { return [...this.get('streetLight')]; }", byValue: true).Read(),
            ["framing"] = Plain(sceneValues["framing"]),
            ["weather"] = Plain(sceneValues["weather"]),
            ["road"] = new JsonArray(ReadArray(surfaces["road"]).Select(item => browser.Properties(item)["uuid"].Read()).ToArray()),
            ["lot"] = new JsonArray(ReadArray(surfaces["lot"]).Select(item => browser.Properties(item)["uuid"].Read()).ToArray()),
            ["signs"] = ReadSigns(signSource),
        };
        browser.Invoke(scene, "function() { this.dispose(); }");
        return result;
    }

    private (JsonArray Nodes, string Root) ReadNodes(Value root)
    {
        var nodes = new JsonArray();
        var queue = new Stack<(Value Node, string? Parent)>();
        queue.Push((root, null));
        string? rootId = null;
        while (queue.TryPop(out var pending))
        {
            Dictionary<string, Value> node = browser.Properties(pending.Node);
            string id = node["uuid"].Text!;
            rootId ??= id;
            string type = node["type"].Text!;
            nodes.Add(new JsonObject
            {
                ["name"] = node["name"].Read(),
                ["type"] = type,
                ["visible"] = node["visible"].Read(),
                ["uuid"] = id,
                ["parent"] = pending.Parent,
                ["matrix"] = Matrix(node["matrix"]),
                ["geometry"] = Geometry(node.GetValueOrDefault("geometry")),
                ["material"] = Material(node.GetValueOrDefault("material")),
                ["instances"] = Attribute(node.GetValueOrDefault("instanceMatrix")),
                ["instanceColors"] = Attribute(node.GetValueOrDefault("instanceColor")),
                ["count"] = node.GetValueOrDefault("count").Read() ?? (JsonNode)0,
                ["light"] = type is "PointLight" or "SpotLight" ? ReadLight(node) : null,
            });
            Value[] children = ReadArray(node["children"]);
            for (int i = children.Length - 1; i >= 0; i--)
                queue.Push((children[i], id));
        }
        return (nodes, rootId ?? throw new InvalidDataException("The upstream scene has no root."));
    }

    private JsonObject ReadLight(Dictionary<string, Value> source)
    {
        Value target = source.GetValueOrDefault("target");
        return new()
        {
            ["color"] = Vector(source["color"]),
            ["target"] = target.HasObject ? browser.Invoke(target,
                "function() { return [...this.getWorldPosition(this.position.clone())]; }", byValue: true).Read() : null,
            ["intensity"] = source["intensity"].Read(),
            ["distance"] = source["distance"].Read(),
            ["angle"] = source.GetValueOrDefault("angle").Read(),
            ["penumbra"] = source.GetValueOrDefault("penumbra").Read(),
        };
    }

    private JsonObject ReadNamedMaterials(Value materials, JsonElement town)
    {
        var names = new JsonObject();
        foreach (string method in new[] { "toon", "glow" })
        {
            if (!town.TryGetProperty(method, out JsonElement group))
                continue;
            foreach (JsonElement item in group.EnumerateArray())
            {
                string name = item.GetString()!;
                Value source = browser.Invoke(materials, "function(method, name) { return this[method](name); }",
                    arguments: [TownDevTools.Argument(method), TownDevTools.Argument(name)]);
                names[name] = Material(source);
            }
        }
        if (town.TryGetProperty("glass", out JsonElement glass) && glass.GetBoolean())
            names["glass"] = Material(browser.Invoke(materials, "function() { return this.glass; }"));
        return names;
    }

    private JsonObject ReadSigns(Value signs)
    {
        Dictionary<string, Value> properties = browser.Properties(signs);
        var data = new JsonObject
        {
            ["vacancy"] = Texture(Member(properties.GetValueOrDefault("vacancyFull"), "texture")),
            ["fascia"] = CanvasSize(Member(properties.GetValueOrDefault("fascia"), "canvas")),
            ["canopy"] = CanvasSize(Member(properties.GetValueOrDefault("canopy"), "canvas")),
            ["pylon"] = Texture(Member(properties.GetValueOrDefault("pylon"), "texture")),
            ["main"] = CanvasSize(properties.GetValueOrDefault("canvas")),
        };
        if (properties.TryGetValue("entries", out Value entries) && entries.HasObject)
        {
            data["entries"] = new JsonArray(ReadArray(entries).Select(entry => (JsonNode?)new JsonObject
            {
                ["role"] = Member(Member(entry, "placement"), "role").Read(),
                ["rect"] = Plain(Member(entry, "rect")),
            }).ToArray());
        }
        return data;
    }

    private string? Material(Value value)
    {
        if (!value.HasObject || value.Data.String("subtype") == "array")
            return null;
        Dictionary<string, Value> fields = browser.Properties(value);
        string id = fields["uuid"].Text!;
        if (_materials.ContainsKey(id))
            return id;

        Value uniforms = fields.GetValueOrDefault("uniforms");
        var parameters = uniforms.HasObject ? browser.Properties(uniforms) : [];
        Value Uniform(string name) => Member(parameters.GetValueOrDefault(name), "value");
        Value color = fields.GetValueOrDefault("color");
        string? type = fields["type"].Text;
        _materials[id] = new JsonObject
        {
            ["name"] = fields["name"].Read(),
            ["color"] = Vector(color.HasObject ? color : Uniform("uColor")),
            ["roughness"] = fields.GetValueOrDefault("roughness").Read(),
            ["metalness"] = fields.GetValueOrDefault("metalness").Read(),
            ["shader"] = type is "ShaderMaterial" or "RawShaderMaterial",
            ["basic"] = type == "MeshBasicMaterial",
            ["alphaMap"] = fields.GetValueOrDefault("alphaMap").HasObject,
            ["texture"] = Texture(fields.GetValueOrDefault("map")),
            ["cells"] = Vector(Uniform("uCells")),
            ["dots"] = Uniform("uDots").Read(),
            ["aspect"] = Uniform("uAspect").Read(),
        };
        return id;
    }

    private string? Geometry(Value value)
    {
        if (!value.HasObject)
            return null;
        Dictionary<string, Value> fields = browser.Properties(value);
        string id = fields["uuid"].Text!;
        if (_geometries.ContainsKey(id))
            return id;

        Dictionary<string, Value> attributes = browser.Properties(fields["attributes"]);
        Value dimensions = fields.GetValueOrDefault("parameters");
        var geometry = new JsonObject
        {
            ["position"] = Attribute(attributes.GetValueOrDefault("position")),
            ["normal"] = Attribute(attributes.GetValueOrDefault("normal")),
            ["uv"] = Attribute(attributes.GetValueOrDefault("uv")),
            ["color"] = Attribute(attributes.GetValueOrDefault("color")),
            ["indices"] = Attribute(fields.GetValueOrDefault("index")),
        };
        if (dimensions.HasObject)
        {
            Dictionary<string, Value> sizes = browser.Properties(dimensions);
            if (sizes.TryGetValue("height", out Value height))
                geometry["height"] = height.Read();
            if (fields["type"].Text == "PlaneGeometry")
                geometry["plane"] = new JsonArray(sizes["width"].Read(), sizes["height"].Read());
        }
        _geometries[id] = geometry;
        return id;
    }

    private string? Texture(Value value)
    {
        if (!value.HasObject || value.Data.String("className") != "CanvasTexture")
            return null;
        Dictionary<string, Value> fields = browser.Properties(value);
        string id = fields["uuid"].Text!;
        if (_textures.ContainsKey(id))
            return id;

        browser.Invoke(value, "function() { this.updateMatrix(); }");
        Value canvas = browser.Invoke(value, "function() { return this.image; }");
        JsonArray size = CanvasSize(canvas)!.AsArray();
        _textures[id] = new JsonObject
        {
            ["width"] = size[0]!.DeepClone(),
            ["height"] = size[1]!.DeepClone(),
            ["rgba"] = browser.Invoke(canvas,
                "function() { const data = this.getContext('2d').getImageData(0, 0, this.width, this.height).data; return new Uint8Array(data.buffer, data.byteOffset, data.byteLength).toBase64(); }",
                byValue: true).Read(),
            ["matrix"] = Matrix(fields["matrix"]),
            ["wrapS"] = fields["wrapS"].Read(),
            ["wrapT"] = fields["wrapT"].Read(),
            ["flipY"] = fields["flipY"].Read(),
        };
        return id;
    }

    private JsonNode? Attribute(Value value)
    {
        if (!value.HasObject)
            return null;
        var fields = browser.Invoke(value, """
            function() {
                const data = this.data?.array ?? this.array;
                return [data.constructor.name, this.count, this.itemSize, this.data?.stride ?? this.itemSize,
                    this.offset ?? 0, this.normalized, new Uint8Array(data.buffer, data.byteOffset, data.byteLength).toBase64()];
            }
            """, byValue: true).Read()!.AsArray();
        string[] names = ["type", "count", "components", "stride", "offset", "normalized", "bytes"];
        var data = new JsonObject();
        for (int i = 0; i < names.Length; i++)
            data[names[i]] = fields[i]?.DeepClone();
        return data;
    }

    private JsonNode? CanvasSize(Value value) => value.HasObject
        ? browser.Invoke(value, "function() { return [this.width, this.height]; }", byValue: true).Read() : null;

    private JsonNode? Matrix(Value value) =>
        browser.Invoke(value, "function() { return this.elements; }", byValue: true).Read();

    private JsonNode? Vector(Value value) => value.HasObject
        ? browser.Invoke(value, "function() { return [...this]; }", byValue: true).Read() : null;

    private JsonNode? Plain(Value value) => value.HasObject
        ? browser.Invoke(value, "function() { return this; }", byValue: true).Read() : value.Read();

    private Value Member(Value value, string name) =>
        value.HasObject ? browser.Properties(value).GetValueOrDefault(name) : default;

    private Value[] ReadArray(Value value)
    {
        Dictionary<string, Value> properties = browser.Properties(value);
        int size = properties["length"].Read()!.GetValue<int>();
        var items = new Value[size];
        for (int index = 0; index < size; index++)
            items[index] = properties[index.ToString(CultureInfo.InvariantCulture)];
        return items;
    }
}
