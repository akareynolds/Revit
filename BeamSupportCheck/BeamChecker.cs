using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace BeamSupportCheck
{
    internal enum CheckStatus
    {
        Fail,
        Unchecked,
        Cope,   // same nominal depth: allowed, but the supported beam needs its bottom flange coped
        Pass
    }

    internal class CheckResult
    {
        public CheckStatus Status { get; set; }
        public string StatusText => Status.ToString().ToUpperInvariant();
        public string Supported { get; set; }
        public string SupportedMark { get; set; }
        public string Supporting { get; set; }
        public string SupportingMark { get; set; }
        public string Level { get; set; }
        public string Note { get; set; }
        public double? SupportedDepth { get; set; }
        public double? SupportingDepth { get; set; }
        public ElementId SupportedId { get; set; }
        public ElementId SupportingId { get; set; }
        public string SupportedIdText => SupportedId.Value.ToString();
        public string SupportingIdText => SupportingId.Value.ToString();
    }

    internal class CheckSummary
    {
        public List<CheckResult> Results { get; } = new List<CheckResult>();
        public int BeamsConsidered { get; set; }
        public int CurvedBeamsSkipped { get; set; }
    }

    /// <summary>
    /// Finds every beam end that lands on the interior of another beam and checks that the
    /// supporting beam has a nominal depth equal to or greater than the supported beam.
    /// </summary>
    internal class BeamChecker
    {
        // ---- Tolerances (feet) ----
        /// <summary>Max plan distance from a beam end to the supporting beam's centerline.</summary>
        private const double PlanTol = 0.75;
        /// <summary>Vertical slack when matching a beam end to the supporting beam's extents.</summary>
        private const double ZTol = 0.25;
        /// <summary>Beam ends this close to either end of the other beam are treated as end-to-end or corner connections, not framing into a girder.</summary>
        private const double EndTol = 0.75;
        /// <summary>Beams within this angle of parallel are not considered framing into each other.</summary>
        private const double MinAngleDeg = 10.0;

        private readonly Document _doc;

        public BeamChecker(Document doc)
        {
            _doc = doc;
        }

        private class BeamInfo
        {
            public FamilyInstance Instance;
            public Line Line;           // flattened to the beam's own elevation
            public BoundingBoxXYZ Box;
            public string TypeName;
            public double Depth;
            public bool HasDepth;
        }

        /// <param name="idsToCheck">Beams to check as the supported member. Null checks every beam in the model.
        /// Supporting beams are always searched across the whole model, so a girder hidden in the view is still found.</param>
        public CheckSummary Run(ICollection<ElementId> idsToCheck)
        {
            var summary = new CheckSummary();

            List<BeamInfo> all = CollectBeams(summary);
            List<BoundingBoxXYZ> columnBoxes = CollectColumnBoxes();

            HashSet<long> selected = idsToCheck != null
                ? new HashSet<long>(idsToCheck.Select(i => i.Value))
                : null;

            var seenPairs = new HashSet<string>();

            foreach (BeamInfo supported in all)
            {
                if (selected != null && !selected.Contains(supported.Instance.Id.Value)) continue;
                summary.BeamsConsidered++;

                for (int end = 0; end < 2; end++)
                {
                    XYZ p = supported.Line.GetEndPoint(end);

                    if (EndsOnColumn(p, columnBoxes)) continue;

                    foreach (BeamInfo supporting in all)
                    {
                        if (supporting.Instance.Id == supported.Instance.Id) continue;
                        if (!FramesInto(p, supported, supporting)) continue;

                        string key = supported.Instance.Id.Value + ":" + supporting.Instance.Id.Value;
                        if (!seenPairs.Add(key)) continue;

                        summary.Results.Add(Evaluate(supported, supporting));
                    }
                }
            }

            summary.Results.Sort((a, b) =>
            {
                int c = a.Status.CompareTo(b.Status);
                if (c != 0) return c;
                c = string.Compare(a.Level, b.Level, StringComparison.OrdinalIgnoreCase);
                if (c != 0) return c;
                return string.Compare(a.Supported, b.Supported, StringComparison.OrdinalIgnoreCase);
            });

            return summary;
        }

        private CheckResult Evaluate(BeamInfo supported, BeamInfo supporting)
        {
            var r = new CheckResult
            {
                Supported = Describe(supported.Instance),
                SupportedMark = Mark(supported.Instance),
                Supporting = Describe(supporting.Instance),
                SupportingMark = Mark(supporting.Instance),
                Level = LevelName(supported.Instance),
                SupportedId = supported.Instance.Id,
                SupportingId = supporting.Instance.Id,
                SupportedDepth = supported.HasDepth ? supported.Depth : (double?)null,
                SupportingDepth = supporting.HasDepth ? supporting.Depth : (double?)null
            };

            if (!supported.HasDepth || !supporting.HasDepth)
            {
                r.Status = CheckStatus.Unchecked;
                r.Note = "Nominal depth could not be read from the type name. Check manually.";
                return r;
            }

            if (supporting.Depth > supported.Depth)
            {
                r.Status = CheckStatus.Pass;
                r.Note = "Supporting beam is deeper.";
            }
            else if (Math.Abs(supporting.Depth - supported.Depth) < 1e-6)
            {
                r.Status = CheckStatus.Cope;
                r.Note = "Same nominal depth: bottom flange of the supported beam needs to be coped.";
            }
            else
            {
                r.Status = CheckStatus.Fail;
                r.Note = string.Format("Supporting beam nominal depth ({0:0.##} in) is less than supported beam ({1:0.##} in).",
                    supporting.Depth, supported.Depth);
            }
            return r;
        }

        // ---- Geometry ----

        /// <summary>True when point p (an end of the supported beam) lands on the interior of the supporting beam.</summary>
        private static bool FramesInto(XYZ p, BeamInfo supported, BeamInfo supporting)
        {
            XYZ a = supporting.Line.GetEndPoint(0);
            XYZ b = supporting.Line.GetEndPoint(1);

            double dx = b.X - a.X, dy = b.Y - a.Y;
            double lenSq = dx * dx + dy * dy;
            if (lenSq < 1e-9) return false;
            double len = Math.Sqrt(lenSq);

            // Not parallel
            XYZ d1 = supported.Line.Direction;
            double l1 = Math.Sqrt(d1.X * d1.X + d1.Y * d1.Y);
            if (l1 < 1e-9) return false; // vertical member
            double sinAngle = Math.Abs(d1.X * dy - d1.Y * dx) / (l1 * len);
            if (sinAngle < Math.Sin(MinAngleDeg * Math.PI / 180.0)) return false;

            // Plan projection onto the supporting beam
            double t = ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lenSq;
            double alongFromStart = t * len;
            if (alongFromStart < EndTol || alongFromStart > len - EndTol) return false;

            double px = a.X + t * dx, py = a.Y + t * dy;
            double planDist = Math.Sqrt((p.X - px) * (p.X - px) + (p.Y - py) * (p.Y - py));
            if (planDist > PlanTol) return false;

            // Vertical: the beam end must sit within the supporting beam's vertical extents
            BoundingBoxXYZ box = supporting.Box;
            if (box == null) return false;
            return p.Z >= box.Min.Z - ZTol && p.Z <= box.Max.Z + ZTol;
        }

        private static bool EndsOnColumn(XYZ p, List<BoundingBoxXYZ> columnBoxes)
        {
            foreach (BoundingBoxXYZ b in columnBoxes)
            {
                if (p.X >= b.Min.X - PlanTol && p.X <= b.Max.X + PlanTol &&
                    p.Y >= b.Min.Y - PlanTol && p.Y <= b.Max.Y + PlanTol &&
                    p.Z >= b.Min.Z - ZTol && p.Z <= b.Max.Z + ZTol)
                    return true;
            }
            return false;
        }

        // ---- Collection ----

        private List<BeamInfo> CollectBeams(CheckSummary summary)
        {
            var list = new List<BeamInfo>();

            var collector = new FilteredElementCollector(_doc)
                .OfCategory(BuiltInCategory.OST_StructuralFraming)
                .OfClass(typeof(FamilyInstance))
                .WhereElementIsNotElementType();

            foreach (FamilyInstance fi in collector.Cast<FamilyInstance>())
            {
                if (fi.StructuralType != Autodesk.Revit.DB.Structure.StructuralType.Beam) continue;

                var lc = fi.Location as LocationCurve;
                if (lc == null) continue;

                var line = lc.Curve as Line;
                if (line == null)
                {
                    summary.CurvedBeamsSkipped++;
                    continue;
                }

                var info = new BeamInfo
                {
                    Instance = fi,
                    Line = line,
                    Box = fi.get_BoundingBox(null),
                    TypeName = fi.Symbol != null ? fi.Symbol.Name : string.Empty
                };
                info.HasDepth = ShapeParser.TryGetNominalDepth(info.TypeName, out info.Depth);
                list.Add(info);
            }
            return list;
        }

        private List<BoundingBoxXYZ> CollectColumnBoxes()
        {
            var boxes = new List<BoundingBoxXYZ>();
            var collector = new FilteredElementCollector(_doc)
                .OfCategory(BuiltInCategory.OST_StructuralColumns)
                .WhereElementIsNotElementType();
            foreach (Element e in collector)
            {
                BoundingBoxXYZ bb = e.get_BoundingBox(null);
                if (bb != null) boxes.Add(bb);
            }
            return boxes;
        }

        // ---- Labels ----

        private static string Describe(FamilyInstance fi)
        {
            string family = fi.Symbol != null ? fi.Symbol.FamilyName : "?";
            string type = fi.Symbol != null ? fi.Symbol.Name : "?";
            return family + " : " + type;
        }

        private static string Mark(FamilyInstance fi)
        {
            Parameter p = fi.get_Parameter(BuiltInParameter.ALL_MODEL_MARK);
            return p != null && p.HasValue ? p.AsString() : string.Empty;
        }

        private string LevelName(FamilyInstance fi)
        {
            Parameter p = fi.get_Parameter(BuiltInParameter.INSTANCE_REFERENCE_LEVEL_PARAM);
            if (p != null && p.HasValue)
            {
                var lvl = _doc.GetElement(p.AsElementId()) as Level;
                if (lvl != null) return lvl.Name;
            }
            return string.Empty;
        }
    }
}
