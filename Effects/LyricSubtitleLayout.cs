using System;
using WinExSpectrumTest.Effects.Folia;

namespace WinExSpectrumTest.Effects;

/// <summary>Shared bottom-subtitle layout metrics so Folia, Aurora and Sonic stay visually consistent.</summary>
internal static class LyricSubtitleLayout
{
    internal const string DefaultFontFamily = Model.AppSettings.SubtitleDefaultFontFamily;
    internal const int DefaultFontWeight = 300;
    internal const float TranslationFontScale = 0.82f;
    internal const float MaxWidthRatio = 0.85f;
    internal const float OriginalOpacity = 0.90f;
    internal const float TranslationOpacity = 0.85f;
    internal const float MaxBottomInsetRatio = 0.45f;

    internal static float ClampBottomInset(float bottomInset, float height)
    {
        if (!float.IsFinite(bottomInset) || !float.IsFinite(height) || height <= 0f) return 0f;
        return Math.Clamp(bottomInset, 0f, Math.Max(0f, height * MaxBottomInsetRatio));
    }

    internal static float UsableHeight(float height, float bottomInset)
    {
        if (!float.IsFinite(height) || height <= 0f) return 1f;
        return Math.Max(1f, height - ClampBottomInset(bottomInset, height));
    }

    internal static float BaseFontSize(float width)
    {
        if (!float.IsFinite(width) || width <= 0f) return 16f;
        return Math.Clamp(width * 0.014f, 16f, 24f);
    }

    internal static float FontSize(float configuredSize, float width)
    {
        if (float.IsFinite(configuredSize) && configuredSize > 0f)
            return Math.Clamp(configuredSize, Model.AppSettings.SubtitleMinimumFontSize, Model.AppSettings.SubtitleMaximumFontSize);
        return BaseFontSize(width);
    }

    internal static float BottomMargin(float usableHeight) => Math.Min(24f, Math.Max(0f, usableHeight) * 0.04f);

    internal static float LineGap(float usableHeight, bool hasOriginal, bool hasTranslation, float fontSize = 0f)
    {
        if (!hasOriginal || !hasTranslation) return 0f;
        float heightCap = Math.Max(0f, usableHeight) * 0.02f;
        if (float.IsFinite(fontSize) && fontSize > 0f)
            return Math.Min(heightCap, Math.Clamp(fontSize * 0.22f, 4f, 12f));
        return Math.Min(5f, Math.Max(0f, usableHeight) * 0.015f);
    }

    internal static int FindLine(FoliaLine[] lines, double time)
    {
        int lo = 0, hi = lines.Length - 1, answer = -1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            if (lines[mid].Start <= time)
            {
                answer = mid;
                lo = mid + 1;
            }
            else
                hi = mid - 1;
        }
        return answer;
    }
}

/// <summary>Zero-allocation per-frame lookup reusing Folia's exact RenderEnd line activation rules.</summary>
internal struct LyricTimelineLookup
{
    private FoliaLine[]? _lines;
    private FoliaLineTimingIndex _index;

    internal int FindActive(FoliaLine[] lines, double time)
    {
        if (!ReferenceEquals(_lines, lines))
        {
            _lines = lines;
            _index = new FoliaLineTimingIndex(lines);
        }
        if (lines.Length == 0) return -1;
        int anchor = LyricSubtitleLayout.FindLine(lines, time);
        return anchor < 0 ? -1 : _index.FindActive(anchor, time);
    }
}
