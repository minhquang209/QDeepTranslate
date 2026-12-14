$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path

# 1. Read version from QDeepTranslate.csproj
$csprojPath = Join-Path $root 'src\QDeepTranslate\QDeepTranslate.csproj'
[xml]$csproj = Get-Content $csprojPath -Encoding UTF8
$version = ($csproj.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
if ([string]::IsNullOrWhiteSpace($version)) {
    throw "Could not read <Version> from $csprojPath"
}
Write-Host "Building QDeepTranslate Setup Installer v$version..." -ForegroundColor Cyan

# 2. Run unit tests
dotnet test (Join-Path $root 'QDeepTranslate.sln')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

# 3. Publish self-contained Standalone payload
& (Join-Path $root 'publish_selfcontained.ps1')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$standaloneExe = Join-Path $root 'dist\QDeepTranslate_Standalone\QDeepTranslate.exe'
$checkProc = Start-Process -FilePath $standaloneExe -ArgumentList '--self-check' -Wait -PassThru
if ($checkProc.ExitCode -ne 0) {
    throw "Standalone self-check failed with exit code $($checkProc.ExitCode)"
}

# 4. Locate Inno Setup Compiler (ISCC.exe)
$isccCandidates = @(
    'C:\Program Files (x86)\Inno Setup 6\ISCC.exe',
    'C:\Program Files\Inno Setup 6\ISCC.exe',
    (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe')
)
$iscc = $isccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) {
    throw "Inno Setup 6 (ISCC.exe) not found. Install via: winget install -e --id JRSoftware.InnoSetup"
}

# 5. Compile final Setup .exe into Release\
$releaseDir = Join-Path $root 'Release'
if (-not (Test-Path $releaseDir)) { New-Item -ItemType Directory -Path $releaseDir -Force | Out-Null }

$issPath = Join-Path $root 'installer\QDeepTranslate.iss'
& $iscc "/DAppVersion=$version" $issPath
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$setupExe = Join-Path $releaseDir "QDeepTranslate_Setup_v$version.exe"
$fi = Get-Item $setupExe
Write-Host ("Final Setup Installer ready: {0} ({1:0.2f} MB)" -f $fi.FullName, ($fi.Length / 1MB)) -ForegroundColor Green
