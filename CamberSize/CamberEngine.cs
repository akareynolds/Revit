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
        public string LengthText { get; set; }
        public string Current { get; set; }
        /// <summary>New camber in inches. 0 = no camber (clear). Null = size not in table.</summary>
        public double? NewInches { get; set; }
        public string NewText => !NewInches.HasValue ? ""
                               : NewInches.Value <= 0 ? "(clear)"
                               : Inches.Format(NewInches.Value);
        public bool WillUpdate { get; set; }
        public string Note { get; set; }
    }

    /// <summary>Camber entries in whole inches and fractions, e.g. 3/4", 1", 1 1/2".</summary>
    public static class Inches
    {
        public const string EntryHelp =
            "Enter camber in inches as a whole number and/or fraction, e.g. 3/4, 1, 1 1/4, 1 1/2. " +
            "Decimals such as 1.5 are also accepted and converted to fractions.";

        /// <summary>True when the entry was typed as a decimal (e.g. "1.5") rather than a fraction.</summary>
        public static bool IsDecimal(string text) =>
            !string.IsNullOrEmpty(text) && (text.Contains(".") || text.Contains(","));

        /// <summary>True when a decimal value is not an exact 1/16" (it was rounded on conversion).</summary>
        public static bool NeedsRounding(double inches) =>
            Math.Abs(inches * 16.0 - Math.Round(inches * 16.0)) > 1e-6;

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

        /// <summary>
        /// Parses a fraction entry: "3/4", "1", "1 1/2", "1-1/2", optionally ending in ".
        /// Decimals ("1.5", ".75") are accepted and converted to the nearest 1/16" (1.5 -> 1 1/2").
        /// </summary>
        public static bool TryParse(string text, out double inches, out string error)
        {
            inches = 0;
            error = null;
            string t = (text ?? "").Trim().TrimEnd('"', '”').Trim();
            if (t.EndsWith("in", StringComparison.OrdinalIgnoreCase)) t = t.Substring(0, t.Length - 2).Trim();
            if (t.Length == 0) { error = "blank"; return false; }

            if (IsDecimal(t))
            {
                string d = t.Replace(',', '.');
                if (d.Contains(" ") || d.Contains("/") ||
                    !double.TryParse(d, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double dec))
                {
                    error = "is not a valid number. " + EntryHelp;
                    return false;
                }
                // Round to the nearest 1/16" so the value can always be written as a fraction.
                inches = Math.Round(dec * 16.0, MidpointRounding.AwayFromZero) / 16.0;
                return true;
            }

            t = t.Replace('-', ' ');
            string[] parts = t.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 2) { error = "is not a valid fraction. " + EntryHelp; return false; }

            double total = 0;
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i];
                int slash = part.IndexOf('/');
                if (slash > 0)
                {
                    // A fraction must be the last part: "1 1/2", not "1/2 1".
                    if (i != parts.Length - 1 ||
                        !int.TryParse(part.Substring(0, slash), NumberStyles.None, CultureInfo.InvariantCulture, out int n) ||
                        !int.TryParse(part.Substring(slash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int d) ||
                        d == 0 || n >= d)
                    {
                        error = "is not a valid fraction. " + EntryHelp;
                        return false;
                    }
                    total += (double)n / d;
                }
                else
                {
                    if (i != 0 || !int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int w))
                    {
                        error = "is not a valid fraction. " + EntryHelp;
                        return false;
                    }
                    total += w;
                }
            }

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
                .Where(fi => fi.StructuralType == StructuralType.Beam)
                .ToList();
        }

        public static string SizeOf(FamilyInstance fi) => fi.Symbol.Name;

        private static double LengthOf(FamilyInstance fi)
        {
            Parameter cut = fi.get_Parameter(BuiltInParameter.STRUCTURAL_FRAME_CUT_LENGTH);
            if (cut != null && cut.HasValue && cut.AsDouble() > 0) return cut.AsDouble();
            if (fi.Location is LocationCurve lc && lc.Curve != null) return lc.Curve.Length;
            return 0.0;
        }

        public static Parameter CamberParameter(Element e) =>
            e.get_Parameter(BuiltInParameter.STRUCTURAL_CAMBER)
            ?? e.LookupParameter("Camber Size")
            ?? e.LookupParameter("Camber size");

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

        /// <summary>The text the tool would write, so the preview can spot "no change".</summary>
        private static string TargetText(Parameter p, double inches, Units units)
        {
            switch (p.StorageType)
            {
                case StorageType.String: return inches > 0 ? Inches.Format(inches) : "";
                case StorageType.Double: return UnitFormatUtils.Format(units, SpecTypeId.Length, inches / 12.0, false);
                default: return "";
            }
        }

        public static List<BeamRow> BuildRows(UIDocument uidoc, CamberSettings s)
        {
            Document doc = uidoc.Document;
            Units units = doc.GetUnits();
            var rows = new List<BeamRow>();

            foreach (FamilyInstance fi in CollectBeams(uidoc, s))
            {
                Parameter p = CamberParameter(fi);
                string current = ReadValue(p);
                string size = SizeOf(fi);

                var row = new BeamRow
                {
                    Beam = fi,
                    Mark = fi.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() ?? "",
                    Level = fi.get_Parameter(BuiltInParameter.INSTANCE_REFERENCE_LEVEL_PARAM)?.AsValueString() ?? "",
                    Size = size,
                    LengthText = UnitFormatUtils.Format(units, SpecTypeId.Length, LengthOf(fi), false),
                    Current = current,
                    NewInches = s.SizeCamberIn.TryGetValue(size, out double c) ? c : (double?)null
                };

                if (p == null)
                    row.Note = "Camber Size parameter not found";
                else if (p.IsReadOnly)
                    row.Note = "Parameter is read-only";
                else if (p.StorageType != StorageType.String && p.StorageType != StorageType.Double)
                    row.Note = "Unsupported parameter type";
                else if (!row.NewInches.HasValue)
                    row.Note = "No camber entered for this size";
                else if (!s.Overwrite && !string.IsNullOrWhiteSpace(current) && current.Trim() != "0")
                    row.Note = "Has a value (overwrite off)";
                else if (doc.IsWorkshared &&
                         WorksharingUtils.GetCheckoutStatus(doc, fi.Id) == CheckoutStatus.OwnedByOtherUser)
                    row.Note = "Borrowed by another user";
                else if (string.Equals(current.Trim(), TargetText(p, row.NewInches.Value, units).Trim(),
                                       StringComparison.OrdinalIgnoreCase))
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

        private static bool TrySet(Parameter p, double inches)
        {
            switch (p.StorageType)
            {
                case StorageType.String: return p.Set(inches > 0 ? Inches.Format(inches) : "");
                case StorageType.Double: return p.Set(inches / 12.0); // Revit stores lengths in feet
                default: return false;
            }
        }

        /// <summary>Writes the new values in one undoable transaction. Returns (updated, failed).</summary>
        public static (int updated, int failed) Apply(Document doc, IEnumerable<BeamRow> rows)
        {
            int updated = 0, failed = 0;
            using (var t = new Transaction(doc, "Set Camber Size"))
            {
                t.Start();
                foreach (BeamRow row in rows.Where(r => r.WillUpdate && r.NewInches.HasValue))
                {
                    Parameter p = CamberParameter(row.Beam);
                    if (p != null && !p.IsReadOnly && TrySet(p, row.NewInches.Value)) updated++;
                    else failed++;
                }
                t.Commit();
            }
            return (updated, failed);
        }
    }
}
