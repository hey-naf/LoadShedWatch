# LoadShedWatch

A small Windows tray app that **notices when the power actually goes out** — and
learns which hours are risky at your place.

A tiny Windows service writes a 1-minute heartbeat to a local SQLite database.
When the PC suddenly disappears (power cut, not a clean shutdown), the gap is
recorded as an outage. The dashboard then shows your cut history and forecasts
the chance of a cut in each hour of the day, based on the hours your PC was
actually on and watched.

No network. No telemetry. Everything stays in `%ProgramData%\LoadShedWatch\data.db`.

## Screenshots

![LoadShedWatch dashboard — risk cards and chance-of-cut-per-hour chart](screenshots/dashboard.png)

![LoadShedWatch outage history](screenshots/history.png)

The app stays in the system tray next to the clock — click the lightning icon any time to open the dashboard:

<div align="center">
  <img src="screenshots/tray.png" alt="LoadShedWatch lightning icon in the Windows system tray" width="251">
</div>

*Dashboard and history screenshots use demo data.*

## Features

- **Recorder service** (~8 MB RAM, 0% CPU): 1-minute heartbeat with boot-id
  tracking, plus clean-shutdown/sleep markers. Real power cuts are told apart
  from shutdowns, restarts and sleep using the Windows Event Log
  (6006/1074 clean, 6008 dirty shutdown, 41 power loss, 42/107 sleep).
- **Dashboard** (tray app by the clock): status cards, an hour-of-day chart
  (bar/line toggle, hover for per-hour detail), and a history grid.
- **Filters**: All / Long cuts (~1 hr) / Short blips (2–10 min).
- **Risk reminder**: slide-up popup + soft ding 10 minutes before a risky hour.
- **Manual entry** when the PC was off the whole time (gone/back times, auto
  Short/Long classification from the gap), row delete, CSV export
  (outages + hourly frequency).
- **Installer**: double-click `LoadShedWatch-Setup.exe` (UAC prompt, no
  PowerShell needed). Installs to `%ProgramFiles%\LoadShedWatch`, registers
  the service, multi-user autostart, Start Menu + desktop shortcuts, and a
  Settings → Apps entry. Uninstall keeps your recorded history.
- **Data safety**: pre-update snapshots and weekly auto-backups; uninstall
  never deletes history.

## Requirements

- Windows 10/11 (x64)
- [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0)
  (the free installer builds are framework-dependent)

## Install (from a release)

1. Download `LoadShedWatch-Setup-1.1.zip` from the
   [latest release](https://github.com/hey-naf/LoadShedWatch/releases/latest).
2. Extract it — you get `LoadShedWatch-Setup.exe` with `App\` and `Service\`
   folders beside it. Keep them together; the setup exe expects its payload
   next to it.
3. Double-click `LoadShedWatch-Setup.exe` and accept the UAC prompt.

> The installer is not code-signed, so Windows SmartScreen may warn
> "Windows protected your PC" for an unknown publisher. Choose
> **More info → Run anyway** if you trust this source. The full source is
> in this repo if you prefer to build it yourself.

To uninstall, run `LoadShedWatch-Setup.exe /uninstall` (or use
Settings → Apps). Your history in `%ProgramData%\LoadShedWatch` is kept.

## Build from source

Requires the [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0).

```powershell
.\build-setup.ps1
```

This publishes the service, tray app and setup exe into
`dist\LoadShedWatch\` — zip that folder to share it, or run
`dist\LoadShedWatch\LoadShedWatch-Setup.exe` to install.

Legacy scripts: `install.ps1` (installs the service + tray autostart directly,
run as Administrator), `uninstall.ps1` (removes the service, keeps data),
`clean.ps1` (removes `bin\`/`obj\`/`publish\` build junk).

## Layout

| Project | What |
|---|---|
| `LoadShedWatch.Core` | SQLite store and cut-forecast math |
| `LoadShedWatch.Service` | Windows service: heartbeat + Event Log detection |
| `LoadShedWatch.App` | WinForms tray dashboard (chart, history, reminders) |
| `LoadShedWatch.Setup` | Double-click installer / uninstaller |

See [CHANGELOG.md](CHANGELOG.md) for release history.

## License

MIT — see [LICENSE](LICENSE).
