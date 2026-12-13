using System.IO;

namespace Fuju.Maps;

/// <summary>
/// A layer of a decoded vector tile: its features with their geometry decoded into integer tile coordinates, and their
/// properties as indices into the layer's keys and values. All features share a few arrays; nothing is allocated per
/// feature.
/// </summary>
/// <remarks>
/// Geometry is kept as parts: a point, a line, or a polygon ring, each a run of vertices. A polygon's rings are grouped
/// into polygons by their winding: a ring winding as the layer's first ring does starts a polygon (its outer ring), one
/// winding the other way is a hole in the polygon before it. A ring's closing vertex is not repeated.
/// <para>
/// Sources: vector-tile-spec 2.1 (github.com/mapbox/vector-tile-spec, 2.1/README.md) §4.1 layers, §4.2 features, §4.3
/// geometry encoding (commands 4.3.1, parameters 4.3.2, MoveTo/LineTo/ClosePath 4.3.3, geometry types 4.3.4, winding
/// 4.3.4.4), §4.4 properties; field numbers and defaults (version 1, extent 4096) from 2.1/vector_tile.proto. Grouping
/// rings by the first ring's winding, which also reads version 1 tiles whose winding is not normative, follows
/// maplibre-style-spec v27.4.0 src/util/classify_rings.ts (classifyRings).
/// </para>
/// </remarks>
internal sealed class VectorTileLayer
{
    private readonly FeatureRecord[] _features;
    private readonly uint[] _tags;
    private readonly int[] _coordinates; // x, y pairs.
    private readonly int[] _partStarts; // Vertex index each part starts at, with the end after the last.
    private readonly bool[] _partStartsPolygon;
    private readonly Dictionary<string, int> _keyIndex;

    private VectorTileLayer(string name, int version, int extent, string[] keys, FeatureValue[] values,
        FeatureRecord[] features, uint[] tags, int[] coordinates, int[] partStarts, bool[] partStartsPolygon, int skipped)
    {
        Name = name;
        Version = version;
        Extent = extent;
        Keys = keys;
        Values = values;
        _features = features;
        _tags = tags;
        _coordinates = coordinates;
        _partStarts = partStarts;
        _partStartsPolygon = partStartsPolygon;
        SkippedFeatures = skipped;
        _keyIndex = new Dictionary<string, int>(keys.Length, StringComparer.Ordinal);
        for (int i = 0; i < keys.Length; i++)
            _keyIndex.TryAdd(keys[i], i);
    }

    public string Name { get; }

    public int Version { get; }

    /// <summary>The width and height of the tile in the layer's coordinates.</summary>
    public int Extent { get; }

    public string[] Keys { get; }

    public FeatureValue[] Values { get; }

    public int FeatureCount => _features.Length;

    /// <summary>Features left out: an unknown geometry type, malformed geometry or tags.</summary>
    public int SkippedFeatures { get; }

    public GeometryType GetGeometryType(int feature) => _features[feature].Type;

    /// <summary>The feature's id, or <see langword="null"/> when it has none.</summary>
    public ulong? GetId(int feature) => _features[feature].HasId ? _features[feature].Id : null;

    public bool TryGetProperty(int feature, string key, out FeatureValue value)
    {
        if (_keyIndex.TryGetValue(key, out int keyIndex))
        {
            ref readonly FeatureRecord f = ref _features[feature];
            for (int t = f.TagStart, end = f.TagStart + (f.TagCount * 2); t < end; t += 2)
            {
                if (_tags[t] == keyIndex)
                {
                    value = Values[_tags[t + 1]];
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    public int GetPropertyCount(int feature) => _features[feature].TagCount;

    public void GetProperty(int feature, int index, out string key, out FeatureValue value)
    {
        ref readonly FeatureRecord f = ref _features[feature];
        int t = f.TagStart + (index * 2);
        key = Keys[_tags[t]];
        value = Values[_tags[t + 1]];
    }

    /// <summary>The feature's parts: the first part's index and how many there are.</summary>
    public (int First, int Count) GetParts(int feature) => (_features[feature].PartStart, _features[feature].PartCount);

    /// <summary>A part's vertices as x, y pairs.</summary>
    public ReadOnlySpan<int> GetPart(int part) =>
        _coordinates.AsSpan(_partStarts[part] * 2, (_partStarts[part + 1] - _partStarts[part]) * 2);

    /// <summary>Whether a polygon ring is an outer ring, starting a polygon; false for a hole.</summary>
    public bool StartsPolygon(int part) => _partStartsPolygon[part];

    // ---- Decoding ----

    private struct FeatureRecord
    {
        public ulong Id;
        public bool HasId;
        public GeometryType Type;
        public int TagStart;
        public int TagCount;
        public int PartStart;
        public int PartCount;
    }

    /// <summary>Decodes a layer message; <see langword="null"/> for a version this decoder does not read.</summary>
    public static VectorTileLayer? Decode(ReadOnlySpan<byte> data)
    {
        string? name = null;
        int version = 1;
        int extent = 4096;
        List<string> keys = [];
        List<FeatureValue> values = [];
        List<(int Start, int Length)> featureMessages = [];

        ProtoReader reader = new(data);
        while (reader.Next(out int field, out int wireType))
        {
            switch (field)
            {
                case 15 when wireType == ProtoReader.Varint:
                    version = (int)Math.Min(reader.ReadVarint(), int.MaxValue);
                    break;
                case 1 when wireType == ProtoReader.LengthDelimited:
                    name = reader.ReadString();
                    break;
                case 2 when wireType == ProtoReader.LengthDelimited:
                    int start = reader.Position;
                    ReadOnlySpan<byte> feature = reader.ReadBytes();
                    featureMessages.Add((reader.Position - feature.Length, feature.Length));
                    _ = start;
                    break;
                case 3 when wireType == ProtoReader.LengthDelimited:
                    keys.Add(reader.ReadString());
                    break;
                case 4 when wireType == ProtoReader.LengthDelimited:
                    values.Add(DecodeValue(reader.ReadBytes()));
                    break;
                case 5 when wireType == ProtoReader.Varint:
                    ulong e = reader.ReadVarint();
                    if (e == 0 || e > int.MaxValue / 4)
                        throw new InvalidDataException("A vector tile layer's extent is out of range.");
                    extent = (int)e;
                    break;
                default:
                    reader.Skip(wireType);
                    break;
            }
        }

        if (name is null)
            throw new InvalidDataException("A vector tile layer has no name.");
        if (version is not (1 or 2))
            return null;

        Builder builder = new(keys.Count, values.Count, featureMessages.Count);
        foreach ((int start, int length) in featureMessages)
            builder.AddFeature(data.Slice(start, length));
        return new VectorTileLayer(name, version, extent, [.. keys], [.. values], builder.Features.AsSpan(0, builder.FeatureCount).ToArray(),
            builder.Tags.AsSpan(0, builder.TagCount).ToArray(), builder.Coordinates.AsSpan(0, builder.CoordinateCount).ToArray(),
            builder.PartStarts(), builder.PartFlags.AsSpan(0, builder.PartCount).ToArray(), builder.Skipped);
    }

    private static FeatureValue DecodeValue(ReadOnlySpan<byte> data)
    {
        FeatureValue value = default;
        ProtoReader reader = new(data);
        while (reader.Next(out int field, out int wireType))
        {
            switch (field)
            {
                case 1 when wireType == ProtoReader.LengthDelimited:
                    value = FeatureValue.FromString(reader.ReadString());
                    break;
                case 2 when wireType == ProtoReader.Fixed32:
                    value = FeatureValue.FromNumber(reader.ReadFloat());
                    break;
                case 3 when wireType == ProtoReader.Fixed64:
                    value = FeatureValue.FromNumber(reader.ReadDouble());
                    break;
                case 4 when wireType == ProtoReader.Varint:
                    value = FeatureValue.FromNumber((long)reader.ReadVarint());
                    break;
                case 5 when wireType == ProtoReader.Varint:
                    value = FeatureValue.FromNumber(reader.ReadVarint());
                    break;
                case 6 when wireType == ProtoReader.Varint:
                    value = FeatureValue.FromNumber(reader.ReadSInt64());
                    break;
                case 7 when wireType == ProtoReader.Varint:
                    value = FeatureValue.FromBoolean(reader.ReadVarint() != 0);
                    break;
                default:
                    reader.Skip(wireType);
                    break;
            }
        }

        return value;
    }

    /// <summary>Accumulates features into the layer's shared arrays.</summary>
    private sealed class Builder(int keyCount, int valueCount, int featureCapacity)
    {
        public FeatureRecord[] Features = new FeatureRecord[featureCapacity];
        public int FeatureCount;
        public uint[] Tags = new uint[16];
        public int TagCount;
        public int[] Coordinates = new int[64];
        public int CoordinateCount;
        public int[] Starts = new int[16];
        public bool[] PartFlags = new bool[16];
        public int PartCount;
        public int Skipped;

        private uint[] _geometry = new uint[64];
        private long[] _ringAreas = new long[8];

        public int[] PartStarts()
        {
            int[] starts = new int[PartCount + 1];
            Array.Copy(Starts, starts, PartCount);
            starts[PartCount] = CoordinateCount / 2;
            return starts;
        }

        public void AddFeature(ReadOnlySpan<byte> data)
        {
            FeatureRecord f = default;
            int tagStart = TagCount;
            int geometryCount = 0;
            ProtoReader reader = new(data);
            while (reader.Next(out int field, out int wireType))
            {
                switch (field)
                {
                    case 1 when wireType == ProtoReader.Varint:
                        f.Id = reader.ReadVarint();
                        f.HasId = true;
                        break;
                    case 2:
                        reader.ReadRepeatedUInt32(wireType, ref Tags, ref TagCount);
                        break;
                    case 3 when wireType == ProtoReader.Varint:
                        ulong type = reader.ReadVarint();
                        f.Type = type <= 3 ? (GeometryType)type : GeometryType.Unknown;
                        break;
                    case 4:
                        reader.ReadRepeatedUInt32(wireType, ref _geometry, ref geometryCount);
                        break;
                    default:
                        reader.Skip(wireType);
                        break;
                }
            }

            int tagLength = TagCount - tagStart;
            if (f.Type == GeometryType.Unknown || tagLength % 2 != 0 || !TagsValid(tagStart, tagLength))
            {
                Reject(tagStart);
                return;
            }

            int coordinateMark = CoordinateCount, partMark = PartCount;
            if (!DecodeGeometry(f.Type, _geometry.AsSpan(0, geometryCount)) || PartCount == partMark)
            {
                CoordinateCount = coordinateMark;
                PartCount = partMark;
                Reject(tagStart);
                return;
            }

            f.TagStart = tagStart;
            f.TagCount = tagLength / 2;
            f.PartStart = partMark;
            f.PartCount = PartCount - partMark;
            if (FeatureCount == Features.Length)
                Array.Resize(ref Features, Math.Max(4, Features.Length * 2));
            Features[FeatureCount++] = f;
        }

        private void Reject(int tagStart)
        {
            TagCount = tagStart;
            Skipped++;
        }

        private bool TagsValid(int start, int length)
        {
            for (int i = start; i < start + length; i += 2)
            {
                if (Tags[i] >= keyCount || Tags[i + 1] >= valueCount)
                    return false;
            }

            return true;
        }

        /// <summary>
        /// Runs the geometry's commands (vector-tile-spec 2.1 §4.3.1 to §4.3.4) (MoveTo 1, LineTo 2, ClosePath 7), each <c>(id &amp; 7) | (count &lt;&lt; 3)</c>
        /// followed by zigzag-encoded deltas from the cursor. False for malformed geometry.
        /// </summary>
        private bool DecodeGeometry(GeometryType type, ReadOnlySpan<uint> geometry)
        {
            int x = 0, y = 0;
            int i = 0;
            int partStartVertex = -1; // The current line or ring's first vertex; -1 outside one.
            int firstRing = PartCount;
            while (i < geometry.Length)
            {
                uint command = geometry[i++];
                int id = (int)(command & 7);
                uint count = command >> 3;
                switch (id)
                {
                    case 1: // MoveTo
                        if (count == 0 || (ulong)count * 2 > (ulong)(geometry.Length - i))
                            return false;
                        if (type != GeometryType.Point && count != 1)
                            return false;
                        if (partStartVertex >= 0 && !EndPart(type, partStartVertex, closed: false))
                            return false;
                        for (uint c = 0; c < count; c++)
                        {
                            x = unchecked(x + ZigZag(geometry[i++]));
                            y = unchecked(y + ZigZag(geometry[i++]));
                            if (type == GeometryType.Point)
                            {
                                BeginPart();
                                AddVertex(x, y);
                            }
                            else
                            {
                                partStartVertex = CoordinateCount / 2;
                                BeginPart();
                                AddVertex(x, y);
                            }
                        }

                        break;
                    case 2: // LineTo
                        if (type == GeometryType.Point || partStartVertex < 0 || (ulong)count * 2 > (ulong)(geometry.Length - i))
                            return false;
                        for (uint c = 0; c < count; c++)
                        {
                            x = unchecked(x + ZigZag(geometry[i++]));
                            y = unchecked(y + ZigZag(geometry[i++]));
                            AddVertex(x, y);
                        }

                        break;
                    case 7: // ClosePath
                        if (type != GeometryType.Polygon || count != 1 || partStartVertex < 0)
                            return false;
                        if (!EndPart(type, partStartVertex, closed: true))
                            return false;
                        partStartVertex = -1;
                        break;
                    default:
                        return false;
                }
            }

            if (type == GeometryType.Polygon && partStartVertex >= 0)
                return false; // A ring that is never closed.
            if (type == GeometryType.LineString && partStartVertex >= 0 && !EndPart(type, partStartVertex, closed: false))
                return false;
            if (type == GeometryType.Polygon)
                ClassifyRings(firstRing);
            return true;
        }

        /// <summary>Ends a line or ring, dropping it when it has too few vertices (or no area, for a ring).</summary>
        private bool EndPart(GeometryType type, int startVertex, bool closed)
        {
            int vertices = (CoordinateCount / 2) - startVertex;
            if (type == GeometryType.Polygon)
            {
                if (!closed)
                    return false; // A ring must be closed before the next MoveTo.
                long area = vertices >= 3 ? RingArea(startVertex, vertices) : 0;
                if (area == 0)
                {
                    DropLastPart(startVertex);
                    return true;
                }

                SetRingArea(PartCount - 1, area);
                return true;
            }

            if (vertices < 2)
                DropLastPart(startVertex);
            return true;
        }

        private void DropLastPart(int startVertex)
        {
            PartCount--;
            CoordinateCount = startVertex * 2;
        }

        private long RingArea(int startVertex, int count)
        {
            // The surveyor's formula in tile coordinates (y down): positive for a ring that appears clockwise, an exterior
            // ring in version 2 tiles (vector-tile-spec 2.1 §4.3.4.4).
            long sum = 0;
            int[] c = Coordinates;
            for (int k = 0; k < count; k++)
            {
                int a = (startVertex + k) * 2, b = (startVertex + ((k + 1) % count)) * 2;
                sum += ((long)c[a] * c[b + 1]) - ((long)c[b] * c[a + 1]);
            }

            return sum;
        }

        private void SetRingArea(int part, long area)
        {
            if (part >= _ringAreas.Length)
                Array.Resize(ref _ringAreas, Math.Max(part + 1, _ringAreas.Length * 2));
            _ringAreas[part] = area;
        }

        /// <summary>Marks each ring winding as the first one does as an outer ring; the others are holes.</summary>
        private void ClassifyRings(int firstRing)
        {
            if (PartCount == firstRing)
                return;
            bool outerPositive = _ringAreas[firstRing] > 0;
            for (int p = firstRing; p < PartCount; p++)
                PartFlags[p] = (_ringAreas[p] > 0) == outerPositive;
        }

        private void BeginPart()
        {
            if (PartCount == Starts.Length)
            {
                Array.Resize(ref Starts, Starts.Length * 2);
                Array.Resize(ref PartFlags, PartFlags.Length * 2);
            }

            Starts[PartCount] = CoordinateCount / 2;
            PartFlags[PartCount] = false;
            PartCount++;
        }

        private void AddVertex(int x, int y)
        {
            if (CoordinateCount + 2 > Coordinates.Length)
                Array.Resize(ref Coordinates, Coordinates.Length * 2);
            Coordinates[CoordinateCount++] = x;
            Coordinates[CoordinateCount++] = y;
        }

        private static int ZigZag(uint value) => (int)(value >> 1) ^ -(int)(value & 1);
    }
}
