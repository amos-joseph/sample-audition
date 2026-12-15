# SampleAudition

A Windows app for quickly previewing audio samples. Browse folders, click a sample to hear it, and drag it into your DAW or another Explorer folder.

- **Formats:** WAV, AIFF, MP3, FLAC
- **One-click preview:** clicking a sample plays it immediately and stops whatever was playing; clicking the playing sample stops it
- **Keyboard auditioning:** Up/Down move through the list and auto-play; Space plays or stops
- **Waveform** of the selected sample, with a playhead; click anywhere on it to jump there
- **Metadata columns:** length, sample rate, bit depth, channels, size, plus BPM/key when the file has them in embedded tags
- **Drag out** to a DAW or Explorer: the file is always *copied*, never moved
- Follows the Windows default output device, and switches when it changes

## Building and running on Windows

### What you need

- **Visual Studio 2026** with the **.NET desktop development** workload. Visual Studio 2022 can open the solution if the .NET 10 SDK is installed, but .NET 10 officially requires Visual Studio 2026.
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

3. **Set the startup project.** In Solution Explorer, right-click **SampleAudition.App** and choose **Set as Startup Project**.

4. **Run it.** Press **F5** (with debugger) or **Ctrl+F5** (without). The first build restores NuGet packages, which can take a minute.

5. **Run the tests (optional).** *Test → Run All Tests*, or from a terminal in the repo folder: `dotnet test`.

### Making a standalone copy (no Visual Studio needed to run it)

See **[docs/BUILDING.md](docs/BUILDING.md)** for building it as a folder or as a single `.exe`, from the command line or from Visual Studio, plus troubleshooting.

The quickest option is one self-contained `.exe` that runs on any 64-bit Windows PC:

```
dotnet publish src/SampleAudition.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -o publish-exe
```

Then run `publish-exe\SampleAudition.exe`.

## Using it

| Action | How |
| --- | --- |
| Open a folder | Click it in the tree, or double-click / Enter on it in the list |
| Go up a level | Backspace, or the ↑ button |
| Preview a sample | Click it (click again to stop) |
| Audition from the keyboard | Up/Down to move and play, Space to play/stop, Enter to play |
| Jump within a sample | Click the waveform |
| Loop | Toggle the loop button in the toolbar |
| Filter by name | Ctrl+F, type; Esc clears |
| Sort | Click a column header (click again to reverse) |
| Copy to DAW/Explorer | Drag the sample out of the list |

Files that can't be read are greyed out; hover over one to see why.

Settings (last folder, volume, loop, window size, column widths, sort order) are saved in `%AppData%\SampleAudition\settings.json`. Delete that file to reset everything.

## Project layout

```
src/SampleAudition.Core/   Cross-platform library, no UI code: metadata parsers, folder listing,
                           waveform peaks, playback rules, settings. Fully unit-tested.
src/SampleAudition.App/    WPF app (Windows only): windows, view models, NAudio playback.
tests/                     xUnit tests for Core.
docs/DESIGN.md             The decisions behind the app and what's planned for later.
docs/BUILDING.md           Building a standalone folder or single exe.
tools/make_icon.py         Regenerates the app icon (Python standard library only).
```

The solution builds on Linux/macOS too (`EnableWindowsTargeting`), so compile errors and Core tests can be checked without Windows. The app itself only runs on Windows.
