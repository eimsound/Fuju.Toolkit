namespace Fuju.Maps;

/// <summary>A feature drawn by a layer of the map, as <see cref="MapNode.QueryFeatures"/> finds it.</summary>
public sealed class MapFeature
{
    private readonly VectorTileLayer _data;
    private readonly int _index;
    private Dictionary<string, FeatureValue>? _properties;

    internal MapFeature(string layerId, VectorTileLayer data, int index)
    {
        LayerId = layerId;
        _data = data;
        _index = index;
    }

    /// <summary>The id of the style layer that draws it.</summary>
    public string LayerId { get; }

    /// <summary>The name of the tile layer it comes from (the style layer's <c>source-layer</c>).</summary>
    public string SourceLayer => _data.Name;

    /// <summary>The feature's id in its tile, if it has one.</summary>
    public ulong? Id => _data.GetId(_index);

    /// <summary>What its geometry is.</summary>
    public GeometryType GeometryType => _data.GetGeometryType(_index);

    /// <summary>The feature's properties (its tags).</summary>
    public IReadOnlyDictionary<string, FeatureValue> Properties
    {
        get
        {
            if (_properties is null)
            {
                Dictionary<string, FeatureValue> properties = new(StringComparer.Ordinal);
                int count = _data.GetPropertyCount(_index);
                for (int i = 0; i < count; i++)
                {
                    _data.GetProperty(_index, i, out string key, out FeatureValue value);
                    properties[key] = value;
                }

                _properties = properties;
            }

            return _properties;
        }
    }

    /// <summary>The layer and the feature's id, as <c>roads #10</c>.</summary>
    public override string ToString() => LayerId + (Id is { } id ? " #" + id.ToString(System.Globalization.CultureInfo.InvariantCulture) : "");

    internal static void AddOnce(List<MapFeature> found, MapFeature feature)
    {
        foreach (MapFeature f in found)
        {
            if (f.LayerId == feature.LayerId && ReferenceEquals(f._data, feature._data) && f._index == feature._index)
                return;
        }

        found.Add(feature);
    }
}

/// <summary>Tests a point against the features of a bucket, in tile units.</summary>
internal static class FeatureHit
{
    /// <param name="bucket">The bucket.</param>
    /// <param name="x">The point's x in display-list units.</param>
    /// <param name="y">The point's y in display-list units.</param>
    /// <param name="radius">How near counts as on, in display-list units.</param>
    /// <param name="unitsPerPixel">Display-list units per pixel at the camera's zoom.</param>
    /// <param name="zoom">The camera's zoom.</param>
    /// <param name="evaluation">A context to evaluate widths and radii in.</param>
    /// <param name="found">Receives the features hit.</param>
    public static void Collect(LayerBucket bucket, float x, float y, float radius, float unitsPerPixel, double zoom, EvaluationContext evaluation, List<MapFeature> found)
    {
        VectorTileLayer data = bucket.Data;
        float f = (float)TileClip.Extent / data.Extent;
        TileFeatureAccessor accessor = new();
        evaluation.Zoom = zoom;
        for (int n = bucket.Features.Length - 1; n >= 0; n--)
        {
            int feature = bucket.Features[n];
            accessor.MoveTo(data, feature);
            evaluation.Feature = accessor;
            bool hit = bucket switch
            {
                FillBucket => InPolygon(data, feature, x / f, y / f),
                LineBucket line => NearLine(data, feature, x / f, y / f,
                    ((((LineStyleLayer)line.Layer).Width.EvaluateFeature(evaluation) / 2 * unitsPerPixel) + radius) / f),
                CircleBucket circle => NearPoint(data, feature, x / f, y / f,
                    ((((CircleStyleLayer)circle.Layer).Radius.EvaluateFeature(evaluation) + ((CircleStyleLayer)circle.Layer).StrokeWidth.EvaluateFeature(evaluation)) * unitsPerPixel + radius) / f),
                _ => false,
            };
            if (hit)
                MapFeature.AddOnce(found, new MapFeature(bucket.Layer.Id, data, feature));
        }
    }

    private static bool InPolygon(VectorTileLayer data, int feature, float x, float y)
    {
        bool inside = false;
        (int first, int count) = data.GetParts(feature);
        for (int p = first; p < first + count; p++)
        {
            ReadOnlySpan<int> ring = data.GetPart(p);
            int n = ring.Length / 2;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                float ax = ring[i * 2], ay = ring[(i * 2) + 1], bx = ring[j * 2], by = ring[(j * 2) + 1];
                if ((ay > y) != (by > y) && x < ((bx - ax) * (y - ay) / (by - ay)) + ax)
                    inside = !inside;
            }
        }

        return inside;
    }

    private static bool NearLine(VectorTileLayer data, int feature, float x, float y, float distance)
    {
        (int first, int count) = data.GetParts(feature);
        float d2 = distance * distance;
        for (int p = first; p < first + count; p++)
        {
            ReadOnlySpan<int> line = data.GetPart(p);
            for (int i = 0; i + 3 < line.Length; i += 2)
            {
                if (SegmentDistanceSquared(x, y, line[i], line[i + 1], line[i + 2], line[i + 3]) <= d2)
                    return true;
            }
        }

        return false;
    }

    private static bool NearPoint(VectorTileLayer data, int feature, float x, float y, float distance)
    {
        (int first, int count) = data.GetParts(feature);
        for (int p = first; p < first + count; p++)
        {
            ReadOnlySpan<int> points = data.GetPart(p);
            for (int i = 0; i + 1 < points.Length; i += 2)
            {
                float dx = points[i] - x, dy = points[i + 1] - y;
                if ((dx * dx) + (dy * dy) <= distance * distance)
                    return true;
            }
        }

        return false;
    }

    private static float SegmentDistanceSquared(float px, float py, float ax, float ay, float bx, float by)
    {
        float dx = bx - ax, dy = by - ay;
        float t = dx == 0 && dy == 0 ? 0 : Math.Clamp((((px - ax) * dx) + ((py - ay) * dy)) / ((dx * dx) + (dy * dy)), 0, 1);
        float cx = ax + (t * dx) - px, cy = ay + (t * dy) - py;
        return (cx * cx) + (cy * cy);
    }
}
