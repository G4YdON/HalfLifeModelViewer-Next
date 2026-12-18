# 生成 .NET AOT 发布目录与压缩包。Release 已启用 Native AOT、R2R 与裁剪；
# Windows App SDK 不随包携带，WinUI 使用目标机已安装的 Windows App Runtime 2.7。
[CmdletBinding()]
param(
    [ValidateSet('Release')]
    [string] $Configuration = 'Release',

    # 额外生成 .7z（LZMA2 压缩，体积约为 ZIP 的 55–60%）。需要目标机已安装 7-Zip。
    [switch] $SevenZip
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src\HalfLifeModelViewer.GUI\HalfLifeModelViewer.GUI.csproj'
$artifactsDir = Join-Path $root 'artifacts'

$outputDir = Join-Path $artifactsDir 'app-win-x64'
$archiveSuffix = 'portable'

$version = (dotnet msbuild $project -getProperty:Version -p:Configuration=$Configuration).Trim()
if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($version)) {
    throw '无法读取版本号'
}

if (Test-Path $outputDir) {
    Remove-Item $outputDir -Recurse -Force -Confirm:$false
}

# .NET AOT、Windows App SDK 框架依赖、裁剪与 R2R 都由工程文件的 Release 配置决定。
dotnet publish $project -c $Configuration -r win-x64 `
    -p:Platform=x64 `
    -o $outputDir
if ($LASTEXITCODE -ne 0) {
    throw "发布失败，退出码 $LASTEXITCODE"
}

# .mdl 缩略图 COM 组件由子模块构建，随应用一起发布；只有安装程序勾选关联任务时才注册。
& (Join-Path $PSScriptRoot 'build-thumbnail-provider.ps1') -Configuration $Configuration -OutputDir $outputDir
if ($LASTEXITCODE -ne 0) {
    throw "缩略图提供程序构建失败，退出码 $LASTEXITCODE"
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
