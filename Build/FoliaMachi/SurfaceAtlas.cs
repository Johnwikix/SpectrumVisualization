namespace FoliaMachiAssets;

internal readonly record struct PixelAtlas(int Width, int Height, byte[] Pixels)
{
    internal PixelAtlas(int width, int height) : this(width, height, new byte[checked(width * height * 4)]) { }

    internal Span<byte> Pixel(int x, int y) => Pixels.AsSpan((y * Width + x) * 4, 4);
}

internal static class SurfaceAtlas
{
    private const int Size = 256;
    private const int Lane = 390;
    internal const int Rows = 258;

    internal static void Bake(PixelAtlas atlas)
    {
        if (atlas.Width < 4 * Lane + Size + 2 || atlas.Height < Rows)
            throw new InvalidDataException("The atlas is too small for the surface tiles.");

        for (int tile = 0; tile < 5; tile++)
        {
            var samples = new SurfaceSample[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                samples[y * Size + x] = Sample(tile, (x + 0.5) / Size, (y + 0.5) / Size);

            double HeightAt(int x, int y) => samples[(y & (Size - 1)) * Size + (x & (Size - 1))].Height;
            var values = new float[Size * Size * 4];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                int index = y * Size + x;
                values[index * 4] = (float)samples[index].Reflectance;
                values[index * 4 + 1] = (float)(0.5 + 0.4 * (HeightAt(x + 1, y) - HeightAt(x - 1, y)));
                values[index * 4 + 2] = (float)(0.5 + 0.4 * (HeightAt(x, y + 1) - HeightAt(x, y - 1)));
                values[index * 4 + 3] = (float)samples[index].Roughness;
            }

            int nextRow = atlas.Height - Rows;
            for (int size = Size; size >= 16; size /= 2)
            {
                int left = tile * Lane + (size == Size ? 0 : Size + 2);
                // The extra texel on each edge wraps to the opposite edge of the tile.
                for (int y = -1; y <= size; y++)
                for (int x = -1; x <= size; x++)
                {
                    int source = 4 * ((y & (size - 1)) * size + (x & (size - 1)));
                    Span<byte> target = atlas.Pixel(left + x + 1, nextRow + y + 1);
                    for (int channel = 0; channel < 3; channel++)
                        target[channel] = SrgbByte(values[source + channel]);
                    target[3] = (byte)Round(255 * Clamp(values[source + 3]));
                }
                if (size != Size)
                    nextRow += size + 2;
                if (size != 16)
                    values = Downsample(values, size);
            }
        }
    }

    private static float[] Downsample(float[] values, int size)
    {
        int half = size / 2;
        var mip = new float[half * half * 4];
        for (int y = 0; y < half; y++)
        for (int x = 0; x < half; x++)
        for (int channel = 0; channel < 4; channel++)
        {
            int source = 4 * (2 * y * size + 2 * x) + channel;
            mip[4 * (y * half + x) + channel] = (float)(0.25 * ((double)values[source] + values[source + 4] +
                values[source + 4 * size] + values[source + 4 * size + 4]));
        }
        return mip;
    }

    internal static byte SrgbByte(double value)
    {
        double linear = Clamp(value);
        return (byte)Round(255 * (linear <= 0.0031308 ? linear * 12.92 : 1.055 * Math.Pow(linear, 1.0 / 2.4) - 0.055));
    }

    internal static int Round(double value) => (int)Math.Floor(value + 0.5);

    internal static double Clamp(double value) => Math.Clamp(value, 0, 1);

    private static double Hash(int x, int y, uint seed)
    {
        uint value = unchecked((uint)(x + 3127) * 0x85ebca6b ^ (uint)(y - 942) * 0xc2b2ae35 ^ seed);
        value = unchecked((value ^ value >> 16) * 0x7feb352d);
        return (value ^ value >> 15) / 4294967296.0;
    }

    private static double Noise(double u, double v, int count, uint seed)
    {
        double x = u * count;
        double y = v * count;
        int i = (int)Math.Floor(x);
        int j = (int)Math.Floor(y);
        double At(int a, int b) => Hash((a % count + count) % count, (b % count + count) % count, seed);
        double s = x - i;
        double t = y - j;
        s *= s * (3 - 2 * s);
        t *= t * (3 - 2 * t);
        return (1 - t) * ((1 - s) * At(i, j) + s * At(i + 1, j)) +
            t * ((1 - s) * At(i, j + 1) + s * At(i + 1, j + 1));
    }

    private static double Edge(double value) => Math.Abs(value - Round(value));

    private static SurfaceSample Sample(int tile, double u, double v)
    {
        double fine = Noise(u, v, 107, 6342);
        double middle = Noise(u, v, 23, 317);
        double broad = Noise(u, v, 4, 845);
        if (tile == 0)
        {
            double chips = Clamp((fine + 0.32 * middle - 0.69) * 3.5);
            return new(0.32 + 0.43 * chips + 0.15 * broad, 0.55 * chips + 0.07 * middle, 0.24 + 0.43 * chips);
        }
        if (tile is 1 or 2)
        {
            int rows = tile == 1 ? 4 : 14;
            int columns = tile == 1 ? 4 : 9;
            double offset = tile == 2 ? Math.Floor(v * rows) % 2 * 0.5 : 0;
            double joint = Clamp(1 - Math.Min(Edge(u * columns + offset) * Size / columns,
                Edge(v * rows) * Size / rows) / (tile == 1 ? 1.05 : 0.92));
            double field = Hash((int)Math.Floor((u * columns + offset) % columns), (int)Math.Floor(v * rows), 127);
            return new(0.53 + 0.13 * field + 0.07 * middle - 0.22 * joint, 0.26 * (1 - joint) + fine * 0.07,
                0.40 + 0.26 * joint + 0.13 * fine);
        }
        if (tile == 3)
        {
            double pits = Clamp((0.28 - fine) * 4);
            return new(0.48 + 0.21 * broad + 0.06 * middle - 0.12 * pits, 0.13 * middle - 0.15 * pits, 0.4 + 0.24 * fine);
        }
        double seam = Clamp(1 - Edge(u * 6) * Size / 6 / 1.7);
        return new(0.56 + 0.10 * middle + 0.07 * seam, 0.42 * seam + 0.04 * fine, 0.39 + 0.14 * broad + 0.15 * seam);
    }

    private readonly record struct SurfaceSample(double Reflectance, double Height, double Roughness);
}
