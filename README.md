# \# Tymra

# 

# \*\*Tymra\*\* is a time intelligence and productivity suite built natively for Windows 11 using \*\*WinUI 3\*\* and \*\*.NET 10\*\*. 

# 

# Unlike standard desktop clock utilities, Tymra combines high-resolution monotonic timing, DAG-based timer pipelines, automated foreground activity tracking, client invoicing, and hands-free audio triggers (clap and offline voice recognition) into a single Fluent 2 desktop experience.

# 

# \---

# 

# \## Key Features

# 

# \### 🎙️ Hands-Free \& Acoustic Timing

# \* \*\*Clap Detection Engine:\*\* Custom 4-stage envelope state machine (`Attack` $\\rightarrow$ `Decay` $\\rightarrow$ `Settle`) running over low-latency `AudioGraph` PCM streams to trigger timers or record laps without touching the keyboard.

# \* \*\*Offline Voice Grammar:\*\* Local, continuous speech recognition for hands-free commands (\*Start\*, \*Lap\*, \*Stop\*, etc.).

# \* \*\*120 FPS Stopwatch Display:\*\* Sub-millisecond precision with automatic fastest/slowest lap highlighting.

# 

# \### ⏱️ Visual Timer Pipelines (DAG Engine)

# \* \*\*Workflow Canvas:\*\* Chain multiple tasks with dependency resolution (parallel branches, convergent join nodes, and delta-time recovery).

# \* \*\*Process Automation:\*\* Run external scripts or executables automatically upon timer completion.

# 

# \### 💼 Freelancer Time Tracking \& Invoicing

# \* \*\*Automated Window Tracking:\*\* Live polling via Win32 P/Invoke with heuristic app/task mapping for Visual Studio, VS Code, browsers, and terminal sessions.

# \* \*\*Billing Engine:\*\* Flexible rounding rules (\*Exact\*, \*Round Up\*, \*Nearest interval\*) with direct export to CSV and print-ready styled HTML invoices.

# 

# \### 🌐 Precision \& Global Time

# \* \*\*Atomic NTP Client:\*\* RFC-5905 UDP network time synchronization to compute true drift and latency offsets.

# \* \*\*Chronos Timeline Scrubber:\*\* 24-hour visual timezone scrubber with 1-click export of Unix epochs, ISO-8601 strings, and Discord timestamp tags (`<t:epoch:F>`).

# 

# 

# \---

# 

# \## Architecture \& Codebase

# 

# The solution is organized into three clean layers:

# 

# ```

# Tymra/

# ├── Tymra.Core/            # Pure domain logic, engines, SQLite DAL, exporters (zero UI dependencies)

# │   ├── AlarmEngine.cs

# │   ├── ClapDetectorStateMachine.cs

# │   ├── CountdownTimerEngine.cs

# │   ├── PipelineEngine.cs

# │   ├── StopwatchEngine.cs

# │   ├── Win32WindowTracker.cs

# │   └── WorldClockEngine.cs

# ├── Tymra.Core.Tests/      # 1:1 Unit test coverage with xUnit

# └── Tymra.UI/              # WinUI 3 desktop shell, XAML views, AudioGraph, WinAppSDK bindings

# ```

# 

# \* \*\*Storage:\*\* Embedded SQLite with `PRAGMA journal\_mode=WAL;` for fast, zero-lock concurrency across logs and sessions.

# \* \*\*Timing:\*\* `System.Diagnostics.Stopwatch` frequency-backed monotonic tick conversions to avoid wall-clock drift issues.

# 

# \---

# 

# \## Prerequisites

# 

# \* Windows 11 (Build 22000+) or Windows 10 (Build 17763+)

# \* \[.NET 10 SDK](https://dotnet.microsoft.com/)

# \* \[Windows App SDK 2.4+](https://learn.microsoft.com/en-us/windows/apps/windows-app-sdk/)

# \* Visual Studio 2026 / 2022 (v17.12+) with the \*Windows application development\* workload installed.

# 

# \---

# 

# \## Building and Running

# 

# \### 1. Clone the repository

# ```bash

# git clone https://github.com/<your-username>/Tymra.git

# cd Tymra

# ```

# 

# \### 2. Run tests

# ```bash

# dotnet test Tymra.Core.Tests/Tymra.Core.Tests.csproj

# ```

# 

# \### 3. Run the application (Unpackaged / Developer Mode)

# ```bash

# dotnet run --project Tymra.UI/Tymra.UI.csproj

# ```

# 

# \---

# 

# \## License

# 

# This project is licensed under the MIT License. See \[LICENSE](LICENSE) for details.



