# 🌌 Galaxy Internet Monitor

![Version](https://img.shields.io/badge/version-0.1.0--alpha-7957d5) ![Platform](https://img.shields.io/badge/platform-Windows-blue) ![Status](https://img.shields.io/badge/status-alpha-orange)

**Know your traffic. Control your connections.**

Galaxy Internet Monitor is a lightweight Windows desktop application designed to track per-application network usage and manage network access through Windows Firewall. Its galaxy-inspired HTML/CSS interface combines a traffic dashboard with straightforward Allow and Deny controls.

Developed by **Ashkan Mahinfallah**.

[Project website](https://projects.mahinfallah.com/galaxy-internet-monitor) · [Releases](../../releases) · [Report an issue](../../issues)

## Features

- Per-application download and upload totals, executable paths and access status.
- Hourly, daily, weekly, monthly, yearly and all-time usage views.
- New network activity notifications with Allow and Deny decisions.
- Search applications, manually add executables and change access decisions at any time.
- Windows Firewall integration with dedicated Galaxy rules.
- Optional, reversible rules for selected Windows background services, including Windows Update and Delivery Optimization. Keeping security updates enabled is recommended.
- System tray operation and automatic startup at sign-in.
- Local usage history and in-app update checks with SHA-256 package verification.
- Dark, galaxy-inspired interface without Electron or a custom network driver.

## Screenshot

![Galaxy Internet Monitor dashboard](assets/screenshot.webp)

## Requirements

| Platform | Status |
| --- | --- |
| Windows 10 / 11 | Primary target; initial launch reported by the developer |
| Windows 7 SP1 / 8 / 8.1 | Compatibility targets; not validated |
| Future Windows versions / ARM64 | Not validated |

Requires administrator privileges, Windows Firewall, .NET Framework 4.x (4.8 recommended), and the legacy Windows WebBrowser/IE11 rendering components. Unsupported Windows versions are not recommended for security reasons.

## Installation

1. Download the release ZIP and extract all files.
2. Run `INSTALL.cmd` and approve the UAC prompt.
3. The installer uses the local .NET Framework compiler to build the executable and installs it under Program Files. Compilation does not require internet access.
4. Review the optional Windows service blocking rules on first launch.
5. Close the window to keep monitoring in the tray; double-click the tray icon to reopen it.

To upgrade, exit Galaxy through the tray before running the new installer. To uninstall, run `UNINSTALL.cmd` or use Windows installed-app settings. The uninstaller removes Galaxy rules and startup registration; usage history is retained.

## How it works

The C# engine uses Event Tracing for Windows (ETW) to observe TCP/UDP IPv4 and IPv6 activity. The application uses Windows Firewall COM APIs to manage rules and a Windows Forms host for its embedded HTML/CSS interface. Usage records are stored locally under `%LOCALAPPDATA%/Galaxy Internet Monitor/usage`.

Deny creates inbound and outbound block rules. Allow removes Galaxy's own block rules; it does not override other firewall policies. Unknown applications are detected **after initial traffic**, not before the first connection. Galaxy is not a default-deny firewall.

Usage reflects ETW-reported bytes rather than ISP billing. LAN and VPN traffic may be included; unidentified processes, dropped events and traffic before startup may affect accuracy. Periods use UTC and decimal byte units. The weekly view covers the last seven calendar days.

## Performance and privacy

The engine is event-driven rather than continuously polling network counters. Hidden UI refreshes are suspended, and usage is periodically persisted. Actual CPU and memory consumption have not been benchmarked; zero CPU usage is not guaranteed. Usage history is local. Update checks contact the configured project server.

## Updates and releases

Update manifest: https://projects.mahinfallah.com/galaxy-internet-monitor/update/manifest.json

The update mechanism checks version metadata and the SHA-256 digest of the downloaded ZIP. Installation requires user action. The live endpoint has not been verified. The source includes `server/manifest.example.json` and `server/publish.py` for authorized maintainers. HTTPS and SHA-256 do not replace independent code signing.

## Source layout

- `src/Main.cs` — desktop host, tray and update handling
- `src/Engine.cs` — usage storage and firewall management
- `src/Trace.cs` — ETW network monitoring
- `src/Galaxy.html` — dashboard UI
- `install.ps1` / `uninstall.ps1` — installation and removal
- `server/` — release publishing tools

## Testing and known limitations

This is an alpha release. Validate traffic accounting with known-size transfers, TCP/UDP, IPv4/IPv6, Allow/Deny reversibility, startup, tray monitoring, history persistence, update integrity and uninstall cleanup. Measure CPU/RAM at idle and under load. Windows 7 may encounter an existing kernel trace session conflict. The release is not digitally signed. No independent security audit or comprehensive compatibility test has been completed.

## Feedback and licensing

When reporting issues, include Windows version, Galaxy version, reproduction steps and relevant errors. Remove private paths, addresses and credentials from logs before sharing. A software license has not yet been specified by the author; no open-source license is implied by publication of the source.

## Author

**Ashkan Mahinfallah** — Developer

https://projects.mahinfallah.com/galaxy-internet-monitor

## Technical references

- [Microsoft ETW TCP/IP events](https://learn.microsoft.com/en-us/windows/win32/etw/tcpip)
- [Microsoft ETW UDP/IP events](https://learn.microsoft.com/en-us/windows/win32/etw/udpip)
- [Windows Firewall API](https://learn.microsoft.com/en-us/windows/win32/api/netfw/)
