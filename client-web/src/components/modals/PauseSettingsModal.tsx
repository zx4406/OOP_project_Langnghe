// ============================================================================
// PauseSettingsModal — Tab Âm thanh & Cài đặt + Tab Cẩm nang Luật Làng Nghề
// ============================================================================

import React, { useState } from 'react';
import {
  AlertTriangle,
  BookOpen,
  CheckCircle2,
  ChevronDown,
  ChevronUp,
  Flag,
  FolderOpen,
  Home,
  Moon,
  Music,
  Play,
  Save,
  Sliders,
  Sun,
  Volume2,
  VolumeX,
  X,
} from 'lucide-react';
import { audioManager, AudioSettings, SfxKey } from '../../services/AudioManager';
import { ThemeMode } from '../../types/game';

export interface PauseSettingsModalProps {
  initialTab?: 'settings' | 'rules';
  theme: ThemeMode;
  isLiveMode?: boolean;
  roomCode?: string | null;
  isStoreBusy?: boolean;
  saveStatusNotice?: string | null;
  saveStatusError?: string | null;
  isAbandoned?: boolean;
  onSaveGame?: () => void;
  onLoadGame?: () => void;
  onAbandonGame?: () => void;
  onToggleTheme: () => void;
  onClose: () => void;
  onNavigateLobby?: () => void;
}

const SFX_ITEMS: { key: SfxKey; label: string; desc: string }[] = [
  { key: 'sfx-dice', label: 'Tung xúc xắc', desc: 'Tiếng lắc 2d6' },
  { key: 'sfx-build', label: 'Xây dựng & Chế biến', desc: 'Tiếng gõ tre / mõ gỗ' },
  { key: 'sfx-flood', label: 'Nước lớn (Ra 7)', desc: 'Tiếng nước dâng trầm' },
  { key: 'sfx-win', label: 'Chiến thắng', desc: 'Giai điệu ngũ cung' },
];

interface RuleSection {
  id: string;
  title: string;
  tag: string;
  bullets: string[];
}

const RULE_SECTIONS: RuleSection[] = [
  {
    id: 'board',
    title: '1. Bản đồ 19 ô lục giác & Dòng sông Hồng',
    tag: 'Khởi đầu & Địa hình',
    bullets: [
      'Bản đồ gồm 19 ô lục giác (3-4-5-4-3): 4 Đồng lúa, 4 Rừng tre, 3 Lò gốm, 3 Vườn dâu, 4 Bến cá và 1 Đồng hoang.',
      '18 thẻ số từ 2–12 (trừ 7) phân bổ sao cho không có 2 ô số đỏ (6 hoặc 8) nằm kề nhau.',
      'Dòng sông liền mạch dài 8–12 cạnh chạy xuyên bản đồ. Thuyền chỉ đặt trên cạnh sông và tính bằng 2 đoạn khi xét Đường làng dài nhất.',
      'Giai đoạn Chuẩn bị: Mỗi người đặt 2 Nhà + 2 Đường (quy tắc cách nhau ≥ 2 cạnh; KHÔNG được đặt Thuyền khi chuẩn bị) và nhận tài nguyên quanh Nhà thứ 2.',
    ],
  },
  {
    id: 'fish',
    title: '2. Tài nguyên thô & Quy tắc Cá tươi / Cá ươn',
    tag: 'Độc bản Làng Nghề',
    bullets: [
      'Ngân hàng gồm 5 loại tài nguyên thô (19 thẻ mỗi loại = 95 thẻ): Lúa, Tre, Gốm, Tơ, Cá.',
      'Cá tươi mới nhận được đặt dựng đứng. Cuối lượt kế tiếp, Cá chưa dùng sẽ xoay ngang sang trạng thái "Sắp ươn".',
      'Nếu hết lượt đó vẫn không ủ thành Mắm tại Xưởng nghề hoặc dùng để xây/giao dịch, Cá sắp ươn sẽ bị hỏng và trả về ngân hàng.',
      'Đặc quyền Dòng họ Chài lưới: Thẻ Cá không bao giờ bị ươn cuối lượt và miễn mất Cá theo luật Hàng bị ướt khi tung ra 7.',
    ],
  },
  {
    id: 'buildings',
    title: '3. Công trình, Xưởng nghề & Quyền lợi Đình làng',
    tag: 'Chi phí & Điểm danh tiếng',
    bullets: [
      'Đường (1 Tre, 1 Lúa · tối đa 15) · Thuyền (1 Tre, 1 Tơ · tối đa 6, hoặc 1 Tre nếu có Bến thuyền).',
      'Nhà (+1đ · 1 Tre, 1 Lúa, 1 Cá, 1 Gốm · tối đa 5) · Đình làng (+2đ · nâng từ Nhà bằng 2 Lúa, 3 Gốm · tối đa 4).',
      'Khi nâng cấp Đình làng, chọn 1 trong 3 quyền lợi: Chợ làng (đổi Chợ 3:1, không cộng dồn Thương lái), Kho thóc (giới hạn tay bài khi ra 7 tăng 7→9), hoặc Bến thuyền (Thuyền chỉ tốn 1 Tre).',
      'Xưởng nghề (1 Tre, 1 Tơ, 1 Gốm · Thợ cả bỏ Gốm · tối đa 3): Chế biến 1 lần/xưởng/lượt: 2 Tơ→1 Lụa (Tằm tang hoàn +1 Tơ), 2 Gốm→1 Gốm men, 2 Cá→1 Mắm (ưu tiên dùng Cá sắp ươn).',
      'Hàng quý (12 thẻ/loại): Cứ mỗi 3 thẻ Hàng quý bất kỳ cho +1 điểm danh tiếng (tối đa +2đ), hoặc đổi 1 Hàng quý lấy 3 Tài nguyên thô tùy chọn.',
    ],
  },
  {
    id: 'flood',
    title: '4. Nước lớn (Tung ra 7), Hàng bị ướt & Đắp Đê',
    tag: 'Phòng lũ',
    bullets: [
      'Khi tung ra 7, ai giữ nhiều hơn 7 thẻ (hoặc 9 thẻ nếu có Đình Kho thóc) phải bỏ một nửa làm tròn xuống trong 30 giây.',
      'Người tung 7 di chuyển quân Nước lớn sang ô khác không có Đê, chặn sản xuất ô đó và nhận ngay 1 tài nguyên Phù sa đúng loại ô đất vừa đặt (trừ Đồng hoang).',
      'Đê (1 Tre, 1 Lúa · tối đa 3 Đê/người): Đắp lên ô kề công trình của mình để bảo vệ vĩnh viễn ô đó khỏi bị Nước lớn di chuyển vào.',
    ],
  },
  {
    id: 'cards',
    title: '5. 25 Thẻ Hương ước & 10 Thẻ Hội làng',
    tag: 'Chiến thuật & Mục tiêu',
    bullets: [
      'Mua Hương ước tốn 1 Lúa, 1 Cá, 1 Tơ (kho 25 lá / 11 loại: 6 Tuần phu, 3 Giúp nhau, 3 Đồng khởi, 2 Khuyến học, 2 Mở đường, 2 Đắp đê khẩn, 2 Thu mua, 2 Mùa vàng, và 3 lá điểm ẩn: Bia tiến sĩ, Văn chỉ, Miếu thờ).',
      'Thẻ Hương ước vừa mua không được dùng trong cùng lượt (trừ 3 lá +1 điểm ẩn tự lật khi đạt 10 điểm chiến thắng).',
      'Mỗi ván chọn ngẫu nhiên 2 trong 10 thẻ Hội làng (+2đ mỗi thẻ; Dòng họ Lý trưởng được +3đ/thẻ). Hai thẻ có dấu (*) — Đường làng dài nhất & Đội tuần phu — có thể bị cướp khi người khác vượt trội hơn.',
    ],
  },
  {
    id: 'chophien',
    title: '6. Chợ phiên định kỳ (Mỗi 4 vòng)',
    tag: 'Giao thương toàn bàn',
    bullets: [
      'Sau mỗi 4 vòng chơi trọn vẹn, cả bàn mở Chợ phiên.',
      'Giai đoạn 1: Mỗi người được đổi trực tiếp với Chợ theo tỷ lệ ưu đãi 2:1 tối đa 2 lần (Dòng họ Thương lái được +1 lần = 3 lần).',
      'Giai đoạn 2: 2 phút giao dịch tự do giữa mọi người chơi. Mọi giao dịch P2P đều phải đưa & nhận ít nhất 1 thẻ (cấm tặng không).',
    ],
  },
  {
    id: 'presence',
    title: '7. Vắng tạm thời & Làng bỏ hoang',
    tag: 'Xử lý trực tuyến',
    bullets: [
      'Khi bật Tạm nghỉ hoặc mất kết nối ngắn: người chơi ở trạng thái Vắng tạm thời, tự động bỏ qua pha hành động nhưng vẫn nhận tài nguyên từ xúc xắc.',
      'Nếu vắng 3 lượt liên tiếp mà không quay lại, làng chuyển thành Làng bỏ hoang: toàn bộ thẻ trên tay trả về ngân hàng và ngừng sản xuất, nhưng các công trình & đường vẫn giữ nguyên trên bản đồ để duy trì luật khoảng cách và Đường làng dài nhất.',
    ],
  },
];

export const PauseSettingsModal: React.FC<PauseSettingsModalProps> = ({
  initialTab = 'settings',
  theme,
  isLiveMode = false,
  roomCode = null,
  isStoreBusy = false,
  saveStatusNotice = null,
  saveStatusError = null,
  isAbandoned = false,
  onSaveGame,
  onLoadGame,
  onAbandonGame,
  onToggleTheme,
  onClose,
  onNavigateLobby,
}) => {
  const [tab, setTab] = useState<'settings' | 'rules'>(initialTab);
  const [audio, setAudio] = useState<AudioSettings>(() => audioManager.getSettings());
  const [openRuleId, setOpenRuleId] = useState<string>('board');
  const [confirmAbandon, setConfirmAbandon] = useState<boolean>(false);

  const updateAudio = (partial: Partial<AudioSettings>) => {
    const updated = audioManager.updateSettings(partial);
    setAudio(updated);
  };

  const toggleSingleSfx = (key: SfxKey) => {
    updateAudio({
      mutedSfx: {
        ...audio.mutedSfx,
        [key]: !audio.mutedSfx[key],
      },
    });
  };

  return (
    <div className="modal-backdrop" onClick={onClose} role="dialog" aria-modal="true">
      <div
        className="modal-panel ln-modal ln-modal--medium"
        onClick={(e) => e.stopPropagation()}
      >
        <div className="ln-modal__header">
          <div className="ln-modal__title-wrap">
            {tab === 'settings' ? (
              <Sliders size={18} color="var(--accent-vang)" />
            ) : (
              <BookOpen size={18} color="var(--accent-vang)" />
            )}
            <div>
              <h3 className="ln-modal__title">Cài đặt &amp; Cẩm nang Luật Làng Nghề</h3>
              <p className="ln-modal__sub">
                Điều chỉnh âm thanh ngũ cung, giao diện bàn chơi và tra cứu nhanh toàn bộ luật Làng Nghề
              </p>
            </div>
          </div>
          <button type="button" className="btn btn-ghost ln-modal__close" onClick={onClose}>
            <X size={16} />
          </button>
        </div>

        <div className="ln-tabs">
          <button
            type="button"
            className={`ln-tab ${tab === 'settings' ? 'ln-tab--active' : ''}`}
            onClick={() => setTab('settings')}
          >
            <Volume2 size={14} />
            Âm thanh &amp; Cài đặt
          </button>
          <button
            type="button"
            className={`ln-tab ${tab === 'rules' ? 'ln-tab--active' : ''}`}
            onClick={() => setTab('rules')}
          >
            <BookOpen size={14} />
            Cẩm nang Luật Làng Nghề
          </button>
        </div>

        <div className="ln-modal__body">
          {tab === 'settings' ? (
            <div className="settings-stack">
              {/* Nhạc nền BGM */}
              <div className="settings-card">
                <div className="settings-row">
                  <div className="settings-row__label">
                    <Music size={16} color="var(--accent-vang)" />
                    <div>
                      <strong>Nhạc nền đàn tranh ngũ cung (BGM)</strong>
                      <small>Giai điệu dân gian nhẹ nhàng tạo không khí làng quê</small>
                    </div>
                  </div>
                  <button
                    type="button"
                    className={`btn ${audio.bgmEnabled ? 'btn-bamboo' : 'btn-ghost'}`}
                    style={{ padding: '5px 12px', fontSize: 12 }}
                    onClick={() => updateAudio({ bgmEnabled: !audio.bgmEnabled })}
                  >
                    {audio.bgmEnabled ? 'Đang bật' : 'Đang tắt'}
                  </button>
                </div>
                <div className="slider-row">
                  <span>Âm lượng BGM</span>
                  <input
                    type="range"
                    min={0}
                    max={100}
                    value={Math.round(audio.bgmVolume * 100)}
                    onChange={(e) =>
                      updateAudio({ bgmVolume: Number(e.target.value) / 100 })
                    }
                  />
                  <strong>{Math.round(audio.bgmVolume * 100)}%</strong>
                </div>
              </div>

              {/* Hiệu ứng âm thanh SFX */}
              <div className="settings-card">
                <div className="settings-row">
                  <div className="settings-row__label">
                    {audio.sfxEnabled ? (
                      <Volume2 size={16} color="var(--accent-tre)" />
                    ) : (
                      <VolumeX size={16} color="var(--accent-son)" />
                    )}
                    <div>
                      <strong>Hiệu ứng âm thanh (Master SFX)</strong>
                      <small>Xúc xắc, xây dựng, nước lớn và thông báo chiến thắng</small>
                    </div>
                  </div>
                  <button
                    type="button"
                    className={`btn ${audio.sfxEnabled ? 'btn-bamboo' : 'btn-ghost'}`}
                    style={{ padding: '5px 12px', fontSize: 12 }}
                    onClick={() => updateAudio({ sfxEnabled: !audio.sfxEnabled })}
                  >
                    {audio.sfxEnabled ? 'Đang bật' : 'Đã tắt'}
                  </button>
                </div>
                <div className="slider-row">
                  <span>Âm lượng SFX</span>
                  <input
                    type="range"
                    min={0}
                    max={100}
                    value={Math.round(audio.sfxVolume * 100)}
                    onChange={(e) =>
                      updateAudio({ sfxVolume: Number(e.target.value) / 100 })
                    }
                  />
                  <strong>{Math.round(audio.sfxVolume * 100)}%</strong>
                </div>

                <div className="sfx-test-grid">
                  {SFX_ITEMS.map((item) => {
                    const isMuted = audio.mutedSfx[item.key];
                    return (
                      <div key={item.key} className="sfx-test-item">
                        <div>
                          <div className="sfx-test-item__name">{item.label}</div>
                          <div className="sfx-test-item__desc">{item.desc}</div>
                        </div>
                        <div className="sfx-test-item__btns">
                          <button
                            type="button"
                            className="btn btn-ghost"
                            style={{ padding: '4px 8px', fontSize: 11.5 }}
                            onClick={() => toggleSingleSfx(item.key)}
                            title={isMuted ? 'Bật âm này' : 'Tắt âm này'}
                          >
                            {isMuted ? <VolumeX size={13} /> : <Volume2 size={13} />}
                          </button>
                          <button
                            type="button"
                            className="btn btn-gold"
                            style={{ padding: '4px 9px', fontSize: 11.5 }}
                            disabled={!audio.sfxEnabled || isMuted}
                            onClick={() => audioManager.playSfx(item.key)}
                          >
                            <Play size={11} /> Thử
                          </button>
                        </div>
                      </div>
                    );
                  })}
                </div>
              </div>

              {/* Lưu / Tải ván đấu (SQLite) khi đang chơi trực tuyến */}
              {isLiveMode && (onSaveGame || onLoadGame) && (
                <div className="settings-card">
                  <div className="settings-row">
                    <div className="settings-row__label">
                      <Save size={16} color="var(--accent-cham)" />
                      <div>
                        <strong>Lưu &amp; Tải ván đấu ({roomCode ?? 'Trực tuyến'})</strong>
                        <small>Lưu toàn bộ trạng thái bàn cờ xuống SQLite để tiếp tục sau</small>
                      </div>
                    </div>
                    <div style={{ display: 'flex', gap: 8 }}>
                      {onSaveGame && (
                        <button
                          type="button"
                          className="btn btn-bamboo"
                          style={{ padding: '5px 12px', fontSize: 12 }}
                          disabled={isStoreBusy}
                          onClick={onSaveGame}
                        >
                          <Save size={13} /> {isStoreBusy ? 'Đang xử lý...' : 'Lưu ván'}
                        </button>
                      )}
                      {onLoadGame && (
                        <button
                          type="button"
                          className="btn btn-ghost"
                          style={{ padding: '5px 12px', fontSize: 12 }}
                          disabled={isStoreBusy}
                          onClick={onLoadGame}
                        >
                          <FolderOpen size={13} /> Tải lại
                        </button>
                      )}
                    </div>
                  </div>
                  {saveStatusError && (
                    <div
                      style={{
                        marginTop: 8,
                        padding: '6px 10px',
                        borderRadius: 6,
                        background: 'var(--accent-son-soft)',
                        color: 'var(--accent-son)',
                        fontSize: 12,
                        display: 'flex',
                        alignItems: 'center',
                        gap: 6,
                      }}
                    >
                      <AlertTriangle size={13} />
                      <span>{saveStatusError}</span>
                    </div>
                  )}
                  {!saveStatusError && saveStatusNotice && (
                    <div
                      style={{
                        marginTop: 8,
                        padding: '6px 10px',
                        borderRadius: 6,
                        background: 'var(--accent-tre-soft)',
                        color: 'var(--accent-tre)',
                        fontSize: 12,
                        display: 'flex',
                        alignItems: 'center',
                        gap: 6,
                      }}
                    >
                      <CheckCircle2 size={13} />
                      <span>{saveStatusNotice}</span>
                    </div>
                  )}
                </div>
              )}

              {/* Bỏ cuộc (chuyển làng thành Làng bỏ hoang) khi đang chơi trực tuyến */}
              {isLiveMode && onAbandonGame && !isAbandoned && (
                <div className="settings-card">
                  <div className="settings-row">
                    <div className="settings-row__label">
                      <Flag size={16} color="var(--accent-son)" />
                      <div>
                        <strong>Bỏ cuộc (Rời ván đấu)</strong>
                        <small>
                          Làng sẽ chuyển thành Làng bỏ hoang; các người chơi khác vẫn tiếp tục ván
                        </small>
                      </div>
                    </div>
                    {!confirmAbandon ? (
                      <button
                        type="button"
                        className="btn btn-ghost"
                        style={{
                          padding: '5px 12px',
                          fontSize: 12,
                          color: 'var(--accent-son)',
                          borderColor: 'var(--accent-son)',
                        }}
                        onClick={() => setConfirmAbandon(true)}
                      >
                        <Flag size={13} /> Bỏ cuộc
                      </button>
                    ) : (
                      <div style={{ display: 'flex', gap: 6 }}>
                        <button
                          type="button"
                          className="btn btn-ghost"
                          style={{ padding: '5px 10px', fontSize: 12 }}
                          onClick={() => setConfirmAbandon(false)}
                        >
                          Hủy
                        </button>
                        <button
                          type="button"
                          className="btn btn-primary"
                          style={{ padding: '5px 10px', fontSize: 12 }}
                          onClick={() => {
                            setConfirmAbandon(false);
                            onAbandonGame();
                            onClose();
                          }}
                        >
                          Xác nhận bỏ cuộc
                        </button>
                      </div>
                    )}
                  </div>
                </div>
              )}

              {/* Giao diện Giấy Dó / Gỗ Cổ */}
              <div className="settings-card">
                <div className="settings-row">
                  <div className="settings-row__label">
                    {theme === 'paper' ? (
                      <Sun size={16} color="var(--accent-vang)" />
                    ) : (
                      <Moon size={16} color="var(--accent-vang)" />
                    )}
                    <div>
                      <strong>Chủ đề bàn chơi (Giấy Dó / Gỗ Cổ)</strong>
                      <small>Chuyển đổi tức thì phong cách Tranh Đông Hồ sáng hoặc Gỗ lim tối</small>
                    </div>
                  </div>
                </div>
                <div className="theme-pick-grid">
                  <button
                    type="button"
                    className={`theme-card ${theme === 'paper' ? 'theme-card--active' : ''}`}
                    onClick={() => theme !== 'paper' && onToggleTheme()}
                  >
                    <span className="theme-swatch theme-swatch--paper" />
                    <div>
                      <strong>Giấy Dó (Sáng)</strong>
                      <small>Nền giấy thủ công ấm mắt</small>
                    </div>
                  </button>
                  <button
                    type="button"
                    className={`theme-card ${theme === 'wood' ? 'theme-card--active' : ''}`}
                    onClick={() => theme !== 'wood' && onToggleTheme()}
                  >
                    <span className="theme-swatch theme-swatch--wood" />
                    <div>
                      <strong>Gỗ Cổ (Tối)</strong>
                      <small>Bàn gỗ lim dịu mắt ban đêm</small>
                    </div>
                  </button>
                </div>
              </div>
            </div>
          ) : (
            /* TAB 2: CẨM NANG LUẬT LÀNG NGHỀ ACCORDION */
            <div className="rules-accordion">
              {RULE_SECTIONS.map((sec) => {
                const isOpen = openRuleId === sec.id;
                return (
                  <div
                    key={sec.id}
                    className={`rule-acc-item ${isOpen ? 'rule-acc-item--open' : ''}`}
                  >
                    <button
                      type="button"
                      className="rule-acc-head"
                      onClick={() => setOpenRuleId(isOpen ? '' : sec.id)}
                    >
                      <div className="rule-acc-head__left">
                        <span className="rule-acc-title">{sec.title}</span>
                        <span className="rule-acc-tag">{sec.tag}</span>
                      </div>
                      {isOpen ? <ChevronUp size={16} /> : <ChevronDown size={16} />}
                    </button>
                    {isOpen && (
                      <ul className="rule-acc-body">
                        {sec.bullets.map((b, idx) => (
                          <li key={idx}>{b}</li>
                        ))}
                      </ul>
                    )}
                  </div>
                );
              })}
            </div>
          )}
        </div>

        <div className="ln-modal__footer">
          {onNavigateLobby && (
            <button
              type="button"
              className="btn btn-ghost"
              onClick={() => {
                onClose();
                onNavigateLobby();
              }}
            >
              <Home size={14} /> Về Sảnh chính
            </button>
          )}
          <button type="button" className="btn btn-primary" onClick={onClose}>
            Tiếp tục ván đấu
          </button>
        </div>
      </div>
    </div>
  );
};
