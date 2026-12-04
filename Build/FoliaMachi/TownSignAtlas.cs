using System.Text.Json;

namespace FoliaMachiAssets;

internal sealed class TownSignAtlas
{
    private const int Width = 2048;
    private readonly Dictionary<string, TownTexture> _textures;
    private readonly Dictionary<string, SignRectangle> _rectangles = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Overlay[]> _overlays = new(StringComparer.Ordinal);
    internal PixelAtlas Image { get; }

    internal TownSignAtlas(TownScene scene, IEnumerable<string> usedTextures, double saturation)
    {
        _textures = scene.Textures;
        int left = 1;
        int top = 1;
        int rowHeight = 0;
        foreach (string key in usedTextures.Distinct(StringComparer.Ordinal).OrderByDescending(key => _textures[key].Image.Height))
        {
            PixelAtlas source = _textures[key].Image;
            double scale = Math.Min(1, (Width - 4.0) / source.Width);
            int width = Math.Max(1, (int)Math.Floor(source.Width * scale));
            int height = Math.Max(1, (int)Math.Floor(source.Height * scale));
            if (left + width + 1 > Width)
            {
                left = 1;
                top += rowHeight + 2;
                rowHeight = 0;
            }
            _rectangles.Add(key, new(left, top, width, height));
            left += width + 2;
            rowHeight = Math.Max(height, rowHeight);
        }

        Image = new(Width, top + rowHeight + 1 + SurfaceAtlas.Rows);
        string? pylon = scene.Id == "station" ? scene.Signs.String("pylon") : null;
        foreach ((string key, SignRectangle rectangle) in _rectangles)
        {
            if (key == TownAdjustments.VacancyTexture)
                continue;
            PixelAtlas source = _textures[key].Image;
            if (key == pylon)
                BlankPylonPrices(source);
            Copy(source, rectangle);
        }
        for (int offset = 0; offset < (Image.Height - SurfaceAtlas.Rows) * Width * 4; offset += 4)
        {
            Span<byte> p = Image.Pixels.AsSpan(offset, 4);
            byte maximum = Math.Max(p[0], Math.Max(p[1], p[2]));
            byte minimum = Math.Min(p[0], Math.Min(p[1], p[2]));
            if (minimum == maximum || p[3] == 0)
                continue;
            double gray = 0.2126 * p[0] + 0.7152 * p[1] + 0.0722 * p[2];
            double amount = Math.Min(saturation, Math.Min(gray / (gray - minimum), (255 - gray) / (maximum - gray)));
            for (int channel = 0; channel < 3; channel++)
                p[channel] = (byte)Math.Round(gray + (p[channel] - gray) * amount, MidpointRounding.ToEven);
        }
        // This plaque is stored in its final atlas color space.
        if (_rectangles.TryGetValue(TownAdjustments.VacancyTexture, out SignRectangle vacancy))
            Copy(_textures[TownAdjustments.VacancyTexture].Image, vacancy);
        SurfaceAtlas.Bake(Image);
        ReadOverlays(scene);
    }

    internal (double U, double V, double OverlayU, double OverlayV, bool Active) Apply(string name, string texture, string? alternate,
        double u, double v, double overlayU, double overlayV)
    {
        TownTexture source = _textures[texture];
        double[] matrix = source.Matrix;
        double x = matrix[0] * u + matrix[3] * v + matrix[6];
        double y = matrix[1] * u + matrix[4] * v + matrix[7];
        x = Wrap(x, source.WrapS);
        y = Wrap(y, source.WrapT);
        if (source.FlipY)
            y = 1 - y;

        if (alternate is not null)
        {
            SignRectangle alternative = _rectangles[alternate];
            overlayU = (alternative.X + x * alternative.Width) / Width;
            overlayV = (alternative.Y + y * alternative.Height) / Image.Height;
        }
        bool active = false;
        if (_overlays.TryGetValue(name, out Overlay[]? overlays) ||
            (name.StartsWith("Neon/", StringComparison.Ordinal) && _overlays.TryGetValue("Neon", out overlays)))
        {
            foreach (Overlay overlay in overlays)
            {
                if (x < overlay.U0 - 1e-6 || x > overlay.U1 + 1e-6 || y < overlay.V0 - 1e-6 || y > overlay.V1 + 1e-6)
                    continue;
                double localX = (x - overlay.U0) / (overlay.U1 - overlay.U0);
                double localY = (y - overlay.V0) / (overlay.V1 - overlay.V0);
                overlayU = overlay.Vertical ? localY : (localX - overlay.Left) / (overlay.Right - overlay.Left);
                overlayV = overlay.Band == 2 ? (481 + 78 * localY) / 560 :
                    (401 + 40 * overlay.Band + 38 * (overlay.Vertical ? 1 - localX : localY)) / 560;
                active = true;
                break;
            }
        }
        SignRectangle rectangle = _rectangles[texture];
        return ((rectangle.X + x * rectangle.Width) / Width, (rectangle.Y + y * rectangle.Height) / Image.Height, overlayU, overlayV, active);
    }

    private static double Wrap(double coordinate, int mode)
    {
        if (coordinate is >= 0 and <= 1)
            return coordinate;
        double integer = Math.Floor(coordinate);
        return mode switch
        {
            1000 => coordinate - integer,
            1002 => Math.Abs(integer % 2) == 1 ? Math.Ceiling(coordinate) - coordinate : coordinate - integer,
            _ => Math.Clamp(coordinate, 0, 1),
        };
    }

    private static void BlankPylonPrices(PixelAtlas pylon)
    {
        double rowHeight = pylon.Height * 0.2;
        int left = (int)Math.Ceiling(pylon.Width * 0.07);
        int right = (int)Math.Floor(pylon.Width * 0.93);
        for (int row = 0; row < 3; row++)
        {
            double top = pylon.Height * 0.37 + rowHeight * (row + 0.3164);
            for (int y = (int)Math.Floor(top); y < (int)Math.Ceiling(top + rowHeight * 0.6); y++)
            for (int x = left - 1; x <= right; x++)
            {
                Span<byte> pixel = pylon.Pixel(x, y);
                double fillX = Math.Clamp(Math.Min(x + 1, pylon.Width * 0.93) - Math.Max(x, pylon.Width * 0.07), 0, 1);
                double fillY = Math.Clamp(Math.Min(y + 1, top + rowHeight * 0.6) - Math.Max(y, top), 0, 1);
                double opacity = fillX * fillY;
                pixel[0] = (byte)SurfaceAtlas.Round(pixel[0] * (1 - opacity) + 0x16 * opacity);
                pixel[1] = (byte)SurfaceAtlas.Round(pixel[1] * (1 - opacity) + 0x19 * opacity);
                pixel[2] = (byte)SurfaceAtlas.Round(pixel[2] * (1 - opacity) + 0x1f * opacity);
                pixel[3] = (byte)SurfaceAtlas.Round(pixel[3] * (1 - opacity) + 255 * opacity);
            }
        }
    }

    private void Copy(PixelAtlas source, SignRectangle rectangle)
    {
        if (source.Width == rectangle.Width && source.Height == rectangle.Height)
        {
            int rowBytes = source.Width * 4;
            for (int y = 0; y < source.Height; y++)
            {
                ReadOnlySpan<byte> row = source.Pixels.AsSpan(y * rowBytes, rowBytes);
                int target = ((rectangle.Y + y) * Image.Width + rectangle.X) * 4;
                row.CopyTo(Image.Pixels.AsSpan(target));
                row[..4].CopyTo(Image.Pixels.AsSpan(target - 4));
                row[^4..].CopyTo(Image.Pixels.AsSpan(target + rowBytes));
            }
            return;
        }
        for (int y = 0; y < rectangle.Height; y++)
        for (int x = -1; x <= rectangle.Width; x++)
        {
            // The texture's original edge columns clamp the separately drawn atlas padding.
            double sourceX = x switch
            {
                -1 => 0,
                _ when x == rectangle.Width => source.Width - 1,
                _ => Math.Clamp((x + 0.5) * source.Width / rectangle.Width - 0.5, 0, source.Width - 1),
            };
            double sourceY = Math.Clamp((y + 0.5) * source.Height / rectangle.Height - 0.5, 0, source.Height - 1);
            int left = (int)sourceX;
            int right = Math.Min(left + 1, source.Width - 1);
            int top = (int)sourceY;
            int bottom = Math.Min(top + 1, source.Height - 1);
            // Quantize the subpixel weights before filtering the premultiplied texture.
            double horizontal = SurfaceAtlas.Round((sourceX - left) * 256) / 256.0;
            double vertical = SurfaceAtlas.Round((sourceY - top) * 256) / 256.0;
            Span<byte> output = Image.Pixel(rectangle.X + x, rectangle.Y + y);
            Lerp(source.Pixel(left, top), source.Pixel(right, top), source.Pixel(left, bottom), source.Pixel(right, bottom), output,
                horizontal, vertical);
        }
    }

    private static void Lerp(ReadOnlySpan<byte> topLeft, ReadOnlySpan<byte> topRight, ReadOnlySpan<byte> bottomLeft,
        ReadOnlySpan<byte> bottomRight, Span<byte> output, double x, double y)
    {
        double first = (1 - x) * (1 - y);
        double second = x * (1 - y);
        double third = (1 - x) * y;
        double fourth = x * y;
        int alpha = SurfaceAtlas.Round(first * topLeft[3] + second * topRight[3] + third * bottomLeft[3] + fourth * bottomRight[3]);
        if (alpha == 0)
            return;
        for (int channel = 0; channel < 3; channel++)
        {
            int component = SurfaceAtlas.Round(Premultiplied(topLeft, channel) * first + Premultiplied(topRight, channel) * second +
                Premultiplied(bottomLeft, channel) * third + Premultiplied(bottomRight, channel) * fourth);
            output[channel] = (byte)Math.Min(255, (component * 255 + alpha / 2) / alpha);
        }
        output[3] = (byte)alpha;

        static int Premultiplied(ReadOnlySpan<byte> pixel, int channel) => (pixel[channel] * pixel[3] + 127) / 255;
    }

    private void ReadOverlays(TownScene scene)
    {
        if (scene.Id == "konbini")
        {
            JsonElement fascia = scene.Signs.GetProperty("fascia");
            double ratio = fascia[1].GetDouble() / fascia[0].GetDouble();
            Named("Fascia/front", 0, 1.51 * ratio, 1 - 1.8 * ratio);
            Named("Poster0", 1, 0.04, 0.96);
        }
        else if (scene.Id == "station")
        {
            JsonElement canopy = scene.Signs.GetProperty("canopy");
            double ratio = canopy[1].GetDouble() / canopy[0].GetDouble();
            Named("Canopy/sign0", 1, 1.36 * ratio, 1 - 2 * ratio);
            Named("Canopy/sign1", 1, 1.36 * ratio, 1 - 2 * ratio);
            Named("Motel/name", 0, 0.04, 0.96);
            Named("Pylon/face0", 2, 0, 1);
            Named("Pylon/face1", 2, 0, 1);
        }
        else
        {
            JsonElement size = scene.Signs.GetProperty("main");
            double width = size[0].GetDouble();
            double height = size[1].GetDouble();
            var overlays = new List<Overlay>();
            int index = 0;
            foreach (JsonElement entry in scene.Signs.GetProperty("entries").EnumerateArray())
            {
                bool artist = index != 0;
                index++;
                if (artist && entry.String("role") != "artist")
                    continue;
                JsonElement rect = entry.GetProperty("rect");
                double x = rect.GetProperty("x").GetDouble();
                double y = rect.GetProperty("y").GetDouble();
                double w = rect.GetProperty("width").GetDouble();
                double h = rect.GetProperty("height").GetDouble();
                overlays.Add(new(artist ? 1 : 0, artist ? 0.03 : 1.15 * h / w, artist ? 0.97 : 1 - 0.91 * h / w,
                    x / width, y / height, (x + w) / width, (y + h) / height, artist));
            }
            _overlays.Add("Neon", overlays.ToArray());
        }

        void Named(string name, int band, double left, double right) => _overlays.Add(name, [new(band, left, right, 0, 0, 1, 1, false)]);
    }

    private readonly record struct SignRectangle(int X, int Y, int Width, int Height);

    private readonly record struct Overlay(int Band, double Left, double Right, double U0, double V0, double U1, double V1, bool Vertical);
}
