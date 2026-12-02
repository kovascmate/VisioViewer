<#
.SYNOPSIS
    Elkészíti a terjeszthető kiadási csomagot: publish\VisioViewer-<verzió>-win-x64.zip

.DESCRIPTION
    - VisioViewer.exe (nézegető) és vsd2pdf.exe (parancssor) egyfájlos, self-contained
      változatban: a célgépen NEM kell .NET-et telepíteni;
    - mellé a hordozható LibreOffice (libreoffice\), a licencfájlok és egy rövid OLVASSEL.txt;
    - zip + SHA-256 ellenőrzőösszeg.
    Előfeltétel: tools\Get-PortableLibreOffice.ps1 már lefutott (van libreoffice\ mappa).

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\Build-Release.ps1
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\Build-Release.ps1 -FrameworkDependent
#>
[CmdletBinding()]
param(
    # Verziószám; ha üres, a src\Directory.Build.props <Version> értéke.
    [string]$Version,
    # Kisebb exe-k, de a célgépen kell a .NET 8 Desktop Runtime.
    [switch]$FrameworkDependent
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)

if (-not $Version) {
    $Version = ([xml](Get-Content (Join-Path $root 'src\Directory.Build.props') -Raw)).Project.PropertyGroup.Version
}
$name = "VisioViewer-$Version-win-x64"
$publishRoot = Join-Path $root 'publish'
$out = Join-Path $publishRoot $name
$zip = Join-Path $publishRoot "$name.zip"
$lo = Join-Path $root 'libreoffice'

if (-not (Test-Path (Join-Path $lo 'program\soffice.exe'))) {
    throw "Nincs hordozható LibreOffice ($lo). Előbb futtasd: tools\Get-PortableLibreOffice.ps1"
}

Write-Host "Kiadás készítése: $name" -ForegroundColor Cyan
foreach ($p in @($out, $zip, "$zip.sha256")) { if (Test-Path $p) { Remove-Item -Recurse -Force $p } }
New-Item -ItemType Directory -Force $out | Out-Null

$selfContained = -not $FrameworkDependent
$publishArgs = @(
    '-c', 'Release', '-r', 'win-x64', '-o', $out,
    "--self-contained", $selfContained.ToString().ToLower(),
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:DebugType=None',
    '-p:BundleLibreOffice=false'   # copied below with robocopy (faster)
)
if ($selfContained) { $publishArgs += '-p:EnableCompressionInSingleFile=true' }

foreach ($project in @('src\VisioViewer.App', 'src\VisioViewer.Cli')) {
    Write-Host "dotnet publish $project ..."
    & dotnet publish (Join-Path $root $project) @publishArgs | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish hiba: $project" }
}

Write-Host 'Hordozható LibreOffice másolása...'
& robocopy $lo (Join-Path $out 'libreoffice') /E /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "robocopy hiba (kód: $LASTEXITCODE)" }

foreach ($f in @('LICENSE', 'THIRD-PARTY-NOTICES.md', 'README.md')) {
    Copy-Item (Join-Path $root $f) $out
}

$runtimeNote = if ($selfContained) { 'Telepíteni semmit nem kell (a .NET és a LibreOffice is a csomagban van).' }
               else { 'Szükséges: .NET 8 Desktop Runtime – https://dotnet.microsoft.com/download/dotnet/8.0' }
@"
VisioViewer $Version – Visio rajzok (.vsd, .vsdx) megtekintése és PDF-be exportálása
=====================================================================================

$runtimeNote
A mappa bárhová másolható (pendrive is), de a tartalmát együtt kell tartani.

NÉZEGETŐ: VisioViewer.exe
  - Megnyitás: "Megnyitás..." gomb / Ctrl+O / fájl ráhúzása az ablakra
  - Minden Visio-oldal külön fülön az ablak alján; váltás: Ctrl+PgUp / Ctrl+PgDn
  - Nagyítás: Ctrl + egérgörgő; mozgatás: bal egérgombbal húzva
  - Exportálás PDF-be (az összes oldallal): Ctrl+S

PARANCSSOR: vsd2pdf.exe
  vsd2pdf "D:\Rajzok\rajz.vsd"              -> rajz.pdf a fájl mellé
  vsd2pdf "D:\Rajzok" -o "D:\PDF" -r        -> egész mappa, almappákkal
  vsd2pdf --help                            -> súgó

Az első megnyitás kb. 10 mp (a LibreOffice ekkor készíti el a beállításait), utána gyorsabb.

LICENC: nem üzleti célra szabadon használható; üzleti felhasználáshoz előzetes
engedély kell (GitHub Issue: https://github.com/kovascmate/VisioViewer/issues).
Részletek: LICENSE. A LibreOffice licence: THIRD-PARTY-NOTICES.md, libreoffice\LICENSE.html

Részletes leírás: README.md – https://github.com/kovascmate/VisioViewer
"@ | Out-File (Join-Path $out 'OLVASSEL.txt') -Encoding utf8

Write-Host 'Tömörítés (zip)...'
& "$env:SystemRoot\System32\tar.exe" -a -c -f $zip -C $publishRoot $name
if ($LASTEXITCODE -ne 0) { throw 'A zip készítése nem sikerült.' }

$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower()
"$hash  $name.zip" | Out-File "$zip.sha256" -Encoding ascii

$folderMb = [math]::Round(((Get-ChildItem $out -Recurse -File | Measure-Object Length -Sum).Sum / 1MB))
$zipMb = [math]::Round((Get-Item $zip).Length / 1MB)
Write-Host ''
Write-Host "Kész: $zip  ($zipMb MB, kibontva $folderMb MB)" -ForegroundColor Green
Write-Host "SHA-256: $hash"
