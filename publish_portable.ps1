$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist = Join-Path $root 'dist\QDeepTranslate'
$exePath = Join-Path $dist 'QDeepTranslate.exe'

# Check if QDeepTranslate is currently running from dist
$wasRunning = $false
$running = Get-Process QDeepTranslate -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exePath }
if ($running) {
    $wasRunning = $true
    $running | Stop-Process -Force
    Start-Sleep -Milliseconds 400
}

# Backup user settings.json and glossary.xlsx if they exist
$backupDir = Join-Path ([System.IO.Path]::GetTempPath()) ("QDeepBackup_" + [System.Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force -Path $backupDir | Out-Null

foreach ($userFile in @('settings.json', 'glossary.xlsx', 'glossary.csv')) {
    $srcFile = Join-Path $dist $userFile
    if (Test-Path $srcFile) {
        Copy-Item $srcFile (Join-Path $backupDir $userFile) -Force
    }
}

try {
    if (Test-Path $dist) {
        Remove-Item $dist -Recurse -Force
    }

    dotnet publish (Join-Path $root 'src\QDeepTranslate\QDeepTranslate.csproj') `
        -c Release `
        -r win-x64 `
        --self-contained false `
        -p:PublishSingleFile=true `
        -o $dist

    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    Get-ChildItem $dist -Filter *.pdb -ErrorAction SilentlyContinue | Remove-Item -Force

    # Restore user settings & glossary
    foreach ($userFile in @('settings.json', 'glossary.xlsx', 'glossary.csv')) {
        $bakFile = Join-Path $backupDir $userFile
        if (Test-Path $bakFile) {
            Copy-Item $bakFile (Join-Path $dist $userFile) -Force
        }
    }
}
finally {
    Remove-Item $backupDir -Recurse -Force -ErrorAction SilentlyContinue
}

$readme = @"
QDeepTranslate v1.0 (Portable)
==============================
1. Chay file QDeepTranslate.exe (app nam gon duoi khay he thong / System Tray).
2. Phim tat mac dinh:
   - Ctrl + C + C : Dich nhanh doan van ban vua copy (hien Popup ngay canh con tro)
   - Boi den chuot: Hien icon kinh lup nho canh con tro -> bam de dich
   - Ctrl + Q     : Tu dong copy doan dang chon va dich nhanh
   - Ctrl+Shift+Q : Dich va thay the truc tiep vao van ban dang chon
   - Alt + Q      : Chup vung man hinh OCR (Win OCR EN/JA hoac AI Vision cho TV/CAD)
   - Alt + W      : Viet lai cau chuan van phong (4 che do + Diff + chon ngon ngu)
3. Co gian khung dich:
   - Keo vien phai / vien duoi / goc duoi-phai de co gian khung dich tu do (nho chieu rong).
   - Nhap dup thanh tieu de Popup de dat lai kich thuoc mac dinh.
4. Tu dien thuat ngu:
   - Mo file glossary.xlsx dat canh QDeepTranslate.exe de them thuat ngu (Source | Target | Note).
   - Co the vua mo Excel vua sua va bam Ctrl+S, app tu nap lai tuc thi.
5. Nguon dich:
   - Mac dinh dung Google/Bing mien phi khong can API Key.
   - Chuot phai icon duoi khay he thong -> Cai dat... de nhap Gemini / OpenAI API Key.
"@
Set-Content -Path (Join-Path $dist 'README_Portable.txt') -Value $readme -Encoding UTF8

# Run headless self-check to verify runtime & create starter files if missing
$proc = Start-Process -FilePath $exePath -ArgumentList '--self-check' -Wait -PassThru
if ($proc.ExitCode -ne 0) { exit $proc.ExitCode }
Remove-Item (Join-Path $dist '_self_check.log') -Force -ErrorAction SilentlyContinue

if ($wasRunning) {
    Start-Process -FilePath $exePath
    Write-Host "Relaunched QDeepTranslate.exe cleanly." -ForegroundColor Cyan
}

Write-Host "Portable package ready at: $dist" -ForegroundColor Green
