using System.IO.Compression;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FoliaMachiAssets;

internal static partial class TownAdjustments
{
    internal const string VacancyTexture = "spectrum:taxi-vacancy";
    private const string VehiclePaint = "Vehicle paint";
    private static readonly Dictionary<string, string> DonorRoles = new(StringComparer.Ordinal)
    {
        ["white"] = "shelf", ["steel"] = "metal", ["metal"] = "trim", ["yellow"] = "caution",
        ["rubber"] = "rubber", ["wood"] = "counter", ["black"] = "darkMetal", ["paper"] = "interiorWall",
        ["RC bicycle enamel"] = "bike", ["RC chain steel"] = "darkMetal", ["RC saddle leather"] = "rubber",
        ["RC vending backing"] = "darkMetal", ["glass"] = "glass", ["RC vending LED diffuser"] = "vendingGlow",
        ["cyan_light"] = "vendingGlow", ["warm_light"] = "lampHead",
    };

    private static readonly DonorOperation[] DonorOperations =
    [
        new("vending", @"^Vending[01]$"),
        new("shelf", @"^Shelf\d+$"),
        new("fridgeRack", "^Fridge$", ["Rack"], Individual: true),
        new("fridgeHandle", "^Fridge$", ["Handle"], Individual: true),
        new("counter", "^Counter$"),
        new("ac", @"^(RoofAc|GroundAc)\d$", ["Body", "Feet", "Grille", "Pipe"]),
        new("bike", @"^Bicycle\d+$"),
        new("lamp", "^StreetLamp$"),
    ];

    internal static void Apply(TownScene scene, string donorPath, string modelsPath)
    {
        var models = new Models(modelsPath);
        if (scene.Id == "konbini")
            FitRainyCorner(scene, donorPath);
        if (scene.Id is "konbini" or "station")
            FitTraffic(scene.Root, models);

        switch (scene.Id)
        {
            case "konbini":
                RemoveOriginalPoleHardware(scene);
                break;
            case "station":
                FitStationVehicles(scene, models);
                LowerForecourtLamp(scene.Root);
                foreach (TownNode original in scene.Root.Descendants().Where(node => node.Name is "Pump/hose" or "Pump/nozzle" or "Manhole").ToArray())
                    original.Remove();
                break;
            case "kowloon":
                FitScooters(scene.Root, models);
                FitWindowPlants(scene.Root, models);
                FitHandcart(scene);
                break;
            default:
                throw new InvalidDataException($"Unknown Machi town {scene.Id}.");
        }
        scene.Root.Add(models.Create(scene.Id));
    }

    private static void FitTraffic(TownNode root, Models models)
    {
        TownNode traffic = root.Require("Traffic");
        TownNode car = traffic.Children.FirstOrDefault(child => child.Type == "Group")
            ?? throw new InvalidDataException("Traffic actor has no car.");
        TownNode model = ReplaceVehicle(models, "traffic", (VehiclePaint, Material(car.RequireChild("Body")).Color));
        model.Local = Matrix4x4.CreateRotationY(MathF.PI / 2);
        car.Keep("Shadow", "HeadlightPool", "TaxiLamp");
        car.Add(model);
    }

    private static void LowerForecourtLamp(TownNode root)
    {
        // The original five-metre pole crosses the truck screen. Shorten the
        // tapered shaft but translate the outreach, hood and emitting lens intact.
        TownNode lamp = root.Require("Lens");
        while (lamp.Bounds().Min.Y > .01f)
            lamp = lamp.Parent ?? throw new InvalidDataException("Station lamp has no footing.");
        var bounds = lamp.Bounds();
        if (bounds.Max.X - bounds.Min.X > 2 || bounds.Max.Z - bounds.Min.Z > 1)
            throw new InvalidDataException("Cannot isolate the forecourt lamp.");

        const float height = 2.55f;
        // Swing the arm into the aisle to leave the taxi roof display visible.
        var swivel = Matrix4x4.CreateRotationY(-MathF.PI / 3, new(.90f, 0, 1.85f));
        // Record world poses before adjusting a possible parent of the head.
        var parts = lamp.Descendants().Where(node => node.Geometry is not null)
            .Select(node => (Node: node, node.World)).ToArray();
        foreach (var (part, world) in parts)
        {
            float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
            foreach (Vector3 point in part.Geometry!.Positions)
            {
                float y = Vector3.Transform(point, world).Y;
                minY = Math.Min(minY, y);
                maxY = Math.Max(maxY, y);
            }
            var adjustment = maxY < 1 ? Matrix4x4.Identity // Cast shoe.
                : minY < 1 ? Matrix4x4.CreateScale(1, height / 5, 1)
                : Matrix4x4.CreateTranslation(0, height - 5, 0) * swivel;
            if (!Matrix4x4.Invert(part.Parent!.World, out var inverse))
                throw new InvalidDataException("Cannot position the forecourt lamp.");
            part.Local = world * adjustment * inverse;
        }
    }

    private static void FitStationVehicles(TownScene scene, Models models)
    {
        TownNode root = scene.Root;
        var faces = root.Descendants().Where(node => TaxiFace().IsMatch(node.Name)).ToList();
        TownNode[] parked = root.Descendants().Where(node => node.Type == "Group" && ParkedCar().IsMatch(node.Name)).ToArray();
        if (faces.Count > 0)
            scene.Textures.Add(VacancyTexture, ReadVacancyTexture());

        foreach (TownNode car in parked)
        {
            TownNode? andon = car.Children.FirstOrDefault(node => node.Name == "Taxi/andon");
            string modelName = car.Name == "KeiTruck" ? "kei" : andon is null ? "sedan" : "taxi";
            TownMaterial body = Material(car.RequireChild(modelName == "kei" ? "Kei/chassis" : "Car/body"));
            TownNode model = ReplaceVehicle(models, modelName, (VehiclePaint, body.Color),
                ("Taxi livery", andon?.Material?.Color));
            if (andon is not null)
            {
                Vector3 center = andon.World.Translation;
                TownNode face = faces.FirstOrDefault(node => Vector3.DistanceSquared(center, node.World.Translation) < 0.35f * 0.35f)
                    ?? throw new InvalidDataException($"Taxi roof lamp {car.Name} has no matching LED face.");
                faces.Remove(face);
                face.Remove();
                TownNode vacant = car.RequireChild("Taxi/vacant");
                vacant.Material = new("", Vector3.One, VacancyTexture, null, null, null, false, true, false, null, 0, 0);
                SetScale(vacant, new(0.77f, 0.75f, 1));
            }
            car.Keep("Shadow", "Taxi/vacant");
            car.Add(model);
        }
        if (faces.Count != 0)
            throw new InvalidDataException("Station retains an unmatched taxi LED face.");

        TownNode truck = root.Require("Truck");
        TownNode box = truck.RequireChild("Truck/box");
        TownNode cab = truck.RequireChild("Truck/cab");
        var bounds = BoxBounds([box]);
        TownNode replacement = ReplaceVehicle(models, "ad-truck", (VehiclePaint, Material(cab).Color),
            ("Truck cargo enamel", Material(box).Color));
        replacement.Local = Matrix4x4.CreateRotationY(MathF.PI / 2) *
            Matrix4x4.CreateTranslation(bounds.Min.X + 3.475f, 0, bounds.Center.Z);
        truck.Keep("Truck/bezel", "Marker", "Truck/shadow");
        truck.Add(replacement);
    }

    private static void FitScooters(TownNode root, Models models)
    {
        TownNode[] scooters = root.Descendants().Where(node => node.Type == "Group" && node.Name == "Scooter").ToArray();
        (float X, float Z, double Yaw)[] bays = [(-2.36f, 4.58f, Math.PI / 2 - 0.065), (-2.12f, 5.39f, Math.PI / 2 + 0.085)];
        if (scooters.Length != bays.Length)
            throw new InvalidDataException($"Expected two Kowloon scooters, found {scooters.Length}.");

        for (int i = 0; i < scooters.Length; i++)
        {
            TownNode scooter = scooters[i];
            var (x, z, yaw) = bays[i];
            TownNode model = ReplaceVehicle(models, "scooter", (VehiclePaint, Material(scooter.RequireChild("Body")).Color));
            Vector3 scale = Decompose(scooter).Scale;
            scooter.Local = Matrix4x4.CreateScale(scale) * Matrix4x4.CreateRotationY((float)yaw) *
                Matrix4x4.CreateTranslation(x, scooter.Local.Translation.Y, z);
            scooter.Keep();
            scooter.Add(model);
        }
        var (firstMin, firstMax) = scooters[0].Bounds();
        var (secondMin, secondMax) = scooters[1].Bounds();
        if (firstMax.X >= secondMin.X && secondMax.X >= firstMin.X &&
            firstMax.Y >= secondMin.Y && secondMax.Y >= firstMin.Y &&
            firstMax.Z >= secondMin.Z && secondMax.Z >= firstMin.Z)
            throw new InvalidDataException("The parked Kowloon scooter meshes overlap.");
    }

    private static TownNode ReplaceVehicle(Models models, string name, params (string Name, Vector3? Color)[] colors)
    {
        TownNode model = models.Create(name);
        model.Name = $"Blender/{name}";
        foreach (TownNode part in model.Children)
        {
            TownMaterial material = Material(part);
            foreach (var (role, color) in colors)
                if (color is { } paint && role == material.Name)
                    part.Material = material with { Color = paint };
        }
        return model;
    }

    private static void FitRainyCorner(TownScene scene, string donorPath)
    {
        using var input = File.OpenRead(donorPath);
        using JsonDocument donor = JsonDocument.Parse(input);
        JsonElement groups = donor.RootElement.GetProperty("groups");
        foreach (DonorOperation operation in DonorOperations)
        {
            var targets = new List<(TownNode Parent, TownNode[] Originals)>();
            foreach (TownNode target in scene.Root.Descendants().Where(node => node.Type == "Group" &&
                Regex.IsMatch(node.Name, operation.Target, RegexOptions.CultureInvariant)))
            {
                TownNode[] original = target.Children.Where(child => operation.Parts is null || operation.Parts.Contains(child.Name)).ToArray();
                if (operation.Individual)
                    targets.AddRange(original.Select(child => (target, new[] { child })));
                else
                    targets.Add((target, original));
            }
            if (targets.Count == 0 || !groups.TryGetProperty(operation.Category, out JsonElement source))
                throw new InvalidDataException($"RainyCorner {operation.Category} is missing.");
            TownNode template = ReadDonor(scene, operation.Category, source);
            Box sourceBounds = BoxBounds([template]);
            foreach (var (target, original) in targets)
            {
                Box destination = BoxBounds(original);
                Vector3 scale = destination.Size / sourceBounds.Size;
                if (!float.IsFinite(scale.X) || !float.IsFinite(scale.Y) || !float.IsFinite(scale.Z))
                    throw new InvalidDataException($"Degenerate donor bounds for {target.Name}.");
                TownNode replacement = Clone(template);
                replacement.Local = Matrix4x4.CreateScale(scale) *
                    Matrix4x4.CreateTranslation(destination.Min - sourceBounds.Min * scale);

                if (operation.Category == "ac")
                    FitAcFan(scene, target, replacement);
                foreach (TownNode child in original)
                    child.Remove();
                target.Add(replacement);
            }
        }
        scene.Root.Descendants().FirstOrDefault(node => node.Name == "SampleCans")?.Remove();
    }

    private static TownNode ReadDonor(TownScene scene, string category, JsonElement source)
    {
        var template = new TownNode($"RainyCorner/{category}", "Group");
        string[] requiredEmitters = category switch
        {
            "vending" => ["RC vending LED diffuser", "cyan_light"],
            "lamp" => ["warm_light"],
            _ => [],
        };
        foreach (JsonProperty item in source.EnumerateObject())
        {
            string name = item.Name;
            JsonElement data = item.Value;
            TownMaterial material = DonorMaterial(scene, category, name);
            bool requiresEmission = requiredEmitters.Contains(name);
            if (data.TryGetProperty("surface", out JsonElement surface))
            {
                material = material with { Roughness = surface.Number("roughness"), Metalness = surface.Number("metalness") };
                if (surface.TryGetProperty("emission", out JsonElement emitted))
                {
                    Vector3 emission = ReadRgb(emitted, name);
                    Vector3 color = ReadRgb(surface.GetProperty("baseColor"), name);
                    if (requiresEmission && emission == Vector3.Zero)
                        throw new InvalidDataException($"RainyCorner {category}/{name} has zero emission.");
                    material = material with { Color = color, Kind = 11, Emission = emission };
                }
            }
            if (requiresEmission && material.Emission is null)
                throw new InvalidDataException($"RainyCorner {category}/{name} lacks physical light data.");
            var geometry = new TownGeometry(ReadVectors(data.GetProperty("positions")), ReadVectors(data.GetProperty("normals")),
                null, null, data.GetProperty("indices").EnumerateArray().Select(index => index.GetInt32()).ToArray(), null, null);
            template.Add(Mesh($"{template.Name}/{name}", geometry, material, Vector3.Zero));
        }
        foreach (string required in requiredEmitters)
            if (!source.TryGetProperty(required, out _))
                throw new InvalidDataException($"RainyCorner {category}/{required} is missing.");
        return template;
    }

    private static TownMaterial DonorMaterial(TownScene scene, string category, string key)
    {
        string? role = (category, key) switch
        {
            ("vending", "red") => "vendingBody",
            ("vending", "green") => "brand2",
            ("counter", "white") => "counter",
            ("ac", "white") => "acUnit",
            _ => DonorRoles.GetValueOrDefault(key),
        };
        if (role is not null)
            return scene.NamedMaterials[role];
        return new($"donor:{key}", scene.Products[key == "orange" ? 2 : 0], null, null, null, null, false, false, false, null, 0, 0);
    }

    private static void FitAcFan(TownScene scene, TownNode target, TownNode replacement)
    {
        TownNode fan = target.RequireChild("Fan");
        TownNode casing = replacement.RequireChild("RainyCorner/ac/white");
        TownNode guard = replacement.RequireChild("RainyCorner/ac/steel");
        Matrix4x4 placement = replacement.Local;
        Box casingBounds = BoxBounds([casing], placement);
        Box guardBounds = BoxBounds([guard], placement);
        Vector3 center = guardBounds.Center;
        float back = casingBounds.Max.Z;
        double radius = Math.Min(guardBounds.Size.X, guardBounds.Size.Y) * 0.5;
        double depth = (double)guardBounds.Max.Z - back;
        if (depth <= 0 || radius <= 0)
            throw new InvalidDataException($"No air conditioner outlet clearance for {target.Name}.");
        guard.Remove();

        TownMaterial dark = scene.NamedMaterials["darkMetal"];
        TownMaterial rotor = scene.NamedMaterials["trim"];
        target.Add(Mesh("", TownPrimitives.Ring(radius, radius * 0.88, depth + 0.001), Material(casing),
            new(center.X, center.Y, back - 0.001f)));
        target.Add(Mesh("", TownPrimitives.Cylinder(radius * 0.89, radius * 0.89, depth * 0.13, 32, turn: true), dark,
            new(center.X, center.Y, (float)(back + depth * 0.04))));
        for (int i = -4; i <= 4; i++)
        {
            double x = i * 0.192 * radius;
            double half = Math.Sqrt(Math.Pow(radius * 0.91, 2) - x * x);
            target.Add(Mesh("", TownPrimitives.Box(radius * 0.027, half * 2, depth * 0.18), Material(guard),
                new((float)(center.X + x), center.Y, (float)(back + depth * 0.84))));
        }

        fan.Keep();
        SetPosition(fan, new(center.X, center.Y, (float)(back + depth * 0.49)));
        TownGeometry blade = TownPrimitives.FanBlade(radius * 0.85, depth);
        for (int i = 0; i < 5; i++)
        {
            TownNode part = Mesh("", blade, rotor, Vector3.Zero);
            part.Local = Matrix4x4.CreateRotationZ((float)(i * Math.Tau / 5));
            fan.Add(part);
        }
        double hub = radius * 0.20;
        fan.Add(Mesh("", TownPrimitives.Cylinder(hub * 0.9, hub, depth * 0.32, 16, turn: true), dark, Vector3.Zero));
    }

    private static void FitWindowPlants(TownNode root, Models models)
    {
        TownNode[] placeholders = root.Descendants().Where(node => node.Geometry is not null && node.Name == "Plant").ToArray();
        for (int i = 0; i < placeholders.Length; i++)
        {
            TownNode placeholder = placeholders[i];
            TownNode plant = models.Create("window-plant");
            plant.Name = "Window plant";
            Vector3 position = placeholder.Local.Translation;
            position.Y += VertexBounds(Geometry(placeholder).Positions).Min.Y + 0.001f;
            plant.Local = Matrix4x4.CreateRotationY((float)(i * 2.39996)) * Matrix4x4.CreateTranslation(position);
            placeholder.Parent!.Add(plant);
            placeholder.Remove();
        }
    }

    private static void FitHandcart(TownScene scene)
    {
        TownNode props = scene.Root.Require("Props");
        TownNode surface = scene.Root.Require("Surface/alley");
        TownNode[] parts = props.Children.Where(node => node.Name == "Cart").ToArray();
        if (parts.Length != 8)
            throw new InvalidDataException("Missing Kowloon handcart parts.");

        TownNode bed = parts[0], firstHandle = parts[3], secondHandle = parts[4];
        TownNode firstWheel = parts[5], secondWheel = parts[6], foot = parts[7];
        TownMaterial bedMaterial = Material(bed);
        TownMaterial steel = scene.NamedMaterials["darkMetal"];
        TownMaterial hub = scene.NamedMaterials["chrome"];
        float ground = surface.World.Translation.Y;
        var (bedMin, bedMax) = bed.Bounds();
        float railY = bedMin.Y - 0.025f;

        TownGeometry wheelHub = TownPrimitives.Cylinder(0.071, 0.071, 0.084, 20, turn: true);
        foreach (TownNode wheel in new[] { firstWheel, secondWheel })
        {
            Vector3 position = wheel.Local.Translation;
            position.Y += ground - wheel.Bounds().Min.Y;
            SetPosition(wheel, position);
            AddCart("Hub", wheelHub, hub, position);
        }

        Vector3 first = firstWheel.Local.Translation;
        float end = secondWheel.Local.Translation.Z;
        AddCart("Axle", TownPrimitives.Cylinder(0.024, 0.024, (double)end - first.Z, 12, turn: true), steel,
            new(first.X, first.Y, (first.Z + end) * 0.5f));
        float hangerBottom = first.Y - 0.04f;
        TownGeometry rail = TownPrimitives.Box((double)bedMax.X - bedMin.X - 0.06, 0.085, 0.065);
        TownGeometry hanger = TownPrimitives.Box(0.092, (double)railY - hangerBottom, 0.05);
        foreach (TownNode handle in new[] { firstHandle, secondHandle })
        {
            float z = handle.Local.Translation.Z;
            AddCart("Frame rail", rail, bedMaterial, new(bed.Local.Translation.X, railY, z));
            AddCart("Axle hanger", hanger, steel, new(first.X, (railY + hangerBottom) * 0.5f, z));
        }

        double width = (double)secondHandle.Local.Translation.Z - firstHandle.Local.Translation.Z + 0.065;
        Vector3 footPosition = foot.Local.Translation;
        AddCart("Foot crossmember", TownPrimitives.Box(0.095, 0.085, width), bedMaterial,
            new(footPosition.X, railY, footPosition.Z));
        float footTop = foot.Bounds().Max.Y;
        double footHeight = Geometry(foot).Height ?? throw new InvalidDataException("Kowloon handcart foot has no height.");
        float footBase = ground + 0.012f;
        footPosition.Y = (footTop + footBase) * 0.5f;
        Vector3 footScale = Decompose(foot).Scale with { Y = (float)((footTop - footBase) / footHeight) };
        SetPosition(foot, footPosition);
        SetScale(foot, footScale);
        AddCart("Foot shoe", TownPrimitives.Box(0.098, 0.024, 0.107), steel, new(footPosition.X, footBase, footPosition.Z));

        void AddCart(string name, TownGeometry geometry, TownMaterial material, Vector3 position) =>
            props.Add(Mesh($"Cart/{name}", geometry, material, position));
    }

    private static void RemoveOriginalPoleHardware(TownScene scene)
    {
        TownNode pole = scene.Root.Require("UtilityPole");
        TownMaterial wire = scene.NamedMaterials["wire"];
        TownNode[] originals = pole.Children.Where(node => ReferenceEquals(node.Material, wire) || node.Name == "Insulator").ToArray();
        if (originals.Length != 16)
            throw new InvalidDataException("Unexpected geometry on the upstream Konbini utility pole.");
        foreach (TownNode original in originals)
            original.Remove();
    }

    private static TownNode Mesh(string name, TownGeometry geometry, TownMaterial material, Vector3 position) =>
        new(name, "Mesh") { Geometry = geometry, Material = material, Local = Matrix4x4.CreateTranslation(position) };

    private static TownNode Clone(TownNode source)
    {
        var copy = new TownNode(source.Name, source.Type)
        {
            Local = source.Local, Geometry = source.Geometry, Material = source.Material,
            Visible = source.Visible, Instances = source.Instances, InstanceColors = source.InstanceColors, InstanceCount = source.InstanceCount,
        };
        foreach (TownNode child in source.Children)
            copy.Add(Clone(child));
        return copy;
    }

    private static TownMaterial Material(TownNode node) => node.Material
        ?? throw new InvalidDataException($"Missing material on {node.Name}.");

    private static TownGeometry Geometry(TownNode node) => node.Geometry
        ?? throw new InvalidDataException($"Missing geometry on {node.Name}.");

    private static void SetPosition(TownNode node, Vector3 position)
    {
        Matrix4x4 matrix = node.Local;
        matrix.Translation = position;
        node.Local = matrix;
    }

    private static void SetScale(TownNode node, Vector3 scale)
    {
        var (_, rotation, translation) = Decompose(node);
        node.Local = Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(translation);
    }

    private static (Vector3 Scale, Quaternion Rotation, Vector3 Translation) Decompose(TownNode node)
    {
        if (!Matrix4x4.Decompose(node.Local, out Vector3 scale, out Quaternion rotation, out Vector3 position))
            throw new InvalidDataException($"Cannot decompose {node.Name} transform.");
        return (scale, rotation, position);
    }

    private static Box BoxBounds(IEnumerable<TownNode> nodes, Matrix4x4? parent = null)
    {
        Box bounds = Box.Empty;
        foreach (TownNode node in nodes)
            Visit(node, parent ?? Matrix4x4.Identity);
        if (!float.IsFinite(bounds.Min.X))
            throw new InvalidDataException("No bounds for the fitted mesh.");
        return bounds;

        void Visit(TownNode node, Matrix4x4 transform)
        {
            transform = node.Local * transform;
            if (node.Geometry is { } geometry)
            {
                Box local = VertexBounds(geometry.Positions);
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? local.Min.X : local.Max.X,
                        (i & 2) == 0 ? local.Min.Y : local.Max.Y, (i & 4) == 0 ? local.Min.Z : local.Max.Z);
                    bounds = bounds.Include(Vector3.Transform(corner, transform));
                }
            }
            foreach (TownNode child in node.Children)
                Visit(child, transform);
        }
    }

    private static Box VertexBounds(Vector3[] positions)
    {
        Box bounds = Box.Empty;
        foreach (Vector3 position in positions)
            bounds = bounds.Include(position);
        return bounds;
    }

    private static Vector3 ReadRgb(JsonElement data, string name)
    {
        if (data.ValueKind != JsonValueKind.Array || data.GetArrayLength() != 3)
            throw new InvalidDataException($"Invalid RGB data on {name}.");
        Vector3 value = data.Vector();
        if (!float.IsFinite(value.X) || !float.IsFinite(value.Y) || !float.IsFinite(value.Z) ||
            value.X < 0 || value.Y < 0 || value.Z < 0)
            throw new InvalidDataException($"Invalid RGB data on {name}.");
        return value;
    }

    private static Vector3[] ReadVectors(JsonElement data)
    {
        if (data.GetArrayLength() % 3 != 0)
            throw new InvalidDataException("Malformed mesh coordinate array.");
        var result = new Vector3[data.GetArrayLength() / 3];
        var values = data.EnumerateArray();
        for (int i = 0; i < result.Length; i++)
        {
            values.MoveNext();
            float x = values.Current.GetSingle();
            values.MoveNext();
            float y = values.Current.GetSingle();
            values.MoveNext();
            result[i] = new(x, y, values.Current.GetSingle());
        }
        return result;
    }

    private static TownTexture ReadVacancyTexture()
    {
        const int Width = 128, Height = 48;
        var atlas = new PixelAtlas(Width, Height);
        // The original fixed "空車" artwork at (1799, 1216) in the station
        // atlas at Spectrum commit 912905d. These Brotli RGBA8 bytes already
        // include the station sign saturation and are copied after that pass.
        using Stream bytes = typeof(TownAdjustments).Assembly.GetManifestResourceStream("FoliaMachiAssets.TaxiVacancy.rgba.br")
            ?? throw new InvalidDataException("The station taxi vacancy texture is missing.");
        using var compressed = new BrotliStream(bytes, CompressionMode.Decompress);
        compressed.ReadExactly(atlas.Pixels);
        return new(atlas, [1, 0, 0, 0, 1, 0, 0, 0, 1], 1001, 1001, true);
    }

    [GeneratedRegex(@"^Taxi\d+/andon$", RegexOptions.CultureInvariant)]
    private static partial Regex TaxiFace();

    [GeneratedRegex(@"^(Stall[0-2]|PumpCar|KeiTruck)$", RegexOptions.CultureInvariant)]
    private static partial Regex ParkedCar();

    private readonly record struct DonorOperation(string Category, string Target, string[]? Parts = null, bool Individual = false);

    private readonly record struct Box(Vector3 Min, Vector3 Max)
    {
        internal static Box Empty => new(new(float.PositiveInfinity), new(float.NegativeInfinity));
        internal Vector3 Size => Max - Min;
        internal Vector3 Center => (Min + Max) * 0.5f;
        internal Box Include(Vector3 point) => new(Vector3.Min(Min, point), Vector3.Max(Max, point));
    }

    private sealed class Models(string directory)
    {
        private readonly Dictionary<string, TownNode> _templates = new(StringComparer.Ordinal);

        internal TownNode Create(string name)
        {
            if (!_templates.TryGetValue(name, out TownNode? template))
            {
                template = new TownNode("", "Group");
                using var source = File.OpenRead(Path.Combine(directory, name + ".json"));
                using JsonDocument batches = JsonDocument.Parse(source);
                foreach (JsonElement batch in batches.RootElement.EnumerateArray())
                    template.Add(ReadBatch(name, batch));
                _templates.Add(name, template);
            }
            return Clone(template);
        }

        private static TownNode ReadBatch(string name, JsonElement batch)
        {
            JsonElement material = batch.GetProperty("material");
            string label = material.GetProperty("name").GetString()!;
            int stride = batch.GetProperty("hasUv").GetBoolean() ? 8 : 6;
            float[] vertices = batch.GetProperty("vertices").Buffer<float>()!;
            if (vertices.Length == 0 || vertices.Length % stride != 0)
                throw new InvalidDataException($"Malformed Blender batch {name}/{label}.");
            int count = vertices.Length / stride;
            var positions = new Vector3[count];
            var normals = new Vector3[count];
            Vector2[]? uvs = stride == 8 ? new Vector2[count] : null;
            for (int i = 0, offset = 0; i < count; i++, offset += stride)
            {
                positions[i] = new(vertices[offset], vertices[offset + 1], vertices[offset + 2]);
                normals[i] = new(vertices[offset + 3], vertices[offset + 4], vertices[offset + 5]);
                if (uvs is not null)
                    uvs[i] = new(vertices[offset + 6], vertices[offset + 7]);
            }
            int[] indices = batch.GetProperty("indices").Buffer<int>()!;
            if (indices.Length == 0 || indices.Length % 3 != 0 || indices.Any(index => (uint)index >= positions.Length))
                throw new InvalidDataException($"Invalid indices in Blender batch {name}/{label}.");
            var geometry = new TownGeometry(positions, normals, uvs, null, indices, null, null);
            var kind = material.GetProperty("kind").GetByte();
            Vector2? cells = null;
            if (kind == 6)
            {
                Vector3 size = VertexBounds(positions).Size;
                if (size.Y <= 0)
                    throw new InvalidDataException($"Degenerate LED face in Blender batch {name}/{label}.");
                cells = new(SurfaceAtlas.Round(16d * size.X / size.Y), 16);
            }
            Vector3 color = ReadRgb(material.GetProperty("color"), label);
            Vector3? emission = material.TryGetProperty("emission", out JsonElement emitted) && emitted.ValueKind != JsonValueKind.Null
                ? ReadRgb(emitted, label) : null;
            var surface = new TownMaterial(label, color, null, null, material.Number("roughness"), material.Number("metalness"),
                false, false, false, cells, 0, 0, kind, emission);
            return Mesh($"{name}/{label}", geometry, surface, Vector3.Zero);
        }
    }
}
