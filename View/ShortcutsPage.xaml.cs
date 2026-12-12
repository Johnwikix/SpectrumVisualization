using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using Windows.UI.Core;
using WinExSpectrumTest.Model;
using WinExSpectrumTest.ViewModel;

namespace WinExSpectrumTest.View;

public sealed partial class ShortcutsPage : UserControl
{
    private ShortcutsViewModel ViewModel { get; }

    internal ShortcutsPage(ShortcutsViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }

    internal void Disconnect()
    {
        ViewModel.CancelRecording();
        Bindings.StopTracking();
        ShortcutList.ItemsSource = null;
    }

    private void OnRecord(object sender, RoutedEventArgs args)
    {
        if (sender is Button { DataContext: ShortcutItemViewModel item } button &&
            (button.FocusState != FocusState.Unfocused || button.Focus(FocusState.Programmatic)))
            ViewModel.BeginRecording(item);
    }

    private void OnRecordLostFocus(object sender, RoutedEventArgs args)
    {
        if (sender is Button { DataContext: ShortcutItemViewModel item } && ViewModel.Recording == item)
            ViewModel.CancelRecording();
    }

    private void OnClear(object sender, RoutedEventArgs args)
    {
        if (sender is Button { DataContext: ShortcutItemViewModel item })
            ViewModel.ClearCommand.Execute(item);
    }

    private static bool IsDown(VirtualKey key) =>
        (InputKeyboardSource.GetKeyStateForCurrentThread(key) & CoreVirtualKeyStates.Down) != 0;

    private void OnPreviewKeyDown(object sender, KeyRoutedEventArgs args)
    {
        if (ViewModel.Recording is not { } item) return;
        if (args.Key == VirtualKey.Tab)
        {
            ViewModel.CancelRecording();
            return;
        }

        args.Handled = true;
        if (args.KeyStatus.WasKeyDown) return;
        switch (args.Key)
        {
            case VirtualKey.Control or VirtualKey.LeftControl or VirtualKey.RightControl:
            case VirtualKey.Shift or VirtualKey.LeftShift or VirtualKey.RightShift:
            case VirtualKey.Menu or VirtualKey.LeftMenu or VirtualKey.RightMenu:
            case VirtualKey.LeftWindows or VirtualKey.RightWindows:
                return;
            case VirtualKey.Escape:
                ViewModel.CancelRecording();
                return;
            case VirtualKey.Back or VirtualKey.Delete:
                ViewModel.ClearCommand.Execute(item);
                return;
        }

        uint modifiers = 0;
        if (IsDown(VirtualKey.Control)) modifiers |= ShortcutChord.Control;
        if (IsDown(VirtualKey.Menu)) modifiers |= ShortcutChord.Alt;
        if (IsDown(VirtualKey.Shift)) modifiers |= ShortcutChord.Shift;
        if (IsDown(VirtualKey.LeftWindows) || IsDown(VirtualKey.RightWindows)) modifiers |= ShortcutChord.Windows;
        ViewModel.Record(new ShortcutChord(modifiers, args.Key));
    }
}
