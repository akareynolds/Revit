using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace CamberSize
{
    public enum BeamScope { EntireModel, ActiveView, Selection }
    public enum CamberMethod { ByLength, BySize }
    public enum RoundingMode { Up, Nearest, Down }
    public enum LengthBasis { CutLength, CenterlineLength }

    /// <summary>User options. Saved between sessions in %AppData%\SmithGroup\CamberSize\settings.txt.</summary>
    public class CamberSettings
    {
        public string FamilyFilter = "W-Wide Flange";
        public bool BeamsOnly = true;
        public bool CompositeOnly = false;          // only beams whose Number of studs is greater than 0
        public BeamScope Scope = BeamScope.EntireModel;
        public CamberMethod Method = CamberMethod.ByLength;

        // By length: InchesPer inches of camber for every PerLengthFt feet of beam.
        public double InchesPer = 0.25;
        public double PerLengthFt = 10.0;
        public LengthBasis LengthBasis = LengthBasis.CutLength;
        public double IncrementIn = 0.25;           // round to this increment (in.)
        public RoundingMode Rounding = RoundingMode.Down;
        public double MinSpanFt = 25.0;             // shorter beams get no camber
        public double MinCamberIn = 0.75;           // smaller computed cambers become no camber
        public double MaxCamberIn = 0.0;            // 0 = no cap

        // By size: type name (e.g. "W18X35") -> camber in inches (0 = no camber).
        public Dictionary<string, double> SizeCamberIn =
            new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        // Blank = Revit built-in "Camber Size" parameter.
        public string ParameterName = "";
        public bool Overwrite = true;
        public bool ClearWhenNone = false;          // write a blank value where no camber is required

        private static string FilePath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                         "SmithGroup", "CamberSize", "settings.txt");

        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        private static void ReadDouble(string val, ref double field)
        {
            if (double.TryParse(val, NumberStyles.Float, Inv, out double d)) field = d;
        }

        public static CamberSettings Load()
        {
            var s = new CamberSettings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                foreach (string raw in File.ReadAllLines(FilePath))
                {
                    int eq = raw.LastIndexOf('=');
                    if (eq <= 0) continue;
                    string key = raw.Substring(0, eq).Trim();
                    string val = raw.Substring(eq + 1).Trim();

                    if (key.StartsWith("Size:", StringComparison.Ordinal))
                    {
                        if (double.TryParse(val, NumberStyles.Float, Inv, out double d))
                            s.SizeCamberIn[key.Substring(5)] = d;
                        continue;
                    }

                    switch (key)
                    {
                        case "FamilyFilter": s.FamilyFilter = val; break;
                        case "BeamsOnly": s.BeamsOnly = val == "True"; break;
                        case "CompositeOnly": s.CompositeOnly = val == "True"; break;
                        case "Scope": Enum.TryParse(val, out s.Scope); break;
                        case "Method": Enum.TryParse(val, out s.Method); break;
                        case "InchesPer": ReadDouble(val, ref s.InchesPer); break;
                        case "PerLengthFt": ReadDouble(val, ref s.PerLengthFt); break;
                        case "LengthBasis": Enum.TryParse(val, out s.LengthBasis); break;
                        case "IncrementIn": ReadDouble(val, ref s.IncrementIn); break;
                        case "Rounding": Enum.TryParse(val, out s.Rounding); break;
                        case "MinSpanFt": ReadDouble(val, ref s.MinSpanFt); break;
                        case "MinCamberIn": ReadDouble(val, ref s.MinCamberIn); break;
                        case "MaxCamberIn": ReadDouble(val, ref s.MaxCamberIn); break;
                        case "ParameterName": s.ParameterName = val; break;
                        case "Overwrite": s.Overwrite = val == "True"; break;
                        case "ClearWhenNone": s.ClearWhenNone = val == "True"; break;
                    }
                }
            }
            catch
            {
                // A bad settings file should never stop the tool; fall back to defaults.
            }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                var lines = new List<string>
                {
                    "FamilyFilter=" + FamilyFilter,
                    "BeamsOnly=" + BeamsOnly,
                    "CompositeOnly=" + CompositeOnly,
                    "Scope=" + Scope,
                    "Method=" + Method,
                    "InchesPer=" + InchesPer.ToString(Inv),
                    "PerLengthFt=" + PerLengthFt.ToString(Inv),
                    "LengthBasis=" + LengthBasis,
                    "IncrementIn=" + IncrementIn.ToString(Inv),
                    "Rounding=" + Rounding,
                    "MinSpanFt=" + MinSpanFt.ToString(Inv),
                    "MinCamberIn=" + MinCamberIn.ToString(Inv),
                    "MaxCamberIn=" + MaxCamberIn.ToString(Inv),
                    "ParameterName=" + ParameterName,
                    "Overwrite=" + Overwrite,
                    "ClearWhenNone=" + ClearWhenNone
                };
                foreach (var kv in SizeCamberIn)
                    lines.Add("Size:" + kv.Key + "=" + kv.Value.ToString(Inv));
                File.WriteAllLines(FilePath, lines);
            }
            catch
            {
                // Saving preferences is best-effort.
            }
        }
    }
}
