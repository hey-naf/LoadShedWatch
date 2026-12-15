# Removes regenerable build junk (bin/obj/publish). Keeps source, scripts, icon — and dist\ (the ship-ready installer).
# Usage: & .\clean.ps1
$ErrorActionPreference = "Continue"
$root = Split-Path $MyInvocation.MyCommand.Path -Parent

dotnet clean "$root\LoadShedWatch.sln" -c Release --nologo -v q
dotnet clean "$root\LoadShedWatch.sln" -c Debug --nologo -v q

Remove-Item "$root\publish" -Recurse -Force -ErrorAction SilentlyContinue
Get-ChildItem $root -Directory | Where-Object { $_.Name -like 'LoadShedWatch.*' } | ForEach-Object {
    Remove-Item (Join-Path $_.FullName 'bin') -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item (Join-Path $_.FullName 'obj') -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host "Clean. Source + scripts + dist\ kept." -ForegroundColor Green
Get-ChildItem $root | Format-Table Name
