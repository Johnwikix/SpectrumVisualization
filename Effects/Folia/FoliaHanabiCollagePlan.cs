using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

internal static partial class FoliaHanabiCollagePlan
{
    internal readonly record struct Rect(double X, double Y, double Width, double Height);
    internal sealed record OpeningCard(string Title, string Artist);
    internal readonly record struct Input(string Seed, string Family, bool IsBridge, string Block, int ShotNumber, Rect Bounds,
        Rect Screen, Func<double, Rect>? ScreenAt, double Unit, FoliaHanabiColorPalette Palette, double EnterAt, double ExitAt,
        double ExitDuration, double Start, double End, string? Keyword, string[] Motifs, FoliaHanabiBurstEvent[] Bursts,
        FoliaHanabiLaunchEvent[] Launches, string? Previous, OpeningCard? Opening, double Amount = 1, string[]? Icons = null);

    internal readonly record struct Item(string Kind, string Style, double X, double Y, double At, string? Label = null,
        double? Width = null, double? Height = null, double Size = 0, double? Length = null, double? Thickness = null,
        double Rotation = 0, int? Color = null, double Bar = 0, double Speed = 0, double Rise = 0, double Direction = 0,
        double Alpha = 1, double Duration = 0, double? ExitAt = null, double? ExitDuration = null,
        double ToX = 0, double ToY = 0, bool Front = false, bool Dark = false, double Sway = 0);

    internal sealed record Plan(string? Recipe, Item[] Items)
    {
        internal double End
        {
            get
            {
                double end = double.NegativeInfinity;
                foreach (ref readonly var item in Items.AsSpan())
                    end = Math.Max(end, item.ExitAt is { } exit ? exit + item.ExitDuration!.Value + .05 : item.At + item.Duration + .55);
                return end;
            }
        }

        internal FoliaHanabiCollage[] Build(FoliaTextAtlas atlas)
        {
            var result = new FoliaHanabiCollage[Items.Length];
            for (int i = 0; i < result.Length; i++)
                result[i] = FoliaHanabiCollage.Create(Items[i], atlas);
            return result;
        }
    }

    private static readonly string[] Shapes = ["heart", "star", "sparkle", "flower", "cloud", "ribbon", "cat"];
    private static readonly string[] Strips = ["film", "cut", "lace"];
    private static readonly string[] Bubbles = ["♡", "!!", "♪", "LOVE", "yay!", "(≧▽≦)", "☆彡"];
    private static readonly string[] WindowTitles = ["♡ hanabi.exe", "♪ lyric.txt", "✦ night_sky.png", "☆ summer.mp3", "♡ kirakira.app"];
    private static readonly int[] IconInks = [0xff5fa2, 0x3fb2ff, 0xffa31a, 0x9b6bff, 0x2ec9a0];

    internal static string? PickKeyword(FoliaPreparedLine? line)
    {
        if (line == null)
            return null;
        string text = line.Source.Text;
        var trimmed = FoliaLyricLayoutWords.Trim(text);
        int count = 0;
        for (var remaining = trimmed; !remaining.IsEmpty;)
        {
            int length = StringInfo.GetNextTextElementLength(remaining);
            if (!FoliaLyricLayoutWords.Trim(remaining[..length]).IsEmpty)
                count++;
            remaining = remaining[length..];
        }
        if (count is >= 2 and <= 5)
            return Shout(trimmed);
        if (line.Glyphs.Length == 0)
            return null;

        var best = ReadOnlySpan<char>.Empty;
        int longest = 0;
        int[] offsets = FoliaWordSegmentation.Boundaries(text);
        for (int i = 1; i < offsets.Length; i++)
        {
            var segment = text.AsSpan(offsets[i - 1], offsets[i] - offsets[i - 1]);
            if (segment.IsWhiteSpace() || char.IsPunctuation(segment[0]))
                continue;
            var word = FoliaLyricLayoutWords.Trim(segment);
            int length = 0;
            for (var remaining = word; !remaining.IsEmpty; remaining = remaining[StringInfo.GetNextTextElementLength(remaining)..])
                length++;
            if (length is >= 2 and <= 10 && length > longest)
            {
                best = word;
                longest = length;
            }
        }
        return best.IsEmpty ? null : Shout(best);
    }

    private static unsafe string Shout(ReadOnlySpan<char> text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.Value is '\'' or '’' or '-' or ' ' || Rune.GetUnicodeCategory(rune) is UnicodeCategory.DecimalDigitNumber
                or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber)
                continue;
            int status = 0;
            if (GetScript(rune.Value, ref status) != 25 || status > 0)
                return text.ToString();
        }
        // The source uses full Unicode uppercasing, including ligatures and sharp s.
        int capacity = checked(text.Length * 3);
        char[]? rented = null;
        Span<char> upper = capacity <= 128 ? stackalloc char[capacity] : (rented = ArrayPool<char>.Shared.Rent(capacity));
        try
        {
            int status = 0;
            byte invariant = 0;
            fixed (char* source = text, destination = upper)
            {
                int length = ToUpper(destination, upper.Length, source, text.Length, &invariant, ref status);
                if (status > 0)
                    throw new InvalidOperationException($"Hanabi keyword casing failed with ICU status {status}.");
                return upper[..length].ToString();
            }
        }
        finally
        {
            if (rented != null)
                ArrayPool<char>.Shared.Return(rented);
        }
    }

    [LibraryImport("icuuc.dll", EntryPoint = "uscript_getScript")]
    private static partial int GetScript(int codePoint, ref int status);

    [LibraryImport("icuuc.dll", EntryPoint = "u_strToUpper")]
    private static unsafe partial int ToUpper(char* destination, int destinationLength, char* source,
        int sourceLength, byte* locale, ref int status);

    internal static Plan Create(in Input input, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (input.Amount <= 0)
            return new(null, []);
        var shot = input;
        var random = new FoliaNativeStageText.Random(FoliaShotTimeline.Seed(shot.Seed + ":collage"));
        string recipe = shot.IsBridge && shot.Opening != null ? "opening" : ChooseRecipe(shot.Family, shot.IsBridge, shot.Previous, ref random);
        var bounds = shot.Bounds;
        var screen = shot.Screen;
        double unit = shot.Unit, amount = shot.Amount;
        var items = new List<Item>();
        int accent = shot.Palette.Accent;
        int[] candy = [0xffb3d1, 0xb8f2e6, 0xfff1a8, 0xd7c4ff, 0xffc9a8, 0xa8dcff,
            FoliaHanabiColor.Mix(accent, 0xffffff, .45), FoliaHanabiColor.Mix(shot.Palette.Sparks.Length > 1 ? shot.Palette.Sparks[1] : accent, 0xffffff, .45)];
        string[] motifs = shot.Motifs.Length > 0 ? shot.Motifs : ["HANABI", "花火"];
        double railGap = unit * .14;
        double cx = bounds.X + bounds.Width / 2, cy = bounds.Y + bounds.Height / 2, sx = screen.X + screen.Width / 2;
        double ClampX(double x, double padding) => Clamp(x, screen.X + railGap * .5 + padding, screen.X + screen.Width - padding);
        double ClampY(double y, double padding) => Clamp(y, screen.Y + padding, screen.Y + screen.Height - padding);
        int Sign() => random.Next() < .5 ? -1 : 1;
        T Pick<T>(ReadOnlySpan<T> values) => values[(int)Math.Floor(random.Next() * values.Length) % values.Length];
        string Label(ReadOnlySpan<string> values) => Pick(values);
        int Color() => Pick<int>(candy);
        double StickerSize() => unit * (.065 + random.Next() * .04);
        int Count(double basis, int minimum = 1) => Math.Max(minimum, FoliaHanabiColor.Round(basis * amount));
        Item Exit(Item item) => item with { ExitAt = shot.ExitAt, ExitDuration = shot.ExitDuration };

        Item Sticker(string shape, double x, double y, double size, double delay, string? label = null) =>
            Exit(new("sticker", shape, ClampX(x, size * .6), ClampY(y, size * .6), shot.EnterAt + delay,
                label, Size: size, Rotation: (random.Next() - .5) * .7, Color: Color(), Front: true));

        (double X, double Y) Corner(int index, double distance)
        {
            int dx = index is 0 or 3 ? -1 : 1;
            int dy = index < 2 ? -1 : 1;
            return ((dx < 0 ? bounds.X : bounds.X + bounds.Width) + dx * distance,
                (dy < 0 ? bounds.Y : bounds.Y + bounds.Height) + dy * distance * .6);
        }

        Item Strip(string style, int side, double delay)
        {
            double thickness = Math.Max(style == "cut" ? 14 : 18, unit * (style switch { "film" => .075, "cut" => .045, _ => .06 }));
            double gap = unit * .05 + thickness / 2;
            double y = side < 0 ? bounds.Y - gap : bounds.Y + bounds.Height + gap;
            double length = Math.Sqrt(screen.Width * screen.Width + screen.Height * screen.Height) * 1.25;
            return Exit(new("strip", style, sx, ClampY(y, thickness), shot.EnterAt + delay,
                Length: length, Thickness: thickness, Rotation: side * (.06 + random.Next() * .1), Color: Color(),
                Speed: Sign() * unit * (style == "film" ? .12 : .05) * (.8 + random.Next() * .4), Direction: Sign()));
        }

        Item? Echo(bool vertical, int side, double alpha)
        {
            string text = shot.Keyword ?? Label(motifs);
            if (FoliaLyricLayoutWords.Trim(text).IsEmpty)
                return null;
            double size = unit * (vertical ? .11 : .13);
            if (!vertical)
            {
                double y = side < 0 ? bounds.Y - size * .75 : bounds.Y + bounds.Height + size * .75;
                return Exit(new("echo", "x", sx, ClampY(y, size * .5), shot.EnterAt - .15, text, screen.Width * 1.3, size * 1.25,
                    size, Rotation: (random.Next() - .5) * .08, Color: random.Next() < .5 ? shot.Palette.Paper : Color(), Speed: side * unit * .07, Alpha: alpha));
            }
            double width = size * Math.Max(1, StringInfo.ParseCombiningCharacters(text).Length) * .9 + size * .4;
            double free = (screen.Width - bounds.Width) / 2;
            double x = side < 0 ? bounds.X - width * .55 : bounds.X + bounds.Width + width * .55;
            x = Clamp(free > width * .6 ? x : side < 0 ? double.NegativeInfinity : double.PositiveInfinity,
                screen.X + railGap + width * .5, screen.X + screen.Width - unit * .06 - width * .5);
            return Exit(new("echo", "y", x, cy, shot.EnterAt - .15, text, width, screen.Height * 1.3, size,
                Color: random.Next() < .5 ? shot.Palette.Paper : Color(), Speed: side * unit * .06, Alpha: alpha));
        }

        Item Patch(double pad, double offset, string pattern, double delay)
        {
            bool dark = shot.Block is "none" or "outline" or "marker";
            return Exit(new("patch", pattern, cx + offset * Sign(), cy + offset * Sign() * .6, shot.EnterAt + delay,
                Width: bounds.Width + pad * 2, Height: bounds.Height + pad * 2, Rotation: (random.Next() - .5) * .09,
                Color: dark ? 0x1d1838 : Color(), Dark: dark));
        }

        Item Tape(int index, double delay, in Rect card)
        {
            double length = unit * (.12 + random.Next() * .04);
            double x = index is 0 or 3 ? card.X : card.X + card.Width, y = index < 2 ? card.Y : card.Y + card.Height;
            int diagonal = index is 0 or 2 ? -1 : 1;
            double rotation = diagonal * (.62 + random.Next() * .2);
            int color = Color();
            return Exit(new("tape", Label(["stripe", "dot", "check"]), x, y, shot.EnterAt + delay,
                Width: length * .3, Length: length, Rotation: rotation, Color: color));
        }

        Item NumberedLabel(double delay)
        {
            double size = Math.Max(12, unit * .026);
            string number = (shot.ShotNumber + 1).ToString("D2", CultureInfo.InvariantCulture);
            string text = random.Next() < .5 ? "No." + number : "#" + number + " " + Label(["♪", "♡", "✦"]);
            var at = Corner(3, size * .4);
            int color = Color();
            return Exit(new("label", "", ClampX(at.X + size * 2.2, size * 3), ClampY(at.Y + size * .9, size), shot.EnterAt + delay,
                text, Size: size, Rotation: (random.Next() - .5) * .2, Color: color));
        }

        switch (recipe)
        {
            case "scrapbook":
            {
                double pad = unit * .045;
                var card = Patch(pad, unit * .012, Label(["grid", "dots", "gingham"]), -.12);
                items.Add(Patch(pad * .6, unit * .04, "plain", -.2));
                items.Add(card);
                double width = card.Width!.Value, height = card.Height!.Value;
                var around = new Rect(card.X - width / 2, card.Y - height / 2, width, height);
                int first = (int)Math.Floor(random.Next() * 2);
                items.Add(Tape(first, .05, around));
                items.Add(Tape(first + 2, .12, around));
                for (int k = 0; k < Count(1.5); k++)
                {
                    var at = Corner((first + 1 + k * 2) % 4, unit * .03);
                    items.Add(Sticker(Label(Shapes), at.X, at.Y, StickerSize(), .25 + k * .1));
                }
                items.Add(NumberedLabel(.3));
                break;
            }
            case "strips":
            {
                int side = Sign();
                string first = Label(Strips);
                items.Add(Strip(first, side, -.1));
                if (amount >= .75)
                {
                    ReadOnlySpan<string> others = first switch { "film" => ["cut", "lace"], "cut" => ["film", "lace"], _ => ["film", "cut"] };
                    items.Add(Strip(Label(others), -side, .05));
                }
                for (int k = 0; k < Count(2); k++)
                {
                    var at = Corner((k * 2 + (side < 0 ? 1 : 0)) % 4, unit * .04);
                    items.Add(Sticker(k % 2 == 0 ? "sparkle" : "star", at.X, at.Y, StickerSize() * .85, .2 + k * .12));
                }
                break;
            }
            case "echo":
            {
                bool vertical = screen.Width - bounds.Width > unit * .5;
                var first = Echo(vertical, -1, .3);
                var second = Echo(vertical, 1, .3);
                if (first is { } one) items.Add(one);
                if (second is { } two && amount >= .75) items.Add(two);
                var at = Corner(1, unit * .04);
                items.Add(Sticker("bubble", at.X, at.Y, StickerSize() * 1.6, .3, Label(Bubbles)));
                break;
            }
            case "window":
            {
                double pad = unit * .05, bar = Math.Max(16, unit * .04);
                double width = bounds.Width + pad * 2, height = bounds.Height + pad * 2 + bar;
                double rotation = (random.Next() - .5) * .05;
                items.Add(Exit(new("window", "", cx, cy - bar / 2, shot.EnterAt - .18, Label(WindowTitles), width, height, Rotation: rotation, Bar: bar)));
                for (int k = 0; k < Count(2); k++)
                {
                    var at = Corner(k == 0 ? 0 : 2, unit * .035);
                    items.Add(Sticker(Label(Shapes), at.X, at.Y, StickerSize(), .25 + k * .12));
                }
                break;
            }
            case "stickerbomb":
            {
                for (int k = 0; k < Count(4, 2); k++)
                {
                    var at = Corner(k % 4, unit * (.03 + .03 * Math.Floor(k / 4d)));
                    double jitter = unit * .03;
                    items.Add(Sticker(Label(Shapes), at.X + (random.Next() - .5) * jitter, at.Y + (random.Next() - .5) * jitter, StickerSize(), .15 + k * .08));
                }
                var bubble = Corner((int)Math.Floor(random.Next() * 4), unit * .09);
                items.Add(Sticker("bubble", bubble.X, bubble.Y, StickerSize() * 1.5, .4, Label(Bubbles)));
                break;
            }
            case "quiet":
            {
                if (Echo(false, Sign(), .16) is { } row)
                    items.Add(row);
                var at = Corner((int)Math.Floor(random.Next() * 4), unit * .03);
                items.Add(Sticker("sparkle", at.X, at.Y, StickerSize() * .7, .35));
                break;
            }
            case "opening":
            {
                var opening = shot.Opening!;
                bool hasArtist = opening.Artist.Length > 0;
                int titleLength = StringInfo.ParseCombiningCharacters(opening.Title).Length;
                double leave = Math.Max(shot.Start + 1.2, shot.End - .7);
                double size = Math.Min(unit * .11, screen.Width * .5 / Math.Max(4, titleLength * .62));
                double width = Math.Min(screen.Width * .72, Math.Max(unit * .6, size * titleLength * .7 + unit * .2));
                double bar = Math.Max(16, unit * .045), height = size * 1.9 + bar + (hasArtist ? unit * .06 : 0);
                double y = screen.Y + screen.Height * .42, at = shot.Start + .25;
                items.Add(new("window", "", sx, y, at, "♪ now playing", width, height, Rotation: -.02, Bar: bar, ExitAt: leave, ExitDuration: .5));
                items.Add(new("headline", "", sx, y + bar / 2 - (hasArtist ? unit * .02 : 0), at + .18, opening.Title,
                    Size: size, Rotation: -.03, Color: Color(), ExitAt: leave, ExitDuration: .5));
                if (hasArtist)
                    items.Add(new("label", "", sx, y + height / 2 - unit * .045, at + .4, opening.Artist,
                        Size: Math.Max(12, unit * .028), Rotation: .02, Color: Color(), ExitAt: leave, ExitDuration: .5));
                var card = new Rect(sx - width / 2, y - height / 2, width, height);
                for (int k = 0; k < 4; k++)
                {
                    double x = k is 0 or 3 ? card.X : card.X + card.Width, cornerY = k < 2 ? card.Y : card.Y + card.Height;
                    var sticker = Sticker(Label(["heart", "star", "ribbon", "sparkle"]), x, cornerY, unit * .075, 0);
                    items.Add(sticker with { At = at + .3 + k * .08, ExitAt = leave, ExitDuration = .5 });
                }
                int floaters = Count(5, 2);
                for (int k = 0; k < floaters; k++)
                {
                    string shape = Label(["heart", "star", "sparkle"]);
                    double x = screen.X + screen.Width * (.1 + random.Next() * .8);
                    double rise = screen.Height * (1.25 + random.Next() * .3);
                    double floaterSize = unit * (.045 + random.Next() * .04);
                    items.Add(new("floater", shape, x, screen.Y + screen.Height * 1.08,
                        shot.Start + .6 + (double)k / floaters * Math.Max(.5, shot.End - shot.Start - 1.5), Size: floaterSize,
                        Color: Color(), Rise: rise, Duration: 3.4 + random.Next() * 1.4, Sway: unit * (.02 + random.Next() * .03)));
                }
                break;
            }
            case "bridge":
            {
                var film = Strip("film", 1, 0);
                items.Add(film with { Y = screen.Y + screen.Height * (.62 + random.Next() * .12), At = shot.Start + .1 });
                int floaters = Count(7, 3);
                double span = Math.Max(.5, shot.End - shot.Start);
                for (int k = 0; k < floaters; k++)
                {
                    double at = shot.Start + (double)k / floaters * span * .8 + random.Next() * .3;
                    string shape = Label(["heart", "star", "sparkle", "flower"]);
                    double x = screen.X + screen.Width * (.08 + random.Next() * .84);
                    double rise = screen.Height * (1.25 + random.Next() * .3), size = unit * (.05 + random.Next() * .05);
                    items.Add(new("floater", shape, x, screen.Y + screen.Height * 1.08, at, Size: size, Color: Color(),
                        Rise: rise, Duration: 3.2 + random.Next() * 1.6, Sway: unit * (.02 + random.Next() * .03)));
                }
                break;
            }
        }

        string[] icons = shot.Icons is { Length: > 0 } available ? available : ["Flower"];
        int iconTurn = (int)Math.Floor(random.Next() * icons.Length);
        string NextIcon() => icons[iconTurn++ % icons.Length];
        if (recipe != "opening")
        {
            int burstLimit = Math.Min(shot.Bursts.Length, shot.IsBridge ? 9 : 1);
            for (int i = 0; i < burstLimit; i += 2)
            {
                token.ThrowIfCancellationRequested();
                var burst = shot.Bursts[i];
                if (random.Next() > Math.Min(1, .55 + .35 * amount))
                    continue;
                double size = unit * (shot.IsBridge ? .1 : .115) * (.9 + random.Next() * .25);
                var view = shot.ScreenAt?.Invoke(burst.At + .35) ?? screen;
                double half = size * .6;
                double left = view.X + railGap * .5 + half, right = view.X + view.Width - half - size * .3;
                double top = view.Y + size * .8, bottom = view.Y + view.Height * .8;
                bool preferRight = shot.IsBridge ? burst.X > sx : burst.X >= cx;
                int sign = preferRight ? 1 : -1;
                (double X, double Y) spot;
                if (shot.IsBridge)
                {
                    double radius = burst.Spec.Radius * unit * burst.Scale;
                    spot = (burst.X + sign * radius * .45, burst.Y - radius * .35);
                }
                else
                {
                    var beside = Beside(sign);
                    var other = Beside(-sign);
                    var above = (X: cx + (random.Next() - .5) * bounds.Width * .3, Y: bounds.Y - size * .75);
                    spot = Fits(beside) ? beside : Fits(other) ? other : Fits(above) ? above : beside;
                }
                string icon = NextIcon();
                int color = Pick<int>(IconInks);
                items.Add(new("pop", icon, Clamp(spot.X, left, Math.Max(left, right)), Clamp(spot.Y, top, Math.Max(top, bottom)),
                    burst.At + .04, Size: size, Rotation: sign * (.08 + random.Next() * .18), Color: color, Duration: 1.3));

                (double X, double Y) Beside(int direction) => (direction > 0 ? bounds.X + bounds.Width + half + size * .3 : bounds.X - half - size * .3,
                    bounds.Y + size * .2);
                bool Fits((double X, double Y) point) => point.X >= left && point.X <= right && point.Y >= top && point.Y <= bottom;
            }
        }
        for (int i = 0; i < Math.Min(2, shot.Launches.Length); i++)
        {
            var launch = shot.Launches[i];
            if (random.Next() > .45 + .25 * amount)
                continue;
            items.Add(new("whoosh", NextIcon(), launch.FromX, launch.FromY, launch.At, Size: Math.Max(18, unit * .055),
                Color: Pick<int>(IconInks), Duration: launch.Duration, ToX: launch.ToX, ToY: launch.ToY));
        }

        token.ThrowIfCancellationRequested();
        return new(recipe, items.ToArray());
    }

    private static string ChooseRecipe(string family, bool bridge, string? previous, ref FoliaNativeStageText.Random random)
    {
        if (bridge)
            return "bridge";
        ReadOnlySpan<string> preferred = family switch
        {
            "uchiage" or "obi" => family == "uchiage" ? ["strips", "scrapbook", "stickerbomb"] : ["strips", "scrapbook", "echo"],
            "kiku" => ["echo", "strips", "window"],
            "botan" => ["stickerbomb", "scrapbook", "window"],
            "yanagi" => ["quiet", "echo"],
            "senrin" => ["stickerbomb", "strips", "scrapbook"],
            "hoshikuzu" => ["window", "quiet", "stickerbomb"],
            "senko" => ["window", "echo", "strips"],
            "senkohanabi" => ["quiet", "scrapbook"],
            "shakudama" => ["echo", "strips", "stickerbomb"],
            _ => ["scrapbook", "strips", "stickerbomb"],
        };
        Span<int> choices = stackalloc int[3];
        int count = 0;
        for (int i = 0; i < preferred.Length; i++)
            if (preferred[i] != previous)
                choices[count++] = i;
        double roll = random.Next() * (count * (count + 1) / 2d);
        for (int i = 0; i < count; i++)
        {
            roll -= count - i;
            if (roll < 0)
                return preferred[choices[i]];
        }
        return preferred[choices[0]];
    }

    private static double Clamp(double value, double low, double high) => value < low ? low : value > high ? high : value;
}
