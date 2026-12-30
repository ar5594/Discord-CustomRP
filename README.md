# Multi-CustomRP

A native rebuild of [Discord-CustomRP](https://github.com/maximmax42/Discord-CustomRP) for Windows, written in C# with WPF on .NET 11.

Multi-CustomRP shows custom Discord Rich Presence activities. You can run up to five activities at the same time, each with its own Discord Application ID.

![Main window in dark mode](docs/screenshots/main-dark.png)

## Download

Go to the [Releases page](https://github.com/ar5594/Discord-CustomRP/releases/latest) and pick one file:

**Installer:** download `MultiCustomRP-Setup-2.0.1-win-x64.exe` and run it. It installs the app for your user, adds a Start Menu shortcut and an optional desktop shortcut, and includes an uninstaller. No admin rights needed.

**Portable version:** download `MultiCustomRP-2.0.1-win-x64.zip`, extract it to any folder, and run `MultiCustomRP.exe`.

Requirements: Windows 10 or 11 (x64). Both builds are self-contained. You do not need to install .NET. Your activities stay in `%LOCALAPPDATA%\MultiCustomRP` and are kept after uninstall.

## Features

- **Up to 5 activities at once.** Each activity uses its own Discord Application ID and its own Rich Presence connection.
- **Four activity types:** Playing, Listening, Watching and Competing.
- **Activity editor:** name, details and state, with optional links on details and state.
- **Images:** large and small image, each with alt text. Pick an image from your PC and the app uploads it to pomf.lain.la (with catbox.moe as fallback) and fills the link for you. A clear button removes the image key, text and URL.
- **Two buttons** under the activity card.
- **Party size** for Playing activities.
- **Timestamps:** since last connection, since app startup, since last presence update, local time, or a custom start and end time.
- **Live preview** of the activity card, updated while you type. Preview images are cached, so they appear at once next time.
- **Match order:** keep Listening and Watching activities in the same order as the list, with a delay in seconds.
- **Per-activity and global controls:** Connect, Disconnect and Update for one activity, or for all of them.
- **System tray:** closing the window keeps the app and your activities connected. Use the tray menu to open the app or exit.
- **Display type:** show the activity name, details or state as the main line.
- **Arabic and English.** Arabic is the default and uses a full right-to-left layout. You can switch language and theme at any time.
- **Dark and light themes**, plus a Reduce motion option.
- **Rules that Discord requires:** at most 5 enabled activities, no repeated Application ID, and only one enabled Playing activity. The app shows these as validation messages before you connect.
- **No telemetry.** The app does not collect or send any data.

## Screenshots

| Light theme | Settings |
|:---:|:---:|
| ![Main window in light mode](docs/screenshots/main-light.png) | ![Settings page](docs/screenshots/settings-dark.png) |

## How to use

1. Create an application in the [Discord Developer Portal](https://discord.com/developers/applications) and copy its Application ID.
2. Start the app, press **Add activity** and paste the Application ID.
3. Choose the activity type and fill the fields you want. The live preview shows the result.
4. Start Discord, then press **Connect**. The activity appears on your Discord profile.
5. Press **Connect All** to connect every enabled activity.

Buttons on a Rich Presence card are visible only to other Discord users. You do not see them on your own profile.

**Arabic step-by-step guide:** [docs/HOW_TO_USE.md](docs/HOW_TO_USE.md) — includes how to get an Application ID, a FAQ and a short text for sharing.

## Build from source

Use this section only if you want to build the app yourself.

Requirements: Windows 10 or 11 (x64) and the .NET SDK 11.

```powershell
dotnet build MultiCustomRP.sln -c Release
```

Publish a self-contained single-folder build for Windows x64:

```powershell
dotnet publish src/MultiCustomRP.App/MultiCustomRP.App.csproj -c Release -r win-x64 --self-contained true -o artifacts/publish/win-x64
```

The app starts in `artifacts/publish/win-x64/MultiCustomRP.exe`.

Build the installer with Inno Setup 6:

```powershell
ISCC.exe installer\MultiCustomRP.iss
```

The installer is written to `artifacts/MultiCustomRP-Setup-2.0.1-win-x64.exe`.

Run the tests:

```powershell
dotnet test tests/MultiCustomRP.Core.Tests/MultiCustomRP.Core.Tests.csproj
```

## Project layout

| Folder | Content |
|---|---|
| `src/MultiCustomRP.App` | WPF user interface, view models and services |
| `src/MultiCustomRP.Core` | Models, validation, preset formats and Rich Presence builder |
| `src/DiscordRPC` | Discord RPC client, vendored with local fixes |
| `tests/MultiCustomRP.Core.Tests` | Unit tests for the core library |
| `docs/screenshots` | Screenshots used in this README |
| `docs/HOW_TO_USE.md` | Arabic step-by-step guide with FAQ |
| `docs/how-to` | Images and prompts for the how-to video |

## Credits

- Original **Discord-CustomRP** by [maximmax42](https://github.com/maximmax42/Discord-CustomRP).
- The **Multi-CustomRP** fork idea by [landnthrn](https://github.com/landnthrn/Discord-Multi-CustomRP).
- This native WPF rebuild and its modifications by [ar5594](https://github.com/ar5594).

Third-party components and their licenses are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## License

MIT. See [LICENSE](LICENSE).
