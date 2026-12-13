param(
    [string]$Version = "",
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$csprojPath = Join-Path $repoRoot "src\GeminiPulse.App\GeminiPulse.App.csproj"
$issPath = Join-Path $PSScriptRoot "GeminiPulse.iss"
$publishDir = Join-Path $repoRoot "publish\win-x64"
$distDir = Join-Path $repoRoot "dist"

# Read version from .csproj if not explicitly provided
if ([string]::IsNullOrWhiteSpace($Version)) {
    [xml]$csproj = Get-Content $csprojPath
    $Version = ($csproj.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
    if ([string]::IsNullOrWhiteSpace($Version)) {
        $Version = "1.1.0"
    }
}

Write-Host "Building Gemini Pulse v$Version Windows Installer..." -ForegroundColor Cyan

# Locate dotnet
$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) {
    $candidate = Join-Path $env:ProgramFiles "dotnet\dotnet.exe"
    if (Test-Path $candidate) { $dotnet = $candidate }
}
if (-not $dotnet) {
    throw ".NET 10 SDK was not found. Install it with: winget install Microsoft.DotNet.SDK.10"
}

# Locate Inno Setup Compiler (ISCC.exe)
$iscc = (Get-Command iscc -ErrorAction SilentlyContinue).Source
if (-not $iscc) {
    $candidates = @(
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    )
    foreach ($c in $candidates) {
        if (Test-Path $c) {
            $iscc = $c
            break
        }
    }
}
if (-not $iscc) {
    throw "Inno Setup 6 (ISCC.exe) was not found. Install it with: winget install JRSoftware.InnoSetup"
}

# Clean previous publish output
if (Test-Path $publishDir) {
    Remove-Item -Path $publishDir -Recurse -Force
}

Write-Host "1/2 Publishing self-contained win-x64 build..." -ForegroundColor Yellow
& $dotnet publish $csprojPath `
    -c $Configuration `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=false `
    -p:Version=$Version `
    -o $publishDir

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

if (-not (Test-Path $distDir)) {
    New-Item -ItemType Directory -Path $distDir -Force | Out-Null
}

Write-Host "2/2 Compiling Inno Setup installer..." -ForegroundColor Yellow
& $iscc "/DMyAppVersion=$Version" "/DPublishDir=$publishDir" $issPath

if ($LASTEXITCODE -ne 0) {
    throw "ISCC failed with exit code $LASTEXITCODE"
}

$installerPath = Join-Path $distDir "GeminiPulse-Setup-$Version.exe"
if (-not (Test-Path $installerPath)) {
    throw "Expected installer not found at $installerPath"
}

$sizeMB = [Math]::Round((Get-Item $installerPath).Length / 1MB, 2)
Write-Host "Done! Installer created: $installerPath ($sizeMB MB)" -ForegroundColor Green
