# Project Tracker

A small Windows app that shows your running work: how far along it is, what it needs, and when it should finish. It never uses Claude, so it costs none of your usage limit.

| Where the work runs | How it shows up |
|---|---|
| Claude Code on this PC | By itself, with its to-do list as steps |
| Blender renders and scripts, and ffmpeg, run in the background | By themselves. Renders with a frame range show frames and a finish time |
| A folder in your project folder that keeps changing | By itself, as "Files changing", once files change a second time. It goes away after 10 quiet minutes. A folder with no repo of its own is left out while a job is reporting, and stays on the PC jobs page |
| A job file in `C:\ProjectTracker\jobs`, or a project's own `status.json` | Within about a second, if it uses the format in [PROMPT-CHAT.txt](Release/PROMPT-CHAT.txt). This is the standard place |
| Chats in the Claude app or on claude.ai | They save to `C:\ProjectTracker\jobs` when they can reach this PC. Otherwise they can report to `jobs/` in a GitHub repo of yours, which the app reads every 2 minutes |

The project folder is the one you pick when the app first opens. `C:\ProjectTracker` is the usual one. GitHub is optional: without it, everything still works except chats that can't reach this PC.

If Claude Code or Blender runs under a different Windows account, Windows hides its sessions and command line from the app. Its changing folders and its files in `C:\ProjectTracker\jobs` still show up.

## Install

1. Download [ProjectTracker.zip](https://github.com/daily-t0m/ProjectTracker/releases/latest/download/ProjectTracker.zip) and extract it.
2. Follow `README.txt` inside.

To update, click **Update now** in the app when it offers a new version. Running a newer setup file installs over the old one too. Settings, history and the key are kept.

To remove it, uninstall Project Tracker in Windows Settings. To clear everything, first remove the key in the app's Settings, then delete `%APPDATA%\ProjectTracker` afterwards.

## Updates

The app looks at this repo's newest release once a day, with no key or account, or when you click **Check for updates**. Nothing installs until you click **Update now**. It then downloads the installer, checks it against the SHA-256 fingerprint GitHub lists, and runs it. The installer opens the new version once out of sight, and puts the old one back if that fails.

To post a version, raise the number in `app/Directory.Build.props` and write a line in `app/WHATS-NEW.md`. GitHub posts it after every check passes.

## What it reads and saves

| | |
|---|---|
| GitHub | Only if you add a repo and key: reads its `jobs/` every 2 minutes and downloads only changed files. The app can only send read requests. Your key only goes to `api.github.com`, and updates come from GitHub's file servers without it |
| `C:\ProjectTracker` | Reads file names, dates, status files and `jobs`. Changes nothing |
| `.claude\projects` in your user folder | Reads Claude Code's own session records for titles, steps and times. Changes nothing. Their layout belongs to Claude Code and can change, in which case steps may go missing until the app is updated |
| Running programs | Reads the command line of Blender, ffmpeg and Claude Code |
| Render folders you pick | Reads file names, sizes and dates. Opens nothing |
| `%APPDATA%\ProjectTracker` | Its own settings, the last known jobs, first estimates and the last 300 jobs that ended on this PC |
| `%LOCALAPPDATA%\Programs\Project Tracker` | The app itself and the version before it |
| Windows Credential Manager | Your GitHub key, and the phone page's secret if you turn that on. Neither is ever in a file |
| Your phone page | Only if you turn it on: gets project, job and step names and times |
| `%TEMP%\.net\ProjectTracker` | Parts Windows unpacks from the single file when it first starts |

Windows doesn't give the processor temperature to ordinary apps, so it's off at first. **Settings > CPU temperature > Turn on** adds a small background reader (a Windows service in `%ProgramFiles%\Project Tracker CPU Reader`) and the [PawnIO](https://pawnio.eu) driver, downloaded from its maker and checked against a fixed SHA-256 fingerprint. Windows asks for administrator approval once. The reader shares only the temperature with the app, and the app itself never runs as administrator. **Turn off and remove** takes both away, and so does uninstalling the app. Some anti-cheat blocks this driver, so leave it off on a PC used for online games. If Core Temp or HWiNFO (with Shared Memory Support on) is already running, the app uses that instead. Graphics card load and temperature need an NVIDIA card.

## History

A finished job stays in the main list as Done for a week, then moves to History. **Move to history** does it sooner. If a finished job is worked on again, it comes back to the main list and its earlier run stays in history. **History** under a job shows everything its project has finished. It appears once there is something earlier to show. History can be searched by project, job, day or month.

## Other people's work in here

The CPU temperature uses [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) 0.9.6, unchanged, under the Mozilla Public License 2.0.

## Claude usage

**Settings > Claude usage > Copy PowerShell command** gives a command to paste into PowerShell once, in the Windows account where you use Claude Code. The numbers count everything on the account: the website, the apps and Claude Code. The command adds a [status line](https://code.claude.com/docs/en/statusline) script that saves the 5-hour and weekly percentages to `claude-usage.json` in the project folder. The app only reads that file. It needs a Pro, Max or Ultra plan, and refreshes when Claude Code gets a reply.

## Phone widget

Off at first. **Settings > Phone widget** sends the list of running jobs to a private page in your own Cloudflare account, so a widget on your phone can show them. Only project, job and step names and times are sent. It is the only thing this app ever sends out. The [phone folder](../phone) has the page and its setup.

## Estimates

Time left comes from the pace of the finished steps, the chat's own estimate, and how long similar past jobs took. Each counts for as much as it can be trusted, and a recent guess from the chat leads. The longest time shown is at most about 3 times the shortest. In tests on made-up jobs, the real time lands inside the range about 7 times in 10. Time spent waiting for you or stuck is left out. A job's first estimate is the first one this app saw, so jobs that finished before you installed it show "Not recorded".

## Code

| Folder | |
|---|---|
| `Core` | Job files, estimates, GitHub, history. No window code. `Store.cs` is the only file that writes to disk |
| `App` | The window, tray, settings and key storage (C#, WPF, .NET 10) |
| `Tests` | Tests for `Core`: `dotnet run --project app/Tests` |
| `WindowsCheck` | Opens the real window on Windows, clicks through it and takes pictures |
| `Installer` | The Windows installer (Inno Setup) |
| `Release` | The text files that go in the download |
| `fonts` | Oxanium with its free license |

GitHub builds and checks everything on a Windows machine after each change under `app/`. Finished versions go on the Releases page only. Never commit finished builds, zips, keys or logs.
