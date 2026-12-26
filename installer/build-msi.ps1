# 构建 MiniLauncher 的 MSI 安装包（WiX v5）
#
#   pwsh -File installer\build-msi.ps1
#   pwsh -File installer\build-msi.ps1 -OutDir Post
#
# 前置：dotnet tool install --global wix --version "5.*"
# 产物：MiniLauncher-1.3.0.msi（按用户安装，不需要管理员权限）

param(
    [string]$Version = "1.3.0",
    [string]$OutDir  = "",
    [string]$PublishDir = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if (-not $OutDir)     { $OutDir     = Join-Path $root "Post" }
if (-not $PublishDir) { $PublishDir = Join-Path $env:TEMP "mlmsi\src" }

$env:DOTNET_CLI_UI_LANGUAGE = "en"
$env:PATH = "$env:USERPROFILE\.dotnet\tools;$env:PATH"

Write-Host "== 发布单文件 exe"
dotnet publish (Join-Path $root "MiniLauncher\MiniLauncher.csproj") -c Release -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=None `
    -o $PublishDir --nologo

Write-Host "== 编译 MSI"
New-Item -ItemType Directory -Force $OutDir | Out-Null
$msi = Join-Path $OutDir "MiniLauncher-$Version.msi"
if (Test-Path $msi) { Remove-Item $msi -Force }

$ico = (Resolve-Path (Join-Path $root "MiniLauncher\Assets\app.ico")).Path

Push-Location $PSScriptRoot
try {
    wix build MiniLauncher.wxs -arch x64 `
        -d SrcDir="$PublishDir" `
        -d AppIcon="$ico" `
        -o $msi
} finally {
    Pop-Location
}

$f = Get-Item $msi
Write-Host ("== 完成：{0}  {1:N0} 字节" -f $f.FullName, $f.Length)
Write-Host ("   SHA256 {0}" -f (Get-FileHash $msi -Algorithm SHA256).Hash.ToLower())
