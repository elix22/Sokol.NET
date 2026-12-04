using System;
using System.Collections.Generic;
using System.Numerics;
using Clipper2Lib;

namespace Anim2D
{
    /// <summary>How two outlines combine: everything either covers, the first less the second, what both cover, what one covers.</summary>
    public enum PathOp : byte { Union, Subtract, Intersect, Exclude }

    /// <summary>
    /// Merge and subtract for vector outlines (plan M8): two sets of contours in one space are flattened, combined by
    /// Clipper2 (Boost licence, <c>Core/ThirdParty/Clipper2</c>) and simplified back into straight-sided contours. The
    /// result fills with the non-zero rule: outlines and holes come out turning opposite ways.
    /// </summary>
    public static class PathBoolean
    {
        /// <summary>
        /// <paramref name="a"/> combined with <paramref name="b"/> by <paramref name="op"/>, each filled by its own rule.
        /// Curves are followed to within <paramref name="tolerance"/> (shape units); open contours count as closed.
        /// Returns no contours when nothing is left.
        /// </summary>
        public static List<ShapeContour> Apply(IReadOnlyList<ShapeContour> a, FillRule ruleA, IReadOnlyList<ShapeContour> b, FillRule ruleB,
                                               PathOp op, float tolerance = 0.1f)
        {
            // Each side first made a clean set of outlines by its own rule (a union with itself), so the operation can
            // use one rule for both.
            var pa = Clipper.BooleanOp(ClipType.Union, Flat(a, tolerance), null, Rule(ruleA), Decimals(tolerance));
            var pb = Clipper.BooleanOp(ClipType.Union, Flat(b, tolerance), null, Rule(ruleB), Decimals(tolerance));
            var type = op switch { PathOp.Union => ClipType.Union, PathOp.Subtract => ClipType.Difference, PathOp.Intersect => ClipType.Intersection, _ => ClipType.Xor };
            var result = Clipper.BooleanOp(type, pa, pb, Clipper2Lib.FillRule.NonZero, Decimals(tolerance));
            // points a straight line would pass within a quarter of the tolerance are dropped
            result = Clipper.SimplifyPaths(result, tolerance * 0.25, true);
            var o = new List<ShapeContour>(result.Count);
            for (int i = 0; i < result.Count; i++)
            {
                var p = result[i];
                if (p.Count < 3) continue;
                var pts = new List<Vector2>(p.Count);
                for (int j = 0; j < p.Count; j++) pts.Add(new Vector2((float)p[j].x, (float)p[j].y));
                o.Add(new ShapeContour { Closed = true, Knots = FitCurves(pts, tolerance * 2) });
            }
            return o;
        }

        // ── Curves back from points (the published method of fitting digitized curves: Schneider, Graphics Gems 1990) ──

        /// <summary>
        /// Knots for a closed outline through <paramref name="pts"/>: split at sharp corners (they stay corners), each run
        /// between them fitted with as few cubic curves as keep every point within <paramref name="error"/>.
        /// </summary>
        public static float[] FitCurves(List<Vector2> pts, float error)
        {
            int n = pts.Count;
            // corners: a turn sharper than about 35 degrees
            var corner = new bool[n];
            int corners = 0;
            for (int i = 0; i < n; i++)
            {
                var d0 = pts[i] - pts[(i + n - 1) % n]; var d1 = pts[(i + 1) % n] - pts[i];
                if (d0.LengthSquared() < 1e-12f || d1.LengthSquared() < 1e-12f) continue;
                if (Vector2.Dot(Vector2.Normalize(d0), Vector2.Normalize(d1)) < 0.82f) { corner[i] = true; corners++; }
            }
            var knots = new List<float>();
            // a smooth closed curve (no corner): the run starts and ends at point 0, its ends' tangents shared
            int start = 0;
            if (corners > 0) while (!corner[start]) start++;
            var segs = new List<(Vector2 p0, Vector2 c0, Vector2 c1, Vector2 p1)>();
            int at = start;
            do
            {
                int end = (at + 1) % n;
                while (end != start && !corner[end]) end = (end + 1) % n;
                var run = new List<Vector2>();
                for (int k = at; ; k = (k + 1) % n) { run.Add(pts[k]); if (k == end && run.Count > 1) break; }
                Vector2 t0, t1;
                if (corners == 0)
                {
                    // the tangent at the seam, from its two neighbours
                    t0 = Vector2.Normalize(pts[1 % n] - pts[n - 1]); t1 = -t0;
                }
                else { t0 = Vector2.Normalize(run[1] - run[0]); t1 = Vector2.Normalize(run[^2] - run[^1]); }
                FitRun(run, 0, run.Count - 1, t0, t1, error, segs, 0);
                at = end;
            } while (at != start);
            // segments to knots: each knot's in handle is the previous segment's second control point
            int m = segs.Count;
            var k6 = new float[m * 6];
            for (int i = 0; i < m; i++)
            {
                var (p0, c0, _, _) = segs[i];
                var prevC1 = segs[(i + m - 1) % m].c1;
                k6[i * 6] = prevC1.X; k6[i * 6 + 1] = prevC1.Y; k6[i * 6 + 2] = p0.X; k6[i * 6 + 3] = p0.Y; k6[i * 6 + 4] = c0.X; k6[i * 6 + 5] = c0.Y;
            }
            return k6;
        }

        static void FitRun(List<Vector2> d, int first, int last, Vector2 t0, Vector2 t1, float error,
                           List<(Vector2, Vector2, Vector2, Vector2)> o, int depth)
        {
            int count = last - first + 1;
            if (count == 2 || depth > 24)
            {
                // two points (or given up): a straight line, its handles on its ends
                o.Add((d[first], d[first], d[last], d[last]));
                return;
            }
            var u = ChordParams(d, first, last);
            var bez = Generate(d, first, last, u, t0, t1);
            var (maxErr, split) = MaxError(d, first, last, bez, u);
            if (maxErr < error * error) { o.Add(bez); return; }
            // close: reparameterise a few times (Newton) and try again
            if (maxErr < error * error * 16)
            {
                for (int it = 0; it < 4; it++)
                {
                    for (int i = 0; i < u.Length; i++) u[i] = Newton(bez, d[first + i], u[i]);
                    bez = Generate(d, first, last, u, t0, t1);
                    (maxErr, split) = MaxError(d, first, last, bez, u);
                    if (maxErr < error * error) { o.Add(bez); return; }
                }
            }
            // split at the worst point, the tangent there shared by both halves
            var tc = d[split - 1] - d[split + 1];
            tc = tc.LengthSquared() > 1e-12f ? Vector2.Normalize(tc) : Vector2.Normalize(d[split - 1] - d[split]);
            FitRun(d, first, split, t0, tc, error, o, depth + 1);
            FitRun(d, split, last, -tc, t1, error, o, depth + 1);
        }

        static float[] ChordParams(List<Vector2> d, int first, int last)
        {
            var u = new float[last - first + 1];
            for (int i = 1; i < u.Length; i++) u[i] = u[i - 1] + Vector2.Distance(d[first + i], d[first + i - 1]);
            float total = u[^1];
            for (int i = 1; i < u.Length; i++) u[i] = total > 0 ? u[i] / total : i / (float)(u.Length - 1);
            return u;
        }

        static (Vector2, Vector2, Vector2, Vector2) Generate(List<Vector2> d, int first, int last, float[] u, Vector2 t0, Vector2 t1)
        {
            // least squares for the two handle lengths along the end tangents
            float c00 = 0, c01 = 0, c11 = 0, x0 = 0, x1 = 0;
            Vector2 p0 = d[first], p3 = d[last];
            for (int i = 0; i < u.Length; i++)
            {
                float t = u[i], mt = 1 - t;
                float b0 = mt * mt * mt, b1 = 3 * t * mt * mt, b2 = 3 * t * t * mt, b3 = t * t * t;
                var a0 = t0 * b1; var a1 = t1 * b2;
                c00 += Vector2.Dot(a0, a0); c01 += Vector2.Dot(a0, a1); c11 += Vector2.Dot(a1, a1);
                var tmp = d[first + i] - (p0 * (b0 + b1) + p3 * (b2 + b3));
                x0 += Vector2.Dot(a0, tmp); x1 += Vector2.Dot(a1, tmp);
            }
            float det = c00 * c11 - c01 * c01;
            float alpha0 = MathF.Abs(det) > 1e-12f ? (x0 * c11 - x1 * c01) / det : 0;
            float alpha1 = MathF.Abs(det) > 1e-12f ? (c00 * x1 - c01 * x0) / det : 0;
            float seg = Vector2.Distance(p0, p3), eps = 1e-6f * seg;
            if (alpha0 < eps || alpha1 < eps) alpha0 = alpha1 = seg / 3;   // degenerate: the usual third of the chord
            return (p0, p0 + t0 * alpha0, p3 + t1 * alpha1, p3);
        }

        static Vector2 At((Vector2 p0, Vector2 c0, Vector2 c1, Vector2 p1) b, float t)
        {
            float mt = 1 - t;
            return b.p0 * (mt * mt * mt) + b.c0 * (3 * t * mt * mt) + b.c1 * (3 * t * t * mt) + b.p1 * (t * t * t);
        }

        static (float, int) MaxError(List<Vector2> d, int first, int last, (Vector2, Vector2, Vector2, Vector2) b, float[] u)
        {
            float max = 0; int split = (first + last) / 2;
            for (int i = 1; i < u.Length - 1; i++)
            {
                float e = Vector2.DistanceSquared(At(b, u[i]), d[first + i]);
                if (e > max) { max = e; split = first + i; }
            }
            return (max, Math.Clamp(split, first + 1, last - 1));
        }

        static float Newton((Vector2 p0, Vector2 c0, Vector2 c1, Vector2 p1) b, Vector2 p, float t)
        {
            float mt = 1 - t;
            var q = At(b, t);
            var d1 = (b.c0 - b.p0) * (3 * mt * mt) + (b.c1 - b.c0) * (6 * mt * t) + (b.p1 - b.c1) * (3 * t * t);
            var d2 = (b.c1 - b.c0 * 2 + b.p0) * (6 * mt) + (b.p1 - b.c1 * 2 + b.c0) * (6 * t);
            float num = Vector2.Dot(q - p, d1), den = Vector2.Dot(d1, d1) + Vector2.Dot(q - p, d2);
            return MathF.Abs(den) < 1e-12f ? t : Math.Clamp(t - num / den, 0, 1);
        }

        /// <summary>The area <paramref name="contours"/> cover by the non-zero rule (shape units squared).</summary>
        public static double Area(IReadOnlyList<ShapeContour> contours, float tolerance = 0.1f) =>
            Math.Abs(Clipper.Area(Clipper.BooleanOp(ClipType.Union, Flat(contours, tolerance), null, Clipper2Lib.FillRule.NonZero, Decimals(tolerance))));

        static PathsD Flat(IReadOnlyList<ShapeContour> contours, float tolerance)
        {
            var paths = new PathsD(contours.Count);
            for (int i = 0; i < contours.Count; i++)
            {
                var pts = VectorMesh.Flatten(contours[i], tolerance);
                if (pts.Count < 3) continue;
                var p = new PathD(pts.Count);
                for (int j = 0; j < pts.Count; j++) p.Add(new PointD(pts[j].X, pts[j].Y));
                paths.Add(p);
            }
            return paths;
        }

        static Clipper2Lib.FillRule Rule(FillRule r) => r == FillRule.EvenOdd ? Clipper2Lib.FillRule.EvenOdd : Clipper2Lib.FillRule.NonZero;

        /// <summary>Decimal places kept: enough to hold a tenth of the tolerance.</summary>
        static int Decimals(float tolerance) => Math.Clamp((int)Math.Ceiling(-Math.Log10(Math.Max(tolerance, 1e-6) * 0.1)), 0, 8);
    }
}
