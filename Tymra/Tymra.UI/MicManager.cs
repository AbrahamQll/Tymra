using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Enumeration;
using Windows.Foundation;
using Windows.Globalization;
using Windows.Media;
using Windows.Media.Audio;
using Windows.Media.Capture;
using Windows.Media.Devices;
using Windows.Media.MediaProperties;
using Windows.Media.Render;
using Windows.Media.SpeechRecognition;
using WinRT;
using Tymra.Core;

namespace Tymra.UI;

[ComImport]
[Guid("5B0D3235-4DBA-4D44-865E-8F1D0E4FD04D")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal unsafe interface IMemoryBufferByteAccess
{
    void GetBuffer(out byte* buffer, out uint capacity);
}

public class MicManager : IDisposable
{
    private const int MaxSpeechRestartAttempts = 5;

    private AudioGraph? _audioGraph;
    private AudioDeviceInputNode? _inputNode;
    private AudioFrameOutputNode? _frameOutputNode;
    private SpeechRecognizer? _speechRecognizer;
    private DeviceWatcher? _deviceWatcher;
    private bool _watcherEnumerationCompleted;

    private readonly ClapDetectorStateMachine _clapDetector = new();
    private readonly object _clapLock = new();
    private readonly object _audioLock = new();
    private readonly object _speechLock = new();
    private readonly object _watcherLock = new();

    public volatile bool IsDetectionEnabled = true;

    private double _clapSensitivityPercent = 65.0;
    public double ClapSensitivityPercent
    {
        get => Volatile.Read(ref _clapSensitivityPercent);
        set
        {
            double clamped = double.IsFinite(value) ? Math.Clamp(value, 0.0, 100.0) : 65.0;
            Volatile.Write(ref _clapSensitivityPercent, clamped);
            Volatile.Write(ref _clapThreshold, ClapDetectorStateMachine.CalculateLinearThresholdFromSensitivity(clamped));
            lock (_clapLock)
            {
                _clapDetector.ApplyRealWorldSensitivity(clamped);
            }
        }
    }

    private double _clapThreshold = ClapDetectorStateMachine.CalculateLinearThresholdFromSensitivity(65.0);
    public double ClapThreshold
    {
        get => Volatile.Read(ref _clapThreshold);
        set => Volatile.Write(ref _clapThreshold, value);
    }

    private double _inputGainPercent = 100.0;
    public double InputGainPercent
    {
        get => Volatile.Read(ref _inputGainPercent);
        set => Volatile.Write(ref _inputGainPercent, value);
    }

    private volatile bool _isMuted;
    public bool IsMuted
    {
        get => _isMuted;
        set => _isMuted = value;
    }

    private long _lastMeterUpdateTicks;
    private volatile bool _isDisposed;
    private int _audioGraphVersion;
    private int _speechVersion;
    private int _speechRestartAttempts;

    public event Action<double>? OnAudioLevelUpdated;
    public event Action? OnClapDetected;
    public event Action<string>? OnVoiceCommandRecognized;
    public event Action<string>? OnStatusChanged;
    public event Action? OnAudioDevicesChanged;

    public MicManager()
    {
        _clapDetector.ApplyRealWorldSensitivity(_clapSensitivityPercent);
        _clapDetector.OnClapDetected += () =>
        {
            if (IsDetectionEnabled)
            {
                OnClapDetected?.Invoke();
            }
        };
    }

    public static async Task<IReadOnlyList<DeviceInformation>> GetAudioDevicesAsync()
    {
        var merged = new Dictionary<string, DeviceInformation>(StringComparer.OrdinalIgnoreCase);

        try
        {
            // DeviceClass.AudioCapture discovers all active audio capture endpoints including USB headsets & communications mics.
            var classDevices = await DeviceInformation.FindAllAsync(DeviceClass.AudioCapture);
            foreach (var d in classDevices)
            {
                if (d.IsEnabled && !string.IsNullOrWhiteSpace(d.Id))
                {
                    merged[d.Id] = d;
                }
            }
        }
        catch (Exception ex)
        {
            AppLogger.LogWarning("MIC_ENUM", $"DeviceClass.AudioCapture enumeration warning: {ex.Message}");
        }

        try
        {
            var aqsDevices = await DeviceInformation.FindAllAsync(MediaDevice.GetAudioCaptureSelector());
            foreach (var d in aqsDevices)
            {
                if (d.IsEnabled && !string.IsNullOrWhiteSpace(d.Id) && !merged.ContainsKey(d.Id))
                {
                    merged[d.Id] = d;
                }
            }
        }
        catch (Exception ex)
        {
            AppLogger.LogWarning("MIC_ENUM", $"MediaDevice.GetAudioCaptureSelector enumeration warning: {ex.Message}");
        }

        string? defaultCaptureId = null;
        string? defaultCommId = null;
        try { defaultCaptureId = MediaDevice.GetDefaultAudioCaptureId(AudioDeviceRole.Default); } catch { }
        try { defaultCommId = MediaDevice.GetDefaultAudioCaptureId(AudioDeviceRole.Communications); } catch { }

        return merged.Values
            .OrderByDescending(d => string.Equals(d.Id, defaultCaptureId, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(d => string.Equals(d.Id, defaultCommId, StringComparison.OrdinalIgnoreCase))
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public void StartDeviceWatcher()
    {
        lock (_watcherLock)
        {
            if (_isDisposed || _deviceWatcher != null) return;

            try
            {
                _watcherEnumerationCompleted = false;
                var watcher = DeviceInformation.CreateWatcher(DeviceClass.AudioCapture);
                watcher.Added += DeviceWatcher_Changed;
                watcher.Removed += DeviceWatcher_Removed;
                watcher.Updated += DeviceWatcher_Updated;
                watcher.EnumerationCompleted += DeviceWatcher_EnumerationCompleted;
                watcher.Start();
                _deviceWatcher = watcher;
            }
            catch (Exception ex)
            {
                AppLogger.LogWarning("MIC_WATCHER", $"Failed to start audio device watcher: {ex.Message}");
            }
        }
    }

    public void StopDeviceWatcher()
    {
        DeviceWatcher? watcher;
        lock (_watcherLock)
        {
            watcher = _deviceWatcher;
            _deviceWatcher = null;
            _watcherEnumerationCompleted = false;
        }

        if (watcher == null) return;

        try
        {
            watcher.Added -= DeviceWatcher_Changed;
            watcher.Removed -= DeviceWatcher_Removed;
            watcher.Updated -= DeviceWatcher_Updated;
            watcher.EnumerationCompleted -= DeviceWatcher_EnumerationCompleted;
            if (watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
            {
                watcher.Stop();
            }
        }
        catch { }
    }

    private void DeviceWatcher_EnumerationCompleted(DeviceWatcher sender, object args)
    {
        _watcherEnumerationCompleted = true;
    }

    private void DeviceWatcher_Changed(DeviceWatcher sender, DeviceInformation args)
    {
        if (_watcherEnumerationCompleted && !_isDisposed)
        {
            OnAudioDevicesChanged?.Invoke();
        }
    }

    private void DeviceWatcher_Removed(DeviceWatcher sender, DeviceInformationUpdate args)
    {
        if (_watcherEnumerationCompleted && !_isDisposed)
        {
            OnAudioDevicesChanged?.Invoke();
        }
    }

    private void DeviceWatcher_Updated(DeviceWatcher sender, DeviceInformationUpdate args)
    {
        if (_watcherEnumerationCompleted && !_isDisposed)
        {
            OnAudioDevicesChanged?.Invoke();
        }
    }

    public async Task InitializeAudioGraphAsync(DeviceInformation? device)
    {
        StopAudioGraph();
        int version = Interlocked.Increment(ref _audioGraphVersion);
        AudioGraph? localGraph = null;
        AudioDeviceInputNode? localInput = null;
        AudioFrameOutputNode? localFrame = null;

        try
        {
            // Prefer Raw processing + AudioRenderCategory.Other so Windows Voice/AEC APOs don't suppress hand claps
            // and USB headsets with 16kHz / 44.1kHz / stereo formats negotiate natively.
            var rawSettings = new AudioGraphSettings(AudioRenderCategory.Other)
            {
                QuantumSizeSelectionMode = QuantumSizeSelectionMode.LowestLatency,
                DesiredRenderDeviceAudioProcessing = AudioProcessing.Raw
            };

            CreateAudioGraphResult graphResult = await AudioGraph.CreateAsync(rawSettings);
            if (graphResult.Status != AudioGraphCreationStatus.Success)
            {
                var fallbackSettings = new AudioGraphSettings(AudioRenderCategory.Other)
                {
                    QuantumSizeSelectionMode = QuantumSizeSelectionMode.LowestLatency
                };
                graphResult = await AudioGraph.CreateAsync(fallbackSettings);
            }

            if (_isDisposed || version != Volatile.Read(ref _audioGraphVersion))
            {
                if (graphResult.Status == AudioGraphCreationStatus.Success)
                {
                    try { graphResult.Graph.Dispose(); } catch { }
                }
                return;
            }

            if (graphResult.Status != AudioGraphCreationStatus.Success)
            {
                OnStatusChanged?.Invoke($"AudioGraph creation failed: {graphResult.Status}");
                return;
            }

            localGraph = graphResult.Graph;

            // Let AudioGraph negotiate the device's native sample rate/channels instead of forcing 48kHz mono,
            // which breaks many USB/Bluetooth headsets (16kHz / 44.1kHz / 2ch).
            CreateAudioDeviceInputNodeResult inputResult = await TryOpenInputNodeAsync(localGraph, device);

            if (_isDisposed || version != Volatile.Read(ref _audioGraphVersion))
            {
                if (inputResult.Status == AudioDeviceNodeCreationStatus.Success)
                {
                    try { inputResult.DeviceInputNode.Dispose(); } catch { }
                }
                try { localGraph.Dispose(); } catch { }
                return;
            }

            if (inputResult.Status != AudioDeviceNodeCreationStatus.Success)
            {
                string devName = device?.Name ?? "default microphone";
                OnStatusChanged?.Invoke($"Mic open failed for '{devName}': {inputResult.Status}.");
                try { localGraph.Dispose(); } catch { }
                return;
            }

            localInput = inputResult.DeviceInputNode;
            localInput.OutgoingGain = IsMuted ? 0.0 : (InputGainPercent / 100.0);

            // Frame output node uses graph's native 32-bit float PCM encoding (supports mono/stereo and all sample rates)
            localFrame = localGraph.CreateFrameOutputNode(localGraph.EncodingProperties);
            localInput.AddOutgoingConnection(localFrame);

            lock (_audioLock)
            {
                if (_isDisposed || version != Volatile.Read(ref _audioGraphVersion))
                {
                    DisposeAudioObjects(localGraph, localInput, localFrame);
                    return;
                }

                _audioGraph = localGraph;
                _inputNode = localInput;
                _frameOutputNode = localFrame;
                localGraph.QuantumStarted += AudioGraph_QuantumStarted;
            }

            localGraph.Start();
            localInput.Start();

            string activeName = device?.Name ?? "Default Microphone";
            uint sampleRate = localGraph.EncodingProperties.SampleRate;
            uint channels = localGraph.EncodingProperties.ChannelCount;
            OnStatusChanged?.Invoke($"Monitoring '{activeName}' ({sampleRate} Hz, {channels} ch)");
        }
        catch (Exception ex)
        {
            lock (_audioLock)
            {
                if (ReferenceEquals(_audioGraph, localGraph)) _audioGraph = null;
                if (ReferenceEquals(_inputNode, localInput)) _inputNode = null;
                if (ReferenceEquals(_frameOutputNode, localFrame)) _frameOutputNode = null;
            }

            DisposeAudioObjects(localGraph, localInput, localFrame);

            if (!_isDisposed && version == Volatile.Read(ref _audioGraphVersion))
            {
                OnStatusChanged?.Invoke($"AudioGraph init exception: {ex.Message}");
            }
        }
    }

    private static async Task<CreateAudioDeviceInputNodeResult> TryOpenInputNodeAsync(AudioGraph graph, DeviceInformation? device)
    {
        if (device == null)
        {
            return await graph.CreateDeviceInputNodeAsync(MediaCategory.Other);
        }

        // Try native graph encoding across media categories (Other -> Communications -> Speech) so USB headsets work
        // whether Windows classifies them as standard microphones or headset communications devices.
        MediaCategory[] categories = { MediaCategory.Other, MediaCategory.Communications, MediaCategory.Speech };
        CreateAudioDeviceInputNodeResult lastResult = default!;

        foreach (var category in categories)
        {
            try
            {
                lastResult = await graph.CreateDeviceInputNodeAsync(category, graph.EncodingProperties, device);
                if (lastResult.Status == AudioDeviceNodeCreationStatus.Success)
                {
                    return lastResult;
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogWarning("MIC_OPEN", $"CreateDeviceInputNodeAsync({category}, '{device.Name}') failed: {ex.Message}");
            }
        }

        // Fallback: try 48kHz mono float explicitly if graph encoding had an unusual channel layout
        try
        {
            var monoFloat = AudioEncodingProperties.CreatePcm(48000, 1, 32);
            monoFloat.Subtype = MediaEncodingSubtypes.Float;
            var monoResult = await graph.CreateDeviceInputNodeAsync(MediaCategory.Other, monoFloat, device);
            if (monoResult.Status == AudioDeviceNodeCreationStatus.Success)
            {
                return monoResult;
            }
            lastResult = monoResult;
        }
        catch (Exception ex)
        {
            AppLogger.LogWarning("MIC_OPEN", $"CreateDeviceInputNodeAsync(48kHz fallback, '{device.Name}') failed: {ex.Message}");
        }

        return lastResult;
    }

    private void DisposeAudioObjects(AudioGraph? graph, AudioDeviceInputNode? input, AudioFrameOutputNode? frameOutput)
    {
        if (graph != null)
        {
            try { graph.QuantumStarted -= AudioGraph_QuantumStarted; } catch { }
            try { graph.Stop(); } catch { }
        }
        if (input != null)
        {
            try { input.Stop(); } catch { }
        }
        try { frameOutput?.Dispose(); } catch { }
        try { input?.Dispose(); } catch { }
        try { graph?.Dispose(); } catch { }
    }

    private void AudioGraph_QuantumStarted(AudioGraph sender, object args)
    {
        float peak = 0f;
        bool hasSample = false;

        lock (_audioLock)
        {
            if (_isDisposed || _frameOutputNode == null) return;

            try
            {
                using AudioFrame frame = _frameOutputNode.GetFrame();
                hasSample = TryReadAudioFramePeak(frame, out peak);
            }
            catch
            {
                return;
            }
        }

        if (!hasSample) return;

        long nowTicks = MonotonicClock.GetTimestampTicks();
        long prevTicks = Volatile.Read(ref _lastMeterUpdateTicks);
        if (MonotonicClock.GetElapsedSeconds(prevTicks, nowTicks) > 0.033)
        {
            Volatile.Write(ref _lastMeterUpdateTicks, nowTicks);
            double level = Math.Min(100.0, Math.Sqrt(peak) * 100.0);
            OnAudioLevelUpdated?.Invoke(level);
        }

        if (IsDetectionEnabled)
        {
            double threshold = ClapThreshold;
            DateTime now = DateTime.UtcNow;
            lock (_clapLock)
            {
                _clapDetector.ProcessLevel(peak, threshold, now);
            }
        }
    }

    private static unsafe bool TryReadAudioFramePeak(AudioFrame frame, out float peak)
    {
        peak = 0f;
        using AudioBuffer buffer = frame.LockBuffer(AudioBufferAccessMode.Read);
        using IMemoryBufferReference reference = buffer.CreateReference();

        IMemoryBufferByteAccess byteAccess;
        try
        {
            byteAccess = reference.As<IMemoryBufferByteAccess>();
        }
        catch
        {
            return false;
        }

        byteAccess.GetBuffer(out byte* data, out uint capacity);

        if (data == null || capacity == 0) return false;

        float* samples = (float*)data;
        uint sampleCount = capacity / sizeof(float);
        float maxPeak = 0f;
        for (uint i = 0; i < sampleCount; i++)
        {
            float a = Math.Abs(samples[i]);
            if (float.IsFinite(a) && a > maxPeak) maxPeak = a;
        }

        peak = maxPeak;
        return true;
    }

    public async Task InitializeSpeechRecognizerAsync()
    {
        lock (_speechLock)
        {
            if (_isDisposed || _speechRecognizer != null) return;
        }

        int version = Interlocked.Increment(ref _speechVersion);
        SpeechRecognizer? localRecognizer = null;
        try
        {
            Language? selectedLang = SpeechRecognizer.SupportedTopicLanguages
                .FirstOrDefault(l => l.LanguageTag.Equals("en-US", StringComparison.OrdinalIgnoreCase))
                ?? SpeechRecognizer.SystemSpeechLanguage;

            localRecognizer = selectedLang != null
                ? new SpeechRecognizer(selectedLang)
                : new SpeechRecognizer();

            string[] phrases =
            {
                "Start", "Lap", "Stop", "End", "Reset",
                "Shoroo", "Shuru",
                "Doreh", "Dora",
                "Vaysta", "Waysta",
                "Tavaghof", "Tamam",
                "Dobareh"
            };

            localRecognizer.Constraints.Clear();
            localRecognizer.Constraints.Add(
                new SpeechRecognitionListConstraint(phrases, "VoiceCommands"));

            var compile = await localRecognizer.CompileConstraintsAsync();
            if (_isDisposed || version != Volatile.Read(ref _speechVersion))
            {
                try { localRecognizer.Dispose(); } catch { }
                return;
            }

            if (compile.Status != SpeechRecognitionResultStatus.Success)
            {
                try { localRecognizer.Dispose(); } catch { }
                OnStatusChanged?.Invoke($"Speech compile failed: {compile.Status}");
                return;
            }

            lock (_speechLock)
            {
                if (_isDisposed || version != Volatile.Read(ref _speechVersion))
                {
                    try { localRecognizer.Dispose(); } catch { }
                    return;
                }

                localRecognizer.ContinuousRecognitionSession.ResultGenerated +=
                    ContinuousRecognitionSession_ResultGenerated;
                localRecognizer.ContinuousRecognitionSession.Completed +=
                    ContinuousRecognitionSession_Completed;

                _speechRecognizer = localRecognizer;
                _speechRestartAttempts = 0;
            }

            await localRecognizer.ContinuousRecognitionSession
                .StartAsync(SpeechContinuousRecognitionMode.Default);

            if (_isDisposed || version != Volatile.Read(ref _speechVersion))
            {
                lock (_speechLock)
                {
                    if (ReferenceEquals(_speechRecognizer, localRecognizer))
                    {
                        _speechRecognizer = null;
                    }
                }
                DisposeSpeechRecognizerSafely(localRecognizer);
                return;
            }
        }
        catch (Exception ex)
        {
            lock (_speechLock)
            {
                if (ReferenceEquals(_speechRecognizer, localRecognizer))
                {
                    _speechRecognizer = null;
                }
            }
            DisposeSpeechRecognizerSafely(localRecognizer);

            if (!_isDisposed && version == Volatile.Read(ref _speechVersion))
            {
                AppLogger.LogWarning("MIC_SPEECH", $"Speech init error: {ex.Message}");
            }
        }
    }

    private async void ContinuousRecognitionSession_Completed(
        SpeechContinuousRecognitionSession sender,
        SpeechContinuousRecognitionCompletedEventArgs args)
    {
        bool shouldRetry = args.Status is SpeechRecognitionResultStatus.Success
            or SpeechRecognitionResultStatus.TimeoutExceeded
            or SpeechRecognitionResultStatus.PauseLimitExceeded;

        if (!shouldRetry)
        {
            AppLogger.LogWarning("MIC_SPEECH", $"Continuous speech session stopped with non-retryable status: {args.Status}");
            return;
        }

        int version = Volatile.Read(ref _speechVersion);
        lock (_speechLock)
        {
            if (_isDisposed || !IsDetectionEnabled || _speechRecognizer == null ||
                !ReferenceEquals(sender, _speechRecognizer.ContinuousRecognitionSession))
            {
                return;
            }

            if (_speechRestartAttempts >= MaxSpeechRestartAttempts)
            {
                AppLogger.LogWarning("MIC_SPEECH", "Max speech session restart attempts reached.");
                return;
            }

            _speechRestartAttempts++;
        }

        try
        {
            await Task.Delay(250);

            SpeechRecognizer? recognizer;
            lock (_speechLock)
            {
                if (_isDisposed || !IsDetectionEnabled || version != Volatile.Read(ref _speechVersion) ||
                    _speechRecognizer == null ||
                    !ReferenceEquals(sender, _speechRecognizer.ContinuousRecognitionSession))
                {
                    return;
                }

                recognizer = _speechRecognizer;
            }

            await recognizer.ContinuousRecognitionSession
                .StartAsync(SpeechContinuousRecognitionMode.Default);
        }
        catch (Exception ex)
        {
            AppLogger.LogWarning("MIC_SPEECH", $"Speech session restart failed: {ex.Message}");
        }
    }

    private void ContinuousRecognitionSession_ResultGenerated(
        SpeechContinuousRecognitionSession sender,
        SpeechContinuousRecognitionResultGeneratedEventArgs args)
    {
        lock (_speechLock)
        {
            _speechRestartAttempts = 0;
        }

        if (!IsDetectionEnabled) return;
        string text = args.Result.Text?.Trim() ?? "";
        if (string.IsNullOrEmpty(text)) return;
        OnVoiceCommandRecognized?.Invoke(text);
    }

    public void UpdateGain(double gainPercent)
    {
        InputGainPercent = gainPercent;
        lock (_audioLock)
        {
            if (_inputNode != null && !IsMuted)
            {
                try { _inputNode.OutgoingGain = gainPercent / 100.0; } catch { }
            }
        }
    }

    public void SetMute(bool isMuted)
    {
        IsMuted = isMuted;
        lock (_audioLock)
        {
            if (_inputNode != null)
            {
                try { _inputNode.OutgoingGain = isMuted ? 0.0 : (InputGainPercent / 100.0); } catch { }
            }
        }
    }

    public void StopAudioGraph()
    {
        Interlocked.Increment(ref _audioGraphVersion);
        AudioGraph? graph;
        AudioDeviceInputNode? input;
        AudioFrameOutputNode? frameOutput;

        lock (_audioLock)
        {
            graph = _audioGraph;
            input = _inputNode;
            frameOutput = _frameOutputNode;
            _audioGraph = null;
            _inputNode = null;
            _frameOutputNode = null;
        }

        DisposeAudioObjects(graph, input, frameOutput);
    }

    public void StopSpeechRecognizer()
    {
        Interlocked.Increment(ref _speechVersion);
        SpeechRecognizer? recognizer;
        lock (_speechLock)
        {
            recognizer = _speechRecognizer;
            _speechRecognizer = null;
            _speechRestartAttempts = 0;
        }

        DisposeSpeechRecognizerSafely(recognizer);
    }

    private void DisposeSpeechRecognizerSafely(SpeechRecognizer? recognizer)
    {
        if (recognizer == null) return;

        try
        {
            recognizer.ContinuousRecognitionSession.ResultGenerated -= ContinuousRecognitionSession_ResultGenerated;
            recognizer.ContinuousRecognitionSession.Completed -= ContinuousRecognitionSession_Completed;
        }
        catch { }

        try
        {
            var cancelOp = recognizer.ContinuousRecognitionSession.CancelAsync();
            cancelOp.Completed = (_, _) =>
            {
                try { recognizer.Dispose(); } catch { }
            };
        }
        catch
        {
            try { recognizer.Dispose(); } catch { }
        }
    }

    public void Dispose()
    {
        if (_isDisposed) return;
        _isDisposed = true;
        IsDetectionEnabled = false;

        try
        {
            StopDeviceWatcher();
            StopAudioGraph();
            StopSpeechRecognizer();
        }
        catch { }
    }
}
