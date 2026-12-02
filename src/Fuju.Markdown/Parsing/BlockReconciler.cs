namespace Fuju.Markdown;

/// <summary>
/// Keeps block objects across incremental parses: a block parsed again that has the same kind and starts at the same
/// index as one of the previous parse is that block. The old object takes the new one's content, its containers'
/// children are matched the same way, and its <see cref="MarkdownNode.Version"/> rises.
/// </summary>
internal static class BlockReconciler
{
    /// <summary>
    /// Appends to <paramref name="output"/> each block of <paramref name="fresh"/>, or the block of
    /// <paramref name="old"/> it matches, given the new content. Both lists are in source order.
    /// </summary>
    public static void ReconcileList(List<MarkdownBlock> old, IReadOnlyList<MarkdownBlock> fresh, List<MarkdownBlock> output, ContainerBlock? parent)
    {
        int o = 0;
        for (int i = 0; i < fresh.Count; i++)
        {
            MarkdownBlock block = fresh[i];
            while (o < old.Count && old[o].SourceStart < block.SourceStart)
                o++;
            MarkdownBlock kept = block;
            if (o < old.Count && old[o].SourceStart == block.SourceStart)
            {
                kept = Reconcile(old[o], block);
                o++;
            }

            kept.Parent = parent;
            output.Add(kept);
        }
    }

    /// <summary>Marks a block, and everything inside it, as having new content.</summary>
    public static void Touch(MarkdownBlock block)
    {
        block.Version++;
        if (block is ContainerBlock container)
        {
            foreach (MarkdownBlock child in container.Children)
                Touch(child);
        }
        else if (block is Table table)
        {
            foreach (TableRow row in table.Rows)
            {
                row.Version++;
                foreach (TableCell cell in row.Cells)
                    cell.Version++;
            }
        }
    }

    /// <summary>The old block given the new one's content, when they are the same kind; otherwise the new one.</summary>
    private static MarkdownBlock Reconcile(MarkdownBlock old, MarkdownBlock fresh)
    {
        if (old.GetType() != fresh.GetType())
            return fresh;

        old.SourceEnd = fresh.SourceEnd;
        old.Version++;
        switch (old)
        {
            case Paragraph p:
                CopyInlines(p, (Paragraph)fresh);
                break;
            case Heading h:
                var fh = (Heading)fresh;
                h.Level = fh.Level;
                h.IsSetext = fh.IsSetext;
                CopyInlines(h, fh);
                break;
            case CodeBlock c:
                var fc = (CodeBlock)fresh;
                c.IsFenced = fc.IsFenced;
                c.Info = fc.Info;
                c.Code = fc.Code;
                c.IsClosed = fc.IsClosed;
                break;
            case HtmlBlock html:
                html.Html = ((HtmlBlock)fresh).Html;
                break;
            case ListBlock list:
                var fl = (ListBlock)fresh;
                list.IsOrdered = fl.IsOrdered;
                list.Start = fl.Start;
                list.Delimiter = fl.Delimiter;
                list.IsTight = fl.IsTight;
                break;
            case ListItem item:
                var fi = (ListItem)fresh;
                item.TaskChecked = fi.TaskChecked;
                item.TaskMarkerStart = fi.TaskMarkerStart;
                break;
            case Table table:
                ReconcileTable(table, (Table)fresh);
                break;
        }

        if (old is ContainerBlock container)
        {
            var previous = new List<MarkdownBlock>(container.ChildList);
            container.ChildList.Clear();
            ReconcileList(previous, ((ContainerBlock)fresh).Children, container.ChildList, container);
        }

        return old;
    }

    private static void CopyInlines(InlineBlock old, InlineBlock fresh)
    {
        old.Source = fresh.Source;
        old.InlineList = fresh.InlineList;
    }

    /// <summary>Keeps the rows that start where they did, and their cells by column.</summary>
    private static void ReconcileTable(Table old, Table fresh)
    {
        old.AlignmentArray = fresh.AlignmentArray;
        var previous = new List<TableRow>(old.RowList);
        old.RowList.Clear();
        int o = 0;
        foreach (TableRow row in fresh.Rows)
        {
            while (o < previous.Count && previous[o].SourceStart < row.SourceStart)
                o++;
            if (o < previous.Count && previous[o].SourceStart == row.SourceStart)
            {
                TableRow kept = previous[o++];
                kept.SourceEnd = row.SourceEnd;
                kept.IsHeader = row.IsHeader;
                kept.Version++;
                for (int c = 0; c < row.CellList.Count; c++)
                {
                    TableCell cell = row.CellList[c];
                    if (c < kept.CellList.Count)
                    {
                        TableCell keptCell = kept.CellList[c];
                        keptCell.SourceStart = cell.SourceStart;
                        keptCell.SourceEnd = cell.SourceEnd;
                        keptCell.Source = cell.Source;
                        keptCell.InlineList = cell.InlineList;
                        keptCell.Version++;
                    }
                    else
                    {
                        kept.CellList.Add(cell);
                    }
                }

                if (kept.CellList.Count > row.CellList.Count)
                    kept.CellList.RemoveRange(row.CellList.Count, kept.CellList.Count - row.CellList.Count);
                old.RowList.Add(kept);
            }
            else
            {
                old.RowList.Add(row);
            }
        }
    }
}
