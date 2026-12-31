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

/// <summary>As wide as its content wants to be, within the width allowed, as a dialog's content is laid out.</summary>
internal sealed class Hug : Layout
{
    public Hug(Node content) => AddChild(content);

    public void Relayout() => InvalidateLayout();

    protected override Size Arrange(LayoutChildren children, Constraints constraints)
    {
        LayoutChild content = children[0];
        float natural = content.MeasureTrial(new Constraints(0, float.PositiveInfinity, 0, float.PositiveInfinity)).Width;
        float width = Math.Clamp(natural, constraints.MinWidth, constraints.MaxWidth);
        Size size = content.Measure(new Constraints(width, width, constraints.MinHeight, constraints.MaxHeight));
        content.Place(0, 0);
        return size;
    }
}
