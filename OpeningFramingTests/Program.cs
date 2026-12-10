using System;
using System.Collections.Generic;
using System.Linq;
using OpeningFraming;

// Checks the opening framing planner against the user's examples (plan units: feet, north = +Y).
// Opening: 5'-3" wide (x 0 to 5.25), 6'-1" deep (y 0 to 6.083).
internal static class Program
{
    private static int _fail;

    private static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "ok    " : "FAIL  ") + what);
        if (!ok) _fail++;
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) < 0.01;

    private static OpeningRect Opening() => new OpeningRect
    {
        Name = "Opening 1",
        Center = new V2(2.625, 3.0415),
        U = new V2(1, 0),
        V = new V2(0, 1),
        HalfU = 2.625,
        HalfV = 3.0415,
        Z = 0.5
    };

    private static Member Beam(string name, double x1, double y1, double x2, double y2) =>
        new Member { Name = name, A = new V2(x1, y1), B = new V2(x2, y2), Z = 0 };

    private static void Describe(List<Proposal> ps, List<Problem> probs)
    {
        foreach (var p in ps)
            Console.WriteLine($"      #{p.Order} {FramingPlanner.Compass(p.Normal)} {p.Start} -> {p.End}  span {FeetInches.Format(p.Span)}  between {p.StartSupport.Name} / {p.EndSupport.Name}");
        foreach (var q in probs)
            Console.WriteLine($"      problem: {FramingPlanner.Compass(q.Normal)} {q.Reason}");
    }

    private static int Main()
    {
        double trigger = 2.0, offset = 0.5;

        // ---- Example in the snip: W16 west (3.74' away), W21 east (1.65' away), W18 south (0.9' away), nothing north.
        {
            Console.WriteLine("Snip: W16 west, W21 east (within 2'), W18 south (within 2'), nothing north");
            var members = new List<Member>
            {
                Beam("W16X26", -3.74, -10, -3.74, 20),
                Beam("W21X44", 6.9, -10, 6.9, 20),
                Beam("W18X35", -3.74, -0.9, 6.9, -0.9),
            };
            var probs = new List<Problem>();
            var ps = FramingPlanner.Plan(new[] { Opening() }, members, trigger, offset, "new W12X26", probs);
            Describe(ps, probs);
            Check(ps.Count == 2 && probs.Count == 0, "two beams, no problems");
            var n = ps[0];
            Check(FramingPlanner.Compass(n.Normal) == "North", "first beam is the north header");
            Check(Near(n.Start.Y, 6.583) && Near(n.End.Y, 6.583), "north header is 6\" off the north edge");
            Check(Near(Math.Min(n.Start.X, n.End.X), -3.74) && Near(Math.Max(n.Start.X, n.End.X), 6.9), "north header spans W16 to W21");
            var w = ps[1];
            Check(FramingPlanner.Compass(w.Normal) == "West", "second beam is the west trimmer");
            Check(Near(w.Start.X, -0.5) && Near(w.End.X, -0.5), "west trimmer is 6\" off the west edge");
            Check(Near(Math.Min(w.Start.Y, w.End.Y), -0.9) && Near(Math.Max(w.Start.Y, w.End.Y), 6.583), "west trimmer spans W18 to the new north header");
            Check(new[] { w.StartSupport, w.EndSupport }.Any(m => m.IsNew), "west trimmer frames into the new header");
        }

        // ---- No W18: south header second, west trimmer third.
        {
            Console.WriteLine("No W18: expect north and south headers, then west trimmer");
            var members = new List<Member>
            {
                Beam("W16X26", -3.74, -10, -3.74, 20),
                Beam("W21X44", 6.9, -10, 6.9, 20),
            };
            var probs = new List<Problem>();
            var ps = FramingPlanner.Plan(new[] { Opening() }, members, trigger, offset, "new W12X26", probs);
            Describe(ps, probs);
            Check(ps.Count == 3 && probs.Count == 0, "three beams, no problems");
            var sides = ps.Select(p => FramingPlanner.Compass(p.Normal)).ToList();
            Check(sides.Take(2).OrderBy(x => x).SequenceEqual(new[] { "North", "South" }), "headers first (north and south)");
            Check(sides[2] == "West", "west trimmer third");
            var w = ps[2];
            Check(Near(Math.Min(w.Start.Y, w.End.Y), -0.5) && Near(Math.Max(w.Start.Y, w.End.Y), 6.583), "west trimmer spans the two new headers");
        }

        // ---- No W18 and W21 more than 2' away: fourth beam on the east.
        {
            Console.WriteLine("No W18, W21 more than 2' away: expect four beams");
            var members = new List<Member>
            {
                Beam("W16X26", -3.74, -10, -3.74, 20),
                Beam("W21X44", 9.0, -10, 9.0, 20),
            };
            var probs = new List<Problem>();
            var ps = FramingPlanner.Plan(new[] { Opening() }, members, trigger, offset, "new W12X26", probs);
            Describe(ps, probs);
            Check(ps.Count == 4 && probs.Count == 0, "four beams, no problems");
            var sides = ps.Select(p => FramingPlanner.Compass(p.Normal)).ToList();
            Check(sides.Take(2).OrderBy(x => x).SequenceEqual(new[] { "North", "South" }), "headers first");
            Check(sides.Skip(2).OrderBy(x => x).SequenceEqual(new[] { "East", "West" }), "then east and west trimmers");
            var e = ps.First(p => FramingPlanner.Compass(p.Normal) == "East");
            Check(Near(e.Start.X, 5.75), "east trimmer is 6\" off the east edge");
        }

        // ---- Every side already within 2': nothing to add.
        {
            Console.WriteLine("All sides within 2': expect nothing");
            var members = new List<Member>
            {
                Beam("W16X26", -1.0, -10, -1.0, 20),
                Beam("W21X44", 6.9, -10, 6.9, 20),
                Beam("W18X35", -1, -0.9, 6.9, -0.9),
                Beam("W18X35", -1, 7.5, 6.9, 7.5),
            };
            var probs = new List<Problem>();
            var ps = FramingPlanner.Plan(new[] { Opening() }, members, trigger, offset, "new W12X26", probs);
            Check(ps.Count == 0 && probs.Count == 0, "no beams");
        }

        // ---- Trigger and offset are user values.
        {
            Console.WriteLine("Trigger 4', offset 9\": W16 at 3.74' no longer needs a trimmer");
            var members = new List<Member>
            {
                Beam("W16X26", -3.74, -10, -3.74, 20),
                Beam("W21X44", 6.9, -10, 6.9, 20),
                Beam("W18X35", -3.74, -0.9, 6.9, -0.9),
            };
            var probs = new List<Problem>();
            var ps = FramingPlanner.Plan(new[] { Opening() }, members, 4.0, 0.75, "new W12X26", probs);
            Describe(ps, probs);
            Check(ps.Count == 1 && FramingPlanner.Compass(ps[0].Normal) == "North", "only the north header");
            Check(Near(ps[0].Start.Y, 6.833), "header is 9\" off the edge");
        }

        // ---- No supports at all: reported, nothing placed.
        {
            Console.WriteLine("No beams at all: expect problems, nothing placed");
            var probs = new List<Problem>();
            var ps = FramingPlanner.Plan(new[] { Opening() }, new List<Member>(), trigger, offset, "new W12X26", probs);
            Check(ps.Count == 0 && probs.Count == 4, "four sides reported, nothing placed");
        }

        // ---- Feet-inches entry
        Console.WriteLine("Feet-inches entry");
        foreach (var (text, bareFeet, expect) in new[]
        {
            ("2'-0\"", true, 2.0), ("2'", true, 2.0), ("24\"", true, 2.0), ("2", true, 2.0), ("2.5", true, 2.5),
            ("6\"", false, 0.5), ("6", false, 0.5), ("1'-6 1/2\"", false, 1.5416667), ("2' 6\"", true, 2.5),
        })
        {
            bool ok = FeetInches.TryParse(text, bareFeet, out double f);
            Check(ok && Math.Abs(f - expect) < 1e-4, $"[{text}] -> {f:0.####} ft (expected {expect})");
        }
        Check(!FeetInches.TryParse("abc", true, out _), "[abc] rejected");
        Check(FeetInches.Format(2.0) == "2'-0\"" && FeetInches.Format(0.5) == "6\"" && FeetInches.Format(10.64) == "10'-7 11/16\"", "formatting");

        Console.WriteLine(_fail == 0 ? "All opening framing checks passed." : $"{_fail} opening framing check(s) failed.");
        return _fail == 0 ? 0 : 1;
    }
}
