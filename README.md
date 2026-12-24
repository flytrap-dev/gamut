# Gamut

Makes your games look and run the way you want. Color, saturation, stretched resolution, a crosshair, and Windows and NVIDIA settings, saved per game or for everything.

**[Download the newest version](https://github.com/flytrap-dev/gamut/releases/latest)** for Windows 10 and 11 (64-bit). Run `GamutSetup-<version>.exe`. It installs just for you and needs no administrator password.

The setup file is not code signed, so Windows may show a "Windows protected your PC" screen the first time.

## Good to know

- **Updates:** right-click the tray icon and choose Check for updates, or open Settings. Gamut also looks once a day, which you can turn off. It never installs an update by itself.
- **Repair or uninstall:** run the setup file again, or use Windows Settings, Apps, Installed apps.
- **Your configs:** `%LOCALAPPDATA%\Gamut\gamut.json`. They stay through updates, and through an uninstall unless you choose to delete them.
- **Closing:** the X button hides Gamut to the tray or closes it fully. You choose in Settings. Quitting puts your screen back to how it was.
- **Network:** Gamut itself only talks to GitHub, to look for and download updates. It sends nothing about you or your PC. Its window is drawn by Microsoft Edge WebView2, a part of Windows that may contact Microsoft by itself.
- **NVIDIA:** the driver settings and custom resolutions need an NVIDIA card. The rest works on any card.

## Build it

You need Node and the .NET 10 SDK.

| Command | What it does |
|---|---|
| `.\build.ps1` | Builds the app into `Gamut` |
| `.\build-installer.ps1` | Builds `installer\GamutSetup-<version>.exe` |
| `.\release.ps1 -Notes "- What changed"` | Builds the installer and publishes it as a GitHub release, which is what the update check reads |

`release.ps1` stops if .NET or a package has a known security fix waiting, or if a file contains your email, user name or folder paths.

To release: raise `Version` in `app\Gamut.csproj`, commit, then run `release.ps1`. Write the notes as a short list. The first five lines show in the app.

| Folder | What it holds |
|---|---|
| `app` | C# side: display modes, color, NVIDIA driver, game detection, tweaks, crosshair, updates |
| `ui` | TypeScript and React interface |
| `setup` | Installer and uninstaller |
| `tools` | Makes the app icon |

Quiet install: `GamutSetup.exe --silent [--dir "C:\Games\Gamut"] [--no-desktop] [--no-start-menu] [--startup]`
