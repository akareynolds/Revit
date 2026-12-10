using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace BeamBraceForce
{
    public enum MemberScope { EntireModel, ActiveView, Selection }
    public enum ForceMethod { SameForAll, BySize }

    /// <summary>User options. Saved between sessions in %AppData%\SmithGroup\BeamBraceForce\settings-<RevitVersion>.txt (one file per Revit version).</summary>
    public class ForceSettings
    {
        public string FamilyFilter = "";               // blank = all structural framing families
        public bool IncludeBeams = true;
        public bool IncludeBraces = true;
        public bool SteelOnly = true;                  // steel members in any shape family
        public MemberScope Scope = MemberScope.Selection;
        public ForceMethod Method = ForceMethod.SameForAll;
        public string SingleEntry = "";
        public string ParameterName = "Beam/Brace Force";
        public bool Overwrite = true;

        // Type name (e.g. "W18X35") -> formatted force text (e.g. "R = 25K"); "" = clear.
        public Dictionary<string, string> SizeForces =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The Revit version this build targets (set by the project file), e.g. "2027".</summary>
        public static readonly string RevitVersion =
            typeof(ForceSettings).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == "RevitVersion")?.Value ?? "";


        /// <summary>Beam family name to match by default. Revit 2027 templates use "W Shapes (TC)".</summary>

        private static string Folder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SmithGroup", "BeamBraceForce");

        // Each Revit version keeps its own settings, so family names from one version don't carry into another.
        private static string FilePath =>
            Path.Combine(Folder, RevitVersion.Length > 0 ? $"settings-{RevitVersion}.txt" : "settings.txt");

        // Settings saved before per-version files existed (shared by all versions).
        private static string LegacyPath => Path.Combine(Folder, "settings.txt");

        public static ForceSettings Load()
        {
            var s = new ForceSettings();
            try
            {
                bool legacy = !File.Exists(FilePath);
                string path = legacy ? LegacyPath : FilePath;
                if (!File.Exists(path)) return s;
                foreach (string raw in File.ReadAllLines(path))
                {
                    // Keys never contain '=', but force text does, so split on the FIRST '='.
                    int eq = raw.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = raw.Substring(0, eq).Trim();
                    string val = raw.Substring(eq + 1).Trim();

                    if (key.StartsWith("Size:", StringComparison.Ordinal))
                    {
                        s.SizeForces[key.Substring(5)] = val;
                        continue;
                    }

                    switch (key)
                    {
                        case "FamilyFilter": s.FamilyFilter = val; break;
                        case "IncludeBeams": s.IncludeBeams = val == "True"; break;
                        case "IncludeBraces": s.IncludeBraces = val == "True"; break;
                        case "SteelOnly": s.SteelOnly = val == "True"; break;
                        case "Scope": Enum.TryParse(val, out s.Scope); break;
                        case "Method": Enum.TryParse(val, out s.Method); break;
                        case "SingleEntry": s.SingleEntry = val; break;
                        case "ParameterName": if (val.Length > 0) s.ParameterName = val; break;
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
                    "FamilyFilter=" + FamilyFilter,
                    "IncludeBeams=" + IncludeBeams,
                    "IncludeBraces=" + IncludeBraces,
                    "SteelOnly=" + SteelOnly,
                    "Scope=" + Scope,
                    "Method=" + Method,
                    "SingleEntry=" + SingleEntry,
                    "ParameterName=" + ParameterName,
                    "Overwrite=" + Overwrite
                };
                foreach (var kv in SizeForces)
                    lines.Add("Size:" + kv.Key + "=" + kv.Value);
                File.WriteAllLines(FilePath, lines);
            }
            catch
            {
                // Saving preferences is best-effort.
            }
        }
    }
}
