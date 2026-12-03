# Switches a computer that has TrayTweaks installed between that copy and a build of this source.
#
#   .\dev.ps1 -Setup   once, from an administrator PowerShell: registers the "TrayTweaks Dev" task
#   .\dev.ps1          builds the source and runs it in place of the installed copy
#   .\dev.ps1 -Done    stops the source build and goes back to the installed copy
#
# Only -Setup needs administrator rights. Signing in again always brings back the installed copy.
param([switch]$Setup, [switch]$Done)

$ErrorActionPreference = 'Stop'
$installed = 'TrayTweaks'
$dev = 'TrayTweaks Dev'
$project = Join-Path $PSScriptRoot 'src\TrayTweaks\TrayTweaks.csproj'
$exe = Join-Path $PSScriptRoot 'src\TrayTweaks\bin\Debug\net10.0-windows\TrayTweaks.exe'

function Get-DevTask { Get-ScheduledTask -TaskName $dev -ErrorAction SilentlyContinue }

if ($Setup) {
    $user = [Security.Principal.WindowsIdentity]::GetCurrent().Name
    # No trigger: it only runs when this script starts it. --replace ends whichever copy is running.
    $action = New-ScheduledTaskAction -Execute $exe -Argument '--replace'
    $principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Highest
    $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero) -Priority 4
    Register-ScheduledTask -TaskName $dev -Action $action -Principal $principal -Settings $settings -Force | Out-Null
    Write-Host "Registered the '$dev' task. Run .\dev.ps1 to try a build of the source."
    return
}

if (-not (Get-DevTask)) {
    throw "There is no '$dev' task yet. Run .\dev.ps1 -Setup once from an administrator PowerShell."
}

$wasRunning = (Get-DevTask).State -eq 'Running'
Stop-ScheduledTask -TaskName $dev
if ($wasRunning) {
    # Stopping returns before the process is gone. A copy started too soon finds it and quits, and a
    # build can't overwrite its exe.
    $deadline = (Get-Date).AddSeconds(10)
    while ((Get-Process TrayTweaks -ErrorAction SilentlyContinue) -and (Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 200
    }
}

if ($Done) {
    Start-ScheduledTask -TaskName $installed
    Write-Host 'Back on the installed copy.'
    return
}

# The installed copy can keep running until the new build replaces it.
dotnet build $project -c Debug -v quiet -nologo
if ($LASTEXITCODE -ne 0) { throw 'The build failed; nothing was started.' }
Start-ScheduledTask -TaskName $dev
Write-Host 'Running the source build. .\dev.ps1 -Done goes back to the installed copy.'
