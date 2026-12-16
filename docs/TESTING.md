# Testing SampleAudition

## Automated tests

Run `dotnet test` from the repository folder. Three suites:

| Suite | What it covers | Where it runs |
| --- | --- | --- |
| `tests/SampleAudition.Core.Tests` | Metadata parsers, folder listing, sorting, playback rules, settings, stereo channel mapping | Everywhere |
| `tests/SampleAudition.Desktop.Tests` (`MainWindowTests`) | The real window driven headlessly: listing, tree reveal, click-to-play, keyboard, filter, sort headers, waveform, settings on close | Everywhere |
| `tests/SampleAudition.Desktop.Tests` (`MacDecoderTests`) | macOS decoder (WAV, AIFF, FLAC; mono and stereo), seeking, waveform peaks, error messages, real playback to the end | **macOS only**: reported as skipped elsewhere |

Things the automated tests can't check: actual sound, MP3 decoding on macOS (no encoder is available to make a test MP3), output-device switching, and drag-and-drop into other apps. That's what the checklist below is for.

## Manual checklist

Run it on **both** a Mac (`publish-mac/SampleAudition.app` from `./build-mac.sh`) and Windows (a `dotnet publish` build or F5 in Visual Studio) after changes that touch the UI, audio or packaging. Use a folder with a mix of WAV, AIFF, MP3 and FLAC files, ideally some with BPM/key tags, one subfolder, and one broken file (e.g. a text file renamed to `broken.wav`).

Mac keys in brackets: **⌘** is Command.

### Startup and browsing

- [ ] The app opens with the dark theme and the waveform icon (Dock / taskbar)
- [ ] **Mac:** the tree shows your **Home** folder, then **Macintosh HD**, then any external drives or mounted shares. No system folders (`/System`, `/usr`, `~/Library`) or dotfiles appear anywhere
- [ ] **Windows:** the tree shows **This PC** with your drives
- [ ] The first launch opens your Music folder; later launches reopen the last folder
- [ ] Clicking a folder in the tree lists it; the list shows subfolders first, then samples
- [ ] Double-click or Enter on a subfolder opens it (**Mac:** ⌘↓ too)
- [ ] Backspace goes up a level and selects the folder you came from (**Mac:** the Delete key, and ⌘↑)
- [ ] **Mac:** going up from Macintosh HD shows the **This Mac** list (Home and volumes)
- [ ] Opening a folder inside Home (Mac) reveals it in the tree under Home, not under Macintosh HD

### Playback

- [ ] Clicking a sample plays it straight away and stops whatever was playing
- [ ] Clicking the playing sample stops it
- [ ] **WAV, AIFF, MP3 and FLAC** all play. Include a mono file and a 24-bit file. Mono should come out of both speakers
- [ ] Up/Down auto-play as the selection moves; holding an arrow key doesn't stutter or pile up sounds
- [ ] Space plays/stops the selected sample
- [ ] The loop toggle repeats the sample seamlessly; switching it off lets the current pass finish
- [ ] The volume slider changes the level while playing
- [ ] The broken file is greyed out with a reason in its tooltip, and the app keeps working

### Output device

- [ ] Start a long sample, then switch the output (**Mac:** System Settings → Sound, or plug/unplug headphones; **Windows:** the taskbar sound flyout). Playback moves to the new device within a second or so
- [ ] Unplug the device that's playing. The app doesn't crash; the next click plays on the new default

### Waveform

- [ ] Selecting a sample shows its waveform; a moving playhead follows playback
- [ ] Clicking the waveform jumps there while playing, or starts playing from there when stopped

### Metadata, filter and sort

- [ ] Length, rate, bits, channels and size fill in shortly after a folder opens; BPM/key appear for tagged files
- [ ] Ctrl+F (**Mac:** ⌘F) focuses the filter; typing narrows the list; Esc clears it
- [ ] Clicking a column header sorts (▲), clicking again reverses (▼); folders stay on top

### Drag out (copy only)

- [ ] Drag a sample to the Desktop / another folder on the **same disk** (**Mac:** Finder; **Windows:** Explorer). The file is **copied**: it's still in the original folder afterwards
- [ ] Drag a sample into your DAW (Ableton Live, Logic, FL Studio…). It imports
- [ ] Dragging a playing sample doesn't stop it until you release

### Window and settings

- [ ] Resize the window, the tree/list divider, the waveform panel and some columns; change volume, loop and sort. Quit (**Mac:** ⌘Q, or close the window) and reopen: everything comes back
- [ ] **Mac:** closing the window quits the app (it doesn't linger in the Dock)
- [ ] **Mac:** the menu bar has **SampleAudition → About SampleAudition**, Hide and Quit
- [ ] Settings file: **Mac:** `~/Library/Application Support/SampleAudition/settings.json`; **Windows:** `%AppData%\SampleAudition\settings.json`. Deleting it resets everything
