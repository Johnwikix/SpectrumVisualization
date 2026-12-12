using System;

namespace WinExSpectrumTest.Rendering;

/// <summary>UI-thread projection of the active GPU host's capabilities and actual reconstruction mode.</summary>
internal sealed class ReconstructionAvailability
{
    internal ReconstructionStatus Status { get; private set; }
    // Keep the last capability when switching to Win2D, but clear live rendering status.
    internal bool? HardwareRaytracing { get; private set; }
    internal bool Known { get; private set; }
    internal event Action? Changed;

    internal void Set(ReconstructionStatus status)
    {
        if (Known && Status == status) return;
        Status = status;
        HardwareRaytracing = status.HardwareRaytracing;
        Known = true;
        Changed?.Invoke();
    }

    internal bool Supports(ReconstructionMode mode) => Known && (Status.Capabilities & (1u << (int)mode)) != 0;

    internal void Clear()
    {
        if (!Known) return;
        Known = false;
        Status = default;
        Changed?.Invoke();
    }
}
