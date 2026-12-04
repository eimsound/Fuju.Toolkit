namespace Fuju.Glass;

/// <summary>
/// Selects the optical model used by a <see cref="GlassMaterial"/>.
/// </summary>
public enum GlassKind : byte
{
    /// <summary>Blurred backdrop with a balanced veil and clean specular border.</summary>
    Frosted = 0,

    /// <summary>Fluent acrylic with luminosity balancing, tint, and subtle monochrome grain.</summary>
    Acrylic = 1,

    /// <summary>Physical refractive Liquid Glass with bezel optics, vibrancy, and spring physics.</summary>
    Liquid = 2,

    /// <summary>High-clarity refractive lens with subtle diffusion and crisp rim highlights.</summary>
    Clear = 3,

    /// <summary>High-dispersion crystal glass with strong chromatic separation across the bezel.</summary>
    Prismatic = 4,

    /// <summary>Pass-through surface without glass effects (aligned with SwiftUI <c>Glass.identity</c>).</summary>
    Identity = 5,
}

/// <summary>
/// Immutable optical specification for <see cref="GlassSurfaceNode"/> and <see cref="GlassContainerNode"/>.
/// Casts enums to <see cref="byte"/> when comparing or hashing to stay Native AOT trim-friendly.
/// </summary>
public readonly struct GlassMaterial : IEquatable<GlassMaterial>
{
    /// <summary>Smooth frosted glass preset using built-in multi-pass Gaussian blur and rim framing.</summary>
    public static GlassMaterial Frosted => new()
    {
        Kind = GlassKind.Frosted,
        BlurRadius = 18f,
        Tint = Color.Transparent,
        TintOpacity = 0.28f,
        RefractionStrength = 0f,
        BezelWidth = 10f,
        Dispersion = 0f,
        Vibrancy = 1.05f,
        NoiseOpacity = 0f,
        SpecularIntensity = 0.55f,
        Interactive = false,
        ElasticScale = 0f,
    };

    /// <summary>Fluent acrylic preset with backdrop blur, luminosity blend, tint overlay, and fine monochrome grain.</summary>
    public static GlassMaterial Acrylic => new()
    {
        Kind = GlassKind.Acrylic,
        BlurRadius = 22f,
        Tint = Color.Transparent,
        TintOpacity = 0.52f,
        RefractionStrength = 0f,
        BezelWidth = 12f,
        Dispersion = 0f,
        Vibrancy = 1.10f,
        NoiseOpacity = 0.032f,
        SpecularIntensity = 0.65f,
        Interactive = false,
        ElasticScale = 0f,
    };

    /// <summary>Interactive Liquid Glass preset aligned with macOS 27 Regular material depth, adaptive blur, and crisp rim lighting.</summary>
    public static GlassMaterial Liquid => new()
    {
        Kind = GlassKind.Liquid,
        BlurRadius = 12f,
        Tint = Color.Transparent,
        TintOpacity = 0.22f,
        RefractionStrength = 24f,
        BezelWidth = 14f,
        Dispersion = 0f,
        Vibrancy = 1.0f,
        NoiseOpacity = 0f,
        SpecularIntensity = 0.90f,
        Interactive = true,
        ElasticScale = 0.06f,
    };

    /// <summary>Optically clear refractive lens preset aligned with macOS 27 Clear glass with theme-invariant veil and steep bezel refraction.</summary>
    public static GlassMaterial Clear => new()
    {
        Kind = GlassKind.Clear,
        BlurRadius = 1.6f,
        Tint = Color.Transparent,
        TintOpacity = 0.06f,
        RefractionStrength = 34f,
        BezelWidth = 14f,
        Dispersion = 0f,
        Vibrancy = 1.04f,
        NoiseOpacity = 0f,
        SpecularIntensity = 1.0f,
        Interactive = true,
        ElasticScale = 0.05f,
    };

    /// <summary>Prismatic crystal preset with pronounced chromatic dispersion along curved bezels.</summary>
    public static GlassMaterial Prismatic => new()
    {
        Kind = GlassKind.Prismatic,
        BlurRadius = 5f,
        Tint = Color.Transparent,
        TintOpacity = 0.12f,
        RefractionStrength = 26f,
        BezelWidth = 16f,
        Dispersion = 0.42f,
        Vibrancy = 1.18f,
        NoiseOpacity = 0f,
        SpecularIntensity = 0.95f,
        Interactive = true,
        ElasticScale = 0.06f,
    };

    /// <summary>Pass-through identity preset that leaves child content unstyled without glass layers (aligned with SwiftUI <c>Glass.identity</c>).</summary>
    public static GlassMaterial Identity => new()
    {
        Kind = GlassKind.Identity,
    };

    /// <summary>The optical shading model to apply.</summary>
    public GlassKind Kind { get; init; }

    /// <summary>Backdrop Gaussian blur standard deviation in logical pixels.</summary>
    public float BlurRadius { get; init; }

    /// <summary>
    /// Surface tint color. When its alpha channel is zero (<see cref="Color.Transparent"/>), the surface
    /// automatically chooses a theme-adaptive Light or Dark tint from <see cref="Theme.IsDark"/>.
    /// </summary>
    public Color Tint { get; init; }

    /// <summary>Strength of the tint veil blended into the glass body, in <c>[0, 1]</c>.</summary>
    public float TintOpacity { get; init; }

    /// <summary>Optical displacement multiplier across the curved bezel in logical pixels.</summary>
    public float RefractionStrength { get; init; }

    /// <summary>Width of the curved quarter-circle refractive bezel measured inward from the SDF edge, in logical pixels.</summary>
    public float BezelWidth { get; init; }

    /// <summary>Chromatic RGB wavelength split factor at steep bezel incidence, typically <c>[0, 1]</c>.</summary>
    public float Dispersion { get; init; }

    /// <summary>Saturation multiplier applied to the refracted backdrop (<c>1.0</c> leaves saturation unchanged).</summary>
    public float Vibrancy { get; init; }

    /// <summary>Monochrome grain amplitude for Fluent Acrylic surfaces, typically <c>[0, 0.1]</c>.</summary>
    public float NoiseOpacity { get; init; }

    /// <summary>Intensity multiplier for grazing rim and Fresnel specular highlights.</summary>
    public float SpecularIntensity { get; init; }

    /// <summary>Whether pointer hover/press injects caustic illumination and spring deformation.</summary>
    public bool Interactive { get; init; }

    /// <summary>Maximum elastic squash/stretch ratio during pointer interaction when reduced motion is off.</summary>
    public float ElasticScale { get; init; }

    /// <summary>Returns a copy with <see cref="Kind"/> replaced.</summary>
    public GlassMaterial WithKind(GlassKind kind) => new()
    {
        Kind = kind,
        BlurRadius = BlurRadius,
        Tint = Tint,
        TintOpacity = TintOpacity,
        RefractionStrength = RefractionStrength,
        BezelWidth = BezelWidth,
        Dispersion = Dispersion,
        Vibrancy = Vibrancy,
        NoiseOpacity = NoiseOpacity,
        SpecularIntensity = SpecularIntensity,
        Interactive = Interactive,
        ElasticScale = ElasticScale,
    };

    /// <summary>Returns a copy with <see cref="BlurRadius"/> replaced.</summary>
    public GlassMaterial WithBlurRadius(float blurRadius) => new()
    {
        Kind = Kind,
        BlurRadius = MathF.Max(0f, blurRadius),
        Tint = Tint,
        TintOpacity = TintOpacity,
        RefractionStrength = RefractionStrength,
        BezelWidth = BezelWidth,
        Dispersion = Dispersion,
        Vibrancy = Vibrancy,
        NoiseOpacity = NoiseOpacity,
        SpecularIntensity = SpecularIntensity,
        Interactive = Interactive,
        ElasticScale = ElasticScale,
    };

    /// <summary>Returns a copy with <see cref="Tint"/> replaced.</summary>
    public GlassMaterial WithTint(Color tint) => new()
    {
        Kind = Kind,
        BlurRadius = BlurRadius,
        Tint = tint,
        TintOpacity = TintOpacity,
        RefractionStrength = RefractionStrength,
        BezelWidth = BezelWidth,
        Dispersion = Dispersion,
        Vibrancy = Vibrancy,
        NoiseOpacity = NoiseOpacity,
        SpecularIntensity = SpecularIntensity,
        Interactive = Interactive,
        ElasticScale = ElasticScale,
    };

    /// <summary>Returns a copy with <see cref="TintOpacity"/> clamped to <c>[0, 1]</c>.</summary>
    public GlassMaterial WithTintOpacity(float tintOpacity) => new()
    {
        Kind = Kind,
        BlurRadius = BlurRadius,
        Tint = Tint,
        TintOpacity = Math.Clamp(tintOpacity, 0f, 1f),
        RefractionStrength = RefractionStrength,
        BezelWidth = BezelWidth,
        Dispersion = Dispersion,
        Vibrancy = Vibrancy,
        NoiseOpacity = NoiseOpacity,
        SpecularIntensity = SpecularIntensity,
        Interactive = Interactive,
        ElasticScale = ElasticScale,
    };

    /// <summary>Returns a copy with <see cref="RefractionStrength"/> replaced.</summary>
    public GlassMaterial WithRefractionStrength(float refractionStrength) => new()
    {
        Kind = Kind,
        BlurRadius = BlurRadius,
        Tint = Tint,
        TintOpacity = TintOpacity,
        RefractionStrength = MathF.Max(0f, refractionStrength),
        BezelWidth = BezelWidth,
        Dispersion = Dispersion,
        Vibrancy = Vibrancy,
        NoiseOpacity = NoiseOpacity,
        SpecularIntensity = SpecularIntensity,
        Interactive = Interactive,
        ElasticScale = ElasticScale,
    };

    /// <summary>Returns a copy with <see cref="BezelWidth"/> replaced.</summary>
    public GlassMaterial WithBezelWidth(float bezelWidth) => new()
    {
        Kind = Kind,
        BlurRadius = BlurRadius,
        Tint = Tint,
        TintOpacity = TintOpacity,
        RefractionStrength = RefractionStrength,
        BezelWidth = MathF.Max(1f, bezelWidth),
        Dispersion = Dispersion,
        Vibrancy = Vibrancy,
        NoiseOpacity = NoiseOpacity,
        SpecularIntensity = SpecularIntensity,
        Interactive = Interactive,
        ElasticScale = ElasticScale,
    };

    /// <summary>Returns a copy with <see cref="Dispersion"/> clamped to <c>[0, 2]</c>.</summary>
    public GlassMaterial WithDispersion(float dispersion) => new()
    {
        Kind = Kind,
        BlurRadius = BlurRadius,
        Tint = Tint,
        TintOpacity = TintOpacity,
        RefractionStrength = RefractionStrength,
        BezelWidth = BezelWidth,
        Dispersion = Math.Clamp(dispersion, 0f, 2f),
        Vibrancy = Vibrancy,
        NoiseOpacity = NoiseOpacity,
        SpecularIntensity = SpecularIntensity,
        Interactive = Interactive,
        ElasticScale = ElasticScale,
    };

    /// <summary>Returns a copy with <see cref="Vibrancy"/> clamped to <c>[0, 3]</c>.</summary>
    public GlassMaterial WithVibrancy(float vibrancy) => new()
    {
        Kind = Kind,
        BlurRadius = BlurRadius,
        Tint = Tint,
        TintOpacity = TintOpacity,
        RefractionStrength = RefractionStrength,
        BezelWidth = BezelWidth,
        Dispersion = Dispersion,
        Vibrancy = Math.Clamp(vibrancy, 0f, 3f),
        NoiseOpacity = NoiseOpacity,
        SpecularIntensity = SpecularIntensity,
        Interactive = Interactive,
        ElasticScale = ElasticScale,
    };

    /// <summary>Returns a copy with <see cref="NoiseOpacity"/> clamped to <c>[0, 1]</c>.</summary>
    public GlassMaterial WithNoiseOpacity(float noiseOpacity) => new()
    {
        Kind = Kind,
        BlurRadius = BlurRadius,
        Tint = Tint,
        TintOpacity = TintOpacity,
        RefractionStrength = RefractionStrength,
        BezelWidth = BezelWidth,
        Dispersion = Dispersion,
        Vibrancy = Vibrancy,
        NoiseOpacity = Math.Clamp(noiseOpacity, 0f, 1f),
        SpecularIntensity = SpecularIntensity,
        Interactive = Interactive,
        ElasticScale = ElasticScale,
    };

    /// <summary>Returns a copy with <see cref="SpecularIntensity"/> clamped to <c>[0, 3]</c>.</summary>
    public GlassMaterial WithSpecularIntensity(float specularIntensity) => new()
    {
        Kind = Kind,
        BlurRadius = BlurRadius,
        Tint = Tint,
        TintOpacity = TintOpacity,
        RefractionStrength = RefractionStrength,
        BezelWidth = BezelWidth,
        Dispersion = Dispersion,
        Vibrancy = Vibrancy,
        NoiseOpacity = NoiseOpacity,
        SpecularIntensity = Math.Clamp(specularIntensity, 0f, 3f),
        Interactive = Interactive,
        ElasticScale = ElasticScale,
    };

    /// <summary>Returns a copy with <see cref="Interactive"/> updated.</summary>
    public GlassMaterial WithInteractive(bool interactive) => new()
    {
        Kind = Kind,
        BlurRadius = BlurRadius,
        Tint = Tint,
        TintOpacity = TintOpacity,
        RefractionStrength = RefractionStrength,
        BezelWidth = BezelWidth,
        Dispersion = Dispersion,
        Vibrancy = Vibrancy,
        NoiseOpacity = NoiseOpacity,
        SpecularIntensity = SpecularIntensity,
        Interactive = interactive,
        ElasticScale = ElasticScale,
    };

    /// <summary>Returns a copy with <see cref="ElasticScale"/> clamped to <c>[0, 0.35]</c>.</summary>
    public GlassMaterial WithElasticScale(float elasticScale) => new()
    {
        Kind = Kind,
        BlurRadius = BlurRadius,
        Tint = Tint,
        TintOpacity = TintOpacity,
        RefractionStrength = RefractionStrength,
        BezelWidth = BezelWidth,
        Dispersion = Dispersion,
        Vibrancy = Vibrancy,
        NoiseOpacity = NoiseOpacity,
        SpecularIntensity = SpecularIntensity,
        Interactive = Interactive,
        ElasticScale = Math.Clamp(elasticScale, 0f, 0.35f),
    };

    /// <inheritdoc />
    public bool Equals(GlassMaterial other) =>
        (byte)Kind == (byte)other.Kind &&
        BlurRadius == other.BlurRadius &&
        Tint == other.Tint &&
        TintOpacity == other.TintOpacity &&
        RefractionStrength == other.RefractionStrength &&
        BezelWidth == other.BezelWidth &&
        Dispersion == other.Dispersion &&
        Vibrancy == other.Vibrancy &&
        NoiseOpacity == other.NoiseOpacity &&
        SpecularIntensity == other.SpecularIntensity &&
        Interactive == other.Interactive &&
        ElasticScale == other.ElasticScale;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is GlassMaterial other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add((byte)Kind);
        hash.Add(BlurRadius);
        hash.Add(Tint);
        hash.Add(TintOpacity);
        hash.Add(RefractionStrength);
        hash.Add(BezelWidth);
        hash.Add(Dispersion);
        hash.Add(Vibrancy);
        hash.Add(NoiseOpacity);
        hash.Add(SpecularIntensity);
        hash.Add(Interactive);
        hash.Add(ElasticScale);
        return hash.ToHashCode();
    }

    /// <summary>Compares two <see cref="GlassMaterial"/> values for equality.</summary>
    public static bool operator ==(GlassMaterial left, GlassMaterial right) => left.Equals(right);

    /// <summary>Compares two <see cref="GlassMaterial"/> values for inequality.</summary>
    public static bool operator !=(GlassMaterial left, GlassMaterial right) => !left.Equals(right);
}
