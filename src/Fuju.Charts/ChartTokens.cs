using Fuju.Fluent;

namespace Fuju.Charts;

/// <summary>
/// The colours charts draw with. The series colours are a categorical palette of eight hues in a fixed order, each with
/// its own step for light and for dark themes, checked for colour-blind separation and contrast against Fluent's card and
/// layer surfaces; a series keeps its slot whatever else is shown or hidden. Text is drawn in Fluent's text colours,
/// never in a series colour. Set a token in a theme (<c>Theme.Light.With(b =&gt; b.Set(ChartTokens.Series1, ...))</c>)
/// to restyle every chart.
/// </summary>
/// <remarks>
/// <para>
/// The palette passes the data-visualisation method's checks against the surfaces a chart is drawn on (Fluent's card and
/// layer backgrounds: <c>#FFFFFF</c>, <c>#F9F9F9</c> and <c>#F3F3F3</c> light, <c>#2C2C2C</c>, <c>#202020</c> and
/// <c>#1C1C1C</c> dark): adjacent slots stay apart under protanopia and deuteranopia, and for full colour vision. In light
/// themes slots 2 to 5 are under 3:1 against the surface, so every chart carries a table view of its values.
/// </para>
/// <para>
/// In high contrast a hue cannot carry a series: the slots take the system's colours in turn (Highlight, WindowText,
/// GrayText, Hotlight, then again from Highlight), so the slots from the fifth on repeat the colours of the first four.
/// Bars, blocks and area washes of those slots are filled with a pattern of their own in the colour, inside an outline, and
/// so are the legend and tooltip keys of bars and blocks. Lines and points keep their series apart by a marker shape per slot, on the marks and on their legend and
/// tooltip keys, and by the names at line ends.
/// </para>
/// </remarks>
public static class ChartTokens
{
    // Source for every palette colour below: the data-visualisation method's reference palette (palette.md),
    // categorical slots 1-8 with their light and dark steps, the sequential blue ramp, the diverging pair and the status
    // palette.

    /// <summary>Series slot 1, blue: <c>#257DE0</c> light, <c>#338CED</c> dark, Highlight in high contrast.</summary>
    public static readonly ColorToken Series1 = ColorToken.Define(Color.Hex(0x257DE0), Color.Hex(0x338CED), HighContrastRole.Highlight); // Source: palette.md, slot 1.

    /// <summary>Series slot 2, orange: <c>#F47230</c> light, <c>#E76624</c> dark, WindowText in high contrast.</summary>
    public static readonly ColorToken Series2 = ColorToken.Define(Color.Hex(0xF47230), Color.Hex(0xE76624), HighContrastRole.WindowText); // Source: palette.md, slot 2.

    /// <summary>Series slot 3, aqua: <c>#00B894</c> light, <c>#00A888</c> dark, GrayText in high contrast.</summary>
    public static readonly ColorToken Series3 = ColorToken.Define(Color.Hex(0x00B894), Color.Hex(0x00A888), HighContrastRole.GrayText); // Source: palette.md, slot 3.

    /// <summary>Series slot 4, yellow: <c>#F2A600</c> light, <c>#D28E05</c> dark, Hotlight in high contrast.</summary>
    public static readonly ColorToken Series4 = ColorToken.Define(Color.Hex(0xF2A600), Color.Hex(0xD28E05), HighContrastRole.Hotlight); // Source: palette.md, slot 4.

    /// <summary>Series slot 5, magenta: <c>#EE7FAC</c> light, <c>#E24D8B</c> dark, Highlight in high contrast.</summary>
    public static readonly ColorToken Series5 = ColorToken.Define(Color.Hex(0xEE7FAC), Color.Hex(0xE24D8B), HighContrastRole.Highlight); // Source: palette.md, slot 5.

    /// <summary>Series slot 6, green: <c>#008A17</c> light, <c>#0AAC23</c> dark, WindowText in high contrast.</summary>
    public static readonly ColorToken Series6 = ColorToken.Define(Color.Hex(0x008A17), Color.Hex(0x0AAC23), HighContrastRole.WindowText); // Source: palette.md, slot 6.

    /// <summary>Series slot 7, violet: <c>#6A4CE2</c> light, <c>#9887EF</c> dark, GrayText in high contrast.</summary>
    public static readonly ColorToken Series7 = ColorToken.Define(Color.Hex(0x6A4CE2), Color.Hex(0x9887EF), HighContrastRole.GrayText); // Source: palette.md, slot 7.

    /// <summary>Series slot 8, red: <c>#EC4647</c> light, <c>#EB6263</c> dark, Hotlight in high contrast.</summary>
    public static readonly ColorToken Series8 = ColorToken.Define(Color.Hex(0xEC4647), Color.Hex(0xEB6263), HighContrastRole.Hotlight); // Source: palette.md, slot 8.

    /// <summary>A label printed inside a fill of slot 1 (a tall segmented bar's share): white; HighlightText in high contrast.</summary>
    public static readonly ColorToken OnSeries1 = ColorToken.Define(Color.White, Color.White, HighContrastRole.HighlightText);

    /// <summary>A label inside a fill of slot 2: white; Window in high contrast.</summary>
    public static readonly ColorToken OnSeries2 = ColorToken.Define(Color.White, Color.White, HighContrastRole.Window);

    /// <summary>A label inside a fill of slot 3: white; Window in high contrast.</summary>
    public static readonly ColorToken OnSeries3 = ColorToken.Define(Color.White, Color.White, HighContrastRole.Window);

    /// <summary>A label inside a fill of slot 4: near-black <c>#0B0B0B</c> on the light step, white on the dark one; Window in high contrast.</summary>
    public static readonly ColorToken OnSeries4 = ColorToken.Define(Color.Hex(0x0B0B0B), Color.White, HighContrastRole.Window); // Source: palette.md, label inside a fill: near-black on light yellow.

    /// <summary>A label inside a fill of slot 5: white; HighlightText in high contrast.</summary>
    public static readonly ColorToken OnSeries5 = ColorToken.Define(Color.White, Color.White, HighContrastRole.HighlightText);

    /// <summary>A label inside a fill of slot 6: white; Window in high contrast.</summary>
    public static readonly ColorToken OnSeries6 = ColorToken.Define(Color.White, Color.White, HighContrastRole.Window);

    /// <summary>A label inside a fill of slot 7: white; Window in high contrast.</summary>
    public static readonly ColorToken OnSeries7 = ColorToken.Define(Color.White, Color.White, HighContrastRole.Window);

    /// <summary>A label inside a fill of slot 8: white; Window in high contrast.</summary>
    public static readonly ColorToken OnSeries8 = ColorToken.Define(Color.White, Color.White, HighContrastRole.Window);

    // ---- Chrome ----

    /// <summary>
    /// The surface a chart is drawn on, which the 2 px ring around markers is drawn in: the opaque colour of a Fluent card,
    /// <c>SolidBackgroundFillColorQuarternary</c> (<c>#FFFFFF</c> light, <c>#2C2C2C</c> dark), Window in high contrast. Set it
    /// in a subtree's theme when a chart sits on another surface. Gaps between bars and segments are left unpainted.
    /// </summary>
    public static readonly ColorToken Surface = ColorToken.DefineAlias(FluentColors.SolidBackgroundFillColorQuarternary, HighContrastRole.Window);

    /// <summary>
    /// Gridlines, a hairline one step off the surface: the method's <c>#E7E7E7</c> on white and <c>#303030</c> on
    /// <c>#191919</c>, as a translucent ink so that it stays one step off any surface; GrayText in high contrast.
    /// </summary>
    public static readonly ColorToken Gridline = ColorToken.Define(Color.Argb(0x18000000), Color.Argb(0x1AFFFFFF), HighContrastRole.GrayText); // Source: palette.md, gridline #e7e7e7 / #303030, as the alpha that gives them on its surfaces.

    /// <summary>
    /// The baseline and axis rule: the method's <c>#C2C2C2</c> on white and <c>#474747</c> on <c>#191919</c>, as a
    /// translucent ink; WindowText in high contrast.
    /// </summary>
    public static readonly ColorToken Baseline = ColorToken.Define(Color.Argb(0x3D000000), Color.Argb(0x33FFFFFF), HighContrastRole.WindowText); // Source: palette.md, baseline #c2c2c2 / #474747, as the alpha that gives them on its surfaces.

    /// <summary>Axis labels, the legend and reference-line labels: <c>TextFillColorSecondary</c>, WindowText in high contrast.</summary>
    public static readonly ColorToken SecondaryText = ColorToken.DefineAlias(FluentColors.TextFillColorSecondary, HighContrastRole.WindowText);

    /// <summary>Values in tooltips and labels: <c>TextFillColorPrimary</c>, WindowText in high contrast.</summary>
    public static readonly ColorToken PrimaryText = ColorToken.DefineAlias(FluentColors.TextFillColorPrimary, HighContrastRole.WindowText);

    /// <summary>A hidden series' legend entry: <c>TextFillColorDisabled</c>, GrayText in high contrast.</summary>
    public static readonly ColorToken HiddenText = ColorToken.DefineAlias(FluentColors.TextFillColorDisabled, HighContrastRole.GrayText);

    /// <summary>A reference line (a target, a limit, an average), 1.5 px dashed: the secondary text colour, WindowText in high contrast.</summary>
    public static readonly ColorToken ReferenceLine = ColorToken.DefineAlias(FluentColors.TextFillColorSecondary, HighContrastRole.WindowText);

    /// <summary>The crosshair that follows the pointer on line charts: <c>TextFillColorTertiary</c>, WindowText in high contrast.</summary>
    public static readonly ColorToken Crosshair = ColorToken.DefineAlias(FluentColors.TextFillColorTertiary, HighContrastRole.WindowText);

    /// <summary>A sparkline's line, the method's de-emphasis grey: <c>TextFillColorTertiary</c>, GrayText in high contrast.</summary>
    public static readonly ColorToken DeEmphasis = ColorToken.DefineAlias(FluentColors.TextFillColorTertiary, HighContrastRole.GrayText);

    /// <summary>Laid over the mark under the pointer or keyboard so that it lifts: a light wash; nothing in high contrast, where <see cref="HoverOutline"/> shows it.</summary>
    public static readonly ColorToken HoverOverlay = ColorToken.Define(Color.Argb(0x40FFFFFF), Color.Argb(0x30FFFFFF), HighContrastRole.Transparent); // Ours: the method asks for a slight lighten; a quarter of white in light, less on the dark steps.

    /// <summary>The outline around the active mark in high contrast: Highlight; nothing in light and dark themes.</summary>
    public static readonly ColorToken HoverOutline = ColorToken.Define(Color.Transparent, Color.Transparent, HighContrastRole.Highlight);

    // ---- Sequential: one hue, light to dark; the anchor flips in dark themes, so step 100 is the step nearest the surface. ----

    /// <summary>Sequential step 100, the least: <c>#CCE3FD</c> light, <c>#0E3D7E</c> (step 700) dark; Window in high contrast.</summary>
    public static readonly ColorToken Sequential100 = ColorToken.Define(Color.Hex(0xCCE3FD), Color.Hex(0x0E3D7E), HighContrastRole.Window); // Source: palette.md, sequential blue, steps 100 and 700.

    /// <summary>Sequential step 150: <c>#B6D5F8</c> light, <c>#0F4A96</c> dark; Window in high contrast.</summary>
    public static readonly ColorToken Sequential150 = ColorToken.Define(Color.Hex(0xB6D5F8), Color.Hex(0x0F4A96), HighContrastRole.Window); // Source: palette.md, steps 150 and 650.

    /// <summary>Sequential step 200: <c>#9DC8F7</c> light, <c>#1757AC</c> dark; GrayText in high contrast.</summary>
    public static readonly ColorToken Sequential200 = ColorToken.Define(Color.Hex(0x9DC8F7), Color.Hex(0x1757AC), HighContrastRole.GrayText); // Source: palette.md, steps 200 and 600.

    /// <summary>Sequential step 250: <c>#84B9F3</c> light, <c>#1B64BE</c> dark; GrayText in high contrast.</summary>
    public static readonly ColorToken Sequential250 = ColorToken.Define(Color.Hex(0x84B9F3), Color.Hex(0x1B64BE), HighContrastRole.GrayText); // Source: palette.md, steps 250 and 550.

    /// <summary>Sequential step 300: <c>#6AABF1</c> light, <c>#2370CD</c> dark; GrayText in high contrast.</summary>
    public static readonly ColorToken Sequential300 = ColorToken.Define(Color.Hex(0x6AABF1), Color.Hex(0x2370CD), HighContrastRole.GrayText); // Source: palette.md, steps 300 and 500.

    /// <summary>Sequential step 350: <c>#519CED</c> light, <c>#257DE0</c> dark; Hotlight in high contrast.</summary>
    public static readonly ColorToken Sequential350 = ColorToken.Define(Color.Hex(0x519CED), Color.Hex(0x257DE0), HighContrastRole.Hotlight); // Source: palette.md, steps 350 and 450.

    /// <summary>Sequential step 400: <c>#338CED</c> in both; Hotlight in high contrast.</summary>
    public static readonly ColorToken Sequential400 = ColorToken.Define(Color.Hex(0x338CED), Color.Hex(0x338CED), HighContrastRole.Hotlight); // Source: palette.md, step 400.

    /// <summary>Sequential step 450: <c>#257DE0</c> light, <c>#519CED</c> dark; Hotlight in high contrast.</summary>
    public static readonly ColorToken Sequential450 = ColorToken.Define(Color.Hex(0x257DE0), Color.Hex(0x519CED), HighContrastRole.Hotlight); // Source: palette.md, steps 450 and 350.

    /// <summary>Sequential step 500: <c>#2370CD</c> light, <c>#6AABF1</c> dark; Highlight in high contrast.</summary>
    public static readonly ColorToken Sequential500 = ColorToken.Define(Color.Hex(0x2370CD), Color.Hex(0x6AABF1), HighContrastRole.Highlight); // Source: palette.md, steps 500 and 300.

    /// <summary>Sequential step 550: <c>#1B64BE</c> light, <c>#84B9F3</c> dark; Highlight in high contrast.</summary>
    public static readonly ColorToken Sequential550 = ColorToken.Define(Color.Hex(0x1B64BE), Color.Hex(0x84B9F3), HighContrastRole.Highlight); // Source: palette.md, steps 550 and 250.

    /// <summary>Sequential step 600: <c>#1757AC</c> light, <c>#9DC8F7</c> dark; Highlight in high contrast.</summary>
    public static readonly ColorToken Sequential600 = ColorToken.Define(Color.Hex(0x1757AC), Color.Hex(0x9DC8F7), HighContrastRole.Highlight); // Source: palette.md, steps 600 and 200.

    /// <summary>Sequential step 650: <c>#0F4A96</c> light, <c>#B6D5F8</c> dark; WindowText in high contrast.</summary>
    public static readonly ColorToken Sequential650 = ColorToken.Define(Color.Hex(0x0F4A96), Color.Hex(0xB6D5F8), HighContrastRole.WindowText); // Source: palette.md, steps 650 and 150.

    /// <summary>Sequential step 700, the most: <c>#0E3D7E</c> light, <c>#CCE3FD</c> dark; WindowText in high contrast.</summary>
    public static readonly ColorToken Sequential700 = ColorToken.Define(Color.Hex(0x0E3D7E), Color.Hex(0xCCE3FD), HighContrastRole.WindowText); // Source: palette.md, steps 700 and 100.

    // ---- Diverging: blue and red poles about a grey midpoint. ----

    /// <summary>The diverging scale's low pole, blue: series slot 1's steps; Highlight in high contrast.</summary>
    public static readonly ColorToken DivergingLow = ColorToken.Define(Color.Hex(0x257DE0), Color.Hex(0x338CED), HighContrastRole.Highlight); // Source: palette.md, diverging blue pole.

    /// <summary>The diverging scale's neutral midpoint: <c>#EFEFEF</c> light, <c>#383838</c> dark; Window in high contrast.</summary>
    public static readonly ColorToken DivergingMidpoint = ColorToken.Define(Color.Hex(0xEFEFEF), Color.Hex(0x383838), HighContrastRole.Window); // Source: palette.md, diverging midpoint.

    /// <summary>The diverging scale's high pole, red: series slot 8's steps; WindowText in high contrast.</summary>
    public static readonly ColorToken DivergingHigh = ColorToken.Define(Color.Hex(0xEC4647), Color.Hex(0xEB6263), HighContrastRole.WindowText); // Source: palette.md, diverging red pole.

    // ---- Status: a fixed scale with reserved meaning, always paired with an icon and a label. ----

    /// <summary>Status good: <c>#0AAC23</c>; WindowText in high contrast.</summary>
    public static readonly ColorToken StatusGood = ColorToken.Define(Color.Hex(0x0AAC23), Color.Hex(0x0AAC23), HighContrastRole.WindowText); // Source: palette.md, status good.

    /// <summary>Status warning: <c>#FBB315</c>; WindowText in high contrast.</summary>
    public static readonly ColorToken StatusWarning = ColorToken.Define(Color.Hex(0xFBB315), Color.Hex(0xFBB315), HighContrastRole.WindowText); // Source: palette.md, status warning.

    /// <summary>Status serious: <c>#F18A59</c>; WindowText in high contrast.</summary>
    public static readonly ColorToken StatusSerious = ColorToken.Define(Color.Hex(0xF18A59), Color.Hex(0xF18A59), HighContrastRole.WindowText); // Source: palette.md, status serious.

    /// <summary>Status critical: <c>#DC3C3D</c>; WindowText in high contrast.</summary>
    public static readonly ColorToken StatusCritical = ColorToken.Define(Color.Hex(0xDC3C3D), Color.Hex(0xDC3C3D), HighContrastRole.WindowText); // Source: palette.md, status critical.

    private static readonly ColorToken[] s_series = [Series1, Series2, Series3, Series4, Series5, Series6, Series7, Series8];
    private static readonly ColorToken[] s_onSeries = [OnSeries1, OnSeries2, OnSeries3, OnSeries4, OnSeries5, OnSeries6, OnSeries7, OnSeries8];

    /// <summary>The number of series slots: eight. A chart never makes a ninth colour.</summary>
    public const int SlotCount = 8;

    /// <summary>The colour of a series slot, from 1 to <see cref="SlotCount"/>.</summary>
    public static ColorToken Series(int slot)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(slot, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(slot, SlotCount);
        return s_series[slot - 1];
    }

    /// <summary>The colour of a label printed inside a fill of a series slot, from 1 to <see cref="SlotCount"/>.</summary>
    public static ColorToken OnSeries(int slot)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(slot, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(slot, SlotCount);
        return s_onSeries[slot - 1];
    }
}
