# Camber Size: Revit add-in

Fills in the **Camber Size** parameter for W-shape beams (the `W-Wide Flange` family by default) using one of two rules:

- **By beam length:** X in. of camber for every Y ft of beam, e.g. 1/4" per 10 ft. You also set:
  - cut length or centerline length
  - the rounding increment (1/8", 1/4" or 1/2") and direction (up, nearest, down)
  - a minimum span: shorter beams get no camber
  - a minimum camber: smaller computed values become no camber
  - an optional maximum camber
- **By beam size:** a table of every W size in scope, with a camber per beam for each size (for example 3/4 or 1 1/4). Enter 0 for no camber; sizes left blank are skipped. Values are remembered between sessions.

The calculation for the length rule is: (length / Y) x X, rounded to the increment, capped at the maximum, then set to no camber if it is below the minimum or the beam is shorter than the minimum span.

You can limit the tool to **composite beams only**, meaning beams whose Number of studs is greater than 0. This pairs with Stud Counter: run Stud Counter first, then Camber Size.

The tool runs on the entire model, the active view or the current selection. Every beam appears in a preview before anything is written, and all changes go into one "Set Camber Size" transaction that a single Undo reverses.

## Writing the value

- Leave "Parameter" blank to write to Revit's built-in **Camber Size** parameter (`STRUCTURAL_CAMBER`), which standard beam tags read. It is a text parameter, so values are written as fractions, e.g. `3/4"` or `1 1/4"`.
- Enter a name to write to a shared or project parameter instead. Text parameters get the fraction text, length parameters get the length, and integer parameters get whole inches.
- "Clear the value on beams that need no camber" blanks out beams that fall below the minimums. With it off, those beams are left alone.
- With "Overwrite" off, beams that already have a camber value are skipped.
- In workshared models, beams borrowed by another user are skipped and flagged.

## Build and install

GitHub Actions builds this together with Stud Counter on every push to `main`. The compiled files are published to the `dist` branch.

To build locally with Revit installed: `dotnet build -c Release -p:RevitVersion=2026`. Close Revit first; the build copies the add-in into `%AppData%\Autodesk\Revit\Addins\2026`.

The button is under **Add-Ins > Structural Tools > Camber Size**.

## Review

This tool fills in a parameter from a rule you set. It does not calculate deflections or design camber. Camber values must come from the engineer of record's design and be checked before documents are issued.
