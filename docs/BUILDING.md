# Building SampleAudition

The app is one Avalonia project, `src/SampleAudition.Desktop`, built for each platform:

- **macOS:** a double-clickable `SampleAudition.app` for Apple Silicon Macs, made by `build-mac.sh`
- **Windows:** a folder, or a single `SampleAudition.exe`

> `src/SampleAudition.App` is the previous WPF version (Windows only). It stays in the solution only until the Avalonia app has been checked on both platforms, then it will be deleted. Don't publish it.

---

# macOS

## Before you start

- An **Apple Silicon Mac** (M1 or later) running **macOS 13 Ventura or later**.
- The **.NET 10 SDK** for Arm64 from https://dotnet.microsoft.com/download (the macOS **Installer**, Arm64). Check by running `dotnet --list-sdks` in Terminal; you want a `10.0.x` line. You only need it to *build*. The app itself includes .NET, so it runs on Macs without it.
- **git**: run `git --version` in Terminal. If macOS offers to install the Command Line Developer Tools, accept. (Those also provide `codesign`, which the build uses.)

## Get the code

```
git clone https://github.com/amos-joseph/sample-audition.git
cd sample-audition
```

Later, run `git pull` in that folder to get updates.

## Build the app

From the repository folder:

```
./build-mac.sh
```

Output: `publish-mac/SampleAudition.app`, about 115 MB. What the script does:

1. Publishes a **self-contained `osx-arm64`** build, so no .NET install is needed to run it
2. Wraps it in an `.app` bundle with your waveform icon and an `Info.plist` (from `src/SampleAudition.Desktop/macOS/`)
3. **Ad-hoc signs** the bundle (`codesign --sign -`). Apple Silicon refuses to run unsigned code; an ad-hoc signature needs no Apple Developer account

To build and copy it straight into Applications:

```
./build-mac.sh --install
```

Otherwise drag `publish-mac/SampleAudition.app` into **Applications** in Finder. Then open it from Launchpad, Spotlight or the Dock like any other app (right-click its Dock icon → **Options → Keep in Dock** to pin it).

## The first launch

An app you built yourself on this Mac usually opens straight away. If it has been copied from another Mac (AirDrop, a USB stick, a download), macOS will block it the first time because it isn't notarized:

- Right-click (or Control-click) the app in Finder → **Open** → **Open**, once. After that it opens normally.
- On macOS 15 or later, if there's no **Open** button: try to open it once, then go to **System Settings → Privacy & Security**, scroll down, and click **Open Anyway** next to SampleAudition.
- Or, in Terminal: `xattr -dr com.apple.quarantine /Applications/SampleAudition.app`

## Running from source while developing

```
dotnet run --project src/SampleAudition.Desktop
```

This runs the app without a bundle. It works, but the Dock shows a generic icon and the menu bar says "SampleAudition" only after it starts. For everyday use, build the `.app`.

## Running the tests on a Mac

```
dotnet test
```

On macOS this also runs the Mac-only tests in `tests/SampleAudition.Desktop.Tests/MacDecoderTests.cs`. They decode generated WAV, AIFF and FLAC files with macOS's decoder, and play a silent half-second file through the real output device. They're skipped on Windows and Linux. Then go through the manual checklist in [TESTING.md](TESTING.md).

## Troubleshooting (macOS)

| Problem | Fix |
| --- | --- |
| `./build-mac.sh: Permission denied` | Run `chmod +x build-mac.sh` once, or use `bash build-mac.sh`. |
| `error: the .NET 10 SDK is needed` | Install the .NET 10 SDK (Arm64) and open a new Terminal window. |
| `codesign: command not found` | Install the Command Line Developer Tools: `xcode-select --install`. |
| *"SampleAudition is damaged and can't be opened"* | The copy was quarantined and its signature doesn't satisfy Gatekeeper. Run `xattr -dr com.apple.quarantine /Applications/SampleAudition.app`, or rebuild on this Mac. |
| *"SampleAudition can't be opened because Apple cannot check it for malicious software"* | See **The first launch** above. |
| The Dock still shows the old icon after an update | macOS caches icons. Remove the app from the Dock, then run `killall Dock` and re-add it. |
| No sound | Check the output device in **System Settings → Sound**. SampleAudition always plays on the current default output and follows it when you switch. |

---

# Windows

The app can be published two ways:

- **As a folder:** `SampleAudition.exe` plus the files it needs, kept together in one folder
- **As a single exe:** everything packed into one `SampleAudition.exe`

Each can be **self-contained** (includes the .NET runtime, so it runs on any 64-bit Windows 10/11 PC) or **framework-dependent** (smaller, but needs the .NET 10 Runtime installed).

| | Self-contained | Framework-dependent |
| --- | --- | --- |
| **Folder** | ~109 MB, ~230 files | ~32 MB, ~45 files |
| **Single exe** | ~49 MB, 1 file | ~32 MB, 1 file |

Not sure which to pick? Use the **self-contained single exe**: one file that runs anywhere, with nothing to install.

## Before you start

- The **.NET 10 SDK** must be installed (Visual Studio 2026 includes it). Check by running `dotnet --list-sdks` in a terminal; you want a `10.0.x` line.
- Run all commands below in **PowerShell** or **Command Prompt**, from the repository folder (the one containing `SampleAudition.slnx`):
  ```
  cd C:\path\to\sample-audition
  ```
- **Close SampleAudition** if it's running. Windows locks the files of a running app and the build will fail to overwrite them.

Every command writes its output to the folder named after `-o`. That folder is git-ignored, so builds never end up in commits.

## Option 1: Folder build

### Self-contained folder (recommended folder option)

```
dotnet publish src/SampleAudition.Desktop -c Release -r win-x64 --self-contained -o publish
```

Output: `publish\SampleAudition.exe` alongside about 230 other files (the .NET runtime, Avalonia and the app's libraries).

### Framework-dependent folder

```
dotnet publish src/SampleAudition.Desktop -c Release -r win-x64 --self-contained false -o publish-fd
```

Output: `publish-fd\SampleAudition.exe` alongside about 45 files. The PC needs the **.NET 10 Runtime** (a PC with Visual Studio 2026 already has it). Without it, Windows shows a prompt with a download link when you start the app.

### Using a folder build

- Run `SampleAudition.exe` inside the folder.
- **Keep the folder's contents together.** The exe won't start if it's copied out on its own. Move or copy the *whole folder*, for example to `C:\Tools\SampleAudition`.
- To pin it: right-click `SampleAudition.exe` → **Pin to Start**, or **Show more options → Pin to taskbar**.

## Option 2: Single exe build

### Self-contained single exe (recommended overall)

```
dotnet publish src/SampleAudition.Desktop -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -o publish-exe
```

Output: just `publish-exe\SampleAudition.exe` (about 49 MB).

What the extra options do:

| Option | Why |
| --- | --- |
| `PublishSingleFile=true` | Packs the app and its libraries into the exe |
| `IncludeNativeLibrariesForSelfExtract=true` | Also packs the native graphics libraries (Skia, HarfBuzz, ANGLE); without it they'd sit next to the exe as separate files |
| `EnableCompressionInSingleFile=true` | Compresses the bundle (about 49 MB instead of about 100 MB). Costs a fraction of a second at startup |
| `DebugType=None` | Skips the `.pdb` debugging file that would otherwise be written next to the exe |

### Framework-dependent single exe

```
dotnet publish src/SampleAudition.Desktop -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o publish-exe-fd
```

Output: just `publish-exe-fd\SampleAudition.exe` (about 32 MB). Needs the **.NET 10 Runtime**, as with the framework-dependent folder.

### Using a single exe

- The exe can live anywhere (Desktop, `C:\Tools`, a USB stick) and can be copied to other PCs on its own.
- On first launch, the single exe unpacks its native libraries to a temporary cache folder. Later launches reuse the cache, so the first start is slightly slower than the rest.

## Building from Visual Studio instead

1. In Solution Explorer, right-click **SampleAudition.Desktop** → **Publish…**
2. Choose **Folder** as the target, then **Folder** again, and pick an output location. Click **Finish**.
3. On the publish profile page, click **Show all settings** and set:
   - **Configuration:** Release
   - **Target runtime:** win-x64
   - **Deployment mode:** Self-contained (or Framework-dependent)
   - Under **File publish options**: tick **Produce single file** for a single exe.
4. Click **Save**, then **Publish**.

Visual Studio remembers the profile, so later builds are a single click on **Publish**.

## Troubleshooting (Windows)

| Problem | Fix |
| --- | --- |
| `The process cannot access the file … because it is being used by another process` | SampleAudition (or a copy of it) is still running. Close it and publish again. |
| `NETSDK1045: The current .NET SDK does not support targeting .NET 10.0` | Install the .NET 10 SDK, or update Visual Studio to 2026. |
| Starting the app says *"You must install .NET to run this application"* | You used a framework-dependent build on a PC without the .NET 10 Runtime. Install it from the link shown, or use a self-contained build. |
| Windows SmartScreen says *"Windows protected your PC"* | Normal for unsigned personal apps. Click **More info → Run anyway**. Builds you make on your own PC normally don't trigger this; copies downloaded or moved from elsewhere can. |
| A pinned shortcut still shows the old icon | Windows caches shortcut icons. Unpin and re-pin the exe. |
| The exe was copied out of a folder build and won't start | Folder builds need all their files. Copy the whole folder, or use a single exe build. |

---

# Updating after code changes

1. Quit SampleAudition.
2. Get the latest code: `git pull`
3. Run the same build command again (`./build-mac.sh` or `dotnet publish …`). It replaces the previous output.

Your settings (last folder, volume, window layout and so on) are kept outside the app, so they carry over between builds:

- **macOS:** `~/Library/Application Support/SampleAudition/settings.json`
- **Windows:** `%AppData%\SampleAudition\settings.json`

The first time the Avalonia version starts on Windows, it reads the WPF version's settings file. If the window opens in an odd place (WPF saved positions in a different unit on scaled displays), just move it; the new position is saved on exit.
