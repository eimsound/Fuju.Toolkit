using Fuju;
using Fuju.Fluent;
using Fuju.Glass;
using static Fuju.Glass.GlassUI;
using static Fuju.UI;

namespace Gallery;

/// <summary>Gallery page showcasing <see cref="GlassSurfaceNode"/>, <see cref="GlassContainerNode"/>, and presets.</summary>
public static class GlassPage
{
    /// <summary>Builds the <see cref="Fuju.Glass"/> gallery demo page.</summary>
    public static Node Content() => new GlassDemo();
}

internal sealed partial class GlassDemo : Component
{
    private static readonly (string Name, string Description, GlassMaterial Material)[] s_presets =
    [
        ("Frosted", "Multi-pass blur with subtle tint veil", GlassMaterial.Frosted),
        ("Acrylic", "Luminosity balance, tint overlay, monochrome grain", GlassMaterial.Acrylic),
        ("Liquid", "Curved bezel refraction, chromatic shimmer, spring", GlassMaterial.Liquid),
        ("Clear", "High-clarity optical lens with crisp rim highlight", GlassMaterial.Clear),
        ("Prismatic", "Wide dispersion bezel with RGB edge separation", GlassMaterial.Prismatic),
    ];

    private static readonly float[] s_mergeRadii = [0f, 16f, 28f];
    private static readonly string[] s_mergeLabels = ["0 px (Separate)", "16 px (Soft bridge)", "28 px (Liquid merge)"];

    [State] public partial int ActiveMaterialIndex { get; set; } = 2;
    [State] public partial int MergePresetIndex { get; set; } = 2;
    [State] public partial int SelectedSegment { get; set; } = 0;

    protected override Node Build()
    {
        return Column(
            Text("Optical Glass & Liquid Merge").TextStyle(FluentTextStyles.Title),
            Text("Optical glass surfaces (Frosted, Acrylic, Liquid, Clear, Prismatic), elastic GlassSegmentBar navigation, and SDF smooth-min container blending rendered above live content.")
                .Wrap()
                .TextStyle(FluentTextStyles.Body),

            Column(
                Text("Material Presets").TextStyle(FluentTextStyles.Subtitle),
                Text("Each GlassSurface captures the rendered layer beneath it, runs a blur/refraction shader chain, and renders children crisp on top. Liquid, Clear, and Prismatic respond to pointer hover and press.")
                    .Wrap()
                    .TextStyle(FluentTextStyles.Caption),
                BuildPresetsShowcase())
                .Gap(8),

            Column(
                Text("Elastic Liquid Glass Capsule Bar (GlassSegmentBar)").TextStyle(FluentTextStyles.Subtitle),
                Text(() => $"Active tab: {SelectedSegment switch { 0 => "Discover", 1 => "Explore", 2 => "Studio", _ => "Settings" }} — click any segment or drag & flick across the bar.")
                    .Wrap()
                    .TextStyle(FluentTextStyles.Caption),
                BuildSegmentBarShowcase())
                .Gap(8),

            Column(
                Text("Liquid Merge Container (GlassContainer)").TextStyle(FluentTextStyles.Subtitle),
                Row(
                    Column(
                        Text("Container material").TextStyle(FluentTextStyles.BodyStrong),
                        Row(
                            BuildMaterialButton("Liquid", 2),
                            BuildMaterialButton("Clear", 3),
                            BuildMaterialButton("Prismatic", 4),
                            BuildMaterialButton("Acrylic", 1),
                            BuildMaterialButton("Frosted", 0))
                            .Gap(6))
                        .Gap(6),
                    Column(
                        Text("Smooth-min merge radius").TextStyle(FluentTextStyles.BodyStrong),
                        Row(
                            BuildMergeButton(0),
                            BuildMergeButton(1),
                            BuildMergeButton(2))
                            .Gap(6))
                        .Gap(6))
                    .Gap(24),
                BuildContainerShowcase())
                .Gap(10))
            .Gap(20);
    }

    private Node BuildMaterialButton(string label, int index)
    {
        if (ActiveMaterialIndex == index)
            return AccentButton(label, () => ActiveMaterialIndex = index);
        return Button(label, () => ActiveMaterialIndex = index);
    }

    private Node BuildMergeButton(int index)
    {
        string label = s_mergeLabels[index];
        if (MergePresetIndex == index)
            return AccentButton(label, () => MergePresetIndex = index);
        return Button(label, () => MergePresetIndex = index);
    }

    private static Node BuildPresetsShowcase()
    {
        var cards = new List<Node>(s_presets.Length);
        for (int i = 0; i < s_presets.Length; i++)
        {
            (string name, string desc, GlassMaterial mat) = s_presets[i];
            cards.Add(
                GlassSurface(
                    Column(
                        Text(name).TextStyle(FluentTextStyles.BodyStrong),
                        Text(desc).Wrap().TextStyle(FluentTextStyles.Caption))
                        .Gap(4))
                    .Material(mat)
                    .CornerRadius(16)
                    .Padding(16, 14)
                    .Width(176)
                    .Height(98));
        }

        return Stack(
            BuildColorfulBackdrop(height: 248),
            Wrap(cards.ToArray())
                .Gap(12)
                .Padding(16)
                .AlignSelf(Align.Center))
            .CornerRadius(16)
            .Clip();
    }

    private Node BuildSegmentBarShowcase()
    {
        GlassSegmentBarNode bar = GlassSegmentBar(
                () => SelectedSegment,
                i => SelectedSegment = i,
                "Discover",
                "Explore",
                "Studio",
                "Settings")
            .AlignSelf(Align.Center);

        return Stack(
            BuildColorfulBackdrop(height: 128),
            Column(bar).Padding(12).AlignSelf(Align.Center))
            .CornerRadius(16)
            .Clip();
    }

    private Node BuildContainerShowcase()
    {
        GlassContainerNode container = GlassContainer(
            GlassSurface(
                Text("Overview").TextStyle(FluentTextStyles.BodyStrong))
                .CornerRadius(20)
                .Padding(18, 12),
            GlassSurface(
                Text("Optics").TextStyle(FluentTextStyles.BodyStrong))
                .CornerRadius(20)
                .Padding(18, 12),
            GlassSurface(
                Text("Merge").TextStyle(FluentTextStyles.BodyStrong))
                .CornerRadius(20)
                .Padding(18, 12))
            .Material(() => s_presets[ActiveMaterialIndex].Material)
            .MergeRadius(() => s_mergeRadii[MergePresetIndex])
            .Gap(8)
            .AlignSelf(Align.Center);

        return Stack(
            BuildColorfulBackdrop(height: 156),
            container.Padding(12))
            .CornerRadius(16)
            .Clip();
    }

    private static Node BuildColorfulBackdrop(float height)
    {
        return Stack(
            Row(
                Column()
                    .Background(new Color(0.92f, 0.24f, 0.34f, 1f))
                    .Grow(1)
                    .Height(height),
                Column()
                    .Background(new Color(0.98f, 0.62f, 0.16f, 1f))
                    .Grow(1)
                    .Height(height),
                Column()
                    .Background(new Color(0.14f, 0.72f, 0.56f, 1f))
                    .Grow(1)
                    .Height(height),
                Column()
                    .Background(new Color(0.16f, 0.44f, 0.94f, 1f))
                    .Grow(1)
                    .Height(height))
                .Height(height),
            Column(
                Text("OPTICAL BACKDROP • REFRACTION & LUMINOSITY")
                    .Foreground(new Color(1f, 1f, 1f, 0.38f))
                    .FontSize(22),
                Text("FUJU GLASS • SDF CAPSULE BRIDGING • CHROMATIC BEZEL")
                    .Foreground(new Color(0f, 0f, 0f, 0.28f))
                    .FontSize(14))
                .Gap(8)
                .AlignSelf(Align.Center))
            .Height(height);
    }
}
