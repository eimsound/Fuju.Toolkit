namespace Fuju.Lottie.Geometry;

/// <summary>
/// The boolean operations of merge paths (add, subtract, intersect, exclude) on the operands' outlines flattened to
/// within a tolerance the caller derives from the size the result is shown at, so that the result is drawn as exactly as
/// the curves would be. Each operand is filled by the non-zero rule; the operands combine in order, as Skottie folds them
/// (subtract: the first less the others).
/// </summary>
/// <remarks>
/// Every edge is cut where it meets another, coincident pieces are kept once, and a piece is kept where the result is
/// inside on one side and outside on the other, turned so that the inside is on its left; the kept pieces are then
/// linked into closed contours. The work is quadratic in the number of edges, which merge paths keeps small. The
/// scratch arrays grow and are kept, so a warm instance allocates nothing.
/// </remarks>
internal sealed class PolygonBoolean
{
    private Vector2[] _a = new Vector2[256];
    private Vector2[] _b = new Vector2[256];
    private int[] _operand = new int[256];
    private int _edgeCount;
    private int _operandCount;

    private int[] _splitEdge = new int[256];
    private float[] _splitT = new float[256];
    private int _splitCount;

    private Vector2[] _pa = new Vector2[256];
    private Vector2[] _pb = new Vector2[256];
    private bool[] _used = new bool[256];
    private int _pieceCount;
    private int[] _bucket = new int[257];
    private int[] _order = new int[256];

    private Vector2 _contourStart;
    private float _epsilon;

    /// <summary>Starts a new operation whose edges are flattened to within <paramref name="tolerance"/>.</summary>
    public void Begin(float tolerance)
    {
        _edgeCount = 0;
        _operandCount = 0;
        Tolerance = MathF.Max(tolerance, 1e-4f);
        _epsilon = Tolerance * 1e-3f;
    }

    public float Tolerance { get; private set; }

    /// <summary>Starts the next operand: the contours added until the next call make it up.</summary>
    public void BeginOperand() => _operandCount++;

    /// <summary>Adds a contour of the buffer to the current operand, mapped through <paramref name="transform"/>, closed whatever it is.</summary>
    public void AddContour(PathBuffer path, int index, in Matrix3x2 transform)
    {
        Contour c = path.Contour(index);
        if (c.Count < 2)
            return;
        int segments = c.Closed ? c.Count : c.Count - 1;
        Vector2 first = Vector2.Transform(path.Vertex(c.Start).Point, transform);
        Vector2 previous = first;
        for (int i = 0; i < segments; i++)
        {
            Cubic s = path.Segment(c, i).Transformed(transform);
            if (s.IsLine)
            {
                AddEdge(previous, s.P3);
                previous = s.P3;
                continue;
            }

            float deviation = MathF.Max((s.P0 - (2 * s.P1) + s.P2).Length(), (s.P1 - (2 * s.P2) + s.P3).Length());
            int n = Math.Clamp((int)MathF.Ceiling(MathF.Sqrt(0.75f * deviation / Tolerance)), 1, 256);
            for (int k = 1; k <= n; k++)
            {
                Vector2 point = k == n ? s.P3 : s.Point(k / (float)n);
                AddEdge(previous, point);
                previous = point;
            }
        }

        AddEdge(previous, first);
    }

    private void AddEdge(Vector2 a, Vector2 b)
    {
        if (a == b)
            return;
        if (_edgeCount == _a.Length)
        {
            Array.Resize(ref _a, _a.Length * 2);
            Array.Resize(ref _b, _b.Length * 2);
            Array.Resize(ref _operand, _operand.Length * 2);
        }

        _a[_edgeCount] = a;
        _b[_edgeCount] = b;
        _operand[_edgeCount] = _operandCount - 1;
        _edgeCount++;
    }

    /// <summary>Combines the operands by <paramref name="mode"/> and writes the outline as straight-edged contours.</summary>
    public void Compute(Model.MergeMode mode, PathBuffer output)
    {
        if (_operandCount == 0 || _edgeCount == 0)
            return;
        SplitEdges();
        ClassifyPieces(mode);
        LinkPieces(output);
    }

    // ---- Cutting the edges where they meet ----

    private void SplitEdges()
    {
        _splitCount = 0;
        for (int i = 0; i < _edgeCount; i++)
        {
            Vector2 a0 = _a[i], a1 = _b[i];
            float minX = MathF.Min(a0.X, a1.X) - _epsilon, maxX = MathF.Max(a0.X, a1.X) + _epsilon;
            float minY = MathF.Min(a0.Y, a1.Y) - _epsilon, maxY = MathF.Max(a0.Y, a1.Y) + _epsilon;
            for (int j = i + 1; j < _edgeCount; j++)
            {
                Vector2 b0 = _a[j], b1 = _b[j];
                if (MathF.Max(b0.X, b1.X) < minX || MathF.Min(b0.X, b1.X) > maxX || MathF.Max(b0.Y, b1.Y) < minY || MathF.Min(b0.Y, b1.Y) > maxY)
                    continue;
                Intersect(i, j);
            }
        }
    }

    private void Intersect(int i, int j)
    {
        Vector2 p = _a[i], r = _b[i] - _a[i];
        Vector2 q = _a[j], s = _b[j] - _a[j];
        float denominator = Cross(r, s);
        float rr = r.LengthSquared(), ss = s.LengthSquared();
        if (MathF.Abs(denominator) > 1e-9f * MathF.Sqrt(rr * ss))
        {
            float t = Cross(q - p, s) / denominator;
            float u = Cross(q - p, r) / denominator;
            float te = _epsilon / MathF.Sqrt(rr), ue = _epsilon / MathF.Sqrt(ss);
            if (t < -te || t > 1 + te || u < -ue || u > 1 + ue)
                return;
            AddSplit(i, t, te);
            AddSplit(j, u, ue);
            return;
        }

        // Parallel: if they lie on one line, each is cut where the other ends.
        if (MathF.Abs(Cross(q - p, r)) > _epsilon * MathF.Sqrt(rr))
            return;
        AddSplit(i, Vector2.Dot(q - p, r) / rr, _epsilon / MathF.Sqrt(rr));
        AddSplit(i, Vector2.Dot(_b[j] - p, r) / rr, _epsilon / MathF.Sqrt(rr));
        AddSplit(j, Vector2.Dot(p - q, s) / ss, _epsilon / MathF.Sqrt(ss));
        AddSplit(j, Vector2.Dot(_b[i] - q, s) / ss, _epsilon / MathF.Sqrt(ss));
    }

    private void AddSplit(int edge, float t, float margin)
    {
        if (t <= margin || t >= 1 - margin)
            return;
        if (_splitCount == _splitEdge.Length)
        {
            Array.Resize(ref _splitEdge, _splitEdge.Length * 2);
            Array.Resize(ref _splitT, _splitT.Length * 2);
        }

        _splitEdge[_splitCount] = edge;
        _splitT[_splitCount] = t;
        _splitCount++;
    }

    private static float Cross(Vector2 a, Vector2 b) => (a.X * b.Y) - (a.Y * b.X);

    // ---- Keeping the pieces on the result's outline ----

    private void ClassifyPieces(Model.MergeMode mode)
    {
        // Group the cuts by edge (a counting sort), then each edge's cuts in order.
        if (_bucket.Length < _edgeCount + 1)
            Array.Resize(ref _bucket, (_edgeCount + 1) * 2);
        if (_order.Length < _splitCount)
            Array.Resize(ref _order, _splitCount * 2);
        Array.Clear(_bucket, 0, _edgeCount + 1);
        for (int k = 0; k < _splitCount; k++)
            _bucket[_splitEdge[k] + 1]++;
        for (int e = 0; e < _edgeCount; e++)
            _bucket[e + 1] += _bucket[e];
        for (int k = 0; k < _splitCount; k++)
            _order[_bucket[_splitEdge[k]]++] = k;
        for (int e = _edgeCount; e > 0; e--)
            _bucket[e] = _bucket[e - 1];
        _bucket[0] = 0;

        _pieceCount = 0;
        for (int e = 0; e < _edgeCount; e++)
        {
            int from = _bucket[e], to = _bucket[e + 1];
            for (int x = from + 1; x < to; x++)
            {
                int key = _order[x];
                int y = x - 1;
                while (y >= from && _splitT[_order[y]] > _splitT[key])
                {
                    _order[y + 1] = _order[y];
                    y--;
                }

                _order[y + 1] = key;
            }

            Vector2 previous = _a[e];
            for (int x = from; x <= to; x++)
            {
                Vector2 point = x < to ? Vector2.Lerp(_a[e], _b[e], _splitT[_order[x]]) : _b[e];
                if (Vector2.DistanceSquared(previous, point) > _epsilon * _epsilon)
                {
                    TryKeep(previous, point, mode);
                    previous = point;
                }
            }
        }
    }

    private void TryKeep(Vector2 p, Vector2 q, Model.MergeMode mode)
    {
        // A piece that coincides with one already seen (either way round) is the same piece of outline.
        float e2 = _epsilon * _epsilon * 4;
        for (int k = 0; k < _pieceCount; k++)
        {
            if ((Vector2.DistanceSquared(_pa[k], p) <= e2 && Vector2.DistanceSquared(_pb[k], q) <= e2)
                || (Vector2.DistanceSquared(_pa[k], q) <= e2 && Vector2.DistanceSquared(_pb[k], p) <= e2))
                return;
        }

        Vector2 mid = (p + q) / 2;
        Vector2 direction = Vector2.Normalize(q - p);
        Vector2 normal = new(-direction.Y, direction.X);
        float offset = MathF.Max(_epsilon * 10, Tolerance * 0.05f);
        offset = MathF.Min(offset, Vector2.Distance(p, q) * 0.25f);
        bool left = Inside(mid + (normal * offset), mode);
        bool right = Inside(mid - (normal * offset), mode);
        if (left == right)
        {
            // Not on the outline; remember it so that a coincident piece is not tested again.
            AddPiece(p, q, used: true);
            return;
        }

        if (left)
            AddPiece(p, q, used: false);
        else
            AddPiece(q, p, used: false);
    }

    private void AddPiece(Vector2 p, Vector2 q, bool used)
    {
        if (_pieceCount == _pa.Length)
        {
            Array.Resize(ref _pa, _pa.Length * 2);
            Array.Resize(ref _pb, _pb.Length * 2);
            Array.Resize(ref _used, _used.Length * 2);
        }

        _pa[_pieceCount] = p;
        _pb[_pieceCount] = q;
        _used[_pieceCount] = used;
        _pieceCount++;
    }

    /// <summary>Whether a point is inside the result: each operand by the non-zero rule, combined by the mode.</summary>
    private bool Inside(Vector2 point, Model.MergeMode mode)
    {
        bool result = false;
        for (int operand = 0; operand < _operandCount; operand++)
        {
            bool inside = Winding(point, operand) != 0;
            result = operand == 0
                ? inside
                : mode switch
                {
                    Model.MergeMode.Add => result || inside,
                    Model.MergeMode.Subtract => result && !inside,
                    Model.MergeMode.Intersect => result && inside,
                    _ => result ^ inside,
                };
        }

        return result;
    }

    private int Winding(Vector2 point, int operand)
    {
        int winding = 0;
        for (int e = 0; e < _edgeCount; e++)
        {
            if (_operand[e] != operand)
                continue;
            Vector2 a = _a[e], b = _b[e];
            if (a.Y <= point.Y)
            {
                if (b.Y > point.Y && Cross(b - a, point - a) > 0)
                    winding++;
            }
            else if (b.Y <= point.Y && Cross(b - a, point - a) < 0)
            {
                winding--;
            }
        }

        return winding;
    }

    // ---- Linking the kept pieces into contours ----

    private void LinkPieces(PathBuffer output)
    {
        float link = _epsilon * _epsilon * 16;
        for (int start = 0; start < _pieceCount; start++)
        {
            if (_used[start])
                continue;
            _used[start] = true;
            output.BeginContour();
            output.Add(_pa[start]);
            _contourStart = _pa[start];
            Vector2 at = _pb[start];
            while (true)
            {
                if (Vector2.DistanceSquared(at, _contourStart) <= link)
                    break;
                output.Add(at);
                int next = -1;
                float best = float.MaxValue;
                for (int k = 0; k < _pieceCount; k++)
                {
                    if (_used[k])
                        continue;
                    float d = Vector2.DistanceSquared(_pa[k], at);
                    if (d < best)
                    {
                        best = d;
                        next = k;
                    }

                    if (d == 0)
                        break;
                }

                if (next < 0 || best > link)
                    break; // Not closed within the tolerance: closed as it stands.
                _used[next] = true;
                at = _pb[next];
            }

            output.EndContour(true);
        }
    }
}
