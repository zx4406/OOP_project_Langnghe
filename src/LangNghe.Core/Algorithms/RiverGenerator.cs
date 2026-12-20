using LangNghe.Core.Common;

namespace LangNghe.Core.Algorithms;

/// <summary>
/// Generates a contiguous non-self-intersecting river of 8-12 edges
/// running edge-to-edge across the 19-hex board using the provided IRng.
/// </summary>
public sealed class RiverGenerator
{
    private readonly BoardTopology _topology;

    public RiverGenerator()
        : this(BoardTopology.Standard)
    {
    }

    public RiverGenerator(BoardTopology topology)
    {
        _topology = topology ?? throw new ArgumentNullException(nameof(topology));
    }

    public IReadOnlyList<string> GenerateRiver(IRng rng, int minEdges = 8, int maxEdges = 12)
    {
        ArgumentNullException.ThrowIfNull(rng);
        if (minEdges < 4 || maxEdges < minEdges)
        {
            throw new ArgumentOutOfRangeException(nameof(minEdges), "Invalid river length bounds.");
        }

        List<VertexTopology> boundaryVertices = _topology.Vertices.Values
            .Where(v => v.IsBoundary)
            .OrderBy(v => v.Id, StringComparer.Ordinal)
            .ToList();

        for (int attempt = 0; attempt < 64; attempt++)
        {
            VertexTopology start = boundaryVertices[rng.Next(boundaryVertices.Count)];
            double targetX = -start.X;
            double targetY = -start.Y;

            List<string>? pathVertices = TryWalkRiver(start, targetX, targetY, minEdges, maxEdges, rng);
            if (pathVertices is not null && pathVertices.Count - 1 >= minEdges && pathVertices.Count - 1 <= maxEdges)
            {
                return ConvertVerticesToEdgeIds(pathVertices);
            }
        }

        // Deterministic fallback from NW boundary toward SE boundary guaranteeing 8-12 edges
        VertexTopology fallbackStart = boundaryVertices
            .OrderBy(v => v.X + v.Y * 1.1)
            .ElementAt(1);
        List<string>? fallbackPath = TryWalkRiver(fallbackStart, -fallbackStart.X, -fallbackStart.Y, minEdges, maxEdges, rng);
        if (fallbackPath is not null && fallbackPath.Count - 1 >= minEdges)
        {
            return ConvertVerticesToEdgeIds(fallbackPath);
        }

        throw new InvalidOperationException("Failed to generate a valid river across the board topology.");
    }

    private List<string>? TryWalkRiver(
        VertexTopology start,
        double targetX,
        double targetY,
        int minEdges,
        int maxEdges,
        IRng rng)
    {
        var path = new List<string> { start.Id };
        var visited = new HashSet<string>(StringComparer.Ordinal) { start.Id };

        if (BacktrackRiver(start.Id, targetX, targetY, minEdges, maxEdges, path, visited, rng, stepBudget: 256))
        {
            return path;
        }

        return null;
    }

    private bool BacktrackRiver(
        string currentId,
        double targetX,
        double targetY,
        int minEdges,
        int maxEdges,
        List<string> path,
        HashSet<string> visited,
        IRng rng,
        int stepBudget)
    {
        int currentEdges = path.Count - 1;
        VertexTopology current = _topology.Vertices[currentId];

        if (currentEdges >= minEdges && current.IsBoundary)
        {
            VertexTopology start = _topology.Vertices[path[0]];
            double span = double.Hypot(current.X - start.X, current.Y - start.Y);
            if (span >= 180.0)
            {
                return true;
            }
        }

        if (currentEdges >= maxEdges || stepBudget <= 0)
        {
            return false;
        }

        var scoredCandidates = new List<(string VertexId, double Score)>();
        foreach (string nextId in current.AdjacentVertexIds)
        {
            if (visited.Contains(nextId))
            {
                continue;
            }

            VertexTopology next = _topology.Vertices[nextId];
            // Avoid hugging outer boundary too early before reaching minEdges - 1
            if (currentEdges > 0 && currentEdges < minEdges - 1 && next.IsBoundary)
            {
                continue;
            }

            double distToTarget = double.Hypot(targetX - next.X, targetY - next.Y);
            double interiorBias = !next.IsBoundary && currentEdges < maxEdges - 1 ? -28.0 : 0.0;
            double jitter = (rng.Next(0, 1000) / 1000.0 - 0.5) * 35.0;
            scoredCandidates.Add((nextId, distToTarget + interiorBias + jitter));
        }

        scoredCandidates.Sort((a, b) => a.Score.CompareTo(b.Score));

        foreach ((string nextId, _) in scoredCandidates)
        {
            visited.Add(nextId);
            path.Add(nextId);

            if (BacktrackRiver(nextId, targetX, targetY, minEdges, maxEdges, path, visited, rng, stepBudget - 1))
            {
                return true;
            }

            path.RemoveAt(path.Count - 1);
            visited.Remove(nextId);
        }

        return false;
    }

    private static IReadOnlyList<string> ConvertVerticesToEdgeIds(List<string> vertexIds)
    {
        var edgeIds = new List<string>(vertexIds.Count - 1);
        for (int i = 0; i < vertexIds.Count - 1; i++)
        {
            edgeIds.Add(BoardTopology.MakeEdgeId(vertexIds[i], vertexIds[i + 1]));
        }

        return edgeIds;
    }
}
