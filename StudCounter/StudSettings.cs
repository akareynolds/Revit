using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;

namespace StudCounter
{
    public enum BeamScope { EntireModel, ActiveView, Selection }
    public enum StudMethod { ByLength, BySize }
    public enum RoundingMode { Up, Nearest, Down }
    public enum LengthBasis { CutLength, CenterlineLength }

    /// <summary>User options. Saved between sessions in %AppData%\SmithGroup\StudCounter\settings-<RevitVersion>.txt (one file per Revit version).</summary>
    public class StudSettings
    {
        public string FamilyFilter = "";                // optional extra filter; blank = every steel beam family
        public bool WShapesOnly = true;                 // wide flange (W) shapes only
        public bool BeamsOnly = true;
        public BeamScope Scope = BeamScope.EntireModel;
        public StudMethod Method = StudMethod.ByLength;

        // By length: StudsPer studs for every PerLengthFt feet of beam.
        public double StudsPer = 1.0;
        public double PerLengthFt = 1.0;
        public LengthBasis LengthBasis = LengthBasis.CutLength;
        public RoundingMode Rounding = RoundingMode.Up;
        public int MinStuds = 0;
        public bool RoundToEven = false;

        // By size: type name (e.g. "W18X35") -> studs per beam.
        public Dictionary<string, int> SizeCounts =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        // Blank = Revit built-in "Number of studs" parameter.
        public string ParameterName = "";
        public bool Overwrite = true;

        /// <summary>The Revit version this build targets (set by the project file), e.g. "2027".</summary>
        public static readonly string RevitVersion =
            typeof(StudSettings).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == "RevitVersion")?.Value ?? "";



        private static string Folder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SmithGroup", "StudCounter");

        // Each Revit version keeps its own settings, so family names from one version don't carry into another.
        private static string FilePath =>
            Path.Combine(Folder, RevitVersion.Length > 0 ? $"settings-{RevitVersion}.txt" : "settings.txt");

        // Settings saved before per-version files existed (shared by all versions).
        private static string LegacyPath => Path.Combine(Folder, "settings.txt");

        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static StudSettings Load()
        {
            var s = new StudSettings();
            try
            {
                bool legacy = !File.Exists(FilePath);
                string path = legacy ? LegacyPath : FilePath;
                if (!File.Exists(path)) return s;
                foreach (string raw in File.ReadAllLines(path))
                {
                    int eq = raw.LastIndexOf('=');
                    if (eq <= 0) continue;
                    string key = raw.Substring(0, eq).Trim();
                    string val = raw.Substring(eq + 1).Trim();

                    if (key.StartsWith("Size:", StringComparison.Ordinal))
                    {
                        if (int.TryParse(val, NumberStyles.Integer, Inv, out int n))
                            s.SizeCounts[key.Substring(5)] = n;
                        continue;
                    }

                    switch (key)
                    {
                        // "FamilyFilter" (older builds) held a single family name; it is ignored so every steel family is found.
                        case "FamilyNameFilter": s.FamilyFilter = val; break;
                        case "WShapesOnly": s.WShapesOnly = val == "True"; break;
                        case "BeamsOnly": s.BeamsOnly = val == "True"; break;
                        case "Scope": Enum.TryParse(val, out s.Scope); break;
                        case "Method": Enum.TryParse(val, out s.Method); break;
                        case "StudsPer": double.TryParse(val, NumberStyles.Float, Inv, out s.StudsPer); break;
                        case "PerLengthFt": double.TryParse(val, NumberStyles.Float, Inv, out s.PerLengthFt); break;
                        case "LengthBasis": Enum.TryParse(val, out s.LengthBasis); break;
                        case "Rounding": Enum.TryParse(val, out s.Rounding); break;
                        case "MinStuds": int.TryParse(val, NumberStyles.Integer, Inv, out s.MinStuds); break;
                        case "RoundToEven": s.RoundToEven = val == "True"; break;
                        case "ParameterName": s.ParameterName = val; break;
                        case "Overwrite": s.Overwrite = val == "True"; break;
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
                    "FamilyNameFilter=" + FamilyFilter,
                    "WShapesOnly=" + WShapesOnly,
                    "BeamsOnly=" + BeamsOnly,
                    "Scope=" + Scope,
                    "Method=" + Method,
                    "StudsPer=" + StudsPer.ToString(Inv),
                    "PerLengthFt=" + PerLengthFt.ToString(Inv),
                    "LengthBasis=" + LengthBasis,
                    "Rounding=" + Rounding,
                    "MinStuds=" + MinStuds.ToString(Inv),
                    "RoundToEven=" + RoundToEven,
                    "ParameterName=" + ParameterName,
                    "Overwrite=" + Overwrite
                };
                foreach (var kv in SizeCounts)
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
