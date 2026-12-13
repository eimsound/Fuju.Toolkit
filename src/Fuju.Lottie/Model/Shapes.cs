using Fuju.Lottie.Animation;

namespace Fuju.Lottie.Model;

/// <summary>An element of a shape layer's contents or a group's (<c>ty</c>).</summary>
internal abstract class ShapeItem
{
    public string Name { get; init; } = "";

    /// <summary>Hidden (<c>hd</c>): it takes no part in drawing or modifying.</summary>
    public bool Hidden { get; init; }
}

/// <summary>A group (<c>gr</c>): its items in its own transform.</summary>
internal sealed class GroupShape : ShapeItem
{
    public ShapeItem[] Items { get; init; } = [];
    public TransformModel? Transform { get; init; }
}

/// <summary>A group's transform (<c>tr</c>), which the parser moves onto its group.</summary>
internal sealed class TransformShape : ShapeItem
{
    public TransformModel Transform { get; init; } = TransformModel.Identity;
}

/// <summary>A shape that makes a path.</summary>
internal abstract class GeometryShape : ShapeItem
{
    /// <summary>Drawn the other way round (<c>d</c> = 3).</summary>
    public bool Reversed { get; init; }
}

/// <summary>A rectangle (<c>rc</c>): centre, size and corner radius.</summary>
internal sealed class RectangleShape : GeometryShape
{
    public AnimatedProperty Position { get; init; } = null!;
    public AnimatedProperty Size { get; init; } = null!;
    public AnimatedProperty? Roundness { get; init; }
}

/// <summary>An ellipse (<c>el</c>): centre and size.</summary>
internal sealed class EllipseShape : GeometryShape
{
    public AnimatedProperty Position { get; init; } = null!;
    public AnimatedProperty Size { get; init; } = null!;
}

/// <summary>A star or a polygon (<c>sr</c>).</summary>
internal sealed class PolystarShape : GeometryShape
{
    public bool IsStar { get; init; } = true;
    public AnimatedProperty Position { get; init; } = null!;
    public AnimatedProperty Points { get; init; } = null!;
    public AnimatedProperty? Rotation { get; init; }
    public AnimatedProperty OuterRadius { get; init; } = null!;
    public AnimatedProperty? OuterRoundness { get; init; }
    public AnimatedProperty? InnerRadius { get; init; }
    public AnimatedProperty? InnerRoundness { get; init; }
}

/// <summary>A Bézier path (<c>sh</c>).</summary>
internal sealed class PathShape : GeometryShape
{
    public ShapePath Path { get; init; } = ShapePath.Empty;
}

/// <summary>A paint: a fill or stroke, plain or with a gradient.</summary>
internal abstract class PaintShape : ShapeItem
{
    public AnimatedProperty? Opacity { get; init; }
    public BlendMode BlendMode { get; init; }
}

/// <summary>What a stroke adds to a paint.</summary>
internal sealed class StrokeStyle
{
    public AnimatedProperty Width { get; init; } = null!;
    public LineCap Cap { get; init; } = LineCap.Round;
    public LineJoin Join { get; init; } = LineJoin.Round;
    public AnimatedProperty? MiterLimit { get; init; }
    public DashModel[] Dashes { get; init; } = [];
}

/// <summary>An entry of a stroke's dashes: a dash (<c>d</c>), a gap (<c>g</c>) or the offset (<c>o</c>).</summary>
internal sealed class DashModel
{
    public char Kind { get; init; }
    public AnimatedProperty Value { get; init; } = null!;
}

/// <summary>A fill with one colour (<c>fl</c>).</summary>
internal sealed class FillShape : PaintShape
{
    public AnimatedProperty Color { get; init; } = null!;
    public FillRule FillRule { get; init; } = FillRule.NonZero;
}

/// <summary>A stroke with one colour (<c>st</c>).</summary>
internal sealed class StrokeShape : PaintShape
{
    public AnimatedProperty Color { get; init; } = null!;
    public StrokeStyle Stroke { get; init; } = null!;
}

/// <summary>A gradient fill (<c>gf</c>) or stroke (<c>gs</c>, with <see cref="Stroke"/>).</summary>
internal sealed class GradientShape : PaintShape
{
    public GradientKind Kind { get; init; } = GradientKind.Linear;
    public GradientModel Gradient { get; init; } = null!;
    public AnimatedProperty Start { get; init; } = null!;
    public AnimatedProperty End { get; init; } = null!;

    /// <summary>A radial gradient's highlight length (<c>h</c>), in percent of the radius.</summary>
    public AnimatedProperty? HighlightLength { get; init; }

    /// <summary>A radial gradient's highlight angle (<c>a</c>), in degrees.</summary>
    public AnimatedProperty? HighlightAngle { get; init; }

    public FillRule FillRule { get; init; } = FillRule.NonZero;

    /// <summary>Set for a gradient stroke.</summary>
    public StrokeStyle? Stroke { get; init; }
}

/// <summary>A paint that paints nothing (<c>no</c>).</summary>
internal sealed class NoStyleShape : PaintShape;

/// <summary>A modifier: it changes the paths of the shapes before it in its scope.</summary>
internal abstract class ModifierShape : ShapeItem;

/// <summary>Trim paths (<c>tm</c>): start and end in percent, offset in degrees.</summary>
internal sealed class TrimShape : ModifierShape
{
    public AnimatedProperty Start { get; init; } = null!;
    public AnimatedProperty End { get; init; } = null!;
    public AnimatedProperty? Offset { get; init; }
    public TrimMode Mode { get; init; } = TrimMode.Simultaneous;
}

/// <summary>Rounded corners (<c>rd</c>).</summary>
internal sealed class RoundCornersShape : ModifierShape
{
    public AnimatedProperty Radius { get; init; } = null!;
}

/// <summary>Merge paths (<c>mm</c>).</summary>
internal sealed class MergeShape : ModifierShape
{
    public MergeMode Mode { get; init; } = MergeMode.Merge;
}

/// <summary>Offset path (<c>op</c>).</summary>
internal sealed class OffsetPathShape : ModifierShape
{
    public AnimatedProperty Amount { get; init; } = null!;
    public LineJoin Join { get; init; } = LineJoin.Miter;
    public AnimatedProperty? MiterLimit { get; init; }
}

/// <summary>Pucker and bloat (<c>pb</c>), in percent.</summary>
internal sealed class PuckerBloatShape : ModifierShape
{
    public AnimatedProperty Amount { get; init; } = null!;
}

/// <summary>Twist (<c>tw</c>): an angle in degrees about a centre.</summary>
internal sealed class TwistShape : ModifierShape
{
    public AnimatedProperty Angle { get; init; } = null!;
    public AnimatedProperty? Center { get; init; }
}

/// <summary>Zig zag (<c>zz</c>): amplitude (<c>s</c>), ridges per segment (<c>r</c>) and corner or smooth points (<c>pt</c>).</summary>
internal sealed class ZigZagShape : ModifierShape
{
    public AnimatedProperty Amplitude { get; init; } = null!;
    public AnimatedProperty Frequency { get; init; } = null!;
    public AnimatedProperty? PointType { get; init; }
}

/// <summary>
/// A repeater (<c>rp</c>): copies of what comes before it in its group, each transformed once more than the last, with
/// an opacity from <see cref="TransformModel.StartOpacity"/> to <see cref="TransformModel.EndOpacity"/>.
/// </summary>
internal sealed class RepeaterShape : ShapeItem
{
    public AnimatedProperty Copies { get; init; } = null!;
    public AnimatedProperty? Offset { get; init; }
    public RepeaterComposite Composite { get; init; } = RepeaterComposite.Above;
    public TransformModel Transform { get; init; } = TransformModel.Identity;
}
