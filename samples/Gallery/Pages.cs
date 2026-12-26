using Fuju;

namespace Gallery;

/// <summary>A page of the gallery: one component, named as its package is, in the states worth seeing.</summary>
public sealed record Page(string Name, Func<Node> Content);

public static class Pages
{
    /// <summary>Every component's page, in alphabetical order.</summary>
    public static readonly Page[] All =
    [
        new("Fuju.Camera", CameraPage.Content),
        new("Fuju.Charts", ChartsPage.Content),
        new("Fuju.Editor", EditorPage.Content),
        new("Fuju.Editor Diff", DiffEditorPage.Content),
        new("Fuju.FlipView", FlipViewPage.Content),
        new("Fuju.Glass", GlassPage.Content),
        new("Fuju.LogView", LogViewPage.Content),
        new("Fuju.Lottie", LottiePage.Content),
        new("Fuju.Maps", MapsPage.Content),
        new("Fuju.Markdown", MarkdownPage.Content),
        new("Fuju.PullToRefresh", PullToRefreshPage.Content),
        new("Fuju.Rating", RatingPage.Content),
        new("Fuju.RichText", RichTextPage.Content),
        new("Fuju.Swipe", SwipePage.Content),
    ];
}
