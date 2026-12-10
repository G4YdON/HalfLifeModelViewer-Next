<#
.SYNOPSIS
    测量 HalfLifeModelViewer-Next 的启动耗时。

.DESCRIPTION
    对每个样本：结束残留实例、清空探针日志、启动 exe，轮询主窗口句柄得到「窗口可见」时刻，
    再等探针写出最后一个阶段标记后结束进程，输出各样本数值与阶段表中位数。
    探针内置在程序里，由脚本设置 HLMV_STARTUP_LOG 环境变量开启。

.PARAMETER Exe
    要测量的 exe 路径（用 Release 发布目录里的产物）。

.PARAMETER File
    可选：启动时附带打开的模型路径。给出时以「首个模型帧」为结束点（scene-first-render）。

.PARAMETER Runs
    样本数，默认 7。结论以中位数为准，第一个样本常被文件缓存拖慢。

.PARAMETER Label
    输出标题，便于区分不同构建。
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Exe,
    [string[]] $File = @(),
    [int] $Runs = 7,
    [string] $Label = 'startup'
)

$ErrorActionPreference = 'Stop'

$exePath = (Resolve-Path -LiteralPath $Exe).Path
$processName = [System.IO.Path]::GetFileNameWithoutExtension($exePath)
$workingDirectory = Split-Path -Parent $exePath
$logPath = Join-Path ([System.IO.Path]::GetTempPath()) "hlmv-startup-$processName.log"

# 有模型时「启动完成」指模型第一帧渲染出来，否则指窗口第一帧。
$lastStage = if ($File.Count -gt 0) { 'scene-first-render' } else { 'first-frame' }

function Stop-Running {
    Get-Process -Name $processName -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 250
}

function Read-Probe {
    param([string] $Path)
    if (-not (Test-Path -LiteralPath $Path)) { return @() }
    $rows = @()
    foreach ($line in (Get-Content -LiteralPath $Path -ErrorAction SilentlyContinue)) {
        $parts = $line -split "`t"
        if ($parts.Count -lt 3) { continue }
        $rows += [pscustomobject]@{
            Stage = $parts[0]
            Elapsed = [double] $parts[1]
            Delta = [double] $parts[2]
        }
    }
    return $rows
}

$samples = @()

for ($i = 0; $i -lt $Runs; $i++) {
    Stop-Running
    Remove-Item -LiteralPath $logPath -Force -ErrorAction SilentlyContinue
    $env:HLMV_STARTUP_LOG = $logPath

    $startInfo = New-Object System.Diagnostics.ProcessStartInfo
    $startInfo.FileName = $exePath
    $startInfo.WorkingDirectory = $workingDirectory
    $startInfo.UseShellExecute = $false
    if ($File.Count -gt 0) {
        $startInfo.Arguments = ($File | ForEach-Object { '"' + $_ + '"' }) -join ' '
    }

    $process = [System.Diagnostics.Process]::Start($startInfo)
    $createdAt = $process.StartTime

    $visibleMs = $null
    $deadline = (Get-Date).AddSeconds(20)
    while ((Get-Date) -lt $deadline) {
        if ($process.HasExited) { break }
        $process.Refresh()
        if ($process.MainWindowHandle -ne 0) {
            $visibleMs = ((Get-Date) - $createdAt).TotalMilliseconds
            break
        }
        Start-Sleep -Milliseconds 4
    }

    # 等探针写出结束标记（最多 10 秒），再取整张阶段表。
    $probeDeadline = (Get-Date).AddSeconds(10)
    while ((Get-Date) -lt $probeDeadline) {
        if ((Test-Path -LiteralPath $logPath) -and (Select-String -LiteralPath $logPath -Pattern $lastStage -Quiet -ErrorAction SilentlyContinue)) {
            break
        }
        Start-Sleep -Milliseconds 20
    }
    Start-Sleep -Milliseconds 150

    $rows = Read-Probe -Path $logPath
    $last = ($rows | Where-Object { $_.Stage -eq $lastStage } | Select-Object -First 1)
    $phases = @{}
    foreach ($row in $rows) {
        if (-not $phases.ContainsKey($row.Stage)) { $phases[$row.Stage] = @() }
        $phases[$row.Stage] += $row.Elapsed
    }

    if (-not $process.HasExited) {
        Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
    }

    $samples += [pscustomobject]@{
        VisibleMs = $visibleMs
        ReadyMs = if ($last) { $last.Elapsed } else { $null }
        Phases = $phases
    }
    Write-Host ("样本 {0}: 可见 {1} ms, 完成 {2} ms" -f ($i + 1),
        $(if ($visibleMs) { [math]::Round($visibleMs, 1) } else { 'n/a' }),
        $(if ($last) { [math]::Round($last.Elapsed, 1) } else { 'n/a' }))
}

Remove-Item Env:HLMV_STARTUP_LOG -ErrorAction SilentlyContinue
Stop-Running

function Get-Median {
    param([double[]] $Values)
    if ($Values.Count -eq 0) { return $null }
    $sorted = @($Values | Sort-Object)
    $mid = [int] [math]::Floor($sorted.Count / 2)
    if ($sorted.Count % 2 -eq 1) { return $sorted[$mid] }
    return ($sorted[$mid - 1] + $sorted[$mid]) / 2
}

$visibleValues = @($samples | Where-Object { $_.VisibleMs } | ForEach-Object { $_.VisibleMs })
$readyValues = @($samples | Where-Object { $_.ReadyMs } | ForEach-Object { $_.ReadyMs })

Write-Host ""
Write-Host "== $Label =="
Write-Host ("窗口可见中位数   : {0} ms (min {1} / max {2})" -f [math]::Round((Get-Median $visibleValues), 1),
    [math]::Round(($visibleValues | Measure-Object -Minimum).Minimum, 1),
    [math]::Round(($visibleValues | Measure-Object -Maximum).Maximum, 1))
Write-Host ("完成($lastStage)中位数 : {0} ms (min {1} / max {2})" -f [math]::Round((Get-Median $readyValues), 1),
    [math]::Round(($readyValues | Measure-Object -Minimum).Minimum, 1),
    [math]::Round(($readyValues | Measure-Object -Maximum).Maximum, 1))

# 阶段表：每个阶段在所有样本上取中位数，按累计耗时排序。
$stageNames = @()
foreach ($sample in $samples) {
    foreach ($stage in $sample.Phases.Keys) {
        if ($stageNames -notcontains $stage) { $stageNames += $stage }
    }
}

$rows = @()
foreach ($stage in $stageNames) {
    $values = @()
    foreach ($sample in $samples) {
        if ($sample.Phases.ContainsKey($stage)) { $values += $sample.Phases[$stage] }
    }
    if ($values.Count -eq 0) { continue }
    $rows += [pscustomobject]@{
        Stage = $stage
        MedianMs = [math]::Round((Get-Median $values), 1)
        MaxMs = [math]::Round(($values | Measure-Object -Maximum).Maximum, 1)
        Samples = $values.Count
    }
}
$rows | Sort-Object MedianMs | Format-Table -AutoSize | Out-String -Width 200
