using System;
using System.Text.RegularExpressions;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace SmithGroup.Structural
{
    /// <summary>
    /// Recognizes steel beams without relying on a particular family name, so the tools work with
    /// any steel shape family: "W-Wide Flange" (Revit 2025/2026), "W Shapes (TC)" (Revit 2027),
    /// office or manufacturer families, and families renamed in future releases.
    /// Linked into each add-in that needs it.
    /// </summary>
    internal static class SteelShapes
    {
        // W18X35, W18x35, W 18 x 35, W14X22.5 - but not WT9X17.5 (a tee) or a bare "W".
        private static readonly Regex WTypeName =
            new Regex(@"^\s*W\s*\d+(\.\d+)?\s*[X×]\s*\d", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>True when a type name reads as a W shape, e.g. W12X26.</summary>
        public static bool LooksLikeWShapeName(string typeName) => WTypeName.IsMatch(typeName ?? "");

        /// <summary>True for wide flange (W) shapes, judged by type name, then by family name.</summary>
        public static bool IsWShape(FamilyInstance fi)
        {
            if (fi?.Symbol == null) return false;
            if (WTypeName.IsMatch(fi.Symbol.Name)) return true;

            string family = fi.Symbol.Family?.Name ?? "";
            return Contains(family, "wide flange") || Contains(family, "W Shape") || Contains(family, "W-Shape");
        }

        /// <summary>True for steel framing: steel structural material, or a recognizable W shape.</summary>
        public static bool IsSteel(FamilyInstance fi)
        {
            if (fi?.Symbol == null) return false;
            try
            {
                if (fi.StructuralMaterialType == StructuralMaterialType.Steel) return true;
            }
            catch
            {
                // Some families don't report a structural material; fall back to the shape checks.
            }
            return IsWShape(fi) || Contains(fi.Symbol.Family?.Name ?? "", "steel");
        }

        /// <summary>
        /// The tools' beam filter. wShapesOnly limits to W shapes; otherwise any steel shape.
        /// familyFilter (optional) further limits to family names containing that text.
        /// </summary>
        public static bool Matches(FamilyInstance fi, bool wShapesOnly, string familyFilter)
        {
            if (fi?.Symbol == null) return false;
            string filter = (familyFilter ?? "").Trim();
            if (filter.Length > 0 && !Contains(fi.Symbol.Family?.Name ?? "", filter)) return false;
            return wShapesOnly ? IsWShape(fi) : IsSteel(fi);
        }

        private static bool Contains(string text, string part) =>
            text.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
