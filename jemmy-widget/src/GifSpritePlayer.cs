using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WpfImage = System.Windows.Controls.Image;

namespace JemmyWidget;

/// <summary>
/// Zero-dependency sprite loader for WPF Image supporting static PNG/JPG/WebP AND animated GIFs!
/// </summary>
public sealed class GifSpritePlayer : IDisposable
{
    private sealed record SpriteCacheEntry(List<BitmapSource> Frames, List<int> DelaysMs);

    private readonly WpfImage _target;
    private readonly DispatcherTimer _timer;
    private readonly Dictionary<string, SpriteCacheEntry> _cache = new(StringComparer.OrdinalIgnoreCase);

    private string _currentPath = "";
    private SpriteCacheEntry? _currentEntry;
    private int _frameIndex;

    public GifSpritePlayer(WpfImage target)
    {
        _target = target;
        _timer = new DispatcherTimer(DispatcherPriority.Render);
        _timer.Tick += OnFrameTick;
    }

    public void Show(string imagePath, bool forceReload = false)
    {
        if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath)) return;
        if (!forceReload && _currentPath.Equals(imagePath, StringComparison.OrdinalIgnoreCase)) return;

        _timer.Stop();
        if (forceReload) _cache.Remove(imagePath);

        if (!_cache.TryGetValue(imagePath, out var entry))
        {
            entry = LoadSprite(imagePath);
            if (entry != null) _cache[imagePath] = entry;
        }
        if (entry == null || entry.Frames.Count == 0) return;

        _currentPath = imagePath;
        _currentEntry = entry;
        _frameIndex = 0;
        _target.Source = entry.Frames[0];

        if (entry.Frames.Count > 1)
        {
            _timer.Interval = TimeSpan.FromMilliseconds(entry.DelaysMs[0]);
            _timer.Start();
        }
    }

    public void Preload(IEnumerable<string> imagePaths)
    {
        foreach (var path in imagePaths)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) continue;
            if (_cache.ContainsKey(path)) continue;
            var entry = LoadSprite(path);
            if (entry != null) _cache[path] = entry;
        }
    }

    public void ClearCache()
    {
        _timer.Stop();
        _cache.Clear();
        _currentPath = "";
        _currentEntry = null;
    }

    private void OnFrameTick(object? sender, EventArgs e)
    {
        if (_currentEntry == null || _currentEntry.Frames.Count <= 1)
        {
            _timer.Stop();
            return;
        }
        _frameIndex = (_frameIndex + 1) % _currentEntry.Frames.Count;
        _target.Source = _currentEntry.Frames[_frameIndex];
        _timer.Interval = TimeSpan.FromMilliseconds(_currentEntry.DelaysMs[_frameIndex]);
    }

    private static SpriteCacheEntry? LoadSprite(string path)
    {
        try
        {
            var bytes = File.ReadAllBytes(path);
            if (path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
            {
                using var ms = new MemoryStream(bytes);
                var decoder = new GifBitmapDecoder(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var frames = new List<BitmapSource>();
                var delays = new List<int>();
                foreach (var frame in decoder.Frames)
                {
                    var frozen = frame.Clone();
                    frozen.Freeze();
                    frames.Add(frozen);

                    int delayMs = 90;
                    try
                    {
                        if (frame.Metadata is BitmapMetadata meta && meta.ContainsQuery("/grctlext/Delay"))
                        {
                            var rawDelay = meta.GetQuery("/grctlext/Delay");
                            if (rawDelay is ushort d && d > 0) delayMs = Math.Max(25, d * 10);
                        }
                    }
                    catch { }
                    delays.Add(delayMs);
                }
                return frames.Count > 0 ? new SpriteCacheEntry(frames, delays) : null;
            }
            else
            {
                using var ms = new MemoryStream(bytes);
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 360;
                bmp.StreamSource = ms;
                bmp.EndInit();
                bmp.Freeze();
                return new SpriteCacheEntry(new List<BitmapSource> { bmp }, new List<int> { 0 });
            }
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        _timer.Stop();
        _cache.Clear();
    }
}
