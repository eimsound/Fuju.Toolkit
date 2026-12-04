# Fuju.Glass

Optical glass materials, refractive Liquid Glass, and Fluent Acrylic surfaces for [Fuju](https://github.com/eimsound/Fuju), built on Fuju's multi-pass 2D layer effect chain and shader Contract v1 across Metal, Direct3D 11, Vulkan/GL (wgpu), and WebGPU.

## Quick start

```csharp
using Fuju;
using Fuju.Glass;
using static Fuju.Glass.GlassUI;
using static Fuju.UI;

Node card = GlassSurface(
        Column(
            Text("Liquid Glass").Style(Typography.Subtitle),
            Text("Quarter-circle bezel refraction, chromatic dispersion, and spring physics.")
        ).Padding(20))
    .Material(GlassMaterial.Liquid)
    .Interactive()
    .CornerRadius(20);
```

## Surface presets

- `GlassMaterial.Frosted` — smooth Gaussian backdrop diffusion with subtle neutral glaze and rim highlight.
- `GlassMaterial.Acrylic` — Fluent acrylic (`GlassShaders.AcrylicShader`) with luminosity balance, theme-adaptive tint, procedural monochrome noise grain, and pointer glow.
- `GlassMaterial.Liquid` — optical Liquid Glass (`GlassShaders.LiquidShader`) with quarter-circle bezel normal refraction, blurred + crisp optical layer blending, vibrancy, dual-wall specular rim highlights, and pointer-driven spring deformation.
- `GlassMaterial.Clear` — transparent crystal glass with light diffusion and sharp grazing highlights.
- `GlassMaterial.Prismatic` — high-dispersion refractive lens splitting red, green, and blue wavelengths across the curved bezel.

## Merging glass shapes

Place multiple `GlassSurface` controls inside `GlassContainer(...)`:

```csharp
GlassContainer(
    GlassSurface(Text("Tools")).Padding(14, 10).CornerRadius(18),
    GlassSurface(Text("Inspect")).Padding(14, 10).CornerRadius(18))
    .Material(GlassMaterial.Liquid)
    .MergeRadius(18)
    .Gap(10);
```

`GlassContainer` renders a single combined multi-pass layer that smoothly fuses nearby shapes with polynomial smooth-min SDF blending while keeping child labels sharp and unrefracted above the glass.

## Elastic capsule bar (`GlassSegmentBar`)

```csharp
GlassSegmentBar(() => SelectedTab, i => SelectedTab = i, "Discover", "Explore", "Studio", "Settings");
```

`GlassSegmentBar` implements a dual-state iOS-style Liquid Glass capsule (`glass on glass`):

- **Resting pill ↔ Lifted crystal lens:** At rest, a restrained semi-transparent pill sits embedded inside the base track beneath sharp glyphs; on press, drag, or transition, it smoothly inflates taller than the base track (`CapsuleLift`) and crossfades into a zero-blur, single-pass `LiquidShader` refractive lens rendered above content with bezel chromatic dispersion, stabilized fade, and `_UIFlexInteraction` micro-scale/shift on the base track.
- **Three-part jelly physics & 2D feel:** Click jumps launch a velocity-preserving underdamped spring with a two-stage hold/relax stretch pulse and an underdamped trailing spring (`_trailSpring`) that creates multi-round landing squish-bulge anchored against the leading wall; active dragging uses a compliant liquid-lag lead spring and a fixed-substep second-order viscoelastic resonator that scales steady stretch with drag speed, oscillates smoothly in place upon holding still after motion, applies 2D vertical rubber-band offset follow, and enforces hyperbolic boundary rubber-banding with velocity-projected snapping.
- **Accessibility & fallback:** Honors High Contrast (`Theme.HighContrastColors`), `AnimationClock.ReducesMotion`, RTL layout mirroring, and software/WebGL2 fallback with zero steady-state allocations.

## Accessibility

- **High contrast:** Automatically renders opaque `Theme.HighContrastColors.Window` surfaces with crisp `WindowText` borders.
- **Reduced motion:** Honors `AnimationClock.ReducesMotion`, disabling elastic spring squash/stretch while keeping instant pointer state clear.
- **Software / WebGL2 fallback:** Falls back automatically to built-in backdrop blur or tinted quad surfaces when `PaintContext.Supports(shader)` returns `false`.
