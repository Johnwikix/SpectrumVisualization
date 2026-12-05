using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Vanara.PInvoke;
using static Vanara.PInvoke.Gdi32;

namespace WinExSpectrumTest.Helper;

internal static class DisplayConfigMonitorNames
{
    internal readonly record struct Target(string SourceName, string DevicePath, string? ModelName);

    internal static unsafe Target[] ReadActiveTargets()
    {
        const User32.QDC flags = User32.QDC.QDC_ONLY_ACTIVE_PATHS | User32.QDC.QDC_VIRTUAL_MODE_AWARE;
        // A hotplug can change the required sizes before QueryDisplayConfig fills the buffers.
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (User32.GetDisplayConfigBufferSizes(flags, out uint pathCount, out uint modeCount) != Win32Error.ERROR_SUCCESS || pathCount == 0)
                return [];

            var paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
            var modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
            var result = User32.QueryDisplayConfig(flags, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
            if (result == Win32Error.ERROR_INSUFFICIENT_BUFFER) continue;
            if (result != Win32Error.ERROR_SUCCESS) return [];

            var targets = new Target[pathCount];
            var sources = new Dictionary<(ulong AdapterId, uint Id), string?>();
            int count = 0;
            foreach (ref readonly var path in paths.AsSpan(0, (int)pathCount))
            {
                var sourceKey = (path.sourceInfo.adapterId, path.sourceInfo.id);
                if (!sources.TryGetValue(sourceKey, out string? sourceName))
                {
                    sourceName = ReadSourceName(sourceKey.adapterId, sourceKey.id);
                    sources.Add(sourceKey, sourceName);
                }
                if (sourceName is null) continue;

                TargetNamePacket target = new();
                target.Header.type = DISPLAYCONFIG_DEVICE_INFO_TYPE.DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME;
                target.Header.size = (uint)sizeof(TargetNamePacket);
                target.Header.adapterId = path.targetInfo.adapterId;
                target.Header.id = path.targetInfo.id;
                if (User32.DisplayConfigGetDeviceInfo((nint)(&target)) != Win32Error.ERROR_SUCCESS)
                {
                    // An unnamed path still counts when deciding whether a source has multiple targets.
                    targets[count++] = new Target(sourceName, "", null);
                    continue;
                }

                string? modelName = (target.Flags & DISPLAYCONFIG_TARGET_DEVICE_NAME_FLAGS.friendlyNameFromEdid) != 0
                    ? new string(target.Name).Trim() : null;
                targets[count++] = new Target(sourceName, new string(target.DevicePath), modelName);
            }
            Array.Resize(ref targets, count);
            return targets;
        }
        return [];
    }

    private static unsafe string? ReadSourceName(ulong adapterId, uint sourceId)
    {
        SourceNamePacket source = new();
        source.Header.type = DISPLAYCONFIG_DEVICE_INFO_TYPE.DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME;
        source.Header.size = (uint)sizeof(SourceNamePacket);
        source.Header.adapterId = adapterId;
        source.Header.id = sourceId;
        return User32.DisplayConfigGetDeviceInfo((nint)(&source)) == Win32Error.ERROR_SUCCESS && source.Name[0] != '\0'
            ? new string(source.Name) : null;
    }

    // The native request packets use inline UTF-16 buffers, so pass them directly through the Win32 header pointer.
    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct SourceNamePacket
    {
        public DISPLAYCONFIG_DEVICE_INFO_HEADER Header;
        public fixed char Name[32];
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct TargetNamePacket
    {
        public DISPLAYCONFIG_DEVICE_INFO_HEADER Header;
        public DISPLAYCONFIG_TARGET_DEVICE_NAME_FLAGS Flags;
        public DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY OutputTechnology;
        public ushort EdidManufacturerId, EdidProductCodeId;
        public uint ConnectorInstance;
        public fixed char Name[64];
        public fixed char DevicePath[128];
    }
}
