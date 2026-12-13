using Fuju.Graphics;
using Fuju.Testing;

namespace Fuju.Editor.Tests;

/// <summary>An application whose window shows one piece of content, so that the editor finds the application's text system.</summary>
internal sealed class TestApp(Func<Node> content, Size size) : App
{
    protected override Window MainWindow() => Window("Editor", size, content);

    /// <summary>Runs a script against content in a window of the given size (800 by 480 by default).</summary>
    public static void Run(Func<Node> content, Action<UITest> script, Size? size = null, TestOptions? options = null) =>
        UITest.Run(new TestApp(content, size ?? new Size(800, 480)), script, options);
}
