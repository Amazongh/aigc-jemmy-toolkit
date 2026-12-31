using System;
using System.IO;
using System.Windows.Media;

namespace JemmyWidget;

/// <summary>
/// Clean WPF MediaPlayer-based audio cue player supporting WAV and MP3 with volume control.
/// Automatically releases file handles on playback completion.
/// </summary>
public sealed class SoundPlayerService : IDisposable
{
    private readonly MediaPlayer _player = new();

    public SoundPlayerService()
    {
        _player.MediaEnded += (_, _) =>
        {
            try { _player.Close(); } catch { }
        };
    }

    public void Play(string path, bool enabled, double volume)
    {
        if (!enabled || volume <= 0.01) return;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;

        try
        {
            _player.Stop();
            _player.Close();
            _player.Open(new Uri(path, UriKind.Absolute));
            _player.Volume = Math.Clamp(volume, 0.0, 1.0);
            _player.Position = TimeSpan.Zero;
            _player.Play();
        }
        catch { }
    }

    public void Dispose()
    {
        try
        {
            _player.Stop();
            _player.Close();
        }
        catch { }
    }
}
