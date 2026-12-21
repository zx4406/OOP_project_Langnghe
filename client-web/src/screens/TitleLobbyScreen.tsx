// ============================================================================
// Làng Nghề — Sảnh Chờ Lập Làng (TitleLobbyScreen · Giấy Dó & Khắc Gỗ)
// ============================================================================

import React, { useEffect, useRef, useState } from 'react';
import {
  ArrowLeft,
  BarChart3,
  BookOpen,
  Bot,
  Check,
  Clock,
  Dices,
  Film,
  FolderOpen,
  KeyRound,
  Lightbulb,
  Lock,
  Moon,
  Play,
  RefreshCw,
  ScrollText,
  Shuffle,
  SlidersHorizontal,
  Sun,
  Users,
  X,
} from 'lucide-react';
import {
  BotDifficulty,
  ClanId,
  RoomListingDto,
  ScreenId,
  ThemeMode,
} from '../types/game';
import { CreateRoomRequestDto, SavedGameSummaryDto } from '../types/generated/dtos';
import { apiClient } from '../services/apiClient';
import { gameStoreActions } from '../store/useGameStore';
import { CLANS_METADATA } from '../data/mockStates';
import { PieceIcon } from '../components/shared/ResourceIcons';
import { ClanPortraitSvg } from '../components/artwork/DongHoArtwork';
import { QuickOnboardingModal } from '../components/modals/QuickOnboardingModal';
import { CardLibraryModal } from '../components/modals/CardLibraryModal';
import { GAMEPLAY_TIPS } from './SplashScreen';
import './TitleLobbyScreen.css';

export interface TitleLobbyScreenProps {
  theme: ThemeMode;
  playerName: string;
  selectedClan: ClanId;
  initialModal?: 'onboarding' | 'cards' | null;
  onChangePlayerName: (name: string) => void;
  onChangeClan: (clan: ClanId) => void;
  onToggleTheme: () => void;
  onStartGame: (scenario?: string, liveConfig?: Partial<CreateRoomRequestDto>) => void;
  onNavigate: (screen: ScreenId) => void;
}

type LobbyMode = 'pve' | 'quickmatch' | 'private' | 'join';

const CLAN_ORDER: ClanId[] = ['LyTruong', 'ThuongLai', 'ThoCa', 'ChaiLuoi', 'TamTang'];

const DIFFICULTY_LABELS: Record<BotDifficulty, string> = {
  De: 'Dễ',
  Thuong: 'Thường',
  Kho: 'Khó',
};

const DEFAULT_BOTS: { clanId: ClanId; difficulty: BotDifficulty }[] = [
  { clanId: 'ThuongLai', difficulty: 'Kho' },
  { clanId: 'LyTruong', difficulty: 'Thuong' },
  { clanId: 'ChaiLuoi', difficulty: 'Kho' },
];

export const TitleLobbyScreen: React.FC<TitleLobbyScreenProps> = ({
  theme,
  playerName,
  selectedClan,
  initialModal = null,
  onChangePlayerName,
  onChangeClan,
  onToggleTheme,
  onStartGame,
  onNavigate,
}) => {
  const [selectedMode, setSelectedMode] = useState<LobbyMode>('pve');
  const [playerCount, setPlayerCount] = useState<3 | 4>(4);
  const [globalDifficulty, setGlobalDifficulty] = useState<BotDifficulty>('Thuong');
  const [configVariant, setConfigVariant] = useState<'default' | 'fast' | 'long'>('default');
  const [botSlots, setBotSlots] = useState(DEFAULT_BOTS);
  const [rooms, setRooms] = useState<RoomListingDto[]>([]);
  const [savedGames, setSavedGames] = useState<SavedGameSummaryDto[]>([]);
  const [loadingSaves, setLoadingSaves] = useState(false);
  const [resumingSaveId, setResumingSaveId] = useState<string | null>(null);
  const [isLaunching, setIsLaunching] = useState(false);
  const [joinCode, setJoinCode] = useState('');
  const [randomFeedback, setRandomFeedback] = useState<string | null>(null);
  const [justRandomized, setJustRandomized] = useState(false);
  const joinInputRef = useRef<HTMLInputElement | null>(null);

  // Modals
  const [showOnboarding, setShowOnboarding] = useState(initialModal === 'onboarding');
  const [showCardLibrary, setShowCardLibrary] = useState(initialModal === 'cards');
  const [showBotModal, setShowBotModal] = useState(false);
  const [showCreateRoomModal, setShowCreateRoomModal] = useState(false);
  const [showSavesModal, setShowSavesModal] = useState(false);

  // Create Private Room Form state (default: 0 bots, isPrivate: true)
  const [roomName, setRoomName] = useState('');
  const [maxPlayers, setMaxPlayers] = useState<3 | 4>(4);
  const [timerTrade, setTimerTrade] = useState(60);
  const [timerBuild, setTimerBuild] = useState(90);
  const [timerDiscard, setTimerDiscard] = useState(30);
  const [allowBotTakeover, setAllowBotTakeover] = useState(true);
  const [createdBanner, setCreatedBanner] = useState<string | null>(null);

  // Rotating micro-tips
  const [tipIndex, setTipIndex] = useState(0);

  // Load ONLY real open public Waiting rooms from /api/rooms
  const refreshRooms = () => {
    void apiClient
      .listRooms()
      .then((serverRooms) => {
        const publicWaiting = (Array.isArray(serverRooms) ? serverRooms : []).filter(
          (r) => r.status === 'Waiting' && !r.isPrivate
        );
        setRooms(publicWaiting);
      })
      .catch((err) => {
        console.warn('[TitleLobbyScreen] Failed to refresh open rooms:', err);
        setRooms([]);
      });
  };

  const refreshSaves = () => {
    setLoadingSaves(true);
    void apiClient
      .listSaves(20)
      .then((list) => {
        setSavedGames(Array.isArray(list) ? list : []);
      })
      .catch((err) => {
        console.warn('[TitleLobbyScreen] Failed to load saved games:', err);
        setSavedGames([]);
      })
      .finally(() => {
        setLoadingSaves(false);
      });
  };

  useEffect(() => {
    refreshRooms();
  }, []);

  useEffect(() => {
    if (showSavesModal) {
      refreshSaves();
    }
  }, [showSavesModal]);

  useEffect(() => {
    const timer = window.setInterval(() => {
      setTipIndex((i) => (i + 1) % GAMEPLAY_TIPS.length);
    }, 9000);
    return () => window.clearInterval(timer);
  }, []);

  const selectedClanMeta = CLANS_METADATA[selectedClan];

  const handlePlayerCountChange = (count: 3 | 4) => {
    setPlayerCount(count);
    setMaxPlayers(count);
    const neededBots = count - 1;
    setBotSlots((prev) => {
      if (prev.length === neededBots) return prev;
      if (prev.length > neededBots) return prev.slice(0, neededBots);
      const fallback =
        CLAN_ORDER.find((c) => c !== selectedClan && !prev.some((b) => b.clanId === c)) ??
        'TamTang';
      return [...prev, { clanId: fallback, difficulty: globalDifficulty }];
    });
  };

  const handleGlobalDifficulty = (diff: BotDifficulty) => {
    setGlobalDifficulty(diff);
    setBotSlots((prev) => prev.map((b) => ({ ...b, difficulty: diff })));
  };

  const handleRandomClan = () => {
    const candidates = CLAN_ORDER.filter((c) => c !== selectedClan);
    const picked = candidates[Math.floor(Math.random() * candidates.length)] ?? 'ThoCa';
    onChangeClan(picked);
    setRandomFeedback(`Đã rút ngẫu nhiên: ${CLANS_METADATA[picked].name}`);
    setJustRandomized(true);
    window.setTimeout(() => setJustRandomized(false), 650);
    window.setTimeout(() => setRandomFeedback(null), 3200);
  };

  const handleBotCountChange = (delta: number) => {
    setBotSlots((prev) => {
      const nextCount = Math.min(3, Math.max(2, prev.length + delta));
      if (nextCount === prev.length) return prev;
      setPlayerCount((nextCount + 1) as 3 | 4);
      if (nextCount < prev.length) return prev.slice(0, nextCount);
      const fallback =
        CLAN_ORDER.find((c) => c !== selectedClan && !prev.some((b) => b.clanId === c)) ??
        'TamTang';
      return [...prev, { clanId: fallback, difficulty: globalDifficulty }];
    });
  };

  const handleConfigVariantChange = (variant: 'default' | 'fast' | 'long') => {
    setConfigVariant(variant);
    if (variant === 'fast') {
      setTimerTrade(45);
      setTimerBuild(60);
      setTimerDiscard(20);
    } else if (variant === 'long') {
      setTimerTrade(75);
      setTimerBuild(105);
      setTimerDiscard(35);
    } else {
      setTimerTrade(60);
      setTimerBuild(90);
      setTimerDiscard(30);
    }
  };

  const handleResumeSavedGame = async (gameId: string) => {
    setResumingSaveId(gameId);
    const res = await gameStoreActions.resumeSavedGame(gameId);
    setResumingSaveId(null);
    if (res.ok) {
      setShowSavesModal(false);
      onStartGame('live');
      return;
    }
    setRandomFeedback(res.error || `Không thể khôi phục ván đấu ${gameId}.`);
    window.setTimeout(() => setRandomFeedback(null), 4500);
  };

  const startPvEWithConfig = (scenario: 'normal' | 'rollfirst') => {
    onStartGame(scenario, {
      maxPlayers: playerCount,
      botCount: botSlots.length,
      botDifficulty: globalDifficulty,
      bots: botSlots,
      allowBotTakeover: true,
      autoStart: true,
      startAtRollFirst: scenario === 'rollfirst',
      configVariant,
    });
  };

  const createPrivateRoom = async () => {
    setIsLaunching(true);
    const res = await gameStoreActions.createWaitingRoom({
      roomName: roomName.trim() || undefined,
      playerName: playerName.trim() || undefined,
      clanId: selectedClan,
      maxPlayers,
      botCount: 0,
      botDifficulty: globalDifficulty,
      timers: { trade: timerTrade, build: timerBuild, discard: timerDiscard },
      allowBotTakeover,
      configVariant,
      isPrivate: true,
      isQuickMatch: false,
    });
    setIsLaunching(false);

    if (res.ok && res.roomCode) {
      setShowCreateRoomModal(false);
      refreshRooms();
      onNavigate('matchmaking');
      return;
    }

    setCreatedBanner(res.error || 'Không thể tạo phòng riêng trên máy chủ. Hãy kiểm tra máy chủ đang chạy.');
    setShowCreateRoomModal(false);
  };

  const handleCreateRoom = async (e: React.FormEvent) => {
    e.preventDefault();
    await createPrivateRoom();
  };

  const handleQuickMatchStart = async () => {
    setIsLaunching(true);
    const res = await gameStoreActions.quickMatch({
      playerName: playerName.trim() || undefined,
      clanId: selectedClan,
      maxPlayers: playerCount,
      configVariant,
    });
    setIsLaunching(false);
    if (res.ok) {
      if (res.status && res.status !== 'Waiting') {
        onStartGame('live');
      } else {
        onNavigate('matchmaking');
      }
      return;
    }
    setRandomFeedback(res.error || 'Không thể ghép ngẫu nhiên trên máy chủ. Hãy kiểm tra kết nối.');
    window.setTimeout(() => setRandomFeedback(null), 4500);
  };

  const joinRoomByCode = async () => {
    const code = joinCode.trim();
    if (!code) {
      setRandomFeedback('Vui lòng nhập mã phòng (VD: #LN-1234) để vào bàn riêng.');
      window.setTimeout(() => setRandomFeedback(null), 4000);
      joinInputRef.current?.focus();
      return;
    }
    setIsLaunching(true);
    const res = await gameStoreActions.joinLiveRoom(
      code,
      { playerName: playerName.trim() || undefined, clanId: selectedClan },
      false
    );
    setIsLaunching(false);
    if (res.ok) {
      if (res.status === 'Waiting') {
        onNavigate('matchmaking');
      } else {
        onStartGame('live');
      }
      return;
    }
    setRandomFeedback(res.error || `Không tìm thấy phòng ${code} đang chờ trên máy chủ.`);
    window.setTimeout(() => setRandomFeedback(null), 4000);
  };

  const handleJoinCodeSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setSelectedMode('join');
    await joinRoomByCode();
  };

  const handlePrimaryStart = async () => {
    if (isLaunching) return;
    if (selectedMode === 'pve') {
      startPvEWithConfig('normal');
      return;
    }
    if (selectedMode === 'quickmatch') {
      await handleQuickMatchStart();
      return;
    }
    if (selectedMode === 'private') {
      await createPrivateRoom();
      return;
    }
    await joinRoomByCode();
  };

  return (
    <div className="screen-shell">
      {/* ==================== LIGHT GIẤY DÓ HEADER BAR ==================== */}
      <header className="paper-top-nav">
        <div style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
          <button
            type="button"
            className="brand-lockup"
            onClick={() => onNavigate('splash')}
            title="Về màn hình chờ"
          >
            <span className="brand-crest" aria-hidden="true">
              <PieceIcon kind="Dinh" size={20} color="#FFF8EB" />
            </span>
            <span>
              <div className="brand-title">Làng Nghề · Sảnh chờ lập làng</div>
              <div className="brand-sub">Chọn chế độ, trưởng họ &amp; Dòng họ dẫn dắt</div>
            </span>
          </button>
        </div>

        <div className="lobby-header-pills">
          <button
            type="button"
            className="paper-nav-pill"
            onClick={() => setShowOnboarding(true)}
          >
            <BookOpen size={14} /> Hướng dẫn
          </button>
          <button
            type="button"
            className="paper-nav-pill"
            onClick={() => setShowCardLibrary(true)}
          >
            <ScrollText size={14} /> Thư viện thẻ
          </button>
          <button
            type="button"
            className="paper-nav-pill"
            onClick={() => onNavigate('splash')}
          >
            <ArrowLeft size={14} /> Màn hình chờ
          </button>
          <button
            type="button"
            className="paper-nav-pill"
            onClick={handleRandomClan}
          >
            <Dices size={14} /> Rút ngẫu nhiên
          </button>

          <button
            type="button"
            className="theme-toggle"
            onClick={onToggleTheme}
            aria-label="Chuyển đổi giao diện Giấy Dó và Gỗ Cổ"
          >
            <span className={`theme-toggle-opt ${theme === 'paper' ? 'is-on' : ''}`}>
              <Sun size={12.5} /> Giấy Dó
            </span>
            <span className={`theme-toggle-opt ${theme === 'wood' ? 'is-on' : ''}`}>
              <Moon size={12.5} /> Gỗ Cổ
            </span>
          </button>

          <button
            type="button"
            className="paper-nav-pill-primary"
            disabled={isLaunching}
            onClick={() => void handlePrimaryStart()}
            title={
              selectedMode === 'pve'
                ? 'Bắt đầu ván PvE với Bot AI'
                : selectedMode === 'quickmatch'
                ? 'Ghép ngẫu nhiên vào bàn công khai'
                : selectedMode === 'private'
                ? 'Tạo phòng riêng tư mới'
                : 'Vào phòng bằng mã đã nhập'
            }
          >
            <Play size={14} /> {isLaunching ? 'Đang vào...' : 'Bắt đầu ván'}
          </button>
        </div>
      </header>

      <main className="lobby-container lobby-v2-container">
        {/* Created Room or Random Feedback Toast */}
        {(createdBanner || randomFeedback) && (
          <div className="lobby-feedback-strip">
            <span>{createdBanner || randomFeedback}</span>
            {createdBanner && (
              <button
                type="button"
                className="btn btn-ghost"
                style={{ padding: '4px 8px', fontSize: 12 }}
                onClick={() => setCreatedBanner(null)}
              >
                <X size={13} />
              </button>
            )}
          </div>
        )}

        {/* ==================== TOP ROW: 4 MODE CARDS ==================== */}
        <section className="lobby-modes-strip" aria-label="Chọn chế độ chơi">
          <button
            type="button"
            className={`lobby-mode-card ${selectedMode === 'pve' ? 'is-selected' : ''}`}
            aria-pressed={selectedMode === 'pve'}
            onClick={() => setSelectedMode('pve')}
          >
            <div className="lobby-mode-head">
              <span
                className="lobby-mode-icon"
                style={{ background: 'var(--accent-son-soft)', color: 'var(--accent-son)' }}
              >
                <Bot size={18} />
              </span>
              <span
                className="badge"
                style={{ background: 'var(--accent-son-soft)', color: 'var(--accent-son)' }}
              >
                Chơi đơn
              </span>
            </div>
            <div className="lobby-mode-title">PvE · Đấu với máy</div>
            <div className="lobby-mode-desc">
              Đấu ngay với {botSlots.length} Bot AI ({DIFFICULTY_LABELS[globalDifficulty]}) theo độ khó &amp; bộ luật đã chọn
            </div>
          </button>

          <button
            type="button"
            className={`lobby-mode-card ${selectedMode === 'quickmatch' ? 'is-selected' : ''}`}
            aria-pressed={selectedMode === 'quickmatch'}
            onClick={() => setSelectedMode('quickmatch')}
          >
            <div className="lobby-mode-head">
              <span
                className="lobby-mode-icon"
                style={{ background: 'var(--accent-cham-soft)', color: 'var(--accent-cham)' }}
              >
                <Shuffle size={18} />
              </span>
              <span
                className="badge"
                style={{ background: 'var(--accent-cham-soft)', color: 'var(--accent-cham)' }}
              >
                Ghép nhanh
              </span>
            </div>
            <div className="lobby-mode-title">PvP · Ghép ngẫu nhiên</div>
            <div className="lobby-mode-desc">
              Tự động ghép vào bàn công khai đang mở với người chơi thật, không cần nhập mã
            </div>
          </button>

          <button
            type="button"
            className={`lobby-mode-card ${selectedMode === 'private' ? 'is-selected' : ''}`}
            aria-pressed={selectedMode === 'private'}
            onClick={() => setSelectedMode('private')}
          >
            <div className="lobby-mode-head">
              <span
                className="lobby-mode-icon"
                style={{ background: 'var(--accent-tre-soft)', color: 'var(--accent-tre)' }}
              >
                <Lock size={18} />
              </span>
              <span
                className="badge"
                style={{ background: 'var(--accent-tre-soft)', color: 'var(--accent-tre)' }}
              >
                Riêng tư · Mã mời
              </span>
            </div>
            <div className="lobby-mode-title">Tạo phòng riêng</div>
            <div className="lobby-mode-desc">
              Tạo bàn ẩn khỏi danh sách phòng công khai, tùy chỉnh số ghế/đồng hồ/bộ luật và mời bạn bè bằng mã #LN-XXXX
            </div>
          </button>

          <div
            className={`lobby-mode-card lobby-join-card ${selectedMode === 'join' ? 'is-selected' : ''}`}
            onClick={() => setSelectedMode('join')}
          >
            <div className="lobby-mode-head">
              <span
                className="lobby-mode-icon"
                style={{ background: 'var(--accent-vang-soft)', color: 'var(--accent-vang)' }}
              >
                <KeyRound size={18} />
              </span>
              <span
                className="badge"
                style={{ background: 'var(--accent-vang-soft)', color: 'var(--accent-vang)' }}
              >
                Vào bằng mã
              </span>
            </div>
            <div className="lobby-mode-title">Nhập mã phòng</div>
            <div className="lobby-mode-desc" style={{ marginBottom: 4 }}>
              Nhập mã #LN-XXXX từ bạn bè để vào thẳng bàn riêng
            </div>
            <form className="lobby-join-form" onSubmit={handleJoinCodeSubmit}>
              <input
                ref={joinInputRef}
                type="text"
                className="input-control lobby-join-input"
                placeholder="#LN-1234"
                value={joinCode}
                onFocus={() => setSelectedMode('join')}
                onChange={(e) => {
                  setSelectedMode('join');
                  setJoinCode(e.target.value.toUpperCase());
                }}
                aria-label="Nhập mã phòng"
              />
              <button
                type="submit"
                className="btn btn-bamboo lobby-join-btn"
                disabled={isLaunching}
              >
                Vào
              </button>
            </form>
          </div>
        </section>

        {/* ==================== BOTTOM 2-COLUMN WORKSPACE ==================== */}
        <section className="lobby-workspace-grid">
          {/* LEFT (280px): BẠN LÀ AI? */}
          <aside className="paper-card lobby-profile-card">
            <div className="section-header" style={{ paddingBottom: 10 }}>
              <div>
                <h2 className="section-title" style={{ fontSize: 16 }}>
                  Bạn là ai?
                </h2>
                <p className="section-subtitle">Thiết lập nhanh cho ván mới</p>
              </div>
              <span
                className="badge"
                style={{ background: 'var(--accent-vang-soft)', color: 'var(--accent-vang)' }}
              >
                {playerCount} người
              </span>
            </div>

            <div className="lobby-field">
              <label className="field-label" htmlFor="lobby-player-name">
                Tên trưởng họ của bạn
              </label>
              <input
                id="lobby-player-name"
                type="text"
                className="input-control"
                value={playerName}
                maxLength={24}
                placeholder="Nhập tên trưởng họ..."
                onChange={(e) => onChangePlayerName(e.target.value)}
              />
            </div>

            <div className="lobby-field">
              <label className="field-label" htmlFor="lobby-player-count">
                Số người chơi
              </label>
              <select
                id="lobby-player-count"
                className="input-control"
                value={playerCount}
                onChange={(e) => handlePlayerCountChange(Number(e.target.value) as 3 | 4)}
              >
                <option value={3}>3 người chơi (1 bạn + 2 máy)</option>
                <option value={4}>4 người chơi (Chuẩn · 1 bạn + 3 máy)</option>
              </select>
            </div>

            <div className="lobby-field">
              <div className="field-label">
                <span>Độ khó máy</span>
              </div>
              <div className="segmented-group">
                {(['De', 'Thuong', 'Kho'] as BotDifficulty[]).map((diff) => (
                  <button
                    key={diff}
                    type="button"
                    className={`segmented-btn ${globalDifficulty === diff ? 'active' : ''}`}
                    onClick={() => handleGlobalDifficulty(diff)}
                  >
                    {DIFFICULTY_LABELS[diff]}
                  </button>
                ))}
              </div>
            </div>

            <div className="lobby-field">
              <div className="field-label">
                <span>Bộ luật</span>
              </div>
              <div className="segmented-group" style={{ gridTemplateColumns: 'repeat(3, 1fr)' }}>
                <button
                  type="button"
                  className={`segmented-btn ${configVariant === 'fast' ? 'active' : ''}`}
                  onClick={() => handleConfigVariantChange('fast')}
                >
                  Nhanh · 8đ
                </button>
                <button
                  type="button"
                  className={`segmented-btn ${configVariant === 'default' ? 'active' : ''}`}
                  onClick={() => handleConfigVariantChange('default')}
                >
                  Chuẩn · 10đ
                </button>
                <button
                  type="button"
                  className={`segmented-btn ${configVariant === 'long' ? 'active' : ''}`}
                  onClick={() => handleConfigVariantChange('long')}
                >
                  Dài · 12đ
                </button>
              </div>
            </div>

            {selectedMode === 'pve' && (
              <button
                type="button"
                className="btn btn-ghost"
                style={{ width: '100%' }}
                onClick={() => setShowBotModal(true)}
              >
                <SlidersHorizontal size={14} /> Tùy chỉnh Bot ({botSlots.length})
              </button>
            )}

            {selectedMode === 'private' && (
              <button
                type="button"
                className="btn btn-ghost"
                style={{ width: '100%' }}
                onClick={() => setShowCreateRoomModal(true)}
              >
                <SlidersHorizontal size={14} /> Tùy chỉnh phòng riêng
              </button>
            )}

            <div className="lobby-start-stack">
              <button
                type="button"
                className="btn btn-bamboo"
                style={{ width: '100%', padding: '8px 12px', fontSize: 12.5 }}
                onClick={() => setShowSavesModal(true)}
              >
                <FolderOpen size={14} /> Tiếp tục ván đã lưu
              </button>
            </div>

            {/* Compact Quick Links */}
            <div className="lobby-quick-links">
              <button
                type="button"
                className="lobby-quick-link-btn"
                onClick={() => onNavigate('replay')}
              >
                <Film size={14} /> Phát lại
              </button>
              <button
                type="button"
                className="lobby-quick-link-btn"
                onClick={() => onNavigate('stats')}
              >
                <BarChart3 size={14} /> Xếp hạng
              </button>
              <button
                type="button"
                className="lobby-quick-link-btn"
                onClick={() => onNavigate('matchmaking')}
              >
                <Users size={14} /> Phòng trực tuyến{rooms.length > 0 ? ` (${rooms.length})` : ''}
              </button>
            </div>
          </aside>

          {/* RIGHT (1fr): CHỌN DÒNG HỌ DẪN DẮT (5 VERTICAL PORTRAIT CARDS) */}
          <section className="paper-card lobby-clans-panel" aria-label="Chọn Dòng họ dẫn dắt">
            <div className="section-header" style={{ paddingBottom: 10 }}>
              <div>
                <h2 className="section-title" style={{ fontSize: 17 }}>
                  Chọn Dòng họ dẫn dắt
                </h2>
                <p className="section-subtitle">
                  Mỗi Dòng họ sở hữu một năng lực riêng biệt suốt ván đấu
                </p>
              </div>
              <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
                <span
                  className="badge"
                  style={{
                    background: 'var(--accent-son-soft)',
                    color: 'var(--accent-son)',
                    padding: '4px 10px',
                  }}
                >
                  Đang chọn: {selectedClanMeta.name.replace('Dòng họ ', '')}
                </span>
              </div>
            </div>

            <div className="clan-portraits-grid">
              {CLAN_ORDER.map((cid) => {
                const clan = CLANS_METADATA[cid];
                const isSelected = selectedClan === cid;
                return (
                  <button
                    key={cid}
                    type="button"
                    className={`clan-portrait-card ${isSelected ? 'is-selected' : ''} ${
                      isSelected && justRandomized ? 'is-pop' : ''
                    }`}
                    onClick={() => onChangeClan(cid)}
                    aria-pressed={isSelected}
                  >
                    {isSelected && (
                      <span className="clan-selected-pill">
                        <Check size={11} /> Đang chọn
                      </span>
                    )}

                    <div className="clan-portrait-frame">
                      <ClanPortraitSvg clanId={cid} className="clan-portrait-svg" />
                    </div>

                    <div className="clan-portrait-body">
                      <div className="clan-portrait-name">
                        {clan.name.replace('Dòng họ ', '')}
                      </div>
                      <div className="clan-portrait-bot">Trưởng họ · {clan.botName}</div>
                      <p className="clan-portrait-perk">{clan.perkShort}</p>
                    </div>
                  </button>
                );
              })}
            </div>

            {/* Selected Clan Full Lore & Perk Strip */}
            <div className="clan-active-summary">
              <div>
                <div style={{ fontSize: 13.5, fontWeight: 800, color: 'var(--ink-primary)' }}>
                  {selectedClanMeta.name} — Đặc quyền dẫn dắt
                </div>
                <div style={{ fontSize: 12.5, color: 'var(--ink-secondary)', marginTop: 3, lineHeight: 1.5 }}>
                  {selectedClanMeta.perkFull}
                </div>
              </div>
              <button
                type="button"
                className="btn btn-ghost"
                style={{ whiteSpace: 'nowrap', flexShrink: 0 }}
                onClick={handleRandomClan}
              >
                <Dices size={14} /> Đổi ngẫu nhiên
              </button>
            </div>
          </section>
        </section>
      </main>

      {/* ==================== FOOTER WITH ROTATING GAMEPLAY TIPS ==================== */}
      <footer className="splash-footer">
        <div className="splash-footer-left">
          Làng Nghề · Bãi bồi Sông Hồng · 3–4 người chơi · 10 điểm danh tiếng
        </div>
        <button
          type="button"
          className="splash-tip-btn"
          onClick={() => setTipIndex((i) => (i + 1) % GAMEPLAY_TIPS.length)}
          title="Nhấn để xem mẹo tiếp theo"
        >
          <Lightbulb size={14} color="var(--accent-vang)" style={{ flexShrink: 0 }} />
          <span>{GAMEPLAY_TIPS[tipIndex]}</span>
          <span className="splash-tip-index">
            {tipIndex + 1}/{GAMEPLAY_TIPS.length}
          </span>
        </button>
      </footer>

      {/* ==================== MODAL: QUICK ONBOARDING ==================== */}
      {showOnboarding && (
        <QuickOnboardingModal
          onClose={() => setShowOnboarding(false)}
          onStartGame={() => onStartGame('normal')}
          onNavigate={onNavigate}
        />
      )}

      {/* ==================== MODAL: CARD LIBRARY ==================== */}
      {showCardLibrary && (
        <CardLibraryModal onClose={() => setShowCardLibrary(false)} />
      )}

      {/* ==================== MODAL: TÙY CHỈNH BOT ==================== */}
      {showBotModal && (
        <div
          className="modal-backdrop"
          onClick={() => setShowBotModal(false)}
          role="dialog"
          aria-modal="true"
        >
          <div className="modal-panel" style={{ width: 540 }} onClick={(e) => e.stopPropagation()}>
            <div className="section-header" style={{ padding: '16px 20px', margin: 0 }}>
              <h3 className="section-title">Tùy Chỉnh Đối Thủ Máy</h3>
              <button
                type="button"
                className="btn btn-ghost"
                style={{ padding: 6 }}
                onClick={() => setShowBotModal(false)}
              >
                <X size={16} />
              </button>
            </div>
            <div style={{ padding: 20, display: 'flex', flexDirection: 'column', gap: 14 }}>
              <div className="field-label" style={{ marginBottom: 0 }}>
                <span>Số lượng đối thủ máy (2–3)</span>
                <div className="bot-count-ctrl">
                  <button
                    type="button"
                    className="bot-count-btn"
                    disabled={botSlots.length <= 2}
                    onClick={() => handleBotCountChange(-1)}
                  >
                    -
                  </button>
                  <strong>{botSlots.length} Máy</strong>
                  <button
                    type="button"
                    className="bot-count-btn"
                    disabled={botSlots.length >= 3}
                    onClick={() => handleBotCountChange(1)}
                  >
                    +
                  </button>
                </div>
              </div>

              <div className="bot-slots-list">
                {botSlots.map((slot, idx) => {
                  const meta = CLANS_METADATA[slot.clanId];
                  return (
                    <div className="bot-slot-row" key={idx}>
                      <div className="bot-slot-info">
                        <select
                          className="bot-select"
                          value={slot.clanId}
                          onChange={(e) =>
                            setBotSlots((prev) =>
                              prev.map((s, i) =>
                                i === idx ? { ...s, clanId: e.target.value as ClanId } : s
                              )
                            )
                          }
                        >
                          {CLAN_ORDER.map((cid) => (
                            <option key={cid} value={cid}>
                              {CLANS_METADATA[cid].botName} —{' '}
                              {CLANS_METADATA[cid].name.replace('Dòng họ ', '')}
                            </option>
                          ))}
                        </select>
                        <span className="bot-style-hint">{meta.botStyle}</span>
                      </div>
                      <div className="bot-diff-pills">
                        {(['De', 'Thuong', 'Kho'] as BotDifficulty[]).map((diff) => (
                          <button
                            key={diff}
                            type="button"
                            className={`bot-diff-pill ${slot.difficulty === diff ? 'active' : ''}`}
                            onClick={() =>
                              setBotSlots((prev) =>
                                prev.map((s, i) =>
                                  i === idx ? { ...s, difficulty: diff } : s
                                )
                              )
                            }
                          >
                            {DIFFICULTY_LABELS[diff]}
                          </button>
                        ))}
                      </div>
                    </div>
                  );
                })}
              </div>

              <button
                type="button"
                className="btn btn-primary"
                onClick={() => setShowBotModal(false)}
              >
                Lưu thiết lập đối thủ
              </button>
            </div>
          </div>
        </div>
      )}

      {/* ==================== MODAL: TẠO PHÒNG RIÊNG ==================== */}
      {showCreateRoomModal && (
        <div
          className="modal-backdrop"
          onClick={() => setShowCreateRoomModal(false)}
          role="dialog"
          aria-modal="true"
        >
          <div className="modal-panel" style={{ width: 520 }} onClick={(e) => e.stopPropagation()}>
            <div className="section-header" style={{ padding: '16px 20px', margin: 0 }}>
              <h3 className="section-title">Tùy Chỉnh &amp; Tạo Phòng Riêng</h3>
              <button
                type="button"
                className="btn btn-ghost"
                style={{ padding: 6 }}
                onClick={() => setShowCreateRoomModal(false)}
              >
                <X size={16} />
              </button>
            </div>
            <form
              onSubmit={handleCreateRoom}
              style={{ padding: 20, display: 'flex', flexDirection: 'column', gap: 14 }}
            >
              <div className="form-grid-2">
                <div>
                  <label className="field-label" htmlFor="rm-name">
                    Tên phòng
                  </label>
                  <input
                    id="rm-name"
                    type="text"
                    className="input-control"
                    placeholder="Nhập tên phòng (tùy chọn)..."
                    value={roomName}
                    onChange={(e) => setRoomName(e.target.value)}
                  />
                </div>
                <div>
                  <label className="field-label" htmlFor="rm-max">
                    Số ghế
                  </label>
                  <select
                    id="rm-max"
                    className="input-control"
                    value={maxPlayers}
                    onChange={(e) => setMaxPlayers(Number(e.target.value) as 3 | 4)}
                  >
                    <option value={3}>3 người</option>
                    <option value={4}>4 người (Chuẩn)</option>
                  </select>
                </div>
              </div>

              <div>
                <div className="field-label">
                  <span>Bộ luật</span>
                </div>
                <div className="segmented-group" style={{ gridTemplateColumns: 'repeat(3, 1fr)' }}>
                  <button
                    type="button"
                    className={`segmented-btn ${configVariant === 'fast' ? 'active' : ''}`}
                    onClick={() => handleConfigVariantChange('fast')}
                  >
                    Nhanh · 8đ
                  </button>
                  <button
                    type="button"
                    className={`segmented-btn ${configVariant === 'default' ? 'active' : ''}`}
                    onClick={() => handleConfigVariantChange('default')}
                  >
                    Chuẩn · 10đ
                  </button>
                  <button
                    type="button"
                    className={`segmented-btn ${configVariant === 'long' ? 'active' : ''}`}
                    onClick={() => handleConfigVariantChange('long')}
                  >
                    Dài · 12đ
                  </button>
                </div>
              </div>

              <div>
                <div className="field-label">
                  <span>Đồng hồ lượt (giây)</span>
                  <Clock size={13} />
                </div>
                <div className="form-grid-3">
                  <div>
                    <div style={{ fontSize: 11, color: 'var(--ink-muted)', marginBottom: 4 }}>
                      Giao dịch (60s)
                    </div>
                    <input
                      type="number"
                      min={15}
                      max={180}
                      className="input-control"
                      value={timerTrade}
                      onChange={(e) => setTimerTrade(Number(e.target.value))}
                    />
                  </div>
                  <div>
                    <div style={{ fontSize: 11, color: 'var(--ink-muted)', marginBottom: 4 }}>
                      Xây dựng (90s)
                    </div>
                    <input
                      type="number"
                      min={20}
                      max={240}
                      className="input-control"
                      value={timerBuild}
                      onChange={(e) => setTimerBuild(Number(e.target.value))}
                    />
                  </div>
                  <div>
                    <div style={{ fontSize: 11, color: 'var(--ink-muted)', marginBottom: 4 }}>
                      Bỏ bài ra 7 (30s)
                    </div>
                    <input
                      type="number"
                      min={10}
                      max={90}
                      className="input-control"
                      value={timerDiscard}
                      onChange={(e) => setTimerDiscard(Number(e.target.value))}
                    />
                  </div>
                </div>
              </div>

              <label className="checkbox-row">
                <span>Cho phép máy tiếp quản tạm khi có người vắng mặt</span>
                <input
                  type="checkbox"
                  checked={allowBotTakeover}
                  onChange={(e) => setAllowBotTakeover(e.target.checked)}
                />
              </label>

              <div style={{ fontSize: 12, color: 'var(--ink-secondary)', background: 'var(--accent-tre-soft)', padding: '8px 12px', borderRadius: 8 }}>
                Phòng riêng <strong>ẩn khỏi danh sách phòng công khai</strong> (0 Bot mặc định). Chỉ bạn bè có mã mời <strong>#LN-XXXX</strong> mới có thể vào bàn.
              </div>

              <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 10 }}>
                <button
                  type="button"
                  className="btn btn-ghost"
                  onClick={() => setShowCreateRoomModal(false)}
                >
                  Hủy
                </button>
                <button type="submit" className="btn btn-bamboo" disabled={isLaunching}>
                  {isLaunching ? 'Đang tạo...' : 'Tạo phòng riêng'}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      {/* ==================== MODAL: TIẾP TỤC VÁN ĐÃ LƯU ==================== */}
      {showSavesModal && (
        <div
          className="modal-backdrop"
          onClick={() => setShowSavesModal(false)}
          role="dialog"
          aria-modal="true"
        >
          <div className="modal-panel" style={{ width: 680 }} onClick={(e) => e.stopPropagation()}>
            <div className="section-header" style={{ padding: '16px 20px', margin: 0 }}>
              <div>
                <h3 className="section-title">Tiếp Tục Ván Đã Lưu</h3>
                <p className="section-subtitle">
                  Danh sách bản lưu xác thực SHA-256 trong cơ sở dữ liệu SQLite ({savedGames.length} bản)
                </p>
              </div>
              <div style={{ display: 'flex', gap: 8 }}>
                <button
                  type="button"
                  className="btn btn-ghost"
                  style={{ padding: '6px 10px', fontSize: 12 }}
                  disabled={loadingSaves}
                  onClick={refreshSaves}
                >
                  <RefreshCw size={14} /> Làm mới
                </button>
                <button
                  type="button"
                  className="btn btn-ghost"
                  style={{ padding: 6 }}
                  onClick={() => setShowSavesModal(false)}
                >
                  <X size={16} />
                </button>
              </div>
            </div>

            <div style={{ padding: 18, overflowY: 'auto', maxHeight: '65vh' }}>
              <div className="rooms-table-wrap">
                <table className="rooms-table">
                  <thead>
                    <tr>
                      <th>Mã lưu</th>
                      <th>Bộ luật</th>
                      <th>Thời gian</th>
                      <th>Trạng thái</th>
                      <th aria-label="Hành động" />
                    </tr>
                  </thead>
                  <tbody>
                    {savedGames.length === 0 && (
                      <tr>
                        <td
                          colSpan={5}
                          style={{ textAlign: 'center', padding: 28, color: 'var(--ink-muted)' }}
                        >
                          {loadingSaves
                            ? 'Đang tải danh sách ván đã lưu từ máy chủ...'
                            : 'Chưa có ván đấu nào được lưu. Trong lúc chơi, mở Cài đặt → Lưu ván đấu để lưu vào SQLite!'}
                        </td>
                      </tr>
                    )}
                    {savedGames.map((save) => (
                      <tr key={save.gameId}>
                        <td>
                          <div className="room-name-cell">{save.roomCode}</div>
                          <div className="room-host-sub">{save.summaryLabel}</div>
                        </td>
                        <td>
                          <span
                            className="badge"
                            style={{
                              background:
                                save.configName === 'fast-game'
                                  ? 'var(--accent-vang-soft)'
                                  : save.configName === 'long-game'
                                    ? 'var(--accent-son-soft)'
                                    : 'var(--accent-cham-soft)',
                              color:
                                save.configName === 'fast-game'
                                  ? 'var(--accent-vang)'
                                  : save.configName === 'long-game'
                                    ? 'var(--accent-son)'
                                    : 'var(--accent-cham)',
                            }}
                          >
                            {save.configName === 'fast-game'
                              ? 'Chơi nhanh · 8đ'
                              : save.configName === 'long-game'
                                ? 'Chơi dài · 12đ'
                                : 'Chuẩn · 10đ'}
                          </span>
                        </td>
                        <td className="timer-cell">{save.playedAt}</td>
                        <td>
                          <span
                            className={`badge ${
                              save.isFinished ? 'status-pill-ingame' : 'status-pill-waiting'
                            }`}
                          >
                            {save.isFinished ? 'Đã xong' : `${save.playerCount} người · Lượt ${save.turnCount}`}
                          </span>
                        </td>
                        <td style={{ textAlign: 'right', whiteSpace: 'nowrap' }}>
                          <button
                            type="button"
                            className="btn btn-primary"
                            style={{ padding: '5px 12px', fontSize: 12 }}
                            disabled={resumingSaveId !== null}
                            onClick={() => void handleResumeSavedGame(save.gameId)}
                          >
                            <Play size={13} />{' '}
                            {resumingSaveId === save.gameId ? 'Đang khôi phục...' : 'Tiếp tục'}
                          </button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          </div>
        </div>
      )}
    </div>
  );
};
