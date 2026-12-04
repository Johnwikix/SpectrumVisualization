using static FoliaMachiAssets.SurfaceAtlas;

namespace FoliaMachiAssets;

internal static class CruiseSigns
{
    private const int AtlasWidth = 2048;

    internal static (PixelAtlas Atlas, Dictionary<string, Slot> Slots) Build()
    {
        var signs = new (string Name, PixelAtlas Image)[]
        {
            ("title_board", Plaque(880, 112, (16, 40, 52), (24, 56, 66), (218, 174, 102), 6)),
            ("artist_board", Plaque(680, 88, (16, 40, 52), (24, 56, 66), (218, 174, 102), 5)),
            ("funnel_crest", Crest()),
            ("deck_sign", DeckSign()),
            ("plimsoll", Plimsoll()),
        };

        // The original packing order is stable for equal-height plaques.
        var placements = new List<(PixelAtlas Image, Slot Slot)>();
        var slots = new Dictionary<string, Slot>(StringComparer.Ordinal);
        int left = 1;
        int top = 1;
        int rowHeight = 0;
        foreach ((string name, PixelAtlas image) in signs.OrderByDescending(sign => sign.Image.Height))
        {
            if (left + image.Width + 1 > AtlasWidth)
            {
                left = 1;
                top += rowHeight + 2;
                rowHeight = 0;
            }
            var slot = new Slot(left, top, image.Width, image.Height);
            slots.Add(name, slot);
            placements.Add((image, slot));
            left += image.Width + 2;
            rowHeight = Math.Max(rowHeight, image.Height);
        }

        var atlas = new PixelAtlas(AtlasWidth, top + rowHeight + 1 + Rows);
        foreach ((PixelAtlas image, Slot slot) in placements)
        {
            for (int y = 0; y < slot.Height; y++)
            {
                Span<byte> source = image.Pixels.AsSpan(y * slot.Width * 4, slot.Width * 4);
                int destination = ((slot.Y + y) * atlas.Width + slot.X) * 4;
                source.CopyTo(atlas.Pixels.AsSpan(destination));
                source[..4].CopyTo(atlas.Pixels.AsSpan(destination - 4));
                source[^4..].CopyTo(atlas.Pixels.AsSpan(destination + source.Length));
            }
        }
        Bake(atlas);
        return (atlas, slots);
    }

    private static PixelAtlas Plaque(int width, int height, Color left, Color right, Color border, int borderWidth)
    {
        var plaque = new PixelAtlas(width, height);
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            double u = (x + 0.5) / width;
            int edge = Math.Min(Math.Min(x, width - 1 - x), Math.Min(y, height - 1 - y));
            Color color = edge >= borderWidth && edge < borderWidth + 3 ? border : left.Blend(right, u);
            color.Write(plaque.Pixel(x, y));
        }
        return plaque;
    }

    private static PixelAtlas Crest()
    {
        const int Width = 320;
        const int Height = 160;
        PixelAtlas crest = Plaque(Width, Height, (18, 46, 66), (28, 66, 86), (228, 184, 112), 5);
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
        {
            double dx = ((x + 0.5) / Width - 0.5) * 2;
            double dy = (y + 0.5) / Height - 0.5;
            double radius = double.Hypot(dx * (Width / (double)Height) * 0.5, dy);
            double ring = Math.Max(0, 1 - Math.Abs(radius - 0.34) / 0.025);
            double vertical = Math.Max(0, 1 - (Math.Abs(dx) / 0.10 + Math.Abs(dy) / 0.42));
            double horizontal = Math.Max(0, 1 - (Math.Abs(dx) / 0.48 + Math.Abs(dy) / 0.08));
            Span<byte> pixel = crest.Pixel(x, y);
            if (ring > 0.1)
                Blend(pixel, (238, 196, 122), ring);
            if (vertical > 0.05)
                Blend(pixel, (250, 240, 218), Math.Min(1, vertical * 3));
            if (horizontal > 0.05)
                Blend(pixel, (238, 196, 122), Math.Min(1, horizontal * 3));
        }
        return crest;
    }

    private static void Blend(Span<byte> pixel, Color color, double alpha)
        => new Color(pixel[0], pixel[1], pixel[2]).Blend(color, alpha).Write(pixel);

    private static PixelAtlas DeckSign()
    {
        const int Width = 420;
        const int Height = 100;
        const int Scale = 4;
        const int Advance = 6 * Scale;
        const string Text = "LIDO / SKY BAR";
        PixelAtlas sign = Plaque(Width, Height, (15, 44, 56), (24, 62, 72), (222, 178, 106), 4);
        int startX = Round((Width - (Text.Length * Advance - Scale)) * 0.5);
        int startY = Round((Height - 7 * Scale) * 0.5);
        for (int index = 0; index < Text.Length; index++)
        {
            ReadOnlySpan<byte> rows = Text[index] switch
            {
                '/' => [1, 2, 2, 4, 8, 8, 16],
                'A' => [14, 17, 17, 31, 17, 17, 17],
                'B' => [30, 17, 17, 30, 17, 17, 30],
                'D' => [28, 18, 17, 17, 17, 18, 28],
                'I' => [14, 4, 4, 4, 4, 4, 14],
                'K' => [17, 18, 20, 24, 20, 18, 17],
                'L' => [16, 16, 16, 16, 16, 16, 31],
                'O' => [14, 17, 17, 17, 17, 17, 14],
                'R' => [30, 17, 17, 30, 20, 18, 17],
                'S' => [15, 16, 16, 14, 1, 1, 30],
                'Y' => [17, 17, 10, 4, 4, 4, 4],
                _ => [],
            };
            for (int row = 0; row < rows.Length; row++)
            for (int col = 0; col < 5; col++)
            {
                if ((rows[row] & (16 >> col)) == 0)
                    continue;
                for (int y = 0; y < Scale; y++)
                for (int x = 0; x < Scale; x++)
                    new Color(246, 236, 212).Write(sign.Pixel(startX + index * Advance + col * Scale + x, startY + row * Scale + y));
            }
        }
        return sign;
    }

    private static PixelAtlas Plimsoll()
    {
        const int Width = 100;
        const int Height = 160;
        var sign = new PixelAtlas(Width, Height);
        var paint = new Color(242, 234, 214);
        var background = new Color(19, 53, 76);
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
        {
            double u = (x + 0.5) / Width;
            double v = (y + 0.5) / Height;
            double radius = double.Hypot((u - 0.48) * (Width / (double)Height), v - 0.48);
            bool onRing = Math.Abs(radius - 0.14) < 0.015;
            bool onBar = Math.Abs(v - 0.48) < 0.013 && u > 0.12 && u < 0.86;
            bool onTick = false;
            for (int tick = 0; tick < 6; tick++)
                onTick |= Math.Abs(v - (0.10 + tick * 0.15)) < 0.010 && u > 0.76 && u < 0.94;
            (onRing || onBar || onTick ? paint : background).Write(sign.Pixel(x, y));
        }
        return sign;
    }

    internal readonly record struct Slot(int X, int Y, int Width, int Height);

    private readonly record struct Color(byte R, byte G, byte B)
    {
        public static implicit operator Color((byte R, byte G, byte B) color) => new(color.R, color.G, color.B);

        internal Color Blend(Color other, double opacity) => new((byte)Round(R * (1 - opacity) + other.R * opacity),
            (byte)Round(G * (1 - opacity) + other.G * opacity), (byte)Round(B * (1 - opacity) + other.B * opacity));

        internal void Write(Span<byte> pixel)
        {
            pixel[0] = R;
            pixel[1] = G;
            pixel[2] = B;
            pixel[3] = 255;
        }
    }
}
