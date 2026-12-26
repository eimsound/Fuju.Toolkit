using System.Runtime.InteropServices;
using System.Text;
using Fuju.Theming;
using static Fuju.UI;

namespace Fuju.LogView;

public sealed partial class LogViewNode
{
    /// <summary>Use theme colours for basic ANSI SGR foregrounds. Off by default. Controls are stripped in either mode.</summary>
    public bool AnsiColors { get => Get(ref field); set => Set(ref field, value); }

    private string PlainText(long key) => Decode(_source.GetText(key), null);

    private Node BuildLine(long key)
    {
        string raw = _source.GetText(key);
        TextNode node = Text("").Wrap();
        Effect.Start(() => Format(node, raw, Query, AnsiColors,
            ActiveMatch is { } hit && hit.Key == key ? hit.Offset : -1));
        return node;
    }

    private static void Format(TextNode node, string raw, string query, bool colors, int active)
    {
        List<(int Start, int Color)>? runs = colors ? [] : null;
        string line = Decode(raw, runs);
        if (runs is not { Count: > 0 } && query.Length == 0)
        {
            node.Content = line;
            return;
        }

        // A match can cross any number of SGR changes. Split only where the effective style changes.
        List<TextSpan> spans = [];
        int hit = query.Length == 0 ? -1 : line.IndexOf(query, Comparison);
        int run = 0, color = 0;
        for (int start = 0; start < line.Length;)
        {
            int end = line.Length;
            if (runs is not null)
            {
                while (run < runs.Count && runs[run].Start <= start)
                    color = runs[run++].Color;
                if (run < runs.Count)
                    end = runs[run].Start;
            }

            bool matched = hit >= 0 && hit <= start;
            if (hit >= 0)
                end = Math.Min(end, matched ? hit + query.Length : hit);
            TextSpan span = Span(line[start..end]);
            if (matched)
            {
                if (hit == active)
                    span.Background(ThemeColors.Accent).Color(ThemeColors.OnAccent).Underline();
                else
                    span.Background(ThemeColors.HoverFill).Color(ThemeColors.HoverForeground).Underline();
                if (end == hit + query.Length)
                    hit = line.IndexOf(query, end, Comparison);
            }
            else if (color != 0)
            {
                span.Color(color switch
                {
                    31 => ThemeColors.Critical,
                    32 => ThemeColors.Success,
                    33 => ThemeColors.Caution,
                    34 => ThemeColors.Link,
                    35 => ThemeColors.Accent,
                    36 => ThemeColors.LinkPointerOver,
                    _ => ThemeColors.ForegroundSecondary,
                });
            }
            spans.Add(span);
            start = end;
        }
        node.SetSpans(CollectionsMarshal.AsSpan(spans));
    }

    private static string Decode(string raw, List<(int Start, int Color)>? runs)
    {
        StringBuilder? text = null;
        int start = 0;
        for (int i = 0; i < raw.Length;)
        {
            char c = raw[i++];
            if (c == '\t' || !char.IsControl(c))
                continue;
            text ??= new StringBuilder(raw.Length);
            text.Append(raw, start, i - start - 1);
            if (c == '\x1b' && i < raw.Length && raw[i] is >= ' ' and <= '~')
            {
                c = raw[i++];
                if (c is >= '@' and <= '_')
                    c += (char)0x40; // ESC Fe and its single-byte C1 form.
                else if (c is >= ' ' and <= '/')
                {
                    while (i < raw.Length && raw[i] is >= ' ' and <= '/')
                        i++;
                    if (i < raw.Length && raw[i] is >= '0' and <= '~')
                        i++;
                }
            }

            if (c == '\u009b') // CSI
            {
                int args = i;
                while (i < raw.Length && raw[i] is >= ' ' and <= '?')
                    i++;
                if (i < raw.Length && raw[i] is >= '@' and <= '~')
                {
                    if (raw[i] == 'm' && runs is not null)
                        Foreground(raw.AsSpan(args, i - args), text.Length, runs);
                    i++;
                }
            }
            else if (c is '\u0090' or '\u0098' or '\u009d' or '\u009e' or '\u009f')
            {
                // DCS, SOS, OSC, PM and APC are opaque through ST (or BEL for OSC), or the end of this line.
                while (i < raw.Length)
                {
                    char next = raw[i++];
                    if (next == '\u009c' || (c == '\u009d' && next == '\a'))
                        break;
                    if (next == '\x1b' && i < raw.Length && raw[i] == '\\')
                    {
                        i++;
                        break;
                    }
                }
            }
            start = i;
        }
        return text is null ? raw : text.Append(raw, start, raw.Length - start).ToString();
    }

    private static void Foreground(ReadOnlySpan<char> args, int start, List<(int Start, int Color)> runs)
    {
        int color = -1;
        foreach (Range part in args.Split(';'))
        {
            int code = 0;
            foreach (char c in args[part])
            {
                if (!char.IsAsciiDigit(c) || code > 99)
                    return;
                code = code * 10 + (c - '0');
            }
            if (code is 38 or 48 or 58)
                break; // Extended colour arguments are not individual SGR codes.
            if (code is 0 or 39)
                color = 0;
            else if (code is >= 30 and <= 37)
                color = code;
            else if (code is >= 90 and <= 97)
                color = code - 60;
        }
        if (color >= 0)
            runs.Add((start, color));
    }
}
