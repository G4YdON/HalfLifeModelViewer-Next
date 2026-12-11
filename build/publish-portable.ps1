# 生成发布目录与压缩包。两种形态：
#   SelfContained      —— 自包含 .NET 10 与 Windows App SDK，目标机不需要预装任何运行时。
#   FrameworkDependent —— 精简版（不带运行时）：不打包 .NET 10 与 Windows App SDK，
#                         目标机需要 .NET 10 Desktop Runtime 与 Windows App Runtime 2.7。
[CmdletBinding()]
param(
    [ValidateSet('Release', 'Debug')]
    [string] $Configuration = 'Release',

    [ValidateSet('SelfContained', 'FrameworkDependent')]
    [string] $Mode = 'SelfContained',

    # 额外生成 .7z（LZMA2 压缩，体积约为 ZIP 的 55–60%）。需要目标机已安装 7-Zip。
    [switch] $SevenZip
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src\HalfLifeModelViewer.GUI\HalfLifeModelViewer.GUI.csproj'
$artifactsDir = Join-Path $root 'artifacts'

if ($Mode -eq 'FrameworkDependent') {
    $outputDir = Join-Path $artifactsDir 'app-win-x64-lite'
    $archiveSuffix = 'lite'
    $publishArgs = @('--self-contained', 'false', '-p:WindowsAppSDKSelfContained=false')
}
else {
    $outputDir = Join-Path $artifactsDir 'app-win-x64'
    $archiveSuffix = 'portable'
    $publishArgs = @('--self-contained', 'true', '-p:WindowsAppSDKSelfContained=true')
}

$version = (dotnet msbuild $project -getProperty:Version -p:Configuration=$Configuration).Trim()
if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($version)) {
    throw '无法读取版本号'
}

if (Test-Path $outputDir) {
    Remove-Item $outputDir -Recurse -Force -Confirm:$false
}

# 裁剪保持关闭（WinUI 与 Vortice/COM 互操作不支持裁剪）；R2R 在工程里已关闭。
dotnet publish $project -c $Configuration -r win-x64 @publishArgs `
    -p:Platform=x64 -p:PublishTrimmed=false `
    -o $outputDir
if ($LASTEXITCODE -ne 0) {
    throw "发布失败，退出码 $LASTEXITCODE"
}

# 工程在 Release 下已声明 DebugType=none，发布目录本来就没有 PDB；这里保留一次清理作为兜底。
Get-ChildItem $outputDir -Filter *.pdb -Recurse | Remove-Item -Force -Confirm:$false

# 许可文件随发布包分发，满足 MIT 的“附带版权与许可声明”要求。
Copy-Item (Join-Path $root 'LICENSE') (Join-Path $outputDir 'LICENSE.txt') -Force

$archiveBase = Join-Path $artifactsDir "HalfLifeModelViewer-Next-$version-win-x64-$archiveSuffix"
$zipPath = "$archiveBase.zip"
if (Test-Path $zipPath) {
    Remove-Item $zipPath -Force -Confirm:$false
}
Compress-Archive -Path (Join-Path $outputDir '*') -DestinationPath $zipPath -CompressionLevel Optimal

Write-Host "已生成 $zipPath"

if ($SevenZip) {
    $sevenZipExe = Get-Command 7z -ErrorAction SilentlyContinue
    if (-not $sevenZipExe) {
        foreach ($candidate in @("$env:ProgramFiles\7-Zip\7z.exe", "${env:ProgramFiles(x86)}\7-Zip\7z.exe")) {
            if (Test-Path $candidate) { $sevenZipExe = Get-Item $candidate; break }
        }
    }
    if (-not $sevenZipExe) {
        throw '未找到 7z；安装 7-Zip 或去掉 -SevenZip 参数。'
    }

    $sevenZipPath = "$archiveBase.7z"
    if (Test-Path $sevenZipPath) {
        Remove-Item $sevenZipPath -Force -Confirm:$false
    }
    & $sevenZipExe.Source a -t7z -mx=9 -bd $sevenZipPath (Join-Path $outputDir '*') | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "7z 压缩失败，退出码 $LASTEXITCODE"
    }
    Write-Host "已生成 $sevenZipPath"
}
