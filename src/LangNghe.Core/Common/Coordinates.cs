namespace LangNghe.Core.Common;

public readonly record struct AxialCoord(int Q, int R)
{
    public int S => -Q - R;

    public int DistanceTo(AxialCoord other) =>
        (Math.Abs(Q - other.Q) + Math.Abs(R - other.R) + Math.Abs(S - other.S)) / 2;

    public bool IsAdjacentTo(AxialCoord other) => DistanceTo(other) == 1;

    public IReadOnlyList<AxialCoord> GetNeighbors() =>
    [
        new AxialCoord(Q + 1, R),
        new AxialCoord(Q + 1, R - 1),
        new AxialCoord(Q, R - 1),
        new AxialCoord(Q - 1, R),
        new AxialCoord(Q - 1, R + 1),
        new AxialCoord(Q, R + 1)
    ];

    public (double X, double Y) ToPixel(double radius = 56.0)
    {
        double sqrt3 = Math.Sqrt(3.0);
        return (radius * sqrt3 * (Q + R / 2.0), radius * 1.5 * R);
    }
}

public sealed record TileSlot(string TileId, AxialCoord Coord);

public sealed record VertexTopology(
    string Id,
    double X,
    double Y,
    IReadOnlyList<string> AdjacentTileIds,
    IReadOnlyList<string> AdjacentEdgeIds,
    IReadOnlyList<string> AdjacentVertexIds)
{
    public bool IsBoundary => AdjacentTileIds.Count <= 2;
}

public sealed record EdgeTopology(
    string Id,
    string VertexA,
    string VertexB,
    IReadOnlyList<string> AdjacentTileIds)
{
    public bool Connects(string vertexId) => VertexA == vertexId || VertexB == vertexId;

    public string GetOtherVertex(string vertexId)
    {
        if (VertexA == vertexId) return VertexB;
        if (VertexB == vertexId) return VertexA;
        throw new ArgumentException($"Vertex {vertexId} is not an endpoint of edge {Id}.", nameof(vertexId));
    }
}

/// <summary>
/// Deterministic pointy-top 3-4-5-4-3 hex board topology:
/// 19 tiles (H0..H18), 54 vertices (V0..V53), 72 edges (E_Va_Vb),
/// matching client-web/src/utils/hexGeometry.ts exactly.
/// </summary>
public sealed class BoardTopology
{
    public const double DefaultHexRadius = 56.0;

    public static BoardTopology Standard { get; } = BuildStandard();

    public IReadOnlyList<TileSlot> TileSlots { get; }
    public IReadOnlyDictionary<string, AxialCoord> TileCoords { get; }
    public IReadOnlyDictionary<string, IReadOnlyList<string>> TileNeighbors { get; }
    public IReadOnlyDictionary<string, IReadOnlyList<string>> TileVertices { get; }
    public IReadOnlyDictionary<string, VertexTopology> Vertices { get; }
    public IReadOnlyDictionary<string, EdgeTopology> Edges { get; }

    /// <summary>
    /// Outer-to-inner spiral order of the 19 hexes for GDD Section 3 number token placement.
    /// </summary>
    public IReadOnlyList<string> SpiralTileOrder { get; }

    private BoardTopology(
        IReadOnlyList<TileSlot> tileSlots,
        IReadOnlyDictionary<string, AxialCoord> tileCoords,
        IReadOnlyDictionary<string, IReadOnlyList<string>> tileNeighbors,
        IReadOnlyDictionary<string, IReadOnlyList<string>> tileVertices,
        IReadOnlyDictionary<string, VertexTopology> vertices,
        IReadOnlyDictionary<string, EdgeTopology> edges,
        IReadOnlyList<string> spiralTileOrder)
    {
        TileSlots = tileSlots;
        TileCoords = tileCoords;
        TileNeighbors = tileNeighbors;
        TileVertices = tileVertices;
        Vertices = vertices;
        Edges = edges;
        SpiralTileOrder = spiralTileOrder;
    }

    public static string MakeEdgeId(string vertexIdA, string vertexIdB) =>
        string.CompareOrdinal(vertexIdA, vertexIdB) < 0
            ? $"E_{vertexIdA}_{vertexIdB}"
            : $"E_{vertexIdB}_{vertexIdA}";

    private static BoardTopology BuildStandard()
    {
        // Exact 3-4-5-4-3 row ordering matching client-web BASE_TILES
        TileSlot[] slots =
        [
            new("H0", new AxialCoord(0, -2)),
            new("H1", new AxialCoord(1, -2)),
            new("H2", new AxialCoord(2, -2)),
            new("H3", new AxialCoord(-1, -1)),
            new("H4", new AxialCoord(0, -1)),
            new("H5", new AxialCoord(1, -1)),
            new("H6", new AxialCoord(2, -1)),
            new("H7", new AxialCoord(-2, 0)),
            new("H8", new AxialCoord(-1, 0)),
            new("H9", new AxialCoord(0, 0)),
            new("H10", new AxialCoord(1, 0)),
            new("H11", new AxialCoord(2, 0)),
            new("H12", new AxialCoord(-2, 1)),
            new("H13", new AxialCoord(-1, 1)),
            new("H14", new AxialCoord(0, 1)),
            new("H15", new AxialCoord(1, 1)),
            new("H16", new AxialCoord(-2, 2)),
            new("H17", new AxialCoord(-1, 2)),
            new("H18", new AxialCoord(0, 2))
        ];

        var tileCoords = new Dictionary<string, AxialCoord>(slots.Length);
        var coordToTile = new Dictionary<AxialCoord, string>(slots.Length);
        foreach (TileSlot slot in slots)
        {
            tileCoords[slot.TileId] = slot.Coord;
            coordToTile[slot.Coord] = slot.TileId;
        }

        var tileNeighbors = new Dictionary<string, IReadOnlyList<string>>(slots.Length);
        foreach (TileSlot slot in slots)
        {
            var neighbors = new List<string>(6);
            foreach (AxialCoord neighborCoord in slot.Coord.GetNeighbors())
            {
                if (coordToTile.TryGetValue(neighborCoord, out string? neighborId))
                {
                    neighbors.Add(neighborId);
                }
            }

            tileNeighbors[slot.TileId] = neighbors;
        }

        var vertexByKey = new Dictionary<string, MutableVertex>();
        var verticesById = new Dictionary<string, MutableVertex>();
        var edgesById = new Dictionary<string, MutableEdge>();
        var tileVertices = new Dictionary<string, IReadOnlyList<string>>(slots.Length);

        int vCounter = 0;

        MutableVertex GetOrCreateVertex(double px, double py, string tileId)
        {
            // Match JS Math.round(x * 2) exactly via Floor(x * 2 + 0.5)
            int kx = (int)Math.Floor(px * 2.0 + 0.5);
            int ky = (int)Math.Floor(py * 2.0 + 0.5);
            string key = $"{kx},{ky}";

            if (!vertexByKey.TryGetValue(key, out MutableVertex? vertex))
            {
                string id = $"V{vCounter++}";
                double rx = Math.Floor(px * 10.0 + 0.5) / 10.0;
                double ry = Math.Floor(py * 10.0 + 0.5) / 10.0;
                vertex = new MutableVertex(id, rx, ry);
                vertexByKey[key] = vertex;
                verticesById[id] = vertex;
            }

            if (!vertex.AdjacentTileIds.Contains(tileId))
            {
                vertex.AdjacentTileIds.Add(tileId);
            }

            return vertex;
        }

        foreach (TileSlot slot in slots)
        {
            (double cx, double cy) = slot.Coord.ToPixel(DefaultHexRadius);
            var cornerVerts = new MutableVertex[6];
            for (int i = 0; i < 6; i++)
            {
                double angleRad = (60.0 * i - 30.0) * Math.PI / 180.0;
                double px = cx + DefaultHexRadius * Math.Cos(angleRad);
                double py = cy + DefaultHexRadius * Math.Sin(angleRad);
                cornerVerts[i] = GetOrCreateVertex(px, py, slot.TileId);
            }

            tileVertices[slot.TileId] = cornerVerts.Select(v => v.Id).ToArray();

            for (int i = 0; i < 6; i++)
            {
                MutableVertex a = cornerVerts[i];
                MutableVertex b = cornerVerts[(i + 1) % 6];
                (MutableVertex lo, MutableVertex hi) = string.CompareOrdinal(a.Id, b.Id) < 0 ? (a, b) : (b, a);
                string edgeId = $"E_{lo.Id}_{hi.Id}";

                if (!edgesById.TryGetValue(edgeId, out MutableEdge? edge))
                {
                    edge = new MutableEdge(edgeId, lo.Id, hi.Id);
                    edgesById[edgeId] = edge;
                    lo.AdjacentEdgeIds.Add(edgeId);
                    hi.AdjacentEdgeIds.Add(edgeId);
                    lo.AdjacentVertexIds.Add(hi.Id);
                    hi.AdjacentVertexIds.Add(lo.Id);
                }

                if (!edge.AdjacentTileIds.Contains(slot.TileId))
                {
                    edge.AdjacentTileIds.Add(slot.TileId);
                }
            }
        }

        var finalVertices = verticesById.ToDictionary(
            kvp => kvp.Key,
            kvp => new VertexTopology(
                kvp.Value.Id,
                kvp.Value.X,
                kvp.Value.Y,
                kvp.Value.AdjacentTileIds.ToArray(),
                kvp.Value.AdjacentEdgeIds.ToArray(),
                kvp.Value.AdjacentVertexIds.ToArray()));

        var finalEdges = edgesById.ToDictionary(
            kvp => kvp.Key,
            kvp => new EdgeTopology(
                kvp.Value.Id,
                kvp.Value.VertexA,
                kvp.Value.VertexB,
                kvp.Value.AdjacentTileIds.ToArray()));

        // Outer ring clockwise -> inner ring clockwise -> center (H9)
        string[] spiralOrder =
        [
            "H0", "H1", "H2", "H6", "H11", "H15", "H18", "H17", "H16", "H12", "H7", "H3",
            "H4", "H5", "H10", "H14", "H13", "H8",
            "H9"
        ];

        return new BoardTopology(
            slots,
            tileCoords,
            tileNeighbors,
            tileVertices,
            finalVertices,
            finalEdges,
            spiralOrder);
    }

    private sealed class MutableVertex(string id, double x, double y)
    {
        public string Id { get; } = id;
        public double X { get; } = x;
        public double Y { get; } = y;
        public List<string> AdjacentTileIds { get; } = [];
        public List<string> AdjacentEdgeIds { get; } = [];
        public List<string> AdjacentVertexIds { get; } = [];
    }

    private sealed class MutableEdge(string id, string vertexA, string vertexB)
    {
        public string Id { get; } = id;
        public string VertexA { get; } = vertexA;
        public string VertexB { get; } = vertexB;
        public List<string> AdjacentTileIds { get; } = [];
    }
}
