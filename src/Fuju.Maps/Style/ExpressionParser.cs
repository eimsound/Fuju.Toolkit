namespace Fuju.Maps;

/// <summary>
/// Parses MapLibre's expressions, deprecated filters and deprecated function objects into <see cref="Expression"/>
/// trees. What it cannot read it records in the style's diagnostics and returns <see langword="null"/>: the caller then
/// leaves the property at its default or the layer out, rather than failing the whole style.
/// </summary>
/// <remarks>
/// Sources (maplibre-style-spec v27.4.0): src/expression/parsing_context.ts (an array is an operator call, a bare object
/// is an error, arrays as values need <c>literal</c>); src/expression/definitions/*.ts and compound_expression.ts for each
/// operator's arguments; src/feature_filter/index.ts (classifyFilter) to tell a deprecated filter from an expression;
/// docs/deprecations (maplibre.org/maplibre-style-spec/deprecations/) and compound_expression.ts's <c>filter-*</c>
/// definitions for the deprecated filters' strictly typed semantics; src/function/index.ts (createFunction) for the
/// deprecated functions.
/// </remarks>
internal sealed class ExpressionParser(List<StyleDiagnostic> diagnostics)
{
    // ---- Expressions ----

    /// <summary>Parses an expression; <paramref name="expectColor"/> reads string outputs as colours, as a colour property's type does.</summary>
    public Expression? Parse(JsonValue json, string path, bool expectColor = false)
    {
        switch (json.Kind)
        {
            case JsonKind.Null:
                return new LiteralExpression(ExprValue.Null);
            case JsonKind.Boolean:
                return new LiteralExpression(ExprValue.FromBoolean(json.Boolean));
            case JsonKind.Number:
                return new LiteralExpression(ExprValue.FromNumber(json.Number));
            case JsonKind.String:
                if (expectColor)
                {
                    if (CssColor.TryParse(json.String, out Color color))
                        return new LiteralExpression(ExprValue.FromColor(color));
                    return Fail(path, $"\"{json.String}\" is not a colour this map reads.");
                }

                return new LiteralExpression(ExprValue.FromString(json.String));
            case JsonKind.Object:
                return Fail(path, "A bare object is not an expression; use [\"literal\", {…}].");
        }

        if (json.Count == 0)
            return Fail(path, "An expression array must have at least one element.");
        if (json[0].Kind != JsonKind.String)
            return Fail(path, "An expression's first element must be an operator name; use [\"literal\", […]] for an array value.");

        string op = json[0].String;
        int argc = json.Count - 1;
        switch (op)
        {
            case "literal":
                if (argc != 1)
                    return Fail(path, "\"literal\" takes exactly one argument.");
                ExprValue literal = ToValue(json[1]);
                if (expectColor && literal.Kind == ValueKind.String)
                    return CssColor.TryParse(literal.String, out Color lc) ? new LiteralExpression(ExprValue.FromColor(lc)) : Fail(path, "Not a colour.");
                return new LiteralExpression(literal);
            case "get":
            case "has":
                if (argc is not (1 or 2))
                    return Fail(path, $"\"{op}\" takes one or two arguments.");
                {
                    Expression? key = Parse(json[1], path);
                    Expression? obj = argc == 2 ? Parse(json[2], path) : null;
                    if (key is null || (argc == 2 && obj is null))
                        return null;
                    return op == "get" ? new GetExpression(key, obj) : new HasExpression(key, obj);
                }

            case "zoom":
            case "geometry-type":
            case "id":
            case "properties":
                if (argc != 0)
                    return Fail(path, $"\"{op}\" takes no arguments.");
                return new ContextExpression(op switch
                {
                    "zoom" => ContextExpression.Zoom,
                    "geometry-type" => ContextExpression.GeometryTypeName,
                    "id" => ContextExpression.Id,
                    _ => ContextExpression.Properties,
                });
            case "match":
                return ParseMatch(json, path, expectColor);
            case "case":
                return ParseCase(json, path, expectColor);
            case "image":
                if (argc != 1)
                    return Fail(path, "An image takes one name.");
                return Parse(json[1], path) is { } nameExpression ? new ImageExpression(nameExpression) : null;
            case "coalesce":
            {
                Expression[]? args = ParseArgs(json, 1, path, expectColor);
                return args is null ? null : new CoalesceExpression(args);
            }

            case "step":
                return ParseStep(json, path, expectColor);
            case "interpolate":
                return ParseInterpolate(json, path, expectColor);
            case "to-number":
            case "to-string":
            case "to-boolean":
            case "to-color":
            case "number":
            case "string":
            case "boolean":
            case "object":
            case "array":
            {
                if (argc < 1 || (op is "to-string" or "to-boolean" && argc != 1))
                    return Fail(path, $"\"{op}\" takes {(op is "to-string" or "to-boolean" ? "one argument" : "at least one argument")}.");
                if (op == "array" && argc > 1)
                    return Unsupported(path, "\"array\" with an item type or length");
                Expression[]? args = ParseArgs(json, 1, path);
                if (args is null)
                    return null;
                return new ConvertExpression(op switch
                {
                    "to-number" => ConvertExpression.ToNumber,
                    "to-string" => ConvertExpression.ToText,
                    "to-boolean" => ConvertExpression.ToBoolean,
                    "to-color" => ConvertExpression.ToColor,
                    "number" => ConvertExpression.AssertNumber,
                    "string" => ConvertExpression.AssertString,
                    "boolean" => ConvertExpression.AssertBoolean,
                    "object" => ConvertExpression.AssertObject,
                    _ => ConvertExpression.AssertArray,
                }, args);
            }

            case "concat":
            case "upcase":
            case "downcase":
            {
                if (op == "concat" ? argc < 1 : argc != 1)
                    return Fail(path, $"\"{op}\" has the wrong number of arguments.");
                Expression[]? args = ParseArgs(json, 1, path);
                return args is null ? null : new StringExpression(op == "concat" ? StringExpression.Concat : op == "upcase" ? StringExpression.Upcase : StringExpression.Downcase, args);
            }

            case "format":
                return ParseFormat(json, path);
            case "==":
            case "!=":
            case "<":
            case "<=":
            case ">":
            case ">=":
            {
                if (argc == 3)
                    return Unsupported(path, $"\"{op}\" with a collator");
                if (argc != 2)
                    return Fail(path, $"\"{op}\" takes two arguments.");
                Expression? lhs = Parse(json[1], path), rhs = Parse(json[2], path);
                if (lhs is null || rhs is null)
                    return null;
                return new ComparisonExpression(op switch
                {
                    "==" => ComparisonExpression.Equal,
                    "!=" => ComparisonExpression.NotEqual,
                    "<" => ComparisonExpression.Less,
                    "<=" => ComparisonExpression.LessOrEqual,
                    ">" => ComparisonExpression.Greater,
                    _ => ComparisonExpression.GreaterOrEqual,
                }, lhs, rhs);
            }

            case "!":
            case "all":
            case "any":
            {
                if (op == "!" && argc != 1)
                    return Fail(path, "\"!\" takes one argument.");
                Expression[]? args = ParseArgs(json, 1, path);
                return args is null ? null : new LogicalExpression(op == "!" ? LogicalExpression.Not : op == "all" ? LogicalExpression.All : LogicalExpression.Any, args);
            }

            case "in":
            {
                if (argc != 2)
                    return Fail(path, "\"in\" takes two arguments.");
                Expression? needle = Parse(json[1], path), haystack = Parse(json[2], path);
                return needle is null || haystack is null ? null : new InExpression(needle, haystack);
            }

            case "rgb":
            case "rgba":
            {
                if (argc != (op == "rgb" ? 3 : 4))
                    return Fail(path, $"\"{op}\" has the wrong number of arguments.");
                Expression[]? args = ParseArgs(json, 1, path);
                return args is null ? null : new RgbaExpression(args);
            }

            case "length":
            case "typeof":
            case "to-rgba":
            case "at":
            {
                if (argc != (op == "at" ? 2 : 1))
                    return Fail(path, $"\"{op}\" has the wrong number of arguments.");
                Expression[]? args = ParseArgs(json, 1, path);
                return args is null ? null : new AccessExpression(op switch
                {
                    "length" => AccessExpression.Length,
                    "typeof" => AccessExpression.TypeOf,
                    "to-rgba" => AccessExpression.ToRgba,
                    _ => AccessExpression.At,
                }, args);
            }

            default:
                if (MathExpression.IsOperator(op, argc))
                {
                    Expression[]? args = ParseArgs(json, 1, path);
                    return args is null ? null : new MathExpression(op, args);
                }

                return Unsupported(path, $"The expression \"{op}\"");
        }
    }

    private Expression[]? ParseArgs(JsonValue json, int start, string path, bool expectColor = false)
    {
        Expression[] args = new Expression[json.Count - start];
        for (int i = start; i < json.Count; i++)
        {
            Expression? arg = Parse(json[i], path, expectColor);
            if (arg is null)
                return null;
            args[i - start] = arg;
        }

        return args;
    }

    private Expression? ParseMatch(JsonValue json, string path, bool expectColor)
    {
        // ["match", input, label, output, (label, output)*, fallback]: an even count of at least five (match.ts).
        if (json.Count < 5 || json.Count % 2 != 1)
            return Fail(path, "\"match\" needs an input, pairs of labels and outputs, and a fallback.");
        Expression? input = Parse(json[1], path);
        if (input is null)
            return null;
        Dictionary<string, int>? strings = null;
        Dictionary<double, int>? numbers = null;
        int pairs = (json.Count - 3) / 2;
        Expression[] outputs = new Expression[pairs];
        for (int p = 0; p < pairs; p++)
        {
            JsonValue labels = json[2 + (p * 2)];
            int count = labels.Kind == JsonKind.Array ? labels.Count : 1;
            if (labels.Kind == JsonKind.Array && count == 0)
                return Fail(path, "A \"match\" branch needs at least one label.");
            for (int l = 0; l < count; l++)
            {
                JsonValue label = labels.Kind == JsonKind.Array ? labels[l] : labels;
                if (label.Kind == JsonKind.String)
                {
                    if (numbers is not null)
                        return Fail(path, "A \"match\"'s labels must all be strings or all numbers.");
                    strings ??= new Dictionary<string, int>(StringComparer.Ordinal);
                    if (!strings.TryAdd(label.String, p))
                        return Fail(path, "A \"match\" label is repeated.");
                }
                else if (label.Kind == JsonKind.Number)
                {
                    if (strings is not null)
                        return Fail(path, "A \"match\"'s labels must all be strings or all numbers.");
                    if (label.Number != Math.Floor(label.Number) || Math.Abs(label.Number) > 9007199254740991)
                        return Fail(path, "A numeric \"match\" label must be an integer.");
                    numbers ??= [];
                    if (!numbers.TryAdd(label.Number, p))
                        return Fail(path, "A \"match\" label is repeated.");
                }
                else
                {
                    return Fail(path, "A \"match\" label must be a string or a number.");
                }
            }

            Expression? output = Parse(json[3 + (p * 2)], path, expectColor);
            if (output is null)
                return null;
            outputs[p] = output;
        }

        Expression? otherwise = Parse(json[json.Count - 1], path, expectColor);
        return otherwise is null ? null : new MatchExpression(input, strings, numbers, outputs, otherwise);
    }

    private Expression? ParseCase(JsonValue json, string path, bool expectColor)
    {
        // ["case", condition, output, (condition, output)*, fallback] (case.ts).
        if (json.Count < 4 || json.Count % 2 != 0)
            return Fail(path, "\"case\" needs pairs of conditions and outputs and a fallback.");
        int pairs = (json.Count - 2) / 2;
        Expression[] conditions = new Expression[pairs], outputs = new Expression[pairs];
        for (int p = 0; p < pairs; p++)
        {
            Expression? condition = Parse(json[1 + (p * 2)], path);
            Expression? output = Parse(json[2 + (p * 2)], path, expectColor);
            if (condition is null || output is null)
                return null;
            conditions[p] = condition;
            outputs[p] = output;
        }

        Expression? otherwise = Parse(json[json.Count - 1], path, expectColor);
        return otherwise is null ? null : new CaseExpression(conditions, outputs, otherwise);
    }

    private Expression? ParseStep(JsonValue json, string path, bool expectColor)
    {
        // ["step", input, output0, (stop, output)*] (step.ts): an odd count of at least three; stops numeric literals in
        // strictly ascending order.
        if (json.Count < 4 || json.Count % 2 != 1)
            return Fail(path, "\"step\" needs an input, a first output, and pairs of stops and outputs.");
        Expression? input = Parse(json[1], path);
        if (input is null)
            return null;
        int stops = (json.Count - 1) / 2;
        double[] labels = new double[stops];
        Expression[] outputs = new Expression[stops];
        labels[0] = double.NegativeInfinity;
        for (int s = 0; s < stops; s++)
        {
            if (s > 0)
            {
                JsonValue label = json[1 + (s * 2)];
                if (label.Kind != JsonKind.Number)
                    return Fail(path, "A \"step\" stop must be a number literal.");
                if (s > 1 && label.Number <= labels[s - 1])
                    return Fail(path, "A \"step\"'s stops must be in strictly ascending order.");
                labels[s] = label.Number;
            }

            Expression? output = Parse(json[2 + (s * 2)], path, expectColor);
            if (output is null)
                return null;
            outputs[s] = output;
        }

        return new CurveExpression(false, default, input, labels, outputs);
    }

    private Expression? ParseInterpolate(JsonValue json, string path, bool expectColor)
    {
        // ["interpolate", type, input, (stop, output)+] (interpolate.ts): an even count of at least five; types linear,
        // ["exponential", base], ["cubic-bezier", x1, y1, x2, y2] with x1 and x2 in 0-1; stops ascending.
        if (json.Count < 5 || json.Count % 2 != 1)
            return Fail(path, "\"interpolate\" needs a type, an input and pairs of stops and outputs.");
        JsonValue type = json[1];
        if (type.Kind != JsonKind.Array || type.Count == 0 || type[0].Kind != JsonKind.String)
            return Fail(path, "Expected an interpolation type expression.");
        Interpolation interpolation;
        switch (type[0].String)
        {
            case "linear":
                interpolation = new Interpolation(Interpolation.Linear, 1);
                break;
            case "exponential":
                if (type.Count != 2 || type[1].Kind != JsonKind.Number)
                    return Fail(path, "Exponential interpolation requires a numeric base.");
                interpolation = new Interpolation(Interpolation.Exponential, type[1].Number);
                break;
            case "cubic-bezier":
                if (type.Count != 5 || type[1].Kind != JsonKind.Number || type[2].Kind != JsonKind.Number ||
                    type[3].Kind != JsonKind.Number || type[4].Kind != JsonKind.Number ||
                    type[1].Number is < 0 or > 1 || type[3].Number is < 0 or > 1)
                    return Fail(path, "Cubic bezier interpolation requires four numeric arguments with values between 0 and 1.");
                interpolation = new Interpolation(Interpolation.CubicBezier, 1, type[1].Number, type[2].Number, type[3].Number, type[4].Number);
                break;
            default:
                return Fail(path, $"Unknown interpolation type {type[0].String}.");
        }

        Expression? input = Parse(json[2], path);
        if (input is null)
            return null;
        int stops = (json.Count - 3) / 2;
        double[] labels = new double[stops];
        Expression[] outputs = new Expression[stops];
        for (int s = 0; s < stops; s++)
        {
            JsonValue label = json[3 + (s * 2)];
            if (label.Kind != JsonKind.Number)
                return Fail(path, "An \"interpolate\" stop must be a number literal.");
            if (s > 0 && label.Number <= labels[s - 1])
                return Fail(path, "An \"interpolate\"'s stops must be in strictly ascending order.");
            labels[s] = label.Number;
            Expression? output = Parse(json[4 + (s * 2)], path, expectColor);
            if (output is null)
                return null;
            outputs[s] = output;
        }

        return new CurveExpression(true, interpolation, input, labels, outputs);
    }

    private Expression? ParseFormat(JsonValue json, string path)
    {
        // ["format", text, options, text, options, …] (format.ts). Read as its sections' text joined; a section's
        // options (font-scale, text-font, text-color) are not drawn by this map and are recorded once.
        List<Expression> parts = [];
        for (int i = 1; i < json.Count; i++)
        {
            if (json[i].Kind == JsonKind.Object)
            {
                if (json[i].Count > 0)
                    diagnostics.Add(new StyleDiagnostic(path, "\"format\" section options are not supported; the sections are read as plain text."));
                continue;
            }

            Expression? part = Parse(json[i], path);
            if (part is null)
                return null;
            parts.Add(part);
        }

        return parts.Count == 0 ? Fail(path, "\"format\" needs at least one section.") : new StringExpression(StringExpression.Concat, [.. parts]);
    }

    /// <summary>A JSON value as a literal value: arrays and objects included.</summary>
    public static ExprValue ToValue(JsonValue json)
    {
        switch (json.Kind)
        {
            case JsonKind.Boolean:
                return ExprValue.FromBoolean(json.Boolean);
            case JsonKind.Number:
                return ExprValue.FromNumber(json.Number);
            case JsonKind.String:
                return ExprValue.FromString(json.String);
            case JsonKind.Array:
            {
                ExprValue[] items = new ExprValue[json.Count];
                for (int i = 0; i < items.Length; i++)
                    items[i] = ToValue(json[i]);
                return ExprValue.FromArray(items);
            }

            case JsonKind.Object:
            {
                Dictionary<string, ExprValue> members = new(StringComparer.Ordinal);
                foreach (KeyValuePair<string, JsonValue> member in json.Members)
                    members[member.Key] = ToValue(member.Value);
                return ExprValue.FromObject(members);
            }

            default:
                return ExprValue.Null;
        }
    }

    // ---- Filters ----

    /// <summary>
    /// Parses a layer's filter, an expression or a deprecated filter told apart as feature_filter/index.ts
    /// (classifyFilter) does: deprecated forms read a property by its bare name.
    /// </summary>
    public Expression? ParseFilter(JsonValue json, string path)
    {
        if (Classify(json) != FilterSyntax.Legacy)
            return Parse(json, path);
        return ParseLegacyFilter(json, path);
    }

    private enum FilterSyntax : byte
    {
        Expression,
        Legacy,
        Neutral,
    }

    private static FilterSyntax Classify(JsonValue filter)
    {
        if (filter.Kind == JsonKind.Boolean)
            return FilterSyntax.Neutral;
        if (filter.Kind != JsonKind.Array || filter.Count == 0)
            return FilterSyntax.Legacy;
        string op = filter[0].Kind == JsonKind.String ? filter[0].String : "";
        switch (op)
        {
            case "has":
                if (filter.Count < 2 || IsSpecialKey(filter[1]))
                    return FilterSyntax.Legacy;
                return filter.Count == 2 ? FilterSyntax.Neutral : FilterSyntax.Expression;
            case "in":
                return filter.Count >= 3 && (filter[1].Kind != JsonKind.String || filter[2].Kind == JsonKind.Array)
                    ? FilterSyntax.Expression
                    : FilterSyntax.Legacy;
            case "!in":
            case "!has":
            case "none":
                return FilterSyntax.Legacy;
            case "==":
            case "!=":
            case ">":
            case ">=":
            case "<":
            case "<=":
                return filter.Count != 3 || filter[1].Kind == JsonKind.Array || filter[2].Kind == JsonKind.Array
                    ? FilterSyntax.Expression
                    : FilterSyntax.Legacy;
            case "any":
            case "all":
                bool sawLegacy = false;
                for (int i = 1; i < filter.Count; i++)
                {
                    FilterSyntax child = Classify(filter[i]);
                    if (child == FilterSyntax.Expression)
                        return FilterSyntax.Expression;
                    sawLegacy |= child == FilterSyntax.Legacy;
                }

                return sawLegacy ? FilterSyntax.Legacy : FilterSyntax.Neutral;
            default:
                return FilterSyntax.Expression;
        }
    }

    private static bool IsSpecialKey(JsonValue key) => key.Kind == JsonKind.String && key.String is "$id" or "$type";

    private Expression? ParseLegacyFilter(JsonValue json, string path)
    {
        if (json.Kind == JsonKind.Boolean)
            return new LiteralExpression(ExprValue.FromBoolean(json.Boolean));
        if (json.Kind != JsonKind.Array || json.Count == 0 || json[0].Kind != JsonKind.String)
            return Fail(path, "A filter must be an array whose first element is an operator.");
        string op = json[0].String;
        if (json.Count == 1)
            return new LiteralExpression(ExprValue.FromBoolean(op != "any")); // feature_filter/convert.ts: an empty filter.
        switch (op)
        {
            case "==":
            case "!=":
            case "<":
            case "<=":
            case ">":
            case ">=":
                if (json.Count != 3 || json[1].Kind != JsonKind.String)
                    return Fail(path, $"The filter \"{op}\" takes a key and a value.");
                return new LegacyFilterExpression(op, json[1].String, [ToValue(json[2])]);
            case "in":
            case "!in":
            {
                if (json[1].Kind != JsonKind.String)
                    return Fail(path, $"The filter \"{op}\" takes a key and values.");
                ExprValue[] values = new ExprValue[json.Count - 2];
                for (int i = 2; i < json.Count; i++)
                    values[i - 2] = ToValue(json[i]);
                return new LegacyFilterExpression(op, json[1].String, values);
            }

            case "has":
            case "!has":
                if (json.Count != 2 || json[1].Kind != JsonKind.String)
                    return Fail(path, $"The filter \"{op}\" takes a key.");
                return new LegacyFilterExpression(op, json[1].String, []);
            case "all":
            case "any":
            case "none":
            {
                Expression[] children = new Expression[json.Count - 1];
                for (int i = 1; i < json.Count; i++)
                {
                    Expression? child = ParseLegacyFilter(json[i], path);
                    if (child is null)
                        return null;
                    children[i - 1] = child;
                }

                Expression combined = new LogicalExpression(op == "all" ? LogicalExpression.All : LogicalExpression.Any, children);
                return op == "none" ? new LogicalExpression(LogicalExpression.Not, [combined]) : combined;
            }

            default:
                return Fail(path, $"Unknown filter operator \"{op}\".");
        }
    }

    // ---- Deprecated functions ----

    /// <summary>
    /// A property's value: an expression, a literal, or a deprecated function object
    /// (<c>{"stops": …, "base": …, "property": …, "type": …, "default": …}</c>, function/index.ts createFunction).
    /// </summary>
    /// <param name="json">The value as written.</param>
    /// <param name="path">Where it is, for diagnostics.</param>
    /// <param name="expectColor">Whether the property is a colour.</param>
    /// <param name="interpolatable">Whether the property interpolates (the spec's <c>"interpolated": true</c>), which makes a function exponential by default.</param>
    /// <param name="tokens">Whether a string's <c>{name}</c> tokens read properties, as <c>text-field</c> and <c>icon-image</c> do.</param>
    public Expression? ParseProperty(JsonValue json, string path, bool expectColor, bool interpolatable, bool tokens = false)
    {
        if (json.Kind == JsonKind.Object)
            return ParseFunction(json, path, expectColor, interpolatable);
        if (tokens && json.Kind == JsonKind.String && json.String.Contains('{', StringComparison.Ordinal))
            return ParseTokens(json.String);
        if (json.Kind == JsonKind.Array && json.Count > 0 && (json[0].Kind != JsonKind.String || IsNotOperatorName(json[0].String)))
        {
            // A literal array value (line-dasharray, text-offset, text-font) written without "literal". An array of font
            // names (["Noto Sans Regular"]) begins with a string like an expression does; no operator of the spec's
            // expression reference (v8.json "expression_name") has a capital or a space in its name, a font's has.
            return new LiteralExpression(ToValue(json));
        }

        return Parse(json, path, expectColor);
    }

    private static bool IsNotOperatorName(string name)
    {
        foreach (char c in name)
        {
            if (c == ' ' || char.IsUpper(c))
                return true;
        }

        return false;
    }

    /// <summary>
    /// A string with <c>{key}</c> tokens as a concatenation of property values (style-spec src/function/convert.ts
    /// convertTokenString: a token reads the property with <c>get</c>, through <c>to-string</c>).
    /// </summary>
    private static Expression ParseTokens(string text)
    {
        // Tokens are /{([^{}]+)}/: a non-empty name without braces between a brace pair.
        List<Expression> parts = [];
        int pos = 0, scan = 0;
        while (scan < text.Length)
        {
            int open = text.IndexOf('{', scan);
            if (open < 0)
                break;
            int end = open + 1;
            while (end < text.Length && text[end] is not ('{' or '}'))
                end++;
            if (end >= text.Length || text[end] == '{' || end == open + 1)
            {
                scan = end < text.Length && text[end] == '{' ? end : end + 1;
                continue;
            }

            if (open > pos)
                parts.Add(new LiteralExpression(ExprValue.FromString(text[pos..open])));
            parts.Add(new GetExpression(new LiteralExpression(ExprValue.FromString(text[(open + 1)..end])), null));
            pos = scan = end + 1;
        }

        if (parts.Count == 0)
            return new LiteralExpression(ExprValue.FromString(text));
        if (pos < text.Length)
            parts.Add(new LiteralExpression(ExprValue.FromString(text[pos..])));
        return new StringExpression(StringExpression.Concat, [.. parts]);
    }

    private Expression? ParseFunction(JsonValue json, string path, bool expectColor, bool interpolatable)
    {
        JsonValue? stops = json.Get("stops");
        string? property = json.GetString("property");
        string type = json.GetString("type") ?? (interpolatable ? "exponential" : "interval");
        double @base = json.GetNumber("base") ?? 1;
        if (json.GetString("colorSpace") is { } space && space != "rgb")
            return Unsupported(path, $"A function's colour space \"{space}\"");
        if (type == "identity")
        {
            if (property is null)
                return Fail(path, "An identity function needs a property.");
            Expression? fallback = json.Get("default") is { } d ? ParseLiteralOutput(d, path, expectColor) : null;
            return new LegacyFunctionExpression(LegacyFunctionExpression.Identity, property, [], [], 1, fallback, expectColor);
        }

        if (stops is not { Kind: JsonKind.Array } || stops.Count == 0)
            return Fail(path, "A function needs stops.");
        if (type is not ("exponential" or "interval" or "categorical"))
            return Fail(path, $"Unknown function type \"{type}\".");

        bool zoomAndProperty = stops[0].Kind == JsonKind.Array && stops[0].Count == 2 && stops[0][0].Kind == JsonKind.Object;
        if (zoomAndProperty)
        {
            // A composite function: per zoom stop, a property function of the stops at that zoom; linear between zooms
            // (function/index.ts: interpolationType {name: 'linear'} over featureFunctionStops).
            if (property is null)
                return Fail(path, "A zoom-and-property function needs a property.");
            List<double> zooms = [];
            Dictionary<double, (List<JsonValue> Inputs, List<JsonValue> Outputs)> byZoom = [];
            foreach (JsonValue stop in stops.Items)
            {
                if (stop.Kind != JsonKind.Array || stop.Count != 2 || stop[0].Kind != JsonKind.Object ||
                    stop[0].GetNumber("zoom") is not { } zoom || stop[0].Get("value") is not { } value)
                    return Fail(path, "A zoom-and-property function's stops must be [{zoom, value}, output].");
                if (!byZoom.TryGetValue(zoom, out var lists))
                {
                    byZoom[zoom] = lists = ([], []);
                    zooms.Add(zoom);
                }

                lists.Inputs.Add(value);
                lists.Outputs.Add(stop[1]);
            }

            Expression[] inner = new Expression[zooms.Count];
            for (int z = 0; z < zooms.Count; z++)
            {
                Expression? f = PropertyFunction(type, property, @base, byZoom[zooms[z]].Inputs, byZoom[zooms[z]].Outputs, json, path, expectColor);
                if (f is null)
                    return null;
                inner[z] = f;
            }

            return new CurveExpression(true, new Interpolation(Interpolation.Linear, 1), new ContextExpression(ContextExpression.Zoom), [.. zooms], inner);
        }

        List<JsonValue> inputs = [], outputs = [];
        foreach (JsonValue stop in stops.Items)
        {
            if (stop.Kind != JsonKind.Array || stop.Count != 2)
                return Fail(path, "A function's stops must be [input, output] pairs.");
            inputs.Add(stop[0]);
            outputs.Add(stop[1]);
        }

        if (property is not null)
            return PropertyFunction(type, property, @base, inputs, outputs, json, path, expectColor);

        // A zoom function.
        if (type == "categorical")
            return Unsupported(path, "A categorical zoom function");
        double[] labels = new double[inputs.Count];
        Expression[] values = new Expression[inputs.Count];
        for (int i = 0; i < inputs.Count; i++)
        {
            if (inputs[i].Kind != JsonKind.Number)
                return Fail(path, "A zoom function's stops must be numbers.");
            labels[i] = inputs[i].Number;
            Expression? output = ParseLiteralOutput(outputs[i], path, expectColor);
            if (output is null)
                return null;
            values[i] = output;
        }

        return new CurveExpression(type == "exponential", new Interpolation(Interpolation.Exponential, @base),
            new ContextExpression(ContextExpression.Zoom), labels, values);
    }

    private Expression? PropertyFunction(string type, string property, double @base, List<JsonValue> inputs, List<JsonValue> outputs, JsonValue json, string path, bool expectColor)
    {
        int kind = type switch
        {
            "exponential" => LegacyFunctionExpression.Exponential,
            "interval" => LegacyFunctionExpression.Stepped,
            _ => LegacyFunctionExpression.Categorical,
        };
        ExprValue[] labels = new ExprValue[inputs.Count];
        Expression[] values = new Expression[inputs.Count];
        for (int i = 0; i < inputs.Count; i++)
        {
            labels[i] = ToValue(inputs[i]);
            if (kind != LegacyFunctionExpression.Categorical && labels[i].Kind != ValueKind.Number)
                return Fail(path, "An exponential or interval function's stops must be numbers.");
            Expression? output = ParseLiteralOutput(outputs[i], path, expectColor);
            if (output is null)
                return null;
            values[i] = output;
        }

        Expression? fallback = json.Get("default") is { } d ? ParseLiteralOutput(d, path, expectColor) : null;
        return new LegacyFunctionExpression(kind, property, labels, values, @base, fallback, expectColor);
    }

    /// <summary>A function's stop output: a literal value of the property's type (function/index.ts: "must be literal values").</summary>
    private Expression? ParseLiteralOutput(JsonValue json, string path, bool expectColor)
    {
        if (expectColor && json.Kind == JsonKind.String)
            return Parse(json, path, true);
        return new LiteralExpression(ToValue(json));
    }

    private Expression? Fail(string path, string message)
    {
        diagnostics.Add(new StyleDiagnostic(path, message));
        return null;
    }

    private Expression? Unsupported(string path, string what)
    {
        diagnostics.Add(new StyleDiagnostic(path, what + " is not supported by this map."));
        return null;
    }
}

/// <summary>
/// The deprecated filters <c>==</c>, <c>!=</c>, <c>&lt;</c>, <c>&lt;=</c>, <c>&gt;</c>, <c>&gt;=</c>, <c>in</c>,
/// <c>!in</c>, <c>has</c>, <c>!has</c> on a property named by its key, <c>$type</c> or <c>$id</c>. Comparisons are
/// strictly typed: a missing property or one of another type than the value is never equal, less or greater
/// (compound_expression.ts filter-==, filter-&lt; …: <c>typeof a === typeof b &amp;&amp; a &lt; b</c>), and so
/// <c>!=</c> and <c>!in</c> hold for it.
/// </summary>
internal sealed class LegacyFilterExpression : Expression
{
    private readonly string _op;
    private readonly string _key;
    private readonly ExprValue[] _values;

    public LegacyFilterExpression(string op, string key, ExprValue[] values)
    {
        _op = op;
        _key = key;
        _values = values;
        Dependencies = Dependencies.Feature;
    }

    public override ExprValue Evaluate(EvaluationContext context)
    {
        FeatureAccessor? feature = context.Feature;
        if (feature is null)
            return ExprValue.False;
        bool present;
        ExprValue actual;
        if (_key == "$type")
        {
            present = true;
            actual = feature.GeometryType switch
            {
                GeometryType.Point => ExprValue.FromString("Point"),
                GeometryType.LineString => ExprValue.FromString("LineString"),
                GeometryType.Polygon => ExprValue.FromString("Polygon"),
                _ => ExprValue.FromString("Unknown"),
            };
        }
        else if (_key == "$id")
        {
            actual = feature.Id;
            present = !actual.IsNull;
        }
        else
        {
            present = feature.TryGetProperty(_key, out FeatureValue v);
            actual = ExprValue.FromFeature(v);
        }

        switch (_op)
        {
            case "has":
                return ExprValue.FromBoolean(_key == "$type" || present);
            case "!has":
                return ExprValue.FromBoolean(_key != "$type" && !present);
            case "in":
            case "!in":
            {
                bool found = false;
                if (present)
                {
                    foreach (ExprValue value in _values)
                        found |= value.StrictEquals(actual);
                }

                return ExprValue.FromBoolean(found == (_op == "in"));
            }

            default:
            {
                ExprValue expected = _values[0];
                // A null value matches a property that is present and null (feature_filter/convert.ts: "missing
                // property != null for legacy filters"); tiles have no null values, so this is never true for them.
                bool equal = present && actual.StrictEquals(expected);
                if (_op == "==")
                    return ExprValue.FromBoolean(equal);
                if (_op == "!=")
                    return ExprValue.FromBoolean(!equal);
                if (!present || actual.Kind != expected.Kind || actual.Kind is not (ValueKind.Number or ValueKind.String or ValueKind.Boolean))
                    return ExprValue.False;
                int order = actual.Kind == ValueKind.String
                    ? string.CompareOrdinal(actual.String, expected.String)
                    : actual.Number.CompareTo(expected.Number);
                return ExprValue.FromBoolean(_op switch
                {
                    "<" => order < 0,
                    "<=" => order <= 0,
                    ">" => order > 0,
                    _ => order >= 0,
                });
            }
        }
    }
}

/// <summary>
/// A deprecated property function on a feature property (function/index.ts): <c>categorical</c> (the stop equal to the
/// input, of the same type), <c>interval</c> (the stop at or below), <c>exponential</c> (between stops, by
/// <c>base</c>), <c>identity</c> (the input itself). A missing input, a non-numeric one for interval and exponential, or
/// no matching stop gives <c>default</c>, or the property's default when there is none (an error value here).
/// </summary>
internal sealed class LegacyFunctionExpression : Expression
{
    public const int Categorical = 0, Stepped = 1, Exponential = 2, Identity = 3;

    private readonly int _kind;
    private readonly string _property;
    private readonly ExprValue[] _labels;
    private readonly double[] _numbers;
    private readonly Expression[] _outputs;
    private readonly double _base;
    private readonly Expression? _default;
    private readonly bool _color;

    public LegacyFunctionExpression(int kind, string property, ExprValue[] labels, Expression[] outputs, double @base, Expression? fallback, bool color)
    {
        _kind = kind;
        _property = property;
        _labels = labels;
        _outputs = outputs;
        _base = @base;
        _default = fallback;
        _color = color;
        _numbers = new double[labels.Length];
        for (int i = 0; i < labels.Length; i++)
            _numbers[i] = labels[i].Number;
        Dependencies = Dependencies.Feature;
    }

    public override ExprValue Evaluate(EvaluationContext context)
    {
        if (context.Feature is not { } feature || !feature.TryGetProperty(_property, out FeatureValue v))
            return Fallback(context);
        ExprValue input = ExprValue.FromFeature(v);
        switch (_kind)
        {
            case Identity:
                if (_color)
                    return input.Kind == ValueKind.String && CssColor.TryParse(input.String, out Color c) ? ExprValue.FromColor(c) : Fallback(context);
                return input;
            case Categorical:
                for (int i = 0; i < _labels.Length; i++)
                {
                    if (_labels[i].StrictEquals(input))
                        return _outputs[i].Evaluate(context);
                }

                return Fallback(context);
            default:
            {
                if (input.Kind != ValueKind.Number)
                    return Fallback(context);
                double x = input.Number;
                int n = _numbers.Length;
                if (n == 1 || x <= _numbers[0])
                    return _outputs[0].Evaluate(context);
                if (x >= _numbers[n - 1])
                    return _outputs[n - 1].Evaluate(context);
                int index = CurveExpression.FindStopLessThanOrEqualTo(_numbers, x);
                if (_kind == Stepped)
                    return _outputs[index].Evaluate(context);
                double t = Interpolation.ExponentialFactor(x, _base, _numbers[index], _numbers[index + 1]);
                return CurveExpression.Mix(_outputs[index].Evaluate(context), _outputs[index + 1].Evaluate(context), t);
            }
        }
    }

    private ExprValue Fallback(EvaluationContext context) => _default?.Evaluate(context) ?? ExprValue.Error;
}
