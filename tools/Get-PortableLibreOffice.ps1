<#
.SYNOPSIS
    Letölti a hivatalos LibreOffice-t és TELEPÍTÉS NÉLKÜL kicsomagolja egy mappába
    (alapértelmezés: <repo>\libreoffice), hogy a VisioViewer hordozható módon használja.

.DESCRIPTION
    A The Document Foundation hivatalos MSI csomagját tölti le, ellenőrzi a digitális aláírását,
    majd "adminisztratív telepítéssel" (msiexec /a) csak kibontja a fájlokat. A rendszerbe
    semmi nem települ, nincs registry bejegyzés és nem kell rendszergazdai jog.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\Get-PortableLibreOffice.ps1
.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\Get-PortableLibreOffice.ps1 -Version 25.8.3
#>
[CmdletBinding()]
param(
    # LibreOffice verzió (pl. 25.8.3). Ha üres, a legújabb "stable" verzió.
    [string]$Version,
    # Célmappa (ebben lesz a program\soffice.exe).
    [string]$Destination,
    # A letöltött MSI megtartása (újrafuttatáskor nem kell újra letölteni).
    [switch]$KeepDownload,
    # Ne törölje a konvertáláshoz felesleges részeket (szótárak, nyelvi fájlok) – kb. 1,5 GB marad.
    [switch]$Full,
    # Nem tölt le semmit, csak egy már kibontott példányt alakít hordozhatóvá / karcsúsít.
    [switch]$OptimizeOnly
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'   # PowerShell 5.1-ben enélkül nagyon lassú a letöltés
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

if (-not $Destination) { $Destination = Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) '..\libreoffice' }
$Destination = [IO.Path]::GetFullPath($Destination)
$baseUrl = 'https://download.documentfoundation.org/libreoffice/stable/'

function Get-FolderSizeMb([string]$Path) {
    [math]::Round(((Get-ChildItem $Path -Recurse -File | Measure-Object Length -Sum).Sum / 1MB))
}

# Turns an "msiexec /a" image into a self-contained portable copy.
function Optimize-PortableLibreOffice([string]$Root, [bool]$Trim) {
    $program = Join-Path $Root 'program'

    # 1) Visual C++ runtime: normally installed into Windows\System32 by the MSI.
    #    App-local copy next to soffice.exe so it starts on machines without the VC++ redist.
    $vc = Join-Path $Root 'System64'
    if (Test-Path $vc) {
        Get-ChildItem $vc -File -Filter *.dll | ForEach-Object {
            $target = Join-Path $program $_.Name
            if (-not (Test-Path $target)) { Copy-Item $_.FullName $target }
        }
    }

    # 2) Fonts: normally installed into Windows\Fonts. LibreOffice also loads share\fonts\truetype.
    $fonts = Join-Path $Root 'Fonts'
    if (Test-Path $fonts) {
        $fontTarget = Join-Path $Root 'share\fonts\truetype'
        New-Item -ItemType Directory -Force $fontTarget | Out-Null
        Get-ChildItem $fonts -File | Move-Item -Destination $fontTarget -Force
    }

    # 3) Leftovers of the administrative install that are not needed.
    foreach ($item in @('System', 'System64', 'Fonts', 'readmes', 'help')) {
        $path = Join-Path $Root $item
        if (Test-Path $path) { Remove-Item -Recurse -Force $path }
    }
    Get-ChildItem $Root -File -Filter *.msi | Remove-Item -Force

    if ($Trim) {
        # Spell-check dictionaries and Java based extensions: not used for conversion.
        $ext = Join-Path $Root 'share\extensions'
        if (Test-Path $ext) { Get-ChildItem $ext -Directory | Remove-Item -Recurse -Force }

        # UI translations: keep the shared resources, Hungarian and English.
        $res = Join-Path $program 'resource'
        if (Test-Path $res) {
            Get-ChildItem $res -Directory |
                Where-Object { $_.Name -notin @('common', 'hu', 'en_GB') } |
                Remove-Item -Recurse -Force
        }
    }
}

if ($OptimizeOnly) {
    if (-not (Test-Path (Join-Path $Destination 'program\soffice.exe'))) { throw "Nincs LibreOffice itt: $Destination" }
    Optimize-PortableLibreOffice $Destination (-not $Full)
    Write-Host "Kész: $Destination  ($(Get-FolderSizeMb $Destination) MB)" -ForegroundColor Green
    return
}

if (-not $Version) {
    Write-Host 'Legújabb stabil verzió keresése...'
    $html = (Invoke-WebRequest $baseUrl -UseBasicParsing).Content
    $Version = [regex]::Matches($html, 'href="(\d+\.\d+\.\d+)/"') |
        ForEach-Object { $_.Groups[1].Value } |
        Sort-Object { [version]$_ } |
        Select-Object -Last 1
    if (-not $Version) { throw "Nem sikerült megállapítani a legújabb verziót ($baseUrl)." }
}
Write-Host "LibreOffice verzió: $Version"

# Work folder on the same drive as the destination so the final Move-Item is a cheap rename.
$work = Join-Path (Split-Path $Destination -Parent) '.libreoffice-download'
New-Item -ItemType Directory -Force $work | Out-Null

$msiName = "LibreOffice_${Version}_Win_x86-64.msi"
$msi = Join-Path $work $msiName
if (-not (Test-Path $msi)) {
    $url = "$baseUrl$Version/win/x86_64/$msiName"
    Write-Host "Letöltés: $url  (~350 MB, eltarthat egy ideig)"
    Invoke-WebRequest $url -OutFile "$msi.part" -UseBasicParsing
    Move-Item "$msi.part" $msi -Force
}

Write-Host 'Digitális aláírás ellenőrzése...'
$sig = Get-AuthenticodeSignature $msi
if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch 'Document Foundation') {
    Remove-Item $msi -Force
    throw "Az MSI aláírása érvénytelen vagy nem a The Document Foundation-től származik ($($sig.Status): $($sig.SignerCertificate.Subject))."
}

$extract = Join-Path $work 'extract'
if (Test-Path $extract) { Remove-Item -Recurse -Force $extract }

Write-Host 'Kicsomagolás (telepítés nélkül)...'
$log = Join-Path $work 'msiexec.log'
$p = Start-Process msiexec.exe -Wait -PassThru -ArgumentList @(
    '/a', "`"$msi`"", '/qn', "TARGETDIR=`"$extract`"", '/l*', "`"$log`"")
if ($p.ExitCode -ne 0) { throw "Az msiexec hibával állt le (kód: $($p.ExitCode)). Napló: $log" }

$soffice = Get-ChildItem $extract -Recurse -Filter soffice.exe | Where-Object { $_.Directory.Name -eq 'program' } | Select-Object -First 1
if (-not $soffice) { throw "A kicsomagolt fájlok között nincs program\soffice.exe ($extract)." }
$loRoot = $soffice.Directory.Parent.FullName

if (Test-Path $Destination) {
    Write-Host "Régi példány törlése: $Destination"
    Remove-Item -Recurse -Force $Destination
}
Move-Item $loRoot $Destination

Write-Host 'Hordozhatóvá alakítás (VC++ futtatókörnyezet, betűtípusok, karcsúsítás)...'
Optimize-PortableLibreOffice $Destination (-not $Full)

if (Test-Path $extract) { Remove-Item -Recurse -Force $extract }
if (-not $KeepDownload) { Remove-Item -Recurse -Force $work }

Write-Host ''
Write-Host "Kész: $Destination\program\soffice.exe  ($(Get-FolderSizeMb $Destination) MB)" -ForegroundColor Green
