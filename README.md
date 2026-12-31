# Duplicate File Finder

A Windows desktop app (WPF, .NET 10) to find and remove **duplicate files**, **similar photos** and **similar videos**. Its six pages are Home, Duplicate Files, Similar Photos, Similar Videos, Settings and Help. The project is available at the [official GitHub repository](https://github.com/sandrogiacom/DuplicateFileFinder).

Everything runs locally on your PC. The app never uploads file names or contents. The interface is available in English (United States) and Portuguese (Brazil).

## Security and agent guidance

- [Security Policy](SECURITY.md): vulnerability-reporting status and security considerations.
- [Agent Instructions](AGENTS.md): repository-specific safety and test guidance.

## Features

### Duplicate Files
- **Compare by** (in the folder picker or Settings):
  - **Same Content** (default) finds exact copies by content: files are grouped by size, then a quick SHA-256 of the first 16 KB is compared, and finally the full SHA-256. Only files with matching candidates are fully hashed.
  - **Same File Name** groups files that have the same name and extension (case-insensitive) anywhere in the scanned folders, even when their content differs.
  - **Same Name, Any Extension** groups files whose base name matches without the extension — for example `report.docx`, `report.pdf` and `report.png` are listed together.
- Groups on the left (one copy recommended to **KEEP**), copies of the selected group on the right.
- Group check box selects every copy except the recommended one (oldest creation time, then earliest modification time, shortest path, name).
- **Filter**: All Files, Documents, Images, Videos, Others. **Sort**: Accessed Time, File Name, File Size, Number of Duplicates, Created Time, Modified Time — ascending or descending.
- Per-file check boxes, **Select All** (three-state), **Select Copies** / **Unselect All**.
- Context menu on every file (right-click or the `...` button): Open File, Open File Location, Move to Recycle Bin, **Delete Permanently**. Double-click opens the file.
- Header statistics: duplicates found, total file size, selected count and selected size.
- Empty files and files below the minimum size (Settings) are ignored in every compare mode.

### Similar Photos
- **Match level** (in the folder picker or Settings): **Slightly Similar** (default, threshold 12), **Somewhat Similar** (threshold 8), **Very Similar** (threshold 4) and **Identical**. *Identical* does not use the visual signature: it groups only photos whose complete content is byte-for-byte identical (SHA-256), so resized, re-saved or brightened copies are not included. Moving either slider in Settings produces a custom level (shown as *Custom*).
- Every supported image (JPEG, PNG, BMP, GIF, TIFF, WebP — anything Windows can decode) gets a **visual signature**: a 64-bit perceptual difference hash (dHash) of the image and its average RGB color.
- Photos are compared with a BK-tree and grouped when both the hash distance and the color distance are within the thresholds of the selected level. This catches resized, re-compressed, brightened or slightly edited copies even with different names, formats or dimensions.
- Groups are expanded by default and can be collapsed with the chevron. Tiles show a thumbnail, resolution, a bit depth, size, and a **BEST** badge on the highest-quality file (resolution, then bit depth, then file size).
- Detail pane with larger preview, file name, path, Type, Size, Created, Modified, Dimension and Bit-Depth, plus Open File / Open Location.
- Per-thumbnail context menu: Open File, Open File Location, Move to Recycle Bin, **Delete Permanently**.
- **Auto Select** keeps the best photo of each group and selects the others; **Unselect All** clears everything. Sort by Accessed Time, File Name, File Size, Number of Duplicates, Created Time, Modified Time, Width or Height.

### Similar Videos
- Requires **FFmpeg** (`ffmpeg.exe` and `ffprobe.exe`). Three frames are extracted from every video (at 20%, 50% and 80% of its length) and compared with the same visual signature used for photos; `ffprobe` supplies resolution, frame rate and length.
- **Match level** (in the folder picker or Settings): each level sets both the frame threshold and the allowed difference in length — **Slightly Similar** (threshold 12, length within ±5 s), **Somewhat Similar** (default, threshold 8, ±2 s), **Very Similar** (threshold 4, ±1 s) and **Identical** (only videos whose complete content is byte-for-byte identical, SHA-256). Two videos are grouped only when all sampled frames are visually close **and** their lengths are within the tolerance; changing a slider in Settings switches the level to *Custom*.
- Same group / tile / detail-pane experience as Similar Photos, including preview frame, Resolution, Frame Rate, Length, Size and dates, plus the same per-thumbnail context menu (Open File, Open File Location, Move to Recycle Bin, Delete Permanently).
- FFmpeg is searched on the `PATH`. If it is installed elsewhere, point **Settings → Similar Videos → FFmpeg folder** to the folder that contains `ffmpeg.exe` and `ffprobe.exe` (for example `winget install Gyan.FFmpeg`).

### Selection and cleaning
- Footer of every results view: a **Recycle Bin / Delete Permanently** segmented switch and the action button (its color and label follow the chosen method).
- **Clean** moves the selected files to the Windows Recycle Bin, where they can be restored when supported.
- **Delete Permanently** deletes selected files directly, without overwriting their contents or sending them to the Recycle Bin. **This cannot be undone by the app and does not guarantee secure data erasure.**
- Every individual and batch removal requires explicit confirmation, regardless of the removal method or saved settings. Individual dialogs identify the file and size; batch dialogs show the selected count and total size. Canceling leaves files, results and selection unchanged; failures are summarised and the files stay in the list.
- After a removal, groups with fewer than two remaining files disappear automatically and the statistics are updated.

### Settings
- **Appearance**: Light, Dark or System (follows the Windows app theme). The whole UI switches instantly.
- **Interface language** (`Settings → Interface language` / `Configurações → Idioma da interface`): choose **Português (Brasil)** or **English (United States)**. The change takes effect immediately and the choice is saved per user. When no language preference is saved, the app uses Portuguese (Brazil) if the Windows display language is Portuguese (including Portugal), and English (United States) otherwise. **Reset to Defaults** restores this automatic language selection along with the other defaults.
- **Duplicate Files**: compare by Same Content, Same File Name or Same Name, Any Extension.
- **Scanning**: minimum file size for duplicates (KB), include hidden and system files.
- **Similar Photos**: match level cards (Slightly Similar / Somewhat Similar / Very Similar / Identical) with a summary of the active level, plus fine-tuning sliders for similarity threshold (0–20, default 12, lower is stricter) and color tolerance (0–96, default 24, 0 disables the color check). The sliders are disabled while *Identical* is selected.
- **Similar Videos**: match level cards (Slightly Similar ±5 s / Somewhat Similar ±2 s / Very Similar ±1 s / Identical) that set the frame threshold and duration tolerance together, plus fine-tuning sliders for similarity threshold (0–20, default 8), duration tolerance (0–15 s, default 2 s; 0 requires the same length) and color tolerance (0–96, default 24), and the FFmpeg folder with a live status line.
- **Cleaning & Safety**: confirmation is always required; permanent delete removes files directly without overwriting their contents.
- **Open Folder** opens the settings folder; **Open log file** opens the current application log; **Reset to Defaults** restores the defaults with confirmation.
- Changes are saved automatically to `%LocalAppData%\DuplicateFileFinder\settings.json`.

### Help
- Help page with a quick start and step-by-step explanations for each mode, cleaning methods and troubleshooting.

## Requirements

- Windows 10 or 11 (x64).
- To build: .NET 10 SDK (the project targets `net10.0-windows` with WPF; there are **no NuGet dependencies**).
- To run the pre-built executable: the .NET 10 Desktop Runtime, or use the self-contained build described below.
- Optional, for Similar Videos only: FFmpeg (`ffmpeg.exe` and `ffprobe.exe` on the `PATH` or configured in Settings).

## Build and run

```powershell
# Run from source (Debug)
dotnet run --project src\DuplicateFileFinder\DuplicateFileFinder.csproj

# Release build
dotnet build src\DuplicateFileFinder\DuplicateFileFinder.csproj -c Release
```

The Debug/Release output is `src\DuplicateFileFinder\bin\<Configuration>\net10.0-windows\DuplicateFileFinder.exe`.

### Publish a standalone folder

```powershell
# Self-contained single-file executable (no .NET runtime needed on the target PC)
dotnet publish src\DuplicateFileFinder\DuplicateFileFinder.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist\DuplicateFileFinder-win-x64
```

## GitHub Releases

Releases are created manually from **Actions → Release → Run workflow** on the repository's default branch. Select `patch` (the default), `minor` or `major`; the workflow increments the `Version` in `src\DuplicateFileFinder\DuplicateFileFinder.csproj`, then builds and runs the smoke tests before publishing a self-contained Windows x64 executable. On success, it pushes the version commit and matching `vX.Y.Z` tag atomically and creates a GitHub Release with generated notes. The release includes only `DuplicateFileFinder-vX.Y.Z-win-x64.exe`; FFmpeg is optional and is not bundled.

The workflow requests `contents: write` for `GITHUB_TOKEN`. In **Settings → Actions → General → Workflow permissions**, the repository or organization must allow the workflow token to write contents. The default branch must also allow this workflow to push a direct commit; branch protections that require a pull request or block Actions writes are not bypassed, so the run will fail instead of publishing. A user who can manually run workflows should start the release from the current default-branch tip.

If the run fails before the atomic push, no release commit or tag is published; review the failed step, resolve the issue, and start a new run from the updated default branch. If the run reports that the branch advanced or a tag already exists, first inspect the branch and tag in the repository rather than retrying against stale state.

If GitHub Release creation fails **after** the commit and tag were pushed, do not rerun the workflow or choose another increment. The failed run's summary records the tag and version commit, and the run uploads the exact executable as a `release-recovery-vX.Y.Z` artifact for 14 days when possible. Download that artifact and, from an authenticated checkout of the repository, finish publishing the same tag with:

```powershell
gh release create vX.Y.Z .\DuplicateFileFinder-vX.Y.Z-win-x64.exe --title vX.Y.Z --verify-tag --generate-notes
```

The command requires `gh` authenticated with permission to create releases. If the recovery artifact could not be uploaded, use a clean checkout of the exact existing tag, run the standalone publish command above with `-o` set to a new, empty output folder, and rename the resulting `DuplicateFileFinder.exe` to `DuplicateFileFinder-vX.Y.Z-win-x64.exe` before running the same `gh release create` command. Do not overwrite an existing tag or release.

## Tests and sample data

`tests\SmokeTests` is a small console harness (no test framework packages) that exercises scanning and removal services, settings compatibility, and the real removal-command flows, including confirmation, refusal, legacy settings and selection handling. It also checks language selection and localization (including Windows-language fallback and catalog parity), settings persistence and reset, and local rolling-log behavior (rotation, restart and concurrent writes) in `tests\SmokeTests\Program.cs`. Video smoke coverage requires `ffmpeg.exe` on `PATH` and is skipped when it is not found.

```powershell
# Run the smoke tests
dotnet run --project tests\SmokeTests\SmokeTests.csproj

# Recreate a sample folder tree for manual testing/demos (documents with copies, photos with resized/re-compressed copies, videos rendered with FFmpeg)
dotnet run --project tests\SmokeTests\SmokeTests.csproj -- --make-fixtures "$env:TEMP\opencode\dffdata"
```

## Keyboard and mouse tips

- **Double-click** a file row (Duplicate Files) or a thumbnail (Similar Photos/Videos) to open the file with its default app.
- **Right-click** a row/thumbnail, or click the `...` button, for Open File, Open File Location, Move to Recycle Bin and Delete Permanently (single-file removal always asks for confirmation).
- **Enter** confirms the default button in dialogs; **Esc** cancels.
- Hold the mouse over controls with a dotted underline or an `i` hint to see tooltips explaining the action.
- The tree/list views scroll with the mouse wheel; the Settings and Help pages scroll as a whole.

## Project structure

```
src\DuplicateFileFinder\
  App.xaml(.cs)            Application resources: converters, merged themes and icon geometries
  Assets\app.ico           Application icon
  Controls\                Icon control (Bootstrap Icons geometries) and FileTypeIcon
  Converters\              Value converters used by the views
  Models\                  Settings, comparison presets, enums, file classification, FileItem, ScanFolder
  Resources\Icons.xaml     Icon geometries generated by tools\generate-icons.ps1
  Resources\Strings.resx, Strings.pt-BR.resx  English and Brazilian Portuguese UI catalogs
  Services\                Hashing, scans, image/video helpers, shell, file removal, settings, LocalizationService, RollingFileLog
  Themes\                  Light.xaml, Dark.xaml, Controls.xaml (control templates and styles)
  ViewModels\              MainViewModel, ModeSessionViewModel, GroupViewModel, items, commands
  Views\                   MainWindow, Home, mode host (ModeView), folder picker, scanning, duplicate results, similar results, settings, help, confirmation dialog
tests\SmokeTests\          Console smoke tests and fixture generator
tools\                     Icon generation scripts (generate-icons.ps1, make-icon.ps1)
```

### How the scanning works

| Mode | Pipeline |
| --- | --- |
| Duplicate Files — Same Content | Enumerate files (optional subfolders, hidden/system filter, minimum size) → group by size → quick SHA-256 (first 16 KB) → full SHA-256 → groups with 2+ files. The recommended copy is the oldest created file (ties: modified time, path length, name). |
| Duplicate Files — Same File Name / Same Name, Any Extension | Enumerate files with the same filters → group by file name (with or without the extension, case-insensitive) → groups with 2+ files; file content is not compared. Same recommendation rule. |
| Similar Photos | Enumerate images → **Identical**: full SHA-256 of every file, byte-for-byte groups. Otherwise → decode at reduced size on a dedicated STA thread pool → 9×8 grayscale difference hash + average RGB → BK-tree lookup with Hamming distance ≤ threshold and color distance ≤ tolerance → connected groups. Highest-quality file = largest pixel count, then bit depth, then file size. |
| Similar Videos | Locate FFmpeg/FFprobe → **Identical**: probe + full SHA-256 of every file, byte-for-byte groups. Otherwise → probe resolution, frame rate, length → extract three frames at 20/50/80% → hash and compare each frame (average distance and color tolerance) → accept a pair only when the lengths are also within the duration tolerance → connected groups. Quality ranking: resolution, frame rate, file size, length. |

Long scans show the current stage and file and can be cancelled at any time without touching any file.

## Notes and limitations

- **Permanent delete** deletes the selected file directly without overwriting it or sending it to the Recycle Bin. It cannot be undone by the app and is not secure erasure: SSD wear leveling, cloud sync, version history, journaling file systems and network shares may retain data or copies. Keep backups of files you may need; encrypt data before storing it if it must remain unrecoverable. The Recycle Bin is unavailable on some network or removable drives; files that Windows refuses to recycle are reported after the operation and stay in the list (choose Delete Permanently to remove them instead).
- Files that are open/locked, read-only, or in folders you cannot modify are reported after the operation and remain in the list.
- Similar Photos compares what the image looks like; very heavy crops or rotations may not be grouped. Pick a stricter match level (or lower the threshold and color tolerance in Settings) if groups are too loose, or a looser level if real copies are missed. *Identical* (for photos and videos) requires the complete file to be byte-for-byte equal, so a re-saved copy with different metadata is not grouped.
- Similar Videos needs audio-less or audio-bearing videos alike — only video frames are sampled; two unrelated videos with identical static title cards and lengths inside the tolerance may be considered similar. Use *Very Similar* or *Identical*, or lower the duration tolerance, to make video matching stricter.
- Settings are stored per user in `%LocalAppData%\DuplicateFileFinder\settings.json`; delete that file to start from defaults.
