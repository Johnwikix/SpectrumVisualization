using System;

namespace WinExSpectrumTest.Model;

internal sealed class WindowSession
{
    public Guid[] Removed { get; set; } = [];
    public Guid[] WindowIds { get; set; } = [];
}

internal readonly record struct StoredWindowSettings(Guid WindowId, SaveSetting Settings, bool IsFirstLaunch = false);
