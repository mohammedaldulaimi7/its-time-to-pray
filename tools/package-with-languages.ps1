# Builds the Windows MSIX and puts the language folders back into it.
#
# Why this exists: the MSIX packaging targets skip satellite assemblies —
# IncludeSatelliteDllsProjectOutputGroup defaults to false in
# Microsoft.Windows.SDK.BuildTools.MSIX.Packaging.targets — so a package
# built straight from MSBuild ships without ar\, fr\, … and the app can
# never render Arabic no matter what language Settings holds.
#
# This script builds, unpacks the package msbuild produced, copies every
# culture folder from the build output, repacks, and re-signs it with the
# project's dev certificate.
#
#   .\tools\package-with-languages.ps1 -Version 56
#   .\tools\package-with-languages.ps1 -Version 57 -Configuration Release

param(
    [Parameter(Mandatory = $true)]
    [int]$Version,

    [string]$Configuration = "Debug"
)

$ErrorActionPreference = "Stop"

$root     = Split-Path $PSScriptRoot -Parent
$proj     = Join-Path $root "src\ItsTimeToPray.App\ItsTimeToPray.App.csproj"
$outDir   = Join-Path $root "src\ItsTimeToPray.App\bin\$Configuration\net10.0-windows10.0.19041.0\win-x64"
$art      = Join-Path $root "artifacts\msix"
$work     = Join-Path $art "_unpack$Version"
$makeappx = "C:\Program Files (x86)\Windows Kits\10\bin\10.0.26100.0\x64\makeappx.exe"
$signtool = "C:\Program Files (x86)\Windows Kits\10\bin\10.0.26100.0\x64\signtool.exe"
$thumb    = "67C20524BEE1A88FA3F236E5311AF385DC34A84A"

# --- build ---------------------------------------------------------------

& "D:\dev\dotnet\dotnet.exe" msbuild $proj -t:Rebuild `
    -p:Configuration=$Configuration `
    -p:TargetFramework=net10.0-windows10.0.19041.0 `
    -p:ApplicationVersion=$Version `
    -p:PackageVersion="2.0.0.$Version" `
    -p:GenerateAppxPackageOnBuild=true `
    -p:AppxPackageDir="$art\\" `
    -v:q -nologo
if ($LASTEXITCODE -ne 0) { throw "build failed (exit $LASTEXITCODE)" }

$built = Get-ChildItem $outDir -Filter "ItsTimeToPray.App_2.0.0.$Version*x64*.msix" |
    Where-Object { $_.Name -notlike "*scale-*" } |
    Select-Object -First 1
if (-not $built) { throw "no msix found in $outDir" }
Write-Host "built: $($built.Name)"

# --- put the language folders back in -----------------------------------

if (Test-Path $work) { Remove-Item $work -Recurse -Force }
& $makeappx unpack /p $built.FullName /d $work /o | Out-Null
if ($LASTEXITCODE -ne 0) { throw "unpack failed (exit $LASTEXITCODE)" }

# The block map is regenerated on pack, and the old signature would be wrong.
Remove-Item "$work\AppxSignature.p7x" -Force -ErrorAction SilentlyContinue
Remove-Item "$work\AppxBlockMap.xml"  -Force -ErrorAction SilentlyContinue

$added = 0
Get-ChildItem $outDir -Directory | ForEach-Object {
    $dlls = @(Get-ChildItem $_.FullName -Filter "*.resources.dll" -File -ErrorAction SilentlyContinue)
    if ($dlls.Count -eq 0) { return }

    $dest = Join-Path $work $_.Name
    if (-not (Test-Path $dest)) { New-Item -ItemType Directory -Path $dest | Out-Null }
    Copy-Item -Path (Join-Path $_.FullName '*') -Destination $dest -Recurse -Force
    $script:added += $dlls.Count
}
Write-Host "language files added: $added"
if ($added -eq 0) { throw "no satellite assemblies found in $outDir" }

$final = Join-Path $art $built.Name
if (Test-Path $final) { Remove-Item $final -Force }
& $makeappx pack /d $work /p $final /o | Out-Null
if ($LASTEXITCODE -ne 0) { throw "pack failed (exit $LASTEXITCODE)" }

& $signtool sign /sha1 $thumb /fd SHA256 $final | Out-Null
if ($LASTEXITCODE -ne 0) { throw "sign failed (exit $LASTEXITCODE)" }

# --- verify --------------------------------------------------------------

Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::OpenRead($final)
$hasAr = ($zip.Entries | Where-Object { $_.FullName -eq "ar/ItsTimeToPray.App.resources.dll" }).Count -gt 0
$count = $zip.Entries.Count
$zip.Dispose()
if (-not $hasAr) { throw "arabic resource missing from the package" }

Write-Host "OK: $final  (entries=$count, ar=True)"
Write-Output $final
