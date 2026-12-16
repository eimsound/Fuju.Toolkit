using Fuju.Lottie.Animation;

namespace Fuju.Lottie.Model;

// The parsed animation, immutable: what the file says, in the format's terms and units (degrees, percentages, frames),
// with defaults filled in. The evaluator turns it into a display list per frame.

/// <summary>A composition: the animation itself, or a precomposition asset's layers.</summary>
internal sealed class CompositionModel
{
    public string Version { get; init; } = "";
    public string Name { get; init; } = "";
    public double FrameRate { get; init; }
    public double InPoint { get; init; }
    public double OutPoint { get; init; }
    public float Width { get; init; }
    public float Height { get; init; }
    public LayerModel[] Layers { get; init; } = [];
    public PrecompositionAsset[] Precompositions { get; init; } = [];
    public ImageAssetModel[] Images { get; init; } = [];
    public FontModel[] Fonts { get; init; } = [];
    public GlyphModel[] Glyphs { get; init; } = [];
    public MarkerModel[] Markers { get; init; } = [];

    /// <summary>What the file uses that is not played, each named once.</summary>
    public string[] Unsupported { get; init; } = [];

    /// <summary>How many properties carry an expression, whose static value is played instead.</summary>
    public int ExpressionCount { get; init; }
}

/// <summary>A precomposition asset: layers that a precomposition layer shows.</summary>
internal sealed class PrecompositionAsset
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public double? FrameRate { get; init; }
    public LayerModel[] Layers { get; init; } = [];
}

/// <summary>An image asset: embedded as a data URL, or a file the application resolves.</summary>
internal sealed class ImageAssetModel
{
    public string Id { get; init; } = "";
    public float Width { get; init; }
    public float Height { get; init; }
    public string Directory { get; init; } = "";
    public string FileName { get; init; } = "";

    /// <summary>The decoded bytes of an embedded image; null for an external one.</summary>
    public byte[]? Data { get; init; }

    /// <summary>The media type of an embedded image (<c>image/png</c>).</summary>
    public string? MediaType { get; init; }
}

/// <summary>A font of the composition (<c>fonts.list</c>).</summary>
internal sealed class FontModel
{
    public string Name { get; init; } = "";
    public string Family { get; init; } = "";
    public string Style { get; init; } = "";
    public float Ascent { get; init; }
    public string? Path { get; init; }
    public int Origin { get; init; }
}

/// <summary>A glyph drawn with shapes (<c>chars</c>), at a size of 100.</summary>
internal sealed class GlyphModel
{
    public string Character { get; init; } = "";
    public string Family { get; init; } = "";
    public string Style { get; init; } = "";
    public float Size { get; init; }
    public float Width { get; init; }
    public ShapeItem[] Shapes { get; init; } = [];

    /// <summary>The glyph is a precomposition rather than shapes (not played).</summary>
    public bool IsPrecomposition { get; init; }
}

/// <summary>A named time of the composition.</summary>
internal sealed class MarkerModel
{
    public string Name { get; init; } = "";
    public double Time { get; init; }
    public double Duration { get; init; }
}

/// <summary>A layer.</summary>
internal sealed class LayerModel
{
    public LayerKind Kind { get; init; }
    public string Name { get; init; } = "";

    /// <summary>The layer's index (<c>ind</c>), which parents and track mattes refer to; null if absent.</summary>
    public int? Index { get; init; }

    public int? Parent { get; init; }
    public double InPoint { get; init; }
    public double OutPoint { get; init; }
    public double StartTime { get; init; }
    public double TimeStretch { get; init; } = 1;
    public TransformModel Transform { get; init; } = TransformModel.Identity;
    public bool AutoOrient { get; init; }
    public BlendKind BlendMode { get; init; }
    public bool Hidden { get; init; }
    public MaskModel[] Masks { get; init; } = [];
    public MatteMode MatteMode { get; init; }

    /// <summary>The <c>ind</c> of the layer that is this layer's matte (<c>tp</c>); null for the layer above it.</summary>
    public int? MatteParent { get; init; }

    /// <summary>Whether this layer is a track matte for another (<c>td</c>), and so is not drawn itself.</summary>
    public bool IsMatte { get; init; }

    /// <summary>A precomposition or image layer's asset (<c>refId</c>).</summary>
    public string? ReferenceId { get; init; }

    /// <summary>A precomposition layer's size (<c>w</c>, <c>h</c>), or a solid's (<c>sw</c>, <c>sh</c>).</summary>
    public float Width { get; init; }

    public float Height { get; init; }

    /// <summary>A precomposition layer's time remap (<c>tm</c>), in seconds of the precomposition.</summary>
    public AnimatedProperty? TimeRemap { get; init; }

    /// <summary>A solid's colour, straight RGB with alpha 1.</summary>
    public Vector4 SolidColor { get; init; }

    public ShapeItem[] Shapes { get; init; } = [];
    public TextModel? Text { get; init; }
}

/// <summary>A layer's or a group's transform. Position is either one property or split into <c>x</c> and <c>y</c>.</summary>
internal sealed class TransformModel
{
    public static readonly TransformModel Identity = new();

    public AnimatedProperty? Anchor { get; init; }
    public AnimatedProperty? Position { get; init; }
    public AnimatedProperty? PositionX { get; init; }
    public AnimatedProperty? PositionY { get; init; }
    public AnimatedProperty? Scale { get; init; }
    public AnimatedProperty? Rotation { get; init; }
    public AnimatedProperty? Opacity { get; init; }
    public AnimatedProperty? Skew { get; init; }
    public AnimatedProperty? SkewAxis { get; init; }

    /// <summary>A repeater's opacity for its first copy (<c>so</c>), in percent.</summary>
    public AnimatedProperty? StartOpacity { get; init; }

    /// <summary>A repeater's opacity for its last copy (<c>eo</c>), in percent.</summary>
    public AnimatedProperty? EndOpacity { get; init; }
}

/// <summary>A layer mask.</summary>
internal sealed class MaskModel
{
    public string Name { get; init; } = "";
    public MaskMode Mode { get; init; } = MaskMode.Add;
    public bool Inverted { get; init; }
    public ShapePath Path { get; init; } = ShapePath.Empty;
    public AnimatedProperty? Opacity { get; init; }
    public AnimatedProperty? Expansion { get; init; }
    public AnimatedProperty? Feather { get; init; }
}

/// <summary>
/// An animatable Bézier path: each vertex as six floats (the vertex, then its in and out tangents relative to it), all
/// keyframes padded to one vertex count, and whether it is closed.
/// </summary>
internal sealed class ShapePath
{
    public static readonly ShapePath Empty = new() { Data = new AnimatedProperty([]) };

    public bool Closed { get; init; }
    public int VertexCount { get; init; }
    public AnimatedProperty Data { get; init; } = null!;
}

/// <summary>An animatable gradient: <see cref="ColorCount"/> colour stops of four floats, then opacity stops of two.</summary>
internal sealed class GradientModel
{
    public int ColorCount { get; init; }
    public AnimatedProperty Data { get; init; } = null!;
}

/// <summary>A text layer's data.</summary>
internal sealed class TextModel
{
    /// <summary>The documents, in time order; each holds until the next.</summary>
    public TextDocumentModel[] Documents { get; init; } = [];

    public double[] Times { get; init; } = [];

    /// <summary>Whether the layer animates its characters with text animators (<c>a</c>), which are not played.</summary>
    public bool HasAnimators { get; init; }

    /// <summary>How to place this layer's text on one of its masks.</summary>
    public TextPathModel? Path { get; init; }
}

/// <summary>Bodymovin text path options (<c>t.p</c>). The mask index is zero based.</summary>
internal sealed class TextPathModel
{
    public int Mask { get; init; }
    public AnimatedProperty? FirstMargin { get; init; }
    public AnimatedProperty? LastMargin { get; init; }
    public AnimatedProperty? Reverse { get; init; }
    public AnimatedProperty? Perpendicular { get; init; }
    public AnimatedProperty? ForceAlignment { get; init; }
}

/// <summary>What a text layer shows at a time: the text and its style.</summary>
internal sealed class TextDocumentModel
{
    public string Text { get; init; } = "";
    public string Font { get; init; } = "";
    public float Size { get; init; }
    public TextJustify Justify { get; init; }
    public float Tracking { get; init; }
    public float LineHeight { get; init; }
    public float BaselineShift { get; init; }
    public Vector4? FillColor { get; init; }
    public Vector4? StrokeColor { get; init; }
    public float StrokeWidth { get; init; }
    public bool StrokeOverFill { get; init; }
    public Vector2? BoxPosition { get; init; }
    public Vector2? BoxSize { get; init; }
}
