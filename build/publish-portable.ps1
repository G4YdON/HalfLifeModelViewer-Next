# 生成 Portable ZIP。发布目录自包含 .NET 与 Windows App SDK 运行时。
[CmdletBinding()]
param(
    [ValidateSet('Release', 'Debug')]
    [string] $Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src\HalfLifeModelViewer-Next\HalfLifeModelViewer-Next.csproj'
$outputDir = Join-Path $root 'artifacts\app-win-x64'
$artifactsDir = Join-Path $root 'artifacts'

$version = (dotnet msbuild $project -getProperty:Version -p:Configuration=$Configuration).Trim()
if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($version)) {
    throw '无法读取版本号'
}

if (Test-Path $outputDir) {
    Remove-Item $outputDir -Recurse -Force -Confirm:$false
}

dotnet publish $project -c $Configuration -r win-x64 --self-contained true `
    -p:Platform=x64 -p:WindowsAppSDKSelfContained=true -p:PublishTrimmed=false `
    -o $outputDir
if ($LASTEXITCODE -ne 0) {
    throw "发布失败，退出码 $LASTEXITCODE"
}

# 发布包不包含调试符号。
Get-ChildItem $outputDir -Filter *.pdb -Recurse | Remove-Item -Force -Confirm:$false

# 许可文件随发布包分发，满足 MIT 的“附带版权与许可声明”要求。
Copy-Item (Join-Path $root 'LICENSE') (Join-Path $outputDir 'LICENSE.txt') -Force

$zipPath = Join-Path $artifactsDir "HalfLifeModelViewer-Next-$version-win-x64-portable.zip"
if (Test-Path $zipPath) {
    Remove-Item $zipPath -Force -Confirm:$false
}
Compress-Archive -Path (Join-Path $outputDir '*') -DestinationPath $zipPath -CompressionLevel Optimal

Write-Host "已生成 $zipPath"
