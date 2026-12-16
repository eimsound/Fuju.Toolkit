using Fuju.Lottie.Model;

namespace Fuju.Lottie.Rendering;

/// <summary>What a display command does.</summary>
internal enum DisplayOp : byte
{
    /// <summary>
    /// Opens a layer node: everything up to its <see cref="PopLayer"/> is drawn in its <see cref="DisplayCommand.Transform"/>
    /// (from its coordinates to those of the node around it), composited as one at <see cref="DisplayCommand.Opacity"/> with
    /// <see cref="DisplayCommand.Blend"/>, inside its masks (<see cref="DisplayCommand.MaskStart"/>, <see cref="DisplayCommand.MaskCount"/>,
    /// in its own coordinates, combined in order) and, where <see cref="DisplayCommand.Clips"/>, inside the rectangle from
    /// the origin to <see cref="DisplayCommand.Size"/>.
    /// </summary>
    PushLayer,

    PopLayer,

    /// <summary>Opens a shape group node: a transform and an opacity that applies to the group's content composited as one.</summary>
    PushGroup,

    PopGroup,

    /// <summary>
    /// Opens a track matte: the commands up to <see cref="MatteContent"/> draw the matte (a layer node, or nothing when the
    /// matte layer is not shown at this time), those up to <see cref="PopMatte"/> the content, which shows through the
    /// matte's alpha or luminance as <see cref="DisplayCommand.Matte"/> says.
    /// </summary>
    PushMatte,

    MatteContent,

    PopMatte,

    /// <summary>Fills <see cref="DisplayCommand.Path"/> with <see cref="DisplayCommand.Paint"/>.</summary>
    FillPath,

    /// <summary>Strokes <see cref="DisplayCommand.Path"/> with <see cref="DisplayCommand.Paint"/> and <see cref="DisplayCommand.Stroke"/>.</summary>
    StrokePath,

    /// <summary>Draws image asset <see cref="DisplayCommand.Image"/> into the rectangle from the origin to <see cref="DisplayCommand.Size"/>.</summary>
    DrawImage,

    /// <summary>Draws text <see cref="DisplayCommand.Text"/> with a font of the system's: text whose glyphs the file does not draw.</summary>
    DrawText,
}

/// <summary>One command of a display list. Which fields mean something depends on <see cref="Op"/>.</summary>
internal struct DisplayCommand
{
    public DisplayOp Op;
    public BlendKind Blend;
    public MatteMode Matte;
    public bool Clips;
    public float Opacity;
    public Matrix3x2 Transform;
    public Vector2 Size;
    public int Path;
    public int Paint;
    public int Stroke;
    public int MaskStart;
    public int MaskCount;
    public int Image;
    public int Text;
}

/// <summary>A path: contours of cubic Béziers and the rule that fills them.</summary>
internal struct DisplayPath
{
    public int ContourStart;
    public int ContourCount;
    public FillRule FillRule;
}

/// <summary>A contour: its start point at <see cref="PointStart"/>, then three points (two controls and the end) per segment.</summary>
internal struct DisplayContour
{
    public int PointStart;
    public int SegmentCount;
    public bool Closed;
}

internal enum PaintKind : byte
{
    Solid,
    LinearGradient,
    RadialGradient,
    ConicGradient,
}

/// <summary>
/// A paint, in the coordinates of the path it paints: a colour, a linear gradient from <see cref="Start"/> to
/// <see cref="End"/>, or a radial gradient about <see cref="Start"/> of <see cref="Radius"/> whose focal point is
/// <see cref="Focal"/>. A conic gradient turns clockwise from <see cref="Angle"/> degrees around <see cref="Start"/>.
/// Colours are straight sRGB and <see cref="Opacity"/> multiplies them.
/// </summary>
internal struct DisplayPaint
{
    public PaintKind Kind;
    public Vector4 Color;
    public float Opacity;
    public Vector2 Start;
    public Vector2 End;
    public Vector2 Focal;
    public float Radius;
    public float Angle;
    public int StopStart;
    public int StopCount;
}

/// <summary>A gradient stop: where along the gradient, from 0 to 1, and its straight sRGB colour with alpha.</summary>
internal struct DisplayStop
{
    public float Offset;
    public Vector4 Color;
}

/// <summary>
/// A stroke, in the coordinates of its path: width, ends, corners (a miter limit as SVG's <c>stroke-miterlimit</c>, which
/// lottie-web sets from <c>ml</c>) and dashes: an even number of lengths, dash first, shifted by <see cref="DashOffset"/>
/// as SVG's <c>stroke-dashoffset</c> and canvas's <c>lineDashOffset</c> shift theirs (lottie-web 5.12.2 sets both from the
/// dash entry of type <c>o</c>).
/// </summary>
internal struct DisplayStroke
{
    public float Width;
    public LineCap Cap;
    public LineJoin Join;
    public float MiterLimit;
    public int DashStart;
    public int DashCount;
    public float DashOffset;
}

/// <summary>
/// A layer mask, in its layer's coordinates: a path whose coverage, times <see cref="Opacity"/> and feathered by
/// <see cref="Feather"/> (a blur's size in x and y), combines with the masks before it by <see cref="Mode"/>, as lottie-web
/// 5.12.2's <c>MaskElement</c> (mask.js) composes them: the first mask's coverage is the path's, except that a first
/// subtract or intersect starts from everything (a white rectangle) and takes the path from it; add paints the path over
/// what is there, subtract cuts it out, intersect keeps only what lies inside it. <see cref="Inverted"/> masks use the
/// rest of the plane instead of the path. Lighten and darken keep the larger or the smaller of the mask and the masks before it
/// (a first one is added), as After Effects does (lottie-web draws them as add, and Skottie's <c>Layer.cpp</c> skips them);
/// difference is an exclusive or, as Skottie draws it (lottie-web draws it as add). Mode
/// <c>n</c> masks are not written. The feather is Skottie's, a blur of the mask (lottie-web ignores it).
/// </summary>
internal struct DisplayMask
{
    public MaskMode Mode;
    public bool Inverted;
    public float Opacity;
    public Vector2 Feather;
    public int Path;
}

/// <summary>Text drawn with a font: the document (text and style) and its font's description.</summary>
internal struct DisplayText
{
    public TextDocumentModel Document;
    public FontModel? Font;
    public TextPath? Path;
}

/// <summary>
/// One frame of an animation as a tree of nodes in a flat list of commands: layers and groups with full affine transforms,
/// opacities and blend modes, masks and mattes, and paths of cubic Béziers filled and stroked with paints, all modifiers
/// already applied. It is what a 2D renderer consumes, written again for each frame into arrays that are kept, so that
/// once they have grown a frame allocates nothing.
/// </summary>
internal sealed class DisplayList
{
    private DisplayCommand[] _commands = new DisplayCommand[64];
    private DisplayPath[] _paths = new DisplayPath[32];
    private DisplayContour[] _contours = new DisplayContour[64];
    private Vector2[] _points = new Vector2[512];
    private DisplayPaint[] _paints = new DisplayPaint[32];
    private DisplayStop[] _stops = new DisplayStop[32];
    private DisplayStroke[] _strokes = new DisplayStroke[16];
    private float[] _dashes = new float[16];
    private DisplayMask[] _masks = new DisplayMask[8];
    private DisplayText[] _texts = new DisplayText[4];
    private TextPath?[] _textPaths = new TextPath?[2];
    private int _textPathCount;
    private int _commandCount, _pathCount, _contourCount, _pointCount, _paintCount, _stopCount, _strokeCount, _dashCount, _maskCount, _textCount;

    /// <summary>The frame this list holds.</summary>
    public double Frame { get; set; }

    public ReadOnlySpan<DisplayCommand> Commands => _commands.AsSpan(0, _commandCount);

    public ReadOnlySpan<DisplayPath> Paths => _paths.AsSpan(0, _pathCount);

    public ReadOnlySpan<DisplayContour> Contours => _contours.AsSpan(0, _contourCount);

    public ReadOnlySpan<Vector2> Points => _points.AsSpan(0, _pointCount);

    public ReadOnlySpan<DisplayPaint> Paints => _paints.AsSpan(0, _paintCount);

    public ReadOnlySpan<DisplayStop> Stops => _stops.AsSpan(0, _stopCount);

    public ReadOnlySpan<DisplayStroke> Strokes => _strokes.AsSpan(0, _strokeCount);

    public ReadOnlySpan<float> Dashes => _dashes.AsSpan(0, _dashCount);

    public ReadOnlySpan<DisplayMask> Masks => _masks.AsSpan(0, _maskCount);

    public ReadOnlySpan<DisplayText> Texts => _texts.AsSpan(0, _textCount);

    public void Clear()
    {
        _textPathCount = 0;
        Array.Clear(_texts, 0, _textCount); // Lets go of the documents.
        _commandCount = _pathCount = _contourCount = _pointCount = _paintCount = _stopCount = _strokeCount = _dashCount = _maskCount = _textCount = 0;
    }

    public ref DisplayCommand Add(DisplayOp op)
    {
        Grow(ref _commands, _commandCount);
        ref DisplayCommand command = ref _commands[_commandCount++];
        command = default;
        command.Op = op;
        command.Opacity = 1;
        command.Transform = Matrix3x2.Identity;
        command.Path = command.Paint = command.Stroke = command.Image = command.Text = -1;
        return ref command;
    }

    /// <summary>The number of commands written so far: where the next goes.</summary>
    public int CommandCount => _commandCount;

    /// <summary>Drops the commands written from <paramref name="count"/> on (a node that turned out empty).</summary>
    public void TruncateCommands(int count) => _commandCount = count;

    /// <summary>Starts a path; the contours added until the next path are its own. Returns its index.</summary>
    public int BeginPath(FillRule rule)
    {
        Grow(ref _paths, _pathCount);
        _paths[_pathCount] = new DisplayPath { ContourStart = _contourCount, FillRule = rule };
        return _pathCount++;
    }

    /// <summary>Starts a contour of the current path at <paramref name="start"/>.</summary>
    public void BeginContour(Vector2 start)
    {
        Grow(ref _contours, _contourCount);
        _contours[_contourCount++] = new DisplayContour { PointStart = _pointCount };
        _paths[_pathCount - 1].ContourCount++;
        AddPoint(start);
    }

    public void AddSegment(Vector2 c1, Vector2 c2, Vector2 end)
    {
        AddPoint(c1);
        AddPoint(c2);
        AddPoint(end);
        _contours[_contourCount - 1].SegmentCount++;
    }

    public void EndContour(bool closed) => _contours[_contourCount - 1].Closed = closed;

    private void AddPoint(Vector2 point)
    {
        Grow(ref _points, _pointCount);
        _points[_pointCount++] = point;
    }

    public int AddPaint(in DisplayPaint paint)
    {
        Grow(ref _paints, _paintCount);
        _paints[_paintCount] = paint;
        return _paintCount++;
    }

    public void AddStop(float offset, Vector4 color)
    {
        Grow(ref _stops, _stopCount);
        _stops[_stopCount++] = new DisplayStop { Offset = offset, Color = color };
    }

    public int StopCount => _stopCount;

    public int AddStroke(in DisplayStroke stroke)
    {
        Grow(ref _strokes, _strokeCount);
        _strokes[_strokeCount] = stroke;
        return _strokeCount++;
    }

    public void AddDash(float length)
    {
        Grow(ref _dashes, _dashCount);
        _dashes[_dashCount++] = length;
    }

    public int DashCount => _dashCount;

    public void AddMask(in DisplayMask mask)
    {
        Grow(ref _masks, _maskCount);
        _masks[_maskCount++] = mask;
    }

    public int MaskCount => _maskCount;

    // Each use of a precomposition may have a different time. Keep a separate measured contour
    // for each occurrence until the painter has finished drawing this frame.
    public TextPath NextTextPath()
    {
        Grow(ref _textPaths, _textPathCount);
        return _textPaths[_textPathCount++] ??= new TextPath();
    }

    public int AddText(in DisplayText text)
    {
        Grow(ref _texts, _textCount);
        _texts[_textCount] = text;
        return _textCount++;
    }

    private static void Grow<T>(ref T[] array, int count)
    {
        if (count == array.Length)
            Array.Resize(ref array, array.Length * 2);
    }
}
