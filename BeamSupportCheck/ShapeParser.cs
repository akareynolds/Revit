using System.Globalization;
using System.Text.RegularExpressions;

namespace BeamSupportCheck
{
    /// <summary>
    /// Pulls the nominal depth out of an AISC-style type name such as W24X55 or W24x94.
    /// Handles W, S, M, HP, C and MC shapes. HSS, WT, angles etc. are not checked.
    /// </summary>
    internal static class ShapeParser
    {
        private static readonly Regex Pattern = new Regex(
            @"^\s*(?<shape>W|S|M|HP|MC|C)\s*(?<depth>\d+(\.\d+)?)\s*[xX]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static bool TryGetNominalDepth(string typeName, out double depthInches)
        {
            depthInches = 0;
            if (string.IsNullOrWhiteSpace(typeName)) return false;

            Match m = Pattern.Match(typeName);
            if (!m.Success) return false;

            return double.TryParse(m.Groups["depth"].Value, NumberStyles.Float,
                CultureInfo.InvariantCulture, out depthInches);
        }
    }
}
