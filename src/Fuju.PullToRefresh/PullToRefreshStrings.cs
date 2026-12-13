namespace Fuju.PullToRefresh;

/// <summary>
/// What a pull to refresh reports to assistive technology. Replace <see cref="Current"/> with an instance that sets the
/// strings to translate, before the pull to refresh is created; the others keep their English wording.
/// </summary>
public sealed class PullToRefreshStrings
{
    /// <summary>The strings in use.</summary>
    public static PullToRefreshStrings Current { get; set; } = new();

    /// <summary>The action assistive technology offers to refresh the content (<c>"Refresh"</c>).</summary>
    public string Refresh { get; init; } = "Refresh";
}
