# LoadShedWatch — Changelog

## 1.1 — 2026-09-12
- Chart: Bars / Line toggle (navy line + chunky dots, like the reference), hover any hour for bucket range, chance, cuts, watched hours, exact cut times.
- Everything AM/PM: risk caption, Next Watch, history grid, popup, chart axis, both CSVs (single `Fmt` helper).
- History: black column headings, row delete (with confirm), manual entry dialog (gone/back date-time, auto Short/Long from the gap).
- Multi-user autostart via Common Startup (Task Manager lists it for every profile).
- Status bar shows live data path + backup count.

## 1.0 — 2026-09-11 (first installable release)

Recorder (Windows service, 1-min heartbeat, ~8 MB RAM, 0% CPU):
- Heartbeat + goodbye markers (shutdown/stop) with boot-id tracking.
- SQLite store in `C:\ProgramData\LoadShedWatch\data.db` (WAL), 30-day heartbeat prune.
- Shutdown vs sleep vs real power cut via Windows Event Log (6006/1074 clean, 6008 dirty, 41 power, 42/107 sleep).
- Forecast math: cuts ÷ hours the PC was actually on, hidden when evidence is thin.

Dashboard (tray app near the clock):
- Dashboard tab (status cards + hour chart on page one) and History tab.
- All / Long cuts (~1 hr) / Short blips (2–10 min) filter.
- Slide-up reminder + soft ding 10 min before a risky hour, once per hour.
- CSV export (outages + hourly frequency), manual entry with auto Short/Long pick, row delete.
- Lightning icon, single-instance, status bar shows data path + backup count.

Installer (`LoadShedWatch-Setup.exe`, UAC prompt, no PowerShell needed):
- Installs to `%ProgramFiles%\LoadShedWatch`, multi-user autostart, Start Menu folder,
  desktop shortcut, Settings > Apps entry with icon.
- Data safety: pre-update snapshots + weekly auto-backups; uninstall keeps history.
- `LoadShedWatch-Setup.exe /uninstall` removes app, keeps data.

### Fixes along the way
- Tray crash on first run: service-owned DB was read-only for users → grant `BUILTIN\Users` write (WAL needs it even for reads).
- Hidden tab strip (docking order) and clipped header controls.
- Uninstaller flash-and-vanish: renamed exe broke .NET's exe/dll pairing → ships under its build name.
- False "power cut" on natural shutdown: matched `InstanceId` (severity bit set, e.g. 1074 arrives as 2147484722) → match `EventID`.
- Old App/Setup processes locking files on rebuild → installer and build script close them first.
