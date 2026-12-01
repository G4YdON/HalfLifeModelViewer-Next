# 生成每用户 MSI。安装脚本由 WP10 提供。
[CmdletBinding()]
param(
    [string] $Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$wxs = Join-Path $root 'installer\HalfLifeModelViewer.wxs'

if (-not (Test-Path $wxs)) {
    throw "未找到安装脚本 $wxs；MSI 工程由 WP10 创建。"
}
if (-not (Get-Command wix -ErrorAction SilentlyContinue)) {
    throw '未找到 WiX 命令行工具（wix）。安装 WiX v4 或 v5 后重试。'
}

$project = Join-Path $root 'src\HalfLifeModelViewer-Next\HalfLifeModelViewer-Next.csproj'
$version = (dotnet msbuild $project -getProperty:Version -p:Configuration=$Configuration).Trim()

& (Join-Path $PSScriptRoot 'publish-portable.ps1') -Configuration $Configuration

$msiPath = Join-Path $root "artifacts\HalfLifeModelViewer-Next-$version-x64.msi"
wix build $wxs -o $msiPath
if ($LASTEXITCODE -ne 0) {
    throw "MSI 生成失败，退出码 $LASTEXITCODE"
}

Write-Host "已生成 $msiPath"
