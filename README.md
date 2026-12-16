# SampleAudition

An app for Windows and macOS for quickly previewing audio samples. Browse folders, click a sample to hear it, and drag it into your DAW, Finder or Explorer.

- **Formats:** WAV, AIFF, MP3, FLAC
- **One-click preview:** clicking a sample plays it immediately and stops whatever was playing; clicking the playing sample stops it
- **Keyboard auditioning:** Up/Down move through the list and auto-play; Space plays or stops
- **Waveform** of the selected sample, with a playhead; click anywhere on it to jump there
- **Metadata columns:** length, sample rate, bit depth, channels, size, plus BPM/key when the file has them in embedded tags
- **Drag out** to a DAW, Finder or Explorer: the file is always *copied*, never moved
- Follows the system's default output device, and switches when it changes

## Building and running on macOS

You need an **Apple Silicon Mac** with **macOS 13 or later**, and the **.NET 10 SDK** (Arm64) from https://dotnet.microsoft.com/download.

```
git clone https://github.com/amos-joseph/sample-audition.git
cd sample-audition
./build-mac.sh --install
```

That builds `SampleAudition.app` and copies it to Applications. See **[docs/BUILDING.md](docs/BUILDING.md#macos)** for details, the first-launch Gatekeeper prompt, and troubleshooting.

## Building and running on Windows

### What you need

- **Visual Studio 2026** with the **.NET desktop development** workload. Visual Studio 2022 can open the solution if the .NET 10 SDK is installed, but .NET 10 officially requires Visual Studio 2026. Optional: the **Avalonia for Visual Studio** extension, for a XAML previewer.
- The **.NET 10 SDK**, which comes with Visual Studio 2026. Check with `dotnet --list-sdks` in a terminal; you want a `10.0.x` line.
- **Windows 10 version 1607 or later.** Playback needs it to follow the default device automatically, and FLAC decoding uses Windows' built-in Media Foundation decoder.

### Steps

1. **Get the code.** In a terminal (PowerShell or Command Prompt):
   ```
   git clone https://github.com/amos-joseph/sample-audition.git
   cd sample-audition
   ```
   Later, run `git pull` in that folder to get updates.

2. **Open the solution.** In Visual Studio: *File → Open → Project/Solution…* and choose `SampleAudition.slnx`.

3. **Set the startup project.** In Solution Explorer, right-click **SampleAudition.Desktop** and choose **Set as Startup Project**. (`SampleAudition.App` is the old WPF version, kept only until the new one is verified.)

4. **Run it.** Press **F5** (with debugger) or **Ctrl+F5** (without). The first build restores NuGet packages, which can take a minute.

5. **Run the tests (optional).** *Test → Run All Tests*, or from a terminal in the repo folder: `dotnet test`.

### Making a standalone copy (no Visual Studio needed to run it)

See **[docs/BUILDING.md](docs/BUILDING.md#windows)** for building it as a folder or as a single `.exe`, from the command line or from Visual Studio, plus troubleshooting.

The quickest option is one self-contained `.exe` that runs on any 64-bit Windows PC:

```
dotnet publish src/SampleAudition.Desktop -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -o publish-exe
```

Then run `publish-exe\SampleAudition.exe`.

## Using it

| Action | How |
| --- | --- |
| Open a folder | Click it in the tree, or double-click / Enter on it in the list (Mac: also ⌘↓) |
| Go up a level | Backspace (Mac: Delete or ⌘↑), or the ↑ button |
| Preview a sample | Click it (click again to stop) |
| Audition from the keyboard | Up/Down to move and play, Space to play/stop, Enter to play |
| Jump within a sample | Click the waveform |
| Loop | Toggle the loop button in the toolbar |
| Filter by name | Ctrl+F (Mac: ⌘F), type; Esc clears |
| Sort | Click a column header (click again to reverse) |
| Copy to DAW/Finder/Explorer | Drag the sample out of the list |

Files that can't be read are greyed out; hover over one to see why.

Settings (last folder, volume, loop, window size, column widths, sort order) are saved in `%AppData%\SampleAudition\settings.json` on Windows and `~/Library/Application Support/SampleAudition/settings.json` on macOS. Delete that file to reset everything.

## Project layout

```
src/SampleAudition.Core/     Cross-platform library, no UI code: metadata parsers, folder listing,
                             waveform peaks, playback rules, settings. Fully unit-tested.
src/SampleAudition.Desktop/  The app (Avalonia, Windows + macOS): views, view models, and per-OS
                             audio in Audio/Windows (NAudio) and Audio/Mac (Core Audio).
src/SampleAudition.App/      Old WPF app (Windows only). To be deleted once Desktop is verified.
tests/                       xUnit tests for Core, plus headless UI tests and macOS decoder tests.
build-mac.sh                 Builds SampleAudition.app on a Mac.
docs/DESIGN.md               The decisions behind the app and what's planned for later.
docs/BUILDING.md             Building on macOS and Windows.
docs/TESTING.md              What the tests cover, and the manual checklist for each OS.
tools/make_icon.py           Regenerates the app icon (.ico and .icns; Python standard library only).
```

Everything builds on Windows, macOS and Linux, so compile errors and most tests can be checked anywhere. The app runs on Windows and macOS.
