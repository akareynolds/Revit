# Opening X Lines

Draws two diagonal detail lines (an X) across each opening in the structural floors shown in the plan views you choose.
The button is on the **SG Structural** tab, in the **Annotation** panel.

## What it finds
It reads the holes in each floor's top face, so it picks up openings made any of these ways: inner loops in the
floor sketch, shaft openings, and floor openings (by face or vertical).

- Four-sided openings, including skewed ones, get lines from corner to corner.
- Round and many-sided openings get the diagonals of their bounding rectangle, trimmed to the opening edge.
- Holes cut by a joined column or wall are skipped.

## Dialog
- **Plan views:** a filterable list. The active view is checked by default.
- **Line style:** defaults to `<Lines>`. Only styles a detail line can use are listed.
- **Options:** structural floors only, only floors on each view's level, skip openings that already have X lines,
  only the floors selected before running, and a minimum opening size.

The whole run is one undo (Ctrl+Z). Re-running won't create duplicate lines.

## Limits
- The lines are plain detail lines. They don't follow an opening that moves or changes size, so delete the old X and run the tool again.
- Floors in linked models aren't processed.
