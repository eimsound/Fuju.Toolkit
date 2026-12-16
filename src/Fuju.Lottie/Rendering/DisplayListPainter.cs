using System.Runtime.InteropServices;
using Fuju.Lottie.Model;
using Fuju.Typography;

namespace Fuju.Lottie.Rendering;

/// <summary>
/// Draws a <see cref="DisplayList"/> with a <see cref="PaintContext"/>: paths filled and stroked with colours and
/// gradients (<see cref="PaintContext.DrawPath(PathBuilder, Point, float, in PaintBrush)"/>), layers and groups composited
/// at their opacity and blend mode, track mattes as layer operators, precompositions clipped to their size, masks as path clips where they are exactly that and as layer operators otherwise, and text whose glyphs the file does not
/// carry shaped and drawn with a system font. Once its buffers have grown, a paint allocates nothing.
/// </summary>
/// <remarks>
/// <para>
/// Geometry is mapped into the node's coordinates here, which is exact for Bézier paths, clips and gradients under any
/// affine map. A stroke under a map that is not a similarity (an uneven scale, a skew) is drawn under
/// <see cref="PaintContext.PushTransform(in AffineTransform)"/> instead, so that its width scales and skews with it, as
/// do images and text.
/// </para>
/// <para>
/// A node is composited offscreen (<see cref="PaintContext.PushLayer(float)"/>) only when it is translucent and draws
/// more than once; a single draw takes the opacity into its paint, which looks the same.
/// </para>
/// </remarks>
internal sealed class DisplayListPainter
{
    private readonly PathBuilder _path = new();
    private readonly GlyphBuffer _shaping = new();
    private readonly Dictionary<TextDocumentModel, ShapedText> _shaped = new(ReferenceEqualityComparer.Instance);
    private ITextSystem? _shapedWith;
    private GradientStop[] _stops = new GradientStop[16];
    private int[] _end = new int[64];
    private int[] _draws = new int[64];
    private int[] _open = new int[32];
    private Frame[] _frames = new Frame[32];
    private readonly Dictionary<int, DashPattern[]> _dashes = [];

    private struct Frame
    {
        public Matrix3x2 SavedToNode;
        public float SavedOpacity;
        public int Clips;
        public int Layers;
        public LayerOperator Matte;
    }

    /// <summary>A document's lines shaped with a system font, its tracking and justification applied.</summary>
    private sealed class ShapedText
    {
        public FontId Font;
        public ShapedGlyph[] Glyphs = [];
        public int[] LineStarts = [];
        public Vector2[] LineOrigins = [];
        public float[] LineWidths = [];
    }

    /// <summary>Draws <paramref name="list"/>, whose root transform maps it into the node's coordinates.</summary>
    /// <param name="context">The node's paint context.</param>
    /// <param name="list">The frame.</param>
    /// <param name="textSystem">The window's text system, for text in a system font; null draws no such text.</param>
    /// <param name="bounds">The node's rectangle, which the layers that blend or matte are confined to.</param>
    /// <param name="images">The decoded image of each image asset, by its index; null where it is not ready or has none.</param>
    public void Paint(PaintContext context, DisplayList list, ITextSystem? textSystem, Rect bounds, ReadOnlySpan<Bitmap?> images = default)
    {
        ReadOnlySpan<DisplayCommand> commands = list.Commands;
        Scan(commands);
        bool subpixel = context.PushSubpixel(true); // Animated positions move smoothly rather than from pixel to pixel.
        Matrix3x2 toNode = Matrix3x2.Identity;
        float opacity = 1;
        int depth = 0;
        for (int i = 0; i < commands.Length; i++)
        {
            ref readonly DisplayCommand c = ref commands[i];
            switch (c.Op)
            {
                case DisplayOp.PushLayer or DisplayOp.PushGroup:
                {
                    Matrix3x2 m = c.Transform * toNode;
                    float det = m.GetDeterminant();
                    if (_draws[i] == 0 || !(c.Opacity > 0) || !(MathF.Abs(det) > 1e-12f) || !float.IsFinite(det))
                    {
                        i = _end[i]; // Nothing to see: a map that flattens everything, no opacity, or no draws.
                        continue;
                    }

                    BlendMode blend = BlendOf(c.Blend);
                    ReadOnlySpan<DisplayMask> masks = list.Masks.Slice(c.MaskStart, c.MaskCount);
                    bool clipped = AreClips(masks);
                    int clips = 0;
                    if (c.Clips && !PushBox(context, m, c.Size, ref clips))
                    {
                        i = _end[i];
                        continue;
                    }

                    if (clipped && !PushClips(context, list, masks, m, ref clips))
                    {
                        for (; clips > 0; clips--)
                            context.PopClip();
                        i = _end[i];
                        continue;
                    }

                    if (depth == _frames.Length)
                        Array.Resize(ref _frames, depth * 2);
                    bool masked = !clipped && masks.Length > 0;
                    bool layer = masked || blend != BlendMode.Normal || (c.Opacity < 1 && _draws[i] > 1);
                    int layers = 0;
                    if (layer)
                    {
                        context.PushLayer(bounds, blend, c.Opacity);
                        layers++;
                    }

                    if (masked)
                    {
                        DrawMasks(context, list, masks, m, bounds);
                        context.PushLayer(bounds, LayerOperator.SourceIn, 1); // The layer's content, where the masks are.
                        layers++;
                    }

                    _frames[depth++] = new Frame { SavedToNode = toNode, SavedOpacity = opacity, Clips = clips, Layers = layers };
                    toNode = m;
                    if (!layer)
                        opacity *= c.Opacity;
                    break;
                }

                case DisplayOp.PopLayer or DisplayOp.PopGroup or DisplayOp.PopMatte:
                {
                    Frame frame = _frames[--depth];
                    for (int k = 0; k < frame.Layers; k++)
                        context.PopLayer();
                    for (int k = 0; k < frame.Clips; k++)
                        context.PopClip();
                    toNode = frame.SavedToNode;
                    opacity = frame.SavedOpacity;
                    break;
                }

                case DisplayOp.PushMatte:
                {
                    if (_draws[i] == 0)
                    {
                        i = _end[i]; // No content to show.
                        continue;
                    }

                    // Lottie's track matte (tt 1 to 4) as LayerOperator describes it: an isolated group (at the opacity
                    // the matte node inherits) in which the matte is drawn, then the content in a layer whose operator
                    // reads the matte as its backdrop and replaces it.
                    if (depth == _frames.Length)
                        Array.Resize(ref _frames, depth * 2);
                    context.PushLayer(bounds, BlendMode.Normal, opacity);
                    _frames[depth++] = new Frame
                    {
                        SavedToNode = toNode, SavedOpacity = opacity, Layers = 1,
                        Matte = c.Matte switch
                        {
                            MatteMode.InvertedAlpha => LayerOperator.SourceOut,
                            MatteMode.Luma => LayerOperator.LumaIn,
                            MatteMode.InvertedLuma => LayerOperator.LumaOut,
                            _ => LayerOperator.SourceIn,
                        },
                    };
                    opacity = 1;
                    break;
                }

                case DisplayOp.MatteContent:
                    context.PushLayer(bounds, _frames[depth - 1].Matte, 1);
                    _frames[depth - 1].Layers++;
                    break;
                case DisplayOp.FillPath:
                    Fill(context, list, c, toNode, opacity);
                    break;
                case DisplayOp.StrokePath:
                    Stroke(context, list, c, toNode, opacity);
                    break;
                case DisplayOp.DrawImage when c.Image >= 0 && c.Image < images.Length && images[c.Image] is { } bitmap:
                    DrawImage(context, bitmap, c, toNode, opacity);
                    break;
                case DisplayOp.DrawText when textSystem is not null:
                    Text(context, list.Texts[c.Text], toNode, opacity, textSystem);
                    break;
            }
        }

        context.PopSubpixel(subpixel);
    }

    /// <summary>
    /// Finds each node's end and the draws inside it (for a matte, those of its content: the matte itself is not seen).
    /// </summary>
    private void Scan(ReadOnlySpan<DisplayCommand> commands)
    {
        if (_end.Length < commands.Length)
        {
            int size = Math.Max(commands.Length, _end.Length * 2);
            _end = new int[size];
            _draws = new int[size];
        }

        int top = 0;
        for (int i = 0; i < commands.Length; i++)
        {
            switch (commands[i].Op)
            {
                case DisplayOp.PushLayer or DisplayOp.PushGroup or DisplayOp.PushMatte:
                    if (top == _open.Length)
                        Array.Resize(ref _open, top * 2);
                    _open[top++] = i;
                    _draws[i] = 0;
                    _end[i] = commands.Length - 1;
                    break;
                case DisplayOp.MatteContent:
                    _draws[_open[top - 1]] = 0;
                    break;
                case DisplayOp.PopLayer or DisplayOp.PopGroup or DisplayOp.PopMatte:
                    int open = _open[--top];
                    _end[open] = i;
                    if (top > 0)
                        _draws[_open[top - 1]] += _draws[open];
                    break;
                default:
                    if (top > 0)
                        _draws[_open[top - 1]]++;
                    break;
            }
        }
    }

    // ---- Paths and paints ----

    /// <summary>Copies a path into the builder, mapped by <paramref name="m"/>; false when it has no contour.</summary>
    private bool Build(DisplayList list, int pathIndex, in Matrix3x2 m)
    {
        DisplayPath path = list.Paths[pathIndex];
        if (path.ContourCount == 0)
            return false;
        ReadOnlySpan<DisplayContour> contours = list.Contours.Slice(path.ContourStart, path.ContourCount);
        ReadOnlySpan<Vector2> points = list.Points;
        _path.Clear();
        _path.FillRule = path.FillRule;
        foreach (DisplayContour contour in contours)
        {
            Vector2 p = Vector2.Transform(points[contour.PointStart], m);
            _path.MoveTo(p.X, p.Y);
            for (int s = 0; s < contour.SegmentCount; s++)
            {
                int at = contour.PointStart + 1 + (s * 3);
                Vector2 c1 = Vector2.Transform(points[at], m), c2 = Vector2.Transform(points[at + 1], m), end = Vector2.Transform(points[at + 2], m);
                _path.CubicTo(c1.X, c1.Y, c2.X, c2.Y, end.X, end.Y);
            }

            if (contour.Closed)
                _path.Close();
        }

        return true;
    }

    private void Fill(PaintContext context, DisplayList list, in DisplayCommand c, in Matrix3x2 toNode, float opacity)
    {
        if (!Build(list, c.Path, toNode))
            return;
        if (Brush(list, list.Paints[c.Paint], toNode, opacity, out PaintBrush brush))
            context.DrawPath(_path, default, 1, brush);
    }

    private void Stroke(PaintContext context, DisplayList list, in DisplayCommand c, in Matrix3x2 toNode, float opacity)
    {
        DisplayStroke stroke = list.Strokes[c.Stroke];
        if (!(stroke.Width > 0))
            return;
        StrokeJoin join = stroke.Join switch { LineJoin.Round => StrokeJoin.Round, LineJoin.Bevel => StrokeJoin.Bevel, _ => StrokeJoin.Miter };
        StrokeCap cap = stroke.Cap switch { LineCap.Round => StrokeCap.Round, LineCap.Square => StrokeCap.Square, _ => StrokeCap.Butt };
        float miter = MathF.Max(1, stroke.MiterLimit);
        DashPattern? dash = stroke.DashCount > 0 ? Dash(list.Dashes.Slice(stroke.DashStart, stroke.DashCount), stroke.DashOffset) : null;
        // A dashed stroke is drawn in its own coordinates, whatever the map, so that its dashes (SVG's lengths along the
        // path) keep to the file's units and one pattern serves every frame.
        if (dash is null && Similarity(toNode, out float k))
        {
            // Joins, caps and the miter limit are the same after a similarity: only the width scales.
            if (Build(list, c.Path, toNode) && Brush(list, list.Paints[c.Paint], toNode, opacity, out PaintBrush brush))
                context.DrawPath(_path, default, 1, brush.Stroked(stroke.Width * k, join, cap, miter));
            return;
        }

        if (!Build(list, c.Path, Matrix3x2.Identity) || !Brush(list, list.Paints[c.Paint], Matrix3x2.Identity, opacity, out PaintBrush local))
            return;
        PaintContext.TransformState saved = context.PushTransform(Affine(toNode));
        context.DrawPath(_path, default, 1, local.Stroked(stroke.Width, join, cap, miter).Dashed(dash));
        context.PopTransform(saved);
    }

    /// <summary>The steps an offset is rounded to within one repeat of a pattern: under a pixel for a repeat of a hundred.</summary>
    private const int DashSteps = 128;

    /// <summary>
    /// The pattern of a stroke's dashes (an even number of lengths, dash first) shifted by <paramref name="offset"/>. A
    /// <see cref="DashPattern"/> is immutable, so the first time some lengths are drawn their patterns are made at every
    /// one of <see cref="DashSteps"/> offsets within a repeat (an offset past a repeat is the same pattern again), and a
    /// frame takes the nearest: an animated offset allocates nothing. Lengths that animate make a pattern set per frame;
    /// the sets kept are bounded.
    /// </summary>
    private DashPattern Dash(ReadOnlySpan<float> lengths, float offset)
    {
        var hash = new HashCode();
        float total = 0;
        foreach (float length in lengths)
        {
            hash.Add(length);
            total += length;
        }

        int key = hash.ToHashCode();
        if (!_dashes.TryGetValue(key, out DashPattern[]? set) || !set[0].Intervals.SequenceEqual(lengths))
        {
            if (_dashes.Count >= 64)
                _dashes.Clear();
            set = new DashPattern[DashSteps];
            for (int i = 0; i < set.Length; i++)
                set[i] = new DashPattern(lengths, total * i / DashSteps);
            _dashes[key] = set;
        }

        float turns = float.IsFinite(offset) ? offset / total : 0;
        int step = (int)MathF.Round((turns - MathF.Floor(turns)) * DashSteps) % DashSteps;
        return set[step];
    }

    /// <summary>Whether a map turns, mirrors and scales evenly only, and by how much it scales.</summary>
    internal static bool Similarity(in Matrix3x2 m, out float scale)
    {
        scale = MathF.Sqrt(MathF.Abs(m.GetDeterminant()));
        float tolerance = 1e-4f * MathF.Max(scale, 1e-6f);
        return (MathF.Abs(m.M11 - m.M22) <= tolerance && MathF.Abs(m.M12 + m.M21) <= tolerance)
            || (MathF.Abs(m.M11 + m.M22) <= tolerance && MathF.Abs(m.M12 - m.M21) <= tolerance);
    }

    private static AffineTransform Affine(in Matrix3x2 m) => new(m.M11, m.M12, m.M21, m.M22, m.M31, m.M32);

    private static Color ColorOf(Vector4 c, float opacity) =>
        new(Math.Clamp(c.X, 0, 1), Math.Clamp(c.Y, 0, 1), Math.Clamp(c.Z, 0, 1), Math.Clamp(c.W * opacity, 0, 1));

    /// <summary>A paint as a brush in the coordinates <paramref name="m"/> maps its path's into; false when it paints nothing.</summary>
    private bool Brush(DisplayList list, in DisplayPaint paint, in Matrix3x2 m, float opacity, out PaintBrush brush)
    {
        float alpha = Math.Clamp(paint.Opacity * opacity, 0, 1);
        brush = default;
        if (!(alpha > 0))
            return false;
        if (paint.Kind == PaintKind.Solid)
        {
            brush = PaintBrush.Solid(ColorOf(paint.Color, alpha));
            return true;
        }

        if (paint.StopCount == 0)
            return false;
        if (_stops.Length < paint.StopCount)
            _stops = new GradientStop[Math.Max(paint.StopCount, _stops.Length * 2)];
        ReadOnlySpan<DisplayStop> source = list.Stops.Slice(paint.StopStart, paint.StopCount);
        float last = 0;
        for (int s = 0; s < source.Length; s++)
        {
            last = Math.Clamp(MathF.Max(last, float.IsFinite(source[s].Offset) ? source[s].Offset : 0), 0, 1); // In order, as PaintBrush requires.
            _stops[s] = new GradientStop(last, ColorOf(source[s].Color, 1));
        }

        ReadOnlySpan<GradientStop> stops = _stops.AsSpan(0, source.Length);
        if (paint.Kind == PaintKind.LinearGradient)
        {
            Vector2 d = paint.End - paint.Start;
            if (!(d.LengthSquared() > 0))
            {
                // SVG paints a linear gradient whose ends meet with its last stop's colour (SVG 1.1, linearGradient).
                brush = PaintBrush.Solid(ColorOf(source[^1].Color, alpha));
                return true;
            }

            MapLinear(paint.Start, paint.End, m, out Vector2 start, out Vector2 end);
            brush = PaintBrush.LinearGradient(new Point(start.X, start.Y), new Point(end.X, end.Y), stops, alpha);
            return true;
        }

        if (paint.Kind == PaintKind.ConicGradient)
        {
            // SweepGradient pads outside its angles. Rotate the whole turn, including its seam,
            // in the shape's coordinates before applying the layer's scale, skew and rotation.
            float angle = float.IsFinite(paint.Angle) ? paint.Angle % 360 : 0;
            var circle = Matrix3x2.CreateRotation(angle * MathF.PI / 180) * Matrix3x2.CreateTranslation(paint.Start);
            brush = PaintBrush.SweepGradient(Affine(circle * m), 0, 360, stops, alpha);
            return true;
        }

        if (!(paint.Radius > 0))
        {
            brush = PaintBrush.Solid(ColorOf(source[^1].Color, alpha)); // SVG: a zero radius paints the last stop.
            return true;
        }

        var unit = Matrix3x2.CreateScale(paint.Radius) * Matrix3x2.CreateTranslation(paint.Start);
        if (paint.Focal != paint.Start)
        {
            // lottie-web 5.12.2 draws the highlight as a canvas radial gradient from a zero-radius circle at the focal point
            // (the evaluator puts it inside the circle, at most 0.99 of its radius out): a focal circle of radius 0, whose
            // centre in the unit circle's space is the offset from the centre in radii.
            Vector2 focus = (paint.Focal - paint.Start) / paint.Radius;
            brush = PaintBrush.FocalRadialGradient(Affine(unit * m), new Point(focus.X, focus.Y), 0, stops, alpha);
            return true;
        }

        brush = PaintBrush.RadialGradient(Affine(unit * m), stops, alpha);
        return true;
    }

    /// <summary>
    /// The ends of a linear gradient from <paramref name="start"/> to <paramref name="end"/> seen through an invertible
    /// map: an affine map keeps the lines of equal offset parallel, so the gradient stays linear. Its start maps as a
    /// point; its direction <c>w</c> is <c>end − start</c> through the inverse transpose of the map's linear part, and its
    /// end lies along <c>w</c> where the offset reaches 1.
    /// </summary>
    internal static void MapLinear(Vector2 start, Vector2 end, in Matrix3x2 m, out Vector2 mappedStart, out Vector2 mappedEnd)
    {
        Vector2 d = end - start;
        mappedStart = Vector2.Transform(start, m);
        float det = (m.M11 * m.M22) - (m.M12 * m.M21);
        var w = new Vector2((d.X * m.M22) - (d.Y * m.M12), (-d.X * m.M21) + (d.Y * m.M11)) / det;
        mappedEnd = mappedStart + (w * (d.LengthSquared() / w.LengthSquared()));
    }

    // ---- Clips ----

    /// <summary>Clips to the rectangle from the origin to <paramref name="size"/>; false when nothing of it shows.</summary>
    private bool PushBox(PaintContext context, in Matrix3x2 m, Vector2 size, ref int clips)
    {
        if (m.M12 == 0 && m.M21 == 0)
        {
            Vector2 a = Vector2.Transform(Vector2.Zero, m), b = Vector2.Transform(size, m);
            var box = new Rect(MathF.Min(a.X, b.X), MathF.Min(a.Y, b.Y), MathF.Abs(b.X - a.X), MathF.Abs(b.Y - a.Y));
            if (!context.PushClip(box, default))
                return false;
            clips++;
            return true;
        }

        _path.Clear();
        _path.FillRule = FillRule.NonZero;
        Vector2 p = Vector2.Transform(Vector2.Zero, m);
        _path.MoveTo(p.X, p.Y);
        p = Vector2.Transform(new Vector2(size.X, 0), m);
        _path.LineTo(p.X, p.Y);
        p = Vector2.Transform(size, m);
        _path.LineTo(p.X, p.Y);
        p = Vector2.Transform(new Vector2(0, size.Y), m);
        _path.LineTo(p.X, p.Y);
        _path.Close();
        if (!context.PushClip(_path))
            return false;
        clips++;
        return true;
    }

    /// <summary>
    /// Whether a layer's masks are exactly a clip: an add or intersect mask first (an intersect takes its path from
    /// everything, an add is its path) and intersect masks after it, none inverted, translucent or feathered. Nested
    /// clips draw those crisply and without a layer; any other masks are drawn by <see cref="DrawMasks"/>.
    /// </summary>
    private static bool AreClips(ReadOnlySpan<DisplayMask> masks)
    {
        for (int k = 0; k < masks.Length; k++)
        {
            DisplayMask mask = masks[k];
            if (!((mask.Mode == MaskMode.Intersect || (k == 0 && mask.Mode == MaskMode.Add))
                && !mask.Inverted && mask.Opacity >= 1 && mask.Feather == Vector2.Zero))
                return false;
        }

        return true;
    }

    /// <summary>Clips to the masks <see cref="AreClips"/> accepts; false when nothing of the layer shows.</summary>
    private bool PushClips(PaintContext context, DisplayList list, ReadOnlySpan<DisplayMask> masks, in Matrix3x2 m, ref int clips)
    {
        foreach (DisplayMask mask in masks)
        {
            if (!Build(list, mask.Path, m) || !context.PushClip(_path))
                return false;
            clips++;
        }

        return true;
    }

    /// <summary>
    /// Draws the masks of a layer, in the layer's isolated group, as <see cref="LayerOperator"/> describes combined masks:
    /// each in a layer whose operator combines it with those before it (add: a plain layer; subtract: destination out;
    /// intersect: destination in; difference: xor; lighten: maximum; darken: minimum), at the mask's opacity. The group
    /// then serves as the matte of the layer's content. As lottie-web's <c>MaskElement</c> (mask.js, 5.12.2) starts it,
    /// a first subtract or intersect mask starts from everything. An inverted mask is everything but its path; a feather
    /// blurs the mask by 0.38 of it in each direction, as Skottie does (<c>Layer.cpp</c>'s <c>kFeatherToSigma</c>), here
    /// the mean of the two, since Fuju's blur is round.
    /// </summary>
    private void DrawMasks(PaintContext context, DisplayList list, ReadOnlySpan<DisplayMask> masks, in Matrix3x2 m, Rect bounds)
    {
        var white = PaintBrush.Solid(new Color(1, 1, 1, 1)); // Ours: a mask is coverage, which opaque white carries into the operators.
        float scale = MathF.Sqrt(MathF.Abs(m.GetDeterminant()));
        for (int k = 0; k < masks.Length; k++)
        {
            DisplayMask mask = masks[k];
            if (k == 0 && mask.Mode is MaskMode.Subtract or MaskMode.Intersect)
                context.FillRect(bounds, white);
            // Against nothing, a darken is nothing: the first mask is added.
            bool first = k == 0 && mask.Mode is not (MaskMode.Subtract or MaskMode.Intersect);
            if (first || mask.Mode is MaskMode.Add)
                context.PushLayer(bounds, BlendMode.Normal, 1);
            else
                context.PushLayer(bounds, mask.Mode switch
                {
                    MaskMode.Subtract => LayerOperator.DestinationOut,
                    MaskMode.Difference => LayerOperator.Xor,
                    MaskMode.Lighten => LayerOperator.Maximum,
                    MaskMode.Darken => LayerOperator.Minimum,
                    _ => LayerOperator.DestinationIn,
                }, 1);
            // The mask's opacity scales its coverage (which the operator then applies), not how far the result replaces.
            float opacity = Math.Clamp(mask.Opacity, 0, 1);
            bool faded = opacity < 1;
            if (faded)
                context.PushLayer(bounds, BlendMode.Normal, opacity);
            float sigma = (mask.Feather.X + mask.Feather.Y) / 2 * 0.38f * scale;
            bool blurred = sigma > 0.01f && float.IsFinite(sigma);
            // A blur reads beyond the node's edge: what is blurred reaches three sigma past it, so that a mask which goes
            // on past the node does not fade there.
            float reach = blurred ? 3 * sigma : 0;
            var wide = new Rect(bounds.X - reach, bounds.Y - reach, bounds.Width + (2 * reach), bounds.Height + (2 * reach));
            if (blurred)
            {
                EffectPass blur = EffectPass.Blur(sigma, EffectSource.Content);
                context.PushLayer(wide, default, MemoryMarshal.CreateReadOnlySpan(ref blur, 1), default, 1);
            }

            if (mask.Inverted)
            {
                // The rest of the plane: everything, less the path.
                context.FillRect(wide, white);
                context.PushLayer(wide, LayerOperator.DestinationOut, 1);
            }

            if (Build(list, mask.Path, m))
                context.DrawPath(_path, default, 1, white);
            if (mask.Inverted)
                context.PopLayer();
            if (blurred)
                context.PopLayer();
            if (faded)
                context.PopLayer();
            context.PopLayer();
        }
    }

    // ---- Text ----

    /// <summary>
    /// An image layer: its asset's image stretched over the rectangle from the layer's origin to the asset's size, under the
    /// layer's map, as lottie-web's image element and Skottie's image layer draw it.
    /// </summary>
    private static void DrawImage(PaintContext context, Bitmap bitmap, in DisplayCommand c, in Matrix3x2 toNode, float opacity)
    {
        if (!(c.Size.X > 0 && c.Size.Y > 0) || !(opacity > 0))
            return;
        PaintContext.TransformState saved = context.PushTransform(Affine(toNode));
        context.DrawImage(bitmap, new Rect(0, 0, c.Size.X, c.Size.Y), default, opacity);
        context.PopTransform(saved);
    }

    private void Text(PaintContext context, in DisplayText text, in Matrix3x2 toNode, float opacity, ITextSystem textSystem)
    {
        TextDocumentModel document = text.Document;
        if (document.Size <= 0 || document.Text.Length == 0)
            return;
        ShapedText shaped = Shape(document, text.Font, textSystem);
        bool stroked = document.StrokeWidth > 0 && document.StrokeColor is not null;
        if (!stroked && document.FillColor is null)
            return;
        PaintContext.TransformState saved = context.PushTransform(Affine(toNode));
        // The fill, and the stroke under it unless it is over it, as the evaluator orders glyph shapes (later draws go over
        // earlier ones): Fuju's stroked glyphs (an outline of each glyph, mitered as lottie-web's canvas draws them); a
        // transparent fill draws the stroke alone.
        Color fill = document.FillColor is { } f ? ColorOf(f, opacity) : default;
        TextStroke stroke = stroked
            ? new TextStroke(ColorOf(document.StrokeColor!.Value, opacity), document.StrokeWidth, document.StrokeOverFill, StrokeJoin.Miter)
            : default;
        for (int line = 0; line + 1 < shaped.LineStarts.Length; line++)
        {
            int start = shaped.LineStarts[line];
            Vector2 origin = shaped.LineOrigins[line];
            ReadOnlySpan<ShapedGlyph> glyphs = shaped.Glyphs.AsSpan(start, shaped.LineStarts[line + 1] - start);
            if (text.Path is { } path)
                DrawOnPath(context, path, document, glyphs, shaped.LineWidths[line], origin.Y - (document.BoxPosition?.Y ?? 0), fill, stroke);
            else
                context.DrawGlyphs(glyphs, new Point(origin.X, origin.Y), document.Size, fill, stroke);
        }

        context.PopTransform(saved);
    }

    // A ligature or a base letter and its combining marks turn as a unit. Keep every glyph's offset
    // inside that cluster and place the centre of the cluster's advance on the path.
    private static void DrawOnPath(PaintContext context, TextPath path, TextDocumentModel document,
        ReadOnlySpan<ShapedGlyph> glyphs, float width, float baseline, Color fill, in TextStroke stroke)
    {
        if (glyphs.IsEmpty)
            return;
        float tracking = document.Tracking / 1000 * document.Size;
        int count = 1;
        float firstWidth = width, lastStart = 0;
        for (int i = 1; i < glyphs.Length; i++)
        {
            if (glyphs[i].Cluster == glyphs[i - 1].Cluster)
                continue;
            if (count++ == 1)
                firstWidth = glyphs[i].X - tracking;
            lastStart = glyphs[i].X;
        }

        TextPath.Line layout = path.Layout(document.Justify, width, count, firstWidth, width - lastStart);
        int ordinal = 0;
        for (int start = 0; start < glyphs.Length;)
        {
            int end = start + 1;
            while (end < glyphs.Length && glyphs[end].Cluster == glyphs[start].Cluster)
                end++;
            float left = start == 0 ? 0 : glyphs[start].X;
            float right = end == glyphs.Length ? width : glyphs[end].X - tracking;
            float centre = (left + right) / 2;
            PaintContext.TransformState saved = context.PushTransform(Affine(layout.At(ordinal++, centre)));
            context.DrawGlyphs(glyphs[start..end], new Point(-centre, baseline), document.Size, fill, stroke);
            context.PopTransform(saved);
            start = end;
        }
    }

    /// <summary>
    /// Shapes a document once (documents do not change) and lays it out as the evaluator lays out the file's own glyphs
    /// (<see cref="LottieEvaluator"/>'s <c>EmitText</c>): lines end at a carriage return, line feed or ETX, each
    /// <see cref="TextDocumentModel.LineHeight"/> below the last, from the box's top at one size down or from the origin;
    /// the tracking (thousandths of the size) follows each character; a line is moved by its justification within the box.
    /// </summary>
    private ShapedText Shape(TextDocumentModel document, FontModel? font, ITextSystem textSystem)
    {
        if (!ReferenceEquals(textSystem, _shapedWith))
        {
            _shaped.Clear();
            _shapedWith = textSystem;
        }

        if (_shaped.TryGetValue(document, out ShapedText? known))
            return known;

        FontDescriptor descriptor = font is { } f
            ? FontDescriptor.FromStyleName(f.Family.Length > 0 ? f.Family : f.Name, f.Style)
            : FontDescriptor.FromStyleName(document.Font.Length > 0 ? document.Font : null, null);
        FontId id = textSystem.ResolveFont(descriptor);
        float tracking = document.Tracking / 1000 * document.Size;
        float boxWidth = document.BoxSize?.X ?? 0;
        Vector2 at = document.BoxPosition ?? Vector2.Zero;
        float y = document.BoxPosition is { } ? document.Size : 0;
        List<ShapedGlyph> glyphs = [];
        List<int> starts = [];
        List<Vector2> origins = [];
        List<float> widths = [];
        ReadOnlySpan<char> remaining = document.Text;
        while (true)
        {
            int end = remaining.IndexOfAny('\r', '\n', '\u0003');
            ReadOnlySpan<char> line = end < 0 ? remaining : remaining[..end];
            starts.Add(glyphs.Count);
            float width = 0;
            if (!line.IsEmpty)
            {
                _shaping.Clear();
                textSystem.ShapeRun(line, new ShapingRun(0, line.Length, id, document.Size, 0), _shaping);
                width = _shaping.RunWidths.IsEmpty ? 0 : _shaping.RunWidths[0];
                int clusters = 0, previous = -1;
                foreach (ShapedGlyph glyph in _shaping.Glyphs)
                {
                    if (glyph.Cluster != previous && previous >= 0)
                        clusters++;
                    previous = glyph.Cluster;
                    ShapedGlyph placed = glyph;
                    placed.X += tracking * clusters;
                    glyphs.Add(placed);
                }

                width += tracking * (clusters + 1);
            }

            float x = document.Justify switch
            {
                TextJustify.Right or TextJustify.JustifyLastRight => boxWidth - width,
                TextJustify.Center or TextJustify.JustifyLastCenter => (boxWidth - width) / 2,
                _ => 0,
            };
            widths.Add(line.IsEmpty ? 0 : width - tracking);
            origins.Add(at + new Vector2(x, y - document.BaselineShift));
            if (end < 0)
                break;
            bool pair = remaining[end] == '\r' && end + 1 < remaining.Length && remaining[end + 1] == '\n';
            remaining = remaining[(end + (pair ? 2 : 1))..];
            y += document.LineHeight;
        }

        starts.Add(glyphs.Count);
        var shaped = new ShapedText { Font = id, Glyphs = [.. glyphs], LineStarts = [.. starts], LineOrigins = [.. origins], LineWidths = [.. widths] };
        _shaped[document] = shaped;
        return shaped;
    }

    /// <summary>
    /// Fuju's blend mode for a layer's <c>bm</c>: 1 to 15 are Fuju's, in the same order (multiply to luminosity), add (16)
    /// is Fuju's plus-lighter and hard mix (17) Fuju's hard mix (lottie-spec "Blend Mode"; Skottie's BlendModes.cpp); the
    /// parser reads any other value as normal.
    /// </summary>
    private static BlendMode BlendOf(BlendKind kind)
    {
        if (kind is >= BlendKind.Multiply and <= BlendKind.Luminosity)
            return (BlendMode)(int)kind;
        if (kind == BlendKind.Add)
            return BlendMode.PlusLighter;
        return kind == BlendKind.HardMix ? BlendMode.HardMix : BlendMode.Normal;
    }
}
