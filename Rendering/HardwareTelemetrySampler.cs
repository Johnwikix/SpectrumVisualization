using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Vortice.DXGI;
using WinExSpectrumTest.Service;

namespace WinExSpectrumTest.Rendering;

internal readonly record struct HardwareTelemetrySnapshot(
    bool HasSample,
    double? CpuTotalPercent,
    double? CpuProcessPercent,
    double? CpuFrequencyMHz,
    double? CpuPowerWatts,
    string? GpuName,
    double? GpuTotalPercent,
    double? GpuProcessPercent,
    double? GpuClockMHz,
    double? GpuPowerWatts,
    double? GpuTemperatureC,
    ulong? GpuVramUsedBytes,
    ulong? GpuVramTotalBytes,
    ulong? GpuProcessVramBytes,
    ulong ProcessWorkingSetBytes,
    ulong ManagedHeapBytes,
    int Gen0Collections,
    int Gen1Collections,
    int Gen2Collections);

/// <summary>
/// Background hardware telemetry sampler for the debug overlay. Pure NativeAOT P/Invoke &amp;
/// dynamic NVML/PDH/DXGI/EMI queries with zero admin requirement. Owns all native handles on
/// its single background worker and stops all activity when inactive.
/// </summary>
internal sealed class HardwareTelemetrySampler : IDisposable
{
    private readonly object _gate = new();
    private CancellationTokenSource? _cts;
    private Task? _worker;
    private HardwareTelemetrySnapshot _latest;
    private bool _active;
    private bool _disposed;

    internal HardwareTelemetrySnapshot Latest
    {
        get { lock (_gate) return _latest; }
    }

    internal void SetActive(bool active)
    {
        lock (_gate)
        {
            if (_disposed || _active == active) return;
            _active = active;
            if (active)
            {
                _latest = default;
                var cts = new CancellationTokenSource();
                _cts = cts;
                var token = cts.Token;
                var previous = _worker;
                _worker = Task.Run(() => RunLoopAsync(previous, token));
            }
            else
            {
                _cts?.Cancel();
                _cts?.Dispose();
                _cts = null;
                _latest = default;
            }
        }
    }

    private async Task RunLoopAsync(Task? previousWorker, CancellationToken token)
    {
        if (previousWorker != null)
        {
            try { await previousWorker.ConfigureAwait(false); }
            catch (Exception ex) { AppLog.Caught(ex); }
        }
        if (token.IsCancellationRequested) return;

        using var session = new SamplerSession();
        try
        {
            // Take baseline sample for delta counters (CPU times, PDH rate counters, EMI energy).
            session.Prime();
            await Task.Delay(250, token).ConfigureAwait(false);
            while (!token.IsCancellationRequested)
            {
                var snapshot = session.Sample();
                lock (_gate)
                {
                    if (_active && !token.IsCancellationRequested)
                        _latest = snapshot;
                }
                await Task.Delay(1000, token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            AppLog.Caught(ex, "Hardware telemetry worker stopped.");
        }
    }

    public void Dispose()
    {
        Task? worker;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _active = false;
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;
            worker = _worker;
            _worker = null;
            _latest = default;
        }
        if (worker != null)
        {
            _ = worker.ContinueWith(static t =>
            {
                if (t.Exception != null) AppLog.Caught(t.Exception);
            }, TaskScheduler.Default);
        }
    }

    private sealed class SamplerSession : IDisposable
    {
        private readonly int _pid = Environment.ProcessId;
        private readonly string _pidTag = $"pid_{Environment.ProcessId}_";
        private ulong _prevIdle, _prevKernel, _prevUser;
        private ulong _prevProcKernel, _prevProcUser;
        private bool _hasCpuBaseline;

        private readonly DxgiAdapterProbe _dxgi = new();
        private readonly NvmlProbe _nvml;
        private readonly PdhProbe _pdh;
        private readonly EmiPowerProbe _emi = new();

        internal SamplerSession()
        {
            _nvml = new NvmlProbe(_dxgi.AdapterName);
            _pdh = new PdhProbe(_dxgi.AdapterLuidTag, _pidTag);
        }

        internal void Prime()
        {
            TryReadCpuRaw(out _prevIdle, out _prevKernel, out _prevUser, out _prevProcKernel, out _prevProcUser);
            _hasCpuBaseline = true;
            _pdh.Collect();
            _emi.SampleWatts(); // establish initial energy timestamp
        }

        internal HardwareTelemetrySnapshot Sample()
        {
            double? cpuTotal = null, cpuProcess = null;
            if (TryReadCpuRaw(out ulong idle, out ulong kernel, out ulong user, out ulong pKernel, out ulong pUser) && _hasCpuBaseline)
            {
                ulong dIdle = idle - _prevIdle;
                ulong dKernel = kernel - _prevKernel;
                ulong dUser = user - _prevUser;
                ulong total = dKernel + dUser;
                if (total > 0)
                {
                    ulong busy = total > dIdle ? total - dIdle : 0;
                    cpuTotal = Math.Clamp(100.0 * busy / total, 0.0, 100.0);
                    ulong pBusy = (pKernel - _prevProcKernel) + (pUser - _prevProcUser);
                    cpuProcess = Math.Clamp(100.0 * pBusy / total, 0.0, 100.0);
                }
                _prevIdle = idle;
                _prevKernel = kernel;
                _prevUser = user;
                _prevProcKernel = pKernel;
                _prevProcUser = pUser;
            }

            _pdh.Collect();

            double? cpuFreqMhz = ReadCpuFrequencyMhz(_pdh.ReadCpuPerformancePercent());
            double? cpuPowerWatts = _emi.SampleWatts();

            _pdh.ReadGpuUtilization(out double? pdhGpuTotal, out double? pdhGpuProcess);
            _dxgi.ReadMemory(out ulong? dxgiProcessVram, out ulong? dxgiTotalVram);

            double? gpuTotal = pdhGpuTotal;
            double? gpuClock = null;
            double? gpuPower = null;
            double? gpuTemp = null;
            ulong? gpuVramUsed = null;
            ulong? gpuVramTotal = dxgiTotalVram;
            string? gpuName = _dxgi.AdapterName;

            if (_nvml.TrySample(out var nvml))
            {
                gpuTotal = nvml.GpuUtilization ?? gpuTotal;
                gpuClock = nvml.GraphicsClockMhz;
                gpuPower = nvml.PowerWatts;
                gpuTemp = nvml.TemperatureC;
                gpuVramUsed = nvml.MemoryUsedBytes;
                gpuVramTotal = nvml.MemoryTotalBytes ?? gpuVramTotal;
                if (!string.IsNullOrWhiteSpace(nvml.DeviceName)) gpuName = nvml.DeviceName;
            }

            ulong workingSet = ReadProcessWorkingSetBytes();
            ulong managedHeap = (ulong)Math.Max(0, GC.GetTotalMemory(false));

            return new HardwareTelemetrySnapshot(
                HasSample: true,
                CpuTotalPercent: cpuTotal,
                CpuProcessPercent: cpuProcess,
                CpuFrequencyMHz: cpuFreqMhz,
                CpuPowerWatts: cpuPowerWatts,
                GpuName: gpuName,
                GpuTotalPercent: gpuTotal,
                GpuProcessPercent: pdhGpuProcess,
                GpuClockMHz: gpuClock,
                GpuPowerWatts: gpuPower,
                GpuTemperatureC: gpuTemp,
                GpuVramUsedBytes: gpuVramUsed,
                GpuVramTotalBytes: gpuVramTotal,
                GpuProcessVramBytes: dxgiProcessVram,
                ProcessWorkingSetBytes: workingSet,
                ManagedHeapBytes: managedHeap,
                Gen0Collections: GC.CollectionCount(0),
                Gen1Collections: GC.CollectionCount(1),
                Gen2Collections: GC.CollectionCount(2));
        }

        public void Dispose()
        {
            _emi.Dispose();
            _pdh.Dispose();
            _nvml.Dispose();
            _dxgi.Dispose();
        }
    }

    // ---- CPU Times & Power Information ----

    private static bool TryReadCpuRaw(out ulong idle, out ulong kernel, out ulong user, out ulong procKernel, out ulong procUser)
    {
        idle = kernel = user = procKernel = procUser = 0;
        if (GetSystemTimes(out ulong i, out ulong k, out ulong u) == 0) return false;
        idle = i; kernel = k; user = u;
        if (GetProcessTimes(GetCurrentProcess(), out _, out _, out ulong pk, out ulong pu) != 0)
        {
            procKernel = pk;
            procUser = pu;
        }
        return true;
    }

    private static unsafe double? ReadCpuFrequencyMhz(double? pdhPerfPercent)
    {
        int count = Math.Clamp(Environment.ProcessorCount, 1, 256);
        int bytes = count * sizeof(ProcessorPowerInformation);
        var info = stackalloc ProcessorPowerInformation[count];
        if (CallNtPowerInformation(11 /* ProcessorInformation */, null, 0, info, (uint)bytes) != 0)
            return null;

        double maxSum = 0, currentSum = 0;
        int valid = 0;
        for (int i = 0; i < count; i++)
        {
            if (info[i].MaxMhz == 0) continue;
            maxSum += info[i].MaxMhz;
            currentSum += info[i].CurrentMhz > 0 ? info[i].CurrentMhz : info[i].MaxMhz;
            valid++;
        }
        if (valid == 0) return null;
        double baseMhz = maxSum / valid;
        if (pdhPerfPercent is double perf && double.IsFinite(perf) && perf > 1.0 && perf < 400.0)
            return baseMhz * (perf / 100.0);
        return currentSum / valid;
    }

    private static unsafe ulong ReadProcessWorkingSetBytes()
    {
        var counters = new ProcessMemoryCounters { Cb = (uint)sizeof(ProcessMemoryCounters) };
        if (GetProcessMemoryInfo(GetCurrentProcess(), &counters, counters.Cb) != 0)
            return counters.WorkingSetSize;
        return (ulong)Math.Max(0, Environment.WorkingSet);
    }

    // ---- DXGI Adapter & Local VRAM Probe (all GPU vendors) ----

    private sealed class DxgiAdapterProbe : IDisposable
    {
        private IDXGIAdapter3? _adapter;
        private readonly ulong _dedicatedTotal;
        internal string? AdapterName { get; }
        internal string? AdapterLuidTag { get; }

        internal DxgiAdapterProbe()
        {
            try
            {
                using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
                for (uint i = 0; factory.EnumAdapters1(i, out var candidate).Success; i++)
                {
                    using (candidate)
                    {
                        var desc = candidate.Description1;
                        if ((desc.Flags & AdapterFlags.Software) != 0) continue;
                        AdapterName = desc.Description?.Trim();
                        _dedicatedTotal = desc.DedicatedVideoMemory;
                        long luid = System.Runtime.CompilerServices.Unsafe.BitCast<Vortice.Luid, long>(desc.Luid);
                        uint low = unchecked((uint)(luid & 0xFFFFFFFF));
                        uint high = unchecked((uint)((luid >> 32) & 0xFFFFFFFF));
                        AdapterLuidTag = $"luid_0x{high:X8}_0x{low:X8}";
                        _adapter = candidate.QueryInterfaceOrNull<IDXGIAdapter3>();
                        break;
                    }
                }
            }
            catch (Exception ex) { AppLog.Caught(ex); }
        }

        internal void ReadMemory(out ulong? processUsed, out ulong? totalDedicated)
        {
            processUsed = null;
            totalDedicated = _dedicatedTotal > 0 ? _dedicatedTotal : null;
            if (_adapter == null) return;
            try
            {
                var info = _adapter.QueryVideoMemoryInfo(0, MemorySegmentGroup.Local);
                processUsed = info.CurrentUsage;
            }
            catch (Exception ex) { AppLog.Caught(ex); }
        }

        public void Dispose()
        {
            try { _adapter?.Dispose(); }
            catch (Exception ex) { AppLog.Caught(ex); }
            _adapter = null;
        }
    }

    // ---- NVIDIA NVML Dynamic Probe (no admin required) ----

    private readonly record struct NvmlSample(
        string? DeviceName,
        double? GpuUtilization,
        double? GraphicsClockMhz,
        double? PowerWatts,
        double? TemperatureC,
        ulong? MemoryUsedBytes,
        ulong? MemoryTotalBytes);

    private sealed unsafe class NvmlProbe : IDisposable
    {
        private nint _library;
        private nint _device;
        private bool _initialized;
        private string? _deviceName;

        private delegate* unmanaged[Cdecl]<int> _shutdown;
        private delegate* unmanaged[Cdecl]<nint, NvmlUtilization*, int> _getUtil;
        private delegate* unmanaged[Cdecl]<nint, uint, uint*, int> _getClock;
        private delegate* unmanaged[Cdecl]<nint, uint*, int> _getPower;
        private delegate* unmanaged[Cdecl]<nint, uint, uint*, int> _getTemp;
        private delegate* unmanaged[Cdecl]<nint, NvmlMemory*, int> _getMemory;

        internal NvmlProbe(string? preferredAdapterName)
        {
            if (!TryLoadLibrary(out _library)) return;
            try
            {
                var init = (delegate* unmanaged[Cdecl]<int>)GetProc("nvmlInit_v2");
                _shutdown = (delegate* unmanaged[Cdecl]<int>)GetProc("nvmlShutdown");
                var getCount = (delegate* unmanaged[Cdecl]<uint*, int>)GetProc("nvmlDeviceGetCount_v2");
                var getByIndex = (delegate* unmanaged[Cdecl]<uint, nint*, int>)GetProc("nvmlDeviceGetHandleByIndex_v2");
                var getName = (delegate* unmanaged[Cdecl]<nint, byte*, uint, int>)GetProc("nvmlDeviceGetName");
                _getUtil = (delegate* unmanaged[Cdecl]<nint, NvmlUtilization*, int>)GetProc("nvmlDeviceGetUtilizationRates");
                _getClock = (delegate* unmanaged[Cdecl]<nint, uint, uint*, int>)GetProc("nvmlDeviceGetClockInfo");
                _getPower = (delegate* unmanaged[Cdecl]<nint, uint*, int>)GetProc("nvmlDeviceGetPowerUsage");
                _getTemp = (delegate* unmanaged[Cdecl]<nint, uint, uint*, int>)GetProc("nvmlDeviceGetTemperature");
                _getMemory = (delegate* unmanaged[Cdecl]<nint, NvmlMemory*, int>)GetProc("nvmlDeviceGetMemoryInfo");

                if (init == null || _shutdown == null || getCount == null || getByIndex == null) return;
                if (init() != 0) return;
                _initialized = true;

                uint count = 0;
                if (getCount(&count) != 0 || count == 0) return;

                nint firstDevice = 0;
                string? firstName = null;
                byte* nameBuf = stackalloc byte[128];
                for (uint i = 0; i < count; i++)
                {
                    nint handle = 0;
                    if (getByIndex(i, &handle) != 0 || handle == 0) continue;
                    string? name = null;
                    if (getName != null && getName(handle, nameBuf, 128) == 0)
                        name = Marshal.PtrToStringUTF8((nint)nameBuf)?.Trim();

                    if (firstDevice == 0)
                    {
                        firstDevice = handle;
                        firstName = name;
                    }
                    if (!string.IsNullOrWhiteSpace(preferredAdapterName) && !string.IsNullOrWhiteSpace(name)
                        && (preferredAdapterName.Contains(name, StringComparison.OrdinalIgnoreCase)
                            || name.Contains(preferredAdapterName, StringComparison.OrdinalIgnoreCase)))
                    {
                        _device = handle;
                        _deviceName = name;
                        return;
                    }
                }
                _device = firstDevice;
                _deviceName = firstName;
            }
            catch (Exception ex)
            {
                AppLog.Caught(ex, "NVML initialization failed.");
                Dispose();
            }
        }

        internal bool TrySample(out NvmlSample sample)
        {
            sample = default;
            if (!_initialized || _device == 0) return false;

            double? util = null, clock = null, power = null, temp = null;
            ulong? memUsed = null, memTotal = null;

            if (_getUtil != null)
            {
                NvmlUtilization u = default;
                if (_getUtil(_device, &u) == 0) util = Math.Clamp(u.Gpu, 0u, 100u);
            }
            if (_getClock != null)
            {
                uint mhz = 0;
                if (_getClock(_device, 0 /* NVML_CLOCK_GRAPHICS */, &mhz) == 0 && mhz > 0) clock = mhz;
            }
            if (_getPower != null)
            {
                uint mw = 0;
                if (_getPower(_device, &mw) == 0 && mw > 0) power = mw / 1000.0;
            }
            if (_getTemp != null)
            {
                uint t = 0;
                if (_getTemp(_device, 0 /* NVML_TEMPERATURE_GPU */, &t) == 0 && t > 0) temp = t;
            }
            if (_getMemory != null)
            {
                NvmlMemory m = default;
                if (_getMemory(_device, &m) == 0 && m.Total > 0)
                {
                    memUsed = m.Used;
                    memTotal = m.Total;
                }
            }

            sample = new NvmlSample(_deviceName, util, clock, power, temp, memUsed, memTotal);
            return util.HasValue || clock.HasValue || power.HasValue || memUsed.HasValue;
        }

        private nint GetProc(string name) => NativeLibrary.TryGetExport(_library, name, out nint addr) ? addr : 0;

        private static bool TryLoadLibrary(out nint handle)
        {
            if (NativeLibrary.TryLoad("nvml.dll", out handle)) return true;
            string nvsmi = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "NVIDIA Corporation", "NVSMI", "nvml.dll");
            return File.Exists(nvsmi) && NativeLibrary.TryLoad(nvsmi, out handle);
        }

        public void Dispose()
        {
            if (_initialized && _shutdown != null)
            {
                try { _shutdown(); }
                catch (Exception ex) { AppLog.Caught(ex); }
            }
            _initialized = false;
            _device = 0;
            if (_library != 0)
            {
                NativeLibrary.Free(_library);
                _library = 0;
            }
        }
    }

    // ---- PDH Counters (locale-independent via PdhAddEnglishCounterW, no admin required) ----

    private sealed unsafe class PdhProbe : IDisposable
    {
        private const uint PdhFmtDouble = 0x00000200;
        private const uint PdhFmtNoCap100 = 0x00008000;
        private const uint PdhMoreData = 0x800007D2;

        private readonly string? _luidTag;
        private readonly string _pidTag;
        private nint _query;
        private nint _cpuPerfCounter;
        private nint _gpuEngineCounter;
        private byte[] _gpuBuffer = [];

        internal PdhProbe(string? luidTag, string pidTag)
        {
            _luidTag = luidTag;
            _pidTag = pidTag;
            try
            {
                if (PdhOpenQueryW(null, 0, out _query) != 0 || _query == 0)
                {
                    _query = 0;
                    return;
                }
                PdhAddEnglishCounterW(_query, @"\Processor Information(_Total)\% Processor Performance", 0, out _cpuPerfCounter);
                PdhAddEnglishCounterW(_query, @"\GPU Engine(*)\Utilization Percentage", 0, out _gpuEngineCounter);
            }
            catch (Exception ex)
            {
                AppLog.Caught(ex, "PDH query setup failed.");
                Dispose();
            }
        }

        internal void Collect()
        {
            if (_query != 0) PdhCollectQueryData(_query);
        }

        internal double? ReadCpuPerformancePercent()
        {
            if (_cpuPerfCounter == 0) return null;
            PdhFmtCounterValue value = default;
            if (PdhGetFormattedCounterValue(_cpuPerfCounter, PdhFmtDouble | PdhFmtNoCap100, null, &value) == 0
                && value.CStatus is 0 or 1 && double.IsFinite(value.DoubleValue) && value.DoubleValue > 0)
                return value.DoubleValue;
            return null;
        }

        internal void ReadGpuUtilization(out double? totalPercent, out double? processPercent)
        {
            totalPercent = null;
            processPercent = null;
            if (_gpuEngineCounter == 0) return;

            uint bufferSize = (uint)_gpuBuffer.Length;
            uint itemCount = 0;
            uint status;
            if (bufferSize == 0)
            {
                status = PdhGetFormattedCounterArrayW(_gpuEngineCounter, PdhFmtDouble, &bufferSize, &itemCount, null);
                if (status != PdhMoreData || bufferSize == 0 || bufferSize > 16 * 1024 * 1024) return;
                _gpuBuffer = new byte[bufferSize];
            }

            fixed (byte* ptr = _gpuBuffer)
            {
                status = PdhGetFormattedCounterArrayW(_gpuEngineCounter, PdhFmtDouble, &bufferSize, &itemCount, (PdhFmtCounterValueItem*)ptr);
                if (status == PdhMoreData && bufferSize > 0 && bufferSize <= 16 * 1024 * 1024)
                {
                    _gpuBuffer = new byte[bufferSize];
                    fixed (byte* retry = _gpuBuffer)
                    {
                        status = PdhGetFormattedCounterArrayW(_gpuEngineCounter, PdhFmtDouble, &bufferSize, &itemCount, (PdhFmtCounterValueItem*)retry);
                        if (status == 0) AggregateGpuEngines((PdhFmtCounterValueItem*)retry, itemCount, out totalPercent, out processPercent);
                    }
                    return;
                }
                if (status == 0) AggregateGpuEngines((PdhFmtCounterValueItem*)ptr, itemCount, out totalPercent, out processPercent);
            }
        }

        private void AggregateGpuEngines(PdhFmtCounterValueItem* items, uint count, out double? totalPercent, out double? processPercent)
        {
            totalPercent = null;
            processPercent = null;
            if (count == 0) return;

            double sum3D = 0, sumCompute = 0, sumCopy = 0;
            double proc3D = 0, procCompute = 0, procCopy = 0;
            bool sawAdapter = false;

            for (uint i = 0; i < count; i++)
            {
                if (items[i].FmtValue.CStatus is not (0 or 1)) continue;
                double val = items[i].FmtValue.DoubleValue;
                if (!double.IsFinite(val) || val < 0) continue;
                string? name = Marshal.PtrToStringUni((nint)items[i].SzName);
                if (string.IsNullOrEmpty(name)) continue;
                if (_luidTag != null && !name.Contains(_luidTag, StringComparison.OrdinalIgnoreCase)) continue;
                sawAdapter = true;
                bool isProcess = name.Contains(_pidTag, StringComparison.OrdinalIgnoreCase);

                if (name.Contains("engtype_3D", StringComparison.OrdinalIgnoreCase))
                {
                    sum3D += val;
                    if (isProcess) proc3D += val;
                }
                else if (name.Contains("engtype_Compute", StringComparison.OrdinalIgnoreCase)
                    || name.Contains("engtype_Cuda", StringComparison.OrdinalIgnoreCase))
                {
                    sumCompute += val;
                    if (isProcess) procCompute += val;
                }
                else if (name.Contains("engtype_Copy", StringComparison.OrdinalIgnoreCase))
                {
                    sumCopy += val;
                    if (isProcess) procCopy += val;
                }
            }

            if (!sawAdapter) return;
            totalPercent = Math.Clamp(Math.Max(sum3D, Math.Max(sumCompute, sumCopy)), 0.0, 100.0);
            processPercent = Math.Clamp(Math.Max(proc3D, Math.Max(procCompute, procCopy)), 0.0, 100.0);
        }

        public void Dispose()
        {
            if (_query != 0)
            {
                PdhCloseQuery(_query);
                _query = 0;
            }
            _cpuPerfCounter = _gpuEngineCounter = 0;
            _gpuBuffer = [];
        }
    }

    // ---- Windows Energy Metering Interface (EMI / RAPL CPU Package Power, when exposed) ----

    private sealed unsafe class EmiPowerProbe : IDisposable
    {
        private static readonly Guid GuidDeviceEnergyMeter = new("45BD8344-7ED6-49CF-A440-C276C933B053");
        private const uint DigcfPresent = 0x02;
        private const uint DigcfDeviceInterface = 0x10;
        private const uint GenericRead = 0x80000000;
        private const uint FileShareReadWrite = 0x03;
        private const uint OpenExisting = 3;
        // The SDK's emi.h uses FILE_READ_ACCESS with METHOD_BUFFERED.
        private const uint IoctlEmiGetVersion = 0x00224000;
        private const uint IoctlEmiGetMetadataSize = 0x00224004;
        private const uint IoctlEmiGetMetadata = 0x00224008;
        private const uint IoctlEmiGetMeasurement = 0x0022400C;
        private const uint EmiMeasurementUnitPicowattHours = 0;

        private nint _deviceHandle = -1;
        private int _channelIndex = -1;
        private int _channelCount;
        private ulong _prevEnergy;
        private ulong _prevTime;
        private bool _hasBaseline;

        internal EmiPowerProbe()
        {
            try { TryOpenCpuPackageChannel(); }
            catch (Exception ex) { AppLog.Caught(ex); Dispose(); }
        }

        private void TryOpenCpuPackageChannel()
        {
            Guid cls = GuidDeviceEnergyMeter;
            nint devInfo = SetupDiGetClassDevsW(&cls, null, 0, DigcfPresent | DigcfDeviceInterface);
            if (devInfo == 0 || devInfo == -1) return;
            try
            {
                byte* detail = stackalloc byte[4096];
                var iface = new SpDeviceInterfaceData { CbSize = (uint)sizeof(SpDeviceInterfaceData) };
                for (uint idx = 0; SetupDiEnumDeviceInterfaces(devInfo, 0, &cls, idx, &iface) != 0; idx++)
                {
                    uint required = 0;
                    SetupDiGetDeviceInterfaceDetailW(devInfo, &iface, null, 0, &required, null);
                    if (required <= 4 || required > 4096) continue;
                    *(uint*)detail = sizeof(nint) == 8 ? 8u : 6u;
                    if (SetupDiGetDeviceInterfaceDetailW(devInfo, &iface, detail, required, null, null) == 0) continue;
                    string? path = Marshal.PtrToStringUni((nint)(detail + 4));
                    if (string.IsNullOrWhiteSpace(path)) continue;

                    nint handle = CreateFileW(path, GenericRead, FileShareReadWrite, 0, OpenExisting, 0, 0);
                    if (handle == 0 || handle == -1) continue;

                    try
                    {
                        if (!TrySelectPackageChannel(handle, out int chIdx, out int chCount)) continue;
                        _deviceHandle = handle;
                        _channelIndex = chIdx;
                        _channelCount = chCount;
                        return;
                    }
                    finally
                    {
                        if (_deviceHandle != handle) CloseHandle(handle);
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(devInfo);
            }
        }

        private static bool TrySelectPackageChannel(nint handle, out int channelIndex, out int channelCount)
        {
            channelIndex = -1;
            channelCount = 0;
            ushort version = 0;
            uint returned = 0;
            if (DeviceIoControl(handle, IoctlEmiGetVersion, null, 0, &version, sizeof(ushort), &returned, 0) == 0
                || returned != sizeof(ushort) || version is not (1 or 2))
                return false;

            uint metaSize = 0;
            if (DeviceIoControl(handle, IoctlEmiGetMetadataSize, null, 0, &metaSize, sizeof(uint), &returned, 0) == 0
                || returned != sizeof(uint) || metaSize is 0 or > 256 * 1024)
                return false;

            byte[] metaBytes = new byte[metaSize];
            fixed (byte* meta = metaBytes)
            {
                if (DeviceIoControl(handle, IoctlEmiGetMetadata, null, 0, meta, metaSize, &returned, 0) == 0
                    || returned > metaSize)
                    return false;
                return TrySelectPackageChannel(metaBytes.AsSpan(0, (int)returned), version, out channelIndex, out channelCount);
            }
        }

        private static bool TrySelectPackageChannel(ReadOnlySpan<byte> metadata, ushort version, out int channelIndex, out int channelCount)
        {
            channelIndex = -1;
            channelCount = 0;
            // EMI_METADATA_V1 carries one name after the unit, OEM, model and revision.
            const int EmiV1NameOffset = 72;
            if (version == 1)
            {
                if (metadata.Length < EmiV1NameOffset) return false;
                int nameSize = BinaryPrimitives.ReadUInt16LittleEndian(metadata[(EmiV1NameOffset - sizeof(ushort))..]);
                if (nameSize > metadata.Length - EmiV1NameOffset
                    || !IsCpuPackageChannel(metadata.Slice(EmiV1NameOffset, nameSize), BinaryPrimitives.ReadUInt32LittleEndian(metadata)))
                    return false;
                channelIndex = 0;
                channelCount = 1;
                return true;
            }

            // EMI_METADATA_V2 carries a packed array of variable-length channel records.
            const int EmiV2ChannelsOffset = 68, EmiV2ChannelNameOffset = 6;
            if (version != 2 || metadata.Length < EmiV2ChannelsOffset) return false;
            int count = BinaryPrimitives.ReadUInt16LittleEndian(metadata[(EmiV2ChannelsOffset - sizeof(ushort))..]);
            if (count is < 1 or > 64) return false;
            int offset = EmiV2ChannelsOffset;
            for (int i = 0; i < count; i++)
            {
                ReadOnlySpan<byte> channel = metadata[offset..];
                if (channel.Length < EmiV2ChannelNameOffset) return false;
                uint unit = BinaryPrimitives.ReadUInt32LittleEndian(channel);
                int nameSize = BinaryPrimitives.ReadUInt16LittleEndian(channel[sizeof(uint)..]);
                if (nameSize < sizeof(char) || nameSize % sizeof(char) != 0
                    || nameSize > channel.Length - EmiV2ChannelNameOffset)
                    return false;
                if (IsCpuPackageChannel(channel.Slice(EmiV2ChannelNameOffset, nameSize), unit))
                {
                    channelIndex = i;
                    channelCount = count;
                    return true;
                }
                offset += EmiV2ChannelNameOffset + nameSize;
            }
            return false;
        }

        private static bool IsCpuPackageChannel(ReadOnlySpan<byte> nameBytes, uint unit)
        {
            if (unit != EmiMeasurementUnitPicowattHours || nameBytes.Length < sizeof(char) || nameBytes.Length % sizeof(char) != 0)
                return false;
            ReadOnlySpan<char> name = MemoryMarshal.Cast<byte, char>(nameBytes);
            // Some drivers include padding as part of the channel name field size.
            int end = name.IndexOf('\0');
            if (end < 0) return false;
            name = name[..end].Trim();
            const StringComparison compare = StringComparison.OrdinalIgnoreCase;
            // In a name like RAPL_Package0_PP0, Package0 identifies the socket, while PP0 identifies a core rail.
            return name.StartsWith("RAPL_", compare) && name.EndsWith("_PKG", compare)
                || name.Equals("CPU Package", compare) || name.Equals("Processor Package", compare);
        }

        internal double? SampleWatts()
        {
            if (_deviceHandle == -1 || _channelIndex < 0 || _channelCount <= 0) return null;
            int size = _channelCount * sizeof(EmiChannelMeasurement);
            var data = stackalloc EmiChannelMeasurement[_channelCount];
            uint returned = 0;
            if (DeviceIoControl(_deviceHandle, IoctlEmiGetMeasurement, null, 0, data, (uint)size, &returned, 0) == 0
                || returned != (uint)size)
                return null;

            ulong energy = data[_channelIndex].AbsoluteEnergy;
            ulong time = data[_channelIndex].AbsoluteTime; // 100ns ticks
            if (!_hasBaseline)
            {
                _prevEnergy = energy;
                _prevTime = time;
                _hasBaseline = true;
                return null;
            }
            ulong dEnergy = energy >= _prevEnergy ? energy - _prevEnergy : 0;
            ulong dTime = time > _prevTime ? time - _prevTime : 0;
            _prevEnergy = energy;
            _prevTime = time;
            if (dTime == 0 || dEnergy == 0) return null;

            double seconds = dTime / 10_000_000.0;
            // 1 picowatt-hour = 3600 * 1e-12 Joules = 3.6e-9 Joules
            double watts = (dEnergy * 3.6e-9) / seconds;
            return double.IsFinite(watts) && watts is > 0.05 and < 1000.0 ? watts : null;
        }

        public void Dispose()
        {
            if (_deviceHandle != -1 && _deviceHandle != 0)
            {
                CloseHandle(_deviceHandle);
                _deviceHandle = -1;
            }
            _channelIndex = -1;
            _channelCount = 0;
            _hasBaseline = false;
        }
    }

    // ---- Native Structs & P/Invoke Declarations ----

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessorPowerInformation
    {
        public uint Number, MaxMhz, CurrentMhz, MhzLimit, MaxIdleState, CurrentIdleState;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessMemoryCounters
    {
        public uint Cb;
        public uint PageFaultCount;
        public nuint PeakWorkingSetSize;
        public nuint WorkingSetSize;
        public nuint QuotaPeakPagedPoolUsage;
        public nuint QuotaPagedPoolUsage;
        public nuint QuotaPeakNonPagedPoolUsage;
        public nuint QuotaNonPagedPoolUsage;
        public nuint PagefileUsage;
        public nuint PeakPagefileUsage;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlUtilization { public uint Gpu, Memory; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlMemory { public ulong Total, Free, Used; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PdhFmtCounterValue
    {
        public uint CStatus;
        public double DoubleValue;
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct PdhFmtCounterValueItem
    {
        public char* SzName;
        public PdhFmtCounterValue FmtValue;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SpDeviceInterfaceData
    {
        public uint CbSize;
        public Guid InterfaceClassGuid;
        public uint Flags;
        public nuint Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EmiChannelMeasurement
    {
        public ulong AbsoluteEnergy;
        public ulong AbsoluteTime;
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern int GetSystemTimes(out ulong idleTime, out ulong kernelTime, out ulong userTime);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern nint GetCurrentProcess();

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern int GetProcessTimes(nint process, out ulong creation, out ulong exit, out ulong kernel, out ulong user);

    [DllImport("powrprof.dll", ExactSpelling = true)]
    private static extern unsafe int CallNtPowerInformation(int informationLevel, void* inputBuffer, uint inputLength, void* outputBuffer, uint outputLength);

    [DllImport("kernel32.dll", EntryPoint = "K32GetProcessMemoryInfo", ExactSpelling = true)]
    private static extern unsafe int GetProcessMemoryInfo(nint process, ProcessMemoryCounters* counters, uint cb);

    [DllImport("pdh.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQueryW(string? dataSource, nuint userData, out nint query);

    [DllImport("pdh.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounterW(nint query, string fullCounterPath, nuint userData, out nint counter);

    [DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhCollectQueryData(nint query);

    [DllImport("pdh.dll", ExactSpelling = true)]
    private static extern unsafe uint PdhGetFormattedCounterValue(nint counter, uint format, uint* type, PdhFmtCounterValue* value);

    [DllImport("pdh.dll", ExactSpelling = true)]
    private static extern unsafe uint PdhGetFormattedCounterArrayW(nint counter, uint format, uint* bufferSize, uint* itemCount, PdhFmtCounterValueItem* itemBuffer);

    [DllImport("pdh.dll", ExactSpelling = true)]
    private static extern uint PdhCloseQuery(nint query);

    [DllImport("setupapi.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern unsafe nint SetupDiGetClassDevsW(Guid* classGuid, string? enumerator, nint hwndParent, uint flags);

    [DllImport("setupapi.dll", ExactSpelling = true)]
    private static extern unsafe int SetupDiEnumDeviceInterfaces(nint deviceInfoSet, nint deviceInfoData, Guid* interfaceClassGuid, uint memberIndex, SpDeviceInterfaceData* deviceInterfaceData);

    [DllImport("setupapi.dll", ExactSpelling = true)]
    private static extern unsafe int SetupDiGetDeviceInterfaceDetailW(nint deviceInfoSet, SpDeviceInterfaceData* deviceInterfaceData, void* detailData, uint detailDataSize, uint* requiredSize, void* deviceInfoData);

    [DllImport("setupapi.dll", ExactSpelling = true)]
    private static extern int SetupDiDestroyDeviceInfoList(nint deviceInfoSet);

    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern nint CreateFileW(string fileName, uint desiredAccess, uint shareMode, nint securityAttributes, uint creationDisposition, uint flagsAndAttributes, nint templateFile);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern unsafe int DeviceIoControl(nint device, uint ioControlCode, void* inBuffer, uint inBufferSize, void* outBuffer, uint outBufferSize, uint* bytesReturned, nint overlapped);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern int CloseHandle(nint handle);
}
