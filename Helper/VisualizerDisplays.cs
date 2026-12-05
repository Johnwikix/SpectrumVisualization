using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.Windows.ApplicationModel.Resources;
using Windows.Graphics;
using WinExSpectrumTest.Service;

namespace WinExSpectrumTest.Helper;

public sealed record VisualizerDisplay(string Id, string Name, bool IsPrimary)
{
    internal ulong RuntimeId { get; init; }
    internal RectInt32 Bounds { get; init; }
    internal RectInt32 WorkArea { get; init; }
}

/// <summary>Maps Windows desktop regions to persistent monitor device interfaces.</summary>
internal sealed class VisualizerDisplays : IDisposable
{
    private readonly DispatcherQueue _dispatcher;
    private readonly DispatcherQueueTimer _refreshTimer;
    private DisplayAreaWatcher? _watcher;
    private bool _disposed;

    internal VisualizerDisplays(DispatcherQueue dispatcher)
    {
        _dispatcher = dispatcher;
        _refreshTimer = dispatcher.CreateTimer();
        _refreshTimer.Interval = TimeSpan.FromMilliseconds(300);
        _refreshTimer.IsRepeating = false;
        _refreshTimer.Tick += Refresh;
    }

    internal IReadOnlyList<VisualizerDisplay> Items { get; private set; } = [];
    internal VisualizerDisplay? Primary => Items.FirstOrDefault();
    internal event EventHandler? Changed;

    internal void Start()
    {
        Items = Enumerate();
        _watcher = DisplayArea.CreateWatcher();
        _watcher.Added += DisplayChanged;
        _watcher.Removed += DisplayChanged;
        _watcher.Updated += DisplayChanged;
        _watcher.Start();
    }

    internal VisualizerDisplay? Find(string? id) => Items.FirstOrDefault(display =>
        string.Equals(display.Id, id, StringComparison.OrdinalIgnoreCase));

    internal VisualizerDisplay? Find(DisplayArea? area) => area is null ? null :
        Items.FirstOrDefault(display => display.RuntimeId == area.DisplayId.Value);

    /// <summary>Computes the physical pixel height occupied at the bottom of a monitor (e.g. taskbar).</summary>
    internal static int GetBottomInsetPixels(RectInt32 bounds, RectInt32 workArea)
    {
        if (bounds.Height <= 0) return 0;
        int inset = Math.Max(0, (bounds.Y + bounds.Height) - (workArea.Y + workArea.Height));
        return Math.Min(inset, bounds.Height * 9 / 20);
    }

    /// <summary>Queries the live monitor work area so taskbar show/hide or size changes take effect immediately.</summary>
    internal static unsafe int QueryBottomInsetPixels(RectInt32 bounds, RectInt32 fallbackWorkArea)
    {
        if (bounds.Width > 0 && bounds.Height > 0)
        {
            NativeRect rect = new()
            {
                Left = bounds.X,
                Top = bounds.Y,
                Right = bounds.X + bounds.Width,
                Bottom = bounds.Y + bounds.Height
            };
            nint monitor = MonitorFromRect(&rect, 0 /* MONITOR_DEFAULTTONULL */);
            MonitorInfo info = new() { Size = (uint)sizeof(MonitorInfo) };
            if (monitor != 0 && GetMonitorInfo(monitor, &info) != 0)
                return GetBottomInsetPixels(info.Bounds.ToRect(), info.WorkArea.ToRect());
        }
        return GetBottomInsetPixels(bounds, fallbackWorkArea);
    }

    private void DisplayChanged(DisplayAreaWatcher sender, DisplayArea area)
    {
        if (_dispatcher.HasThreadAccess) QueueRefresh();
        else _dispatcher.TryEnqueue(QueueRefresh);
    }

    private void QueueRefresh()
    {
        if (_disposed) return;
        _refreshTimer.Stop();
        _refreshTimer.Start();
    }

    private void Refresh(DispatcherQueueTimer sender, object args)
    {
        if (_disposed) return;
        try
        {
            var displays = Enumerate();
            if (Items.SequenceEqual(displays)) return;
            Items = displays;
            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception error)
        {
            AppLog.Caught(error, "Could not refresh the display topology.");
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _refreshTimer.Stop();
        _refreshTimer.Tick -= Refresh;
        if (_watcher is not { } watcher) return;
        _watcher = null;
        watcher.Added -= DisplayChanged;
        watcher.Removed -= DisplayChanged;
        watcher.Updated -= DisplayChanged;
        watcher.Stop();
    }

    private static unsafe VisualizerDisplay[] Enumerate()
    {
        var displays = new List<(VisualizerDisplay Display, string SourceName)>();
        // Use IVectorView indexing because querying IIterable for foreach can fail.
        var areas = DisplayArea.FindAll();
        int areaCount = areas.Count;
        for (int areaIndex = 0; areaIndex < areaCount; areaIndex++)
        {
            DisplayArea area = areas[areaIndex];
            nint monitor = Win32Interop.GetMonitorFromDisplayId(area.DisplayId);
            MonitorInfo info = new() { Size = (uint)sizeof(MonitorInfo) };
            if (monitor == 0 || GetMonitorInfo(monitor, &info) == 0) continue;

            string gdiName = new(info.DeviceName);
            string id = gdiName;
            // The monitor interface belongs to the physical target. GDI names alone may
            // be reassigned when displays reconnect. Clone mode exposes one desktop area.
            DisplayDevice device = new() { Size = (uint)sizeof(DisplayDevice) };
            for (uint index = 0; EnumDisplayDevices(gdiName, index, &device, 1) != 0; index++)
            {
                if ((device.StateFlags & 1) != 0 && device.Id[0] != '\0')
                {
                    id = new string(device.Id);
                    break;
                }
                device = new() { Size = (uint)sizeof(DisplayDevice) };
            }

            var display = new VisualizerDisplay(id, "", area.IsPrimary)
            {
                RuntimeId = area.DisplayId.Value,
                Bounds = info.Bounds.ToRect(),
                WorkArea = info.WorkArea.ToRect(),
            };
            displays.Add((display, gdiName));
        }

        if (displays.Count == 0) return [];
        var ordered = displays.OrderByDescending(entry => entry.Display.IsPrimary)
            .ThenBy(entry => entry.Display.Bounds.X).ThenBy(entry => entry.Display.Bounds.Y).ToArray();
        var resources = new ResourceLoader();
        return ResolveNames(ordered, DisplayConfigMonitorNames.ReadActiveTargets(),
            resources.GetString("WindowDisplayNumber"), resources.GetString("WindowDisplayWithIdentifier"));
    }

    internal static VisualizerDisplay[] ResolveNames(
        (VisualizerDisplay Display, string SourceName)[] displays,
        ReadOnlySpan<DisplayConfigMonitorNames.Target> targets,
        string displayNumberFormat,
        string duplicateNameFormat)
    {
        const string gdiPrefix = @"\\.\DISPLAY";
        var results = new VisualizerDisplay[displays.Length];
        var labels = new string[displays.Length];
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < displays.Length; i++)
        {
            var (display, sourceName) = displays[i];
            string sourceNumber = sourceName.StartsWith(gdiPrefix, StringComparison.OrdinalIgnoreCase) && sourceName.Length > gdiPrefix.Length
                ? sourceName[gdiPrefix.Length..] : sourceName;
            labels[i] = string.Format(CultureInfo.CurrentCulture, displayNumberFormat,
                sourceNumber.Length > 0 ? sourceNumber : (i + 1).ToString(CultureInfo.CurrentCulture));
            string name = FindModelName(sourceName, display.Id, targets) ?? labels[i];
            results[i] = display with { Name = name };
            counts[name] = counts.GetValueOrDefault(name) + 1;
        }

        for (int i = 0; i < results.Length; i++)
        {
            string name = results[i].Name;
            if (counts[name] > 1)
                results[i] = results[i] with { Name = string.Format(CultureInfo.CurrentCulture, duplicateNameFormat, name, labels[i]) };
        }
        return results;
    }

    private static string? FindModelName(string sourceName, string displayId, ReadOnlySpan<DisplayConfigMonitorNames.Target> targets)
    {
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        bool hasDevicePath = !string.Equals(sourceName, displayId, comparison);
        int sourceMatches = 0;
        string? name = null;
        foreach (var target in targets)
        {
            if (!string.Equals(sourceName, target.SourceName, comparison)) continue;
            if (hasDevicePath && !string.Equals(displayId, target.DevicePath, comparison)) continue;
            if (++sourceMatches > 1) return null;
            name = target.ModelName;
        }

        // Clone targets share a source. The device path is needed to name the selected physical target.
        if (string.IsNullOrWhiteSpace(name) || string.Equals(name, "Generic PnP Monitor", comparison) ||
            string.Equals(name, "Generic Non-PnP Monitor", comparison) || string.Equals(name, "Generic Monitor", comparison)) return null;
        return name;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;

        internal readonly RectInt32 ToRect() => new(Left, Top, Right - Left, Bottom - Top);
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct MonitorInfo
    {
        public uint Size;
        public NativeRect Bounds, WorkArea;
        public uint Flags;
        public fixed char DeviceName[32];
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct DisplayDevice
    {
        public uint Size;
        public fixed char DeviceName[32];
        public fixed char Name[128];
        public uint StateFlags;
        public fixed char Id[128];
        public fixed char Key[128];
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern unsafe nint MonitorFromRect(NativeRect* rect, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", ExactSpelling = true)]
    private static extern unsafe int GetMonitorInfo(nint monitor, MonitorInfo* info);

    [DllImport("user32.dll", EntryPoint = "EnumDisplayDevicesW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern unsafe int EnumDisplayDevices(string adapter, uint index, DisplayDevice* device, uint flags);
}
