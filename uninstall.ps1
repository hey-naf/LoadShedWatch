# Run as Admin to remove. Your recorded history is KEPT.
$ErrorActionPreference = "Continue"
sc.exe stop LoadShedWatch | Out-Null
Start-Sleep 2
sc.exe delete LoadShedWatch | Out-Null
Remove-Item "$env:ProgramData\Microsoft\Windows\Start Menu\Programs\StartUp\LoadShedWatch.lnk" -Force -ErrorAction SilentlyContinue
Remove-Item "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Startup\LoadShedWatch.lnk" -Force -ErrorAction SilentlyContinue
Write-Host "Removed. Data kept at $env:ProgramData\LoadShedWatch" -ForegroundColor Yellow
