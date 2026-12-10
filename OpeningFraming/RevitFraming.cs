using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;

namespace OpeningFraming
{
    /// <summary>One row of the preview: a beam to add, or a side that needs one but can't get it.</summary>
    public class PlanRow
    {
        public Proposal Proposal { get; set; }
        public int Order { get; set; }
        public string OrderText => Order > 0 ? Order.ToString() : "";
        public string Opening { get; set; }
        public string Side { get; set; }
        public string Length { get; set; }
        public string FramesInto { get; set; }
        public string Note { get; set; }
        public ElementId LevelId { get; set; }
        public FamilyInstance Reference { get; set; }   // an existing support to copy justification from
    }

    /// <summary>Reads openings and beams from Revit, runs the planner, and places beams.</summary>
    public static class RevitFraming
    {
        private const double BelowSlabFt = 4.0;   // beams up to this far below the slab top belong to it
        private const double AboveSlabFt = 1.0;

        public static List<FamilySymbol> BeamTypes(Document doc) =>
            new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_StructuralFraming)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .OrderBy(s => s.Family?.Name ?? "", StringComparer.OrdinalIgnoreCase)
                .ThenBy(s => SizeKey(s.Name))
                .ToList();

        // Sort W shapes by depth then weight.
        private static double SizeKey(string name)
        {
            var m = System.Text.RegularExpressions.Regex.Match(name ?? "", @"^\s*W\s*(\d+(?:\.\d+)?)\s*[Xx]\s*(\d+(?:\.\d+)?)");
            if (!m.Success) return double.MaxValue;
            return double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) * 10000 +
                   double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
        }

        public static string Label(FamilySymbol s) => $"{s.Name}  ({s.Family?.Name})";

        public static List<PlanRow> BuildPlan(UIDocument uidoc, ViewPlan view, FramingSettings s, FamilySymbol beamType, out string summary)
        {
            Document doc = uidoc.Document;
            var rows = new List<PlanRow>();

            // ---- Floors in the view (or the selected ones)
            HashSet<ElementId> selected = new HashSet<ElementId>(uidoc.Selection.GetElementIds());
            List<Floor> floors = new FilteredElementCollector(doc, view.Id)
                .OfClass(typeof(Floor))
                .Cast<Floor>()
                .Where(f => !s.SelectedFloorsOnly || selected.Contains(f.Id))
                .ToList();

            // ---- Openings, as rectangles
            var openings = new List<(OpeningRect rect, Floor floor)>();
            int skippedSmall = 0;
            foreach (Floor floor in floors)
            {
                List<CurveLoop> holes;
                try { holes = OpeningLoops(floor); }
                catch { continue; }

                foreach (CurveLoop loop in holes)
                {
                    OpeningRect r = ToRect(loop);
                    if (r == null) continue;
                    if (Math.Max(r.HalfU, r.HalfV) * 2 < s.MinOpeningFt - 1e-6) { skippedSmall++; continue; }
                    openings.Add((r, floor));
                }
            }

            // Name openings west-to-east, south-to-north so the list reads in plan order.
            int k = 0;
            foreach (var o in openings.OrderByDescending(o => Math.Round(o.rect.Center.Y, 1)).ThenBy(o => o.rect.Center.X))
                o.rect.Name = $"Opening {++k} ({FeetInches.Format(o.rect.HalfU * 2)} x {FeetInches.Format(o.rect.HalfV * 2)})";

            // ---- Beams in the model, as plan members
            List<FamilyInstance> beams = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_StructuralFraming)
                .WhereElementIsNotElementType()
                .OfType<FamilyInstance>()
                .Where(fi => fi.StructuralType == StructuralType.Beam && fi.Location is LocationCurve lc && lc.Curve is Line)
                .ToList();

            var allMembers = beams.Select(fi =>
            {
                var ln = (Line)((LocationCurve)fi.Location).Curve;
                XYZ a = ln.GetEndPoint(0), b = ln.GetEndPoint(1);
                return new Member { Tag = fi, Name = fi.Symbol?.Name ?? "beam", A = new V2(a.X, a.Y), B = new V2(b.X, b.Y), Z = (a.Z + b.Z) / 2 };
            }).ToList();

            // ---- Plan per slab elevation (openings in one floor share the beams under it)
            string newName = "new " + (beamType?.Name ?? "beam");
            var problems = new List<Problem>();
            var proposals = new List<Proposal>();
            foreach (var group in openings.GroupBy(o => Math.Round(o.rect.Z, 1)))
            {
                double z = group.Key;
                List<Member> members = allMembers.Where(m => m.Z <= z + AboveSlabFt && m.Z >= z - BelowSlabFt).ToList();
                var p = FramingPlanner.Plan(group.Select(g => g.rect).ToList(), members, s.TriggerFt, s.OffsetFt, newName, problems);
                foreach (var x in p) x.Order += proposals.Count;
                proposals.AddRange(p);
            }

            // ---- Rows
            foreach (Proposal p in proposals)
            {
                FamilyInstance reference = ExistingSupport(p);
                rows.Add(new PlanRow
                {
                    Proposal = p,
                    Order = p.Order,
                    Opening = p.Opening.Name,
                    Side = FramingPlanner.Compass(p.Normal),
                    Length = FeetInches.Format(p.Span),
                    FramesInto = $"{p.StartSupport.Name} / {p.EndSupport.Name}",
                    Note = double.IsInfinity(p.NearestExisting)
                        ? "No parallel beam on this side"
                        : $"Nearest parallel beam {FeetInches.Format(p.NearestExisting)} from edge",
                    LevelId = reference?.get_Parameter(BuiltInParameter.INSTANCE_REFERENCE_LEVEL_PARAM)?.AsElementId() ?? view.GenLevel.Id,
                    Reference = reference
                });
            }
            foreach (Problem q in problems)
            {
                rows.Add(new PlanRow
                {
                    Opening = q.Opening.Name,
                    Side = FramingPlanner.Compass(q.Normal),
                    Note = q.Reason + " - not added"
                });
            }

            summary = $"{openings.Count} opening(s) found, {proposals.Count} beam(s) to add" +
                      (problems.Count > 0 ? $", {problems.Count} side(s) without supports" : "") +
                      (skippedSmall > 0 ? $", {skippedSmall} small opening(s) ignored" : "") + ".";
            return rows;
        }

        /// <summary>The nearest existing beam a proposal frames into, following new supports back if needed.</summary>
        private static FamilyInstance ExistingSupport(Proposal p)
        {
            foreach (Member m in new[] { p.StartSupport, p.EndSupport })
                if (m.Tag is FamilyInstance fi) return fi;
            return null;
        }

        /// <summary>Places the proposed beams in one transaction. Returns the new element ids.</summary>
        public static List<ElementId> Place(Document doc, IEnumerable<PlanRow> rows, FamilySymbol beamType, out int failed, out string error)
        {
            var created = new List<ElementId>();
            failed = 0;
            error = null;
            var ordered = rows.Where(r => r.Proposal != null).OrderBy(r => r.Order).ToList();

            // Rows whose supports are all new inherit justification from the first beam placed.
            FamilyInstance fallbackRef = ordered.Select(r => r.Reference).FirstOrDefault(x => x != null);

            using (var t = new Transaction(doc, "Opening Framing"))
            {
                t.Start();
                if (!beamType.IsActive) { beamType.Activate(); doc.Regenerate(); }

                foreach (PlanRow row in ordered)
                {
                    try
                    {
                        Proposal p = row.Proposal;
                        double z = p.Z;
                        Line line = Line.CreateBound(new XYZ(p.Start.X, p.Start.Y, z), new XYZ(p.End.X, p.End.Y, z));
                        Level level = doc.GetElement(row.LevelId) as Level;
                        FamilyInstance fi = doc.Create.NewFamilyInstance(line, beamType, level, StructuralType.Beam);

                        FamilyInstance reference = row.Reference ?? fallbackRef;
                        if (reference != null)
                        {
                            CopyInt(reference, fi, BuiltInParameter.Z_JUSTIFICATION);
                            CopyDouble(reference, fi, BuiltInParameter.Z_OFFSET_VALUE);
                        }
                        created.Add(fi.Id);
                    }
                    catch (Exception ex)
                    {
                        failed++;
                        error = ex.Message;
                    }
                }
                t.Commit();
            }
            return created;
        }

        private static void CopyInt(Element from, Element to, BuiltInParameter bip)
        {
            Parameter a = from.get_Parameter(bip), b = to.get_Parameter(bip);
            if (a != null && b != null && !b.IsReadOnly && a.StorageType == StorageType.Integer) b.Set(a.AsInteger());
        }

        private static void CopyDouble(Element from, Element to, BuiltInParameter bip)
        {
            Parameter a = from.get_Parameter(bip), b = to.get_Parameter(bip);
            if (a != null && b != null && !b.IsReadOnly && a.StorageType == StorageType.Double) b.Set(a.AsDouble());
        }

        // ---------------- opening geometry ----------------

        /// <summary>Hole loops in a floor's top face: sketch holes, shaft openings and floor openings.</summary>
        private static List<CurveLoop> OpeningLoops(Floor floor)
        {
            var result = new List<CurveLoop>();
            foreach (Reference r in HostObjectUtils.GetTopFaces(floor))
            {
                if (!(floor.GetGeometryObjectFromReference(r) is Face face)) continue;
                IList<CurveLoop> loops = face.GetEdgesAsCurveLoops();
                if (loops == null || loops.Count < 2) continue;

                int outer = 0;
                double maxArea = -1;
                for (int i = 0; i < loops.Count; i++)
                {
                    double a = Math.Abs(Area(Points(loops[i])));
                    if (a > maxArea) { maxArea = a; outer = i; }
                }
                for (int i = 0; i < loops.Count; i++)
                    if (i != outer) result.Add(loops[i]);
            }
            return result;
        }

        /// <summary>The opening as a rectangle aligned to its longest straight edge.</summary>
        private static OpeningRect ToRect(CurveLoop loop)
        {
            List<V2> pts = Points(loop);
            if (pts.Count < 3) return null;

            V2 u = new V2(1, 0);
            double longest = 0, z = 0;
            int nz = 0;
            foreach (Curve c in loop)
            {
                XYZ a = c.GetEndPoint(0);
                z += a.Z; nz++;
                if (!(c is Line ln)) continue;
                V2 d = new V2(ln.GetEndPoint(1).X - a.X, ln.GetEndPoint(1).Y - a.Y);
                if (d.Length > longest) { longest = d.Length; u = d.Unit; }
            }
            // Keep axes pointing east/north where possible so side names read naturally.
            if (Math.Abs(u.X) >= Math.Abs(u.Y)) { if (u.X < 0) u = -u; }
            else if (u.Y < 0) u = -u;
            V2 v = new V2(-u.Y, u.X);

            double umin = double.MaxValue, umax = double.MinValue, vmin = double.MaxValue, vmax = double.MinValue;
            foreach (V2 p in pts)
            {
                double pu = V2.Dot(p, u), pv = V2.Dot(p, v);
                umin = Math.Min(umin, pu); umax = Math.Max(umax, pu);
                vmin = Math.Min(vmin, pv); vmax = Math.Max(vmax, pv);
            }
            return new OpeningRect
            {
                Center = u * ((umin + umax) / 2) + v * ((vmin + vmax) / 2),
                U = u,
                V = v,
                HalfU = (umax - umin) / 2,
                HalfV = (vmax - vmin) / 2,
                Z = nz > 0 ? z / nz : 0
            };
        }

        private static List<V2> Points(CurveLoop loop)
        {
            var pts = new List<V2>();
            foreach (Curve c in loop)
            {
                IList<XYZ> tp = c.Tessellate();
                for (int i = 0; i < tp.Count - 1; i++) pts.Add(new V2(tp[i].X, tp[i].Y));
            }
            return pts;
        }

        private static double Area(List<V2> pts)
        {
            double a = 0;
            for (int i = 0; i < pts.Count; i++) a += V2.Cross(pts[i], pts[(i + 1) % pts.Count]);
            return a / 2;
        }
    }
}
