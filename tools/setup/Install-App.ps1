# Installs the Its Time to Pray MSIX package for the current user.
#
# The setup ships the signed package itself rather than a loose build:
# the app needs package identity because Windows toast audio only
# accepts ms-appx:/// sources (verified 2026-11-20 by probing NTFS
# access times - file paths are never opened, so an unpackaged copy
# could never sound the adhan).
#
# Exit code 0 = installed/current, non-zero = deployment failed
# (powershell.exe -File reports a terminating error as exit code 1).
param(
    [Parameter(Mandatory = $true)][string]$Msix,
    [Parameter(Mandatory = $true)][string]$Dependency,
    [Parameter(Mandatory = $true)][string]$Cert,
    [Parameter(Mandatory = $true)][string]$Version,
    [Parameter(Mandatory = $true)][string]$PackageName
)

$ErrorActionPreference = 'Stop'

# 1. Trust the signing certificate for this user - the first run on a
#    new PC needs it; an already-trusted certificate is left alone.
if (Test-Path $Cert) {
    $thumb = (Get-PfxCertificate -FilePath $Cert).Thumbprint
    if (-not (Test-Path "Cert:\CurrentUser\TrustedPeople\$thumb")) {
        Import-Certificate -FilePath $Cert -CertStoreLocation Cert:\CurrentUser\TrustedPeople | Out-Null
    }
}

# 2. Already at the requested version: nothing to do, so re-running
#    the setup can never fail with a deployment error.
$have = Get-AppxPackage -Name $PackageName
if ($have -and $have.Version -eq $Version) { exit 0 }

# 3. Install or update, bringing the Windows App Runtime along on
#    machines that do not have it yet; -ForceUpdateFromAnyVersion
#    allows an older setup to reinstall over a newer package.
$args = @{ Path = $Msix }
if ($Dependency -and (Test-Path $Dependency)) { $args.DependencyPath = $Dependency }
if ($have) { $args.ForceUpdateFromAnyVersion = $true }

Add-AppxPackage @args
exit 0
