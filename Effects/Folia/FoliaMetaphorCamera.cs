using System;
using System.Collections.Generic;
using System.Threading;
using Camera = WinExSpectrumTest.Effects.Folia.FoliaMetaphorProgram.Camera;
using Layout = WinExSpectrumTest.Effects.Folia.FoliaMetaphorLayout.Layout;
using Rect = WinExSpectrumTest.Effects.Folia.FoliaMetaphorLayout.Rect;
using Shot = WinExSpectrumTest.Effects.Folia.FoliaMetaphorProgram.Shot;
using Word = WinExSpectrumTest.Effects.Folia.FoliaMetaphorLayout.Word;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Hard-cut camera motion and visibility adjustments from Folia Metaphor.</summary>
internal static class FoliaMetaphorCamera
{
    internal readonly record struct Pose(double Time, double X, double Y, double Distance, double Roll);
    private readonly record struct Focus(double X, double Y, double Width, double Height);
    private readonly record struct Frame(double HalfWidth, double HalfHeight, double X0, double Y0, double X1, double Y1);

    private const double KeepOut = .97, KeepIn = .9, MinimumSung = .3, PushBeat = .16;
    private static readonly double TanHalfFov = Math.Tan(30 * Math.PI / 360);

    internal static Pose[] Sample(Shot shot, Layout layout, double aspect, CancellationToken token)
    {
        var times = new SortedSet<double> { shot.Start, shot.End };
        for (double t = shot.Start + .125; t < shot.End; t += .125)
        {
            token.ThrowIfCancellationRequested();
            times.Add(t);
        }
        foreach (var word in layout.Words) AddCut(word.Start);
        foreach (var glyph in layout.Glyphs) AddCut(glyph.Start);
        for (int n = 1; n <= 3; n++)
        {
            AddCut(shot.Start + n * .16);
            AddCut(shot.Start + (shot.End - shot.Start) * n / 4);
        }

        var result = new Pose[times.Count];
        var track = new Track(shot, layout, aspect);
        int i = 0;
        foreach (double time in times)
        {
            if ((i & 31) == 0) token.ThrowIfCancellationRequested();
            result[i++] = track.At(time);
        }
        return result;

        void AddCut(double at)
        {
            if (at <= shot.Start || at >= shot.End) return;
            times.Add(at - .00001);
            times.Add(at);
        }
    }

    private static Focus FocusOn(Rect rect) => new(rect.X, rect.Y, Math.Max(1.6, rect.Width), Math.Max(1.2, rect.Height));

    private static Focus EmptyFocus(Rect bounds, double seed) => new(
        bounds.Left + bounds.Width * (.2 + .6 * seed),
        bounds.Bottom + bounds.Height * (.2 + .6 * ((seed * 7.31) % 1)),
        bounds.Width * .3, bounds.Height * .3);

    private static int WordIndex(ReadOnlySpan<Word> words, double time)
    {
        int found = 0;
        double latest = double.NegativeInfinity;
        for (int i = 0; i < words.Length; i++)
            if (words[i].Start <= time && words[i].Start >= latest)
            {
                latest = words[i].Start;
                found = i;
            }
        return found;
    }

    private static FoliaMetaphorLayout.Glyph GlyphAt(ReadOnlySpan<FoliaMetaphorLayout.Glyph> glyphs, double time)
    {
        var found = glyphs[0];
        foreach (var glyph in glyphs)
            if (glyph.Start <= time && glyph.Start >= found.Start) found = glyph;
        return found;
    }

    private static double Distance(Focus focus, double margin, double aspect) =>
        (Math.Max(focus.Height / 2, focus.Width / (2 * Math.Max(.2, aspect))) * margin) / TanHalfFov;

    private static double Wobble(double time, double phase) =>
        Math.Sin(time * .23 + phase) * .6 + Math.Sin(time * .37 + phase * 2.3) * .4;

    private static double Lerp(double from, double to, double amount) => from + (to - from) * amount;

    private sealed class Track
    {
        private readonly Shot _shot;
        private readonly Layout _layout;
        private readonly double _aspect;
        private readonly int _macroAnchor;
        private readonly int[] _order;
        private readonly double[] _checkpoints;
        private readonly double[] _pullbackSteps;
        private int _next;
        private Pose? _still;
        private double _shiftX, _shiftY;

        internal Track(Shot shot, Layout layout, double aspect)
        {
            _shot = shot;
            _layout = layout;
            _aspect = aspect;
            _macroAnchor = shot.Kind == Camera.Macro && layout.Glyphs.Length > 0 ? GlyphAt(layout.Glyphs, shot.Start).Word : -1;

            _order = new int[layout.Words.Length];
            var starts = new SortedSet<double>();
            for (int i = 0; i < _order.Length; i++)
            {
                _order[i] = i;
                starts.Add(layout.Words[i].Start);
            }
            Array.Sort(_order, (a, b) =>
            {
                int result = layout.Words[a].Start.CompareTo(layout.Words[b].Start);
                return result == 0 ? a.CompareTo(b) : result;
            });
            _pullbackSteps = shot.Kind == Camera.Pullback ? PullbackSteps(starts, shot) : [];

            starts.RemoveWhere(time => time <= shot.Start);
            starts.Add(shot.Start);
            if (shot.Kind == Camera.Pullback)
                for (int step = 1; step <= 3; step++)
                    starts.Add(shot.Start + (shot.End - shot.Start) * step / 4);
            if (shot.Kind == Camera.Pushin) starts.Add(shot.Start + 3 * PushBeat);
            _checkpoints = new double[starts.Count];
            starts.CopyTo(_checkpoints);
        }

        private static double[] PullbackSteps(SortedSet<double> starts, Shot shot)
        {
            var preferred = new List<double>();
            foreach (double start in starts)
                if (start > shot.Start + .3 && start < shot.End - .3) preferred.Add(start);
            var result = new double[3];
            for (int i = 0; i < result.Length; i++)
                result[i] = preferred.Count >= 3 ? preferred[i * preferred.Count / 3] : shot.Start + (shot.End - shot.Start) * (i + 1) / 4;
            return result;
        }

        internal Pose At(double time)
        {
            Pose pose = Planned(time, 1);
            if (time < _shot.Start || (_layout.Words.Length == 0 && _layout.Glyphs.Length == 0)) return pose;
            while (_next < _checkpoints.Length && _checkpoints[_next] <= time) Advance();
            return ShiftPose(pose, _shiftX, _shiftY);
        }

        private Focus WordFocus(double time) => _layout.Words.Length == 0
            ? EmptyFocus(_layout.Bounds, _shot.Seed)
            : FocusOn(_layout.Words[WordIndex(_layout.Words, time)].Bounds);

        private Focus GlyphFocus(double time)
        {
            if (_layout.Glyphs.Length == 0) return EmptyFocus(_layout.Bounds, _shot.Seed);
            var glyph = GlyphAt(_layout.Glyphs, time);
            return new(glyph.X, glyph.Y, glyph.Size * .9, glyph.Size * .9);
        }

        private int FollowMacro(double time)
        {
            if (_macroAnchor < 0) return -1;
            int current = WordIndex(_layout.Words, time);
            return current != _macroAnchor && _layout.Words[current].Start > _layout.Words[_macroAnchor].Start ? current : -1;
        }

        private Pose Planned(double time, int motion)
        {
            double u = Math.Clamp((time - _shot.Start) / Math.Max(.001, _shot.End - _shot.Start), 0, 1);
            double creep = 1 - .035 * motion * u;
            Focus whole = FocusOn(_layout.Bounds), focus = whole;
            double distance, roll = _shot.Roll;
            switch (_shot.Kind)
            {
                case Camera.Close:
                    focus = WordFocus(_shot.Start);
                    distance = Distance(focus, 1.3, _aspect) * creep;
                    break;
                case Camera.Follow:
                    focus = WordFocus(time);
                    distance = Distance(focus, 1.45, _aspect);
                    break;
                case Camera.Macro:
                    int following = FollowMacro(time);
                    if (following >= 0)
                    {
                        focus = FocusOn(_layout.Words[following].Bounds);
                        distance = Distance(focus, 1.3, _aspect) * creep;
                        roll *= .12;
                    }
                    else
                    {
                        focus = GlyphFocus(_shot.Start);
                        distance = Distance(focus, .8, _aspect) * creep;
                        roll += .03 * motion * (u - .5);
                    }
                    break;
                case Camera.Void:
                    distance = Distance(whole, 1.85, _aspect) * (2 - creep);
                    break;
                case Camera.Pullback:
                    Focus near = WordFocus(_shot.Start);
                    int index = 0;
                    foreach (double step in _pullbackSteps)
                        if (step <= time) index++;
                    double outward = index / 3d;
                    focus = new(Lerp(near.X, whole.X, outward), Lerp(near.Y, whole.Y, outward), whole.Width, whole.Height);
                    distance = Lerp(Distance(near, 1.15, _aspect), Distance(whole, 1.4, _aspect), outward);
                    break;
                case Camera.Pushin:
                    Focus target = WordFocus(_shot.Start);
                    double into = Math.Min(3, Math.Floor(Math.Max(0, time - _shot.Start) / PushBeat)) / 3;
                    focus = new(Lerp(whole.X, target.X, into), Lerp(whole.Y, target.Y, into), target.Width, target.Height);
                    distance = Lerp(Distance(whole, 3.2, _aspect), Distance(target, 1.3, _aspect), into) * creep;
                    break;
                default:
                    distance = Distance(whole, 1.1, _aspect) * creep;
                    break;
            }
            double visible = 2 * distance * TanHalfFov;
            double phase = _shot.Seed * 40;
            double drift = .008 * motion * visible;
            return new(time, focus.X - _shot.OffsetX * visible + Wobble(time, phase) * drift,
                focus.Y - _shot.OffsetY * visible + Wobble(time, phase + 11) * drift,
                distance, roll + Wobble(time, phase + 23) * .004 * motion);
        }

        private void Advance()
        {
            double at = _checkpoints[_next++];
            Pose still = Planned(at, 0);
            if (_still is { } previous && (still.X != previous.X || still.Y != previous.Y || still.Distance != previous.Distance))
                _shiftX = _shiftY = 0;
            _still = still;

            int unitIndex = SungUnit(at);
            if (unitIndex < 0 || unitIndex == _macroAnchor) return;
            Word unit = _layout.Words[unitIndex];
            Pose planned = Planned(at, 1);
            double until = Math.Min(Math.Min(_next < _checkpoints.Length ? _checkpoints[_next] : _shot.End,
                Math.Max(unit.End, unit.Start + MinimumSung)), _shot.End) - .001;
            Pose later = until > at ? Planned(until, 1) : planned;
            if (!Outside(ShiftPose(planned, _shiftX, _shiftY), unit.Bounds, _aspect) &&
                !Outside(ShiftPose(later, _shiftX, _shiftY), unit.Bounds, _aspect)) return;

            var (x, y) = FitShift(planned, LookAhead(unitIndex, planned, later), _aspect, KeepIn);
            if (Outside(ShiftPose(later, x, y), unit.Bounds, _aspect))
                (x, y) = FitShift(later, unit.Bounds, _aspect, KeepIn);
            double visible = 2 * planned.Distance * TanHalfFov * Math.Min(1, _aspect);
            if (double.Hypot(x - _shiftX, y - _shiftY) < .06 * visible) return;
            _shiftX = x;
            _shiftY = y;
        }

        private int SungUnit(double at)
        {
            int found = -1;
            for (int i = 0; i < _layout.Words.Length; i++)
            {
                var word = _layout.Words[i];
                if (word.Start <= at && (found < 0 || word.Start >= _layout.Words[found].Start))
                    found = i;
            }
            if (found >= 0 && at >= Math.Max(_layout.Words[found].End, _layout.Words[found].Start + MinimumSung))
                return -1;
            return found;
        }

        private Rect LookAhead(int unit, Pose now, Pose later)
        {
            Rect target = _layout.Words[unit].Bounds;
            if (_shot.Kind is not (Camera.Close or Camera.Pushin)) return target;
            for (int i = Array.IndexOf(_order, unit) + 1; i < _order.Length; i++)
            {
                Rect grown = target.Union(_layout.Words[_order[i]].Bounds);
                if (!FitsWithin(now, grown, _aspect, KeepIn) || !FitsWithin(later, grown, _aspect, KeepIn)) break;
                target = grown;
            }
            return target;
        }
    }

    private static Pose ShiftPose(Pose pose, double x, double y)
    {
        if (x == 0 && y == 0) return pose;
        double cos = Math.Cos(pose.Roll), sin = Math.Sin(pose.Roll);
        return pose with { X = pose.X + x * cos - y * sin, Y = pose.Y + x * sin + y * cos };
    }

    private static Frame FrameOf(Pose pose, Rect bounds, double aspect, double inner)
    {
        double halfHeight = pose.Distance * TanHalfFov;
        double cos = Math.Cos(pose.Roll), sin = Math.Sin(pose.Roll);
        ReadOnlySpan<double> edgesX = [bounds.Left, bounds.Right], edgesY = [bounds.Bottom, bounds.Top];
        double lowX = double.PositiveInfinity, lowY = double.PositiveInfinity;
        double highX = double.NegativeInfinity, highY = double.NegativeInfinity;
        foreach (double x in edgesX)
        foreach (double y in edgesY)
        {
            double dx = x - pose.X, dy = y - pose.Y;
            double projectedX = dx * cos + dy * sin, projectedY = -dx * sin + dy * cos;
            lowX = Math.Min(lowX, projectedX);
            lowY = Math.Min(lowY, projectedY);
            highX = Math.Max(highX, projectedX);
            highY = Math.Max(highY, projectedY);
        }
        return new(halfHeight * aspect * inner, halfHeight * inner, lowX, lowY, highX, highY);
    }

    private static bool FitsWithin(Pose pose, Rect bounds, double aspect, double inner)
    {
        Frame frame = FrameOf(pose, bounds, aspect, inner);
        return frame.X1 - frame.X0 <= 2 * frame.HalfWidth && frame.Y1 - frame.Y0 <= 2 * frame.HalfHeight;
    }

    private static (double X, double Y) FitShift(Pose pose, Rect bounds, double aspect, double inner)
    {
        Frame frame = FrameOf(pose, bounds, aspect, inner);
        return (Axis(frame.X0, frame.X1, frame.HalfWidth), Axis(frame.Y0, frame.Y1, frame.HalfHeight));

        double Axis(double low, double high, double half)
        {
            double size = high - low;
            if (size > 2 * (half / inner))
            {
                double room = half * .5, center = (low + high) / 2;
                return center > room ? center - room : center < -room ? center + room : 0;
            }
            double limit = Math.Max(half, size / 2);
            return high > limit ? high - limit : low < -limit ? low + limit : 0;
        }
    }

    private static bool Outside(Pose pose, Rect rect, double aspect)
    {
        var (x, y) = FitShift(pose, rect, aspect, KeepOut);
        return x != 0 || y != 0;
    }
}
