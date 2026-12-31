using System.Numerics;

namespace Fuju.Maps;

/// <summary>
/// A label laid along its line on the screen, glyph by glyph, as maplibre-gl-js v6.22.0 src/symbol/projection.ts lays it
/// (placeGlyphsAlongLine, placeGlyphAlongLine): each glyph's middle is as far along the line from the anchor as it is from
/// the label's middle, and the glyph turns with the piece of line there. With <c>text-keep-upright</c> a label whose last
/// glyph would lie left of its first runs the other way (requiresOrientationChange), and a label the line is too short
/// for is not shown (notEnoughRoom).
/// </summary>
/// <remarks>
/// Everything is relative to the anchor's place on the screen, so a pan changes nothing here. Glyphs of one cluster (a
/// letter and its marks) keep their places relative to each other and turn as one. Buffers are kept between placements.
/// </remarks>
internal sealed class LineLabel
{
    private const float RoundingSlack = 1; // Ours: pixels a label may run past its line, as anchors are rounded to tile units.

    private AffineTransform[] _transforms = [];
    private Rect[] _boxes = [];
    private readonly PathBuilder _outlines = new();
    private RetainedPath? _halo;
    private bool _haloBuilt;

    /// <summary>One transform per glyph, line after line, from the glyph's pen position at the size it was shaped at to the screen about the anchor.</summary>
    public ReadOnlySpan<AffineTransform> Transforms => _transforms.AsSpan(0, GlyphCount);

    public int GlyphCount { get; private set; }

    /// <summary>The upright bounds of each cluster, about the anchor: what collides and what is hit.</summary>
    public ReadOnlySpan<Rect> Boxes => _boxes.AsSpan(0, BoxCount);

    public int BoxCount { get; private set; }

    /// <summary>
    /// Whether every glyph turned by the same angle, <see cref="Angle"/>, about the anchor: the label is then its shaped
    /// lines turned as a whole.
    /// </summary>
    public bool IsStraight { get; private set; }

    public float Angle { get; private set; }

    /// <summary>Lays a label out; whether the line has room for it (it is laid straight on past the line's end where not, for a label that fades out).</summary>
    /// <param name="label">The label, shaped about its middle.</param>
    /// <param name="line">The line, x and y pairs in tile units.</param>
    /// <param name="segment">The piece of the line the anchor is on: from this point to the next.</param>
    /// <param name="anchorX">The anchor, in tile units.</param>
    /// <param name="anchorY">The anchor, in tile units.</param>
    /// <param name="pixels">Pixels per tile unit.</param>
    /// <param name="bearing">The map's bearing, in radians.</param>
    /// <param name="scale">The text's size over the size it was shaped at.</param>
    /// <param name="keepUpright">text-keep-upright.</param>
    /// <param name="upright">Whether glyphs stay upright on the screen (text-rotation-alignment: viewport-glyph).</param>
    /// <param name="rotate">text-rotate in radians: turns each glyph about its own middle.</param>
    public bool Lay(ShapedLabel label, float[] line, int segment, float anchorX, float anchorY, float pixels, float bearing, float scale,
        bool keepUpright, bool upright, float rotate)
    {
        _halo = null;
        _haloBuilt = false;
        GlyphCount = BoxCount = 0;
        IsStraight = false;
        (float sin, float cos) = MathF.SinCos(-bearing);
        Walker walker = new(line, segment, anchorX, anchorY, pixels, cos, sin);
        float middle = (label.Left + label.Right) / 2 * scale; // text-offset's x: it stays on its side of the anchor when the label is turned round.
        bool flip = false;
        if (keepUpright)
        {
            Ends(label, out float first, out float last);
            walker.At(first * scale, out Vector2 a, out _);
            walker.At(last * scale, out Vector2 b, out _);
            flip = a.X > b.X;
        }

        bool fits = true, straight = !upright && rotate == 0 && !(flip && middle != 0);
        float angle = float.NaN;
        float height = (label.Bottom - label.Top) / label.Lines.Length;
        for (int l = 0; l < label.Lines.Length; l++)
        {
            LabelLine text = label.Lines[l];
            ShapedGlyph[] glyphs = text.Glyphs;
            Reserve(GlyphCount + glyphs.Length);
            float top = label.Top + (l * height);
            for (int g = 0; g < glyphs.Length;)
            {
                Cluster(text, g, out int end, out float left, out float right);
                float centre = (left + right) / 2;
                float along = (text.X + centre) * scale;
                fits &= walker.At(flip ? (2 * middle) - along : along, out Vector2 at, out float direction);
                if (flip)
                    direction += MathF.PI;
                if (float.IsNaN(angle))
                    angle = direction;
                straight &= MathF.Abs(MathF.IEEERemainder(direction - angle, 2 * MathF.PI)) < 1e-3f;

                (float s, float c) = MathF.SinCos(upright ? rotate : direction + rotate);
                s *= scale;
                c *= scale;
                for (int i = g; i < end; i++)
                {
                    float x = glyphs[i].X - centre, y = text.Baseline;
                    _transforms[GlyphCount++] = new AffineTransform(c, s, -s, c, at.X + (c * x) - (s * y), at.Y + (s * x) + (c * y));
                }

                _boxes[BoxCount++] = Turned(at, c, s, (right - left) / 2, top, top + height);
                g = end;
            }
        }

        IsStraight = straight;
        Angle = angle;
        return fits && GlyphCount > 0;
    }

    /// <summary>
    /// Draws a halo: the outlines of the glyphs where they lie, one path, stroked <paramref name="width"/> pixels wide and
    /// blurred by <paramref name="blur"/> pixels. The outlines are made once for a placement; nothing is drawn when the text
    /// system gives none.
    /// </summary>
    public void PaintHalo(PaintContext context, ShapedLabel label, ISymbolShaper shaper, Point anchor, Color color, float width, float blur)
    {
        if (!_haloBuilt)
        {
            _haloBuilt = true;
            _halo = Outline(label, shaper) ? new RetainedPath(_outlines) : null;
        }

        if (_halo is null)
            return;
        if (blur > 0)
            context.DrawPath(_outlines, anchor, 1, PaintBrush.Solid(color).Stroked(width, StrokeJoin.Round).Blurred(blur));
        else
            _halo.Stroke(context, anchor, 1, color, width, StrokeJoin.Round, StrokeCap.Round, 2);
    }

    private bool Outline(ShapedLabel label, ISymbolShaper shaper)
    {
        _outlines.Clear();
        int index = 0;
        foreach (LabelLine line in label.Lines)
        {
            foreach (ShapedGlyph glyph in line.Glyphs)
            {
                AffineTransform t = _transforms[index++];
                Matrix3x2 place = new(t.M11, t.M12, t.M21, t.M22, t.OffsetX + (t.M21 * glyph.Y), t.OffsetY + (t.M22 * glyph.Y));
                if (!shaper.AppendOutline(glyph, label.Size, _outlines, place))
                    return false;
            }
        }

        return true;
    }

    /// <summary>Whether a point, relative to the anchor, is on the label.</summary>
    public bool Contains(float x, float y)
    {
        foreach (Rect box in Boxes)
        {
            if (box.Contains(new Point(x, y)))
                return true;
        }

        return false;
    }

    private void Reserve(int glyphs)
    {
        if (_transforms.Length >= glyphs)
            return;
        Array.Resize(ref _transforms, glyphs);
        Array.Resize(ref _boxes, glyphs); // A cluster has at least one glyph.
    }

    /// <summary>The middles of the label's first and last clusters, from the anchor, before scaling.</summary>
    private static void Ends(ShapedLabel label, out float first, out float last)
    {
        first = float.PositiveInfinity;
        last = float.NegativeInfinity;
        foreach (LabelLine line in label.Lines)
        {
            for (int g = 0; g < line.Glyphs.Length;)
            {
                Cluster(line, g, out int end, out float left, out float right);
                float centre = line.X + ((left + right) / 2);
                first = MathF.Min(first, centre);
                last = MathF.Max(last, centre);
                g = end;
            }
        }
    }

    /// <summary>The run of glyphs of one cluster from <paramref name="start"/>, and its left and right from the line's start.</summary>
    private static void Cluster(in LabelLine line, int start, out int end, out float left, out float right)
    {
        ShapedGlyph[] glyphs = line.Glyphs;
        left = LeftOf(glyphs, start, out end);
        right = end < glyphs.Length ? LeftOf(glyphs, end, out _) : line.Width;
        if (right < left)
            right = left;
    }

    private static float LeftOf(ShapedGlyph[] glyphs, int start, out int end)
    {
        float left = glyphs[start].X;
        for (end = start + 1; end < glyphs.Length && glyphs[end].Cluster == glyphs[start].Cluster; end++)
            left = MathF.Min(left, glyphs[end].X);
        return left;
    }

    private static Rect Turned(Vector2 at, float c, float s, float half, float top, float bottom)
    {
        float middle = (top + bottom) / 2, tall = (bottom - top) / 2;
        float x = at.X - (s * middle), y = at.Y + (c * middle);
        float w = (MathF.Abs(c) * half) + (MathF.Abs(s) * tall), h = (MathF.Abs(s) * half) + (MathF.Abs(c) * tall);
        return new Rect(x - w, y - h, 2 * w, 2 * h);
    }

    /// <summary>Finds points along a line on the screen, by their distance from the anchor.</summary>
    private readonly struct Walker
    {
        private readonly float[] _line;
        private readonly int _segment;
        private readonly float _anchorX, _anchorY, _pixels, _cos, _sin;
        private readonly Vector2 _start;

        public Walker(float[] line, int segment, float anchorX, float anchorY, float pixels, float cos, float sin)
        {
            _line = line;
            _segment = segment;
            _anchorX = anchorX;
            _anchorY = anchorY;
            _pixels = pixels;
            _cos = cos;
            _sin = sin;

            // The anchor is rounded to tile units, so the walk starts at the point of its piece of line nearest to it.
            Vector2 a = Point(segment), piece = Point(segment + 1) - a;
            float squared = piece.LengthSquared();
            _start = squared > 0 ? a + (piece * Math.Clamp(-Vector2.Dot(a, piece) / squared, 0, 1)) : a;
        }

        private Vector2 Point(int index)
        {
            float x = (_line[index * 2] - _anchorX) * _pixels, y = (_line[(index * 2) + 1] - _anchorY) * _pixels;
            return new Vector2((x * _cos) - (y * _sin), (x * _sin) + (y * _cos));
        }

        /// <summary>
        /// The point <paramref name="distance"/> pixels from the anchor along the line (back along it when negative), and the
        /// line's direction there; whether the line runs that far. Past its end the point is straight on.
        /// </summary>
        public bool At(float distance, out Vector2 at, out float direction)
        {
            bool forward = distance >= 0;
            float left = MathF.Abs(distance);
            int count = _line.Length / 2;
            Vector2 from = _start, way = default;
            for (int next = forward ? _segment + 1 : _segment; next >= 0 && next < count; next += forward ? 1 : -1)
            {
                Vector2 to = Point(next), piece = to - Point(forward ? next - 1 : next + 1);
                if (piece == default)
                    continue;
                way = Vector2.Normalize(piece);
                float length = Vector2.Distance(from, to);
                if (length >= left)
                {
                    at = from + (way * left);
                    direction = Direction(way, forward);
                    return true;
                }

                left -= length;
                from = to;
            }

            at = from + (way * left);
            direction = Direction(way, forward);
            return left <= RoundingSlack && way != default;
        }

        private static float Direction(Vector2 way, bool forward) => forward ? MathF.Atan2(way.Y, way.X) : MathF.Atan2(-way.Y, -way.X);
    }
}
