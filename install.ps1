# Run as Admin: right-click PowerShell -> Run as administrator
# Publishes + installs the quiet recorder as an automatic Windows service.
$ErrorActionPreference = "Stop"
$root = Split-Path $MyInvocation.MyCommand.Path -Parent

# Close old tray window first — otherwise publish fails with "file locked".
Get-Process LoadShedWatch.App -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep 1

dotnet publish "$root\LoadShedWatch.Service\LoadShedWatch.Service.csproj" -c Release -o "$root\publish\Service"
dotnet publish "$root\LoadShedWatch.App\LoadShedWatch.App.csproj" -c Release -o "$root\publish\App"

$bin = "$root\publish\Service\LoadShedWatch.Service.exe"
New-Item -ItemType Directory -Path "$env:ProgramData\LoadShedWatch" -Force | Out-Null
# Users need write: SQLite WAL creates -shm/-wal on every read, even from tray app.
icacls "$env:ProgramData\LoadShedWatch" /grant "BUILTIN\Users:(OI)(CI)M" | Out-Null

$svc = Get-Service LoadShedWatch -ErrorAction SilentlyContinue
if ($svc) { sc.exe stop LoadShedWatch | Out-Null; Start-Sleep 2; sc.exe delete LoadShedWatch | Out-Null; Start-Sleep 2 }

# Fix ACL on any DB left from previous install (was SYSTEM-only).
Get-ChildItem "$env:ProgramData\LoadShedWatch" -Force -ErrorAction SilentlyContinue | ForEach-Object {
    icacls $_.FullName /grant "BUILTIN\Users:M" | Out-Null
}

sc.exe create LoadShedWatch binPath= "`"$bin`"" start= auto | Out-Null
sc.exe description LoadShedWatch "Tracks unexpected power loss, 1-min heartbeat." | Out-Null
sc.exe failure LoadShedWatch reset= 86400 actions= restart/60000/restart/60000/restart/60000 | Out-Null
sc.exe start LoadShedWatch | Out-Null

# Tray app auto-start for current user (quiet, sits near clock)
$ws = New-Object -ComObject WScript.Shell
$lnk = $ws.CreateShortcut("$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Startup\LoadShedWatch.lnk")
$lnk.TargetPath = "$root\publish\App\LoadShedWatch.App.exe"
$lnk.Save()

Write-Host "Done. Service running + tray app will start at login." -ForegroundColor Green
Write-Host "Check: Get-Service LoadShedWatch ; ls $env:ProgramData\LoadShedWatch"
