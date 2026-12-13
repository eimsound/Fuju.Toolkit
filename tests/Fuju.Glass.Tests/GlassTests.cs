using System.Text;
using Fuju.Accessibility;
using Fuju.Graphics;
using Fuju.Platform;
using Fuju.Testing;
using Fuju.Theming;
using static Fuju.Glass.GlassUI;
using static Fuju.UI;

namespace Fuju.Glass.Tests;

[TestClass]
[DoNotParallelize]
public sealed class GlassTests
{
    private static Node SolidBox(float width, float height, Color color) =>
        Column().Width(width).Height(height).Background(color);

    private static Node SizedBox(float width, float height) =>
        Column().Width(width).Height(height);
    [TestMethod]
    public void MaterialPresetsHaveDistinctOpticalPropertiesAndValueEquality()
    {
        GlassMaterial frosted = GlassMaterial.Frosted;
        GlassMaterial acrylic = GlassMaterial.Acrylic;
        GlassMaterial liquid = GlassMaterial.Liquid;
        GlassMaterial clear = GlassMaterial.Clear;
        GlassMaterial prismatic = GlassMaterial.Prismatic;

        Assert.AreEqual(GlassKind.Frosted, frosted.Kind);
        Assert.AreEqual(GlassKind.Acrylic, acrylic.Kind);
        Assert.AreEqual(GlassKind.Liquid, liquid.Kind);
        Assert.AreEqual(GlassKind.Clear, clear.Kind);
        Assert.AreEqual(GlassKind.Prismatic, prismatic.Kind);

        Assert.IsTrue(acrylic.NoiseOpacity > 0f);
        Assert.IsTrue(liquid.RefractionStrength > 0f);
        Assert.IsTrue(clear.BlurRadius < liquid.BlurRadius);
        Assert.IsTrue(prismatic.Dispersion > liquid.Dispersion);
        Assert.AreEqual(0f, liquid.Dispersion);
        Assert.AreEqual(0f, clear.Dispersion);
        Assert.IsTrue(prismatic.Dispersion > 0f);

        GlassMaterial custom = liquid.WithTint(Color.Rgb(40, 140, 240)).WithTintOpacity(0.32f);
        GlassMaterial same = liquid.WithTint(Color.Rgb(40, 140, 240)).WithTintOpacity(0.32f);
        Assert.AreEqual(custom, same);
        Assert.AreEqual(custom.GetHashCode(), same.GetHashCode());
        Assert.AreNotEqual(custom, liquid);
        Assert.IsTrue(custom == same);
        Assert.IsTrue(custom != liquid);
    }

    [TestMethod]
    public void MacOs27ParityHelpersAndLayerBindingsMatchSpec()
    {
        try
        {
            GlassAppearance.Reset();
            GlassAppearance.SystemTintReaderForTests = static () => null;
            GlassAppearance.SystemReduceTransparencyReaderForTests = static () => false;

            Assert.AreEqual(
                GlassSurfaceNode.ResolveTint(GlassMaterial.Clear, true),
                GlassSurfaceNode.ResolveTint(GlassMaterial.Clear, false));

            float pillBlur = GlassSurfaceNode.ComputeEffectiveBlurRadius(GlassMaterial.Liquid, 56f, false);
            float cardBlur = GlassSurfaceNode.ComputeEffectiveBlurRadius(GlassMaterial.Liquid, 210f, false);
            Assert.IsTrue(pillBlur < cardBlur, $"Expected size-adaptive Liquid blur on pill ({pillBlur}) < card ({cardBlur}).");

            float clearPillBlur = GlassSurfaceNode.ComputeEffectiveBlurRadius(GlassMaterial.Clear, 56f, false);
            float clearCardBlur = GlassSurfaceNode.ComputeEffectiveBlurRadius(GlassMaterial.Clear, 210f, false);
            Assert.AreEqual(clearPillBlur, clearCardBlur);

            var shaderOptions = new TestOptions { CreateRenderer = static () => new EffectCapableRenderer() };

            using (var uiLiquid = UITest.Mount(
                () => Stack(
                    GlassSurface(SizedBox(340, 210)).Material(GlassMaterial.Liquid).CornerRadius(24).Width(340).Height(210)
                        .AlignSelf(Align.Center, Align.Center))
                    .Width(420).Height(300),
                new Size(420, 300),
                shaderOptions))
            {
                uiLiquid.Capture();
                Assert.AreEqual(1, uiLiquid.Scene.LayerComposites.Length);
                Assert.AreEqual(388f, uiLiquid.Scene.LayerComposites[0].Bounds.Width, 0.5f);
                Assert.AreEqual(258f, uiLiquid.Scene.LayerComposites[0].Bounds.Height, 0.5f);
                LayerEffectData effect = uiLiquid.Scene.LayerEffects[(int)uiLiquid.Scene.LayerComposites[0].Effect - 1];
                SceneEffectPass shaderPass = uiLiquid.Scene.EffectPasses[effect.PassStart + effect.PassCount - 1];
                Assert.AreSame(GlassShaders.LiquidShader, shaderPass.Shader);
                Assert.AreEqual(EffectSource.Pass(0), shaderPass.Input0);
                Assert.AreEqual(EffectSource.None, shaderPass.Input1);
                System.Numerics.Vector4 lightPtr = uiLiquid.Scene.EffectParameters[shaderPass.ParamStart + 3];
                Assert.AreEqual(GlassAppearance.DefaultTintAmount, lightPtr.W, 0.001f);
            }

            using (var uiLiquidDark = UITest.Mount(
                () => Stack(
                    GlassSurface(SizedBox(340, 210)).Material(GlassMaterial.Liquid).CornerRadius(24).Width(340).Height(210)
                        .AlignSelf(Align.Center, Align.Center))
                    .Width(420).Height(300)
                    .Theme(Theme.Dark),
                new Size(420, 300),
                shaderOptions))
            {
                uiLiquidDark.Capture();
                LayerEffectData effect = uiLiquidDark.Scene.LayerEffects[(int)uiLiquidDark.Scene.LayerComposites[0].Effect - 1];
                SceneEffectPass shaderPass = uiLiquidDark.Scene.EffectPasses[effect.PassStart + effect.PassCount - 1];
                System.Numerics.Vector4 darkPtr = uiLiquidDark.Scene.EffectParameters[shaderPass.ParamStart + 3];
                Assert.AreEqual(2f + GlassAppearance.DefaultTintAmount, darkPtr.W, 0.001f);
            }

            using (var uiClear = UITest.Mount(
                () => Stack(
                    GlassSurface(SizedBox(340, 210)).Material(GlassMaterial.Clear).CornerRadius(24).Width(340).Height(210)
                        .AlignSelf(Align.Center, Align.Center))
                    .Width(420).Height(300),
                new Size(420, 300),
                shaderOptions))
            {
                uiClear.Capture();
                Assert.AreEqual(1, uiClear.Scene.LayerComposites.Length);
                Assert.AreEqual(340f, uiClear.Scene.LayerComposites[0].Bounds.Width, 0.5f);
                LayerEffectData effect = uiClear.Scene.LayerEffects[(int)uiClear.Scene.LayerComposites[0].Effect - 1];
                SceneEffectPass shaderPass = uiClear.Scene.EffectPasses[effect.PassStart + effect.PassCount - 1];
                Assert.AreSame(GlassShaders.LiquidShader, shaderPass.Shader);
                Assert.AreEqual(EffectSource.Pass(0), shaderPass.Input0);
                Assert.AreEqual(EffectSource.None, shaderPass.Input1);
                System.Numerics.Vector4 clearP2 = uiClear.Scene.EffectParameters[shaderPass.ParamStart + 2];
                Assert.AreEqual(-1f, clearP2.W, 0.001f);
            }
        }
        finally
        {
            GlassAppearance.Reset();
        }
    }

    [TestMethod]
    public void GlassAppearanceSystemValuesAreHonoredWhenOverridesAreNull()
    {
        var shaderOptions = new TestOptions { CreateRenderer = static () => new EffectCapableRenderer() };
        try
        {
            GlassAppearance.Reset();
            bool reduce = false;
            GlassAppearance.SystemTintReaderForTests = static () => 0.82f;
            GlassAppearance.SystemReduceTransparencyReaderForTests = () => reduce;

            Assert.IsNull(GlassAppearance.TintAmount);
            Assert.IsNull(GlassAppearance.ReducesTransparency);

            using var ui = UITest.Mount(() =>
                Stack(
                    GlassSurface(SizedBox(180, 64)).Material(GlassMaterial.Liquid).Width(180).Height(64).CornerRadius(18))
                .Width(240).Height(120),
                new Size(240, 120),
                shaderOptions);

            ui.Capture();
            Assert.AreEqual(1, ui.Scene.LayerComposites.Length);
            LayerEffectData effect = ui.Scene.LayerEffects[(int)ui.Scene.LayerComposites[0].Effect - 1];
            SceneEffectPass shaderPass = ui.Scene.EffectPasses[effect.PassStart + effect.PassCount - 1];
            Assert.AreEqual(0.82f, ui.Scene.EffectParameters[shaderPass.ParamStart + 3].W, 0.001f);

            reduce = true;
            GlassAppearance.RefreshFromSystem();
            ui.Capture();
            Assert.AreEqual(0, ui.Scene.LayerComposites.Length);
            Assert.AreEqual(1, ui.Scene.Quads.Length);
            Assert.AreEqual(1f, ui.Scene.Quads[0].Background.A, 0.001f);
        }
        finally
        {
            GlassAppearance.Reset();
        }
    }

    [TestMethod]
    public void BuiltInShadersImplementContractV1AcrossWgslMslAndHlsl()
    {
        EffectShader[] shaders = [GlassShaders.AcrylicShader, GlassShaders.LiquidShader, GlassShaders.LiquidLensShader];
        for (int i = 0; i < shaders.Length; i++)
        {
            EffectShader shader = shaders[i];
            Assert.AreEqual(EffectShader.CurrentContract, shader.Contract);
            Assert.IsFalse(shader.Wgsl.IsEmpty);
            Assert.IsFalse(shader.Msl.IsEmpty);
            Assert.IsFalse(shader.Hlsl.IsEmpty);

            string wgsl = Encoding.UTF8.GetString(shader.Wgsl);
            string msl = Encoding.UTF8.GetString(shader.Msl);
            string hlsl = Encoding.UTF8.GetString(shader.Hlsl);

            StringAssert.Contains(wgsl, "fn fuju_effect(input: EffectInput) -> vec4<f32>");
            StringAssert.Contains(msl, "float4 fuju_effect(EffectInput input)");
            StringAssert.Contains(hlsl, "float4 fuju_effect(EffectInput input)");
        }
    }

    [TestMethod]
    [DataRow(GlassKind.Frosted)]
    [DataRow(GlassKind.Acrylic)]
    [DataRow(GlassKind.Liquid)]
    [DataRow(GlassKind.Clear)]
    [DataRow(GlassKind.Prismatic)]
    public void AllMaterialKindsRenderWithUnrefractedChildOnTop(GlassKind kind)
    {
        GlassMaterial mat = kind switch
        {
            GlassKind.Frosted => GlassMaterial.Frosted,
            GlassKind.Acrylic => GlassMaterial.Acrylic,
            GlassKind.Clear => GlassMaterial.Clear,
            GlassKind.Prismatic => GlassMaterial.Prismatic,
            _ => GlassMaterial.Liquid,
        };

        using var ui = UITest.Mount(() =>
            Stack(
                SolidBox(260, 140, Color.Rgb(220, 60, 40)),
                GlassSurface(
                    Text("Crystal").Color(Color.Rgb(10, 220, 40))
                )
                .Material(mat)
                .Width(180)
                .Height(64)
                .Padding(16)
                .CornerRadius(16)
            ).Width(260).Height(140),
            new Size(260, 140));

        ui.Capture();
        Assert.IsGreaterThan(0, ui.Scene.LayerComposites.Length);
        Assert.IsGreaterThan(0, ui.Scene.MonoSprites.Length);
    }

    [TestMethod]
    public void LightDarkAndHighContrastThemesRenderCleanly()
    {
        var darkTheme = Theme.Dark;
        var lightTheme = Theme.Light;
        var hcTheme = Theme.HighContrast;

        Image lightImg;
        {
            using var uiLight = UITest.Mount(() =>
                Stack(
                    SolidBox(200, 100, Color.Rgb(40, 110, 220)),
                    GlassSurface(Text("Surface")).Width(120).Height(48).CornerRadius(12).Material(GlassMaterial.Acrylic))
                .Theme(lightTheme),
                new Size(200, 100));
            lightImg = uiLight.Capture();
        }

        Image darkImg;
        {
            using var uiDark = UITest.Mount(() =>
                Stack(
                    SolidBox(200, 100, Color.Rgb(40, 110, 220)),
                    GlassSurface(Text("Surface")).Width(120).Height(48).CornerRadius(12).Material(GlassMaterial.Acrylic))
                .Theme(darkTheme),
                new Size(200, 100));
            darkImg = uiDark.Capture();
        }

        // Adaptive dark tint makes interior pixel noticeably darker than light tint over the same blue backdrop.
        Assert.IsLessThan(lightImg[105, 38].R + lightImg[105, 38].G + lightImg[105, 38].B,
            darkImg[105, 38].R + darkImg[105, 38].G + darkImg[105, 38].B);

        {
            using var uiHc = UITest.Mount(() =>
                Stack(
                    SolidBox(200, 100, Color.Rgb(40, 110, 220)),
                    GlassSurface(Text("Accessible")).Width(120).Height(48).CornerRadius(12).Material(GlassMaterial.Liquid))
                .Theme(hcTheme),
                new Size(200, 100));
            uiHc.Capture();
            // High Contrast omits translucent backdrop effect layers and draws an accessible opaque quad instead.
            Assert.AreEqual(0, uiHc.Scene.LayerComposites.Length);
        }
    }

    [TestMethod]
    public void GlassContainerMirrorsHorizontallyInRightToLeftFlow()
    {
        {
            GlassSurfaceNode firstLtr = GlassSurface(SizedBox(40, 20)).Width(40).Height(24);
            GlassSurfaceNode secondLtr = GlassSurface(SizedBox(50, 20)).Width(50).Height(24);

            using var uiLtr = UITest.Mount(() =>
                GlassContainer(firstLtr, secondLtr)
                    .Gap(10)
                    .Direction(LayoutDirection.LeftToRight),
                new Size(200, 80));
            uiLtr.Capture();

            Assert.AreEqual(0f, firstLtr.Bounds.X);
            Assert.AreEqual(50f, secondLtr.Bounds.X);
        }

        {
            GlassSurfaceNode firstRtl = GlassSurface(SizedBox(40, 20)).Width(40).Height(24);
            GlassSurfaceNode secondRtl = GlassSurface(SizedBox(50, 20)).Width(50).Height(24);

            using var uiRtl = UITest.Mount(() =>
                GlassContainer(firstRtl, secondRtl)
                    .Gap(10)
                    .Direction(LayoutDirection.RightToLeft),
                new Size(200, 80));
            uiRtl.Capture();

            Assert.IsTrue(firstRtl.Bounds.X > secondRtl.Bounds.X, "First child must sit on the right edge in RTL flow.");
            Assert.AreEqual(100f, secondRtl.Bounds.X);
            Assert.AreEqual(160f, firstRtl.Bounds.X);
        }
    }

    [TestMethod]
    public void InteractiveGlassAnimatesStretchAndSettlesToZeroIdleFramesAndHonorsReducedMotion()
    {
        GlassSurfaceNode surface = GlassSurface(Text("Tap")).Width(120).Height(44).CornerRadius(22).Interactive();

        using var ui = UITest.Mount(() => Stack(surface).Width(200).Height(100),
            new Size(200, 100));

        ui.Hover(surface);
        Assert.IsTrue(surface.IsAnimating);
        ui.AdvanceTime(TimeSpan.FromMilliseconds(32));
        Assert.IsTrue(surface.PointerGlow > 0f);
        Assert.IsTrue(surface.StretchX > 1f);

        // Once pointer activity ends, decay + spring return to rest and detach from the clock.
        ui.RunAnimations(TimeSpan.FromSeconds(5));
        Assert.IsFalse(surface.IsAnimating);
        Assert.AreEqual(1f, surface.StretchX);
        Assert.AreEqual(1f, surface.StretchY);

        // Reduced motion keeps stretch disabled cleanly.
        ui.Host.Clock.ReducesMotion = true;
        ui.Drag(surface, new Point(110, 22), steps: 4);
        Assert.AreEqual(1f, surface.StretchX);
        Assert.AreEqual(1f, surface.StretchY);
        Assert.IsFalse(surface.IsAnimating);
    }

    [TestMethod]
    public void GlassContainerCombinesChildrenIntoSingleLayerAndDrawsChildrenAfterLayer()
    {
        GlassSurfaceNode a = GlassSurface(Text("Left")).Width(70).Height(36).CornerRadius(18);
        GlassSurfaceNode b = GlassSurface(Text("Right")).Width(70).Height(36).CornerRadius(18);

        {
            using var ui = UITest.Mount(() =>
                Stack(
                    SolidBox(240, 100, Color.Rgb(20, 80, 180)),
                    GlassContainer(a, b)
                        .Material(GlassMaterial.Liquid)
                        .MergeRadius(18)
                        .Gap(8))
                .Width(240).Height(100),
                new Size(240, 100));

            ui.Capture();
            // SoftwareRenderer falls back per-child when !Supports(LiquidShader), so let's verify scene layers & sharp children exist
            // AND verify direct ownership + reactive material updates.
            Assert.IsGreaterThan(0, ui.Scene.LayerComposites.Length);
            Assert.IsGreaterThan(0, ui.Scene.MonoSprites.Length);
        }

        {
            var signal = new Signal<float>(8f);
            GlassContainerNode container = GlassContainer(
                GlassSurface(Text("One")).CornerRadius(14),
                GlassSurface(Text("Two")).CornerRadius(14))
                .MergeRadius(() => signal.Value);

            using var uiReactive = UITest.Mount(() => container, new Size(200, 60));
            Assert.AreEqual(8f, container.MergeRadius);
            signal.Value = 24f;
            uiReactive.Capture();
            Assert.AreEqual(24f, container.MergeRadius);
        }

        // Unconstrained GlassSurface children inside a GlassContainer hug their content cleanly even inside a wide Stack.
        {
            GlassSurfaceNode pill0 = GlassSurface(Row(Text("Home")).Padding(14, 10)).CornerRadius(20);
            GlassSurfaceNode pill1 = GlassSurface(Row(Text("Discover")).Padding(14, 10)).CornerRadius(20);
            GlassSurfaceNode pill2 = GlassSurface(Row(Text("Library")).Padding(14, 10)).CornerRadius(20);

            using var uiWide = UITest.Mount(() =>
                Stack(
                    SolidBox(600, 100, Color.Rgb(20, 80, 180)),
                    GlassContainer(pill0, pill1, pill2).Gap(10).AlignSelf(Align.Center))
                .Width(600).Height(100),
                new Size(600, 100));
            uiWide.Capture();

            Assert.IsLessThan(200f, pill0.Bounds.Width);
            Assert.IsLessThan(200f, pill1.Bounds.Width);
            Assert.IsLessThan(200f, pill2.Bounds.Width);
            Assert.IsLessThan(pill1.Bounds.X, pill0.Bounds.Right);
            Assert.IsLessThan(pill2.Bounds.X, pill1.Bounds.Right);
        }
    }

    [TestMethod]
    public void SteadyFramesAllocateNoManagedMemoryOnceWarm()
    {
        GlassSurfaceNode surface = GlassSurface(Text("Steady")).Width(160).Height(48).CornerRadius(16)
            .Material(GlassMaterial.Liquid);

        using var ui = UITest.Mount(() =>
            Stack(
                SolidBox(200, 80, Color.Rgb(60, 120, 200)),
                surface),
            new Size(200, 80));

        Allocations.AssertNone(20, _ =>
        {
            surface.InvalidatePaint();
            Assert.IsTrue(ui.Window.Frame());
        }, "frames of a liquid surface");
    }

    [TestMethod]
    public void GlassContainerWithMoreThanEightVisibleChildrenNeverDoubleDraws()
    {
        GlassSurfaceNode[] children = new GlassSurfaceNode[10];
        for (int i = 0; i < children.Length; i++)
            children[i] = GlassSurface(SizedBox(18, 18)).Width(18).Height(18).CornerRadius(6);

        // First 8 visible GlassSurfaceNode children are owned by the container; #9 and #10 draw themselves.
        var container = GlassContainer(children).Gap(4).MergeRadius(16);
        for (int i = 0; i < 8; i++)
            Assert.IsTrue(container.OwnsGlassSurface(children[i]));
        Assert.IsFalse(container.OwnsGlassSurface(children[8]));
        Assert.IsFalse(container.OwnsGlassSurface(children[9]));

        // High Contrast: 8 quads from container + 2 self quads from overflow children = 10 quads total, 0 layers.
        {
            using var uiHc = UITest.Mount(() =>
                GlassContainer(CreateTenGlassChildren()).Gap(4).MergeRadius(16).Theme(Theme.HighContrast),
                new Size(260, 40));
            uiHc.Capture();
            Assert.AreEqual(0, uiHc.Scene.LayerComposites.Length);
            Assert.AreEqual(10, uiHc.Scene.Quads.Length);
        }

        // Fallback renderer (!SupportsEffect): 8 from container + 2 self = 10 layers and 10 veil quads (never 12).
        {
            using var uiFallback = UITest.Mount(() =>
                GlassContainer(CreateTenGlassChildren()).Gap(4).MergeRadius(16).Material(GlassMaterial.Liquid),
                new Size(260, 40));
            uiFallback.Capture();
            Assert.AreEqual(10, uiFallback.Scene.LayerComposites.Length);
            Assert.AreEqual(10, uiFallback.Scene.Quads.Length);
        }

        // Effect-capable renderer: 1 merged container layer (first 8) + 2 individual self layers (#9, #10) = 3 layers.
        {
            using var uiShader = UITest.Mount(() =>
                GlassContainer(CreateTenGlassChildren()).Gap(4).MergeRadius(16).Material(GlassMaterial.Liquid),
                new Size(260, 40),
                new TestOptions { CreateRenderer = static () => new EffectCapableRenderer() });
            uiShader.Capture();
            Assert.AreEqual(3, uiShader.Scene.LayerComposites.Length);
        }
    }

    [TestMethod]
    public void GlassContainerUnmergedFrostedAndAcrylicUseDedicatedPipelines()
    {
        var shaderOptions = new TestOptions { CreateRenderer = static () => new EffectCapableRenderer() };

        // Frosted + MergeRadius(0): 2 blur-only layers + 2 veil quads (must NOT invoke LiquidShader).
        {
            using var uiFrosted = UITest.Mount(() =>
                GlassContainer(
                    GlassSurface(SizedBox(40, 24)).Width(40).Height(24),
                    GlassSurface(SizedBox(40, 24)).Width(40).Height(24))
                    .Material(GlassMaterial.Frosted)
                    .MergeRadius(0)
                    .Gap(8),
                new Size(140, 60),
                shaderOptions);
            uiFrosted.Capture();

            Assert.AreEqual(2, uiFrosted.Scene.LayerComposites.Length);
            Assert.AreEqual(2, uiFrosted.Scene.Quads.Length);
            for (int i = 0; i < uiFrosted.Scene.EffectPasses.Length; i++)
                Assert.AreNotEqual(SceneEffectPass.ShaderKind, uiFrosted.Scene.EffectPasses[i].Kind);
        }

        // Acrylic + MergeRadius(0): 2 AcrylicShader chains (must NOT invoke LiquidShader).
        {
            using var uiAcrylic = UITest.Mount(() =>
                GlassContainer(
                    GlassSurface(SizedBox(40, 24)).Width(40).Height(24),
                    GlassSurface(SizedBox(40, 24)).Width(40).Height(24))
                    .Material(GlassMaterial.Acrylic)
                    .MergeRadius(0)
                    .Gap(8),
                new Size(140, 60),
                shaderOptions);
            uiAcrylic.Capture();

            Assert.AreEqual(2, uiAcrylic.Scene.LayerComposites.Length);
            int acrylicPasses = 0;
            for (int i = 0; i < uiAcrylic.Scene.EffectPasses.Length; i++)
            {
                if (uiAcrylic.Scene.EffectPasses[i].Kind == SceneEffectPass.ShaderKind)
                {
                    Assert.AreSame(GlassShaders.AcrylicShader, uiAcrylic.Scene.EffectPasses[i].Shader);
                    acrylicPasses++;
                }
            }
            Assert.AreEqual(2, acrylicPasses);
        }

        // Acrylic + MergeRadius(16): unified liquid merge uses 1 LiquidShader layer.
        {
            using var uiMerged = UITest.Mount(() =>
                GlassContainer(
                    GlassSurface(SizedBox(40, 24)).Width(40).Height(24),
                    GlassSurface(SizedBox(40, 24)).Width(40).Height(24))
                    .Material(GlassMaterial.Acrylic)
                    .MergeRadius(16)
                    .Gap(8),
                new Size(140, 60),
                shaderOptions);
            uiMerged.Capture();

            Assert.AreEqual(1, uiMerged.Scene.LayerComposites.Length);
            int liquidPasses = 0;
            for (int i = 0; i < uiMerged.Scene.EffectPasses.Length; i++)
            {
                if (uiMerged.Scene.EffectPasses[i].Kind == SceneEffectPass.ShaderKind)
                {
                    Assert.AreSame(GlassShaders.LiquidShader, uiMerged.Scene.EffectPasses[i].Shader);
                    liquidPasses++;
                }
            }
            Assert.AreEqual(1, liquidPasses);
        }
    }

    [TestMethod]
    public void AcrylicInteractivePointerAccountsForStretchedBoundsOffset()
    {
        GlassSurfaceNode surface = GlassSurface(SizedBox(120, 48))
            .Width(120)
            .Height(48)
            .CornerRadius(16)
            .Material(GlassMaterial.Acrylic.WithInteractive(true).WithElasticScale(0.12f));

        using var ui = UITest.Mount(() => Stack(surface).Width(200).Height(100),
            new Size(200, 100),
            new TestOptions { CreateRenderer = static () => new EffectCapableRenderer() });

        ui.Drag(surface, new Point(95, 24), steps: 3);
        ui.AdvanceTime(TimeSpan.FromMilliseconds(32));
        Assert.IsTrue(surface.StretchX > 1f, "Expected elastic stretch under interactive acrylic press.");

        ui.Capture();
        Assert.AreEqual(1, ui.Scene.LayerComposites.Length);
        LayerEffectData effect = ui.Scene.LayerEffects[(int)ui.Scene.LayerComposites[0].Effect - 1];
        SceneEffectPass shaderPass = ui.Scene.EffectPasses[effect.PassStart + effect.PassCount - 1];
        Assert.AreSame(GlassShaders.AcrylicShader, shaderPass.Shader);

        System.Numerics.Vector4 pointerParam = ui.Scene.EffectParameters[shaderPass.ParamStart + 2];
        float expectedBoundsX = 120f * 0.5f * (1f - surface.StretchX);
        Assert.AreNotEqual(0f, expectedBoundsX);
        Assert.AreEqual(surface.PointerLocal.X - expectedBoundsX, pointerParam.X, 0.001f);
    }

    private static UITest MountSegmentBarInScrollView(Func<int> selected, Action<int> set, out GlassSegmentBarNode bar, out ScrollViewNode scroll)
    {
        GlassSegmentBarNode b = GlassSegmentBar(selected, set, "One", "Two", "Three");
        ScrollViewNode view = null!;
        UITest ui = UITest.Mount(() => view = ScrollView(Column(Stack(b).Width(360).Height(96), Stack().Height(600))).Height(120), new Size(360, 120));
        bar = b;
        scroll = view;
        return ui;
    }

    [TestMethod]
    public void AVerticalTouchDragOnASegmentBarInAScrollViewScrollsItAndLeavesTheSelection()
    {
        int selected = 0;
        using UITest ui = MountSegmentBarInScrollView(() => selected, i => selected = i, out GlassSegmentBarNode bar, out ScrollViewNode scroll);

        ui.Swipe(bar.Items[0], 0, -40);

        Assert.IsGreaterThan(0f, scroll.ScrollOffset.Y);
        Assert.AreEqual(0, selected);
    }

    [TestMethod]
    public void AHorizontalTouchDragOnASegmentBarInAScrollViewSelectsAndDoesNotScroll()
    {
        int selected = 0;
        using UITest ui = MountSegmentBarInScrollView(() => selected, i => selected = i, out GlassSegmentBarNode bar, out ScrollViewNode scroll);

        ui.Swipe(bar.Items[0], bar.Items[2].Bounds.X - bar.Items[0].Bounds.X, 0);
        ui.RunAnimations();

        Assert.AreEqual(0f, scroll.ScrollOffset.Y);
        Assert.AreEqual(2, selected);
    }

    [TestMethod]
    public void GlassSegmentBarClickSlidesSmoothlyAdaptsWidthAndOvershootsBeforeSettling()
    {
        int selected = 0;
        GlassSegmentBarNode bar = GlassSegmentBar(
            () => selected,
            i => selected = i,
            "All",
            "Media",
            "Wide Collections");

        using var ui = UITest.Mount(() => Stack(bar).Width(360).Height(96), new Size(360, 96));
        Rect slot0 = bar.Items[0].Bounds;
        Rect slot2 = bar.Items[2].Bounds;
        Assert.IsGreaterThan(slot0.Width + 20f, slot2.Width);
        Assert.IsFalse(bar.IsLifted);
        Assert.AreEqual(0f, bar.CapsuleLift, 0.001f);
        Assert.AreEqual(slot0.Width, bar.CapsuleBounds.Width, 1.0f);

        ui.Click(bar.Items[2]);
        Assert.AreEqual(2, selected);
        Assert.IsTrue(bar.IsAnimating);

        float targetCenterX = slot2.X + slot2.Width * 0.5f;
        float maxScaleX = 1f;
        float minScaleY = 1f;
        float minLandingScaleX = 1f;
        float maxLandingScaleY = 1f;
        float maxCenterX = bar.CapsuleBounds.X + bar.CapsuleBounds.Width * 0.5f;
        bool sawIntermediateWidth = false;
        bool sawLift = false;

        for (int frame = 0; frame < 90; frame++)
        {
            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
            Rect cap = bar.CapsuleBounds;
            float cx = cap.X + cap.Width * 0.5f;
            maxScaleX = MathF.Max(maxScaleX, bar.CapsuleScaleX);
            minScaleY = MathF.Min(minScaleY, bar.CapsuleScaleY);
            minLandingScaleX = MathF.Min(minLandingScaleX, bar.CapsuleScaleX);
            maxLandingScaleY = MathF.Max(maxLandingScaleY, bar.CapsuleScaleY);
            maxCenterX = MathF.Max(maxCenterX, cx);

            if (bar.IsLifted)
                sawLift = true;
            if (bar.CapsuleLift > 0.5f)
                Assert.IsGreaterThanOrEqualTo(bar.Bounds.Height * 0.99f, cap.Height,
                    "Lifted lens must never thin below base track height.");
            if (cap.Width > slot0.Width + 5f && cap.Width < slot2.Width - 5f)
                sawIntermediateWidth = true;
        }

        Assert.IsTrue(sawLift, "Expected capsule to lift into lens state while sliding.");
        Assert.IsTrue(sawIntermediateWidth, "Expected capsule width to smoothly morph between slot 0 and slot 2.");
        Assert.IsGreaterThan(1.02f, maxScaleX, "Expected velocity-driven horizontal elongation during slide.");
        Assert.IsLessThan(0.98f, minScaleY, "Expected subtle area-preserving flattening during click launch.");
        Assert.IsGreaterThanOrEqualTo(0.89f, minScaleY, "Vertical flattening must remain under ~10%.");
        Assert.IsLessThan(0.97f, minLandingScaleX, "Expected trailing-spring landing squish upon arrival.");
        Assert.IsGreaterThan(1.03f, maxLandingScaleY, "Expected landing squish vertical bulge upon arrival.");
        Assert.IsGreaterThan(targetCenterX + 0.5f, maxCenterX, "Expected underdamped overshoot past target center.");

        ui.RunAnimations(TimeSpan.FromSeconds(5));
        Assert.IsFalse(bar.IsAnimating);
        Assert.IsFalse(bar.IsLifted);
        Assert.AreEqual(0f, bar.CapsuleLift, 0.001f);
        Assert.AreEqual(1f, bar.CapsuleScaleX, 0.002f);
        Assert.AreEqual(1f, bar.CapsuleScaleY, 0.002f);
        Assert.AreEqual(slot2.Width, bar.CapsuleBounds.Width, 0.8f);
        Assert.AreEqual(targetCenterX, bar.CapsuleBounds.X + bar.CapsuleBounds.Width * 0.5f, 0.8f);
    }

    [TestMethod]
    public void GlassSegmentBarPressAndHoldLiftsAndInflatesAboveTrack()
    {
        int selected = 0;
        GlassSegmentBarNode bar = GlassSegmentBar(() => selected, i => selected = i, "One", "Two", "Three");
        using var ui = UITest.Mount(() => Stack(bar).Width(320).Height(96), new Size(320, 96));

        Assert.IsFalse(bar.IsLifted);
        Assert.IsLessThan(bar.Bounds.Height, bar.CapsuleBounds.Height, "Resting pill sits inset inside track padding.");

        Rect slot0 = bar.Items[0].Bounds;
        Point center = new(bar.Bounds.X + slot0.X + slot0.Width * 0.5f, bar.Bounds.Y + slot0.Y + slot0.Height * 0.5f);
        ui.Window.Pointer(new PointerEvent(PointerEventKind.Down, center, PointerButton.Primary));

        for (int frame = 0; frame < 24; frame++)
            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));

        Assert.IsTrue(bar.IsLifted);
        Assert.IsGreaterThan(0.85f, bar.CapsuleLift);
        Assert.IsGreaterThanOrEqualTo(bar.Bounds.Height + 5f, bar.CapsuleBounds.Height,
            "Pressed lens must visibly inflate taller than the base track.");

        ui.Window.Pointer(new PointerEvent(PointerEventKind.Up, center, PointerButton.Primary));
        ui.RunAnimations(TimeSpan.FromSeconds(5));
        Assert.IsFalse(bar.IsLifted);
        Assert.IsLessThan(bar.Bounds.Height, bar.CapsuleBounds.Height);
    }

    [TestMethod]
    public void GlassSegmentBarMidFlightClickPreservesVelocityAndRedirects()
    {
        int selected = 0;
        GlassSegmentBarNode bar = GlassSegmentBar(
            () => selected,
            i => selected = i,
            "One",
            "Two",
            "Three",
            "Four");

        using var ui = UITest.Mount(() => Stack(bar).Width(360).Height(96), new Size(360, 96));

        // Start a long rightward flight from 0 -> 3.
        ui.Click(bar.Items[3]);
        Assert.AreEqual(3, selected);

        // Advance until capsule center moves smoothly rightward past item 1 with strong positive velocity.
        for (int i = 0; i < 6; i++)
            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));

        float midXBefore = bar.CapsuleBounds.X + bar.CapsuleBounds.Width * 0.5f;
        float midVelBefore = bar.CapsuleVelocityX;
        Assert.IsGreaterThan(150f, midVelBefore);

        // Retarget mid-flight back to item 1 (which sits behind the current flying position).
        ui.Click(bar.Items[1]);
        Assert.AreEqual(1, selected);

        float midXAfter = bar.CapsuleBounds.X + bar.CapsuleBounds.Width * 0.5f;
        float midVelAfter = bar.CapsuleVelocityX;
        Assert.AreEqual(midXBefore, midXAfter, 1.5f, "Retargeting must not teleport the capsule.");
        Assert.IsGreaterThan(100f, midVelAfter, "Retargeting mid-flight must preserve existing velocity.");

        ui.RunAnimations(TimeSpan.FromSeconds(5));
        Rect slot1 = bar.Items[1].Bounds;
        Assert.AreEqual(slot1.X + slot1.Width * 0.5f, bar.CapsuleBounds.X + bar.CapsuleBounds.Width * 0.5f, 0.8f);
    }

    [TestMethod]
    public void GlassSegmentBarDragRubberBandResistanceAndMomentumSnap()
    {
        // Part 1: Direct drag past right edge triggers nonlinear rubber-band resistance + release snap-back.
        {
            int selected = 2;
            GlassSegmentBarNode bar = GlassSegmentBar(
                () => selected,
                i => selected = i,
                "Home",
                "Explore",
                "Settings");

            using var ui = UITest.Mount(() => Stack(bar).Width(320).Height(96), new Size(320, 96));
            Rect lastSlot = bar.Items[2].Bounds;
            float maxCenterX = lastSlot.X + lastSlot.Width * 0.5f;
            float y = lastSlot.Y + lastSlot.Height * 0.5f;

            Point windowStart = new(bar.Bounds.X + maxCenterX, bar.Bounds.Y + y);
            ui.Window.Pointer(new PointerEvent(PointerEventKind.Down, windowStart, PointerButton.Primary));

            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
            ui.Window.Pointer(new PointerEvent(PointerEventKind.Move, new Point(windowStart.X + 40f, windowStart.Y), PointerButton.None));
            for (int f = 0; f < 14; f++)
                ui.AdvanceTime(TimeSpan.FromMilliseconds(16));

            Assert.IsTrue(bar.IsDragging);
            float overshoot40 = (bar.CapsuleBounds.X + bar.CapsuleBounds.Width * 0.5f) - maxCenterX;
            Assert.IsGreaterThan(0f, overshoot40);
            Assert.IsLessThan(40f, overshoot40);
            Assert.IsGreaterThanOrEqualTo(bar.Bounds.Height * 0.99f, bar.CapsuleBounds.Height);

            ui.Window.Pointer(new PointerEvent(PointerEventKind.Move, new Point(windowStart.X + 140f, windowStart.Y), PointerButton.None));
            for (int f = 0; f < 45; f++)
                ui.AdvanceTime(TimeSpan.FromMilliseconds(16));

            float overshoot140 = (bar.CapsuleBounds.X + bar.CapsuleBounds.Width * 0.5f) - maxCenterX;
            Assert.IsGreaterThan(overshoot40, overshoot140);
            Assert.IsLessThan(overshoot40 * 2.5f, overshoot140, "Hyperbolic rubber-band resistance should flatten large overdrags.");
            Assert.IsGreaterThan(1.02f, bar.CapsuleScaleX, "Boundary overdrag should stretch capsule.");

            ui.Window.Pointer(new PointerEvent(PointerEventKind.Up, new Point(windowStart.X + 140f, windowStart.Y), PointerButton.Primary));
            Assert.IsFalse(bar.IsDragging);
            Assert.AreEqual(2, selected);

            ui.RunAnimations(TimeSpan.FromSeconds(5));
            Assert.AreEqual(maxCenterX, bar.CapsuleBounds.X + bar.CapsuleBounds.Width * 0.5f, 0.8f);
        }

        // Part 2: Momentum flick released slightly before slot 2 midpoint carries forward to select slot 2.
        {
            int selected = 0;
            GlassSegmentBarNode bar = GlassSegmentBar(
                () => selected,
                i => selected = i,
                "Tab A",
                "Tab B",
                "Tab C");

            using var ui = UITest.Mount(() => Stack(bar).Width(300).Height(96), new Size(300, 96));
            Rect slot0 = bar.Items[0].Bounds;
            Rect slot1 = bar.Items[1].Bounds;
            Rect slot2 = bar.Items[2].Bounds;
            float c0 = slot0.X + slot0.Width * 0.5f;
            float c1 = slot1.X + slot1.Width * 0.5f;
            float c2 = slot2.X + slot2.Width * 0.5f;
            float mid12 = (c1 + c2) * 0.5f;
            float y = slot0.Y + slot0.Height * 0.5f;

            // Release point stays safely on slot 1 side of mid12, but high velocity projects past mid12 -> snaps to slot 2.
            float releaseOffsetFromStart = (mid12 - 12f) - c0;
            Point p0 = new(bar.Bounds.X + c0, bar.Bounds.Y + y);
            ui.Window.Pointer(new PointerEvent(PointerEventKind.Down, p0, PointerButton.Primary));
            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
            ui.Window.Pointer(new PointerEvent(PointerEventKind.Move, new Point(p0.X + releaseOffsetFromStart * 0.3f, p0.Y), PointerButton.None));
            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
            ui.Window.Pointer(new PointerEvent(PointerEventKind.Move, new Point(p0.X + releaseOffsetFromStart, p0.Y), PointerButton.None));
            ui.Window.Pointer(new PointerEvent(PointerEventKind.Up, new Point(p0.X + releaseOffsetFromStart, p0.Y), PointerButton.Primary));

            Assert.AreEqual(2, selected, "Fast rightward flick before midpoint should project forward onto slot 2.");
            ui.RunAnimations(TimeSpan.FromSeconds(5));
            Assert.AreEqual(c2, bar.CapsuleBounds.X + bar.CapsuleBounds.Width * 0.5f, 0.8f);
        }
    }

    [TestMethod]
    public void GlassSegmentBarDragAccelStretchAndShakeSquishBulge()
    {
        int selected = 0;
        GlassSegmentBarNode bar = GlassSegmentBar(
            () => selected,
            i => selected = i,
            "One",
            "Two",
            "Three",
            "Four");

        using var ui = UITest.Mount(() => Stack(bar).Width(360).Height(96), new Size(360, 96));
        Rect slot0 = bar.Items[0].Bounds;
        float x = bar.Bounds.X + slot0.X + slot0.Width * 0.5f;
        float y = bar.Bounds.Y + slot0.Y + slot0.Height * 0.5f;

        ui.Window.Pointer(new PointerEvent(PointerEventKind.Down, new Point(x, y), PointerButton.Primary));
        ui.AdvanceTime(TimeSpan.FromMilliseconds(16));

        float maxAccelScaleX = 1f;
        float[] accelDeltas = [8f, 12f, 18f, 24f, 28f, 26f, 24f, 22f];
        for (int i = 0; i < accelDeltas.Length; i++)
        {
            x += accelDeltas[i];
            ui.Window.Pointer(new PointerEvent(PointerEventKind.Move, new Point(x, y), PointerButton.None));
            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
            maxAccelScaleX = MathF.Max(maxAccelScaleX, bar.CapsuleScaleX);
        }

        Assert.IsGreaterThan(1.03f, maxAccelScaleX, "Expected drag acceleration jelly stretch.");

        float minShakeScaleX = 1f;
        float maxShakeScaleY = 1f;
        float[] shakeDeltas = [-42f, -42f, 40f, 40f, -45f, -45f];
        for (int i = 0; i < shakeDeltas.Length; i++)
        {
            x += shakeDeltas[i];
            ui.Window.Pointer(new PointerEvent(PointerEventKind.Move, new Point(x, y), PointerButton.None));
            for (int s = 0; s < 3; s++)
            {
                ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
                minShakeScaleX = MathF.Min(minShakeScaleX, bar.CapsuleScaleX);
                maxShakeScaleY = MathF.Max(maxShakeScaleY, bar.CapsuleScaleY);
                if (bar.CapsuleLift > 0.5f)
                    Assert.IsGreaterThanOrEqualTo(bar.Bounds.Height * 0.99f, bar.CapsuleBounds.Height);
            }
        }
        for (int s = 0; s < 14; s++)
        {
            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
            minShakeScaleX = MathF.Min(minShakeScaleX, bar.CapsuleScaleX);
            maxShakeScaleY = MathF.Max(maxShakeScaleY, bar.CapsuleScaleY);
            if (bar.CapsuleLift > 0.5f)
                Assert.IsGreaterThanOrEqualTo(bar.Bounds.Height * 0.99f, bar.CapsuleBounds.Height);
        }

        Assert.IsLessThan(0.96f, minShakeScaleX, "Expected rapid direction reversal shake to squish capsule width.");
        Assert.IsGreaterThan(1.04f, maxShakeScaleY, "Expected deceleration/shake squish to bulge capsule height.");

        ui.Window.Pointer(new PointerEvent(PointerEventKind.Up, new Point(x, y), PointerButton.Primary));
        ui.RunAnimations(TimeSpan.FromSeconds(5));
        Assert.IsFalse(bar.IsAnimating);
        Assert.AreEqual(1f, bar.CapsuleScaleX, 0.002f);
        Assert.AreEqual(1f, bar.CapsuleScaleY, 0.002f);
    }

    [TestMethod]
    public void GlassSegmentBarDragHoldAndStopBouncesMultipleTimesInPlace()
    {
        int selected = 0;
        GlassSegmentBarNode bar = GlassSegmentBar(
            () => selected,
            i => selected = i,
            "Discover",
            "Explore",
            "Studio",
            "Settings");

        using var ui = UITest.Mount(() => Stack(bar).Width(440).Height(100), new Size(440, 100));
        Rect slot0 = bar.Items[0].Bounds;
        float x = bar.Bounds.X + slot0.X + slot0.Width * 0.5f;
        float y = bar.Bounds.Y + slot0.Y + slot0.Height * 0.5f;

        ui.Window.Pointer(new PointerEvent(PointerEventKind.Down, new Point(x, y), PointerButton.Primary));
        ui.AdvanceTime(TimeSpan.FromMilliseconds(16));

        for (int i = 0; i < 14; i++)
        {
            x += 12f;
            ui.Window.Pointer(new PointerEvent(PointerEventKind.Move, new Point(x, y), PointerButton.None));
            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
        }

        // Hold pointer dead still at (x, y) without releasing to observe slower ~450ms viscoelastic multi-bounce in place.
        int tSquish = -1;
        int tRebound = -1;
        for (int f = 0; f < 90; f++)
        {
            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
            Assert.IsTrue(bar.IsDragging);
            Assert.IsTrue(bar.IsAnimating);
            if (bar.CapsuleLift > 0.5f)
                Assert.IsGreaterThanOrEqualTo(bar.Bounds.Height * 0.99f, bar.CapsuleBounds.Height);

            if (tSquish < 0 && bar.CapsuleScaleX < 0.96f && bar.CapsuleScaleY > 1.04f)
                tSquish = f;
            else if (tSquish >= 0 && tRebound < 0 && bar.CapsuleScaleX > 1.01f)
                tRebound = f;
        }

        Assert.IsGreaterThanOrEqualTo(0, tSquish, "Expected hold-and-stop in-place squish-bulge while pointer stays pressed.");
        Assert.IsGreaterThan(tSquish, tRebound, "Expected subsequent rebound stretch after initial hold-stop squish.");

        ui.Window.Pointer(new PointerEvent(PointerEventKind.Up, new Point(x, y), PointerButton.Primary));
        ui.RunAnimations(TimeSpan.FromSeconds(5));
        Assert.IsFalse(bar.IsAnimating);
        Assert.AreEqual(1f, bar.CapsuleScaleX, 0.002f);
        Assert.AreEqual(1f, bar.CapsuleScaleY, 0.002f);
    }

    [TestMethod]
    public void GlassSegmentBarDragStretchScalesProportionallyWithSpeed()
    {
        float slowPeakX = 1f;
        {
            int selected = 0;
            GlassSegmentBarNode bar = GlassSegmentBar(() => selected, i => selected = i, "Discover", "Explore", "Studio", "Settings");
            using var ui = UITest.Mount(() => Stack(bar).Width(440).Height(100), new Size(440, 100));
            Rect slot0 = bar.Items[0].Bounds;
            float x = bar.Bounds.X + slot0.X + slot0.Width * 0.5f;
            float y = bar.Bounds.Y + slot0.Y + slot0.Height * 0.5f;

            ui.Window.Pointer(new PointerEvent(PointerEventKind.Down, new Point(x, y), PointerButton.Primary));
            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
            for (int i = 0; i < 28; i++)
            {
                x += 2.2f;
                ui.Window.Pointer(new PointerEvent(PointerEventKind.Move, new Point(x, y), PointerButton.None));
                ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
                slowPeakX = MathF.Max(slowPeakX, bar.CapsuleScaleX);
                if (bar.CapsuleLift > 0.5f)
                    Assert.IsGreaterThanOrEqualTo(bar.Bounds.Height * 0.99f, bar.CapsuleBounds.Height);
            }
            ui.Window.Pointer(new PointerEvent(PointerEventKind.Up, new Point(x, y), PointerButton.Primary));
            ui.RunAnimations(TimeSpan.FromSeconds(5));
        }

        float fastPeakX = 1f;
        {
            int selected = 0;
            GlassSegmentBarNode bar = GlassSegmentBar(() => selected, i => selected = i, "Discover", "Explore", "Studio", "Settings");
            using var ui = UITest.Mount(() => Stack(bar).Width(440).Height(100), new Size(440, 100));
            Rect slot0 = bar.Items[0].Bounds;
            float x = bar.Bounds.X + slot0.X + slot0.Width * 0.5f;
            float y = bar.Bounds.Y + slot0.Y + slot0.Height * 0.5f;

            ui.Window.Pointer(new PointerEvent(PointerEventKind.Down, new Point(x, y), PointerButton.Primary));
            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
            for (int i = 0; i < 18; i++)
            {
                x += 12.5f;
                ui.Window.Pointer(new PointerEvent(PointerEventKind.Move, new Point(x, y), PointerButton.None));
                ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
                fastPeakX = MathF.Max(fastPeakX, bar.CapsuleScaleX);
                if (bar.CapsuleLift > 0.5f)
                    Assert.IsGreaterThanOrEqualTo(bar.Bounds.Height * 0.99f, bar.CapsuleBounds.Height);
            }
            ui.Window.Pointer(new PointerEvent(PointerEventKind.Up, new Point(x, y), PointerButton.Primary));
            ui.RunAnimations(TimeSpan.FromSeconds(5));
        }

        Assert.IsGreaterThan(1.015f, slowPeakX, "Slow drag should induce subtle proportional stretch.");
        Assert.IsGreaterThan(slowPeakX + 0.04f, fastPeakX, "Fast drag stretch must significantly exceed slow drag stretch.");
        Assert.IsGreaterThan(1.08f, fastPeakX, "Fast drag must induce pronounced viscoelastic elongation.");
    }

    [TestMethod]
    public void GlassSegmentBarVerticalDragRubberBandAndSnapBack()
    {
        int selected = 1;
        GlassSegmentBarNode bar = GlassSegmentBar(() => selected, i => selected = i, "Discover", "Explore", "Studio");
        using var ui = UITest.Mount(() => Stack(bar).Width(360).Height(110), new Size(360, 110));

        float restCenterY = bar.CapsuleBounds.Y + bar.CapsuleBounds.Height * 0.5f;
        Rect slot1 = bar.Items[1].Bounds;
        float cx = bar.Bounds.X + slot1.X + slot1.Width * 0.5f;
        float cy = bar.Bounds.Y + slot1.Y + slot1.Height * 0.5f;

        ui.Window.Pointer(new PointerEvent(PointerEventKind.Down, new Point(cx, cy), PointerButton.Primary));
        ui.AdvanceTime(TimeSpan.FromMilliseconds(16));

        ui.Window.Pointer(new PointerEvent(PointerEventKind.Move, new Point(cx, cy + 32f), PointerButton.None));
        for (int f = 0; f < 20; f++)
            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
        float downCenterY = bar.CapsuleBounds.Y + bar.CapsuleBounds.Height * 0.5f;
        Assert.IsGreaterThan(restCenterY + 2.5f, downCenterY);
        Assert.IsLessThanOrEqualTo(restCenterY + 6.5f, downCenterY);

        ui.Window.Pointer(new PointerEvent(PointerEventKind.Move, new Point(cx, cy - 32f), PointerButton.None));
        for (int f = 0; f < 20; f++)
            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
        float upCenterY = bar.CapsuleBounds.Y + bar.CapsuleBounds.Height * 0.5f;
        Assert.IsLessThan(restCenterY - 2.5f, upCenterY);
        Assert.IsGreaterThanOrEqualTo(restCenterY - 6.5f, upCenterY);

        ui.Window.Pointer(new PointerEvent(PointerEventKind.Up, new Point(cx, cy - 32f), PointerButton.Primary));
        ui.RunAnimations(TimeSpan.FromSeconds(5));
        float settledCenterY = bar.CapsuleBounds.Y + bar.CapsuleBounds.Height * 0.5f;
        Assert.AreEqual(restCenterY, settledCenterY, 0.5f);
    }

    [TestMethod]
    public void GlassSegmentBarDragExhibitsLiquidLagAndCatchesUpOnStop()
    {
        int selected = 0;
        GlassSegmentBarNode bar = GlassSegmentBar(() => selected, i => selected = i, "Discover", "Explore", "Studio", "Settings");
        using var ui = UITest.Mount(() => Stack(bar).Width(440).Height(100), new Size(440, 100));

        Rect slot0 = bar.Items[0].Bounds;
        float x = bar.Bounds.X + slot0.X + slot0.Width * 0.5f;
        float y = bar.Bounds.Y + slot0.Y + slot0.Height * 0.5f;

        ui.Window.Pointer(new PointerEvent(PointerEventKind.Down, new Point(x, y), PointerButton.Primary));
        ui.AdvanceTime(TimeSpan.FromMilliseconds(16));

        float maxLag = 0f;
        for (int i = 0; i < 14; i++)
        {
            x += 12f;
            ui.Window.Pointer(new PointerEvent(PointerEventKind.Move, new Point(x, y), PointerButton.None));
            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
            float capCenterX = bar.CapsuleBounds.X + bar.CapsuleBounds.Width * 0.5f;
            float lag = (x - bar.Bounds.X) - capCenterX;
            maxLag = MathF.Max(maxLag, lag);
        }

        Assert.IsGreaterThan(12f, maxLag, "Expected visible liquid drag lag behind fast pointer motion.");

        // Keep pointer stationary at final coordinate so capsule softly glides into touch point.
        for (int f = 0; f < 45; f++)
            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));

        float settledCapCenterX = bar.CapsuleBounds.X + bar.CapsuleBounds.Width * 0.5f;
        Assert.IsLessThan(2.0f, MathF.Abs((x - bar.Bounds.X) - settledCapCenterX), "Expected capsule to catch up softly after stop.");

        ui.Window.Pointer(new PointerEvent(PointerEventKind.Up, new Point(x, y), PointerButton.Primary));
        ui.RunAnimations(TimeSpan.FromSeconds(5));
        Assert.IsFalse(bar.IsAnimating);
        Assert.AreEqual(1f, bar.CapsuleScaleX, 0.002f);
        Assert.AreEqual(1f, bar.CapsuleScaleY, 0.002f);
    }

    [TestMethod]
    public void GlassSegmentBarFastDragStopPinsLeadingWallAndOvershootsCenterInPhaseWithSquish()
    {
        int selected = 0;
        GlassSegmentBarNode bar = GlassSegmentBar(
            () => selected,
            i => selected = i,
            "Discover",
            "Explore",
            "Studio",
            "Settings")
            .EqualItemWidths(true)
            .Width(340)
            .AlignSelf(Align.Center, Align.Center);

        using var ui = UITest.Mount(() => Stack(bar).Width(420).Height(100), new Size(420, 100));
        Rect slot0 = bar.Items[0].Bounds;
        float startX = bar.Bounds.X + slot0.X + slot0.Width * 0.5f;
        float y = bar.Bounds.Y + slot0.Y + slot0.Height * 0.5f;

        ui.Window.Pointer(new PointerEvent(PointerEventKind.Down, new Point(startX, y), PointerButton.Primary));
        for (int f = 0; f < 15; f++)
            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));

        float x = startX;
        float maxLag = 0f;
        float minDragScaleY = 1f;
        for (int i = 0; i < 10; i++)
        {
            x += 17.1f;
            ui.Window.Pointer(new PointerEvent(PointerEventKind.Move, new Point(x, y), PointerButton.None));
            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
            Rect cap = bar.CapsuleBounds;
            float cx = cap.X + cap.Width * 0.5f;
            maxLag = MathF.Max(maxLag, (x - bar.Bounds.X) - cx);
            minDragScaleY = MathF.Min(minDragScaleY, bar.CapsuleScaleY);
            if (bar.CapsuleLift > 0.5f)
                Assert.IsGreaterThanOrEqualTo(bar.Bounds.Height * 0.99f, cap.Height);
        }

        float stoppedFingerLocalX = x - bar.Bounds.X;
        float minHoldScaleX = 1f;
        float maxHoldScaleY = 1f;
        float maxCenterX = -1f;
        int peakIdx = -1;
        var holdCaps = new Rect[38];

        for (int f = 0; f < holdCaps.Length; f++)
        {
            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
            Rect cap = bar.CapsuleBounds;
            holdCaps[f] = cap;
            float cx = cap.X + cap.Width * 0.5f;
            maxCenterX = MathF.Max(maxCenterX, cx);
            minHoldScaleX = MathF.Min(minHoldScaleX, bar.CapsuleScaleX);
            if (bar.CapsuleScaleY > maxHoldScaleY)
            {
                maxHoldScaleY = bar.CapsuleScaleY;
                peakIdx = f;
            }
            if (bar.CapsuleLift > 0.5f)
                Assert.IsGreaterThanOrEqualTo(bar.Bounds.Height * 0.99f, cap.Height);
        }

        Assert.IsGreaterThan(20f, maxLag, $"Expected fast drag liquid lag > 20 px, actual {maxLag:F2}.");
        Assert.IsLessThan(0.90f, minDragScaleY, $"Expected fast drag vertical flattening < 0.90, actual {minDragScaleY:F3}.");
        Assert.IsLessThan(0.95f, minHoldScaleX, $"Expected drag-stop horizontal squish < 0.95, actual {minHoldScaleX:F3}.");
        Assert.IsGreaterThan(1.12f, maxHoldScaleY, $"Expected drag-stop vertical bulge > 1.12, actual {maxHoldScaleY:F3}.");
        Assert.IsGreaterThan(stoppedFingerLocalX + 2.5f, maxCenterX,
            $"Expected in-phase center overshoot past stopped finger ({stoppedFingerLocalX:F2}), actual {maxCenterX:F2}.");
        Assert.IsGreaterThanOrEqualTo(5, peakIdx);
        Assert.IsLessThan(holdCaps.Length - 5, peakIdx);

        float minRight = float.PositiveInfinity;
        float maxRight = float.NegativeInfinity;
        for (int i = peakIdx - 5; i <= peakIdx + 5; i++)
        {
            minRight = MathF.Min(minRight, holdCaps[i].Right);
            maxRight = MathF.Max(maxRight, holdCaps[i].Right);
        }
        float rightDrift = maxRight - minRight;
        Assert.IsLessThanOrEqualTo(3.5f, rightDrift,
            $"Expected leading right edge to remain pinned during squish peak (drift={rightDrift:F2}).");

        ui.Window.Pointer(new PointerEvent(PointerEventKind.Up, new Point(x, y), PointerButton.Primary));
        ui.RunAnimations(TimeSpan.FromSeconds(5));
        Assert.IsFalse(bar.IsAnimating);
        Assert.AreEqual(1f, bar.CapsuleScaleX, 0.002f);
        Assert.AreEqual(1f, bar.CapsuleScaleY, 0.002f);
    }

    [TestMethod]
    public void GlassSegmentBarHonorsReducedMotionHighContrastAndRightToLeft()
    {
        // Reduced Motion
        {
            int selected = 0;
            GlassSegmentBarNode bar = GlassSegmentBar(() => selected, i => selected = i, "Alpha", "Beta", "Gamma");
            using var ui = UITest.Mount(() => Stack(bar).Width(300).Height(96), new Size(300, 96));
            ui.Host.Clock.ReducesMotion = true;

            ui.Click(bar.Items[2]);
            Assert.AreEqual(2, selected);
            Assert.IsFalse(bar.IsAnimating);
            Assert.IsFalse(bar.IsLifted);
            Assert.AreEqual(1f, bar.CapsuleScaleX);
            Assert.AreEqual(1f, bar.CapsuleScaleY);
            Assert.AreEqual(bar.Items[2].Bounds.X, bar.CapsuleBounds.X, 0.8f);
        }

        // High Contrast
        {
            int selected = 1;
            GlassSegmentBarNode bar = GlassSegmentBar(() => selected, i => selected = i, "Alpha", "Beta");
            using var uiHc = UITest.Mount(() => Stack(bar).Width(240).Height(96).Theme(Theme.HighContrast), new Size(240, 96));
            uiHc.Capture();
            Assert.AreEqual(0, uiHc.Scene.LayerComposites.Length);
            Assert.IsGreaterThanOrEqualTo(2, uiHc.Scene.Quads.Length);
        }

        // Right-to-Left mirroring
        {
            int selected = 0;
            GlassSegmentBarNode bar = GlassSegmentBar(() => selected, i => selected = i, "Start", "Middle", "End")
                .Direction(LayoutDirection.RightToLeft);

            using var uiRtl = UITest.Mount(() => Stack(bar).Width(300).Height(96).Direction(LayoutDirection.RightToLeft),
                new Size(300, 96));
            uiRtl.Capture();

            Assert.IsGreaterThan(bar.Items[1].Bounds.X, bar.Items[0].Bounds.X, "First RTL item must sit to the right of second.");
            Assert.AreEqual(bar.Items[0].Bounds.X, bar.CapsuleBounds.X, 1.0f);

            uiRtl.Click(bar.Items[1]);
            uiRtl.RunAnimations(TimeSpan.FromSeconds(5));
            Assert.AreEqual(1, selected);
            Assert.AreEqual(bar.Items[1].Bounds.X, bar.CapsuleBounds.X, 0.8f);
        }
    }

    [TestMethod]
    public void GlassSegmentBarSupportsFallbackAndDualStateLiquidLayersAndZeroSteadyAllocations()
    {
        // Effect-capable renderer: 1 layer (track + resting pill) at rest; 2 layers with 1-pass zero-blur LiquidShader when lifted.
        {
            int selected = 0;
            GlassSegmentBarNode bar = GlassSegmentBar(() => selected, i => selected = i, "One", "Two", "Three");
            using var uiShader = UITest.Mount(() =>
                Stack(
                    SolidBox(320, 96, Color.Rgb(30, 90, 200)),
                    bar).Width(320).Height(96),
                new Size(320, 96),
                new TestOptions { CreateRenderer = static () => new EffectCapableRenderer() });

            uiShader.Capture();
            Assert.IsFalse(bar.IsLifted);
            Assert.AreEqual(1, uiShader.Scene.LayerComposites.Length, "Expected single frosted track layer while resting pill is embedded.");
            Assert.IsGreaterThan(0, uiShader.Scene.MonoSprites.Length);

            Rect slot0 = bar.Items[0].Bounds;
            Point pressPt = new(bar.Bounds.X + slot0.X + slot0.Width * 0.5f, bar.Bounds.Y + slot0.Y + slot0.Height * 0.5f);
            uiShader.Window.Pointer(new PointerEvent(PointerEventKind.Down, pressPt, PointerButton.Primary));
            for (int f = 0; f < 16; f++)
                uiShader.AdvanceTime(TimeSpan.FromMilliseconds(16));

            uiShader.Capture();
            Assert.IsTrue(bar.IsLifted);
            Assert.AreEqual(2, uiShader.Scene.LayerComposites.Length, "Expected track layer plus lifted refractive lens layer above content.");

            int liquidComposites = 0;
            int liquidPassCount = 0;
            for (int i = 0; i < uiShader.Scene.LayerComposites.Length; i++)
            {
                uint effectIndex = uiShader.Scene.LayerComposites[i].Effect;
                if (effectIndex == 0)
                    continue;
                LayerEffectData effect = uiShader.Scene.LayerEffects[(int)effectIndex - 1];
                SceneEffectPass lastPass = uiShader.Scene.EffectPasses[effect.PassStart + effect.PassCount - 1];
                if (lastPass.Kind == SceneEffectPass.ShaderKind &&
                    ReferenceEquals(lastPass.Shader, GlassShaders.LiquidLensShader))
                {
                    liquidComposites++;
                    liquidPassCount = effect.PassCount;
                    Assert.AreEqual(EffectSource.Backdrop, lastPass.Input0);
                    Assert.AreEqual(EffectSource.None, lastPass.Input1);
                    Assert.AreEqual(default, uiShader.Scene.LayerComposites[i].CornerRadii);
                    Assert.IsTrue(lastPass.Value >= 20f);
                    System.Numerics.Vector4 p1 = uiShader.Scene.EffectParameters[lastPass.ParamStart + 1];
                    System.Numerics.Vector4 p2 = uiShader.Scene.EffectParameters[lastPass.ParamStart + 2];
                    System.Numerics.Vector4 p3 = uiShader.Scene.EffectParameters[lastPass.ParamStart + 3];
                    Assert.IsGreaterThan(p1.Y, p1.X);
                    Assert.IsGreaterThan(p1.W, p1.Z);
                    Assert.IsGreaterThan(0f, p2.X);
                    Assert.IsGreaterThan(0f, p2.Z);
                    Assert.IsGreaterThan(0f, p2.W);
                    Assert.IsGreaterThan(0.5f, p3.X);
                }
            }
            Assert.AreEqual(1, liquidComposites, "Expected 1 LiquidLensShader layer when lifted.");
            Assert.AreEqual(1, liquidPassCount, "Single-pass lifted lens must execute in 1 shader pass.");

            uiShader.Window.Pointer(new PointerEvent(PointerEventKind.Up, pressPt, PointerButton.Primary));
            uiShader.RunAnimations(TimeSpan.FromSeconds(5));
            uiShader.Capture();
            Assert.IsFalse(bar.IsLifted);
            Assert.AreEqual(1, uiShader.Scene.LayerComposites.Length);
        }

        // Software fallback + steady zero allocation after warm-up.
        {
            int selected = 0;
            GlassSegmentBarNode bar = GlassSegmentBar(() => selected, i => selected = i, "One", "Two", "Three");
            using var uiSw = UITest.Mount(() =>
                Stack(
                    SolidBox(320, 96, Color.Rgb(30, 90, 200)),
                    bar).Width(320).Height(96),
                new Size(320, 96));

            uiSw.Capture();
            int beforeQuads = uiSw.Scene.Quads.Length;
            float restingLastHeight = uiSw.Scene.Quads[^1].Bounds.Height;
            Assert.AreEqual(1, uiSw.Scene.LayerComposites.Length);

            Allocations.AssertNone(20, _ =>
            {
                bar.InvalidatePaint();
                Assert.IsTrue(uiSw.Window.Frame());
            }, "software fallback frames of a segment bar");

            Rect swSlot0 = bar.Items[0].Bounds;
            Point swPressPt = new(bar.Bounds.X + swSlot0.X + swSlot0.Width * 0.5f, bar.Bounds.Y + swSlot0.Y + swSlot0.Height * 0.5f);
            uiSw.Window.Pointer(new PointerEvent(PointerEventKind.Down, swPressPt, PointerButton.Primary));
            for (int f = 0; f < 16; f++)
                uiSw.AdvanceTime(TimeSpan.FromMilliseconds(16));
            uiSw.Capture();
            Assert.IsTrue(bar.IsLifted);
            Assert.AreEqual(1, uiSw.Scene.LayerComposites.Length, "Zero-blur software fallback keeps 1 frosted track layer and draws a translucent veil quad.");
            Assert.AreEqual(beforeQuads, uiSw.Scene.Quads.Length, "Software fallback when lifted swaps resting pill quad for expanded capsule veil quad.");
            Assert.IsGreaterThan(restingLastHeight, uiSw.Scene.Quads[^1].Bounds.Height);
            for (int i = 0; i < uiSw.Scene.EffectPasses.Length; i++)
                Assert.AreNotEqual(SceneEffectPass.ShaderKind, uiSw.Scene.EffectPasses[i].Kind);
            uiSw.Window.Pointer(new PointerEvent(PointerEventKind.Up, swPressPt, PointerButton.Primary));
        }
    }

    [TestMethod]
    public void GlassMaterialIdentitySuppressesLayersWhileKeepingChildren()
    {
        Assert.AreEqual(GlassKind.Identity, GlassMaterial.Identity.Kind);

        using (var uiSurface = UITest.Mount(() =>
            Stack(
                SolidBox(240, 120, Color.Rgb(40, 100, 200)),
                GlassSurface(Text("PassThrough")).Material(GlassMaterial.Identity).Width(160).Height(48).CornerRadius(16))
            .Width(240).Height(120),
            new Size(240, 120),
            new TestOptions { CreateRenderer = static () => new EffectCapableRenderer() }))
        {
            uiSurface.Capture();
            Assert.AreEqual(0, uiSurface.Scene.LayerComposites.Length);
            Assert.AreEqual(1, uiSurface.Scene.Quads.Length, "Only the SolidBox backdrop quad should be emitted.");
            Assert.IsGreaterThan(0, uiSurface.Scene.MonoSprites.Length);
        }

        using (var uiContainer = UITest.Mount(() =>
            Stack(
                GlassContainer(
                    GlassSurface(Text("One")).Width(60).Height(32).CornerRadius(12),
                    GlassSurface(Text("Two")).Width(60).Height(32).CornerRadius(12))
                .Material(GlassMaterial.Identity)
                .Gap(8))
            .Width(240).Height(80),
            new Size(240, 80),
            new TestOptions { CreateRenderer = static () => new EffectCapableRenderer() }))
        {
            uiContainer.Capture();
            Assert.AreEqual(0, uiContainer.Scene.LayerComposites.Length);
            Assert.AreEqual(0, uiContainer.Scene.Quads.Length);
            Assert.IsGreaterThan(0, uiContainer.Scene.MonoSprites.Length);
        }
    }

    [TestMethod]
    public void GlassAppearanceStyleSwitchesRegularBetweenClearAndIdentity()
    {
        var shaderOptions = new TestOptions { CreateRenderer = static () => new EffectCapableRenderer() };
        try
        {
            GlassMaterial customTintLiquid = GlassMaterial.Liquid
                .WithTint(Color.Rgb(20, 130, 230))
                .WithTintOpacity(0.35f)
                .WithInteractive(false)
                .WithElasticScale(0.10f);

            GlassMaterial clearConverted = GlassAppearance.ApplyStyleMode(customTintLiquid, GlassStyleMode.Clear);
            Assert.AreEqual(GlassKind.Clear, clearConverted.Kind);
            Assert.AreEqual(customTintLiquid.Tint, clearConverted.Tint);
            Assert.AreEqual(0.35f, clearConverted.TintOpacity, 0.001f);
            Assert.IsFalse(clearConverted.Interactive);
            Assert.AreEqual(0.10f, clearConverted.ElasticScale, 0.001f);

            Assert.AreEqual(GlassMaterial.Acrylic, GlassAppearance.ApplyStyleMode(GlassMaterial.Acrylic, GlassStyleMode.Clear));
            Assert.AreEqual(GlassMaterial.Frosted, GlassAppearance.ApplyStyleMode(GlassMaterial.Frosted, GlassStyleMode.Clear));
            Assert.AreEqual(GlassKind.Identity, GlassAppearance.ApplyStyleMode(GlassMaterial.Acrylic, GlassStyleMode.Identity).Kind);

            GlassSurfaceNode liquidSurface = GlassSurface(Text("Regular")).Material(GlassMaterial.Liquid).Width(180).Height(64).CornerRadius(20);
            GlassSurfaceNode acrylicSurface = GlassSurface(Text("Acrylic")).Material(GlassMaterial.Acrylic).Width(180).Height(64).CornerRadius(20);

            using var ui = UITest.Mount(() =>
                Stack(Column(liquidSurface, acrylicSurface).Gap(10)).Width(240).Height(180),
                new Size(240, 180),
                shaderOptions);

            ui.Capture();
            Assert.AreEqual(2, ui.Scene.LayerComposites.Length);

            GlassAppearance.Style = GlassStyleMode.Clear;
            ui.Capture();
            Assert.AreEqual(2, ui.Scene.LayerComposites.Length);

            int clearCount = 0;
            int acrylicCount = 0;
            for (int i = 0; i < ui.Scene.LayerComposites.Length; i++)
            {
                LayerEffectData eff = ui.Scene.LayerEffects[(int)ui.Scene.LayerComposites[i].Effect - 1];
                SceneEffectPass pass = ui.Scene.EffectPasses[eff.PassStart + eff.PassCount - 1];
                if (ReferenceEquals(pass.Shader, GlassShaders.LiquidShader) &&
                    ui.Scene.EffectParameters[pass.ParamStart + 2].W < -0.5f)
                    clearCount++;
                else if (ReferenceEquals(pass.Shader, GlassShaders.AcrylicShader))
                    acrylicCount++;
            }
            Assert.AreEqual(1, clearCount, "Global Style = Clear must switch Liquid to Clear optics.");
            Assert.AreEqual(1, acrylicCount, "Global Style = Clear must preserve explicit Acrylic material.");

            GlassAppearance.Style = GlassStyleMode.Identity;
            ui.Capture();
            Assert.AreEqual(0, ui.Scene.LayerComposites.Length, "Global Style = Identity must suppress glass layers.");

            GlassAppearance.Reset();
            ui.Capture();
            Assert.AreEqual(2, ui.Scene.LayerComposites.Length);
        }
        finally
        {
            GlassAppearance.Reset();
        }
    }

    [TestMethod]
    public void GlassAppearanceTintAmountDrivesBlurShaderAndSubtreeOverride()
    {
        var shaderOptions = new TestOptions { CreateRenderer = static () => new EffectCapableRenderer() };
        try
        {
            float lightBlur0 = GlassSurfaceNode.ComputeEffectiveBlurRadius(GlassMaterial.Liquid, 200f, dark: false, tintAmount: 0f);
            float lightBlur50 = GlassSurfaceNode.ComputeEffectiveBlurRadius(GlassMaterial.Liquid, 200f, dark: false, tintAmount: 0.5f);
            float lightBlur100 = GlassSurfaceNode.ComputeEffectiveBlurRadius(GlassMaterial.Liquid, 200f, dark: false, tintAmount: 1f);
            Assert.IsLessThan(lightBlur50, lightBlur0);
            Assert.IsLessThan(lightBlur100, lightBlur50);

            float darkBlur0 = GlassSurfaceNode.ComputeEffectiveBlurRadius(GlassMaterial.Liquid, 200f, dark: true, tintAmount: 0f);
            float darkBlur50 = GlassSurfaceNode.ComputeEffectiveBlurRadius(GlassMaterial.Liquid, 200f, dark: true, tintAmount: 0.5f);
            float darkBlur100 = GlassSurfaceNode.ComputeEffectiveBlurRadius(GlassMaterial.Liquid, 200f, dark: true, tintAmount: 1f);
            Assert.IsLessThan(darkBlur50, darkBlur0);
            Assert.IsLessThan(darkBlur100, darkBlur50);

            float[] levels = [0f, 0.5f, 1f];
            foreach (bool isDark in (bool[])[false, true])
            {
                foreach (float level in levels)
                {
                    GlassAppearance.TintAmount = level;
                    using var uiLevel = UITest.Mount(() =>
                        Stack(
                            GlassSurface(SizedBox(200, 120)).Material(GlassMaterial.Liquid).Width(200).Height(120).CornerRadius(20))
                        .Width(280).Height(180)
                        .Theme(isDark ? Theme.Dark : Theme.Light),
                        new Size(280, 180),
                        shaderOptions);

                    uiLevel.Capture();
                    Assert.AreEqual(1, uiLevel.Scene.LayerComposites.Length);
                    LayerEffectData eff = uiLevel.Scene.LayerEffects[(int)uiLevel.Scene.LayerComposites[0].Effect - 1];
                    SceneEffectPass pass = uiLevel.Scene.EffectPasses[eff.PassStart + eff.PassCount - 1];
                    Assert.AreSame(GlassShaders.LiquidShader, pass.Shader);

                    System.Numerics.Vector4 p2 = uiLevel.Scene.EffectParameters[pass.ParamStart + 2];
                    System.Numerics.Vector4 p3 = uiLevel.Scene.EffectParameters[pass.ParamStart + 3];
                    float expectedW = isDark ? (2f + level) : level;
                    Assert.AreEqual(expectedW, p3.W, 0.001f);
                    float expectedChroma = GlassSurfaceNode.ComputeLiquidChromaScale(GlassMaterial.Liquid, 120f, isDark, level);
                    Assert.AreEqual(expectedChroma, p2.Y, 0.001f);
                }
            }

            // Subtree overrides win over global settings without affecting siblings.
            GlassAppearance.TintAmount = 0.25f;
            GlassAppearance.Style = GlassStyleMode.Regular;

            GlassSurfaceNode globalChild = GlassSurface(Text("Global")).Material(GlassMaterial.Liquid).Width(140).Height(48).CornerRadius(16);
            GlassSurfaceNode overrideTintChild = GlassSurface(Text("OverrideTint")).Material(GlassMaterial.Liquid).Width(140).Height(48).CornerRadius(16)
                .GlassTintAmount(0.90f);
            GlassSurfaceNode combinedSubtreeChild = GlassSurface(Text("Combined")).Material(GlassMaterial.Liquid).Width(140).Height(48).CornerRadius(16);

            using var uiSubtree = UITest.Mount(() =>
                Column(
                    globalChild,
                    overrideTintChild,
                    Stack(combinedSubtreeChild).GlassStyle(GlassStyleMode.Clear).GlassTintAmount(0.80f))
                .Gap(8)
                .Width(200).Height(200),
                new Size(200, 200),
                shaderOptions);

            uiSubtree.Capture();
            Assert.AreEqual(3, uiSubtree.Scene.LayerComposites.Length);

            LayerEffectData eff0 = uiSubtree.Scene.LayerEffects[(int)uiSubtree.Scene.LayerComposites[0].Effect - 1];
            LayerEffectData eff1 = uiSubtree.Scene.LayerEffects[(int)uiSubtree.Scene.LayerComposites[1].Effect - 1];
            LayerEffectData eff2 = uiSubtree.Scene.LayerEffects[(int)uiSubtree.Scene.LayerComposites[2].Effect - 1];

            SceneEffectPass pass0 = uiSubtree.Scene.EffectPasses[eff0.PassStart + eff0.PassCount - 1];
            SceneEffectPass pass1 = uiSubtree.Scene.EffectPasses[eff1.PassStart + eff1.PassCount - 1];
            SceneEffectPass pass2 = uiSubtree.Scene.EffectPasses[eff2.PassStart + eff2.PassCount - 1];

            Assert.AreEqual(0.25f, uiSubtree.Scene.EffectParameters[pass0.ParamStart + 3].W, 0.001f);
            Assert.AreEqual(0.90f, uiSubtree.Scene.EffectParameters[pass1.ParamStart + 3].W, 0.001f);
            Assert.AreEqual(-1f, uiSubtree.Scene.EffectParameters[pass2.ParamStart + 2].W, 0.001f);
            Assert.AreEqual(0.80f, uiSubtree.Scene.EffectParameters[pass2.ParamStart + 3].W, 0.001f);
        }
        finally
        {
            GlassAppearance.Reset();
        }
    }

    [TestMethod]
    public void GlassAppearanceFollowsSystemReaderAndKeepsReduceTransparencyIndependent()
    {
        var shaderOptions = new TestOptions { CreateRenderer = static () => new EffectCapableRenderer() };
        try
        {
            float? mockSystemTint = 0.72f;
            bool mockSystemReduce = false;
            GlassAppearance.SystemTintReaderForTests = () => mockSystemTint;
            GlassAppearance.SystemReduceTransparencyReaderForTests = () => mockSystemReduce;

            Assert.IsNull(GlassAppearance.TintAmount);
            Assert.IsNull(GlassAppearance.ReducesTransparency);
            Assert.AreEqual(0.72f, GlassAppearance.EffectiveTintAmount, 0.001f);
            Assert.IsFalse(GlassAppearance.EffectiveReducesTransparency);

            // Turning on ReduceTransparency must NOT alter EffectiveTintAmount.
            mockSystemReduce = true;
            GlassAppearance.RefreshFromSystem();
            Assert.IsTrue(GlassAppearance.EffectiveReducesTransparency);
            Assert.AreEqual(0.72f, GlassAppearance.EffectiveTintAmount, 0.001f);

            // Absent system key falls back cleanly to DefaultTintAmount (0.5f).
            mockSystemTint = null;
            GlassAppearance.RefreshFromSystem();
            Assert.IsNull(GlassAppearance.SystemTintAmount);
            Assert.AreEqual(GlassAppearance.DefaultTintAmount, GlassAppearance.EffectiveTintAmount, 0.001f);

            // When ReducesTransparency is true, Surface, Container, and SegmentBar all emit 0 backdrop layers and opaque quads.
            GlassAppearance.ReducesTransparency = true;

            GlassSegmentBarNode seg = GlassSegmentBar("A", "B", "C");
            using var uiRt = UITest.Mount(() =>
                Column(
                    GlassSurface(Text("Card")).Material(GlassMaterial.Liquid).Width(160).Height(56).CornerRadius(16),
                    GlassContainer(
                        GlassSurface(Text("P1")).Width(60).Height(32).CornerRadius(16),
                        GlassSurface(Text("P2")).Width(60).Height(32).CornerRadius(16)).Gap(8),
                    seg)
                .Gap(10)
                .Width(320).Height(220),
                new Size(320, 220),
                shaderOptions);

            uiRt.Capture();
            Assert.AreEqual(0, uiRt.Scene.LayerComposites.Length, "Reduced transparency must emit 0 blurred/refractive glass layers.");
            // 1 surface quad + 2 container child quads + 1 segment bar track quad + 1 capsule quad = 5 quads.
            Assert.AreEqual(5, uiRt.Scene.Quads.Length);
            for (int i = 0; i < 4; i++)
                Assert.AreEqual(1f, uiRt.Scene.Quads[i].Background.A, 0.001f);
            Assert.AreEqual(1f, uiRt.Scene.Quads[4].Background.A, 0.001f);

            // Disabling ReduceTransparency live repaints back to glass layers while preserving TintAmount.
            mockSystemTint = 0.25f;
            GlassAppearance.RefreshFromSystem();
            GlassAppearance.ReducesTransparency = false;
            uiRt.Capture();
            Assert.IsGreaterThan(0, uiRt.Scene.LayerComposites.Length);
            Assert.AreEqual(0.25f, GlassAppearance.EffectiveTintAmount, 0.001f);
        }
        finally
        {
            GlassAppearance.Reset();
        }
    }

    [TestMethod]
    public void SingleMeasureLayoutHandlesStretchedSurfaceAndSegmentBarCleanly()
    {
        GlassSurfaceNode surface = GlassSurface(
            SizedBox(180, 56),
            SizedBox(60, 24).AlignSelf(Align.Center, Align.Center))
            .ItemAlignment(Align.Stretch);

        GlassSegmentBarNode bar = GlassSegmentBar("A", "Longer Tab", "C")
            .EqualItemWidths(true)
            .AlignSelf(Align.Stretch);

        using var ui = UITest.Mount(() =>
            Column(surface, bar).Gap(12).AlignItems(Align.Stretch).Width(360).Height(200),
            new Size(360, 200));

        ui.Capture();
        Assert.AreEqual(360f, surface.Bounds.Width, 0.5f);
        Assert.AreEqual(360f, bar.Bounds.Width, 0.5f);
        float c0 = bar.Items[0].Bounds.X + bar.Items[0].Bounds.Width * 0.5f;
        float c1 = bar.Items[1].Bounds.X + bar.Items[1].Bounds.Width * 0.5f;
        float c2 = bar.Items[2].Bounds.X + bar.Items[2].Bounds.Width * 0.5f;
        Assert.AreEqual(c1 - c0, c2 - c1, 1.5f);
        Assert.AreEqual(c0, bar.CapsuleBounds.X + bar.CapsuleBounds.Width * 0.5f, 0.8f);
        Assert.IsGreaterThan(80f, bar.CapsuleBounds.Width);
    }

    [TestMethod]
    public void GlassAppearanceSubtreeKeysAreIndependentAcrossNesting()
    {
        var shaderOptions = new TestOptions { CreateRenderer = static () => new EffectCapableRenderer() };
        try
        {
            GlassAppearance.Reset();
            GlassAppearance.SystemTintReaderForTests = static () => null;
            GlassAppearance.SystemReduceTransparencyReaderForTests = static () => false;

            GlassSurfaceNode identityInnerTint = GlassSurface(Text("Inner")).Material(GlassMaterial.Liquid)
                .Width(140).Height(48).CornerRadius(16)
                .GlassTintAmount(0.9f);
            GlassSurfaceNode reduceInnerTint = GlassSurface(Text("Reduce")).Material(GlassMaterial.Liquid)
                .Width(140).Height(48).CornerRadius(16)
                .GlassTintAmount(0.2f);

            using (var uiIdentity = UITest.Mount(() =>
                Stack(identityInnerTint).GlassStyle(GlassStyleMode.Identity).Width(200).Height(100),
                new Size(200, 100),
                shaderOptions))
            {
                uiIdentity.Capture();
                GlassAppearance.Resolve(identityInnerTint, out GlassStyleMode resolvedStyle, out float resolvedTint, out _);
                Assert.AreEqual(GlassStyleMode.Identity, resolvedStyle);
                Assert.AreEqual(0.9f, resolvedTint, 0.001f);
                Assert.AreEqual(0, uiIdentity.Scene.LayerComposites.Length);
            }

            using (var uiReduce = UITest.Mount(() =>
                Stack(reduceInnerTint).GlassReducesTransparency(true).Width(200).Height(100),
                new Size(200, 100),
                shaderOptions))
            {
                uiReduce.Capture();
                GlassAppearance.Resolve(reduceInnerTint, out _, out float resolvedTint, out bool resolvedReduce);
                Assert.IsTrue(resolvedReduce);
                Assert.AreEqual(0.2f, resolvedTint, 0.001f);
                Assert.AreEqual(0, uiReduce.Scene.LayerComposites.Length);
                Assert.AreEqual(1, uiReduce.Scene.Quads.Length);
                Assert.AreEqual(1f, uiReduce.Scene.Quads[0].Background.A, 0.001f);
            }
        }
        finally
        {
            GlassAppearance.Reset();
        }
    }

    [TestMethod]
    public void GlassAppearanceMountedSubtreeRepaintsLiveOnOverrideChange()
    {
        var shaderOptions = new TestOptions { CreateRenderer = static () => new EffectCapableRenderer() };
        try
        {
            GlassAppearance.Reset();
            GlassAppearance.SystemTintReaderForTests = static () => null;
            GlassAppearance.SystemReduceTransparencyReaderForTests = static () => false;

            GlassSurfaceNode surface = GlassSurface(Text("Live")).Material(GlassMaterial.Liquid)
                .Width(160).Height(56).CornerRadius(18);
            StackLayout parent = Stack(surface).Width(240).Height(120).GlassStyle(GlassStyleMode.Regular);

            using (var ui = UITest.Mount(() => parent, new Size(240, 120), shaderOptions))
            {
                ui.Capture();
                Assert.AreEqual(1, ui.Scene.LayerComposites.Length);

                parent.GlassStyle(GlassStyleMode.Identity);
                ui.Capture();
                Assert.AreEqual(0, ui.Scene.LayerComposites.Length);

                parent.GlassStyle(GlassStyleMode.Clear);
                ui.Capture();
                Assert.AreEqual(1, ui.Scene.LayerComposites.Length);
            }

            var tintSignal = new Signal<float>(0.30f);
            var reduceSignal = new Signal<bool>(false);
            GlassSurfaceNode reactiveSurface = GlassSurface(Text("Reactive")).Material(GlassMaterial.Liquid)
                .Width(160).Height(56).CornerRadius(18);
            StackLayout reactiveParent = Stack(reactiveSurface).Width(240).Height(120)
                .GlassTintAmount(() => tintSignal.Value)
                .GlassReducesTransparency(() => reduceSignal.Value);

            using (var uiReactive = UITest.Mount(() => reactiveParent, new Size(240, 120), shaderOptions))
            {
                uiReactive.Capture();
                Assert.AreEqual(1, uiReactive.Scene.LayerComposites.Length);
                LayerEffectData eff = uiReactive.Scene.LayerEffects[(int)uiReactive.Scene.LayerComposites[0].Effect - 1];
                SceneEffectPass pass = uiReactive.Scene.EffectPasses[eff.PassStart + eff.PassCount - 1];
                Assert.AreEqual(0.30f, uiReactive.Scene.EffectParameters[pass.ParamStart + 3].W, 0.001f);

                tintSignal.Value = 0.85f;
                uiReactive.Capture();
                eff = uiReactive.Scene.LayerEffects[(int)uiReactive.Scene.LayerComposites[0].Effect - 1];
                pass = uiReactive.Scene.EffectPasses[eff.PassStart + eff.PassCount - 1];
                Assert.AreEqual(0.85f, uiReactive.Scene.EffectParameters[pass.ParamStart + 3].W, 0.001f);

                reduceSignal.Value = true;
                uiReactive.Capture();
                Assert.AreEqual(0, uiReactive.Scene.LayerComposites.Length);
                Assert.AreEqual(1, uiReactive.Scene.Quads.Length);
                Assert.AreEqual(1f, uiReactive.Scene.Quads[0].Background.A, 0.001f);
            }
        }
        finally
        {
            GlassAppearance.Reset();
        }
    }

    [TestMethod]
    public void GlassContainerHonorsPerChildIdentityAndReducesTransparency()
    {
        var shaderOptions = new TestOptions { CreateRenderer = static () => new EffectCapableRenderer() };
        try
        {
            GlassAppearance.Reset();
            GlassAppearance.SystemTintReaderForTests = static () => null;
            GlassAppearance.SystemReduceTransparencyReaderForTests = static () => false;

            GlassSurfaceNode soleIdentity = GlassSurface(Text("Sole")).Width(90).Height(40).CornerRadius(16)
                .GlassStyle(GlassStyleMode.Identity);
            using (var uiSole = UITest.Mount(() =>
                GlassContainer(soleIdentity).Material(GlassMaterial.Liquid).MergeRadius(16),
                new Size(200, 80),
                shaderOptions))
            {
                uiSole.Capture();
                Assert.AreEqual(0, uiSole.Scene.LayerComposites.Length);
                Assert.AreEqual(0, uiSole.Scene.Quads.Length);
            }

            GlassSurfaceNode reducedChild = GlassSurface(Text("Opaque")).Width(70).Height(36).CornerRadius(16)
                .GlassReducesTransparency(true);
            GlassSurfaceNode normalChild = GlassSurface(Text("Glass")).Width(70).Height(36).CornerRadius(16);
            GlassContainerNode mixed = GlassContainer(reducedChild, normalChild)
                .Material(GlassMaterial.Liquid)
                .MergeRadius(16)
                .Gap(8);

            Assert.IsFalse(mixed.OwnsGlassSurface(reducedChild));
            Assert.IsTrue(mixed.OwnsGlassSurface(normalChild));

            using (var uiMixed = UITest.Mount(() => mixed, new Size(220, 80), shaderOptions))
            {
                uiMixed.Capture();
                Assert.AreEqual(1, uiMixed.Scene.LayerComposites.Length);
                Assert.AreEqual(1, uiMixed.Scene.Quads.Length);
                Assert.AreEqual(1f, uiMixed.Scene.Quads[0].Background.A, 0.001f);
            }
        }
        finally
        {
            GlassAppearance.Reset();
        }
    }

    [TestMethod]
    public void GlassSegmentBarReducedMotionSlowDragSelectsDraggedItem()
    {
        int selected = 0;
        GlassSegmentBarNode bar = GlassSegmentBar(() => selected, i => selected = i, "One", "Two", "Three");
        using var ui = UITest.Mount(() => Stack(bar).Width(320).Height(96), new Size(320, 96));
        ui.Host.Clock.ReducesMotion = true;

        Rect slot0 = bar.Items[0].Bounds;
        Rect slot2 = bar.Items[2].Bounds;
        float startX = bar.Bounds.X + slot0.X + slot0.Width * 0.5f;
        float endX = bar.Bounds.X + slot2.X + slot2.Width * 0.5f;
        float y = bar.Bounds.Y + slot0.Y + slot0.Height * 0.5f;

        ui.Window.Pointer(new PointerEvent(PointerEventKind.Down, new Point(startX, y), PointerButton.Primary));
        const int steps = 20;
        for (int s = 1; s <= steps; s++)
        {
            float px = startX + (endX - startX) * (s / (float)steps);
            ui.Window.Pointer(new PointerEvent(PointerEventKind.Move, new Point(px, y), PointerButton.None));
            ui.AdvanceTime(TimeSpan.FromMilliseconds(32));
        }
        ui.Window.Pointer(new PointerEvent(PointerEventKind.Up, new Point(endX, y), PointerButton.Primary));

        Assert.AreEqual(2, selected);
        Assert.IsFalse(bar.IsAnimating);
        Assert.AreEqual(endX - bar.Bounds.X, bar.CapsuleBounds.X + bar.CapsuleBounds.Width * 0.5f, 1.0f);
    }

    [TestMethod]
    public void GlassSegmentBarIdentityTakesPriorityOverReducesTransparency()
    {
        var shaderOptions = new TestOptions { CreateRenderer = static () => new EffectCapableRenderer() };
        try
        {
            GlassAppearance.Reset();
            GlassSegmentBarNode bar = GlassSegmentBar("Tab 1", "Tab 2", "Tab 3")
                .GlassStyle(GlassStyleMode.Identity)
                .GlassReducesTransparency(true);

            using var ui = UITest.Mount(() => Stack(bar).Width(320).Height(96), new Size(320, 96), shaderOptions);
            ui.Capture();

            Assert.AreEqual(0, ui.Scene.LayerComposites.Length);
            Assert.AreEqual(1, ui.Scene.Quads.Length);
            Assert.AreEqual(1f, ui.Scene.Quads[0].Background.A, 0.001f);
            Assert.IsLessThan(bar.Bounds.Width * 0.6f, ui.Scene.Quads[0].Bounds.Width);
        }
        finally
        {
            GlassAppearance.Reset();
        }
    }

    [TestMethod]
    public void InteractiveGlassSurfaceStopsAnimatingWhenReleasedOutsideAndPassesChildClicks()
    {
        GlassSurfaceNode surface = GlassSurface(Text("DragOut")).Width(120).Height(48).CornerRadius(20).Interactive();
        using (var ui = UITest.Mount(() => Stack(surface).Width(260).Height(120), new Size(260, 120)))
        {
            Point inside = new(surface.Bounds.X + 60f, surface.Bounds.Y + 24f);
            Point outside = new(surface.Bounds.Right + 50f, surface.Bounds.Y + 24f);

            ui.Window.Pointer(new PointerEvent(PointerEventKind.Down, inside, PointerButton.Primary));
            Assert.IsTrue(surface.IsAnimating);
            ui.AdvanceTime(TimeSpan.FromMilliseconds(32));

            ui.Window.Pointer(new PointerEvent(PointerEventKind.Move, outside, PointerButton.None));
            ui.Window.Pointer(new PointerEvent(PointerEventKind.Up, outside, PointerButton.Primary));
            ui.AdvanceTime(TimeSpan.FromSeconds(5.12));

            Assert.IsFalse(surface.IsAnimating);
            Assert.AreEqual(1f, surface.StretchX, 0.0001f);
            Assert.AreEqual(1f, surface.StretchY, 0.0001f);
            Assert.AreEqual(0f, surface.PointerGlow, 0.0001f);
        }

        int childClicks = 0;
        Node buttonChild = Text("Act").Padding(14, 8).Clickable(() => childClicks++);
        GlassSurfaceNode hostSurface = GlassSurface(buttonChild).CornerRadius(18).Padding(12).Interactive();
        using (var uiClick = UITest.Mount(() => Stack(hostSurface).Width(200).Height(100), new Size(200, 100)))
        {
            uiClick.Click(buttonChild);
            Assert.AreEqual(1, childClicks);
            uiClick.AdvanceTime(TimeSpan.FromSeconds(5.12));
            Assert.IsFalse(hostSurface.IsAnimating);
        }
    }

    [TestMethod]
    public void GlassSegmentBarSkipsHiddenItemsInLayoutAndKeyboardNavigation()
    {
        var callbacks = new List<int>();
        int selected = 0;
        GlassSegmentBarNode bar = GlassSegmentBar(
            () => selected,
            i =>
            {
                selected = i;
                callbacks.Add(i);
            },
            "Hidden",
            "First",
            "Second");
        bar.Items[0].IsVisible = false;

        float baselineX;
        float baselineWidth;
        GlassSegmentBarNode baseline = GlassSegmentBar("First", "Second");
        using (var uiBaseline = UITest.Mount(() => Stack(baseline).Width(320).Height(96), new Size(320, 96)))
        {
            uiBaseline.Capture();
            baselineX = baseline.Items[0].Bounds.X;
            baselineWidth = baseline.Items[0].Bounds.Width;
        }

        using var ui = UITest.Mount(() => Stack(bar).Width(320).Height(96), new Size(320, 96));
        ui.Capture();

        Assert.AreEqual(baselineX, bar.Items[1].Bounds.X, 0.5f);
        Assert.AreEqual(baselineWidth, bar.Items[1].Bounds.Width, 0.5f);

        ui.Click(bar.Items[1]);
        ui.Press(Key.FromNamed(NamedKey.ArrowRight));
        ui.Press(Key.FromNamed(NamedKey.Home));

        CollectionAssert.AreEqual(new[] { 1, 2, 1 }, callbacks);
        Assert.AreEqual(1, selected);
    }

    [TestMethod]
    public void GlassSegmentBarExposesTabAccessibilityAndActivatesItems()
    {
        int selected = 0;
        GlassSegmentBarNode bar = GlassSegmentBar(() => selected, i => selected = i, "Discover", "Explore", "Studio");
        using var ui = UITest.Mount(() => Stack(bar).Width(360).Height(96), new Size(360, 96));

        AccessibleElement? tabList = ui.AccessibleElementOf(bar);
        Assert.IsNotNull(tabList);
        Assert.AreEqual(SemanticRole.TabList, tabList.Role);

        AccessibleElement? tab0 = ui.AccessibleElementOf(bar.Items[0]);
        AccessibleElement? tab1 = ui.AccessibleElementOf(bar.Items[1]);
        AccessibleElement? tab2 = ui.AccessibleElementOf(bar.Items[2]);
        Assert.IsNotNull(tab0);
        Assert.IsNotNull(tab1);
        Assert.IsNotNull(tab2);

        Assert.AreEqual(SemanticRole.Tab, tab0.Role);
        Assert.AreEqual(SemanticRole.Tab, tab1.Role);
        Assert.AreEqual(SemanticRole.Tab, tab2.Role);
        Assert.AreEqual("Discover", tab0.Name);
        Assert.AreEqual("Explore", tab1.Name);
        Assert.AreEqual("Studio", tab2.Name);
        Assert.AreEqual(true, tab0.Selected);
        Assert.AreEqual(false, tab1.Selected);
        Assert.AreEqual(false, tab2.Selected);

        Assert.IsTrue(ui.PerformAccessibilityAction(tab2, SemanticAction.Click));
        Assert.AreEqual(2, selected);
        Assert.AreEqual(2, bar.SelectedIndex);

        ui.RunAnimations(TimeSpan.FromSeconds(5));
        Rect slot2 = bar.Items[2].Bounds;
        Assert.AreEqual(slot2.X + slot2.Width * 0.5f, bar.CapsuleBounds.X + bar.CapsuleBounds.Width * 0.5f, 0.8f);

        AccessibleElement? updatedTab0 = ui.AccessibleElementOf(bar.Items[0]);
        AccessibleElement? updatedTab2 = ui.AccessibleElementOf(bar.Items[2]);
        Assert.IsNotNull(updatedTab0);
        Assert.IsNotNull(updatedTab2);
        Assert.AreEqual(false, updatedTab0.Selected);
        Assert.AreEqual(true, updatedTab2.Selected);
    }

    [TestMethod]
    public void GlassContainerIdentityDoesNotSwallowRegularChild()
    {
        var shaderOptions = new TestOptions { CreateRenderer = static () => new EffectCapableRenderer() };
        try
        {
            GlassAppearance.Reset();
            GlassAppearance.SystemReduceTransparencyReaderForTests = static () => false;

            GlassSurfaceNode child = GlassSurface(Text("Regular")).Width(90).Height(40).CornerRadius(16)
                .GlassStyle(GlassStyleMode.Regular);
            GlassContainerNode container = GlassContainer(child)
                .Material(GlassMaterial.Liquid)
                .MergeRadius(16)
                .GlassStyle(GlassStyleMode.Identity);

            using (var ui = UITest.Mount(() => Stack(container).Width(200).Height(100), new Size(200, 100), shaderOptions))
            {
                ui.Capture();

                Assert.IsFalse(container.OwnsGlassSurface(child));
                Assert.AreEqual(1, ui.Scene.LayerComposites.Length);
            }

            GlassSurfaceNode regChild = GlassSurface(Text("Reg")).Width(60).Height(32).CornerRadius(12)
                .GlassStyle(GlassStyleMode.Regular);
            GlassSurfaceNode clearChild = GlassSurface(Text("Clear")).Width(60).Height(32).CornerRadius(12)
                .GlassStyle(GlassStyleMode.Clear);
            GlassContainerNode matIdentityContainer = GlassContainer(regChild, clearChild)
                .Material(GlassMaterial.Identity)
                .MergeRadius(12);

            using (var uiMat = UITest.Mount(() => Stack(matIdentityContainer).Width(200).Height(100), new Size(200, 100), shaderOptions))
            {
                uiMat.Capture();
                Assert.IsFalse(matIdentityContainer.OwnsGlassSurface(regChild));
                Assert.IsFalse(matIdentityContainer.OwnsGlassSurface(clearChild));
                Assert.AreEqual(2, uiMat.Scene.LayerComposites.Length);

                matIdentityContainer.Material = GlassMaterial.Liquid;
                uiMat.Capture();
                Assert.IsTrue(matIdentityContainer.OwnsGlassSurface(regChild));
                Assert.IsTrue(matIdentityContainer.OwnsGlassSurface(clearChild));
                Assert.AreEqual(1, uiMat.Scene.LayerComposites.Length);
            }
        }
        finally
        {
            GlassAppearance.Reset();
        }
    }

    [TestMethod]
    public void GlassAppearanceFollowsCrossPlatformAppThemeAndSystemAppearanceReducesTransparency()
    {
        var shaderOptions = new TestOptions { CreateRenderer = static () => new EffectCapableRenderer() };
        try
        {
            AppTheme.ReducesTransparency = null;
            GlassAppearance.Reset();
            GlassAppearance.SystemTintReaderForTests = static () => null;
            Assert.IsNull(GlassAppearance.ReducesTransparency);
            Assert.IsNull(GlassAppearance.SystemReduceTransparencyReaderForTests);

            GlassSurfaceNode surface = GlassSurface(Text("Surface")).Width(90).Height(36).CornerRadius(12);
            GlassContainerNode container = GlassContainer(
                    GlassSurface(Text("A")).Width(60).Height(32).CornerRadius(10),
                    GlassSurface(Text("B")).Width(60).Height(32).CornerRadius(10))
                .Material(GlassMaterial.Liquid)
                .Gap(8)
                .MergeRadius(12);
            GlassSegmentBarNode bar = GlassSegmentBar("One", "Two");

            using (var ui = UITest.Mount(() =>
                Column(surface, container, bar).Gap(8).Width(280).Height(220),
                new Size(280, 220),
                shaderOptions))
            {
                ui.Capture();
                int initialLayers = ui.Scene.LayerComposites.Length;
                Assert.IsGreaterThan(0, initialLayers);

                AppTheme.ReducesTransparency = true;
                ui.RunUntilIdle();
                ui.Capture();
                Assert.IsTrue(surface.IsMounted);
                Assert.IsTrue(container.IsMounted);
                Assert.IsTrue(bar.IsMounted);
                Assert.AreEqual(0, ui.Scene.LayerComposites.Length);
                Assert.IsGreaterThan(0, ui.Scene.Quads.Length);
                for (int i = 0; i < ui.Scene.Quads.Length; i++)
                    Assert.AreEqual(1f, ui.Scene.Quads[i].Background.A, 0.001f);

                AppTheme.ReducesTransparency = false;
                ui.RunUntilIdle();
                ui.Capture();
                Assert.AreEqual(initialLayers, ui.Scene.LayerComposites.Length);

                AppTheme.ReducesTransparency = null;
                ui.Appearance = new SystemAppearance(IsDark: false) { ReducesTransparency = true };
                ui.Capture();
                Assert.AreEqual(0, ui.Scene.LayerComposites.Length);
                Assert.IsGreaterThan(0, ui.Scene.Quads.Length);
                for (int i = 0; i < ui.Scene.Quads.Length; i++)
                    Assert.AreEqual(1f, ui.Scene.Quads[i].Background.A, 0.001f);
            }

            AppTheme.ReducesTransparency = true;
            using (var uiSubtreeFalse = UITest.Mount(() =>
                Stack(GlassSurface(Text("OptOut")).Width(90).Height(36).CornerRadius(12).GlassReducesTransparency(false))
                    .Width(200).Height(80),
                new Size(200, 80),
                shaderOptions))
            {
                uiSubtreeFalse.Capture();
                Assert.AreEqual(1, uiSubtreeFalse.Scene.LayerComposites.Length);
            }

            GlassSegmentBarNode identityBar = GlassSegmentBar("Tab 1", "Tab 2", "Tab 3")
                .GlassStyle(GlassStyleMode.Identity);
            using (var uiIdentityBar = UITest.Mount(() =>
                Stack(identityBar).Width(320).Height(96),
                new Size(320, 96),
                shaderOptions))
            {
                uiIdentityBar.Capture();
                Assert.AreEqual(0, uiIdentityBar.Scene.LayerComposites.Length);
                Assert.AreEqual(1, uiIdentityBar.Scene.Quads.Length);
                Assert.AreEqual(1f, uiIdentityBar.Scene.Quads[0].Background.A, 0.001f);
                Assert.IsLessThan(identityBar.Bounds.Width * 0.6f, uiIdentityBar.Scene.Quads[0].Bounds.Width);
            }
        }
        finally
        {
            AppTheme.ReducesTransparency = null;
            GlassAppearance.Reset();
        }
    }

    private static GlassSurfaceNode[] CreateTenGlassChildren()
    {
        var items = new GlassSurfaceNode[10];
        for (int i = 0; i < items.Length; i++)
            items[i] = GlassSurface(SizedBox(18, 18)).Width(18).Height(18).CornerRadius(6);
        return items;
    }

    private sealed class EffectCapableRenderer : IRenderer
    {
        private readonly SoftwareRenderer _inner = new();

        public int MaxTextureSize => _inner.MaxTextureSize;

        public void Resize(PixelSize size) => _inner.Resize(size);

        public void Render(Scene scene, Color clear) => _inner.Render(scene, clear);

        public void Render(Scene scene, Color clear, FrameDamage damage) => _inner.Render(scene, clear, damage);

        public void RenderToPixels(Scene scene, PixelSize size, Color clear, Span<byte> rgba) =>
            _inner.RenderToPixels(scene, size, clear, rgba);

        public TextureId CreateTexture(PixelSize size, TextureFormat format) => _inner.CreateTexture(size, format);

        public void UpdateTexture(TextureId texture, int x, int y, int width, int height, ReadOnlySpan<byte> pixels) =>
            _inner.UpdateTexture(texture, x, y, width, height, pixels);

        public void DestroyTexture(TextureId texture) => _inner.DestroyTexture(texture);

        public bool SupportsEffect(EffectShader shader) => true;

        public void Dispose() => _inner.Dispose();
    }
}
