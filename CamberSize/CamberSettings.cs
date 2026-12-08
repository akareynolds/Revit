using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace CamberSize
{
    public enum BeamScope { EntireModel, ActiveView, Selection }

    /// <summary>User options. Saved between sessions in %AppData%\SmithGroup\CamberSize\settings.txt.</summary>
    public class CamberSettings
    {
        public string FamilyFilter = "W-Wide Flange";
        public BeamScope Scope = BeamScope.EntireModel;
        public bool Overwrite = true;

        // Type name (e.g. "W18X35") -> camber in inches. 0 = no camber (clears the value).
        public Dictionary<string, double> SizeCamberIn =
            new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        private static string FilePath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                         "SmithGroup", "CamberSize", "settings.txt");

        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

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
                    "FamilyFilter=" + FamilyFilter,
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
