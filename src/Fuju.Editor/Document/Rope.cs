namespace Fuju.Editor;

/// <summary>
/// A rope of UTF-16 text: a B+ tree whose leaves hold up to <see cref="MaxLeaf"/> characters and whose every node knows
/// how many characters and line breaks (<c>\n</c>) it holds. Inserting, deleting, finding a line's start and finding the
/// line of an offset each take time in proportion to the tree's height, not the text's length; an edit allocates only
/// the leaves and branches it adds.
/// </summary>
internal sealed class Rope
{
    /// <summary>The most characters a leaf holds.</summary>
    internal const int MaxLeaf = 2048;

    /// <summary>How full a leaf made from a long text is, leaving room to type into it.</summary>
    private const int FillLeaf = 1536;

    /// <summary>The most children a branch holds.</summary>
    internal const int MaxChildren = 16;

    private RopeNode _root = new RopeLeaf();
    private readonly List<RopeNode> _spill = [];

    /// <summary>The number of characters.</summary>
    public int Length => _root.Length;

    /// <summary>The number of line breaks.</summary>
    public int Breaks => _root.Breaks;

    /// <summary>The number of lines: one more than the line breaks.</summary>
    public int LineCount => _root.Breaks + 1;

    /// <summary>The height of the tree, for tests: 1 for a single leaf.</summary>
    internal int Height
    {
        get
        {
            int height = 1;
            for (RopeNode node = _root; node is RopeBranch branch; node = branch.Children[0])
                height++;
            return height;
        }
    }

    /// <summary>Replaces the whole text, building a balanced tree.</summary>
    public void Load(ReadOnlySpan<char> text)
    {
        var leaves = new List<RopeNode>(Math.Max(1, (text.Length / FillLeaf) + 1));
        for (int i = 0; i < text.Length; i += FillLeaf)
        {
            var leaf = new RopeLeaf();
            leaf.Set(text.Slice(i, Math.Min(FillLeaf, text.Length - i)));
            leaves.Add(leaf);
        }

        if (leaves.Count == 0)
            leaves.Add(new RopeLeaf());
        while (leaves.Count > 1)
        {
            var level = new List<RopeNode>((leaves.Count / MaxChildren) + 1);
            for (int i = 0; i < leaves.Count; i += MaxChildren)
            {
                var branch = new RopeBranch();
                int n = Math.Min(MaxChildren, leaves.Count - i);
                for (int c = 0; c < n; c++)
                    branch.Children[c] = leaves[i + c];
                branch.Count = n;
                branch.Recount();
                level.Add(branch);
            }

            leaves = level;
        }

        _root = leaves[0];
    }

    /// <summary>Inserts text at an offset.</summary>
    public void Insert(int offset, ReadOnlySpan<char> text)
    {
        if ((uint)offset > (uint)Length)
            throw new ArgumentOutOfRangeException(nameof(offset));
        if (text.IsEmpty)
            return;
        _spill.Clear();
        InsertInto(_root, offset, text, _spill);
        if (_spill.Count == 0)
            return;

        // The root overflowed: a new root above it and its new siblings, as many levels as they need.
        _spill.Insert(0, _root);
        while (_spill.Count > 1)
        {
            int count = _spill.Count;
            int parents = (count + MaxChildren - 1) / MaxChildren;
            var level = new RopeNode[parents];
            for (int p = 0; p < parents; p++)
            {
                var branch = new RopeBranch();
                int from = p * count / parents, to = (p + 1) * count / parents;
                for (int i = from; i < to; i++)
                    branch.Children[branch.Count++] = _spill[i];
                branch.Recount();
                level[p] = branch;
            }

            _spill.Clear();
            _spill.AddRange(level);
        }

        _root = _spill[0];
        _spill.Clear();
    }

    /// <summary>Removes <paramref name="length"/> characters from an offset.</summary>
    public void Delete(int offset, int length)
    {
        if (offset < 0 || length < 0 || offset + length > Length)
            throw new ArgumentOutOfRangeException(nameof(length));
        if (length == 0)
            return;
        DeleteFrom(_root, offset, length);
        while (_root is RopeBranch { Count: 1 } single)
            _root = single.Children[0];
        if (_root is RopeBranch { Count: 0 })
            _root = new RopeLeaf();
    }

    /// <summary>The character at an offset.</summary>
    public char this[int offset]
    {
        get
        {
            if ((uint)offset >= (uint)Length)
                throw new ArgumentOutOfRangeException(nameof(offset));
            RopeNode node = _root;
            while (node is RopeBranch branch)
            {
                int i = 0;
                for (; i < branch.Count - 1 && offset >= branch.Children[i].Length; i++)
                    offset -= branch.Children[i].Length;
                node = branch.Children[i];
            }

            return ((RopeLeaf)node).Chars[offset];
        }
    }

    /// <summary>The offset where a line starts (0 for the first line).</summary>
    public int LineStart(int line)
    {
        if ((uint)line > (uint)Breaks)
            throw new ArgumentOutOfRangeException(nameof(line));
        if (line == 0)
            return 0;

        // The position after the line-th break.
        int offset = 0;
        int breaks = line;
        RopeNode node = _root;
        while (node is RopeBranch branch)
        {
            int i = 0;
            for (; i < branch.Count - 1; i++)
            {
                RopeNode child = branch.Children[i];
                if (child.Breaks >= breaks)
                    break;
                breaks -= child.Breaks;
                offset += child.Length;
            }

            node = branch.Children[i];
        }

        var leaf = (RopeLeaf)node;
        ReadOnlySpan<char> chars = leaf.Chars.AsSpan(0, leaf.Length);
        for (int i = 0; i < chars.Length; i++)
        {
            if (chars[i] == '\n' && --breaks == 0)
                return offset + i + 1;
        }

        throw new InvalidOperationException("The rope's line counts are inconsistent.");
    }

    /// <summary>The line an offset is on: the number of line breaks before it.</summary>
    public int LineOf(int offset)
    {
        if ((uint)offset > (uint)Length)
            throw new ArgumentOutOfRangeException(nameof(offset));
        int line = 0;
        RopeNode node = _root;
        while (node is RopeBranch branch)
        {
            int i = 0;
            for (; i < branch.Count - 1 && offset >= branch.Children[i].Length; i++)
            {
                offset -= branch.Children[i].Length;
                line += branch.Children[i].Breaks;
            }

            node = branch.Children[i];
        }

        var leaf = (RopeLeaf)node;
        return line + leaf.Chars.AsSpan(0, Math.Min(offset, leaf.Length)).Count('\n');
    }

    /// <summary>The length of a line, without its line break.</summary>
    public int LineLength(int line)
    {
        int start = LineStart(line);
        int end = line < Breaks ? LineStart(line + 1) - 1 : Length;
        return end - start;
    }

    /// <summary>Copies the characters from an offset into a destination, as many as it holds.</summary>
    public void CopyTo(int offset, Span<char> destination)
    {
        if (offset < 0 || offset + destination.Length > Length)
            throw new ArgumentOutOfRangeException(nameof(offset));
        if (!destination.IsEmpty)
            CopyFrom(_root, offset, destination);
    }

    /// <summary>
    /// The characters of a range as one span when a single leaf holds them all; otherwise false, and the caller copies them
    /// (<see cref="CopyTo"/>).
    /// </summary>
    public bool TryGetSpan(int offset, int length, out ReadOnlySpan<char> span)
    {
        RopeNode node = _root;
        while (node is RopeBranch branch)
        {
            int i = 0;
            for (; i < branch.Count - 1 && offset >= branch.Children[i].Length; i++)
                offset -= branch.Children[i].Length;
            node = branch.Children[i];
        }

        var leaf = (RopeLeaf)node;
        if (offset + length <= leaf.Length)
        {
            span = leaf.Chars.AsSpan(offset, length);
            return true;
        }

        span = default;
        return false;
    }

    /// <summary>The characters of a range as a new string.</summary>
    public string GetText(int start, int length)
    {
        if (length == 0)
            return "";
        if (TryGetSpan(start, length, out ReadOnlySpan<char> span))
            return new string(span);
        return string.Create(length, new Slice(this, start), static (chars, slice) => slice.Rope.CopyTo(slice.Start, chars));
    }

    private readonly struct Slice(Rope rope, int start)
    {
        public readonly Rope Rope = rope;
        public readonly int Start = start;
    }

    /// <inheritdoc/>
    public override string ToString() => GetText(0, Length);

    private static void CopyFrom(RopeNode node, int offset, Span<char> destination)
    {
        if (node is RopeLeaf leaf)
        {
            leaf.Chars.AsSpan(offset, destination.Length).CopyTo(destination);
            return;
        }

        var branch = (RopeBranch)node;
        for (int i = 0; i < branch.Count && !destination.IsEmpty; i++)
        {
            RopeNode child = branch.Children[i];
            if (offset >= child.Length)
            {
                offset -= child.Length;
                continue;
            }

            int take = Math.Min(child.Length - offset, destination.Length);
            CopyFrom(child, offset, destination[..take]);
            destination = destination[take..];
            offset = 0;
        }
    }

    /// <summary>Inserts into a subtree; the nodes that no longer fit go, in order, into <paramref name="spill"/> as its new right siblings.</summary>
    private static void InsertInto(RopeNode node, int offset, ReadOnlySpan<char> text, List<RopeNode> spill)
    {
        if (node is RopeLeaf leaf)
        {
            leaf.Insert(offset, text, spill);
            return;
        }

        var branch = (RopeBranch)node;
        int i = 0;
        for (; i < branch.Count - 1 && offset > branch.Children[i].Length; i++)
            offset -= branch.Children[i].Length;

        int before = spill.Count;
        InsertInto(branch.Children[i], offset, text, spill);
        int added = spill.Count - before;
        if (added == 0)
        {
            branch.Recount();
            return;
        }

        // The child's new siblings go after it; the branch splits if they do not fit.
        int total = branch.Count + added;
        if (total <= MaxChildren)
        {
            Array.Copy(branch.Children, i + 1, branch.Children, i + 1 + added, branch.Count - i - 1);
            for (int k = 0; k < added; k++)
                branch.Children[i + 1 + k] = spill[before + k];
            branch.Count = total;
            spill.RemoveRange(before, added);
            branch.Recount();
            return;
        }

        var all = new RopeNode[total];
        Array.Copy(branch.Children, 0, all, 0, i + 1);
        for (int k = 0; k < added; k++)
            all[i + 1 + k] = spill[before + k];
        Array.Copy(branch.Children, i + 1, all, i + 1 + added, branch.Count - i - 1);
        spill.RemoveRange(before, added);
        int parts = (total + MaxChildren - 1) / MaxChildren;
        for (int p = 0; p < parts; p++)
        {
            int from = p * total / parts, to = (p + 1) * total / parts;
            RopeBranch target = p == 0 ? branch : new RopeBranch();
            Array.Clear(target.Children);
            target.Count = 0;
            for (int k = from; k < to; k++)
                target.Children[target.Count++] = all[k];
            target.Recount();
            if (p > 0)
                spill.Add(target);
        }
    }

    private static void DeleteFrom(RopeNode node, int offset, int length)
    {
        if (node is RopeLeaf leaf)
        {
            leaf.Remove(offset, length);
            return;
        }

        var branch = (RopeBranch)node;
        for (int i = 0; i < branch.Count && length > 0; i++)
        {
            RopeNode child = branch.Children[i];
            if (offset >= child.Length)
            {
                offset -= child.Length;
                continue;
            }

            int take = Math.Min(child.Length - offset, length);
            DeleteFrom(child, offset, take);
            length -= take;
            offset = 0;
        }

        // Children left empty go; a small leaf joins its neighbour when both fit in one.
        int n = 0;
        for (int i = 0; i < branch.Count; i++)
        {
            RopeNode child = branch.Children[i];
            if (child.Length == 0)
                continue;
            if (n > 0 && child is RopeLeaf right && branch.Children[n - 1] is RopeLeaf left && left.Length + right.Length <= MaxLeaf / 2)
            {
                left.Append(right.Chars.AsSpan(0, right.Length));
                continue;
            }

            branch.Children[n++] = child;
        }

        Array.Clear(branch.Children, n, branch.Count - n);
        branch.Count = n;
        branch.Recount();
    }
}

/// <summary>A node of a <see cref="Rope"/>: its character and line break counts.</summary>
internal abstract class RopeNode
{
    public int Length;
    public int Breaks;
}

/// <summary>Up to <see cref="Rope.MaxChildren"/> subtrees.</summary>
internal sealed class RopeBranch : RopeNode
{
    public readonly RopeNode[] Children = new RopeNode[Rope.MaxChildren];
    public int Count;

    public void Recount()
    {
        int length = 0, breaks = 0;
        for (int i = 0; i < Count; i++)
        {
            length += Children[i].Length;
            breaks += Children[i].Breaks;
        }

        Length = length;
        Breaks = breaks;
    }
}

/// <summary>Up to <see cref="Rope.MaxLeaf"/> characters.</summary>
internal sealed class RopeLeaf : RopeNode
{
    public char[] Chars = new char[Rope.MaxLeaf];

    public void Set(ReadOnlySpan<char> text)
    {
        text.CopyTo(Chars);
        Length = text.Length;
        Breaks = text.Count('\n');
    }

    public void Append(ReadOnlySpan<char> text)
    {
        text.CopyTo(Chars.AsSpan(Length));
        Length += text.Length;
        Breaks += text.Count('\n');
    }

    public void Remove(int offset, int length)
    {
        Breaks -= Chars.AsSpan(offset, length).Count('\n');
        Chars.AsSpan(offset + length, Length - offset - length).CopyTo(Chars.AsSpan(offset));
        Length -= length;
    }

    /// <summary>Inserts text; what does not fit goes into new leaves after this one, appended to <paramref name="spill"/>.</summary>
    public void Insert(int offset, ReadOnlySpan<char> text, List<RopeNode> spill)
    {
        if (Length + text.Length <= Rope.MaxLeaf)
        {
            Chars.AsSpan(offset, Length - offset).CopyTo(Chars.AsSpan(offset + text.Length));
            text.CopyTo(Chars.AsSpan(offset));
            Length += text.Length;
            Breaks += text.Count('\n');
            return;
        }

        // The leaf's start, the text and the leaf's end, cut into leaves filled to FillLeaf; this leaf keeps the first.
        int tailLength = Length - offset;
        char[] tail = new char[tailLength];
        Chars.AsSpan(offset, tailLength).CopyTo(tail);
        Length = offset;
        Breaks = Chars.AsSpan(0, offset).Count('\n');
        RopeLeaf current = this;
        Fill(ref current, text, spill);
        Fill(ref current, tail, spill);
    }

    private static void Fill(ref RopeLeaf current, ReadOnlySpan<char> text, List<RopeNode> spill)
    {
        const int fill = 1536;
        while (!text.IsEmpty)
        {
            int room = fill - current.Length;
            if (room <= 0)
            {
                current = new RopeLeaf();
                spill.Add(current);
                room = fill;
            }

            int take = Math.Min(room, text.Length);
            current.Append(text[..take]);
            text = text[take..];
        }
    }
}
