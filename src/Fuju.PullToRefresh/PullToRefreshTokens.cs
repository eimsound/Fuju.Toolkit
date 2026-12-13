using Fuju.Animation;

namespace Fuju.PullToRefresh;

/// <summary>The colour, sizes and motions a pull to refresh draws with, WinUI's <c>RefreshContainer</c>'s and <c>RefreshVisualizer</c>'s.</summary>
public static class PullToRefreshTokens
{
    /// <summary>
    /// The indicator's arrow: black in light themes, white in dark ones, WindowText in high contrast.
    /// </summary>
    // Source: RefreshVisualizer_themeresources.xaml:5, 9 and 13, RefreshVisualizerForeground.
    public static readonly ColorToken Foreground = ColorToken.Define(Color.Black, Color.White, HighContrastRole.WindowText);

    /// <summary>How far the indicator's band reaches into the content along the pull: 100 logical pixels.</summary>
    // Source: RefreshContainer.cpp:17 (DEFAULT_PULL_DIMENSION_SIZE) and RefreshVisualizer.xaml:7.
    public static readonly MetricToken VisualizerExtent = MetricToken.Define(100);

    /// <summary>
    /// The arrow: 20 logical pixels, the size a <c>SymbolIcon</c> draws its glyph at, in the middle of the indicator's
    /// 30-pixel box.
    /// </summary>
    // Source: RefreshVisualizer.cpp:17 and 62-63 (DEFAULT_INDICATOR_SIZE, the box) and dxaml/xcp/core/core/elements/icon.cpp:13
    // and 318 (g_ClientCoreFontSize, the glyph's size in CSymbolIcon::InitInstance).
    public static readonly MetricToken GlyphSize = MetricToken.Define(20);

    /// <summary>
    /// The content and the indicator moving to where a refresh shows, and back once it completes: 100 ms.
    /// </summary>
    // Source: ScrollViewerIRefreshInfoProviderDefaultAnimationHandler.cpp:12 (REFRESH_ANIMATION_DURATION), 130-132 and
    // 173-176. Ours: linear, since the source inserts its key frames without an easing function and Composition's default
    // is not documented; the same for letting go short of the threshold, which the source leaves to the interaction
    // tracker's inertia.
    public static readonly MotionToken Settle = MotionToken.Define(new Motion(TimeSpan.FromMilliseconds(100), Easing.Linear));

    /// <summary>The arrow's pulse to 150 % and back as the pull passes the threshold: 300 ms.</summary>
    // Source: RefreshVisualizer.cpp:410-413, key frames 1.5 at the half and 1.0 at the end. Ours: linear, as Settle.
    public static readonly MotionToken Pulse = MotionToken.Define(new Motion(TimeSpan.FromMilliseconds(300), Easing.Linear));

    /// <summary>One turn of the arrow while a refresh runs: 500 ms, linear.</summary>
    // Source: RefreshVisualizer.cpp:433-437, linear key frames from the starting angle to a full turn, repeated.
    public static readonly MotionToken Spin = MotionToken.Define(new Motion(TimeSpan.FromMilliseconds(500), Easing.Linear));
}
