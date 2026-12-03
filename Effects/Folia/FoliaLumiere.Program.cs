using System;
using System.Threading;
using System.Numerics;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaLumiere
{
    private sealed record Shot(Profile Profile, double Start, double End);
    private long _atlasIdentity;
    private float _width, _height, _fontScale;
    private Profile _lead = null!;
    private FoliaLumiereGeometry _window = null!;
    private Vector2[] _sections = [];
    private Vector2 _span;
    private Vector4 _camera;

    internal void Prepare(FoliaTextAtlas atlas, float width, float height, float scale, string family, int weight, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (_atlasIdentity == atlas.Identity && width == _width && height == _height && scale == _fontScale)
            return;
        var program = FoliaLumiereShotPlanner.Compile(atlas.Lines, atlas.Seed, token);
        string seed = atlas.Seed + ":" + program.Id;
        double aspect = FoliaPlanNumber.FromSingle(width) / FoliaPlanNumber.FromSingle(height);
        var shots = new Shot[program.Shots.Length];
        for (int i = 0; i < shots.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var shot = program.Shots[i];
            string shotSeed = FormattableString.Invariant($"{seed}:{i}:{shot.Profile.Kind}");
            shots[i] = new(BuildProfile(shot.Profile, shotSeed, aspect), shot.Start, shot.End);
        }
        var window = FoliaLumiereGeometry.Compile(atlas, program, width, height, scale, token, out var decorInput);
        var decor = PlanDecor(program, decorInput, seed, aspect, token);
        var sections = new Vector2[program.Sections.Length];
        for (int i = 0; i < sections.Length; i++)
            sections[i] = new(Single(program.Sections[i].Start), Single(program.Sections[i].End));

        token.ThrowIfCancellationRequested();
        _shots = shots;
        _lead = shots[program.Lead].Profile;
        _window = window;
        _sections = sections;
        _span = new(Single(program.Start), Single(program.End));
        _motes = decor.Motes;
        _front = decor.Front;
        _echoes = decor.Echoes;
        _echoSize = decor.EchoSize;
        _hasOpening = decor.HasOpening;
        _opening = decor.Opening;
        _starBrightness = decor.Brightness;
        _stars = decor.Stars;
        _drops = decor.Drops;
        _bursts = decor.Bursts;
        _atlasIdentity = atlas.Identity;
        _width = width;
        _height = height;
        _fontScale = scale;
        GraphicsCount = TextCount = 0;
    }

    private static Profile BuildProfile(FoliaLumiereProfiles.Descriptor profile, string seed, double aspect)
    {
        var lights = FoliaLumiereLightCatalog.Build(profile.Kind, seed + ":light", aspect);
        var beams = new Vector4[lights.Beams.Length][];
        var heads = new FoliaLumiereArt.BeamPosition[beams.Length];
        for (int i = 0; i < beams.Length; i++)
        {
            var beam = lights.Beams[i];
            beams[i] = [Vector(beam.Origin), Vector(beam.Spread), Vector(beam.Streak), Vector(beam.Tint), Vector(beam.Gobo), Vector(beam.Sway), Vector(beam.Pulse)];
            heads[i] = new(beam.Origin.X, beam.Origin.Y, beam.Origin.Z);
        }
        var rng = FoliaLumiereShotPlanner.Random(seed + ":art");
        var art = FoliaLumiereArt.Build(profile.Kind, new(aspect, () => rng.Next()), heads);
        var paths = new Path[art.Paths.Length];
        for (int i = 0; i < paths.Length; i++)
        {
            var source = art.Paths[i];
            var points = new Vector2[source.Points.Length];
            for (int j = 0; j < points.Length; j++)
                points[j] = new(Single(source.Points[j][0]), Single(source.Points[j][1]));
            Vector2 dash = source.Dash is { } d ? new(Single(d[0]), Single(d[1])) : default;
            paths[i] = new(new(Single(source.Width), Single(source.Alpha), Single(source.Delay), Single(source.Span)), dash, points);
        }
        var nodes = new float[art.Nodes.Length][];
        for (int i = 0; i < nodes.Length; i++)
        {
            var node = art.Nodes[i];
            nodes[i] = [Single(node.At[0]), Single(node.At[1]), Single(node.Size), Single(node.Delay), Single(node.TwinklePhase)];
        }

        var region = profile.Region;
        var camera = profile.Camera;
        var decay = profile.Decay;
        float[] layout = [Single(region.Cx), Single(region.Cy), Single(region.Width), Single(region.Height), Single(profile.HeroSize),
            Single(camera.X), Single(camera.Y), Single(camera.Z), Single(lights.ArtGain), Single(decay.Strength), Single(decay.Delay)];
        var motes = profile.Motes;
        float[] moteValues = [Single(motes.Count), Single(motes.Min), Single(motes.Max), Single(motes.DriftX), Single(motes.DriftY),
            Single(motes.Swirl), Single(motes.Period), Single(motes.Twinkle), Single(motes.Ambient), Single(motes.Gain)];
        return new(profile.Kind, profile.Family, profile.Mood, profile.Typography, layout, beams, Vector(lights.FogA), Vector(lights.FogB),
            Vector(lights.Glare), Single(lights.GlareStreak), Vector(lights.Caustic), Vector(lights.Floor), Single(lights.FloorStrength),
            Vector(lights.Wave), Vector(lights.WaveArea), Single(lights.Shield), moteValues, paths, nodes);
    }

    private static Vector4 Vector(in FoliaLumiereLightCatalog.Quad value) => new(Single(value.X), Single(value.Y), Single(value.Z), Single(value.W));

    private Vector4 ResolveCamera(double time)
    {
        float start = _span.X, end = _span.Y;
        int section = 0;
        for (int i = 0; i < _sections.Length; i++)
            if (_sections[i].X <= time)
                section = i;
        if (_sections.Length > 0)
        {
            start = _sections[section].X;
            end = _sections[section].Y;
        }
        float progress = (1 - MathF.Cos(Math.Clamp((float)(time - start) / Math.Max(.001f, end - start), 0, 1) * MathF.PI)) * .5f;
        if (_sections.Length > 0 && (section & 1) != 0)
            progress = 1 - progress;
        float t = (float)time;
        float x = (MathF.Sin(t * .21f + .4f) * .6f + MathF.Sin(t * .53f + 1.9f) * .4f) * .006f;
        float y = (MathF.Cos(t * .17f + 1.1f) * .6f + MathF.Sin(t * .47f + .3f) * .4f) * .006f;
        return new(.5f + _lead.Layout[6] * progress + x, .5f + _lead.Layout[7] * progress + y,
            (1 + _lead.Layout[5] * progress) * (1 + .008f * MathF.Sin(t * .31f + .7f)), .004f * MathF.Sin(t * .13f + 2.1f));
    }
}
