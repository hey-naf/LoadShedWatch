# Builds the double-click installer folder: dist\LoadShedWatch\LoadShedWatch-Setup.exe
# plus Service\ and App\ payload beside it. Zip that folder to share.
# (No admin needed to BUILD. Admin/UAC only pops when running the setup exe.)
$ErrorActionPreference = "Stop"
$root = Split-Path $MyInvocation.MyCommand.Path -Parent

# Close old tray window + any hanging setup console first — otherwise publish fails with "file locked".
# Best-effort: an elevated App can't be killed from a normal shell; dist files are independent anyway.
Get-Process LoadShedWatch.App -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Get-Process LoadShedWatch-Setup -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep 1

$dist = "$root\dist\LoadShedWatch"
Remove-Item $dist -Recurse -Force -ErrorAction SilentlyContinue

# DebugType=None + ContinuousIntegrationBuild: no .pdb produced, and source
# paths in the dlls are mapped to /_/ instead of the local build folder
# (the PE debug directory would otherwise leak the build path).
dotnet publish "$root\LoadShedWatch.Service\LoadShedWatch.Service.csproj" -c Release -p:DebugType=None -p:DebugSymbols=false -p:ContinuousIntegrationBuild=true -o "$dist\Service"
dotnet publish "$root\LoadShedWatch.App\LoadShedWatch.App.csproj" -c Release -p:DebugType=None -p:DebugSymbols=false -p:ContinuousIntegrationBuild=true -o "$dist\App"
dotnet publish "$root\LoadShedWatch.Setup\LoadShedWatch.Setup.csproj" -c Release -p:DebugType=None -p:DebugSymbols=false -p:ContinuousIntegrationBuild=true -o "$dist"

Write-Host ""
Write-Host "Ready: $dist\LoadShedWatch-Setup.exe" -ForegroundColor Green
Write-Host "Double-click it (UAC prompt = normal), or uninstall with: LoadShedWatch-Setup.exe /uninstall"
