using System.Numerics;
using System.Text;
using Fuju.Lottie.Geometry;
using Fuju.Lottie.Model;
using Fuju.Lottie.Parsing;
using Fuju.Lottie.Rendering;

namespace Fuju.Lottie.Tests;

/// <summary>Builds small animations as JSON, evaluates them, and reads what came out.</summary>
internal static class Fixtures
{
    public const float Tolerance = 1e-3f;

    /// <summary>An animation of 100 × 100 at 30 fps, frames 0 to 60, with the layers given.</summary>
    public static string AnimationJson(string layers, string extra = "") =>
        """{"v":"5.7.4","nm":"Test","fr":30,"ip":0,"op":60,"w":100,"h":100,"layers":[""" + layers + "]" + extra + "}";

    /// <summary>A shape layer, shown from frame 0 to 60.</summary>
    public static string ShapeLayer(string shapes, string transform = "{}", string extra = "", int index = 1) =>
        $$"""{"ty":4,"nm":"Shapes {{index}}","ind":{{index}},"ip":0,"op":60,"st":0,"ks":{{transform}},"shapes":[{{shapes}}]""" + extra + "}";

    public static string Rect(float x, float y, float w, float h, float roundness = 0) =>
        """{"ty":"rc","p":{"a":0,"k":[""" + N(x) + "," + N(y) + """]},"s":{"a":0,"k":[""" + N(w) + "," + N(h) + """]},"r":{"a":0,"k":""" + N(roundness) + "}}";

    public static string Fill(float r, float g, float b, float opacity = 100) =>
        """{"ty":"fl","c":{"a":0,"k":[""" + N(r) + "," + N(g) + "," + N(b) + """,1]},"o":{"a":0,"k":""" + N(opacity) + """},"r":1}""";

    public static string Group(string items, string transform = """{"ty":"tr"}""") => $$"""{"ty":"gr","it":[{{items}},{{transform}}]}""";

    /// <summary>A closed path through the points, without tangents.</summary>
    public static string Polygon(params float[] xy)
    {
        var v = new StringBuilder();
        var t = new StringBuilder();
        for (int i = 0; i < xy.Length; i += 2)
        {
            if (i > 0)
            {
                v.Append(',');
                t.Append(',');
            }

            v.Append('[').Append(N(xy[i])).Append(',').Append(N(xy[i + 1])).Append(']');
            t.Append("[0,0]");
        }

        return """{"ty":"sh","ks":{"a":0,"k":{"c":true,"v":[""" + v + """],"i":[""" + t + """],"o":[""" + t + "]}}}";
    }

    public static string N(double value) => value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

    public static CompositionModel Parse(string json) => LottieParser.Parse(Encoding.UTF8.GetBytes(json));

    public static DisplayList Evaluate(string json, double frame)
    {
        var evaluator = new LottieEvaluator(Parse(json));
        var list = new DisplayList();
        evaluator.Evaluate(frame, list, Matrix3x2.Identity);
        return list;
    }

    public static List<DisplayCommand> Commands(DisplayList list, params DisplayOp[] ops)
    {
        List<DisplayCommand> result = [];
        foreach (DisplayCommand command in list.Commands)
        {
            if (ops.Length == 0 || Array.IndexOf(ops, command.Op) >= 0)
                result.Add(command);
        }

        return result;
    }

    public static string Ops(DisplayList list)
    {
        var text = new StringBuilder();
        foreach (DisplayCommand command in list.Commands)
            text.Append(text.Length > 0 ? " " : "").Append(command.Op);
        return text.ToString();
    }

    /// <summary>A path's contours, each as its points: the start, then three per segment.</summary>
    public static List<Vector2[]> Contours(DisplayList list, int path)
    {
        DisplayPath p = list.Paths[path];
        List<Vector2[]> result = [];
        for (int c = p.ContourStart; c < p.ContourStart + p.ContourCount; c++)
        {
            DisplayContour contour = list.Contours[c];
            result.Add(list.Points.Slice(contour.PointStart, 1 + (3 * contour.SegmentCount)).ToArray());
        }

        return result;
    }

    /// <summary>The vertices of a path's contour (the start, then every segment's end).</summary>
    public static Vector2[] Vertices(DisplayList list, int path, int contour = 0)
    {
        Vector2[] points = Contours(list, path)[contour];
        List<Vector2> vertices = [points[0]];
        for (int i = 3; i < points.Length; i += 3)
            vertices.Add(points[i]);
        return [.. vertices];
    }

    public static void AreNear(Vector2 expected, Vector2 actual, float tolerance = Tolerance, string? message = null)
    {
        Assert.IsTrue(Vector2.Distance(expected, actual) <= tolerance, $"Expected {expected}, got {actual}. {message}");
    }

    public static void AreNear(float expected, float actual, float tolerance = Tolerance, string? message = null)
    {
        Assert.IsTrue(MathF.Abs(expected - actual) <= tolerance, $"Expected {expected}, got {actual}. {message}");
    }

    /// <summary>A buffer with one contour through the points, without tangents.</summary>
    public static PathBuffer Buffer(bool closed, params float[] xy)
    {
        var path = new PathBuffer();
        path.BeginContour();
        for (int i = 0; i < xy.Length; i += 2)
            path.Add(new Vector2(xy[i], xy[i + 1]));
        path.EndContour(closed);
        return path;
    }

    public static Vertex[] VerticesOf(PathBuffer path, int contour)
    {
        Contour c = path.Contour(contour);
        var result = new Vertex[c.Count];
        for (int i = 0; i < c.Count; i++)
            result[i] = path.Vertex(c.Start + i);
        return result;
    }

    /// <summary>The signed area of a buffer's contours from their vertices (straight segments), positive clockwise on screen.</summary>
    public static float Area(PathBuffer path, int first, int count)
    {
        double area = 0;
        for (int k = first; k < first + count; k++)
        {
            Vertex[] v = VerticesOf(path, k);
            for (int i = 0; i < v.Length; i++)
            {
                Vector2 a = v[i].Point, b = v[(i + 1) % v.Length].Point;
                area += ((double)a.X * b.Y) - ((double)b.X * a.Y);
            }
        }

        return (float)(area / 2);
    }

    /// <summary>The bounds of a buffer's contours' points, control points included.</summary>
    public static (Vector2 Min, Vector2 Max) Bounds(PathBuffer path, int first, int count)
    {
        Vector2 min = new(float.MaxValue), max = new(float.MinValue);
        for (int k = first; k < first + count; k++)
        {
            foreach (Vertex v in VerticesOf(path, k))
            {
                min = Vector2.Min(min, Vector2.Min(v.Point, Vector2.Min(v.In, v.Out)));
                max = Vector2.Max(max, Vector2.Max(v.Point, Vector2.Max(v.In, v.Out)));
            }
        }

        return (min, max);
    }
}
