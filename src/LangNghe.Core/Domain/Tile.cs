using LangNghe.Core.Common;

namespace LangNghe.Core.Domain;

/// <summary>
/// Immutable Value Object representing a single hex tile on the 19-hex map.
/// Dynamic state (NuocLon and Dikes) is owned by Board, not Tile.
/// </summary>
public sealed record Tile(
    string TileId,
    AxialCoord Coord,
    TileType TileType,
    int? NumberToken)
{
    public ResourceType? ProducedResource => TileType.ToResourceType();
}
