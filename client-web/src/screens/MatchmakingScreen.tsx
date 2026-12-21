// ============================================================================
// Làng Nghề — Phòng Chờ PvP Trực Tuyến Thời Gian Thực (MatchmakingScreen)
// 100% Real Server Rooms & SignalR Lobby (0 mock players, 0 auto-stuffed bots)
// ============================================================================

import React, { useCallback, useEffect, useState } from 'react';
import {
  BarChart3,
  BookOpen,
  Bot,
  Check,
  Copy,
  Crown,
  Film,
  Globe,
  Home,
  KeyRound,
  Lock,
  LogOut,
  Moon,
  Play,
  Plus,
  RefreshCw,
  Shuffle,
  SlidersHorizontal,
  Sun,
  Swords,
  Trash2,
  Users,
  Wifi,
  X,
} from 'lucide-react';
import {
  BotDifficulty,
  ClanId,
  RoomListingDto,
  ScreenId,
  ThemeMode,
} from '../types/game';
import { CreateRoomRequestDto } from '../types/generated/dtos';
import { apiClient } from '../services/apiClient';
import { gameStoreActions, useGameStore } from '../store/useGameStore';
import { CLANS_METADATA } from '../data/mockStates';
import { PieceIcon } from '../components/shared/ResourceIcons';
import { audioManager } from '../services/AudioManager';
import './TitleLobbyScreen.css';
import './MatchmakingScreen.css';

export interface MatchmakingScreenProps {
  theme: ThemeMode;
  playerName?: string;
  selectedClan?: ClanId;
  initialQueueState?: 'idle' | 'searching' | 'found';
  onChangeClan?: (clan: ClanId) => void;
  onToggleTheme: () => void;
  onStartGame: (scenario?: string, liveConfig?: Partial<CreateRoomRequestDto>) => void;
  onNavigate: (screen: ScreenId) => void;
}

type TimerPreset = 'standard' | 'blitz' | 'relaxed';

const CLAN_KEYS: ClanId[] = ['LyTruong', 'ThuongLai', 'ThoCa', 'ChaiLuoi', 'TamTang'];

const TIMER_LABELS: Record<TimerPreset, string> = {
  standard: '60/90/30s (Chuẩn)',
  blitz: '45/60/25s (Nhanh)',
  relaxed: '90/120/45s (Chậm)',
};

const DIFFICULTY_LABELS: Record<BotDifficulty, string> = {
  De: 'Dễ',
  Thuong: 'Thường',
  Kho: 'Khó',
};

function getInitials(name: string): string {
  return (
    name
      .trim()
      .split(/\s+/)
      .filter(Boolean)
      .slice(0, 2)
      .map((w) => w[0]?.toUpperCase() ?? '')
      .join('') || 'NT'
  );
}

export const MatchmakingScreen: React.FC<MatchmakingScreenProps> = ({
  theme,
  playerName = '',
  selectedClan = 'ThoCa',
  onChangeClan,
  onToggleTheme,
  onStartGame,
  onNavigate,
}) => {
  const store = useGameStore();
  const { activeLobby, playerId, liveView, connectionStatus, lastError, isBusy } = store;

  // Create Waiting Room settings (always 0 bots by default!)
  const [roomNameInput, setRoomNameInput] = useState('');
  const [seatTarget, setSeatTarget] = useState<3 | 4>(4);
  const [configVariant, setConfigVariant] = useState<'default' | 'fast' | 'long'>('default');
  const [timerPreset, setTimerPreset] = useState<TimerPreset>('standard');
  const [clanPref, setClanPref] = useState<ClanId>(selectedClan);
  const [allowBotTakeover, setAllowBotTakeover] = useState(true);
  const [isPrivateRoom, setIsPrivateRoom] = useState(false);
  const [showSettingsModal, setShowSettingsModal] = useState(false);

  // Waiting room controls
  const [botDiffToAdd, setBotDiffToAdd] = useState<BotDifficulty>('Thuong');
  const [copied, setCopied] = useState(false);
  const [joinCodeInput, setJoinCodeInput] = useState('');
  const [localError, setLocalError] = useState<string | null>(null);

  // Real server rooms list (/api/rooms)
  const [openRooms, setOpenRooms] = useState<RoomListingDto[]>([]);
  const [loadingRooms, setLoadingRooms] = useState(false);

  useEffect(() => {
    setClanPref(selectedClan);
  }, [selectedClan]);

  // Automatically enter GameScreen as soon as SignalR delivers live PlayerViewUpdated
  useEffect(() => {
    if (liveView && activeLobby && liveView.roomCode === activeLobby.roomCode) {
      onStartGame('live');
    }
  }, [liveView, activeLobby, onStartGame]);

  const refreshOpenRooms = useCallback(async () => {
    setLoadingRooms(true);
    try {
      const list = await apiClient.listRooms();
      const publicWaiting = (Array.isArray(list) ? list : []).filter(
        (r) => r.status === 'Waiting' && !r.isPrivate
      );
      setOpenRooms(publicWaiting);
    } catch (err) {
      console.warn('[MatchmakingScreen] Failed to refresh open rooms:', err);
      setOpenRooms([]);
    } finally {
      setLoadingRooms(false);
    }
  }, []);

  useEffect(() => {
    if (!activeLobby) {
      void refreshOpenRooms();
    }
  }, [activeLobby, refreshOpenRooms]);

  const timerValues =
    timerPreset === 'blitz'
      ? { trade: 45, build: 60, discard: 25 }
      : timerPreset === 'relaxed'
      ? { trade: 90, build: 120, discard: 45 }
      : { trade: 60, build: 90, discard: 30 };

  const handleCreateWaitingRoom = async (privateOverride?: boolean) => {
    const createPrivate = privateOverride ?? isPrivateRoom;
    setLocalError(null);
    audioManager.playSfx('sfx-build');
    const res = await gameStoreActions.createWaitingRoom({
      roomName: roomNameInput.trim() || undefined,
      playerName: playerName.trim() || undefined,
      clanId: clanPref,
      maxPlayers: seatTarget,
      botCount: 0,
      botDifficulty: 'Thuong',
      timers: timerValues,
      allowBotTakeover,
      configVariant,
      isPrivate: createPrivate,
      isQuickMatch: false,
    });
    if (!res.ok) {
      setLocalError(res.error || 'Không thể tạo phòng chờ trên máy chủ.');
    }
  };

  const handleQuickMatch = async () => {
    setLocalError(null);
    audioManager.playSfx('sfx-build');
    const res = await gameStoreActions.quickMatch({
      playerName: playerName.trim() || undefined,
      clanId: clanPref,
      maxPlayers: seatTarget,
      configVariant,
    });
    if (!res.ok) {
      setLocalError(res.error || 'Không thể ghép ngẫu nhiên trên máy chủ.');
    }
  };

  const handleJoinByCode = async (e: React.FormEvent) => {
    e.preventDefault();
    const code = joinCodeInput.trim();
    if (!code) return;
    setLocalError(null);
    const res = await gameStoreActions.joinLiveRoom(
      code,
      { playerName: playerName.trim() || undefined, clanId: clanPref },
      false
    );
    if (!res.ok) {
      setLocalError(res.error || `Không tìm thấy phòng ${code}.`);
      return;
    }
    setJoinCodeInput('');
    if (res.status && res.status !== 'Waiting') {
      onStartGame('live');
    }
  };

  const handleJoinListedRoom = async (roomCode: string) => {
    setLocalError(null);
    const res = await gameStoreActions.joinLiveRoom(
      roomCode,
      { playerName: playerName.trim() || undefined, clanId: clanPref },
      false
    );
    if (!res.ok) {
      setLocalError(res.error || `Không thể vào phòng ${roomCode}.`);
      void refreshOpenRooms();
      return;
    }
    if (res.status && res.status !== 'Waiting') {
      onStartGame('live');
    }
  };

  const handleCopyCode = () => {
    if (!activeLobby) return;
    setCopied(true);
    if (navigator.clipboard) void navigator.clipboard.writeText(activeLobby.roomCode);
    window.setTimeout(() => setCopied(false), 1800);
  };

  const handleAddBot = async () => {
    setLocalError(null);
    const res = await gameStoreActions.addBotToWaitingRoom({ difficulty: botDiffToAdd });
    if (!res.ok) {
      setLocalError(res.error || 'Không thể thêm Bot.');
    }
  };

  const handleRemoveSeat = async (targetId: string) => {
    setLocalError(null);
    const res = await gameStoreActions.removeSeatFromWaitingRoom(targetId);
    if (!res.ok) {
      setLocalError(res.error || 'Không thể gỡ ghế.');
    }
  };

  const handleStartMatch = async () => {
    setLocalError(null);
    audioManager.playSfx('sfx-win');
    const res = await gameStoreActions.startWaitingRoom(false);
    if (!res.ok) {
      setLocalError(res.error || 'Chưa đủ điều kiện bắt đầu ván đấu.');
      return;
    }
    onStartGame('live');
  };

  const handleLeaveRoom = async () => {
    setLocalError(null);
    await gameStoreActions.leaveWaitingRoom();
    await refreshOpenRooms();
  };

  const isHost = Boolean(activeLobby && playerId && activeLobby.hostPlayerId === playerId);
  const canStart = Boolean(activeLobby && activeLobby.seats.length >= 3);
  const publicWaitingRooms = openRooms.filter((r) => r.status === 'Waiting' && !r.isPrivate);
  const waitingRoomsCount = publicWaitingRooms.length;
  const displayedError = localError || lastError;

  return (
    <div className="screen-shell">
      <header className="paper-top-nav">
        <button type="button" className="brand-lockup" onClick={() => onNavigate('lobby')}>
          <span className="brand-crest" aria-hidden="true">
            <PieceIcon kind="Dinh" size={22} color="#FFF8EB" />
          </span>
          <span>
            <div className="brand-title">Làng Nghề</div>
            <div className="brand-sub">Chế Độ PvP · Phòng Chờ Người Chơi Thật</div>
          </span>
        </button>

        <nav className="nav-pills" aria-label="Điều hướng chính">
          <button type="button" className="nav-pill" onClick={() => onNavigate('lobby')}>
            <Home size={15} /> Sảnh chính
          </button>
          <button type="button" className="nav-pill active" onClick={() => onNavigate('matchmaking')}>
            <Globe size={15} /> PvP
          </button>
          <button type="button" className="nav-pill" onClick={() => onNavigate('guide')}>
            <BookOpen size={15} /> Hướng dẫn chơi
          </button>
          <button type="button" className="nav-pill" onClick={() => onStartGame('normal')}>
            <Swords size={15} /> PvE
          </button>
          <button type="button" className="nav-pill" onClick={() => onNavigate('replay')}>
            <Film size={15} /> Phát lại
          </button>
          <button type="button" className="nav-pill" onClick={() => onNavigate('stats')}>
            <BarChart3 size={15} /> Xếp hạng
          </button>
        </nav>

        <div className="nav-actions">
          <button type="button" className="theme-toggle" onClick={onToggleTheme}>
            <span className={`theme-toggle-opt ${theme === 'paper' ? 'is-on' : ''}`}>
              <Sun size={13} /> Giấy Dó
            </span>
            <span className={`theme-toggle-opt ${theme === 'wood' ? 'is-on' : ''}`}>
              <Moon size={13} /> Gỗ Cổ
            </span>
          </button>
        </div>
      </header>

      <main className="mm-container" style={{ maxWidth: 1280, gap: 20 }}>
        {/* Live Server Status Strip (100% real metrics, zero fake online count) */}
        <div className="mm-status-strip" style={{ padding: '10px 18px' }}>
          <div className="mm-status-left">
            <span className="mm-live-dot" />
            <strong style={{ fontSize: 14 }}>
              {activeLobby
                ? `${activeLobby.isPrivate ? 'Phòng riêng tư' : activeLobby.isQuickMatch ? 'Phòng ghép ngẫu nhiên' : 'Phòng công khai'} ${activeLobby.roomCode} · ${activeLobby.roomName}`
                : 'Sảnh Phòng Chờ PvP · Ghép ngẫu nhiên hoặc tạo phòng công khai / riêng tư'}
            </strong>
          </div>
          <div className="mm-status-metrics">
            <span className="mm-metric-pill">
              <Users size={13} color="#4ADE80" />{' '}
              {activeLobby
                ? `${activeLobby.seats.length}/${activeLobby.maxPlayers} ghế`
                : `${waitingRoomsCount} phòng công khai đang chờ`}
            </span>
            <span className="mm-metric-pill">
              <Wifi size={13} color={connectionStatus === 'connected' ? '#4ADE80' : '#FBBF24'} />{' '}
              {connectionStatus === 'connected'
                ? 'SignalR đã kết nối'
                : activeLobby
                ? 'Đang đồng bộ...'
                : 'Máy chủ sẵn sàng'}
            </span>
          </div>
        </div>

        {displayedError && (
          <div
            className="lobby-feedback-strip"
            style={{
              background: 'var(--accent-son-soft)',
              color: 'var(--accent-son)',
              borderColor: 'var(--accent-son)',
            }}
          >
            <span>{displayedError}</span>
            <button
              type="button"
              className="btn btn-ghost"
              style={{ padding: '2px 6px' }}
              onClick={() => {
                setLocalError(null);
                gameStoreActions.clearError();
              }}
            >
              <X size={13} />
            </button>
          </div>
        )}

        {activeLobby ? (
          /* ==================== ACTIVE REAL WAITING ROOM ==================== */
          <div className="mm-layout">
            <div className="mm-main-col" style={{ gap: 18 }}>
              {/* Shareable Room Code Box */}
              <div className="mm-code-box">
                <div>
                  <div style={{ display: 'flex', alignItems: 'center', gap: 8, flexWrap: 'wrap' }}>
                    <span style={{ fontSize: 11.5, fontWeight: 700, color: 'var(--ink-secondary)' }}>
                      MÃ PHÒNG CHỜ — CHIA SẺ ĐỂ NGƯỜI CHƠI THẬT THAM GIA
                    </span>
                    <span
                      className="badge"
                      style={
                        activeLobby.isPrivate
                          ? { background: 'var(--accent-vang-soft)', color: 'var(--accent-vang)' }
                          : activeLobby.isQuickMatch
                          ? { background: 'var(--accent-cham-soft)', color: 'var(--accent-cham)' }
                          : { background: 'var(--accent-tre-soft)', color: 'var(--accent-tre)' }
                      }
                    >
                      {activeLobby.isPrivate ? (
                        <>
                          <Lock size={11} /> Riêng tư · Ẩn danh sách
                        </>
                      ) : activeLobby.isQuickMatch ? (
                        <>
                          <Shuffle size={11} /> Ghép ngẫu nhiên · Công khai
                        </>
                      ) : (
                        <>
                          <Globe size={11} /> Công khai
                        </>
                      )}
                    </span>
                  </div>
                  <div className="mm-code-value">{activeLobby.roomCode}</div>
                  <div style={{ fontSize: 12, color: 'var(--ink-muted)', marginTop: 2 }}>
                    Bộ luật:{' '}
                    {activeLobby.victoryPointsToWin === 8
                      ? 'Chơi nhanh · 8đ'
                      : activeLobby.victoryPointsToWin === 12
                        ? 'Chơi dài · 12đ'
                        : `Chuẩn · ${activeLobby.victoryPointsToWin ?? 10}đ`}{' '}
                    ·{' '}
                    Đồng hồ: {activeLobby.timers.trade}/{activeLobby.timers.build}/{activeLobby.timers.discard}s ·{' '}
                    {activeLobby.allowBotTakeover ? 'Cho phép Bot tiếp quản khi vắng' : 'Bỏ qua lượt khi vắng'}
                  </div>
                </div>
                <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
                  <button type="button" className="btn btn-bamboo" onClick={handleCopyCode}>
                    {copied ? <Check size={14} /> : <Copy size={14} />}
                    {copied ? 'Đã sao chép mã' : 'Sao chép mã phòng'}
                  </button>
                  <button type="button" className="btn btn-ghost" onClick={handleLeaveRoom}>
                    <LogOut size={14} /> Rời phòng
                  </button>
                </div>
              </div>

              {/* Real Seats Stage (Live via SignalR RoomLobbyUpdated) */}
              <section className={`mm-queue-stage ${canStart ? 'is-found' : 'is-searching'}`}>
                <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 12, flexWrap: 'wrap' }}>
                  <div>
                    <strong style={{ fontSize: 16 }}>
                      Danh sách người chơi trong phòng ({activeLobby.seats.length}/{activeLobby.maxPlayers})
                    </strong>
                    <div style={{ fontSize: 12.5, color: 'var(--ink-secondary)', marginTop: 3 }}>
                      {canStart
                        ? isHost
                          ? 'Đã đủ tối thiểu 3 người — bạn có thể bắt đầu ngay hoặc chờ thêm người vào ghế trống.'
                          : `Đang chờ chủ phòng (${activeLobby.hostName}) bấm Bắt đầu ván đấu...`
                        : `Cần tối thiểu 3 người chơi để bắt đầu (hiện có ${activeLobby.seats.length}/${activeLobby.maxPlayers}). Chia sẻ mã ${activeLobby.roomCode} cho người khác hoặc chủ phòng bấm "+ Thêm Bot".`}
                    </div>
                  </div>

                  {isHost && (
                    <div style={{ display: 'flex', gap: 8, alignItems: 'center', flexWrap: 'wrap' }}>
                      {activeLobby.seats.length < activeLobby.maxPlayers && (
                        <>
                          <select
                            aria-label="Độ khó Bot muốn thêm"
                            className="input-control"
                            style={{ width: 'auto', padding: '6px 10px', fontSize: 12.5 }}
                            value={botDiffToAdd}
                            onChange={(e) => setBotDiffToAdd(e.target.value as BotDifficulty)}
                          >
                            <option value="De">Bot Dễ</option>
                            <option value="Thuong">Bot Thường</option>
                            <option value="Kho">Bot Khó</option>
                          </select>
                          <button
                            type="button"
                            className="btn btn-ghost"
                            disabled={isBusy}
                            onClick={handleAddBot}
                          >
                            <Bot size={15} /> + Thêm Bot
                          </button>
                        </>
                      )}
                      <button
                        type="button"
                        className="btn btn-primary"
                        style={{ padding: '9px 18px', fontSize: 13.5 }}
                        disabled={!canStart || isBusy}
                        onClick={handleStartMatch}
                      >
                        <Play size={15} /> Bắt đầu ván đấu
                      </button>
                    </div>
                  )}
                </div>

                <div className="mm-seats-grid">
                  {Array.from({ length: activeLobby.maxPlayers }).map((_, idx) => {
                    const seat = activeLobby.seats[idx];
                    if (!seat) {
                      return (
                        <div className="mm-seat-card is-empty" key={`empty-${idx}`}>
                          <Users size={18} />
                          <span style={{ fontSize: 12.5, fontWeight: 700 }}>Ghế trống #{idx + 1}</span>
                          <span style={{ fontSize: 11, color: 'var(--ink-muted)', textAlign: 'center' }}>
                            Đang chờ người thật vào mã {activeLobby.roomCode}
                          </span>
                        </div>
                      );
                    }

                    const clan = CLANS_METADATA[seat.clanId];
                    const isMe = seat.playerId === playerId;
                    return (
                      <div key={seat.playerId} className={`mm-seat-card ${isMe ? 'is-ready' : ''}`}>
                        <div className="mm-seat-head">
                          <span className="mm-seat-avatar" style={{ background: seat.color }}>
                            {seat.isBot ? <Bot size={15} /> : getInitials(seat.name)}
                          </span>
                          <div style={{ minWidth: 0, flex: 1 }}>
                            <div className="mm-seat-name">
                              {seat.name} {isMe ? '(Bạn)' : ''}
                            </div>
                            <div className="mm-seat-elo">
                              {seat.isHost
                                ? 'Chủ phòng'
                                : seat.isBot
                                ? `Bot AI · ${DIFFICULTY_LABELS[(seat.botDifficulty as BotDifficulty) || 'Thuong'] ?? seat.botDifficulty}`
                                : 'Người chơi thật'}
                            </div>
                          </div>
                          {isHost && !seat.isHost && (
                            <button
                              type="button"
                              className="btn btn-ghost"
                              style={{ padding: 4 }}
                              title="Gỡ khỏi bàn chờ"
                              onClick={() => void handleRemoveSeat(seat.playerId)}
                            >
                              <Trash2 size={13} />
                            </button>
                          )}
                        </div>
                        <div style={{ fontSize: 12, fontWeight: 600, color: 'var(--ink-secondary)' }}>
                          {clan.emblem} {clan.name.replace('Dòng họ ', '')}
                        </div>
                        <div className="mm-seat-footer">
                          <span
                            className="badge"
                            style={{
                              background: seat.isBot
                                ? 'var(--accent-cham-soft)'
                                : seat.isHost
                                ? 'var(--accent-vang-soft)'
                                : 'var(--accent-tre-soft)',
                              color: seat.isBot
                                ? 'var(--accent-cham)'
                                : seat.isHost
                                ? 'var(--accent-vang)'
                                : 'var(--accent-tre)',
                            }}
                          >
                            {seat.isHost && <Crown size={11} />}
                            {seat.isBot ? 'Bot đã thêm' : seat.isHost ? 'Chủ bàn' : 'Đã vào phòng'}
                          </span>
                        </div>
                      </div>
                    );
                  })}
                </div>
              </section>
            </div>

            <aside className="mm-side-col">
              <div className="paper-card section-card">
                <div className="section-header">
                  <div className="section-title-group">
                    <span className="section-icon" style={{ background: 'var(--accent-tre-soft)', color: 'var(--accent-tre)' }}>
                      <Users size={16} />
                    </span>
                    <div>
                      <h2 className="section-title">Cách Mời Người Thật</h2>
                      <p className="section-subtitle">Chơi cùng bạn bè hoặc mở nhiều tab</p>
                    </div>
                  </div>
                </div>
                <ol style={{ margin: 0, paddingLeft: 18, fontSize: 12.5, lineHeight: 1.65, color: 'var(--ink-secondary)' }}>
                  <li>Sao chép mã phòng <strong>{activeLobby.roomCode}</strong> ở bên trái.</li>
                  <li>Người chơi khác mở cùng địa chỉ web, vào mục <strong>PvP</strong> hoặc ô <strong>Nhập mã phòng</strong> rồi nhập <strong>{activeLobby.roomCode}</strong>.</li>
                  <li>Ghế mới sẽ hiện tức thì qua SignalR. Khi đủ 3–4 người (hoặc chủ phòng bấm thêm Bot), bấm <strong>Bắt đầu ván đấu</strong> để tất cả vào bàn cùng lúc.</li>
                </ol>
              </div>
            </aside>
          </div>
        ) : (
          /* ==================== BROWSE / CREATE REAL PVP ROOMS ==================== */
          <div className="mm-layout">
            <div className="mm-main-col" style={{ gap: 18 }}>
              {/* Quick Match & Create Waiting Room Card (0 Bots by default!) */}
              <div className="paper-card section-card" style={{ gap: 14 }}>
                <div className="section-header">
                  <div className="section-title-group">
                    <span className="section-icon" style={{ background: 'var(--accent-tre-soft)', color: 'var(--accent-tre)' }}>
                      <Plus size={17} />
                    </span>
                    <div>
                      <h2 className="section-title">Ghép Ngẫu Nhiên &amp; Tạo Phòng Chờ (0 Bot)</h2>
                      <p className="section-subtitle">
                        Ghép nhanh vào bàn công khai đang mở, hoặc tạo bàn công khai / riêng tư cho bạn bè
                      </p>
                    </div>
                  </div>
                  <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
                    <button
                      type="button"
                      className="btn btn-bamboo"
                      disabled={isBusy}
                      onClick={() => void handleQuickMatch()}
                    >
                      <Shuffle size={14} /> Ghép ngẫu nhiên
                    </button>
                    <button
                      type="button"
                      className="btn btn-ghost"
                      onClick={() => setShowSettingsModal(true)}
                    >
                      <SlidersHorizontal size={14} /> Tùy chỉnh luật
                    </button>
                  </div>
                </div>

                <div style={{ display: 'flex', gap: 10, flexWrap: 'wrap', alignItems: 'center' }}>
                  <input
                    type="text"
                    className="input-control"
                    style={{ flex: 1, minWidth: 200 }}
                    placeholder="Tên phòng (tùy chọn, VD: Bàn tối thứ 6)..."
                    value={roomNameInput}
                    onChange={(e) => setRoomNameInput(e.target.value)}
                  />
                  <div className="segmented-group" style={{ gridTemplateColumns: 'repeat(2, auto)', width: 'auto' }}>
                    <button
                      type="button"
                      className={`segmented-btn ${!isPrivateRoom ? 'active' : ''}`}
                      onClick={() => setIsPrivateRoom(false)}
                    >
                      <Globe size={12} style={{ verticalAlign: 'middle', marginRight: 4 }} />
                      Công khai
                    </button>
                    <button
                      type="button"
                      className={`segmented-btn ${isPrivateRoom ? 'active' : ''}`}
                      onClick={() => setIsPrivateRoom(true)}
                    >
                      <Lock size={12} style={{ verticalAlign: 'middle', marginRight: 4 }} />
                      Riêng tư
                    </button>
                  </div>
                  <button
                    type="button"
                    className="btn btn-primary"
                    style={{ padding: '9px 18px', fontSize: 13.5 }}
                    disabled={isBusy}
                    onClick={() => void handleCreateWaitingRoom()}
                  >
                    <Plus size={15} /> {isPrivateRoom ? 'Tạo Phòng Riêng' : 'Tạo Phòng Công Khai'}
                  </button>
                </div>

                <div style={{ display: 'flex', alignItems: 'center', gap: 8, flexWrap: 'wrap', fontSize: 12.5 }}>
                  <span style={{ color: 'var(--ink-muted)', fontWeight: 600 }}>Cấu hình:</span>
                  <span className="badge" style={{ background: 'rgba(44,30,22,0.08)' }}>{seatTarget} người tối đa</span>
                  <span className="badge" style={{ background: 'var(--accent-son-soft)', color: 'var(--accent-son)' }}>
                    {configVariant === 'fast' ? 'Chơi nhanh · 8đ' : configVariant === 'long' ? 'Chơi dài · 12đ' : 'Chuẩn · 10đ'}
                  </span>
                  <span className="badge" style={{ background: 'var(--accent-tre-soft)', color: 'var(--accent-tre)' }}>0 Bot ban đầu</span>
                  <span className="badge" style={{ background: 'var(--accent-cham-soft)', color: 'var(--accent-cham)' }}>
                    {TIMER_LABELS[timerPreset]}
                  </span>
                  <span className="badge" style={{ background: 'var(--accent-vang-soft)', color: 'var(--accent-vang)' }}>
                    {isPrivateRoom ? 'Ẩn khỏi danh sách công khai' : 'Hiển thị công khai'}
                  </span>
                  <span className="badge" style={{ background: 'var(--accent-vang-soft)', color: 'var(--accent-vang)' }}>
                    {CLANS_METADATA[clanPref].emblem} {CLANS_METADATA[clanPref].name.replace('Dòng họ ', '')}
                  </span>
                </div>
              </div>

              {/* Real Open Public Waiting Rooms List from GET /api/rooms */}
              <div className="paper-card section-card">
                <div className="section-header">
                  <div className="section-title-group">
                    <span className="section-icon" style={{ background: 'var(--accent-cham-soft)', color: 'var(--accent-cham)' }}>
                      <Globe size={16} />
                    </span>
                    <div>
                      <h2 className="section-title">Phòng Đang Mở Trên Máy Chủ</h2>
                      <p className="section-subtitle">
                        Chỉ hiển thị phòng công khai đang chờ người vào ({waitingRoomsCount} phòng)
                      </p>
                    </div>
                  </div>
                  <button
                    type="button"
                    className="btn btn-ghost"
                    disabled={loadingRooms}
                    onClick={() => void refreshOpenRooms()}
                  >
                    <RefreshCw size={14} /> Làm mới
                  </button>
                </div>

                <div className="rooms-table-wrap">
                  <table className="rooms-table">
                    <thead>
                      <tr>
                        <th>Phòng</th>
                        <th>Ghế</th>
                        <th>Đồng hồ</th>
                        <th>Trạng thái</th>
                        <th aria-label="Hành động" />
                      </tr>
                    </thead>
                    <tbody>
                      {publicWaitingRooms.length === 0 && (
                        <tr>
                          <td colSpan={5} style={{ textAlign: 'center', padding: 28, color: 'var(--ink-muted)' }}>
                            {loadingRooms ? (
                              'Đang tải danh sách phòng công khai từ máy chủ...'
                            ) : (
                              <div style={{ display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 12 }}>
                                <span>
                                  Hiện chưa có phòng công khai nào đang chờ. Bạn có thể ghép ngẫu nhiên hoặc mở phòng công khai mới!
                                </span>
                                <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', justifyContent: 'center' }}>
                                  <button
                                    type="button"
                                    className="btn btn-bamboo"
                                    style={{ padding: '7px 14px', fontSize: 12.5 }}
                                    disabled={isBusy}
                                    onClick={() => void handleQuickMatch()}
                                  >
                                    <Shuffle size={14} /> Ghép ngẫu nhiên
                                  </button>
                                  <button
                                    type="button"
                                    className="btn btn-primary"
                                    style={{ padding: '7px 14px', fontSize: 12.5 }}
                                    disabled={isBusy}
                                    onClick={() => void handleCreateWaitingRoom(false)}
                                  >
                                    <Plus size={14} /> Tạo phòng công khai
                                  </button>
                                </div>
                              </div>
                            )}
                          </td>
                        </tr>
                      )}
                      {publicWaitingRooms.map((room) => (
                        <tr key={room.code}>
                          <td>
                            <div style={{ display: 'flex', alignItems: 'center', gap: 7 }}>
                              <span className="room-code-badge">{room.code}</span>
                              <div>
                                <div className="room-name-cell" style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
                                  <span>{room.name}</span>
                                  {room.isQuickMatch && (
                                    <span
                                      className="badge"
                                      style={{
                                        background: 'var(--accent-cham-soft)',
                                        color: 'var(--accent-cham)',
                                        fontSize: 10.5,
                                      }}
                                    >
                                      Ghép nhanh
                                    </span>
                                  )}
                                </div>
                                <div className="room-host-sub">Chủ phòng: {room.host}</div>
                              </div>
                            </div>
                          </td>
                          <td>
                            <div className="seat-pips">
                              {Array.from({ length: room.maxPlayers }).map((_, i) => (
                                <span
                                  key={i}
                                  className={`seat-dot ${i < room.playersCount ? 'filled' : ''}`}
                                />
                              ))}
                              <span style={{ marginLeft: 4 }}>
                                {room.playersCount}/{room.maxPlayers}
                              </span>
                            </div>
                          </td>
                          <td className="timer-cell">
                            {room.timers.trade}/{room.timers.build}/{room.timers.discard}s
                          </td>
                          <td>
                            <span className="badge status-pill-waiting">Đang chờ</span>
                          </td>
                          <td style={{ textAlign: 'right', whiteSpace: 'nowrap' }}>
                            <button
                              type="button"
                              className="btn btn-bamboo"
                              style={{ padding: '5px 11px', fontSize: 12 }}
                              disabled={room.playersCount >= room.maxPlayers || isBusy}
                              onClick={() => void handleJoinListedRoom(room.code)}
                            >
                              {room.playersCount >= room.maxPlayers ? 'Đủ ghế' : 'Vào phòng chờ'}
                            </button>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              </div>
            </div>

            {/* RIGHT SIDEBAR: JOIN BY REAL ROOM CODE */}
            <aside className="mm-side-col">
              <div className="paper-card section-card">
                <div className="section-header">
                  <div className="section-title-group">
                    <span className="section-icon" style={{ background: 'var(--accent-cham-soft)', color: 'var(--accent-cham)' }}>
                      <KeyRound size={16} />
                    </span>
                    <div>
                      <h2 className="section-title">Vào Bằng Mã Phòng</h2>
                      <p className="section-subtitle">
                        Tên hiện tại: <strong>{playerName.trim() || 'Chưa đặt (mặc định Người chơi)'}</strong>
                      </p>
                    </div>
                  </div>
                </div>
                <form onSubmit={handleJoinByCode} style={{ display: 'flex', gap: 8 }}>
                  <input
                    type="text"
                    className="input-control"
                    placeholder="Nhập mã phòng (VD: LN4821)"
                    value={joinCodeInput}
                    onChange={(e) => setJoinCodeInput(e.target.value.toUpperCase())}
                  />
                  <button type="submit" className="btn btn-bamboo" style={{ whiteSpace: 'nowrap' }} disabled={isBusy}>
                    Vào
                  </button>
                </form>
              </div>

              <div className="paper-card section-card">
                <div className="section-header">
                  <div className="section-title-group">
                    <span className="section-icon" style={{ background: 'var(--accent-vang-soft)', color: 'var(--accent-vang)' }}>
                      <Users size={16} />
                    </span>
                    <div>
                      <h2 className="section-title">Chơi Thử Nhiều Người</h2>
                      <p className="section-subtitle">Kiểm thử PvP thật không cần Bot</p>
                    </div>
                  </div>
                </div>
                <p style={{ margin: 0, fontSize: 12.5, color: 'var(--ink-secondary)', lineHeight: 1.6 }}>
                  Mở 3 tab trình duyệt ở cùng đường dẫn: Tab 1 bấm <strong>Tạo Phòng Chờ</strong> để lấy mã phòng, Tab 2 &amp; Tab 3 nhập mã đó để vào phòng chờ thật. Khi đủ 3–4 người, chủ phòng bấm <strong>Bắt đầu ván đấu</strong> để cùng chơi thời gian thực qua SignalR.
                </p>
              </div>
            </aside>
          </div>
        )}
      </main>

      {/* ==================== MODAL TÙY CHỈNH PHÒNG CHỜ ==================== */}
      {showSettingsModal && (
        <div className="modal-backdrop" onClick={() => setShowSettingsModal(false)} role="dialog" aria-modal="true">
          <div className="modal-panel" style={{ width: 600 }} onClick={(e) => e.stopPropagation()}>
            <div className="section-header" style={{ padding: '16px 20px', margin: 0 }}>
              <h3 className="section-title">Tùy Chỉnh Quy Tắc Phòng Chờ</h3>
              <button type="button" className="btn btn-ghost" style={{ padding: 6 }} onClick={() => setShowSettingsModal(false)}>
                <X size={16} />
              </button>
            </div>
            <div style={{ padding: 20, display: 'flex', flexDirection: 'column', gap: 16 }}>
              <div className="mm-config-grid">
                <div>
                  <div className="field-label"><span>Số ghế tối đa</span></div>
                  <div className="segmented-group" style={{ gridTemplateColumns: 'repeat(2, 1fr)' }}>
                    <button type="button" className={`segmented-btn ${seatTarget === 3 ? 'active' : ''}`} onClick={() => setSeatTarget(3)}>3 người</button>
                    <button type="button" className={`segmented-btn ${seatTarget === 4 ? 'active' : ''}`} onClick={() => setSeatTarget(4)}>4 người</button>
                  </div>
                </div>
                <div>
                  <div className="field-label"><span>Khi có người vắng mặt</span></div>
                  <div className="segmented-group" style={{ gridTemplateColumns: 'repeat(2, 1fr)' }}>
                    <button type="button" className={`segmented-btn ${!allowBotTakeover ? 'active' : ''}`} onClick={() => setAllowBotTakeover(false)}>Bỏ qua lượt</button>
                    <button type="button" className={`segmented-btn ${allowBotTakeover ? 'active' : ''}`} onClick={() => setAllowBotTakeover(true)}>Bot tiếp quản</button>
                  </div>
                </div>
              </div>

              <div>
                <div className="field-label"><span>Bộ luật</span></div>
                <div className="segmented-group" style={{ gridTemplateColumns: 'repeat(3, 1fr)' }}>
                  <button
                    type="button"
                    className={`segmented-btn ${configVariant === 'fast' ? 'active' : ''}`}
                    onClick={() => {
                      setConfigVariant('fast');
                      setTimerPreset('blitz');
                    }}
                  >
                    Nhanh · 8đ
                  </button>
                  <button
                    type="button"
                    className={`segmented-btn ${configVariant === 'default' ? 'active' : ''}`}
                    onClick={() => {
                      setConfigVariant('default');
                      setTimerPreset('standard');
                    }}
                  >
                    Chuẩn · 10đ
                  </button>
                  <button
                    type="button"
                    className={`segmented-btn ${configVariant === 'long' ? 'active' : ''}`}
                    onClick={() => {
                      setConfigVariant('long');
                      setTimerPreset('relaxed');
                    }}
                  >
                    Dài · 12đ
                  </button>
                </div>
              </div>

              <div>
                <div className="field-label"><span>Đồng hồ lượt (Giao dịch / Xây dựng / Ra 7)</span></div>
                <div className="segmented-group">
                  {(['standard', 'blitz', 'relaxed'] as TimerPreset[]).map((p) => (
                    <button
                      key={p}
                      type="button"
                      className={`segmented-btn ${timerPreset === p ? 'active' : ''}`}
                      onClick={() => setTimerPreset(p)}
                    >
                      {TIMER_LABELS[p]}
                    </button>
                  ))}
                </div>
              </div>

              <div>
                <div className="field-label"><span>Dòng họ của bạn</span></div>
                <div className="mm-clan-pills">
                  {CLAN_KEYS.map((cid) => (
                    <button
                      key={cid}
                      type="button"
                      className={`mm-clan-pill ${clanPref === cid ? 'active' : ''}`}
                      onClick={() => {
                        setClanPref(cid);
                        onChangeClan?.(cid);
                      }}
                    >
                      <span>{CLANS_METADATA[cid].emblem}</span>
                      <span>{CLANS_METADATA[cid].name.replace('Dòng họ ', '')}</span>
                    </button>
                  ))}
                </div>
              </div>

              <div style={{ display: 'flex', justifyContent: 'flex-end' }}>
                <button type="button" className="btn btn-primary" onClick={() => setShowSettingsModal(false)}>
                  Áp dụng cấu hình
                </button>
              </div>
            </div>
          </div>
        </div>
      )}
    </div>
  );
};
