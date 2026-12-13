namespace Fuju.Lottie.Geometry;

/// <summary>A vertex of a Bézier contour in Lottie's form: the point, and its in and out control points, all absolute.</summary>
internal struct Vertex
{
    public Vector2 Point;
    public Vector2 In;
    public Vector2 Out;

    public Vertex(Vector2 point, Vector2 @in, Vector2 @out)
    {
        Point = point;
        In = @in;
        Out = @out;
    }

    /// <summary>A corner without tangents.</summary>
    public Vertex(Vector2 point)
    {
        Point = point;
        In = point;
        Out = point;
    }
}

/// <summary>A contour: <see cref="Count"/> vertices from <see cref="Start"/>; segment <c>i</c> runs from vertex <c>i</c> to <c>i + 1</c>, and a closed contour has one more, from the last back to the first.</summary>
internal struct Contour
{
    public int Start;
    public int Count;
    public bool Closed;

    /// <summary>How many segments it has.</summary>
    public readonly int SegmentCount => Closed ? Count : Math.Max(0, Count - 1);
}

/// <summary>
/// Contours of cubic Béziers that grow as shapes and modifiers write them and are cleared, not freed, between frames, so
/// that a frame evaluated with buffers that have grown allocates nothing. Contours refer to their vertices by index, so
/// writing more never invalidates what was written.
/// </summary>
internal sealed class PathBuffer
{
    private Vertex[] _vertices = new Vertex[256];
    private Contour[] _contours = new Contour[32];
    private int _vertexCount;
    private int _contourCount;
    private int _open = -1;

    public int VertexCount => _vertexCount;

    public int ContourCount => _contourCount;

    public void Clear()
    {
        _vertexCount = 0;
        _contourCount = 0;
        _open = -1;
    }

    public ref Contour Contour(int index) => ref _contours[index];

    public ref Vertex Vertex(int index) => ref _vertices[index];

    /// <summary>The vertex <paramref name="i"/> of a contour, wrapping around.</summary>
    public ref Vertex VertexOf(in Contour contour, int i) => ref _vertices[contour.Start + (((i % contour.Count) + contour.Count) % contour.Count)];

    /// <summary>Starts a contour; the vertices added until <see cref="EndContour"/> are its own. Returns its index.</summary>
    public int BeginContour()
    {
        if (_open >= 0)
            EndContour(false);
        if (_contourCount == _contours.Length)
            Array.Resize(ref _contours, _contours.Length * 2);
        _open = _contourCount;
        _contours[_contourCount++] = new Contour { Start = _vertexCount };
        return _open;
    }

    public void Add(in Vertex vertex)
    {
        if (_open < 0)
            BeginContour();
        if (_vertexCount == _vertices.Length)
            Array.Resize(ref _vertices, _vertices.Length * 2);
        _vertices[_vertexCount++] = vertex;
        _contours[_open].Count++;
    }

    public void Add(Vector2 point, Vector2 @in, Vector2 @out) => Add(new Vertex(point, @in, @out));

    /// <summary>Adds a corner without tangents.</summary>
    public void Add(Vector2 point) => Add(new Vertex(point));

    /// <summary>The number of vertices of the contour being written.</summary>
    public int OpenCount => _open >= 0 ? _contours[_open].Count : 0;

    /// <summary>The last vertex of the contour being written.</summary>
    public ref Vertex Last => ref _vertices[_vertexCount - 1];

    /// <summary>Ends the contour being written; an empty one is dropped.</summary>
    public void EndContour(bool closed)
    {
        if (_open < 0)
            return;
        if (_contours[_open].Count == 0)
            _contourCount--;
        else
            _contours[_open].Closed = closed;
        _open = -1;
    }

    /// <summary>Copies a contour (of this buffer) to a new one, its points mapped through <paramref name="transform"/>.</summary>
    public void CopyContour(int index, in Matrix3x2 transform)
    {
        Contour source = _contours[index];
        BeginContour();
        for (int i = 0; i < source.Count; i++)
        {
            Vertex v = _vertices[source.Start + i];
            Add(Vector2.Transform(v.Point, transform), Vector2.Transform(v.In, transform), Vector2.Transform(v.Out, transform));
        }

        EndContour(source.Closed);
    }

    /// <summary>Copies a contour (of this buffer) to a new one.</summary>
    public void CopyContour(int index)
    {
        Contour source = _contours[index];
        BeginContour();
        for (int i = 0; i < source.Count; i++)
            Add(_vertices[source.Start + i]);
        EndContour(source.Closed);
    }

    /// <summary>
    /// Reverses a contour in place: the same curve, drawn the other way round. A closed contour keeps its first vertex
    /// first; an open one starts at its old end.
    /// </summary>
    public void Reverse(int index)
    {
        Contour c = _contours[index];
        if (c.Closed)
            Array.Reverse(_vertices, c.Start + 1, Math.Max(0, c.Count - 1));
        else
            Array.Reverse(_vertices, c.Start, c.Count);
        for (int i = c.Start; i < c.Start + c.Count; i++)
            (_vertices[i].In, _vertices[i].Out) = (_vertices[i].Out, _vertices[i].In);
    }

    /// <summary>The segment <paramref name="i"/> of a contour as its four control points.</summary>
    public Cubic Segment(in Contour contour, int i)
    {
        ref Vertex a = ref _vertices[contour.Start + i];
        ref Vertex b = ref _vertices[contour.Start + ((i + 1) % contour.Count)];
        return new Cubic(a.Point, a.Out, b.In, b.Point);
    }
}
