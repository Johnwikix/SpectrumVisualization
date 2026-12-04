using System.Buffers.Binary;
using System.IO.Compression;

namespace FoliaMachiAssets;

internal static class MachiFile
{
    internal const uint Magic = 0x3448434D;
    private const int MaxTriangles = 600_000;

    internal static void ValidateTriangleCount(int count)
    {
        if (count < 3 || count % 3 != 0 || count / 3 > MaxTriangles)
            throw new InvalidDataException($"Invalid triangle count: {count / 3} (budget {MaxTriangles}).");
    }

    internal static byte[] Read(string path)
    {
        using FileStream file = File.OpenRead(path);
        using var decoder = new BrotliStream(file, CompressionMode.Decompress);
        using var output = new MemoryStream();
        try
        {
            decoder.CopyTo(output);
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidDataException($"Cannot decode the Machi asset {path}.", exception);
        }
        var data = output.ToArray();
        Layout.Parse(data);
        return data;
    }

    internal static void Write(string path, ReadOnlySpan<byte> data)
    {
        Layout.Parse(data);
        path = Path.GetFullPath(path);
        string tempPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write))
            using (var encoder = new BrotliStream(file, new BrotliCompressionOptions { Quality = 9 }))
                encoder.Write(data);
            File.Move(tempPath, path, overwrite: true);
        }
        finally
        {
            File.Delete(tempPath);
        }
    }

    internal readonly record struct Layout(int VertexCount, int IndexCount, int StaticIndexCount, int Width, int Height,
        int VertexOffset, int IndexOffset, int AtlasOffset)
    {
        internal static Layout Parse(ReadOnlySpan<byte> data)
        {
            if (data.Length < 52 || BinaryPrimitives.ReadUInt32LittleEndian(data) != Magic)
                throw new InvalidDataException("Expected an MCH4 scene header.");
            int vertices = ReadInt(data, 4);
            int indices = ReadInt(data, 8);
            int width = ReadInt(data, 12);
            int height = ReadInt(data, 16);
            int points = ReadInt(data, 20);
            int actors = ReadInt(data, 40);
            int staticIndices = ReadInt(data, 44);
            int lights = ReadInt(data, 48);
            ValidateTriangleCount(indices);
            if (vertices is < 1 or > MaxTriangles * 3 || width is < 1 or > 4096 || height is < 1 or > 4096 ||
                points is < 1 or > 128 || actors is < 0 or > 16 || lights is < 0 or > 128 ||
                staticIndices < 3 || staticIndices > indices || staticIndices % 3 != 0)
                throw new InvalidDataException("Invalid MCH4 layout counts.");

            long actorStart = 52 + 12L * points;
            long vertexStart = actorStart + 36L * actors + 52L * lights;
            long indexStart = vertexStart + 32L * vertices;
            long atlasStart = indexStart + 4L * indices;
            if (atlasStart > data.Length || (long)width * height != (data.Length - atlasStart) / 4 || (data.Length - atlasStart) % 4 != 0)
                throw new InvalidDataException("The MCH4 section sizes do not match the stream length.");

            int nextIndex = staticIndices;
            for (int i = 0; i < actors; i++)
            {
                int position = (int)actorStart + 36 * i;
                int kind = ReadInt(data, position);
                int start = ReadInt(data, position + 4);
                int count = ReadInt(data, position + 8);
                if (kind is < 1 or > 7 || start != nextIndex || count <= 0 || count % 3 != 0 || count > indices - nextIndex)
                    throw new InvalidDataException("Invalid MCH4 actor index range.");
                nextIndex += count;
            }
            if (nextIndex != indices)
                throw new InvalidDataException("MCH4 actor ranges do not account for all non-static indices.");
            for (int i = (int)indexStart; i < atlasStart; i += 4)
                if ((uint)ReadInt(data, i) >= vertices)
                    throw new InvalidDataException("An MCH4 index is outside the vertex buffer.");
            return new(vertices, indices, staticIndices, width, height, (int)vertexStart, (int)indexStart, (int)atlasStart);
        }

        private static int ReadInt(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
    }
}
