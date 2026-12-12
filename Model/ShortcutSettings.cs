using System.Collections.Generic;
using Windows.System;

namespace WinExSpectrumTest.Model;

// Persist action names, not the position of a card or a transient RegisterHotKey id.
internal enum ShortcutAction { PauseAll, Wallpaper, EcoMode, Settings, PreviousEffect, NextEffect }

internal sealed class ShortcutSettings
{
    public bool Enabled { get; init; }
    public Dictionary<string, ShortcutChord> Bindings { get; init; } = [];
}

internal readonly record struct ShortcutChord(uint Modifiers, VirtualKey Key)
{
    // RegisterHotKey uses different modifier values from VirtualKeyModifiers.
    internal const uint Alt = 1, Control = 2, Shift = 4, Windows = 8;

    internal static ShortcutChord DefaultFor(ShortcutAction action) => action switch
    {
        ShortcutAction.PauseAll => new(Control | Alt | Shift, VirtualKey.P),
        ShortcutAction.Wallpaper => new(Control | Alt | Shift, VirtualKey.W),
        _ => default
    };

    internal bool IsPlayerDefault => Modifiers == (Control | Alt) && Key is
        VirtualKey.P or VirtualKey.Right or VirtualKey.Left or VirtualKey.Up or VirtualKey.Down or
        VirtualKey.Q or VirtualKey.B or VirtualKey.W or VirtualKey.F or VirtualKey.D or
        VirtualKey.L or VirtualKey.K or VirtualKey.R;

    internal bool IsValid => Modifiers is > 0 and <= 15 && Key != VirtualKey.F12 &&
        !(Modifiers == Alt && Key == VirtualKey.F4) && Key is
            >= VirtualKey.A and <= VirtualKey.Z or >= VirtualKey.Number0 and <= VirtualKey.Number9 or
            >= VirtualKey.F1 and <= VirtualKey.F24 or >= VirtualKey.NumberPad0 and <= VirtualKey.NumberPad9 or
            >= VirtualKey.PageUp and <= VirtualKey.Down or VirtualKey.Space or VirtualKey.Insert;

    public override string ToString()
    {
        string name = Key switch
        {
            >= VirtualKey.Number0 and <= VirtualKey.Number9 => ((char)Key).ToString(),
            VirtualKey.Left => "←",
            VirtualKey.Right => "→",
            VirtualKey.Up => "↑",
            VirtualKey.Down => "↓",
            _ => Key.ToString()
        };
        return ((Modifiers & Control) != 0 ? "Ctrl + " : "") +
               ((Modifiers & Alt) != 0 ? "Alt + " : "") +
               ((Modifiers & Shift) != 0 ? "Shift + " : "") +
               ((Modifiers & Windows) != 0 ? "Win + " : "") + name;
    }
}
