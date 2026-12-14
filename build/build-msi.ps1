# 生成每用户 MSI：先做自包含发布，再把 artifacts\app-win-x64 打进安装包。
[CmdletBinding()]
param(
    [ValidateSet('Release')]
    [string] $Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$wxs = Join-Path $root 'installer\HalfLifeModelViewer.wxs'

if (-not (Test-Path $wxs)) {
    throw "未找到安装脚本 $wxs；MSI 工程由 WP10 提供。"
}

# WiX 的 dotnet 全局工具默认装在 %USERPROFILE%\.dotnet\tools，未加入 PATH 的机器上会找不到。
$wix = Get-Command wix -ErrorAction SilentlyContinue
if (-not $wix) {
    $toolPath = Join-Path $env:USERPROFILE '.dotnet\tools\wix.exe'
    if (Test-Path $toolPath) {
        $wix = Get-Item $toolPath
    }
}
if (-not $wix) {
    throw '未找到 WiX 命令行工具（wix）。执行 `dotnet tool install --global wix --version 5.*` 后重试（v7 需要接受 OSMF 协议）。'
}

$project = Join-Path $root 'src\HalfLifeModelViewer.GUI\HalfLifeModelViewer.GUI.csproj'
$version = (dotnet msbuild $project -getProperty:Version -p:Configuration=$Configuration).Trim()
if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($version)) {
    throw '无法读取版本号'
}

& (Join-Path $PSScriptRoot 'publish-portable.ps1') -Configuration $Configuration

$publishDir = Join-Path $root 'artifacts\app-win-x64'
$msiPath = Join-Path $root "artifacts\HalfLifeModelViewer-Next-$version-x64.msi"

# -arch x64 决定模板与默认目录；发布目录与许可文件通过 -d 变量传给安装脚本。
& $wix.Source build $wxs -arch x64 -o $msiPath `
    -d Version=$version `
    -d PublishDir=$publishDir `
    -d RepoRoot=$root
if ($LASTEXITCODE -ne 0) {
    throw "MSI 生成失败，退出码 $LASTEXITCODE"
}

Write-Host "已生成 $msiPath"
