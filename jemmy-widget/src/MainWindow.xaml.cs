using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Brushes = System.Windows.Media.Brushes;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using ContextMenu = System.Windows.Controls.ContextMenu;
using Forms = System.Windows.Forms;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MenuItem = System.Windows.Controls.MenuItem;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;

namespace JemmyWidget;

public partial class MainWindow : Window
{
    private const double BaseAvatarSize = 144.0;
    private const double CharacterInsetX = 14.0;
    private const double CharacterInsetBottom = 10.0;

    // Win32 Z-Order & Global Hotkey constants
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_TOPMOST = 0x00000008;
    private const uint GW_HWNDPREV = 3;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const int WM_HOTKEY = 0x0312;
    private const int HOTKEY_ID_TOGGLE = 0x4A45;
    private const uint MOD_ALT = 0x0001;
    private const uint VK_J = 0x4A;

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private static readonly IntPtr HWND_NOTOPMOST = new(-2);

    [StructLayout(LayoutKind.Sequential)]
    private struct WIN_RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint uCmd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out WIN_RECT rect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly WidgetSettings _settings;
    private readonly AntigravityMonitor _monitor = new();
    private readonly TranslatorService _translator = new();
    private readonly WindowTracker _windowTracker = new();
    private readonly SystemMetricsService _metrics = new();
    private readonly PetStateManager _petState = new();
    private readonly QuoteLibrary _quotes = new();
    private readonly SoundPlayerService _sound = new();
    private readonly GifSpritePlayer _spritePlayer;
    private readonly Random _rng = new();

    private readonly DispatcherTimer _trackTimer;
    private readonly DispatcherTimer _pollTimer;
    private readonly DispatcherTimer _lifeTimer;
    private readonly DispatcherTimer _walkTimer;
    private readonly DispatcherTimer _bubbleAutoCloseTimer;
    private readonly DispatcherTimer _miniToastTimer;
    private readonly DispatcherTimer _moodOverrideTimer;
    private readonly DispatcherTimer _hoverHideTimer;
    private readonly DispatcherTimer _seqTimer;

    // Unified variable-timing frame-by-frame animation player (kills PPT feel!)
    private sealed record AnimStep(string SpriteName, int DurationMs, double ScaleX = 1.0, double ScaleY = 1.0, double TiltDeg = 0.0, Action? OnEnter = null);
    private List<AnimStep>? _activeSeq;
    private int _seqIndex;
    private bool _seqLoop;
    private string _activeSeqTag = ""; // "", "blink", "rua", "eat", "sleep_intro", "sleep_loop", "yawn", "dance"
    private DateTime _nextBlinkUtc = DateTime.UtcNow.AddSeconds(2.8);
    private DateTime _nextIdleGlanceUtc = DateTime.UtcNow.AddSeconds(9.0);
    private int _walkFrameIdx;
    private DateTime _lastWalkFrameUtc = DateTime.MinValue;

    private Forms.NotifyIcon? _trayIcon;
    private ContextMenu? _contextMenu;
    private HwndSource? _hwndSource;
    private bool _hotkeyRegistered;

    private ConversationSnapshot _snapshot = new();
    private HardwareMetrics _hwMetrics;
    private CompletionNotice? _pendingDoneNotice;
    private CompletionNotice? _activeDoneNotice;

    // 0=closed, 1=live status, 2=thought OS, 3=stats+hw+note, 4=pet care, 99=done/timer alert
    private int _pokeStage;
    private string _moodOverride = ""; // "", "happy", "shy", "drag"
    private bool _isSleepy;
    private bool _isContextMenuOpen;
    private bool _isHiddenByFollow;
    private bool _isHiddenByBossKey;

    // Drag & pendulum inertia physics
    private bool _isDragging;
    private bool _dragMoved;
    private Point _dragStartScreen;
    private Point _dragStartWinPos;
    private double _lastDragScreenX;
    private double _swingAngle;
    private Rect _lastTargetBounds = Rect.Empty;

    // Rapid-poke combo & head-rub purr detection
    private readonly Queue<DateTime> _recentPokeTimes = new();
    private DateTime _lastUserInteractionUtc = DateTime.UtcNow;
    private double _lastRubX = double.NaN;
    private int _rubLastDir;
    private int _rubReversals;
    private DateTime _rubWindowStartUtc = DateTime.MinValue;
    private DateTime _lastRubRewardUtc = DateTime.MinValue;

    // Autonomous walk & ambient life state
    private bool _isWalking;
    private double _walkTargetLeft;
    private double _walkStepPhase;
    private DateTime _nextIdleTrickUtc = DateTime.UtcNow.AddSeconds(22);
    private DateTime _nextWalkUtc = DateTime.UtcNow.AddSeconds(48);
    private DateTime _lastAmbientFxUtc = DateTime.MinValue;
    private DateTime _lastBusyUtc = DateTime.MinValue;
    private DateTime _lastTopmostCheckUtc = DateTime.MinValue;
    private DateTime _lastHighMemToastUtc = DateTime.MinValue;

    private bool IsBusyWorking =>
        _snapshot.IsRunning
        || _snapshot.HasActiveBackgroundTask
        || _snapshot.RunningConversationsCount > 0
        || _snapshot.ActiveSubagentCount > 0;

    // Pomodoro focus timer & water reminder
    private DateTime? _pomoEndUtc;
    private TimeSpan? _pomoPausedRemaining;
    private string _pomoLabel = "专注时间";
    private DateTime _nextWaterReminderUtc = DateTime.MaxValue;

    private bool _pollBusy;
    private bool _updatingNoteProgrammatically;

    public MainWindow()
    {
        InitializeComponent();

        _settings = ConfigManager.Load();
        _spritePlayer = new GifSpritePlayer(AvatarImage);
        _hwMetrics = _metrics.Sample();

        _translator.TranslationReady += () =>
        {
            _ = Dispatcher.BeginInvoke(() =>
            {
                if (_pokeStage is 1 or 2)
                    RenderBubbleContent();
            });
        };

        ApplyVisualScaleAndFlip(animateFlip: false);
        StartIdleFloatAnimation();
        StartOrbPulseAnimation();
        InitTrayIcon();
        RefreshSprite();
        ScheduleWaterReminder();

        // 60ms smooth Antigravity window tracker & Z-order guard
        _trackTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        _trackTimer.Tick += (_, _) => TickWindowTracking();

        // 900ms zero-token transcript status poller
        _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        _pollTimer.Tick += async (_, _) => await PollMonitorAsync();

        // 1s life loop: CPU/RAM sampling, Pomodoro countdown, Sleepy Zzz, ambient working FX, idle tricks & walk triggers
        _lifeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _lifeTimer.Tick += (_, _) => TickLifeLoop();

        // 33ms (~30fps) smooth autonomous stroll animation
        _walkTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _walkTimer.Tick += (_, _) => TickAutonomousWalk();

        _bubbleAutoCloseTimer = new DispatcherTimer();
        _bubbleAutoCloseTimer.Tick += (_, _) =>
        {
            if (QuickNoteBox.IsKeyboardFocusWithin)
            {
                ResetBubbleAutoCloseTimer();
                return;
            }
            _bubbleAutoCloseTimer.Stop();
            HideBubble();
        };

        _miniToastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.8) };
        _miniToastTimer.Tick += (_, _) =>
        {
            _miniToastTimer.Stop();
            HideMiniToast();
        };

        _moodOverrideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.2) };
        _moodOverrideTimer.Tick += (_, _) =>
        {
            _moodOverrideTimer.Stop();
            _moodOverride = "";
            FadeShyAura(0.0);
            RefreshSprite();
        };

        // 850ms grace delay so moving mouse to (- / + / ⋮) buttons never loses them
        _hoverHideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(850) };
        _hoverHideTimer.Tick += (_, _) =>
        {
            _hoverHideTimer.Stop();
            if (AvatarBox.IsMouseOver || HoverControls.IsMouseOver || _isContextMenuOpen)
                return;
            var fade = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(220));
            fade.Completed += (_, _) =>
            {
                if (!AvatarBox.IsMouseOver && !HoverControls.IsMouseOver && !_isContextMenuOpen)
                    HoverControls.IsHitTestVisible = false;
            };
            HoverControls.BeginAnimation(OpacityProperty, fade);
        };

        // Unified variable-timing sprite animation sequencer (0ms preloaded frames!)
        _seqTimer = new DispatcherTimer(DispatcherPriority.Render);
        _seqTimer.Tick += (_, _) => AdvanceSequenceStep();

        // Preload all 23 hand-drawn anime frames into memory so every animation plays with 0ms stutter
        PreloadAllSpriteFrames();

        Loaded += MainWindow_Loaded;
        Closing += MainWindow_Closing;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayOrSessionChanged;
        Microsoft.Win32.SystemEvents.SessionSwitch += OnSessionSwitch;
    }

    private void OnDisplayOrSessionChanged(object? sender, EventArgs e)
    {
        _ = Dispatcher.BeginInvoke(() =>
        {
            StopAutonomousWalk();
            ClampToWorkAreaIfFreeMode();
            if (!_isHiddenByBossKey) ForceReassertTopmost();
        });
    }

    private void OnSessionSwitch(object? sender, Microsoft.Win32.SessionSwitchEventArgs e)
    {
        if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionUnlock)
        {
            _ = Dispatcher.BeginInvoke(async () =>
            {
                await Task.Delay(800);
                ClampToWorkAreaIfFreeMode();
                if (!_isHiddenByBossKey) ForceReassertTopmost();
            });
        }
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
                SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_TOOLWINDOW);

                _hwndSource = HwndSource.FromHwnd(hwnd);
                _hwndSource?.AddHook(WndProc);
                UpdateBossKeyRegistration();
            }
        }
        catch { }

        ApplyInitialPosition();
        _trackTimer.Start();
        _pollTimer.Start();
        _lifeTimer.Start();
        await PollMonitorAsync();

        if (IsVisible)
        {
            ForceReassertTopmost();
            PlayQBounceRelease();
        }

        // Re-assert topmost band after Windows logon / Explorer finishes initializing
        _ = Task.Run(async () =>
        {
            await Task.Delay(2200);
            _ = Dispatcher.BeginInvoke(() => { if (IsVisible && !_isHiddenByBossKey) ForceReassertTopmost(); });
            await Task.Delay(4000);
            _ = Dispatcher.BeginInvoke(() => { if (IsVisible && !_isHiddenByBossKey) ForceReassertTopmost(); });
        });
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayOrSessionChanged;
        Microsoft.Win32.SystemEvents.SessionSwitch -= OnSessionSwitch;
        UnregisterBossKey();
        _hwndSource?.RemoveHook(WndProc);

        _trackTimer.Stop();
        _pollTimer.Stop();
        _lifeTimer.Stop();
        _walkTimer.Stop();
        _bubbleAutoCloseTimer.Stop();
        _miniToastTimer.Stop();
        _moodOverrideTimer.Stop();
        _hoverHideTimer.Stop();
        _seqTimer.Stop();
        _spritePlayer.Dispose();
        _sound.Dispose();
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }
        ConfigManager.Save(_settings);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HOTKEY_ID_TOGGLE)
        {
            ToggleBossKeyVisibility();
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void UpdateBossKeyRegistration()
    {
        UnregisterBossKey();
        if (!_settings.HotkeyEnabled) return;
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
                _hotkeyRegistered = RegisterHotKey(hwnd, HOTKEY_ID_TOGGLE, MOD_ALT, VK_J);
        }
        catch { }
    }

    private void UnregisterBossKey()
    {
        if (!_hotkeyRegistered) return;
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero) UnregisterHotKey(hwnd, HOTKEY_ID_TOGGLE);
        }
        catch { }
        _hotkeyRegistered = false;
    }

    private void ToggleBossKeyVisibility()
    {
        _isHiddenByBossKey = !_isHiddenByBossKey;
        if (_isHiddenByBossKey)
        {
            StopAutonomousWalk();
            HideBubble();
            Hide();
        }
        else
        {
            _isHiddenByFollow = false;
            ClampToWorkAreaIfFreeMode();
            Show();
            ForceReassertTopmost();
            PlayHopAnimation();
            ShowMiniToast("咻~ 捷咪又回来啦！(Alt+J 可隐身) ✨");
        }
    }

    public void WakeFromSecondLaunch()
    {
        _isHiddenByBossKey = false;
        WakeFromSleep(animate: false);
        if (!_settings.FollowAntigravity)
        {
            ClampToWorkAreaIfFreeMode();
            Show();
            ForceReassertTopmost();
        }
        else
        {
            _windowTracker.FocusAntigravity();
            TickWindowTracking();
            ForceReassertTopmost();
        }
        PlayQBounceRelease();
        ShowStage(1);
    }

    // =========================================================================
    //  WIN32 Z-ORDER SELF-HEALING & WINDOW FOLLOWING
    // =========================================================================

    private void ClampToWorkAreaIfFreeMode()
    {
        if (_settings.FollowAntigravity) return;
        var area = SystemParameters.WorkArea;
        if (Left < area.Left - 80 || Left > area.Right - 80 || Top < area.Top - 80 || Top > area.Bottom - 80)
        {
            PositionInsideContainer(area);
            _settings.FreeScreenX = Left;
            _settings.FreeScreenY = Top;
            ConfigManager.Save(_settings);
        }
    }

    private void EnsureTopmostIfBuried()
    {
        var now = DateTime.UtcNow;
        if ((now - _lastTopmostCheckUtc).TotalMilliseconds < 950) return;
        _lastTopmostCheckUtc = now;

        if (!IsVisible || _isHiddenByBossKey) return;
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        bool buriedUnderNormalWindow = false;
        IntPtr prev = GetWindow(hwnd, GW_HWNDPREV);
        int guard = 0;
        while (prev != IntPtr.Zero && guard++ < 80)
        {
            if (IsWindowVisible(prev))
            {
                int ex = GetWindowLong(prev, GWL_EXSTYLE);
                if ((ex & WS_EX_TOPMOST) == 0 && GetWindowRect(prev, out var r) && (r.Right - r.Left) > 20 && (r.Bottom - r.Top) > 20)
                {
                    buriedUnderNormalWindow = true;
                    break;
                }
            }
            prev = GetWindow(prev, GW_HWNDPREV);
        }

        if (buriedUnderNormalWindow || (GetWindowLong(hwnd, GWL_EXSTYLE) & WS_EX_TOPMOST) == 0)
        {
            ForceReassertTopmost();
        }
    }

    private void ForceReassertTopmost()
    {
        if (_isHiddenByBossKey) return;
        try
        {
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;

            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;

            const uint flags = SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW;
            SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, flags);
            Topmost = true;
        }
        catch { }
    }

    private void ApplyInitialPosition()
    {
        if (_settings.FollowAntigravity)
        {
            TickWindowTracking();
        }
        else
        {
            var area = SystemParameters.WorkArea;
            if (_settings.FreeScreenX.HasValue && _settings.FreeScreenY.HasValue)
            {
                Left = Math.Clamp(_settings.FreeScreenX.Value, area.Left - 80, area.Right - 80);
                Top = Math.Clamp(_settings.FreeScreenY.Value, area.Top - 80, area.Bottom - 80);
            }
            else
            {
                PositionInsideContainer(area);
            }
            _isHiddenByFollow = false;
            Show();
            ForceReassertTopmost();
        }
    }

    private void TickWindowTracking()
    {
        if (_isDragging || _isHiddenByBossKey) return;

        if (!_settings.FollowAntigravity)
        {
            if (!IsVisible)
            {
                _isHiddenByFollow = false;
                Show();
                ForceReassertTopmost();
            }
            else
            {
                EnsureTopmostIfBuried();
            }
            return;
        }

        var state = _windowTracker.Probe(this, _isContextMenuOpen);
        if (!state.Found || !state.ShouldShow)
        {
            if (IsVisible)
            {
                StopAutonomousWalk();
                _isHiddenByFollow = true;
                Hide();
            }
            return;
        }

        _lastTargetBounds = state.DipBounds;
        PositionInsideContainer(state.DipBounds);

        if (!IsVisible)
        {
            _isHiddenByFollow = false;
            Show();
            ForceReassertTopmost();

            if (_pendingDoneNotice != null)
            {
                var notice = _pendingDoneNotice;
                _pendingDoneNotice = null;
                _activeDoneNotice = notice;
                TriggerMoodOverride("happy", 4.5);
                PlayQBounceRelease();
                SpawnCelebrationParticles();
                ShowStage(99);
            }
        }
        else
        {
            EnsureTopmostIfBuried();
        }
    }

    private void PositionInsideContainer(Rect bounds)
    {
        if (bounds.IsEmpty || bounds.Width < 100 || bounds.Height < 100) return;

        bool isLeft = _settings.AnchorSide.Equals("Left", StringComparison.OrdinalIgnoreCase);
        double maxOffsetX = Math.Max(0, bounds.Width - AvatarBox.Width - 16);
        double maxOffsetY = Math.Max(0, bounds.Height - AvatarBox.Height - 24);
        double offX = Math.Clamp(_settings.OffsetFromEdgeX, 0, maxOffsetX);
        double offY = Math.Clamp(_settings.OffsetFromBottomY, 0, maxOffsetY);

        double targetLeft = isLeft
            ? bounds.Left + offX - CharacterInsetX
            : bounds.Right - Width - offX + CharacterInsetX;
        double targetTop = bounds.Bottom - Height - offY + CharacterInsetBottom;

        if (Math.Abs(Left - targetLeft) > 0.6) Left = targetLeft;
        if (Math.Abs(Top - targetTop) > 0.6) Top = targetTop;
    }

    private void ApplyVisualScaleAndFlip(bool animateFlip)
    {
        double sz = Math.Round(BaseAvatarSize * Math.Clamp(_settings.Scale, 0.55, 1.85));
        AvatarBox.Width = sz;
        AvatarBox.Height = sz;

        bool isLeft = _settings.AnchorSide.Equals("Left", StringComparison.OrdinalIgnoreCase);
        var align = isLeft ? HorizontalAlignment.Left : HorizontalAlignment.Right;

        CharacterHost.HorizontalAlignment = align;
        BubbleHost.HorizontalAlignment = align;
        MiniToastPill.HorizontalAlignment = align;
        BubbleHost.RenderTransformOrigin = isLeft ? new Point(0.18, 1.0) : new Point(0.82, 1.0);
        ThoughtDotsCanvas.HorizontalAlignment = align;
        ThoughtDotsCanvas.Margin = isLeft ? new Thickness(34, 1, 0, 0) : new Thickness(0, 1, 34, 0);
        HoverControls.HorizontalAlignment = isLeft ? HorizontalAlignment.Left : HorizontalAlignment.Right;

        SetAvatarFacing(isLeft ? -1.0 : 1.0, animateFlip);
    }

    private void SetAvatarFacing(double scaleX, bool animate)
    {
        if (animate)
        {
            FlipScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(scaleX, TimeSpan.FromMilliseconds(200))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            });
        }
        else
        {
            FlipScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            FlipScale.ScaleX = scaleX;
        }
    }

    // =========================================================================
    //  LIVE ANTIGRAVITY MONITOR, SYSTEM METRICS & LIVING LIFE LOOP
    // =========================================================================

    private async Task PollMonitorAsync()
    {
        if (_pollBusy) return;
        _pollBusy = true;
        try
        {
            var pinned = _settings.PinnedConversationId;
            var (snap, completions) = await Task.Run(() =>
            {
                var done = _monitor.PollAndCollectCompletions(pinned, out var s);
                return (s, done);
            });

            bool changed = snap.Fingerprint != _snapshot.Fingerprint;
            _snapshot = snap;

            if (IsBusyWorking)
            {
                _lastBusyUtc = DateTime.UtcNow;
                _lastUserInteractionUtc = DateTime.UtcNow;
                StopAutonomousWalk();
                if (_isSleepy)
                    WakeFromSleep(animate: true);
            }

            if (changed)
            {
                RefreshSprite();
                UpdateLiveOrb();
                if (_pokeStage is 1 or 2 or 3)
                    RenderBubbleContent();
            }

            if (completions.Count > 0 && _settings.DoneAlertEnabled)
            {
                HandleTaskCompletion(completions[0]);
            }
        }
        catch { }
        finally
        {
            _pollBusy = false;
        }
    }

    private void TickLifeLoop()
    {
        var now = DateTime.UtcNow;

        // 1. Sample CPU & RAM cheaply (Win32 < 0.01ms)
        _hwMetrics = _metrics.Sample();
        if (_pokeStage == 3)
            UpdateHardwareMetricsUi();

        // Proactive AE/PR high-memory guard (once every 15 min max)
        if (_hwMetrics.MemoryPercent >= 88 && IsVisible && !_isHiddenByBossKey && (now - _lastHighMemToastUtc).TotalMinutes >= 15)
        {
            _lastHighMemToastUtc = now;
            PlayHeadTiltAnimation();
            ShowMiniToast($"⚠️ 内存已占 {_hwMetrics.MemoryPercent}% ({_hwMetrics.MemoryUsedGb:0.0}GB)，跑 AE/PR 小心爆内存喵！");
        }

        // 2. Pomodoro focus timer tick
        UpdatePomodoroTick(now);

        // 3. Water / eye-rest reminder tick
        if (_settings.WaterReminderMinutes > 0 && now >= _nextWaterReminderUtc)
        {
            ScheduleWaterReminder();
            TriggerWaterReminderAlert();
        }

        if (!IsVisible || _isHiddenByBossKey || _isDragging) return;

        bool busy = IsBusyWorking;
        if (busy)
        {
            _lastBusyUtc = now;
            _lastUserInteractionUtc = now;
            _nextWalkUtc = now.AddSeconds(_rng.Next(45, 75));
            StopAutonomousWalk();
            if (_isSleepy)
                WakeFromSleep(animate: true);
        }

        // 4. While sleeping: stay peacefully asleep with Zzz until explicitly poked awake!
        if (_isSleepy)
        {
            if ((now - _lastAmbientFxUtc).TotalSeconds >= 2.6)
            {
                _lastAmbientFxUtc = now;
                SpawnSingleAmbientParticle(new[] { ("z", "#A78BFA"), ("Z", "#8B5CF6"), ("z", "#C084FC") }, 14);
            }
            return;
        }

        // 5. Working live code/star micro-particles + subtle typing pulse (never walks while working!)
        if (busy && string.IsNullOrEmpty(_moodOverride) && string.IsNullOrEmpty(_activeSeqTag))
        {
            if ((now - _lastAmbientFxUtc).TotalSeconds >= 2.7)
            {
                _lastAmbientFxUtc = now;
                SpawnSingleAmbientParticle(new[] { ("✦", "#8B5CF6"), ("⚡", "#3B82F6"), ("</>", "#06B6D4"), ("✧", "#EC4899") }, 12);
            }
            // Subtle busy tapping pulse
            SquishScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, 0.985, TimeSpan.FromMilliseconds(220)) { AutoReverse = true });
            return;
        }

        // 6. Idle sleepy mode after 3.5 minutes of inactivity (plays real 4-frame rub-eye -> yawn -> hug-tail sleep!)
        double idleSec = (now - _lastUserInteractionUtc).TotalSeconds;
        if (_settings.SleepyEnabled && !_isSleepy && !busy && _pokeStage == 0 && !AvatarBox.IsMouseOver && string.IsNullOrEmpty(_activeSeqTag) && idleSec >= 210)
        {
            EnterSleepyMode();
            return;
        }

        // 6b. Continuous LIVING IDLE: natural eye blink every 2.8~5.5s & curious ear-twitch/head-tilt every 9~15s!
        if (!busy && !_isWalking && string.IsNullOrEmpty(_moodOverride) && string.IsNullOrEmpty(_activeSeqTag))
        {
            if (now >= _nextBlinkUtc)
            {
                _nextBlinkUtc = now.AddMilliseconds(_rng.Next(2600, 5400));
                PlayNaturalBlink();
                return;
            }
            if (now >= _nextIdleGlanceUtc)
            {
                _nextIdleGlanceUtc = now.AddSeconds(_rng.Next(9, 16));
                PlayEarTwitchGlance();
                return;
            }
        }

        // 7. Occasional joyful idle micro-animations (spontaneous yawn / hop / wiggle / murmur!)
        if (!busy && now >= _nextIdleTrickUtc && !_isWalking && _pokeStage == 0 && !AvatarBox.IsMouseOver && string.IsNullOrEmpty(_moodOverride) && string.IsNullOrEmpty(_activeSeqTag))
        {
            _nextIdleTrickUtc = now.AddSeconds(_rng.Next(18, 34));
            int roll = _rng.Next(5);
            if (roll == 0) PlayJoyfulDanceAnimation();
            else if (roll == 1) PlaySpontaneousYawn();
            else if (roll == 2) PlayEarTwitchGlance();
            else if (roll == 3) PlayWiggleAnimation();
            else
            {
                PlayEarTwitchGlance();
                ShowMiniToast(_quotes.NextIdleMurmur());
            }
        }

        // 8. Occasional cute autonomous bottom-edge stroll (strictly forbidden while busy or within 20s after work!)
        if (_settings.AutonomousWalkEnabled && !_settings.FollowAntigravity && !busy && (now - _lastBusyUtc).TotalSeconds >= 20 && !_isWalking &&
            _pokeStage == 0 && !AvatarBox.IsMouseOver && string.IsNullOrEmpty(_moodOverride) && string.IsNullOrEmpty(_activeSeqTag) && now >= _nextWalkUtc)
        {
            _nextWalkUtc = now.AddSeconds(_rng.Next(42, 74));
            StartAutonomousWalk();
        }
    }

    private void EnterSleepyMode()
    {
        if (IsBusyWorking) return;
        StopAutonomousWalk();
        StopSequence();
        _isSleepy = true;

        // Play true 4-frame falling-asleep story: rub eye -> big yawn -> rub eye -> sit hugging purple tail -> breathing doze loop!
        var steps = new List<AnimStep>
        {
            new("jemmy_sleep_0", 620, 1.00, 1.00, -2.0),
            new("jemmy_sleep_1", 820, 0.98, 1.03, 0.0),
            new("jemmy_sleep_0", 420, 1.01, 0.99, 2.0),
            new("jemmy_sleep_2", 750, 1.03, 0.97, 0.0),
        };
        StartSequence("sleep_intro", steps, loop: false, onComplete: StartSleepDozeLoop);
    }

    private void StartSleepDozeLoop()
    {
        if (!_isSleepy) return;
        var loop = new List<AnimStep>
        {
            new("jemmy_sleep_2", 1450, 1.00, 1.00, 0.0),
            new("jemmy_sleep_3", 1650, 1.02, 0.985, 2.5),
        };
        StartSequence("sleep_loop", loop, loop: true);
    }

    private void WakeFromSleep(bool animate)
    {
        _lastUserInteractionUtc = DateTime.UtcNow;
        if (!_isSleepy) return;
        _isSleepy = false;
        if (_activeSeqTag is "sleep_intro" or "sleep_loop")
            StopSequence();
        RefreshSprite();
        SwingRotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(240)));
        if (animate) PlayHopAnimation();
    }

    private void StartAutonomousWalk()
    {
        if (IsBusyWorking) return;
        var area = SystemParameters.WorkArea;
        if (area.Width < 500) return;

        // Allow strolling cleanly whenever not near the very top edge
        if (Top + Height < area.Bottom - 360) return;

        StopSequence();
        double minLeft = area.Left - 8;
        double maxLeft = area.Right - Width + 8;
        double delta = (_rng.Next(2) == 0 ? -1 : 1) * _rng.Next(130, 260);
        double target = Math.Clamp(Left + delta, minLeft, maxLeft);
        if (Math.Abs(target - Left) < 60)
            target = Math.Clamp(Left - delta, minLeft, maxLeft);

        _walkTargetLeft = target;
        _walkStepPhase = 0;
        _walkFrameIdx = 0;
        _lastWalkFrameUtc = DateTime.MinValue;
        _isWalking = true;

        // Walk sprite naturally faces front-left; flip horizontally when walking right!
        bool walkingRight = _walkTargetLeft > Left;
        SetAvatarFacing(walkingRight ? -1.0 : 1.0, animate: true);
        ShowSpriteByName("jemmy_walk_0");
        _walkTimer.Start();
    }

    private void TickAutonomousWalk()
    {
        if (!_isWalking || _isDragging || AvatarBox.IsMouseOver || _pokeStage != 0 || IsBusyWorking)
        {
            StopAutonomousWalk();
            return;
        }

        double diff = _walkTargetLeft - Left;
        const double speed = 2.4; // ~72 DIPs/sec lively chibi skip!
        if (Math.Abs(diff) <= speed)
        {
            Left = _walkTargetLeft;
            StopAutonomousWalk(finishedNormally: true);
            return;
        }

        Left += Math.Sign(diff) * speed;
        _walkStepPhase += 0.28;

        // Cycle true 4-frame walk sprites at snappy 120ms/frame (~8.3 fps!)
        var now = DateTime.UtcNow;
        if ((now - _lastWalkFrameUtc).TotalMilliseconds >= 120)
        {
            _lastWalkFrameUtc = now;
            _walkFrameIdx = (_walkFrameIdx + 1) % 4;
            ShowSpriteByName($"jemmy_walk_{_walkFrameIdx}");
        }

        // Subtle vertical skip bounce synchronized with passing frames (1 & 3)
        double hopY = (_walkFrameIdx is 1 or 3) ? -5.5 : -1.0;
        IdleFloatTransform.BeginAnimation(TranslateTransform.YProperty, null);
        IdleFloatTransform.Y = hopY;
        SwingRotate.BeginAnimation(RotateTransform.AngleProperty, null);
        SwingRotate.Angle = Math.Sin(_walkStepPhase) * 2.2;
    }

    private void StopAutonomousWalk(bool finishedNormally = false)
    {
        if (!_isWalking) return;
        _isWalking = false;
        _walkTimer.Stop();

        SwingRotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(200)));
        StartIdleFloatAnimation();
        RefreshSprite();

        if (!_settings.FollowAntigravity)
        {
            var area = SystemParameters.WorkArea;
            double charCenterX = _settings.AnchorSide.Equals("Left", StringComparison.OrdinalIgnoreCase)
                ? Left + CharacterInsetX + AvatarBox.Width / 2.0
                : Left + Width - CharacterInsetX - AvatarBox.Width / 2.0;
            bool nearLeft = (charCenterX - area.Left) < area.Width * 0.45;
            _settings.AnchorSide = nearLeft ? "Left" : "Right";
            _settings.FreeScreenX = Left;
            _settings.FreeScreenY = Top;
            ApplyVisualScaleAndFlip(animateFlip: true);
            ConfigManager.Save(_settings);
        }

        if (finishedNormally)
            PlayEarTwitchGlance();
    }

    // =========================================================================
    //  POMODORO FOCUS TIMER & WATER REMINDER
    // =========================================================================

    private void StartPomodoro(int minutes, string label)
    {
        WakeFromSleep(animate: false);
        _pomoLabel = label;
        _pomoPausedRemaining = null;
        _pomoEndUtc = DateTime.UtcNow.AddMinutes(minutes);
        PomoFloatingPill.Visibility = Visibility.Visible;
        UpdatePomodoroTick(DateTime.UtcNow);
        PlayHopAnimation();
        ShowMiniToast($"🍅 已开启 {minutes} 分钟{label}，到点捷咪叫你休息喵！");
        if (_pokeStage == 1) RenderBubbleContent();
    }

    private void CancelPomodoro()
    {
        _pomoEndUtc = null;
        _pomoPausedRemaining = null;
        PomoFloatingPill.Visibility = Visibility.Collapsed;
        ShowMiniToast("🍅 已取消当前专注计时~");
        if (_pokeStage == 1) RenderBubbleContent();
    }

    private void UpdatePomodoroTick(DateTime now)
    {
        if (!_pomoEndUtc.HasValue)
        {
            if (_pomoPausedRemaining.HasValue)
            {
                var r = _pomoPausedRemaining.Value;
                PomoFloatingText.Text = $"⏸ {(int)r.TotalMinutes:00}:{r.Seconds:00}";
                QuickPomoBtn.Content = $"▶ 继续 {(int)r.TotalMinutes:00}:{r.Seconds:00}";
            }
            else
            {
                PomoFloatingPill.Visibility = Visibility.Collapsed;
                QuickPomoBtn.Content = "🍅 专注25分";
            }
            return;
        }

        var left = _pomoEndUtc.Value - now;
        if (left <= TimeSpan.Zero)
        {
            _pomoEndUtc = null;
            _pomoPausedRemaining = null;
            PomoFloatingPill.Visibility = Visibility.Collapsed;
            QuickPomoBtn.Content = "🍅 专注25分";
            TriggerPomodoroFinished();
            return;
        }

        string fmt = $"{(int)left.TotalMinutes:00}:{left.Seconds:00}";
        PomoFloatingText.Text = $"🍅 {fmt}";
        QuickPomoBtn.Content = $"🍅 {fmt}";
    }

    private void TriggerPomodoroFinished()
    {
        TriggerMoodOverride("happy", 6.0);
        PlayHopAnimation();
        SpawnCelebrationParticles();
        var soundPath = AppPaths.ResolveAssetPath("", @"sounds\timer.wav");
        _sound.Play(soundPath, _settings.SoundEnabled, _settings.SoundVolume);

        _activeDoneNotice = new CompletionNotice
        {
            Title = $"🍅 {_pomoLabel}结束啦！",
            Summary = "辛苦啦老大！站起来伸个懒腰、喝口水、远眺 20 秒护护眼睛，捷咪在原地等你回来喵~ 💜",
        };
        ShowStage(99);
    }

    private void ScheduleWaterReminder()
    {
        _nextWaterReminderUtc = _settings.WaterReminderMinutes > 0
            ? DateTime.UtcNow.AddMinutes(_settings.WaterReminderMinutes)
            : DateTime.MaxValue;
    }

    private void TriggerWaterReminderAlert()
    {
        if (_isHiddenByBossKey || _isSleepy) return;
        TriggerMoodOverride("happy", 4.5);
        PlayHopAnimation();
        SpawnCelebrationParticles();
        _sound.Play(AppPaths.ResolveAssetPath("", @"sounds\timer.wav"), _settings.SoundEnabled, _settings.SoundVolume * 0.85);
        ShowMiniToast("💧 喝水护眼时间到啦！别忘了起身活动一下肩颈喵~");
    }

    private void PomoFloatingPill_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (_pomoEndUtc.HasValue)
        {
            _pomoPausedRemaining = _pomoEndUtc.Value - DateTime.UtcNow;
            _pomoEndUtc = null;
            UpdatePomodoroTick(DateTime.UtcNow);
            ShowMiniToast("⏸ 专注钟已暂停（再点继续，右键菜单可取消）");
        }
        else if (_pomoPausedRemaining.HasValue)
        {
            _pomoEndUtc = DateTime.UtcNow + _pomoPausedRemaining.Value;
            _pomoPausedRemaining = null;
            UpdatePomodoroTick(DateTime.UtcNow);
            ShowMiniToast("▶ 专注钟继续计时！加油喵~");
        }
    }

    // =========================================================================
    //  COMPLETION ALERTS, MOOD OVERRIDES & SPRITES
    // =========================================================================

    private void HandleTaskCompletion(CompletionNotice notice)
    {
        _activeDoneNotice = notice;
        if (!_isHiddenByFollow && !_isHiddenByBossKey && IsVisible)
        {
            PlayDoneCueAndShowBanner(notice);
        }
        else
        {
            _pendingDoneNotice = notice;
            if (_settings.DoneAlertSoundWhenHidden)
            {
                var donePath = AppPaths.ResolveAssetPath(_settings.CustomDoneSound, @"sounds\done.wav");
                _sound.Play(donePath, _settings.SoundEnabled, _settings.SoundVolume);
            }
        }
    }

    private void PlayDoneCueAndShowBanner(CompletionNotice notice)
    {
        if (_isSleepy)
        {
            // Keep sleeping peacefully until the user pokes her awake; hold notice & chime gently
            _pendingDoneNotice = notice;
            _activeDoneNotice = notice;
            var chime = AppPaths.ResolveAssetPath(_settings.CustomDoneSound, @"sounds\done.wav");
            _sound.Play(chime, _settings.SoundEnabled, _settings.SoundVolume * 0.75);
            return;
        }

        _pendingDoneNotice = null;
        _activeDoneNotice = notice;
        TriggerMoodOverride("happy", 5.2);
        PlayHopAnimation();
        SpawnCelebrationParticles();

        var donePath = AppPaths.ResolveAssetPath(_settings.CustomDoneSound, @"sounds\done.wav");
        _sound.Play(donePath, _settings.SoundEnabled, _settings.SoundVolume);

        ShowStage(99);
    }

    private void TriggerMoodOverride(string mood, double seconds)
    {
        StopSequence();
        _moodOverride = mood;
        FadeShyAura(mood == "shy" ? 0.92 : 0.0);
        _moodOverrideTimer.Stop();
        if (seconds > 0)
        {
            _moodOverrideTimer.Interval = TimeSpan.FromSeconds(seconds);
            _moodOverrideTimer.Start();
        }
        RefreshSprite();
    }

    private void FadeShyAura(double targetOpacity)
    {
        ShyBlushAura.BeginAnimation(OpacityProperty, new DoubleAnimation(targetOpacity, TimeSpan.FromMilliseconds(220)));
    }

    private void RefreshSprite(bool forceReload = false)
    {
        if (!string.IsNullOrEmpty(_activeSeqTag) || _isWalking) return;
        string path;
        if (_moodOverride == "drag")
        {
            path = ResolveOptionalSprite(_settings.CustomDragPath, @"avatars\jemmy_drag.png",
                AppPaths.ResolveAssetPath(_settings.CustomHappyPath, @"avatars\jemmy_happy.png"));
        }
        else if (_moodOverride == "shy")
        {
            path = ResolveOptionalSprite(_settings.CustomShyPath, @"avatars\jemmy_shy.png",
                AppPaths.ResolveAssetPath(_settings.CustomWorkingPath, @"avatars\jemmy_working.png"));
        }
        else if (_moodOverride == "happy")
        {
            path = AppPaths.ResolveAssetPath(_settings.CustomHappyPath, @"avatars\jemmy_happy.png");
        }
        else if (_isSleepy)
        {
            path = ResolveOptionalSprite(_settings.CustomSleepyPath, @"avatars\jemmy_sleep_3.png",
                AppPaths.ResolveAssetPath(_settings.CustomIdlePath, @"avatars\jemmy_idle.png"));
        }
        else if (IsBusyWorking)
        {
            path = AppPaths.ResolveAssetPath(_settings.CustomWorkingPath, @"avatars\jemmy_working.png");
        }
        else
        {
            path = ResolveOptionalSprite(_settings.CustomIdlePath, @"avatars\jemmy_idle_0.png",
                AppPaths.ResolveAssetPath("", @"avatars\jemmy_idle.png"));
        }

        _spritePlayer.Show(path, forceReload);
    }

    private void PreloadAllSpriteFrames()
    {
        var names = new List<string> { "jemmy_idle", "jemmy_working", "jemmy_happy" };
        foreach (var prefix in new[] { "jemmy_idle", "jemmy_walk", "jemmy_eat", "jemmy_sleep", "jemmy_rua" })
            for (int i = 0; i < 4; i++)
                names.Add($"{prefix}_{i}");
        _spritePlayer.Preload(names.Select(n => System.IO.Path.Combine(AppPaths.AvatarsDir, $"{n}.png")));
    }

    private bool HasCustomBaseSkin() => !string.IsNullOrWhiteSpace(_settings.CustomIdlePath) && File.Exists(_settings.CustomIdlePath);

    private void ShowSpriteByName(string baseName)
    {
        var p = System.IO.Path.Combine(AppPaths.AvatarsDir, $"{baseName}.png");
        if (File.Exists(p))
            _spritePlayer.Show(p);
    }

    private static string ResolveOptionalSprite(string customPath, string relDefault, string fallbackPath)
    {
        if (!string.IsNullOrWhiteSpace(customPath) && File.Exists(customPath)) return customPath;
        var builtIn = System.IO.Path.Combine(AppPaths.AssetsDir, relDefault);
        return File.Exists(builtIn) ? builtIn : fallbackPath;
    }

    private void UpdateLiveOrb()
    {
        if (IsBusyWorking)
        {
            LiveStateOrb.Background = new SolidColorBrush(Color.FromRgb(139, 92, 246));
            LiveStateOrb.Visibility = Visibility.Visible;
        }
        else if (_snapshot.WaitingForUser)
        {
            LiveStateOrb.Background = new SolidColorBrush(Color.FromRgb(236, 72, 153));
            LiveStateOrb.Visibility = Visibility.Visible;
        }
        else
        {
            LiveStateOrb.Visibility = Visibility.Collapsed;
        }
    }

    // =========================================================================
    //  4-STAGE POKE CYCLE, RAPID-POKE TSUNDERE & BUBBLE RENDERING
    // =========================================================================

    private void OnPoke()
    {
        StopAutonomousWalk();

        // Sleeping mode: MUST be poked once to wake up! First poke gently wakes her up with a reaction.
        if (_isSleepy)
        {
            WakeFromSleep(animate: true);
            _sound.Play(AppPaths.ResolveAssetPath(_settings.CustomPokeSound, @"sounds\poke.wav"), _settings.SoundEnabled, _settings.SoundVolume);
            if (_pendingDoneNotice != null)
            {
                var notice = _pendingDoneNotice;
                _pendingDoneNotice = null;
                _activeDoneNotice = notice;
                SpawnCelebrationParticles();
                ShowStage(99);
            }
            else
            {
                string[] wakeLines =
                {
                    "唔嗯…睡得好香~ 老大戳我啦？捷咪满电开机！☀️",
                    "哈啊——揉揉眼睛！老大找我有活干了吗喵？✨",
                    "唔哇被老大戳醒啦！才、才没有流口水呢，捷咪随时待命！✦",
                };
                ShowMiniToast(wakeLines[_rng.Next(wakeLines.Length)]);
            }
            return;
        }

        _lastUserInteractionUtc = DateTime.UtcNow;

        // Check rapid-poke tsundere combo (4+ clicks within 2.4s!)
        var now = DateTime.UtcNow;
        _recentPokeTimes.Enqueue(now);
        while (_recentPokeTimes.Count > 0 && (now - _recentPokeTimes.Peek()).TotalSeconds > 2.4)
            _recentPokeTimes.Dequeue();

        if (_recentPokeTimes.Count >= 4)
        {
            _recentPokeTimes.Clear();
            TriggerShyTsundereCombo();
            return;
        }

        int next = _pokeStage switch
        {
            0 => 1,
            1 => 2,
            2 => 3,
            3 => 4,
            99 => 1,
            _ => 0,
        };

        if (next == 0)
        {
            _sound.Play(AppPaths.ResolveAssetPath(_settings.CustomPokeSound, @"sounds\poke.wav"), _settings.SoundEnabled, _settings.SoundVolume * 0.75);
            HideBubble();
            return;
        }

        if (next == 4)
        {
            var (leveledUp, lvInfo) = _petState.AddPet(2);
            PlayRuaPetAnimation(2400);
            _sound.Play(AppPaths.ResolveAssetPath(_settings.CustomPetSound, @"sounds\pet.wav"), _settings.SoundEnabled, _settings.SoundVolume);
            ShowStage(4);
            PetQuoteText.Text = leveledUp
                ? $"🎉 亲密度升级到 Lv.{lvInfo.Level}「{lvInfo.Title}」啦！以后也请老大继续罩着捷咪喵~ 💜✨"
                : _quotes.NextRuaPet();
            return;
        }

        _sound.Play(AppPaths.ResolveAssetPath(_settings.CustomPokeSound, @"sounds\poke.wav"), _settings.SoundEnabled, _settings.SoundVolume);
        ShowStage(next);
    }

    private void TriggerShyTsundereCombo()
    {
        _petState.AddPet(3);
        TriggerMoodOverride("shy", 4.5);
        PlayShyShakeAnimation();
        SpawnShyParticles();
        _sound.Play(AppPaths.ResolveAssetPath("", @"sounds\shy.wav"), _settings.SoundEnabled, _settings.SoundVolume);

        ShowStage(4);
        SetStatusBadge("害羞炸毛", "#FFF1F2", "#F43F5E", "#BE123C");
        BubbleTitleText.Text = "连戳暴击触发 >///<";
        PetQuoteText.Text = _quotes.NextShy();
    }

    private void ShowStage(int stage)
    {
        HideMiniToast();
        _pokeStage = stage;
        RenderBubbleContent();

        bool wasCollapsed = BubbleHost.Visibility != Visibility.Visible;
        BubbleHost.Visibility = Visibility.Visible;

        if (wasCollapsed)
        {
            BubbleHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
            var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.45 };
            BubbleScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.84, 1.0, TimeSpan.FromMilliseconds(210)) { EasingFunction = ease });
            BubbleScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.84, 1.0, TimeSpan.FromMilliseconds(210)) { EasingFunction = ease });
            BubbleTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }
        else
        {
            BubbleScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.97, 1.0, TimeSpan.FromMilliseconds(130)));
            BubbleScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.97, 1.0, TimeSpan.FromMilliseconds(130)));
        }

        ResetBubbleAutoCloseTimer();
    }

    private void HideBubble()
    {
        _bubbleAutoCloseTimer.Stop();
        _pokeStage = 0;
        if (BubbleHost.Visibility != Visibility.Visible) return;

        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(140));
        fade.Completed += (_, _) =>
        {
            if (_pokeStage == 0) BubbleHost.Visibility = Visibility.Collapsed;
        };
        BubbleHost.BeginAnimation(OpacityProperty, fade);
        BubbleTranslate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, TimeSpan.FromMilliseconds(140)));
    }

    private void ResetBubbleAutoCloseTimer()
    {
        _bubbleAutoCloseTimer.Stop();
        if (_settings.BubbleAutoCloseSeconds > 0)
        {
            _bubbleAutoCloseTimer.Interval = TimeSpan.FromSeconds(_settings.BubbleAutoCloseSeconds);
            _bubbleAutoCloseTimer.Start();
        }
    }

    private void ShowMiniToast(string text)
    {
        if (_pokeStage != 0) return; // Don't overlap open main bubble
        MiniToastText.Text = text;
        MiniToastPill.Visibility = Visibility.Visible;
        MiniToastPill.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
        _miniToastTimer.Stop();
        _miniToastTimer.Start();
    }

    private void HideMiniToast()
    {
        _miniToastTimer.Stop();
        if (MiniToastPill.Visibility != Visibility.Visible) return;
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180));
        fade.Completed += (_, _) => MiniToastPill.Visibility = Visibility.Collapsed;
        MiniToastPill.BeginAnimation(OpacityProperty, fade);
    }

    private void HighlightActiveTab(int activeStage)
    {
        var tabs = new[] { (1, TabBtn1), (2, TabBtn2), (3, TabBtn3), (4, TabBtn4) };
        foreach (var (idx, btn) in tabs)
        {
            bool active = idx == activeStage;
            btn.Background = active
                ? new SolidColorBrush(Color.FromRgb(124, 58, 237))
                : new SolidColorBrush(Color.FromRgb(245, 243, 255));
            btn.Foreground = active
                ? Brushes.White
                : new SolidColorBrush(Color.FromRgb(91, 33, 182));
            btn.BorderBrush = active
                ? new SolidColorBrush(Color.FromRgb(109, 40, 217))
                : new SolidColorBrush(Color.FromRgb(221, 214, 254));
        }
    }

    private void RenderBubbleContent()
    {
        Stage1Panel.Visibility = Visibility.Collapsed;
        Stage2Panel.Visibility = Visibility.Collapsed;
        Stage3Panel.Visibility = Visibility.Collapsed;
        Stage4Panel.Visibility = Visibility.Collapsed;
        DonePanel.Visibility = Visibility.Collapsed;

        if (_pokeStage == 99)
        {
            TabBarGrid.Visibility = Visibility.Collapsed;
            SetStatusBadge("叮咚提醒", "#ECFDF5", "#10B981", "#047857");
            BubbleTitleText.Text = _activeDoneNotice?.Title ?? _snapshot.Title;
            DoneHeadlineText.Text = _activeDoneNotice?.Title.StartsWith("🍅") == true
                ? _activeDoneNotice.Title
                : "🎉 活干完啦，快回来验收~";
            DoneSummaryText.Text = _activeDoneNotice?.Summary ?? "刚刚的任务已经顺利完成啦~";
            DonePanel.Visibility = Visibility.Visible;
            FooterHintText.Text = "戳我可切回状态页 · 点泡泡唤起 Antigravity";
            return;
        }

        TabBarGrid.Visibility = Visibility.Visible;
        HighlightActiveTab(_pokeStage);

        if (_snapshot.IsRunning || _snapshot.HasActiveBackgroundTask)
            SetStatusBadge("算力全开中", "#EDE9FE", "#8B5CF6", "#5B21B6");
        else if (_snapshot.WaitingForUser)
            SetStatusBadge("等你拍板哦", "#FDF2F8", "#EC4899", "#BE185D");
        else
            SetStatusBadge("空闲待命中", "#ECFDF5", "#10B981", "#047857");

        if (_pokeStage == 1)
        {
            Stage1Panel.Visibility = Visibility.Visible;
            BubbleTitleText.Text = _snapshot.Title;

            if (_snapshot.IsRunning && _snapshot.LatestTool != null && _snapshot.LatestTool.Status == "RUNNING")
            {
                var translatedTool = _snapshot.LatestTool.NeedsTitleTranslation
                    ? _translator.GetOrRequestZh(_snapshot.LatestTool.Title)
                    : _snapshot.LatestTool.Title;
                ActivitySummaryText.Text = $"正在 {_snapshot.LatestTool.Badge}：{translatedTool}";
            }
            else
            {
                ActivitySummaryText.Text = _translator.GetOrRequestZh(_snapshot.ActivitySummary);
            }

            if (!string.IsNullOrWhiteSpace(_snapshot.Focus))
            {
                FocusBox.Visibility = Visibility.Visible;
                FocusText.Text = $"🎯 当前焦点：{_translator.GetOrRequestZh(_snapshot.Focus)}";
            }
            else FocusBox.Visibility = Visibility.Collapsed;

            if (_snapshot.Steps.Count > 0)
            {
                StepsBox.Visibility = Visibility.Visible;
                int total = _snapshot.Steps.Count;
                int done = _snapshot.Steps.Count(s => s.Status == "done");
                var active = _snapshot.Steps.FirstOrDefault(s => s.Status == "in_progress")
                          ?? _snapshot.Steps.LastOrDefault(s => s.Status == "done")
                          ?? _snapshot.Steps[0];
                var stepTitle = _translator.GetOrRequestZh(active.Title);
                StepsLabelText.Text = active.Status == "in_progress"
                    ? $"进行中：{stepTitle}"
                    : (done == total ? "全部步骤已完成 ✨" : stepTitle);
                StepsRatioText.Text = $"{done}/{total}";
                double ratio = total > 0 ? Math.Clamp((double)done / total, 0.06, 1.0) : 0;
                StepsBarFill.Width = Math.Round(326.0 * ratio);
            }
            else StepsBox.Visibility = Visibility.Collapsed;

            if (_snapshot.LatestTool != null)
            {
                ToolBox.Visibility = Visibility.Visible;
                ToolBadgeText.Text = _snapshot.LatestTool.Badge;
                var tTitle = _snapshot.LatestTool.NeedsTitleTranslation
                    ? _translator.GetOrRequestZh(_snapshot.LatestTool.Title)
                    : _snapshot.LatestTool.Title;
                ToolTitleText.Text = string.IsNullOrWhiteSpace(tTitle) ? _snapshot.LatestTool.ToolName : tTitle;
                ToolStateText.Text = _snapshot.LatestTool.Status == "RUNNING"
                    ? "执行中…"
                    : (_snapshot.LatestTool.DurationMs.HasValue
                        ? $"{(_snapshot.LatestTool.DurationMs.Value / 1000.0):0.1}s"
                        : "已完成");
            }
            else ToolBox.Visibility = Visibility.Collapsed;

            var extras = new List<string>();
            if (_snapshot.ActiveSubagentCount > 0) extras.Add($"🧩 {_snapshot.ActiveSubagentCount} 个子分身协同中");
            if (_snapshot.RunningConversationsCount > 1) extras.Add($"⚡ 共 {_snapshot.RunningConversationsCount} 个对话并行运行");
            if (!string.IsNullOrEmpty(_settings.PinnedConversationId)) extras.Add("📌 已锁定盯梢此对话");
            ExtraMetaText.Text = string.Join(" · ", extras);
            ExtraMetaText.Visibility = extras.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            FooterHintText.Text = "点上方标签直达各页 · 头顶揉一揉可触发撸猫咕噜";
        }
        else if (_pokeStage == 2)
        {
            Stage2Panel.Visibility = Visibility.Visible;
            BubbleTitleText.Text = "脑内 OS & 后台分身";

            ThoughtPreviewText.Text = string.IsNullOrWhiteSpace(_snapshot.LatestThought)
                ? "当前对话还没有新的内部思考记录，等我开始推理马上直播给你看~"
                : _translator.GetOrRequestZh(_snapshot.LatestThought);

            AutoFollowConvBtn.Visibility = string.IsNullOrWhiteSpace(_settings.PinnedConversationId)
                ? Visibility.Collapsed
                : Visibility.Visible;

            ConvListPanel.Children.Clear();
            foreach (var c in _snapshot.RecentConversations.Take(4))
            {
                bool isSelected = c.Id.Equals(_snapshot.ConversationId, StringComparison.OrdinalIgnoreCase);
                var row = new Border
                {
                    Background = isSelected ? new SolidColorBrush(Color.FromRgb(245, 243, 255)) : new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                    BorderBrush = isSelected ? new SolidColorBrush(Color.FromRgb(196, 181, 253)) : new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(8, 4, 8, 4),
                    Margin = new Thickness(0, 0, 0, 4),
                    Cursor = System.Windows.Input.Cursors.Hand,
                };

                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var dot = new Ellipse
                {
                    Width = 7, Height = 7, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center,
                    Fill = c.IsRunning ? new SolidColorBrush(Color.FromRgb(139, 92, 246))
                        : (c.WaitingForUser ? new SolidColorBrush(Color.FromRgb(236, 72, 153)) : new SolidColorBrush(Color.FromRgb(148, 163, 184))),
                };
                Grid.SetColumn(dot, 0);

                var titleTb = new TextBlock
                {
                    Text = c.Title, FontSize = 11.2, Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                    FontWeight = isSelected ? FontWeights.SemiBold : FontWeights.Normal,
                    TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
                };
                Grid.SetColumn(titleTb, 1);

                var stateTb = new TextBlock
                {
                    Text = c.IsRunning ? "运行中" : (c.WaitingForUser ? "等你选" : FormatAgo(c.UpdatedAtUtc)),
                    FontSize = 10,
                    Foreground = c.IsRunning ? new SolidColorBrush(Color.FromRgb(124, 58, 237)) : new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                    Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                };
                Grid.SetColumn(stateTb, 2);

                g.Children.Add(dot); g.Children.Add(titleTb); g.Children.Add(stateTb);
                row.Child = g;

                var capturedId = c.Id;
                row.MouseLeftButtonDown += async (_, args) =>
                {
                    args.Handled = true;
                    _settings.PinnedConversationId = capturedId;
                    ConfigManager.Save(_settings);
                    await PollMonitorAsync();
                    ShowStage(1);
                };
                ConvListPanel.Children.Add(row);
            }

            FooterHintText.Text = "再戳看今日战绩与电脑负载 · 右键可设番茄钟/喝水提醒";
        }
        else if (_pokeStage == 3)
        {
            Stage3Panel.Visibility = Visibility.Visible;
            BubbleTitleText.Text = "今日战绩 & 电脑负载";

            var st = _snapshot.TodayStats;
            StatConvsText.Text = st.TodayConversations.ToString();
            StatToolsText.Text = st.TodayToolCalls.ToString();
            StatTokensText.Text = FormatTokensShort(st.TodayOutputTokens);

            UpdateHardwareMetricsUi();

            if (!QuickNoteBox.IsKeyboardFocusWithin)
            {
                _updatingNoteProgrammatically = true;
                QuickNoteBox.Text = string.IsNullOrEmpty(_petState.State.QuickNote)
                    ? "点这里记一句待办防忘（回车保存）..."
                    : _petState.State.QuickNote;
                _updatingNoteProgrammatically = false;
            }

            FooterHintText.Text = "再戳进入养猫投喂互动 · Alt+J 老板键秒隐/秒现";
        }
        else if (_pokeStage == 4)
        {
            Stage4Panel.Visibility = Visibility.Visible;
            BubbleTitleText.Text = "捷咪养成 & 摸头互动";
            SetStatusBadge("心情超好", "#FFF1F5", "#EC4899", "#BE185D");

            UpdatePetCareUi();
            PetQuoteText.Text = PickContextualPetQuote();
            FooterHintText.Text = "连续猛戳4下有隐藏傲娇反应 · 拖图到我身上可换肤";
        }
    }

    private void UpdateHardwareMetricsUi()
    {
        CpuValText.Text = $"{_hwMetrics.CpuPercent}%";
        CpuBarFill.Width = Math.Round(306.0 * Math.Clamp(_hwMetrics.CpuPercent / 100.0, 0.03, 1.0));
        CpuBarFill.Background = _hwMetrics.CpuPercent >= 85
            ? new SolidColorBrush(Color.FromRgb(239, 68, 68))
            : (_hwMetrics.CpuPercent >= 60
                ? new SolidColorBrush(Color.FromRgb(245, 158, 11))
                : new SolidColorBrush(Color.FromRgb(59, 130, 246)));

        MemValText.Text = $"{_hwMetrics.MemoryUsedGb:0.0} / {_hwMetrics.MemoryTotalGb:0.0} GB ({_hwMetrics.MemoryPercent}%)";
        MemBarFill.Width = Math.Round(306.0 * Math.Clamp(_hwMetrics.MemoryPercent / 100.0, 0.03, 1.0));
        MemBarFill.Background = _hwMetrics.MemoryPercent >= 85
            ? new SolidColorBrush(Color.FromRgb(220, 38, 38))
            : (_hwMetrics.MemoryPercent >= 70
                ? new SolidColorBrush(Color.FromRgb(245, 158, 11))
                : new SolidColorBrush(Color.FromRgb(139, 92, 246)));

        MemWarnText.Visibility = _hwMetrics.MemoryPercent >= 85 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdatePetCareUi()
    {
        var lv = _petState.GetLevelInfo();
        PetLevelText.Text = $"Lv.{lv.Level} {lv.Title}";
        PetXpText.Text = $"好感 {_petState.State.Affection}";
        PetXpBarFill.Width = Math.Round(306.0 * lv.ProgressRatio);
        PetStatsText.Text = $"累计撸猫 {_petState.State.TotalPets} 次 · 今日投喂 {_petState.State.TodayFishesFed} 条小鱼干";
    }

    private string PickContextualPetQuote()
    {
        bool busy = _snapshot.IsRunning || _snapshot.HasActiveBackgroundTask;
        return _quotes.NextContextual(busy, _petState.GetLevelInfo().Level);
    }

    private void SetStatusBadge(string text, string bgHex, string dotHex, string fgHex)
    {
        StatusBadgeText.Text = text;
        StatusBadge.Background = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(bgHex));
        StatusDot.Fill = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(dotHex));
        StatusBadgeText.Foreground = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(fgHex));
    }

    private static string FormatTokensShort(long tokens)
    {
        if (tokens >= 100_000) return $"{tokens / 10_000.0:0.1}万";
        if (tokens >= 10_000) return $"{tokens / 10_000.0:0.2}万";
        if (tokens >= 1_000) return $"{tokens / 1_000.0:0.1}k";
        return tokens.ToString();
    }

    private static string FormatAgo(DateTime utc)
    {
        var diff = DateTime.UtcNow - utc;
        if (diff.TotalSeconds < 60) return "刚刚";
        if (diff.TotalMinutes < 60) return $"{(int)diff.TotalMinutes}分钟前";
        if (diff.TotalHours < 24) return $"{(int)diff.TotalHours}小时前";
        return $"{(int)diff.TotalDays}天前";
    }

    // =========================================================================
    //  60FPS LIVING ANIMATIONS & PARTICLE FX ENGINE
    // =========================================================================

    private void StartIdleFloatAnimation()
    {
        var anim = new DoubleAnimation(0, -4.5, TimeSpan.FromSeconds(2.2))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };
        IdleFloatTransform.BeginAnimation(TranslateTransform.YProperty, anim);
    }

    private void StartOrbPulseAnimation()
    {
        var anim = new DoubleAnimation(0.55, 1.0, TimeSpan.FromMilliseconds(900))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };
        LiveStateOrb.BeginAnimation(OpacityProperty, anim);
    }

    private void PlayQBouncePress()
    {
        SquishScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.11, TimeSpan.FromMilliseconds(75)));
        SquishScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.87, TimeSpan.FromMilliseconds(75)));
    }

    private void PlayQBounceRelease()
    {
        var elastic = new ElasticEase { EasingMode = EasingMode.EaseOut, Oscillations = 2, Springiness = 5.5 };
        SquishScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(420)) { EasingFunction = elastic });
        SquishScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(420)) { EasingFunction = elastic });
    }

    private void PlayHopAnimation()
    {
        var yAnim = new DoubleAnimationUsingKeyFrames();
        yAnim.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(0))));
        yAnim.KeyFrames.Add(new EasingDoubleKeyFrame(-20, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(180)), new CubicEase { EasingMode = EasingMode.EaseOut }));
        yAnim.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(410)), new BounceEase { EasingMode = EasingMode.EaseOut, Bounces = 1, Bounciness = 3 }));
        yAnim.Completed += (_, _) => { if (!_isWalking) StartIdleFloatAnimation(); };
        IdleFloatTransform.BeginAnimation(TranslateTransform.YProperty, yAnim);

        var sy = new DoubleAnimationUsingKeyFrames();
        sy.KeyFrames.Add(new LinearDoubleKeyFrame(0.88, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(60))));
        sy.KeyFrames.Add(new LinearDoubleKeyFrame(1.08, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(180))));
        sy.KeyFrames.Add(new LinearDoubleKeyFrame(0.93, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(350))));
        sy.KeyFrames.Add(new LinearDoubleKeyFrame(1.00, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(460))));
        SquishScale.BeginAnimation(ScaleTransform.ScaleYProperty, sy);
    }

    private void PlayHeadTiltAnimation()
    {
        double angle = _rng.Next(2) == 0 ? 9.5 : -9.5;
        var anim = new DoubleAnimationUsingKeyFrames();
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(angle, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(260)), new SineEase { EasingMode = EasingMode.EaseOut }));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(angle, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(760))));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1080)), new SineEase { EasingMode = EasingMode.EaseInOut }));
        SwingRotate.BeginAnimation(RotateTransform.AngleProperty, anim);
    }

    private void PlayWiggleAnimation()
    {
        var anim = new DoubleAnimationUsingKeyFrames();
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(-6.5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120))));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(6.5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(260))));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(-4.5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(400))));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(4.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(530))));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(680)), new SineEase { EasingMode = EasingMode.EaseOut }));
        SwingRotate.BeginAnimation(RotateTransform.AngleProperty, anim);
    }

    private void PlayShyShakeAnimation()
    {
        var anim = new DoubleAnimationUsingKeyFrames();
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(-6, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(50))));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(6, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(100))));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(-5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(150))));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(200))));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(-3, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(250))));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(310))));
        IdleFloatTransform.BeginAnimation(TranslateTransform.XProperty, anim);
    }

    // =========================================================================
    //  UNIFIED MULTI-FRAME ANIME SEQUENCER (BLINK / RUA / EAT / SLEEP / DANCE)
    // =========================================================================

    private Action? _seqOnComplete;

    private void StartSequence(string tag, List<AnimStep> steps, bool loop = false, Action? onComplete = null)
    {
        if (steps.Count == 0 || HasCustomBaseSkin()) return;
        _seqTimer.Stop();
        _activeSeqTag = tag;
        _activeSeq = steps;
        _seqIndex = 0;
        _seqLoop = loop;
        _seqOnComplete = onComplete;
        ApplyCurrentSeqStep();
    }

    private void ApplyCurrentSeqStep()
    {
        if (_activeSeq == null || _seqIndex >= _activeSeq.Count)
        {
            StopSequence(runComplete: true);
            return;
        }

        var step = _activeSeq[_seqIndex];
        ShowSpriteByName(step.SpriteName);

        // Smooth subtle organic squash/stretch & tilt per frame
        SquishScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(step.ScaleX, TimeSpan.FromMilliseconds(95)));
        SquishScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(step.ScaleY, TimeSpan.FromMilliseconds(95)));
        SwingRotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(step.TiltDeg, TimeSpan.FromMilliseconds(110)));

        step.OnEnter?.Invoke();

        _seqTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(40, step.DurationMs));
        _seqTimer.Start();
    }

    private void AdvanceSequenceStep()
    {
        if (_activeSeq == null || _isDragging)
        {
            StopSequence();
            return;
        }

        _seqIndex++;
        if (_seqIndex >= _activeSeq.Count)
        {
            if (_seqLoop)
            {
                _seqIndex = 0;
            }
            else
            {
                StopSequence(runComplete: true);
                return;
            }
        }
        ApplyCurrentSeqStep();
    }

    private void StopSequence(bool runComplete = false)
    {
        var cb = runComplete ? _seqOnComplete : null;
        _seqTimer.Stop();
        _activeSeq = null;
        _seqLoop = false;
        _seqOnComplete = null;
        string prevTag = _activeSeqTag;
        _activeSeqTag = "";

        if (cb != null)
        {
            cb();
            return;
        }

        if (!string.IsNullOrEmpty(prevTag))
        {
            if (_moodOverride == "rua" || _moodOverride == "eat") _moodOverride = "";
            RefreshSprite();
            SquishScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(180)));
            SquishScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(180)));
            SwingRotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(220)));
        }
    }

    private void PlayNaturalBlink()
    {
        var steps = new List<AnimStep>
        {
            new("jemmy_idle_1", 68),
            new("jemmy_idle_2", 90),
            new("jemmy_idle_1", 65),
            new("jemmy_idle_0", 45),
        };
        StartSequence("blink", steps);
    }

    private void PlayEarTwitchGlance()
    {
        var steps = new List<AnimStep>
        {
            new("jemmy_idle_1", 110, 1.00, 1.00, 2.0),
            new("jemmy_idle_3", 780, 1.01, 1.01, -3.5),
            new("jemmy_idle_2", 95,  1.00, 0.99, 0.0),
            new("jemmy_idle_0", 80,  1.00, 1.00, 0.0),
        };
        StartSequence("glance", steps);
    }

    private void PlaySpontaneousYawn()
    {
        var steps = new List<AnimStep>
        {
            new("jemmy_sleep_0", 480, 1.00, 1.00, -2.0),
            new("jemmy_sleep_1", 860, 0.98, 1.03, 0.0),
            new("jemmy_sleep_0", 340, 1.00, 0.99, 1.5),
            new("jemmy_idle_2",  120, 1.00, 1.00, 0.0),
            new("jemmy_idle_0",  60,  1.00, 1.00, 0.0),
        };
        StartSequence("yawn", steps);
    }

    private void PlayEatingFishSequence()
    {
        WakeFromSleep(animate: false);
        StopAutonomousWalk();
        _moodOverrideTimer.Stop();
        _moodOverride = "eat";

        var steps = new List<AnimStep>
        {
            new("jemmy_eat_0", 380, 1.02, 0.98, -2.5),
            new("jemmy_eat_1", 210, 1.04, 0.95, 2.0),
            new("jemmy_eat_2", 240, 1.05, 0.95, -2.0),
            new("jemmy_eat_1", 175, 1.03, 0.96, 1.5),
            new("jemmy_eat_2", 250, 1.06, 0.94, -2.5),
            new("jemmy_eat_2", 230, 1.03, 0.98, 2.5),
            new("jemmy_eat_3", 920, 0.98, 1.04, 0.0, () => { PlayHopAnimation(); SpawnFishParticles(); }),
        };
        StartSequence("eat", steps);
    }

    private void PlayJoyfulDanceAnimation()
    {
        WakeFromSleep(animate: false);
        StopAutonomousWalk();
        var steps = new List<AnimStep>
        {
            new("jemmy_walk_0", 130, 1.02, 0.97, -4.0),
            new("jemmy_happy",  260, 0.97, 1.05, 3.5, () => { PlayHopAnimation(); SpawnCelebrationParticles(); }),
            new("jemmy_walk_2", 140, 1.02, 0.97, -3.5),
            new("jemmy_happy",  320, 1.00, 1.03, 4.0),
            new("jemmy_idle_3", 420, 1.00, 1.00, -2.0),
        };
        StartSequence("dance", steps);
    }

    /// <summary>
    /// True 4-frame hand-drawn anime "Rua / 撸猫飞机耳" sprite sequence!
    /// Plays at snappy ~140ms/frame with curled kitten paws, flattened airplane ears & wagging tail.
    /// </summary>
    private void PlayRuaPetAnimation(double durationMs = 2400)
    {
        WakeFromSleep(animate: false);
        StopAutonomousWalk();
        _moodOverrideTimer.Stop();
        _moodOverride = "rua";

        var seq = new List<AnimStep>
        {
            new("jemmy_rua_0", 145, 1.10, 1.11, 0.0, SpawnRuaParticles),
            new("jemmy_rua_1", 145, 1.14, 1.07, -1.5),
            new("jemmy_rua_2", 155, 1.15, 1.06, 1.8),
            new("jemmy_rua_1", 140, 1.14, 1.07, -1.5, () => SpawnSingleAmbientParticle(new[] { ("♥", "#FF5C93"), ("♪", "#EC4899") }, 14)),
            new("jemmy_rua_2", 155, 1.15, 1.06, 1.8),
            new("jemmy_rua_1", 140, 1.14, 1.07, -1.2, () => SpawnSingleAmbientParticle(new[] { ("💕", "#F472B6"), ("✦", "#A855F7") }, 14)),
            new("jemmy_rua_2", 160, 1.15, 1.06, 1.5),
            new("jemmy_rua_3", 260, 1.10, 1.12, 0.0),
        };

        if (_activeSeqTag == "rua" && _activeSeq != null && _activeSeq.Count < 24)
        {
            // Extend smoothly while user keeps rubbing her head!
            _activeSeq.InsertRange(Math.Max(0, _activeSeq.Count - 1), new[]
            {
                new AnimStep("jemmy_rua_1", 140, 1.14, 1.07, -1.5),
                new AnimStep("jemmy_rua_2", 150, 1.15, 1.06, 1.8, () => SpawnSingleAmbientParticle(new[] { ("♥", "#FF5C93"), ("♪", "#EC4899") }, 14)),
            });
            return;
        }

        if (durationMs >= 2600)
        {
            seq.InsertRange(seq.Count - 1, new[]
            {
                new AnimStep("jemmy_rua_1", 140, 1.14, 1.07, -1.5),
                new AnimStep("jemmy_rua_2", 155, 1.15, 1.06, 1.8),
            });
        }

        StartSequence("rua", seq);
    }

    private void SpawnRuaParticles() => SpawnParticleBatch(new[]
    {
        ("♥", "#FF5C93"), ("💕", "#EC4899"), ("♪", "#A855F7"), ("✦", "#FBBF24"),
    }, 15);

    private void SpawnParticleBatch((string Glyph, string Hex)[] symbols, double fontSize = 16)
    {
        for (int i = 0; i < symbols.Length; i++)
        {
            var (glyph, hex) = symbols[i];
            var tb = new TextBlock
            {
                Text = glyph,
                FontSize = i == 0 ? fontSize + 2 : fontSize,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(hex)),
                Opacity = 0,
            };
            double startX = 34 + i * 28 + _rng.Next(-8, 9);
            double startY = 88 + _rng.Next(-14, 14);
            Canvas.SetLeft(tb, startX);
            Canvas.SetTop(tb, startY);
            ParticlesCanvas.Children.Add(tb);

            var delay = TimeSpan.FromMilliseconds(i * 60);
            var rise = new DoubleAnimation(startY, startY - 64 - _rng.Next(0, 22), TimeSpan.FromMilliseconds(920))
            {
                BeginTime = delay,
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            };
            var fade = new DoubleAnimationUsingKeyFrames { BeginTime = delay };
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(150))));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(540))));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(930))));
            fade.Completed += (_, _) => ParticlesCanvas.Children.Remove(tb);

            tb.BeginAnimation(Canvas.TopProperty, rise);
            tb.BeginAnimation(OpacityProperty, fade);
        }
    }

    private void SpawnSingleAmbientParticle((string Glyph, string Hex)[] pool, double fontSize)
    {
        var (glyph, hex) = pool[_rng.Next(pool.Length)];
        var tb = new TextBlock
        {
            Text = glyph,
            FontSize = fontSize,
            FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(hex)),
            Opacity = 0,
        };
        double startX = 56 + _rng.Next(0, 86);
        double startY = 82 + _rng.Next(-10, 12);
        Canvas.SetLeft(tb, startX);
        Canvas.SetTop(tb, startY);
        ParticlesCanvas.Children.Add(tb);

        var rise = new DoubleAnimation(startY, startY - 56, TimeSpan.FromMilliseconds(1350))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        var drift = new DoubleAnimation(startX, startX + _rng.Next(-18, 19), TimeSpan.FromMilliseconds(1350));
        var fade = new DoubleAnimationUsingKeyFrames();
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0.92, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(220))));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0.85, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(750))));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1350))));
        fade.Completed += (_, _) => ParticlesCanvas.Children.Remove(tb);

        tb.BeginAnimation(Canvas.TopProperty, rise);
        tb.BeginAnimation(Canvas.LeftProperty, drift);
        tb.BeginAnimation(OpacityProperty, fade);
    }

    private void SpawnCelebrationParticles() => SpawnParticleBatch(new[]
    {
        ("♥", "#FF5C93"), ("✦", "#8B5CF6"), ("✦", "#FBBC05"), ("✦", "#38BDF8"), ("✧", "#EC4899"),
    });

    private void SpawnShyParticles() => SpawnParticleBatch(new[]
    {
        ("💢", "#EF4444"), ("💕", "#EC4899"), ("!", "#F59E0B"), ("✦", "#A855F7"),
    });

    private void SpawnFishParticles() => SpawnParticleBatch(new[]
    {
        ("🐟", "#3B82F6"), ("♥", "#FF5C93"), ("✦", "#F59E0B"), ("✨", "#A855F7"),
    }, 17);

    // =========================================================================
    //  POINTER INTERACTION: POKE, HEAD-RUB PURR, PENDULUM DRAG & DROP-TO-SKIN
    // =========================================================================

    private void Avatar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        StopAutonomousWalk();

        _isDragging = true;
        _dragMoved = false;
        _dragStartScreen = PointToScreen(e.GetPosition(this));
        _lastDragScreenX = _dragStartScreen.X;
        _dragStartWinPos = new Point(Left, Top);
        _swingAngle = 0;
        AvatarBox.CaptureMouse();
        PlayQBouncePress();
    }

    private void Avatar_MouseMove(object sender, MouseEventArgs e)
    {
        // 1. If dragging: move window + compute real-time pendulum tilt inertia!
        if (_isDragging)
        {
            var curScreen = PointToScreen(e.GetPosition(this));
            var source = PresentationSource.FromVisual(this);
            double scaleX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
            double scaleY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

            double dx = (curScreen.X - _dragStartScreen.X) * scaleX;
            double dy = (curScreen.Y - _dragStartScreen.Y) * scaleY;

            if (!_dragMoved && Math.Sqrt(dx * dx + dy * dy) >= 6.0)
            {
                _dragMoved = true;
                // Enter adorable lifted-kitten dangling pose!
                AvatarBox.RenderTransformOrigin = new Point(0.5, 0.16);
                TriggerMoodOverride("drag", 0);
                SquishScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, TimeSpan.FromMilliseconds(120)));
                SquishScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.06, TimeSpan.FromMilliseconds(120)));
            }

            if (_dragMoved)
            {
                Left = _dragStartWinPos.X + dx;
                Top = _dragStartWinPos.Y + dy;

                double stepDx = (curScreen.X - _lastDragScreenX) * scaleX;
                _lastDragScreenX = curScreen.X;
                double targetAngle = Math.Clamp(-stepDx * 1.45, -24.0, 24.0);
                _swingAngle = _swingAngle * 0.65 + targetAngle * 0.35;
                SwingRotate.BeginAnimation(RotateTransform.AngleProperty, null);
                SwingRotate.Angle = _swingAngle;
            }
            return;
        }

        // 2. If hovering over her head (top 50% of AvatarBox): detect left-right head-rubbing purr mode (skip while sleeping!)
        if (_isSleepy) return;
        var pos = e.GetPosition(AvatarBox);
        if (pos.Y <= AvatarBox.ActualHeight * 0.52)
        {
            DetectHeadRub(pos.X);
        }
    }

    private void DetectHeadRub(double curX)
    {
        var now = DateTime.UtcNow;
        if (double.IsNaN(_lastRubX))
        {
            _lastRubX = curX;
            _rubWindowStartUtc = now;
            return;
        }

        double delta = curX - _lastRubX;
        if (Math.Abs(delta) < 10) return;

        int dir = delta > 0 ? 1 : -1;
        _lastRubX = curX;

        if ((now - _rubWindowStartUtc).TotalSeconds > 1.6)
        {
            _rubReversals = 0;
            _rubWindowStartUtc = now;
        }

        if (_rubLastDir != 0 && dir != _rubLastDir)
        {
            _rubReversals++;
            if (_rubReversals >= 3 && (now - _lastRubRewardUtc).TotalSeconds >= 2.2)
            {
                _rubReversals = 0;
                _lastRubRewardUtc = now;
                TriggerHeadRubPurr();
            }
        }
        _rubLastDir = dir;
    }

    private void TriggerHeadRubPurr()
    {
        WakeFromSleep(animate: false);
        var (leveledUp, lvInfo) = _petState.AddPet(2);
        PlayRuaPetAnimation(2200);
        _sound.Play(AppPaths.ResolveAssetPath(_settings.CustomPetSound, @"sounds\pet.wav"), _settings.SoundEnabled, _settings.SoundVolume * 0.85);

        if (_pokeStage == 4)
        {
            UpdatePetCareUi();
            PetQuoteText.Text = leveledUp
                ? $"🎉 撸猫升级 Lv.{lvInfo.Level}「{lvInfo.Title}」啦！♥"
                : _quotes.NextRuaPet();
        }
        ShowMiniToast(leveledUp
            ? $"🎉 撸猫升级 Lv.{lvInfo.Level}「{lvInfo.Title}」啦！♥"
            : _quotes.NextRuaPet());
    }

    private void Avatar_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging) return;
        _isDragging = false;
        AvatarBox.ReleaseMouseCapture();

        if (!_dragMoved)
        {
            PlayQBounceRelease();
            OnPoke();
            return;
        }

        // Release from lifted dangle -> smooth pendulum settle & landing Q-bounce!
        AvatarBox.RenderTransformOrigin = new Point(0.5, 1.0);
        _moodOverride = "";
        if (_isSleepy)
            StartSleepDozeLoop();
        else
            RefreshSprite();
        PlayQBounceRelease();
        var settle = new ElasticEase { EasingMode = EasingMode.EaseOut, Oscillations = 2, Springiness = 4.5 };
        SwingRotate.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(520)) { EasingFunction = settle });

        CommitDragPositionAndSnap();
    }

    private void CommitDragPositionAndSnap()
    {
        Rect container = _settings.FollowAntigravity && !_lastTargetBounds.IsEmpty
            ? _lastTargetBounds
            : SystemParameters.WorkArea;

        bool wasLeft = _settings.AnchorSide.Equals("Left", StringComparison.OrdinalIgnoreCase);
        double charCenterX = wasLeft
            ? Left + CharacterInsetX + AvatarBox.Width / 2.0
            : Left + Width - CharacterInsetX - AvatarBox.Width / 2.0;
        double charBottomY = Top + Height - CharacterInsetBottom;

        if (_settings.SnapEnabled)
        {
            double relX = (charCenterX - container.Left) / Math.Max(1.0, container.Width);
            string newSide = relX < 0.42 ? "Left" : "Right";
            bool sideChanged = !newSide.Equals(_settings.AnchorSide, StringComparison.OrdinalIgnoreCase);
            _settings.AnchorSide = newSide;
            _settings.OffsetFromEdgeX = 18.0;
            _settings.OffsetFromBottomY = Math.Clamp(container.Bottom - charBottomY, 8.0, Math.Max(16.0, container.Height - AvatarBox.Height - 20.0));

            if (sideChanged) ApplyVisualScaleAndFlip(animateFlip: true);
            PositionInsideContainer(container);
        }
        else if (_settings.FollowAntigravity)
        {
            _settings.OffsetFromEdgeX = wasLeft
                ? Math.Max(0, Left + CharacterInsetX - container.Left)
                : Math.Max(0, container.Right - (Left + Width - CharacterInsetX));
            _settings.OffsetFromBottomY = Math.Max(0, container.Bottom - charBottomY);
        }

        if (!_settings.FollowAntigravity)
        {
            _settings.FreeScreenX = Left;
            _settings.FreeScreenY = Top;
        }

        ConfigManager.Save(_settings);
    }

    private void CharacterHost_MouseEnter(object sender, MouseEventArgs e) => ShowHoverToolbar();
    private void CharacterHost_MouseLeave(object sender, MouseEventArgs e)
    {
        _lastRubX = double.NaN;
        _rubReversals = 0;
        ScheduleHideHoverToolbar();
    }

    private void AvatarOrToolbar_MouseEnter(object sender, MouseEventArgs e)
    {
        StopAutonomousWalk();
        ShowHoverToolbar();
    }

    private void AvatarOrToolbar_MouseLeave(object sender, MouseEventArgs e)
    {
        _lastRubX = double.NaN;
        ScheduleHideHoverToolbar();
    }

    private void ShowHoverToolbar()
    {
        if (!_settings.ShowHoverControls) return;
        _hoverHideTimer.Stop();
        HoverControls.IsHitTestVisible = true;
        HoverControls.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(140)));
    }

    private void ScheduleHideHoverToolbar()
    {
        if (!_settings.ShowHoverControls) return;
        _hoverHideTimer.Stop();
        _hoverHideTimer.Start();
    }

    private void Avatar_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            e.Handled = true;
            AdjustScale(e.Delta > 0 ? +0.08 : -0.08);
        }
    }

    private void Avatar_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        OpenWidgetContextMenu();
    }

    private void BubbleCard_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        ResetBubbleAutoCloseTimer();
        if (_pokeStage == 99)
        {
            _windowTracker.FocusAntigravity();
            HideBubble();
        }
    }

    // Bubble Button Handlers
    private void CloseBubble_Click(object sender, RoutedEventArgs e) => HideBubble();
    private void TabBtn1_Click(object sender, RoutedEventArgs e) => ShowStage(1);
    private void TabBtn2_Click(object sender, RoutedEventArgs e) => ShowStage(2);
    private void TabBtn3_Click(object sender, RoutedEventArgs e) => ShowStage(3);
    private void TabBtn4_Click(object sender, RoutedEventArgs e) => ShowStage(4);

    private async void AutoFollowConv_Click(object sender, RoutedEventArgs e)
    {
        _settings.PinnedConversationId = "";
        ConfigManager.Save(_settings);
        await PollMonitorAsync();
        ShowStage(1);
    }

    private void DoneInspect_Click(object sender, RoutedEventArgs e) => ShowStage(1);

    private void FocusAntigravity_Click(object sender, RoutedEventArgs e)
    {
        _windowTracker.FocusAntigravity();
        if (_pokeStage == 99) HideBubble();
    }

    private void OpenWorkspace_Click(object sender, RoutedEventArgs e)
    {
        OpenFolder(@"d:\gemini");
        ResetBubbleAutoCloseTimer();
    }

    private void QuickPomo_Click(object sender, RoutedEventArgs e)
    {
        if (_pomoEndUtc.HasValue || _pomoPausedRemaining.HasValue)
            CancelPomodoro();
        else
            StartPomodoro(25, "番茄专注");
        ResetBubbleAutoCloseTimer();
    }

    private void QuickFeedFish_Click(object sender, RoutedEventArgs e) => FeedDriedFish();

    private void FeedDriedFish()
    {
        WakeFromSleep(animate: false);
        var (leveledUp, lvInfo, todayCount) = _petState.FeedFish();
        PlayEatingFishSequence();
        _sound.Play(AppPaths.ResolveAssetPath("", @"sounds\eat.wav"), _settings.SoundEnabled, _settings.SoundVolume);

        string msg = leveledUp
            ? $"🎉 吃鱼干升到 Lv.{lvInfo.Level}「{lvInfo.Title}」啦！今天第 {todayCount} 条小鱼干超满足~ 🐟💜"
            : _quotes.NextFishEat();

        if (_pokeStage == 4)
        {
            UpdatePetCareUi();
            PetQuoteText.Text = msg;
            ResetBubbleAutoCloseTimer();
        }
        else if (_pokeStage == 0)
        {
            ShowMiniToast(msg);
        }
        else
        {
            ShowStage(4);
            PetQuoteText.Text = msg;
        }
    }

    private void ManualPet_Click(object sender, RoutedEventArgs e)
    {
        var (leveledUp, lvInfo) = _petState.AddPet(2);
        PlayRuaPetAnimation(2600);
        _sound.Play(AppPaths.ResolveAssetPath(_settings.CustomPetSound, @"sounds\pet.wav"), _settings.SoundEnabled, _settings.SoundVolume);
        if (_pokeStage == 4)
        {
            UpdatePetCareUi();
            PetQuoteText.Text = leveledUp
                ? $"🎉 撸猫升到 Lv.{lvInfo.Level}「{lvInfo.Title}」啦！以后天天都要摸摸我喵~ ♥"
                : _quotes.NextRuaPet();
        }
        else if (_pokeStage == 0)
        {
            ShowMiniToast(leveledUp
                ? $"🎉 撸猫升到 Lv.{lvInfo.Level}「{lvInfo.Title}」啦！♥"
                : _quotes.NextRuaPet());
        }
        ResetBubbleAutoCloseTimer();
    }

    private void TriggerWalkNow_Click(object sender, RoutedEventArgs e)
    {
        if (IsBusyWorking)
        {
            ShowMiniToast("捷咪正在帮老大干活呢，干完这波再去散步喵~ ⚡");
            return;
        }
        if (_settings.FollowAntigravity) SetFollowMode(false);
        WakeFromSleep(false);
        HideBubble();
        StartAutonomousWalk();
    }

    private void TriggerSleepNow_Click(object sender, RoutedEventArgs e)
    {
        if (IsBusyWorking)
        {
            ShowMiniToast("捷咪正在帮老大干活呢，绝不偷懒打瞌睡喵！⚡");
            return;
        }
        HideBubble();
        EnterSleepyMode();
    }

    private void TriggerFunTrick_Click(object sender, RoutedEventArgs e)
    {
        int r = _rng.Next(3);
        if (r == 0)
        {
            PlayJoyfulDanceAnimation();
            PetQuoteText.Text = "咻~ 来一段开心小跳步应援舞给老大看！是不是超灵动喵~ ✨";
        }
        else if (r == 1)
        {
            PlaySpontaneousYawn();
            PetQuoteText.Text = "哈啊——捷咪表演一个软萌打哈欠~ 老大有没有被传染到呀 (｡･ω･｡)";
        }
        else
        {
            PlayEarTwitchGlance();
            SpawnCelebrationParticles();
            PetQuoteText.Text = "抖抖猫耳歪头卖萌！捷咪全速给老大回血中~ 💜";
        }
        _sound.Play(AppPaths.ResolveAssetPath(_settings.CustomPokeSound, @"sounds\poke.wav"), _settings.SoundEnabled, _settings.SoundVolume);
        ResetBubbleAutoCloseTimer();
    }

    private void QuickNoteBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_updatingNoteProgrammatically) return;
        var text = QuickNoteBox.Text.Trim();
        if (text == "点这里记一句待办防忘（回车保存）...") text = "";
        _petState.SetQuickNote(text);
    }

    private void QuickNoteBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            var text = QuickNoteBox.Text.Trim();
            if (text == "点这里记一句待办防忘（回车保存）...") text = "";
            _petState.SetQuickNote(text);
            Keyboard.ClearFocus();
            e.Handled = true;
            PlayQBounceRelease();
        }
    }

    private void ScaleDown_Click(object sender, RoutedEventArgs e) { ShowHoverToolbar(); AdjustScale(-0.10); }
    private void ScaleUp_Click(object sender, RoutedEventArgs e) { ShowHoverToolbar(); AdjustScale(+0.10); }
    private void OpenMenuBtn_Click(object sender, RoutedEventArgs e) { ShowHoverToolbar(); OpenWidgetContextMenu(); }

    private void AdjustScale(double delta)
    {
        _settings.Scale = Math.Round(Math.Clamp(_settings.Scale + delta, 0.55, 1.85), 2);
        ApplyVisualScaleAndFlip(animateFlip: false);
        Rect bounds = _settings.FollowAntigravity && !_lastTargetBounds.IsEmpty
            ? _lastTargetBounds
            : SystemParameters.WorkArea;
        PositionInsideContainer(bounds);
        if (!_settings.FollowAntigravity)
        {
            _settings.FreeScreenX = Left;
            _settings.FreeScreenY = Top;
        }
        ConfigManager.Save(_settings);
    }

    // Drag & Drop local PNG/GIF directly onto Jemmy for 1-second skin swap!
    private void Window_DragOver(object sender, System.Windows.DragEventArgs e)
    {
        if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
        {
            var files = e.Data.GetData(System.Windows.DataFormats.FileDrop) as string[];
            if (files != null && files.Any(IsSupportedImage))
            {
                e.Effects = System.Windows.DragDropEffects.Copy;
                e.Handled = true;
                return;
            }
        }
        e.Effects = System.Windows.DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, System.Windows.DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop)) return;
        var files = e.Data.GetData(System.Windows.DataFormats.FileDrop) as string[];
        var img = files?.FirstOrDefault(IsSupportedImage);
        if (string.IsNullOrEmpty(img)) return;

        ApplySingleCustomAvatar(img);
        PlayHopAnimation();
        SpawnCelebrationParticles();
        ShowStage(4);
        PetQuoteText.Text = $"换上新皮肤「{System.IO.Path.GetFileName(img)}」啦~ 好看吗喵？✨";
    }

    private static bool IsSupportedImage(string path)
    {
        var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
        return ext is ".png" or ".gif" or ".jpg" or ".jpeg" or ".webp" or ".bmp";
    }

    // =========================================================================
    //  RICH CONTEXT MENU & WINDOWS SYSTEM TRAY
    // =========================================================================

    private void OpenWidgetContextMenu()
    {
        _contextMenu = BuildContextMenu();
        _contextMenu.PlacementTarget = AvatarBox;
        _contextMenu.Opened += (_, _) => _isContextMenuOpen = true;
        _contextMenu.Closed += (_, _) => _isContextMenuOpen = false;
        _contextMenu.IsOpen = true;
    }

    private ContextMenu BuildContextMenu()
    {
        var cm = new ContextMenu();

        var pokeItem = new MenuItem { Header = "🐾 戳一下看捷咪在做什么" };
        pokeItem.Click += (_, _) => { PlayQBounceRelease(); OnPoke(); };
        cm.Items.Add(pokeItem);

        var ruaItem = new MenuItem { Header = "🖐 撸猫摸头 (Rua!)" };
        ruaItem.Click += (_, _) =>
        {
            var (leveledUp, lvInfo) = _petState.AddPet(2);
            PlayRuaPetAnimation(2800);
            _sound.Play(AppPaths.ResolveAssetPath(_settings.CustomPetSound, @"sounds\pet.wav"), _settings.SoundEnabled, _settings.SoundVolume);
            ShowMiniToast(leveledUp ? $"🎉 撸猫升到 Lv.{lvInfo.Level}「{lvInfo.Title}」啦！♥" : _quotes.NextRuaPet());
        };
        cm.Items.Add(ruaItem);

        var feedItem = new MenuItem { Header = "🐟 投喂电子小鱼干（+好感）" };
        feedItem.Click += (_, _) => FeedDriedFish();
        cm.Items.Add(feedItem);

        var statsItem = new MenuItem { Header = "📊 今日战绩 / 电脑负载 / 随手便签" };
        statsItem.Click += (_, _) => ShowStage(3);
        cm.Items.Add(statsItem);

        var focusAg = new MenuItem { Header = "↗ 唤起 Antigravity 窗口" };
        focusAg.Click += (_, _) => _windowTracker.FocusAntigravity();
        cm.Items.Add(focusAg);

        cm.Items.Add(new Separator());

        // Focus Timer & Water Reminder Submenu
        var timerMenu = new MenuItem { Header = "🍅 番茄专注钟 & 喝水护眼提醒" };
        foreach (var (lbl, min) in new[] { ("🍅 开启 25 分钟番茄专注", 25), ("🔥 开启 45 分钟深度工作", 45), ("☕ 开启 15 分钟小憩倒计时", 15), ("⏱️ 5 分钟快速测试", 5) })
        {
            var mi = new MenuItem { Header = lbl };
            mi.Click += (_, _) => StartPomodoro(min, min == 15 ? "小憩休息" : "番茄专注");
            timerMenu.Items.Add(mi);
        }
        if (_pomoEndUtc.HasValue || _pomoPausedRemaining.HasValue)
        {
            var cancelPomo = new MenuItem { Header = "⏹ 取消当前专注倒计时" };
            cancelPomo.Click += (_, _) => CancelPomodoro();
            timerMenu.Items.Add(cancelPomo);
        }
        timerMenu.Items.Add(new Separator());
        foreach (var (wLbl, wMin) in new[] { ("💧 关闭喝水提醒", 0), ("💧 每 30 分钟提醒喝水护眼", 30), ("💧 每 45 分钟提醒喝水护眼", 45), ("💧 每 60 分钟提醒喝水护眼", 60) })
        {
            var wi = new MenuItem { Header = wLbl, IsCheckable = true, IsChecked = _settings.WaterReminderMinutes == wMin };
            wi.Click += (_, _) =>
            {
                _settings.WaterReminderMinutes = wMin;
                ConfigManager.Save(_settings);
                ScheduleWaterReminder();
                ShowMiniToast(wMin > 0 ? $"💧 已开启每 {wMin} 分钟喝水护眼提醒喵！" : "💧 已关闭喝水提醒~");
            };
            timerMenu.Items.Add(wi);
        }
        cm.Items.Add(timerMenu);

        // Living Motions Submenu
        var motionMenu = new MenuItem { Header = "💃 小猫活力动作设置" };
        var walkToggle = new MenuItem { Header = "🐾 空闲时桌面底部自主小散步", IsCheckable = true, IsChecked = _settings.AutonomousWalkEnabled };
        walkToggle.Click += (_, _) =>
        {
            _settings.AutonomousWalkEnabled = !_settings.AutonomousWalkEnabled;
            if (!_settings.AutonomousWalkEnabled) StopAutonomousWalk();
            ConfigManager.Save(_settings);
        };
        motionMenu.Items.Add(walkToggle);

        var sleepyToggle = new MenuItem { Header = "💤 长时间空闲自动打瞌睡 (Zzz)", IsCheckable = true, IsChecked = _settings.SleepyEnabled };
        sleepyToggle.Click += (_, _) =>
        {
            _settings.SleepyEnabled = !_settings.SleepyEnabled;
            if (!_settings.SleepyEnabled) WakeFromSleep(false);
            ConfigManager.Save(_settings);
        };
        motionMenu.Items.Add(sleepyToggle);

        motionMenu.Items.Add(new Separator());
        var doHop = new MenuItem { Header = "✨ 表演：开心小跳步舞蹈" };
        doHop.Click += (_, _) => { WakeFromSleep(false); PlayJoyfulDanceAnimation(); };
        motionMenu.Items.Add(doHop);

        var doYawn = new MenuItem { Header = "🥱 表演：揉眼打哈欠" };
        doYawn.Click += (_, _) => { WakeFromSleep(false); PlaySpontaneousYawn(); };
        motionMenu.Items.Add(doYawn);

        var doWalkNow = new MenuItem { Header = "🚶 表演：真·小碎步溜达" };
        doWalkNow.Click += (_, _) =>
        {
            if (IsBusyWorking)
            {
                ShowMiniToast("捷咪正在帮老大干活呢，干完这波再去散步喵~ ⚡");
                return;
            }
            if (_settings.FollowAntigravity) SetFollowMode(false);
            WakeFromSleep(false);
            HideBubble();
            StartAutonomousWalk();
        };
        motionMenu.Items.Add(doWalkNow);

        var doSleepNow = new MenuItem { Header = "💤 表演：打哈欠抱尾巴打盹" };
        doSleepNow.Click += (_, _) =>
        {
            if (IsBusyWorking)
            {
                ShowMiniToast("捷咪正在帮老大干活呢，绝不偷懒打瞌睡喵！⚡");
                return;
            }
            HideBubble();
            EnterSleepyMode();
        };
        motionMenu.Items.Add(doSleepNow);
        cm.Items.Add(motionMenu);

        cm.Items.Add(new Separator());

        // Display & Position
        var globalMode = new MenuItem { Header = "桌面全局置顶（所有软件可见）", IsCheckable = true, IsChecked = !_settings.FollowAntigravity };
        globalMode.Click += (_, _) => SetFollowMode(false);
        cm.Items.Add(globalMode);

        var followMode = new MenuItem { Header = "仅跟随 Antigravity 窗口", IsCheckable = true, IsChecked = _settings.FollowAntigravity };
        followMode.Click += (_, _) => SetFollowMode(true);
        cm.Items.Add(followMode);

        var snapItem = new MenuItem { Header = "左右边缘吸附与镜像翻转", IsCheckable = true, IsChecked = _settings.SnapEnabled };
        snapItem.Click += (_, _) => { _settings.SnapEnabled = !_settings.SnapEnabled; ConfigManager.Save(_settings); };
        cm.Items.Add(snapItem);

        var hotkeyItem = new MenuItem { Header = "⚡ 全局老板键（Alt + J 一键隐身/现身）", IsCheckable = true, IsChecked = _settings.HotkeyEnabled };
        hotkeyItem.Click += (_, _) => { _settings.HotkeyEnabled = !_settings.HotkeyEnabled; ConfigManager.Save(_settings); UpdateBossKeyRegistration(); };
        cm.Items.Add(hotkeyItem);

        var hoverBtnItem = new MenuItem { Header = "悬停显示快捷按钮 (− / + / ⋮)", IsCheckable = true, IsChecked = _settings.ShowHoverControls };
        hoverBtnItem.Click += (_, _) =>
        {
            _settings.ShowHoverControls = !_settings.ShowHoverControls;
            if (!_settings.ShowHoverControls) HoverControls.Opacity = 0;
            ConfigManager.Save(_settings);
        };
        cm.Items.Add(hoverBtnItem);

        var scaleMenu = new MenuItem { Header = $"📏 缩放大小（当前 {(int)Math.Round(_settings.Scale * 100)}%）" };
        foreach (var (label, val) in new[] { ("75% 迷你", 0.75), ("90% 偏小", 0.90), ("100% 标准", 1.0), ("120% 偏大", 1.20), ("145% 大号", 1.45) })
        {
            var si = new MenuItem { Header = label, IsCheckable = true, IsChecked = Math.Abs(_settings.Scale - val) < 0.04 };
            si.Click += (_, _) =>
            {
                _settings.Scale = val;
                ApplyVisualScaleAndFlip(false);
                PositionInsideContainer(_settings.FollowAntigravity && !_lastTargetBounds.IsEmpty ? _lastTargetBounds : SystemParameters.WorkArea);
                if (!_settings.FollowAntigravity) { _settings.FreeScreenX = Left; _settings.FreeScreenY = Top; }
                ConfigManager.Save(_settings);
            };
            scaleMenu.Items.Add(si);
        }
        cm.Items.Add(scaleMenu);

        var resetPos = new MenuItem { Header = "↩️ 复位到右下角" };
        resetPos.Click += (_, _) => ResetPosition();
        cm.Items.Add(resetPos);

        cm.Items.Add(new Separator());

        // Custom Skins (all 6 slots!)
        var skinMenu = new MenuItem { Header = "🎨 更换立绘 / 皮肤（支持 PNG / GIF）" };
        foreach (var (label, slot) in new[]
        {
            ("导入单张图片/GIF（套用全部状态）...", "all"),
            ("替换「待机」立绘...", "idle"),
            ("替换「干活思考」立绘...", "working"),
            ("替换「摸头开心」立绘...", "happy"),
            ("替换「拎起拖拽」立绘...", "drag"),
            ("替换「犯困打盹」立绘...", "sleepy"),
            ("替换「连戳害羞」立绘...", "shy"),
        })
        {
            var item = new MenuItem { Header = label };
            item.Click += (_, _) => PickAvatarFile(slot);
            skinMenu.Items.Add(item);
        }
        skinMenu.Items.Add(new Separator());
        var skinReset = new MenuItem { Header = "✨ 恢复默认捷咪立绘" };
        skinReset.Click += (_, _) =>
        {
            _settings.CustomIdlePath = _settings.CustomWorkingPath = _settings.CustomHappyPath = "";
            _settings.CustomDragPath = _settings.CustomSleepyPath = _settings.CustomShyPath = "";
            ConfigManager.Save(_settings);
            _spritePlayer.ClearCache();
            RefreshSprite(forceReload: true);
        };
        skinMenu.Items.Add(skinReset);
        var openAssets = new MenuItem { Header = "📂 打开立绘素材目录" };
        openAssets.Click += (_, _) => OpenFolder(AppPaths.AvatarsDir);
        skinMenu.Items.Add(openAssets);
        cm.Items.Add(skinMenu);

        var editQuotes = new MenuItem { Header = "💬 自定义台词库（打开 quotes.json，保存即生效）" };
        editQuotes.Click += (_, _) =>
        {
            _quotes.EnsureFileAndLoad(force: true);
            try { Process.Start(new ProcessStartInfo("notepad.exe", _quotes.QuotesFilePath) { UseShellExecute = true }); } catch { }
        };
        cm.Items.Add(editQuotes);

        // Sound & Alert submenu
        var alertMenu = new MenuItem { Header = "🔔 提醒与音效设置" };
        var soundToggle = new MenuItem { Header = "开启音效", IsCheckable = true, IsChecked = _settings.SoundEnabled };
        soundToggle.Click += (_, _) => { _settings.SoundEnabled = !_settings.SoundEnabled; ConfigManager.Save(_settings); };
        alertMenu.Items.Add(soundToggle);

        var volMenu = new MenuItem { Header = $"音量（{(int)Math.Round(_settings.SoundVolume * 100)}%）" };
        foreach (var (vl, vv) in new[] { ("35% 轻柔", 0.35), ("60% 适中", 0.60), ("75% 推荐", 0.75), ("100% 响亮", 1.0) })
        {
            var vi = new MenuItem { Header = vl, IsCheckable = true, IsChecked = Math.Abs(_settings.SoundVolume - vv) < 0.05 };
            vi.Click += (_, _) =>
            {
                _settings.SoundVolume = vv;
                ConfigManager.Save(_settings);
                _sound.Play(AppPaths.ResolveAssetPath(_settings.CustomPokeSound, @"sounds\poke.wav"), true, vv);
            };
            volMenu.Items.Add(vi);
        }
        alertMenu.Items.Add(volMenu);

        var doneToggle = new MenuItem { Header = "后台活干完自动冒泡提醒", IsCheckable = true, IsChecked = _settings.DoneAlertEnabled };
        doneToggle.Click += (_, _) => { _settings.DoneAlertEnabled = !_settings.DoneAlertEnabled; ConfigManager.Save(_settings); };
        alertMenu.Items.Add(doneToggle);

        var autoCloseMenu = new MenuItem { Header = $"气泡自动收起（{(_settings.BubbleAutoCloseSeconds == 0 ? "手动" : $"{_settings.BubbleAutoCloseSeconds}秒")}）" };
        foreach (var (al, av) in new[] { ("8 秒", 8), ("18 秒（默认）", 18), ("35 秒", 35), ("不自动收起", 0) })
        {
            var ai = new MenuItem { Header = al, IsCheckable = true, IsChecked = _settings.BubbleAutoCloseSeconds == av };
            ai.Click += (_, _) => { _settings.BubbleAutoCloseSeconds = av; ConfigManager.Save(_settings); ResetBubbleAutoCloseTimer(); };
            autoCloseMenu.Items.Add(ai);
        }
        alertMenu.Items.Add(autoCloseMenu);
        cm.Items.Add(alertMenu);

        cm.Items.Add(new Separator());

        var autoStart = new MenuItem { Header = "🚀 开机自动启动", IsCheckable = true, IsChecked = ConfigManager.IsAutoStartEnabled() };
        autoStart.Click += (_, _) => ConfigManager.SetAutoStart(!ConfigManager.IsAutoStartEnabled());
        cm.Items.Add(autoStart);

        var exitItem = new MenuItem { Header = "❌ 退出捷咪小挂件" };
        exitItem.Click += (_, _) => System.Windows.Application.Current.Shutdown();
        cm.Items.Add(exitItem);

        return cm;
    }

    private void SetFollowMode(bool followAntigravity)
    {
        StopAutonomousWalk();
        _settings.FollowAntigravity = followAntigravity;
        ConfigManager.Save(_settings);

        if (followAntigravity)
        {
            TickWindowTracking();
        }
        else
        {
            _isHiddenByFollow = false;
            PositionInsideContainer(SystemParameters.WorkArea);
            _settings.FreeScreenX = Left;
            _settings.FreeScreenY = Top;
            ConfigManager.Save(_settings);
            Show();
            ForceReassertTopmost();
        }
    }

    private void ResetPosition()
    {
        StopAutonomousWalk();
        _isHiddenByBossKey = false;
        _settings.AnchorSide = "Right";
        _settings.OffsetFromEdgeX = 18.0;
        _settings.OffsetFromBottomY = 22.0;
        _settings.FreeScreenX = null;
        _settings.FreeScreenY = null;
        ApplyVisualScaleAndFlip(animateFlip: true);
        PositionInsideContainer(_settings.FollowAntigravity && !_lastTargetBounds.IsEmpty ? _lastTargetBounds : SystemParameters.WorkArea);
        if (!_settings.FollowAntigravity)
        {
            _settings.FreeScreenX = Left;
            _settings.FreeScreenY = Top;
        }
        Show();
        ForceReassertTopmost();
        ConfigManager.Save(_settings);
    }

    private void PickAvatarFile(string slot)
    {
        using var dlg = new Forms.OpenFileDialog
        {
            Title = "选择自定义角色图片或动图（支持 PNG / GIF / JPG / WebP）",
            Filter = "图片与动图 (*.png;*.gif;*.jpg;*.jpeg;*.webp)|*.png;*.gif;*.jpg;*.jpeg;*.webp|所有文件 (*.*)|*.*",
            InitialDirectory = Directory.Exists(AppPaths.AvatarsDir) ? AppPaths.AvatarsDir : "",
        };
        if (dlg.ShowDialog() != Forms.DialogResult.OK) return;

        if (slot == "all")
        {
            ApplySingleCustomAvatar(dlg.FileName);
            return;
        }

        switch (slot)
        {
            case "idle": _settings.CustomIdlePath = dlg.FileName; break;
            case "working": _settings.CustomWorkingPath = dlg.FileName; break;
            case "happy": _settings.CustomHappyPath = dlg.FileName; break;
            case "drag": _settings.CustomDragPath = dlg.FileName; break;
            case "sleepy": _settings.CustomSleepyPath = dlg.FileName; break;
            case "shy": _settings.CustomShyPath = dlg.FileName; break;
        }
        ConfigManager.Save(_settings);
        _spritePlayer.ClearCache();
        RefreshSprite(forceReload: true);
    }

    private void ApplySingleCustomAvatar(string path)
    {
        _settings.CustomIdlePath = path;
        _settings.CustomWorkingPath = path;
        _settings.CustomHappyPath = path;
        _settings.CustomDragPath = path;
        _settings.CustomSleepyPath = path;
        _settings.CustomShyPath = path;
        ConfigManager.Save(_settings);
        _spritePlayer.ClearCache();
        RefreshSprite(forceReload: true);
    }

    private static void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("explorer.exe", path) { UseShellExecute = true });
        }
        catch { }
    }

    private void InitTrayIcon()
    {
        try
        {
            var icoPath = System.IO.Path.Combine(AppPaths.AvatarsDir, "jemmy.ico");
            Icon icon = File.Exists(icoPath) ? new Icon(icoPath) : SystemIcons.Application;

            var trayMenu = new Forms.ContextMenuStrip();
            trayMenu.Items.Add("🐾 戳一下看捷咪在做什么", null, (_, _) => Dispatcher.Invoke(WakeFromSecondLaunch));
            trayMenu.Items.Add("🖐 撸猫摸头 (Rua!)", null, (_, _) => Dispatcher.Invoke(() =>
            {
                _petState.AddPet(2);
                PlayRuaPetAnimation(2800);
                _sound.Play(AppPaths.ResolveAssetPath(_settings.CustomPetSound, @"sounds\pet.wav"), _settings.SoundEnabled, _settings.SoundVolume);
            }));
            trayMenu.Items.Add("🐟 投喂电子小鱼干", null, (_, _) => Dispatcher.Invoke(FeedDriedFish));
            trayMenu.Items.Add("🍅 开启 25 分钟番茄专注", null, (_, _) => Dispatcher.Invoke(() => StartPomodoro(25, "番茄专注")));
            trayMenu.Items.Add("⚡ 隐身 / 现身 (Alt+J)", null, (_, _) => Dispatcher.Invoke(ToggleBossKeyVisibility));
            trayMenu.Items.Add("🔄 切换 全局置顶 / 仅跟随Antigravity", null, (_, _) => Dispatcher.Invoke(() => SetFollowMode(!_settings.FollowAntigravity)));
            trayMenu.Items.Add("↩️ 复位到右下角", null, (_, _) => Dispatcher.Invoke(ResetPosition));
            trayMenu.Items.Add(new Forms.ToolStripSeparator());
            trayMenu.Items.Add("❌ 退出捷咪小挂件", null, (_, _) => Dispatcher.Invoke(() => System.Windows.Application.Current.Shutdown()));

            _trayIcon = new Forms.NotifyIcon
            {
                Icon = icon,
                Text = "捷咪桌面小挂件 2.0 · 揉头撸猫 / Alt+J 老板键",
                Visible = true,
                ContextMenuStrip = trayMenu,
            };
            _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(WakeFromSecondLaunch);
        }
        catch { }
    }
}
