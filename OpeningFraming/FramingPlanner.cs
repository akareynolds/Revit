using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace OpeningFraming
{
    /// <summary>2D point/vector in plan, in feet.</summary>
    public readonly struct V2
    {
        public readonly double X, Y;
        public V2(double x, double y) { X = x; Y = y; }
        public static V2 operator +(V2 a, V2 b) => new V2(a.X + b.X, a.Y + b.Y);
        public static V2 operator -(V2 a, V2 b) => new V2(a.X - b.X, a.Y - b.Y);
        public static V2 operator *(V2 a, double s) => new V2(a.X * s, a.Y * s);
        public static V2 operator -(V2 a) => new V2(-a.X, -a.Y);
        public static double Dot(V2 a, V2 b) => a.X * b.X + a.Y * b.Y;
        public static double Cross(V2 a, V2 b) => a.X * b.Y - a.Y * b.X;
        public double Length => Math.Sqrt(X * X + Y * Y);
        public V2 Unit => this * (1.0 / Length);
        public override string ToString() => $"({X:0.###}, {Y:0.###})";
    }

    /// <summary>A beam in plan: existing, or one this tool has decided to add.</summary>
    public sealed class Member
    {
        public object Tag;          // Revit element (existing) or null (new)
        public string Name;         // e.g. "W18X35" or "new W12X26"
        public V2 A, B;             // location line end points
        public double Z;            // location line elevation (ft)
        public bool IsNew;
        public V2 Dir => (B - A).Unit;
        public double Length => (B - A).Length;
    }

    /// <summary>An opening, as a rectangle aligned to axes U and V (unit vectors) about Center.</summary>
    public sealed class OpeningRect
    {
        public string Name;
        public V2 Center, U, V;
        public double HalfU, HalfV;
        public double Z;            // elevation of the floor's top face at the opening
    }

    public enum Side { PlusV, MinusV, PlusU, MinusU }

    /// <summary>A beam the tool proposes to add along one side of an opening.</summary>
    public sealed class Proposal
    {
        public OpeningRect Opening;
        public Side Side;
        public V2 Normal;           // outward from the opening
        public V2 Start, End;
        public Member StartSupport, EndSupport;
        public Member Placed;       // the new member (so later beams can frame into it)
        public double NearestExisting = double.PositiveInfinity; // distance to nearest parallel beam (ft)
        public int Order;
        public double Span => (End - Start).Length;
        public double Z => (StartSupport.Z + EndSupport.Z) / 2.0;
    }

    /// <summary>A side that needs a beam but can't get one (no support on an end).</summary>
    public sealed class Problem
    {
        public OpeningRect Opening;
        public Side Side;
        public V2 Normal;
        public string Reason;
    }

    /// <summary>
    /// Decides where to add framing around floor openings. No Revit code, so it can be tested on its own.
    ///
    /// For each side of an opening: if the nearest existing beam parallel to that side is more than the
    /// trigger distance away (or there is none), a new beam is needed, placed at the offset from the edge.
    /// Each new beam spans between the nearest supporting members crossing its line on either side of the
    /// opening, existing or new. Beams are placed one at a time, shortest span first, so headers that span
    /// between existing beams go in before trimmers that frame into them.
    /// </summary>
    public static class FramingPlanner
    {
        public const double ParallelTolerance = 0.0175;   // ~1 degree, as a sine
        public const double EndTolerance = 0.5;            // ft: a support's line may stop this short of the crossing
        public const double EdgeTolerance = 0.05;          // ft: a beam this far inside the edge still counts as at the edge

        public static List<Proposal> Plan(
            IList<OpeningRect> openings,
            List<Member> members,              // existing beams; new ones are appended as they are placed
            double triggerFt,
            double offsetFt,
            string newName,
            List<Problem> problems)
        {
            var placed = new List<Proposal>();
            var pending = new List<(OpeningRect o, Side s)>();

            foreach (OpeningRect o in openings)
                foreach (Side s in new[] { Side.PlusV, Side.MinusV, Side.PlusU, Side.MinusU })
                    if (NearestParallel(o, s, members) > triggerFt + 1e-6)
                        pending.Add((o, s));

            int order = 0;
            while (pending.Count > 0)
            {
                Proposal best = null;
                (OpeningRect o, Side s) bestKey = default;

                foreach (var key in pending)
                {
                    // Recheck: a beam added for a neighbouring opening may now be close enough.
                    if (NearestParallel(key.o, key.s, members) <= triggerFt + 1e-6) continue;

                    Proposal p = TrySpan(key.o, key.s, offsetFt, members);
                    if (p != null && (best == null || p.Span < best.Span - 1e-9))
                    {
                        best = p;
                        bestKey = key;
                    }
                }

                // Drop sides that no longer need a beam.
                pending.RemoveAll(k => NearestParallel(k.o, k.s, members) <= triggerFt + 1e-6);

                if (best == null) break;

                best.NearestExisting = NearestParallel(bestKey.o, bestKey.s, members.Where(m => !m.IsNew));
                best.Order = ++order;
                best.Placed = new Member
                {
                    Name = newName,
                    A = best.Start,
                    B = best.End,
                    Z = best.Z,
                    IsNew = true
                };
                members.Add(best.Placed);
                placed.Add(best);
                pending.Remove(bestKey);
            }

            foreach (var (o, s) in pending)
            {
                Geometry(o, s, out V2 n, out _, out _, out _);
                problems?.Add(new Problem
                {
                    Opening = o,
                    Side = s,
                    Normal = n,
                    Reason = "No supporting beam found at one or both ends"
                });
            }

            return placed;
        }

        /// <summary>Outward normal n, edge direction d, edge distance from center e, half edge length h.</summary>
        public static void Geometry(OpeningRect o, Side s, out V2 n, out V2 d, out double e, out double h)
        {
            switch (s)
            {
                case Side.PlusV: n = o.V; d = o.U; e = o.HalfV; h = o.HalfU; break;
                case Side.MinusV: n = -o.V; d = o.U; e = o.HalfV; h = o.HalfU; break;
                case Side.PlusU: n = o.U; d = o.V; e = o.HalfU; h = o.HalfV; break;
                default: n = -o.U; d = o.V; e = o.HalfU; h = o.HalfV; break;
            }
        }

        /// <summary>Distance from the opening edge to the nearest beam parallel to it, beyond the edge and alongside it.</summary>
        public static double NearestParallel(OpeningRect o, Side s, IEnumerable<Member> members)
        {
            Geometry(o, s, out V2 n, out V2 d, out double e, out double h);
            double best = double.PositiveInfinity;

            foreach (Member m in members)
            {
                if (m.Length < 1e-6) continue;
                if (Math.Abs(V2.Cross(m.Dir, d)) > ParallelTolerance) continue;

                // Signed distance of the beam line beyond the edge.
                double dist = V2.Dot(m.A - o.Center, n) - e;
                if (dist < -EdgeTolerance) continue;

                // Must run alongside the opening edge (overlap along d).
                double ta = V2.Dot(m.A - o.Center, d), tb = V2.Dot(m.B - o.Center, d);
                double lo = Math.Min(ta, tb), hi = Math.Max(ta, tb);
                if (hi < -h + 1e-6 || lo > h - 1e-6) continue;

                best = Math.Min(best, Math.Max(0, dist));
            }
            return best;
        }

        /// <summary>The new beam for one side, spanning between the nearest supports on each end, or null.</summary>
        public static Proposal TrySpan(OpeningRect o, Side s, double offsetFt, IEnumerable<Member> members)
        {
            Geometry(o, s, out V2 n, out V2 d, out double e, out double h);
            V2 origin = o.Center + n * (e + offsetFt);

            double tStart = double.NegativeInfinity, tEnd = double.PositiveInfinity;
            Member startM = null, endM = null;

            foreach (Member m in members)
            {
                if (m.Length < 1e-6) continue;
                V2 md = m.B - m.A;
                double den = V2.Cross(d, md);
                if (Math.Abs(den) < ParallelTolerance * md.Length) continue;   // parallel: not a support

                // origin + d*t = m.A + md*u
                V2 w = m.A - origin;
                double t = V2.Cross(w, md) / den;
                double u = V2.Cross(w, d) / den;
                double tolU = EndTolerance / md.Length;
                if (u < -tolU || u > 1 + tolU) continue;

                if (t <= -h + 1e-6 && t > tStart) { tStart = t; startM = m; }
                if (t >= h - 1e-6 && t < tEnd) { tEnd = t; endM = m; }
            }

            if (startM == null || endM == null) return null;
            return new Proposal
            {
                Opening = o,
                Side = s,
                Normal = n,
                Start = origin + d * tStart,
                End = origin + d * tEnd,
                StartSupport = startM,
                EndSupport = endM
            };
        }

        /// <summary>Compass label for an outward direction in plan (project north = +Y).</summary>
        public static string Compass(V2 n)
        {
            double a = Math.Atan2(n.Y, n.X) * 180 / Math.PI;
            if (a >= -45 && a < 45) return "East";
            if (a >= 45 && a < 135) return "North";
            if (a >= -135 && a < -45) return "South";
            return "West";
        }
    }

    /// <summary>Feet-and-inches entry: 2'-0", 2', 24", 2' 6", 2.5' or a bare number in the field's unit.</summary>
    public static class FeetInches
    {
        public static bool TryParse(string text, bool bareIsFeet, out double feet)
        {
            feet = 0;
            string t = (text ?? "").Trim().Replace('’', '\'').Replace('”', '"').Replace("''", "\"");
            if (t.Length == 0) return false;

            var m = Regex.Match(t, @"^(?:(?<ft>\d+(?:\.\d+)?)\s*')?\s*-?\s*(?:(?<in>\d+(?:\.\d+)?)(?:\s+(?<n>\d+)/(?<d>\d+))?\s*""?)?$");
            if (!m.Success || (!m.Groups["ft"].Success && !m.Groups["in"].Success)) return false;

            bool hasFeetMark = t.Contains("'");
            bool hasInchMark = t.Contains("\"");
            double f = m.Groups["ft"].Success ? double.Parse(m.Groups["ft"].Value, CultureInfo.InvariantCulture) : 0;
            double i = m.Groups["in"].Success ? double.Parse(m.Groups["in"].Value, CultureInfo.InvariantCulture) : 0;
            if (m.Groups["n"].Success)
            {
                double den = double.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture);
                if (den == 0) return false;
                i += double.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture) / den;
            }

            if (!hasFeetMark && !hasInchMark)
                feet = bareIsFeet ? i : i / 12.0;   // bare number: the field's own unit
            else
                feet = f + i / 12.0;
            return feet >= 0;
        }

        /// <summary>Formats feet as 2'-0", 6", 1'-6 1/2" (to the nearest 1/16").</summary>
        public static string Format(double feet)
        {
            int sixteenths = (int)Math.Round(Math.Abs(feet) * 12 * 16, MidpointRounding.AwayFromZero);
            int ft = sixteenths / (12 * 16);
            int rem = sixteenths % (12 * 16);
            int inch = rem / 16, frac = rem % 16, den = 16;
            while (frac > 0 && frac % 2 == 0) { frac /= 2; den /= 2; }
            string inches = frac == 0 ? $"{inch}\"" : $"{inch} {frac}/{den}\"";
            return ft == 0 ? inches : $"{ft}'-{inches}";
        }
    }
}
