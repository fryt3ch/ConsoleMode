# Console Mode

<p align="center">
  <img src="https://img.shields.io/badge/Windows-✓-0078D6?style=flat-square&logo=windows" alt="Windows" />
  <img src="https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet" alt=".NET 10" />
  <img src="https://img.shields.io/badge/Avalonia-12-8B44AC?style=flat-square" alt="Avalonia" />
  <img src="https://img.shields.io/badge/License-MIT-yellow?style=flat-square" alt="License: MIT" />
</p>

<p align="center">
  <b>Switch to Console Mode by pressing the Xbox Guide button.</b><br/>
  A background tray application that detects your gamepad, waits for the Guide button,
  applies the matching display profile and launches Steam Big Picture or Playnite Fullscreen.<br/>
  Optionally controls your TV (power, HDMI input, home screen) through <b>Home Assistant</b>.
</p>

<p align="center"><b>Windows 10 1809+ / Windows 11 only.</b></p>

<img width="1002" height="822" alt="Screenshot 2026-12-24 150036" src="https://github.com/user-attachments/assets/5adf598a-3d6b-4883-95d9-b55dc37207c0" />

---

## How it works

The application runs in the system tray and polls controller presence in the background.

| Event | Action |
|-------|--------|
| **Controller connected** | Waits for the Guide button (unless *Auto switch* is enabled) |
| **Guide button pressed** | Turns on TV (if enabled), switches HDMI, loads the console profile, launches the selected launcher (Steam Big Picture or Playnite Fullscreen) |
| **Controller disconnected + grace period** | Switches TV to home screen / off (optional), loads the desktop profile |
| **Win key held** | Exits Console Mode and returns to the desktop |
| **Console Mode active + mapped game launched** | Loads that game's monitor profile |
| **Mapped game exits** | Restores the console profile |

On launch, Console Mode opens the Settings window and keeps running in the tray.
Use `--hidden` to start it in the background without opening a window.

## Installation

Install with winget (recommended):

```powershell
winget install --id frytech.ConsoleMode -e
```

Winget installs the app into `%LOCALAPPDATA%\frytech.ConsoleMode`, creates a Start Menu
shortcut and registers an uninstall entry. Upgrades replace the files in place and
automatically stop a running instance first:

```powershell
winget upgrade --id frytech.ConsoleMode -e
winget uninstall --id frytech.ConsoleMode -e
```

Alternatively, download the self-contained release archive, extract it anywhere and run
`ConsoleMode.exe`. Nothing else needs to be installed — the .NET runtime and Avalonia are
bundled (no Windows App SDK required).

Display profiles are managed by the app itself — no extra tools are required.

## Launch options

| Command | Behavior |
|---------|----------|
| `ConsoleMode.exe` | Opens Settings and keeps running in the tray |
| `ConsoleMode.exe --hidden` | Starts in the tray without opening a window |
| `ConsoleMode.exe --install` | Installs/updates the app into `%LOCALAPPDATA%\frytech.ConsoleMode` (used by winget) |
| `ConsoleMode.exe --uninstall` | Removes the installed app files, shortcut and uninstall entry |

Autostart uses `--hidden`.

## Tray icon
<img width="283" height="200" alt="Screenshot 2026-12-01 200451" src="https://github.com/user-attachments/assets/ea3abaa4-4753-4dfe-9e57-86a739f3999c" />

The tray icon shows the monitoring state with a badge: green — monitoring is on,
red — monitoring is off.

- **Left click** — show or hide the Settings window.
- **Middle click** — enable or disable monitoring.
- **Right click** — open the menu:
  1. **Status: On / Off** — enables or disables the automatic switching logic.
     Turning it off while in Console Mode restores the desktop profile first.
  2. **Switch to Console Mode / Desktop Mode** — manually switch to the other mode
     (the label reflects the current mode).
  3. **Settings** — open the settings window.
  4. **Exit** — stop the app (restores the desktop profile if needed).

The tooltip shows the current state and click hints.

## Settings

The UI is available in **Russian** and **English**. By default it follows the Windows
display language; you can pick a language in **Settings → General → Interface**.
Changing the language applies immediately and is saved automatically.

Hover over labels for short explanations — details live in tooltips to keep the form compact.

### General

- **Interface** — language (System / Russian / English)
- **Launcher** — choose **Steam** or **Playnite**; launcher-specific settings switch
  automatically
- Grace period (seconds) and Win-key hold time
- Auto switch on controller connect
- **Steam only**: Require Steam, Disable Steam Big Picture intro (replaces the Big
  Picture startup video with a blank one; turning it off restores the original video.
  Restart Steam to apply; a restart notice is shown if Steam is running. The setting
  stays applied even when another launcher is selected), Move Steam to tray when leaving
  Console Mode (hides the Steam window after switching back to Desktop Mode; Steam keeps
  running in the notification area)
- **Playnite only**: path to `Playnite.FullscreenApp.exe` with a detection badge
  (empty = auto-detect; shows whether Playnite was found automatically or via the
  manual path), Require Playnite, exit behavior when leaving Console Mode (close
  Playnite / switch to Desktop Mode / leave running). Playnite Fullscreen is launched
  automatically on entering Console Mode.
- **Apply desktop mode on start** — apply the saved Desktop profile at startup unless
  Console Mode starts automatically
- **Start with Windows** (autostart via `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, launched with `--hidden`)

The console display profile is assigned on the **Profiles** tab (see below). The desktop
profile is managed by the app automatically and no longer needs to be selected.

The **Data folder** button (bottom-left) opens `%APPDATA%\frytech.ConsoleMode` in Explorer.

### TV Control
<img width="1002" height="867" alt="Screenshot 2026-12-24 150125" src="https://github.com/user-attachments/assets/406e919e-a983-4c04-bc68-a10d8d0039ef" />

- Home Assistant server and long-lived access token
- TV entity, HDMI source and/or HDMI deep-link URI
- Delay after TV power-on, switch to home screen / turn off on exit

> TV Control requires a token. Android/Google TV integrations usually do not support
> `select_source`; use the HDMI URI (`play_media`) instead.

### Game Profiles
<img width="1002" height="867" alt="Screenshot 2026-12-24 150130" src="https://github.com/user-attachments/assets/436742bd-6d1e-42a1-beaa-bad6989c094c" />

Per-game monitor profiles. While Console Mode is active, the app watches the selected
launcher's running game and, as a fallback, process names.

- Pick a game from the launcher game dropdown — installed Steam games and shortcuts are
  discovered from Steam (`appid:<id>` rules), installed Playnite games are read from
  Playnite's library (`playnite:<id>` rules). Only installed Playnite games are shown.
- Or type a process name (e.g. `EldenRing.exe`) for games started outside the launcher
  (also works for Playnite games whose executable Playnite cannot detect automatically).
- Choose the monitor profile and press **Add**. Remove rules with **Remove**.

Rules are stored in `config.json` under `gameProfiles`:

```json
{
  "language": "system",
  "launcher": "steam",
  "consoleMode": "TV_4K_120",
  "gameProfiles": {
    "appid:1091500": "1440p",
    "playnite:909c8c1a-7b10-4823-8272-b00d69fb2fe7": "1440p",
    "EldenRing": "1440p"
  }
}
```

The game list refreshes automatically every second while the tab is open (Steam manifests
are cached incrementally; Playnite's `games.db` is re-read only when it changes). Game
profiles are only applied in Console Mode.

Playnite locks `games.db` while it is running, so the app keeps a persistent cache of
installed games in `%APPDATA%\frytech.ConsoleMode\playnite-games.json`. While Playnite is
running the cached list is shown (hover the game list status for details) and refreshes
automatically after Playnite closes. Playnite Fullscreen startup and close transitions
use a grace period so the app does not leave Console Mode prematurely. Create the
referenced display profile first (e.g. a `1440p` profile with the TV set to 2560×1440).

### Profiles
<img width="1002" height="822" alt="Screenshot 2026-12-24 150102" src="https://github.com/user-attachments/assets/0784ce51-49c9-4dc3-83a8-eb7604b59732" />
<img width="1002" height="822" alt="Screenshot 2026-12-24 150111" src="https://github.com/user-attachments/assets/ab166f20-86c0-49bc-a444-feb2f357978f" />

A profile describes a set of displays with their resolution, refresh rate, HDR state and
position in the virtual desktop. Displays are arranged on a canvas by dragging, like in
Windows display settings. One enabled display must be the **primary** (placed at 0,0);
displays that are not enabled in the profile are turned off when it is applied.

- **Display layout** — enable the displays you want, drag them to arrange them (they snap
  to edges and cannot overlap), and choose the primary display.
- **Resolution / Refresh rate** — configured per selected display.
- **HDR** — per display, only available when that display supports HDR.
- **Audio** — audio output to switch to when the profile is applied, or **Do not change**.
  The **blacklist** lists devices that postpone the switch while they are active. If the
  current output is one of them, or Windows automatically switches to a newly connected
  device (such as a TV) while a blacklisted device is still active, the app keeps the
  blacklisted device selected. A manual switch to another output is respected and
  resumes normal switching; the deferred switch happens once the blacklisted device
  disconnects (checked while Console Mode is active).
- **Save** — create a new profile or update the selected one.
- **New** — start from the current Windows layout.
- **Duplicate** — copy the selected profile into the editor under a new name; press
  **Save** to create it.
- **Set as Console mode** — use the profile when entering Console Mode. The profile is
  saved first if needed.
- **Remove from Console mode** — unassign the profile. Console Mode is then blocked until
  another profile is assigned.
- **Delete** — remove a profile. Profiles used by Console or a game rule cannot be
  deleted until they are reassigned.
- **Apply** — preview the profile temporarily for 10 seconds. A confirmation dialog with
  a countdown lets you keep the changes or revert; on timeout, cancel or close, the
  previous display layout and audio output are restored automatically.
- Profiles are marked with **Console** and **In use** badges so you can see their roles
  at a glance.

The app keeps the desktop profile up to date automatically: right before entering
Console Mode it captures the current full display configuration and saves it to
`profiles/Desktop.json` (only when the file is missing or the layout has changed). This
system Desktop profile is hidden from the profile list, created on first launch and
locked while the app is running, so it cannot be deleted or edited externally; it also
cannot be renamed. Console Mode is blocked until a Console profile is assigned.

Profiles created by older versions are upgraded automatically on startup. Old full-layout
profiles are converted to the multi-display format preserving all their monitors,
positions and modes; the original files are backed up to `profiles/legacy-backup`.

### Log
<img width="1002" height="867" alt="Screenshot 2026-12-24 150136" src="https://github.com/user-attachments/assets/8fa35d45-632d-4a22-8eba-3fcc08e82715" />

The rightmost **Log** tab shows a live view of the current log (last 2000 lines, refreshed
automatically). **Export log** saves the current `app.log` to a file of your choice.
Green status messages disappear after 3 seconds; errors stay until the next action.

## Files and logs

| Path | Purpose |
|------|---------|
| `%LOCALAPPDATA%\frytech.ConsoleMode` | Application files (winget installation directory) |
| `%APPDATA%\frytech.ConsoleMode\config.json` | Application settings and per-game rules |
| `%APPDATA%\frytech.ConsoleMode\profiles\*.json` | Display profiles |
| `%APPDATA%\frytech.ConsoleMode\profiles\Desktop.json` | Automatically maintained desktop profile |
| `%APPDATA%\frytech.ConsoleMode\playnite-games.json` | Cached Playnite game library |
| `%APPDATA%\frytech.ConsoleMode\logs\app.log` | Log file |

On first launch, data from the legacy `%APPDATA%\ConsoleModeSwitcher` folder is migrated
automatically (settings, profiles, logs, Playnite cache and Steam intro backup).

## Creating display profiles

1. Open **Settings → Profiles** and press **New** (starts from the current Windows
   layout) or select a profile and press **Duplicate**.
2. Enable the displays that should be used and disable the rest.
3. Drag displays on the canvas to arrange them; select one and press **Make primary**.
4. For the selected display choose the resolution, refresh rate and optionally HDR.
5. Optionally expand **Audio**, choose the output device and blacklist devices that
   should postpone the switch while they are active.
6. Enter a name and press **Save**.
7. Select the profile and press **Set as Console mode**.

The desktop layout is captured automatically before each switch to Console Mode, so it
does not need to be created or assigned manually.

HDR is applied after the display layout, best-effort, when the monitor and OS support it
(Windows 11 uses the modern CCD HDR API, Windows 10 falls back to advanced color).

Each profile file stores the display layout, per-display modes and audio settings, for
example:

```json
{
  "version": 3,
  "name": "TV [2160p / 120]",
  "monitors": [
    {
      "monitor": {
        "devicePath": "\\\\?\\DISPLAY#TCL9653#...",
        "friendlyName": "Beyond TV",
        "edidManufactureId": 42300,
        "edidProductCodeId": 38451,
        "outputTechnology": 5
      },
      "width": 3840,
      "height": 2160,
      "refreshHz": 120,
      "x": 0,
      "y": 0,
      "primary": true,
      "enabled": true,
      "hdrEnabled": false
    }
  ],
  "audioDevice": {
    "id": "{0.0.0.00000000}.{700ccf97-6a1c-4de8-b392-a9e4275ff405}",
    "name": "Beyond TV (NVIDIA High Definition Audio)"
  },
  "audioBlacklist": [
    {
      "id": "{0.0.0.00000000}.{f0e8d93e-8a4f-46bc-aef7-a52e203496da}",
      "name": "Headphones (soundcore Space Q45)"
    }
  ]
}
```

Audio is set for the **Console**, **Multimedia** and **Communications** roles. When leaving
Console Mode the previous default output is restored, but only if the profile actually
changed it (so a "Do not change" profile never overrides a manual selection). Cancelling a
temporary **Apply** preview also restores the previous audio output.

DPI scaling and SDR white level are not part of the profile: Windows has no reliable
public API to restore per-monitor scaling programmatically.

## Home Assistant setup

1. In your HA profile, create a **Long-Lived Access Token** and paste it into Settings.
2. Find the TV entity in **Developer Tools → States** (e.g. `media_player.living_room_tv`).
3. For HDMI switching on Android/Google TV, use the deep-link URI with `play_media`.
   Known TCL Google TV URIs:

   | Input | URI |
   |-------|-----|
   | HDMI 1 | `content://android.media.tv/passthrough/com.tcl.tvinput%2F.passthroughinput.TvPassThroughService%2FHW1413744128` |
   | HDMI 2 | `content://android.media.tv/passthrough/com.tcl.tvinput%2F.passthroughinput.TvPassThroughService%2FHW1413744129` |
   | HDMI 3 | `content://android.media.tv/passthrough/com.tcl.tvinput%2F.passthroughinput.TvPassThroughService%2FHW1413744130` |

   Find your own URI with `adb shell dumpsys tv input`.
4. "Home on exit" uses `remote.send_command` with `HOME`; the remote entity is derived
   from the media player entity (`media_player.x` → `remote.x`).

## Guide button support

The Guide button is read through the undocumented `XInputGetState` ordinal #100 in
`xinput1_3.dll`, which is part of the
[DirectX End-User Runtime (June 2010)](https://www.microsoft.com/en-us/download/details.aspx?id=8109).

If the Guide button does not work, install the DirectX runtime or enable
*Auto switch* in Settings.

## Build from source

Requires the .NET 10 SDK (Windows).

```powershell
dotnet build src/ConsoleMode/ConsoleMode.csproj -c Release
```

Run the test suite:

```powershell
dotnet test tests/ConsoleMode.Tests/ConsoleMode.Tests.csproj
```

### Project structure

| Path | Purpose |
|------|---------|
| `src/ConsoleMode/App/` | Application host, startup, window manager and single-instance activation |
| `src/ConsoleMode/Core/` | Shared settings and engine state models |
| `src/ConsoleMode/Engine/` | Mode state machine, transitions, game profiles, watchdog and win-key override |
| `src/ConsoleMode/Features/` | Display, audio, Steam/Playnite launcher and TV integrations |
| `src/ConsoleMode/Infrastructure/` | Paths, logging, settings persistence, JSON context and input/process helpers |
| `src/ConsoleMode/UI/` | Settings views, layout controls, dialogs, tray UI and view models |
| `tests/ConsoleMode.Tests/` | xUnit tests for extracted display, audio, rules, settings and UI helper logic |

Self-contained, trimmed distribution (users install nothing):

```powershell
dotnet publish src/ConsoleMode/ConsoleMode.csproj `
  -c Release -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=false `
  -o publish
```

Result: about **46 MB** unpacked / **~20 MB** zipped. Trimming is enabled for Release in
the project; use `-p:PublishTrimmed=false` if you need to disable it.

Zip the `publish` folder and distribute it.

Winget manifest templates live in `packaging/winget` and the generator is
`scripts/generate-winget-manifests.ps1`. The release workflow only runs for changes under
`src/ConsoleMode/**` or `ConsoleMode.sln`; documentation-only changes do not create a
release or submit anything to winget.
