---
name: update-app-icon
description: >-
  Update the SillyMIDI application icon across Windows (.ico + embedded PNGs),
  Linux/Velopack (logo.png), Avalonia in-app UI (logo-128.png / logo-256.png),
  and Android (legacy, round, adaptive foreground, and Material You monochrome
  mipmap resources). Use whenever the user provides a new icon/logo PNG to
  replace the app icon.
---

# Update SillyMIDI App Icon

A repeatable recipe to regenerate and verify all icon assets from a single square RGBA master PNG (typically 1000×1000).

## Quick Workflow

1. **Generate all assets & preview contact sheet** using the bundled script (Python 3 + Pillow; no numpy required):
   ```powershell
   python .agents/skills/update-app-icon/scripts/generate_icons.py "<path-to-new-icon.png>" --preview "<scratch-dir>\icon-preview.png"
   ```
   Optional flags if the new icon has a different background or proportions:
   - `--bg "#25566F"` — Override background color (default: auto-sampled from `(500, 10)` on the icon).
   - `--fg-scale 0.576` — Fraction of the 1080×1080 adaptive canvas occupied by the extracted foreground (keep inside the 66 dp safe-zone circle; ~`0.576` leaves clean margin inside the 72 dp viewport).
   - `--round-scale 0.80` — Fraction of the legacy round icon occupied by the extracted foreground.
   - `--update-bg-xml` — Automatically update `src/SillyMIDI.Android/Resources/values/ic_launcher_background.xml` to match `--bg` / auto-sampled background.

2. **Visually inspect `<scratch-dir>\icon-preview.png`** with `read_file`:
   - Check `logo.ico` frames (16–256 px) on both dark and light strips for clarity and crisp edges.
   - Check `Foreground Only` on the checkerboard for **zero background color haloing** and confirm the silhouette sits cleanly inside the red 66 dp safe-zone ring (or at least well inside the blue 72 dp viewport).
   - Check `Adaptive (Circle)` and `Adaptive (Rounded)` for clipping or off-center padding.
   - Check `Monochrome (Light)` and `Monochrome (Dark)` for clean cutout details.
   - If the icon shape or color palette changed significantly and monochrome cutouts look wrong, adjust the saturation ramp in `make_monochrome()` inside `scripts/generate_icons.py` (currently ramps saturation `50..82` to transparent).

3. **Confirm project wiring (already set up — only re-check if files moved)**:
   - `Assets/logo.png` — Master 1000×1000 PNG (used by Linux Velopack in `.github/workflows/build-and-publish.yml`).
   - `Assets/logo-128.png` & `Assets/logo-256.png` — Embedded as `AvaloniaResource` in `src/SillyMIDI.Core/SillyMIDI.Core.csproj`:
     - `logo-256.png` → `MainView.axaml` splash (64 dp), `LoginView.axaml` (64 dp), `MainWindow.axaml` default `Icon` (Linux/X11 & previewer).
     - `logo-128.png` → `MainView.axaml` nav rail (32 dp), `SettingsView.axaml` (40 dp).
   - `Assets/logo.ico` — 9-frame Vista+ ICO (`256` PNG + `128, 64, 48, 40, 32, 24, 20, 16` uncompressed 32-bit BGRA BMP/DIB with 1-bit AND mask, ordered high-to-low):
     - Embedded in `SillyMIDI.Windows.csproj` via `<ApplicationIcon>..\..\Assets\logo.ico</ApplicationIcon>`.
     - Embedded in `SillyMIDI.Core.csproj` and loaded at runtime on Windows by `MainWindow.ApplyPlatformWindowIcon()` in `src/SillyMIDI.Core/Views/MainWindow.axaml.cs`.
   - `src/SillyMIDI.Android/Resources/`:
     - `mipmap-{mdpi,hdpi,xhdpi,xxhdpi,xxxhdpi}/ic_launcher.png` (`48, 72, 96, 144, 192`)
     - `mipmap-{mdpi,hdpi,xhdpi,xxhdpi,xxxhdpi}/ic_launcher_round.png` (`48, 72, 96, 144, 192`)
     - `mipmap-{mdpi,hdpi,xhdpi,xxhdpi,xxxhdpi}/ic_launcher_foreground.png` (`108, 162, 216, 324, 432`)
     - `mipmap-{mdpi,hdpi,xhdpi,xxhdpi,xxxhdpi}/ic_launcher_monochrome.png` (`108, 162, 216, 324, 432`)
     - `mipmap-anydpi-v26/ic_launcher.xml` & `ic_launcher_round.xml`
     - `values/ic_launcher_background.xml` (update hex color if the background changed!)
     - `AndroidManifest.xml` & `MainActivity.cs` already reference `@mipmap/ic_launcher` and `@mipmap/ic_launcher_round`.

4. **Verify builds & tests**:
   The generator script already asserts the binary structure of `logo.ico` and dimensions of all generated PNGs. Verify the projects still compile and pass tests:
   ```powershell
   dotnet build src/SillyMIDI.Windows/SillyMIDI.Windows.csproj -c Release -p:PublishAot=false --nologo
   dotnet build src/SillyMIDI.Linux/SillyMIDI.Linux.csproj -c Release -p:PublishAot=false --nologo
   dotnet test src/SillyMIDI.Tests/SillyMIDI.Tests.csproj -c Release --nologo
   dotnet build src/SillyMIDI.Android/SillyMIDI.Android.csproj -c Release --nologo
   ```
   *(Note: Android Release build runs `dotnet-illink` trimming and takes ~3–4 minutes.)*

5. **Check `git status`** to ensure no stray temp files remain inside the repo (like `logo.ico.tmp` or preview images).

## Known Gotchas

- **Windows `logo.ico` lock (`PermissionError` / `OSError: [Errno 22]`):**
  Windows Explorer's Thumbnail Cache `COM Surrogate` (`dllhost.exe /Processid:{AB8902B4-09CA-4BB6-B78D-A8F59079A8D5}`) occasionally leaks a read-only handle on `Assets\logo.ico`. If writing `logo.ico` fails with access denied:
  ```powershell
  Get-CimInstance Win32_Process -Filter "Name='dllhost.exe'" |
    Where-Object { $_.CommandLine -like '*{AB8902B4-09CA-4BB6-B78D-A8F59079A8D5}*' } |
    Select-Object ProcessId, CommandLine
  ```
  Verify it is the thumbnail cache process (or confirm via Restart Manager `rstrtmgr.dll`), stop that `dllhost.exe` instance (Windows restarts it automatically on demand), and re-run the script.
- **Do not use Pillow's default `im.save(..., format="ICO")`**: it writes PNG payloads for *all* sizes, whereas Vista+ Win32 expects uncompressed 32-bit BGRA BMP/DIB for `16–128` and PNG only for `256`. Always use the bundled script's custom writer.
- **Do not embed the 1000×1000 `Assets/logo.png` in `SillyMIDI.Core.csproj`**: use `logo-128.png` and `logo-256.png` to keep runtime memory and package size small.
- **`SillyMIDI.MusicAssistant` submodule**: grep hits for `assets/logo.png` inside `src/SillyMIDI.MusicAssistant/` are unrelated docfx/solution assets—leave them untouched.
