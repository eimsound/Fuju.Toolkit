using System.Globalization;

namespace Fuju.Markdown;

internal sealed partial class HtmlRenderer
{
    private partial void RenderBlock(MarkdownBlock block, bool tight)
    {
        switch (block)
        {
            case Paragraph paragraph:
                if (tight)
                {
                    RenderInlines(paragraph.Inlines);
                }
                else
                {
                    Cr();
                    _out.Append("<p>");
                    RenderInlines(paragraph.Inlines);
                    _out.Append("</p>\n");
                }

                break;

            case Heading heading:
                Cr();
                _out.Append("<h").Append((char)('0' + heading.Level)).Append('>');
                RenderInlines(heading.Inlines);
                _out.Append("</h").Append((char)('0' + heading.Level)).Append(">\n");
                break;

            case ThematicBreak:
                Cr();
                _out.Append("<hr />\n");
                break;

            case CodeBlock code:
                Cr();
                _out.Append("<pre><code");
                if (code.Info.Length > 0)
                {
                    _out.Append(" class=\"language-");
                    WriteEscaped(code.Language);
                    _out.Append('"');
                }

                _out.Append('>');
                WriteEscaped(code.Code);
                _out.Append("</code></pre>\n");
                break;

            case HtmlBlock html:
                Cr();
                WriteRawHtml(html.Html);
                Cr();
                break;

            case BlockQuote quote:
                Cr();
                _out.Append("<blockquote>\n");
                RenderChildren(quote, tight: false);
                Cr();
                _out.Append("</blockquote>\n");
                break;

            case ListBlock list:
                Cr();
                if (!list.IsOrdered)
                    _out.Append("<ul>\n");
                else if (list.Start == 1)
                    _out.Append("<ol>\n");
                else
                    _out.Append("<ol start=\"").Append(list.Start.ToString(CultureInfo.InvariantCulture)).Append("\">\n");
                RenderChildren(list, tight: false);
                _out.Append(list.IsOrdered ? "</ol>\n" : "</ul>\n");
                break;

            case ListItem item:
                Cr();
                _out.Append("<li>");
                if (item.TaskChecked is { } isChecked)
                    _out.Append(isChecked ? "<input checked=\"\" disabled=\"\" type=\"checkbox\"> " : "<input disabled=\"\" type=\"checkbox\"> ");
                RenderChildren(item, tight: item.Parent is ListBlock { IsTight: true });
                _out.Append("</li>\n");
                break;

            case Table table:
                RenderTable(table);
                break;
        }
    }

    private void RenderChildren(ContainerBlock container, bool tight)
    {
        foreach (MarkdownBlock child in container.Children)
            RenderBlock(child, tight);
    }

    private void RenderTable(Table table)
    {
        Cr();
        _out.Append("<table>");
        bool inBody = false;
        foreach (TableRow row in table.Rows)
        {
            Cr();
            if (row.IsHeader)
            {
                _out.Append("<thead>");
                Cr();
            }
            else if (!inBody)
            {
                _out.Append("<tbody>");
                Cr();
                inBody = true;
            }

            _out.Append("<tr>");
            string tag = row.IsHeader ? "th" : "td";
            IReadOnlyList<TableCell> cells = row.Cells;
            for (int i = 0; i < cells.Count; i++)
            {
                Cr();
                _out.Append('<').Append(tag);
                switch (table.Alignments[i])
                {
                    case TableAlignment.Left: _out.Append(" align=\"left\""); break;
                    case TableAlignment.Center: _out.Append(" align=\"center\""); break;
                    case TableAlignment.Right: _out.Append(" align=\"right\""); break;
                }

                _out.Append('>');
                RenderInlines(cells[i].Inlines);
                _out.Append("</").Append(tag).Append('>');
            }

            Cr();
            _out.Append("</tr>");
            if (row.IsHeader)
            {
                Cr();
                _out.Append("</thead>");
            }
        }

        if (inBody)
        {
            Cr();
            _out.Append("</tbody>");
        }

        Cr();
        _out.Append("</table>");
        Cr();
    }
}
