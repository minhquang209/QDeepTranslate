param(
    [int]$Dpi = 300
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$exe = Join-Path $root 'dist\QDeepTranslate\QDeepTranslate.exe'
$outDir = Join-Path $root "dist\QC_${Dpi}dpi"

if (-not (Test-Path $exe)) {
    throw "Chưa có file $exe. Hãy chạy publish_portable.ps1 trước."
}

$p = Start-Process -FilePath $exe -ArgumentList '--render-qc', $outDir, '--dpi', $Dpi -Wait -PassThru
if ($p.ExitCode -ne 0) { exit $p.ExitCode }

Get-Content (Join-Path $outDir 'qc_manifest.txt')
Write-Host "QC screenshots saved to: $outDir" -ForegroundColor Green
