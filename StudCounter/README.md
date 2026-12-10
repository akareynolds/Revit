# Stud Counter: Revit add-in

Fills in the **Number of studs** parameter for W-shape beams in any steel shape family (`W-Wide Flange`, `W Shapes (TC)` in Revit 2027, or any other), recognized by steel material and W-shape size names rather than a family name. A "Wide flange (W) shapes only" option is on by default, and an optional family-name filter can narrow it further using one of two rules:

- **By beam length:** N studs for every L ft of beam, e.g. 1 per 1 ft. Choose cut length or centerline length, how to round (up, nearest, down), a minimum count, and whether to round up to an even number.
- **By beam size:** a table of every W size in scope, with a stud count per beam for each size. Sizes left blank are skipped. Counts are remembered between sessions.

The tool runs on the entire model, the active view, or the current selection. If framing is selected when you start it, it opens set to the current selection. Every beam appears in a preview with its current and new value before anything is written. All changes go into one transaction, "Set Number of Studs", so a single Undo reverses them.

## Files

| File | Purpose |
|---|---|
| `StudCounter.csproj` | Project file. Builds for any Revit version via `-p:RevitVersion=YYYY` |
| `StudCounter.addin` | Revit manifest (loads the ribbon button) |
| `App.cs` | Ribbon button (SG Structural tab > Beam Data panel) and the external command |
| `StudEngine.cs` | Beam collection, length, stud calculation, parameter read/write |
| `StudSettings.cs` | Options, saved to `%AppData%\SmithGroup\StudCounter\settings.txt` |
| `StudWindow.xaml(.cs)` | The dialog |

## Build and install

You need the .NET 8 SDK (Visual Studio 2022 includes it) and Revit installed on the same machine. The project references `RevitAPI.dll` and `RevitAPIUI.dll` from `C:\Program Files\Autodesk\Revit <version>`.

1. Close Revit.
2. In this folder, run:
   ```
   dotnet build -c Release -p:RevitVersion=2026
   ```
   Replace 2026 with your Revit version. Versions 2025 and later build for .NET 8. Versions 2024 and earlier build for .NET Framework 4.8 and also need the .NET Framework 4.8 Developer Pack.
3. The build copies `StudCounter.addin` and `StudCounter\StudCounter.dll` into `%AppData%\Autodesk\Revit\Addins\<version>`.
4. Start Revit and choose **Always Load** when prompted. The button is under **SG Structural** tab > **Number of Studs**.

For newer Revit releases, check which .NET version Autodesk requires and adjust `TargetFramework` in the `.csproj` if it differs from .NET 8.

## Behavior notes

- **Parameter:** leave "Parameter" blank to write to Revit's built-in `Number of studs` (`STRUCTURAL_NUMBER_OF_STUDS`), which standard beam tags read. Enter a name to write to a shared or project parameter instead. Integer, text and number parameters are all handled.
- **Overwrite off:** beams that already have a value other than 0 are left alone and marked in the preview.
- **Workshared models:** beams borrowed by another user are skipped and marked "Borrowed by another user". All other beams still update.
- **Beams only:** excludes braces and other non-beam framing in the same family.
- **Length rule:** the count is (length / L) x N, then rounded, then raised to even if that option is on, then raised to the minimum. No end distances are deducted. If your rule uses a stud spacing with edge distances, change `StudEngine.Compute`.

## Review

This tool fills in a parameter from a rule you set. It does not do composite beam design. Stud counts must come from the engineer of record's design and be checked before documents are issued.
