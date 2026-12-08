# SmithGroup structural Revit add-ins

| Add-in | Folder | What it does |
|---|---|---|
| Stud Counter | `StudCounter/` | Fills in Number of studs on W beams, by length or by size |
| Camber Size | `CamberSize/` | Fills in Camber Size on W beams, one fraction value per beam size |
| Beam/Brace Force | `BeamBraceForce/` | Fills in Beam/Brace Force using the force nomenclature (H, M, TOR, R, A, T, C, C/T) |

Each adds a button to **Add-Ins > Structural Tools** in Revit.

Every push to `main` builds all three add-ins and runs the Beam/Brace Force parser tests for Revit 2026 on GitHub Actions (`.github/workflows/build.yml`). The compiled `.dll` and `.addin` files are published to the `dist` branch. To install them, copy the contents of `dist` into `%AppData%\Autodesk\Revit\Addins\2026`.

To build for another Revit version, add it to the `revit` matrix in the workflow. Revit 2025 and later build for .NET 8; Revit 2024 and earlier build for .NET Framework 4.8.

These tools populate parameters from rules you set. They do not perform design. All values must be reviewed by the engineer of record.
