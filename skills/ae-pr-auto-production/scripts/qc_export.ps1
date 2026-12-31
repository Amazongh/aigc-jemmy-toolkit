#Requires -Version 5.1
<#
.SYNOPSIS
    成片交付一键体检脚本（分辨率 / 帧率 / 时长 / EBU R128 响度与峰值校验 + 低流量抽帧接触表）
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File qc_export.ps1 -Path "D:\export\final.mp4" -Grid 3x3
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$Path,

    [ValidateSet('3x3', '4x4', '5x5')]
    [string]$Grid = '3x3',

    [string]$OutSheet
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $Path)) {
    throw "目标视频不存在: $Path"
}

$ffCandidates = @(
    'D:\CosyVoice\.cache\bin\ffmpeg.exe',
    'D:\MovedFromC\Dot-dsh\bili-whale\bin\ffmpeg.exe',
    'D:\jijidown\OrderEXE\ffmpeg.exe',
    'D:\oopz\oopz\ffmpeg.exe'
)
$ff = $ffCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $ff) {
    $cmd = Get-Command ffmpeg -ErrorAction SilentlyContinue
    if ($cmd) { $ff = $cmd.Source } else { throw "未找到可用的 ffmpeg.exe" }
}

$item = Get-Item -LiteralPath $Path
$sizeMB = [math]::Round($item.Length / 1MB, 2)

# 1. 探测基础音视频流 + EBU R128 响度与峰值（PowerShell 5.1 下 ffmpeg 正常日志输出到 stderr，需临时切 Continue）
$prevEap = $ErrorActionPreference
$ErrorActionPreference = 'Continue'
$rawLog = (& $ff -hide_banner -i $item.FullName -af "ebur128,volumedetect" -f null NUL 2>&1 | ForEach-Object { "$_" }) -join "`n"
$ErrorActionPreference = $prevEap

$durStr = if ($rawLog -match 'Duration:\s*(\d+):(\d+):(\d+\.\d+)') {
    $durSec = [int]$Matches[1] * 3600 + [int]$Matches[2] * 60 + [double]$Matches[3]
    "{0} ({1:N2}s)" -f "$($Matches[1]):$($Matches[2]):$($Matches[3])", $durSec
} else {
    $durSec = 10.0
    "?"
}

$videoLine = ($rawLog -split "`n" | Where-Object { $_ -match 'Stream #\d+:\d+.*Video:' } | Select-Object -First 1)
$audioLine = ($rawLog -split "`n" | Where-Object { $_ -match 'Stream #\d+:\d+.*Audio:' } | Select-Object -First 1)

$summaryPart = if ($rawLog.Contains('Summary:')) { $rawLog.Substring($rawLog.LastIndexOf('Summary:')) } else { $rawLog }
$lufs = if ($summaryPart -match 'I:\s*([-\d.]+)\s*LUFS') { [double]$Matches[1] } else { $null }
$maxDb = if ($rawLog -match 'max_volume:\s*([-\d.]+)\s*dB') { [double]$Matches[1] } else { $null }
$meanDb = if ($rawLog -match 'mean_volume:\s*([-\d.]+)\s*dB') { [double]$Matches[1] } else { $null }

# 2. 生成全时长均匀抽帧接触表（供 AI 低流量终审）
$dims = $Grid -split 'x'
$cols = [int]$dims[0]
$rows = [int]$dims[1]
$totalFrames = $cols * $rows
$fpsVal = [math]::Max(0.05, [math]::Round($totalFrames / [math]::Max(1.0, $durSec), 4))
$tileW = if ($cols -ge 5) { 280 } elseif ($cols -eq 4) { 420 } else { 480 }

if (-not $OutSheet) {
    $outDir = Join-Path $env:TEMP 'ai_media_lite'
    New-Item -ItemType Directory -Force -Path $outDir | Out-Null
    $OutSheet = Join-Path $outDir ("{0}_qc_{1}.jpg" -f $item.BaseName, $Grid)
}

$prevEap2 = $ErrorActionPreference
$ErrorActionPreference = 'Continue'
& $ff -hide_banner -loglevel error -y -i $item.FullName `
    -vf "fps=$fpsVal,scale=${tileW}:-2,tile=${Grid}:padding=4:color=black" `
    -frames:v 1 -q:v 4 $OutSheet 2>&1 | Out-Null
$ErrorActionPreference = $prevEap2

$sheetKB = if (Test-Path -LiteralPath $OutSheet) { [math]::Round((Get-Item -LiteralPath $OutSheet).Length / 1KB, 1) } else { 0 }

$lufsVerdict = if ($null -eq $lufs) { 'NO_AUDIO' } elseif ($lufs -ge -15.0 -and $lufs -le -13.0) { 'PASS' } else { 'WARN_CHECK_LEVEL' }
$peakVerdict = if ($null -eq $maxDb) { 'NO_AUDIO' } elseif ($maxDb -le -0.5) { 'PASS' } else { 'WARN_CLIPPING_RISK' }

Write-Output "=== EXPORT QC REPORT ==="
Write-Output ("File     : {0} ({1} MB)" -f $item.FullName, $sizeMB)
Write-Output ("Duration : {0}" -f $durStr)
Write-Output ("Video    : {0}" -f ($(if ($videoLine) { $videoLine.Trim() } else { 'NONE' })))
Write-Output ("Audio    : {0}" -f ($(if ($audioLine) { $audioLine.Trim() } else { 'NONE' })))
Write-Output ("Loudness : I={0} LUFS [{1}] | mean={2} dB | max={3} dB [{4}]" -f $lufs, $lufsVerdict, $meanDb, $maxDb, $peakVerdict)
Write-Output ("QC_SHEET | {0} | {1} KB | grid={2}" -f $OutSheet, $sheetKB, $Grid)
