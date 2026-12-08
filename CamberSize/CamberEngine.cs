using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;

namespace CamberSize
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
        public string Studs { get; set; }
        public string Current { get; set; }
        /// <summary>New camber in inches. 0 = no camber. Null = leave alone.</summary>
        public double? NewInches { get; set; }
        public string NewText => !NewInches.HasValue ? ""
                               : NewInches.Value <= 0 ? "(none)"
                               : Inches.Format(NewInches.Value);
        public bool WillUpdate { get; set; }
        public string Note { get; set; }
    }

    /// <summary>Parses and formats inch values such as 3/4", 1 1/4", 1.5.</summary>
    public static class Inches
    {
        public static string Format(double inches)
        {
            int sixteenths = (int)Math.Round(inches * 16.0, MidpointRounding.AwayFromZero);
            if (sixteenths <= 0) return "0\"";
            int whole = sixteenths / 16;
            int num = sixteenths % 16;
            int den = 16;
            while (num > 0 && num % 2 == 0) { num /= 2; den /= 2; }
            if (num == 0) return whole + "\"";
            return whole == 0 ? $"{num}/{den}\"" : $"{whole} {num}/{den}\"";
        }

        /// <summary>Accepts 3/4, 3/4", 1 1/4, 1-1/4, 1.25, 0.75in. Blank or unparsable returns false.</summary>
        public static bool TryParse(string text, out double inches)
        {
            inches = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string t = text.Trim().TrimEnd('"').Trim();
            if (t.EndsWith("in", StringComparison.OrdinalIgnoreCase)) t = t.Substring(0, t.Length - 2).Trim();
            t = t.Replace('-', ' ');
            if (t.Length == 0) return false;

            string[] parts = t.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            double total = 0;
            foreach (string part in parts)
            {
                int slash = part.IndexOf('/');
                if (slash > 0)
                {
                    if (!double.TryParse(part.Substring(0, slash), NumberStyles.Float, CultureInfo.InvariantCulture, out double n) ||
                        !double.TryParse(part.Substring(slash + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ||
                        d == 0)
                        return false;
                    total += n / d;
                }
                else
                {
                    if (!double.TryParse(part, NumberStyles.Float, CultureInfo.CurrentCulture, out double v) &&
                        !double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                        return false;
                    total += v;
                }
            }
            if (total < 0) return false;
            inches = total;
            return true;
        }
    }

    public static class CamberEngine
    {
        private static readonly ElementId FramingCategoryId = new ElementId(BuiltInCategory.OST_StructuralFraming);

        public static List<FamilyInstance> CollectBeams(UIDocument uidoc, CamberSettings s)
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
                .Where(fi => !s.CompositeOnly || StudCount(fi) > 0)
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

        /// <summary>Value of the built-in Number of studs parameter, or 0 if blank or not a number.</summary>
        public static int StudCount(Element e)
        {
            Parameter p = e.get_Parameter(BuiltInParameter.STRUCTURAL_NUMBER_OF_STUDS);
            if (p == null || !p.HasValue) return 0;
            switch (p.StorageType)
            {
                case StorageType.Integer: return p.AsInteger();
                case StorageType.Double: return (int)Math.Round(p.AsDouble());
                case StorageType.String:
                    string digits = new string((p.AsString() ?? "").Where(char.IsDigit).ToArray());
                    return int.TryParse(digits, out int n) ? n : 0;
                default: return 0;
            }
        }

        public static Parameter CamberParameter(Element e, string parameterName)
        {
            if (!string.IsNullOrWhiteSpace(parameterName))
                return e.LookupParameter(parameterName.Trim());

            return e.get_Parameter(BuiltInParameter.STRUCTURAL_CAMBER)
                   ?? e.LookupParameter("Camber Size")
                   ?? e.LookupParameter("Camber size");
        }

        public static string ReadValue(Parameter p)
        {
            if (p == null || !p.HasValue) return "";
            switch (p.StorageType)
            {
                case StorageType.String: return p.AsString() ?? "";
                case StorageType.Integer: return p.AsInteger().ToString(CultureInfo.InvariantCulture);
                default: return p.AsValueString() ?? "";
            }
        }

        /// <summary>The text the tool would write for a given camber, so preview can spot "no change".</summary>
        private static string TargetText(Parameter p, double inches, Units units)
        {
            if (p == null) return "";
            switch (p.StorageType)
            {
                case StorageType.String: return inches > 0 ? Inches.Format(inches) : "";
                case StorageType.Double: return UnitFormatUtils.Format(units, SpecTypeId.Length, inches / 12.0, false);
                case StorageType.Integer: return ((int)Math.Round(inches)).ToString(CultureInfo.InvariantCulture);
                default: return "";
            }
        }

        private static double RoundTo(double value, double increment, RoundingMode mode)
        {
            if (increment <= 0) return value;
            double n = value / increment;
            const double tol = 1e-6;
            switch (mode)
            {
                case RoundingMode.Up: n = Math.Ceiling(n - tol); break;
                case RoundingMode.Nearest: n = Math.Round(n, MidpointRounding.AwayFromZero); break;
                default: n = Math.Floor(n + tol); break;
            }
            return n * increment;
        }

        /// <summary>Camber in inches. 0 = no camber required. Null = size not in table (leave alone).</summary>
        public static double? Compute(FamilyInstance fi, double lengthFt, CamberSettings s)
        {
            if (s.Method == CamberMethod.BySize)
                return s.SizeCamberIn.TryGetValue(SizeOf(fi), out double c) ? c : (double?)null;

            if (s.PerLengthFt <= 0 || lengthFt <= 0) return null;
            if (lengthFt + 1e-6 < s.MinSpanFt) return 0;

            double raw = lengthFt / s.PerLengthFt * s.InchesPer;
            double c2 = RoundTo(raw, s.IncrementIn, s.Rounding);
            if (s.MaxCamberIn > 0 && c2 > s.MaxCamberIn) c2 = RoundTo(s.MaxCamberIn, s.IncrementIn, RoundingMode.Down);
            if (c2 + 1e-6 < s.MinCamberIn) c2 = 0;
            return c2;
        }

        public static List<BeamRow> BuildRows(UIDocument uidoc, CamberSettings s)
        {
            Document doc = uidoc.Document;
            Units units = doc.GetUnits();
            var rows = new List<BeamRow>();

            foreach (FamilyInstance fi in CollectBeams(uidoc, s))
            {
                double len = LengthOf(fi, s.LengthBasis);
                Parameter p = CamberParameter(fi, s.ParameterName);
                string current = ReadValue(p);
                int studs = StudCount(fi);

                var row = new BeamRow
                {
                    Beam = fi,
                    Mark = fi.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() ?? "",
                    Level = fi.get_Parameter(BuiltInParameter.INSTANCE_REFERENCE_LEVEL_PARAM)?.AsValueString() ?? "",
                    Size = SizeOf(fi),
                    LengthFt = len,
                    LengthText = UnitFormatUtils.Format(units, SpecTypeId.Length, len, false),
                    Studs = studs > 0 ? studs.ToString(CultureInfo.InvariantCulture) : "",
                    Current = current,
                    NewInches = Compute(fi, len, s)
                };

                bool none = row.NewInches.HasValue && row.NewInches.Value <= 0;
                string target = row.NewInches.HasValue ? TargetText(p, row.NewInches.Value, units) : "";

                if (p == null)
                    row.Note = "Parameter not found";
                else if (p.IsReadOnly)
                    row.Note = "Parameter is read-only";
                else if (!row.NewInches.HasValue)
                    row.Note = s.Method == CamberMethod.BySize ? "Size not in table" : "No length";
                else if (none && !s.ClearWhenNone)
                    row.Note = s.Method == CamberMethod.ByLength && len + 1e-6 < s.MinSpanFt
                        ? "Shorter than minimum span"
                        : "No camber required";
                else if (!s.Overwrite && !string.IsNullOrWhiteSpace(current) && current.Trim() != "0")
                    row.Note = "Has a value (overwrite off)";
                else if (doc.IsWorkshared &&
                         WorksharingUtils.GetCheckoutStatus(doc, fi.Id) == CheckoutStatus.OwnedByOtherUser)
                    row.Note = "Borrowed by another user";
                else if (string.Equals(current.Trim(), target.Trim(), StringComparison.OrdinalIgnoreCase))
                    row.Note = "No change";
                else
                {
                    row.WillUpdate = true;
                    if (none) row.Note = "Clears value (no camber)";
                }

                rows.Add(row);
            }

            return rows
                .OrderBy(r => r.Level, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Size, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Mark, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static bool TrySet(Parameter p, double inches)
        {
            switch (p.StorageType)
            {
                case StorageType.String: return p.Set(inches > 0 ? Inches.Format(inches) : "");
                case StorageType.Double: return p.Set(inches / 12.0); // Revit stores lengths in feet
                case StorageType.Integer: return p.Set((int)Math.Round(inches));
                default: return false;
            }
        }

        /// <summary>Writes the new values in one undoable transaction. Returns (updated, failed).</summary>
        public static (int updated, int failed) Apply(Document doc, IEnumerable<BeamRow> rows, CamberSettings s)
        {
            int updated = 0, failed = 0;
            using (var t = new Transaction(doc, "Set Camber Size"))
            {
                t.Start();
                foreach (BeamRow row in rows.Where(r => r.WillUpdate && r.NewInches.HasValue))
                {
                    Parameter p = CamberParameter(row.Beam, s.ParameterName);
                    if (p != null && !p.IsReadOnly && TrySet(p, row.NewInches.Value)) updated++;
                    else failed++;
                }
                t.Commit();
            }
            return (updated, failed);
        }
    }
}
