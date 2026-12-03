# Installs the latest TrayTweaks release into Program Files, starts it, and sets it to start at
# sign-in. After this it updates itself. Run from an administrator PowerShell.
& {
    $ErrorActionPreference = 'Stop'
    $ProgressPreference = 'SilentlyContinue'
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    if (-not ([Security.Principal.WindowsPrincipal]$identity).IsInRole('Administrators')) {
        throw 'Run this from a PowerShell opened with "Run as administrator".'
    }

    $release = Invoke-RestMethod 'https://api.github.com/repos/Jesse-Hufstetler/tray-tweaks/releases/latest'
    $asset = $release.assets | Where-Object name -eq 'TrayTweaks-win-x64.zip'
    if (-not $asset -or $asset.digest -notlike 'sha256:*') { throw 'The latest release has no verifiable build.' }

    $folder = Join-Path $env:ProgramFiles 'TrayTweaks'
    New-Item -ItemType Directory -Force $folder | Out-Null
    # Downloaded inside Program Files, where only administrators can touch it before it is unpacked.
    $zip = Join-Path $folder 'download.zip'
    Invoke-WebRequest $asset.browser_download_url -OutFile $zip -UseBasicParsing
    if ((Get-FileHash $zip -Algorithm SHA256).Hash -ne $asset.digest.Substring(7)) {
        Remove-Item -LiteralPath $zip
        throw 'The download does not match the release checksum.'
    }

    Get-Process TrayTweaks -ErrorAction SilentlyContinue | Stop-Process -Force
    Get-Process TrayTweaks -ErrorAction SilentlyContinue | Wait-Process -Timeout 30
    Expand-Archive -LiteralPath $zip -DestinationPath $folder -Force
    Remove-Item -LiteralPath $zip

    Start-Process (Join-Path $folder 'TrayTweaks.exe') -ArgumentList '--register-startup' -Wait
    Start-ScheduledTask -TaskName TrayTweaks
    Write-Host "TrayTweaks $($release.tag_name) is installed in $folder and running."
}
