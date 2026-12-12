using System;

namespace WinExSpectrumTest.Effects.Folia;

internal sealed unsafe partial class FoliaGpuEffect
{
    private float _overprintOpacity;
    private double _overprintPosition;

    private static float OverprintFadeStep(double elapsed) => (float)Math.Clamp(elapsed / .2, 0, 1);

    private void BeginOverprintFrame(in FoliaSceneRequest request, double elapsed, bool stopped)
    {
        if (_overprintOpacity <= 0 || !stopped && ShowsSong(request.Song)) return;
        _overprintOpacity = _count == 0 ? 0 : Math.Max(0, _overprintOpacity - OverprintFadeStep(elapsed));
    }

    private int WriteOverprint(Span<FoliaInstance> instances, float width, float height, float inset,
        int anchor, int? subtitleSize, double elapsed)
    {
        var atlas = _atlas!;
        if (_lyricsVisible)
        {
            _overprintPosition = _stagePosition;
            _overprintOpacity = atlas.Lines.Length == 0 ? 0 : Math.Min(1, _overprintOpacity + OverprintFadeStep(elapsed));
        }
        else if (_overprintOpacity > 0)
        {
            // Keep the same lyric pose and atlas until the outgoing print has faded.
            anchor = FoliaLyricLayout.FindLine(atlas.Lines, _overprintPosition);
        }
        if (anchor < 0 || _overprintOpacity <= 0) return 0;

        var painter = new FoliaPainter(instances, width, height, inset);
        var palette = _song!.Palette;
        float stageHeight = painter.UsableHeight;
        if (subtitleSize is int size)
        {
            float reserved = 2.35f * LyricSubtitleLayout.FontSize(size, width) + LyricSubtitleLayout.BottomMargin(stageHeight);
            stageHeight -= Math.Min(stageHeight * .4f, reserved);
        }
        _activeScene!.Scene.Plan!.Overprint!.Write(ref painter, anchor, _overprintPosition,
            _activeRequest.Scale, stageHeight, _settings.FoliaCameraMotion, palette);
        if (subtitleSize is int font)
            FoliaLyricLayout.Subtitle(ref painter, atlas, atlas.Timeline.FindActive(anchor, _overprintPosition),
                palette[1], palette[2], font);
        if (_overprintOpacity < 1) painter.FadeFrom(0, _overprintOpacity);
        return painter.Count;
    }
}
