using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.ApplicationModel.Resources;
using System;
using System.Globalization;
using WinExSpectrumTest.Rendering;

namespace WinExSpectrumTest.ViewModel;

/// <summary>Low-frequency UI projection; formatting never runs on either render thread.</summary>
public sealed class RenderDebugViewModel : ObservableObject, IDisposable
{
    private readonly DispatcherQueueTimer _timer;
    private readonly ResourceLoader _resources = new();
    private readonly HardwareTelemetrySampler _hardware = new();
    private bool _active;
    private string _text = "";
    internal RenderDebugStatistics Statistics { get; } = new();
    public string Text { get => _text; private set => SetProperty(ref _text, value); }
    public Visibility Visibility => _active ? Visibility.Visible : Visibility.Collapsed;

    public RenderDebugViewModel()
    {
        _timer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(500);
        _timer.Tick += OnTick;
    }

    internal void SetActive(bool active)
    {
        if (_active == active) return;
        _active = active;
        Statistics.SetEnabled(active);
        _hardware.SetActive(active);
        if (active)
        {
            Text = _resources.GetString("RenderDebugWaiting");
            _timer.Start();
        }
        else _timer.Stop();
        OnPropertyChanged(nameof(Visibility));
    }

    private void OnTick(DispatcherQueueTimer sender, object args)
    {
        if (!_active) return;
        var sample = Statistics.Sample();
        var hardware = _hardware.Latest;
        string hardwareBlock = FormatHardware(hardware);
        if (sample.Frames == 0)
        {
            string waiting = _resources.GetString("RenderDebugWaiting");
            Text = hardwareBlock.Length > 0 ? waiting + "\n" + hardwareBlock : waiting;
            return;
        }
        var frame = sample.Last;
        double seconds = Math.Max(.001, sample.Seconds);
        string limit = frame.Limit == 0 ? _resources.GetString("RefreshRateUnlimited") : $"{frame.Limit:0.##} Hz";
        string renderBlock;
        if (!frame.Gpu)
        {
            renderBlock = string.Format(CultureInfo.CurrentCulture, _resources.GetString("RenderDebugWin2D"),
                sample.Frames / seconds, sample.CpuMilliseconds, limit, _resources.GetString("RenderDebugVSync"));
        }
        else
        {
            string aa = frame.RayReconstruction ? "DLSS RR"
                : frame.Mode == ReconstructionMode.Dlss ? $"DLSS {frame.DlssPreset?.ToUpperInvariant()}" : frame.Mode.ToString();
            string timing = sample.AntialiasMilliseconds is double milliseconds ? $"{milliseconds:F3} ms" : "—";
            string timingLabel = _resources.GetString(frame.Mode == ReconstructionMode.Fxaa ? "RenderDebugAaOutput" : "RenderDebugAa");
            renderBlock = string.Format(CultureInfo.CurrentCulture, _resources.GetString("RenderDebugGpu"),
                sample.Frames / seconds, sample.Submissions / seconds, sample.Dropped,
                sample.CpuMilliseconds, sample.PresentMilliseconds, sample.WaitMilliseconds,
                frame.Size.Width, frame.Size.Height, frame.Size.OutputWidth, frame.Size.OutputHeight,
                frame.Hdr ? "HDR10" : "SDR", aa, limit,
                _resources.GetString(frame.VerticalSync ? "RenderDebugVSync"
                    : frame.Tearing ? "RenderDebugTearing" : "RenderDebugComposed"), timingLabel, timing);
        }
        Text = hardwareBlock.Length > 0 ? renderBlock + "\n" + hardwareBlock : renderBlock;
    }

    private string FormatHardware(in HardwareTelemetrySnapshot hw)
    {
        if (!hw.HasSample) return "";
        var culture = CultureInfo.CurrentCulture;
        string cpuLine = string.Format(culture, _resources.GetString("RenderDebugHardwareCpu"),
            FormatPercent(hw.CpuTotalPercent),
            FormatPercent(hw.CpuProcessPercent),
            FormatCpuClock(hw.CpuFrequencyMHz),
            FormatWatts(hw.CpuPowerWatts));
        string gpuLine = string.Format(culture, _resources.GetString("RenderDebugHardwareGpu"),
            FormatPercent(hw.GpuTotalPercent),
            FormatPercent(hw.GpuProcessPercent),
            FormatGpuClock(hw.GpuClockMHz),
            FormatWatts(hw.GpuPowerWatts),
            FormatTemperature(hw.GpuTemperatureC));
        string vram = hw.GpuVramUsedBytes is ulong used && hw.GpuVramTotalBytes is ulong total && total > 0
            ? $"{FormatBytes(used)} / {FormatBytes(total)}"
            : hw.GpuVramTotalBytes is ulong cap && cap > 0
                ? $"— / {FormatBytes(cap)}"
                : "—";
        string memLine = string.Format(culture, _resources.GetString("RenderDebugHardwareMemory"),
            vram,
            hw.GpuProcessVramBytes is ulong procVram ? FormatBytes(procVram) : "—",
            FormatBytes(hw.ProcessWorkingSetBytes),
            FormatBytes(hw.ManagedHeapBytes),
            hw.Gen0Collections, hw.Gen1Collections, hw.Gen2Collections);
        return $"{cpuLine}\n{gpuLine}\n{memLine}";
    }

    private static string FormatPercent(double? value) =>
        value is double v && double.IsFinite(v) ? $"{v:F1}%" : "—";

    private static string FormatCpuClock(double? mhz) =>
        mhz is double v && double.IsFinite(v) && v > 0
            ? v >= 1000 ? $"{v / 1000.0:F2} GHz" : $"{v:F0} MHz"
            : "—";

    private static string FormatGpuClock(double? mhz) =>
        mhz is double v && double.IsFinite(v) && v > 0 ? $"{v:F0} MHz" : "—";

    private static string FormatWatts(double? watts) =>
        watts is double v && double.IsFinite(v) && v > 0 ? $"{v:F1} W" : "—";

    private static string FormatTemperature(double? celsius) =>
        celsius is double v && double.IsFinite(v) && v > 0 ? $"{v:F0} °C" : "—";

    private static string FormatBytes(ulong bytes) =>
        bytes >= 1024UL * 1024UL * 1024UL
            ? $"{bytes / (1024.0 * 1024.0 * 1024.0):F2} GB"
            : $"{bytes / (1024.0 * 1024.0):F0} MB";

    public void Dispose()
    {
        SetActive(false);
        _hardware.Dispose();
        _timer.Tick -= OnTick;
    }
}
