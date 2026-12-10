# Camber Size: Revit add-in

Fills in the **Camber Size** parameter for W-shape beams in any steel shape family (`W-Wide Flange`, `W Shapes (TC)` in Revit 2027, or any other), recognized by steel material and W-shape size names rather than a family name. A "Wide flange (W) shapes only" option is on by default, and an optional family-name filter can narrow it further from a simple table: one camber value per beam size.

## Using it

1. Click **SG Structural** tab > **Camber Size**.
2. Choose which beams to update: **Current view**, **Selected beams** or **Entire project**. If beams are selected when you start the tool, it opens set to Selected beams.
3. The table lists every W size in that scope, with how many beams of each. Type a camber for each size you want to set.
4. Check the preview, then click **Apply**. All changes go into one "Set Camber Size" transaction, so a single Undo reverses them.

## Entering camber

Camber is always stored **as a fraction, in inches**. Enter it as a fraction, or as a decimal and the tool converts it:

| You want | Enter |
|---|---|
| 3/4 in. | `3/4` |
| 1 in. | `1` |
| 1.25 in. | `1 1/4` |
| 1.5 in. | `1 1/2` or `1.5` (converted to `1 1/2"`) |

- Decimals are converted to the nearest 1/16" and shown as a fraction in the table. The status line lists each conversion, and flags any value that had to be rounded (for example 1.3 becomes 1 5/16").
- The inch mark (`"`) is optional.
- Enter `0` to clear the camber on every beam of that size. Sizes left blank are not changed.
- Values are written to Revit's built-in **Camber Size** parameter as text, e.g. `1 1/2"`, which standard beam tags read.
- Entries are remembered for next time.

## Other behavior

- With "Overwrite" off, beams that already have a camber value are skipped.
- In workshared models, beams borrowed by another user are skipped and flagged.
- Only beams are included; braces and other framing in the same family are skipped.

## Build and install

GitHub Actions builds this together with Stud Counter on every push to `main`, and publishes the compiled files to the `dist` branch.

To build locally with Revit installed: `dotnet build -c Release -p:RevitVersion=2026`. Close Revit first; the build copies the add-in into `%AppData%\Autodesk\Revit\Addins\2026`.

## Review

This tool fills in a parameter from the values you enter. It does not calculate deflections or design camber. Camber values must come from the engineer of record's design and be checked before documents are issued.
