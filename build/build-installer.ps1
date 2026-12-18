# 生成 Windows 安装程序：先做 Native AOT 发布，再用 Inno Setup 6.7+ 的 modern 向导
# 把 artifacts\app-win-x64 打包成 HalfLifeModelViewer-NextSetup-v<version>.exe。
[CmdletBinding()]
param(
    [ValidateSet('Release')]
    [string] $Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$iss = Join-Path $root 'installer\HalfLifeModelViewer.iss'

if (-not (Test-Path -LiteralPath $iss)) {
    throw "未找到安装脚本 $iss。"
}

# Inno Setup 默认安装在用户目录或 Program Files (x86)，不一定在 PATH 中。
$iscc = Get-Command iscc -ErrorAction SilentlyContinue
if (-not $iscc) {
    $candidates = @(
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe')
    )
    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path -LiteralPath $candidate)) {
            $iscc = Get-Item -LiteralPath $candidate
            break
        }
    }
}
if (-not $iscc) {
    throw '未找到 Inno Setup 6 编译器（ISCC.exe）。请安装 Inno Setup 6.7 或更高版本（https://jrsoftware.org/isdl.php），然后重试。'
}
$isccPath = if ($iscc -is [System.Management.Automation.CommandInfo]) { $iscc.Source } else { $iscc.FullName }

$project = Join-Path $root 'src\HalfLifeModelViewer.GUI\HalfLifeModelViewer.GUI.csproj'
$version = (dotnet msbuild $project -getProperty:Version -p:Configuration=$Configuration).Trim()
if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($version)) {
    throw '无法读取版本号'
}

& (Join-Path $PSScriptRoot 'publish-portable.ps1') -Configuration $Configuration
if ($LASTEXITCODE -ne 0) {
    throw "发布失败，退出码 $LASTEXITCODE"
}

$publishDir = Join-Path $root 'artifacts\app-win-x64'
$artifactsDir = Join-Path $root 'artifacts'
$setupPath = Join-Path $artifactsDir "HalfLifeModelViewer-NextSetup-v$version.exe"

# 脚本位于 installer\；源目录、许可与 logo 用相对脚本的路径，版本和输出目录由 /D 传入。
& $isccPath "/DMyAppVersion=$version" `
    "/DAppSourceDir=$publishDir" `
    "/DOutputDir=$artifactsDir" `
    $iss
if ($LASTEXITCODE -ne 0) {
    throw "Inno Setup 编译失败，退出码 $LASTEXITCODE"
}
if (-not (Test-Path -LiteralPath $setupPath)) {
    throw "未生成预期的安装程序 $setupPath"
}

Write-Host "已生成 $setupPath"
