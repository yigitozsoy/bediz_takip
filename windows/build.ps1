<#
bediz — yerel derleme betiği (CI'daki .github/workflows/build.yml'in Windows işinin yerel karşılığı)
  1) Testler (APPDATA / LOCALAPPDATA geçici klasörde; gerçek ayarlara dokunmaz)
  2) dotnet publish (self-contained, ReadyToRun) → build\windows\win-<arch>\
  3) ffmpeg\ (kamera), Rainmeter\ (widget'lar) ve THIRD-PARTY-NOTICES.txt eklenir. CI bunları kaynaktan üretir;
     yerelde build\windows\parts\win-<arch>\ önbelleğinden, yoksa kurulu bediz'den (%LOCALAPPDATA%\Programs\bediz) alınır.
  4) Inno Setup → build\installer\bediz-setup-<sürüm>-windows-<arch>.exe (+ .sha256)
  5) Taşınabilir zip → build\installer\bediz-portable-<sürüm>-windows-<arch>.zip

Sürüm tek yerde: proje kökündeki project.yml → MARKETING_VERSION.

Kullanım (Windows PowerShell 5.1 ya da pwsh, depo kökünden ya da herhangi bir yerden):
  powershell -ExecutionPolicy Bypass -File windows\build.ps1 [-Arch x64|arm64] [-SkipTests] [-SkipInstaller] [-SkipPortable]
#>
param(
    [ValidateSet("x64", "arm64")]
    [string]$Arch = "x64",
    [switch]$SkipTests,
    [switch]$SkipInstaller,
    [switch]$SkipPortable
)
$ErrorActionPreference = "Stop"
$Windows = $PSScriptRoot
$Root = Split-Path -Parent $Windows
$Rid = "win-$Arch"

function Step($msg) { Write-Host "`n==> $msg" -ForegroundColor Cyan }

$Spec = Get-Content (Join-Path $Root "project.yml") -Raw
if ($Spec -notmatch '(?m)^\s*MARKETING_VERSION:\s*"?(\d+\.\d+(?:\.\d+)?)') { throw "project.yml'de MARKETING_VERSION yok" }
$Version = $Matches[1]
Write-Host "bediz $Version ($Rid)"

$Image = Join-Path $Root "build\windows\$Rid"
$Parts = Join-Path $Root "build\windows\parts\$Rid"
$Out = Join-Path $Root "build\installer"
$Installed = Join-Path $env:LOCALAPPDATA "Programs\bediz"
$Extras = @("ffmpeg", "Rainmeter", "THIRD-PARTY-NOTICES.txt")

if (-not $SkipTests) {
    Step "Testler"
    $saved = @{ APPDATA = $env:APPDATA; LOCALAPPDATA = $env:LOCALAPPDATA }
    $temp = Join-Path ([IO.Path]::GetTempPath()) ("bediz-test-" + [guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Force $temp | Out-Null
    try {
        $env:APPDATA = $temp; $env:LOCALAPPDATA = $temp
        Push-Location $Windows
        dotnet test --solution BambuBar.slnx
        if ($LASTEXITCODE -ne 0) { throw "testler başarısız ($LASTEXITCODE)" }
    }
    finally {
        Pop-Location
        $env:APPDATA = $saved.APPDATA; $env:LOCALAPPDATA = $saved.LOCALAPPDATA
        Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue
    }
}

Step "Ek parçalar önbelleğe alınıyor ($Parts)"
# Bir önceki derlemenin ffmpeg / Rainmeter'ı publish klasörü silinmeden önce saklanır.
New-Item -ItemType Directory -Force $Parts | Out-Null
foreach ($name in $Extras) {
    $cached = Join-Path $Parts $name
    if (Test-Path $cached) { continue }
    foreach ($from in @((Join-Path $Image $name), (Join-Path $Installed $name))) {
        if (Test-Path $from) {
            Copy-Item $from $cached -Recurse -Force
            Write-Host "  $name ← $from"
            break
        }
    }
}

Step "dotnet publish → $Image"
if (Test-Path $Image) { Remove-Item $Image -Recurse -Force }
Push-Location $Windows
try {
    dotnet publish src/BambuBar.Windows -c Release -r $Rid -o $Image
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish başarısız ($LASTEXITCODE)" }
}
finally { Pop-Location }

Step "ffmpeg, Rainmeter, lisans notları"
$missing = @()
foreach ($name in $Extras) {
    $cached = Join-Path $Parts $name
    if (Test-Path $cached) { Copy-Item $cached (Join-Path $Image $name) -Recurse -Force; Write-Host "  $name" }
    else { $missing += $name }
}
# Lisans notlarını yayımlanan paketlerden baştan üretmek PowerShell 7 ister (notices.ps1); varsa onu kullan.
if (Get-Command pwsh -ErrorAction SilentlyContinue) {
    & pwsh -NoProfile -File (Join-Path $Windows "installer\notices.ps1") -App $Image
    if ($LASTEXITCODE -eq 0) { $missing = $missing | Where-Object { $_ -ne "THIRD-PARTY-NOTICES.txt" } }
}
if ($missing) {
    Write-Warning ("Eksik: " + ($missing -join ", ") + ". Kamera (ffmpeg) / widget'lar (Rainmeter) bu pakette çalışmaz. " +
        "CI'ın 'ffmpeg-windows' çıktısını ya da kurulu bediz'in klasörlerini $Parts içine koyup yeniden derleyin.")
}
# Hata ayıklama sembolleri pakete girmez.
Get-ChildItem $Image -Filter *.pdb | Remove-Item -Force

New-Item -ItemType Directory -Force $Out | Out-Null

if (-not $SkipInstaller) {
    Step "Inno Setup"
    $iscc = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
    foreach ($candidate in @((Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe"),
                             (Join-Path ${env:ProgramFiles(x86)} "Inno Setup 6\ISCC.exe"),
                             (Join-Path $env:ProgramFiles "Inno Setup 6\ISCC.exe"))) {
        if (-not $iscc -and (Test-Path $candidate)) { $iscc = $candidate }
    }
    if (-not $iscc) { throw "ISCC.exe bulunamadı (Inno Setup 6 kurun: winget install JRSoftware.InnoSetup)" }
    & $iscc "/DAppVersion=$Version" "/DArch=$Arch" "/DSourceDir=$Image" "/DOutputDir=$Out" (Join-Path $Windows "installer\BambuBar.iss")
    if ($LASTEXITCODE -ne 0) { throw "ISCC başarısız ($LASTEXITCODE)" }
    $setup = Join-Path $Out "bediz-setup-$Version-windows-$Arch.exe"
    $hash = (Get-FileHash $setup -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $(Split-Path -Leaf $setup)" | Set-Content -Encoding ascii "$setup.sha256"
}

if (-not $SkipPortable) {
    Step "Taşınabilir zip"
    # Kurulumsuz: klasörü açıp bediz.exe'yi çalıştırmak yeter (ayarlar yine %APPDATA%\bediz'de).
    $zip = Join-Path $Out "bediz-portable-$Version-windows-$Arch.zip"
    if (Test-Path $zip) { Remove-Item $zip -Force }
    # Girdiler elle yazılır: Windows PowerShell 5.1'in ZipFile.CreateFromDirectory'si yollara "\" koyar, zip standardı "/" ister.
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    $base = (Resolve-Path $Image).Path.TrimEnd('\') + '\'
    $archive = [IO.Compression.ZipFile]::Open($zip, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in Get-ChildItem $Image -Recurse -File) {
            $entry = "bediz/" + $file.FullName.Substring($base.Length).Replace('\', '/')
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $file.FullName, $entry, [IO.Compression.CompressionLevel]::Optimal)
        }
    }
    finally { $archive.Dispose() }
}

Step "Bitti"
Get-ChildItem $Out -File | Where-Object { $_.Name -like "*$Version*" } |
    ForEach-Object { "{0,-48} {1,7:N1} MB" -f $_.Name, ($_.Length / 1MB) }
