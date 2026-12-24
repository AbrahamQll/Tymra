using System;
using System.Collections.Generic;
using System.IO;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace Tymra.UI;

public static class SoundManager
{
    private static readonly object SyncLock = new();
    private static MediaPlayer? _player;
    private static MediaSource? _currentSource;
    private static string? _currentSoundName;
    private static bool _isPlaying;
    private static bool _isPaused;
    private static bool _isDisposed;

    public static event Action? OnPlaybackStateChanged;

    public static bool IsSoundPlaying(string? soundName)
    {
        if (string.IsNullOrWhiteSpace(soundName)) return false;
        lock (SyncLock)
        {
            return _isPlaying && string.Equals(_currentSoundName, soundName, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static bool IsSoundPaused(string? soundName)
    {
        if (string.IsNullOrWhiteSpace(soundName)) return false;
        lock (SyncLock)
        {
            return _isPaused && string.Equals(_currentSoundName, soundName, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static IReadOnlyList<string> GetAvailableSounds()
    {
        var names = new List<string> { "None (Silent)" };

        string soundsDir = Path.Combine(AppContext.BaseDirectory, "Assets", "Sounds");
        if (Directory.Exists(soundsDir))
        {
            var files = Directory.GetFiles(soundsDir, "*.mp3");
            foreach (var file in files)
            {
                names.Add(Path.GetFileNameWithoutExtension(file));
            }
        }

        return names;
    }

    /// <summary>
    /// Plays a sample of the given sound, pauses it if currently playing (preserving position),
    /// or resumes it from where it was paused.
    /// </summary>
    public static bool TogglePlayPause(string? soundName)
    {
        if (string.IsNullOrWhiteSpace(soundName) || soundName.StartsWith("None", StringComparison.OrdinalIgnoreCase))
        {
            StopSound();
            return false;
        }

        bool stateChanged = false;
        bool nowPlaying = false;

        lock (SyncLock)
        {
            if (_isDisposed) return false;

            if (_player != null && string.Equals(_currentSoundName, soundName, StringComparison.OrdinalIgnoreCase))
            {
                if (_isPlaying)
                {
                    try { _player.Pause(); } catch { }
                    _isPlaying = false;
                    _isPaused = true;
                    stateChanged = true;
                    nowPlaying = false;
                }
                else if (_isPaused)
                {
                    try { _player.Play(); } catch { }
                    _isPlaying = true;
                    _isPaused = false;
                    stateChanged = true;
                    nowPlaying = true;
                }
            }
        }

        if (stateChanged)
        {
            RaisePlaybackStateChanged();
            return nowPlaying;
        }

        return PlaySound(soundName);
    }

    public static bool TogglePreview(string? soundName) => TogglePlayPause(soundName);

    public static bool PlaySound(string? soundName)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(soundName)) return false;

            string safeName = Path.GetFileName(soundName);
            if (string.IsNullOrWhiteSpace(safeName) || safeName.StartsWith("None", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string soundsDir = Path.Combine(AppContext.BaseDirectory, "Assets", "Sounds");
            string path = Path.Combine(soundsDir, $"{safeName}.mp3");

            if (!File.Exists(path)) return false;

            lock (SyncLock)
            {
                if (_isDisposed) return false;

                if (_player == null)
                {
                    _player = new MediaPlayer();
                    _player.MediaEnded += Player_MediaEnded;
                }

                var oldSource = _currentSource;
                var newSource = MediaSource.CreateFromUri(new Uri(path));
                _currentSource = newSource;
                _currentSoundName = soundName;
                _isPlaying = true;
                _isPaused = false;
                _player.Source = newSource;
                _player.Play();

                if (oldSource != null)
                {
                    try { oldSource.Dispose(); } catch { }
                }
            }

            RaisePlaybackStateChanged();
            return true;
        }
        catch (Exception ex)
        {
            AppLogger.LogWarning("SOUND", $"PlaySound failed: {ex.Message}");
            return false;
        }
    }

    public static void PauseSound()
    {
        bool changed = false;
        lock (SyncLock)
        {
            if (_player != null && _isPlaying)
            {
                try { _player.Pause(); } catch { }
                _isPlaying = false;
                _isPaused = true;
                changed = true;
            }
        }

        if (changed) RaisePlaybackStateChanged();
    }

    public static void StopSound()
    {
        bool changed;
        lock (SyncLock)
        {
            changed = _isPlaying || _isPaused || _currentSoundName != null;
            StopSoundLocked();
        }

        if (changed) RaisePlaybackStateChanged();
    }

    private static void StopSoundLocked()
    {
        _isPlaying = false;
        _isPaused = false;
        _currentSoundName = null;
        try
        {
            if (_player != null)
            {
                _player.Pause();
                _player.Source = null;
            }
        }
        catch { }

        try
        {
            _currentSource?.Dispose();
            _currentSource = null;
        }
        catch { }
    }

    private static void Player_MediaEnded(MediaPlayer sender, object args)
    {
        lock (SyncLock)
        {
            _isPlaying = false;
            _isPaused = false;
            _currentSoundName = null;
        }

        RaisePlaybackStateChanged();
    }

    private static void RaisePlaybackStateChanged()
    {
        try { OnPlaybackStateChanged?.Invoke(); } catch { }
    }

    public static void Dispose()
    {
        lock (SyncLock)
        {
            _isDisposed = true;
            _isPlaying = false;
            _isPaused = false;
            _currentSoundName = null;
            try
            {
                if (_player != null)
                {
                    _player.MediaEnded -= Player_MediaEnded;
                    _player.Pause();
                    _player.Source = null;
                    _player.Dispose();
                    _player = null;
                }
            }
            catch { }

            try
            {
                _currentSource?.Dispose();
                _currentSource = null;
            }
            catch { }
        }
    }
}