namespace Fuju.Lottie.Geometry;

/// <summary>
/// The paths of Lottie's parametric shapes, vertex for vertex as lottie-spec's rendering instructions (shapes.md) and
/// lottie-web 5.12.2 (<c>ShapeProperty.js</c>) draw them, so that trim paths and the other modifiers find the same start
/// point and direction. Direction 3 (<c>d</c>) reverses a shape, keeping its first vertex; anything else, a missing
/// <c>d</c> included, draws it clockwise, as Skottie's <c>Rectangle.cpp</c> and <c>Ellipse.cpp</c> do (lottie-web draws a
/// rectangle without <c>d</c> reversed, and an ellipse or star without it clockwise).
/// </summary>
internal static class ShapeGeometry
{
    /// <summary>The length of a quarter ellipse's tangents over its radius (lottie-spec's <c>E_t</c>; lottie-web rounds it to 0.5519).</summary>
    public const float EllipseTangent = 0.5519150244935105707435627f;

    /// <summary>The control-point constant of rounded corners, as lottie-web's <c>roundCorner</c>.</summary>
    public const float RoundCorner = 0.5519f;

    /// <summary>
    /// A rectangle from its top-right corner going clockwise, with corners of <paramref name="roundness"/> held within
    /// half of each side, <c>min(s.x/2, s.y/2, r)</c> as lottie-spec and lottie-web's <c>convertRectToPath</c> have it.
    /// </summary>
    public static void Rectangle(PathBuffer path, Vector2 center, Vector2 size, float roundness, bool reversed)
    {
        float l = center.X - (size.X / 2), r = center.X + (size.X / 2);
        float t = center.Y - (size.Y / 2), b = center.Y + (size.Y / 2);
        int index = path.BeginContour();
        float round = MathF.Min(MathF.Min(size.X / 2, size.Y / 2), roundness);
        if (round <= 0)
        {
            path.Add(new Vector2(r, t));
            path.Add(new Vector2(r, b));
            path.Add(new Vector2(l, b));
            path.Add(new Vector2(l, t));
        }
        else
        {
            float k = round * EllipseTangent;
            path.Add(new Vector2(r, t + round), new Vector2(r, t + round - k), new Vector2(r, t + round));
            path.Add(new Vector2(r, b - round), new Vector2(r, b - round), new Vector2(r, b - round + k));
            path.Add(new Vector2(r - round, b), new Vector2(r - round + k, b), new Vector2(r - round, b));
            path.Add(new Vector2(l + round, b), new Vector2(l + round, b), new Vector2(l + round - k, b));
            path.Add(new Vector2(l, b - round), new Vector2(l, b - round + k), new Vector2(l, b - round));
            path.Add(new Vector2(l, t + round), new Vector2(l, t + round), new Vector2(l, t + round - k));
            path.Add(new Vector2(l + round, t), new Vector2(l + round - k, t), new Vector2(l + round, t));
            path.Add(new Vector2(r - round, t), new Vector2(r - round, t), new Vector2(r - round + k, t));
        }

        path.EndContour(true);
        if (reversed)
            path.Reverse(index);
    }

    /// <summary>An ellipse from its top going clockwise.</summary>
    public static void Ellipse(PathBuffer path, Vector2 center, Vector2 size, bool reversed)
    {
        Vector2 radius = size / 2;
        Vector2 k = radius * EllipseTangent;
        float x = center.X, y = center.Y;
        int index = path.BeginContour();
        path.Add(new Vector2(x, y - radius.Y), new Vector2(x - k.X, y - radius.Y), new Vector2(x + k.X, y - radius.Y));
        path.Add(new Vector2(x + radius.X, y), new Vector2(x + radius.X, y - k.Y), new Vector2(x + radius.X, y + k.Y));
        path.Add(new Vector2(x, y + radius.Y), new Vector2(x + k.X, y + radius.Y), new Vector2(x - k.X, y + radius.Y));
        path.Add(new Vector2(x - radius.X, y), new Vector2(x - radius.X, y + k.Y), new Vector2(x - radius.X, y - k.Y));
        path.EndContour(true);
        if (reversed)
            path.Reverse(index);
    }

    /// <summary>
    /// A star (<paramref name="star"/>) or a polygon, as lottie-web 5.12.2 draws it (<c>convertStarToPath</c>,
    /// <c>convertPolygonToPath</c>): <c>floor(pt)</c> points, the first outer point straight up from the centre turned by
    /// <paramref name="rotation"/> degrees clockwise, then clockwise; roundness in percent. Skottie's
    /// <c>Polystar.cpp</c> also goes clockwise but rounds <c>pt</c>; lottie-spec's algorithm rounds it and goes
    /// anticlockwise, turning by −r, against its own schema, which calls <c>r</c> clockwise. We follow lottie-web.
    /// </summary>
    public static void Polystar(PathBuffer path, bool star, Vector2 center, float points, float rotation, float outerRadius,
        float outerRoundness, float innerRadius, float innerRoundness, bool reversed)
    {
        int count = (int)MathF.Floor(points);
        if (count < 1)
            return;
        float dir = reversed ? -1 : 1;
        double angle = -Math.PI / 2 + (rotation * Math.PI / 180);
        path.BeginContour();
        if (star)
        {
            int n = count * 2;
            double step = Math.PI * 2 / n;
            float longSegment = (float)(2 * Math.PI * outerRadius / (n * 2));
            float shortSegment = (float)(2 * Math.PI * innerRadius / (n * 2));
            for (int i = 0; i < n; i++)
            {
                bool outer = (i & 1) == 0;
                float radius = outer ? outerRadius : innerRadius;
                float round = (outer ? outerRoundness : innerRoundness) / 100;
                float segment = outer ? longSegment : shortSegment;
                AddPoint(path, center, radius, angle, segment * round * dir);
                angle += step * dir;
            }
        }
        else
        {
            double step = Math.PI * 2 / count;
            float segment = (float)(2 * Math.PI * outerRadius / (count * 4));
            float round = outerRoundness / 100;
            for (int i = 0; i < count; i++)
            {
                AddPoint(path, center, outerRadius, angle, segment * round * dir);
                angle += step * dir;
            }
        }

        path.EndContour(true);

        static void AddPoint(PathBuffer path, Vector2 center, float radius, double angle, float tangent)
        {
            float x = (float)(radius * Math.Cos(angle));
            float y = (float)(radius * Math.Sin(angle));
            float length = MathF.Sqrt((x * x) + (y * y));
            float ox = length == 0 ? 0 : y / length;
            float oy = length == 0 ? 0 : -x / length;
            Vector2 p = center + new Vector2(x, y);
            path.Add(p, new Vector2(p.X + (ox * tangent), p.Y + (oy * tangent)), new Vector2(p.X - (ox * tangent), p.Y - (oy * tangent)));
        }
    }

    /// <summary>A path given as six floats per vertex: the vertex, then its in and out tangents relative to it.</summary>
    public static void Path(PathBuffer path, ReadOnlySpan<float> data, bool closed)
    {
        int n = data.Length / 6;
        if (n == 0)
            return;
        path.BeginContour();
        for (int i = 0; i < n; i++)
        {
            Vector2 v = new(data[i * 6], data[(i * 6) + 1]);
            path.Add(v, v + new Vector2(data[(i * 6) + 2], data[(i * 6) + 3]), v + new Vector2(data[(i * 6) + 4], data[(i * 6) + 5]));
        }

        path.EndContour(closed);
    }
}
