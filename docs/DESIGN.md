# Design decisions

Agreed before the first version was built. Changes to these should be deliberate.

## Scope

A personal tool for Windows and macOS. No installer, notarization or auto-update. On Windows, run it from Visual Studio or use `dotnet publish` to make a standalone folder or exe. On macOS, `build-mac.sh` makes an ad-hoc-signed `.app` (see [BUILDING.md](BUILDING.md)).

## Platform

- **Avalonia 12 on .NET 10 (LTS)**, one shared UI for Windows and macOS (`SampleAudition.Desktop`), Fluent theme, always dark. It replaced the original WPF app (v1), which ran only on Windows.
- **MVVM** with CommunityToolkit.Mvvm. The sample list is Avalonia's `DataGrid` over a `DataGridCollectionView`, filtered and sorted by Core's comparer.
- All logic that doesn't need a UI or an OS API lives in `SampleAudition.Core` (`net10.0`) so it can be unit-tested anywhere. The app project is a thin UI layer on top.
- What differs per OS sits behind `PlatformServices`, chosen once at startup: the audio player, waveform decoding, and the top-level locations. Everything else is shared.
- Apple Silicon only on macOS (`osx-arm64`), macOS 13 or later. 64-bit Windows 10 (1607+) / 11.

### Audio, per platform

Both implement Core's `IAudioPlayer`; playback rules (one sample at a time, latest request wins, loop, seek) live in Core's `PlaybackController` and are shared.

- **Windows: NAudio 3.** `AudioFileReader` handles WAV/AIFF directly and MP3/FLAC through Windows Media Foundation; `WasapiPlayer` plays in shared mode with automatic default-device stream routing.
- **macOS: Apple's own APIs, called directly** (no native libraries bundled). AudioToolbox's `ExtAudioFile` decodes WAV, AIFF, MP3 and FLAC to float for both playback and waveforms. Output is the **default-output Audio Unit**, which always renders to the current system default device and follows it when it changes. The app feeds it interleaved float stereo at the file's sample rate (Core's `StereoSampleProvider` copies mono to both sides and keeps the first two channels of multichannel files); the unit resamples to the device.

### Icons

Microsoft's **Fluent UI System Icons** (MIT), embedded as vector paths in `Assets/Icons.axaml`, so they look the same on both platforms. (v1 used the Segoe Fluent Icons font, which only exists on Windows.)

## Behaviour

**Navigation**
- Folder tree on the left. Windows: starting at *This PC* (all ready drives). macOS: see below. Hidden and system folders are not shown.
- The list shows only the files directly inside the current folder, with subfolders at the top. No recursive listing.
- No favorites, editable path bar or back/forward in v1. Backspace / ↑ goes up a level.
- The last folder is restored on launch (falls back to the Music folder, then This PC / This Mac).

**Playback**
- One sample at a time. Clicking a sample plays it immediately and replaces whatever is playing; clicking the playing sample stops it. The stop happens on mouse *release*, so a playing sample can be dragged out without stopping it.
- Up/Down (and PageUp/PageDown/Home/End) move the selection and auto-play. Space toggles the selected sample. Enter opens a folder or plays a sample.
- Optional loop toggle. Volume slider.
- Plays on the system default output device and follows it when it changes. There's no device picker.
- Rapid requests (holding an arrow key) are safe: only the latest one plays.

**Waveform**
- One panel below the list for the selected sample, computed in the background and cached per file while the folder is open.
- A moving playhead while the selected sample plays. Clicking seeks, or starts playback from that point if the sample isn't playing.

**Metadata columns**
- Name, length, sample rate, bit depth, channels, size: read from file headers by Core's own parsers. Only headers and tag chunks are read, never the audio data.
- BPM and key are shown **only when embedded** (ID3v2 TBPM/TKEY in MP3, WAV and AIFF; ACID chunk in WAV; Vorbis comments BPM/TEMPO/KEY/INITIALKEY in FLAC). They are never detected from audio. If a WAV has both ID3 and ACID tags, the ID3 values win.
- The list appears immediately; metadata fills in afterwards on 4 background workers.

**Drag out**
- Dragging a sample offers **copy only** (`DragDropEffects.Copy`, plus `Preferred DropEffect = Copy` on Windows), so neither Explorer nor Finder ever moves files out of the library. Both move by default for drags within one disk.

**Robustness**
- Files that fail to parse, decode or play are greyed out, with the reason in a tooltip. The app never crashes on a bad file; unexpected UI exceptions show a message box instead of terminating.

**Settings**
- `%AppData%\SampleAudition\settings.json` on Windows, `~/Library/Application Support/SampleAudition/settings.json` on macOS: last folder, volume, loop, window placement, tree width, waveform height, column widths, sort order. Written atomically; a missing or corrupt file means defaults.

## macOS adaptations

Same behaviour as above, with these Mac conventions:

- **Tree roots:** the **Home** folder, then the startup disk (shown by its volume name, browsed as `/`), then each other volume in `/Volumes` (external drives, network shares, disk images). No *This PC*-style parent node; going up from `/` shows a *This Mac* list of the same locations. Folders hidden by Finder (dotfiles and the hidden flag, e.g. `/System`, `~/Library`) aren't shown. A folder is revealed in the tree under the deepest location that contains it, so `~/Music` appears under Home.
- **Keys:** every key above still works (the Mac Delete key is Backspace). **⌘** replaces Ctrl (⌘F for the filter). Finder's **⌘↑** (go up) and **⌘↓** (open the selection) also work.
- **Menu bar:** only the standard application menu: About SampleAudition, Services, Hide, Quit (⌘Q). No File/Edit menus.
- **Closing the window quits** the app, rather than leaving it running in the Dock.
- **Always dark**, like Windows, regardless of the system appearance.
- **Packaging:** `SampleAudition.app`, self-contained, ad-hoc signed, not notarized. The `.icns` follows Apple's icon grid (artwork at 824/1024).

## Later (v2+)

- Favorite folders, editable path bar, back/forward history
- Output device picker; ASIO support
- Tags and ratings
- BPM/key detection from audio
- Recursive "flatten subfolders" view
