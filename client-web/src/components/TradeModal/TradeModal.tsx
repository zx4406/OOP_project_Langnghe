// ============================================================================
// TradeModal — 3 Tab: Giao dịch người chơi (P2P) · Đổi với Chợ · Chợ phiên (2:1)
// Tuân thủ chặt GDD: không tặng không, tỷ lệ 4:1 / 3:1 không cộng dồn,
// 1 Hàng quý → 3 Tài nguyên thô, Chợ phiên 2:1 (tối đa 2 lần, Thương lái 3) + 2 phút tự do
// ============================================================================

import React, { useState } from 'react';
import {
  AlertCircle,
  ArrowLeftRight,
  Check,
  Clock,
  Minus,
  Plus,
  Send,
  Sparkles,
  Store,
  Users,
  X,
} from 'lucide-react';
import { GoodsType, PlayerViewDto, ResourceType } from '../../types/game';
import { RESOURCE_META, ResourceIcon } from '../shared/ResourceIcons';

export interface TradeModalProps {
  view: PlayerViewDto;
  initialTab?: 'p2p' | 'bank' | 'chophien';
  onClose: () => void;
  onEndPhase?: () => void;
  onAcceptOffer: (offerId: string) => void;
  onDeclineOffer: (offerId: string) => void;
  onCreateOffer: (offer: {
    toPlayerId: string | null;
    give: Partial<Record<ResourceType | GoodsType, number>>;
    want: Partial<Record<ResourceType | GoodsType, number>>;
  }) => void;
  onBankTrade: (giveRes: ResourceType, giveAmount: number, wantRes: ResourceType) => void;
  onLuxuryConvert: (giveGoods: GoodsType, wants: ResourceType[]) => void;
  onChoPhienTrade: (giveRes: ResourceType, wantRes: ResourceType) => void;
}

const RAW_KEYS: ResourceType[] = ['Lua', 'Tre', 'Gom', 'To', 'Ca'];
const GOODS_KEYS: GoodsType[] = ['LuaSilk', 'GomMen', 'Mam'];
const ALL_CARD_KEYS: (ResourceType | GoodsType)[] = [...RAW_KEYS, ...GOODS_KEYS];

function formatMMSS(sec: number): string {
  const safe = Math.max(0, Math.floor(sec));
  const m = Math.floor(safe / 60);
  const s = safe % 60;
  return `${m}:${s.toString().padStart(2, '0')}`;
}

export const TradeModal: React.FC<TradeModalProps> = ({
  view,
  initialTab,
  onClose,
  onEndPhase,
  onAcceptOffer,
  onDeclineOffer,
  onCreateOffer,
  onBankTrade,
  onLuxuryConvert,
  onChoPhienTrade,
}) => {
  const isChoPhienActive =
    view.phase === 'ChoPhienMarket' || view.phase === 'ChoPhienFreeTrade';

  const [tab, setTab] = useState<'p2p' | 'bank' | 'chophien'>(
    initialTab ??
      (view.phase === 'ChoPhienMarket'
        ? 'chophien'
        : view.phase === 'ChoPhienFreeTrade'
        ? 'p2p'
        : 'p2p')
  );

  const me = view.players.find((p) => p.id === view.myPlayerId) ?? view.players[0];
  const otherPlayers = view.players.filter((p) => p.id !== me.id);
  const isMyTurn = view.currentPlayerId === me.id;
  const isMyPending = view.pendingPlayers
    ? view.pendingPlayers.includes(me.id)
    : true;
  const canProposeP2P =
    (view.phase === 'Trade' && isMyTurn) ||
    (view.phase === 'ChoPhienFreeTrade' && isMyPending);
  const canRespondP2P =
    view.phase === 'Trade' || view.phase === 'ChoPhienFreeTrade';
  const canBankInPhase = view.phase === 'Trade' && isMyTurn;
  const canChoPhienMarketNow = view.phase === 'ChoPhienMarket' && isMyTurn;

  // --- P2P State ---
  const [targetId, setTargetId] = useState<string>('ALL');
  const [giveMap, setGiveMap] = useState<Partial<Record<ResourceType | GoodsType, number>>>({});
  const [wantMap, setWantMap] = useState<Partial<Record<ResourceType | GoodsType, number>>>({});

  // --- Bank Trade State ---
  const isThuongLai = me.clanId === 'ThuongLai';
  const hasChoLang = me.dinhBenefits.includes('ChoLang');
  const marketRatio = isThuongLai || hasChoLang ? 3 : 4;
  const [bankGive, setBankGive] = useState<ResourceType>('Lua');
  const [bankWant, setBankWant] = useState<ResourceType>('Gom');

  // --- Luxury 1 → 3 Raw State ---
  const [luxGive, setLuxGive] = useState<GoodsType>('LuaSilk');
  const [luxWants, setLuxWants] = useState<Record<ResourceType, number>>({
    Lua: 1,
    Tre: 1,
    Gom: 1,
    To: 0,
    Ca: 0,
  });

  // --- Chợ phiên 2:1 State ---
  const maxChoPhienTrades = isThuongLai ? 3 : 2;
  const [cpGive, setCpGive] = useState<ResourceType>('Ca');
  const [cpWant, setCpWant] = useState<ResourceType>('Gom');

  const getMyCount = (key: ResourceType | GoodsType): number => {
    if (RAW_KEYS.includes(key as ResourceType)) {
      return view.myHand.raw[key as ResourceType] ?? 0;
    }
    return view.myHand.goods[key as GoodsType] ?? 0;
  };

  // Kiểm tra P2P offer hợp lệ theo GDD
  const totalGive = Object.values(giveMap).reduce((s, n) => s + (n ?? 0), 0);
  const totalWant = Object.values(wantMap).reduce((s, n) => s + (n ?? 0), 0);
  const overlappingCard = ALL_CARD_KEYS.find(
    (k) => (giveMap[k] ?? 0) > 0 && (wantMap[k] ?? 0) > 0
  );
  const canSendOffer =
    canProposeP2P && totalGive >= 1 && totalWant >= 1 && !overlappingCard;

  const adjustP2P = (
    side: 'give' | 'want',
    key: ResourceType | GoodsType,
    delta: number
  ) => {
    const setter = side === 'give' ? setGiveMap : setWantMap;
    setter((prev) => {
      const curr = prev[key] ?? 0;
      const maxVal = side === 'give' ? getMyCount(key) : 6;
      const next = Math.max(0, Math.min(maxVal, curr + delta));
      const copy = { ...prev };
      if (next === 0) delete copy[key];
      else copy[key] = next;
      return copy;
    });
  };

  const handleSendOffer = () => {
    if (!canSendOffer) return;
    onCreateOffer({
      toPlayerId: targetId === 'ALL' ? null : targetId,
      give: giveMap,
      want: wantMap,
    });
    setGiveMap({});
    setWantMap({});
  };

  // Kiểm tra xem mình có đủ bài để chấp nhận lời đề nghị đến không
  const canAcceptOffer = (want: Partial<Record<ResourceType | GoodsType, number>>) =>
    (Object.entries(want) as [ResourceType | GoodsType, number][]).every(
      ([k, amt]) => getMyCount(k) >= amt
    );

  // Luxury convert total = 3
  const luxWantTotal = Object.values(luxWants).reduce((s, n) => s + n, 0);
  const canConvertLuxury =
    canBankInPhase &&
    (view.myHand.goods[luxGive] ?? 0) >= 1 &&
    luxWantTotal === 3 &&
    RAW_KEYS.every((r) => luxWants[r] <= (view.bank.raw[r] ?? 0));

  const adjustLuxWant = (res: ResourceType, delta: number) => {
    setLuxWants((prev) => {
      const curr = prev[res];
      if (delta > 0 && luxWantTotal >= 3) return prev;
      if (delta > 0 && curr + 1 > (view.bank.raw[res] ?? 0)) return prev;
      const next = Math.max(0, Math.min(3, curr + delta));
      return { ...prev, [res]: next };
    });
  };

  const handleLuxurySubmit = () => {
    if (!canConvertLuxury) return;
    const flatWants: ResourceType[] = [];
    RAW_KEYS.forEach((r) => {
      for (let i = 0; i < luxWants[r]; i++) flatWants.push(r);
    });
    onLuxuryConvert(luxGive, flatWants);
  };

  const canBankTrade =
    canBankInPhase &&
    bankGive !== bankWant &&
    (view.myHand.raw[bankGive] ?? 0) >= marketRatio &&
    (view.bank.raw[bankWant] ?? 0) >= 1;

  const canChoPhienTrade =
    canChoPhienMarketNow &&
    view.choPhienMarketTradesLeft > 0 &&
    cpGive !== cpWant &&
    (view.myHand.raw[cpGive] ?? 0) >= 2 &&
    (view.bank.raw[cpWant] ?? 0) >= 1;

  const mutedPlayerIds = new Set(
    view.players.filter((p) => p.tradeMuted).map((p) => p.id)
  );
  const pendingOffers = view.tradeOffers.filter(
    (o) =>
      o.status === 'Pending' &&
      (o.fromPlayerId === me.id || !mutedPlayerIds.has(o.fromPlayerId))
  );
  const roundsToChoPhien = view.round % 4 === 0 && view.round > 0 ? 0 : 4 - (view.round % 4);

  return (
    <div className="modal-backdrop" onClick={onClose} role="dialog" aria-modal="true">
      <div
        className="modal-panel ln-modal ln-modal--wide"
        onClick={(e) => e.stopPropagation()}
      >
        {/* Header */}
        <div className="ln-modal__header">
          <div className="ln-modal__title-wrap">
            <ArrowLeftRight size={18} color="var(--accent-vang)" />
            <div>
              <h3 className="ln-modal__title">Bến Giao Dịch &amp; Chợ Làng</h3>
              <p className="ln-modal__sub">
                Thương lượng giữa các dòng họ, đổi Chợ ({marketRatio}:1) hoặc họp Chợ phiên 2:1
              </p>
            </div>
          </div>
          <button type="button" className="btn btn-ghost ln-modal__close" onClick={onClose}>
            <X size={16} />
          </button>
        </div>

        {/* 3 Tabs */}
        <div className="ln-tabs">
          <button
            type="button"
            className={`ln-tab ${tab === 'p2p' ? 'ln-tab--active' : ''}`}
            onClick={() => setTab('p2p')}
          >
            <Users size={14} />
            Giao dịch người chơi (P2P)
            {pendingOffers.length > 0 && (
              <span className="ln-tab__pill">{pendingOffers.length}</span>
            )}
          </button>
          <button
            type="button"
            className={`ln-tab ${tab === 'bank' ? 'ln-tab--active' : ''}`}
            onClick={() => setTab('bank')}
          >
            <Store size={14} />
            Đổi với Chợ ({marketRatio}:1 &amp; Hàng quý)
          </button>
          <button
            type="button"
            className={`ln-tab ${tab === 'chophien' ? 'ln-tab--active' : ''} ${
              isChoPhienActive ? 'ln-tab--gold' : ''
            }`}
            onClick={() => setTab('chophien')}
          >
            <Sparkles size={14} />
            Chợ phiên (2:1)
            {isChoPhienActive && (
              <span className="ln-tab__pill ln-tab__pill--live">ĐANG HỌP</span>
            )}
          </button>
        </div>

        {/* Body */}
        <div className="ln-modal__body">
          {/* TAB 1: P2P */}
          {tab === 'p2p' && (
            <div className="trade-p2p">
              {/* Incoming / Active Offers */}
              <div className="trade-box">
                <div className="trade-box__head">
                  <span>Đề nghị đang mở ({pendingOffers.length})</span>
                  <span className="trade-hint">Chỉ chấp nhận khi có đủ thẻ đối ứng</span>
                </div>
                {pendingOffers.length === 0 ? (
                  <div className="trade-empty">
                    Chưa có lời mời giao dịch nào. Hãy tạo đề nghị bên dưới!
                  </div>
                ) : (
                  <div className="offer-list">
                    {pendingOffers.map((offer) => {
                      const fromP = view.players.find((p) => p.id === offer.fromPlayerId);
                      const targetP = offer.toPlayerId
                        ? view.players.find((p) => p.id === offer.toPlayerId)
                        : null;
                      const isMine = offer.fromPlayerId === me.id;
                      const isAddressedToMe =
                        !offer.toPlayerId || offer.toPlayerId === me.id;
                      const affordable = canAcceptOffer(offer.want);
                      return (
                        <div key={offer.id} className="offer-row">
                          <div className="offer-row__actor">
                            <span
                              className="player-dot"
                              style={{ background: fromP?.color ?? '#888' }}
                            />
                            <strong>{isMine ? 'Bạn đề nghị' : fromP?.name ?? 'Người chơi'}</strong>
                            <span className="trade-hint">
                              → {targetP ? targetP.name : 'Cả bàn'}
                            </span>
                          </div>

                          <div className="offer-row__cards">
                            <span className="offer-dir">Đưa:</span>
                            {(
                              Object.entries(offer.give) as [ResourceType | GoodsType, number][]
                            ).map(([k, amt]) => (
                              <span key={k} className="mini-card-pill">
                                <ResourceIcon type={k} size={14} />
                                {amt} {RESOURCE_META[k].label}
                              </span>
                            ))}
                            <span className="offer-arrow">⇄</span>
                            <span className="offer-dir">Nhận:</span>
                            {(
                              Object.entries(offer.want) as [ResourceType | GoodsType, number][]
                            ).map(([k, amt]) => (
                              <span key={k} className="mini-card-pill">
                                <ResourceIcon type={k} size={14} />
                                {amt} {RESOURCE_META[k].label}
                              </span>
                            ))}
                          </div>

                          <div className="offer-row__actions">
                            {isMine ? (
                              <button
                                type="button"
                                className="btn btn-ghost"
                                style={{ padding: '4px 10px', fontSize: 12 }}
                                disabled={!canRespondP2P}
                                onClick={() => onDeclineOffer(offer.id)}
                              >
                                Hủy đề nghị
                              </button>
                            ) : isAddressedToMe ? (
                              <>
                                <button
                                  type="button"
                                  className="btn btn-bamboo"
                                  style={{ padding: '5px 10px', fontSize: 12 }}
                                  disabled={!affordable || !canRespondP2P}
                                  onClick={() => onAcceptOffer(offer.id)}
                                >
                                  <Check size={13} /> Chấp nhận
                                </button>
                                <button
                                  type="button"
                                  className="btn btn-ghost"
                                  style={{ padding: '5px 10px', fontSize: 12 }}
                                  disabled={!canRespondP2P}
                                  onClick={() => onDeclineOffer(offer.id)}
                                >
                                  Từ chối
                                </button>
                              </>
                            ) : (
                              <span className="trade-hint">
                                Gửi riêng cho {targetP?.name ?? 'người khác'}
                              </span>
                            )}
                          </div>
                        </div>
                      );
                    })}
                  </div>
                )}
              </div>

              {/* Create New Offer */}
              <div className="trade-box">
                <div className="trade-box__head">
                  <span>Tạo đề nghị giao dịch mới</span>
                  <div className="target-selector">
                    <span className="trade-hint">Gửi tới:</span>
                    <button
                      type="button"
                      className={`target-chip ${targetId === 'ALL' ? 'target-chip--active' : ''}`}
                      onClick={() => setTargetId('ALL')}
                    >
                      Cả bàn
                    </button>
                    {otherPlayers.map((p) => {
                      const unavailable = p.presence === 'Abandoned' || p.tradeMuted;
                      return (
                        <button
                          key={p.id}
                          type="button"
                          disabled={unavailable}
                          className={`target-chip ${targetId === p.id ? 'target-chip--active' : ''}`}
                          onClick={() => setTargetId(p.id)}
                          title={
                            p.presence === 'Abandoned'
                              ? 'Làng bỏ hoang không thể giao dịch'
                              : p.tradeMuted
                              ? 'Đã tắt giao dịch người chơi này'
                              : p.name
                          }
                        >
                          <span className="player-dot" style={{ background: p.color }} />
                          {p.name.split(' ')[0]} {p.name.split(' ')[1] ?? ''}
                        </button>
                      );
                    })}
                  </div>
                </div>

                <div className="trade-columns">
                  {/* Bạn đưa */}
                  <div className="trade-col">
                    <div className="trade-col__title">
                      Bạn đưa ra ({totalGive} thẻ)
                    </div>
                    <div className="card-stepper-grid">
                      {ALL_CARD_KEYS.map((k) => {
                        const owned = getMyCount(k);
                        const qty = giveMap[k] ?? 0;
                        return (
                          <div
                            key={k}
                            className={`card-stepper ${qty > 0 ? 'card-stepper--picked' : ''}`}
                          >
                            <div className="card-stepper__info">
                              <ResourceIcon type={k} size={15} />
                              <span>{RESOURCE_META[k].label}</span>
                              <small>có {owned}</small>
                            </div>
                            <div className="card-stepper__ctrl">
                              <button
                                type="button"
                                disabled={qty <= 0}
                                onClick={() => adjustP2P('give', k, -1)}
                              >
                                <Minus size={11} />
                              </button>
                              <span>{qty}</span>
                              <button
                                type="button"
                                disabled={qty >= owned}
                                onClick={() => adjustP2P('give', k, 1)}
                              >
                                <Plus size={11} />
                              </button>
                            </div>
                          </div>
                        );
                      })}
                    </div>
                  </div>

                  {/* Bạn muốn */}
                  <div className="trade-col">
                    <div className="trade-col__title">
                      Bạn muốn nhận ({totalWant} thẻ)
                    </div>
                    <div className="card-stepper-grid">
                      {ALL_CARD_KEYS.map((k) => {
                        const qty = wantMap[k] ?? 0;
                        return (
                          <div
                            key={k}
                            className={`card-stepper ${qty > 0 ? 'card-stepper--picked' : ''}`}
                          >
                            <div className="card-stepper__info">
                              <ResourceIcon type={k} size={15} />
                              <span>{RESOURCE_META[k].label}</span>
                              <small>{RESOURCE_META[k].isGoods ? 'Hàng quý' : 'Thô'}</small>
                            </div>
                            <div className="card-stepper__ctrl">
                              <button
                                type="button"
                                disabled={qty <= 0}
                                onClick={() => adjustP2P('want', k, -1)}
                              >
                                <Minus size={11} />
                              </button>
                              <span>{qty}</span>
                              <button
                                type="button"
                                disabled={qty >= 6}
                                onClick={() => adjustP2P('want', k, 1)}
                              >
                                <Plus size={11} />
                              </button>
                            </div>
                          </div>
                        );
                      })}
                    </div>
                  </div>
                </div>

                <div className="trade-footer-rule">
                  <div className="rule-note">
                    <AlertCircle size={14} />
                    {!canProposeP2P ? (
                      <span style={{ color: 'var(--accent-son)', fontWeight: 700 }}>
                        Chỉ tạo đề nghị trong Pha Giao dịch (đến lượt bạn) hoặc Pha Giao dịch tự do Chợ phiên.
                      </span>
                    ) : overlappingCard ? (
                      <span style={{ color: 'var(--accent-son)', fontWeight: 700 }}>
                        Không thể vừa đưa vừa nhận cùng loại thẻ ({RESOURCE_META[overlappingCard].label}).
                      </span>
                    ) : (
                      <span>
                        Luật Làng Nghề: Phải đưa &amp; nhận ít nhất 1 thẻ, không được tặng không.
                      </span>
                    )}
                  </div>
                  <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
                    {view.phase === 'ChoPhienFreeTrade' &&
                      view.legalActions.canEndPhase &&
                      onEndPhase && (
                        <button
                          type="button"
                          className="btn btn-gold"
                          onClick={() => {
                            onEndPhase();
                            onClose();
                          }}
                        >
                          <Check size={14} />
                          Hoàn tất Chợ phiên
                        </button>
                      )}
                    <button
                      type="button"
                      className="btn btn-primary"
                      disabled={!canSendOffer}
                      onClick={handleSendOffer}
                    >
                      <Send size={14} />
                      Gửi lời mời giao dịch
                    </button>
                  </div>
                </div>
              </div>
            </div>
          )}

          {/* TAB 2: BANK & LUXURY */}
          {tab === 'bank' && (
            <div className="trade-bank-stack">
              {/* Section A: Đổi Chợ 4:1 hoặc 3:1 */}
              <div className="trade-box">
                <div className="trade-box__head">
                  <span>Đổi tài nguyên với Chợ làng</span>
                  <span className="badge" style={{ background: 'var(--accent-vang-soft)', color: '#8A5804' }}>
                    Tỷ lệ của bạn: {marketRatio}:1{' '}
                    {isThuongLai && hasChoLang
                      ? '(Thương lái / Chợ làng · không cộng dồn)'
                      : isThuongLai
                      ? '(Quyền lợi Thương lái)'
                      : hasChoLang
                      ? '(Đình Chợ làng)'
                      : '(Mặc định)'}
                  </span>
                </div>

                <div className="bank-exchange-grid">
                  <div>
                    <div className="trade-col__title">Trả {marketRatio} thẻ giống nhau</div>
                    <div className="res-pick-row">
                      {RAW_KEYS.map((r) => {
                        const count = view.myHand.raw[r] ?? 0;
                        const enough = count >= marketRatio;
                        return (
                          <button
                            key={r}
                            type="button"
                            className={`res-pick-btn ${bankGive === r ? 'res-pick-btn--active' : ''}`}
                            disabled={!enough}
                            onClick={() => setBankGive(r)}
                          >
                            <ResourceIcon type={r} size={18} />
                            <span>{RESOURCE_META[r].label}</span>
                            <small>có {count}</small>
                          </button>
                        );
                      })}
                    </div>
                  </div>

                  <div className="bank-exchange-arrow">→</div>

                  <div>
                    <div className="trade-col__title">Nhận 1 thẻ từ Ngân hàng</div>
                    <div className="res-pick-row">
                      {RAW_KEYS.map((r) => {
                        const stock = view.bank.raw[r] ?? 0;
                        return (
                          <button
                            key={r}
                            type="button"
                            className={`res-pick-btn ${bankWant === r ? 'res-pick-btn--active' : ''}`}
                            disabled={stock <= 0 || r === bankGive}
                            onClick={() => setBankWant(r)}
                          >
                            <ResourceIcon type={r} size={18} />
                            <span>{RESOURCE_META[r].label}</span>
                            <small>kho {stock}</small>
                          </button>
                        );
                      })}
                    </div>
                  </div>
                </div>

                <div className="trade-footer-rule">
                  <span className="trade-hint">
                    {canBankInPhase
                      ? `Đổi ${marketRatio} ${RESOURCE_META[bankGive].label} lấy 1 ${RESOURCE_META[bankWant].label} trực tiếp với Chợ.`
                      : 'Chỉ đổi với Chợ trong Pha Giao dịch khi đến lượt của bạn.'}
                  </span>
                  <button
                    type="button"
                    className="btn btn-bamboo"
                    disabled={!canBankTrade}
                    onClick={() => onBankTrade(bankGive, marketRatio, bankWant)}
                  >
                    <ArrowLeftRight size={14} />
                    Đổi {marketRatio}:1 ngay
                  </button>
                </div>
              </div>

              {/* Section B: Đổi Hàng quý 1 → 3 Tài nguyên thô */}
              <div className="trade-box">
                <div className="trade-box__head">
                  <span>Đổi Hàng quý (1 Hàng quý → 3 Tài nguyên thô tùy chọn)</span>
                  <span className="badge" style={{ background: 'var(--accent-cham-soft)', color: 'var(--accent-cham)' }}>
                    Đã chọn {luxWantTotal}/3 thẻ nhận
                  </span>
                </div>

                <div className="luxury-convert-grid">
                  <div>
                    <div className="trade-col__title">Chọn 1 Hàng quý để đổi</div>
                    <div className="res-pick-row">
                      {GOODS_KEYS.map((g) => {
                        const count = view.myHand.goods[g] ?? 0;
                        return (
                          <button
                            key={g}
                            type="button"
                            className={`res-pick-btn ${luxGive === g ? 'res-pick-btn--active' : ''}`}
                            disabled={count <= 0}
                            onClick={() => setLuxGive(g)}
                          >
                            <ResourceIcon type={g} size={20} />
                            <span>{RESOURCE_META[g].label}</span>
                            <small>có {count}</small>
                          </button>
                        );
                      })}
                    </div>
                  </div>

                  <div>
                    <div className="trade-col__title">Chọn 3 Tài nguyên thô nhận về</div>
                    <div className="card-stepper-grid" style={{ gridTemplateColumns: 'repeat(3, 1fr)' }}>
                      {RAW_KEYS.map((r) => (
                        <div
                          key={r}
                          className={`card-stepper ${luxWants[r] > 0 ? 'card-stepper--picked' : ''}`}
                        >
                          <div className="card-stepper__info">
                            <ResourceIcon type={r} size={15} />
                            <span>{RESOURCE_META[r].label}</span>
                            <small>kho {view.bank.raw[r]}</small>
                          </div>
                          <div className="card-stepper__ctrl">
                            <button
                              type="button"
                              disabled={luxWants[r] <= 0}
                              onClick={() => adjustLuxWant(r, -1)}
                            >
                              <Minus size={11} />
                            </button>
                            <span>{luxWants[r]}</span>
                            <button
                              type="button"
                              disabled={luxWantTotal >= 3 || luxWants[r] >= view.bank.raw[r]}
                              onClick={() => adjustLuxWant(r, 1)}
                            >
                              <Plus size={11} />
                            </button>
                          </div>
                        </div>
                      ))}
                    </div>
                  </div>
                </div>

                <div className="trade-footer-rule">
                  <span className="trade-hint">
                    {canBankInPhase
                      ? 'Lưu ý: Hàng quý tích lũy cũng mang lại +1đ danh tiếng mỗi 3 thẻ (tối đa +2đ).'
                      : 'Chỉ đổi Hàng quý lấy 3 Tài nguyên thô trong Pha Giao dịch khi đến lượt của bạn.'}
                  </span>
                  <button
                    type="button"
                    className="btn btn-gold"
                    disabled={!canConvertLuxury}
                    onClick={handleLuxurySubmit}
                  >
                    <Sparkles size={14} />
                    Đổi 1 {RESOURCE_META[luxGive].label} → 3 Tài nguyên
                  </button>
                </div>
              </div>
            </div>
          )}

          {/* TAB 3: CHỢ PHIÊN */}
          {tab === 'chophien' && (
            <div className="trade-chophien">
              <div
                className={`chophien-banner ${
                  isChoPhienActive ? 'chophien-banner--active' : ''
                }`}
              >
                <div className="chophien-banner__left">
                  <Sparkles size={20} color="var(--accent-vang)" />
                  <div>
                    <div className="chophien-banner__title">
                      {isChoPhienActive
                        ? 'CHỢ PHIÊN ĐANG HỌP · ƯU ĐÃI 2:1 & GIAO DỊCH TỰ DO'
                        : `Chợ phiên mở định kỳ sau mỗi 4 vòng (Còn ${roundsToChoPhien} vòng)`}
                    </div>
                    <div className="chophien-banner__desc">
                      Mỗi người được đổi với Chợ tỷ lệ <strong>2:1</strong> tối đa{' '}
                      <strong>{maxChoPhienTrades} lần</strong>
                      {isThuongLai ? ' (đã cộng +1 lượt của Dòng họ Thương lái)' : ' (Thương lái +1)'}, sau đó cả bàn có{' '}
                      <strong>2 phút giao dịch tự do</strong>.
                    </div>
                  </div>
                </div>

                <div className="chophien-banner__badges">
                  <span className="cp-stat-badge cp-stat-badge--trades">
                    Còn {view.choPhienMarketTradesLeft}/{maxChoPhienTrades} lượt 2:1
                  </span>
                  <span className="cp-stat-badge cp-stat-badge--timer">
                    <Clock size={13} />
                    Tự do: {formatMMSS(view.choPhienFreeTradeSeconds)}
                  </span>
                </div>
              </div>

              <div className="trade-box">
                <div className="trade-box__head">
                  <span>Quầy đổi Chợ phiên ưu đãi 2:1</span>
                  <span className="trade-hint">
                    {canChoPhienMarketNow
                      ? 'Chọn 2 thẻ cùng loại để đổi lấy 1 thẻ bất kỳ'
                      : view.phase === 'ChoPhienMarket'
                      ? 'Đang chờ đến lượt đổi Chợ phiên 2:1 của bạn...'
                      : view.phase === 'ChoPhienFreeTrade'
                      ? 'Đã xong phần đổi 2:1 · Sang tab P2P để giao dịch tự do!'
                      : 'Chợ phiên 2:1 mở sau mỗi 4 vòng chơi'}
                  </span>
                </div>

                <div className="bank-exchange-grid">
                  <div>
                    <div className="trade-col__title">Đưa 2 thẻ cùng loại</div>
                    <div className="res-pick-row">
                      {RAW_KEYS.map((r) => {
                        const count = view.myHand.raw[r] ?? 0;
                        return (
                          <button
                            key={r}
                            type="button"
                            className={`res-pick-btn ${cpGive === r ? 'res-pick-btn--active' : ''}`}
                            disabled={!canChoPhienMarketNow || count < 2}
                            onClick={() => setCpGive(r)}
                          >
                            <ResourceIcon type={r} size={18} />
                            <span>{RESOURCE_META[r].label}</span>
                            <small>có {count}</small>
                          </button>
                        );
                      })}
                    </div>
                  </div>

                  <div className="bank-exchange-arrow">→</div>

                  <div>
                    <div className="trade-col__title">Nhận 1 thẻ từ Ngân hàng</div>
                    <div className="res-pick-row">
                      {RAW_KEYS.map((r) => {
                        const stock = view.bank.raw[r] ?? 0;
                        return (
                          <button
                            key={r}
                            type="button"
                            className={`res-pick-btn ${cpWant === r ? 'res-pick-btn--active' : ''}`}
                            disabled={!canChoPhienMarketNow || stock <= 0 || r === cpGive}
                            onClick={() => setCpWant(r)}
                          >
                            <ResourceIcon type={r} size={18} />
                            <span>{RESOURCE_META[r].label}</span>
                            <small>kho {stock}</small>
                          </button>
                        );
                      })}
                    </div>
                  </div>
                </div>

                <div className="trade-footer-rule">
                  <button
                    type="button"
                    className="btn btn-ghost"
                    onClick={() => setTab('p2p')}
                  >
                    <Users size={14} /> Sang giao dịch tự do với người chơi
                  </button>
                  <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
                    {isChoPhienActive && view.legalActions.canEndPhase && onEndPhase && (
                      <button
                        type="button"
                        className="btn btn-bamboo"
                        onClick={() => {
                          onEndPhase();
                          onClose();
                        }}
                      >
                        <Check size={14} />
                        {view.phase === 'ChoPhienMarket'
                          ? 'Xong đổi 2:1'
                          : 'Hoàn tất Chợ phiên'}
                      </button>
                    )}
                    <button
                      type="button"
                      className="btn btn-gold"
                      disabled={!canChoPhienTrade}
                      onClick={() => onChoPhienTrade(cpGive, cpWant)}
                    >
                      <Sparkles size={14} />
                      Đổi Chợ phiên 2:1 ({RESOURCE_META[cpGive].label} →{' '}
                      {RESOURCE_META[cpWant].label})
                    </button>
                  </div>
                </div>
              </div>
            </div>
          )}
        </div>
      </div>
    </div>
  );
};
