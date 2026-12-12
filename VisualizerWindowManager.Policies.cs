using System;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Windows.System.Power;
using WinExSpectrumTest.Service;
using WinUIEx.Messaging;
using WinRT.Interop;

namespace WinExSpectrumTest;

internal sealed partial class VisualizerWindowManager
{
    private DispatcherQueueTimer? _policyTimer;
    private WindowMessageMonitor? _monitor;
    private nint _host;
    private bool _locked;
    private long _lastSignal = Environment.TickCount64;
    internal bool Paused { get; private set; }
    internal bool EcoMode { get; private set; }
    internal bool Hotkeys { get; private set; }

    [LibraryImport("wtsapi32.dll")]
    private static partial int WTSRegisterSessionNotification(nint window, uint flags);
    [LibraryImport("wtsapi32.dll")]
    private static partial int WTSUnRegisterSessionNotification(nint window);
    [LibraryImport("user32.dll")]
    private static partial int RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [LibraryImport("user32.dll")]
    private static partial int UnregisterHotKey(nint window, int id);

    private void StartPolicies(Window host)
    {
        _host = WindowNative.GetWindowHandle(host);
        _monitor = new WindowMessageMonitor(host);
        _monitor.WindowMessageReceived += OnHostMessage;
        if (WTSRegisterSessionNotification(_host, 0) == 0) AppLog.Info("Session notifications unavailable.");
        _policyTimer = _dispatcher.CreateTimer();
        _policyTimer.Interval = TimeSpan.FromSeconds(1);
        _policyTimer.Tick += PolicyTick;
        _policyTimer.Start();
    }

    private void OnHostMessage(object? sender, WindowMessageEventArgs args)
    {
        if (App.IsExiting) return;
        int id = (int)args.Message.WParam;
        if (args.Message.MessageId == 0x02B1 && id is 7 or 8)
        {
            _locked = id == 7;
            ApplyPolicies();
        }
        else if (args.Message.MessageId == 0x0312 && Hotkeys)
        {
            if (id == 1) SetPaused(!Paused);
            if (id == 2 && ActiveWindow is { } window) window.ViewModel.ToggleWallpaperModeCommand.Execute(null);
        }
    }

    internal void SetHotkeys(bool enabled)
    {
        if (enabled == Hotkeys) return;
        if (enabled && RegisterHotKey(_host, 1, 0x4003, 'P') != 0 && RegisterHotKey(_host, 2, 0x4003, 'W') != 0)
        {
            Hotkeys = true;
            return;
        }
        UnregisterHotKey(_host, 1);
        UnregisterHotKey(_host, 2);
        Hotkeys = false;
        if (enabled) ShowTrayWarning("LightRhymes", new Microsoft.Windows.ApplicationModel.Resources.ResourceLoader().GetString("ShortcutConflict"));
    }

    internal void SetPaused(bool value)
    {
        Paused = value;
        ApplyPolicies();
        _tray?.RefreshPolicies();
    }

    internal void SetEco(bool value)
    {
        EcoMode = value;
        ApplyPolicies();
    }

    internal void SetDemo(bool value)
    {
        if (App.IsExiting || _analyzer.Demo == value) return;
        _analyzer.SetDemo(value);
        // Never send a synthetic title to a real lyrics provider.
        if (!value) App.MediaInfoService.SetDemo(false);
        foreach (var window in _windows) window.FoliaPlayback.SetDemo(value);
        if (value) App.MediaInfoService.SetDemo(true);
        foreach (var window in _windows) window.ViewModel.RefreshAudio();
        _tray?.RefreshPolicies();
    }

    private void PolicyTick(DispatcherQueueTimer sender, object args) => ApplyPolicies();

    private void ApplyPolicies()
    {
        if (App.IsExiting) return;
        bool paused = Paused || _locked;
        long now = Environment.TickCount64;
        if (!paused && _analyzer.SignalLevel() > .001f) _lastSignal = now;
        bool battery = false;
        try
        {
            if (!paused && _windows.Exists(static w => w.Settings.ReduceOnBattery))
                battery = PowerManager.PowerSupplyStatus == PowerSupplyStatus.NotPresent;
        }
        catch (Exception error) { AppLog.Caught(error); }
        bool changed = false;
        foreach (var window in _windows)
        {
            bool wasPaused = window.IsPaused;
            var settings = window.Settings;
            bool reduce = EcoMode || battery && settings.ReduceOnBattery ||
                settings.ReduceWhenSilent && now - _lastSignal > 15000;
            window.ApplyPolicy(paused, reduce, settings.PauseWhenCovered);
            changed |= wasPaused != window.IsPaused;
            if (!window.IsPaused && _analyzer.Demo) window.FoliaPlayback.RestartDemo();
        }
        if (changed) RefreshMachiLocation();
    }

    private void StopPolicies()
    {
        _policyTimer?.Stop();
        if (_policyTimer != null) _policyTimer.Tick -= PolicyTick;
        SetHotkeys(false);
        WTSUnRegisterSessionNotification(_host);
        if (_monitor != null) _monitor.WindowMessageReceived -= OnHostMessage;
        _monitor?.Dispose();
    }
}
