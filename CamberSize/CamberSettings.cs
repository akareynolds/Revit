using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;

namespace CamberSize
{
    public enum BeamScope { EntireModel, ActiveView, Selection }

    /// <summary>User options. Saved between sessions in %AppData%\SmithGroup\CamberSize\settings-<RevitVersion>.txt (one file per Revit version).</summary>
    public class CamberSettings
    {
        public string FamilyFilter = "";                // optional extra filter; blank = every steel beam family
        public bool WShapesOnly = true;                 // wide flange (W) shapes only
        public BeamScope Scope = BeamScope.EntireModel;
        public bool Overwrite = true;

        // Type name (e.g. "W18X35") -> camber in inches. 0 = no camber (clears the value).
        public Dictionary<string, double> SizeCamberIn =
            new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The Revit version this build targets (set by the project file), e.g. "2027".</summary>
        public static readonly string RevitVersion =
            typeof(CamberSettings).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == "RevitVersion")?.Value ?? "";



        private static string Folder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SmithGroup", "CamberSize");

        // Each Revit version keeps its own settings, so family names from one version don't carry into another.
        private static string FilePath =>
            Path.Combine(Folder, RevitVersion.Length > 0 ? $"settings-{RevitVersion}.txt" : "settings.txt");

        // Settings saved before per-version files existed (shared by all versions).
        private static string LegacyPath => Path.Combine(Folder, "settings.txt");

        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static CamberSettings Load()
        {
            var s = new CamberSettings();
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
                        if (double.TryParse(val, NumberStyles.Float, Inv, out double d))
                            s.SizeCamberIn[key.Substring(5)] = d;
                        continue;
                    }

                    switch (key)
                    {
                        // "FamilyFilter" (older builds) held a single family name; it is ignored so every steel family is found.
                        case "FamilyNameFilter": s.FamilyFilter = val; break;
                        case "WShapesOnly": s.WShapesOnly = val == "True"; break;
                        case "Scope": Enum.TryParse(val, out s.Scope); break;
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
                    "Scope=" + Scope,
                    "Overwrite=" + Overwrite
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
