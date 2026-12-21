// ============================================================================
// Làng Nghề — Shared Game Store (Real SignalR Backend + Preview Fallback)
// ============================================================================

import { useSyncExternalStore } from 'react';
import { PlayerViewDto } from '../types/game';
import {
  AddBotToRoomRequestDto,
  ClientGameActionDto,
  CreateRoomRequestDto,
  GameEventDto,
  JoinRoomRequestDto,
  QuickMatchRequestDto,
  RoomLobbyDto,
  ServerErrorDto,
} from '../types/generated/dtos';
import { apiClient } from '../services/apiClient';
import {
  signalrClient,
  SignalRConnectionStatus,
} from '../services/signalrClient';
import { audioManager } from '../services/AudioManager';

export type GameMode = 'live' | 'preview';

export interface GameStoreState {
  mode: GameMode;
  connectionStatus: SignalRConnectionStatus;
  roomCode: string | null;
  playerId: string | null;
  sessionToken: string | null;
  activeLobby: RoomLobbyDto | null;
  liveView: PlayerViewDto | null;
  lastError: string | null;
  lastNotice: string | null;
  isBusy: boolean;
}

const initialState: GameStoreState = {
  mode: 'preview',
  connectionStatus: 'disconnected',
  roomCode: null,
  playerId: null,
  sessionToken: null,
  activeLobby: null,
  liveView: null,
  lastError: null,
  lastNotice: null,
  isBusy: false,
};

let state: GameStoreState = { ...initialState };
const listeners = new Set<() => void>();

function emit() {
  for (const listener of listeners) {
    listener();
  }
}

function setState(patch: Partial<GameStoreState>) {
  state = { ...state, ...patch };
  emit();
}

function triggerEventAudio(events: GameEventDto[]) {
  for (const ev of events) {
    const code = (ev.eventCode ?? '').toUpperCase();
    if (code.includes('VICTORY') || code.includes('WON') || code.includes('WIN')) {
      audioManager.playSfx('sfx-win');
      return;
    }
    if (code.includes('NUOCLON') || code.includes('NUOC_LON') || code.includes('FLOOD')) {
      audioManager.playSfx('sfx-flood');
      return;
    }
    if (code.includes('DICE') || code.includes('ROLL')) {
      audioManager.playSfx('sfx-dice');
      return;
    }
    if (
      code.includes('BUILD') ||
      code.includes('BUILT') ||
      code.includes('PLACE') ||
      code.includes('CRAFT') ||
      code.includes('UPGRADE') ||
      code.includes('UPGRADED') ||
      code.includes('ATTACH') ||
      code.includes('ATTACHED') ||
      code.includes('TRADE')
    ) {
      audioManager.playSfx('sfx-build');
      return;
    }
  }
}

let signalrInitialized = false;
function ensureSignalRSubscription() {
  if (signalrInitialized) return;
  signalrInitialized = true;

  signalrClient.subscribe({
    onStatusChanged: (connectionStatus) => {
      setState({ connectionStatus });
    },
    onPlayerViewUpdated: (view) => {
      if (!state.roomCode) return;
      if (view.roomCode && view.roomCode !== state.roomCode) return;
      if (state.playerId && view.myPlayerId && view.myPlayerId !== state.playerId) return;
      setState({
        mode: 'live',
        liveView: view,
        roomCode: view.roomCode || state.roomCode,
        playerId: view.myPlayerId || state.playerId,
        lastError: null,
      });
    },
    onRoomLobbyUpdated: (lobby) => {
      if (!state.roomCode) return;
      if (lobby.roomCode && lobby.roomCode !== state.roomCode) return;
      setState({
        activeLobby: lobby,
        roomCode: lobby.roomCode || state.roomCode,
        lastError: null,
      });
    },
    onGameEventsReceived: (events) => {
      triggerEventAudio(events);
    },
    onErrorReceived: (err: ServerErrorDto) => {
      setState({ lastError: err.message || err.code });
    },
  });
}

export const gameStoreActions = {
  /** Disconnect from any active SignalR room and reset live game/lobby state cleanly.
   *  If currently seated in a Waiting room, first removes the seat on the server so no ghost room lingers. */
  async leaveActiveGame(): Promise<void> {
    const waitingCode = state.roomCode;
    const waitingPlayerId = state.playerId;
    const waitingToken = state.sessionToken;
    const shouldRemoveWaitingSeat = Boolean(
      waitingCode &&
        waitingPlayerId &&
        (state.activeLobby?.status === 'Waiting' || !state.liveView)
    );

    // Immediately clear local state BEFORE awaiting server DELETE so late SignalR
    // RoomLobbyUpdated broadcasts are ignored by the roomCode guard.
    setState({
      mode: 'preview',
      roomCode: null,
      playerId: null,
      sessionToken: null,
      activeLobby: null,
      liveView: null,
      lastError: null,
      lastNotice: null,
    });

    if (shouldRemoveWaitingSeat && waitingCode && waitingPlayerId) {
      apiClient.setSessionToken(waitingToken);
      try {
        await apiClient.removeSeatFromRoom(waitingCode, waitingPlayerId, waitingPlayerId);
      } catch (err) {
        console.warn('[useGameStore] Failed to remove waiting seat on server:', err);
      }
    }

    apiClient.setSessionToken(null);
    await signalrClient.disconnect();
  },

  /** Create a room on LangNghe.Server and immediately join via SignalR */
  async startLiveRoom(
    req: CreateRoomRequestDto
  ): Promise<{ ok: boolean; roomCode?: string; error?: string }> {
    ensureSignalRSubscription();
    await this.leaveActiveGame();
    setState({ isBusy: true, lastError: null, lastNotice: null });
    try {
      const session = await apiClient.createRoom(req);
      const token = session.token ?? null;
      apiClient.setSessionToken(token);
      let view = session.view ?? null;
      let lobby = session.lobby ?? null;

      if (req.autoStart && session.status === 'Waiting') {
        const started = await apiClient.startRoom(session.roomCode, session.playerId);
        if (started.view) {
          view = started.view;
        }
        if (started.lobby) {
          lobby = started.lobby;
        }
      }

      if (!view) {
        try {
          view = await apiClient.getRoomState(session.roomCode, session.playerId);
        } catch (err) {
          console.warn('[useGameStore] Initial getRoomState deferred to SignalR:', err);
        }
      }

      // Set roomCode/playerId BEFORE JoinRoom so incoming SignalR updates pass the room guard
      setState({
        mode: 'live',
        roomCode: session.roomCode,
        playerId: session.playerId,
        sessionToken: token,
        activeLobby: lobby,
        liveView: view,
      });

      const joined = await signalrClient.joinRoom(session.roomCode, session.playerId, token);
      setState({
        isBusy: false,
        lastNotice: joined
          ? `Đã kết nối phòng ${session.roomCode}`
          : `Đã tạo phòng ${session.roomCode} (đang kết nối lại SignalR...)`,
      });
      return { ok: true, roomCode: session.roomCode };
    } catch (err) {
      const msg = err instanceof Error ? err.message : 'Không kết nối được máy chủ.';
      apiClient.setSessionToken(null);
      setState({
        mode: 'preview',
        roomCode: null,
        playerId: null,
        sessionToken: null,
        activeLobby: null,
        liveView: null,
        isBusy: false,
        lastError: null,
        lastNotice: 'Máy chủ chưa chạy — đang dùng Chế độ thử ngoại tuyến.',
      });
      return { ok: false, error: msg };
    }
  },

  /** Create a real Waiting Room with 0 bots by default so real human players can join */
  async createWaitingRoom(
    req: Omit<CreateRoomRequestDto, 'autoStart' | 'botCount'> & { botCount?: number }
  ): Promise<{ ok: boolean; roomCode?: string; error?: string }> {
    ensureSignalRSubscription();
    await this.leaveActiveGame();
    setState({ isBusy: true, lastError: null, lastNotice: null });
    try {
      const session = await apiClient.createRoom({
        ...req,
        botCount: req.botCount ?? 0,
        autoStart: false,
      });
      const token = session.token ?? null;
      apiClient.setSessionToken(token);
      const lobby = session.lobby ?? (await apiClient.getRoomLobby(session.roomCode));
      setState({
        mode: 'live',
        roomCode: session.roomCode,
        playerId: session.playerId,
        sessionToken: token,
        activeLobby: lobby,
        liveView: null,
      });
      await signalrClient.joinRoom(session.roomCode, session.playerId, token);
      setState({
        isBusy: false,
        lastNotice: `Đã mở phòng chờ ${session.roomCode}. Chia sẻ mã để mời người chơi thật!`,
      });
      return { ok: true, roomCode: session.roomCode };
    } catch (err) {
      const msg = err instanceof Error ? err.message : 'Không thể tạo phòng chờ trên máy chủ.';
      apiClient.setSessionToken(null);
      setState({ isBusy: false, lastError: msg });
      return { ok: false, error: msg };
    }
  },

  /** Quick-match into an open public Waiting room (or create one if none exists) — 0 fake players */
  async quickMatch(
    req: QuickMatchRequestDto
  ): Promise<{ ok: boolean; roomCode?: string; status?: 'Waiting' | 'InGame' | 'Finished'; error?: string }> {
    ensureSignalRSubscription();
    await this.leaveActiveGame();
    setState({ isBusy: true, lastError: null, lastNotice: null });
    try {
      const session = await apiClient.quickMatch(req);
      const token = session.token ?? null;
      apiClient.setSessionToken(token);
      const lobby = session.lobby ?? (await apiClient.getRoomLobby(session.roomCode));
      setState({
        mode: 'live',
        roomCode: session.roomCode,
        playerId: session.playerId,
        sessionToken: token,
        activeLobby: lobby,
        liveView: session.view ?? null,
      });
      await signalrClient.joinRoom(session.roomCode, session.playerId, token);
      setState({
        isBusy: false,
        lastNotice: `Đã ghép vào bàn công khai ${session.roomCode} (${lobby.seats.length}/${lobby.maxPlayers} ghế).`,
      });
      return { ok: true, roomCode: session.roomCode, status: session.status };
    } catch (err) {
      const msg = err instanceof Error ? err.message : 'Không thể ghép ngẫu nhiên trên máy chủ.';
      apiClient.setSessionToken(null);
      setState({ isBusy: false, lastError: msg });
      return { ok: false, error: msg };
    }
  },

  /** Join an existing room by code via REST + SignalR (stays in Waiting Room if not started) */
  async joinLiveRoom(
    roomCode: string,
    req: JoinRoomRequestDto,
    autoStart = false
  ): Promise<{ ok: boolean; roomCode?: string; status?: 'Waiting' | 'InGame' | 'Finished'; error?: string }> {
    ensureSignalRSubscription();
    await this.leaveActiveGame();
    const cleanCode = roomCode.trim().replace(/^#/, '').toUpperCase();
    setState({ isBusy: true, lastError: null, lastNotice: null });
    try {
      const session = await apiClient.joinRoom(cleanCode, req);
      const token = session.token ?? null;
      apiClient.setSessionToken(token);
      let view = session.view ?? null;
      let status = session.status;
      let lobby = session.lobby ?? null;

      if (autoStart && status === 'Waiting') {
        try {
          const started = await apiClient.startRoom(session.roomCode, session.playerId);
          if (started.view) view = started.view;
          status = started.status;
          if (started.lobby) lobby = started.lobby;
        } catch (err) {
          console.warn('[useGameStore] Auto-start deferred while waiting for players:', err);
        }
      }

      if (!lobby) {
        try {
          lobby = await apiClient.getRoomLobby(session.roomCode);
        } catch (err) {
          console.warn('[useGameStore] Room lobby snapshot unavailable:', err);
        }
      }

      if (status !== 'Waiting' && !view) {
        try {
          view = await apiClient.getRoomState(session.roomCode, session.playerId);
        } catch (err) {
          console.warn('[useGameStore] Room state deferred to SignalR:', err);
        }
      }

      setState({
        mode: 'live',
        roomCode: session.roomCode,
        playerId: session.playerId,
        sessionToken: token,
        activeLobby: lobby,
        liveView: view,
      });
      await signalrClient.joinRoom(session.roomCode, session.playerId, token);
      setState({
        isBusy: false,
        lastNotice: `Đã vào phòng ${session.roomCode}`,
      });
      return { ok: true, roomCode: session.roomCode, status };
    } catch (err) {
      const msg = err instanceof Error ? err.message : 'Không thể vào phòng.';
      apiClient.setSessionToken(null);
      setState({
        isBusy: false,
        lastError: msg,
      });
      return { ok: false, error: msg };
    }
  },

  /** Host adds 1 Bot explicitly to the current Waiting Room */
  async addBotToWaitingRoom(req: AddBotToRoomRequestDto = {}): Promise<{ ok: boolean; error?: string }> {
    if (!state.roomCode || !state.playerId) return { ok: false, error: 'Chưa ở trong phòng chờ.' };
    try {
      setState({ lastError: null });
      const lobby = await apiClient.addBotToRoom(state.roomCode, state.playerId, req);
      setState({ activeLobby: lobby });
      return { ok: true };
    } catch (err) {
      const msg = err instanceof Error ? err.message : 'Không thể thêm Bot.';
      setState({ lastError: msg });
      return { ok: false, error: msg };
    }
  },

  /** Host removes a Bot/seat (or guest/host leaves their seat) in the current Waiting Room */
  async removeSeatFromWaitingRoom(targetPlayerId: string): Promise<{ ok: boolean; error?: string }> {
    if (!state.roomCode || !state.playerId) return { ok: false, error: 'Chưa ở trong phòng chờ.' };
    try {
      setState({ lastError: null });
      const lobby = await apiClient.removeSeatFromRoom(state.roomCode, state.playerId, targetPlayerId);
      if (targetPlayerId === state.playerId || !lobby) {
        setState({
          mode: 'preview',
          roomCode: null,
          playerId: null,
          sessionToken: null,
          activeLobby: null,
          liveView: null,
          lastError: null,
          lastNotice: null,
        });
        apiClient.setSessionToken(null);
        await signalrClient.disconnect();
      } else {
        setState({ activeLobby: lobby });
      }
      return { ok: true };
    } catch (err) {
      const msg = err instanceof Error ? err.message : 'Không thể gỡ ghế.';
      setState({ lastError: msg });
      return { ok: false, error: msg };
    }
  },

  /** Host starts the current Waiting Room match (broadcasts PlayerViewUpdated to all seated humans) */
  async startWaitingRoom(fillWithBots = false): Promise<{ ok: boolean; error?: string }> {
    if (!state.roomCode || !state.playerId) return { ok: false, error: 'Chưa ở trong phòng chờ.' };
    try {
      setState({ isBusy: true, lastError: null });
      const started = await apiClient.startRoom(state.roomCode, state.playerId, fillWithBots);
      setState({
        mode: 'live',
        activeLobby: started.lobby ?? state.activeLobby,
        liveView: started.view ?? state.liveView,
        isBusy: false,
      });
      return { ok: true };
    } catch (err) {
      const msg = err instanceof Error ? err.message : 'Không thể bắt đầu ván đấu.';
      setState({ isBusy: false, lastError: msg });
      return { ok: false, error: msg };
    }
  },

  /** Leave the current Waiting Room cleanly (works for both Host and Guest) */
  async leaveWaitingRoom(): Promise<void> {
    await this.leaveActiveGame();
  },

  /** Dispatch a player-initiated action to the server via SignalR */
  async sendAction(action: ClientGameActionDto): Promise<boolean> {
    if (state.mode !== 'live' || !state.roomCode) {
      return false;
    }
    try {
      setState({ lastError: null });
      await signalrClient.sendAction(state.roomCode, action);
      return true;
    } catch (err) {
      const msg = err instanceof Error ? err.message : 'Không gửi được hành động.';
      setState({ lastError: msg });
      return false;
    }
  },

  /** Update server bot speed multiplier (1x / 2x / 4x) */
  async setBotSpeed(speed: 1 | 2 | 4): Promise<void> {
    if (state.mode !== 'live' || !state.roomCode) return;
    try {
      await signalrClient.setBotSpeed(state.roomCode, speed);
    } catch (err) {
      console.warn('[useGameStore] Failed to update bot speed:', err);
    }
  },

  /** Save current match state to SQLite via /api/rooms/{code}/save */
  async saveGame(): Promise<boolean> {
    if (state.mode !== 'live' || !state.roomCode) return false;
    setState({ isBusy: true, lastError: null });
    try {
      const res = await apiClient.saveRoom(state.roomCode);
      setState({
        isBusy: false,
        lastNotice: `Đã lưu ván đấu (${res.saveId || state.roomCode}) vào cơ sở dữ liệu.`,
        lastError: null,
      });
      return true;
    } catch (err) {
      const msg = err instanceof Error ? err.message : 'Lỗi lưu ván đấu.';
      setState({ isBusy: false, lastError: msg });
      return false;
    }
  },

  /** Load saved match state from SQLite via /api/rooms/{code}/load */
  async loadGame(saveId?: string): Promise<boolean> {
    if (!state.roomCode) return false;
    setState({ isBusy: true, lastError: null });
    try {
      const res = await apiClient.loadRoom(
        state.roomCode,
        { saveId },
        state.playerId ?? undefined
      );
      const patch: Partial<GameStoreState> = {
        isBusy: false,
        lastNotice: `Đã tải lại trạng thái ván đấu cho phòng ${state.roomCode}.`,
        lastError: null,
      };
      if (res.lobby) {
        patch.activeLobby = res.lobby;
      }
      if (res.view && (!state.playerId || res.view.myPlayerId === state.playerId)) {
        patch.liveView = res.view;
        patch.mode = 'live';
      }
      setState(patch);
      return true;
    } catch (err) {
      const msg = err instanceof Error ? err.message : 'Lỗi tải ván đấu.';
      setState({ isBusy: false, lastError: msg });
      return false;
    }
  },

  /** Resume a persisted SQLite match into a brand-new room (survives full server restart!) */
  async resumeSavedGame(
    gameId: string
  ): Promise<{ ok: boolean; roomCode?: string; error?: string }> {
    ensureSignalRSubscription();
    await this.leaveActiveGame();
    setState({ isBusy: true, lastError: null, lastNotice: null });
    try {
      const session = await apiClient.resumeSave(gameId);
      const token = session.token ?? null;
      apiClient.setSessionToken(token);

      setState({
        mode: 'live',
        roomCode: session.roomCode,
        playerId: session.playerId,
        sessionToken: token,
        activeLobby: session.lobby ?? null,
        liveView: session.view ?? null,
      });

      const joined = await signalrClient.joinRoom(session.roomCode, session.playerId, token);
      setState({
        isBusy: false,
        lastNotice: joined
          ? `Đã khôi phục ván đấu (${gameId}) tại phòng ${session.roomCode}.`
          : `Đã khôi phục ván đấu tại phòng ${session.roomCode} (đang kết nối lại SignalR...).`,
      });
      return { ok: true, roomCode: session.roomCode };
    } catch (err) {
      const msg = err instanceof Error ? err.message : 'Không thể tiếp tục ván đã lưu.';
      apiClient.setSessionToken(null);
      setState({
        isBusy: false,
        lastError: msg,
      });
      return { ok: false, error: msg };
    }
  },

  enterPreviewMode() {
    setState({ mode: 'preview', lastError: null });
  },

  resumeLiveMode() {
    if (state.liveView && state.roomCode) {
      setState({ mode: 'live', lastError: null });
    }
  },

  clearError() {
    setState({ lastError: null });
  },

  clearNotice() {
    setState({ lastNotice: null });
  },
};

export function useGameStore() {
  const snapshot = useSyncExternalStore(
    (callback) => {
      listeners.add(callback);
      return () => listeners.delete(callback);
    },
    () => state,
    () => state
  );

  return {
    ...snapshot,
    ...gameStoreActions,
  };
}
