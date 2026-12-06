using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using static FoliaMachiAssets.SurfaceAtlas;

namespace FoliaMachiAssets;

internal static class CruisePacker
{
    private const int PanelHeight = 560;
    private const byte AudioWindow = 19;
    private const int WindowIdBits = 9;
    private const int SpectrumCells = 5 * (19 + 4);

    internal static void Pack(string inputDirectory, string outputPath)
    {
        using var manifestStream = File.OpenRead(Path.Combine(inputDirectory, "manifest.json"));
        var manifest = JsonSerializer.Deserialize(manifestStream, MachiJsonContext.Default.CruiseManifest)
            ?? throw new InvalidDataException("The cruise manifest is empty.");
        var vertexBytes = File.ReadAllBytes(Path.Combine(inputDirectory, "vertices.bin"));
        var indexBytes = File.ReadAllBytes(Path.Combine(inputDirectory, "indices.bin"));
        MachiFile.ValidateTriangleCount(manifest.IndexCount);
        if (manifest.VertexCount <= 0 || (long)manifest.VertexCount * 32 != vertexBytes.Length ||
            (long)manifest.IndexCount * sizeof(int) != indexBytes.Length)
            throw new InvalidDataException("The raw mesh lengths do not match the manifest.");

        var rawVertices = MemoryMarshal.Cast<byte, RawVertex>(vertexBytes);
        var rawIndices = MemoryMarshal.Cast<byte, int>(indexBytes.AsSpan());
        int[] vertexMaterials = AssignMaterials(manifest, rawIndices);
        (PixelAtlas atlas, Dictionary<string, CruiseSigns.Slot> slots) = CruiseSigns.Build();
        var materials = manifest.Materials.Select(material => PrepareMaterial(material, slots)).ToArray();

        // Compact on the same eight packed words the reader consumes, in source vertex order.
        var unique = new List<PackedVertex>(rawVertices.Length);
        var lookup = new Dictionary<PackedVertex, int>(rawVertices.Length);
        var remap = new int[rawVertices.Length];
        for (int i = 0; i < rawVertices.Length; i++)
        {
            PackedVertex vertex = PackVertex(rawVertices[i], materials[vertexMaterials[i]], atlas);
            if (!lookup.TryGetValue(vertex, out int index))
            {
                index = unique.Count;
                lookup.Add(vertex, index);
                unique.Add(vertex);
            }
            remap[i] = index;
        }
        for (int i = 0; i < rawIndices.Length; i++)
            rawIndices[i] = remap[rawIndices[i]];

        using var data = new MemoryStream();
        using var output = new BinaryWriter(data, System.Text.Encoding.UTF8, leaveOpen: true);
        WriteHeader(output, manifest, unique.Count, atlas);
        output.Write(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(unique)));
        output.Write(indexBytes);
        output.Write(atlas.Pixels);
        MachiFile.Write(outputPath, data.GetBuffer().AsSpan(0, checked((int)data.Length)));
        Console.WriteLine($"{outputPath}: {unique.Count:N0} vertices, {manifest.IndexCount / 3:N0} triangles, " +
            $"{manifest.StaticIndexCount / 3:N0} static triangles, {manifest.Actors.Length} actors, {atlas.Width}×{atlas.Height} atlas");
    }

    private static int[] AssignMaterials(CruiseManifest manifest, ReadOnlySpan<int> indices)
    {
        var assigned = new int[manifest.VertexCount];
        Array.Fill(assigned, -1);
        int offset = 0;
        foreach (CruiseBatch batch in manifest.Batches)
        {
            if (batch.FirstIndex != offset || batch.IndexCount < 0 || batch.IndexCount % 3 != 0 ||
                batch.IndexCount > indices.Length - offset || (uint)batch.MaterialIndex >= manifest.Materials.Length)
                throw new InvalidDataException($"Invalid material batch at index {batch.FirstIndex}.");

            foreach (int vertex in indices.Slice(offset, batch.IndexCount))
            {
                if ((uint)vertex >= assigned.Length)
                    throw new InvalidDataException($"Vertex index {vertex} is outside the mesh.");
                if (assigned[vertex] != -1 && assigned[vertex] != batch.MaterialIndex)
                    throw new InvalidDataException($"Vertex {vertex} is shared across materials.");
                assigned[vertex] = batch.MaterialIndex;
            }
            offset += batch.IndexCount;
        }
        if (offset != indices.Length)
            throw new InvalidDataException("The material batches do not cover every index.");
        int missing = Array.IndexOf(assigned, -1);
        if (missing >= 0)
            throw new InvalidDataException($"Vertex {missing} is unreferenced.");
        return assigned;
    }

    private static void WriteHeader(BinaryWriter output, CruiseManifest manifest, int vertexCount, PixelAtlas atlas)
    {
        output.Write(MachiFile.Magic);
        output.Write(vertexCount);
        output.Write(manifest.IndexCount);
        output.Write(atlas.Width);
        output.Write(atlas.Height);
        output.Write(manifest.Framing.Points.Length);
        output.Write((float)manifest.Framing.Azimuth);
        output.Write((float)manifest.Framing.Elevation);
        output.Write((float)manifest.Framing.Zoom);
        output.Write((float)manifest.Framing.SceneHalf);
        output.Write(manifest.Actors.Length);
        output.Write(manifest.StaticIndexCount);
        // Blender currently emits no analytic cruise lights. Fixtures encode their emission on vertices.
        if (manifest.Lights.Length != 0)
            throw new InvalidDataException("Cruise lights must be baked as emissive geometry.");
        output.Write(0);
        foreach (double[] point in manifest.Framing.Points)
            WriteVector(output, point);

        foreach (CruiseActor actor in manifest.Actors)
        {
            output.Write(actor.Kind);
            output.Write(actor.FirstIndex);
            output.Write(actor.IndexCount);
            WriteVector(output, actor.Pivot);
            WriteVector(output, actor.Axis);
        }
    }

    private static void WriteVector(BinaryWriter output, double[] vector)
    {
        if (vector.Length != 3 || vector.Any(value => !float.IsFinite((float)value)))
            throw new InvalidDataException("Expected a finite three-component vector.");
        foreach (double value in vector)
            output.Write((float)value);
    }

    private static PreparedMaterial PrepareMaterial(CruiseMaterial material, Dictionary<string, CruiseSigns.Slot> signs)
    {
        if (material.Color.Length != 3 || material.Emission is { Length: not 3 })
            throw new InvalidDataException($"Invalid color in {material.Name}.");
        var slot = default(CruiseSigns.Slot);
        double gain = material.Gain ?? 1;
        byte red = SrgbByte(material.Color[0]);
        byte green = SrgbByte(material.Color[1]);
        byte blue = SrgbByte(material.Color[2]);
        switch (material.Kind)
        {
            case 2:
            case 6:
                if (material.Cells is not { Length: 2 })
                    throw new InvalidDataException($"Expected an LED grid for {material.Name}.");
                (red, green, blue) = material.Kind == 2 ? ((byte)0x1e, (byte)0x18, (byte)0x22) : ((byte)0x20, (byte)0x1c, (byte)0x1a);
                break;
            case 5:
            case 7:
                if (material.SignSlot is null || !signs.TryGetValue(material.SignSlot, out slot))
                    throw new InvalidDataException($"Missing sign slot {material.SignSlot} for {material.Name}.");
                if (material.Kind == 7 && material.OverlayBand is not (0 or 1))
                    throw new InvalidDataException($"Invalid lyric overlay band for {material.Name}.");
                (red, green, blue) = (8, 10, 14);
                if (material.Kind == 5)
                    gain = material.SignSlot switch { "plimsoll" => 0, "funnel_crest" => 1.15, _ => 1 };
                break;
        }
        byte surface = (byte)(Round(15 * Clamp(material.Roughness)) << 4 | Round(15 * Clamp(material.Metalness)));
        uint packedColor = (uint)(red | green << 8 | blue << 16 | surface << 24);
        return new(material, slot, (byte)Math.Min(255, Round(gain * 16)), packedColor);
    }

    private static PackedVertex PackVertex(RawVertex raw, PreparedMaterial prepared, PixelAtlas atlas)
    {
        CruiseMaterial material = prepared.Source;
        double u = raw.U;
        double v = 1 - (double)raw.V;
        double overlayU = -1;
        double overlayV = -1;
        switch (material.Kind)
        {
            case 2:
            case 6:
                v = material.Kind == 2 ? (0.5 + v * 319) / PanelHeight : (320.5 + v * 79) / PanelHeight;
                overlayU = material.Cells![0] / 1024;
                overlayV = material.Cells[1] / 1024;
                break;
            case 5:
            case 7:
                CruiseSigns.Slot slot = prepared.Sign;
                u = (slot.X + u * slot.Width) / atlas.Width;
                v = (slot.Y + v * slot.Height) / atlas.Height;
                if (material.Kind == 7)
                {
                    overlayU = (raw.U - 0.04) / (0.96 - 0.04);
                    overlayV = (401 + 40 * material.OverlayBand!.Value + 38 * (1 - (double)raw.V)) / PanelHeight;
                }
                break;
        }

        ushort uBits = Unorm(u);
        ushort vBits = Unorm(v);
        ushort overlayUBits = Unorm(overlayU * 0.25 + 0.5);
        ushort overlayVBits = Unorm(overlayV * 0.25 + 0.5);
        if (material.Kind is 11 or AudioWindow)
        {
            uBits = HalfBits(material.Emission?[0] ?? 0);
            vBits = HalfBits(material.Emission?[1] ?? 0);
            overlayUBits = HalfBits(material.Emission?[2] ?? 0);
        }
        if (material.Kind == AudioWindow)
        {
            if (!float.IsInteger(raw.U) || raw.U < 1 || raw.U >= 1 << WindowIdBits)
                throw new InvalidDataException($"Invalid {material.Name} window ID {raw.U}.");
            if (!float.IsInteger(raw.V) || raw.V < 0 || raw.V > SpectrumCells)
                throw new InvalidDataException($"Invalid {material.Name} spectrum cell {raw.V}.");
            overlayVBits = (ushort)((int)raw.V << WindowIdBits | (int)raw.U);
        }
        return new(BitConverter.SingleToUInt32Bits(raw.X), BitConverter.SingleToUInt32Bits(raw.Y), BitConverter.SingleToUInt32Bits(raw.Z),
            Pair(Snorm(raw.Nx), Snorm(raw.Ny)), Pair(Snorm(raw.Nz), uBits), Pair(vBits, (ushort)(material.Kind | prepared.Gain << 8)),
            prepared.Color, Pair(overlayUBits, overlayVBits));
    }

    private static ushort Unorm(double value) => (ushort)Round(65535 * Clamp(value));

    private static ushort Snorm(double value) => unchecked((ushort)Round(32767 * Math.Clamp(value, -1, 1)));

    private static uint Pair(ushort low, ushort high) => low | (uint)high << 16;

    private static ushort HalfBits(double value)
    {
        // Match the exporter's binary32-to-binary16 rounding at exact halfway values.
        uint bits = BitConverter.SingleToUInt32Bits((float)value);
        uint sign = (bits >> 16) & 0x8000;
        int exponent = (int)((bits >> 23) & 0xff) - 127 + 15;
        uint fraction = bits & 0x7fffff;
        if (exponent <= 0)
        {
            if (exponent < -10)
                return (ushort)sign;
            fraction = (fraction | 0x800000) >> (1 - exponent);
            return (ushort)(sign | (fraction + 0x1000) >> 13);
        }
        if (exponent >= 31)
            return (ushort)(sign | 0x7c00 | (fraction != 0 ? 0x0200u : 0));
        return (ushort)(sign | (uint)exponent << 10 | (fraction + 0x1000) >> 13);
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct RawVertex(float X, float Y, float Z, float Nx, float Ny, float Nz, float U, float V);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct PackedVertex(uint X, uint Y, uint Z, uint NormalXy, uint NormalZu,
        uint VKindGain, uint Color, uint Overlay);

    private readonly record struct PreparedMaterial(CruiseMaterial Source, CruiseSigns.Slot Sign, byte Gain, uint Color);
}

internal sealed record CruiseManifest(int VertexCount, int IndexCount, int StaticIndexCount,
    [property: JsonRequired] CruiseMaterial[] Materials, [property: JsonRequired] CruiseBatch[] Batches,
    [property: JsonRequired] CruiseActor[] Actors, [property: JsonRequired] CruiseFraming Framing, [property: JsonRequired] JsonElement[] Lights);

internal sealed record CruiseBatch(int FirstIndex, int IndexCount, int MaterialIndex);

internal sealed record CruiseActor(int Kind, int FirstIndex, int IndexCount,
    [property: JsonRequired] double[] Pivot, [property: JsonRequired] double[] Axis);

internal sealed record CruiseFraming(double Azimuth, double Elevation, double Zoom, double SceneHalf, [property: JsonRequired] double[][] Points);

internal sealed record CruiseMaterial(string Name, byte Kind, [property: JsonRequired] double[] Color, double Roughness, double Metalness,
    double? Gain, double[]? Cells, double[]? Emission, [property: JsonPropertyName("sign_slot")] string? SignSlot,
    [property: JsonPropertyName("overlay_band")] int? OverlayBand);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectNullableAnnotations = true)]
[JsonSerializable(typeof(CruiseManifest))]
internal sealed partial class MachiJsonContext : JsonSerializerContext;
