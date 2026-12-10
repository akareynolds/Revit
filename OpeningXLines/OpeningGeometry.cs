using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace OpeningXLines
{
    /// <summary>Simple 2D point used for plan-view geometry.</summary>
    public readonly struct P2
    {
        public readonly double X;
        public readonly double Y;
        public P2(double x, double y) { X = x; Y = y; }

        public static P2 operator +(P2 a, P2 b) => new P2(a.X + b.X, a.Y + b.Y);
        public static P2 operator -(P2 a, P2 b) => new P2(a.X - b.X, a.Y - b.Y);
        public static P2 operator *(P2 a, double s) => new P2(a.X * s, a.Y * s);
        public static double Cross(P2 a, P2 b) => a.X * b.Y - a.Y * b.X;
        public static double Dot(P2 a, P2 b) => a.X * b.X + a.Y * b.Y;
        public double DistanceTo(P2 o) => Math.Sqrt((X - o.X) * (X - o.X) + (Y - o.Y) * (Y - o.Y));
        public static P2 From(XYZ p) => new P2(p.X, p.Y);
    }

    /// <summary>One diagonal of the X, in plan.</summary>
    public readonly struct Seg
    {
        public readonly P2 A;
        public readonly P2 B;
        public Seg(P2 a, P2 b) { A = a; B = b; }

        public bool SameAs(Seg o, double tol) =>
            (A.DistanceTo(o.A) < tol && B.DistanceTo(o.B) < tol) ||
            (A.DistanceTo(o.B) < tol && B.DistanceTo(o.A) < tol);
    }

    public static class OpeningGeometry
    {
        /// <summary>
        /// Returns the hole loops in the floor's top face(s). This catches every way an opening
        /// can be made: inner loops in the floor sketch, shaft openings, and vertical/by-face openings.
        /// </summary>
        public static List<CurveLoop> GetOpeningLoops(Floor floor)
        {
            var result = new List<CurveLoop>();

            foreach (Reference r in HostObjectUtils.GetTopFaces(floor))
            {
                if (!(floor.GetGeometryObjectFromReference(r) is Face face)) continue;

                IList<CurveLoop> loops = face.GetEdgesAsCurveLoops();
                if (loops == null || loops.Count < 2) continue;

                // The outer boundary is the loop with the largest plan area; the rest are holes.
                int outer = 0;
                double maxArea = -1;
                for (int i = 0; i < loops.Count; i++)
                {
                    double a = Math.Abs(Area(Tessellate(loops[i])));
                    if (a > maxArea) { maxArea = a; outer = i; }
                }

                for (int i = 0; i < loops.Count; i++)
                    if (i != outer) result.Add(loops[i]);
            }

            return result;
        }

        /// <summary>
        /// Builds the two diagonals for an opening.
        /// Four-sided openings: corner to corner.
        /// Anything else (round, many-sided): diagonals of the opening's bounding rectangle,
        /// trimmed to the opening edge.
        /// </summary>
        public static List<Seg> GetXLines(CurveLoop loop, out double maxDimension, out P2 center)
        {
            var lines = new List<Seg>();
            List<Curve> curves = loop.ToList();
            List<P2> pts = Tessellate(loop);

            // Orient the bounding rectangle to the longest straight edge (handles skewed openings).
            var u = new P2(1, 0);
            double longest = 0;
            foreach (Curve c in curves)
            {
                if (!(c is Line ln)) continue;
                P2 d = P2.From(ln.GetEndPoint(1)) - P2.From(ln.GetEndPoint(0));
                double len = Math.Sqrt(P2.Dot(d, d));
                if (len > longest) { longest = len; u = d * (1.0 / len); }
            }
            var v = new P2(-u.Y, u.X);

            double umin = double.MaxValue, umax = double.MinValue, vmin = double.MaxValue, vmax = double.MinValue;
            foreach (P2 p in pts)
            {
                double pu = P2.Dot(p, u), pv = P2.Dot(p, v);
                umin = Math.Min(umin, pu); umax = Math.Max(umax, pu);
                vmin = Math.Min(vmin, pv); vmax = Math.Max(vmax, pv);
            }
            maxDimension = Math.Max(umax - umin, vmax - vmin);
            center = u * ((umin + umax) / 2) + v * ((vmin + vmax) / 2);

            // Four straight sides: connect opposite corners.
            if (curves.Count == 4 && curves.All(c => c is Line))
            {
                P2[] c4 = curves.Select(c => P2.From(c.GetEndPoint(0))).ToArray();
                lines.Add(new Seg(c4[0], c4[2]));
                lines.Add(new Seg(c4[1], c4[3]));
                return lines;
            }

            // General shape: rectangle diagonals trimmed to the opening edge.
            P2 Corner(double a, double b) => u * a + v * b;
            var diagonals = new[]
            {
                new Seg(Corner(umin, vmin), Corner(umax, vmax)),
                new Seg(Corner(umin, vmax), Corner(umax, vmin))
            };

            foreach (Seg d in diagonals)
                if (Clip(d, pts, out Seg clipped)) lines.Add(clipped);

            return lines;
        }

        /// <summary>Trims a segment to its first and last crossing of the polygon edge.</summary>
        private static bool Clip(Seg s, List<P2> poly, out Seg result)
        {
            double tmin = double.MaxValue, tmax = double.MinValue;
            int n = poly.Count;
            for (int i = 0; i < n; i++)
            {
                if (Intersect(s.A, s.B, poly[i], poly[(i + 1) % n], out double t))
                {
                    tmin = Math.Min(tmin, t);
                    tmax = Math.Max(tmax, t);
                }
            }

            result = default;
            if (tmin == double.MaxValue || tmax - tmin < 1e-6) return false;

            P2 dir = s.B - s.A;
            result = new Seg(s.A + dir * tmin, s.A + dir * tmax);
            return true;
        }

        private static bool Intersect(P2 a, P2 b, P2 c, P2 d, out double t)
        {
            t = 0;
            P2 r = b - a, s = d - c;
            double den = P2.Cross(r, s);
            if (Math.Abs(den) < 1e-12) return false;
            P2 ac = c - a;
            t = P2.Cross(ac, s) / den;
            double w = P2.Cross(ac, r) / den;
            const double e = 1e-6;
            return t >= -e && t <= 1 + e && w >= -e && w <= 1 + e;
        }

        public static List<P2> Tessellate(CurveLoop loop)
        {
            var pts = new List<P2>();
            foreach (Curve c in loop)
            {
                IList<XYZ> tp = c.Tessellate();
                for (int i = 0; i < tp.Count - 1; i++) pts.Add(P2.From(tp[i]));
            }
            return pts;
        }

        private static double Area(List<P2> pts)
        {
            double a = 0;
            for (int i = 0; i < pts.Count; i++)
                a += P2.Cross(pts[i], pts[(i + 1) % pts.Count]);
            return a / 2;
        }
    }
}
