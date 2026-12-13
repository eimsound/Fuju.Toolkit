using System.Numerics;
using Fuju.Input;

namespace Fuju.Glass;

/// <summary>
/// A surface node that renders an optical glass material (<see cref="GlassMaterial"/>) behind its crisp,
/// unrefracted child nodes, with pointer-driven caustic highlights, damped elastic spring physics,
/// High Contrast accessibility fallback, and automatic RTL layout support.
/// </summary>
public sealed class GlassSurfaceNode : Layout, IAnimator
{
    private const float HoverIdleDecaySeconds = 0.22f;

    private readonly EffectPass[] _passes = new EffectPass[2];
    private readonly Vector4[] _params = new Vector4[6];

    private GlassMaterial _material = GlassMaterial.Liquid;
    private Align _itemAlignment = Align.Stretch;
    private Effect? _appearanceEffect;

    // Interactive pointer and damped spring state (updated in Tick; zero steady-state allocations).
    private bool _hovered;
    private bool _pressed;
    private Point _pointerLocal;
    private Point _lastPointerLocal;
    private TimeSpan _lastMoveTime;
    private TimeSpan _lastTickTime;
    private bool _hasMoveTime;
    private bool _hasTickTime;
    private float _idleElapsed;
    private float _glow;
    private float _stretchX = 1f;
    private float _stretchY = 1f;
    private float _stretchVelX;
    private float _stretchVelY;
    private float _impulseX;
    private float _impulseY;
    private bool _animating;

    /// <summary>Creates an empty glass surface with the default <see cref="GlassMaterial.Liquid"/> material.</summary>
    public GlassSurfaceNode()
    {
        AddInteractionFollower(this);
        this.OnPointerPressed(HandlePointerPressed);
        this.OnPointerMoved(HandlePointerMoved);
        this.OnPointerReleased(HandlePointerReleased);
    }

    /// <summary>Creates a glass surface wrapping the supplied child nodes.</summary>
    /// <param name="children">Child nodes rendered unrefracted above the glass surface.</param>
    public GlassSurfaceNode(params ReadOnlySpan<Node> children)
        : this()
    {
        for (int i = 0; i < children.Length; i++)
        {
            Node child = children[i];
            ArgumentNullException.ThrowIfNull(child);
            AddChild(child);
        }
    }

    /// <summary>The optical material specification of this glass surface.</summary>
    public GlassMaterial Material
    {
        get => _material;
        set
        {
            if (_material.Equals(value))
                return;
            _material = value;
            if (!value.Interactive)
                ResetInteractionState();
            InvalidateGlassPaint();
        }
    }

    /// <summary>Default alignment applied to children on both axes when a child does not override its own alignment.</summary>
    public Align ItemAlignment
    {
        get => _itemAlignment;
        set
        {
            if ((byte)value == (byte)_itemAlignment)
                return;
            _itemAlignment = value;
            InvalidateLayout();
        }
    }

    /// <summary>Appends a child node to render above the glass surface.</summary>
    /// <param name="child">The child node to add.</param>
    public void Add(Node child)
    {
        ArgumentNullException.ThrowIfNull(child);
        AddChild(child);
    }

    internal float StretchX => _stretchX;

    internal float StretchY => _stretchY;

    internal float PointerGlow => _glow;

    internal Point PointerLocal => _pointerLocal;

    internal bool IsAnimating => _animating;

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
            if (_animating)
                host.Clock.Add(this);
        }
    }

    /// <inheritdoc />
    protected override void OnUnmount()
    {
        _appearanceEffect?.Dispose();
        _appearanceEffect = null;
        GlassAppearance.Changed -= InvalidateGlassPaint;
        if (WindowHost is { } host)
            host.Clock.Remove(this);
        _animating = false;
        ResetInteractionState();
        base.OnUnmount();
    }

    /// <inheritdoc />
    protected override void OnStateSourceChanged()
    {
        if (!_material.Interactive || !IsEffectivelyEnabled)
            return;

        NodeInteraction state = GetInteraction();
        bool changed = _pressed != state.IsPressed || _hovered != state.IsHovered;
        _pressed = state.IsPressed;
        _hovered = state.IsHovered;
        if (changed)
            _idleElapsed = 0f;

        if (WindowHost is { } host)
            BeginAnimation(host.Clock);

        if (changed)
            InvalidateGlassPaint();
    }

    /// <inheritdoc />
    protected override Size Arrange(LayoutChildren children, Constraints constraints)
    {
        float width = 0;
        float height = 0;
        int count = children.Count;
        bool tightX = constraints.HasBoundedWidth && constraints.MinWidth >= constraints.MaxWidth - 0.01f;
        bool tightY = constraints.HasBoundedHeight && constraints.MinHeight >= constraints.MaxHeight - 0.01f;

        for (int i = 0; i < count; i++)
        {
            LayoutChild child = children[i];
            Node node = child.Node;
            byte alignX = (byte)(node.HorizontalSelfAlignment ?? _itemAlignment);
            byte alignY = (byte)(node.VerticalSelfAlignment ?? _itemAlignment);
            float minW = alignX == (byte)Align.Stretch ? (tightX ? constraints.MaxWidth : constraints.MinWidth) : 0f;
            float minH = alignY == (byte)Align.Stretch ? (tightY ? constraints.MaxHeight : constraints.MinHeight) : 0f;

            Size size = child.Measure(new Constraints(minW, constraints.MaxWidth, minH, constraints.MaxHeight));
            width = MathF.Max(width, size.Width);
            height = MathF.Max(height, size.Height);
        }

        Size own = constraints.Constrain(new Size(width, height));
        for (int i = 0; i < count; i++)
        {
            LayoutChild child = children[i];
            Node node = child.Node;
            byte alignX = (byte)(node.HorizontalSelfAlignment ?? _itemAlignment);
            byte alignY = (byte)(node.VerticalSelfAlignment ?? _itemAlignment);
            Size size = child.Size;
            child.Place(
                ComputeAlignOffset(alignX, own.Width, size.Width),
                ComputeAlignOffset(alignY, own.Height, size.Height));
        }

        return own;
    }

    /// <inheritdoc />
    protected override void PaintContent(PaintContext context)
    {
        if (Parent is GlassContainerNode container && container.OwnsGlassSurface(this, context.ReducesTransparency))
            return;

        Size size = Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0)
            return;

        Theme theme = context.Theme;
        if ((byte)theme.Variant == (byte)ThemeVariant.HighContrast)
        {
            HighContrastColors hc = theme.HighContrastColors;
            context.FillQuad(new Rect(0, 0, size.Width, size.Height), hc.Window, hc.WindowText, new Edges(1f), CornerRadii);
            return;
        }

        bool dark = theme.IsDark;
        GlassAppearance.Resolve(this, context.ReducesTransparency, out GlassStyleMode styleMode, out float tintAmount, out bool reducesTransparency);
        GlassMaterial mat = GlassAppearance.ApplyStyleMode(_material, styleMode);
        if ((byte)mat.Kind == (byte)GlassKind.Identity)
            return;

        ComputeStretchedBounds(new Rect(0, 0, size.Width, size.Height), CornerRadii, _stretchX, _stretchY, out Rect bounds, out CornerRadii radii);
        if (reducesTransparency)
        {
            EmitReducedTransparencyQuad(context, bounds, radii, mat, dark);
            return;
        }

        Color tint = ResolveTint(mat, dark);
        var ptrRel = new Point(_pointerLocal.X - bounds.X, _pointerLocal.Y - bounds.Y);
        EmitMaterialLayer(context, _passes, _params, bounds, radii, mat, tint, dark, ptrRel, _glow, tintAmount: tintAmount);
    }

    /// <summary>Advances the interactive caustic highlight and elastic squash/stretch spring.</summary>
    public bool Tick(TimeSpan now, bool reduceMotion)
    {
        if (!_animating)
            return false;

        float dt;
        if (!_hasTickTime || now < _lastTickTime)
        {
            _lastTickTime = now;
            _hasTickTime = true;
            dt = 1f / 60f;
        }
        else if (now == _lastTickTime)
        {
            return true;
        }
        else
        {
            dt = Math.Clamp((float)(now - _lastTickTime).TotalSeconds, 0.001f, 0.05f);
            _lastTickTime = now;
        }

        if (!_material.Interactive || !IsEffectivelyEnabled)
        {
            _hovered = false;
            _pressed = false;
        }
        else if (!_pressed && _hovered)
        {
            _idleElapsed += dt;
            if (_idleElapsed > HoverIdleDecaySeconds)
                _hovered = false;
        }

        float targetGlow = _pressed ? 1.0f : (_hovered ? 0.55f : 0f);
        if (reduceMotion)
        {
            _glow = targetGlow;
            _stretchX = 1f;
            _stretchY = 1f;
            _stretchVelX = 0f;
            _stretchVelY = 0f;
            _impulseX = 0f;
            _impulseY = 0f;
            _animating = _hovered || _pressed;
            InvalidateGlassPaint();
            return _animating;
        }

        float glowRate = MathF.Min(1f, dt * 14f);
        _glow += (targetGlow - _glow) * glowRate;

        float elastic = Math.Clamp(_material.ElasticScale, 0f, 0.35f);
        float pressExpand = _pressed ? elastic : (_hovered ? elastic * 0.25f : 0f);
        float targetX = 1f + pressExpand + _impulseX * elastic;
        float targetY = 1f + pressExpand + _impulseY * elastic;

        _impulseX *= MathF.Exp(-dt * 12f);
        _impulseY *= MathF.Exp(-dt * 12f);

        // Underdamped spring: stiffness = 280, damping = 18.
        const float stiffness = 280f;
        const float damping = 18f;
        _stretchVelX += ((targetX - _stretchX) * stiffness - _stretchVelX * damping) * dt;
        _stretchVelY += ((targetY - _stretchY) * stiffness - _stretchVelY * damping) * dt;
        _stretchX += _stretchVelX * dt;
        _stretchY += _stretchVelY * dt;

        InvalidateGlassPaint();

        bool settled =
            !_hovered &&
            !_pressed &&
            MathF.Abs(_glow) < 0.004f &&
            MathF.Abs(_stretchX - 1f) < 0.0008f &&
            MathF.Abs(_stretchY - 1f) < 0.0008f &&
            MathF.Abs(_stretchVelX) < 0.005f &&
            MathF.Abs(_stretchVelY) < 0.005f;

        if (settled)
        {
            _glow = 0f;
            _stretchX = 1f;
            _stretchY = 1f;
            _stretchVelX = 0f;
            _stretchVelY = 0f;
            _impulseX = 0f;
            _impulseY = 0f;
            _hasTickTime = false;
            _idleElapsed = 0f;
            _animating = false;
            return false;
        }

        return true;
    }

    private void HandlePointerPressed(PointerEventArgs e)
    {
        if (!_material.Interactive)
            return;

        _pressed = true;
        _hovered = true;
        _idleElapsed = 0f;
        _pointerLocal = e.Position;
        _lastPointerLocal = e.Position;
        _lastMoveTime = GlassPointerTime.Now(e.Window);
        _hasMoveTime = true;
        BeginAnimation(e.Window.Clock);
        InvalidateGlassPaint();
    }

    private void HandlePointerMoved(PointerEventArgs e)
    {
        if (!_material.Interactive)
            return;

        TimeSpan now = GlassPointerTime.Now(e.Window);
        if (_hovered && _hasMoveTime && now > _lastMoveTime)
        {
            float dt = Math.Max((float)(now - _lastMoveTime).TotalSeconds, 0.004f);
            float vx = (e.Position.X - _lastPointerLocal.X) / dt;
            float vy = (e.Position.Y - _lastPointerLocal.Y) / dt;
            float bias = Math.Clamp((MathF.Abs(vx) - MathF.Abs(vy)) / 1200f, -0.75f, 0.75f);
            _impulseX = bias;
            _impulseY = -bias * 0.75f;
        }

        _hovered = true;
        _idleElapsed = 0f;
        _pointerLocal = e.Position;
        _lastPointerLocal = e.Position;
        _lastMoveTime = now;
        _hasMoveTime = true;
        BeginAnimation(e.Window.Clock);
        InvalidateGlassPaint();
    }

    private void HandlePointerReleased(PointerEventArgs e)
    {
        if (!_material.Interactive)
            return;

        _pressed = false;
        _idleElapsed = 0f;
        _pointerLocal = e.Position;
        _lastMoveTime = GlassPointerTime.Now(e.Window);
        _hasMoveTime = true;
        BeginAnimation(e.Window.Clock);
        InvalidateGlassPaint();
    }

    private void InvalidateGlassPaint()
    {
        InvalidatePaint();
        if (Parent is GlassContainerNode container)
            container.InvalidateGlassPaint();
    }

    private void BeginAnimation(AnimationClock clock)
    {
        if (clock.ReducesMotion)
        {
            _stretchX = 1f;
            _stretchY = 1f;
            _stretchVelX = 0f;
            _stretchVelY = 0f;
            _impulseX = 0f;
            _impulseY = 0f;
            _glow = _pressed ? 1.0f : (_hovered ? 0.55f : 0f);
            _hasTickTime = false;
            _animating = false;
            return;
        }

        if (!_animating)
        {
            _animating = true;
            _lastTickTime = clock.Now;
            _hasTickTime = true;
            clock.Add(this);
        }
    }

    private void ResetInteractionState()
    {
        _hovered = false;
        _pressed = false;
        _hasMoveTime = false;
        _hasTickTime = false;
        _idleElapsed = 0f;
        _glow = 0f;
        _stretchX = 1f;
        _stretchY = 1f;
        _stretchVelX = 0f;
        _stretchVelY = 0f;
        _impulseX = 0f;
        _impulseY = 0f;
    }

    internal static void ComputeStretchedBounds(
        Rect layoutBounds,
        CornerRadii cornerRadii,
        float stretchX,
        float stretchY,
        out Rect bounds,
        out CornerRadii radii)
    {
        float cx = layoutBounds.X + layoutBounds.Width * 0.5f;
        float cy = layoutBounds.Y + layoutBounds.Height * 0.5f;
        float halfW = MathF.Max(layoutBounds.Width * 0.5f * stretchX, 0.5f);
        float halfH = MathF.Max(layoutBounds.Height * 0.5f * stretchY, 0.5f);
        bounds = new Rect(cx - halfW, cy - halfH, halfW * 2f, halfH * 2f);
        radii = ClampCornerRadii(cornerRadii, bounds.Width, bounds.Height);
    }

    internal static void EmitAcrylicShader(
        PaintContext context,
        Span<EffectPass> passes,
        Span<Vector4> parameters,
        Rect bounds,
        CornerRadii radii,
        GlassMaterial mat,
        Color tint,
        bool dark,
        Point pointerRelativeToBounds,
        float glow,
        float opacity = 1f)
    {
        float clampedOpacity = Math.Clamp(opacity, 0f, 1f);
        if (clampedOpacity <= 0.001f)
            return;

        passes[0] = EffectPass.Blur(mat.BlurRadius, EffectSource.Backdrop);
        passes[1] = EffectPass.Shader(GlassShaders.AcrylicShader, paramCount: 3, input0: EffectSource.Previous);

        parameters[0] = new Vector4(tint.R, tint.G, tint.B, Math.Clamp(mat.TintOpacity, 0f, 1f));
        parameters[1] = new Vector4(dark ? 0.25f : 0.35f, mat.Vibrancy, mat.NoiseOpacity, mat.SpecularIntensity);
        parameters[2] = new Vector4(pointerRelativeToBounds.X, pointerRelativeToBounds.Y, glow, mat.Interactive ? 1f : 0f);

        context.PushLayer(bounds, radii, passes.Slice(0, 2), parameters.Slice(0, 3), clampedOpacity);
        context.PopLayer();
    }

    internal static void EmitReducedTransparencyQuad(
        PaintContext context,
        Rect bounds,
        CornerRadii radii,
        GlassMaterial mat,
        bool dark)
    {
        // Ours: neutral opaque surface tones when accessibility Reduce Transparency is enabled.
        Color baseFill = dark ? Color.Rgb(38, 40, 46) : Color.Rgb(242, 243, 246);
        Color fill = baseFill;
        if (mat.Tint.A > 0f)
        {
            float mix = Math.Clamp(0.35f * mat.Tint.A, 0f, 1f);
            fill = new Color(
                baseFill.R + (mat.Tint.R - baseFill.R) * mix,
                baseFill.G + (mat.Tint.G - baseFill.G) * mix,
                baseFill.B + (mat.Tint.B - baseFill.B) * mix,
                1f);
        }

        Color border = dark
            ? Color.White with { A = 0.16f }
            : Color.Black with { A = 0.14f };
        context.FillQuad(bounds, fill, border, new Edges(1f), radii);
    }

    internal static void EmitMaterialLayer(
        PaintContext context,
        Span<EffectPass> passes,
        Span<Vector4> parameters,
        Rect bounds,
        CornerRadii radii,
        GlassMaterial mat,
        Color tint,
        bool dark,
        Point pointerRelativeToBounds,
        float glow,
        float opacity = 1f,
        float tintAmount = GlassAppearance.DefaultTintAmount)
    {
        byte kind = (byte)mat.Kind;
        if (kind == (byte)GlassKind.Identity)
            return;

        if (kind == (byte)GlassKind.Frosted)
        {
            EmitFrosted(context, passes, bounds, radii, mat, tint, dark, opacity);
            return;
        }

        if (kind == (byte)GlassKind.Acrylic)
        {
            if (context.Supports(GlassShaders.AcrylicShader))
                EmitAcrylicShader(context, passes, parameters, bounds, radii, mat, tint, dark, pointerRelativeToBounds, glow, opacity);
            else
                EmitFrosted(context, passes, bounds, radii, mat, tint, dark, opacity);
            return;
        }

        if (context.Supports(GlassShaders.LiquidShader))
            EmitLiquidShader(context, passes, parameters, bounds, radii, mat, tint, dark, pointerRelativeToBounds, glow, opacity, tintAmount);
        else
            EmitFrosted(context, passes, bounds, radii, mat, tint, dark, opacity);
    }

    internal static void EmitLiquidShader(
        PaintContext context,
        Span<EffectPass> passes,
        Span<Vector4> parameters,
        Rect bounds,
        CornerRadii radii,
        GlassMaterial mat,
        Color tint,
        bool dark,
        Point pointerRelativeToBounds,
        float glow,
        float opacity = 1f,
        float tintAmount = GlassAppearance.DefaultTintAmount)
    {
        float clampedOpacity = Math.Clamp(opacity, 0f, 1f);
        if (clampedOpacity <= 0.001f)
            return;

        float clampedTint = GlassAppearance.ClampTintAmount(tintAmount);
        float minDim = MathF.Min(bounds.Width, bounds.Height);
        float effBlur = ComputeEffectiveBlurRadius(mat, minDim, dark, clampedTint);
        bool hasBlur = effBlur > 0.05f;
        float veilMode = ComputeLiquidVeilMode(mat, minDim, dark, clampedTint);
        float chromaScale = ComputeLiquidChromaScale(mat, minDim, dark, clampedTint);
        float customTintMix = mat.Tint.A > 0f ? Math.Clamp(mat.TintOpacity * mat.Tint.A, 0f, 1f) : 0f;
        float effBezel = MathF.Max(MathF.Min(mat.BezelWidth, minDim * 0.48f), 1f);
        float sampleReach = MathF.Max(mat.RefractionStrength * (1.0f + mat.Dispersion * 0.5f) + 2f, 2f);

        Rect layerBounds;
        CornerRadii layerRadii;
        float cx;
        float cy;
        float ptrX;
        float ptrY;
        if (veilMode > 0.01f)
        {
            layerBounds = new Rect(bounds.X - 24f, bounds.Y - 20f, bounds.Width + 48f, bounds.Height + 48f);
            layerRadii = default;
            cx = (bounds.X - layerBounds.X) + bounds.Width * 0.5f;
            cy = (bounds.Y - layerBounds.Y) + bounds.Height * 0.5f;
            ptrX = pointerRelativeToBounds.X + (bounds.X - layerBounds.X);
            ptrY = pointerRelativeToBounds.Y + (bounds.Y - layerBounds.Y);
        }
        else
        {
            layerBounds = bounds;
            layerRadii = radii;
            cx = bounds.Width * 0.5f;
            cy = bounds.Height * 0.5f;
            ptrX = pointerRelativeToBounds.X;
            ptrY = pointerRelativeToBounds.Y;
        }

        parameters[0] = new Vector4(1f, 0f, mat.RefractionStrength, effBezel);
        parameters[1] = new Vector4(tint.R, tint.G, tint.B, customTintMix);
        parameters[2] = new Vector4(mat.Dispersion, chromaScale, mat.SpecularIntensity, veilMode);
        parameters[3] = new Vector4(ptrX, ptrY, mat.Interactive ? glow : 0f, dark ? (2f + clampedTint) : clampedTint);
        parameters[4] = new Vector4(cx, cy, bounds.Width * 0.5f, bounds.Height * 0.5f);
        parameters[5] = new Vector4(radii.TopLeft, radii.TopRight, radii.BottomRight, radii.BottomLeft);

        if (hasBlur)
        {
            passes[0] = EffectPass.Blur(effBlur, EffectSource.Backdrop);
            passes[1] = EffectPass.Shader(GlassShaders.LiquidShader, paramCount: 6, input0: EffectSource.Previous, input1: EffectSource.None, sampleReach: sampleReach);
            context.PushLayer(layerBounds, layerRadii, passes.Slice(0, 2), parameters.Slice(0, 6), clampedOpacity);
        }
        else
        {
            passes[0] = EffectPass.Shader(GlassShaders.LiquidShader, paramCount: 6, input0: EffectSource.Backdrop, input1: EffectSource.None, sampleReach: sampleReach);
            context.PushLayer(layerBounds, layerRadii, passes.Slice(0, 1), parameters.Slice(0, 6), clampedOpacity);
        }
        context.PopLayer();
    }

    internal static void EmitLiquidLensLayer(
        PaintContext context,
        EffectPass[] passesBuffer,
        Vector4[] paramsBuffer,
        Rect lensRect,
        in GlassMaterial material,
        Color tint,
        bool dark,
        Point pointerLocalInBar,
        float glow,
        float lift,
        float lensOpacity)
    {
        float clampedOpacity = Math.Clamp(lensOpacity, 0f, 1f);
        if (clampedOpacity <= 0.001f)
            return;

        if (!context.Supports(GlassShaders.LiquidLensShader))
        {
            CornerRadii fallbackRadii = ClampCornerRadii(
                new CornerRadii(MathF.Min(lensRect.Width, lensRect.Height) * 0.5f),
                lensRect.Width,
                lensRect.Height);
            EmitFrosted(context, passesBuffer, lensRect, fallbackRadii, material, tint, dark, clampedOpacity);
            return;
        }

        float safeLift = MathF.Max(lift, 0f);
        float hy = MathF.Max(lensRect.Height * 0.5f, 1f);
        float archExtraY = MathF.Ceiling(hy * 0.08f) + 2f;
        var lensVisualBounds = new Rect(
            lensRect.X - 16f,
            lensRect.Y - archExtraY - 14f,
            lensRect.Width + 32f,
            lensRect.Height + archExtraY * 2f + 32f);

        float bezelX = Math.Clamp(hy * 0.50f, 12f, 26f);
        float bezelY = Math.Clamp(hy * 0.22f, 6f, 12f);
        float refractX = Math.Clamp(hy * 0.50f, 12f, 26f) * safeLift;
        float refractY = Math.Clamp(hy * 0.18f, 5f, 10f) * safeLift;
        float sampleReach = MathF.Ceiling(MathF.Max(refractX * 1.6f, hy * 0.35f) + 6f);

        paramsBuffer[0] = new Vector4(
            (lensRect.X - lensVisualBounds.X) + lensRect.Width * 0.5f,
            (lensRect.Y - lensVisualBounds.Y) + lensRect.Height * 0.5f,
            lensRect.Width * 0.5f,
            lensRect.Height * 0.5f);
        paramsBuffer[1] = new Vector4(bezelX, bezelY, refractX, refractY);
        paramsBuffer[2] = new Vector4(0.30f * safeLift, 0.35f, 0.075f * safeLift, 0.55f * safeLift);
        paramsBuffer[3] = new Vector4(clampedOpacity, dark ? 1f : 0f, material.Vibrancy, material.SpecularIntensity);
        paramsBuffer[4] = new Vector4(tint.R, tint.G, tint.B, Math.Clamp(material.TintOpacity, 0f, 1f));
        paramsBuffer[5] = new Vector4(
            pointerLocalInBar.X - lensVisualBounds.X,
            pointerLocalInBar.Y - lensVisualBounds.Y,
            glow,
            material.Interactive ? 1f : 0f);

        passesBuffer[0] = EffectPass.Shader(
            GlassShaders.LiquidLensShader,
            paramCount: 6,
            input0: EffectSource.Backdrop,
            input1: EffectSource.None,
            sampleReach: sampleReach);
        context.PushLayer(lensVisualBounds, default, passesBuffer.AsSpan(0, 1), paramsBuffer.AsSpan(0, 6), opacity: 1f);
        context.PopLayer();
    }

    internal static void EmitFrosted(
        PaintContext context,
        Span<EffectPass> passes,
        Rect bounds,
        CornerRadii radii,
        GlassMaterial mat,
        Color tint,
        bool dark,
        float opacity = 1f)
    {
        float clampedOpacity = Math.Clamp(opacity, 0f, 1f);
        if (clampedOpacity <= 0.001f)
            return;

        if (mat.BlurRadius > 0.05f)
        {
            passes[0] = EffectPass.Blur(mat.BlurRadius * clampedOpacity, EffectSource.Backdrop);
            context.PushLayer(bounds, radii, passes.Slice(0, 1), default, clampedOpacity);
            context.PopLayer();
        }

        Color veil = tint with { A = Math.Clamp(mat.TintOpacity, 0.04f, 0.92f) * clampedOpacity };
        float borderAlpha = Math.Clamp((dark ? 0.16f : 0.45f) * mat.SpecularIntensity, 0f, 0.85f) * clampedOpacity;
        Color border = Color.White with { A = borderAlpha };
        context.FillQuad(bounds, veil, border, new Edges(1f), radii);
    }

    internal static Color ResolveTint(GlassMaterial mat, bool dark)
    {
        if (mat.Tint.A > 0f)
            return mat.Tint;

        byte kind = (byte)mat.Kind;
        if (kind == (byte)GlassKind.Clear)
        {
            // Ours: macOS 27 Clear glass tint is theme-invariant between Light and Dark modes.
            return new Color(0.98f, 0.99f, 1.0f, 1f);
        }

        if (dark)
        {
            // Ours: default neutral dark-mode glass tint when no explicit Tint color is supplied.
            return kind == (byte)GlassKind.Acrylic
                ? new Color(0.12f, 0.13f, 0.16f, 1f)
                : new Color(0.14f, 0.16f, 0.21f, 1f);
        }

        // Ours: default neutral light-mode glass tint when no explicit Tint color is supplied.
        return kind == (byte)GlassKind.Acrylic
            ? new Color(0.96f, 0.97f, 0.99f, 1f)
            : new Color(0.97f, 0.99f, 1.0f, 1f);
    }

    internal static float ComputeEffectiveBlurRadius(GlassMaterial mat, float minDim, bool dark) =>
        ComputeEffectiveBlurRadius(mat, minDim, dark, GlassAppearance.DefaultTintAmount);

    internal static float ComputeEffectiveBlurRadius(GlassMaterial mat, float minDim, bool dark, float tintAmount)
    {
        if (mat.BlurRadius <= 0.05f || (byte)mat.Kind == (byte)GlassKind.Identity)
            return 0f;
        if ((byte)mat.Kind == (byte)GlassKind.Clear)
            return mat.BlurRadius;
        float sizeT = Math.Clamp((minDim - 52f) / 96f, 0f, 1f);
        float baseScale = dark ? (0.50f + 0.62f * sizeT) : (0.46f + 0.54f * sizeT);
        float delta = GlassAppearance.ClampTintAmount(tintAmount) - 0.5f;
        float pillSlope = dark ? (delta >= 0f ? 0.76f : 0.46f) : 0.48f;
        float cardSlope = 0.32f;
        float tintScale = 1f + delta * (pillSlope + (cardSlope - pillSlope) * sizeT);
        return MathF.Max(0f, mat.BlurRadius * baseScale * tintScale);
    }

    internal static float ComputeLiquidVeilMode(GlassMaterial mat, float minDim, bool dark) =>
        ComputeLiquidVeilMode(mat, minDim, dark, GlassAppearance.DefaultTintAmount);

    internal static float ComputeLiquidVeilMode(GlassMaterial mat, float minDim, bool dark, float tintAmount)
    {
        byte kind = (byte)mat.Kind;
        if (kind == (byte)GlassKind.Identity)
            return 0f;
        if (kind == (byte)GlassKind.Clear)
            return -1f; // Clear sentinel: Clear optical curve, bright rim, and zero outer shadow
        float sizeT = Math.Clamp((minDim - 52f) / 96f, 0f, 1f);
        float clampedTint = GlassAppearance.ClampTintAmount(tintAmount);
        float hiD = dark ? Math.Clamp((clampedTint - 0.5f) * 2f, 0f, 1f) : 0f;
        float baseVeil = dark ? (0.64f + 0.36f * sizeT) : (0.78f + 0.22f * sizeT);
        if (dark && hiD > 0f)
            baseVeil += (1f - baseVeil) * hiD * 0.55f;
        float opacityFactor = Math.Clamp(mat.TintOpacity / 0.22f, 0f, 1.5f);
        return Math.Clamp(baseVeil * opacityFactor, 0f, 1f);
    }

    internal static float ComputeLiquidChromaScale(GlassMaterial mat, float minDim) =>
        ComputeLiquidChromaScale(mat, minDim, dark: false, GlassAppearance.DefaultTintAmount);

    internal static float ComputeLiquidChromaScale(GlassMaterial mat, float minDim, bool dark, float tintAmount)
    {
        byte kind = (byte)mat.Kind;
        if (kind == (byte)GlassKind.Identity)
            return 1f;
        if (kind == (byte)GlassKind.Clear)
            return mat.Vibrancy;
        float sizeT = Math.Clamp((minDim - 52f) / 96f, 0f, 1f);
        float t = GlassAppearance.ClampTintAmount(tintAmount);
        float baseChroma = mat.Vibrancy * (0.84f + 0.12f * (1f - sizeT));
        float tintFactor = dark
            ? (t <= 0.5f ? 1f + (0.5f - t) * 0.16f * sizeT : 1f - (t - 0.5f) * 0.88f)
            : (t <= 0.5f ? 1.20f - 0.40f * t : 1.00f - 0.58f * (t - 0.5f));
        return MathF.Max(0.1f, baseChroma * tintFactor);
    }

    internal static CornerRadii ClampCornerRadii(CornerRadii radii, float width, float height)
    {
        float max = MathF.Max(0f, MathF.Min(width, height) * 0.5f);
        return new CornerRadii(
            Math.Clamp(radii.TopLeft, 0f, max),
            Math.Clamp(radii.TopRight, 0f, max),
            Math.Clamp(radii.BottomRight, 0f, max),
            Math.Clamp(radii.BottomLeft, 0f, max));
    }

    internal static float ComputeAlignOffset(byte align, float available, float item)
    {
        if (align == (byte)Align.Center)
            return MathF.Max(0f, (available - item) * 0.5f);
        if (align == (byte)Align.End)
            return MathF.Max(0f, available - item);
        return 0f;
    }
}
