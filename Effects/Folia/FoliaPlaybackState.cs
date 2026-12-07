using System;
using System.Diagnostics;
using System.Threading;
using WinExSpectrumTest.Services;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Only immutable references cross threads; rendering never locks or calls SMTC / HTTP.</summary>
internal sealed class FoliaPlaybackState
{
    internal sealed record Snapshot(FoliaSong Song, MediaPlaybackClock Clock);

    private Snapshot _current = new(FoliaSong.Empty, MediaPlaybackClock.Empty);
    internal Snapshot Current => Volatile.Read(ref _current);
    internal FoliaSong Song => Current.Song;
    internal MediaPlaybackClock Clock => Current.Clock;

    // The playback service serializes publications under its gate. Renderers sample once.
    internal void Publish(FoliaSong song, MediaPlaybackClock? clock = null) =>
        Volatile.Write(ref _current, new(song, clock ?? Clock));
    internal void SetClock(MediaPlaybackClock clock) => Publish(Song, clock);
    internal void SetClock(double position, double duration, bool playing) => SetClock(
        new MediaPlaybackClock(Math.Max(0, position), Math.Max(0, duration), playing, Stopwatch.GetTimestamp()));
}
