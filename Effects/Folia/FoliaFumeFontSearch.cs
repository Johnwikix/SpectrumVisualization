using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Runs the reference font-fit trials over code-point advances.</summary>
internal static class FoliaFumeFontSearch
{
    internal readonly record struct Advance(double Width, bool NewLine);

    internal static Advance[] Measure(string text, IReadOnlyDictionary<string, FoliaGlyph> glyphs, CancellationToken token)
    {
        var values = new List<Advance>(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            if ((values.Count & 255) == 0)
                token.ThrowIfCancellationRequested();
            values.Add(new(FoliaLyricLayoutMetrics.Advance(glyphs, rune.ToString()), rune.Value == '\n'));
        }
        return values.ToArray();
    }

    internal static double Fit(Advance[] advances, double width, bool hero, double scale, double density)
    {
        double low = hero ? 18 : 10, high = hero ? 58 : 30, best = 0;
        for (int iteration = 0; iteration < 8; iteration++)
        {
            double size = (low + high) / 2 * scale * density;
            if (CountLines(advances, size, width, 2) <= 1)
            {
                best = size;
                low = (low + high) / 2;
            }
            else high = (low + high) / 2;
        }
        return best > 0 ? best : (hero ? 18 : 10) * scale * density;
    }

    internal static int CountLines(Advance[] advances, double size, double width, int limit = int.MaxValue)
    {
        int start = 0, completed = 0;
        double advance = 0;
        for (int i = 0; i < advances.Length; i++)
        {
            if (advances[i].NewLine)
            {
                if (++completed >= limit) return completed;
                start = i + 1;
                advance = 0;
                continue;
            }
            double next = advances[i].Width * size;
            if (i > start && advance + next > width)
            {
                if (++completed >= limit) return completed;
                start = i;
                advance = 0;
            }
            advance += next;
        }
        if (start < advances.Length || completed == 0) completed++;
        return completed;
    }
}
