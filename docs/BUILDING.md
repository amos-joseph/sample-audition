# Building SampleAudition

Two ways to package the app for use outside Visual Studio:

- **As a folder:** `SampleAudition.exe` plus the files it needs, kept together in one folder
- **As a single exe:** everything packed into one `SampleAudition.exe`

Each can be **self-contained** (includes the .NET runtime, so it runs on any 64-bit Windows 10/11 PC) or **framework-dependent** (tiny, but needs the .NET 10 Desktop Runtime installed).

| | Self-contained | Framework-dependent |
| --- | --- | --- |
| **Folder** | ~143 MB, ~270 files | ~2 MB, ~14 files |
| **Single exe** | ~63 MB, 1 file | ~2 MB, 1 file |

Not sure which to pick? Use the **self-contained single exe**: one file that runs anywhere, with nothing to install.

## Before you start

- The **.NET 10 SDK** must be installed (Visual Studio 2026 includes it). Check by running `dotnet --list-sdks` in a terminal; you want a `10.0.x` line.
- Run all commands below in **PowerShell** or **Command Prompt**, from the repository folder (the one containing `SampleAudition.slnx`):
  ```
  cd C:\path\to\sample-audition
  ```
- **Close SampleAudition** if it's running. Windows locks the files of a running app and the build will fail to overwrite them.

Every command writes its output to the folder named after `-o`. That folder is git-ignored, so builds never end up in commits.

---

## Option 1: Folder build

### Self-contained folder (recommended folder option)

```
dotnet publish src/SampleAudition.App -c Release -r win-x64 --self-contained -o publish
```

Output: `publish\SampleAudition.exe` alongside about 270 other files (the .NET runtime, WPF and the app's libraries).

### Framework-dependent folder

```
dotnet publish src/SampleAudition.App -c Release -r win-x64 --self-contained false -o publish-fd
```

Output: `publish-fd\SampleAudition.exe` alongside about 14 files. The PC needs the **.NET 10 Desktop Runtime** (a PC with Visual Studio 2026 already has it). Without it, Windows shows a prompt with a download link when you start the app.

### Using a folder build

- Run `SampleAudition.exe` inside the folder.
- **Keep the folder's contents together.** The exe won't start if it's copied out on its own. Move or copy the *whole folder*, for example to `C:\Tools\SampleAudition`.
- To pin it: right-click `SampleAudition.exe` → **Pin to Start**, or **Show more options → Pin to taskbar**.

---

## Option 2: Single exe build

### Self-contained single exe (recommended overall)

```
dotnet publish src/SampleAudition.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -o publish-exe
```

Output: just `publish-exe\SampleAudition.exe` (about 63 MB).

What the extra options do:

| Option | Why |
| --- | --- |
| `PublishSingleFile=true` | Packs the app and its libraries into the exe |
| `IncludeNativeLibrariesForSelfExtract=true` | Also packs WPF's native graphics libraries; without it they'd sit next to the exe as separate files |
| `EnableCompressionInSingleFile=true` | Compresses the bundle (about 63 MB instead of about 140 MB). Costs a fraction of a second at startup |
| `DebugType=None` | Skips the `.pdb` debugging file that would otherwise be written next to the exe |

### Framework-dependent single exe

```
dotnet publish src/SampleAudition.App -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=None -o publish-exe-fd
```

Output: just `publish-exe-fd\SampleAudition.exe` (about 2 MB). Needs the **.NET 10 Desktop Runtime**, as with the framework-dependent folder.

### Using a single exe

- The exe can live anywhere (Desktop, `C:\Tools`, a USB stick) and can be copied to other PCs on its own.
- On first launch, the self-contained version unpacks its native libraries to a temporary cache folder. Later launches reuse the cache, so the first start is slightly slower than the rest.

---

## Building from Visual Studio instead

1. In Solution Explorer, right-click **SampleAudition.App** → **Publish…**
2. Choose **Folder** as the target, then **Folder** again, and pick an output location. Click **Finish**.
3. On the publish profile page, click **Show all settings** and set:
   - **Configuration:** Release
   - **Target runtime:** win-x64
   - **Deployment mode:** Self-contained (or Framework-dependent)
   - Under **File publish options**: tick **Produce single file** for a single exe. For self-contained single files, also tick **Enable ReadyToRun compilation** if you want slightly faster startup at the cost of a bigger file.
4. Click **Save**, then **Publish**.

Visual Studio remembers the profile, so later builds are a single click on **Publish**.

---

## Updating after code changes

1. Close SampleAudition.
2. Get the latest code: `git pull`
3. Run the same `dotnet publish` command again. It overwrites the previous output.

Your settings (last folder, volume, window layout and so on) live in `%AppData%\SampleAudition\settings.json`, not next to the exe. They carry over between builds and between the folder and exe versions.

---

## Troubleshooting

| Problem | Fix |
| --- | --- |
| `The process cannot access the file … because it is being used by another process` | SampleAudition (or a copy of it) is still running. Close it and publish again. |
| `NETSDK1045: The current .NET SDK does not support targeting .NET 10.0` | Install the .NET 10 SDK, or update Visual Studio to 2026. |
| Starting the app says *"You must install .NET to run this application"* | You used a framework-dependent build on a PC without the .NET 10 Desktop Runtime. Install it from the link shown, or use a self-contained build. |
| Windows SmartScreen says *"Windows protected your PC"* | Normal for unsigned personal apps. Click **More info → Run anyway**. Builds you make on your own PC normally don't trigger this; copies downloaded or moved from elsewhere can. |
| A pinned shortcut still shows the old icon | Windows caches shortcut icons. Unpin and re-pin the exe. |
| The exe was copied out of a folder build and won't start | Folder builds need all their files. Copy the whole folder, or use a single exe build. |
