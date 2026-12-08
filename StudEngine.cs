using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;

namespace StudCounter
{
    /// <summary>One beam in the preview grid.</summary>
    public class BeamRow
    {
        public FamilyInstance Beam { get; set; }
        public string Mark { get; set; }
        public string Level { get; set; }
        public string Size { get; set; }
        public double LengthFt { get; set; }
        public string LengthText { get; set; }
        public string Current { get; set; }
        public int? NewCount { get; set; }
        public string NewText => NewCount.HasValue ? NewCount.Value.ToString(CultureInfo.InvariantCulture) : "";
        public bool WillUpdate { get; set; }
        public string Note { get; set; }
    }

    public static class StudEngine
    {
        private static readonly ElementId FramingCategoryId = new ElementId(BuiltInCategory.OST_StructuralFraming);

        /// <summary>Structural framing instances that match the family filter and scope.</summary>
        public static List<FamilyInstance> CollectBeams(UIDocument uidoc, StudSettings s)
        {
            Document doc = uidoc.Document;
            IEnumerable<Element> source;

            switch (s.Scope)
            {
                case BeamScope.ActiveView:
                    source = new FilteredElementCollector(doc, doc.ActiveView.Id)
                        .OfCategory(BuiltInCategory.OST_StructuralFraming)
                        .WhereElementIsNotElementType();
                    break;
                case BeamScope.Selection:
                    source = uidoc.Selection.GetElementIds()
                        .Select(id => doc.GetElement(id))
                        .Where(e => e != null && e.Category != null && e.Category.Id.Equals(FramingCategoryId));
                    break;
                default:
                    source = new FilteredElementCollector(doc)
                        .OfCategory(BuiltInCategory.OST_StructuralFraming)
                        .WhereElementIsNotElementType();
                    break;
            }

            string filter = (s.FamilyFilter ?? "").Trim();
            return source.OfType<FamilyInstance>()
                .Where(fi => fi.Symbol != null)
                .Where(fi => filter.Length == 0 ||
                             fi.Symbol.Family.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                .Where(fi => !s.BeamsOnly || fi.StructuralType == StructuralType.Beam)
                .ToList();
        }

        public static string SizeOf(FamilyInstance fi) => fi.Symbol.Name;

        public static double LengthOf(FamilyInstance fi, LengthBasis basis)
        {
            if (basis == LengthBasis.CutLength)
            {
                Parameter cut = fi.get_Parameter(BuiltInParameter.STRUCTURAL_FRAME_CUT_LENGTH);
                if (cut != null && cut.HasValue && cut.AsDouble() > 0) return cut.AsDouble();
            }
            if (fi.Location is LocationCurve lc && lc.Curve != null) return lc.Curve.Length;
            return 0.0;
        }

        /// <summary>The parameter the tool writes to: built-in Number of studs, or a named parameter.</summary>
        public static Parameter StudParameter(Element e, string parameterName)
        {
            if (!string.IsNullOrWhiteSpace(parameterName))
                return e.LookupParameter(parameterName.Trim());

            return e.get_Parameter(BuiltInParameter.STRUCTURAL_NUMBER_OF_STUDS)
                   ?? e.LookupParameter("Number of studs")
                   ?? e.LookupParameter("Number of Studs");
        }

        public static string ReadValue(Parameter p)
        {
            if (p == null || !p.HasValue) return "";
            switch (p.StorageType)
            {
                case StorageType.Integer: return p.AsInteger().ToString(CultureInfo.InvariantCulture);
                case StorageType.String: return p.AsString() ?? "";
                default: return p.AsValueString() ?? "";
            }
        }

        private static bool HasValue(string current) =>
            !string.IsNullOrWhiteSpace(current) && current.Trim() != "0";

        public static int? Compute(FamilyInstance fi, double lengthFt, StudSettings s)
        {
            if (s.Method == StudMethod.BySize)
            {
                return s.SizeCounts.TryGetValue(SizeOf(fi), out int fixedCount) ? fixedCount : (int?)null;
            }

            if (s.PerLengthFt <= 0 || lengthFt <= 0) return null;

            double raw = lengthFt / s.PerLengthFt * s.StudsPer;
            const double tol = 1e-6; // keeps 12.0000001 from rounding up to 13
            int n;
            switch (s.Rounding)
            {
                case RoundingMode.Down: n = (int)Math.Floor(raw + tol); break;
                case RoundingMode.Nearest: n = (int)Math.Round(raw, MidpointRounding.AwayFromZero); break;
                default: n = (int)Math.Ceiling(raw - tol); break;
            }
            if (s.RoundToEven && n % 2 != 0) n++;
            if (n < s.MinStuds) n = s.MinStuds;
            return n;
        }

        public static List<BeamRow> BuildRows(UIDocument uidoc, StudSettings s)
        {
            Document doc = uidoc.Document;
            Units units = doc.GetUnits();
            var rows = new List<BeamRow>();

            foreach (FamilyInstance fi in CollectBeams(uidoc, s))
            {
                double len = LengthOf(fi, s.LengthBasis);
                Parameter p = StudParameter(fi, s.ParameterName);
                string current = ReadValue(p);

                var row = new BeamRow
                {
                    Beam = fi,
                    Mark = fi.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() ?? "",
                    Level = fi.get_Parameter(BuiltInParameter.INSTANCE_REFERENCE_LEVEL_PARAM)?.AsValueString() ?? "",
                    Size = SizeOf(fi),
                    LengthFt = len,
                    LengthText = UnitFormatUtils.Format(units, SpecTypeId.Length, len, false),
                    Current = current,
                    NewCount = Compute(fi, len, s)
                };

                if (p == null)
                    row.Note = "Parameter not found";
                else if (p.IsReadOnly)
                    row.Note = "Parameter is read-only";
                else if (!row.NewCount.HasValue)
                    row.Note = s.Method == StudMethod.BySize ? "Size not in table" : "No length";
                else if (!s.Overwrite && HasValue(current))
                    row.Note = "Has a value (overwrite off)";
                else if (doc.IsWorkshared &&
                         WorksharingUtils.GetCheckoutStatus(doc, fi.Id) == CheckoutStatus.OwnedByOtherUser)
                    row.Note = "Borrowed by another user";
                else if (current == row.NewText)
                    row.Note = "No change";
                else
                    row.WillUpdate = true;

                rows.Add(row);
            }

            return rows
                .OrderBy(r => r.Level, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Size, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Mark, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static bool TrySet(Parameter p, int n)
        {
            switch (p.StorageType)
            {
                case StorageType.Integer: return p.Set(n);
                case StorageType.Double: return p.Set((double)n);
                case StorageType.String: return p.Set(n.ToString(CultureInfo.InvariantCulture));
                default: return false;
            }
        }

        /// <summary>Writes the new counts in one undoable transaction. Returns (updated, failed).</summary>
        public static (int updated, int failed) Apply(Document doc, IEnumerable<BeamRow> rows, StudSettings s)
        {
            int updated = 0, failed = 0;
            using (var t = new Transaction(doc, "Set Number of Studs"))
            {
                t.Start();
                foreach (BeamRow row in rows.Where(r => r.WillUpdate && r.NewCount.HasValue))
                {
                    Parameter p = StudParameter(row.Beam, s.ParameterName);
                    if (p != null && !p.IsReadOnly && TrySet(p, row.NewCount.Value)) updated++;
                    else failed++;
                }
                t.Commit();
            }
            return (updated, failed);
        }
    }
}
