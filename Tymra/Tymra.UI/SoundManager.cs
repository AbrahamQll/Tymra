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
    private static bool _isDisposed;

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

    public static void PlaySound(string soundName)
    {
        try
        {
            string safeName = Path.GetFileName(soundName);
            if (string.IsNullOrWhiteSpace(safeName) || safeName.StartsWith("None", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            string soundsDir = Path.Combine(AppContext.BaseDirectory, "Assets", "Sounds");
            string path = Path.Combine(soundsDir, $"{safeName}.mp3");

            if (!File.Exists(path)) return;

            lock (SyncLock)
            {
                if (_isDisposed) return;

                _player ??= new MediaPlayer();
                var oldSource = _currentSource;
                var newSource = MediaSource.CreateFromUri(new Uri(path));
                _currentSource = newSource;
                _player.Source = newSource;
                _player.Play();

                if (oldSource != null)
                {
                    try { oldSource.Dispose(); } catch { }
                }
            }
        }
        catch (Exception ex)
        {
            AppLogger.LogWarning("SOUND", $"PlaySound failed: {ex.Message}");
        }
    }

    public static void Dispose()
    {
        lock (SyncLock)
        {
            _isDisposed = true;
            try
            {
                if (_player != null)
                {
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