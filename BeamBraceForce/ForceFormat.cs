using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace BeamBraceForce
{
    /// <summary>
    /// Reads loosely typed force entries and writes them in the SmithGroup Beam and Brace Force
    /// Nomenclature format. The tag adds the parentheses; this class produces the text inside them.
    ///
    ///   H   = #K       horizontal force
    ///   M   = #K-FT    beam design moment
    ///   TOR = #K-FT    beam design reaction (torsion)
    ///   R   = #K       beam design reaction (shear)
    ///   A   = #K       beam design reaction (axial)
    ///   T   = -#K      tension brace design force (axial)
    ///   C   = +#K      compression brace design force (axial)
    ///   C/T = +/-#K  or  +#K / -#K   brace design force (axial)
    /// </summary>
    public static class ForceFormat
    {
        public const string Help =
            "Type the force letter and the number, e.g. R 25, M 40, TOR 12, H 8, A 15, T 20, C 30, " +
            "C/T 30 (gives +/-30K) or C/T 25/15 (gives +25K / -15K). Units are added for you. " +
            "Type CLEAR to blank the value.";

        public const string ClearKeyword = "CLEAR";

        // Longest designations first so "TOR" is not read as "T".
        private static readonly string[] Letters = { "C/T", "T/C", "TOR", "CT", "TC", "H", "M", "R", "A", "T", "C" };

        public static string UnitsFor(string letter) =>
            letter == "M" || letter == "TOR" ? "K-FT" : "K";

        /// <summary>
        /// Parses an entry. Returns true with the formatted text (empty string for CLEAR),
        /// or false with an error message.
        /// </summary>
        public static bool TryFormat(string input, out string formatted, out string error)
        {
            formatted = null;
            error = null;

            string t = (input ?? "").Trim().ToUpperInvariant()
                .Replace('−', '-')     // unicode minus
                .Replace('–', '-')     // en dash
                .Replace("±", "+/-");  // plus-minus sign
            t = Regex.Replace(t, @"\s+", " ");

            if (t.Length == 0) { error = "is blank."; return false; }
            if (t == ClearKeyword) { formatted = ""; return true; }

            string letter = Letters.FirstOrDefault(l => t.StartsWith(l, StringComparison.Ordinal));
            if (letter == null)
            {
                error = "must start with a force letter: H, M, TOR, R, A, T, C or C/T.";
                return false;
            }
            string rest = t.Substring(letter.Length).Trim();
            if (letter == "T/C" || letter == "CT" || letter == "TC") letter = "C/T";

            // "TOR" was matched above; a bare "T" followed by letters (e.g. "TX") is a typo.
            if (rest.Length > 0 && char.IsLetter(rest[0]) && !rest.StartsWith("K", StringComparison.Ordinal))
            {
                error = "has an unrecognized force letter. Use H, M, TOR, R, A, T, C or C/T.";
                return false;
            }

            rest = rest.TrimStart('=', ':').Trim();

            // Pull off any units the user typed and check them against the legend.
            string expectedUnits = UnitsFor(letter);
            string typedUnits = null;
            string body = Regex.Replace(rest, @"\s*(K\s*-?\s*FT|KIP-?FT|KIPS?|K)\b", m =>
            {
                string u = Regex.Replace(m.Value, @"\s", "");
                typedUnits = u.Contains("FT") ? "K-FT" : "K";
                return "";
            }).Trim();

            if (typedUnits != null && typedUnits != expectedUnits)
            {
                error = $"uses {typedUnits}, but {letter} forces are in {expectedUnits}.";
                return false;
            }
            if (body.Length == 0)
            {
                error = "is missing the force value.";
                return false;
            }

            switch (letter)
            {
                case "C/T":
                    return FormatCT(body, out formatted, out error);

                case "T":
                    if (!TryNumber(body.TrimStart('+', '-').Trim(), out string tv)) return Bad(out error);
                    formatted = $"T = -{tv}K";
                    return true;

                case "C":
                    if (body.StartsWith("-", StringComparison.Ordinal))
                    {
                        error = "is negative. Compression (C) is positive; use T for tension or C/T for both.";
                        return false;
                    }
                    if (!TryNumber(body.TrimStart('+').Trim(), out string cv)) return Bad(out error);
                    formatted = $"C = +{cv}K";
                    return true;

                default:
                    // H, M, TOR, R, A: keep the sign the user typed (a leading + is dropped).
                    string sign = body.StartsWith("-", StringComparison.Ordinal) ? "-" : "";
                    if (!TryNumber(body.TrimStart('+', '-').Trim(), out string v)) return Bad(out error);
                    formatted = $"{letter} = {sign}{v}{expectedUnits}";
                    return true;
            }
        }

        // C/T forms: "30", "+/-30", "+30/-20", "30/20", "+30 / -20"
        private static bool FormatCT(string body, out string formatted, out string error)
        {
            formatted = null;
            error = null;
            string b = body.Replace(" ", "");

            if (b.StartsWith("+/-", StringComparison.Ordinal) || b.StartsWith("-/+", StringComparison.Ordinal))
                b = b.Substring(3);

            string[] parts = b.Split('/');
            if (parts.Length == 1)
            {
                if (!TryNumber(parts[0].TrimStart('+', '-'), out string v)) return Bad(out error);
                formatted = $"C/T = +/-{v}K";
                return true;
            }
            if (parts.Length == 2)
            {
                string c = parts[0], tn = parts[1];
                if (c.StartsWith("-", StringComparison.Ordinal) && !tn.StartsWith("-", StringComparison.Ordinal))
                {
                    // Entered as tension / compression ("-20/+30"); swap to compression first.
                    string tmp = c; c = tn; tn = tmp;
                }
                if (!TryNumber(c.TrimStart('+', '-'), out string cv) ||
                    !TryNumber(tn.TrimStart('+', '-'), out string tv))
                    return Bad(out error);
                formatted = cv == tv ? $"C/T = +/-{cv}K" : $"C/T = +{cv}K / -{tv}K";
                return true;
            }
            error = "is not a valid C/T value. Use C/T 30 or C/T 30/20 (compression / tension).";
            return false;
        }

        private static bool TryNumber(string s, out string formatted)
        {
            formatted = null;
            if (!decimal.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal d))
                return false;
            formatted = d.ToString("0.###", CultureInfo.InvariantCulture);
            return true;
        }

        private static bool Bad(out string error)
        {
            error = "has a force value that is not a number.";
            return false;
        }
    }
}
