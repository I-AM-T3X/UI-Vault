<#
.SYNOPSIS
    Signs UIVault.exe with a self-signed certificate that only YOUR PC trusts.

.DESCRIPTION
    Creates (or reuses) a personal code-signing certificate in your Windows user's
    certificate store, tells your PC to trust it, and signs UIVault.exe with it.

    What you get: Windows shows the exe as signed by you, and if anyone (or anything)
    changes the file afterwards, the signature breaks and Windows will show it as invalid.

    What you DON'T get: other PCs won't trust it, and it doesn't build SmartScreen
    reputation. It's for your own copy only.

    The certificate's private key is created as non-exportable, so it can't be copied
    off your PC. Run with -Remove to undo everything this script added.

.PARAMETER Path
    The exe to sign. Defaults to UIVault.exe next to this script.

.PARAMETER Name
    The name shown as the publisher. Defaults to your Windows user name.

.PARAMETER Remove
    Deletes the certificate from all the places this script put it.

.EXAMPLE
    .\Sign-UIVault.ps1
.EXAMPLE
    .\Sign-UIVault.ps1 -Name "Tex"
.EXAMPLE
    .\Sign-UIVault.ps1 -Remove
#>
[CmdletBinding()]
param(
    [string]$Path = (Join-Path $PSScriptRoot 'UIVault.exe'),
    [string]$Name = $env:USERNAME,
    [switch]$Remove
)

$ErrorActionPreference = 'Stop'
$marker = 'UI Vault self-signed'
$subject = "CN=$Name ($marker)"
$stores = 'Cert:\CurrentUser\My', 'Cert:\CurrentUser\Root', 'Cert:\CurrentUser\TrustedPublisher'

function Find-Certs {
    foreach ($s in $stores) {
        Get-ChildItem $s | Where-Object { $_.Subject -like "*($marker)*" }
    }
}

if ($Remove) {
    $found = @(Find-Certs)
    if ($found.Count -eq 0) { Write-Host 'Nothing to remove.'; return }
    foreach ($c in $found) {
        Write-Host "Removing $($c.Subject) from $($c.PSParentPath -replace '.*::','')"
        Remove-Item -Path $c.PSPath
    }
    Write-Host 'Done. Your exe keeps its signature, but this PC no longer trusts it.'
    return
}

if (-not (Test-Path $Path)) { throw "Can't find $Path. Put this script next to UIVault.exe or pass -Path." }
$Path = (Resolve-Path $Path).Path

# 1. Get or create the certificate (in your user's personal store, private key never leaves this PC).
$cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert |
    Where-Object { $_.Subject -eq $subject -and $_.NotAfter -gt (Get-Date) } |
    Sort-Object NotAfter -Descending | Select-Object -First 1

if (-not $cert) {
    Write-Host "Creating a code-signing certificate for '$Name'..."
    $cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject $subject `
        -CertStoreLocation Cert:\CurrentUser\My `
        -KeyAlgorithm RSA -KeyLength 3072 -HashAlgorithm SHA256 `
        -KeyExportPolicy NonExportable `
        -NotAfter (Get-Date).AddYears(5)
} else {
    Write-Host "Using your existing certificate ($($cert.Thumbprint))."
}

# 2. Trust it on this PC (current Windows user only). Windows will pop up a security
#    warning asking you to confirm the first time. Click Yes.
$tmp = Join-Path $env:TEMP 'uivault-selfsign.cer'
Export-Certificate -Cert $cert -FilePath $tmp | Out-Null
foreach ($store in 'Root', 'TrustedPublisher') {
    $already = Get-ChildItem "Cert:\CurrentUser\$store" | Where-Object Thumbprint -eq $cert.Thumbprint
    if (-not $already) {
        if ($store -eq 'Root') { Write-Host 'Windows will ask you to confirm trusting this certificate. Click Yes.' }
        Import-Certificate -FilePath $tmp -CertStoreLocation "Cert:\CurrentUser\$store" | Out-Null
    }
}
Remove-Item $tmp -ErrorAction SilentlyContinue

# 3. Sign. Try to add a timestamp so the signature stays valid after the certificate expires.
Unblock-File -Path $Path -ErrorAction SilentlyContinue
$sig = $null
try {
    $sig = Set-AuthenticodeSignature -FilePath $Path -Certificate $cert -HashAlgorithm SHA256 `
        -TimestampServer 'http://timestamp.digicert.com'
} catch {
    Write-Warning "Timestamp server unreachable, signing without a timestamp. ($($_.Exception.Message))"
}
if (-not $sig -or $sig.Status -ne 'Valid') {
    $sig = Set-AuthenticodeSignature -FilePath $Path -Certificate $cert -HashAlgorithm SHA256
}

$check = Get-AuthenticodeSignature -FilePath $Path
if ($check.Status -eq 'Valid') {
    Write-Host ''
    Write-Host "Signed: $Path" -ForegroundColor Green
    Write-Host "Publisher: $Name"
    Write-Host 'Right-click the exe > Properties > Digital Signatures to see it.'
} else {
    throw "Signing didn't work: $($check.Status) $($check.StatusMessage)"
}
