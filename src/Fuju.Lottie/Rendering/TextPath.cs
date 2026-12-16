using Fuju.Lottie.Geometry;
using Fuju.Lottie.Model;

namespace Fuju.Lottie.Rendering;

/// <summary>
/// A mask measured in layer coordinates for this frame. The file's glyph outlines and system-font
/// clusters use the same arc lengths, margins and transforms. No screen-space flattening is involved.
/// </summary>
internal sealed class TextPath
{
    private Cubic[] _segments = [];
    private float[] _ends = [];
    private int _count;
    private bool _closed, _perpendicular, _forceAlignment;
    private float _first, _last;

    public float Length { get; private set; }

    public bool Measure(PathBuffer buffer, TextPathModel options, double frame)
    {
        _count = 0;
        Length = 0;
        if (buffer.ContourCount == 0)
            return false;
        Contour contour = buffer.Contour(0);
        int n = contour.SegmentCount;
        if (_segments.Length < n)
        {
            _segments = new Cubic[n];
            _ends = new float[n];
        }

        _first = options.FirstMargin?.EvaluateScalar(frame) ?? 0;
        _last = options.LastMargin?.EvaluateScalar(frame) ?? 0;
        _closed = contour.Closed;
        _perpendicular = (options.Perpendicular?.EvaluateScalar(frame) ?? 0) != 0;
        _forceAlignment = (options.ForceAlignment?.EvaluateScalar(frame) ?? 0) != 0;
        bool reverse = (options.Reverse?.EvaluateScalar(frame) ?? 0) != 0;
        for (int i = 0; i < n; i++)
        {
            Cubic segment = buffer.Segment(contour, reverse ? n - 1 - i : i);
            if (reverse)
                segment = new Cubic(segment.P3, segment.P2, segment.P1, segment.P0);
            float end = Length + segment.Length();
            if (!(end > Length))
                continue;
            _segments[_count] = segment;
            _ends[_count++] = Length = end;
        }

        return Length > 0 && float.IsFinite(Length);
    }

    /// <summary>Places a line's advances, measured between the outer edges of its first and last glyphs.</summary>
    public Line Layout(TextJustify justify, float width, int count, float firstWidth, float lastWidth)
    {
        // lottie-web 5.12.2 TextAnimatorProperty.getMeasures: forced alignment spaces glyph centres
        // evenly from the first margin to the end. A single glyph still uses its justification.
        if (_forceAlignment && count > 1)
        {
            float first = _first + (firstWidth / 2);
            return new Line(this, first, (Length - first - (lastWidth / 2)) / (count - 1));
        }

        // Skottie TextAdapter.cpp PathInfo::getMatrix accounts for both margins by justification.
        float start = justify switch
        {
            TextJustify.Right or TextJustify.JustifyLastRight => Length - width + _last,
            TextJustify.Center or TextJustify.JustifyLastCenter => ((Length - width) / 2) + _first + _last,
            _ => _first,
        };
        return new Line(this, start, null);
    }

    internal readonly struct Line(TextPath path, float start, float? step)
    {
        public Matrix3x2 At(int index, float centre) => path.At(start + (step is { } d ? d * index : centre));
    }

    // Skottie TextAdapter.cpp PathInfo::getMatrix wraps closed paths and extends open ones along
    // their end tangents. At a corner the segment that ends there supplies the tangent.
    private Matrix3x2 At(float distance)
    {
        if (_closed)
        {
            distance %= Length;
            if (distance < 0)
                distance += Length;
        }

        int lo = 0, hi = _count - 1;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (_ends[mid] < distance)
                lo = mid + 1;
            else
                hi = mid;
        }

        Cubic segment = _segments[lo];
        float begin = lo > 0 ? _ends[lo - 1] : 0;
        float t = segment.ParameterAt(distance - begin, _ends[lo] - begin);
        Vector2 point = segment.Point(t);
        Vector2 tangent = segment.Derivative(t);
        if (tangent == Vector2.Zero)
        {
            // A handle coincident with its endpoint has a zero derivative. Take the first nonzero
            // direction into the curve, and a one-sided difference at a stationary interior point.
            tangent = t == 0 ? segment.P2 - segment.P0 : t == 1 ? segment.P3 - segment.P1 :
                segment.Point(Math.Min(t + 0.001f, 1)) - point;
            if (tangent == Vector2.Zero)
                tangent = segment.P3 - segment.P0;
        }
        float extra = distance - Math.Clamp(distance, 0, Length);
        if (extra != 0 && tangent.LengthSquared() > 0)
            point += Vector2.Normalize(tangent) * extra;
        Matrix3x2 position = Matrix3x2.CreateTranslation(point);
        return _perpendicular ? Matrix3x2.CreateRotation(MathF.Atan2(tangent.Y, tangent.X)) * position : position;
    }
}
