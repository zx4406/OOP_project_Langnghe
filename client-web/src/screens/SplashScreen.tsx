// ============================================================================
// Làng Nghề — Màn Hình Mở Đầu (SplashScreen · Tranh Khắc Gỗ Giấy Dó)
// ============================================================================

import React, { useEffect, useState } from 'react';
import {
  ArrowRight,
  BookOpen,
  Lightbulb,
  Moon,
  Play,
  ScrollText,
  Sparkles,
  Sun,
} from 'lucide-react';
import { ScreenId, ThemeMode } from '../types/game';
import { SplashLandscapeSvg } from '../components/artwork/DongHoArtwork';
import { PieceIcon } from '../components/shared/ResourceIcons';
import { QuickOnboardingModal } from '../components/modals/QuickOnboardingModal';
import { CardLibraryModal } from '../components/modals/CardLibraryModal';
import './TitleLobbyScreen.css';

export interface SplashScreenProps {
  theme: ThemeMode;
  initialModal?: 'onboarding' | 'cards' | null;
  onToggleTheme: () => void;
  onStartGame: (scenario?: string) => void;
  onNavigate: (screen: ScreenId) => void;
}

export const GAMEPLAY_TIPS: string[] = [
  'Mẹo: Đắp Đê sớm quanh ô sản xuất chủ lực để miễn nhiễm Nước lớn vĩnh viễn.',
  'Mẹo: Ủ 2 Cá thành Mắm trước cuối lượt kẻo thẻ Cá xoay ngang bị ươn ở lượt sau.',
  'Mẹo: Canh vòng 4 họp Chợ phiên để đổi Chợ ưu đãi 2:1 và thương lượng tự do 2 phút.',
  'Mẹo: Thuyền đặt trên cạnh sông tính bằng 2 đoạn cho mục tiêu Đường làng dài nhất.',
  'Mẹo: Mỗi 3 thẻ Hàng quý (Lụa, Gốm men, Mắm) trên tay cộng +1 điểm danh tiếng (tối đa +2đ).',
  'Mẹo: Nâng cấp Đình làng nên chọn Kho thóc để nâng giới hạn bài khi tung 7 từ 7 lên 9 thẻ.',
];

export const SplashScreen: React.FC<SplashScreenProps> = ({
  theme,
  initialModal = null,
  onToggleTheme,
  onStartGame,
  onNavigate,
}) => {
  const [showOnboarding, setShowOnboarding] = useState(initialModal === 'onboarding');
  const [showCardLibrary, setShowCardLibrary] = useState(initialModal === 'cards');
  const [tipIndex, setTipIndex] = useState(0);

  useEffect(() => {
    const timer = window.setInterval(() => {
      setTipIndex((i) => (i + 1) % GAMEPLAY_TIPS.length);
    }, 9000);
    return () => window.clearInterval(timer);
  }, []);

  const handleNextTip = () => {
    setTipIndex((i) => (i + 1) % GAMEPLAY_TIPS.length);
  };

  return (
    <div className="screen-shell splash-shell">
      {/* Subtle Top Strip */}
      <header className="splash-topbar">
        <span className="splash-meta-badge">
          <Sparkles size={13} color="var(--accent-son)" />
          3–4 người chơi · 19 ô đất · 10 điểm danh tiếng
        </span>

        <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
          <button
            type="button"
            className="paper-nav-pill"
            onClick={() => setShowCardLibrary(true)}
          >
            <ScrollText size={14} /> Thư viện thẻ
          </button>
          <button
            type="button"
            className="theme-toggle splash-theme-toggle"
            onClick={onToggleTheme}
            aria-label="Đổi giao diện Giấy Dó hoặc Gỗ Cổ"
          >
            <span className={`theme-toggle-opt ${theme === 'paper' ? 'is-on' : ''}`}>
              <Sun size={13} /> Giấy Dó
            </span>
            <span className={`theme-toggle-opt ${theme === 'wood' ? 'is-on' : ''}`}>
              <Moon size={13} /> Gỗ Cổ
            </span>
          </button>
        </div>
      </header>

      {/* Centered 2-Column Editorial Hero */}
      <main className="splash-main">
        <section className="splash-grid">
          {/* Left Column: Emblem, Title, Subtitle, Pill CTAs */}
          <div className="splash-left">
            <div className="splash-brand-row">
              <span className="splash-emblem" aria-hidden="true">
                <PieceIcon kind="Dinh" size={30} color="#FFF8EB" />
              </span>
              <div>
                <div className="splash-eyebrow">Trò chơi bàn chiến thuật dân gian</div>
                <h1 className="splash-title font-display">Làng Nghề</h1>
              </div>
            </div>

            <p className="splash-subtitle">
              Bãi bồi Sông Hồng · Tranh khắc gỗ dân gian
            </p>

            <p className="splash-lead">
              Dẫn dắt một trong 5 Dòng họ lập làng ven sông, dựng Xưởng nghề chế biến
              Lụa – Gốm men – Mắm, đắp Đê giữ mùa màng trước Nước lớn và cán mốc 10 điểm danh tiếng.
            </p>

            <div className="splash-cta-group">
              <button
                type="button"
                className="btn btn-primary splash-cta-primary"
                onClick={() => onNavigate('lobby')}
              >
                Vào sảnh chơi <ArrowRight size={17} />
              </button>
              <button
                type="button"
                className="btn btn-ghost splash-cta-outline"
                onClick={() => setShowOnboarding(true)}
              >
                <BookOpen size={16} /> Hướng dẫn nhanh
              </button>
            </div>

            <div className="splash-secondary-row">
              <button
                type="button"
                className="splash-subtle-link"
                onClick={() => onStartGame('normal')}
              >
                <Play size={14} /> Chơi ngay PvE
              </button>
              <span className="splash-dot-sep" aria-hidden="true">·</span>
              <button
                type="button"
                className="splash-subtle-link"
                onClick={() => onNavigate('matchmaking')}
              >
                Ghép trận PvP
              </button>
              <span className="splash-dot-sep" aria-hidden="true">·</span>
              <button
                type="button"
                className="splash-subtle-link"
                onClick={() => onNavigate('guide')}
              >
                Luật chơi đầy đủ
              </button>
            </div>
          </div>

          {/* Right Column: Framed Handcrafted Woodblock Landscape */}
          <div className="splash-art-card">
            <div className="splash-art-frame">
              <SplashLandscapeSvg className="splash-landscape-svg" />
            </div>
            <div className="splash-art-caption">
              <span>Đình làng · Cây đa · Thuyền sông Hồng · Đồng lúa bãi bồi</span>
              <span className="splash-seal-tag">Khắc gỗ thủ công</span>
            </div>
          </div>
        </section>
      </main>

      {/* Bottom Footer Bar with Rotating Tips */}
      <footer className="splash-footer">
        <div className="splash-footer-left">
          Bãi bồi Sông Hồng · 19 ô lục giác · Thủ công truyền thống
        </div>
        <button
          type="button"
          className="splash-tip-btn"
          onClick={handleNextTip}
          title="Nhấn để xem mẹo tiếp theo"
        >
          <Lightbulb size={14} color="var(--accent-vang)" style={{ flexShrink: 0 }} />
          <span>{GAMEPLAY_TIPS[tipIndex]}</span>
          <span className="splash-tip-index">
            {tipIndex + 1}/{GAMEPLAY_TIPS.length}
          </span>
        </button>
      </footer>

      {showOnboarding && (
        <QuickOnboardingModal
          onClose={() => setShowOnboarding(false)}
          onStartGame={() => onStartGame('normal')}
          onNavigate={onNavigate}
        />
      )}

      {showCardLibrary && (
        <CardLibraryModal onClose={() => setShowCardLibrary(false)} />
      )}
    </div>
  );
};
