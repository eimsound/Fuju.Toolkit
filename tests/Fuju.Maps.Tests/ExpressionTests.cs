using System.Text;
using Fuju.Maps;

namespace Fuju.Maps.Tests;

// Expected values come from maplibre-style-spec v27.4.0: the formulae of src/expression/definitions/interpolate.ts
// (exponentialInterpolation), src/util/interpolate.ts, src/expression/stops.ts, and the operator definitions.
[TestClass]
public sealed class ExpressionTests
{
    private static readonly Dictionary<string, FeatureValue> Props = new()
    {
        ["name"] = FeatureValue.FromString("Alpha"),
        ["class"] = FeatureValue.FromString("sea"),
        ["rank"] = FeatureValue.FromNumber(2),
        ["rankText"] = FeatureValue.FromString("2"),
        ["capital"] = FeatureValue.FromBoolean(true),
    };

    internal static Expression Parse(string json, List<StyleDiagnostic>? diagnostics = null, bool color = false)
    {
        diagnostics ??= [];
        Expression? e = new ExpressionParser(diagnostics).Parse(JsonValue.Parse(Encoding.UTF8.GetBytes(json)), "e", color);
        Assert.IsNotNull(e, string.Join("; ", diagnostics));
        return e;
    }

    internal static ExprValue Eval(string json, double zoom = 0, GeometryType type = GeometryType.Point, bool color = false) =>
        Parse(json, color: color).Evaluate(new EvaluationContext { Zoom = zoom, Feature = new DictionaryFeature(type, Props, 7) });

    private static bool Filter(string json, GeometryType type = GeometryType.Point)
    {
        List<StyleDiagnostic> diagnostics = [];
        Expression? e = new ExpressionParser(diagnostics).ParseFilter(JsonValue.Parse(Encoding.UTF8.GetBytes(json)), "filter");
        Assert.IsNotNull(e, string.Join("; ", diagnostics));
        ExprValue v = e.Evaluate(new EvaluationContext { Zoom = 10, Feature = new DictionaryFeature(type, Props, 7) });
        return v.Kind == ValueKind.Boolean && v.Boolean;
    }

    private static ExprValue Property(string json, double zoom, bool color = false, bool interpolatable = true, bool tokens = false)
    {
        List<StyleDiagnostic> diagnostics = [];
        Expression? e = new ExpressionParser(diagnostics).ParseProperty(JsonValue.Parse(Encoding.UTF8.GetBytes(json)), "p", color, interpolatable, tokens);
        Assert.IsNotNull(e, string.Join("; ", diagnostics));
        return e.Evaluate(new EvaluationContext { Zoom = zoom, Feature = new DictionaryFeature(GeometryType.Point, Props, 7) });
    }

    [TestMethod]
    public void GetHasAndContext()
    {
        Assert.AreEqual("Alpha", Eval("""["get", "name"]""").String);
        Assert.AreEqual(ValueKind.Null, Eval("""["get", "missing"]""").Kind);
        Assert.IsTrue(Eval("""["has", "rank"]""").Boolean);
        Assert.IsFalse(Eval("""["has", "missing"]""").Boolean);
        Assert.AreEqual(12.5, Eval("""["zoom"]""", 12.5).Number);
        Assert.AreEqual("LineString", Eval("""["geometry-type"]""", type: GeometryType.LineString).String);
        Assert.AreEqual(7, Eval("""["id"]""").Number);
    }

    [TestMethod]
    public void StepFollowsStops()
    {
        Expression step = Parse("""["step", ["zoom"], "a", 5, "b", 10, "c"]""");
        string At(double zoom) => step.Evaluate(new EvaluationContext { Zoom = zoom }).String;
        Assert.AreEqual("a", At(4));
        Assert.AreEqual("b", At(5));
        Assert.AreEqual("b", At(9.99));
        Assert.AreEqual("c", At(10));
        Assert.AreEqual("c", At(30));
    }

    [TestMethod]
    public void InterpolateLinearExponentialAndBezier()
    {
        static double At(Expression curve, double zoom) => curve.Evaluate(new EvaluationContext { Zoom = zoom }).Number;

        Expression linear = Parse("""["interpolate", ["linear"], ["zoom"], 10, 1, 20, 11]""");
        Assert.AreEqual(1, At(linear, 5));
        Assert.AreEqual(6, At(linear, 15), 1e-12);
        Assert.AreEqual(11, At(linear, 25));

        // At the midpoint the exponential factor is (2^5 − 1) / (2^10 − 1), or 1/33.
        Assert.AreEqual(100.0 / 33, Eval("""["interpolate", ["exponential", 2], ["zoom"], 0, 0, 10, 100]""", 5).Number, 1e-9);

        Assert.AreEqual(3.0, Eval("""["interpolate", ["cubic-bezier", 0, 0, 1, 1], ["zoom"], 0, 0, 10, 10]""", 3).Number, 1e-6);
        Expression eased = Parse("""["interpolate", ["cubic-bezier", 0.42, 0, 0.58, 1], ["zoom"], 0, 0, 10, 10]""");
        Assert.AreEqual(5.0, At(eased, 5), 1e-6);
        Assert.AreEqual(1.5625, At(eased, 2.74375), 1e-4, "At parameter 1/4 the curve passes through (0.274375, 0.15625).");
    }

    [TestMethod]
    public void InterpolatesColoursInRgb()
    {
        // MapLibre interpolates straight channels, including alpha.
        ExprValue v = Eval("""["interpolate", ["linear"], ["zoom"], 0, "rgba(255,0,0,0.5)", 10, "#00ff00"]""", 2.5, color: true);
        Assert.AreEqual(ValueKind.Color, v.Kind);
        Assert.AreEqual(new Color(0.75f, 0.25f, 0, 0.625f), v.Color);
    }

    [TestMethod]
    public void MatchCaseAndCoalesce()
    {
        const string match = """["match", ["get", "class"], ["ocean", "sea"], 1, "lake", 2, 0]""";
        Assert.AreEqual(1, Eval(match).Number);
        Assert.AreEqual(0, Eval("""["match", ["get", "name"], ["ocean", "sea"], 1, 0]""").Number);

        // match.ts: an input of another type than the labels takes the fallback.
        Assert.AreEqual(9, Eval("""["match", ["get", "rankText"], [2], 1, 9]""").Number);
        Assert.AreEqual(1, Eval("""["match", ["get", "rank"], [2], 1, 9]""").Number);

        Assert.AreEqual("big", Eval("""["case", [">", ["get", "rank"], 1], "big", "small"]""").String);
        Assert.AreEqual("small", Eval("""["case", ["<", ["get", "rank"], 1], "big", "small"]""").String);
        Assert.AreEqual("Alpha", Eval("""["coalesce", ["get", "missing"], ["get", "name"]]""").String);
    }

    [TestMethod]
    public void Conversions()
    {
        // coercion.ts: to-number of null is 0, a string that is not a number falls through to the next argument.
        Assert.AreEqual(0, Eval("""["to-number", null]""").Number);
        Assert.AreEqual(5, Eval("""["to-number", "abc", 5]""").Number);
        Assert.AreEqual(12, Eval("""["to-number", "12"]""").Number);
        Assert.AreEqual(ValueKind.Error, Eval("""["to-number", "abc"]""").Kind);
        Assert.AreEqual("2", Eval("""["to-string", ["get", "rank"]]""").String);
        Assert.AreEqual("true", Eval("""["to-string", true]""").String);
        Assert.AreEqual("", Eval("""["to-string", null]""").String);
        Assert.AreEqual("rgba(255,0,0,1)", Eval("""["to-string", ["rgba", 255, 0, 0, 1]]""").String);
        Assert.AreEqual("a1true", Eval("""["concat", "a", 1, true]""").String);
        Assert.IsFalse(Eval("""["to-boolean", ""]""").Boolean);
        Assert.IsTrue(Eval("""["to-boolean", "x"]""").Boolean);
    }

    [TestMethod]
    public void ComparisonsAndLogic()
    {
        Assert.IsFalse(Eval("""["==", 1, "1"]""").Boolean); // Strict.
        Assert.IsTrue(Eval("""["<", "a", "b"]""").Boolean);
        Assert.AreEqual(ValueKind.Error, Eval("""["<", ["get", "rank"], ["get", "name"]]""").Kind);
        Assert.IsTrue(Eval("""["all", ["has", "name"], ["!", ["has", "missing"]]]""").Boolean);
        Assert.IsTrue(Eval("""["any", false, ["==", ["get", "class"], "sea"]]""").Boolean);
        Assert.IsTrue(Eval("""["in", "lph", ["get", "name"]]""").Boolean);
        Assert.AreEqual(3, Eval("""["round", 2.5]""").Number);
        Assert.AreEqual(-3, Eval("""["round", -2.5]""").Number); // Away from zero.
        Assert.AreEqual(7, Eval("""["+", 1, ["*", 2, 3]]""").Number);
    }

    [TestMethod]
    public void LegacyFilters()
    {
        Assert.IsTrue(Filter("""["==", "class", "sea"]"""));
        Assert.IsTrue(Filter("""["in", "class", "lake", "sea"]"""));
        Assert.IsTrue(Filter("""["!in", "class", "lake"]"""));
        Assert.IsTrue(Filter("""["!has", "missing"]"""));
        Assert.IsTrue(Filter("""["==", "$type", "Polygon"]""", GeometryType.Polygon));
        Assert.IsFalse(Filter("""["==", "$type", "Polygon"]""", GeometryType.Point));
        Assert.IsTrue(Filter("""["all", [">=", "rank", 2], ["<", "rank", 3]]"""));

        // feature_filter: legacy comparisons are strictly typed, so a string never compares with a number.
        Assert.IsFalse(Filter("""["<", "rankText", 3]"""));
        Assert.IsFalse(Filter("""["==", "rank", "2"]"""));
        Assert.IsTrue(Filter("""["none", ["==", "class", "lake"]]"""));

        // An expression filter is told apart from a legacy one.
        Assert.IsTrue(Filter("""["==", ["get", "class"], "sea"]"""));
    }

    [TestMethod]
    public void LegacyFunctions()
    {
        // function/index.ts: an interpolatable property's default type is exponential, base 1 being linear.
        Assert.AreEqual(6, Property("""{"stops": [[0, 1], [10, 11]]}""", 5).Number, 1e-9);
        Assert.AreEqual(1, Property("""{"stops": [[0, 1], [10, 11]]}""", -3).Number);

        // A non-interpolatable property defaults to interval: the stop at or below.
        Assert.AreEqual("a", Property("""{"stops": [[0, "a"], [10, "b"]]}""", 9, interpolatable: false).String);

        Assert.AreEqual("two", Property("""{"property": "rank", "type": "categorical", "stops": [[1, "one"], [2, "two"]], "default": "z"}""", 0, interpolatable: false).String);
        Assert.AreEqual("z", Property("""{"property": "class", "type": "categorical", "stops": [[1, "one"]], "default": "z"}""", 0, interpolatable: false).String);
        Assert.AreEqual("high", Property("""{"property": "rank", "type": "interval", "stops": [[0, "low"], [2, "high"]]}""", 0, interpolatable: false).String);
        Assert.AreEqual("sea", Property("""{"property": "class", "type": "identity"}""", 0, interpolatable: false).String);

        // A composite function interpolates over the zoom stops of { zoom, value } inputs.
        const string composite = """{"property": "rank", "stops": [[{"zoom": 0, "value": 2}, 0], [{"zoom": 10, "value": 2}, 10]]}""";
        Assert.AreEqual(5, Property(composite, 5).Number, 1e-9);
    }

    [TestMethod]
    public void TokensAndColours()
    {
        Assert.AreEqual("Alpha (2)", Property("\"{name} ({rank})\"", 0, interpolatable: false, tokens: true).String);
        ExprValue red = Property("\"#f00\"", 0, color: true);
        Assert.AreEqual(new Color(1, 0, 0, 1), red.Color);
        ExprValue green = Property("\"hsl(120, 100%, 50%)\"", 0, color: true);
        Assert.AreEqual(1f, green.Color.G, 1e-6f);
        Assert.AreEqual(0f, green.Color.R, 1e-6f);
        ExprValue blue = Property("\"rgba(0, 0, 255, 0.5)\"", 0, color: true);
        Assert.AreEqual(0.5f, blue.Color.A, 1e-6f);
    }

    [TestMethod]
    public void UnsupportedIsRecordedNotThrown()
    {
        List<StyleDiagnostic> diagnostics = [];
        Expression? e = new ExpressionParser(diagnostics).Parse(JsonValue.Parse("""["within", {"type": "Polygon"}]"""u8), "e");
        Assert.IsNull(e);
        Assert.IsTrue(diagnostics.Count > 0);
    }
}
