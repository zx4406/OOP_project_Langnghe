// ============================================================================
// Làng Nghề — Real SignalR Hub Client (/hubs/game)
// ============================================================================

import * as signalR from '@microsoft/signalr';
import { PlayerViewDto } from '../types/game';
import {
  ClientGameActionDto,
  GameEventDto,
  RoomLobbyDto,
  ServerErrorDto,
} from '../types/generated/dtos';

export type SignalRConnectionStatus =
  | 'disconnected'
  | 'connecting'
  | 'connected'
  | 'reconnecting';

export interface SignalREventHandlers {
  onPlayerViewUpdated?: (view: PlayerViewDto) => void;
  onRoomLobbyUpdated?: (lobby: RoomLobbyDto) => void;
  onGameEventsReceived?: (events: GameEventDto[]) => void;
  onErrorReceived?: (error: ServerErrorDto) => void;
  onStatusChanged?: (status: SignalRConnectionStatus) => void;
}

class GameSignalRClient {
  private connection: signalR.HubConnection | null = null;
  private connectPromise: Promise<boolean> | null = null;
  private status: SignalRConnectionStatus = 'disconnected';
  private handlers: Set<SignalREventHandlers> = new Set();
  private activeRoom: { roomCode: string; playerId: string; token?: string | null } | null = null;

  public getStatus(): SignalRConnectionStatus {
    return this.status;
  }

  public subscribe(handler: SignalREventHandlers): () => void {
    this.handlers.add(handler);
    handler.onStatusChanged?.(this.status);
    return () => {
      this.handlers.delete(handler);
    };
  }

  private setStatus(next: SignalRConnectionStatus) {
    this.status = next;
    for (const h of this.handlers) {
      h.onStatusChanged?.(next);
    }
  }

  private ensureConnection(): signalR.HubConnection {
    if (this.connection) {
      return this.connection;
    }

    const conn = new signalR.HubConnectionBuilder()
      .withUrl('/hubs/game')
      .withAutomaticReconnect([0, 1500, 3000, 6000])
      .configureLogging(signalR.LogLevel.Warning)
      .build();

    conn.on('PlayerViewUpdated', (view: PlayerViewDto) => {
      for (const h of this.handlers) {
        h.onPlayerViewUpdated?.(view);
      }
    });

    conn.on('RoomLobbyUpdated', (lobby: RoomLobbyDto) => {
      for (const h of this.handlers) {
        h.onRoomLobbyUpdated?.(lobby);
      }
    });

    conn.on('GameEventsReceived', (events: GameEventDto[]) => {
      const list = Array.isArray(events) ? events : events ? [events] : [];
      for (const h of this.handlers) {
        h.onGameEventsReceived?.(list);
      }
    });

    conn.on('ErrorReceived', (err: ServerErrorDto | string) => {
      const normalized: ServerErrorDto =
        typeof err === 'string'
          ? { code: 'SERVER_ERROR', message: err }
          : err ?? { code: 'SERVER_ERROR', message: 'Lỗi không xác định từ máy chủ.' };
      for (const h of this.handlers) {
        h.onErrorReceived?.(normalized);
      }
    });

    conn.onreconnecting(() => {
      this.setStatus('reconnecting');
    });

    conn.onreconnected(async () => {
      this.setStatus('connected');
      if (this.activeRoom) {
        try {
          await conn.invoke(
            'JoinRoom',
            this.activeRoom.roomCode,
            this.activeRoom.playerId,
            this.activeRoom.token ?? null
          );
        } catch (err) {
          console.warn('[signalrClient] Re-join room after reconnect failed:', err);
        }
      }
    });

    conn.onclose(() => {
      this.connectPromise = null;
      this.setStatus('disconnected');
    });

    this.connection = conn;
    return conn;
  }

  public async connect(): Promise<boolean> {
    const conn = this.ensureConnection();
    if (conn.state === signalR.HubConnectionState.Connected) {
      this.setStatus('connected');
      return true;
    }
    if (this.connectPromise) {
      return this.connectPromise;
    }
    this.connectPromise = (async () => {
      try {
        this.setStatus('connecting');
        await conn.start();
        this.setStatus('connected');
        return true;
      } catch (err) {
        console.warn('[signalrClient] SignalR connection failed:', err);
        this.setStatus('disconnected');
        return false;
      } finally {
        this.connectPromise = null;
      }
    })();
    return this.connectPromise;
  }

  public async disconnect(): Promise<void> {
    this.activeRoom = null;
    this.connectPromise = null;
    if (!this.connection) return;
    try {
      if (this.connection.state !== signalR.HubConnectionState.Disconnected) {
        await this.connection.stop();
      }
    } finally {
      this.setStatus('disconnected');
    }
  }

  public async joinRoom(
    roomCode: string,
    playerId: string,
    token?: string | null
  ): Promise<boolean> {
    const ok = await this.connect();
    if (!ok || !this.connection) return false;
    this.activeRoom = { roomCode, playerId, token: token ?? null };
    await this.connection.invoke('JoinRoom', roomCode, playerId, token ?? null);
    return true;
  }

  public async sendAction(
    roomCode: string,
    action: ClientGameActionDto
  ): Promise<void> {
    if (
      !this.connection ||
      this.connection.state !== signalR.HubConnectionState.Connected
    ) {
      const ok = await this.connect();
      if (!ok || !this.connection) {
        throw new Error('Không kết nối được tới máy chủ SignalR.');
      }
      if (this.activeRoom) {
        await this.connection.invoke(
          'JoinRoom',
          this.activeRoom.roomCode,
          this.activeRoom.playerId,
          this.activeRoom.token ?? null
        );
      }
    }
    await this.connection.invoke('SubmitAction', roomCode, action);
  }

  public async setBotSpeed(roomCode: string, speed: 1 | 2 | 4): Promise<void> {
    if (
      !this.connection ||
      this.connection.state !== signalR.HubConnectionState.Connected
    ) {
      return;
    }
    await this.connection.invoke('SetBotSpeed', roomCode, speed);
  }
}

export const signalrClient = new GameSignalRClient();
