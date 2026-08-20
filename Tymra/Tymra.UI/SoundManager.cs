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
        string soundsDir = Path.Combine(AppContext.BaseDirectory, "Assets", "Sounds");
        if (!Directory.Exists(soundsDir))
        {
            Directory.CreateDirectory(soundsDir);
            return new List<string> { "Default Chime" };
        }

        var files = Directory.GetFiles(soundsDir, "*.mp3");
        var names = new List<string>();
        foreach (var file in files)
        {
            names.Add(Path.GetFileNameWithoutExtension(file));
        }

        if (names.Count == 0) names.Add("Default Chime");
        return names;
    }

    public static void PlaySound(string soundName)
    {
        try
        {
            string soundsDir = Path.Combine(AppContext.BaseDirectory, "Assets", "Sounds");
            string path = Path.Combine(soundsDir, $"{soundName}.mp3");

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
}