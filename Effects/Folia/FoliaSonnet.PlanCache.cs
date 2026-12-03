using System.Runtime.CompilerServices;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed partial class FoliaSonnet
{
    private readonly record struct PlanKey(float Width, float Height, float Scale, string Family, int Weight);

    private static Shot[] ReadPlan(FoliaTextAtlas atlas, float width, float height, float scale, string family, int weight, CancellationToken token) =>
        FoliaPlanCache.Read<PlanKey, Shot[]>(atlas, new(width, height, scale, family, weight), token,
            static (owner, key, ct) => Plan(owner, key.Width, key.Height, key.Scale, key.Family, key.Weight, ct), RetainedBytes);

    private static long RetainedBytes(Shot[] shots)
    {
        // Conservative x64 object/array headers are included along with the full typed payload.
        long bytes = 96 + shots.Length * 8L;
        foreach (var shot in shots)
        {
            bytes += 224 + shot.Text.Length * 8L + shot.Cues.Length * 8L + shot.Frames.Length * (long)Unsafe.SizeOf<CameraFrame>()
                + shot.Graphics.RetainedBytes();
            foreach (var run in shot.Text)
                bytes += 152 + run.Glyphs.Length * (long)Unsafe.SizeOf<NativeGlyph>() + run.Decor.RetainedShapeBytes();
        }
        return bytes;
    }
}
