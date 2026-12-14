namespace Fuju.FlipView;

/// <summary>
/// What a flip view reports to assistive technology beyond Fuju's own strings (its buttons are named by
/// <see cref="ControlStrings.Previous"/> and <see cref="ControlStrings.Next"/>). Replace <see cref="Current"/> with an
/// instance that sets the strings to translate; open flip views take the new strings the next time they describe
/// themselves.
/// </summary>
public sealed class FlipViewStrings
{
    /// <summary>The strings in use.</summary>
    public static FlipViewStrings Current { get; set; } = new();

    /// <summary>What a screen reader calls the control (<c>"flip view"</c>, UI Automation's name for WinUI's).</summary>
    public string RoleDescription { get; init; } = "flip view";
}
