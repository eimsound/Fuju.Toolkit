using System.Buffers;
using System.Text;

namespace Fuju.Markdown;

/// <summary>The inline phase: parses the content of a paragraph, heading or table cell into inlines.</summary>
/// <remarks>
/// The parse follows CommonMark's reference algorithm: one scan of the text builds a list of text runs and finished
/// inlines, with a stack of emphasis delimiter runs and a stack of link and image openers; a link closes when its
/// <c>]</c> is found, and emphasis is resolved by "process emphasis" over the delimiters, with the bound on openers
/// that keeps it linear.
/// </remarks>
internal sealed class InlineParser
{
    private const int NoMatch = LinkSyntax.NoMatch;
    private const int Partial = LinkSyntax.Partial;

    private static readonly SearchValues<char> s_special = SearchValues.Create("\n\\`&<*_[]!");
    private static readonly SearchValues<char> s_specialStrikethrough = SearchValues.Create("\n\\`&<*_[]!~");
    private static readonly SearchValues<char> s_specialAutolinks = SearchValues.Create("\n\\`&<*_[]!w:");
    private static readonly SearchValues<char> s_specialAll = SearchValues.Create("\n\\`&<*_[]!~w:");
    private static readonly string[] s_asciiStrings = CreateAsciiStrings();

    private readonly InlineSource _source;
    private readonly string _text;
    private readonly ParseContext _context;
    private readonly bool _openEnded;
    private readonly bool _strikethrough;
    private readonly bool _autolinks;
    private readonly SearchValues<char> _special;

    // Where the text ends: its end without trailing whitespace, or, text still arriving, where what is held back starts.
    private int _end;
    private int _position;

    // The list of text runs and inlines not yet placed in a container.
    private Node? _first;
    private Node? _last;

    private Delimiter? _lastDelimiter;
    private Bracket? _lastBracket;
    private int _bracketCount;

    // Link openers counted up to this one cannot make links: a link was made after them, and links do not hold links.
    private int _linkBarrier;

    private HtmlSyntax? _html;
    private BacktickRuns? _backticks;
    private StringBuilder? _builder;

    private InlineParser(InlineSource source, ParseContext context, bool openEnded)
    {
        _source = source;
        _text = source.Text;
        _context = context;
        _openEnded = openEnded;
        _strikethrough = context.Has(MarkdownExtensions.Strikethrough);
        _autolinks = context.Has(MarkdownExtensions.Autolinks);
        _special = (_strikethrough, _autolinks) switch
        {
            (false, false) => s_special,
            (true, false) => s_specialStrikethrough,
            (false, true) => s_specialAutolinks,
            (true, true) => s_specialAll,
        };
        _end = _text.Length;
        while (_end > 0 && Escapes.IsAsciiWhitespace(_text[_end - 1]))
            _end--;
    }

    /// <summary>Parses an inline source and appends its inlines to <paramref name="output"/>.</summary>
    /// <param name="source">The leaf's content.</param>
    /// <param name="context">The extensions and the link reference definitions.</param>
    /// <param name="openEnded">
    /// Whether the content is the end of text still arriving, so that it may go on: constructs left open at its end
    /// are shown as they will most likely end instead of as literal text. An emphasis, strong emphasis or
    /// strikethrough opener without a closer closes at the end; a code span without its closing backticks runs to the
    /// end; <c>[text](destination</c> is an incomplete link to the destination so far; the brackets of <c>[text</c>,
    /// and of <c>[text]</c> at the end without a matching reference, are left out. What is only the start of a
    /// construct at the very end is held back: a <c>\</c>, a run of <c>*</c>, <c>_</c>, <c>~</c> or backticks, a
    /// <c>&lt;</c> that may start an autolink or HTML, a <c>!</c>, a partial entity reference.
    /// </param>
    /// <param name="output">Receives the inlines.</param>
    public static void Parse(InlineSource source, ParseContext context, bool openEnded, List<MarkdownInline> output)
    {
        var parser = new InlineParser(source, context, openEnded);
        parser.ParseAll();
        parser.Finish(output);
    }

    private void ParseAll()
    {
        while (_position < _end)
        {
            char c = _text[_position];
            switch (c)
            {
                case '\n':
                    ParseLineEnd();
                    break;
                case '\\':
                    ParseBackslash();
                    break;
                case '`':
                    ParseBackticks();
                    break;
                case '*' or '_':
                    ParseDelimiterRun(c);
                    break;
                case '~' when _strikethrough:
                    ParseDelimiterRun(c);
                    break;
                case '[':
                    PushBracket(_position, image: false);
                    break;
                case '!':
                    ParseBang();
                    break;
                case ']':
                    ParseCloseBracket();
                    break;
                case '<':
                    ParseAngleBracket();
                    break;
                case '&':
                    ParseEntity();
                    break;
                default:
                    ParseText();
                    break;
            }
        }
    }

    private void Finish(List<MarkdownInline> output)
    {
        if (_openEnded)
        {
            // Openers still waiting for their ] are left out: they will most likely become links.
            for (Bracket? bracket = _lastBracket; bracket is not null; bracket = bracket.Previous)
            {
                if (bracket.IsImage || bracket.Serial > _linkBarrier)
                    Unlink(bracket.Node);
            }
        }

        ProcessEmphasis(0, inLink: false, final: true);
        Move(_first, null, output, _autolinks);
    }

    /// <summary>Stops parsing at <paramref name="index"/>: what follows is held back, the start of a construct still arriving.</summary>
    private void HoldBack(int index)
    {
        _end = index;
        _position = index;
    }

    // Text

    private void ParseText()
    {
        int start = _position;
        if (_autolinks && _lastBracket is null)
        {
            char c = _text[start];
            if ((c == 'w' && TryWwwAutolink()) || (c == ':' && TryUrlAutolink()))
                return;
        }

        int i = start + 1;
        while (i < _end)
        {
            int next = _text.AsSpan(i, _end - i).IndexOfAny(_special);
            if (next < 0)
            {
                i = _end;
                break;
            }

            i += next;
            char c = _text[i];
            if ((c == 'w' && (_lastBracket is not null || !ExtendedAutolinks.CanStartWww(_text, i, _end))) ||
                (c == ':' && (_lastBracket is not null || !ExtendedAutolinks.CanBeUrlColon(_text, i, _end))))
            {
                i++;
                continue;
            }

            break;
        }

        // Whitespace at the end of a line is not part of the text; two spaces or more make a hard line break.
        int end = i;
        if (i < _end && _text[i] == '\n')
        {
            while (end > start && Escapes.IsAsciiWhitespace(_text[end - 1]))
                end--;
        }

        AddPlainText(start, end);
        _position = i;
    }

    private void ParseLineEnd()
    {
        int lineEnd = _position;
        int start = lineEnd;
        while (start > 0 && _text[start - 1] is ' ' or '\t' or '\v' or '\f' or '\r')
            start--;
        bool hard = lineEnd >= 2 && _text[lineEnd - 1] == ' ' && _text[lineEnd - 2] == ' ';
        AppendInline(new LineBreakInline(hard), start, lineEnd + 1);
        _position = LinkSyntax.SkipSpacesAndTabs(_text, lineEnd + 1, _end);
    }

    private void ParseBackslash()
    {
        int start = _position;
        if (start + 1 >= _end)
        {
            if (_openEnded)
            {
                HoldBack(start);
                return;
            }

            AddPlainText(start, start + 1);
            _position = start + 1;
            return;
        }

        char next = _text[start + 1];
        if (next == '\n')
        {
            AppendInline(new LineBreakInline(isHard: true), start, start + 2);
            _position = start + 2;
        }
        else if (Escapes.IsAsciiPunctuation(next))
        {
            Append(new Node { Start = start, End = start + 2, Literal = s_asciiStrings[next] });
            _position = start + 2;
        }
        else
        {
            AddPlainText(start, start + 1);
            _position = start + 1;
        }
    }

    private void ParseEntity()
    {
        int start = _position;
        int length = Escapes.MatchReference(_text, start, _end, out string value, out bool partial);
        if (length > 0)
        {
            Append(new Node { Start = start, End = start + length, Literal = value });
            _position = start + length;
        }
        else if (_openEnded && partial)
        {
            HoldBack(start);
        }
        else
        {
            AddPlainText(start, start + 1);
            _position = start + 1;
        }
    }

    // Code spans

    private void ParseBackticks()
    {
        int start = _position;
        int i = start;
        while (i < _end && _text[i] == '`')
            i++;
        int count = i - start;
        if (_openEnded && i == _end)
        {
            HoldBack(start);
            return;
        }

        _backticks ??= new BacktickRuns(_text, _end);
        int closer = _backticks.Find(count, i);
        if (closer >= 0)
        {
            AppendInline(new CodeInline(CodeContent(i, closer)), start, closer + count);
            _position = closer + count;
        }
        else if (_openEnded)
        {
            // The code span runs to the end; backticks at the very end may be the start of its closing run.
            int end = _end;
            while (_text[end - 1] == '`')
                end--;
            AppendInline(new CodeInline(CodeContent(i, end)), start, _end);
            _position = _end;
        }
        else
        {
            AddPlainText(start, i);
            _position = i;
        }
    }

    /// <summary>A code span's content: line endings as spaces, and one space removed from each end when both ends have one and not only spaces are inside.</summary>
    private string CodeContent(int start, int end)
    {
        ReadOnlySpan<char> content = _text.AsSpan(start, end - start);
        if (content.Length >= 2 && content[0] is ' ' or '\n' && content[^1] is ' ' or '\n' && content.ContainsAnyExcept(' ', '\n'))
            content = content[1..^1];
        string code = content.ToString();
        if (code.Contains('\n'))
            code = code.Replace('\n', ' ');
        if (code.Contains('\0'))
            code = code.Replace('\0', '�');
        return code;
    }

    // Emphasis and strikethrough

    private void ParseDelimiterRun(char c)
    {
        int start = _position;
        int i = start;
        while (i < _end && _text[i] == c)
            i++;
        if (_openEnded && i == _end)
        {
            HoldBack(start);
            return;
        }

        int count = i - start;
        int before = CodePointBefore(start);
        int after = CodePointAt(i);
        bool beforeSpace = Escapes.IsUnicodeWhitespace(before), afterSpace = Escapes.IsUnicodeWhitespace(after);
        bool beforePunct = Escapes.IsUnicodePunctuation(before), afterPunct = Escapes.IsUnicodePunctuation(after);
        bool leftFlanking = !afterSpace && (!afterPunct || beforeSpace || beforePunct);
        bool rightFlanking = !beforeSpace && (!beforePunct || afterSpace || afterPunct);
        bool canOpen, canClose;
        if (c == '_')
        {
            canOpen = leftFlanking && (!rightFlanking || beforePunct);
            canClose = rightFlanking && (!leftFlanking || afterPunct);
        }
        else
        {
            canOpen = leftFlanking;
            canClose = rightFlanking;
        }

        var node = new Node { Start = start, End = i };
        Append(node);
        _position = i;
        if (c == '~' ? count <= 2 && (canOpen || canClose) : canOpen || canClose)
        {
            var delimiter = new Delimiter
            {
                Node = node,
                Char = c,
                Count = count,
                Length = count,
                CanOpen = canOpen,
                CanClose = canClose,
                Position = start,
                Previous = _lastDelimiter,
            };
            if (_lastDelimiter is not null)
                _lastDelimiter.Next = delimiter;
            _lastDelimiter = delimiter;
        }
    }

    /// <summary>
    /// The code point before a delimiter run, a line feed at the start of the text. With strikethrough, <c>~</c> is
    /// skipped, as cmark-gfm does.
    /// </summary>
    private int CodePointBefore(int index)
    {
        if (index == 0)
            return '\n';
        int k = index - 1;
        if (_strikethrough)
        {
            while (k > 0 && _text[k] == '~')
                k--;
            if (_text[k] == '~')
                return '\n';
        }

        char c = _text[k];
        return char.IsLowSurrogate(c) && k > 0 && char.IsHighSurrogate(_text[k - 1]) ? char.ConvertToUtf32(_text[k - 1], c) : c;
    }

    /// <summary>The code point after a delimiter run, a line feed at the end of the text. With strikethrough, <c>~</c> is skipped.</summary>
    private int CodePointAt(int index)
    {
        int k = index;
        if (_strikethrough)
        {
            while (k < _end && _text[k] == '~')
                k++;
        }

        if (k >= _end)
            return '\n';
        char c = _text[k];
        return char.IsHighSurrogate(c) && k + 1 < _end && char.IsLowSurrogate(_text[k + 1]) ? char.ConvertToUtf32(c, _text[k + 1]) : c;
    }

    /// <summary>
    /// Resolves the delimiter runs from <paramref name="bottom"/> on into emphasis, strong emphasis and strikethrough,
    /// and removes them from the stack.
    /// </summary>
    /// <param name="bottom">The index in the text the delimiters considered start at or after.</param>
    /// <param name="inLink">Whether the delimiters are a link's text, where email addresses are not made links.</param>
    /// <param name="final">Whether this is the pass at the end of the text, which for text still arriving closes the openers left.</param>
    private void ProcessEmphasis(int bottom, bool inLink, bool final = false)
    {
        Delimiter? closer = _lastDelimiter;
        Delimiter? first = null;
        while (closer is not null && closer.Position >= bottom)
        {
            first = closer;
            closer = closer.Previous;
        }

        // For each kind of closer, where its openers were last searched for in vain: no opener is looked for below it.
        Span<int> openersBottom = stackalloc int[18];
        openersBottom.Fill(bottom);

        closer = first;
        while (closer is not null)
        {
            if (!closer.CanClose)
            {
                closer = closer.Next;
                continue;
            }

            int index = (closer.Char switch { '_' => 0, '*' => 6, _ => 12 }) + (closer.CanOpen ? 3 : 0) + closer.Length % 3;
            Delimiter? opener = closer.Previous;
            bool found = false;
            while (opener is not null && opener.Position >= openersBottom[index])
            {
                bool oddMatch = (closer.CanOpen || opener.CanClose) && closer.Length % 3 != 0 &&
                    (opener.Length + closer.Length) % 3 == 0;
                if (opener.Char == closer.Char && opener.CanOpen && !oddMatch)
                {
                    found = true;
                    break;
                }

                opener = opener.Previous;
            }

            Delimiter oldCloser = closer;
            if (found)
            {
                closer = closer.Char == '~' ? InsertStrikethrough(opener!, closer, inLink) : InsertEmphasis(opener!, closer, inLink);
            }
            else
            {
                closer = closer.Next;
                openersBottom[index] = oldCloser.Position;
                if (!oldCloser.CanOpen)
                    RemoveDelimiter(oldCloser);
            }
        }

        if (final && _openEnded)
            CloseOpenDelimiters();
        while (_lastDelimiter is not null && _lastDelimiter.Position >= bottom)
            RemoveDelimiter(_lastDelimiter);
    }

    private Delimiter? InsertEmphasis(Delimiter opener, Delimiter closer, bool inLink)
    {
        int use = closer.Count >= 2 && opener.Count >= 2 ? 2 : 1;
        Node openerNode = opener.Node;
        Node closerNode = closer.Node;
        opener.Count -= use;
        closer.Count -= use;
        openerNode.End -= use;
        closerNode.Start += use;

        opener.Next = closer;
        closer.Previous = opener;

        ContainerInline emphasis = use == 1 ? new EmphasisInline() : new StrongInline();
        emphasis.SourceStart = _source.ToSource(openerNode.End);
        emphasis.SourceEnd = SourceEnd(closerNode.Start);
        Move(openerNode.Next, closerNode, emphasis.ChildList, _autolinks && !inLink);
        InsertAfter(openerNode, new Node { Inline = emphasis, Start = openerNode.End, End = closerNode.Start });

        if (opener.Count == 0)
        {
            Unlink(openerNode);
            RemoveDelimiter(opener);
        }

        if (closer.Count == 0)
        {
            Unlink(closerNode);
            Delimiter? next = closer.Next;
            RemoveDelimiter(closer);
            return next;
        }

        return closer;
    }

    /// <summary>
    /// Makes strikethrough of an opener and a closer of the same length; runs of different lengths stay text. Either
    /// way both, and the delimiters between them, leave the stack, as cmark-gfm does.
    /// </summary>
    private Delimiter? InsertStrikethrough(Delimiter opener, Delimiter closer, bool inLink)
    {
        Delimiter? next = closer.Next;
        if (opener.Count == closer.Count)
        {
            var strikethrough = new StrikethroughInline
            {
                SourceStart = _source.ToSource(opener.Node.Start),
                SourceEnd = SourceEnd(closer.Node.End),
            };
            Move(opener.Node.Next, closer.Node, strikethrough.ChildList, _autolinks && !inLink);
            Replace(opener.Node, new Node { Inline = strikethrough, Start = opener.Node.Start, End = closer.Node.End });
            Unlink(closer.Node);
        }

        opener.Next = closer;
        closer.Previous = opener;
        RemoveDelimiter(closer);
        RemoveDelimiter(opener);
        return next;
    }

    /// <summary>
    /// For text still arriving, closes the openers left on the stack at the end of the text, the last first, so that
    /// each holds what follows it.
    /// </summary>
    private void CloseOpenDelimiters()
    {
        for (Delimiter? delimiter = _lastDelimiter; delimiter is not null; delimiter = delimiter.Previous)
        {
            if (!delimiter.CanOpen || delimiter.Count == 0)
                continue;
            Node node = delimiter.Node;
            int count = delimiter.Count;
            delimiter.Count = 0;
            if (node.Next is not null)
            {
                int end = _last!.End;
                while (count > 0)
                {
                    int use = delimiter.Char == '~' ? count : Math.Min(count, 2);
                    ContainerInline container = delimiter.Char == '~' ? new StrikethroughInline() : use == 2 ? new StrongInline() : new EmphasisInline();
                    container.SourceStart = _source.ToSource(node.End - use);
                    container.SourceEnd = SourceEnd(end);
                    Move(node.Next, null, container.ChildList, _autolinks);
                    Append(new Node { Inline = container, Start = node.End - use, End = end });
                    node.End -= use;
                    count -= use;
                }
            }
            else
            {
                node.End -= count;
            }

            if (node.End == node.Start)
                Unlink(node);
        }
    }

    private void RemoveDelimiter(Delimiter delimiter)
    {
        if (delimiter.Next is null)
            _lastDelimiter = delimiter.Previous;
        else
            delimiter.Next.Previous = delimiter.Previous;
        if (delimiter.Previous is not null)
            delimiter.Previous.Next = delimiter.Next;
    }

    // Links and images

    private void ParseBang()
    {
        int start = _position;
        if (start + 1 < _end && _text[start + 1] == '[')
            PushBracket(start, image: true);
        else if (_openEnded && start + 1 == _end)
            HoldBack(start);
        else
        {
            AddPlainText(start, start + 1);
            _position = start + 1;
        }
    }

    private void PushBracket(int start, bool image)
    {
        int end = start + (image ? 2 : 1);
        var node = new Node { Start = start, End = end };
        Append(node);
        if (_lastBracket is not null)
            _lastBracket.BracketAfter = true;
        _lastBracket = new Bracket
        {
            Previous = _lastBracket,
            Node = node,
            Start = start,
            TextStart = end,
            IsImage = image,
            Serial = ++_bracketCount,
        };
        _position = end;
    }

    private void ParseCloseBracket()
    {
        int start = _position;
        int after = start + 1;
        Bracket? opener = _lastBracket;
        if (opener is null || (!opener.IsImage && opener.Serial <= _linkBarrier))
        {
            if (opener is not null)
                _lastBracket = opener.Previous;
            AddPlainText(start, after);
            _position = after;
            return;
        }

        // An inline link: [text](destination "title").
        if (after < _end && _text[after] == '(')
        {
            int end = ScanInlineLink(after + 1, out int urlStart, out int urlEnd, out int titleStart, out int titleEnd);
            if (end >= 0)
            {
                string title = titleStart < 0 ? "" : Escapes.Unescape(_text.AsSpan(titleStart + 1, titleEnd - titleStart - 2));
                MakeLink(opener, Escapes.Unescape(_text.AsSpan(urlStart, urlEnd - urlStart)), title, end, incomplete: false);
                return;
            }

            if (end == Partial && _openEnded)
            {
                MakeLink(opener, Escapes.Unescape(_text.AsSpan(urlStart, urlEnd - urlStart)), "", _end, incomplete: true);
                return;
            }
        }

        // A reference: [text][label], [text][] or [text].
        int labelEnd = after < _end && _text[after] == '[' ? LinkSyntax.ScanLabel(_text, after, _end) : NoMatch;
        if (labelEnd == Partial && _openEnded)
        {
            HideBracket(opener);
            HoldBack(start);
            return;
        }

        bool found = false;
        LinkReference reference = default;
        int referenceEnd = after;
        if (labelEnd > after + 2)
        {
            found = _context.References.TryGet(_text.AsSpan(after + 1, labelEnd - after - 2), out reference);
            referenceEnd = labelEnd;
        }
        else if (!opener.BracketAfter)
        {
            found = _context.References.TryGet(_text.AsSpan(opener.TextStart, start - opener.TextStart), out reference);
            referenceEnd = labelEnd > 0 ? labelEnd : after;
        }

        if (found)
        {
            MakeLink(opener, reference.Url, reference.Title, referenceEnd, incomplete: false);
            return;
        }

        if (_openEnded && after == _end)
        {
            // [text] at the end may still become a link: its brackets are left out.
            HideBracket(opener);
            _position = after;
            return;
        }

        _lastBracket = opener.Previous;
        AddPlainText(start, after);
        _position = after;
    }

    private void HideBracket(Bracket opener)
    {
        Unlink(opener.Node);
        _lastBracket = opener.Previous;
    }

    /// <summary>
    /// Scans the rest of an inline link after its <c>(</c>: optional whitespace, a destination, optional whitespace
    /// and title, optional whitespace, <c>)</c>. Returns the index after the <c>)</c>, <see cref="NoMatch"/>, or
    /// <see cref="Partial"/> with the destination so far.
    /// </summary>
    private int ScanInlineLink(int start, out int urlStart, out int urlEnd, out int titleStart, out int titleEnd)
    {
        titleStart = titleEnd = -1;
        int i = LinkSyntax.SkipWhitespace(_text, start, _end);
        if (i >= _end)
        {
            urlStart = urlEnd = i;
            return Partial;
        }

        int destinationEnd = LinkSyntax.ScanDestination(_text, i, _end, endIsLineEnd: false, out urlStart, out urlEnd);
        if (destinationEnd < 0)
            return destinationEnd;
        if (destinationEnd == i && _text[i] != ')')
            return NoMatch;

        int j = LinkSyntax.SkipWhitespace(_text, destinationEnd, _end);
        if (j >= _end)
            return Partial;
        if (j > destinationEnd && _text[j] is '"' or '\'' or '(')
        {
            int end = LinkSyntax.ScanTitle(_text, j, _end);
            if (end == Partial)
                return Partial;
            if (end > 0)
            {
                titleStart = j;
                titleEnd = end;
                j = LinkSyntax.SkipWhitespace(_text, end, _end);
                if (j >= _end)
                    return Partial;
            }
        }

        return _text[j] == ')' ? j + 1 : NoMatch;
    }

    private void MakeLink(Bracket opener, string url, string title, int end, bool incomplete)
    {
        bool isLink = !opener.IsImage;
        ProcessEmphasis(opener.Start, inLink: isLink);

        ContainerInline container = isLink
            ? new LinkInline { Url = url, Title = title, IsIncomplete = incomplete }
            : new ImageInline { Url = url, Title = title, IsIncomplete = incomplete };
        container.SourceStart = _source.ToSource(opener.Start);
        container.SourceEnd = SourceEnd(end);
        Move(opener.Node.Next, null, container.ChildList, _autolinks && !isLink);
        Replace(opener.Node, new Node { Inline = container, Start = opener.Start, End = end });

        _lastBracket = opener.Previous;
        if (isLink)
            _linkBarrier = _bracketCount;
        _position = end;
    }

    // Autolinks and raw HTML

    private void ParseAngleBracket()
    {
        int start = _position;
        _html ??= new HtmlSyntax(_text, _end);

        int uri = _html.ScanUriAutolink(start);
        if (uri > 0)
        {
            AppendAutolink(start, uri, isEmail: false);
            return;
        }

        int email = _html.ScanEmailAutolink(start);
        if (email > 0)
        {
            AppendAutolink(start, email, isEmail: true);
            return;
        }

        int html = _html.ScanHtml(start);
        if (html > 0)
        {
            AppendInline(new HtmlInline(_text[start..html]), start, html);
            _position = html;
            return;
        }

        if (_openEnded && (uri == Partial || email == Partial || html == Partial))
        {
            HoldBack(start);
            return;
        }

        AddPlainText(start, start + 1);
        _position = start + 1;
    }

    private void AppendAutolink(int start, int end, bool isEmail)
    {
        string address = Escapes.DecodeEntities(_text.AsSpan(start + 1, end - start - 2));
        var link = new LinkInline { Url = isEmail ? "mailto:" + address : address, IsAutolink = true, IsEmail = isEmail };
        link.ChildList.Add(new TextInline(address) { SourceStart = _source.ToSource(start + 1), SourceEnd = SourceEnd(end - 1) });
        AppendInline(link, start, end);
        _position = end;
    }

    private bool TryWwwAutolink()
    {
        int start = _position;
        int length = ExtendedAutolinks.MatchWww(_text, start, _end);
        if (length == 0)
            return false;
        AppendExtendedAutolink(start, start + length, "http://");
        return true;
    }

    private bool TryUrlAutolink()
    {
        // The scheme is the letters just before the colon, at the end of the text run before it.
        int colon = _position;
        Node? last = _last;
        int available = last is { Inline: null, Plain: true } && last.End == colon ? colon - last.Start : 0;
        int rewind = 0;
        while (rewind < available && char.IsAsciiLetter(_text[colon - rewind - 1]))
            rewind++;
        int length = ExtendedAutolinks.MatchUrl(_text, colon, _end, rewind);
        if (length == 0)
            return false;
        if (rewind > 0)
        {
            last!.End -= rewind;
            if (last.End == last.Start)
                Unlink(last);
        }

        AppendExtendedAutolink(colon - rewind, colon + length, "");
        return true;
    }

    private void AppendExtendedAutolink(int start, int end, string prefix)
    {
        string text = _text[start..end];
        var link = new LinkInline { Url = prefix + text, IsAutolink = true };
        link.ChildList.Add(new TextInline(text) { SourceStart = _source.ToSource(start), SourceEnd = SourceEnd(end) });
        AppendInline(link, start, end);
        _position = end;
    }

    // The list of nodes

    private void AddPlainText(int start, int end)
    {
        if (end <= start)
            return;
        if (_last is { Inline: null, Plain: true } last && last.End == start)
            last.End = end;
        else
            Append(new Node { Start = start, End = end, Plain = true });
    }

    private void AppendInline(MarkdownInline inline, int start, int end)
    {
        inline.SourceStart = _source.ToSource(start);
        inline.SourceEnd = SourceEnd(end);
        Append(new Node { Inline = inline, Start = start, End = end });
    }

    /// <summary>The index in the document's text after the character before index <paramref name="end"/> of the text.</summary>
    private int SourceEnd(int end) => end > 0 ? _source.ToSource(end - 1) + 1 : _source.ToSource(0);

    private void Append(Node node)
    {
        node.Previous = _last;
        node.Next = null;
        if (_last is null)
            _first = node;
        else
            _last.Next = node;
        _last = node;
    }

    private void InsertAfter(Node anchor, Node node)
    {
        node.Previous = anchor;
        node.Next = anchor.Next;
        if (anchor.Next is null)
            _last = node;
        else
            anchor.Next.Previous = node;
        anchor.Next = node;
    }

    private void Replace(Node old, Node node)
    {
        InsertAfter(old, node);
        Unlink(old);
    }

    private void Unlink(Node node)
    {
        if (node.Previous is null)
            _first = node.Next;
        else
            node.Previous.Next = node.Next;
        if (node.Next is null)
            _last = node.Previous;
        else
            node.Next.Previous = node.Previous;
        node.Previous = node.Next = null;
    }

    /// <summary>
    /// Moves the nodes from <paramref name="first"/> up to <paramref name="stop"/> out of the list into
    /// <paramref name="output"/>, adjacent text joined into one <see cref="TextInline"/>.
    /// </summary>
    /// <param name="first">The first node to move, or null for none.</param>
    /// <param name="stop">The node after the last one to move, or null for the end of the list.</param>
    /// <param name="output">Receives the inlines.</param>
    /// <param name="emails">Whether email addresses in the text become links (GitHub Flavored Markdown, outside links).</param>
    private void Move(Node? first, Node? stop, List<MarkdownInline> output, bool emails)
    {
        if (first is null || first == stop)
            return;
        Node? before = first.Previous;
        Node? node = first;
        while (node != stop)
        {
            if (node!.Inline is { } inline)
            {
                output.Add(inline);
                node = node.Next;
                continue;
            }

            Node last = node;
            while (last.Next != stop && last.Next!.Inline is null)
                last = last.Next;
            AddText(node, last, output, emails);
            node = last.Next;
        }

        if (before is null)
            _first = stop;
        else
            before.Next = stop;
        if (stop is null)
            _last = before;
        else
            stop.Previous = before;
    }

    private void AddText(Node first, Node last, List<MarkdownInline> output, bool emails)
    {
        string text;
        if (first == last)
        {
            text = first.Literal ?? _text.Substring(first.Start, first.End - first.Start);
        }
        else
        {
            StringBuilder builder = _builder ??= new StringBuilder();
            builder.Clear();
            for (Node node = first; ; node = node.Next!)
            {
                if (node.Literal is { } literal)
                    builder.Append(literal);
                else
                    builder.Append(_text, node.Start, node.End - node.Start);
                if (node == last)
                    break;
            }

            text = builder.ToString();
        }

        if (text.Length == 0)
            return;
        if (text.Contains('\0'))
            text = text.Replace('\0', '�');
        if (emails && text.Contains('@'))
        {
            AddTextWithEmails(text, first, last, output);
            return;
        }

        output.Add(new TextInline(text) { SourceStart = _source.ToSource(first.Start), SourceEnd = SourceEnd(last.End) });
    }

    /// <summary>Adds text in which email addresses become links (GitHub Flavored Markdown's extended email autolinks).</summary>
    private void AddTextWithEmails(string text, Node first, Node last, List<MarkdownInline> output)
    {
        // The node holding the text's characters from offset on, moving forward as the parts are made.
        Node node = first;
        int offset = 0;
        int from = 0;
        while (ExtendedAutolinks.FindEmail(text, from, out int linkStart, out int linkEnd, out bool mailto, out bool isXmpp))
        {
            if (linkStart > from)
                output.Add(TextPart(text, from, linkStart, ref node, ref offset, last));
            TextInline linkText = TextPart(text, linkStart, linkEnd, ref node, ref offset, last);
            var link = new LinkInline
            {
                Url = mailto ? "mailto:" + linkText.Text : linkText.Text,
                IsAutolink = true,
                IsEmail = !isXmpp,
                SourceStart = linkText.SourceStart,
                SourceEnd = linkText.SourceEnd,
            };
            link.ChildList.Add(linkText);
            output.Add(link);
            from = linkEnd;
        }

        if (from < text.Length)
            output.Add(TextPart(text, from, text.Length, ref node, ref offset, last));
    }

    /// <summary>The part of joined text from <paramref name="start"/> to <paramref name="end"/>, with its position in the source.</summary>
    private TextInline TextPart(string text, int start, int end, ref Node node, ref int offset, Node last)
    {
        int sourceStart = TextIndex(start, ref node, ref offset, last, isEnd: false);
        int sourceEnd = TextIndex(end, ref node, ref offset, last, isEnd: true);
        return new TextInline(text[start..end]) { SourceStart = _source.ToSource(sourceStart), SourceEnd = SourceEnd(sourceEnd) };
    }

    /// <summary>
    /// The index in the text of character <paramref name="index"/> of text joined from nodes, or for an end, the index
    /// after the character before it; <paramref name="node"/> and <paramref name="offset"/> only move forward.
    /// </summary>
    private static int TextIndex(int index, ref Node node, ref int offset, Node last, bool isEnd)
    {
        while (true)
        {
            int length = node.Literal?.Length ?? node.End - node.Start;
            if ((isEnd ? index <= offset + length : index < offset + length) || node == last)
                return node.Literal is null ? node.Start + Math.Min(index - offset, length) : isEnd ? node.End : node.Start;
            offset += length;
            node = node.Next!;
        }
    }

    private static string[] CreateAsciiStrings()
    {
        var strings = new string[128];
        for (int i = 0; i < strings.Length; i++)
            strings[i] = ((char)i).ToString();
        return strings;
    }

    /// <summary>A text run or a finished inline in the list of what the parse has made.</summary>
    private sealed class Node
    {
        public Node? Previous;
        public Node? Next;

        /// <summary>Where the node starts in the text.</summary>
        public int Start;

        /// <summary>Where the node ends in the text.</summary>
        public int End;

        /// <summary>For text that is not the text's characters from <see cref="Start"/> to <see cref="End"/> (an escape, an entity), the text.</summary>
        public string? Literal;

        /// <summary>The inline, or null for text.</summary>
        public MarkdownInline? Inline;

        /// <summary>Whether the node is plain text that following plain text may extend.</summary>
        public bool Plain;
    }

    /// <summary>A run of <c>*</c>, <c>_</c> or <c>~</c> that may open or close emphasis or strikethrough.</summary>
    private sealed class Delimiter
    {
        public Delimiter? Previous;
        public Delimiter? Next;
        public required Node Node;
        public char Char;

        /// <summary>The characters of the run not yet used.</summary>
        public int Count;

        /// <summary>The length of the run as it was found.</summary>
        public int Length;
        public bool CanOpen;
        public bool CanClose;

        /// <summary>Where the run starts in the text.</summary>
        public int Position;
    }

    /// <summary>A <c>[</c> or <c>![</c> waiting for its <c>]</c>.</summary>
    private sealed class Bracket
    {
        public Bracket? Previous;
        public required Node Node;

        /// <summary>Where the <c>[</c> or <c>!</c> is in the text.</summary>
        public int Start;

        /// <summary>Where the link text starts, after the <c>[</c>.</summary>
        public int TextStart;
        public bool IsImage;

        /// <summary>Whether another bracket opened after this one, so that its text cannot be a reference label.</summary>
        public bool BracketAfter;

        /// <summary>The bracket's number in the order brackets opened.</summary>
        public int Serial;
    }

    /// <summary>
    /// The backtick runs of the text by length, found once, so that a code span's closing run is found without
    /// searching the text again for each opening run.
    /// </summary>
    private sealed class BacktickRuns
    {
        private readonly Dictionary<int, Runs> _runs = [];

        public BacktickRuns(string text, int end)
        {
            int i = 0;
            while (true)
            {
                int next = text.AsSpan(i, end - i).IndexOf('`');
                if (next < 0)
                    break;
                int start = i + next;
                i = start;
                while (i < end && text[i] == '`')
                    i++;
                if (!_runs.TryGetValue(i - start, out Runs? runs))
                    _runs.Add(i - start, runs = new Runs());
                runs.Starts.Add(start);
            }
        }

        /// <summary>The start of the first run of <paramref name="length"/> backticks at or after <paramref name="from"/>, or -1; <paramref name="from"/> only grows from call to call.</summary>
        public int Find(int length, int from)
        {
            if (!_runs.TryGetValue(length, out Runs? runs))
                return -1;
            while (runs.Next < runs.Starts.Count && runs.Starts[runs.Next] < from)
                runs.Next++;
            return runs.Next < runs.Starts.Count ? runs.Starts[runs.Next] : -1;
        }

        private sealed class Runs
        {
            public readonly List<int> Starts = [];
            public int Next;
        }
    }
}
