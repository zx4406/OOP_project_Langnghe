using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace LangNghe.Server.Application;

public sealed record PlayerSessionToken(
    string Token,
    string RoomCode,
    string PlayerId,
    string PlayerName,
    DateTimeOffset IssuedAtUtc);

/// <summary>
/// Lightweight in-memory session token issuer for human seats in active rooms.
/// </summary>
public sealed class AuthService
{
    private readonly ConcurrentDictionary<string, PlayerSessionToken> _tokensByValue = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, PlayerSessionToken> _tokensBySeat = new(StringComparer.Ordinal);

    public PlayerSessionToken IssueToken(string roomCode, string playerId, string playerName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roomCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(playerId);

        string tokenValue = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        var session = new PlayerSessionToken(
            Token: tokenValue,
            RoomCode: roomCode.ToUpperInvariant(),
            PlayerId: playerId,
            PlayerName: string.IsNullOrWhiteSpace(playerName) ? "Người chơi" : playerName.Trim(),
            IssuedAtUtc: DateTimeOffset.UtcNow);

        _tokensByValue[tokenValue] = session;
        _tokensBySeat[SeatKey(session.RoomCode, playerId)] = session;
        return session;
    }

    public bool TryValidate(string token, out PlayerSessionToken? session)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            session = null;
            return false;
        }

        return _tokensByValue.TryGetValue(token, out session);
    }

    public bool HasSeat(string roomCode, string playerId)
    {
        if (string.IsNullOrWhiteSpace(roomCode) || string.IsNullOrWhiteSpace(playerId))
        {
            return false;
        }

        return _tokensBySeat.ContainsKey(SeatKey(roomCode.ToUpperInvariant(), playerId));
    }

    public bool IsTokenValidForSeat(string? token, string roomCode, string playerId)
    {
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(roomCode) || string.IsNullOrWhiteSpace(playerId))
        {
            return false;
        }

        return TryValidate(token.Trim(), out PlayerSessionToken? session) &&
               session is not null &&
               string.Equals(session.RoomCode, roomCode.Trim(), StringComparison.OrdinalIgnoreCase) &&
               string.Equals(session.PlayerId, playerId.Trim(), StringComparison.Ordinal);
    }

    public bool TryValidateForRoom(string? token, string roomCode, out PlayerSessionToken? session)
    {
        session = null;
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(roomCode))
        {
            return false;
        }

        if (TryValidate(token.Trim(), out PlayerSessionToken? found) &&
            found is not null &&
            string.Equals(found.RoomCode, roomCode.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            session = found;
            return true;
        }

        return false;
    }

    public bool HasAnySeatInRoom(string roomCode)
    {
        if (string.IsNullOrWhiteSpace(roomCode))
        {
            return false;
        }

        string prefix = roomCode.Trim().ToUpperInvariant() + ":";
        return _tokensBySeat.Keys.Any(k => k.StartsWith(prefix, StringComparison.Ordinal));
    }

    public void RevokeSeat(string roomCode, string playerId)
    {
        if (string.IsNullOrWhiteSpace(roomCode) || string.IsNullOrWhiteSpace(playerId))
        {
            return;
        }

        string key = SeatKey(roomCode.Trim().ToUpperInvariant(), playerId.Trim());
        if (_tokensBySeat.TryRemove(key, out PlayerSessionToken? existing))
        {
            _tokensByValue.TryRemove(existing.Token, out _);
        }
    }

    public void RevokeRoom(string roomCode)
    {
        if (string.IsNullOrWhiteSpace(roomCode))
        {
            return;
        }

        string prefix = roomCode.Trim().ToUpperInvariant() + ":";
        foreach (string key in _tokensBySeat.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToArray())
        {
            if (_tokensBySeat.TryRemove(key, out PlayerSessionToken? existing))
            {
                _tokensByValue.TryRemove(existing.Token, out _);
            }
        }
    }

    private static string SeatKey(string roomCode, string playerId) => $"{roomCode}:{playerId}";
}
