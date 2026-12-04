using System.Numerics;

namespace FoliaMachiAssets;

internal sealed partial class TownPacker
{
    private static readonly FixtureGroup[] KonbiniFixtures =
    [
        new("CeilingLights", null, "ceilingLight", 9, true, 0.68, ["Lights/interior0", "Lights/interior1"], (0xffbd89, 1.04)),
        new("Lens", "RainyCorner/lamp/warm_light", "lampHead", 1, true, 0.62, ["Lights/street"], null),
    ];

    private static readonly FixtureGroup[] StationFixtures =
    [
        new("Canopy/light", null, "canopyLight", 6, true, 0.68, ["Lights/canopy0", "Lights/canopy1"], (0xb4edff, 1.24)),
        new("Lens", null, "lampHead", 1, true, 0.62, ["Lights/lotLamp"], null),
    ];

    private static readonly FixtureGroup[] KowloonFixtures =
    [
        new("Bulb", null, "stallBulb", 1, false, 0.62, ["Lights/stall"], null),
        new("LampLens", null, "lampHead", 1, true, 0.62, ["Lights/lamp"], (0x8dcbff, 1.04)),
    ];

    private void TransferFixtures(List<SceneLight> lights)
    {
        FixtureGroup[] groups = scene.Id switch
        {
            "konbini" => KonbiniFixtures,
            "station" => StationFixtures,
            _ => KowloonFixtures,
        };
        var transferred = new HashSet<string>(StringComparer.Ordinal);
        if (scene.Id == "konbini")
            transferred.UnionWith(["Lights/vending", "Lights/spill0", "Lights/spill1"]);
        foreach (FixtureGroup group in groups)
        {
            List<(List<TownDraw> Owner, int Index, TownDraw Draw)> fixtures = [];
            AddFixtures(_static);
            foreach (TownActor actor in _actors)
                AddFixtures(actor.Draws);
            SceneLight[] sources = lights.Where(light => group.Lights.Contains(light.Name, StringComparer.Ordinal)).ToArray();
            if (fixtures.Count != group.Count || sources.Length != group.Lights.Length)
                throw new InvalidDataException($"Unexpected Machi fixture mapping {scene.Id}/{group.Mesh}: {fixtures.Count} meshes and {sources.Length} lights.");
            var parts = fixtures.Select(fixture => SplitFixture(fixture.Draw, group.Downward)).ToArray();
            double area = parts.Sum(part => part.Area);
            if (parts.Any(part => part.Area <= 0))
                throw new InvalidDataException($"No emitting surface for {scene.Id}/{group.Mesh}.");

            Vector3 flux = Vector3.Zero;
            foreach (SceneLight light in sources)
            {
                double solidAngle = light.Outer == -1 ? 4 * Math.PI : Math.Tau * (1 - (light.Inner + light.Outer) / 2);
                flux += light.Color * (float)(light.Intensity * solidAngle);
                transferred.Add(light.Name);
            }
            if (group.Tint is { } tint)
                flux = TownColors.Tint(flux, tint);
            else if (group.Donor is not null && fixtures[0].Draw.Emission is { } donor && TownColors.Luminance(donor) > 0)
                flux = donor * (float)(TownColors.Luminance(flux) / TownColors.Luminance(donor));
            Vector3 emission = flux / (float)(Math.PI * area);
            for (int i = fixtures.Count - 1; i >= 0; i--)
            {
                (List<TownDraw> owner, int index, TownDraw draw) = fixtures[i];
                (double _, int[] active, int[] inactive) = parts[i];
                Vector3 color = draw.Emission is null ? new((float)group.Base) : draw.Color;
                owner[index] = draw with { Geometry = draw.Geometry with { Indices = active }, Kind = 11, Gain = 1, Color = color, Emission = emission };
                if (inactive.Length != 0)
                    owner.Insert(index + 1, draw with { Geometry = draw.Geometry with { Indices = inactive }, Kind = 0, Gain = 1, Color = color, Emission = null });
            }

            void AddFixtures(List<TownDraw> draws)
            {
                string material = "machi:glow:" + group.Role;
                for (int i = 0; i < draws.Count; i++)
                {
                    TownDraw draw = draws[i];
                    if ((draw.Name == group.Mesh || draw.Name == group.Donor) && draw.MaterialName == material)
                        fixtures.Add((draws, i, draw));
                }
            }
        }
        lights.RemoveAll(light => transferred.Contains(light.Name));
    }

    private static (double Area, int[] Active, int[] Inactive) SplitFixture(TownDraw draw, bool downward)
    {
        TownGeometry mesh = draw.Geometry;
        var active = new List<int>();
        var inactive = new List<int>();
        double area = 0;
        int handedness = Math.Sign(draw.Transform.GetDeterminant());
        for (int i = 0; i < mesh.Indices.Length; i += 3)
        {
            int first = mesh.Indices[i];
            int second = mesh.Indices[i + 1];
            int third = mesh.Indices[i + 2];
            Vector3 a = Vector3.Transform(mesh.Positions[first], draw.Transform);
            Vector3 b = Vector3.Transform(mesh.Positions[second], draw.Transform);
            Vector3 c = Vector3.Transform(mesh.Positions[third], draw.Transform);
            Vector3 cross = Vector3.Cross(b - a, c - a);
            double twiceArea = cross.Length();
            if (twiceArea <= 1e-10 || (downward && cross.Y * handedness >= -twiceArea * 1e-6))
            {
                inactive.AddRange([first, second, third]);
            }
            else
            {
                area += twiceArea / 2;
                active.AddRange([first, second, third]);
            }
        }
        return (area, active.ToArray(), inactive.ToArray());
    }

    private sealed record FixtureGroup(string Mesh, string? Donor, string Role, int Count, bool Downward, double Base,
        string[] Lights, (int Hex, double Gain)? Tint);
}
