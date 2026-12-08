using System;
using BeamBraceForce;

// Checks the Beam/Brace Force entry parser against the SmithGroup nomenclature legend.
internal static class Program
{
    private static int _failures;

    private static void Ok(string input, string expected)
    {
        bool ok = ForceFormat.TryFormat(input, out string f, out string err);
        if (!ok || f != expected)
        {
            _failures++;
            Console.WriteLine($"FAIL  [{input}] expected [{expected}] got [{(ok ? f : "error: " + err)}]");
        }
        else
        {
            Console.WriteLine($"ok    [{input}] -> [{f}]");
            // Formatted output must read back to itself (saved values are re-loaded this way).
            if (f.Length > 0 && (!ForceFormat.TryFormat(f, out string again, out _) || again != f))
            {
                _failures++;
                Console.WriteLine($"FAIL  round trip [{f}] -> [{again}]");
            }
        }
    }

    private static void Bad(string input)
    {
        bool ok = ForceFormat.TryFormat(input, out string f, out string err);
        if (ok) { _failures++; Console.WriteLine($"FAIL  [{input}] should be rejected but gave [{f}]"); }
        else Console.WriteLine($"ok    [{input}] rejected: {err}");
    }

    private static int Main()
    {
        // Legend letters, units added automatically
        Ok("H 8", "H = 8K");
        Ok("M 40", "M = 40K-FT");
        Ok("TOR 12", "TOR = 12K-FT");
        Ok("R 25", "R = 25K");
        Ok("A 15", "A = 15K");
        Ok("T 20", "T = -20K");
        Ok("C 30", "C = +30K");
        Ok("C/T 30", "C/T = +/-30K");
        Ok("C/T 30/20", "C/T = +30K / -20K");

        // Looser typing
        Ok("r=25", "R = 25K");
        Ok("R = 25K", "R = 25K");
        Ok("R25k", "R = 25K");
        Ok("R 25 kips", "R = 25K");
        Ok("R 12.5", "R = 12.5K");
        Ok("R 25.0", "R = 25K");
        Ok("M = 40 K-FT", "M = 40K-FT");
        Ok("m 40kft", "M = 40K-FT");
        Ok("tor 12 k-ft", "TOR = 12K-FT");
        Ok("T = -20K", "T = -20K");
        Ok("T -20", "T = -20K");
        Ok("C = +30K", "C = +30K");
        Ok("C +30", "C = +30K");
        Ok("C/T = +/-30K", "C/T = +/-30K");
        Ok("C/T ±30", "C/T = +/-30K");
        Ok("T/C 30", "C/T = +/-30K");
        Ok("CT 30", "C/T = +/-30K");
        Ok("C/T +30K / -20K", "C/T = +30K / -20K");
        Ok("C/T -20/+30", "C/T = +30K / -20K");
        Ok("C/T 25/25", "C/T = +/-25K");
        Ok("H -8", "H = -8K");
        Ok("clear", "");
        Ok("  CLEAR  ", "");

        // Rejected entries
        Bad("");
        Bad("25");
        Bad("X 25");
        Bad("R");
        Bad("R abc");
        Bad("M 40K");      // moment must be K-FT
        Bad("R 25 K-FT");  // shear must be K
        Bad("C -30");      // compression is positive
        Bad("C/T 1/2/3");
        Bad("TX 5");

        Console.WriteLine(_failures == 0 ? "All parser checks passed." : $"{_failures} parser check(s) failed.");
        return _failures == 0 ? 0 : 1;
    }
}
