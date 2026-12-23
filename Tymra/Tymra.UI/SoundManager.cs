using System;
using System.Collections.Generic;
using System.IO;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace Tymra.UI;

public static class SoundManager
{
    private static readonly MediaPlayer Player = new();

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

            if (File.Exists(path))
            {
                Player.Source = MediaSource.CreateFromUri(new Uri(path));
                Player.Play();
            }
        }
        catch
        {
            // System audio fallback
        }
    }

    public static void Dispose()
    {
        try
        {
            Player.Pause();
            Player.Source = null;
            Player.Dispose();
        }
        catch { }
    }
}