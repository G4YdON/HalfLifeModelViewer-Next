<#
.SYNOPSIS
    截取 HalfLifeModelViewer-Next 的窗口画面，用于人工核对启动后的界面。

.DESCRIPTION
    启动 exe，等主窗口出现并稳定后，用 PrintWindow（PW_RENDERFULLCONTENT）把窗口
    内容画到位图上存成 PNG，然后关闭进程。标题栏、侧栏选中项与信息面板都能一起看到。
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Exe,
    [string[]] $File = @(),
    [Parameter(Mandatory)] [string] $Out,
    [int] $SettleMilliseconds = 2500
)

$ErrorActionPreference = 'Stop'

$exePath = (Resolve-Path -LiteralPath $Exe).Path
$processName = [System.IO.Path]::GetFileNameWithoutExtension($exePath)

Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;

public static class WindowCaptureNative
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint flags);
}
"@

Get-Process -Name $processName -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

$startInfo = New-Object System.Diagnostics.ProcessStartInfo
$startInfo.FileName = $exePath
$startInfo.WorkingDirectory = Split-Path -Parent $exePath
$startInfo.UseShellExecute = $false
if ($File.Count -gt 0) {
    $startInfo.Arguments = ($File | ForEach-Object { '"' + $_ + '"' }) -join ' '
}

$process = [System.Diagnostics.Process]::Start($startInfo)
$deadline = (Get-Date).AddSeconds(20)
while ((Get-Date) -lt $deadline) {
    $process.Refresh()
    if ($process.MainWindowHandle -ne 0) { break }
    Start-Sleep -Milliseconds 20
}

if ($process.MainWindowHandle -eq 0) {
    throw '窗口没有出现'
}

Start-Sleep -Milliseconds $SettleMilliseconds
$process.Refresh()

$handle = $process.MainWindowHandle
$rect = New-Object WindowCaptureNative+RECT
[void][WindowCaptureNative]::GetWindowRect($handle, [ref] $rect)
$width = $rect.Right - $rect.Left
$height = $rect.Bottom - $rect.Top
if ($width -le 0 -or $height -le 0) {
    throw '窗口尺寸无效'
}

$bitmap = New-Object System.Drawing.Bitmap $width, $height
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
$hdc = $graphics.GetHdc()
# 2 = PW_RENDERFULLCONTENT：让 DWM 把窗口内容（含 XAML 合成结果）画进 DC。
[void][WindowCaptureNative]::PrintWindow($handle, $hdc, 2)
$graphics.ReleaseHdc($hdc)
$graphics.Dispose()

$outPath = [System.IO.Path]::GetFullPath($Out)
$bitmap.Save($outPath, [System.Drawing.Imaging.ImageFormat]::Png)
$bitmap.Dispose()

Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
Write-Host "已保存 $outPath ($width x $height)"
