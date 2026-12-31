<#
.SYNOPSIS
  自动将本机 Adobe After Effects / Premiere Pro 窗口从最小化恢复并置前显示，实现“施工直播视角”窗外可见。
.DESCRIPTION
  通过 Win32 ShowWindowAsync + Z-order 瞬间提层（TOPMOST -> NOTOPMOST），
  在 Windows 前台焦点锁限制下也能可靠把 AE/PR 画面浮现到桌面最前，同时不锁死置顶、不打断用户后续切窗。
.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File C:\Users\Amazon\.gemini\config\skills\ae-pr-auto-production\scripts\show_live_window.ps1 -App AE
.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File C:\Users\Amazon\.gemini\config\skills\ae-pr-auto-production\scripts\show_live_window.ps1 -App PR -Mode split-right
#>
param(
  [ValidateSet('AE', 'PR', 'Both')]
  [string]$App = 'AE',

  [ValidateSet('show', 'split-right', 'split-left', 'pin', 'unpin')]
  [string]$Mode = 'show'
)

$ErrorActionPreference = 'SilentlyContinue'

Add-Type -AssemblyName System.Windows.Forms | Out-Null
Add-Type @"
using System;
using System.Runtime.InteropServices;

public static class LiveWindowHelper {
  public static readonly IntPtr HWND_TOPMOST   = new IntPtr(-1);
  public static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
  public const uint SWP_NOSIZE     = 0x0001;
  public const uint SWP_NOMOVE     = 0x0002;
  public const uint SWP_NOACTIVATE = 0x0010;
  public const uint SWP_SHOWWINDOW = 0x0040;
  public const int  SW_SHOW        = 5;
  public const int  SW_RESTORE     = 9;

  [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll", SetLastError = true)]
  public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
  [DllImport("user32.dll", SetLastError = true)]
  public static extern bool MoveWindow(IntPtr hWnd, int X, int Y, int nWidth, int nHeight, bool bRepaint);
}
"@

function Show-TargetApp {
  param(
    [string]$Tag,
    [string[]]$ProcessNames,
    [string]$ActionMode
  )

  $proc = $null
  foreach ($name in $ProcessNames) {
    $candidates = Get-Process -Name $name -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne [IntPtr]::Zero }
    if ($candidates) {
      $proc = $candidates | Select-Object -First 1
      break
    }
  }

  if (-not $proc) {
    Write-Output "NOT_RUNNING|$Tag"
    return
  }

  $hWnd = $proc.MainWindowHandle
  $wasMin = [LiveWindowHelper]::IsIconic($hWnd)

  if ($wasMin) {
    [LiveWindowHelper]::ShowWindowAsync($hWnd, [LiveWindowHelper]::SW_RESTORE) | Out-Null
    Start-Sleep -Milliseconds 180
  } else {
    [LiveWindowHelper]::ShowWindowAsync($hWnd, [LiveWindowHelper]::SW_SHOW) | Out-Null
  }

  if ($ActionMode -eq 'split-right' -or $ActionMode -eq 'split-left') {
    $wa = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    $halfW = [int][Math]::Floor($wa.Width / 2)
    $x = if ($ActionMode -eq 'split-right') { $wa.Left + $halfW } else { $wa.Left }
    [LiveWindowHelper]::MoveWindow($hWnd, $x, $wa.Top, $halfW, $wa.Height, $true) | Out-Null
  }

  $flags = [LiveWindowHelper]::SWP_NOMOVE -bor [LiveWindowHelper]::SWP_NOSIZE -bor [LiveWindowHelper]::SWP_SHOWWINDOW

  switch ($ActionMode) {
    'pin' {
      [LiveWindowHelper]::SetWindowPos($hWnd, [LiveWindowHelper]::HWND_TOPMOST, 0, 0, 0, 0, $flags) | Out-Null
      [LiveWindowHelper]::SetForegroundWindow($hWnd) | Out-Null
    }
    'unpin' {
      [LiveWindowHelper]::SetWindowPos($hWnd, [LiveWindowHelper]::HWND_NOTOPMOST, 0, 0, 0, 0, $flags) | Out-Null
    }
    default {
      # 瞬间提层再解除置顶：绕过 Windows 前台锁让画面立刻浮到最前，且不锁死置顶
      [LiveWindowHelper]::SetWindowPos($hWnd, [LiveWindowHelper]::HWND_TOPMOST, 0, 0, 0, 0, $flags) | Out-Null
      [LiveWindowHelper]::SetWindowPos($hWnd, [LiveWindowHelper]::HWND_NOTOPMOST, 0, 0, 0, 0, $flags) | Out-Null
      [LiveWindowHelper]::SetForegroundWindow($hWnd) | Out-Null
    }
  }

  $proc.Refresh()
  $nowMin = [LiveWindowHelper]::IsIconic($hWnd)
  Write-Output "OK|$Tag|PID=$($proc.Id)|WasMinimized=$wasMin|NowMinimized=$nowMin|Mode=$ActionMode|Title=$($proc.MainWindowTitle)"
}

if ($App -eq 'AE' -or $App -eq 'Both') {
  Show-TargetApp -Tag 'AE' -ProcessNames @('AfterFX') -ActionMode $Mode
}
if ($App -eq 'PR' -or $App -eq 'Both') {
  Show-TargetApp -Tag 'PR' -ProcessNames @('Adobe Premiere Pro') -ActionMode $Mode
}
