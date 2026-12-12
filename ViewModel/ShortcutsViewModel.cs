using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Windows.ApplicationModel.Resources;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.Service;

namespace WinExSpectrumTest.ViewModel;

public sealed class ShortcutItemViewModel : ObservableObject
{
    internal ShortcutItemViewModel(ShortcutAction action, string title, ShortcutChord chord)
    {
        Action = action;
        Title = title;
        Chord = chord;
    }

    internal ShortcutAction Action { get; }
    internal ShortcutChord Chord { get; set; }
    internal int RegistrationId { get; set; }
    public string Title { get; }
    public string Caption { get; internal set => SetProperty(ref field, value); } = "";
    public string Description { get; internal set => SetProperty(ref field, value); } = "";
    public bool CanClear { get; internal set => SetProperty(ref field, value); }
}

// A single owner on the host UI thread survives settings page and visualizer window changes.
internal sealed partial class ShortcutsViewModel : ObservableObject
{
    private readonly ResourceLoader _strings = new();
    private readonly Func<int, ShortcutChord, bool> _register;
    private readonly Action<int> _unregister;
    private readonly Func<ShortcutSettings, Task<bool>> _save;
    private Task _pendingSave = Task.CompletedTask;
    private int _revision;
    private bool _saveFailed;
    private bool _enabled;
    private bool _stopped;
    private int _nextId = 0x200;

    internal ShortcutsViewModel(ShortcutSettings settings, Func<int, ShortcutChord, bool> register,
        Action<int> unregister, Func<ShortcutSettings, Task<bool>> save)
    {
        _register = register;
        _unregister = unregister;
        _save = save;
        List<ShortcutItemViewModel> items = [];
        foreach (var action in Enum.GetValues<ShortcutAction>())
        {
            var chord = ShortcutChord.DefaultFor(action);
            if (settings.Bindings != null && settings.Bindings.TryGetValue(action.ToString(), out var saved))
                chord = saved;
            if (!chord.IsValid || chord.IsPlayerDefault || items.Any(item => item.Chord == chord))
                chord = default;
            items.Add(new(action, _strings.GetString("Shortcut" + action), chord));
        }
        Items = items;
        _enabled = settings.Enabled;
        RefreshRegistrations();
    }

    public IReadOnlyList<ShortcutItemViewModel> Items { get; }
    internal ShortcutItemViewModel? Recording { get; private set; }
    public bool HasWarning { get; private set => SetProperty(ref field, value); }
    public string Warning { get; private set => SetProperty(ref field, value); } = "";

    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (_stopped || !SetProperty(ref _enabled, value)) return;
            CancelRecording();
            RefreshRegistrations();
            Save();
        }
    }

    internal void BeginRecording(ShortcutItemViewModel item)
    {
        if (_stopped) return;
        bool cancel = Recording == item;
        CancelRecording();
        if (cancel) return;
        Recording = item;
        item.Caption = _strings.GetString("ShortcutRecording");
        item.Description = _strings.GetString("ShortcutCancelHint");
    }

    internal void CancelRecording()
    {
        if (Recording is not { } item) return;
        Recording = null;
        UpdateItem(item);
    }

    internal void Record(ShortcutChord chord)
    {
        if (_stopped || Recording is not { } item) return;
        if (!chord.IsValid || chord.IsPlayerDefault)
        {
            item.Description = _strings.GetString(chord.IsPlayerDefault ? "ShortcutPlayerConflict" : "ShortcutInvalid");
            return;
        }
        if (Items.FirstOrDefault(other => other != item && other.Chord == chord) is { } duplicate)
        {
            item.Description = string.Format(_strings.GetString("ShortcutDuplicate"), duplicate.Title);
            return;
        }

        // Register the replacement first. A rejected edit must not lose the working combination.
        if (Enabled && (item.Chord != chord || item.RegistrationId == 0))
        {
            int id = TryRegister(chord);
            if (id == 0)
            {
                item.Description = _strings.GetString("ShortcutUnavailable");
                return;
            }
            Release(item);
            item.RegistrationId = id;
        }
        item.Chord = chord;
        CancelRecording();
        UpdateWarning();
        Save();
    }

    [RelayCommand]
    private void Clear(ShortcutItemViewModel item)
    {
        if (_stopped) return;
        CancelRecording();
        Release(item);
        item.Chord = default;
        UpdateItem(item);
        UpdateWarning();
        Save();
    }

    [RelayCommand]
    private void RestoreDefaults()
    {
        if (_stopped) return;
        CancelRecording();
        foreach (var item in Items)
        {
            Release(item);
            item.Chord = ShortcutChord.DefaultFor(item.Action);
        }
        RefreshRegistrations();
        Save();
    }

    [RelayCommand]
    private void Retry()
    {
        if (_stopped) return;
        CancelRecording();
        RefreshRegistrations();
        if (_saveFailed) Save();
    }

    private void RefreshRegistrations()
    {
        foreach (var item in Items)
        {
            if (!Enabled) Release(item);
            else if (item.RegistrationId == 0 && item.Chord != default)
                item.RegistrationId = TryRegister(item.Chord);
            UpdateItem(item);
        }
        UpdateWarning();
    }

    private void UpdateItem(ShortcutItemViewModel item)
    {
        item.CanClear = item.Chord != default;
        item.Caption = item.CanClear ? item.Chord.ToString() : _strings.GetString("ShortcutUnassigned");
        item.Description = Enabled && item.CanClear && item.RegistrationId == 0
            ? _strings.GetString("ShortcutUnavailable") : "";
    }

    private void UpdateWarning()
    {
        bool conflict = Enabled && Items.Any(item => item.CanClear && item.RegistrationId == 0);
        Warning = _saveFailed ? _strings.GetString("ShortcutSaveFailed") :
            conflict ? _strings.GetString("ShortcutConflict") : "";
        HasWarning = Warning.Length > 0;
    }

    private int TryRegister(ShortcutChord chord)
    {
        // Keep posted WM_HOTKEY messages for a previous binding from invoking its replacement.
        do
        {
            if (++_nextId > 0xBFFF) _nextId = 0x200;
        } while (Items.Any(item => item.RegistrationId == _nextId));
        return _register(_nextId, chord) ? _nextId : 0;
    }

    private void Release(ShortcutItemViewModel item)
    {
        if (item.RegistrationId == 0) return;
        _unregister(item.RegistrationId);
        item.RegistrationId = 0;
    }

    internal string ActiveGesture(ShortcutAction action)
    {
        var item = Items.FirstOrDefault(entry => entry.Action == action && entry.RegistrationId != 0);
        return item == null ? "" : item.Chord.ToString().Replace(" + ", "+");
    }

    internal ShortcutAction? Resolve(int id)
    {
        if (_stopped || !Enabled || id == 0) return null;
        var item = Items.FirstOrDefault(entry => entry.RegistrationId == id);
        if (item == null) return null;
        // Windows routes an already-registered combination here instead of PreviewKeyDown.
        if (Recording == null) return item.Action;
        Record(item.Chord);
        return null;
    }

    private void Save()
    {
        var snapshot = new ShortcutSettings { Enabled = Enabled };
        foreach (var item in Items) snapshot.Bindings.Add(item.Action.ToString(), item.Chord);
        _pendingSave = SaveAsync(snapshot, ++_revision);
    }

    private async Task SaveAsync(ShortcutSettings snapshot, int revision)
    {
        bool saved = false;
        try { saved = await _save(snapshot); }
        catch (Exception ex) { AppLog.Caught(ex, "Saving global shortcuts"); }
        if (_stopped || revision != _revision) return;
        _saveFailed = !saved;
        UpdateWarning();
    }

    internal Task StopAsync()
    {
        _stopped = true;
        CancelRecording();
        foreach (var item in Items) Release(item);
        // SettingManager queues all writes in submission order.
        return _pendingSave;
    }
}
