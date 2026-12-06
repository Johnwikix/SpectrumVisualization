using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

// Original selection and ranking from Zilux2 web/src/ui/keywords.ts (MIT).
internal sealed partial class WenflashKeywords
{
    private static readonly HashSet<string> StopWords = new(
        ("the and you your that this with for have are was were not but all can out get got just like love know "
        + "from what when how why who she her him his they them will would could should about there here then than "
        + "into over also still even only some 我的 你的 他的 她的 我们 你们 他们 因为 所以 如果 但是 就是 一个 这个 那个 "
        + "什么 怎么 现在 可以 还是 已经 没有 不是 自己 这样 那样 时候 真的 其实 不要 一起 知道 觉得 应该 一直 开始 不想 "
        + "的 了 吗 呢 啊 吧 哦 呀 是 我 你 他 她 它 们 在 有 不 就 也 还 又 把 被 给 让 对 和 跟 从 到 去 来")
        .Split(' '), StringComparer.Ordinal);

    private readonly (string Text, bool Latin, Vector3 Color)[] _words;

    internal WenflashKeywords(FoliaLine[] lines, Vector3[] palette, CancellationToken token)
    {
        var counts = new Dictionary<string, (string Text, bool Latin, int Count)>(StringComparer.Ordinal);
        foreach (var line in lines)
        {
            token.ThrowIfCancellationRequested();
            foreach (Match match in LatinWords().Matches(line.Text))
                Add(counts, match.Value, true);
            foreach (Match match in CjkRun().Matches(line.Text))
            {
                string run = match.Value;
                for (int length = 2; length <= 3; length++)
                    for (int first = 0; first + length <= run.Length; first++)
                        Add(counts, run.Substring(first, length), false);
            }
        }
        var words = new List<(string Text, bool Latin, Vector3 Color)>(12);
        foreach (var entry in counts.Values.Where(static item => item.Count >= 2)
            .OrderByDescending(static item => item.Count * (item.Latin ? 1.6 : 1) * Math.Min(2.2, item.Text.Length / 2d)))
        {
            if (words.Count == 12) break;
            bool overlap = false;
            foreach (var chosen in words)
                if (chosen.Latin == entry.Latin && (chosen.Text.Contains(entry.Text, StringComparison.Ordinal)
                    || entry.Text.Contains(chosen.Text, StringComparison.Ordinal)))
                {
                    overlap = true;
                    break;
                }
            if (overlap) continue;
            int colorIndex = (words.Count % 3) switch { 0 => 1, 1 => 0, _ => 2 };
            words.Add((entry.Text, entry.Latin, palette[colorIndex % palette.Length]));
        }
        _words = words.ToArray();
    }

    private static void Add(Dictionary<string, (string Text, bool Latin, int Count)> counts, string text, bool latin)
    {
        string key = latin ? text.ToLowerInvariant() : text;
        if (StopWords.Contains(key)) return;
        if (!counts.TryGetValue(key, out var previous))
            counts.Add(key, (text, latin, 1));
        else
            counts[key] = (previous.Text, previous.Latin, previous.Count + 1);
    }

    internal Vector3? Color(string line, int first, int last)
    {
        ReadOnlySpan<char> text = line.AsSpan();
        foreach (var word in _words)
        {
            int from = 0;
            while (from < last)
            {
                int relative = text[from..].IndexOf(word.Text, StringComparison.OrdinalIgnoreCase);
                if (relative < 0) break;
                int start = from + relative, end = start + word.Text.Length;
                if (start >= last) break;
                if (end > first && (!word.Latin
                    || (start == 0 || !char.IsLetterOrDigit(text[start - 1]))
                    && (end == text.Length || !char.IsLetterOrDigit(text[end]))))
                    return word.Color;
                from = start + 1;
            }
        }
        return null;
    }

    [GeneratedRegex("[A-Za-z][A-Za-z'’]{2,}", RegexOptions.CultureInvariant)]
    private static partial Regex LatinWords();

    [GeneratedRegex("[㐀-鿿぀-ヿ가-힯]+", RegexOptions.CultureInvariant)]
    private static partial Regex CjkRun();
}
