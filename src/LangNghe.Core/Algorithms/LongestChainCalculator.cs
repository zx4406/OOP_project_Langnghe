using LangNghe.Core.Common;
using LangNghe.Core.Domain;
using LangNghe.Core.Domain.Structures;

namespace LangNghe.Core.Algorithms;

/// <summary>
/// Exact DFS/Backtracking algorithm computing the longest continuous chain
/// of a player's roads (weight 1) and boats (weight 2), respecting vertex blocks
/// caused by opponent or abandoned buildings.
/// </summary>
public sealed class LongestChainCalculator
{
    public int CalculateForPlayer(Board board, string playerId)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentException.ThrowIfNullOrWhiteSpace(playerId);

        var ownedPieces = board.PathPieces
            .Where(kvp => kvp.Value.OwnerId == playerId)
            .ToList();

        if (ownedPieces.Count == 0)
        {
            return 0;
        }

        BoardTopology topology = board.Topology;

        // Build adjacency list: vertexId -> list of (edgeId, neighborVertexId, weight)
        var adjacency = new Dictionary<string, List<WeightedEdge>>(StringComparer.Ordinal);
        foreach ((string edgeId, PathPiece piece) in ownedPieces)
        {
            EdgeTopology edgeTopo = topology.Edges[edgeId];
            int weight = piece.GetChainWeight();

            AddEdge(adjacency, edgeTopo.VertexA, new WeightedEdge(edgeId, edgeTopo.VertexB, weight));
            AddEdge(adjacency, edgeTopo.VertexB, new WeightedEdge(edgeId, edgeTopo.VertexA, weight));
        }

        // Vertices blocked by another player's building (including abandoned players' buildings)
        var blockedVertices = new HashSet<string>(StringComparer.Ordinal);
        foreach ((string vertexId, Building building) in board.Buildings)
        {
            if (building.OwnerId != playerId)
            {
                blockedVertices.Add(vertexId);
            }
        }

        int bestLength = 0;
        var visitedEdges = new HashSet<string>(StringComparer.Ordinal);

        foreach (string startVertex in adjacency.Keys)
        {
            // A chain may start at a vertex adjacent to an opponent building,
            // it just cannot pass THROUGH a blocked vertex.
            Dfs(startVertex, isStart: true, currentWeight: 0, adjacency, blockedVertices, visitedEdges, ref bestLength);
        }

        return bestLength;
    }

    private static void Dfs(
        string currentVertex,
        bool isStart,
        int currentWeight,
        Dictionary<string, List<WeightedEdge>> adjacency,
        HashSet<string> blockedVertices,
        HashSet<string> visitedEdges,
        ref int bestLength)
    {
        if (currentWeight > bestLength)
        {
            bestLength = currentWeight;
        }

        // Cannot continue through a vertex occupied by an opponent/abandoned building
        if (!isStart && blockedVertices.Contains(currentVertex))
        {
            return;
        }

        if (!adjacency.TryGetValue(currentVertex, out List<WeightedEdge>? edges))
        {
            return;
        }

        foreach (WeightedEdge edge in edges)
        {
            if (!visitedEdges.Add(edge.EdgeId))
            {
                continue;
            }

            Dfs(
                edge.TargetVertexId,
                isStart: false,
                currentWeight + edge.Weight,
                adjacency,
                blockedVertices,
                visitedEdges,
                ref bestLength);

            visitedEdges.Remove(edge.EdgeId);
        }
    }

    private static void AddEdge(Dictionary<string, List<WeightedEdge>> adjacency, string vertexId, WeightedEdge edge)
    {
        if (!adjacency.TryGetValue(vertexId, out List<WeightedEdge>? list))
        {
            list = [];
            adjacency[vertexId] = list;
        }

        list.Add(edge);
    }

    private readonly record struct WeightedEdge(string EdgeId, string TargetVertexId, int Weight);
}
