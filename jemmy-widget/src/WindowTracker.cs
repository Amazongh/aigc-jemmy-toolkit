using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;

namespace JemmyWidget;

public readonly record struct TrackedWindowState(
    bool Found,
    bool ShouldShow,
    IntPtr Hwnd,
    Rect DipBounds,
    string Title
);

/// <summary>
/// Tracks Antigravity top-level windows via Win32 + DWM extended frame bounds.
/// Automatically converts physical pixels to WPF DIPs for exact multi-DPI placement.
/// </summary>
public sealed class WindowTracker
{
    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    private const int SW_RESTORE = 9;

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    private readonly uint _ownPid = (uint)Environment.ProcessId;
    private readonly Dictionary<uint, (string Name, DateTime CheckedUtc)> _pidCache = new();
    private IntPtr _lastTrackedHwnd = IntPtr.Zero;

    public IntPtr LastTrackedHwnd => _lastTrackedHwnd;

    public TrackedWindowState Probe(Window referenceWindow, bool isPopupOpen)
    {
        var fg = GetForegroundWindow();
        bool fgIsOwn = false;
        bool fgIsAntigravity = false;

        if (fg != IntPtr.Zero)
        {
            GetWindowThreadProcessId(fg, out var fgPid);
            if (fgPid == _ownPid)
            {
                fgIsOwn = true;
            }
            else if (IsAntigravityProcess(fgPid) && IsValidMainWindow(fg))
            {
                fgIsAntigravity = true;
                _lastTrackedHwnd = fg;
            }
        }

        // If we don't have a valid lastTrackedHwnd yet, scan for an existing visible Antigravity window
        if (_lastTrackedHwnd == IntPtr.Zero || !IsWindow(_lastTrackedHwnd) || !IsWindowVisible(_lastTrackedHwnd))
        {
            _lastTrackedHwnd = FindFirstAntigravityWindow();
        }

        if (_lastTrackedHwnd == IntPtr.Zero || !IsWindow(_lastTrackedHwnd) || !IsWindowVisible(_lastTrackedHwnd) || IsIconic(_lastTrackedHwnd))
        {
            return new TrackedWindowState(false, false, IntPtr.Zero, Rect.Empty, "");
        }

        var bounds = GetDipWindowBounds(_lastTrackedHwnd, referenceWindow);
        if (bounds.Width < 260 || bounds.Height < 180)
        {
            return new TrackedWindowState(false, false, IntPtr.Zero, Rect.Empty, "");
        }

        // In "Follow Antigravity" mode, show ONLY when Antigravity OR our own widget/menu is in the foreground
        bool shouldShow = fgIsAntigravity || fgIsOwn || isPopupOpen;
        var title = ReadWindowTitle(_lastTrackedHwnd);
        return new TrackedWindowState(true, shouldShow, _lastTrackedHwnd, bounds, title);
    }

    public bool FocusAntigravity()
    {
        var target = _lastTrackedHwnd;
        if (target == IntPtr.Zero || !IsWindow(target))
            target = FindFirstAntigravityWindow();
        if (target == IntPtr.Zero) return false;

        if (IsIconic(target))
            ShowWindow(target, SW_RESTORE);
        return SetForegroundWindow(target);
    }

    private IntPtr FindFirstAntigravityWindow()
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((hWnd, _) =>
        {
            if (!IsWindowVisible(hWnd) || IsIconic(hWnd)) return true;
            GetWindowThreadProcessId(hWnd, out var pid);
            if (IsAntigravityProcess(pid) && IsValidMainWindow(hWnd))
            {
                found = hWnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private bool IsValidMainWindow(IntPtr hWnd)
    {
        var cls = new StringBuilder(64);
        GetClassName(hWnd, cls, cls.Capacity);
        var clsStr = cls.ToString();
        if (!clsStr.StartsWith("Chrome_WidgetWin", StringComparison.OrdinalIgnoreCase) &&
            !clsStr.Contains("Antigravity", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        if (!GetPhysicalRect(hWnd, out var r)) return false;
        return (r.Right - r.Left) >= 320 && (r.Bottom - r.Top) >= 220;
    }

    private bool IsAntigravityProcess(uint pid)
    {
        if (pid == 0) return false;
        var now = DateTime.UtcNow;
        if (_pidCache.TryGetValue(pid, out var cached) && (now - cached.CheckedUtc).TotalSeconds < 20)
            return cached.Name.Equals("Antigravity", StringComparison.OrdinalIgnoreCase);

        string name = "";
        try
        {
            using var p = Process.GetProcessById((int)pid);
            name = p.ProcessName;
        }
        catch { }

        if (_pidCache.Count > 120) _pidCache.Clear();
        _pidCache[pid] = (name, now);
        return name.Equals("Antigravity", StringComparison.OrdinalIgnoreCase);
    }

    private static bool GetPhysicalRect(IntPtr hWnd, out RECT rect)
    {
        if (DwmGetWindowAttribute(hWnd, DWMWA_EXTENDED_FRAME_BOUNDS, out rect, Marshal.SizeOf<RECT>()) == 0)
        {
            if (rect.Right > rect.Left && rect.Bottom > rect.Top)
                return true;
        }
        return GetWindowRect(hWnd, out rect);
    }

    private static Rect GetDipWindowBounds(IntPtr hWnd, Window referenceWindow)
    {
        if (!GetPhysicalRect(hWnd, out var r)) return Rect.Empty;

        double scaleX = 1.0;
        double scaleY = 1.0;
        try
        {
            uint dpi = GetDpiForWindow(hWnd);
            if (dpi >= 72 && dpi <= 480)
            {
                scaleX = 96.0 / dpi;
                scaleY = 96.0 / dpi;
            }
        }
        catch
        {
            var source = PresentationSource.FromVisual(referenceWindow);
            if (source?.CompositionTarget != null)
            {
                var m = source.CompositionTarget.TransformFromDevice;
                scaleX = m.M11;
                scaleY = m.M22;
            }
        }

        return new Rect(
            r.Left * scaleX,
            r.Top * scaleY,
            Math.Max(0, (r.Right - r.Left) * scaleX),
            Math.Max(0, (r.Bottom - r.Top) * scaleY)
        );
    }

    private static string ReadWindowTitle(IntPtr hWnd)
    {
        var sb = new StringBuilder(128);
        GetWindowText(hWnd, sb, sb.Capacity);
        return sb.ToString();
    }
}
