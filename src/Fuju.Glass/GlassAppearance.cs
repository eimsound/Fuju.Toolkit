using System.Runtime.CompilerServices;

namespace Fuju.Glass;

/// <summary>
/// Selects the application- or subtree-level rendering mode applied to standard Liquid Glass surfaces
/// (<see cref="GlassMaterial.Liquid"/>). Explicit <see cref="GlassMaterial.Acrylic"/>,
/// <see cref="GlassMaterial.Frosted"/>, and <see cref="GlassMaterial.Prismatic"/> materials keep their own shaders
/// unless switched to <see cref="Identity"/>.
/// </summary>
public enum GlassStyleMode : byte
{
    /// <summary>Uses each node's configured <see cref="GlassMaterial"/> without forcing Clear or Identity.</summary>
    System = 0,

    /// <summary>Explicitly uses the standard Regular Liquid Glass optical curve.</summary>
    Regular = 1,

    /// <summary>Switches standard <see cref="GlassMaterial.Liquid"/> surfaces to high-clarity Clear glass optics.</summary>
    Clear = 2,

    /// <summary>Suppresses glass layers cleanly while leaving child nodes unstyled and sharp.</summary>
    Identity = 3,
}

/// <summary>
/// Immutable subtree override for glass style mode, continuous tint amount, and reduced-transparency accessibility.
/// </summary>
/// <remarks>
/// Stored using primitive backing fields to stay Native AOT trim-friendly and avoid enum generic equality helpers.
/// </remarks>
public sealed class GlassAppearanceOverride
{
    private readonly byte _hasStyle;
    private readonly byte _style;
    private readonly float? _tintAmount;
    private readonly bool? _reducesTransparency;

    private GlassAppearanceOverride(byte hasStyle, byte style, float? tintAmount, bool? reducesTransparency)
    {
        _hasStyle = hasStyle;
        _style = style;
        _tintAmount = tintAmount is { } t ? GlassAppearance.ClampTintAmount(t) : null;
        _reducesTransparency = reducesTransparency;
    }

    /// <summary>Whether this override explicitly specifies a <see cref="Style"/>.</summary>
    public bool HasStyleOverride => _hasStyle != 0;

    /// <summary>The overridden style mode when <see cref="HasStyleOverride"/> is <see langword="true"/>.</summary>
    public GlassStyleMode Style => (GlassStyleMode)_style;

    /// <summary>
    /// Optional continuous tint amount in <c>[0, 1]</c>, aligned with the macOS <c>NSGlassTintAmount</c> setting,
    /// where <c>0</c> is Regular glass's lowest tint setting and <c>1</c> is its highest.
    /// </summary>
    public float? TintAmount => _tintAmount;

    /// <summary>
    /// Optional reduced-transparency override, strictly independent of <see cref="TintAmount"/>.
    /// </summary>
    public bool? ReducesTransparency => _reducesTransparency;

    /// <summary>Creates an override specifying only <see cref="Style"/>.</summary>
    public static GlassAppearanceOverride FromStyle(GlassStyleMode style) =>
        new(1, (byte)style, null, null);

    /// <summary>Creates an override specifying only <see cref="TintAmount"/> (clamped to <c>[0, 1]</c>).</summary>
    public static GlassAppearanceOverride FromTintAmount(float tintAmount) =>
        new(0, 0, tintAmount, null);

    /// <summary>Creates an override specifying only <see cref="ReducesTransparency"/>.</summary>
    public static GlassAppearanceOverride FromReducesTransparency(bool reducesTransparency) =>
        new(0, 0, null, reducesTransparency);

    /// <summary>Returns a copy with <see cref="Style"/> updated (or cleared when <see langword="null"/>).</summary>
    public GlassAppearanceOverride WithStyle(GlassStyleMode? style) =>
        style is { } s
            ? new(1, (byte)s, _tintAmount, _reducesTransparency)
            : new(0, 0, _tintAmount, _reducesTransparency);

    /// <summary>Returns a copy with <see cref="TintAmount"/> updated (or cleared when <see langword="null"/>).</summary>
    public GlassAppearanceOverride WithTintAmount(float? tintAmount) =>
        new(_hasStyle, _style, tintAmount, _reducesTransparency);

    /// <summary>Returns a copy with <see cref="ReducesTransparency"/> updated (or cleared when <see langword="null"/>).</summary>
    public GlassAppearanceOverride WithReducesTransparency(bool? reducesTransparency) =>
        new(_hasStyle, _style, _tintAmount, reducesTransparency);
}

/// <summary>
/// Application-level, macOS system-following, and subtree-overridable Liquid Glass appearance preferences.
/// </summary>
/// <remarks>
/// <para>
/// Distinguishes three independent axes: (1) explicit glass style mode (<see cref="Style"/>), (2) the continuous
/// Regular tint amount <see cref="TintAmount"/> matching the macOS <c>NSGlassTintAmount</c> setting (<c>[0, 1]</c>,
/// where <c>0</c> is Regular glass's lowest tint level rather than clear or glassless), and (3) the independent
/// accessibility toggle <see cref="ReducesTransparency"/> aligned with
/// <c>NSWorkspace.accessibilityDisplayShouldReduceTransparency</c>.
/// </para>
/// <para>
/// <see cref="DefaultTintAmount"/> (<c>0.5</c>) is Fuju's neutral midpoint fallback when running outside macOS or
/// when <c>NSGlassTintAmount</c> is absent.
/// </para>
/// </remarks>
public static class GlassAppearance
{
    /// <summary>
    /// Fuju's neutral midpoint fallback tint amount (<c>0.5</c>) used when <c>NSGlassTintAmount</c> is unset or on
    /// non-macOS platforms.
    /// </summary>
    public const float DefaultTintAmount = 0.5f;

    /// <summary>
    /// Subtree context key carrying a <see cref="GlassStyleMode"/> down the visual tree (<c>-1</c> when unset, else
    /// <c>(int)GlassStyleMode</c>). Stored as <see cref="int"/> to stay Native AOT trim-friendly.
    /// </summary>
    public static readonly ContextKey<int> StyleModeKey = new(-1);

    /// <summary>Subtree context key carrying an optional continuous Regular tint amount in <c>[0, 1]</c>.</summary>
    public static readonly ContextKey<float?> TintAmountKey = new(null);

    /// <summary>Subtree context key carrying an optional reduced-transparency override.</summary>
    public static readonly ContextKey<bool?> ReducesTransparencyKey = new(null);

    internal static readonly ConditionalWeakTable<Node, GlassAppearanceOverride> NodeOverrides = new();

    private static byte s_style;
    private static float? s_tintAmount;
    private static bool? s_reducesTransparency;

    private static bool s_systemTintLoaded;
    private static float? s_systemTintAmount;
    private static bool s_systemReducesTransparencyLoaded;
    private static bool s_systemReducesTransparency;

    private static Func<float?>? s_systemTintReaderForTests;
    private static Func<bool>? s_systemReduceTransparencyReaderForTests;

    /// <summary>Raised when any application-level or cached system glass appearance value changes.</summary>
    internal static event Action? Changed;

    /// <summary>
    /// Application-wide glass style mode (<see cref="GlassStyleMode.System"/> by default).
    /// </summary>
    public static GlassStyleMode Style
    {
        get => (GlassStyleMode)s_style;
        set
        {
            byte raw = (byte)value;
            if (s_style == raw)
                return;
            s_style = raw;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Optional application-wide override for continuous Regular tint amount in <c>[0, 1]</c>, or
    /// <see langword="null"/> (default) to follow <see cref="SystemTintAmount"/>.
    /// </summary>
    public static float? TintAmount
    {
        get => s_tintAmount;
        set
        {
            float? clamped = value is { } t ? ClampTintAmount(t) : null;
            if (s_tintAmount == clamped)
                return;
            s_tintAmount = clamped;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Optional application-wide override for reduced transparency, or <see langword="null"/> (default) to follow
    /// mounted <see cref="Fuju.Graphics.PaintContext.ReducesTransparency"/> /
    /// <see cref="Fuju.WindowHost.ReducesTransparency"/> and <see cref="Fuju.Theming.AppTheme.ReducesTransparency"/>
    /// across Windows, macOS, and iOS, falling back to <see cref="SystemReducesTransparency"/> when unmounted.
    /// Strictly independent of <see cref="TintAmount"/>.
    /// </summary>
    public static bool? ReducesTransparency
    {
        get => s_reducesTransparency;
        set
        {
            if (s_reducesTransparency == value)
                return;
            s_reducesTransparency = value;
            Changed?.Invoke();
        }
    }

    /// <summary>
    /// Cached system <c>NSGlassTintAmount</c> read lazily once from macOS preferences (<see langword="null"/> when
    /// absent or outside macOS). Call <see cref="RefreshFromSystem"/> to re-read.
    /// </summary>
    public static float? SystemTintAmount
    {
        get
        {
            if (!s_systemTintLoaded)
            {
                s_systemTintAmount = ReadSystemTintFromSource();
                s_systemTintLoaded = true;
            }

            return s_systemTintAmount;
        }
    }

    /// <summary>
    /// Cached macOS AppKit preference (<c>accessibilityDisplayShouldReduceTransparency</c>) read lazily once
    /// (<see langword="false"/> outside macOS), used as the unmounted fallback when
    /// <see cref="Fuju.Theming.AppTheme.ReducesTransparency"/> is unset. Call <see cref="RefreshFromSystem"/> to re-read.
    /// </summary>
    public static bool SystemReducesTransparency
    {
        get
        {
            if (!s_systemReducesTransparencyLoaded)
            {
                s_systemReducesTransparency = ReadSystemReduceTransparencyFromSource();
                s_systemReducesTransparencyLoaded = true;
            }

            return s_systemReducesTransparency;
        }
    }

    /// <summary>
    /// Resolved application-level tint amount: <see cref="TintAmount"/> if set, else <see cref="SystemTintAmount"/>,
    /// else <see cref="DefaultTintAmount"/>.
    /// </summary>
    public static float EffectiveTintAmount => s_tintAmount ?? SystemTintAmount ?? DefaultTintAmount;

    /// <summary>
    /// Resolved application-level reduced-transparency flag: <see cref="ReducesTransparency"/> if set, else
    /// <see cref="Fuju.Theming.AppTheme.ReducesTransparency"/> across Windows, macOS, and iOS, else
    /// <see cref="SystemReducesTransparency"/>.
    /// </summary>
    public static bool EffectiveReducesTransparency =>
        s_reducesTransparency
        ?? (s_systemReduceTransparencyReaderForTests is not null
            ? SystemReducesTransparency
            : (Fuju.Theming.AppTheme.ReducesTransparency ?? SystemReducesTransparency));

    /// <summary>
    /// Re-reads system <c>NSGlassTintAmount</c> and <c>accessibilityDisplayShouldReduceTransparency</c> preferences,
    /// updating cached values and notifying mounted glass nodes if either changed.
    /// </summary>
    public static void RefreshFromSystem()
    {
        float? nextTint = ReadSystemTintFromSource();
        bool nextReduce = ReadSystemReduceTransparencyFromSource();

        bool changed =
            !s_systemTintLoaded ||
            s_systemTintAmount != nextTint ||
            !s_systemReducesTransparencyLoaded ||
            s_systemReducesTransparency != nextReduce;

        s_systemTintAmount = nextTint;
        s_systemTintLoaded = true;
        s_systemReducesTransparency = nextReduce;
        s_systemReducesTransparencyLoaded = true;

        if (changed)
            Changed?.Invoke();
    }

    internal static Func<float?>? SystemTintReaderForTests
    {
        get => s_systemTintReaderForTests;
        set
        {
            s_systemTintReaderForTests = value;
            s_systemTintLoaded = false;
            s_systemTintAmount = null;
        }
    }

    internal static Func<bool>? SystemReduceTransparencyReaderForTests
    {
        get => s_systemReduceTransparencyReaderForTests;
        set
        {
            s_systemReduceTransparencyReaderForTests = value;
            s_systemReducesTransparencyLoaded = false;
            s_systemReducesTransparency = false;
        }
    }

    internal static void Reset()
    {
        s_style = (byte)GlassStyleMode.System;
        s_tintAmount = null;
        s_reducesTransparency = null;
        s_systemTintReaderForTests = null;
        s_systemReduceTransparencyReaderForTests = null;
        s_systemTintLoaded = false;
        s_systemTintAmount = null;
        s_systemReducesTransparencyLoaded = false;
        s_systemReducesTransparency = false;
        Changed?.Invoke();
    }

    internal static void Resolve(Node? node, out GlassStyleMode style, out float tintAmount, out bool reducesTransparency) =>
        Resolve(node, node?.WindowHost?.ReducesTransparency, out style, out tintAmount, out reducesTransparency);

    internal static void Resolve(Node? node, bool? hostReducesTransparency, out GlassStyleMode style, out float tintAmount, out bool reducesTransparency)
    {
        int rawStyle = -1;
        float? localTint = null;
        bool? localReduce = null;

        if (node is { IsMounted: true })
        {
            rawStyle = StyleModeKey.Get(node);
            localTint = TintAmountKey.Get(node);
            localReduce = ReducesTransparencyKey.Get(node);
        }
        else
        {
            for (Node? cur = node; cur is not null; cur = cur.Parent)
            {
                if (!NodeOverrides.TryGetValue(cur, out GlassAppearanceOverride? ov))
                    continue;
                if (rawStyle < 0 && ov.HasStyleOverride)
                    rawStyle = (int)ov.Style;
                localTint ??= ov.TintAmount;
                localReduce ??= ov.ReducesTransparency;
            }
        }

        style = rawStyle >= 0 && rawStyle <= (int)GlassStyleMode.Identity
            ? (GlassStyleMode)rawStyle
            : (GlassStyleMode)s_style;
        float resolvedTint = localTint ?? s_tintAmount ?? SystemTintAmount ?? DefaultTintAmount;
        tintAmount = ClampTintAmount(resolvedTint);
        reducesTransparency = localReduce
            ?? s_reducesTransparency
            ?? (s_systemReduceTransparencyReaderForTests is not null
                ? SystemReducesTransparency
                : hostReducesTransparency ?? Fuju.Theming.AppTheme.ReducesTransparency ?? SystemReducesTransparency);
    }

    internal static GlassMaterial ApplyStyleMode(GlassMaterial mat, GlassStyleMode mode)
    {
        byte rawMode = (byte)mode;
        if (rawMode == (byte)GlassStyleMode.Identity)
            return GlassMaterial.Identity;

        if (rawMode == (byte)GlassStyleMode.Clear && (byte)mat.Kind == (byte)GlassKind.Liquid)
        {
            GlassMaterial clear = GlassMaterial.Clear;
            float specRatio = clear.SpecularIntensity / GlassMaterial.Liquid.SpecularIntensity;
            float scaledSpecular = Math.Clamp(mat.SpecularIntensity * specRatio, 0f, 3f);
            bool hasCustomTint = mat.Tint.A > 0f;
            return clear with
            {
                Tint = hasCustomTint ? mat.Tint : clear.Tint,
                TintOpacity = hasCustomTint ? mat.TintOpacity : clear.TintOpacity,
                Interactive = mat.Interactive,
                ElasticScale = mat.ElasticScale,
                SpecularIntensity = scaledSpecular,
            };
        }

        return mat;
    }

    internal static float ClampTintAmount(float value) =>
        float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : DefaultTintAmount;

    private static float? ReadSystemTintFromSource()
    {
        float? raw = s_systemTintReaderForTests is not null
            ? s_systemTintReaderForTests()
            : MacGlassPreferences.TryReadTintAmount();
        return raw is { } t ? ClampTintAmount(t) : null;
    }

    private static bool ReadSystemReduceTransparencyFromSource() =>
        s_systemReduceTransparencyReaderForTests is not null
            ? s_systemReduceTransparencyReaderForTests()
            : MacGlassPreferences.ReadReducesTransparency();
}
