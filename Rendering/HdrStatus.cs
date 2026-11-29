using System;

namespace WinExSpectrumTest.Rendering;

internal enum HdrOutputMode { Unsupported, Disabled, Starting, Unavailable, Active, Failed }

/// <summary>UI-thread-only, transient output state. User preferences remain in AppSettings.</summary>
internal sealed class HdrStatus
{
    public event Action? Changed;
    public HdrOutputMode Mode { get; private set; } = HdrOutputMode.Unsupported;
    public void Set(HdrOutputMode mode)
    {
        if (Mode == mode) return;
        Mode = mode;
        Changed?.Invoke();
    }
}
