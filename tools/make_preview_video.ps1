<#
.SYNOPSIS
    一键生成 AI 审片专供动态小视频（保留完整动作与原声，体积降低 90%~95%）
.DESCRIPTION
    支持传入单个或多个视频文件、或包含视频的文件夹路径。
    在原视频同目录生成 "<原文件名>_preview.mp4"，不修改原片。
#>
param(
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$InputPaths
)

$ErrorActionPreference = "Stop"

# 1. 自动查找 ffmpeg
function Find-FFmpeg {
    $cmd = Get-Command ffmpeg -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $candidates = @(
        "D:\CosyVoice\.cache\bin\ffmpeg.exe",
        "C:\ffmpeg\bin\ffmpeg.exe",
        "D:\ffmpeg\bin\ffmpeg.exe"
    )
    foreach ($p in $candidates) {
        if (Test-Path $p) { return $p }
    }
    throw "未找到 ffmpeg.exe，请安装 ffmpeg 或将其加入系统 PATH。"
}

$ffmpeg = Find-FFmpeg
Write-Host "使用 FFmpeg: $ffmpeg" -ForegroundColor Cyan

if (-not $InputPaths -or $InputPaths.Count -eq 0) {
    Write-Host "用法: 直接将一个或多个视频文件（或文件夹）拖到 '拖入视频生成审片版.bat' 上即可。" -ForegroundColor Yellow
    exit 0
}

# 2. 收集待处理视频列表
$videoExts = @(".mp4", ".mov", ".mkv", ".avi", ".webm")
$files = New-Object System.Collections.Generic.List[System.IO.FileInfo]

foreach ($rawPath in $InputPaths) {
    $cleanPath = $rawPath.Trim('"')
    if (-not (Test-Path $cleanPath)) {
        Write-Host "[跳过] 路径不存在: $cleanPath" -ForegroundColor Yellow
        continue
    }
    $item = Get-Item $cleanPath
    if ($item.PSIsContainer) {
        Get-ChildItem -Path $item.FullName -File | ForEach-Object {
            if ($videoExts -contains $_.Extension.ToLower() -and $_.BaseName -notlike "*_preview") {
                $files.Add($_)
            }
        }
    } else {
        if ($videoExts -contains $item.Extension.ToLower() -and $item.BaseName -notlike "*_preview") {
            $files.Add($item)
        } else {
            Write-Host "[跳过] 非视频或已是审片版: $($item.Name)" -ForegroundColor DarkGray
        }
    }
}

if ($files.Count -eq 0) {
    Write-Host "没有找到需要转换的视频文件。" -ForegroundColor Yellow
    exit 0
}

# 3. 逐个压缩（短边480p、偶数宽高、15fps、H.264 CRF 28、保留64k音频）
$totalOrig = 0L
$totalNew  = 0L

foreach ($f in $files) {
    $outPath = Join-Path $f.DirectoryName ($f.BaseName + "_preview.mp4")
    Write-Host "`n正在转换: $($f.Name) ..." -ForegroundColor White

    # 智能缩放：横屏固定高480、竖屏固定宽480，保证宽高均为偶数
    $vf = "scale='if(gte(iw,ih),-2,min(480,iw))':'if(gte(iw,ih),min(480,ih),-2)'"

    $argsList = @(
        "-y",
        "-hide_banner",
        "-loglevel", "error",
        "-i", $f.FullName,
        "-vf", $vf,
        "-r", "15",
        "-c:v", "libx264",
        "-preset", "veryfast",
        "-crf", "28",
        "-pix_fmt", "yuv420p",
        "-c:a", "aac",
        "-b:a", "64k",
        "-ac", "1",
        "-movflags", "+faststart",
        $outPath
    )

    & $ffmpeg @argsList
    if ($LASTEXITCODE -eq 0 -and (Test-Path $outPath)) {
        $newInfo = Get-Item $outPath
        $origMB = [math]::Round($f.Length / 1MB, 2)
        $newKB  = [math]::Round($newInfo.Length / 1KB, 1)
        $newMB  = [math]::Round($newInfo.Length / 1MB, 2)
        $saved  = if ($f.Length -gt 0) { [math]::Round((1 - ($newInfo.Length / $f.Length)) * 100, 1) } else { 0 }

        $totalOrig += $f.Length
        $totalNew  += $newInfo.Length

        Write-Host ("  [完成] {0} MB -> {1} KB ({2} MB) | 节省流量 {3}%" -f $origMB, $newKB, $newMB, $saved) -ForegroundColor Green
        Write-Host ("  输出: {0}" -f $outPath) -ForegroundColor DarkGray
    } else {
        Write-Host "  [失败] 转换出错: $($f.Name)" -ForegroundColor Red
    }
}

if ($totalOrig -gt 0) {
    $sumOrigMB = [math]::Round($totalOrig / 1MB, 2)
    $sumNewMB  = [math]::Round($totalNew / 1MB, 2)
    $sumSaved  = [math]::Round((1 - ($totalNew / $totalOrig)) * 100, 1)
    Write-Host "`n==========================================" -ForegroundColor Cyan
    Write-Host ("全部完成！共 {0} 个视频：{1} MB -> {2} MB（累计省流 {3}%）" -f $files.Count, $sumOrigMB, $sumNewMB, $sumSaved) -ForegroundColor Green
    Write-Host "==========================================" -ForegroundColor Cyan
}
