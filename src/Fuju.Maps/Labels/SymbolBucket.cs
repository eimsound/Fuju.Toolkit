namespace Fuju.Maps;

/// <summary>The image of one feature, shared by the anchors along a line.</summary>
internal sealed class SymbolIcon(string name, SpriteCell cell, SymbolStyleLayer layer, EvaluationContext context)
{
    public string Name { get; } = name;
    public SpriteCell Cell { get; } = cell;
    public PaintSlot<float> Size { get; } = layer.IconSize.Capture(context);
    public PaintSlot<float> Rotation { get; } = layer.IconRotate.Capture(context);
    public PaintSlot<float> Opacity { get; } = layer.IconOpacity.Capture(context);
    public PaintSlot<Color> Color { get; } = layer.IconColor.Capture(context);
    private readonly int _anchor = layer.IconAnchor.EvaluateFeature(context);
    private readonly float[] _offset = layer.IconOffset.EvaluateFeature(context);
    private readonly int _fit = layer.IconTextFit.EvaluateFeature(context);
    private readonly float[] _padding = layer.IconTextFitPadding.EvaluateFeature(context);

    // Source: maplibre-gl-js v6.22.0 shaping.ts shapeIcon and fitIconToText. An icon fitted to
    // text is centred on that text and stretches only in the directions requested. Padding is in px.
    public Rect Bounds(float size, Rect text)
    {
        float w = Cell.Width * size, h = Cell.Height * size, dx = _offset[0] * size, dy = _offset[1] * size;
        if (_fit == 0 || text.IsEmpty)
            return new Rect(dx - (w * SymbolShaping.HorizontalAlign[_anchor]), dy - (h * SymbolShaping.VerticalAlign[_anchor]), w, h);
        if (_fit is 1 or 3)
        {
            dx += text.X - _padding[3];
            w = text.Width + _padding[3] + _padding[1];
        }
        else
            dx += text.X + ((text.Width - w) / 2);
        if (_fit is 2 or 3)
        {
            dy += text.Y - _padding[0];
            h = text.Height + _padding[0] + _padding[2];
        }
        else
            dy += text.Y + ((text.Height - h) / 2);
        return new Rect(dx, dy, w, h);
    }
}

/// <summary>A symbol of a tile: its anchor in tile units, its text and icon, its priority and its paint.</summary>
internal sealed class SymbolInstance(float x, float y, float angle, ShapedLabel? label, string text, SymbolIcon? icon, int feature, float sortKey,
    PaintSlot<Color> color, PaintSlot<float> opacity, PaintSlot<float> size, PaintSlot<Color> haloColor, PaintSlot<float> haloWidth, PaintSlot<float> haloBlur)
{
    public float X { get; } = x;

    public float Y { get; } = y;

    /// <summary>The direction of the line at the anchor, in radians on the tile (y down); NaN for a label not along a line.</summary>
    public float Angle { get; } = angle;

    public ShapedLabel? Label { get; } = label;

    public SymbolIcon? Icon { get; } = icon;

    public string Text { get; } = text;

    public int Feature { get; } = feature;

    public float SortKey { get; } = sortKey;

    public PaintSlot<Color> Color { get; } = color;

    public PaintSlot<float> Opacity { get; } = opacity;

    public PaintSlot<float> Size { get; } = size;

    public PaintSlot<Color> HaloColor { get; } = haloColor;

    public PaintSlot<float> HaloWidth { get; } = haloWidth;

    public PaintSlot<float> HaloBlur { get; } = haloBlur;
}

/// <summary>
/// The labels one tile offers for a symbol layer, anchored as maplibre-gl-js v6.22.0 src/symbol/symbol_layout.ts
/// addFeature anchors them: a point at each point, a polygon at its pole of inaccessibility, a line at its first point
/// (point placement), or along each line every <c>symbol-spacing</c> pixels (line placement, get_anchors.ts getAnchors) or
/// at its middle (line-center, getCenterAnchor); anchors outside the tile are left to the tile they are in.
/// </summary>
internal sealed class SymbolBucket(SymbolStyleLayer layer, OverscaledTileId tile, VectorTileLayer data, SymbolInstance[] instances)
{
    /// <summary>
    /// The most a line may turn under a label along it, in radians. Fuju cannot set each glyph along a curve (it draws a
    /// run of glyphs on one baseline, turned as a whole), so a label goes only where the line is this straight; MapLibre
    /// bends its glyphs and allows <c>text-max-angle</c> (45 degrees by default) in a window of the label's length.
    /// </summary>
    public const float StraightTolerance = 0.2f; // Ours: about 11 degrees, where a straight label still sits on the line.

    public SymbolStyleLayer Layer { get; } = layer;

    public OverscaledTileId Tile { get; } = tile;

    public VectorTileLayer Data { get; } = data;

    public SymbolInstance[] Instances { get; } = instances;

    public static SymbolBucket? Build(SymbolStyleLayer layer, VectorTileLayer data, int[] features, float[] keys, OverscaledTileId tile,
        EvaluationContext context, TileFeatureAccessor accessor, ISymbolShaper? shaper)
    {
        if (shaper is null && !layer.IconImage.IsSet)
            return null;
        List<SymbolInstance> instances = [];
        double zoom = context.Zoom;
        int placement = layer.Placement.Evaluate(zoom, context);
        float overscaling = 1 << (tile.OverscaledZ - tile.Canonical.Z);

        // symbol_layout.ts performSymbolLayout: tileSize = 512 * overscaling; tilePixelRatio = EXTENT / tileSize.
        float tilePixelRatio = TileClip.Extent / (512f * overscaling);
        float scale = (float)TileClip.Extent / data.Extent;
        List<float> line = [];
        for (int n = 0; n < features.Length; n++)
        {
            int feature = features[n];
            accessor.MoveTo(data, feature);
            context.Feature = accessor;

            // symbol_layout.ts: the layout size is text-size at the tile's zoom + 1.
            context.Zoom = zoom + 1;
            float layoutSize = layer.TextSize.EvaluateFeature(context);
            float iconSize = layer.IconSize.EvaluateFeature(context);
            context.Zoom = zoom;
            string text = SymbolShaping.Transform(layer.TextField.EvaluateFeature(context), layer.TextTransform.EvaluateFeature(context));
            string image = layer.IconImage.EvaluateFeature(context);
            SymbolIcon? icon = image.Length != 0 && iconSize > 0 && context.Style?.Image(image) is { } cell
                ? new SymbolIcon(image, cell, layer, context) : null;
            ShapedLabel? label = null;
            if (text.Length != 0 && layoutSize > 0 && shaper is not null)
            {
                bool alongLine = placement != 0 && layer.TextRotationAlignment.EvaluateFeature(context) != 1;
                float[] offset = layer.TextOffset.EvaluateFeature(context);
                label = SymbolShaping.Shape(shaper, text, layer.TextFont.EvaluateFeature(context), layoutSize,
                    placement == 0 ? layer.TextMaxWidth.EvaluateFeature(context) * layoutSize : float.PositiveInfinity,
                    layer.TextLineHeight.EvaluateFeature(context), layer.TextLetterSpacing.EvaluateFeature(context),
                    alongLine ? 2 : layer.TextJustify.EvaluateFeature(context),
                    alongLine ? 0 : layer.TextAnchor.EvaluateFeature(context), offset[0], offset[1]);
            }
            if (label is null && icon is null)
                continue;

            PaintSlot<Color> color = layer.TextColor.Capture(context);
            PaintSlot<float> opacity = layer.TextOpacity.Capture(context);
            PaintSlot<float> size = layer.TextSize.Capture(context);
            PaintSlot<Color> haloColor = layer.TextHaloColor.Capture(context);
            PaintSlot<float> haloWidth = layer.TextHaloWidth.Capture(context);
            PaintSlot<float> haloBlur = layer.TextHaloBlur.Capture(context);
            void Add(float x, float y, float angle)
            {
                if (x < 0 || x >= TileClip.Extent || y < 0 || y >= TileClip.Extent)
                    return; // symbol_layout.ts addSymbolAtAnchor: isOutsideTile.
                instances.Add(new SymbolInstance(x, y, angle, label, text, icon, feature, keys[n], color, opacity, size, haloColor, haloWidth, haloBlur));
            }

            GeometryType type = data.GetGeometryType(feature);
            (int first, int count) = data.GetParts(feature);
            if (placement != 0 && type != GeometryType.Point)
            {
                float width = Math.Max(label?.Width ?? 0, (icon?.Cell.Width ?? 0) * iconSize);
                if (label is null)
                    layoutSize = icon!.Cell.Height * iconSize;
                float spacing = layer.Spacing.EvaluateFeature(context) * tilePixelRatio;
                float maxAngle = layer.TextMaxAngle.EvaluateFeature(context) / 180f * MathF.PI;
                for (int p = first; p < first + count; p++)
                {
                    Load(data.GetPart(p), scale, line, type == GeometryType.Polygon);
                    if (placement == 1)
                    {
                        foreach ((float x, float y, float angle) in LineAnchors.GetAnchors(line, spacing, maxAngle, width, layoutSize, tilePixelRatio, overscaling))
                            Add(x, y, angle);
                    }
                    else if (LineAnchors.GetCenterAnchor(line, maxAngle, width, layoutSize, tilePixelRatio) is { } c)
                    {
                        Add(c.X, c.Y, c.Angle);
                    }
                }
            }
            else if (type == GeometryType.Polygon)
            {
                // A polygon's exterior ring and its holes, one polygon at a time (classifyRings).
                int p = first;
                while (p < first + count)
                {
                    List<float[]> rings = [];
                    do
                    {
                        Load(data.GetPart(p), scale, line, false);
                        rings.Add(line.ToArray());
                        p++;
                    }
                    while (p < first + count && !data.StartsPolygon(p));
                    (float x, float y) = Polylabel.Find(rings, 16); // symbol_layout.ts: "16 here represents 2 pixels".
                    Add(x, y, float.NaN);
                }
            }
            else
            {
                for (int p = first; p < first + count; p++)
                {
                    ReadOnlySpan<int> points = data.GetPart(p);
                    if (type == GeometryType.Point)
                    {
                        for (int i = 0; i + 1 < points.Length; i += 2)
                            Add(points[i] * scale, points[i + 1] * scale, float.NaN);
                    }
                    else if (points.Length >= 2)
                    {
                        Add(points[0] * scale, points[1] * scale, float.NaN); // A line's first point (mapbox-gl-js#3808).
                    }
                }
            }
        }

        context.Feature = null;
        return instances.Count == 0 ? null : new SymbolBucket(layer, tile, data, instances.ToArray());
    }

    private static void Load(ReadOnlySpan<int> part, float scale, List<float> output, bool close)
    {
        output.Clear();
        for (int i = 0; i < part.Length; i++)
            output.Add(part[i] * scale);
        if (close && part.Length >= 2)
        {
            output.Add(part[0] * scale);
            output.Add(part[1] * scale);
        }
    }
}

/// <summary>Anchors along lines: maplibre-gl-js v6.22.0 src/symbol/get_anchors.ts and check_max_angle.ts.</summary>
internal static class LineAnchors
{
    private const float GlyphSize = 24; // get_anchors.ts: glyphSize, in the units shaping.ts measures at ONE_EM = 24.

    /// <summary>get_anchors.ts getAnchors: anchors every <paramref name="spacing"/> along a line, where the label fits and the line is straight enough.</summary>
    /// <param name="line">x, y pairs in tile units.</param>
    /// <param name="spacing">symbol-spacing in tile units.</param>
    /// <param name="maxAngle">text-max-angle in radians.</param>
    /// <param name="labelWidth">The label's width in pixels at <paramref name="layoutSize"/>.</param>
    /// <param name="layoutSize">The text-size the label was shaped at.</param>
    /// <param name="tilePixelRatio">Tile units per pixel at the tile's zoom.</param>
    /// <param name="overscaling">How many times the tile is overzoomed.</param>
    public static List<(float X, float Y, float Angle)> GetAnchors(List<float> line, float spacing, float maxAngle, float labelWidth,
        float layoutSize, float tilePixelRatio, float overscaling)
    {
        // getAnchors: in glyph units the label is labelWidth * 24 / size, boxScale = tilePixelRatio * size / 24.
        float boxScale = tilePixelRatio * layoutSize / GlyphSize;
        float shapedLabelLength = labelWidth * GlyphSize / layoutSize;
        float labelLength = shapedLabelLength * boxScale;
        float angleWindowSize = 3f / 5f * GlyphSize * boxScale;
        float x0 = line[0], y0 = line[1];
        bool continued = x0 == 0 || x0 == TileClip.Extent || y0 == 0 || y0 == TileClip.Extent;
        if (spacing - labelLength < spacing / 4)
            spacing = labelLength + (spacing / 4);
        float fixedExtraOffset = GlyphSize * 2;
        float offset = !continued
            ? ((shapedLabelLength / 2) + fixedExtraOffset) * boxScale * overscaling % spacing
            : spacing / 2 * overscaling % spacing;
        return Resample(line, offset, spacing, angleWindowSize, maxAngle, labelLength, continued, false);
    }

    public static (float X, float Y, float Angle)? GetCenterAnchor(List<float> line, float maxAngle, float labelWidth, float layoutSize, float tilePixelRatio)
    {
        float boxScale = tilePixelRatio * layoutSize / GlyphSize;
        float labelLength = labelWidth * GlyphSize / layoutSize * boxScale;
        float angleWindowSize = 3f / 5f * GlyphSize * boxScale;
        int n = line.Count / 2;
        float center = Length(line) / 2, previous = 0;
        for (int i = 0; i < n - 1; i++)
        {
            float ax = line[i * 2], ay = line[(i * 2) + 1], bx = line[(i * 2) + 2], by = line[(i * 2) + 3];
            float d = Distance(ax, ay, bx, by);
            if (previous + d > center)
            {
                float t = (center - previous) / d;
                float x = MathF.Round(ax + ((bx - ax) * t)), y = MathF.Round(ay + ((by - ay) * t));
                float angle = MathF.Atan2(by - ay, bx - ax); // b.angleTo(a): Point.angleTo(p) is atan2(this.y - p.y, this.x - p.x).
                return Passes(line, x, y, i, labelLength, angleWindowSize, maxAngle) ? (x, y, angle) : null;
            }

            previous += d;
        }

        return null;
    }

    private static List<(float, float, float)> Resample(List<float> line, float offset, float spacing, float angleWindowSize,
        float maxAngle, float labelLength, bool continued, bool placeAtMiddle)
    {
        float half = labelLength / 2, lineLength = Length(line), distance = 0, marked = offset - spacing;
        List<(float, float, float)> anchors = [];
        int n = line.Count / 2;
        for (int i = 0; i < n - 1; i++)
        {
            float ax = line[i * 2], ay = line[(i * 2) + 1], bx = line[(i * 2) + 2], by = line[(i * 2) + 3];
            float segment = Distance(ax, ay, bx, by);
            float angle = MathF.Atan2(by - ay, bx - ax); // b.angleTo(a).
            while (marked + spacing < distance + segment)
            {
                marked += spacing;
                float t = (marked - distance) / segment;
                float x = ax + ((bx - ax) * t), y = ay + ((by - ay) * t);
                if (x >= 0 && x < TileClip.Extent && y >= 0 && y < TileClip.Extent && marked - half >= 0 && marked + half <= lineLength)
                {
                    x = MathF.Round(x);
                    y = MathF.Round(y);
                    if (Passes(line, x, y, i, labelLength, angleWindowSize, maxAngle))
                        anchors.Add((x, y, angle));
                }
            }

            distance += segment;
        }

        if (!placeAtMiddle && anchors.Count == 0 && !continued)
            anchors = Resample(line, distance / 2, spacing, angleWindowSize, maxAngle, labelLength, continued, true);
        return anchors;
    }

    /// <summary>
    /// check_max_angle.ts checkMaxAngle, with the angle the tighter of <paramref name="maxAngle"/> and
    /// <see cref="SymbolBucket.StraightTolerance"/> over the whole label, as a straight label needs.
    /// </summary>
    private static bool Passes(List<float> line, float x, float y, int segment, float labelLength, float windowSize, float maxAngle)
    {
        if (labelLength == 0)
            return true;
        maxAngle = MathF.Min(maxAngle, SymbolBucket.StraightTolerance);
        windowSize = MathF.Max(windowSize, labelLength);
        int n = line.Count / 2;
        float px = x, py = y;
        int index = segment + 1;
        float anchorDistance = 0;
        while (anchorDistance > -labelLength / 2)
        {
            index--;
            if (index < 0)
                return false;
            anchorDistance -= Distance(line[index * 2], line[(index * 2) + 1], px, py);
            px = line[index * 2];
            py = line[(index * 2) + 1];
        }

        anchorDistance += Distance(line[index * 2], line[(index * 2) + 1], line[(index * 2) + 2], line[(index * 2) + 3]);
        index++;
        Queue<(float Distance, float Delta)> recent = new();
        float recentDelta = 0;
        while (anchorDistance < labelLength / 2)
        {
            if (index + 1 >= n)
                return false;
            float prevX = line[(index - 1) * 2], prevY = line[((index - 1) * 2) + 1];
            float curX = line[index * 2], curY = line[(index * 2) + 1];
            float nextX = line[(index + 1) * 2], nextY = line[((index + 1) * 2) + 1];
            float delta = MathF.Atan2(prevY - curY, prevX - curX) - MathF.Atan2(curY - nextY, curX - nextX);
            delta = MathF.Abs(((delta + (3 * MathF.PI)) % (MathF.PI * 2)) - MathF.PI);
            recent.Enqueue((anchorDistance, delta));
            recentDelta += delta;
            while (anchorDistance - recent.Peek().Distance > windowSize)
                recentDelta -= recent.Dequeue().Delta;
            if (recentDelta > maxAngle)
                return false;
            index++;
            anchorDistance += Distance(curX, curY, nextX, nextY);
        }

        return true;
    }

    private static float Length(List<float> line)
    {
        float length = 0;
        for (int i = 0; i + 3 < line.Count; i += 2)
            length += Distance(line[i], line[i + 1], line[i + 2], line[i + 3]);
        return length;
    }

    private static float Distance(float ax, float ay, float bx, float by) => MathF.Sqrt(((bx - ax) * (bx - ax)) + ((by - ay) * (by - ay)));
}

/// <summary>The pole of inaccessibility of a polygon: maplibre-gl-js v6.22.0 src/util/find_pole_of_inaccessibility.ts.</summary>
internal static class Polylabel
{
    private readonly struct Cell(float x, float y, float h, float d)
    {
        public float X { get; } = x;

        public float Y { get; } = y;

        public float H { get; } = h;

        public float D { get; } = d;

        public float Max => D + (H * MathF.Sqrt(2));
    }

    public static (float X, float Y) Find(List<float[]> rings, float precision)
    {
        float[] outer = rings[0];
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        for (int i = 0; i + 1 < outer.Length; i += 2)
        {
            minX = MathF.Min(minX, outer[i]);
            minY = MathF.Min(minY, outer[i + 1]);
            maxX = MathF.Max(maxX, outer[i]);
            maxY = MathF.Max(maxY, outer[i + 1]);
        }

        float cellSize = MathF.Min(maxX - minX, maxY - minY);
        if (cellSize == 0 || outer.Length < 6)
            return (minX, minY);
        float h = cellSize / 2;
        PriorityQueue<Cell, float> queue = new();
        for (float x = minX; x < maxX; x += cellSize)
        {
            for (float y = minY; y < maxY; y += cellSize)
                Push(queue, Make(x + h, y + h, h, rings));
        }

        Cell centroid = Centroid(rings);
        Cell best = centroid;
        while (queue.Count > 0)
        {
            Cell cell = queue.Dequeue();
            if (cell.D > best.D || best.D == 0)
                best = cell;
            if (cell.Max - best.D <= precision)
                continue;
            h = cell.H / 2;
            Push(queue, Make(cell.X - h, cell.Y - h, h, rings));
            Push(queue, Make(cell.X + h, cell.Y - h, h, rings));
            Push(queue, Make(cell.X - h, cell.Y + h, h, rings));
            Push(queue, Make(cell.X + h, cell.Y + h, h, rings));
        }

        if (centroid.D > 0 && best.D - centroid.D <= precision)
            return (centroid.X, centroid.Y);
        return (best.X, best.Y);
    }

    private static void Push(PriorityQueue<Cell, float> queue, Cell cell) => queue.Enqueue(cell, -cell.Max); // compareMax: largest first.

    private static Cell Make(float x, float y, float h, List<float[]> rings) => new(x, y, h, Distance(x, y, rings));

    private static Cell Centroid(List<float[]> rings)
    {
        float[] points = rings[0];
        double area = 0, x = 0, y = 0;
        int n = points.Length / 2;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            double ax = points[i * 2], ay = points[(i * 2) + 1], bx = points[j * 2], by = points[(j * 2) + 1];
            double f = (ax * by) - (bx * ay);
            x += (ax + bx) * f;
            y += (ay + by) * f;
            area += f * 3;
        }

        return Make((float)(x / area), (float)(y / area), 0, rings);
    }

    private static float Distance(float px, float py, List<float[]> rings)
    {
        bool inside = false;
        float min = float.PositiveInfinity;
        foreach (float[] ring in rings)
        {
            int n = ring.Length / 2;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                float ax = ring[i * 2], ay = ring[(i * 2) + 1], bx = ring[j * 2], by = ring[(j * 2) + 1];
                if ((ay > py) != (by > py) && px < ((bx - ax) * (py - ay) / (by - ay)) + ax)
                    inside = !inside;
                min = MathF.Min(min, SegmentDistanceSquared(px, py, ax, ay, bx, by));
            }
        }

        return (inside ? 1 : -1) * MathF.Sqrt(min);
    }

    private static float SegmentDistanceSquared(float px, float py, float ax, float ay, float bx, float by)
    {
        float x = ax, y = ay, dx = bx - x, dy = by - y;
        if (dx != 0 || dy != 0)
        {
            float t = (((px - x) * dx) + ((py - y) * dy)) / ((dx * dx) + (dy * dy));
            if (t > 1)
            {
                x = bx;
                y = by;
            }
            else if (t > 0)
            {
                x += dx * t;
                y += dy * t;
            }
        }

        dx = px - x;
        dy = py - y;
        return (dx * dx) + (dy * dy);
    }
}
