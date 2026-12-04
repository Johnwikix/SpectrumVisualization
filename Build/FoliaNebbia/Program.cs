using System.Globalization;
using System.Numerics;
using System.Text;
using System.Xml.Linq;
using SkiaSharp;

if (args.Length is not (3 or 4))
{
    Console.Error.WriteLine("Usage: dotnet run --project Build/FoliaNebbia -- <lucide-svg-directory> <lucide-license> <lucide-version> [spectrum-root]");
    return 1;
}

string svgDirectory = Path.GetFullPath(args[0]);
byte[] license = File.ReadAllBytes(args[1]);
string version = args[2];
string root = Path.GetFullPath(args.Length == 4 ? args[3] : ".");
if (version.Length == 0 || !char.IsAsciiDigit(version[0]) ||
    version.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '-' or '+')))
    throw new ArgumentException("Expected a Lucide release version.");
if (license.Length == 0)
    throw new InvalidDataException("The Lucide license is empty.");

var icons = new (string Name, string File)[]
{
    ("Heart", "heart"), ("Star", "star"), ("Moon", "moon"), ("Music", "music"),
    ("Flower", "flower"), ("Sparkles", "sparkles"), ("CloudRain", "cloud-rain"),
    ("Umbrella", "umbrella"), ("Smile", "face-slightly-smiling"), ("Leaf", "leaf")
};
XNamespace svg = "http://www.w3.org/2000/svg";
var output = new StringBuilder();
output.Append($$"""
    // Lucide {{version}} SVG doodles. Regenerate with Build/FoliaNebbia.
    // See External/Folia/Nebbia/LUCIDE-LICENSE.txt.

    namespace WinExSpectrumTest.Effects.Folia;

    internal sealed partial class FoliaNebbia
    {
        private static FoliaNebbiaStrokes.Segment[] DoodleSegments(string icon) => icon switch
        {

    """);

foreach (var (name, file) in icons)
{
    string path = Path.Combine(svgDirectory, file + ".svg");
    if (name == "Smile" && !File.Exists(path))
        path = Path.Combine(svgDirectory, "smile.svg");
    XElement icon = XDocument.Load(path).Root ?? throw new InvalidDataException($"Empty SVG: {path}");
    if (icon.Name != svg + "svg" ||
        !Attribute(icon, "viewBox").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).SequenceEqual(["0", "0", "24", "24"]) ||
        icon.Attribute("transform") is not null)
        throw new InvalidDataException($"Expected a 24-unit Lucide SVG: {path}");

    output.Append($"        \"{name}\" =>\n        [\n");
    int count = 0;
    foreach (XElement shape in icon.Elements())
    {
        if (shape.Attribute("transform") is not null)
            throw new InvalidDataException($"Transform on {shape.Name.LocalName} in {path}");
        if (shape.Name == svg + "path")
        {
            var trace = SvgPath.Parse(Attribute(shape, "d"));
            count += AppendSamples(output, trace.Length, trace.PointAt);
        }
        else if (shape.Name == svg + "circle")
        {
            using var circle = new SKPath();
            circle.AddCircle(Number(shape, "cx"), Number(shape, "cy"), Number(shape, "r"), SKPathDirection.Clockwise);
            // Chromium measures basic SVG shapes through Skia and path elements through SVGPathQuery.
            using var measure = new SKPathMeasure(circle);
            count += AppendSamples(output, measure.Length, distance =>
            {
                var point = measure.GetPosition(distance);
                return new Vector2(point.X, point.Y);
            });
        }
        else
        {
            throw new InvalidDataException($"Unsupported SVG element {shape.Name} in {path}");
        }
    }
    if (count == 0)
        throw new InvalidDataException($"No drawable doodle segments in {path}");
    output.Append("        ],\n");
}
output.Append("        _ => []\n    };\n}\n");

WriteIfChanged(Path.Combine(root, "Effects", "Folia", "FoliaNebbia.Doodles.cs"), Encoding.UTF8.GetBytes(output.ToString().ReplaceLineEndings("\n")));
WriteIfChanged(Path.Combine(root, "External", "Folia", "Nebbia", "LUCIDE-LICENSE.txt"), license);
return 0;

static string Attribute(XElement element, string name) =>
    (string?)element.Attribute(name) ?? throw new InvalidDataException($"Missing {name} on {element.Name.LocalName}.");

static float Number(XElement element, string name)
{
    if (!float.TryParse(Attribute(element, name), NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ||
        !float.IsFinite(value))
        throw new InvalidDataException($"Invalid {name} on {element.Name.LocalName}.");

    return value;
}

static int AppendSamples(StringBuilder output, float length, Func<float, Vector2> pointAt)
{
    const double step = 0.7;
    const double maxGap = 2.1;
    if (!float.IsFinite(length) || length < 0)
        throw new InvalidDataException("Invalid SVG path length.");
    if (length < step)
        return 0;

    Vector2 previous = pointAt(0);
    bool first = true;
    int count = 0;
    for (double distance = step; distance <= length; distance += step)
    {
        Vector2 point = pointAt((float)distance);
        if (double.Hypot((double)point.X - previous.X, (double)point.Y - previous.Y) <= maxGap)
        {
            output.Append($"            new(new({Coordinate(previous.X)},{Coordinate(previous.Y)}),new({Coordinate(point.X)},{Coordinate(point.Y)})");
            output.Append(first ? ",true),\n" : "),\n");
            first = false;
            count++;
        }
        else
        {
            first = true;
        }
        previous = point;
    }
    return count;
}

static string Coordinate(float value) =>
    (value / 24.0).ToString("0.######", CultureInfo.InvariantCulture) + "f";

static void WriteIfChanged(string path, byte[] bytes)
{
    if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
        return;

    string directory = Path.GetDirectoryName(path)!;
    Directory.CreateDirectory(directory);
    string temporary = Path.Combine(directory, Path.GetRandomFileName());
    try
    {
        File.WriteAllBytes(temporary, bytes);
        File.Move(temporary, path, overwrite: true);
    }
    finally
    {
        File.Delete(temporary);
    }
}
