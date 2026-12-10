using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;

namespace OpeningFraming
{
    /// <summary>User options, saved per Revit version in %AppData%\SmithGroup\OpeningFraming\settings-&lt;RevitVersion&gt;.txt.</summary>
    public class FramingSettings
    {
        public double TriggerFt = 2.0;        // add a beam when the nearest parallel beam is farther than this
        public double OffsetFt = 0.5;         // new beam centerline distance from the opening edge
        public double MinOpeningFt = 1.0;     // ignore openings whose largest dimension is smaller
        public string BeamType = "W12X26";    // type name to use
        public bool SelectedFloorsOnly = false;

        public static readonly string RevitVersion =
            typeof(FramingSettings).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == "RevitVersion")?.Value ?? "";

        private static string FilePath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                         "SmithGroup", "OpeningFraming",
                         RevitVersion.Length > 0 ? $"settings-{RevitVersion}.txt" : "settings.txt");

        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static FramingSettings Load()
        {
            var s = new FramingSettings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                foreach (string raw in File.ReadAllLines(FilePath))
                {
                    int eq = raw.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = raw.Substring(0, eq).Trim(), val = raw.Substring(eq + 1).Trim();
                    switch (key)
                    {
                        case "TriggerFt": if (double.TryParse(val, NumberStyles.Float, Inv, out double t) && t > 0) s.TriggerFt = t; break;
                        case "OffsetFt": if (double.TryParse(val, NumberStyles.Float, Inv, out double o) && o >= 0) s.OffsetFt = o; break;
                        case "MinOpeningFt": if (double.TryParse(val, NumberStyles.Float, Inv, out double m) && m >= 0) s.MinOpeningFt = m; break;
                        case "BeamType": if (val.Length > 0) s.BeamType = val; break;
                        case "SelectedFloorsOnly": s.SelectedFloorsOnly = val == "True"; break;
                    }
                }
            }
            catch
            {
                // fall back to defaults
            }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllLines(FilePath, new List<string>
                {
                    "TriggerFt=" + TriggerFt.ToString(Inv),
                    "OffsetFt=" + OffsetFt.ToString(Inv),
                    "MinOpeningFt=" + MinOpeningFt.ToString(Inv),
                    "BeamType=" + BeamType,
                    "SelectedFloorsOnly=" + SelectedFloorsOnly
                });
            }
            catch
            {
                // best effort
            }
        }
    }
}
