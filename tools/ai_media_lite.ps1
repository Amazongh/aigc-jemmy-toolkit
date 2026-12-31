#Requires -Version 5.1
<#
.SYNOPSIS
    AI 审片/看图专用极速无损减重工具（不修改原文件）
    将 20MB 级原画视频压至 ~1MB，将数 MB 级 4K PNG 压至 ~200KB，
    在完全不影响 AI 审片画质判断与工作效率的前提下，削减 85%~98% 上传流量。

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File d:\gemini\tools\ai_media_lite.ps1 -Path "D:\shot.mp4"
    powershell -ExecutionPolicy Bypass -File d:\gemini\tools\ai_media_lite.ps1 -Path "D:\shot.mp4" -Mode hd
    powershell -ExecutionPolicy Bypass -File d:\gemini\tools\ai_media_lite.ps1 -Path "D:\shot.mp4" -Mode sheet
#>
param(
    [Parameter(Mandatory = $true, ValueFromRemainingArguments = $true)]
    [string[]]$Path,

    [ValidateSet('standard', 'hd', 'sheet')]
    [string]$Mode = 'standard',

    [switch]$SameDir,

    [switch]$Force
)

$ErrorActionPreference = 'Stop'

function Resolve-FFmpeg {
    $candidates = @(
        'D:\CosyVoice\.cache\bin\ffmpeg.exe',
        'D:\jijidown\OrderEXE\ffmpeg.exe',
        'D:\oopz\oopz\ffmpeg.exe'
    )
    foreach ($c in $candidates) {
        if (Test-Path $c) { return $c }
    }
    $cmd = Get-Command ffmpeg -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    throw "未找到可用的 ffmpeg.exe，请检查安装路径。"
}

function Get-ShortHash([string]$text) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $bytes = $sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($text))
        return ([BitConverter]::ToString($bytes).Replace('-', '').Substring(0, 10)).ToLower()
    } finally {
        $sha.Dispose()
    }
}

function Get-VideoDurationSec([string]$ffmpegExe, [string]$filePath) {
    try {
        $psi = New-Object System.Diagnostics.ProcessStartInfo
        $psi.FileName = $ffmpegExe
        $psi.Arguments = "-hide_banner -i `"$filePath`""
        $psi.UseShellExecute = $false
        $psi.RedirectStandardError = $true
        $psi.RedirectStandardOutput = $true
        $psi.CreateNoWindow = $true
        $p = [System.Diagnostics.Process]::Start($psi)
        $stderr = $p.StandardError.ReadToEnd()
        $p.WaitForExit(5000) | Out-Null
        if ($stderr -match 'Duration:\s*(\d{2}):(\d{2}):(\d{2}(?:\.\d+)?)') {
            return ([int]$Matches[1] * 3600) + ([int]$Matches[2] * 60) + [double]$Matches[3]
        }
    } catch {}
    return 0
}

$ffmpeg = Resolve-FFmpeg
$cacheRoot = Join-Path $env:TEMP 'ai_media_lite'
if (-not (Test-Path $cacheRoot)) {
    New-Item -ItemType Directory -Path $cacheRoot -Force | Out-Null
}

# 自动清理超过 3 天的临时缓存文件，避免占用 C 盘
$expire = (Get-Date).AddDays(-3)
Get-ChildItem -Path $cacheRoot -File -ErrorAction SilentlyContinue |
    Where-Object { $_.LastWriteTime -lt $expire } |
    Remove-Item -Force -ErrorAction SilentlyContinue

$videoExts = @('.mp4', '.mov', '.mkv', '.webm', '.avi', '.m4v', '.flv')
$imageExts = @('.png', '.jpg', '.jpeg', '.webp', '.bmp', '.tif', '.tiff')
$audioExts = @('.wav', '.flac', '.aiff', '.aif', '.mp3', '.m4a', '.ogg', '.aac')

foreach ($rawInput in $Path) {
    if (-not (Test-Path -LiteralPath $rawInput)) {
        Write-Warning "路径不存在，已跳过: $rawInput"
        continue
    }

    $item = Get-Item -LiteralPath $rawInput
    if ($item.PSIsContainer) {
        Write-Warning "跳过文件夹（请传入具体文件路径）: $rawInput"
        continue
    }

    $ext = $item.Extension.ToLower()
    $origBytes = $item.Length
    $origMB = [math]::Round($origBytes / 1MB, 2)
    $baseName = [System.IO.Path]::GetFileNameWithoutExtension($item.Name)
    $sig = Get-ShortHash "$($item.FullName)|$origBytes|$($item.LastWriteTimeUtc.Ticks)|$Mode"

    if ($SameDir) {
        $outDir = Join-Path $item.DirectoryName 'AI省流审片版'
        if (-not (Test-Path $outDir)) { New-Item -ItemType Directory -Path $outDir -Force | Out-Null }
    } else {
        $outDir = $cacheRoot
    }

    # --- 1. 视频处理 ---
    if ($videoExts -contains $ext) {
        if ($Mode -ne 'sheet' -and -not $Force -and $origBytes -le 2MB) {
            Write-Output "PASS_ORIGINAL|$($item.FullName)|${origMB}MB|<=2MB无需压缩"
            continue
        }

        if ($Mode -eq 'sheet') {
            $outName = if ($SameDir) { "${baseName}_九宫格初筛.jpg" } else { "${baseName}_${sig}_sheet.jpg" }
            $outPath = Join-Path $outDir $outName
            if (-not $Force -and (Test-Path -LiteralPath $outPath)) {
                $newKB = [math]::Round((Get-Item -LiteralPath $outPath).Length / 1KB, 1)
                Write-Output "CACHED|$outPath|${origMB}MB->${newKB}KB"
                continue
            }
            # 均匀抽取最多 9 帧拼 3x3 接触表（宽约 1560px，清晰看全片节奏与穿帮）
            $sw = [System.Diagnostics.Stopwatch]::StartNew()
            $vf = "fps=1.5,scale='min(520,iw)':-2,tile=3x3:margin=4:padding=4:color=black"
            & $ffmpeg -hide_banner -loglevel error -y -i $item.FullName -frames:v 1 -vf $vf -q:v 4 $outPath
            if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $outPath)) {
                # 超短视频(<6s)回退按每 0.4s 抽帧，确保填满拼图
                $vfFallback = "fps=2.5,scale='min(520,iw)':-2,tile=3x3:margin=4:padding=4:color=black"
                & $ffmpeg -hide_banner -loglevel error -y -i $item.FullName -frames:v 1 -vf $vfFallback -q:v 4 $outPath
            }
            $sw.Stop()
            $newBytes = (Get-Item -LiteralPath $outPath).Length
            $savedPct = [math]::Round((1 - ($newBytes / [math]::Max(1, $origBytes))) * 100, 1)
            Write-Output "OK|$outPath|${origMB}MB->$([math]::Round($newBytes/1KB,1))KB|saved=${savedPct}%|time=$([math]::Round($sw.Elapsed.TotalSeconds,2))s"
            continue
        }

        $durSec = Get-VideoDurationSec -ffmpegExe $ffmpeg -filePath $item.FullName
        $tierTag = 'short'
        if ($Mode -eq 'hd') {
            $maxSide = 1280; $fps = 15; $crf = 24; $abitrate = '64k'; $tierTag = 'hd'
        } elseif ($durSec -gt 60) {
            # 长视频（>60s 参考片/样片）：模型默认按 1fps 采样，2fps 已达 2 倍冗余，人声 32k 清晰，再砍 80%+ 流量
            $maxSide = 640;  $fps = 2;  $crf = 30; $abitrate = '32k'; $tierTag = 'long2fps'
        } elseif ($durSec -gt 20) {
            # 中等视频（21~60s）：4fps 兼顾镜头节奏与体积控制
            $maxSide = 800;  $fps = 4;  $crf = 29; $abitrate = '40k'; $tierTag = 'mid4fps'
        } else {
            # 短视频（<=20s 抽卡分镜）：10fps 清晰检查流畅度与穿帮
            $maxSide = 960;  $fps = 10; $crf = 28; $abitrate = '48k'; $tierTag = 'short10fps'
        }

        $outName = if ($SameDir) { "${baseName}_AI审片_${Mode}.mp4" } else { "${baseName}_${sig}_${Mode}_${tierTag}.mp4" }
        $outPath = Join-Path $outDir $outName
        if (-not $Force -and (Test-Path -LiteralPath $outPath)) {
            $newMB = [math]::Round((Get-Item -LiteralPath $outPath).Length / 1MB, 2)
            Write-Output "CACHED|$outPath|${origMB}MB->${newMB}MB|tier=${tierTag}"
            continue
        }

        # 自动保持横/竖屏比例并强制宽高为 2 的倍数
        $vf = "fps=${fps},scale='if(gte(iw,ih),min(${maxSide},iw),-2)':'if(gte(iw,ih),-2,min(${maxSide},ih))':flags=lanczos,scale=trunc(iw/2)*2:trunc(ih/2)*2"

        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        & $ffmpeg -hide_banner -loglevel error -y -i $item.FullName `
            -vf $vf `
            -c:v libx264 -preset veryfast -crf $crf -pix_fmt yuv420p `
            -c:a aac -ac 1 -ar 24000 -b:a $abitrate `
            -movflags +faststart `
            $outPath
        $sw.Stop()

        if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $outPath)) {
            throw "视频转码失败: $($item.FullName)"
        }

        $newBytes = (Get-Item -LiteralPath $outPath).Length
        $newMB = [math]::Round($newBytes / 1MB, 2)
        $savedPct = [math]::Round((1 - ($newBytes / [math]::Max(1, $origBytes))) * 100, 1)
        Write-Output "OK|$outPath|${origMB}MB->${newMB}MB|saved=${savedPct}%|tier=${tierTag}|dur=$([math]::Round($durSec,1))s|time=$([math]::Round($sw.Elapsed.TotalSeconds,2))s"
    }
    # --- 2. 图片处理 ---
    elseif ($imageExts -contains $ext) {
        if (-not $Force -and $origBytes -le 450KB) {
            Write-Output "PASS_ORIGINAL|$($item.FullName)|$([math]::Round($origBytes/1KB,1))KB|<=450KB无需压缩"
            continue
        }

        $outName = if ($SameDir) { "${baseName}_AI看图_${Mode}.jpg" } else { "${baseName}_${sig}_${Mode}.jpg" }
        $outPath = Join-Path $outDir $outName
        if (-not $Force -and (Test-Path -LiteralPath $outPath)) {
            $newKB = [math]::Round((Get-Item -LiteralPath $outPath).Length / 1KB, 1)
            Write-Output "CACHED|$outPath|${origMB}MB->${newKB}KB"
            continue
        }

        $maxSide = if ($Mode -eq 'hd') { 2048 } else { 1600 }
        $qv = if ($Mode -eq 'hd') { 3 } else { 4 }
        $vf = "scale='if(gte(iw,ih),min(${maxSide},iw),-2)':'if(gte(iw,ih),-2,min(${maxSide},ih))':flags=lanczos"

        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        & $ffmpeg -hide_banner -loglevel error -y -i $item.FullName -frames:v 1 -vf $vf -q:v $qv $outPath
        $sw.Stop()

        if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $outPath)) {
            throw "图片压缩失败: $($item.FullName)"
        }

        $newBytes = (Get-Item -LiteralPath $outPath).Length
        $newKB = [math]::Round($newBytes / 1KB, 1)
        $savedPct = [math]::Round((1 - ($newBytes / [math]::Max(1, $origBytes))) * 100, 1)
        Write-Output "OK|$outPath|${origMB}MB->${newKB}KB|saved=${savedPct}%|time=$([math]::Round($sw.Elapsed.TotalSeconds,2))s"
    }
    # --- 3. 音频处理（WAV/FLAC 等大音频自动压成清晰单声道 48k MP3，省流 90%+）---
    elseif ($audioExts -contains $ext) {
        if (-not $Force -and $origBytes -le 300KB) {
            Write-Output "PASS_ORIGINAL|$($item.FullName)|$([math]::Round($origBytes/1KB,1))KB|<=300KB无需压缩"
            continue
        }

        $outName = if ($SameDir) { "${baseName}_AI听音_${Mode}.mp3" } else { "${baseName}_${sig}_${Mode}.mp3" }
        $outPath = Join-Path $outDir $outName
        if (-not $Force -and (Test-Path -LiteralPath $outPath)) {
            $newKB = [math]::Round((Get-Item -LiteralPath $outPath).Length / 1KB, 1)
            Write-Output "CACHED|$outPath|${origMB}MB->${newKB}KB"
            continue
        }

        $abitrate = if ($Mode -eq 'hd') { '96k' } else { '48k' }
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        & $ffmpeg -hide_banner -loglevel error -y -i $item.FullName -vn -ac 1 -ar 24000 -c:a libmp3lame -b:a $abitrate $outPath
        $sw.Stop()

        if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $outPath)) {
            throw "音频压缩失败: $($item.FullName)"
        }

        $newBytes = (Get-Item -LiteralPath $outPath).Length
        $newKB = [math]::Round($newBytes / 1KB, 1)
        $savedPct = [math]::Round((1 - ($newBytes / [math]::Max(1, $origBytes))) * 100, 1)
        Write-Output "OK|$outPath|${origMB}MB->${newKB}KB|saved=${savedPct}%|time=$([math]::Round($sw.Elapsed.TotalSeconds,2))s"
    }
    else {
        Write-Output "PASS_ORIGINAL|$($item.FullName)|${origMB}MB|非音视频/图片格式"
    }
}
