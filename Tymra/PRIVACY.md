# Privacy Policy for Tymra

**Last updated:** December 24, 2026  
**Publisher:** AbrahamQll  
**Application:** Tymra (Microsoft Store ID: `9MWQ5H01C6WT`)

## 1. Overview
Tymra is a local-first Windows desktop productivity application for precision timers, alarms, workflow pipelines, stopwatches, world clocks, time tracking, and invoicing. Your privacy is fundamental to Tymra's design: **Tymra does not collect, sell, track, or transmit your personal data to the developer or any third-party analytics or advertising service.**

## 2. Data Stored Locally on Your Device
All application data created or entered by you is stored strictly on your local Windows device inside a local SQLite database (`%LOCALAPPDATA%\Tymra\tymra.db`) and optional diagnostic log file (`%LOCALAPPDATA%\Tymra\tymra_diagnostics.log`):
- Alarms, timers, workflow pipelines, stopwatch sessions/laps/alerts, and pinned world cities.
- Projects, client names, hourly rates, work time entries, timesheets, and invoice provider/client details you enter.
- Application preferences (theme, alert settings, microphone sensitivity, and diagnostic logging level).

You have full control over this data at all times. You can delete individual records inside the app, clear or disable diagnostic logs in **Settings**, or remove all stored data by uninstalling Tymra and deleting `%LOCALAPPDATA%\Tymra\`.

## 3. Permissions & Capabilities Explained

### Microphone (`microphone`)
- Used **only** when you enable optional hands-free clap detection or offline speech commands on the **Stopwatches** page.
- Audio input is processed locally in real time on your device to detect clap transients and recognized stopwatch voice commands.
- **Tymra never records, saves, or transmits microphone audio over the network.**
- Microphone monitoring automatically stops when you leave the Stopwatches page, disable detection, mute the microphone, or close Tymra.

### Internet Access (`internetClient`)
- Used **only** for optional Network Time Protocol (NTP) clock-drift verification on the **World Clock** page, which sends standard UDP NTP time requests to public time servers (`time.google.com`, `time.cloudflare.com`, `time.windows.com`, `pool.ntp.org`, `time.apple.com`).
- No personal data, usage analytics, or crash telemetry is transmitted.

### Desktop Full Trust (`runFullTrust`)
- Standard Windows App SDK / WinUI 3 desktop capability used for:
  - Local SQLite database and file export operations (CSV, JSON, TCX, HTML invoices/reports saved only to locations you explicitly select).
  - Optional foreground window title inspection (Win32 `GetForegroundWindow`) used **only** when you click **Auto-Detect** in the work tracker to suggest a task/project name locally. Window titles are never transmitted externally.
  - Optional execution of local scripts or applications that you explicitly configure on a Pipeline step.

## 4. Exported Files
When you choose to export invoices, timesheets, or stopwatch lap reports, Tymra writes those files only to the destination you select via the Windows file picker.

## 5. Children's Privacy
Tymra does not knowingly collect any personal information from anyone, including children under 13.

## 6. Changes to This Policy
Updates to this Privacy Policy will be posted at this URL with an updated "Last updated" date.

## 7. Contact
If you have questions about this Privacy Policy or Tymra, please contact the publisher via GitHub:  
https://github.com/AbrahamQll/Tymra/issues

