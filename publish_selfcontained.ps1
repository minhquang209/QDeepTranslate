$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist = Join-Path $root 'dist\QDeepTranslate_Standalone'

if (Test-Path $dist) {
    Remove-Item $dist -Recurse -Force
}

dotnet publish (Join-Path $root 'src\QDeepTranslate\QDeepTranslate.csproj') `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=false `
    -p:PublishReadyToRun=true `
    -o $dist

if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Get-ChildItem $dist -Filter *.pdb -ErrorAction SilentlyContinue | Remove-Item -Force
Write-Host "Self-contained standalone package ready at: $dist" -ForegroundColor Green
