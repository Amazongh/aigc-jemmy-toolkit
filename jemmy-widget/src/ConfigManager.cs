using System;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace JemmyWidget;

public static class AppPaths
{
    public static string ProjectRoot { get; } = ResolveProjectRoot();
    public static string AssetsDir => Path.Combine(ProjectRoot, "assets");
    public static string AvatarsDir => Path.Combine(AssetsDir, "avatars");
    public static string SoundsDir => Path.Combine(AssetsDir, "sounds");
    public static string ConfigDir => Path.Combine(ProjectRoot, "config");
    public static string SettingsFile => Path.Combine(ConfigDir, "settings.json");
    public static string TranslationCacheFile => Path.Combine(ConfigDir, "translations-cache.json");

    private static string ResolveProjectRoot()
    {
        var dir = AppContext.BaseDirectory;
        for (int i = 0; i < 6 && !string.IsNullOrEmpty(dir); i++)
        {
            if (Directory.Exists(Path.Combine(dir, "assets", "avatars")))
                return dir;
            dir = Directory.GetParent(dir)?.FullName ?? "";
        }
        return AppContext.BaseDirectory;
    }

    public static string ResolveAssetPath(string? customPath, string fallbackRelative)
    {
        if (!string.IsNullOrWhiteSpace(customPath) && File.Exists(customPath))
            return customPath;
        return Path.Combine(AssetsDir, fallbackRelative);
    }
}

public static class ConfigManager
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AutoStartValueName = "JemmyAntigravityWidget";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    public static WidgetSettings Load()
    {
        try
        {
            if (File.Exists(AppPaths.SettingsFile))
            {
                var raw = File.ReadAllText(AppPaths.SettingsFile);
                var parsed = JsonSerializer.Deserialize<WidgetSettings>(raw, JsonOpts);
                if (parsed != null)
                {
                    parsed.Scale = Math.Clamp(parsed.Scale, 0.55, 1.85);
                    parsed.SoundVolume = Math.Clamp(parsed.SoundVolume, 0.0, 1.0);
                    return parsed;
                }
            }
        }
        catch { }
        return new WidgetSettings();
    }

    public static void Save(WidgetSettings settings)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.ConfigDir);
            var tmp = AppPaths.SettingsFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(settings, JsonOpts));
            File.Move(tmp, AppPaths.SettingsFile, overwrite: true);
        }
        catch { }
    }

    public static bool IsAutoStartEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            var val = key?.GetValue(AutoStartValueName) as string;
            return !string.IsNullOrWhiteSpace(val);
        }
        catch { return false; }
    }

    public static bool SetAutoStart(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true)
                         ?? Registry.CurrentUser.CreateSubKey(RunKeyPath);
            if (key == null) return false;

            if (enable)
            {
                var exe = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exe)) return false;
                key.SetValue(AutoStartValueName, $"\"{exe}\"");
            }
            else
            {
                key.DeleteValue(AutoStartValueName, throwOnMissingValue: false);
            }
            return true;
        }
        catch { return false; }
    }
}
