# SmithGroup structural Revit add-ins

| Add-in | Folder | What it does |
|---|---|---|
| Stud Counter | `StudCounter/` | Fills in Number of studs on W beams, by length or by size |
| Camber Size | `CamberSize/` | Fills in Camber Size on W beams, one fraction value per beam size |
| Beam Support Check | `BeamSupportCheck/` | Checks supporting beams are deeper than (or the same depth as) the beams framing into them; Clear Beam Colors removes the check colors |
| Beam/Brace Force | `BeamBraceForce/` | Fills in Beam/Brace Force using the force nomenclature (H, M, TOR, R, A, T, C, C/T) |
| Opening X Lines | `OpeningXLines/` | Draws diagonal detail lines (an X) across openings in structural floors in plan views |
| Opening Framing | `OpeningFraming/` | Adds beams (W12X26 by default) around floor openings where the nearest beam is more than 2'-0" from the edge, 6" off the edge, spanning between the nearest supports |

Each adds a button to the **SG Structural** ribbon tab in Revit.

Every push to `main` runs the Beam/Brace Force parser tests and the Opening Framing planner tests, then builds all five add-ins for **Revit 2025, 2026 and 2027** on GitHub Actions (`.github/workflows/build.yml`). The compiled files are published to the `dist` branch in `Revit2025/`, `Revit2026/` and `Revit2027/` folders. Each folder has an `Install.bat` that copies the add-ins into `%AppData%\Autodesk\Revit\Addins\<version>`; close Revit before running it.

Revit 2027 add-ins target .NET 10; Revit 2025 and 2026 target .NET 8. To add a version, add it to the `revit` matrix in the workflow.

Stud Counter and Camber Size find steel beams in any shape family, such as `W-Wide Flange` (Revit 2025/2026) or `W Shapes (TC)` (Revit 2027), by steel material and W-shape size names (`Shared/SteelShapes.cs`). Each tool saves its settings per Revit version.

These tools populate parameters and annotation from rules you set. They do not perform design. All values must be reviewed by the engineer of record.
