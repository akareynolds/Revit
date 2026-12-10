using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;

namespace BeamBraceForce
{
    /// <summary>One beam or brace in the preview grid.</summary>
    public class MemberRow
    {
        public FamilyInstance Member { get; set; }
        public string Kind { get; set; }
        public string Mark { get; set; }
        public string Level { get; set; }
        public string Size { get; set; }
        public string Current { get; set; }
        /// <summary>Formatted text to write; "" clears; null = nothing to write.</summary>
        public string NewValue { get; set; }
        public string NewText => NewValue == null ? "" : NewValue.Length == 0 ? "(clear)" : NewValue;
        public bool WillUpdate { get; set; }
        public string Note { get; set; }
    }

    public static class ForceEngine
    {
        private static readonly ElementId FramingCategoryId = new ElementId(BuiltInCategory.OST_StructuralFraming);

        public static List<FamilyInstance> CollectMembers(UIDocument uidoc, ForceSettings s)
        {
            Document doc = uidoc.Document;
            IEnumerable<Element> source;

            switch (s.Scope)
            {
                case MemberScope.ActiveView:
                    source = new FilteredElementCollector(doc, doc.ActiveView.Id)
                        .OfCategory(BuiltInCategory.OST_StructuralFraming)
                        .WhereElementIsNotElementType();
                    break;
                case MemberScope.Selection:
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
                .Where(fi => (s.IncludeBeams && fi.StructuralType == StructuralType.Beam) ||
                             (s.IncludeBraces && fi.StructuralType == StructuralType.Brace))
                // Any steel shape family (W-Wide Flange, W Shapes (TC), HSS, angles, ...), whatever it is called.
                .Where(fi => !s.SteelOnly || SmithGroup.Structural.SteelShapes.IsSteel(fi))
                .ToList();
        }

        public static string SizeOf(FamilyInstance fi) => fi.Symbol.Name;

        public static Parameter ForceParameter(Element e, string name) =>
            string.IsNullOrWhiteSpace(name) ? null : e.LookupParameter(name.Trim());

        public static List<MemberRow> BuildRows(UIDocument uidoc, ForceSettings s, string singleValue)
        {
            Document doc = uidoc.Document;
            var rows = new List<MemberRow>();

            foreach (FamilyInstance fi in CollectMembers(uidoc, s))
            {
                Parameter p = ForceParameter(fi, s.ParameterName);
                string current = p != null && p.StorageType == StorageType.String ? (p.AsString() ?? "")
                               : p != null ? (p.AsValueString() ?? "") : "";
                string size = SizeOf(fi);

                string newValue;
                if (s.Method == ForceMethod.SameForAll)
                    newValue = singleValue;
                else
                    newValue = s.SizeForces.TryGetValue(size, out string v) ? v : null;

                var row = new MemberRow
                {
                    Member = fi,
                    Kind = fi.StructuralType == StructuralType.Brace ? "Brace" : "Beam",
                    Mark = fi.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() ?? "",
                    Level = fi.get_Parameter(BuiltInParameter.INSTANCE_REFERENCE_LEVEL_PARAM)?.AsValueString() ?? "",
                    Size = size,
                    Current = current,
                    NewValue = newValue
                };

                if (p == null)
                    row.Note = $"No \"{s.ParameterName}\" parameter";
                else if (p.IsReadOnly)
                    row.Note = "Parameter is read-only";
                else if (p.StorageType != StorageType.String)
                    row.Note = "Parameter is not a text parameter";
                else if (newValue == null)
                    row.Note = s.Method == ForceMethod.BySize ? "No force entered for this size" : "No force entered";
                else if (!s.Overwrite && !string.IsNullOrWhiteSpace(current))
                    row.Note = "Has a value (overwrite off)";
                else if (doc.IsWorkshared &&
                         WorksharingUtils.GetCheckoutStatus(doc, fi.Id) == CheckoutStatus.OwnedByOtherUser)
                    row.Note = "Borrowed by another user";
                else if (string.Equals(current.Trim(), newValue.Trim(), StringComparison.Ordinal))
                    row.Note = "No change";
                else
                    row.WillUpdate = true;

                rows.Add(row);
            }

            return rows
                .OrderBy(r => r.Level, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Kind, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Size, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Mark, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>Writes the new values in one undoable transaction. Returns (updated, failed).</summary>
        public static (int updated, int failed) Apply(Document doc, IEnumerable<MemberRow> rows, ForceSettings s)
        {
            int updated = 0, failed = 0;
            using (var t = new Transaction(doc, "Set Beam/Brace Force"))
            {
                t.Start();
                foreach (MemberRow row in rows.Where(r => r.WillUpdate && r.NewValue != null))
                {
                    Parameter p = ForceParameter(row.Member, s.ParameterName);
                    if (p != null && !p.IsReadOnly && p.StorageType == StorageType.String && p.Set(row.NewValue)) updated++;
                    else failed++;
                }
                t.Commit();
            }
            return (updated, failed);
        }
    }
}
