// ============================================================================
// Làng Nghề — REST API Client (/api/rooms, /api/stats, /api/replays)
// ============================================================================

import { PlayerViewDto, RoomListingDto } from '../types/game';
import {
  AddBotToRoomRequestDto,
  CreateRoomRequestDto,
  JoinRoomRequestDto,
  LoadGameRequestDto,
  QuickMatchRequestDto,
  ReplayDetailDto,
  ReplaySummaryDto,
  RoomLobbyDto,
  RoomSessionResponseDto,
  RuleVariantDto,
  SavedGameSummaryDto,
  SaveGameResponseDto,
  StatsResponseDto,
} from '../types/generated/dtos';

const DEFAULT_TIMEOUT_MS = 6000;

let sessionToken: string | null = null;

async function fetchJson<T>(
  url: string,
  options: RequestInit = {},
  timeoutMs = DEFAULT_TIMEOUT_MS
): Promise<T> {
  const controller = new AbortController();
  const timer = window.setTimeout(() => controller.abort(), timeoutMs);
  try {
    const authHeaders: Record<string, string> = sessionToken
      ? { 'X-Session-Token': sessionToken }
      : {};
    const res = await fetch(url, {
      ...options,
      signal: controller.signal,
      headers: {
        'Content-Type': 'application/json',
        ...authHeaders,
        ...(options.headers ?? {}),
      },
    });
    if (!res.ok) {
      let detail = `HTTP ${res.status}`;
      try {
        const errBody = (await res.json()) as { message?: string; error?: string };
        if (errBody.message || errBody.error) {
          detail = errBody.message ?? errBody.error ?? detail;
        }
      } catch (parseErr) {
        console.warn('[apiClient] Failed to parse error response body:', parseErr);
      }
      throw new Error(detail);
    }
    if (res.status === 204) {
      return undefined as T;
    }
    const text = await res.text();
    if (!text) {
      return undefined as T;
    }
    return JSON.parse(text) as T;
  } finally {
    window.clearTimeout(timer);
  }
}

export const apiClient = {
  setSessionToken(token: string | null) {
    sessionToken = token;
  },
  /** GET /api/rooms */
  listRooms(): Promise<RoomListingDto[]> {
    return fetchJson<RoomListingDto[]>('/api/rooms', { method: 'GET' });
  },

  /** POST /api/rooms */
  createRoom(req: CreateRoomRequestDto): Promise<RoomSessionResponseDto> {
    return fetchJson<RoomSessionResponseDto>('/api/rooms', {
      method: 'POST',
      body: JSON.stringify(req),
    });
  },

  /** POST /api/rooms/quick-match */
  quickMatch(req: QuickMatchRequestDto): Promise<RoomSessionResponseDto> {
    return fetchJson<RoomSessionResponseDto>('/api/rooms/quick-match', {
      method: 'POST',
      body: JSON.stringify(req),
    });
  },

  /** GET /api/rooms/{code}/lobby */
  getRoomLobby(roomCode: string): Promise<RoomLobbyDto> {
    return fetchJson<RoomLobbyDto>(
      `/api/rooms/${encodeURIComponent(roomCode)}/lobby`,
      { method: 'GET' }
    );
  },

  /** POST /api/rooms/{code}/join */
  joinRoom(
    roomCode: string,
    req: JoinRoomRequestDto
  ): Promise<RoomSessionResponseDto> {
    return fetchJson<RoomSessionResponseDto>(
      `/api/rooms/${encodeURIComponent(roomCode)}/join`,
      {
        method: 'POST',
        body: JSON.stringify(req),
      }
    );
  },

  /** POST /api/rooms/{code}/bots?playerId=... */
  addBotToRoom(
    roomCode: string,
    playerId: string,
    req: AddBotToRoomRequestDto = {}
  ): Promise<RoomLobbyDto> {
    return fetchJson<RoomLobbyDto>(
      `/api/rooms/${encodeURIComponent(roomCode)}/bots?playerId=${encodeURIComponent(playerId)}`,
      {
        method: 'POST',
        body: JSON.stringify(req),
      }
    );
  },

  /** DELETE /api/rooms/{code}/seats/{targetPlayerId}?playerId=... */
  removeSeatFromRoom(
    roomCode: string,
    playerId: string,
    targetPlayerId: string
  ): Promise<RoomLobbyDto | undefined> {
    return fetchJson<RoomLobbyDto | undefined>(
      `/api/rooms/${encodeURIComponent(roomCode)}/seats/${encodeURIComponent(targetPlayerId)}?playerId=${encodeURIComponent(playerId)}`,
      { method: 'DELETE' }
    );
  },

  /** POST /api/rooms/{code}/start */
  startRoom(
    roomCode: string,
    playerId?: string,
    fillWithBots = false
  ): Promise<RoomSessionResponseDto> {
    const params = new URLSearchParams();
    if (playerId) params.set('playerId', playerId);
    if (fillWithBots) params.set('fillWithBots', 'true');
    const qs = params.toString() ? `?${params.toString()}` : '';
    return fetchJson<RoomSessionResponseDto>(
      `/api/rooms/${encodeURIComponent(roomCode)}/start${qs}`,
      { method: 'POST' }
    );
  },

  /** GET /api/rooms/{code}/state?playerId=... */
  getRoomState(roomCode: string, playerId: string): Promise<PlayerViewDto> {
    return fetchJson<PlayerViewDto>(
      `/api/rooms/${encodeURIComponent(roomCode)}/state?playerId=${encodeURIComponent(playerId)}`,
      { method: 'GET' }
    );
  },

  /** POST /api/rooms/{code}/save */
  saveRoom(roomCode: string): Promise<SaveGameResponseDto> {
    return fetchJson<SaveGameResponseDto>(
      `/api/rooms/${encodeURIComponent(roomCode)}/save`,
      { method: 'POST' }
    );
  },

  /** POST /api/rooms/{code}/load?playerId=... */
  loadRoom(
    roomCode: string,
    req: LoadGameRequestDto = {},
    playerId?: string
  ): Promise<RoomSessionResponseDto> {
    const qs = playerId ? `?playerId=${encodeURIComponent(playerId)}` : '';
    return fetchJson<RoomSessionResponseDto>(
      `/api/rooms/${encodeURIComponent(roomCode)}/load${qs}`,
      {
        method: 'POST',
        body: JSON.stringify(req),
      }
    );
  },

  /** GET /api/configs */
  listConfigs(): Promise<RuleVariantDto[]> {
    return fetchJson<RuleVariantDto[]>('/api/configs', { method: 'GET' });
  },

  /** GET /api/saves */
  listSaves(limit = 20): Promise<SavedGameSummaryDto[]> {
    return fetchJson<SavedGameSummaryDto[]>(`/api/saves?limit=${encodeURIComponent(String(limit))}`, {
      method: 'GET',
    });
  },

  /** POST /api/saves/{gameId}/resume */
  resumeSave(gameId: string): Promise<RoomSessionResponseDto> {
    return fetchJson<RoomSessionResponseDto>(
      `/api/saves/${encodeURIComponent(gameId)}/resume`,
      { method: 'POST' }
    );
  },

  /** GET /api/stats */
  getStats(): Promise<StatsResponseDto> {
    return fetchJson<StatsResponseDto>('/api/stats', { method: 'GET' });
  },

  /** GET /api/replays */
  listReplays(): Promise<ReplaySummaryDto[]> {
    return fetchJson<ReplaySummaryDto[]>('/api/replays', { method: 'GET' });
  },

  /** GET /api/replays/{gameId} */
  getReplay(gameId: string): Promise<ReplayDetailDto> {
    return fetchJson<ReplayDetailDto>(
      `/api/replays/${encodeURIComponent(gameId)}`,
      { method: 'GET' }
    );
  },
};
