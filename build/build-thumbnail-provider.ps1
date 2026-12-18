# 构建子模块中的 GoldSrcModelThumbnailProvider（原生 x64 COM 缩略图提供程序）。
# 发布脚本会在打包前调用它，并把生成的 DLL 放进应用发布目录。
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Release',

    # 可选：构建完成后把 GoldSrcModelThumbnailProvider64.dll 复制到此目录。
    [string] $OutputDir
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$providerRoot = Join-Path $root 'third_party\GoldSrcModelThumbnailProvider'
$providerSolution = Join-Path $providerRoot 'GoldSrcModelThumbnailProvider.sln'
$dllName = 'GoldSrcModelThumbnailProvider64.dll'

if (-not (Test-Path -LiteralPath $providerSolution)) {
    throw '未找到 GoldSrcModelThumbnailProvider 子模块。请先在仓库根目录运行：git submodule update --init --recursive'
}

# 先定位带 C++ x64 编译工具的 Visual Studio 实例及其 MSBuild，不依赖开发者命令行环境。
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
if (-not (Test-Path -LiteralPath $vswhere)) {
    throw '未找到 vswhere.exe。请安装 Visual Studio 2022 或更高版本，并勾选「使用 C++ 的桌面开发」工作负载。'
}
$vsInstall = @(& $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath)
if ($LASTEXITCODE -ne 0 -or $vsInstall.Count -eq 0 -or [string]::IsNullOrWhiteSpace($vsInstall[0])) {
    throw '未找到带 C++ x64 工具的 Visual Studio。请安装「使用 C++ 的桌面开发」工作负载后重试。'
}
$vsInstall = $vsInstall[0].Trim()

$msbuildCandidates = @(
    (Join-Path $vsInstall 'MSBuild\Current\Bin\amd64\MSBuild.exe'),
    (Join-Path $vsInstall 'MSBuild\Current\Bin\MSBuild.exe')
)
$msbuild = $msbuildCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $msbuild) {
    throw "在 $vsInstall 中未找到 MSBuild.exe。"
}

# 上游工程固定为 v143；VS 2026 只提供 v145，此时显式重定向工具集（VC-LTL 会自动退回系统 CRT）。
$availableToolsets = @(
    Get-ChildItem (Join-Path $vsInstall 'MSBuild\Microsoft\VC') -Directory -ErrorAction SilentlyContinue |
        ForEach-Object { Join-Path $_.FullName 'Platforms\x64\PlatformToolsets' } |
        Where-Object { Test-Path -LiteralPath $_ } |
        ForEach-Object { Get-ChildItem $_ -Directory } |
        Select-Object -ExpandProperty Name -Unique
)
$toolset = @('v143', 'v145') | Where-Object { $_ -in $availableToolsets } | Select-Object -First 1
if (-not $toolset) {
    throw '未找到兼容的 x64 C++ 平台工具集（需要 v143 或 v145）。请修复 Visual Studio 的「使用 C++ 的桌面开发」工作负载。'
}

# 上游是 packages.config 原生项目，需由 NuGet CLI 还原 VC-LTL / YY-Thunks 等构建依赖。
$nuget = Get-Command nuget.exe -ErrorAction SilentlyContinue
$nugetPath = if ($nuget) { $nuget.Source } else { $null }
if (-not $nugetPath) {
    $nugetVersion = '8.0.1'
    $nugetSha256 = '9D5477E6945035F9200391F20E42446590F8EAB173A0FEF5DD34C00E6F2E67B7'
    # 放在用户缓存目录而不是仓库内：NuGet CLI 从解决方案目录下的可执行文件运行时无法取得其配置锁。
    $nugetPath = Join-Path $env:LOCALAPPDATA 'HalfLifeModelViewer-Next\build-tools\nuget.exe'
    $needsDownload = $true
    if (Test-Path -LiteralPath $nugetPath) {
        $needsDownload = (Get-FileHash -LiteralPath $nugetPath -Algorithm SHA256).Hash -ne $nugetSha256
    }
    if ($needsDownload) {
        New-Item -ItemType Directory -Path (Split-Path -Parent $nugetPath) -Force | Out-Null
        $download = "$nugetPath.download"
        $ProgressPreference = 'SilentlyContinue'
        Invoke-WebRequest -Uri "https://dist.nuget.org/win-x86-commandline/v$nugetVersion/nuget.exe" -OutFile $download
        if ((Get-FileHash -LiteralPath $download -Algorithm SHA256).Hash -ne $nugetSha256) {
            Remove-Item -LiteralPath $download -Force
            throw '下载的 nuget.exe 校验值不匹配。'
        }
        Move-Item -LiteralPath $download -Destination $nugetPath -Force
    }
}

$packagesDir = Join-Path $providerRoot 'packages'
& $nugetPath restore $providerSolution -PackagesDirectory $packagesDir `
    -Source 'https://api.nuget.org/v3/index.json' -NonInteractive -Verbosity quiet
if ($LASTEXITCODE -ne 0) {
    throw "还原 GoldSrcModelThumbnailProvider 的原生依赖失败，退出码 $LASTEXITCODE"
}

& $msbuild $providerSolution /t:Build `
    "/p:Configuration=$Configuration" /p:Platform=x64 "/p:PlatformToolset=$toolset" `
    /m /nologo /v:minimal
if ($LASTEXITCODE -ne 0) {
    throw "GoldSrcModelThumbnailProvider 构建失败，退出码 $LASTEXITCODE"
}

$builtDll = Join-Path $providerRoot "x64\$Configuration\$dllName"
if (-not (Test-Path -LiteralPath $builtDll)) {
    throw "原生构建未生成预期的 $builtDll"
}

if ($OutputDir) {
    $destinationDir = if ([System.IO.Path]::IsPathRooted($OutputDir)) { $OutputDir } else { Join-Path $root $OutputDir }
    New-Item -ItemType Directory -Path $destinationDir -Force | Out-Null
    $destination = Join-Path $destinationDir $dllName
    Copy-Item -LiteralPath $builtDll -Destination $destination -Force
    Write-Host "已复制缩略图提供程序到 $destination"
}
else {
    Write-Host "已生成 $builtDll"
}
