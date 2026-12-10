# Beam/Brace Force: Revit add-in

Fills in the **Beam/Brace Force** text parameter on structural framing (beams, braces or both) using the SmithGroup **Beam and Brace Force Nomenclature**. The beam tag adds the parentheses; this tool writes the text inside them.

## Entering a force

Type the force letter, then the number. Units are added for you, and the value is written in the legend's format:

| You type | Written as | Meaning |
|---|---|---|
| `H 8` | `H = 8K` | Horizontal force |
| `M 40` | `M = 40K-FT` | Beam design moment |
| `TOR 12` | `TOR = 12K-FT` | Beam design reaction (torsion) |
| `R 25` | `R = 25K` | Beam design reaction (shear) |
| `A 15` | `A = 15K` | Beam design reaction (axial) |
| `T 20` | `T = -20K` | Tension brace design force (axial) |
| `C 30` | `C = +30K` | Compression brace design force (axial) |
| `C/T 30` | `C/T = +/-30K` | Brace design force (axial), equal |
| `C/T 30/20` | `C/T = +30K / -20K` | Brace design force (axial), compression / tension |

- Spacing, case, `=` and units are optional when typing: `r=25`, `R25k` and `R = 25K` all give `R = 25K`.
- Units are checked against the legend. Typing `M 40K` is rejected because moments are in K-FT.
- T is always written negative and C always positive. C/T with two different values is written compression first.
- `T/C`, `CT` and `TC` are read as `C/T`, matching the corrected legend.
- Type `CLEAR` to blank the value.

## Two ways to apply

- **Same force for all members in scope:** one entry applied to every member. Handy with **Selected members**.
- **By member size:** a table of every size in scope, with one entry per size. Sizes left blank are not changed. Entries are remembered.

## Scope and options

- **Current view**, **Selected members** or **Entire project**. If members are selected when the tool starts, it opens set to Selected members.
- Include **Beams**, **Braces** or both. **Steel members only** (on by default) finds steel framing in any shape family, such as `W-Wide Flange`, `W Shapes (TC)` or HSS, whatever the family is called. A family-name filter is optional.
- The parameter name defaults to `Beam/Brace Force` and can be changed. It must be a text instance parameter; any other type is flagged in the preview and left untouched.
- With "Overwrite" off, members that already have a value are skipped. Members borrowed by another user are skipped and flagged.
- Every member is previewed before anything is written. All changes go into one "Set Beam/Brace Force" transaction, so a single Undo reverses them.

## Tests

`ForceFormatTests/` checks the entry parser against the legend on every GitHub build. The build stops if any check fails.

## Review

This tool formats and writes values you enter. It does not calculate forces. All forces must come from the engineer of record's design and be checked before documents are issued.
