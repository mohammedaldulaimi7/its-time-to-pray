# Scaffolds the standard MAUI template into src/ItsTimeToPray.App WITHOUT
# touching the files that were written by hand (App, AppShell, MauiProgram,
# pages, services, resources).
#
# Run AFTER 'dotnet workload install maui-android maui-windows' succeeds.
param(
    [string]$Dotnet  = 'D:\dev\dotnet\dotnet.exe',
    [string]$AppDir  = 'D:\dev\its_time_to_pray\src\ItsTimeToPray.App'
)

$ErrorActionPreference = 'Stop'

# Shell processes inherit the old environment: set everything explicitly.
$env:NUGET_PACKAGES        = 'D:\dev\nuget\packages'
$env:NUGET_HTTP_CACHE_PATH = 'D:\dev\nuget\http-cache'
$env:DOTNET_CLI_HOME       = 'D:\dev\.dotnet-cli-home'
$env:DOTNET_ROOT           = 'D:\dev\dotnet'
New-Item -ItemType Directory -Force -Path 'D:\dev\temp' | Out-Null
$env:TEMP = 'D:\dev\temp'
$env:TMP  = 'D:\dev\temp'

$work = 'D:\dev\temp\maui-template'
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
New-Item -ItemType Directory -Force -Path $work | Out-Null

# --- Generate the template --------------------------------------------------
# The template's implicit restore may fail on a flaky network - that does not
# matter here: we only need the generated files (restore happens at build).
$logPath = Join-Path $work 'new.log'
cmd /c "`"$Dotnet`" new maui -n ItsTimeToPray.App -o `"$work`" --force > `"$logPath`" 2>&1"
if (-not (Test-Path (Join-Path $work 'ItsTimeToPray.App.csproj'))) {
    Get-Content $logPath -ErrorAction SilentlyContinue | Write-Output
    throw 'dotnet new maui did not produce the project file.'
}

# --- Copy everything except the hand-written files ---------------------------
$exclude = @(
    'App.xaml', 'App.xaml.cs',
    'AppShell.xaml', 'AppShell.xaml.cs',
    'MauiProgram.cs',
    'new.log'
)

$copied = 0
Get-ChildItem $work -Recurse -File | ForEach-Object {
    $rel  = $_.FullName.Substring($work.Length + 1)
    $name = Split-Path $rel -Leaf
    # Only the ROOT-LEVEL files are hand-written; nested ones (e.g.
    # Platforms\Windows\App.xaml) must come from the template.
    $isRoot = $rel -notmatch '[\\/]'
    if ($isRoot -and $exclude -contains $name) { return }   # keep the hand-written version

    $dest = Join-Path $AppDir $rel
    $destDir = Split-Path $dest -Parent
    if (-not (Test-Path $destDir)) {
        New-Item -ItemType Directory -Force -Path $destDir | Out-Null
    }
    Copy-Item $_.FullName $dest -Force
    $script:copied++
}

Write-Output "Scaffolded $copied template files into $AppDir"
Write-Output 'Hand-written files preserved: App / AppShell / MauiProgram'
Write-Output ''
Write-Output 'Resulting project tree:'
Get-ChildItem $AppDir -Recurse -File |
    ForEach-Object { $_.FullName.Substring($AppDir.Length + 1) }
