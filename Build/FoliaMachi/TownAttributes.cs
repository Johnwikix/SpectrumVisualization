using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace FoliaMachiAssets;

internal static class TownAttributes
{
    internal static T[]? Floats<T>(this JsonElement value) where T : unmanaged
    {
        if (value.ValueKind is JsonValueKind.Null or JsonValueKind.String)
            return value.Buffer<T>();

        AttributeBuffer source = AttributeBuffer.Read(value);
        var output = new T[source.Count];
        Span<float> floats = MemoryMarshal.Cast<T, float>(output.AsSpan());
        if (floats.Length != (long)source.Count * source.Components)
            throw new InvalidDataException("The mesh attribute has an unexpected component count.");
        if (source.Type == "Float32Array" && BitConverter.IsLittleEndian &&
            source.Offset == 0 && source.Stride == source.Components)
        {
            MemoryMarshal.Cast<byte, float>(source.Bytes).Slice(0, floats.Length).CopyTo(floats);
            return output;
        }

        for (int item = 0, destination = 0; item < source.Count; item++)
        for (int component = 0; component < source.Components; component++)
            floats[destination++] = source.Float(item * source.Stride + source.Offset + component);
        return output;
    }

    internal static int[]? Indices(this JsonElement value)
    {
        if (value.ValueKind is JsonValueKind.Null or JsonValueKind.String)
            return value.Buffer<int>();

        AttributeBuffer source = AttributeBuffer.Read(value);
        if (source.Components != 1 || source.Normalized || source.Type is not ("Uint8Array" or "Uint16Array" or "Uint32Array"))
            throw new InvalidDataException("Expected unsigned mesh indices.");
        var indices = new int[source.Count];
        for (int i = 0; i < indices.Length; i++)
            indices[i] = checked((int)source.Number(i * source.Stride + source.Offset));
        return indices;
    }

    private sealed record AttributeBuffer(string Type, int Count, int Components, int Stride, int Offset,
        bool Normalized, int ElementBytes, byte[] Bytes)
    {
        internal static AttributeBuffer Read(JsonElement source)
        {
            string type = source.GetProperty("type").GetString()!;
            int count = source.GetProperty("count").GetInt32();
            int components = source.GetProperty("components").GetInt32();
            int stride = source.GetProperty("stride").GetInt32();
            int offset = source.GetProperty("offset").GetInt32();
            int elementBytes = type switch
            {
                "Float64Array" => 8,
                "Float32Array" or "Int32Array" or "Uint32Array" => 4,
                "Int16Array" or "Uint16Array" => 2,
                "Int8Array" or "Uint8Array" or "Uint8ClampedArray" => 1,
                _ => throw new InvalidDataException($"Unsupported Three.js attribute array {type}."),
            };
            byte[] bytes = source.GetProperty("bytes").GetBytesFromBase64();
            if (count < 0 || components < 1 || stride < components || offset < 0 || offset > stride - components ||
                bytes.Length % elementBytes != 0 ||
                count > 0 && (long)(count - 1) * stride + offset + components > bytes.Length / elementBytes)
                throw new InvalidDataException("Invalid Three.js mesh attribute layout.");
            return new(type, count, components, stride, offset, source.Flag("normalized"), elementBytes, bytes);
        }

        internal float Float(int index)
        {
            double value = Number(index);
            if (!Normalized)
                return (float)value;
            // Match the normalized BufferAttribute values read by Three.js.
            return (float)(Type switch
            {
                "Int8Array" => Math.Max(value / sbyte.MaxValue, -1),
                "Int16Array" => Math.Max(value / short.MaxValue, -1),
                "Int32Array" => Math.Max(value / int.MaxValue, -1),
                "Uint8Array" or "Uint8ClampedArray" => value / byte.MaxValue,
                "Uint16Array" => value / ushort.MaxValue,
                "Uint32Array" => value / uint.MaxValue,
                _ => value,
            });
        }

        internal double Number(int index)
        {
            ReadOnlySpan<byte> value = Bytes.AsSpan(index * ElementBytes, ElementBytes);
            return Type switch
            {
                "Float32Array" => BinaryPrimitives.ReadSingleLittleEndian(value),
                "Float64Array" => BinaryPrimitives.ReadDoubleLittleEndian(value),
                "Int8Array" => unchecked((sbyte)value[0]),
                "Uint8Array" or "Uint8ClampedArray" => value[0],
                "Int16Array" => BinaryPrimitives.ReadInt16LittleEndian(value),
                "Uint16Array" => BinaryPrimitives.ReadUInt16LittleEndian(value),
                "Int32Array" => BinaryPrimitives.ReadInt32LittleEndian(value),
                "Uint32Array" => BinaryPrimitives.ReadUInt32LittleEndian(value),
                _ => throw new InvalidDataException($"Unsupported Three.js attribute array {Type}."),
            };
        }
    }
}
