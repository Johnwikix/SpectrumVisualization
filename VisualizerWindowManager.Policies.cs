using System;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Windows.System.Power;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.Service;
using WinExSpectrumTest.ViewModel;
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
    internal ShortcutsViewModel Shortcuts { get; private set; } = null!;

    [LibraryImport("wtsapi32.dll")]
    private static partial int WTSRegisterSessionNotification(nint window, uint flags);
    [LibraryImport("wtsapi32.dll")]
    private static partial int WTSUnRegisterSessionNotification(nint window);
    [LibraryImport("user32.dll")]
    private static partial int RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [LibraryImport("user32.dll")]
    private static partial int UnregisterHotKey(nint window, int id);

    private void StartPolicies(Window host, ShortcutSettings shortcuts)
    {
        _host = WindowNative.GetWindowHandle(host);
        _monitor = new WindowMessageMonitor(host);
        _monitor.WindowMessageReceived += OnHostMessage;
        Shortcuts = new ShortcutsViewModel(shortcuts, RegisterShortcut, UnregisterShortcut, DataJsonService.SaveShortcutsAsync);
        if (Shortcuts.HasWarning) ShowTrayWarning("LightRhymes", Shortcuts.Warning);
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
        else if (args.Message.MessageId == 0x0312 && Shortcuts.Resolve(id) is { } action)
        {
            try { InvokeShortcut(action); }
            catch (Exception error) { AppLog.Caught(error, "Invoking global shortcut"); }
        }
    }

    private bool RegisterShortcut(int id, ShortcutChord chord)
    {
        const uint noRepeat = 0x4000;
        return RegisterHotKey(_host, id, chord.Modifiers | noRepeat, (uint)chord.Key) != 0;
    }

    private void UnregisterShortcut(int id)
    {
        if (UnregisterHotKey(_host, id) == 0) AppLog.Info($"Could not unregister shortcut {id}.");
    }

    private void InvokeShortcut(ShortcutAction action)
    {
        switch (action)
        {
            case ShortcutAction.PauseAll: SetPaused(!Paused); return;
            case ShortcutAction.EcoMode: SetEco(!EcoMode); return;
            case ShortcutAction.Settings: ShowWindowManagement(); return;
        }
        if (ActiveWindow is not { } window || !IsOpen(window)) return;
        var vm = window.ViewModel;
        switch (action)
        {
            case ShortcutAction.Wallpaper: vm.ToggleWallpaperModeCommand.Execute(null); break;
            case ShortcutAction.PreviousEffect: vm.PreviousEffectCommand.Execute(null); break;
            case ShortcutAction.NextEffect: vm.NextEffectCommand.Execute(null); break;
        }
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
        }
        if (changed) RefreshMachiLocation();
    }

    private void StopPolicies()
    {
        _policyTimer?.Stop();
        if (_policyTimer != null) _policyTimer.Tick -= PolicyTick;
        WTSUnRegisterSessionNotification(_host);
        if (_monitor != null) _monitor.WindowMessageReceived -= OnHostMessage;
        _monitor?.Dispose();
    }
}
