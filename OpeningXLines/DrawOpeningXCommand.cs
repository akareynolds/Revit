using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace OpeningXLines
{
    [Transaction(TransactionMode.Manual)]
    public class DrawOpeningXCommand : IExternalCommand
    {
        private const double MatchTolerance = 0.01; // ft (~1/8") for "X already drawn" check

        // Remembered between runs in the same Revit session
        private static string _lastStyle;
        private static bool _lastStructuralOnly = true;
        private static bool _lastLevelOnly = true;
        private static bool _lastSkipExisting = true;
        private static decimal _lastMinSize = 0;

        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            UIDocument uidoc = commandData.Application.ActiveUIDocument;
            if (uidoc == null)
            {
                message = "Open a project model first.";
                return Result.Failed;
            }

            Document doc = uidoc.Document;
            if (doc.IsFamilyDocument)
            {
                TaskDialog.Show("Opening X Lines", "This tool runs in a project model, not the Family Editor.");
                return Result.Cancelled;
            }

            // ---- Plan views the user can choose from ----
            List<ViewPlan> planViews = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewPlan))
                .Cast<ViewPlan>()
                .Where(v => !v.IsTemplate && v.GenLevel != null &&
                            (v.ViewType == ViewType.EngineeringPlan || v.ViewType == ViewType.FloorPlan))
                .OrderBy(v => v.GenLevel.ProjectElevation)
                .ThenBy(v => v.Name)
                .ToList();

            if (planViews.Count == 0)
            {
                TaskDialog.Show("Opening X Lines", "No structural or floor plan views were found in this model.");
                return Result.Cancelled;
            }

            // ---- Line styles that a detail line can actually use ----
            Dictionary<string, GraphicsStyle> styles = GetDetailLineStyles(doc, planViews);
            if (styles.Count == 0)
            {
                TaskDialog.Show("Opening X Lines", "Could not read the line styles in this model.");
                return Result.Failed;
            }

            // ---- Floors selected before running (optional filter) ----
            HashSet<long> selectedFloorIds = uidoc.Selection.GetElementIds()
                .Where(id => doc.GetElement(id) is Floor)
                .Select(id => id.Value)
                .ToHashSet();

            // ---- Dialog ----
            ElementId activeId = uidoc.ActiveView?.Id ?? ElementId.InvalidElementId;
            var opts = new DialogOptions
            {
                LineStyles = styles.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList(),
                LineStyle = PickDefaultStyle(styles.Keys),
                StructuralOnly = _lastStructuralOnly,
                LevelOnly = _lastLevelOnly,
                SkipExisting = _lastSkipExisting,
                MinSizeInches = _lastMinSize,
                SelectedFloorCount = selectedFloorIds.Count,
                SelectedOnly = selectedFloorIds.Count > 0
            };
            foreach (ViewPlan v in planViews)
            {
                string kind = v.ViewType == ViewType.EngineeringPlan ? "Structural Plan" : "Floor Plan";
                opts.Views.Add(new ViewItem { Id = v.Id.Value, Label = $"{kind}: {v.Name}", IsActive = v.Id == activeId });
            }
            if (opts.Views.Any(x => x.IsActive))
                opts.CheckedViewIds.Add(opts.Views.First(x => x.IsActive).Id);

            using (var form = new OptionsForm(opts))
            {
                if (form.ShowDialog(new WindowHandle(commandData.Application.MainWindowHandle))
                    != System.Windows.Forms.DialogResult.OK)
                    return Result.Cancelled;
            }

            _lastStyle = opts.LineStyle;
            _lastStructuralOnly = opts.StructuralOnly;
            _lastLevelOnly = opts.LevelOnly;
            _lastSkipExisting = opts.SkipExisting;
            _lastMinSize = opts.MinSizeInches;

            // ---- Draw ----
            GraphicsStyle lineStyle = styles[opts.LineStyle];
            double minSize = (double)opts.MinSizeInches / 12.0;
            double shortTol = doc.Application.ShortCurveTolerance;

            var summary = new StringBuilder();
            var problems = new List<string>();
            int totalLines = 0, totalOpenings = 0, skippedExisting = 0, skippedSmall = 0, skippedJoined = 0;

            using (var t = new Transaction(doc, "Opening X Lines"))
            {
                t.Start();

                foreach (long viewIdValue in opts.CheckedViewIds)
                {
                    if (!(doc.GetElement(new ElementId(viewIdValue)) is ViewPlan view)) continue;

                    double z = GetViewPlaneZ(view);
                    List<Seg> drawn = opts.SkipExisting ? GetExistingDetailLines(doc, view) : new List<Seg>();
                    int viewLines = 0, viewOpenings = 0;

                    List<Floor> floors = new FilteredElementCollector(doc, view.Id)
                        .OfClass(typeof(Floor))
                        .Cast<Floor>()
                        .Where(f => IncludeFloor(f, view, opts, selectedFloorIds))
                        .ToList();

                    foreach (Floor floor in floors)
                    {
                        List<CurveLoop> holes;
                        try { holes = OpeningGeometry.GetOpeningLoops(floor); }
                        catch (Exception ex)
                        {
                            problems.Add($"Floor {floor.Id.Value}: {ex.Message}");
                            continue;
                        }
                        if (holes.Count == 0) continue;

                        List<Element> cutters = GetJoinedCutters(doc, floor);

                        foreach (CurveLoop hole in holes)
                        {
                            List<Seg> xs = OpeningGeometry.GetXLines(hole, out double size, out P2 center);
                            if (xs.Count == 0) continue;
                            if (size < minSize) { skippedSmall++; continue; }
                            if (IsColumnOrWallHole(center, cutters)) { skippedJoined++; continue; }

                            List<Seg> toDraw = xs.Where(s => !drawn.Any(d => d.SameAs(s, MatchTolerance))).ToList();
                            if (toDraw.Count == 0) { skippedExisting++; continue; }

                            bool any = false;
                            foreach (Seg s in toDraw)
                            {
                                if (s.A.DistanceTo(s.B) < shortTol) continue;
                                try
                                {
                                    DetailCurve dc = CreateDetailLine(doc, view, s, z);
                                    dc.LineStyle = lineStyle;
                                    drawn.Add(s);
                                    viewLines++;
                                    any = true;
                                }
                                catch (Exception ex)
                                {
                                    problems.Add($"{view.Name}, floor {floor.Id.Value}: {ex.Message}");
                                }
                            }
                            if (any) viewOpenings++;
                        }
                    }

                    totalLines += viewLines;
                    totalOpenings += viewOpenings;
                    summary.AppendLine($"{view.Name}: {viewOpenings} opening(s), {viewLines} line(s)");
                }

                t.Commit();
            }

            // ---- Report ----
            var td = new TaskDialog("Opening X Lines")
            {
                MainInstruction = $"Drew {totalLines} diagonal line(s) across {totalOpenings} opening(s).",
                MainContent = summary.ToString().TrimEnd()
            };

            var notes = new StringBuilder();
            if (skippedExisting > 0) notes.AppendLine($"{skippedExisting} opening(s) already had X lines and were skipped.");
            if (skippedSmall > 0) notes.AppendLine($"{skippedSmall} opening(s) were smaller than {opts.MinSizeInches}\" and were skipped.");
            if (skippedJoined > 0) notes.AppendLine($"{skippedJoined} hole(s) where a joined column or wall passes through the slab were skipped.");
            if (problems.Count > 0)
            {
                notes.AppendLine($"{problems.Count} problem(s):");
                foreach (string p in problems.Take(15)) notes.AppendLine("  " + p);
                if (problems.Count > 15) notes.AppendLine("  ...");
            }
            if (notes.Length > 0) td.ExpandedContent = notes.ToString().TrimEnd();

            td.Show();
            return Result.Succeeded;
        }

        // ------------------------------------------------------------------

        private static bool IncludeFloor(Floor f, ViewPlan view, DialogOptions o, HashSet<long> selected)
        {
            if (o.SelectedOnly && selected.Count > 0 && !selected.Contains(f.Id.Value)) return false;
            if (o.LevelOnly && f.LevelId != view.GenLevel.Id) return false;

            if (o.StructuralOnly)
            {
                bool isFoundationSlab = f.Category != null &&
                    f.Category.Id.Value == (long)BuiltInCategory.OST_StructuralFoundation;
                Parameter p = f.get_Parameter(BuiltInParameter.FLOOR_PARAM_IS_STRUCTURAL);
                bool structural = isFoundationSlab || (p != null && p.AsInteger() == 1);
                if (!structural) return false;
            }
            return true;
        }

        /// <summary>Columns and walls joined to the floor can cut holes in its top face; those are not openings.</summary>
        private static List<Element> GetJoinedCutters(Document doc, Floor floor)
        {
            var list = new List<Element>();
            foreach (ElementId id in JoinGeometryUtils.GetJoinedElements(doc, floor))
            {
                Element e = doc.GetElement(id);
                if (e?.Category == null) continue;
                long c = e.Category.Id.Value;
                if (c == (long)BuiltInCategory.OST_StructuralColumns ||
                    c == (long)BuiltInCategory.OST_Columns ||
                    c == (long)BuiltInCategory.OST_Walls)
                    list.Add(e);
            }
            return list;
        }

        private static bool IsColumnOrWallHole(P2 center, List<Element> cutters)
        {
            foreach (Element e in cutters)
            {
                if (e is Wall wall && wall.Location is LocationCurve lc)
                {
                    Curve crv = lc.Curve;
                    XYZ c3 = new XYZ(center.X, center.Y, crv.GetEndPoint(0).Z);
                    IntersectionResult ir = crv.Project(c3);
                    if (ir != null && ir.Distance <= wall.Width / 2 + 0.01) return true;
                }
                else
                {
                    BoundingBoxXYZ bb = e.get_BoundingBox(null);
                    if (bb != null &&
                        center.X >= bb.Min.X - 0.01 && center.X <= bb.Max.X + 0.01 &&
                        center.Y >= bb.Min.Y - 0.01 && center.Y <= bb.Max.Y + 0.01)
                        return true;
                }
            }
            return false;
        }

        private static List<Seg> GetExistingDetailLines(Document doc, View view)
        {
            return new FilteredElementCollector(doc, view.Id)
                .OfClass(typeof(CurveElement))
                .OfType<DetailCurve>()
                .Select(dc => dc.GeometryCurve)
                .OfType<Line>()
                .Select(l => new Seg(P2.From(l.GetEndPoint(0)), P2.From(l.GetEndPoint(1))))
                .ToList();
        }

        private static double GetViewPlaneZ(ViewPlan view)
        {
            try
            {
                if (view.SketchPlane != null) return view.SketchPlane.GetPlane().Origin.Z;
            }
            catch { /* fall through */ }
            return view.GenLevel.ProjectElevation;
        }

        private static DetailCurve CreateDetailLine(Document doc, View view, Seg s, double z)
        {
            try
            {
                return doc.Create.NewDetailCurve(view,
                    Line.CreateBound(new XYZ(s.A.X, s.A.Y, z), new XYZ(s.B.X, s.B.Y, z)));
            }
            catch (Autodesk.Revit.Exceptions.ArgumentException)
            {
                // Fallback if the view plane elevation could not be resolved
                return doc.Create.NewDetailCurve(view,
                    Line.CreateBound(new XYZ(s.A.X, s.A.Y, 0), new XYZ(s.B.X, s.B.Y, 0)));
            }
        }

        /// <summary>
        /// Lists line styles valid for detail lines by creating a temporary line in a
        /// rolled-back transaction and asking Revit which styles it accepts.
        /// </summary>
        private static Dictionary<string, GraphicsStyle> GetDetailLineStyles(Document doc, List<ViewPlan> views)
        {
            var all = new Dictionary<string, GraphicsStyle>(StringComparer.OrdinalIgnoreCase);
            Category lines = doc.Settings.Categories.get_Item(BuiltInCategory.OST_Lines);
            GraphicsStyle parent = lines.GetGraphicsStyle(GraphicsStyleType.Projection);
            if (parent != null) all[parent.Name] = parent;
            foreach (Category sub in lines.SubCategories)
            {
                GraphicsStyle gs = sub.GetGraphicsStyle(GraphicsStyleType.Projection);
                if (gs != null) all[sub.Name] = gs;
            }

            HashSet<long> valid = null;
            using (var t = new Transaction(doc, "Read line styles"))
            {
                try
                {
                    t.Start();
                    ViewPlan v = views[0];
                    DetailCurve probe = CreateDetailLine(doc, v,
                        new Seg(new P2(0, 0), new P2(1, 0)), GetViewPlaneZ(v));
                    valid = probe.GetLineStyleIds().Select(id => id.Value).ToHashSet();
                }
                catch { /* keep full list */ }
                finally
                {
                    if (t.HasStarted()) t.RollBack();
                }
            }

            if (valid == null || valid.Count == 0) return all;
            return all.Where(kv => valid.Contains(kv.Value.Id.Value))
                      .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
        }

        private static string PickDefaultStyle(IEnumerable<string> names)
        {
            var list = names.ToList();
            foreach (string pref in new[] { _lastStyle, "<Lines>", "Lines", "Thin Lines" })
            {
                if (pref == null) continue;
                string hit = list.FirstOrDefault(n => string.Equals(n, pref, StringComparison.OrdinalIgnoreCase));
                if (hit != null) return hit;
            }
            return list.OrderBy(n => n).First();
        }
    }

    internal class WindowHandle : System.Windows.Forms.IWin32Window
    {
        public WindowHandle(IntPtr h) { Handle = h; }
        public IntPtr Handle { get; }
    }
}
