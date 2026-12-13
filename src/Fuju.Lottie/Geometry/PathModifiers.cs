namespace Fuju.Lottie.Geometry;

/// <summary>
/// The modifiers that change each contour on its own: rounded corners, pucker and bloat, twist and zig zag. Each reads a
/// contour of the buffer and writes the result as a new contour. Rounded corners, pucker and bloat and zig zag follow
/// lottie-web 5.12.2's geometry vertex for vertex (<c>RoundCornersModifier.processPath</c>,
/// <c>PuckerAndBloatModifier.processPath</c>, <c>ZigZagModifier.processPath</c>).
/// </summary>
internal static class PathModifiers
{
    /// <summary>
    /// Rounded corners: each corner (a vertex without tangents; not the ends of an open contour) becomes two vertices at
    /// most <paramref name="radius"/> along its segments (at most half their length), with tangents towards the corner of
    /// <see cref="ShapeGeometry.RoundCorner"/> times that distance (lottie-spec shapes.md, "Rounded Corners", asks for
    /// <c>E_t</c>; lottie-web uses 0.5519, which we use). A corner is told within a small tolerance, as the spec asks
    /// (lottie-web compares exactly).
    /// </summary>
    public static void RoundCorners(PathBuffer path, int index, float radius)
    {
        Contour c = path.Contour(index);
        path.BeginContour();
        int n = c.Count;
        for (int i = 0; i < n; i++)
        {
            Vertex v = path.Vertex(c.Start + i);
            bool corner = Near(v.Point, v.In) && Near(v.Point, v.Out);
            if (!corner || (!c.Closed && (i == 0 || i == n - 1)))
            {
                path.Add(v);
                continue;
            }

            Vector2 current = v.Point;
            Vector2 previous = path.Vertex(c.Start + (i == 0 ? n - 1 : i - 1)).Point;
            float distance = Vector2.Distance(current, previous);
            float along = distance > 0 ? MathF.Min(distance / 2, radius) / distance : 0;
            Vector2 p = current + ((previous - current) * along);
            path.Add(p, p, p - ((p - current) * ShapeGeometry.RoundCorner));

            Vector2 next = path.Vertex(c.Start + (i == n - 1 ? 0 : i + 1)).Point;
            distance = Vector2.Distance(current, next);
            along = distance > 0 ? MathF.Min(distance / 2, radius) / distance : 0;
            p = current + ((next - current) * along);
            path.Add(p, p - ((p - current) * ShapeGeometry.RoundCorner), p);
        }

        path.EndContour(c.Closed);
    }

    private static bool Near(Vector2 a, Vector2 b) => Vector2.DistanceSquared(a, b) <= 1e-8f;

    /// <summary>
    /// Pucker and bloat: <paramref name="amount"/> percent of the way from each vertex towards the mean of the vertices,
    /// and the tangents' control points the same amount the other way (lottie-spec shapes.md, "Pucker / Bloat", and
    /// lottie-web's, per contour).
    /// </summary>
    public static void PuckerBloat(PathBuffer path, int index, float amount)
    {
        Contour c = path.Contour(index);
        float a = amount / 100;
        Vector2 center = Vector2.Zero;
        for (int i = 0; i < c.Count; i++)
            center += path.Vertex(c.Start + i).Point;
        if (c.Count > 0)
            center /= c.Count;
        path.BeginContour();
        for (int i = 0; i < c.Count; i++)
        {
            Vertex v = path.Vertex(c.Start + i);
            path.Add(v.Point + ((center - v.Point) * a), v.In + ((center - v.In) * -a), v.Out + ((center - v.Out) * -a));
        }

        path.EndContour(c.Closed);
    }

    /// <summary>
    /// Twist: every point (vertices and control points) turns about <paramref name="center"/> by <paramref name="angle"/>
    /// degrees (clockwise positive) at the centre, less with distance, and not at all at the farthest vertex. Our own
    /// definition: lottie-spec does not define Twist, and neither lottie-web 5.12.2 nor Skottie implements it.
    /// </summary>
    public static void Twist(PathBuffer path, int first, int count, float angle, Vector2 center)
    {
        float reach = 0;
        for (int k = first; k < first + count; k++)
        {
            Contour c = path.Contour(k);
            for (int i = 0; i < c.Count; i++)
                reach = MathF.Max(reach, Vector2.Distance(path.Vertex(c.Start + i).Point, center));
        }

        float radians = angle * MathF.PI / 180;
        for (int k = first; k < first + count; k++)
        {
            Contour c = path.Contour(k);
            path.BeginContour();
            for (int i = 0; i < c.Count; i++)
            {
                Vertex v = path.Vertex(c.Start + i);
                path.Add(Turn(v.Point), Turn(v.In), Turn(v.Out));
            }

            path.EndContour(c.Closed);
        }

        Vector2 Turn(Vector2 p)
        {
            if (reach <= 0)
                return p;
            float weight = MathF.Max(0, 1 - (Vector2.Distance(p, center) / reach));
            return Vector2.Transform(p - center, Matrix3x2.CreateRotation(radians * weight)) + center;
        }
    }

    /// <summary>
    /// Zig zag, as lottie-web's: each segment gets <paramref name="frequency"/> ridges between its ends, alternately
    /// <paramref name="amplitude"/> either side along the normal, and each vertex one too; smooth points
    /// (<paramref name="smooth"/>, point type 2) get tangents along the path. Segments are taken as lottie-web's
    /// <c>PolynomialBezier.shapeSegment</c> takes them, linearised; a contour without a segment gives nothing.
    /// </summary>
    public static void ZigZag(PathBuffer path, int index, float amplitude, int frequency, bool smooth)
    {
        Contour c = path.Contour(index);
        int count = c.Closed ? c.Count : c.Count - 1;
        if (count <= 0)
            return;
        path.BeginContour();

        float direction = -1;
        Corner(path, c, 0, amplitude, frequency, smooth, direction);
        for (int i = 0; i < count; i++)
        {
            Cubic segment = OffsetPath.Linearized(path.Segment(c, i));
            direction = SegmentRidges(path, segment, amplitude, frequency, smooth, -direction);
            Corner(path, c, i + 1, amplitude, frequency, smooth, direction);
        }

        // A closed contour ends with its first vertex's ridge again, on whichever side the alternation reaches, as lottie-web's does.
        path.EndContour(c.Closed);

        static void Corner(PathBuffer path, in Contour c, int current, float amplitude, int frequency, bool smooth, float direction)
        {
            int n = c.Count;
            Vector2 point = path.Vertex(c.Start + (current % n)).Point;
            Vector2 previous = path.Vertex(c.Start + (current == 0 ? n - 1 : current - 1)).Point;
            Vector2 next = path.Vertex(c.Start + ((current + 1) % n)).Point;

            // The perpendicular of the chord from the previous vertex to the next, rotated as lottie-web rotates it.
            Vector2 chord = next - previous;
            Vector2 perpendicular = new(chord.Y, -chord.X);
            float angle = -MathF.Atan2(perpendicular.Y, perpendicular.X);
            float prevDist = smooth ? Vector2.Distance(point, previous) : 0;
            float nextDist = smooth ? Vector2.Distance(point, next) : 0;
            SetPoint(path, point, angle, direction, amplitude, nextDist / ((frequency + 1) * 2), prevDist / ((frequency + 1) * 2));
        }

        static float SegmentRidges(PathBuffer path, in Cubic segment, float amplitude, int frequency, bool smooth, float direction)
        {
            for (int i = 0; i < frequency; i++)
            {
                float t = (i + 1) / (float)(frequency + 1);
                float dist = smooth ? Vector2.Distance(segment.P3, segment.P0) : 0;
                Vector2 derivative = segment.Derivative(t);
                float angle = MathF.Atan2(derivative.X, derivative.Y);
                SetPoint(path, segment.Point(t), angle, direction, amplitude, dist / ((frequency + 1) * 2), dist / ((frequency + 1) * 2));
                direction = -direction;
            }

            return direction;
        }

        static void SetPoint(PathBuffer path, Vector2 point, float angle, float direction, float amplitude, float outAmplitude, float inAmplitude)
        {
            float angO = angle - (MathF.PI / 2);
            float angI = angle + (MathF.PI / 2);
            float px = point.X + (MathF.Cos(angle) * direction * amplitude);
            float py = point.Y - (MathF.Sin(angle) * direction * amplitude);
            Vector2 p = new(px, py);
            path.Add(p, new Vector2(px + (MathF.Cos(angI) * inAmplitude), py - (MathF.Sin(angI) * inAmplitude)),
                new Vector2(px + (MathF.Cos(angO) * outAmplitude), py - (MathF.Sin(angO) * outAmplitude)));
        }
    }
}
