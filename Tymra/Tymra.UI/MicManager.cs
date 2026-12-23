using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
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

public class MicManager
{
    private AudioGraph? _audioGraph;
    private AudioDeviceInputNode? _inputNode;
    private AudioFrameOutputNode? _frameOutputNode;
    private SpeechRecognizer? _speechRecognizer;

    private readonly ClapDetectorStateMachine _clapDetector = new();
    private readonly object _clapLock = new();

    public volatile bool IsDetectionEnabled = true;
    public double ClapThreshold { get; set; } = 0.30;
    public double InputGainPercent { get; set; } = 100.0;
    public bool IsMuted { get; set; } = false;

    private long _lastMeterUpdateTicks;
    private volatile bool _isDisposed;
    private int _audioGraphVersion;
    private int _speechVersion;

    public event Action<double>? OnAudioLevelUpdated;
    public event Action? OnClapDetected;
    public event Action<string>? OnVoiceCommandRecognized;
    public event Action<string>? OnStatusChanged;

    public MicManager()
    {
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
        var devices = await DeviceInformation.FindAllAsync(MediaDevice.GetAudioCaptureSelector());
        return devices;
    }

    public async Task InitializeAudioGraphAsync(DeviceInformation device)
    {
        StopAudioGraph();
        int version = System.Threading.Interlocked.Increment(ref _audioGraphVersion);
        AudioGraph? localGraph = null;
        AudioDeviceInputNode? localInput = null;
        AudioFrameOutputNode? localFrame = null;

        try
        {
            var settings = new AudioGraphSettings(AudioRenderCategory.Speech)
            {
                QuantumSizeSelectionMode = QuantumSizeSelectionMode.LowestLatency
            };

            CreateAudioGraphResult graphResult = await AudioGraph.CreateAsync(settings);
            if (_isDisposed || version != System.Threading.Volatile.Read(ref _audioGraphVersion))
            {
                if (graphResult.Status == AudioGraphCreationStatus.Success) graphResult.Graph.Dispose();
                return;
            }

            if (graphResult.Status != AudioGraphCreationStatus.Success)
            {
                OnStatusChanged?.Invoke($"AudioGraph creation failed: {graphResult.Status}");
                return;
            }

            localGraph = graphResult.Graph;

            AudioEncodingProperties inputEncoding = AudioEncodingProperties.CreatePcm(48000, 1, 32);
            inputEncoding.Subtype = MediaEncodingSubtypes.Float;

            CreateAudioDeviceInputNodeResult inputResult =
                await localGraph.CreateDeviceInputNodeAsync(MediaCategory.Speech, inputEncoding, device);

            if (_isDisposed || version != System.Threading.Volatile.Read(ref _audioGraphVersion))
            {
                if (inputResult.Status == AudioDeviceNodeCreationStatus.Success) inputResult.DeviceInputNode.Dispose();
                localGraph.Dispose();
                return;
            }

            if (inputResult.Status != AudioDeviceNodeCreationStatus.Success)
            {
                OnStatusChanged?.Invoke($"Mic open failed: {inputResult.Status}.");
                localGraph.Dispose();
                return;
            }

            localInput = inputResult.DeviceInputNode;
            localInput.OutgoingGain = IsMuted ? 0.0 : (InputGainPercent / 100.0);

            localFrame = localGraph.CreateFrameOutputNode(inputEncoding);
            localInput.AddOutgoingConnection(localFrame);

            _audioGraph = localGraph;
            _inputNode = localInput;
            _frameOutputNode = localFrame;

            localGraph.QuantumStarted += AudioGraph_QuantumStarted;
            localGraph.Start();
            localInput.Start();

            OnStatusChanged?.Invoke("Microphone initialized and monitoring.");
        }
        catch (Exception ex)
        {
            localFrame?.Dispose();
            localInput?.Dispose();
            localGraph?.Dispose();
            if (!_isDisposed && version == System.Threading.Volatile.Read(ref _audioGraphVersion))
            {
                OnStatusChanged?.Invoke($"AudioGraph init exception: {ex.Message}");
            }
        }
    }

    private void AudioGraph_QuantumStarted(AudioGraph sender, object args)
    {
        try
        {
            if (_frameOutputNode != null)
            {
                using AudioFrame frame = _frameOutputNode.GetFrame();
                ProcessAudioFrame(frame);
            }
        }
        catch
        {
            // Ignore transient frame errors
        }
    }

    private unsafe void ProcessAudioFrame(AudioFrame frame)
    {
        using AudioBuffer buffer = frame.LockBuffer(AudioBufferAccessMode.Read);
        using IMemoryBufferReference reference = buffer.CreateReference();

        IMemoryBufferByteAccess byteAccess;
        try
        {
            byteAccess = reference.As<IMemoryBufferByteAccess>();
        }
        catch
        {
            return;
        }

        byteAccess.GetBuffer(out byte* data, out uint capacity);

        if (data == null || capacity == 0) return;

        float* samples = (float*)data;
        uint sampleCount = capacity / sizeof(float);
        float peak = 0f;
        for (uint i = 0; i < sampleCount; i++)
        {
            float a = Math.Abs(samples[i]);
            if (a > peak) peak = a;
        }

        long nowTicks = MonotonicClock.GetTimestampTicks();
        if (MonotonicClock.GetElapsedSeconds(_lastMeterUpdateTicks, nowTicks) > 0.033)
        {
            _lastMeterUpdateTicks = nowTicks;
            double level = Math.Min(100.0, Math.Sqrt(peak) * 100.0);
            OnAudioLevelUpdated?.Invoke(level);
        }

        if (IsDetectionEnabled)
        {
            DateTime now = DateTime.UtcNow;
            lock (_clapLock)
            {
                _clapDetector.ProcessLevel(peak, ClapThreshold, now);
            }
        }
    }

    public async Task InitializeSpeechRecognizerAsync()
    {
        if (_isDisposed || _speechRecognizer != null) return;
        int version = System.Threading.Interlocked.Increment(ref _speechVersion);
        SpeechRecognizer? localRecognizer = null;
        try
        {
            var lang = new Language("en-US");
            localRecognizer = new SpeechRecognizer(lang);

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
            if (_isDisposed || version != System.Threading.Volatile.Read(ref _speechVersion))
            {
                localRecognizer.Dispose();
                return;
            }

            if (compile.Status != SpeechRecognitionResultStatus.Success)
            {
                localRecognizer.Dispose();
                OnStatusChanged?.Invoke($"Speech compile failed: {compile.Status}");
                return;
            }

            localRecognizer.ContinuousRecognitionSession.ResultGenerated +=
                ContinuousRecognitionSession_ResultGenerated;
            localRecognizer.ContinuousRecognitionSession.Completed +=
                ContinuousRecognitionSession_Completed;

            _speechRecognizer = localRecognizer;

            await localRecognizer.ContinuousRecognitionSession
                .StartAsync(SpeechContinuousRecognitionMode.Default);

            if (_isDisposed || version != System.Threading.Volatile.Read(ref _speechVersion))
            {
                StopSpeechRecognizer();
                return;
            }

            OnStatusChanged?.Invoke("Offline speech engine listening continuously...");
        }
        catch (Exception ex)
        {
            try { localRecognizer?.Dispose(); } catch { }
            if (ReferenceEquals(_speechRecognizer, localRecognizer)) _speechRecognizer = null;
            if (!_isDisposed && version == System.Threading.Volatile.Read(ref _speechVersion))
            {
                OnStatusChanged?.Invoke($"Speech error: {ex.Message}");
            }
        }
    }

    private async void ContinuousRecognitionSession_Completed(
        SpeechContinuousRecognitionSession sender,
        SpeechContinuousRecognitionCompletedEventArgs args)
    {
        if (_isDisposed || !IsDetectionEnabled || _speechRecognizer == null) return;
        try
        {
            await Task.Delay(250);
            if (_isDisposed || !IsDetectionEnabled || _speechRecognizer == null) return;
            await _speechRecognizer.ContinuousRecognitionSession
                .StartAsync(SpeechContinuousRecognitionMode.Default);
        }
        catch { }
    }

    private void ContinuousRecognitionSession_ResultGenerated(
        SpeechContinuousRecognitionSession sender,
        SpeechContinuousRecognitionResultGeneratedEventArgs args)
    {
        if (!IsDetectionEnabled) return;
        string text = args.Result.Text?.Trim() ?? "";
        if (string.IsNullOrEmpty(text)) return;
        OnVoiceCommandRecognized?.Invoke(text);
    }

    public void UpdateGain(double gainPercent)
    {
        InputGainPercent = gainPercent;
        if (_inputNode != null && !IsMuted)
        {
            _inputNode.OutgoingGain = gainPercent / 100.0;
        }
    }

    public void SetMute(bool isMuted)
    {
        IsMuted = isMuted;
        if (_inputNode != null)
        {
            _inputNode.OutgoingGain = isMuted ? 0.0 : (InputGainPercent / 100.0);
        }
    }

    public void StopAudioGraph()
    {
        System.Threading.Interlocked.Increment(ref _audioGraphVersion);
        if (_audioGraph != null)
        {
            _audioGraph.QuantumStarted -= AudioGraph_QuantumStarted;
            _audioGraph.Stop();
        }
        _frameOutputNode?.Dispose();
        _frameOutputNode = null;
        _inputNode?.Dispose();
        _inputNode = null;
        _audioGraph?.Dispose();
        _audioGraph = null;
    }

    public void StopSpeechRecognizer()
    {
        System.Threading.Interlocked.Increment(ref _speechVersion);
        var recognizer = _speechRecognizer;
        _speechRecognizer = null;
        if (recognizer != null)
        {
            try
            {
                recognizer.ContinuousRecognitionSession.ResultGenerated -= ContinuousRecognitionSession_ResultGenerated;
                recognizer.ContinuousRecognitionSession.Completed -= ContinuousRecognitionSession_Completed;
                _ = recognizer.ContinuousRecognitionSession.CancelAsync();
            }
            catch { }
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
            StopAudioGraph();
            StopSpeechRecognizer();
        }
        catch { }
    }
}