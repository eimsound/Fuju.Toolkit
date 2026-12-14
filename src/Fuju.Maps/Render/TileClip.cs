namespace Fuju.Maps;

/// <summary>
/// Clips tile geometry to the tile and a buffer around it, in the display list's units (<see cref="TileClip.Extent"/>
/// across the tile). What lies beyond the buffer is never drawn (the tile is clipped to its square when drawn), so cutting
/// it bounds the coordinates and the triangles kept; the buffer leaves room for line caps and joins at the tile's edge.
/// </summary>
internal static class TileClip
{
    /// <summary>
    /// The units across a tile in the display list: 8192, the extent maplibre-gl-js v6.22.0 normalises every tile's
    /// geometry to (src/data/extent.ts EXTENT; src/data/load_geometry.ts scales by EXTENT / feature.extent).
    /// </summary>
    public const int Extent = 8192;

    /// <summary>The buffer kept around the tile, in display-list units: 32 pixels of a 512-pixel tile at its own zoom.</summary>
    public const float Buffer = 512;

    public const float Min = -Buffer;
    public const float Max = Extent + Buffer;

    /// <summary>
    /// Clips a closed ring (x, y pairs, without the closing point repeated) to the buffered square with
    /// Sutherland–Hodgman, one edge after another. The result keeps the ring's orientation; it may run along the square's
    /// edges, which the tile clip hides.
    /// </summary>
    public static void ClipRing(List<float> ring, List<float> scratch)
    {
        ClipEdge(ring, scratch, 0, Min, keepGreater: true);
        ClipEdge(scratch, ring, 0, Max, keepGreater: false);
        ClipEdge(ring, scratch, 1, Min, keepGreater: true);
        ClipEdge(scratch, ring, 1, Max, keepGreater: false);
    }

    private static void ClipEdge(List<float> input, List<float> output, int axis, float bound, bool keepGreater)
    {
        output.Clear();
        int n = input.Count / 2;
        if (n == 0)
            return;
        float px = input[(n - 1) * 2], py = input[((n - 1) * 2) + 1];
        bool pIn = Inside(axis == 0 ? px : py, bound, keepGreater);
        for (int i = 0; i < n; i++)
        {
            float x = input[i * 2], y = input[(i * 2) + 1];
            bool inside = Inside(axis == 0 ? x : y, bound, keepGreater);
            if (inside != pIn)
            {
                float t = axis == 0 ? (bound - px) / (x - px) : (bound - py) / (y - py);
                output.Add(axis == 0 ? bound : px + ((x - px) * t));
                output.Add(axis == 0 ? py + ((y - py) * t) : bound);
            }

            if (inside)
            {
                output.Add(x);
                output.Add(y);
            }

            px = x;
            py = y;
            pIn = inside;
        }
    }

    private static bool Inside(float v, float bound, bool keepGreater) => keepGreater ? v >= bound : v <= bound;

    /// <summary>
    /// Clips a line (x, y pairs) to the buffered square with Liang–Barsky per segment, calling <paramref name="emit"/>
    /// for each piece inside, of two points or more.
    /// </summary>
    public static void ClipLine(ReadOnlySpan<float> line, List<float> piece, Action<List<float>> emit)
    {
        piece.Clear();
        int n = line.Length / 2;
        for (int i = 0; i + 1 < n; i++)
        {
            float x0 = line[i * 2], y0 = line[(i * 2) + 1], x1 = line[(i * 2) + 2], y1 = line[(i * 2) + 3];
            if (!ClipSegment(ref x0, ref y0, ref x1, ref y1, out bool startCut, out bool endCut))
            {
                Flush(piece, emit);
                continue;
            }

            if (startCut || piece.Count == 0)
            {
                Flush(piece, emit);
                piece.Add(x0);
                piece.Add(y0);
            }

            piece.Add(x1);
            piece.Add(y1);
            if (endCut)
                Flush(piece, emit);
        }

        Flush(piece, emit);
    }

    private static void Flush(List<float> piece, Action<List<float>> emit)
    {
        if (piece.Count >= 4)
            emit(piece);
        piece.Clear();
    }

    private static bool ClipSegment(ref float x0, ref float y0, ref float x1, ref float y1, out bool startCut, out bool endCut)
    {
        float dx = x1 - x0, dy = y1 - y0;
        float t0 = 0, t1 = 1;
        startCut = endCut = false;
        if (!Clip(-dx, x0 - Min, ref t0, ref t1) || !Clip(dx, Max - x0, ref t0, ref t1) ||
            !Clip(-dy, y0 - Min, ref t0, ref t1) || !Clip(dy, Max - y0, ref t0, ref t1))
        {
            return false;
        }

        float sx = x0, sy = y0;
        if (t1 < 1)
        {
            x1 = sx + (t1 * dx);
            y1 = sy + (t1 * dy);
            endCut = true;
        }

        if (t0 > 0)
        {
            x0 = sx + (t0 * dx);
            y0 = sy + (t0 * dy);
            startCut = true;
        }

        return true;
    }

    private static bool Clip(float p, float q, ref float t0, ref float t1)
    {
        if (p == 0)
            return q >= 0;
        float r = q / p;
        if (p < 0)
        {
            if (r > t1)
                return false;
            if (r > t0)
                t0 = r;
        }
        else
        {
            if (r < t0)
                return false;
            if (r < t1)
                t1 = r;
        }

        return true;
    }

    /// <summary>Twice the signed area of a ring (positive for a ring clockwise on a y-down screen, as MVT 2.1 §4.3.4.4 has exterior rings).</summary>
    public static double SignedArea(List<float> ring)
    {
        double sum = 0;
        int n = ring.Count / 2;
        for (int i = 0, j = n - 1; i < n; j = i++)
            sum += ((double)ring[j * 2] * ring[(i * 2) + 1]) - ((double)ring[i * 2] * ring[(j * 2) + 1]);
        return sum;
    }
}
