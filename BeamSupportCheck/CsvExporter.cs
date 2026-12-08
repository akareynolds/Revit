using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace BeamSupportCheck
{
    internal static class CsvExporter
    {
        private static readonly string[] Header =
        {
            "Status", "Level",
            "Supported beam", "Supported mark", "Supported element id", "Supported nominal depth (in)",
            "Supporting beam", "Supporting mark", "Supporting element id", "Supporting nominal depth (in)",
            "Note"
        };

        /// <summary>Writes every result, including passing ones, as UTF-8 with a BOM so Excel opens it cleanly.</summary>
        public static void Write(string path, IEnumerable<CheckResult> results)
        {
            var sb = new StringBuilder();
            sb.AppendLine(string.Join(",", Header));

            foreach (CheckResult r in results)
            {
                sb.AppendLine(string.Join(",", new[]
                {
                    Escape(r.StatusText),
                    Escape(r.Level),
                    Escape(r.Supported),
                    Escape(r.SupportedMark),
                    Escape(r.SupportedIdText),
                    Escape(Depth(r.SupportedDepth)),
                    Escape(r.Supporting),
                    Escape(r.SupportingMark),
                    Escape(r.SupportingIdText),
                    Escape(Depth(r.SupportingDepth)),
                    Escape(r.Note)
                }));
            }

            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        private static string Depth(double? d)
        {
            return d.HasValue ? d.Value.ToString("0.##", CultureInfo.InvariantCulture) : string.Empty;
        }

        private static string Escape(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            bool needsQuotes = s.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0;
            if (!needsQuotes) return s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }
    }
}
