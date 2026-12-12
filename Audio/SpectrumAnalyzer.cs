using WinExSpectrumTest.Service;
using NAudio.Dsp;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using System;
using System.Diagnostics;
using Vector3 = System.Numerics.Vector3;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

// Keep the existing DataAvailable API while explicitly selecting event-driven loopback.
#pragma warning disable CS0618

namespace WinExSpectrumTest.Audio
{
    /// <summary>
    /// Feature vector layout inside the analyzer's published float buffer.
    /// </summary>
    public static class FeatureIndex
    {
        public const int SubBass = 0;
        public const int Bass = 1;
        public const int LowMid = 2;
        public const int Mid = 3;
        public const int HighMid = 4;
        public const int Presence = 5;
        public const int Brilliance = 6;
        public const int Air = 7;
        public const int Warmth = 8;
        public const int Brightness = 9;
        public const int Sharpness = 10;
        public const int Smoothness = 11;
        public const int Density = 12;
        public const int SpectralCentroid = 13;
        public const int Energy = 14;
        internal const int MotionBass = 15;
        internal const int MotionMid = 16;
        internal const int MotionTreble = 17;
        internal const int CruiseSpectrumStart = MotionTreble + 1;
        internal const int CruiseSpectrumCount = 19;
        public const int Count = CruiseSpectrumStart + CruiseSpectrumCount;
    }

    /// <summary>
    /// WASAPI loopback spectrum analyzer built on NAudio 3.0.
    /// Replaces the previous ManagedBass implementation: captures the render mix,
    /// runs a windowed real FFT and publishes 512 linear frequency bands plus the
    /// timbral feature vector consumed by the visualizer effects.
    /// All hot-path buffers are preallocated; the capture thread only ever mutates
    /// existing state. Each render thread pins the published slot for the duration of its read.
    /// </summary>
    public sealed class SpectrumAnalyzer : IDisposable
    {
        public const int BandCount = 512;
        // 4096 点：WASAPI 混音格式常见 48/96/192kHz，2048 点在 192kHz 下仅 93.75Hz/箱，
        // 低频对数分带（几十 Hz 一根条）会多条共用一个 FFT 箱。4096 提高一倍分辨率。
        public const int FftSize = 4096;
        public const int SpectrumLength = FftSize / 2 + 1;

        private const float SmoothingRate = 0.15f;

        // Trigger configuration (mirrors the "Pulse"/"Meteor" detectors of the ported effect).
        private const int PulseBandStart = 0;
        private const int PulseBandEnd = 12;
        private const float PulseSensitivity = 0.22f;
        private const float PulseCooldown = 45f;
        private const float PulseStrengthScale = 0.25f;

        private const int MeteorBandStart = 92;
        private const int MeteorBandEnd = 340;
        private const float MeteorSensitivity = 0.4f;
        private const float MeteorCooldown = 180f;
        private const float MeteorStrengthScale = 0.5f;

        private const int FluxHistorySize = 40;

        // The stock loopback constructor polls a 100 ms buffer at half its duration.
        // It drains several packets in a burst, so ~100 FFT/s can still leave the
        // renderer holding the same features for 50-60 ms. Wake on device events.
        private sealed class RealtimeLoopbackCapture : WasapiCapture
        {
            private RealtimeLoopbackCapture(MMDevice device, WaveFormat format)
                : base(device,
                    useEventSync: true, audioBufferMillisecondsLength: 20)
            {
                WaveFormat = format;
            }

            public static RealtimeLoopbackCapture Create(string? id, out string name)
            {
                using var devices = id == null ? null : new MMDeviceEnumerator();
                using MMDevice device = devices == null ? WasapiLoopbackCapture.GetDefaultLoopbackCaptureDevice() : devices.GetDevice(id!);
                name = device.FriendlyName;
                return new RealtimeLoopbackCapture(device, LoopbackWaveFormat.Read(device.ID));
            }

            protected override AudioClientStreamFlags GetAudioClientStreamFlags()
                => base.GetAudioClientStreamFlags() | AudioClientStreamFlags.Loopback;
        }

        private readonly object _captureGate = new();
        private readonly object _pcmGate = new();
        private RealtimeLoopbackCapture? _capture;
        private CaptureRun? _captureRun;
        private int _captureUsers;

        private sealed class CaptureRun
        {
            internal readonly TaskCompletionSource Stop = new(TaskCreationOptions.RunContinuationsAsynchronously);
            internal Task Worker = Task.CompletedTask;
        }

        private sealed class CaptureLease(SpectrumAnalyzer owner) : IDisposable
        {
            private SpectrumAnalyzer? _owner = owner;
            public void Dispose() => Interlocked.Exchange(ref _owner, null)?.ReleaseCapture();
        }
        private readonly FftProcessor _fft = new(FftSize, FftWindowType.Hann);
        private readonly Complex[] _spectrum = new Complex[SpectrumLength];
        private static ReadOnlySpan<ushort> CruiseFrequencyEdges =>
            [24, 60, 95, 135, 185, 245, 320, 420, 550, 720, 940, 1250, 1650, 2200, 2950, 3900, 5200, 7000, 9400, 14000];
        private readonly int[] _cruiseBinEdges = new int[FeatureIndex.CruiseSpectrumCount + 1];
        private int _cruiseSampleRate;
        private readonly float[] _mono = new float[FftSize];
        private readonly float[] _left = new float[FftSize];
        private readonly float[] _right = new float[FftSize];
        // 双声道 ring：写入时按声道分离（ch0→L, ch1→R），mono 在展开时平均——
        // mono 频谱与旧行为完全一致，features/节拍检测不受立体声改造影响。
        private readonly float[] _ringL = new float[FftSize];
        private readonly float[] _ringR = new float[FftSize];
        private int _ringFilled;
        private int _ringPos;

        // A stalled renderer can hold a prior publication while capture publishes into another
        // slot. The writer never waits for render workers or changes a slot any of them holds.
        private readonly Publication[] _publications = [new(), new(), new(), new()];
        private static readonly float[] SilentFeatures = new float[FeatureIndex.Count];
        private Publication _published;
        private float _skippedSeconds;
        private readonly float[] _prevBands = new float[BandCount];

        internal sealed class Publication
        {
            internal readonly float[] Bands = new float[BandCount];
            internal readonly float[] Left = new float[BandCount];
            internal readonly float[] Right = new float[BandCount];
            internal readonly float[] Features = new float[FeatureIndex.Count];
            internal Task? CaptureStop;
            internal long PublishedTimestamp;
            internal float MeterLevel;
            internal int Users; // -1 while the capture thread is filling this slot.
            internal int PulseCount, MeteorCount;
            internal float PulseStrength, MeteorStrength;
        }

        public readonly ref struct AudioFrame
        {
            private readonly Publication _slot;

            internal AudioFrame(Publication slot) => _slot = slot;

            public ReadOnlySpan<float> Bands => _slot.Bands;
            public ReadOnlySpan<float> Left => _slot.Left;
            public ReadOnlySpan<float> Right => _slot.Right;
            public ReadOnlySpan<float> Features => _slot.Features;
            private bool IsCurrentCapture => _slot is not null && _slot.CaptureStop?.IsCompleted != true;
            internal ReadOnlySpan<float> CurrentFeatures => IsCurrentCapture ? _slot.Features : SilentFeatures;
            internal float MeterLevel => _slot.MeterLevel;
            internal long PublishedTimestamp => IsCurrentCapture ? _slot.PublishedTimestamp : 0;
            public int PulseTriggerCount => _slot.PulseCount;
            public float PulseTriggerStrength => _slot.PulseStrength;
            public int MeteorTriggerCount => _slot.MeteorCount;
            public float MeteorTriggerStrength => _slot.MeteorStrength;

            public void Dispose()
            {
                if (_slot != null)
                    Interlocked.Decrement(ref _slot.Users);
            }
        }

        // Flux history / beat detection state (one set per trigger).
        private readonly float[] _pulseFluxHistory = new float[FluxHistorySize];
        private int _pulseFluxIndex;
        private float _pulseSmoothedFlux;
        private float _pulsePrevSmoothedFlux;
        private float _pulseBeatHold;

        private readonly float[] _meteorFluxHistory = new float[FluxHistorySize];
        private int _meteorFluxIndex;
        private float _meteorSmoothedFlux;
        private float _meteorPrevSmoothedFlux;
        private float _meteorBeatHold;

        private float _prevBrightness;

        private int _pulseTriggerCount;
        private float _pulseTriggerStrength;
        private int _meteorTriggerCount;
        private float _meteorTriggerStrength;

        private long _publicationCount;
        public long PublicationCount => Volatile.Read(ref _publicationCount);

        private bool _disposed;
        private int _sampleRate;
        private volatile string? _deviceId;
        private volatile bool _demo;
        internal string? DeviceId => _deviceId;
        internal bool Demo => _demo;
        private volatile string _deviceName = "";
        private volatile bool _reconnecting;
        internal string DeviceName => _deviceName;
        internal bool Reconnecting => _reconnecting;

        internal static (string Id, string Name)[] Devices()
        {
            using var devices = new MMDeviceEnumerator();
            var list = new System.Collections.Generic.List<(string, string)>();
            using var endpoints = devices.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
            foreach (var device in endpoints)
            {
                using (device) list.Add((device.ID, device.FriendlyName));
            }
            return list.ToArray();
        }

        internal void SelectDevice(string? id)
        {
            _deviceId = id;
            Reconnect();
        }

        internal void SetDemo(bool enabled)
        {
            _demo = enabled;
            Reconnect();
        }

        internal void Reconnect()
        {
            lock (_captureGate) _captureRun?.Stop.TrySetResult();
        }

        private void OnDefaultChanged(object sender, Windows.Media.Devices.DefaultAudioRenderDeviceChangedEventArgs args)
        {
            if (_deviceId is null && !_demo) Reconnect();
        }

        // The settings meter uses stereo RMS before FFT gain. Rise immediately, then
        // fall through the full 60 dB range in 180 ms, including gaps in loopback data.
        private const float MeterReleaseSeconds = 0.18f;
        private const float MeterRangeDb = 60;

        private static float MeasureLevel(float meanSquare, Publication previous, bool sameCapture, long stamp, float seconds)
        {
            float level = meanSquare > 0 && float.IsFinite(meanSquare)
                ? Math.Clamp(1f + 10f * MathF.Log10(meanSquare) / MeterRangeDb, 0f, 1f)
                : 0;
            // Preserve short bursts between UI ticks, never across capture restarts.
            if (!sameCapture || previous.MeterLevel <= level) return level;
            float elapsed = (float)Stopwatch.GetElapsedTime(previous.PublishedTimestamp, stamp).TotalSeconds;
            return Math.Max(level, previous.MeterLevel - Math.Max(seconds, elapsed) / MeterReleaseSeconds);
        }

        internal float ReadMeterLevel()
        {
            using var frame = ReadFrame();
            long stamp = frame.PublishedTimestamp;
            if (stamp == 0) return 0;
            double age = Stopwatch.GetElapsedTime(stamp).TotalSeconds;
            // Allow normal callback jitter without making a steady tone flicker.
            return Math.Max(0, frame.MeterLevel - (float)Math.Max(0, age - 0.04) / MeterReleaseSeconds);
        }

        internal float SignalLevel()
        {
            using var frame = ReadFrame();
            if (frame.PublishedTimestamp == 0 || Stopwatch.GetElapsedTime(frame.PublishedTimestamp).TotalSeconds > 0.5) return 0;
            float peak = 0;
            foreach (float band in frame.Bands) peak = Math.Max(peak, band);
            return Math.Clamp(peak, 0, 1);
        }

        // Demo has the same single producer and lease lifetime as a real capture. No playback device.
        private async Task RunDemoAsync(CaptureRun run)
        {
            var buffer = new float[960];
            long sample = 0;
            SetSampleRate(48000);
            using var tick = new PeriodicTimer(TimeSpan.FromMilliseconds(20));
            while (!run.Stop.Task.IsCompleted && await tick.WaitForNextTickAsync().ConfigureAwait(false))
            {
                for (int i = 0; i < buffer.Length; i++, sample++)
                {
                    float t = (sample % 384000) / 48000f;
                    float beat = MathF.Exp(-10 * (t % .5f));
                    buffer[i] = .55f * beat * MathF.Sin(MathF.Tau * 80 * t)
                        + .18f * MathF.Sin(MathF.Tau * (220 + 55 * (int)(t * 2)) * t)
                        + .08f * MathF.Sin(MathF.Tau * (880 + 160 * t) * t);
                }
                ProcessSamples(buffer, 1, 48000, run.Stop.Task);
            }
        }

        /// <summary>Overall gain applied to raw FFT magnitudes (user "sensitivity").</summary>
        public float InputGain = 8.0f;

        /// <summary>Actual loopback capture sample rate in Hz.</summary>
        public int SampleRate => Volatile.Read(ref _sampleRate);
        public event Action? SampleRateChanged;

        public SpectrumAnalyzer() : this(captureAudio: true) { }

        /// <summary>Creates isolated analysis buffers for offscreen probes without opening an audio endpoint.</summary>
        public SpectrumAnalyzer(bool captureAudio)
        {
            _published = _publications[0];
            if (captureAudio)
            {
                // Retain the default constructor's capture behavior. The windowed app
                // starts idle and expresses its aggregate demand through capture leases.
                lock (_captureGate)
                {
                    _captureUsers = 1;
                    EnsureCaptureWorker();
                }
            }
        }

        internal IDisposable AcquireCapture()
        {
            lock (_captureGate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                _captureUsers++;
                EnsureCaptureWorker();
                return new CaptureLease(this);
            }
        }

        private void ReleaseCapture()
        {
            lock (_captureGate)
                if (--_captureUsers == 0) _captureRun?.Stop.TrySetResult();
        }

        // Called while holding _captureGate, which also protects worker replacement.
        private void EnsureCaptureWorker()
        {
            if (_captureRun != null || _disposed || _captureUsers == 0) return;
            var run = new CaptureRun();
            _captureRun = run;
            run.Worker = Task.Run(() => RunCaptureAsync(run));
        }

        private async Task RunCaptureAsync(CaptureRun run)
        {
            int failures = 0;
            bool subscribed = false;
            try
            {
                ResetCaptureAnalysis();
                _reconnecting = false;
                if (_demo)
                {
                    await RunDemoAsync(run).ConfigureAwait(false);
                    return;
                }
                try
                {
                    Windows.Media.Devices.MediaDevice.DefaultAudioRenderDeviceChanged += OnDefaultChanged;
                    subscribed = true;
                }
                catch (Exception error) { AppLog.Caught(error); }
                while (!run.Stop.Task.IsCompleted)
                {
                    RealtimeLoopbackCapture? capture = null;
                    var ended = new TaskCompletionSource<StoppedEventArgs>(TaskCreationOptions.RunContinuationsAsynchronously);
                    void OnEnded(object? sender, StoppedEventArgs args) => ended.TrySetResult(args);
                    void OnData(object? sender, WaveInEventArgs args) => OnDataAvailable(sender, args, run.Stop.Task);
                    try
                    {
                        capture = RealtimeLoopbackCapture.Create(_deviceId, out var deviceName);
                        if (run.Stop.Task.IsCompleted) return;
                        capture.DataAvailable += OnData;
                        capture.RecordingStopped += OnEnded;
                        Volatile.Write(ref _capture, capture);
                        capture.StartRecording();
                        _deviceName = deviceName;
                        _reconnecting = false;
                        SetSampleRate(capture.WaveFormat.SampleRate);
                        failures = 0;
                        if (await Task.WhenAny(ended.Task, run.Stop.Task).ConfigureAwait(false) == ended.Task)
                        {
                            var result = await ended.Task.ConfigureAwait(false);
                            App.WriteCrashLog("Audio", "WASAPI loopback stopped; recreating capture.", result.Exception);
                        }
                    }
                    catch (Exception error)
                    {
                        App.WriteCrashLog("Audio", "WASAPI loopback start failed.", error);
                    }
                    finally
                    {
                        if (capture != null)
                        {
                            // Disarm callbacks before waiting for the prior capture to stop.
                            // An in-progress PCM callback releases this gate before new capture starts.
                            lock (_pcmGate) Volatile.Write(ref _capture, null);
                            capture.DataAvailable -= OnData;
                            capture.RecordingStopped -= OnEnded;
                            try { capture.StopRecording(); }
                            catch (Exception error) { AppLog.Caught(error); }
                            try { capture.Dispose(); }
                            catch (Exception error) { AppLog.Caught(error); }
                        }
                    }

                    if (run.Stop.Task.IsCompleted) break;
                    _reconnecting = true;
                    _deviceName = "";
                    SetSampleRate(0);
                    failures = Math.Min(failures + 1, 3);
                    await Task.WhenAny(run.Stop.Task, Task.Delay(TimeSpan.FromSeconds(failures))).ConfigureAwait(false);
                }
            }
            finally
            {
                if (subscribed)
                {
                    try { Windows.Media.Devices.MediaDevice.DefaultAudioRenderDeviceChanged -= OnDefaultChanged; }
                    catch (Exception error) { AppLog.Caught(error); }
                }
                _deviceName = "";
                _reconnecting = false;
                SetSampleRate(0);
                lock (_captureGate)
                {
                    _captureRun = null;
                    EnsureCaptureWorker();
                }
            }
        }

        private void ResetCaptureAnalysis()
        {
            // Each worker starts after the previous worker has detached its callbacks.
            // Preserve trigger counters so consumers can keep their last observed counts.
            Array.Clear(_ringL);
            Array.Clear(_ringR);
            Array.Clear(_prevBands);
            Array.Clear(_pulseFluxHistory);
            Array.Clear(_meteorFluxHistory);
            _ringFilled = _ringPos = _pulseFluxIndex = _meteorFluxIndex = 0;
            _skippedSeconds = _prevBrightness = 0;
            _pulseSmoothedFlux = _pulsePrevSmoothedFlux = _pulseBeatHold = 0;
            _meteorSmoothedFlux = _meteorPrevSmoothedFlux = _meteorBeatHold = 0;
        }

        private void SetSampleRate(int sampleRate)
        {
            if (Interlocked.Exchange(ref _sampleRate, sampleRate) == sampleRate) return;
            try { SampleRateChanged?.Invoke(); }
            catch (Exception error) { AppLog.Caught(error); }
        }

        /// <summary>Pins one coherent audio publication for a synchronous render read.</summary>
        public AudioFrame ReadFrame()
        {
            while (true)
            {
                var slot = Volatile.Read(ref _published);
                int users = Volatile.Read(ref slot.Users);
                if (users < 0 || Interlocked.CompareExchange(ref slot.Users, users + 1, users) != users)
                    continue;
                if (ReferenceEquals(slot, Volatile.Read(ref _published))) return new AudioFrame(slot);
                Interlocked.Decrement(ref slot.Users);
            }
        }

        private void OnDataAvailable(object? sender, WaveInEventArgs args, Task captureStop)
        {
            if (sender is not RealtimeLoopbackCapture capture || args.BytesRecorded <= 0) return;
            lock (_pcmGate)
            {
                if (captureStop.IsCompleted || !ReferenceEquals(capture, Volatile.Read(ref _capture))) return;
                try
                {
                    ReadOnlySpan<float> samples = MemoryMarshal.Cast<byte, float>(args.BufferSpan[..args.BytesRecorded]);
                    var format = capture.WaveFormat;
                    ProcessSamples(samples, format.Channels, format.SampleRate, captureStop);
                }
                catch (Exception error)
                {
                    App.WriteCrashLog("Audio", "Failed to process captured audio.", error);
                }
            }
        }

        // This is also the PCM entry point for isolated analysis without a WASAPI endpoint.
        internal void ProcessSamples(ReadOnlySpan<float> samples, int channels, int sampleRate) =>
            ProcessSamples(samples, channels, sampleRate, captureStop: null);

        private void ProcessSamples(ReadOnlySpan<float> samples, int channels, int sampleRate, Task? captureStop)
        {
            channels = Math.Max(1, channels);
            int frames = samples.Length / channels;
            if (frames <= 0 || sampleRate <= 0) return;

            float sumSquares;
            if (frames >= FftSize)
            {
                sumSquares = AppendStereo(samples.Slice((frames - FftSize) * channels), channels, FftSize, 0);
                _ringFilled = FftSize;
                _ringPos = 0;
            }
            else
            {
                int tail = Math.Min(frames, FftSize - _ringPos);
                sumSquares = AppendStereo(samples, channels, tail, _ringPos);
                if (frames > tail)
                {
                    sumSquares += AppendStereo(samples.Slice(tail * channels), channels, frames - tail, 0);
                }
                _ringPos = (_ringPos + frames) % FftSize;
                _ringFilled = Math.Min(FftSize, _ringFilled + frames);
            }

            var previous = _published;
            Publication? next = null;
            foreach (var slot in _publications)
            {
                if (!ReferenceEquals(slot, previous) && Interlocked.CompareExchange(ref slot.Users, -1, 0) == 0)
                {
                    next = slot;
                    break;
                }
            }
            float seconds = _skippedSeconds + (float)frames / sampleRate;
            if (next == null)
            {
                _skippedSeconds = seconds;
                return;
            }
            _skippedSeconds = 0;

            // Unroll the ring so index 0 is the oldest sample.
            int oldest = _ringFilled < FftSize ? 0 : _ringPos;
            int contiguous = FftSize - oldest;
            _ringL.AsSpan(oldest, contiguous).CopyTo(_left);
            _ringR.AsSpan(oldest, contiguous).CopyTo(_right);
            if (oldest > 0)
            {
                _ringL.AsSpan(0, oldest).CopyTo(_left.AsSpan(contiguous));
                _ringR.AsSpan(0, oldest).CopyTo(_right.AsSpan(contiguous));
            }
            // mono = 双声道平均（时域），频谱语义与改造前逐位一致。
            for (int i = 0; i < FftSize; i++)
            {
                _mono[i] = (_left[i] + _right[i]) * 0.5f;
            }

            try
            {
                Vector3 motionEnergy = TransformBands(_mono, next.Bands, sampleRate);
                AnalyzeCruiseSpectrum(next.Features.AsSpan(FeatureIndex.CruiseSpectrumStart), sampleRate);
                TransformBands(_left, next.Left);
                TransformBands(_right, next.Right);
                bool sameCapture = ReferenceEquals(previous.CaptureStop, captureStop);
                float[] smoothed = sameCapture ? previous.Features : SilentFeatures;
                Analyze(next.Bands, smoothed, next.Features, motionEnergy, seconds);
                next.PulseCount = _pulseTriggerCount;
                next.PulseStrength = _pulseTriggerStrength;
                next.MeteorCount = _meteorTriggerCount;
                next.MeteorStrength = _meteorTriggerStrength;
                next.CaptureStop = captureStop;
                next.PublishedTimestamp = Stopwatch.GetTimestamp();
                float meanSquare = sumSquares / (2 * Math.Min(frames, FftSize));
                next.MeterLevel = MeasureLevel(meanSquare, previous, sameCapture, next.PublishedTimestamp, seconds);
            }
            finally
            {
                Volatile.Write(ref next.Users, 0);
            }
            Volatile.Write(ref _published, next);
            Interlocked.Increment(ref _publicationCount);
        }

        private void AnalyzeCruiseSpectrum(Span<float> columns, int sampleRate)
        {
            if (_cruiseSampleRate != sampleRate)
            {
                var frequencies = CruiseFrequencyEdges;
                const int nyquistBin = FftSize / 2;
                float binsPerHz = FftSize / (float)sampleRate;
                float rangeScale = Math.Min(1f, sampleRate * .5f / frequencies[^1]);
                int previous = 0;
                for (int i = 0; i < _cruiseBinEdges.Length; i++)
                {
                    int preferred = (int)MathF.Ceiling(frequencies[i] * binsPerHz * rangeScale);
                    int remaining = _cruiseBinEdges.Length - 1 - i;
                    // At coarse resolutions, give each low-frequency column its own bin.
                    previous = Math.Clamp(preferred, previous + 1, nyquistBin - remaining);
                    _cruiseBinEdges[i] = previous;
                }
                _cruiseSampleRate = sampleRate;
            }

            for (int i = 0; i < columns.Length; i++)
            {
                float power = 0;
                for (int bin = _cruiseBinEdges[i]; bin < _cruiseBinEdges[i + 1]; bin++)
                {
                    float re = _spectrum[bin].X;
                    float im = _spectrum[bin].Y;
                    power += re * re + im * im;
                }
                columns[i] = MathF.Sqrt(power);
            }
        }

        /// <summary>RealForward 带 1/N 缩放（满幅正弦峰值 0.5），聚合到 512 段取段内峰值。</summary>
        private Vector3 TransformBands(float[] samples, float[] bands, int motionSampleRate = 0)
        {
            _fft.RealForward(samples, _spectrum);
            float binScale = InputGain * 16f;
            int binsPerBand = (SpectrumLength - 1) / BandCount;
            Vector3 motionPower = default;
            // These boundaries correspond to roughly 600 Hz, 3.8 kHz and 12 kHz
            // at 48 kHz. Keep the circuits in those ranges for other device formats.
            bool measureMotion = motionSampleRate > 0;
            int bassEnd = measureMotion ? 13 * 48000 / motionSampleRate : 0;
            int midEnd = measureMotion ? 82 * 48000 / motionSampleRate : 0;
            int trebleEnd = measureMotion ? 256 * 48000 / motionSampleRate : 0;
            for (int i = 0; i < BandCount; i++)
            {
                int start = i * binsPerBand;
                int end = start + binsPerBand;
                float peakPower = 0f;
                for (int b = start; b < end; b++)
                {
                    float re = _spectrum[b].X;
                    float im = _spectrum[b].Y;
                    float power = re * re + im * im;
                    if (power > peakPower) peakPower = power;
                }
                float magnitude = MathF.Sqrt(peakPower) * binScale;
                bands[i] = magnitude > 0f ? MathF.Min(magnitude, 1f) : 0f;
                // The attack detector needs the unclipped magnitudes independently of
                // display sensitivity. Only the mono transform supplies this signal.
                if (measureMotion)
                {
                    if (i < bassEnd) motionPower.X += peakPower;
                    else if (i < midEnd) motionPower.Y += peakPower;
                    else if (i < trebleEnd) motionPower.Z += peakPower;
                }
            }
            return Vector3.SquareRoot(motionPower);
        }

        private float AppendStereo(ReadOnlySpan<float> samples, int channels, int frames, int ringOffset)
        {
            float sumSquares = 0;
            for (int f = 0; f < frames; f++)
            {
                int o = f * channels;
                float l = samples[o];
                float r = channels > 1 ? samples[o + 1] : l;
                int idx = ringOffset + f; // The caller splits writes at the ring boundary.
                _ringL[idx] = l;
                _ringR[idx] = r;
                sumSquares += l * l + r * r;
            }
            return sumSquares;
        }

        private void Analyze(float[] bands, float[] smoothed, float[] target, Vector3 motionEnergy, float dt)
        {
            float sum = 0f, weighted = 0f, diffSum = 0f;
            float sub = 0f, bass = 0f, lowMid = 0f, mid = 0f, highMid = 0f;
            float presence = 0f, brilliance = 0f, air = 0f;
            float pulseFlux = 0f, meteorFlux = 0f;

            for (int i = 0; i < BandCount; i++)
            {
                float v = bands[i];
                sum += v;
                weighted += i * v;
                float prev = _prevBands[i];
                diffSum += MathF.Abs(v - prev);
                if (i <= PulseBandEnd)
                {
                    float d = v - prev;
                    if (d > 0f) pulseFlux += d;
                }
                if (i >= MeteorBandStart && i <= MeteorBandEnd)
                {
                    float d = v - prev;
                    if (d > 0f) meteorFlux += d;
                }
                _prevBands[i] = v;
                if (i <= 4) sub += v;
                else if (i <= 12) bass += v;
                else if (i <= 24) lowMid += v;
                else if (i <= 45) mid += v;
                else if (i <= 81) highMid += v;
                else if (i <= 120) presence += v;
                else if (i <= 180) brilliance += v;
                else if (i <= 255) air += v;
            }

            float mean = sum / BandCount;
            // Normalize flux to a 60 fps reference frame so trigger strengths stay
            // calibration-stable regardless of the WASAPI callback period.
            float fluxScale = 0.016f / MathF.Max(dt, 0.001f);
            EvaluateFlux(ref _pulseSmoothedFlux, ref _pulsePrevSmoothedFlux, _pulseFluxHistory, ref _pulseFluxIndex,
                ref _pulseBeatHold, pulseFlux * fluxScale, dt, PulseSensitivity, PulseCooldown, PulseStrengthScale,
                ref _pulseTriggerCount, ref _pulseTriggerStrength);
            EvaluateFlux(ref _meteorSmoothedFlux, ref _meteorPrevSmoothedFlux, _meteorFluxHistory, ref _meteorFluxIndex,
                ref _meteorBeatHold, meteorFlux * fluxScale, dt, MeteorSensitivity, MeteorCooldown, MeteorStrengthScale,
                ref _meteorTriggerCount, ref _meteorTriggerStrength);

            float bassSum = sub + bass + lowMid;
            float midSum = mid + highMid;
            float trebleSum = presence + brilliance + air;
            float warmth = sum > 0f ? (sub + bass + lowMid + mid) / sum : 0f;
            float brightness = sum > 0f ? trebleSum / sum : 0f;
            float sharpness = MathF.Max(0f, brightness - _prevBrightness) * 10f;
            _prevBrightness = brightness;
            float smoothness = MathF.Max(0f, 1f - diffSum / BandCount * 2f);
            float level = mean * 1.5f;
            int above = 0;
            above += sub / 5f > level ? 1 : 0;
            above += bass / 9f > level ? 1 : 0;
            above += lowMid / 13f > level ? 1 : 0;
            above += mid / 21f > level ? 1 : 0;
            above += highMid / 37f > level ? 1 : 0;
            above += presence / 40f > level ? 1 : 0;
            above += brilliance / 61f > level ? 1 : 0;
            above += air / 76f > level ? 1 : 0;

            target[FeatureIndex.SubBass] = sub / 5f;
            target[FeatureIndex.Bass] = bass / 9f;
            target[FeatureIndex.LowMid] = lowMid / 13f;
            target[FeatureIndex.Mid] = mid / 21f;
            target[FeatureIndex.HighMid] = highMid / 37f;
            target[FeatureIndex.Presence] = presence / 40f;
            target[FeatureIndex.Brilliance] = brilliance / 61f;
            target[FeatureIndex.Air] = air / 76f;
            target[FeatureIndex.Warmth] = warmth;
            target[FeatureIndex.Brightness] = brightness;
            target[FeatureIndex.Sharpness] = sharpness;
            target[FeatureIndex.Smoothness] = smoothness;
            target[FeatureIndex.Density] = above / 8f;
            target[FeatureIndex.SpectralCentroid] = sum > 0f ? weighted / sum / BandCount : 0f;
            target[FeatureIndex.Energy] = mean;

            float follow = 1f - MathF.Pow(1f - SmoothingRate, MathF.Max(dt, 0f) * 60f);
            for (int i = 0; i <= FeatureIndex.Energy; i++)
            {
                target[i] = smoothed[i] + (target[i] - smoothed[i]) * follow;
            }
            target[FeatureIndex.MotionBass] = motionEnergy.X;
            target[FeatureIndex.MotionMid] = motionEnergy.Y;
            target[FeatureIndex.MotionTreble] = motionEnergy.Z;

        }

        private static void EvaluateFlux(ref float smoothedFlux, ref float prevSmoothedFlux, float[] history,
            ref int historyIndex, ref float beatHold, float flux, float dt,
            float sensitivity, float cooldown, float strengthScale,
            ref int triggerCount, ref float triggerStrength)
        {
            // Adapt the smoothing constant to the callback period (matches a 60 fps reference loop).
            float follow = 1f - MathF.Pow(0.6f, MathF.Max(dt, 0.001f) * 60f);
            smoothedFlux += (flux - smoothedFlux) * follow;
            history[historyIndex] = smoothedFlux;
            historyIndex = (historyIndex + 1) % FluxHistorySize;

            float mean = 0f;
            for (int i = 0; i < FluxHistorySize; i++) mean += history[i];
            mean /= FluxHistorySize;
            float variance = 0f;
            for (int i = 0; i < FluxHistorySize; i++)
            {
                float d = history[i] - mean;
                variance += d * d;
            }
            variance /= FluxHistorySize;
            float deviation = MathF.Sqrt(variance);
            float threshold = mean + MathF.Max(0.1f, 5f - sensitivity * 4f) * deviation;

            if (beatHold > 0f)
            {
                beatHold = MathF.Max(0f, beatHold - dt * 60f);
            }
            else
            {
                bool fallingPeak = prevSmoothedFlux > threshold
                    && prevSmoothedFlux >= smoothedFlux
                    && prevSmoothedFlux - smoothedFlux > 1e-4f;
                if (fallingPeak)
                {
                    triggerStrength = prevSmoothedFlux * 2.2f * strengthScale;
                    triggerCount = triggerCount + 1; // render side polls this counter
                    beatHold = cooldown;
                }
            }

            prevSmoothedFlux = smoothedFlux;
        }

        internal Task StopAsync()
        {
            lock (_captureGate)
            {
                _disposed = true;
                _captureRun?.Stop.TrySetResult();
                return _captureRun?.Worker ?? Task.CompletedTask;
            }
        }

        public void Dispose() => StopAsync().GetAwaiter().GetResult();
    }
}
