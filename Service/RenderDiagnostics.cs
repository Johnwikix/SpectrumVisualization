using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace WinExSpectrumTest.Service;

// Opt-in diagnostics for repeatable desktop verification. No work in release builds.
internal sealed class RenderDiagnostics(Guid windowId)
{
    private static readonly bool Enabled = Environment.GetEnvironmentVariable("SPECTRUM_DIAGNOSTICS") == "1";
    private static readonly object LogGate = new();
    private long _start;
    private long _previous;
    private long _publications;
    private int _frames;
    private double _maxInterval;
    private long _totalFrames;

    [Conditional("DEBUG")]
    public void RecordRenderSuspension(bool suspended)
    {
        if (!Enabled) return;
        Write($"{DateTime.Now:O} Wallpaper rendering: suspended={suspended}, totalFrames={Interlocked.Read(ref _totalFrames)}, window={windowId}\n");
    }

    [Conditional("DEBUG")]
    public void RecordFrame(string? effect, long publications)
    {
        if (!Enabled) return;
        Interlocked.Increment(ref _totalFrames);
        long now = Stopwatch.GetTimestamp();
        if (_start == 0) { _start = _previous = now; _publications = publications; }
        _maxInterval = Math.Max(_maxInterval, Stopwatch.GetElapsedTime(_previous, now).TotalMilliseconds);
        _previous = now;
        _frames++;
        double elapsed = Stopwatch.GetElapsedTime(_start, now).TotalSeconds;
        if (elapsed < 5) return;
        Write($"{DateTime.Now:O} {effect}: FPS={_frames / elapsed:F1}, maxIntervalMs={_maxInterval:F1}, FFT/s={(publications - _publications) / elapsed:F1}, window={windowId}\n");
        _start = now; _frames = 0; _maxInterval = 0; _publications = publications;
    }

    private static void Write(string message)
    {
        lock (LogGate) File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "render-metrics.log"), message);
    }
}
