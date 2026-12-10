# Opening Framing: Revit add-in

Adds beams (W12X26 by default) around openings in structural floors where the existing framing is too far from the opening edge.

## What it does

Run it from a structural or floor plan. For every opening in the floors in that view (sketch holes, shaft openings and floor openings):

1. **Checks each side.** It looks for the nearest beam running parallel to that side, beyond the edge and alongside it. If there is none, or it is more than the **trigger distance** away (default 2'-0", measured from the opening edge to the beam centerline), that side needs a beam.
2. **Places the new beam** at the **offset** from the edge (default 6", to the new beam's centerline).
3. **Spans it between supports.** Each new beam runs between the nearest beams crossing its line on either side of the opening, whether existing or just added.
4. **Shortest span first.** Beams are placed one at a time, shortest span first. Headers spanning between existing beams therefore go in before trimmers that frame into them.

For example, with long beams east and west of an opening, a W18 just south of it and nothing to the north:

- a north header spans between the east and west beams
- a west trimmer then spans from the W18 to the new header

Without the W18, a south header is added second and the trimmer third. If the east beam is also more than 2'-0" away, an east trimmer is added fourth.

New beams match the top of steel of the beams they frame into: same reference level, z-justification and offset. A side that needs a beam but has no supporting beam at one end is listed in the preview and skipped.

## Options

| Option | Default |
|---|---|
| Openings: all floors in the view, or only selected floors | All in view |
| Ignore openings smaller than | 1'-0" (largest dimension) |
| Trigger distance | 2'-0" |
| Offset from opening edge | 6" |
| Beam type | W12X26 (any framing type can be chosen) |

Distances take feet and inches (`2'-0"`, `2' 6"`, `24"`, `6"`). A bare number is read in the field's own unit: feet for the trigger and minimum size, inches for the offset. Settings are remembered per Revit version.

Every beam is previewed before anything is placed. All beams go in as one "Opening Framing" transaction, so a single Undo removes them. Afterwards the new beams are selected in Revit so you can review them.

## Notes

- Openings are treated as rectangles aligned to their longest straight edge. Round or irregular openings use that bounding rectangle.
- Beams considered as supports are structural framing beams with straight location lines, up to 4 ft below the slab top.
- `OpeningFramingTests/` checks the placement rules against the examples above on every GitHub build.

## Review

The tool places framing by rule. Member sizes, connections and the need for framing at each opening are design decisions and must be checked by the engineer of record.
