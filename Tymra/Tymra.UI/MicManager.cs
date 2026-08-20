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

    public volatile bool IsDetectionEnabled = true;
    public double ClapThreshold { get; set; } = 0.30;
    public double InputGainPercent { get; set; } = 100.0;
    public bool IsMuted { get; set; } = false;

    private DateTime _lastMeterUpdate = DateTime.MinValue;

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

        try
        {
            var settings = new AudioGraphSettings(AudioRenderCategory.Speech)
            {
                QuantumSizeSelectionMode = QuantumSizeSelectionMode.LowestLatency
            };

            CreateAudioGraphResult graphResult = await AudioGraph.CreateAsync(settings);
            if (graphResult.Status != AudioGraphCreationStatus.Success)
            {
                OnStatusChanged?.Invoke($"AudioGraph creation failed: {graphResult.Status}");
                return;
            }

            _audioGraph = graphResult.Graph;

            AudioEncodingProperties inputEncoding = AudioEncodingProperties.CreatePcm(48000, 1, 32);
            inputEncoding.Subtype = MediaEncodingSubtypes.Float;

            CreateAudioDeviceInputNodeResult inputResult =
                await _audioGraph.CreateDeviceInputNodeAsync(MediaCategory.Speech, inputEncoding, device);

            if (inputResult.Status != AudioDeviceNodeCreationStatus.Success)
            {
                OnStatusChanged?.Invoke($"Mic open failed: {inputResult.Status}.");
                _audioGraph.Dispose();
                _audioGraph = null;
                return;
            }

            _inputNode = inputResult.DeviceInputNode;
            _inputNode.OutgoingGain = IsMuted ? 0.0 : (InputGainPercent / 100.0);

            _frameOutputNode = _audioGraph.CreateFrameOutputNode(inputEncoding);
            _inputNode.AddOutgoingConnection(_frameOutputNode);

            _audioGraph.QuantumStarted += AudioGraph_QuantumStarted;
            _audioGraph.Start();
            _inputNode.Start();

            OnStatusChanged?.Invoke("Microphone initialized and monitoring.");
        }
        catch (Exception ex)
        {
            OnStatusChanged?.Invoke($"AudioGraph init exception: {ex.Message}");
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

        if ((DateTime.Now - _lastMeterUpdate).TotalMilliseconds > 33)
        {
            _lastMeterUpdate = DateTime.Now;
            double level = Math.Min(100.0, Math.Sqrt(peak) * 100.0);
            OnAudioLevelUpdated?.Invoke(level);
        }

        _clapDetector.ProcessLevel(peak, ClapThreshold, DateTime.Now);
    }

    public async Task InitializeSpeechRecognizerAsync()
    {
        try
        {
            var lang = new Language("en-US");
            _speechRecognizer = new SpeechRecognizer(lang);

            string[] phrases =
            {
                "Start", "Lap", "Stop", "End",
                "Shoroo", "Shuru",
                "Doreh", "Dora",
                "Vaysta", "Waysta",
                "Tavaghof", "Tamam"
            };

            _speechRecognizer.Constraints.Clear();
            _speechRecognizer.Constraints.Add(
                new SpeechRecognitionListConstraint(phrases, "VoiceCommands"));

            var compile = await _speechRecognizer.CompileConstraintsAsync();
            if (compile.Status != SpeechRecognitionResultStatus.Success)
            {
                OnStatusChanged?.Invoke($"Speech compile failed: {compile.Status}");
                return;
            }

            _speechRecognizer.ContinuousRecognitionSession.ResultGenerated +=
                ContinuousRecognitionSession_ResultGenerated;
            _speechRecognizer.ContinuousRecognitionSession.Completed +=
                ContinuousRecognitionSession_Completed;

            await _speechRecognizer.ContinuousRecognitionSession
                .StartAsync(SpeechContinuousRecognitionMode.Default);

            OnStatusChanged?.Invoke("Offline speech engine listening continuously...");
        }
        catch (Exception ex)
        {
            OnStatusChanged?.Invoke($"Speech error: {ex.Message}");
        }
    }

    private async void ContinuousRecognitionSession_Completed(
        SpeechContinuousRecognitionSession sender,
        SpeechContinuousRecognitionCompletedEventArgs args)
    {
        if (!IsDetectionEnabled || _speechRecognizer == null) return;
        try
        {
            await Task.Delay(250);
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

    public void Dispose()
    {
        try
        {
            StopAudioGraph();
            _ = _speechRecognizer?.ContinuousRecognitionSession?.StopAsync();
            _speechRecognizer?.Dispose();
        }
        catch { }
    }
}