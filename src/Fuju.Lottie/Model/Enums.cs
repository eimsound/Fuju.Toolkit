namespace Fuju.Lottie.Model;

/// <summary>A layer's type (<c>ty</c>), by the format's numbers.</summary>
internal enum LayerKind : byte
{
    Precomposition = 0,
    Solid = 1,
    Image = 2,
    Null = 3,
    Shape = 4,
    Text = 5,
    Audio = 6,
    VideoPlaceholder = 7,
    ImageSequence = 8,
    Video = 9,
    ImagePlaceholder = 10,
    Guide = 11,
    Adjustment = 12,
    Camera = 13,
    Light = 14,
    Data = 15,
    Unknown = 255,
}

/// <summary>How a layer or a shape's paint combines with what is beneath it (<c>bm</c>): the CSS blend modes of the same names.</summary>
internal enum BlendMode : byte
{
    Normal = 0,
    Multiply = 1,
    Screen = 2,
    Overlay = 3,
    Darken = 4,
    Lighten = 5,
    ColorDodge = 6,
    ColorBurn = 7,
    HardLight = 8,
    SoftLight = 9,
    Difference = 10,
    Exclusion = 11,
    Hue = 12,
    Saturation = 13,
    Color = 14,
    Luminosity = 15,
    Add = 16,
    HardMix = 17,
}

/// <summary>How a layer is matted by its track matte (<c>tt</c>).</summary>
internal enum MatteMode : byte
{
    None = 0,
    Alpha = 1,
    InvertedAlpha = 2,
    Luma = 3,
    InvertedLuma = 4,
}

/// <summary>How a mask combines with the masks before it (<c>mode</c>).</summary>
internal enum MaskMode : byte
{
    None = 0,
    Add = 1,
    Subtract = 2,
    Intersect = 3,
    Lighten = 4,
    Darken = 5,
    Difference = 6,
}

/// <summary>A stroke's ends (<c>lc</c>).</summary>
internal enum LineCap : byte
{
    Butt = 1,
    Round = 2,
    Square = 3,
}

/// <summary>A stroke's corners (<c>lj</c>).</summary>
internal enum LineJoin : byte
{
    Miter = 1,
    Round = 2,
    Bevel = 3,
}

/// <summary>A gradient's type (<c>t</c>).</summary>
internal enum GradientKind : byte
{
    Linear = 1,
    Radial = 2,
    Conic = 3,
}

/// <summary>How trim paths treats several shapes (<c>m</c>).</summary>
internal enum TrimMode : byte
{
    /// <summary>Each shape is trimmed on its own ("simultaneously", parallel).</summary>
    Simultaneous = 1,

    /// <summary>The shapes are trimmed as one path, one after another ("individually", sequential).</summary>
    Individual = 2,
}

/// <summary>How merge paths combines the shapes before it (<c>mm</c>).</summary>
internal enum MergeMode : byte
{
    Merge = 1,
    Add = 2,
    Subtract = 3,
    Intersect = 4,
    Exclude = 5,
}

/// <summary>How the copies of a repeater stack (<c>m</c>).</summary>
internal enum RepeaterComposite : byte
{
    /// <summary>The first copy on top.</summary>
    Above = 1,

    /// <summary>The last copy on top.</summary>
    Below = 2,
}

/// <summary>Text justification (<c>j</c>).</summary>
internal enum TextJustify : byte
{
    Left = 0,
    Right = 1,
    Center = 2,
    JustifyLastLeft = 3,
    JustifyLastRight = 4,
    JustifyLastCenter = 5,
    JustifyLastFull = 6,
}
