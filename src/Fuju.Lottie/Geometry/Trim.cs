namespace Fuju.Lottie.Geometry;

/// <summary>
/// Trim paths, as lottie-web 5.12.2 trims (<c>TrimModifier.processShapes</c> and <c>addShapes</c>): the start and end
/// (fractions, held within 0..1) are offset by the offset (turns, brought into 0..1), ordered, rounded to 1/10000, and a
/// range past the end wraps round to the start; a shape's contours are trimmed as one length. Lengths are arc lengths
/// (lottie-web samples 150 points a segment; lottie-spec allows approximations). A range that wraps on a shape whose
/// last contour is closed joins up across its start.
/// </summary>
internal static class Trim
{
    /// <summary>
    /// Normalises the trim's values: <paramref name="start"/> and <paramref name="end"/> in percent, <paramref name="offset"/>
    /// in degrees, to the range to keep in fractions of the length, <c>0 ≤ s ≤ e ≤ 2</c>.
    /// </summary>
    public static (double S, double E) Range(double start, double end, double offset)
    {
        double o = offset % 360 / 360;
        if (o < 0)
            o += 1;
        double s = Math.Clamp(start / 100, 0, 1) + o;
        double e = Math.Clamp(end / 100, 0, 1) + o;
        if (s > e)
            (s, e) = (e, s);
        s = Math.Round(s * 10000) * 0.0001;
        e = Math.Round(e * 10000) * 0.0001;
        return (s, e);
    }

    /// <summary>Whether a range keeps everything, untouched.</summary>
    public static bool IsWhole(double s, double e) => (e == 1 && s == 0) || (e == 0 && s == 1);

    /// <summary>The arc length of each segment of a contour, written to <paramref name="lengths"/>; returns the total.</summary>
    public static float Measure(PathBuffer path, in Contour contour, Span<float> lengths)
    {
        float total = 0;
        for (int i = 0; i < contour.SegmentCount; i++)
        {
            float length = path.Segment(contour, i).Length();
            lengths[i] = length;
            total += length;
        }

        return total;
    }

    /// <summary>
    /// Writes the part of a shape (contours <paramref name="first"/> to <paramref name="first"/> + <paramref name="count"/>,
    /// whose segment lengths <paramref name="lengths"/> holds in order) between lengths <paramref name="from"/> and
    /// <paramref name="to"/>, each contour's part a new open contour (a closed contour kept whole stays a closed copy).
    /// <paramref name="continueOpen"/> continues the contour being written with the first part; <paramref name="leaveOpen"/>
    /// leaves the last part's contour open for the caller to continue.
    /// </summary>
    public static void AppendRange(PathBuffer path, int first, int count, ReadOnlySpan<float> lengths, float from, float to,
        bool continueOpen, bool leaveOpen)
    {
        float position = 0;
        int segmentIndex = 0;
        bool open = continueOpen;
        for (int c = first; c < first + count; c++)
        {
            Contour contour = path.Contour(c);
            int segments = contour.SegmentCount;
            float contourLength = 0;
            for (int i = 0; i < segments; i++)
                contourLength += lengths[segmentIndex + i];
            float contourStart = position;
            float contourEnd = position + contourLength;
            int firstSegment = segmentIndex;
            segmentIndex += segments;
            position = contourEnd;
            if (contourLength <= 0 || to <= contourStart || from >= contourEnd)
                continue;

            bool last = c == first + count - 1;
            if (contour.Closed && from <= contourStart && to >= contourEnd && !open && !(leaveOpen && last))
            {
                path.CopyContour(c); // The whole of a closed contour: a copy, still closed.
                continue;
            }

            if (!open)
                path.BeginContour();
            bool start = path.OpenCount == 0;
            float segmentStart = contourStart;
            for (int i = 0; i < segments; i++)
            {
                float length = lengths[firstSegment + i];
                float segmentEnd = segmentStart + length;
                if (length > 0 && segmentEnd > from && segmentStart < to)
                {
                    Cubic segment = path.Segment(contour, i);
                    float t0 = from > segmentStart ? segment.ParameterAt(from - segmentStart, length) : 0;
                    float t1 = to < segmentEnd ? segment.ParameterAt(to - segmentStart, length) : 1;
                    Cubic piece = segment.Sub(t0, t1);
                    if (start)
                    {
                        path.Add(piece.P0, piece.P0, piece.P1);
                        start = false;
                    }
                    else
                    {
                        path.Last.Out = piece.P1;
                    }

                    path.Add(piece.P3, piece.P2, piece.P3);
                }

                segmentStart = segmentEnd;
            }

            open = leaveOpen && last;
            if (!open)
                path.EndContour(false);
        }

        if (open && !leaveOpen)
            path.EndContour(false);
    }
}
