# TDS Macro Studio

TDS Macro Studio is a Windows macro recorder and screen-aware workflow runner
designed for Tower Defense Simulator. It combines TinyTask-style recording with
saved profiles, image recognition, guided lobby navigation, and win/loss recovery.

> This project is not affiliated with Roblox Corporation or the Tower Defense
> Simulator developers. Automation may be restricted by their rules; use it at
> your own risk.

## Current v0.4.0 features

- Saved macro profiles with only the strategy-specific `Align`, `Match`, and
  `LossRecovery` recordings
- Continuous mode and an optional maximum-win limit
- Always-on-top option
- Mouse coordinates recorded relative to the Roblox client
- TDS-specific target validation: a Roblox process is only a candidate; automation
  is enabled after a Tower Defense Simulator UI marker is recognized
- Image actions: wait until visible, find and click, and hold a movement key
  until a checkpoint is visible
- Built-in recognition templates for the supplied TDS lobby screens
- Resumable screen-state recognition for the main lobby, game mode, difficulty,
  special mode, squad, map-selection, VIP prompt, and override popup screens
- A dedicated **TEST → MAP SELECT** milestone run that stops immediately after
  the map-selection world is visually confirmed
- Guided solo flow for:
  - Hardcore, with Hardcore difficulty
  - Survival, with a selectable difficulty
  - Special Modes: Badlands II, Polluted Wasteland II, and Pizza Party
- VIP map override navigation, difficulty filtering, and a built-in searchable
  catalog of regular and Hardcore map icons
- Automatic movement from the selection-world spawn to the VIP override computer
- Optional Glass, Committed, and Limitation modifier voting for winning profiles
- TinyTask-style five-button Mini Mode: Record, Run, Pause/Resume, Stop, and Expand
- Win/loss branching:
  - win: return through the lobby workflow and start again
  - loss: run `LossRecovery` and retry without repeating lobby movement
- Import/export of portable `.tdsmacro.zip` profile packages
- Startup crash log at `%LOCALAPPDATA%\TDSMacroStudio\startup.log`

## Global controls

| Key | Action |
| --- | --- |
| `F6` | Record the selected phase |
| `F7` | Stop recording or playback |
| `F8` | Run the complete workflow |
| `F9` | Panic stop and release held keys/mouse buttons |

The app minimizes during recording and playback so it does not cover Roblox.

## Run the prebuilt app

Download the Windows x64 release, extract it, and run `TDSMacroStudio.exe`.
Windows SmartScreen may show an unrecognized-publisher warning because the app is
not code-signed.

1. Join Tower Defense Simulator in the Roblox desktop client.
2. Open TDS Macro Studio and target the Roblox window.
3. Create a profile, choose the mode/difficulty/squad/map, and select whether the
   recorded strategy is expected to win or lose.
4. Record the map-specific `Align`, `Match`, and, if needed, `LossRecovery` phases.
5. Capture distinct victory and defeat images in the Vision tab.
6. Use **TEST → MAP SELECT** first. It selects the configured lobby choices and
   stops when the map-selection world is recognized.
7. Save the profile and press `F8`. Lobby setup and VIP navigation are automatic.

The built-in images are starting points for the supplied 1920x1080 Roblox
screenshots. Use the Vision tab to replace any template that no longer matches
your UI scale, graphics settings, or a later TDS update.

## Random spawn alignment

A screen macro cannot read hidden Roblox world coordinates. Exact alignment
therefore needs a visible landmark that uniquely identifies the target position.

At a known-good position:

1. Capture a small, distinct landmark.
2. Select the `Align` phase.
3. Add **Hold movement key until visible** using the appropriate `W/A/S/D` key.
4. Set a short pulse and a safe timeout.
5. Use multiple checkpoints when one landmark is not enough.

If no visible state uniquely identifies the desired location, a screen-only
recorder cannot guarantee perfect 3D positioning. That route must be calibrated
for the specific map and camera angle.

## Open in Visual Studio

Requirements:

- Windows 10 or 11 x64
- Visual Studio 2022 with the **.NET desktop development** workload
- .NET 8 SDK

Open `TDSMacroStudio.sln`, choose the `TDSMacroStudio` project, and press `F5`.
The project is a normal C# Windows Forms application; IntelliJ IDEA is not needed.

Command-line build:

```powershell
dotnet restore
dotnet build -c Release
dotnet run
```

Create the self-contained single-file release:

```powershell
dotnet publish -c Release -r win-x64 --self-contained true
```

The executable is written under:

```text
bin\Release\net8.0-windows\win-x64\publish\
```

## Regenerate the built-in assets

The generator expects the named source screenshots in the user's Pictures
Screenshots folder by default. A different directory can be supplied explicitly:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass `
  -File .\tools\GenerateBuiltInAssets.ps1 `
  -ScreenshotRoot "D:\TDS screenshots"

python .\tools\DownloadMapIcons.py
```

Generated files live under `Assets\BuiltIn` and are embedded in the executable.

Validate the built-in templates and screen-state classifications against the
supplied screenshots:

```powershell
dotnet run -c Release -- --vision-fixtures "$env:USERPROFILE\Pictures\Screenshots"
```

## Data and privacy

Profiles, captured templates, and logs stay under:

```text
%LOCALAPPDATA%\TDSMacroStudio
```

The app has no telemetry, does not request account credentials, and does not
read or modify Roblox process memory. It only analyzes visible pixels and sends
ordinary Windows mouse and keyboard input.

Windows provides one real interactive cursor per desktop session. While a macro
is running, Roblox must remain foreground and it uses the same mouse and keyboard
you would otherwise use.

## Vision notes

- Capture a small unique button, word, or icon rather than a large animated scene.
- Keep the same Roblox UI scale and graphics settings used during capture.
- Test a selected template while the target is visible.
- A miss reports the best score; recapture a cleaner image if needed.
- Confidence is stored per template and defaults to 86%.

## License

No open-source license has been selected yet. The code is available for review,
but redistribution permissions are not granted until a license is added.
