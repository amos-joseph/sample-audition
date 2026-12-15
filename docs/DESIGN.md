# Design decisions

Agreed before the first version was built. Changes to these should be deliberate.

## Scope

A personal tool. No installer, code signing or auto-update: run it from Visual Studio, or use `dotnet publish` to make a standalone folder.

## Platform

- **WPF on .NET 10 (LTS)**, using the Fluent dark theme (`Application.ThemeMode="Dark"`)
- **NAudio 3** for decoding and playback: `AudioFileReader` handles WAV/AIFF directly and MP3/FLAC through Windows Media Foundation; `WasapiPlayer` plays in shared mode with automatic default-device stream routing
- **MVVM** with CommunityToolkit.Mvvm
- All logic that doesn't need Windows lives in `SampleAudition.Core` (`net10.0`) so it can be unit-tested anywhere. The app project is a thin UI layer on top.

## Behaviour

**Navigation**
- Folder tree on the left starting at *This PC* (all ready drives). Hidden and system folders are not shown.
- The list shows only the files directly inside the current folder, with subfolders at the top. No recursive listing.
- No favorites, editable path bar or back/forward in v1. Backspace / ↑ goes up a level.
- The last folder is restored on launch (falls back to the Music folder, then This PC).

**Playback**
- One sample at a time. Clicking a sample plays it immediately and replaces whatever is playing; clicking the playing sample stops it. The stop happens on mouse *release*, so a playing sample can be dragged out without stopping it.
- Up/Down (and PageUp/PageDown/Home/End) move the selection and auto-play. Space toggles the selected sample. Enter opens a folder or plays a sample.
- Optional loop toggle. Volume slider.
- Plays on the Windows default output device and follows it when it changes. There's no device picker.
- Rapid requests (holding an arrow key) are safe: only the latest one plays.

**Waveform**
- One panel below the list for the selected sample, computed in the background and cached per file while the folder is open.
- A moving playhead while the selected sample plays. Clicking seeks, or starts playback from that point if the sample isn't playing.

**Metadata columns**
- Name, length, sample rate, bit depth, channels, size: read from file headers by Core's own parsers. Only headers and tag chunks are read, never the audio data.
- BPM and key are shown **only when embedded** (ID3v2 TBPM/TKEY in MP3, WAV and AIFF; ACID chunk in WAV; Vorbis comments BPM/TEMPO/KEY/INITIALKEY in FLAC). They are never detected from audio. If a WAV has both ID3 and ACID tags, the ID3 values win.
- The list appears immediately; metadata fills in afterwards on 4 background workers.

**Drag out**
- Dragging a sample offers **copy only** (`DragDropEffects.Copy` plus `Preferred DropEffect = Copy`), so Explorer never moves files out of the library.

**Robustness**
- Files that fail to parse, decode or play are greyed out, with the reason in a tooltip. The app never crashes on a bad file; unexpected UI exceptions show a message box instead of terminating.

**Settings**
- `%AppData%\SampleAudition\settings.json`: last folder, volume, loop, window placement, tree width, waveform height, column widths, sort order. Written atomically; a missing or corrupt file means defaults.

## Later (v2+)

- Favorite folders, editable path bar, back/forward history
- Output device picker; ASIO support
- Tags and ratings
- BPM/key detection from audio
- Recursive "flatten subfolders" view
