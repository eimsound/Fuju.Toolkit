using Fuju;
using Fuju.Graphics;
using static Fuju.UI;

namespace Fuju.Dots;

/// <summary>A row of dots in the accent colour.</summary>
public sealed partial class Dots : Component
{
    /// <summary>How many dots are drawn.</summary>
    [State] public partial int Count { get; set; } = 3;

    /// <inheritdoc/>
    protected override Node Build() =>
        Canvas(Draw).Height(16).AlignSelf(Align.Stretch).AccessibleName("Dots");

    private void Draw(CanvasContext c)
    {
        for (int i = 0; i < Count; i++)
            c.FillCircle(new Point(c.FromStart(8 + i * 16), 8), 6, c.Resolve(FluentColors.AccentFillColorDefault));
    }
}
