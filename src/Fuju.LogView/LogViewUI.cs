namespace Fuju.LogView;

/// <summary>Factories for displaying streaming logs.</summary>
public static class LogViewUI
{
    /// <summary>Creates a read-only virtual log that follows the latest line.</summary>
    /// <remarks>Give the view a bounded height and an accessible name. Call <see cref="LogViewNode.Refresh"/>
    /// after each batch of changes to the source on the UI thread.</remarks>
    public static LogViewNode LogView(ILogSource source) => new(source);
}
