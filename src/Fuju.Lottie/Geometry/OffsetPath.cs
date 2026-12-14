namespace Fuju.Lottie.Geometry;

/// <summary>
/// Offset path, as lottie-web's <c>OffsetPathModifier</c> (by Mattia Basaglia, after glaxnimate) builds it: each segment,
/// split at its inflection points so that its control polygon is convex, is moved out along its normals; consecutive
/// pieces are cut where they cross; and the gaps between them are joined with a miter, round or bevel join. An open
/// contour is offset along both sides, out and back. The scratch arrays grow and are kept, so a warm instance allocates
/// nothing.
/// <para>
/// Two joins differ from lottie-web's (5.12.2, <c>OffsetPathModifier.joinLines</c>), and follow Skottie's, which offsets
/// by stroking the path 2·|a| wide with Skia's joins (<c>SkSGGeometryEffect.cpp</c> <c>OffsetEffect</c>): the miter limit
/// is a ratio, as SVG's <c>stroke-miterlimit</c> (the miter's length from the corner over the offset), where lottie-web
/// compares it with the distance from the piece's end to the miter point; and a round join is a circular arc about the
/// corner, where lottie-web takes both normals along the first piece's, so that they rarely meet, and sizes its tangents
/// from half the gap, which bulges past the arc.
/// </para>
/// </summary>
internal sealed class OffsetPath
{
    private Cubic[] _pieces = new Cubic[64];
    private int[] _groupStart = new int[32];
    private int[] _groupCount = new int[32];
    private int _pieceCount;
    private int _groupCountTotal;

    /// <summary>Writes the offset of contour <paramref name="index"/> as a new contour.</summary>
    public void Apply(PathBuffer path, int index, float amount, Model.LineJoin join, float miterLimit)
    {
        Contour c = path.Contour(index);
        _pieceCount = 0;
        _groupCountTotal = 0;
        int count = c.Closed ? c.Count : c.Count - 1;
        for (int i = 0; i < count; i++)
            AddSplit(Linearized(path.Segment(c, i)), amount);
        if (!c.Closed)
        {
            for (int i = count - 1; i >= 0; i--)
            {
                Cubic s = path.Segment(c, i);
                AddSplit(Linearized(new Cubic(s.P3, s.P2, s.P1, s.P0)), amount);
            }
        }

        PruneIntersections();
        path.BeginContour();
        bool hasLast = false;
        Vector2 lastPoint = default;
        Cubic lastSegment = default;
        // SVG's miter limit: the corner-to-tip length over the offset, at most the limit. The tip is the offset |a| from
        // the corner and d from the piece's end, so the test is |a|² + d² ≤ (limit·|a|)².
        float limit = MathF.Max(0, (miterLimit * miterLimit) - 1) * amount * amount;
        for (int g = 0; g < _groupCountTotal; g++)
        {
            int start = _groupStart[g], n = _groupCount[g];
            if (g > 0)
            {
                lastPoint = Join(path, lastSegment, _pieces[start], join, limit);
                hasLast = true;
            }

            lastSegment = _pieces[start + n - 1];
            for (int j = 0; j < n; j++)
            {
                Cubic s = _pieces[start + j];
                if (hasLast && PointEqual(s.P0, lastPoint) && path.OpenCount > 0)
                    path.Last.Out = s.P1;
                else
                    path.Add(s.P0, s.P0, s.P1);
                path.Add(s.P3, s.P2, s.P3);
                lastPoint = s.P3;
                hasLast = true;
            }
        }

        if (_groupCountTotal > 0)
            Join(path, lastSegment, _pieces[_groupStart[0]], join, limit);
        path.EndContour(c.Closed);
    }

    // ---- lottie-web's PolynomialBezier, on floats ----

    private static bool FloatEqual(float a, float b) => MathF.Abs(a - b) * 100000 <= MathF.Min(MathF.Abs(a), MathF.Abs(b));

    private static bool FloatZero(double f) => Math.Abs(f) <= 0.00001;

    private static bool PointEqual(Vector2 a, Vector2 b) => FloatEqual(a.X, b.X) && FloatEqual(a.Y, b.Y);

    /// <summary>
    /// lottie-web's <c>PolynomialBezier</c> with <c>linearize</c>: a control point on its end moves to a third (or two
    /// thirds) of the chord, each end on its own.
    /// </summary>
    internal static Cubic Linearized(in Cubic s)
    {
        Vector2 p1 = PointEqual(s.P0, s.P1) ? Vector2.Lerp(s.P0, s.P3, 1f / 3) : s.P1;
        Vector2 p2 = PointEqual(s.P2, s.P3) ? Vector2.Lerp(s.P0, s.P3, 2f / 3) : s.P2;
        return new Cubic(s.P0, p1, p2, s.P3);
    }

    private static void Split(in Cubic s, float t, out Cubic left, out Cubic right)
    {
        if (t <= 0)
        {
            left = new Cubic(s.P0, s.P0, s.P0, s.P0);
            right = s;
            return;
        }

        if (t >= 1)
        {
            left = s;
            right = new Cubic(s.P3, s.P3, s.P3, s.P3);
            return;
        }

        s.Split(t, out left, out right);
        left = Linearized(left);
        right = Linearized(right);
    }

    private static void Coefficients(in Cubic s, out Vector2 a, out Vector2 b, out Vector2 c)
    {
        a = -s.P0 + (3 * s.P1) - (3 * s.P2) + s.P3;
        b = (3 * s.P0) - (6 * s.P1) + (3 * s.P2);
        c = (-3 * s.P0) + (3 * s.P1);
    }

    /// <summary>The parameters inside (0, 1) where the curvature changes sign, in order; returns how many (0 to 2).</summary>
    private static int InflectionPoints(in Cubic s, out float first, out float second)
    {
        first = second = 0;
        Coefficients(s, out Vector2 a, out Vector2 b, out Vector2 c);
        double denom = ((double)a.Y * b.X) - ((double)a.X * b.Y);
        if (FloatZero(denom))
            return 0;
        double tcusp = -0.5 * (((double)a.Y * c.X) - ((double)a.X * c.Y)) / denom;
        double square = (tcusp * tcusp) - ((1.0 / 3) * (((double)b.Y * c.X) - ((double)b.X * c.Y)) / denom);
        if (square < 0)
            return 0;
        double root = Math.Sqrt(square);
        if (FloatZero(root))
        {
            if (root > 0 && root < 1)
            {
                first = (float)tcusp;
                return 1;
            }

            return 0;
        }

        int n = 0;
        double r0 = tcusp - root, r1 = tcusp + root;
        if (r0 > 0 && r0 < 1)
        {
            first = (float)r0;
            n++;
        }

        if (r1 > 0 && r1 < 1)
        {
            if (n == 0)
                first = (float)r1;
            else
                second = (float)r1;
            n++;
        }

        return n;
    }

    private static float TangentAngle(in Cubic s, float t)
    {
        Vector2 d = DerivativeOfPolynomial(s, t);
        return MathF.Atan2(d.Y, d.X);
    }

    private static Vector2 DerivativeOfPolynomial(in Cubic s, float t)
    {
        Coefficients(s, out Vector2 a, out Vector2 b, out Vector2 c);
        return (((3 * t * a) + (2 * b)) * t) + c;
    }

    private static Vector2 PolarOffset(Vector2 p, float angle, float length) =>
        new(p.X + (MathF.Cos(angle) * length), p.Y - (MathF.Sin(angle) * length));

    /// <summary>Where the line through the first two points meets the line through the last two; false if they are parallel.</summary>
    private static bool LineIntersection(Vector2 start1, Vector2 end1, Vector2 start2, Vector2 end2, out Vector2 at)
    {
        // Homogeneous coordinates: the cross product of the two lines' cross products.
        double l1x = ((double)start1.Y * 1) - (1 * (double)end1.Y);
        double l1y = (1 * (double)end1.X) - ((double)start1.X * 1);
        double l1z = ((double)start1.X * end1.Y) - ((double)start1.Y * end1.X);
        double l2x = ((double)start2.Y * 1) - (1 * (double)end2.Y);
        double l2y = (1 * (double)end2.X) - ((double)start2.X * 1);
        double l2z = ((double)start2.X * end2.Y) - ((double)start2.Y * end2.X);
        double rx = (l1y * l2z) - (l1z * l2y);
        double ry = (l1z * l2x) - (l1x * l2z);
        double rz = (l1x * l2y) - (l1y * l2x);
        if (FloatZero(rz))
        {
            at = default;
            return false;
        }

        at = new Vector2((float)(rx / rz), (float)(ry / rz));
        return true;
    }

    private static void LinearOffset(Vector2 p1, Vector2 p2, float amount, out Vector2 a, out Vector2 b)
    {
        float angle = MathF.Atan2(p2.X - p1.X, p2.Y - p1.Y);
        a = PolarOffset(p1, angle, amount);
        b = PolarOffset(p2, angle, amount);
    }

    private static Cubic OffsetSegment(in Cubic s, float amount)
    {
        LinearOffset(s.P0, s.P1, amount, out Vector2 p0, out Vector2 p1a);
        LinearOffset(s.P1, s.P2, amount, out Vector2 p1b, out Vector2 p2b);
        LinearOffset(s.P2, s.P3, amount, out Vector2 p2a, out Vector2 p3);
        if (!LineIntersection(p0, p1a, p1b, p2b, out Vector2 p1))
            p1 = p1a;
        if (!LineIntersection(p2a, p3, p1b, p2b, out Vector2 p2))
            p2 = p2a;
        return new Cubic(p0, p1, p2, p3);
    }

    /// <summary>Adds a segment's offset, split at its inflection points, as one group of pieces.</summary>
    private void AddSplit(in Cubic segment, float amount)
    {
        EnsureCapacity(3);
        _groupStart[_groupCountTotal] = _pieceCount;
        int n = InflectionPoints(segment, out float f0, out float f1);
        if (n == 0)
        {
            _pieces[_pieceCount++] = OffsetSegment(segment, amount);
        }
        else if (n == 1 || FloatEqual(f1, 1))
        {
            Split(segment, f0, out Cubic left, out Cubic right);
            _pieces[_pieceCount++] = OffsetSegment(left, amount);
            _pieces[_pieceCount++] = OffsetSegment(right, amount);
        }
        else
        {
            Split(segment, f0, out Cubic left, out Cubic rest);
            float t = (f1 - f0) / (1 - f0);
            Split(rest, t, out Cubic mid, out Cubic right);
            _pieces[_pieceCount++] = OffsetSegment(left, amount);
            _pieces[_pieceCount++] = OffsetSegment(mid, amount);
            _pieces[_pieceCount++] = OffsetSegment(right, amount);
        }

        _groupCount[_groupCountTotal] = _pieceCount - _groupStart[_groupCountTotal];
        _groupCountTotal++;
    }

    private void EnsureCapacity(int pieces)
    {
        if (_pieceCount + pieces > _pieces.Length)
            Array.Resize(ref _pieces, Math.Max(_pieces.Length * 2, _pieceCount + pieces));
        if (_groupCountTotal + 1 > _groupStart.Length)
        {
            Array.Resize(ref _groupStart, _groupStart.Length * 2);
            Array.Resize(ref _groupCount, _groupCount.Length * 2);
        }
    }

    private void PruneIntersections()
    {
        for (int i = 1; i < _groupCountTotal; i++)
            PruneSegmentIntersection(i - 1, i);
        if (_groupCountTotal > 1)
            PruneSegmentIntersection(_groupCountTotal - 1, 0);
    }

    /// <summary>Cuts the end of group <paramref name="a"/> and the start of group <paramref name="b"/> where they cross.</summary>
    private void PruneSegmentIntersection(int a, int b)
    {
        int aStart = _groupStart[a], aCount = _groupCount[a];
        int bStart = _groupStart[b], bCount = _groupCount[b];
        Cubic aLast = _pieces[aStart + aCount - 1];
        Cubic bFirst = _pieces[bStart];
        bool first = GetIntersection(aLast, bFirst, out float t1, out float t2);
        if (aCount > 1 && bCount > 1 && GetIntersection(_pieces[aStart], _pieces[bStart + bCount - 1], out float u1, out float u2))
        {
            Split(_pieces[aStart], u1, out Cubic left, out _);
            Split(_pieces[bStart + bCount - 1], u2, out _, out Cubic right);
            _pieces[aStart] = left;
            _groupCount[a] = 1;
            int bLast = bStart + bCount - 1;
            _pieces[bLast] = right;
            _groupStart[b] = bLast;
            _groupCount[b] = 1;
            return;
        }

        if (first)
        {
            Split(aLast, t1, out Cubic left, out _);
            Split(bFirst, t2, out _, out Cubic right);
            _pieces[aStart + aCount - 1] = left;
            _pieces[bStart] = right;
        }
    }

    /// <summary>The first crossing of two pieces, skipping one at the very end of the first.</summary>
    private static bool GetIntersection(in Cubic a, in Cubic b, out float ta, out float tb)
    {
        Span<Vector2> found = stackalloc Vector2[2];
        int count = 0;
        Intersections(new Box(a, 0, 1), new Box(b, 0, 1), 0, 2, found, ref count);
        int pick = count > 0 && FloatEqual(found[0].X, 1) ? 1 : 0;
        if (pick < count)
        {
            ta = found[pick].X;
            tb = found[pick].Y;
            return true;
        }

        ta = tb = 0;
        return false;
    }

    /// <summary>A piece of a curve and its bounding box, for intersecting by subdivision.</summary>
    private readonly struct Box
    {
        public readonly Cubic Curve;
        public readonly float T1, T2;
        public readonly float Cx, Cy, Width, Height;

        public Box(in Cubic curve, float t1, float t2)
        {
            Curve = curve;
            T1 = t1;
            T2 = t2;
            Extrema(curve, 0, out float minX, out float maxX);
            Extrema(curve, 1, out float minY, out float maxY);
            Cx = (minX + maxX) / 2;
            Cy = (minY + maxY) / 2;
            Width = maxX - minX;
            Height = maxY - minY;
        }

        public float T => (T1 + T2) / 2;

        public void Halves(out Box left, out Box right)
        {
            Split(Curve, 0.5f, out Cubic l, out Cubic r);
            left = new Box(l, T1, T);
            right = new Box(r, T, T2);
        }

        private static void Extrema(in Cubic c, int axis, out float min, out float max)
        {
            float p0 = axis == 0 ? c.P0.X : c.P0.Y, p1 = axis == 0 ? c.P1.X : c.P1.Y;
            float p2 = axis == 0 ? c.P2.X : c.P2.Y, p3 = axis == 0 ? c.P3.X : c.P3.Y;
            min = MathF.Min(p0, p3);
            max = MathF.Max(p0, p3);
            float a = -p0 + (3 * p1) - (3 * p2) + p3, b = (3 * p0) - (6 * p1) + (3 * p2), cc = (-3 * p0) + (3 * p1);

            // The roots of the derivative 3a t² + 2b t + c.
            float qa = 3 * a, qb = 2 * b;
            if (qa == 0)
                return;
            float disc = (qb * qb) - (4 * qa * cc);
            if (disc < 0)
                return;
            float sq = MathF.Sqrt(disc);
            for (int k = 0; k < 2; k++)
            {
                float t = ((-qb) + (k == 0 ? -sq : sq)) / (2 * qa);
                if (t > 0 && t < 1)
                {
                    float v = (((a * t) + b) * t + cc) * t + p0;
                    min = MathF.Min(min, v);
                    max = MathF.Max(max, v);
                }
            }
        }
    }

    private static void Intersections(in Box d1, in Box d2, int depth, float tolerance, Span<Vector2> found, ref int count)
    {
        if (count >= found.Length)
            return;
        if (!(MathF.Abs(d1.Cx - d2.Cx) * 2 < d1.Width + d2.Width && MathF.Abs(d1.Cy - d2.Cy) * 2 < d1.Height + d2.Height))
            return;
        if (depth >= 7 || (d1.Width <= tolerance && d1.Height <= tolerance && d2.Width <= tolerance && d2.Height <= tolerance))
        {
            found[count++] = new Vector2(d1.T, d2.T);
            return;
        }

        d1.Halves(out Box a0, out Box a1);
        d2.Halves(out Box b0, out Box b1);
        Intersections(a0, b0, depth + 1, tolerance, found, ref count);
        Intersections(a0, b1, depth + 1, tolerance, found, ref count);
        Intersections(a1, b0, depth + 1, tolerance, found, ref count);
        Intersections(a1, b1, depth + 1, tolerance, found, ref count);
    }

    /// <summary>The unit tangent of a piece at an end, from its nearest distinct control point.</summary>
    private static Vector2 Direction(in Cubic s, float t)
    {
        Vector2 d = s.Derivative(t);
        if (d.LengthSquared() < 1e-12f)
            d = t < 0.5f ? s.P2 - s.P0 : s.P3 - s.P1;
        if (d.LengthSquared() < 1e-12f)
            d = s.P3 - s.P0;
        float length = d.Length();
        return length > 0 ? d / length : Vector2.UnitX;
    }

    /// <summary>Joins the end of one piece to the start of the next; returns the point the output reached.</summary>
    private static Vector2 Join(PathBuffer path, in Cubic seg1, in Cubic seg2, Model.LineJoin join, float limitSquared)
    {
        Vector2 p0 = seg1.P3;
        Vector2 p1 = seg2.P0;
        if (join == Model.LineJoin.Bevel || PointEqual(p0, p1))
            return p0;
        if (join == Model.LineJoin.Round)
        {
            // A circular arc from the end of one piece to the start of the next, about the point where their normals meet
            // (the corner they were offset from), as a stroke's round join (see the class's remarks).
            Vector2 d0 = Direction(seg1, 1), d1 = Direction(seg2, 0);
            Vector2 n0 = new(-d0.Y, d0.X), n1 = new(-d1.Y, d1.X);
            float cross = (n0.X * n1.Y) - (n0.Y * n1.X);
            float k;
            if (MathF.Abs(cross) > 1e-4f)
            {
                Vector2 delta = p1 - p0;
                float along = ((delta.X * n1.Y) - (delta.Y * n1.X)) / cross;
                Vector2 center = p0 + (n0 * along);
                Vector2 a = p0 - center, b = p1 - center;
                float radius = a.Length();
                float sweep = MathF.Abs(MathF.Atan2((a.X * b.Y) - (a.Y * b.X), Vector2.Dot(a, b)));
                k = radius * 4 / 3 * MathF.Tan(sweep / 4);
            }
            else
            {
                k = Vector2.Distance(p0, p1) * ShapeGeometry.RoundCorner; // Parallel: half a circle across the gap.
            }

            path.Last.Out = p0 + (d0 * k);
            path.Add(p1, p1 - (d1 * k), p1);
            return p1;
        }

        Vector2 t0 = PointEqual(p0, seg1.P2) ? seg1.P0 : seg1.P2;
        Vector2 t1 = PointEqual(p1, seg2.P1) ? seg2.P3 : seg2.P1;
        if (LineIntersection(t0, p0, p1, t1, out Vector2 intersection) && Vector2.DistanceSquared(intersection, p0) <= limitSquared)
        {
            path.Add(intersection);
            return intersection;
        }

        return p0;
    }
}
