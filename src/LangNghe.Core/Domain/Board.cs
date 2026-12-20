using LangNghe.Core.Common;
using LangNghe.Core.Common.Exceptions;
using LangNghe.Core.Domain.Structures;

namespace LangNghe.Core.Domain;

/// <summary>
/// Rich Domain Board owning tiles, river edges, buildings, roads/boats, NuocLon position, and dikes.
/// Enforces distance rule (>= 2 edges), network connectivity, river/road edge rules, and dike protection.
/// </summary>
public sealed class Board
{
    private readonly Dictionary<string, Tile> _tiles;
    private readonly List<string> _riverEdgeList;
    private readonly HashSet<string> _riverEdgeSet;
    private readonly Dictionary<string, Building> _buildings;
    private readonly Dictionary<string, PathPiece> _pathPieces;
    private readonly Dictionary<string, string> _dikeOwners;

    public BoardTopology Topology { get; }
    public string NuocLonTileId { get; private set; }

    public IReadOnlyDictionary<string, Tile> Tiles => _tiles;
    public IReadOnlyList<string> RiverEdgeIds => _riverEdgeList;
    public IReadOnlyDictionary<string, Building> Buildings => _buildings;
    public IReadOnlyDictionary<string, PathPiece> PathPieces => _pathPieces;
    public IReadOnlyDictionary<string, string> DikeOwners => _dikeOwners;

    public Board(
        BoardTopology topology,
        IEnumerable<Tile> tiles,
        IEnumerable<string> riverEdgeIds,
        string initialNuocLonTileId)
    {
        Topology = topology ?? throw new ArgumentNullException(nameof(topology));
        _tiles = tiles.ToDictionary(t => t.TileId, StringComparer.Ordinal);
        if (!_tiles.ContainsKey(initialNuocLonTileId))
        {
            throw new ArgumentException($"Initial NuocLon tile {initialNuocLonTileId} does not exist.", nameof(initialNuocLonTileId));
        }

        _riverEdgeList = new List<string>(riverEdgeIds);
        _riverEdgeSet = new HashSet<string>(_riverEdgeList, StringComparer.Ordinal);
        _buildings = new Dictionary<string, Building>(StringComparer.Ordinal);
        _pathPieces = new Dictionary<string, PathPiece>(StringComparer.Ordinal);
        _dikeOwners = new Dictionary<string, string>(StringComparer.Ordinal);
        NuocLonTileId = initialNuocLonTileId;
    }

    private Board(Board source)
    {
        Topology = source.Topology;
        _tiles = new Dictionary<string, Tile>(source._tiles, StringComparer.Ordinal);
        _riverEdgeList = new List<string>(source._riverEdgeList);
        _riverEdgeSet = new HashSet<string>(source._riverEdgeSet, StringComparer.Ordinal);
        _buildings = source._buildings.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.Clone(), StringComparer.Ordinal);
        _pathPieces = source._pathPieces.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.Clone(), StringComparer.Ordinal);
        _dikeOwners = new Dictionary<string, string>(source._dikeOwners, StringComparer.Ordinal);
        NuocLonTileId = source.NuocLonTileId;
    }

    public bool IsRiverEdge(string edgeId) => _riverEdgeSet.Contains(edgeId);
    public bool HasDike(string tileId) => _dikeOwners.ContainsKey(tileId);
    public string? GetDikeOwner(string tileId) => _dikeOwners.GetValueOrDefault(tileId);

    public bool CanPlaceNha(string vertexId, string playerId, bool isSetup)
    {
        return ValidatePlaceNha(vertexId, playerId, isSetup) is null;
    }

    private (ErrorCode Code, string Message)? ValidatePlaceNha(string vertexId, string playerId, bool isSetup)
    {
        if (!Topology.Vertices.TryGetValue(vertexId, out VertexTopology? vertex))
            return (ErrorCode.InvalidVertex, $"Vertex {vertexId} does not exist.");

        if (_buildings.ContainsKey(vertexId))
            return (ErrorCode.VertexOccupied, $"Vertex {vertexId} is already occupied.");

        // Distance rule: no adjacent vertex may have any building (including abandoned villages)
        foreach (string neighborVertexId in vertex.AdjacentVertexIds)
        {
            if (_buildings.ContainsKey(neighborVertexId))
            {
                return (ErrorCode.DistanceRuleViolated,
                    $"Vertex {vertexId} violates the 2-edge distance rule (adjacent to {neighborVertexId}).");
            }
        }

        if (!isSetup)
        {
            bool connected = vertex.AdjacentEdgeIds.Any(eid =>
                _pathPieces.TryGetValue(eid, out PathPiece? piece) && piece.OwnerId == playerId);
            if (!connected)
            {
                return (ErrorCode.NotConnected,
                    $"Vertex {vertexId} must connect to an existing Road or Boat owned by {playerId}.");
            }
        }

        return null;
    }

    public void PlaceBuilding(Building building, bool isSetup)
    {
        ArgumentNullException.ThrowIfNull(building);
        (ErrorCode Code, string Message)? error = ValidatePlaceNha(building.VertexId, building.OwnerId, isSetup);
        if (error is not null)
        {
            throw new InvalidMoveException(error.Value.Code, error.Value.Message);
        }

        _buildings[building.VertexId] = building;
    }

    public Dinh UpgradeToDinh(string vertexId, string playerId, DinhBenefit benefit)
    {
        if (!_buildings.TryGetValue(vertexId, out Building? existing))
            throw new InvalidMoveException(ErrorCode.InvalidVertex, $"No building exists at {vertexId}.");

        if (existing.OwnerId != playerId)
            throw new InvalidMoveException(ErrorCode.BuildingNotOwned, $"Building at {vertexId} is not owned by {playerId}.");

        if (!existing.CanUpgradeToDinh)
            throw new InvalidMoveException(ErrorCode.BuildingAlreadyDinh, $"Building at {vertexId} is already a Dinh.");

        var dinh = new Dinh(vertexId, playerId, benefit, existing.HasXuongNghe, existing.XuongNgheUsedThisTurn);
        _buildings[vertexId] = dinh;
        return dinh;
    }

    public void AttachXuongNghe(string vertexId, string playerId)
    {
        if (!_buildings.TryGetValue(vertexId, out Building? building))
            throw new InvalidMoveException(ErrorCode.InvalidVertex, $"No building exists at {vertexId}.");

        if (building.OwnerId != playerId)
            throw new InvalidMoveException(ErrorCode.BuildingNotOwned, $"Building at {vertexId} is not owned by {playerId}.");

        building.AttachXuongNghe();
    }

    public bool CanPlacePathPiece(PathPiece piece, bool isSetup, string? setupAnchorVertexId = null)
    {
        return ValidatePlacePathPiece(piece, isSetup, setupAnchorVertexId) is null;
    }

    private (ErrorCode Code, string Message)? ValidatePlacePathPiece(
        PathPiece piece,
        bool isSetup,
        string? setupAnchorVertexId)
    {
        if (!Topology.Edges.TryGetValue(piece.EdgeId, out EdgeTopology? edge))
            return (ErrorCode.InvalidEdge, $"Edge {piece.EdgeId} does not exist.");

        if (_pathPieces.ContainsKey(piece.EdgeId))
            return (ErrorCode.EdgeOccupied, $"Edge {piece.EdgeId} is already occupied.");

        bool isRiver = IsRiverEdge(piece.EdgeId);
        if (!piece.CanPlaceOn(isRiver))
        {
            return isRiver
                ? (ErrorCode.RoadOnRiverForbidden, $"Piece {piece.PieceKind} cannot be placed on river edge {piece.EdgeId}.")
                : (ErrorCode.BoatOnRegularEdgeForbidden, $"Piece {piece.PieceKind} cannot be placed on regular edge {piece.EdgeId}.");
        }

        if (isSetup)
        {
            if (piece.BoatCountContribution > 0)
            {
                return (ErrorCode.BoatForbiddenInSetup, "Boats cannot be placed during Setup.");
            }

            if (string.IsNullOrWhiteSpace(setupAnchorVertexId) || !edge.Connects(setupAnchorVertexId))
            {
                return (ErrorCode.NotConnected, $"Setup road must connect to newly placed Nha at {setupAnchorVertexId}.");
            }

            return null;
        }

        // Normal play: must connect to own building OR own path piece via a vertex not blocked by opponent building
        bool connected = IsVertexConnectedToPlayer(edge.VertexA, piece.OwnerId) ||
                         IsVertexConnectedToPlayer(edge.VertexB, piece.OwnerId);
        if (!connected)
        {
            return (ErrorCode.NotConnected, $"Edge {piece.EdgeId} is not connected to {piece.OwnerId}'s network.");
        }

        return null;
    }

    private bool IsVertexConnectedToPlayer(string vertexId, string playerId)
    {
        if (_buildings.TryGetValue(vertexId, out Building? building))
        {
            return building.OwnerId == playerId;
        }

        VertexTopology vertex = Topology.Vertices[vertexId];
        return vertex.AdjacentEdgeIds.Any(eid =>
            _pathPieces.TryGetValue(eid, out PathPiece? existing) && existing.OwnerId == playerId);
    }

    public void PlacePathPiece(PathPiece piece, bool isSetup, string? setupAnchorVertexId = null)
    {
        ArgumentNullException.ThrowIfNull(piece);
        (ErrorCode Code, string Message)? error = ValidatePlacePathPiece(piece, isSetup, setupAnchorVertexId);
        if (error is not null)
        {
            throw new InvalidMoveException(error.Value.Code, error.Value.Message);
        }

        _pathPieces[piece.EdgeId] = piece;
    }

    public bool CanMoveNuocLon(string targetTileId)
    {
        return ValidateMoveNuocLon(targetTileId) is null;
    }

    private (ErrorCode Code, string Message)? ValidateMoveNuocLon(string targetTileId)
    {
        if (!_tiles.ContainsKey(targetTileId))
            return (ErrorCode.InvalidTile, $"Tile {targetTileId} does not exist.");

        if (targetTileId == NuocLonTileId)
            return (ErrorCode.NuocLonSameTile, $"NuocLon must move to a different tile than {NuocLonTileId}.");

        if (_dikeOwners.ContainsKey(targetTileId))
            return (ErrorCode.TileProtectedByDike, $"Tile {targetTileId} is protected by a Dike and immune to NuocLon.");

        return null;
    }

    public Tile MoveNuocLon(string targetTileId)
    {
        (ErrorCode Code, string Message)? error = ValidateMoveNuocLon(targetTileId);
        if (error is not null)
        {
            throw new InvalidMoveException(error.Value.Code, error.Value.Message);
        }

        NuocLonTileId = targetTileId;
        return _tiles[targetTileId];
    }

    public bool CanPlaceDike(string tileId, string playerId)
    {
        return ValidatePlaceDike(tileId, playerId) is null;
    }

    private (ErrorCode Code, string Message)? ValidatePlaceDike(string tileId, string playerId)
    {
        if (!_tiles.ContainsKey(tileId))
            return (ErrorCode.InvalidTile, $"Tile {tileId} does not exist.");

        if (tileId == NuocLonTileId)
            return (ErrorCode.InvalidTile, $"Cannot place a Dike on tile {tileId} while NuocLon is flooding it.");

        if (_dikeOwners.ContainsKey(tileId))
            return (ErrorCode.DikeAlreadyExists, $"Tile {tileId} already has a Dike.");

        IReadOnlyList<string> tileVerts = Topology.TileVertices[tileId];
        bool hasAdjacentOwnBuilding = tileVerts.Any(vid =>
            _buildings.TryGetValue(vid, out Building? b) && b.OwnerId == playerId);

        if (!hasAdjacentOwnBuilding)
        {
            return (ErrorCode.DikeNotAdjacentToBuilding,
                $"Tile {tileId} is not adjacent to any building owned by {playerId}.");
        }

        return null;
    }

    public void PlaceDike(string tileId, string playerId)
    {
        (ErrorCode Code, string Message)? error = ValidatePlaceDike(tileId, playerId);
        if (error is not null)
        {
            throw new InvalidMoveException(error.Value.Code, error.Value.Message);
        }

        _dikeOwners[tileId] = playerId;
    }

    public IEnumerable<Building> GetBuildingsOwnedBy(string playerId) =>
        _buildings.Values.Where(b => b.OwnerId == playerId);

    public IEnumerable<PathPiece> GetPathPiecesOwnedBy(string playerId) =>
        _pathPieces.Values.Where(p => p.OwnerId == playerId);

    public bool PlayerHasDinhBenefit(string playerId, DinhBenefit benefit) =>
        _buildings.Values.Any(b => b.OwnerId == playerId && b.Benefit == benefit);

    public IReadOnlyList<DinhBenefit> GetPlayerDinhBenefits(string playerId) =>
        _buildings.Values
            .Where(b => b.OwnerId == playerId && b.Benefit.HasValue)
            .Select(b => b.Benefit!.Value)
            .Distinct()
            .ToArray();

    public void ResetTurnXuongNgheUsage(string playerId)
    {
        foreach (Building building in _buildings.Values)
        {
            if (building.OwnerId == playerId)
            {
                building.ResetTurnUsage();
            }
        }
    }

    public void RestoreBuilding(Building building)
    {
        ArgumentNullException.ThrowIfNull(building);
        if (!Topology.Vertices.ContainsKey(building.VertexId))
            throw new InvalidMoveException(ErrorCode.InvalidVertex, $"Vertex {building.VertexId} does not exist.");
        if (_buildings.ContainsKey(building.VertexId))
            throw new InvalidMoveException(ErrorCode.VertexOccupied, $"Vertex {building.VertexId} is already occupied.");

        _buildings[building.VertexId] = building;
    }

    public void RestorePathPiece(PathPiece piece)
    {
        ArgumentNullException.ThrowIfNull(piece);
        if (!Topology.Edges.ContainsKey(piece.EdgeId))
            throw new InvalidMoveException(ErrorCode.InvalidEdge, $"Edge {piece.EdgeId} does not exist.");
        if (_pathPieces.ContainsKey(piece.EdgeId))
            throw new InvalidMoveException(ErrorCode.EdgeOccupied, $"Edge {piece.EdgeId} is already occupied.");
        if (!piece.CanPlaceOn(IsRiverEdge(piece.EdgeId)))
        {
            throw new InvalidMoveException(
                IsRiverEdge(piece.EdgeId) ? ErrorCode.RoadOnRiverForbidden : ErrorCode.BoatOnRegularEdgeForbidden,
                $"Piece {piece.PieceKind} cannot be placed on edge {piece.EdgeId}.");
        }

        _pathPieces[piece.EdgeId] = piece;
    }

    public void RestoreDike(string tileId, string playerId)
    {
        if (!_tiles.ContainsKey(tileId))
            throw new InvalidMoveException(ErrorCode.InvalidTile, $"Tile {tileId} does not exist.");
        if (tileId == NuocLonTileId)
            throw new InvalidMoveException(ErrorCode.InvalidTile, $"Tile {tileId} cannot have both NuocLon and a Dike.");
        if (_dikeOwners.ContainsKey(tileId))
            throw new InvalidMoveException(ErrorCode.DikeAlreadyExists, $"Tile {tileId} already has a Dike.");

        _dikeOwners[tileId] = playerId;
    }

    public Board Clone() => new(this);
}
