using Fuju.Typography;

namespace Fuju.Editor;

/// <summary>Resolves the code font once for the documents sharing an editor's rows.</summary>
internal static class EditorMetrics
{
    public static (float Ascent, float Descent) Apply(ITextSystem? system, TextStyle style, EditorText text, EditorText? other = null)
    {
        float size = style.Size > 0 ? style.Size : 14;
        // Ours: approximate a monospaced cell and baseline until the window has a text system.
        float space = size * 0.6f, ascent = size * 0.8f, descent = size * 0.2f;
        FontId font = default;
        if (system is not null)
        {
            // The first family the text system has (an application's own font included), else the interface font.
            font = system.ResolveFont(new FontDescriptor(null, style.Weight, style.Italic));
            foreach (string name in style.Family?.Names ?? [])
            {
                if (system.TryResolveFont(new FontDescriptor(name, style.Weight, style.Italic), out FontId found))
                {
                    font = found;
                    break;
                }
            }

            FontMetrics metrics = system.GetFontMetrics(font, size);
            ascent = metrics.Ascent;
            descent = metrics.Descent;
            var buffer = new GlyphBuffer(4);
            system.ShapeRun(" ", new ShapingRun(0, 1, font, size, 0, null), buffer);
            if (buffer.RunCount > 0 && buffer.RunWidths[0] > 0)
                space = buffer.RunWidths[0];
        }

        // Ours: leave room between rows when a custom style omits its line height.
        float height = style.LineHeight > 0 ? MathF.Max(style.LineHeight, ascent + descent) : MathF.Ceiling((ascent + descent) * 1.35f);
        SetFont(text);
        if (other is not null)
            SetFont(other);
        return (ascent, descent);

        void SetFont(EditorText target)
        {
            target.TextSystem = system;
            target.Font = font;
            target.Size = size;
            target.SpaceAdvance = space;
            target.LineHeight = height;
        }
    }
}
