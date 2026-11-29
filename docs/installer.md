# Installer

Sukun ships as a **single `SukunSetup.exe`** (about 72 MB). It runs on Windows 10 1809+ and Windows 11
x64, needs **no administrator rights**, and **does not require .NET to be installed**: the wizard uses
the in-box .NET Framework 4.8, and it installs a self-contained Sukun build (the .NET 8 runtime is
embedded in the payload).

## What the wizard does

1. **Welcome** — brand, version, language picker, and a short privacy/per-user note. On a machine
   where Sukun is already installed, it shows the current version and offers **Reinstall** or
   **Uninstall**.
2. **Options** — install location (default `%LOCALAPPDATA%\Programs\Sukun`), desktop shortcut, and
   "Open Sukun when setup finishes".
3. **Progress** — extracts the embedded app, creates shortcuts, and registers the app.
4. **Done** — opens Sukun or closes the wizard.
5. **Remove** — optional "keep my history and preferences" checkbox; removes the app, shortcuts, and
   Apps & features entry. User data in `%LOCALAPPDATA%\Sukun` is preserved by default.

The wizard ships in **all ten app languages** (Bosnian, English, German, Slovenian, Macedonian,
Albanian, Arabic, Urdu, Turkish, French) with RTL layout for Arabic and Urdu. The initial language
follows the Windows UI language; it can be changed before installing.

![Installer welcome](screenshots/installer-welcome.png)

| Options | Arabic |
| --- | --- |
| ![Installer options](screenshots/installer-options.png) | ![Installer in Arabic](screenshots/installer-arabic.png) |

## What gets installed

```
%LOCALAPPDATA%\Programs\Sukun\
├─ Sukun.exe                 # self-contained apphost
├─ Sukun.dll
├─ Sukun.Core.dll
├─ .NET 8 runtime files      # coreclr, hostfxr, WPF, ...  (~160 MB total)
└─ uninstall.ps1
```

- **Start Menu** shortcut: `%APPDATA%\Microsoft\Windows\Start Menu\Programs\Sukun.lnk`
- **Desktop** shortcut: optional
- **Apps & features** entry: `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\Sukun`
- **User data** (never touched on reinstall): `%LOCALAPPDATA%\Sukun`

The uninstall entry runs `uninstall.ps1` with Windows PowerShell; no elevation is needed.

## Silent / scripted use

The same executable supports unattended install and uninstall:

```powershell
# Install for the current user, no UI
SukunSetup.exe --silent --no-launch

# Choose a directory, skip shortcuts
SukunSetup.exe --silent --dir "D:\Apps\Sukun" --no-shortcuts --no-launch

# Remove, keeping history and preferences
SukunSetup.exe --silent --uninstall --keep-data

# Remove everything, including %LOCALAPPDATA%\Sukun
SukunSetup.exe --silent --uninstall --remove-data
```

| Flag | Meaning |
| --- | --- |
| `--silent`, `/s` | No UI |
| `--dir <path>` or `--dir=<path>` | Install location |
| `--no-desktop` | Do not create a desktop shortcut |
| `--no-shortcuts` | Create neither Start Menu nor desktop shortcuts (testing/portable) |
| `--no-launch` | Never launch Sukun after setup |
| `--uninstall` | Uninstall instead of install |
| `--keep-data` / `--remove-data` | Preserve or delete `%LOCALAPPDATA%\Sukun` |


The setup also accepts `--lang <code>` and `--screenshot <path> --page <welcome|options|remove>` for
localized screenshot generation and visual QA.

## Building

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/build-setup.ps1
```

The script:

1. publishes `Sukun.App` framework-dependent into `artifacts/app-fd`;
2. assembles an offline **self-contained** app by copying the local `.NET 8` shared runtime and hostfxr
   from `.tools/dotnet`, rewriting `Sukun.runtimeconfig.json` to `includedFrameworks`, and removing
   `Sukun.deps.json`;
3. verifies the payload with `Sukun.exe --selftest`;
4. zips it and embeds it in the setup EXE;
5. compiles the wizard with the in-box .NET Framework 4.8 `csc.exe` against the repo's theme,
   localization catalogs, and icon.

No NuGet packages, network access, or Visual Studio are required. The output is
`artifacts/SukunSetup.exe`.

## App and tray icons

- `scripts/generate-icons.ps1` draws the multi-resolution `Assets/sukun.ico` (16, 20, 24, 32,
  40, 48, 64, 128, 256 px; DIB frames below 256 so Explorer and the taskbar never show a corrupted
  PNG frame) and a 256 px mark used by the installer.
- The design is a mint gradient tile with a white crescent — the same calm mark used in the app and
  installer.
- The notification-area icon is drawn at runtime with **state badges**:
  - idle — crescent only;
  - working — small teal dot;
  - break due / waiting — amber exclamation;
  - paused — dark pause badge;
  - prayer window within 30 minutes — amber crescent badge.
- The tray icon and tooltip follow the active language; the app icon is embedded in `Sukun.exe`, so
  Start Menu, taskbar, and the uninstall entry all use it.

## Launch and notification area

- A normal launch (Start Menu or desktop shortcut, no arguments) opens the **dashboard**, so there is
  always a visible window. Closing the dashboard leaves Sukun running in the notification area.
- Windows creates a new notification-area icon in its **hidden-icons overflow** on first run. Click
  the taskbar **^** chevron and drag Sukun onto the taskbar to keep it visible, or turn it on under
  **Settings → Personalisation → Taskbar → Other system tray icons**.
- The tray icon supports **left-click** (popover) and a **right-click menu** with Open, General, and
  Quit. The global shortcut **Ctrl + Alt + B** opens the popover too.
- Launch-at-login deliberately starts with `--minimized`, so it goes straight to the tray without
  opening the dashboard.
- If a previous instance is stuck headless, end **Sukun** in Task Manager once; the current build
  uses a new single-instance identity and falls back to opening a fresh visible window when the old
  activation event is inaccessible.

## Verification

- Silent install to a temp directory, then `Sukun.exe --selftest` with `PATH` stripped and
  `DOTNET_ROOT` empty: **passed** (proves the app is truly self-contained).
- Installed build `--uitest`: **45/45 passed**.
- Uninstall script removes the app, shortcuts, and HKCU entry while preserving data: **passed**.
- Wizard pages rendered and inspected in English, Bosnian, German, and Arabic (RTL).
- `docs/uitest` covers app UI; installer captures live in
  `docs/screenshots/installer-*.png`.

## Limits

- **x64 only**, matching the bundled runtime.
- **Unsigned.** Windows SmartScreen will warn until the setup and app are signed with a code-signing
  certificate (`signtool sign /fd SHA256 /a SukunSetup.exe`).
- The installer deliberately does not request elevation; a machine-wide `Program Files` install would
  require a different manifest and UAC flow.
- No automatic background update; reinstall with a newer `SukunSetup.exe` to upgrade.
