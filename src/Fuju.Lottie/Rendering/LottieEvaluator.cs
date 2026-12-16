using System.Text;
using Fuju.Lottie.Animation;
using Fuju.Lottie.Geometry;
using Fuju.Lottie.Model;

namespace Fuju.Lottie.Rendering;

/// <summary>
/// Evaluates a composition at a frame into a <see cref="DisplayList"/>: every property at its time, layers with their
/// parents' transforms, precompositions at their remapped times, mattes and masks, and each shape layer's contents with
/// every modifier applied to the geometry. Its scratch buffers and the list's grow and are kept, so evaluating frames
/// once they have grown allocates nothing.
/// </summary>
/// <remarks>
/// <para>
/// A layer's own properties (its transform, masks, shapes and time remap) are evaluated at the time of the composition
/// it is in: their keyframe times are that composition's (lottie-web 5.12.2 <c>PropertyFactory.getValueAtCurrentTime</c>
/// subtracts <c>st</c> from both the time and the keyframes; Skottie's regular layers seek their animators unshifted).
/// The layers inside a precomposition see <c>(t − st) / sr</c>, or with a time remap its value in seconds times the
/// root frame rate (lottie-web <c>ICompElement.prepareFrame</c>; Skottie <c>PrecompLayer.cpp</c> <c>CompTimeMapper</c>).
/// lottie-spec's <c>t / sr − st</c> (layers.md, "Time Stretch") agrees with neither when both are set; we follow the two
/// players. A layer shows while <c>ip ≤ t &lt; op</c> (lottie-spec layers.md, "Visibility Range").
/// </para>
/// <para>
/// Shapes follow the format's rendering model: a paint paints the shapes before it in its group and the groups inside
/// it, each shape in the paint's coordinates (the transforms of the groups between them baked into the points), so that
/// stroke widths and gradients are the paint's; a modifier changes the shapes before it in its scope, in the shapes' own
/// coordinates as lottie-web does, before any paint draws them; merge paths takes the shapes before it out of the paints
/// before it and puts their combination in their place; a repeater copies what comes before it in its group, paints
/// included. Later items are drawn beneath earlier ones.
/// </para>
/// </remarks>
internal sealed class LottieEvaluator
{
    private const int MaxDepth = 32;

    private readonly CompositionModel _model;
    private readonly CompiledComposition _root;
    private readonly PathBuffer _geometry = new();
    private readonly OffsetPath _offset = new();
    private readonly PolygonBoolean _boolean = new();
    private DisplayList _list = null!;
    private float _tolerance = 0.25f;
    private Matrix3x2 _layerToDevice;

    private Instance[] _instances = new Instance[16];
    private Entry[] _entries = new Entry[32];
    private PaintOp[] _paintOps = new PaintOp[16];
    private Drawable[] _drawables = new Drawable[32];
    private int _instanceCount, _entryCount, _paintOpCount, _drawableCount;
    private float[] _scratch = new float[64];
    private float[] _lengths = new float[64];
    private float[] _entryLengths = new float[16];

    public LottieEvaluator(CompositionModel model)
    {
        _model = model;
        _root = CompiledComposition.Compile(model);
    }

    public CompositionModel Model => _model;

    /// <summary>
    /// Writes the frame into <paramref name="list"/>. <paramref name="view"/> maps the composition's coordinates to the
    /// coordinates it is drawn in; <paramref name="tolerance"/>, in those coordinates, is how far geometry the evaluator
    /// flattens (merged paths) may stray from the curves.
    /// </summary>
    public void Evaluate(double frame, DisplayList list, in Matrix3x2 view, float tolerance = 0.25f)
    {
        _list = list;
        _tolerance = tolerance;
        list.Clear();
        list.Frame = frame;
        ref DisplayCommand root = ref list.Add(DisplayOp.PushLayer);
        root.Transform = view;
        root.Clips = true;
        root.Size = new Vector2(_model.Width, _model.Height);
        EmitComposition(_root, frame, view, 0);
        list.Add(DisplayOp.PopLayer);
        _list = null!;
    }

    // ---- Layers ----

    private void EmitComposition(CompiledComposition composition, double t, in Matrix3x2 toDevice, int depth)
    {
        if (depth > MaxDepth)
            return;
        CompiledLayer[] layers = composition.Layers;
        for (int i = layers.Length - 1; i >= 0; i--)
        {
            CompiledLayer layer = layers[i];
            LayerModel model = layer.Model;
            if (model.IsMatte || model.Hidden || !InRange(model, t) || !Draws(model.Kind))
                continue;
            // A matte whose source is missing (tp names no layer, or there is no layer above) is ignored and the layer drawn
            // as it is, as lottie-web 5.12.2 does (SVGRendererBase.buildItem returns before setMatte). A source that is
            // hidden still mattes (lottie-spec layers.md, "Hidden Layers"); one out of its range mattes with nothing.
            if (model.MatteMode != MatteMode.None && layer.MatteSlot >= 0)
            {
                ref DisplayCommand matte = ref _list.Add(DisplayOp.PushMatte);
                matte.Matte = model.MatteMode;
                if (layers[layer.MatteSlot] is { } source && InRange(source.Model, t) && Draws(source.Model.Kind))
                    EmitLayer(composition, layer.MatteSlot, t, toDevice, depth);
                _list.Add(DisplayOp.MatteContent);
                EmitLayer(composition, i, t, toDevice, depth);
                _list.Add(DisplayOp.PopMatte);
            }
            else
            {
                EmitLayer(composition, i, t, toDevice, depth);
            }
        }
    }

    private static bool InRange(LayerModel layer, double t) => t >= layer.InPoint && t < layer.OutPoint;

    private static bool Draws(LayerKind kind) =>
        kind is LayerKind.Shape or LayerKind.Solid or LayerKind.Image or LayerKind.Precomposition or LayerKind.Text;

    /// <summary>The time inside a precomposition layer at time <paramref name="t"/> of the composition it is in.</summary>
    private double InnerTime(LayerModel layer, double t) =>
        layer.TimeRemap is { } remap ? remap.EvaluateScalar(t) * _model.FrameRate
        : layer.TimeStretch != 0 ? (t - layer.StartTime) / layer.TimeStretch : 0;

    /// <summary>A layer's transform within its composition at composition time <paramref name="t"/>: its own, then its parents'.</summary>
    internal static Matrix3x2 LayerMatrix(CompiledComposition composition, int slot, double t)
    {
        Matrix3x2 m = Matrix3x2.Identity;
        for (int guard = 0; slot >= 0 && guard < 64; guard++)
        {
            CompiledLayer layer = composition.Layers[slot];
            m *= TransformMatrix(layer.Model.Transform, t, layer.Model.AutoOrient, out _);
            slot = layer.ParentSlot;
        }

        return m;
    }

    private void EmitLayer(CompiledComposition composition, int slot, double t, in Matrix3x2 toDevice, int depth)
    {
        CompiledLayer layer = composition.Layers[slot];
        LayerModel model = layer.Model;
        double local = t; // The layer's own properties run on its composition's time (see the class's remarks).
        Matrix3x2 matrix = LayerMatrix(composition, slot, t);
        float opacity = model.Transform.Opacity is { } o ? Math.Clamp(o.EvaluateScalar(local) / 100, 0, 1) : 1;
        Matrix3x2 layerToDevice = matrix * toDevice;

        int maskStart = _list.MaskCount;
        foreach (MaskModel mask in model.Masks)
            EmitMask(mask, local);
        int maskCount = _list.MaskCount - maskStart;

        ref DisplayCommand push = ref _list.Add(DisplayOp.PushLayer);
        push.Transform = matrix;
        push.Opacity = opacity;
        push.Blend = model.BlendMode;
        push.MaskStart = maskStart;
        push.MaskCount = maskCount;
        switch (model.Kind)
        {
            case LayerKind.Precomposition:
                push.Clips = true;
                push.Size = new Vector2(model.Width, model.Height);
                if (layer.Precomposition is { } inner)
                {
                    EmitComposition(inner, InnerTime(model, t), layerToDevice, depth + 1);
                }

                break;
            case LayerKind.Solid:
            {
                int path = _list.BeginPath(FillRule.NonZero);
                AddRectangle(new Vector2(model.Width, model.Height));
                ref DisplayCommand fill = ref _list.Add(DisplayOp.FillPath);
                fill.Path = path;
                fill.Paint = _list.AddPaint(new DisplayPaint { Kind = PaintKind.Solid, Color = model.SolidColor, Opacity = 1 });
                break;
            }

            case LayerKind.Image when layer.ImageSlot >= 0:
            {
                ref DisplayCommand image = ref _list.Add(DisplayOp.DrawImage);
                image.Image = layer.ImageSlot;
                image.Size = layer.ImageSize;
                break;
            }

            case LayerKind.Shape when layer.Shapes is { } shapes:
                _layerToDevice = layerToDevice;
                EvaluateShapes(shapes, local);
                break;
            case LayerKind.Text when model.Text is { } text:
                _layerToDevice = layerToDevice;
                EmitText(layer, text, local);
                break;
        }

        _list.Add(DisplayOp.PopLayer);
    }

    private void AddRectangle(Vector2 size)
    {
        _list.BeginContour(Vector2.Zero);
        Line(new Vector2(size.X, 0));
        Line(size);
        Line(new Vector2(0, size.Y));
        Line(Vector2.Zero);
        _list.EndContour(true);

        void Line(Vector2 to)
        {
            ReadOnlySpan<Vector2> points = _list.Points;
            Vector2 from = points[^1];
            _list.AddSegment(from, to, to);
        }
    }

    private void EmitMask(MaskModel mask, double t)
    {
        if (mask.Mode == MaskMode.None)
            return;
        _geometry.Clear();
        EvaluatePath(mask.Path, t);
        int first = 0, count = _geometry.ContourCount;
        float expansion = mask.Expansion?.EvaluateScalar(t) ?? 0;
        if (expansion != 0 && count > 0)
        {
            int start = _geometry.ContourCount;
            // lottie-web 5.12.2 (mask.js MaskElement) grows a mask by stroking it 2x wide with SVG's default joins: miter,
            // with a miter limit of 4. It shrinks one with a raster erode, for which this is the geometric counterpart.
            // Skottie does not read the expansion.
            for (int c = first; c < first + count; c++)
                _offset.Apply(_geometry, c, expansion, LineJoin.Miter, 4);
            first = start;
            count = _geometry.ContourCount - start;
        }

        int path = _list.BeginPath(FillRule.NonZero);
        CopyContours(first, count, Matrix3x2.Identity);
        _list.AddMask(new DisplayMask
        {
            Mode = mask.Mode,
            Inverted = mask.Inverted,
            Opacity = mask.Opacity is { } o ? Math.Clamp(o.EvaluateScalar(t) / 100, 0, 1) : 1,
            Feather = mask.Feather?.EvaluateVector(t) ?? Vector2.Zero,
            Path = path,
        });
    }

    // ---- Transforms ----

    /// <summary>
    /// A transform's matrix, in the order of lottie-spec (helpers.md, "Transform") and lottie-web 5.12.2
    /// (<c>TransformProperty.processKeys</c>): translate by minus the anchor, scale, skew, rotate clockwise (turned further
    /// along the path when <paramref name="autoOrient"/>), translate to the position.
    /// </summary>
    internal static Matrix3x2 TransformMatrix(TransformModel transform, double t, bool autoOrient, out float opacity)
    {
        Vector2 anchor = transform.Anchor?.EvaluateVector(t) ?? Vector2.Zero;
        Vector2 position = Position(transform, t);
        Vector2 scale = transform.Scale is { } s ? s.EvaluateVector(t) / 100 : Vector2.One;
        if (transform.Scale is { Dimension: 1 })
            scale = new Vector2(scale.X, scale.X);
        float rotation = (transform.Rotation?.EvaluateScalar(t) ?? 0) * MathF.PI / 180;
        opacity = transform.Opacity is { } o ? o.EvaluateScalar(t) / 100 : 1;
        if (autoOrient)
            rotation += Orientation(transform, t);

        Matrix3x2 m = Matrix3x2.CreateTranslation(-anchor) * Matrix3x2.CreateScale(scale);
        float skew = transform.Skew?.EvaluateScalar(t) ?? 0;
        if (skew != 0)
        {
            // lottie-web's mat.skewFromAxis(−sk, sa) (3rd_party/transformation-matrix.js): turn by sa, slant x by
            // tan(−sk), turn back; lottie-spec's "rotate by −sa, skew x by tan(−sk), rotate by sa" in lottie-web's sense
            // of rotate. lottie-web does not limit sk. (Skottie's Transform.cpp turns the other way about the axis and
            // holds sk within ±85°; we follow lottie-web and the spec.)
            float axis = (transform.SkewAxis?.EvaluateScalar(t) ?? 0) * MathF.PI / 180;
            float angle = -skew * MathF.PI / 180;
            m *= Matrix3x2.CreateRotation(axis) * Matrix3x2.CreateSkew(angle, 0) * Matrix3x2.CreateRotation(-axis);
        }

        return m * Matrix3x2.CreateRotation(rotation) * Matrix3x2.CreateTranslation(position);
    }

    /// <summary>
    /// The auto-orient turn, in radians, as lottie-web 5.12.2 computes it (<c>TransformProperty.processKeys</c>): the
    /// direction from the position 0.01 frame before to the position now; at or before the first keyframe, from it to
    /// 0.01 frame after; at or after the last, from 0.05 frame before it (0.01 for a position split in x and y) to it. A
    /// position that does not move turns nothing.
    /// </summary>
    private static float Orientation(TransformModel transform, double t)
    {
        Vector2 now, before;
        if (transform.Position is { IsAnimated: true } p)
        {
            ReadOnlySpan<double> keys = p.Times;
            if (t <= keys[0])
                (now, before) = (p.EvaluateVector(keys[0] + 0.01), p.EvaluateVector(keys[0]));
            else if (t >= keys[^1])
                (now, before) = (p.EvaluateVector(keys[^1]), p.EvaluateVector(keys[^1] - 0.05));
            else
                (now, before) = (p.EvaluateVector(t), p.EvaluateVector(t - 0.01));
        }
        else if (transform.Position is null && transform.PositionX is { IsAnimated: true } px && transform.PositionY is { IsAnimated: true } py)
        {
            ReadOnlySpan<double> keys = px.Times;
            if (t <= keys[0])
                (now, before) = (Split(px.Times[0] + 0.01, py.Times[0] + 0.01), Split(px.Times[0], py.Times[0]));
            else if (t >= keys[^1])
                (now, before) = (Split(px.Times[^1], py.Times[^1]), Split(px.Times[^1] - 0.01, py.Times[^1] - 0.01));
            else
                (now, before) = (Split(t, t), Split(t - 0.01, t - 0.01));
        }
        else
        {
            return 0;
        }

        return MathF.Atan2(now.Y - before.Y, now.X - before.X);

        Vector2 Split(double tx, double ty) => new(transform.PositionX!.EvaluateScalar(tx), transform.PositionY!.EvaluateScalar(ty));
    }

    private static Vector2 Position(TransformModel transform, double t)
    {
        if (transform.Position is { } p)
            return p.EvaluateVector(t);
        return new Vector2(transform.PositionX?.EvaluateScalar(t) ?? 0, transform.PositionY?.EvaluateScalar(t) ?? 0);
    }

    /// <summary>
    /// The transform of a repeater's copy <paramref name="copy"/> with offset <paramref name="offset"/>, as lottie-web
    /// 5.12.2 builds it (<c>RepeaterModifier.processShapes</c> and <c>applyTransforms</c>): turned about the anchor by the
    /// rotation times <c>copy + offset</c>, then scaled about it by the scale to that power (the offset's fraction scaling
    /// by <c>1 + (s − 1)·fraction</c>, and a negative offset by the inverse), then moved by the position times
    /// <c>copy + offset</c>. One difference: when a negative whole offset brings the step count to 0 at a later copy,
    /// lottie-web skips that copy's step, so two copies land on one place; every copy here takes its step. (Skottie's
    /// <c>Repeater.cpp</c> scales before it turns and also takes every step.)
    /// </summary>
    internal static Matrix3x2 RepeaterMatrix(TransformModel transform, double t, int copy, float offset)
    {
        Vector2 anchor = transform.Anchor?.EvaluateVector(t) ?? Vector2.Zero;
        Vector2 position = Position(transform, t);
        Vector2 scale = transform.Scale is { } s ? s.EvaluateVector(t) / 100 : Vector2.One;
        float rotation = transform.Rotation?.EvaluateScalar(t) ?? 0;
        float steps = copy + offset;

        // The offset's whole steps and its fraction, then one whole step per copy.
        float whole = MathF.Truncate(MathF.Abs(offset));
        float fraction = MathF.Abs(offset) - whole;
        Vector2 offsetScale = new(Pow(scale.X, whole) * (1 + ((scale.X - 1) * fraction)), Pow(scale.Y, whole) * (1 + ((scale.Y - 1) * fraction)));
        if (offset < 0)
            offsetScale = new Vector2(Inverse(offsetScale.X), Inverse(offsetScale.Y));
        Vector2 total = offsetScale * new Vector2(Pow(scale.X, copy), Pow(scale.Y, copy));

        return Matrix3x2.CreateTranslation(-anchor)
            * Matrix3x2.CreateRotation(rotation * steps * MathF.PI / 180)
            * Matrix3x2.CreateScale(total)
            * Matrix3x2.CreateTranslation(anchor)
            * Matrix3x2.CreateTranslation(position * steps);

        static float Pow(float x, float n) => MathF.Pow(x, n);

        static float Inverse(float x) => x != 0 ? 1 / x : 0;
    }

    // ---- Shapes ----

    private struct Instance
    {
        public int Parent;
        public Matrix3x2 Local;
        public float Opacity;
        public int EntryStart;
        public int DrawHead;
        public int DrawTail;
    }

    /// <summary>A shape's geometry: contours of the scratch buffer, in the coordinates of its group instance.</summary>
    private struct Entry
    {
        public int Instance;
        public int ContourStart;
        public int ContourCount;
        public bool Consumed;
    }

    private struct PaintOp
    {
        public PaintShape Paint;
        public int Instance;
        public int EntryStart;
        public int EntryEnd;
    }

    /// <summary>Something an instance draws, in its order: a paint, or a child instance (a group or a repeater's copy).</summary>
    private struct Drawable
    {
        public bool IsInstance;
        public int Index;
        public int Previous;
    }

    private void EvaluateShapes(ShapeNode[] program, double t)
    {
        _geometry.Clear();
        _instanceCount = _entryCount = _paintOpCount = _drawableCount = 0;
        int root = NewInstance(-1, Matrix3x2.Identity, 1);
        EvaluateItems(program, root, t);
        EmitInstance(root, t);
    }

    private int NewInstance(int parent, in Matrix3x2 local, float opacity)
    {
        Grow(ref _instances, _instanceCount);
        _instances[_instanceCount] = new Instance
        {
            Parent = parent,
            Local = local,
            Opacity = opacity,
            EntryStart = _entryCount,
            DrawHead = -1,
            DrawTail = -1,
        };
        return _instanceCount++;
    }

    private void Link(int instance, bool isInstance, int index)
    {
        Grow(ref _drawables, _drawableCount);
        _drawables[_drawableCount] = new Drawable { IsInstance = isInstance, Index = index, Previous = _instances[instance].DrawTail };
        if (_instances[instance].DrawHead < 0)
            _instances[instance].DrawHead = _drawableCount;
        _instances[instance].DrawTail = _drawableCount;
        _drawableCount++;
    }

    private void AddEntry(int instance, int contourStart)
    {
        int count = _geometry.ContourCount - contourStart;
        if (count <= 0)
            return;
        Grow(ref _entries, _entryCount);
        _entries[_entryCount++] = new Entry { Instance = instance, ContourStart = contourStart, ContourCount = count };
    }

    private void EvaluateItems(ShapeNode[] items, int instance, double t)
    {
        foreach (ShapeNode node in items)
        {
            switch (node)
            {
                case GeometryNode geometry:
                {
                    int start = _geometry.ContourCount;
                    EvaluateGeometry(geometry.Shape, t);
                    AddEntry(instance, start);
                    break;
                }

                case GroupNode group:
                {
                    Matrix3x2 local = Matrix3x2.Identity;
                    float opacity = 1;
                    if (group.Transform is { } transform)
                        local = TransformMatrix(transform, t, false, out opacity);
                    int child = NewInstance(instance, local, Math.Clamp(opacity, 0, 1));
                    Link(instance, true, child);
                    EvaluateItems(group.Items, child, t);
                    break;
                }

                case RepeaterNode repeater:
                    EvaluateRepeater(repeater, instance, t);
                    break;
                case PaintNode paint:
                    Grow(ref _paintOps, _paintOpCount);
                    _paintOps[_paintOpCount] = new PaintOp
                    {
                        Paint = paint.Paint,
                        Instance = instance,
                        EntryStart = _instances[instance].EntryStart,
                        EntryEnd = _entryCount,
                    };
                    Link(instance, false, _paintOpCount);
                    _paintOpCount++;
                    break;
                case ModifierNode modifier:
                    ApplyModifier(modifier.Modifier, instance, t);
                    break;
            }
        }
    }

    private void EvaluateRepeater(RepeaterNode node, int instance, double t)
    {
        RepeaterShape repeater = node.Repeater;
        int copies = (int)Math.Ceiling(repeater.Copies.EvaluateScalar(t));
        if (copies <= 0)
            return;
        float offset = repeater.Offset?.EvaluateScalar(t) ?? 0;
        float startOpacity = (repeater.Transform.StartOpacity?.EvaluateScalar(t) ?? 100) / 100;
        float endOpacity = (repeater.Transform.EndOpacity?.EvaluateScalar(t) ?? 100) / 100;
        bool above = repeater.Composite == RepeaterComposite.Above;
        for (int i = 0; i < copies; i++)
        {
            // The first copy linked is drawn on top: the first copy for "above" (m 1), the last for "below". Each copy's
            // opacity follows its place in that stack, so + (eo − so)·i/(copies − 1), as lottie-web 5.12.2's
            // RepeaterModifier.processShapes sets its groups' (Skottie's Repeater.cpp steps by (eo − so)/copies instead,
            // and counts from the first copy whichever is on top). The count is ceil(c), as lottie-web's.
            int copy = above ? i : copies - 1 - i;
            float opacity = copies == 1 ? startOpacity : startOpacity + ((endOpacity - startOpacity) * (i / (float)(copies - 1)));
            Matrix3x2 local = RepeaterMatrix(repeater.Transform, t, copy, offset);
            int child = NewInstance(instance, local, Math.Clamp(opacity, 0, 1));
            Link(instance, true, child);
            EvaluateItems(node.Items, child, t);
        }
    }

    private void EvaluateGeometry(GeometryShape shape, double t)
    {
        switch (shape)
        {
            case RectangleShape rect:
                ShapeGeometry.Rectangle(_geometry, rect.Position.EvaluateVector(t), rect.Size.EvaluateVector(t),
                    rect.Roundness?.EvaluateScalar(t) ?? 0, rect.Reversed);
                break;
            case EllipseShape ellipse:
                ShapeGeometry.Ellipse(_geometry, ellipse.Position.EvaluateVector(t), ellipse.Size.EvaluateVector(t), ellipse.Reversed);
                break;
            case PolystarShape star:
                ShapeGeometry.Polystar(_geometry, star.IsStar, star.Position.EvaluateVector(t), star.Points.EvaluateScalar(t),
                    star.Rotation?.EvaluateScalar(t) ?? 0, star.OuterRadius.EvaluateScalar(t), star.OuterRoundness?.EvaluateScalar(t) ?? 0,
                    star.InnerRadius?.EvaluateScalar(t) ?? 0, star.InnerRoundness?.EvaluateScalar(t) ?? 0, star.Reversed);
                break;
            case PathShape path:
                EvaluatePath(path.Path, t); // A path is drawn as written: lottie-web does not reverse paths.
                break;
        }
    }

    private void EvaluatePath(ShapePath path, double t)
    {
        int d = path.Data.Dimension;
        if (d < 6)
            return;
        if (_scratch.Length < d)
            _scratch = new float[d * 2];
        path.Data.Evaluate(t, _scratch);
        ShapeGeometry.Path(_geometry, _scratch.AsSpan(0, d), path.Closed);
    }

    // ---- Modifiers ----

    private void ApplyModifier(ModifierShape modifier, int instance, double t)
    {
        int from = _instances[instance].EntryStart, to = _entryCount;
        switch (modifier)
        {
            case TrimShape trim:
                ApplyTrim(trim, from, to, t);
                break;
            case MergeShape merge:
                ApplyMerge(merge, instance, from, to);
                break;
            case RoundCornersShape round:
            {
                float radius = round.Radius.EvaluateScalar(t);
                if (radius != 0)
                    ForEachContour(from, to, static (e, g, c, v) => PathModifiers.RoundCorners(g, c, v), radius);
                break;
            }

            case PuckerBloatShape pucker:
            {
                float amount = pucker.Amount.EvaluateScalar(t);
                if (amount != 0)
                    ForEachContour(from, to, static (e, g, c, v) => PathModifiers.PuckerBloat(g, c, v), amount);
                break;
            }

            case ZigZagShape zigzag:
            {
                float amplitude = zigzag.Amplitude.EvaluateScalar(t);
                int frequency = Math.Max(0, (int)MathF.Round(zigzag.Frequency.EvaluateScalar(t)));
                bool smooth = (zigzag.PointType?.EvaluateScalar(t) ?? 1) == 2; // lottie-web: pointType === 2.
                if (amplitude == 0)
                    break;
                for (int e = from; e < to; e++)
                {
                    if (_entries[e].Consumed)
                        continue;
                    int start = _geometry.ContourCount;
                    for (int c = _entries[e].ContourStart; c < _entries[e].ContourStart + _entries[e].ContourCount; c++)
                        PathModifiers.ZigZag(_geometry, c, amplitude, frequency, smooth);
                    Replace(e, start);
                }

                break;
            }

            case OffsetPathShape offset:
            {
                float amount = offset.Amount.EvaluateScalar(t);
                float miter = offset.MiterLimit?.EvaluateScalar(t) ?? 4;
                if (amount == 0)
                    break;
                for (int e = from; e < to; e++)
                {
                    if (_entries[e].Consumed)
                        continue;
                    int start = _geometry.ContourCount;
                    for (int c = _entries[e].ContourStart; c < _entries[e].ContourStart + _entries[e].ContourCount; c++)
                        _offset.Apply(_geometry, c, amount, offset.Join, miter);
                    Replace(e, start);
                }

                break;
            }

            case TwistShape twist:
            {
                float angle = twist.Angle.EvaluateScalar(t);
                Vector2 center = twist.Center?.EvaluateVector(t) ?? Vector2.Zero;
                if (angle == 0)
                    break;
                for (int e = from; e < to; e++)
                {
                    if (_entries[e].Consumed)
                        continue;
                    int start = _geometry.ContourCount;
                    PathModifiers.Twist(_geometry, _entries[e].ContourStart, _entries[e].ContourCount, angle, center);
                    Replace(e, start);
                }

                break;
            }
        }
    }

    private void ForEachContour(int from, int to, Action<int, PathBuffer, int, float> apply, float value)
    {
        for (int e = from; e < to; e++)
        {
            if (_entries[e].Consumed)
                continue;
            int start = _geometry.ContourCount;
            for (int c = _entries[e].ContourStart; c < _entries[e].ContourStart + _entries[e].ContourCount; c++)
                apply(e, _geometry, c, value);
            Replace(e, start);
        }
    }

    /// <summary>Makes the contours written from <paramref name="start"/> on the entry's geometry.</summary>
    private void Replace(int entry, int start)
    {
        _entries[entry].ContourStart = start;
        _entries[entry].ContourCount = _geometry.ContourCount - start;
    }

    private void ApplyTrim(TrimShape trim, int from, int to, double t)
    {
        (double s, double e) = Trim.Range(trim.Start.EvaluateScalar(t), trim.End.EvaluateScalar(t), trim.Offset?.EvaluateScalar(t) ?? 0);
        if (Trim.IsWhole(s, e))
            return;
        if (s == e)
        {
            for (int k = from; k < to; k++)
                _entries[k].ContourCount = 0;
            return;
        }

        // Measure every segment of every shape, in order.
        int segments = 0;
        for (int k = from; k < to; k++)
        {
            for (int c = _entries[k].ContourStart; c < _entries[k].ContourStart + _entries[k].ContourCount; c++)
                segments += _geometry.Contour(c).SegmentCount;
        }

        if (_lengths.Length < segments)
            _lengths = new float[segments * 2];
        if (_entryLengths.Length < to - from)
            _entryLengths = new float[(to - from) * 2];
        int at = 0;
        float total = 0;
        for (int k = from; k < to; k++)
        {
            float length = 0;
            if (!_entries[k].Consumed)
            {
                for (int c = _entries[k].ContourStart; c < _entries[k].ContourStart + _entries[k].ContourCount; c++)
                {
                    Contour contour = _geometry.Contour(c);
                    length += Trim.Measure(_geometry, contour, _lengths.AsSpan(at));
                    at += contour.SegmentCount;
                }
            }

            _entryLengths[k - from] = length;
            total += length;
        }

        bool sequential = trim.Mode == TrimMode.Individual && to - from > 1;
        float added = 0;
        at = 0;
        for (int k = from; k < to; k++)
        {
            int entrySegments = 0;
            for (int c = _entries[k].ContourStart; c < _entries[k].ContourStart + _entries[k].ContourCount; c++)
                entrySegments += _geometry.Contour(c).SegmentCount;
            if (_entries[k].Consumed)
            {
                at += entrySegments;
                continue;
            }

            float length = _entryLengths[k - from];
            int start = _geometry.ContourCount;
            ReadOnlySpan<float> lengths = _lengths.AsSpan(at, entrySegments);
            if (sequential)
            {
                // The shapes are one path: this shape keeps what of the range falls on it, the range wrapping round at the end.
                TrimSequential(k, lengths, length, added, total, s, e);
                added += length;
            }
            else
            {
                TrimShapeRange(k, lengths, length, s, e);
            }

            at += entrySegments;
            Replace(k, start);
        }
    }

    /// <summary>Trims one shape to the range (fractions of its length, up to 2 where it wraps).</summary>
    private void TrimShapeRange(int entry, ReadOnlySpan<float> lengths, float length, double s, double e)
    {
        int first = _entries[entry].ContourStart, count = _entries[entry].ContourCount;
        if (length <= 0)
            return;
        if (e <= 1)
        {
            Trim.AppendRange(_geometry, first, count, lengths, (float)(s * length), (float)(e * length), false, false);
        }
        else if (s >= 1)
        {
            Trim.AppendRange(_geometry, first, count, lengths, (float)((s - 1) * length), (float)((e - 1) * length), false, false);
        }
        else
        {
            // Past the end and round to the start: one piece across the start of a single closed contour.
            bool join = count == 1 && _geometry.Contour(first).Closed;
            Trim.AppendRange(_geometry, first, count, lengths, (float)(s * length), length, false, join);
            Trim.AppendRange(_geometry, first, count, lengths, 0, (float)((e - 1) * length), join, false);
        }
    }

    private void TrimSequential(int entry, ReadOnlySpan<float> lengths, float length, float added, float total, double s, double e)
    {
        int first = _entries[entry].ContourStart, count = _entries[entry].ContourCount;
        if (length <= 0)
            return;
        Span<double> ranges = stackalloc double[4];
        int n;
        if (e <= 1)
        {
            ranges[0] = s;
            ranges[1] = e;
            n = 1;
        }
        else if (s >= 1)
        {
            ranges[0] = s - 1;
            ranges[1] = e - 1;
            n = 1;
        }
        else
        {
            ranges[0] = s;
            ranges[1] = 1;
            ranges[2] = 0;
            ranges[3] = e - 1;
            n = 2;
        }

        for (int r = 0; r < n; r++)
        {
            double from = ranges[2 * r] * total, to = ranges[(2 * r) + 1] * total;
            if (to < added || from > added + length)
                continue;
            float a = (float)Math.Max(0, from - added);
            float b = (float)Math.Min(length, to - added);
            if (b > a)
                Trim.AppendRange(_geometry, first, count, lengths, a, b, false, false);
        }
    }

    private void ApplyMerge(MergeShape merge, int instance, int from, int to)
    {
        int start = _geometry.ContourCount;
        if (merge.Mode == MergeMode.Merge)
        {
            for (int e = from; e < to; e++)
            {
                if (_entries[e].Consumed)
                    continue;
                Matrix3x2 relative = Relative(_entries[e].Instance, instance);
                for (int c = _entries[e].ContourStart; c < _entries[e].ContourStart + _entries[e].ContourCount; c++)
                    _geometry.CopyContour(c, relative);
                _entries[e].Consumed = true;
            }
        }
        else
        {
            Matrix3x2 toDevice = InstanceToLayer(instance) * _layerToDevice;
            float scale = MathF.Max(new Vector2(toDevice.M11, toDevice.M12).Length(), new Vector2(toDevice.M21, toDevice.M22).Length());
            _boolean.Begin(scale > 1e-6f ? _tolerance / scale : _tolerance);
            for (int e = from; e < to; e++)
            {
                if (_entries[e].Consumed)
                    continue;
                Matrix3x2 relative = Relative(_entries[e].Instance, instance);
                _boolean.BeginOperand();
                for (int c = _entries[e].ContourStart; c < _entries[e].ContourStart + _entries[e].ContourCount; c++)
                    _boolean.AddContour(_geometry, c, relative);
                _entries[e].Consumed = true;
            }

            _boolean.Compute(merge.Mode, _geometry);
        }

        AddEntry(instance, start);
    }

    /// <summary>The transform from an instance's coordinates to an ancestor's (or the same) instance's.</summary>
    private Matrix3x2 Relative(int instance, int ancestor)
    {
        Matrix3x2 m = Matrix3x2.Identity;
        while (instance >= 0 && instance != ancestor)
        {
            m *= _instances[instance].Local;
            instance = _instances[instance].Parent;
        }

        return m;
    }

    private Matrix3x2 InstanceToLayer(int instance) => Relative(instance, -1);

    // ---- Drawing ----

    private void EmitInstance(int instance, double t)
    {
        for (int d = _instances[instance].DrawTail; d >= 0; d = _drawables[d].Previous)
        {
            Drawable drawable = _drawables[d];
            if (drawable.IsInstance)
            {
                Instance child = _instances[drawable.Index];
                if (child.DrawHead < 0 || child.Opacity <= 0)
                    continue;
                int mark = _list.CommandCount;
                ref DisplayCommand push = ref _list.Add(DisplayOp.PushGroup);
                push.Transform = child.Local;
                push.Opacity = child.Opacity;
                int inside = _list.CommandCount;
                EmitInstance(drawable.Index, t);
                if (_list.CommandCount == inside)
                    _list.TruncateCommands(mark); // Nothing drawn: no node.
                else
                    _list.Add(DisplayOp.PopGroup);
            }
            else
            {
                EmitPaint(_paintOps[drawable.Index], t);
            }
        }
    }

    private void EmitPaint(in PaintOp op, double t)
    {
        PaintShape paint = op.Paint;
        float opacity = paint.Opacity is { } o ? Math.Clamp(o.EvaluateScalar(t) / 100, 0, 1) : 1;
        FillRule rule = paint switch
        {
            FillShape f => f.FillRule,
            GradientShape g => g.FillRule,
            _ => FillRule.NonZero,
        };

        int path = _list.BeginPath(rule);
        int contours = 0;
        for (int e = op.EntryStart; e < op.EntryEnd; e++)
        {
            Entry entry = _entries[e];
            if (entry.Consumed || entry.ContourCount == 0)
                continue;
            contours += CopyContours(entry.ContourStart, entry.ContourCount, Relative(entry.Instance, op.Instance));
        }

        if (contours == 0)
            return; // The empty path stays unreferenced.

        DisplayPaint display = default;
        display.Opacity = opacity;
        DisplayStroke stroke = default;
        bool stroked = false;
        switch (paint)
        {
            case FillShape fill:
                display.Kind = PaintKind.Solid;
                display.Color = Color(fill.Color, t);
                break;
            case StrokeShape s:
                display.Kind = PaintKind.Solid;
                display.Color = Color(s.Color, t);
                stroke = Stroke(s.Stroke, t);
                stroked = true;
                break;
            case GradientShape g:
                Gradient(g, t, ref display);
                if (g.Stroke is { } gs)
                {
                    stroke = Stroke(gs, t);
                    stroked = true;
                }

                break;
            default:
                return;
        }

        ref DisplayCommand command = ref _list.Add(stroked ? DisplayOp.StrokePath : DisplayOp.FillPath);
        command.Path = path;
        command.Blend = paint.BlendMode;
        command.Paint = _list.AddPaint(display);
        if (stroked)
            command.Stroke = _list.AddStroke(stroke);
    }

    /// <summary>Copies contours of the scratch buffer to the list's current path, mapped; returns how many.</summary>
    private int CopyContours(int first, int count, in Matrix3x2 transform)
    {
        int copied = 0;
        for (int c = first; c < first + count; c++)
        {
            Contour contour = _geometry.Contour(c);
            if (contour.Count == 0)
                continue;
            _list.BeginContour(Vector2.Transform(_geometry.Vertex(contour.Start).Point, transform));
            for (int i = 0; i < contour.SegmentCount; i++)
            {
                Cubic segment = _geometry.Segment(contour, i);
                _list.AddSegment(Vector2.Transform(segment.P1, transform), Vector2.Transform(segment.P2, transform), Vector2.Transform(segment.P3, transform));
            }

            _list.EndContour(contour.Closed);
            copied++;
        }

        return copied;
    }

    private static Vector4 Color(AnimatedProperty color, double t)
    {
        Vector4 c = color.EvaluateVector4(t, Vector4.One);
        return Vector4.Clamp(new Vector4(c.X, c.Y, c.Z, color.Dimension >= 4 ? c.W : 1), Vector4.Zero, Vector4.One);
    }

    private DisplayStroke Stroke(StrokeStyle style, double t)
    {
        DisplayStroke stroke = new()
        {
            Width = MathF.Max(0, style.Width.EvaluateScalar(t)),
            Cap = style.Cap,
            Join = style.Join,
            MiterLimit = style.MiterLimit?.EvaluateScalar(t) ?? 4,
            DashStart = _list.DashCount,
        };
        if (style.Dashes.Length == 0)
            return stroke;

        // Dashes and gaps in order, the offset ('o') apart, as lottie-web 5.12.2's DashProperty splits them for
        // stroke-dasharray and stroke-dashoffset; an odd number repeats once more with their roles swapped, and any
        // negative, or all zero, leaves the stroke solid (lottie-spec shapes.md, "Stroke Dashes").
        int count = 0;
        float sum = 0;
        bool valid = true;
        foreach (DashModel dash in style.Dashes)
        {
            float value = dash.Value.EvaluateScalar(t);
            if (dash.Kind == 'o')
            {
                stroke.DashOffset = value;
                continue;
            }

            valid &= value >= 0;
            sum += value;
            count++;
        }

        if (!valid || sum <= 0 || count == 0)
            return stroke;
        for (int pass = 0; pass < (count % 2 == 1 ? 2 : 1); pass++)
        {
            foreach (DashModel dash in style.Dashes)
            {
                if (dash.Kind != 'o')
                    _list.AddDash(dash.Value.EvaluateScalar(t));
            }
        }

        stroke.DashCount = _list.DashCount - stroke.DashStart;
        return stroke;
    }

    /// <summary>
    /// A gradient paint: the colour stops and opacity stops merged into stops of colour and alpha at every offset either
    /// has, as Skottie's <c>Gradient.cpp</c> merges them; a radial gradient's focal point the highlight length (percent of
    /// the radius; 1 or more is 0.99, −1 or less −0.99) along the line from the centre to the end, turned by the highlight
    /// angle, as lottie-web 5.12.2 places it (<c>SVGElementsRenderer.renderGradient</c>, <c>CVShapeElement.renderGradientFill</c>).
    /// </summary>
    private void Gradient(GradientShape g, double t, ref DisplayPaint paint)
    {
        Vector2 start = g.Start.EvaluateVector(t);
        Vector2 end = g.End.EvaluateVector(t);
        paint.Start = start;
        paint.End = end;
        if (g.Kind == GradientKind.Conic)
        {
            // Source: lottie-spec dev, Values, Gradient, Conic Gradient. The angle a alone sets
            // the first ray. The end point e does not set the angle or limit the radius.
            paint.Kind = PaintKind.ConicGradient;
            paint.Angle = g.HighlightAngle?.EvaluateScalar(t) ?? 0;
        }
        else if (g.Kind == GradientKind.Radial)
        {
            paint.Kind = PaintKind.RadialGradient;
            float radius = Vector2.Distance(start, end);
            paint.Radius = radius;
            float highlight = (g.HighlightLength?.EvaluateScalar(t) ?? 0) / 100;
            highlight = highlight >= 1 ? 0.99f : highlight <= -1 ? -0.99f : highlight;
            float angle = MathF.Atan2(end.Y - start.Y, end.X - start.X) + ((g.HighlightAngle?.EvaluateScalar(t) ?? 0) * MathF.PI / 180);
            paint.Focal = start + (new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius * highlight);
        }
        else
        {
            paint.Kind = PaintKind.LinearGradient;
        }

        GradientModel gradient = g.Gradient;
        int d = gradient.Data.Dimension;
        if (_scratch.Length < d)
            _scratch = new float[d * 2];
        gradient.Data.Evaluate(t, _scratch);
        int colors = Math.Min(gradient.ColorCount, d / 4);
        int alphaStart = colors * 4;
        int alphas = Math.Max(0, (d - alphaStart) / 2);
        ReadOnlySpan<float> data = _scratch.AsSpan(0, d);
        paint.StopStart = _list.StopCount;
        int ci = 0, ai = 0;
        while (ci < colors || ai < alphas)
        {
            float colorOffset = ci < colors ? data[ci * 4] : float.MaxValue;
            float alphaOffset = ai < alphas ? data[alphaStart + (ai * 2)] : float.MaxValue;
            float offset = MathF.Min(colorOffset, alphaOffset);
            Vector3 rgb = ColorAt(data, colors, offset);
            float alpha = alphas > 0 ? AlphaAt(data[alphaStart..], alphas, offset) : 1;
            _list.AddStop(Math.Clamp(offset, 0, 1), new Vector4(rgb, alpha));
            if (colorOffset == offset)
                ci++;
            if (alphaOffset == offset)
                ai++;
        }

        paint.StopCount = _list.StopCount - paint.StopStart;
        paint.Color = Vector4.One;
    }

    private static Vector3 ColorAt(ReadOnlySpan<float> data, int count, float offset)
    {
        if (count == 0)
            return Vector3.Zero;
        if (offset <= data[0])
            return new Vector3(data[1], data[2], data[3]);
        for (int i = 1; i < count; i++)
        {
            float o = data[i * 4];
            if (offset <= o)
            {
                float p = data[(i - 1) * 4];
                float f = o > p ? (offset - p) / (o - p) : 1;
                Vector3 a = new(data[((i - 1) * 4) + 1], data[((i - 1) * 4) + 2], data[((i - 1) * 4) + 3]);
                Vector3 b = new(data[(i * 4) + 1], data[(i * 4) + 2], data[(i * 4) + 3]);
                return Vector3.Lerp(a, b, f);
            }
        }

        int last = (count - 1) * 4;
        return new Vector3(data[last + 1], data[last + 2], data[last + 3]);
    }

    private static float AlphaAt(ReadOnlySpan<float> data, int count, float offset)
    {
        if (offset <= data[0])
            return data[1];
        for (int i = 1; i < count; i++)
        {
            float o = data[i * 2];
            if (offset <= o)
            {
                float p = data[(i - 1) * 2];
                float f = o > p ? (offset - p) / (o - p) : 1;
                return data[((i - 1) * 2) + 1] + ((data[(i * 2) + 1] - data[((i - 1) * 2) + 1]) * f);
            }
        }

        return data[((count - 1) * 2) + 1];
    }

    // ---- Text ----

    private void EmitText(CompiledLayer layer, TextModel text, double t)
    {
        if (text.Documents.Length == 0)
            return;
        int index = 0;
        while (index + 1 < text.Documents.Length && text.Times[index + 1] <= t)
            index++;
        TextDocumentModel document = text.Documents[index];
        // A mode "n" mask still supplies its contour to text. Measure the path at the same
        // layer time as the mask, before the glyph outlines reuse the geometry buffer.
        TextPath? path = null;
        if (text.Path is { } options && (uint)options.Mask < layer.Model.Masks.Length)
        {
            _geometry.Clear();
            EvaluatePath(layer.Model.Masks[options.Mask].Path, t);
            TextPath measured = _list.NextTextPath();
            if (measured.Measure(_geometry, options, t))
                path = measured;
        }

        TextGlyphs? glyphs = layer.Glyphs;
        int fontSlot = glyphs?.FontSlots[index] ?? -1;
        if (glyphs is null || !glyphs.HasGlyphs(fontSlot))
        {
            ref DisplayCommand draw = ref _list.Add(DisplayOp.DrawText);
            draw.Text = _list.AddText(new DisplayText { Document = document, Font = glyphs?.Fonts[index], Path = path });
            return;
        }

        // The glyphs' outlines, laid out line by line (lines end at a carriage return), then filled and stroked as one.
        _geometry.Clear();
        _instanceCount = _entryCount = _paintOpCount = _drawableCount = 0;
        int root = NewInstance(-1, Matrix3x2.Identity, 1);
        float scale = document.Size / 100;
        float tracking = document.Tracking / 1000 * document.Size;
        ReadOnlySpan<char> remaining = document.Text;
        Vector2 origin = document.BoxPosition ?? Vector2.Zero;
        float y = document.BoxPosition is { } ? document.Size : 0;
        while (true)
        {
            int end = remaining.IndexOfAny('\r', '\n', '\u0003');
            ReadOnlySpan<char> line = end < 0 ? remaining : remaining[..end];
            float width = 0, firstWidth = 0, lastWidth = 0;
            int count = 0;
            foreach (Rune rune in line.EnumerateRunes())
            {
                lastWidth = glyphs.TryGet(fontSlot, rune, out _, out float w) ? w * scale : 0;
                if (count++ == 0)
                    firstWidth = lastWidth;
                width += lastWidth + tracking;
            }
            float boxWidth = document.BoxSize?.X ?? 0;
            float x = document.Justify switch
            {
                TextJustify.Right or TextJustify.JustifyLastRight => boxWidth - width,
                TextJustify.Center or TextJustify.JustifyLastCenter => (boxWidth - width) / 2,
                _ => 0,
            };
            TextPath.Line layout = default;
            if (path is not null)
            {
                layout = path.Layout(document.Justify, width - tracking, count, firstWidth, lastWidth);
                x = 0;
            }
            int ordinal = 0;
            foreach (Rune rune in line.EnumerateRunes())
            {
                if (glyphs.TryGet(fontSlot, rune, out ShapeNode[] program, out float w))
                {
                    float half = w * scale / 2;
                    Matrix3x2 position = path is null
                        ? Matrix3x2.CreateTranslation(origin + new Vector2(x, y - document.BaselineShift))
                        : Matrix3x2.CreateTranslation(-half, y - document.BaselineShift) * layout.At(ordinal, x + half);
                    Matrix3x2 place = Matrix3x2.CreateScale(scale) * position;
                    int child = NewInstance(root, place, 1);
                    EvaluateItems(program, child, t);
                    x += w * scale;
                }

                x += tracking;
                ordinal++;
            }

            if (end < 0)
                break;

            // A carriage return and a line feed together end one line.
            bool pair = remaining[end] == '\r' && end + 1 < remaining.Length && remaining[end + 1] == '\n';
            remaining = remaining[(end + (pair ? 2 : 1))..];
            y += document.LineHeight;
        }

        // Later commands draw over earlier ones: the stroke goes first unless it is over the fill.
        bool strokeOver = document.StrokeOverFill;
        if (!strokeOver && document.StrokeWidth > 0)
            EmitGlyphPaint(document.StrokeColor, document.StrokeWidth, root);
        EmitGlyphPaint(document.FillColor, 0, root);
        if (strokeOver && document.StrokeWidth > 0)
            EmitGlyphPaint(document.StrokeColor, document.StrokeWidth, root);
    }

    private void EmitGlyphPaint(Vector4? color, float strokeWidth, int root)
    {
        if (color is not { } c)
            return;
        bool stroked = strokeWidth > 0;
        int path = _list.BeginPath(FillRule.NonZero);
        int contours = 0;
        for (int e = 0; e < _entryCount; e++)
        {
            Entry entry = _entries[e];
            if (!entry.Consumed && entry.ContourCount > 0)
                contours += CopyContours(entry.ContourStart, entry.ContourCount, Relative(entry.Instance, root));
        }

        if (contours == 0)
            return;
        ref DisplayCommand command = ref _list.Add(stroked ? DisplayOp.StrokePath : DisplayOp.FillPath);
        command.Path = path;
        command.Paint = _list.AddPaint(new DisplayPaint { Kind = PaintKind.Solid, Color = c, Opacity = 1 });
        if (stroked)
            command.Stroke = _list.AddStroke(new DisplayStroke { Width = strokeWidth, Cap = LineCap.Butt, Join = LineJoin.Miter, MiterLimit = 4, DashStart = _list.DashCount });
    }

    private static void Grow<T>(ref T[] array, int count)
    {
        if (count == array.Length)
            Array.Resize(ref array, array.Length * 2);
    }
}
