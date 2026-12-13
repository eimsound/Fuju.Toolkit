namespace Fuju.Charts;

/// <summary>What a chart is: the form its data takes.</summary>
public enum ChartKind
{
    /// <summary>Lines over categories, numbers or time, with an optional wash under each and optional markers.</summary>
    Line,

    /// <summary>Vertical bars over categories, grouped or stacked.</summary>
    Column,

    /// <summary>Horizontal bars over categories, grouped or stacked: ranked part-to-whole and long category names.</summary>
    Bar,

    /// <summary>Points on a numeric x and y, at most three series.</summary>
    Scatter,

    /// <summary>One whole split into at most six parts, laid end to end.</summary>
    SegmentedBar,
}

/// <summary>
/// The marker shapes that tell series apart where colour cannot (high contrast): one per slot, each drawn in a 2 by 2
/// box centred on (1, 1), so that a marker of radius <c>r</c> is the path at scale <c>r</c> with its origin at the centre
/// less <c>r</c>.
/// </summary>
internal static class ChartMarkers
{
    private static readonly VectorPath?[] s_paths = new VectorPath?[ChartTokens.SlotCount];

    /// <summary>The marker of a slot, from 1 to <see cref="ChartTokens.SlotCount"/>: circle, square, diamond, triangle, inverted triangle, plus, cross, star.</summary>
    public static VectorPath Of(int slot) => s_paths[slot - 1] ??= Build(slot);

    private static VectorPath Build(int slot)
    {
        PathBuilder b = new() { ViewBox = new Rect(0, 0, 2, 2) };
        switch (slot)
        {
            case 1:
                b.AddCircle(new Point(1, 1), 1);
                break;
            case 2:
                Polygon(b, 0.15f, 0.15f, 1.85f, 0.15f, 1.85f, 1.85f, 0.15f, 1.85f);
                break;
            case 3:
                Polygon(b, 1, -0.15f, 2.15f, 1, 1, 2.15f, -0.15f, 1);
                break;
            case 4:
                Polygon(b, 1, -0.05f, 2.1f, 1.85f, -0.1f, 1.85f);
                break;
            case 5:
                Polygon(b, -0.1f, 0.15f, 2.1f, 0.15f, 1, 2.05f);
                break;
            case 6:
                Polygon(b, 0.65f, 0, 1.35f, 0, 1.35f, 0.65f, 2, 0.65f, 2, 1.35f, 1.35f, 1.35f, 1.35f, 2, 0.65f, 2, 0.65f, 1.35f, 0, 1.35f, 0, 0.65f, 0.65f, 0.65f);
                break;
            case 7:
                Polygon(b, 0.1f, 0.6f, 0.6f, 0.1f, 1, 0.5f, 1.4f, 0.1f, 1.9f, 0.6f, 1.5f, 1, 1.9f, 1.4f, 1.4f, 1.9f, 1, 1.5f, 0.6f, 1.9f, 0.1f, 1.4f, 0.5f, 1);
                break;
            default:
                Span<float> star = stackalloc float[20];
                for (int i = 0; i < 10; i++)
                {
                    double angle = (-Math.PI / 2) + (i * Math.PI / 5);
                    float radius = i % 2 == 0 ? 1.15f : 0.5f;
                    star[2 * i] = 1 + (radius * (float)Math.Cos(angle));
                    star[(2 * i) + 1] = 1.05f + (radius * (float)Math.Sin(angle));
                }

                Polygon(b, star);
                break;
        }

        return b.ToPath();
    }

    private static void Polygon(PathBuilder b, params ReadOnlySpan<float> points)
    {
        b.MoveTo(points[0], points[1]);
        for (int i = 2; i < points.Length; i += 2)
            b.LineTo(points[i], points[i + 1]);
        b.Close();
    }
}
