#requires -Version 5.1
<#
.SYNOPSIS
Installs the Wino Mail fork signing certificate (if present) and sideloads the app via App Installer so automatic updates from GitHub Releases stay enabled.
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host 'Requesting administrator privileges to trust the signing certificate...'
    $argsList = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"")
    Start-Process -FilePath 'powershell.exe' -Verb RunAs -ArgumentList $argsList
    exit 0
}

$certPath = Join-Path $PSScriptRoot 'WinoMail-Fork.cer'
if (Test-Path -LiteralPath $certPath -PathType Leaf) {
    $cert = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($certPath)
    $existing = Get-Item -LiteralPath "Cert:\LocalMachine\TrustedPeople\$($cert.Thumbprint)" -ErrorAction SilentlyContinue
    if ($null -eq $existing) {
        Write-Host "Importing signing certificate $($cert.Thumbprint) into LocalMachine\TrustedPeople..."
        Import-Certificate -FilePath $certPath -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople' | Out-Null
    }
    else {
        Write-Host "Signing certificate $($cert.Thumbprint) is already trusted."
    }
}
else {
    Write-Warning "Certificate file not found at $certPath. Continuing assuming the package certificate is already trusted."
}

$appInstallerPath = Join-Path $PSScriptRoot 'WinoMail.appinstaller'
if (Test-Path -LiteralPath $appInstallerPath -PathType Leaf) {
    Write-Host "Installing Wino Mail with auto-updates from $appInstallerPath..."
    Add-AppxPackage -AppInstallerFile -Path $appInstallerPath -ForceTargetApplicationShutdown
    Write-Host 'Installation complete. Future updates will be checked automatically from GitHub Releases.' -ForegroundColor Green
    exit 0
}

$msix = Get-ChildItem -LiteralPath $PSScriptRoot -Filter 'WinoMail-*-x64.msix' -File | Select-Object -First 1
if ($null -eq $msix) {
    throw "Neither WinoMail.appinstaller nor a WinoMail-*-x64.msix package was found in $PSScriptRoot."
}

Write-Host "Installing $($msix.FullName)..."
Add-AppxPackage -Path $msix.FullName -ForceApplicationShutdown
Write-Host 'Installation complete.' -ForegroundColor Green
