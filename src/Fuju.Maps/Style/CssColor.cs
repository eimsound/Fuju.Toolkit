using System.Globalization;

namespace Fuju.Maps;

/// <summary>
/// Reads a CSS colour as MapLibre's styles write them: <c>transparent</c>, the CSS named colours, <c>#rgb</c>,
/// <c>#rgba</c>, <c>#rrggbb</c>, <c>#rrggbbaa</c>, <c>rgb()</c>/<c>rgba()</c> and <c>hsl()</c>/<c>hsla()</c>, with commas
/// or spaces (and <c>/</c> before the alpha), numbers or percentages.
/// </summary>
/// <remarks>
/// Source: maplibre-style-spec v27.4.0 src/expression/types/parse_css_color.ts (parseCssColor): case-insensitive and
/// trimmed; rgb takes three numbers (0-255) or three percentages, not a mix, each clamped to 0-1; alpha a number or a
/// percentage, clamped; hue in degrees with an optional <c>deg</c>; separators all commas or all spaces with an optional
/// <c>/ alpha</c>. The named colours are CSS Color 4's (w3.org/TR/css-color-4/#named-colors), the table that file holds.
/// <c>oklch()</c>, <c>oklab()</c> and <c>color(display-p3 …)</c> are not read: they return null and the style records them.
/// </remarks>
internal static class CssColor
{
    private static Dictionary<string, uint>? s_named;

    public static bool TryParse(string input, out Color color)
    {
        color = default;
        string s = input.Trim().ToLowerInvariant();
        if (s == "transparent")
        {
            color = new Color(0, 0, 0, 0); // Source: parse_css_color.ts, 'transparent' is [0, 0, 0, 0].
            return true;
        }

        if ((s_named ??= Named()).TryGetValue(s, out uint rgb))
        {
            color = new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1);
            return true;
        }

        if (s.StartsWith('#'))
            return TryParseHex(s.AsSpan(1), out color);
        if (s.StartsWith("rgb", StringComparison.Ordinal))
            return TryParseFunction(s, hsl: false, out color);
        if (s.StartsWith("hsl", StringComparison.Ordinal))
            return TryParseFunction(s, hsl: true, out color);
        return false;
    }

    private static bool TryParseHex(ReadOnlySpan<char> hex, out Color color)
    {
        color = default;
        if (hex.Length is not (3 or 4 or 6 or 8))
            return false;
        foreach (char c in hex)
        {
            if (!char.IsAsciiHexDigit(c))
                return false;
        }

        int step = hex.Length < 6 ? 1 : 2;
        Span<float> channels = [0, 0, 0, 1];
        for (int index = 0; index * step < hex.Length; index++)
        {
            ReadOnlySpan<char> digits = step == 1 ? [hex[index], hex[index]] : hex.Slice(index * step, 2);
            channels[index] = int.Parse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255f;
        }

        color = new Color(channels[0], channels[1], channels[2], channels[3]);
        return true;
    }

    /// <summary>Reads <c>name( a b c [/ alpha] )</c> or <c>name( a, b, c [, alpha] )</c>.</summary>
    private static bool TryParseFunction(string s, bool hsl, out Color color)
    {
        color = default;
        int open = s.IndexOf('(');
        string name = open > 0 ? s[..open].Trim() : "";
        if (open < 0 || !s.EndsWith(')') || name is not ("rgb" or "rgba" or "hsl" or "hsla"))
            return false;
        string body = s[(open + 1)..^1].Trim();

        // Split into values and the separators between them.
        List<string> values = [];
        List<char> separators = [];
        int i = 0;
        while (i < body.Length)
        {
            int start = i;
            while (i < body.Length && body[i] is not (',' or '/' or ' ' or '\t'))
                i++;
            if (i == start)
                return false;
            values.Add(body[start..i]);
            int spaces = 0;
            char separator = '\0';
            while (i < body.Length && body[i] is ' ' or '\t' or ',' or '/')
            {
                if (body[i] is ',' or '/')
                {
                    if (separator != '\0')
                        return false;
                    separator = body[i];
                }
                else
                {
                    spaces++;
                }

                i++;
            }

            if (i < body.Length)
                separators.Add(separator == '\0' ? ' ' : separator);
            else if (separator != '\0')
                return false; // A trailing separator.
        }

        string format = new([.. separators]);
        if (format is not ("  " or "  /" or ",," or ",,,"))
            return false;

        float alpha = 1;
        if (values.Count == 4 && !TryAlpha(values[3], out alpha))
            return false;

        if (!hsl)
        {
            bool r = values[0].EndsWith('%'), g = values[1].EndsWith('%'), b = values[2].EndsWith('%');
            if (r != g || g != b)
                return false; // All numbers or all percentages.
            double max = r ? 100 : 255;
            if (!TryNumber(values[0].TrimEnd('%'), out double rv) || !TryNumber(values[1].TrimEnd('%'), out double gv) ||
                !TryNumber(values[2].TrimEnd('%'), out double bv))
                return false;
            color = new Color((float)Math.Clamp(rv / max, 0, 1), (float)Math.Clamp(gv / max, 0, 1), (float)Math.Clamp(bv / max, 0, 1), alpha);
            return true;
        }

        string hue = values[0].EndsWith("deg", StringComparison.Ordinal) ? values[0][..^3] : values[0];
        if (!values[1].EndsWith('%') || !values[2].EndsWith('%') || !TryNumber(hue, out double h) ||
            !TryNumber(values[1][..^1], out double sat) || !TryNumber(values[2][..^1], out double light))
            return false;
        (double red, double green, double blue) = HslToRgb(h, Math.Clamp(sat / 100, 0, 1), Math.Clamp(light / 100, 0, 1));
        color = new Color((float)red, (float)green, (float)blue, alpha);
        return true;
    }

    private static bool TryAlpha(string text, out float alpha)
    {
        bool percent = text.EndsWith('%');
        alpha = 1;
        if (!TryNumber(percent ? text[..^1] : text, out double a))
            return false;
        alpha = (float)Math.Clamp(percent ? a / 100 : a, 0, 1);
        return true;
    }

    private static bool TryNumber(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    /// <summary>CSS Color 4's hsl-to-rgb (w3.org/TR/css-color-4/#hsl-to-rgb).</summary>
    private static (double R, double G, double B) HslToRgb(double hue, double saturation, double lightness)
    {
        hue %= 360;
        if (hue < 0)
            hue += 360;
        double F(int n)
        {
            double k = (n + (hue / 30)) % 12;
            double a = saturation * Math.Min(lightness, 1 - lightness);
            return lightness - (a * Math.Max(-1, Math.Min(Math.Min(k - 3, 9 - k), 1)));
        }

        return (F(0), F(8), F(4));
    }

    private static Dictionary<string, uint> Named() => new(StringComparer.Ordinal)
    {
        ["aliceblue"] = 0xF0F8FF,
        ["antiquewhite"] = 0xFAEBD7,
        ["aqua"] = 0x00FFFF,
        ["aquamarine"] = 0x7FFFD4,
        ["azure"] = 0xF0FFFF,
        ["beige"] = 0xF5F5DC,
        ["bisque"] = 0xFFE4C4,
        ["black"] = 0x000000,
        ["blanchedalmond"] = 0xFFEBCD,
        ["blue"] = 0x0000FF,
        ["blueviolet"] = 0x8A2BE2,
        ["brown"] = 0xA52A2A,
        ["burlywood"] = 0xDEB887,
        ["cadetblue"] = 0x5F9EA0,
        ["chartreuse"] = 0x7FFF00,
        ["chocolate"] = 0xD2691E,
        ["coral"] = 0xFF7F50,
        ["cornflowerblue"] = 0x6495ED,
        ["cornsilk"] = 0xFFF8DC,
        ["crimson"] = 0xDC143C,
        ["cyan"] = 0x00FFFF,
        ["darkblue"] = 0x00008B,
        ["darkcyan"] = 0x008B8B,
        ["darkgoldenrod"] = 0xB8860B,
        ["darkgray"] = 0xA9A9A9,
        ["darkgreen"] = 0x006400,
        ["darkgrey"] = 0xA9A9A9,
        ["darkkhaki"] = 0xBDB76B,
        ["darkmagenta"] = 0x8B008B,
        ["darkolivegreen"] = 0x556B2F,
        ["darkorange"] = 0xFF8C00,
        ["darkorchid"] = 0x9932CC,
        ["darkred"] = 0x8B0000,
        ["darksalmon"] = 0xE9967A,
        ["darkseagreen"] = 0x8FBC8F,
        ["darkslateblue"] = 0x483D8B,
        ["darkslategray"] = 0x2F4F4F,
        ["darkslategrey"] = 0x2F4F4F,
        ["darkturquoise"] = 0x00CED1,
        ["darkviolet"] = 0x9400D3,
        ["deeppink"] = 0xFF1493,
        ["deepskyblue"] = 0x00BFFF,
        ["dimgray"] = 0x696969,
        ["dimgrey"] = 0x696969,
        ["dodgerblue"] = 0x1E90FF,
        ["firebrick"] = 0xB22222,
        ["floralwhite"] = 0xFFFAF0,
        ["forestgreen"] = 0x228B22,
        ["fuchsia"] = 0xFF00FF,
        ["gainsboro"] = 0xDCDCDC,
        ["ghostwhite"] = 0xF8F8FF,
        ["gold"] = 0xFFD700,
        ["goldenrod"] = 0xDAA520,
        ["gray"] = 0x808080,
        ["green"] = 0x008000,
        ["greenyellow"] = 0xADFF2F,
        ["grey"] = 0x808080,
        ["honeydew"] = 0xF0FFF0,
        ["hotpink"] = 0xFF69B4,
        ["indianred"] = 0xCD5C5C,
        ["indigo"] = 0x4B0082,
        ["ivory"] = 0xFFFFF0,
        ["khaki"] = 0xF0E68C,
        ["lavender"] = 0xE6E6FA,
        ["lavenderblush"] = 0xFFF0F5,
        ["lawngreen"] = 0x7CFC00,
        ["lemonchiffon"] = 0xFFFACD,
        ["lightblue"] = 0xADD8E6,
        ["lightcoral"] = 0xF08080,
        ["lightcyan"] = 0xE0FFFF,
        ["lightgoldenrodyellow"] = 0xFAFAD2,
        ["lightgray"] = 0xD3D3D3,
        ["lightgreen"] = 0x90EE90,
        ["lightgrey"] = 0xD3D3D3,
        ["lightpink"] = 0xFFB6C1,
        ["lightsalmon"] = 0xFFA07A,
        ["lightseagreen"] = 0x20B2AA,
        ["lightskyblue"] = 0x87CEFA,
        ["lightslategray"] = 0x778899,
        ["lightslategrey"] = 0x778899,
        ["lightsteelblue"] = 0xB0C4DE,
        ["lightyellow"] = 0xFFFFE0,
        ["lime"] = 0x00FF00,
        ["limegreen"] = 0x32CD32,
        ["linen"] = 0xFAF0E6,
        ["magenta"] = 0xFF00FF,
        ["maroon"] = 0x800000,
        ["mediumaquamarine"] = 0x66CDAA,
        ["mediumblue"] = 0x0000CD,
        ["mediumorchid"] = 0xBA55D3,
        ["mediumpurple"] = 0x9370DB,
        ["mediumseagreen"] = 0x3CB371,
        ["mediumslateblue"] = 0x7B68EE,
        ["mediumspringgreen"] = 0x00FA9A,
        ["mediumturquoise"] = 0x48D1CC,
        ["mediumvioletred"] = 0xC71585,
        ["midnightblue"] = 0x191970,
        ["mintcream"] = 0xF5FFFA,
        ["mistyrose"] = 0xFFE4E1,
        ["moccasin"] = 0xFFE4B5,
        ["navajowhite"] = 0xFFDEAD,
        ["navy"] = 0x000080,
        ["oldlace"] = 0xFDF5E6,
        ["olive"] = 0x808000,
        ["olivedrab"] = 0x6B8E23,
        ["orange"] = 0xFFA500,
        ["orangered"] = 0xFF4500,
        ["orchid"] = 0xDA70D6,
        ["palegoldenrod"] = 0xEEE8AA,
        ["palegreen"] = 0x98FB98,
        ["paleturquoise"] = 0xAFEEEE,
        ["palevioletred"] = 0xDB7093,
        ["papayawhip"] = 0xFFEFD5,
        ["peachpuff"] = 0xFFDAB9,
        ["peru"] = 0xCD853F,
        ["pink"] = 0xFFC0CB,
        ["plum"] = 0xDDA0DD,
        ["powderblue"] = 0xB0E0E6,
        ["purple"] = 0x800080,
        ["rebeccapurple"] = 0x663399,
        ["red"] = 0xFF0000,
        ["rosybrown"] = 0xBC8F8F,
        ["royalblue"] = 0x4169E1,
        ["saddlebrown"] = 0x8B4513,
        ["salmon"] = 0xFA8072,
        ["sandybrown"] = 0xF4A460,
        ["seagreen"] = 0x2E8B57,
        ["seashell"] = 0xFFF5EE,
        ["sienna"] = 0xA0522D,
        ["silver"] = 0xC0C0C0,
        ["skyblue"] = 0x87CEEB,
        ["slateblue"] = 0x6A5ACD,
        ["slategray"] = 0x708090,
        ["slategrey"] = 0x708090,
        ["snow"] = 0xFFFAFA,
        ["springgreen"] = 0x00FF7F,
        ["steelblue"] = 0x4682B4,
        ["tan"] = 0xD2B48C,
        ["teal"] = 0x008080,
        ["thistle"] = 0xD8BFD8,
        ["tomato"] = 0xFF6347,
        ["turquoise"] = 0x40E0D0,
        ["violet"] = 0xEE82EE,
        ["wheat"] = 0xF5DEB3,
        ["white"] = 0xFFFFFF,
        ["whitesmoke"] = 0xF5F5F5,
        ["yellow"] = 0xFFFF00,
        ["yellowgreen"] = 0x9ACD32,
    };
}
