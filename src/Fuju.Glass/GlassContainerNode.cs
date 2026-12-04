using System.Numerics;

namespace Fuju.Glass;

/// <summary>
/// A layout container that renders up to 8 child <see cref="GlassSurfaceNode"/> items in one unified smooth-min
/// Liquid Glass layer, optically fusing nearby shapes while drawing each child's contents sharp and unrefracted on top.
/// </summary>
public sealed class GlassContainerNode : Layout
{
    /// <summary>Maximum number of glass shapes merged inside a single multi-shape shader call.</summary>
    public const int MaxMergedShapes = 8;

    private readonly EffectPass[] _passes = new EffectPass[2];
    private readonly Vector4[] _params = new Vector4[4 + MaxMergedShapes * 2];

    private GlassMaterial _material = GlassMaterial.Liquid;
    private float _mergeRadius = 16f;
    private float _gap = 12f;
    private byte _orientation = (byte)Orientation.Horizontal;
    private Align _crossAlignment = Align.Center;
    private Effect? _appearanceEffect;

    /// <summary>Creates an empty glass merge container.</summary>
    public GlassContainerNode()
    {
    }

    /// <summary>Creates a glass merge container containing the given children.</summary>
    /// <param name="children">Children arranged by the container; visible <see cref="GlassSurfaceNode"/> items fuse cleanly.</param>
    public GlassContainerNode(params ReadOnlySpan<Node> children)
    {
        for (int i = 0; i < children.Length; i++)
        {
            Node child = children[i];
            ArgumentNullException.ThrowIfNull(child);
            AddChild(child);
        }
    }

    /// <summary>Optical material used for the unified liquid bridge layer.</summary>
    public GlassMaterial Material
    {
        get => _material;
        set
        {
            if (_material.Equals(value))
                return;
            _material = value;
            InvalidateGlassPaint();
        }
    }

    /// <summary>Smooth-min blending radius in logical pixels uniting nearby glass surfaces.</summary>
    public float MergeRadius
    {
        get => _mergeRadius;
        set
        {
            float clamped = MathF.Max(0f, value);
            if (_mergeRadius == clamped)
                return;
            _mergeRadius = clamped;
            InvalidatePaint();
        }
    }

    /// <summary>Spacing between adjacent children along <see cref="Orientation"/> in logical pixels.</summary>
    public float Gap
    {
        get => _gap;
        set
        {
            float clamped = MathF.Max(0f, value);
            if (_gap == clamped)
                return;
            _gap = clamped;
            InvalidateLayout();
        }
    }

    /// <summary>Flow axis along which child surfaces are laid out (automatically RTL-mirrored when horizontal).</summary>
    public Orientation Orientation
    {
        get => (Orientation)_orientation;
        set
        {
            byte raw = (byte)value;
            if (_orientation == raw)
                return;
            _orientation = raw;
            InvalidateLayout();
        }
    }

    /// <summary>Cross-axis alignment for children whose own alignment is unspecified.</summary>
    public Align CrossAlignment
    {
        get => _crossAlignment;
        set
        {
            if ((byte)value == (byte)_crossAlignment)
                return;
            _crossAlignment = value;
            InvalidateLayout();
        }
    }

    /// <summary>Appends a child node to the container.</summary>
    /// <param name="child">The child node to add.</param>
    public void Add(Node child)
    {
        ArgumentNullException.ThrowIfNull(child);
        AddChild(child);
    }

    /// <inheritdoc />
    protected override void OnMount()
    {
        base.OnMount();
        GlassAppearance.Changed += InvalidateGlassPaint;
        if (WindowHost is { } host)
        {
            _appearanceEffect = host.RootScope.Run(() => Effect.Start(() =>
            {
                _ = GlassAppearance.StyleModeKey.Get(this);
                _ = GlassAppearance.TintAmountKey.Get(this);
                _ = GlassAppearance.ReducesTransparencyKey.Get(this);
                InvalidateGlassPaint();
            }));
        }
    }

    /// <inheritdoc />
    protected override void OnUnmount()
    {
        _appearanceEffect?.Dispose();
        _appearanceEffect = null;
        GlassAppearance.Changed -= InvalidateGlassPaint;
        base.OnUnmount();
    }

    internal void InvalidateGlassPaint()
    {
        InvalidatePaint();
        ReadOnlySpan<Node> children = Children;
        for (int i = 0; i < children.Length; i++)
        {
            if (children[i] is GlassSurfaceNode glass)
                glass.InvalidatePaint();
        }
    }

    /// <summary>
    /// Returns whether this container owns and renders the optical glass backing of <paramref name="surface"/>
    /// (true for the first <see cref="MaxMergedShapes"/> eligible visible <see cref="GlassSurfaceNode"/> children).
    /// </summary>
    internal bool OwnsGlassSurface(GlassSurfaceNode surface, bool? hostReducesTransparency = null)
    {
        GlassAppearance.Resolve(this, hostReducesTransparency, out GlassStyleMode containerStyle, out _, out bool containerReducesTransparency);
        if ((byte)containerStyle == (byte)GlassStyleMode.Identity)
            return false;
        bool containerIdentityMaterial = (byte)_material.Kind == (byte)GlassKind.Identity;

        ReadOnlySpan<Node> children = Children;
        int owned = 0;
        for (int i = 0; i < children.Length; i++)
        {
            if (children[i] is GlassSurfaceNode glass && IsChildEligible(glass, containerReducesTransparency, containerIdentityMaterial, hostReducesTransparency))
            {
                if (ReferenceEquals(glass, surface))
                    return true;
                owned++;
                if (owned >= MaxMergedShapes)
                    return false;
            }
        }
        return false;
    }

    private static bool IsChildEligible(
        GlassSurfaceNode glass,
        bool containerReducesTransparency,
        bool containerIdentityMaterial,
        bool? hostReducesTransparency)
    {
        if (!glass.IsVisible)
            return false;

        GlassAppearance.Resolve(glass, hostReducesTransparency, out GlassStyleMode childStyle, out _, out bool childReducesTransparency);
        if (childReducesTransparency != containerReducesTransparency)
            return false;

        if (containerIdentityMaterial && ((byte)childStyle == (byte)GlassStyleMode.Regular || (byte)childStyle == (byte)GlassStyleMode.Clear))
            return false;

        GlassMaterial childMat = GlassAppearance.ApplyStyleMode(glass.Material, childStyle);
        return (byte)childMat.Kind != (byte)GlassKind.Identity;
    }

    /// <inheritdoc />
    protected override Size Arrange(LayoutChildren children, Constraints constraints)
    {
        bool horizontal = _orientation == (byte)Orientation.Horizontal;
        int count = children.Count;
        float mainUsed = 0f;
        float crossMax = 0f;

        for (int i = 0; i < count; i++)
        {
            LayoutChild child = children[i];
            Constraints childConstraints = horizontal
                ? new Constraints(0, float.PositiveInfinity, 0, constraints.MaxHeight)
                : new Constraints(0, constraints.MaxWidth, 0, float.PositiveInfinity);
            Size measured = child.Measure(childConstraints);
            if (horizontal)
            {
                if (i > 0)
                    mainUsed += _gap;
                mainUsed += measured.Width;
                crossMax = MathF.Max(crossMax, measured.Height);
            }
            else
            {
                if (i > 0)
                    mainUsed += _gap;
                mainUsed += measured.Height;
                crossMax = MathF.Max(crossMax, measured.Width);
            }
        }

        Size own = constraints.Constrain(horizontal ? new Size(mainUsed, crossMax) : new Size(crossMax, mainUsed));
        float cursor = 0f;
        for (int i = 0; i < count; i++)
        {
            LayoutChild child = children[i];
            Node node = child.Node;
            Size childSize = child.Size;
            if (i > 0)
                cursor += _gap;

            if (horizontal)
            {
                byte align = (byte)(node.VerticalSelfAlignment ?? _crossAlignment);
                float y = GlassSurfaceNode.ComputeAlignOffset(align, own.Height, childSize.Height);
                child.Place(cursor, y);
                cursor += childSize.Width;
            }
            else
            {
                byte align = (byte)(node.HorizontalSelfAlignment ?? _crossAlignment);
                float x = GlassSurfaceNode.ComputeAlignOffset(align, own.Width, childSize.Width);
                child.Place(x, cursor);
                cursor += childSize.Height;
            }
        }

        return own;
    }

    /// <inheritdoc />
    protected override void PaintContent(PaintContext context)
    {
        GlassAppearance.Resolve(this, context.ReducesTransparency, out GlassStyleMode styleMode, out float tintAmount, out bool reducesTransparency);
        bool containerIdentityMaterial = (byte)_material.Kind == (byte)GlassKind.Identity;
        ReadOnlySpan<Node> children = Children;
        int owned = 0;
        int shapeCount = 0;
        float minX = float.PositiveInfinity;
        float minY = float.PositiveInfinity;
        float maxX = float.NegativeInfinity;
        float maxY = float.NegativeInfinity;
        float minChildDim = float.PositiveInfinity;

        for (int i = 0; i < children.Length && owned < MaxMergedShapes; i++)
        {
            if (children[i] is not GlassSurfaceNode glass || !IsChildEligible(glass, reducesTransparency, containerIdentityMaterial, context.ReducesTransparency))
                continue;

            owned++;
            Rect b = glass.Bounds;
            if (b.Width <= 0 || b.Height <= 0)
                continue;

            float cx = b.X + b.Width * 0.5f;
            float cy = b.Y + b.Height * 0.5f;
            float hw = MathF.Max(b.Width * 0.5f * glass.StretchX, 0.5f);
            float hh = MathF.Max(b.Height * 0.5f * glass.StretchY, 0.5f);
            minChildDim = MathF.Min(minChildDim, MathF.Min(hw * 2f, hh * 2f));

            minX = MathF.Min(minX, cx - hw);
            minY = MathF.Min(minY, cy - hh);
            maxX = MathF.Max(maxX, cx + hw);
            maxY = MathF.Max(maxY, cy + hh);
            shapeCount++;
        }

        if (shapeCount == 0)
            return;

        Theme theme = context.Theme;
        if ((byte)theme.Variant == (byte)ThemeVariant.HighContrast)
        {
            HighContrastColors hc = theme.HighContrastColors;
            int hcOwned = 0;
            for (int i = 0; i < children.Length && hcOwned < MaxMergedShapes; i++)
            {
                if (children[i] is not GlassSurfaceNode glass || !IsChildEligible(glass, reducesTransparency, containerIdentityMaterial, context.ReducesTransparency))
                    continue;

                hcOwned++;
                if (glass.Bounds.Width > 0 && glass.Bounds.Height > 0)
                    context.FillQuad(glass.Bounds, hc.Window, hc.WindowText, new Edges(1f), glass.CornerRadii);
            }
            return;
        }

        GlassMaterial mat = GlassAppearance.ApplyStyleMode(_material, styleMode);
        byte kind = (byte)mat.Kind;
        if (kind == (byte)GlassKind.Identity)
            return;

        bool dark = theme.IsDark;
        if (reducesTransparency)
        {
            int rtOwned = 0;
            for (int i = 0; i < children.Length && rtOwned < MaxMergedShapes; i++)
            {
                if (children[i] is not GlassSurfaceNode glass || !IsChildEligible(glass, reducesTransparency, containerIdentityMaterial, context.ReducesTransparency))
                    continue;

                rtOwned++;
                Rect b = glass.Bounds;
                if (b.Width <= 0 || b.Height <= 0)
                    continue;

                GlassSurfaceNode.ComputeStretchedBounds(b, glass.CornerRadii, glass.StretchX, glass.StretchY, out Rect childBounds, out CornerRadii childRadii);
                GlassSurfaceNode.EmitReducedTransparencyQuad(context, childBounds, childRadii, mat, dark);
            }
            return;
        }

        Color tint = GlassSurfaceNode.ResolveTint(mat, dark);

        if (kind == (byte)GlassKind.Frosted && _mergeRadius <= 0.01f)
        {
            PaintOwnedChildrenIndividual(context, children, mat, tint, dark, reducesTransparency, useAcrylic: false);
            return;
        }

        if (kind == (byte)GlassKind.Acrylic && _mergeRadius <= 0.01f)
        {
            PaintOwnedChildrenIndividual(context, children, mat, tint, dark, reducesTransparency, useAcrylic: context.Supports(GlassShaders.AcrylicShader));
            return;
        }

        if (!context.Supports(GlassShaders.LiquidShader))
        {
            PaintOwnedChildrenIndividual(context, children, mat, tint, dark, reducesTransparency, useAcrylic: false);
            return;
        }

        if (!float.IsFinite(minChildDim))
            minChildDim = 64f;

        float effBlur = GlassSurfaceNode.ComputeEffectiveBlurRadius(mat, minChildDim, dark, tintAmount);
        bool hasBlur = effBlur > 0.05f;
        float veilMode = GlassSurfaceNode.ComputeLiquidVeilMode(mat, minChildDim, dark, tintAmount);
        float chromaScale = GlassSurfaceNode.ComputeLiquidChromaScale(mat, minDim: minChildDim, dark, tintAmount);
        float effBezel = MathF.Max(MathF.Min(mat.BezelWidth, minChildDim * 0.48f), 1f);
        float customTintMix = mat.Tint.A > 0f ? Math.Clamp(mat.TintOpacity * mat.Tint.A, 0f, 1f) : 0f;
        float sampleReach = MathF.Max(mat.RefractionStrength * (1.0f + mat.Dispersion * 0.5f) + 2f, 2f);

        float pad = veilMode > 0.01f ? MathF.Max(_mergeRadius * 0.6f + 4f, 28f) : (_mergeRadius * 0.6f + 4f);
        var layerBounds = new Rect(minX - pad, minY - pad, (maxX - minX) + pad * 2f, (maxY - minY) + pad * 2f);

        float ptrX = 0f;
        float ptrY = 0f;
        float maxGlow = 0f;
        int writtenOwned = 0;
        int written = 0;

        for (int i = 0; i < children.Length && writtenOwned < MaxMergedShapes; i++)
        {
            if (children[i] is not GlassSurfaceNode glass || !IsChildEligible(glass, reducesTransparency, containerIdentityMaterial, context.ReducesTransparency))
                continue;

            writtenOwned++;
            Rect b = glass.Bounds;
            if (b.Width <= 0 || b.Height <= 0)
                continue;

            float cx = (b.X + b.Width * 0.5f) - layerBounds.X;
            float cy = (b.Y + b.Height * 0.5f) - layerBounds.Y;
            float hw = MathF.Max(b.Width * 0.5f * glass.StretchX, 0.5f);
            float hh = MathF.Max(b.Height * 0.5f * glass.StretchY, 0.5f);
            CornerRadii r = GlassSurfaceNode.ClampCornerRadii(glass.CornerRadii, hw * 2f, hh * 2f);

            int pIdx = 4 + written * 2;
            _params[pIdx] = new Vector4(cx, cy, hw, hh);
            _params[pIdx + 1] = new Vector4(r.TopLeft, r.TopRight, r.BottomRight, r.BottomLeft);

            if (glass.PointerGlow > maxGlow)
            {
                maxGlow = glass.PointerGlow;
                ptrX = (b.X + glass.PointerLocal.X) - layerBounds.X;
                ptrY = (b.Y + glass.PointerLocal.Y) - layerBounds.Y;
            }
            written++;
        }

        int paramCount = 4 + written * 2;

        _params[0] = new Vector4(written, _mergeRadius, mat.RefractionStrength, effBezel);
        _params[1] = new Vector4(tint.R, tint.G, tint.B, customTintMix);
        _params[2] = new Vector4(mat.Dispersion, chromaScale, mat.SpecularIntensity, veilMode);
        _params[3] = new Vector4(ptrX, ptrY, mat.Interactive ? maxGlow : 0f, dark ? (2f + tintAmount) : tintAmount);

        if (hasBlur)
        {
            _passes[0] = EffectPass.Blur(effBlur, EffectSource.Backdrop);
            _passes[1] = EffectPass.Shader(GlassShaders.LiquidShader, paramCount: paramCount, input0: EffectSource.Previous, input1: EffectSource.None, sampleReach: sampleReach);
            context.PushLayer(layerBounds, default, _passes.AsSpan(0, 2), _params.AsSpan(0, paramCount), 1f);
        }
        else
        {
            _passes[0] = EffectPass.Shader(GlassShaders.LiquidShader, paramCount: paramCount, input0: EffectSource.Backdrop, input1: EffectSource.None, sampleReach: sampleReach);
            context.PushLayer(layerBounds, default, _passes.AsSpan(0, 1), _params.AsSpan(0, paramCount), 1f);
        }
        context.PopLayer();
    }

    private void PaintOwnedChildrenIndividual(
        PaintContext context,
        ReadOnlySpan<Node> children,
        GlassMaterial mat,
        Color tint,
        bool dark,
        bool containerReducesTransparency,
        bool useAcrylic)
    {
        bool containerIdentityMaterial = (byte)_material.Kind == (byte)GlassKind.Identity;
        int owned = 0;
        for (int i = 0; i < children.Length && owned < MaxMergedShapes; i++)
        {
            if (children[i] is not GlassSurfaceNode glass || !IsChildEligible(glass, containerReducesTransparency, containerIdentityMaterial, context.ReducesTransparency))
                continue;

            owned++;
            Rect b = glass.Bounds;
            if (b.Width <= 0 || b.Height <= 0)
                continue;

            GlassSurfaceNode.ComputeStretchedBounds(b, glass.CornerRadii, glass.StretchX, glass.StretchY, out Rect bounds, out CornerRadii radii);
            if (useAcrylic)
            {
                var ptrRel = new Point(b.X + glass.PointerLocal.X - bounds.X, b.Y + glass.PointerLocal.Y - bounds.Y);
                GlassSurfaceNode.EmitAcrylicShader(context, _passes, _params, bounds, radii, mat, tint, dark, ptrRel, glass.PointerGlow);
            }
            else
            {
                GlassSurfaceNode.EmitFrosted(context, _passes, bounds, radii, mat, tint, dark);
            }
        }
    }
}
