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

.PARAMETER NoPause
    Don't wait for Enter after an error (for when another script is running this one).

.EXAMPLE
    .\Sign-UIVault.ps1
.EXAMPLE
    .\Sign-UIVault.ps1 -Name "Tex"
.EXAMPLE
    .\Sign-UIVault.ps1 -Remove
#>
[CmdletBinding()]
param(
    [string]$Path,
    [string]$Name = $env:USERNAME,
    [switch]$Remove,
    [switch]$NoPause   # used by "Build UI Vault.cmd", which has its own pause
)

$ErrorActionPreference = 'Stop'
$logDir = $PSScriptRoot
if (-not $logDir) { $logDir = Split-Path -Parent $MyInvocation.MyCommand.Path }
$logFile = Join-Path $logDir 'Sign-UIVault-log.txt'

try {
    $marker = 'UI Vault self-signed'
    # Keep the name to characters a certificate subject can't misread (commas, = and quotes would break it).
    $Name = ($Name -replace '[^\w \-\.]', '').Trim()
    if (-not $Name) { $Name = 'UI Vault user' }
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

    if (-not $Path) {
        # $PSScriptRoot is empty inside param() defaults on Windows PowerShell 5.1, so work it out here.
        $here = $PSScriptRoot
        if (-not $here) { $here = Split-Path -Parent $MyInvocation.MyCommand.Path }
        $candidates = @(
            (Join-Path $here 'UIVault.exe'),                 # release zip: script sits next to the exe
            (Join-Path $here '..\dist\UIVault.exe'),         # repo: scripts\ folder, after build.cmd
            (Join-Path $here '..\UIVault.exe')
        )
        $Path = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
        if (-not $Path) {
            throw "Can't find UIVault.exe. Looked in:`n  " + ($candidates -join "`n  ") +
                  "`nPut this script next to UIVault.exe, or run it with -Path ""C:\path\to\UIVault.exe""."
        }
    }
    if (-not (Test-Path $Path)) { throw "Can't find $Path." }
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
            try {
            Import-Certificate -FilePath $tmp -CertStoreLocation "Cert:\CurrentUser\$store" | Out-Null
        } catch {
            if ($store -eq 'Root') {
                throw "Windows didn't trust the certificate (did you click No on the security popup?). Run this again and click Yes."
            }
            throw
        }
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
    exit 0
}
catch {
    $msg = "ERROR: " + $_.Exception.Message + "`n" + $_.InvocationInfo.PositionMessage
    Write-Host ''
    Write-Host $msg -ForegroundColor Red
    try { "[$(Get-Date -Format s)] $msg" | Out-File -FilePath $logFile -Append -Encoding utf8 } catch { }
    Write-Host ''
    Write-Host "This error was also saved to $logFile"
    if (-not $NoPause) { Read-Host 'Press Enter to close' }
    exit 1
}
