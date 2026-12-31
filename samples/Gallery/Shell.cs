using Fuju;
using static Fuju.UI;

namespace Gallery;

/// <summary>The list of pages beside the page chosen, in the language and region chosen above the list.</summary>
public sealed partial class Shell : Component
{
    private const string AsSystem = "System";

    // A few that differ in what they change: scripts, plurals, digits, separators, the order of a date, the direction.
    private static readonly string[] s_languages =
        [AsSystem, "ar", "de", "en", "es", "fr", "he", "hi", "ja", "ko", "pl", "pt", "ru", "tr", "zh-Hans", "zh-Hant"];

    private static readonly string[] s_regions =
        [AsSystem, "ar-EG", "de-CH", "de-DE", "en-GB", "en-US", "fr-FR", "hi-IN", "ja-JP", "zh-CN"];

    [State] public partial int Selected { get; set; }
    [State] public partial string Language { get; set; } = AsSystem;
    [State] public partial string Region { get; set; } = AsSystem;

    private UiLocale Locale => UiLocale.System
        .WithLanguage(Language == AsSystem ? null : Language)
        .WithRegion(Region == AsSystem ? null : Region);

    protected override Node Build()
    {
        if (Pages.All.Length == 0)
            return Text("No component has a page yet.").Padding(24);

        return SplitPanel(
            Column(
                Text("Language").TextStyle(FluentTextStyles.Caption),
                ComboBox(() => Language, v => Language = v, s_languages).AccessibleName("Language"),
                Text("Region").TextStyle(FluentTextStyles.Caption),
                ComboBox(() => Region, v => Region = v, s_regions).AccessibleName("Region"),
                RadioButtons(() => Selected, i => Selected = i, Pages.All.Select(p => p.Name).ToArray())).Gap(8).Padding(12),
            ScrollView(Column(Dynamic(() => Pages.All[Selected] is { } page ? page.Content().TestId("page:" + page.Name) : null))
                .Padding(24).AlignItems(Align.Stretch)).Provide(UiLocale.Key, () => Locale),
            startMinimum: 160, endMinimum: 320);
    }
}
