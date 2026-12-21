// ============================================================================
// Mock Game States & Static Metadata — Tuân thủ 100% Tài liệu Thiết kế Làng Nghề
// ============================================================================

import {
  ClanBalanceStatDto,
  ClanId,
  ClanMetadata,
  HexTileDto,
  LeaderboardEntryDto,
  PlayerViewDto,
  ReplayStepDto,
} from '../types/game';
import { buildBoardGeometry } from '../utils/hexGeometry';

/** 5 Dòng họ & 5 Tính cách Bot AI (GDD mục 10 & 14.3) */
export const CLANS_METADATA: Record<ClanId, ClanMetadata> = {
  LyTruong: {
    id: 'LyTruong',
    name: 'Dòng họ Lý trưởng',
    botName: 'Bác Tư',
    botStyle: 'Nhắm thẻ Hội làng sớm, tranh đoạt mục tiêu chung',
    perkShort: '+1 điểm cho mỗi thẻ Hội làng (tổng 3đ/thẻ)',
    perkFull: 'Mỗi thẻ Hội làng bạn đạt được thưởng thêm 1 điểm danh tiếng (tổng 3 điểm/thẻ thay vì 2).',
    emblem: '🏛️',
    accentColor: '#B8332A',
  },
  ThuongLai: {
    id: 'ThuongLai',
    name: 'Dòng họ Thương lái',
    botName: 'Cô Ba',
    botStyle: 'Giao dịch tích cực, khai thác Chợ phiên tối đa',
    perkShort: 'Đổi Chợ 3:1 · +1 lượt đổi trong Chợ phiên',
    perkFull: 'Đổi với Chợ tỷ lệ 3:1 suốt ván (không cộng dồn Chợ làng). Trong Chợ phiên, được thêm 1 lượt đổi 2:1 (tổng 3 lần).',
    emblem: '⚖️',
    accentColor: '#C98A1A',
  },
  ThoCa: {
    id: 'ThoCa',
    name: 'Dòng họ Thợ cả',
    botName: 'Chú Năm',
    botStyle: 'Mở Xưởng nghề sớm, tập trung sản xuất Hàng quý',
    perkShort: 'Xưởng nghề chỉ tốn 1 Tre + 1 Tơ (bỏ Gốm)',
    perkFull: 'Xưởng nghề của bạn rẻ hơn: chỉ tốn 1 Tre + 1 Tơ (bỏ yêu cầu 1 Gốm), giúp mở chuỗi chế biến sớm.',
    emblem: '⚙️',
    accentColor: '#B8522E',
  },
  ChaiLuoi: {
    id: 'ChaiLuoi',
    name: 'Dòng họ Chài lưới',
    botName: 'Cậu Sáu',
    botStyle: 'Chiếm Bến cá & Dòng sông, ưu tiên đóng Thuyền',
    perkShort: 'Thẻ Cá không bao giờ ươn & miễn mất Cá khi tung 7',
    perkFull: 'Thẻ Cá của bạn không bao giờ bị ươn cuối lượt, và không bị mất Cá theo quy tắc Hàng bị ướt khi tung ra 7.',
    emblem: '⛵',
    accentColor: '#1F5E7E',
  },
  TamTang: {
    id: 'TamTang',
    name: 'Dòng họ Tằm tang',
    botName: 'Dì Bảy',
    botStyle: 'Chế biến Lụa liên tục, tích Hàng quý lấy điểm',
    perkShort: 'Mỗi lần chế biến Lụa, nhận thêm 1 Tơ',
    perkFull: 'Mỗi lần chế biến 2 Tơ thành 1 Lụa tại Xưởng nghề, bạn được hoàn ngay 1 thẻ Tơ từ ngân hàng.',
    emblem: '🧵',
    accentColor: '#7E488A',
  },
};

/** 19 ô lục giác chuẩn 3-4-5-4-3 (4 Lúa, 4 Tre, 3 Gốm, 3 Dâu, 4 Cá, 1 Đồng hoang)
 *  18 token số hợp lệ, KHÔNG có 6 hoặc 8 kề nhau! */
export const BASE_TILES: HexTileDto[] = [
  // Hàng r = -2 (3 ô)
  { id: 'H0', q: 0, r: -2, type: 'DongLua', numberToken: 6, hasNuocLon: false, hasDike: true, dikeOwnerId: 'p1' },
  { id: 'H1', q: 1, r: -2, type: 'RungTre', numberToken: 3, hasNuocLon: false, hasDike: false },
  { id: 'H2', q: 2, r: -2, type: 'BenCa', numberToken: 8, hasNuocLon: false, hasDike: false },
  // Hàng r = -1 (4 ô)
  { id: 'H3', q: -1, r: -1, type: 'VuonDau', numberToken: 2, hasNuocLon: false, hasDike: false },
  { id: 'H4', q: 0, r: -1, type: 'LoGom', numberToken: 4, hasNuocLon: false, hasDike: false },
  { id: 'H5', q: 1, r: -1, type: 'DongLua', numberToken: 5, hasNuocLon: false, hasDike: false },
  { id: 'H6', q: 2, r: -1, type: 'RungTre', numberToken: 10, hasNuocLon: false, hasDike: false },
  // Hàng r = 0 (5 ô)
  { id: 'H7', q: -2, r: 0, type: 'RungTre', numberToken: 5, hasNuocLon: false, hasDike: false },
  { id: 'H8', q: -1, r: 0, type: 'BenCa', numberToken: 9, hasNuocLon: false, hasDike: false },
  { id: 'H9', q: 0, r: 0, type: 'DongHoang', numberToken: null, hasNuocLon: false, hasDike: false },
  { id: 'H10', q: 1, r: 0, type: 'LoGom', numberToken: 6, hasNuocLon: true, hasDike: false },
  { id: 'H11', q: 2, r: 0, type: 'VuonDau', numberToken: 9, hasNuocLon: false, hasDike: false },
  // Hàng r = 1 (4 ô)
  { id: 'H12', q: -2, r: 1, type: 'DongLua', numberToken: 10, hasNuocLon: false, hasDike: false },
  { id: 'H13', q: -1, r: 1, type: 'VuonDau', numberToken: 11, hasNuocLon: false, hasDike: true, dikeOwnerId: 'p2' },
  { id: 'H14', q: 0, r: 1, type: 'BenCa', numberToken: 3, hasNuocLon: false, hasDike: false },
  { id: 'H15', q: 1, r: 1, type: 'DongLua', numberToken: 12, hasNuocLon: false, hasDike: false },
  // Hàng r = 2 (3 ô)
  { id: 'H16', q: -2, r: 2, type: 'LoGom', numberToken: 8, hasNuocLon: false, hasDike: false },
  { id: 'H17', q: -1, r: 2, type: 'RungTre', numberToken: 4, hasNuocLon: false, hasDike: false },
  { id: 'H18', q: 0, r: 2, type: 'BenCa', numberToken: 11, hasNuocLon: false, hasDike: false },
];

export const BASE_GEOMETRY = buildBoardGeometry(BASE_TILES);

// Chọn các đỉnh & cạnh có thực trên BASE_GEOMETRY để công trình, đường, thuyền khớp 100%
const riverEdges = BASE_GEOMETRY.riverEdgeIds;
const nonRiverEdges = Object.values(BASE_GEOMETRY.edges)
  .filter((e) => !e.isRiver)
  .map((e) => e.id);

// Lấy các đỉnh phân tán hợp lý (cách nhau >= 2 cạnh) để đặt công trình demo
const allVertIds = Object.keys(BASE_GEOMETRY.vertices);
const findVertexTouching = (hexIds: string[]): string => {
  const exact = allVertIds.find((vid) => {
    const v = BASE_GEOMETRY.vertices[vid];
    return hexIds.every((hid) => v.adjacentHexIds.includes(hid));
  });
  return exact ?? allVertIds[0];
};

const V_P1_DINH = findVertexTouching(['H0', 'H4', 'H5']);
const V_P1_NHA = findVertexTouching(['H4', 'H8', 'H9']);
const V_P2_DINH = findVertexTouching(['H8', 'H12', 'H13']);
const V_P2_NHA = findVertexTouching(['H13', 'H14', 'H17']);
const V_P3_NHA1 = findVertexTouching(['H5', 'H6', 'H10']);
const V_P3_NHA2 = findVertexTouching(['H10', 'H11', 'H15']);
const V_P4_NHA1 = findVertexTouching(['H1', 'H2', 'H5']);
const V_P4_NHA2 = findVertexTouching(['H14', 'H15', 'H18']);

// Tìm cạnh thường nối từ một đỉnh
const edgeFromVertex = (vid: string, preferRiver = false, exclude: string[] = []): string => {
  const v = BASE_GEOMETRY.vertices[vid];
  if (!v) return nonRiverEdges[0];
  const found = v.adjacentEdgeIds.find((eid) => {
    const e = BASE_GEOMETRY.edges[eid];
    return e && e.isRiver === preferRiver && !exclude.includes(eid);
  });
  return found ?? v.adjacentEdgeIds[0];
};

const E_P1_R1 = edgeFromVertex(V_P1_DINH, false);
const E_P1_R2 = edgeFromVertex(V_P1_NHA, false, [E_P1_R1]);
const E_P2_R1 = edgeFromVertex(V_P2_DINH, false, [E_P1_R1, E_P1_R2]);
const E_P2_R2 = edgeFromVertex(V_P2_NHA, false, [E_P1_R1, E_P1_R2, E_P2_R1]);
const E_P3_R1 = edgeFromVertex(V_P3_NHA1, false, [E_P1_R1, E_P1_R2, E_P2_R1, E_P2_R2]);
const E_P4_R1 = edgeFromVertex(V_P4_NHA1, false, [E_P1_R1, E_P1_R2, E_P2_R1, E_P2_R2, E_P3_R1]);

// Các đỉnh & cạnh hợp lệ để highlight LegalActions trên bản đồ
const V_LEGAL_1 = findVertexTouching(['H3', 'H7', 'H8']);
const V_LEGAL_2 = findVertexTouching(['H9', 'H10', 'H14']);
const V_LEGAL_3 = findVertexTouching(['H12', 'H16', 'H17']);

const E_LEGAL_ROAD_1 = edgeFromVertex(V_P1_DINH, false, [E_P1_R1, E_P1_R2]);
const E_LEGAL_ROAD_2 = edgeFromVertex(V_P1_NHA, false, [E_P1_R1, E_P1_R2, E_LEGAL_ROAD_1]);

export const SCENARIO_PRESETS: Record<string, PlayerViewDto> = {
  normal: {
    scenarioId: 'normal',
    scenarioLabel: 'Pha 3 · Xây dựng & Chế biến',
    roomCode: 'SH-4090',
    round: 3,
    turnNumber: 11,
    phase: 'BuildAndAction',
    phaseSecondsRemaining: 74,
    phaseSecondsTotal: 90,
    currentPlayerId: 'p1',
    myPlayerId: 'p1',
    lastDice: [5, 4],
    choPhienMarketTradesLeft: 2,
    choPhienFreeTradeSeconds: 120,
    botSpeed: 1,
    tiles: BASE_TILES,
    riverEdgeIds: riverEdges,
    buildings: [
      { vertexId: V_P1_DINH, ownerId: 'p1', kind: 'Dinh', dinhBenefit: 'BenThuyen', hasXuongNghe: true, xuongNgheUsedThisTurn: false },
      { vertexId: V_P1_NHA, ownerId: 'p1', kind: 'Nha', hasXuongNghe: true, xuongNgheUsedThisTurn: false },
      { vertexId: V_P2_DINH, ownerId: 'p2', kind: 'Dinh', dinhBenefit: 'KhoThoc', hasXuongNghe: false },
      { vertexId: V_P2_NHA, ownerId: 'p2', kind: 'Nha', hasXuongNghe: true },
      { vertexId: V_P3_NHA1, ownerId: 'p3', kind: 'Nha', hasXuongNghe: true },
      { vertexId: V_P3_NHA2, ownerId: 'p3', kind: 'Nha', hasXuongNghe: false },
      { vertexId: V_P4_NHA1, ownerId: 'p4', kind: 'Nha', hasXuongNghe: false },
      { vertexId: V_P4_NHA2, ownerId: 'p4', kind: 'Nha', hasXuongNghe: false },
    ],
    edges: [
      { edgeId: E_P1_R1, ownerId: 'p1', kind: 'Road' },
      { edgeId: E_P1_R2, ownerId: 'p1', kind: 'Road' },
      { edgeId: riverEdges[2], ownerId: 'p1', kind: 'Boat' },
      { edgeId: riverEdges[3], ownerId: 'p1', kind: 'Boat' },
      { edgeId: E_P2_R1, ownerId: 'p2', kind: 'Road' },
      { edgeId: E_P2_R2, ownerId: 'p2', kind: 'Road' },
      { edgeId: riverEdges[5], ownerId: 'p2', kind: 'Boat' },
      { edgeId: E_P3_R1, ownerId: 'p3', kind: 'Road' },
      { edgeId: E_P4_R1, ownerId: 'p4', kind: 'Road' },
      { edgeId: riverEdges[7], ownerId: 'p4', kind: 'Boat' },
    ],
    players: [
      {
        id: 'p1',
        name: 'Bạn (Nguyễn Cường)',
        color: '#C0392B',
        clanId: 'ThoCa',
        isBot: false,
        presence: 'Active',
        missedTurns: 0,
        publicVp: 6,
        totalRawCards: 11,
        totalGoodsCards: 3,
        totalHuongUocCards: 3,
        tuanPhuPlayed: 2,
        longestChain: 6,
        dinhBenefits: ['BenThuyen'],
        stock: { roads: 13, boats: 4, nhas: 4, dinhs: 3, xuongNghes: 1, dikes: 2 },
        vpBreakdown: { nha: 1, dinh: 2, hoiLang: 2, diemAn: 1, hangQuy: 1 },
      },
      {
        id: 'p2',
        name: 'Cô Ba (Bot Khó)',
        color: '#1E6FA8',
        clanId: 'ThuongLai',
        isBot: true,
        botDifficulty: 'Kho',
        presence: 'Active',
        missedTurns: 0,
        publicVp: 5,
        totalRawCards: 6,
        totalGoodsCards: 2,
        totalHuongUocCards: 2,
        tuanPhuPlayed: 1,
        longestChain: 4,
        dinhBenefits: ['KhoThoc'],
        stock: { roads: 13, boats: 5, nhas: 4, dinhs: 3, xuongNghes: 2, dikes: 2 },
        vpBreakdown: { nha: 1, dinh: 2, hoiLang: 2, diemAn: 0, hangQuy: 0 },
      },
      {
        id: 'p3',
        name: 'Bác Tư (Bot Thường)',
        color: '#D4880F',
        clanId: 'LyTruong',
        isBot: true,
        botDifficulty: 'Thuong',
        presence: 'Active',
        missedTurns: 0,
        publicVp: 4,
        totalRawCards: 5,
        totalGoodsCards: 1,
        totalHuongUocCards: 1,
        tuanPhuPlayed: 1,
        longestChain: 3,
        dinhBenefits: [],
        stock: { roads: 14, boats: 6, nhas: 3, dinhs: 4, xuongNghes: 2, dikes: 3 },
      },
      {
        id: 'p4',
        name: 'Cậu Sáu (Bot Khó)',
        color: '#2E7D32',
        clanId: 'ChaiLuoi',
        isBot: true,
        botDifficulty: 'Kho',
        presence: 'TemporarilyAway',
        missedTurns: 1,
        publicVp: 3,
        totalRawCards: 4,
        totalGoodsCards: 1,
        totalHuongUocCards: 0,
        tuanPhuPlayed: 0,
        longestChain: 3,
        dinhBenefits: [],
        stock: { roads: 14, boats: 5, nhas: 3, dinhs: 4, xuongNghes: 3, dikes: 3 },
      },
    ],
    myHand: {
      raw: { Lua: 2, Tre: 2, Gom: 2, To: 2, Ca: 3 },
      caFresh: 2,
      caSpoiling: 1,
      goods: { LuaSilk: 1, GomMen: 1, Mam: 1 },
      huongUoc: [
        { instanceId: 'hu-1', type: 'TuanPhu', drawnThisTurn: false, isHiddenVp: false },
        { instanceId: 'hu-2', type: 'DapDeKhan', drawnThisTurn: false, isHiddenVp: false },
        { instanceId: 'hu-3', type: 'BiaTienSi', drawnThisTurn: true, isHiddenVp: true },
      ],
    },
    bank: {
      raw: { Lua: 13, Tre: 14, Gom: 15, To: 14, Ca: 13 },
      goods: { LuaSilk: 10, GomMen: 10, Mam: 9 },
      huongUocRemaining: 19,
    },
    activeHoiLangs: [
      {
        type: 'DuongLangDaiNhat',
        stealable: true,
        holderId: 'p1',
        progressByPlayer: { p1: '6 đoạn', p2: '4 đoạn', p3: '3 đoạn', p4: '3 đoạn' },
      },
      {
        type: 'DaiPhu',
        stealable: false,
        holderId: 'p1',
        progressByPlayer: { p1: '1 Lụa · 1 Gốm men · 1 Mắm', p2: '1 Lụa · 1 Mắm', p3: '1 Gốm men', p4: '1 Mắm' },
      },
    ],
    tradeOffers: [
      {
        id: 'tr-1',
        fromPlayerId: 'p2',
        toPlayerId: 'p1',
        give: { Gom: 2 },
        want: { Tre: 1, Lua: 1 },
        status: 'Pending',
      },
    ],
    logs: [
      {
        id: 'l-1',
        turn: 11,
        timestamp: '23:18',
        eventCode: 'DICE_ROLLED',
        category: 'dice',
        actorName: 'Bạn',
        actorColor: '#C0392B',
        message: 'Tung xúc xắc được 9 (5 + 4). Nhận 1 Cá (Bến cá) và 1 Tơ (Vườn dâu).',
      },
      {
        id: 'l-2',
        turn: 11,
        timestamp: '23:19',
        eventCode: 'HOI_LANG_CLAIMED',
        category: 'card',
        actorName: 'Bạn',
        actorColor: '#C0392B',
        message: 'Đạt Hội làng "Đại phú" (+2 điểm danh tiếng) nhờ giữ đủ Lụa, Gốm men và Mắm!',
      },
      {
        id: 'l-3',
        turn: 10,
        timestamp: '23:16',
        eventCode: 'BUILDING_PLACED',
        category: 'build',
        actorName: 'Cô Ba',
        actorColor: '#1E6FA8',
        message: 'Nâng cấp Đình làng và chọn quyền lợi Kho thóc (giới hạn 9 thẻ khi tung 7).',
      },
      {
        id: 'l-4',
        turn: 10,
        timestamp: '23:15',
        eventCode: 'PLAYER_AWAY',
        category: 'system',
        actorName: 'Cậu Sáu',
        actorColor: '#2E7D32',
        message: 'Đang vắng tạm thời (1/3 lượt). Vẫn nhận tài nguyên khi ô sản xuất.',
      },
    ],
    legalActions: {
      canRollDice: false,
      canEndPhase: true,
      canOpenTrade: true,
      canBuildRoad: true,
      canBuildBoat: true,
      canBuildNha: true,
      canUpgradeDinh: true,
      canAttachXuongNghe: true,
      canBuildDike: true,
      canBuyHuongUoc: true,
      craftableGoods: ['LuaSilk', 'GomMen', 'Mam'],
      legalVertexIds: [V_LEGAL_1, V_LEGAL_2, V_LEGAL_3],
      legalRoadEdgeIds: [E_LEGAL_ROAD_1, E_LEGAL_ROAD_2],
      legalBoatEdgeIds: [riverEdges[1], riverEdges[4]],
      legalDikeHexIds: ['H4', 'H5', 'H8'],
      legalNuocLonHexIds: ['H1', 'H2', 'H4', 'H5', 'H8', 'H11'],
      legalUpgradeVertexIds: [V_P1_NHA],
      legalXuongNgheVertexIds: [],
    },
  },

  setup: {
    scenarioId: 'setup',
    scenarioLabel: 'Chuẩn bị · Đặt Nhà & Đường',
    roomCode: 'SH-4090',
    round: 0,
    turnNumber: 1,
    phase: 'Setup',
    phaseSecondsRemaining: 60,
    phaseSecondsTotal: 60,
    currentPlayerId: 'p1',
    myPlayerId: 'p1',
    lastDice: null,
    choPhienMarketTradesLeft: 2,
    choPhienFreeTradeSeconds: 120,
    botSpeed: 1,
    tiles: BASE_TILES.map((t) => ({
      ...t,
      hasNuocLon: t.type === 'DongHoang',
      hasDike: false,
    })),
    riverEdgeIds: riverEdges,
    buildings: [
      { vertexId: V_P1_DINH, ownerId: 'p1', kind: 'Nha', hasXuongNghe: false },
      { vertexId: V_P2_DINH, ownerId: 'p2', kind: 'Nha', hasXuongNghe: false },
      { vertexId: V_P3_NHA1, ownerId: 'p3', kind: 'Nha', hasXuongNghe: false },
      { vertexId: V_P4_NHA1, ownerId: 'p4', kind: 'Nha', hasXuongNghe: false },
    ],
    edges: [
      { edgeId: E_P1_R1, ownerId: 'p1', kind: 'Road' },
      { edgeId: E_P2_R1, ownerId: 'p2', kind: 'Road' },
      { edgeId: E_P3_R1, ownerId: 'p3', kind: 'Road' },
      { edgeId: E_P4_R1, ownerId: 'p4', kind: 'Road' },
    ],
    players: [
      {
        id: 'p1',
        name: 'Bạn (Nguyễn Cường)',
        color: '#C0392B',
        clanId: 'ThoCa',
        isBot: false,
        presence: 'Active',
        missedTurns: 0,
        publicVp: 1,
        totalRawCards: 0,
        totalGoodsCards: 0,
        totalHuongUocCards: 0,
        tuanPhuPlayed: 0,
        longestChain: 1,
        dinhBenefits: [],
        stock: { roads: 14, boats: 6, nhas: 4, dinhs: 4, xuongNghes: 3, dikes: 3 },
      },
      {
        id: 'p2',
        name: 'Cô Ba (Bot Khó)',
        color: '#1E6FA8',
        clanId: 'ThuongLai',
        isBot: true,
        botDifficulty: 'Kho',
        presence: 'Active',
        missedTurns: 0,
        publicVp: 1,
        totalRawCards: 0,
        totalGoodsCards: 0,
        totalHuongUocCards: 0,
        tuanPhuPlayed: 0,
        longestChain: 1,
        dinhBenefits: [],
        stock: { roads: 14, boats: 6, nhas: 4, dinhs: 4, xuongNghes: 3, dikes: 3 },
      },
      {
        id: 'p3',
        name: 'Bác Tư (Bot Thường)',
        color: '#D4880F',
        clanId: 'LyTruong',
        isBot: true,
        botDifficulty: 'Thuong',
        presence: 'Active',
        missedTurns: 0,
        publicVp: 1,
        totalRawCards: 0,
        totalGoodsCards: 0,
        totalHuongUocCards: 0,
        tuanPhuPlayed: 0,
        longestChain: 1,
        dinhBenefits: [],
        stock: { roads: 14, boats: 6, nhas: 4, dinhs: 4, xuongNghes: 3, dikes: 3 },
      },
      {
        id: 'p4',
        name: 'Cậu Sáu (Bot Khó)',
        color: '#2E7D32',
        clanId: 'ChaiLuoi',
        isBot: true,
        botDifficulty: 'Kho',
        presence: 'Active',
        missedTurns: 0,
        publicVp: 1,
        totalRawCards: 0,
        totalGoodsCards: 0,
        totalHuongUocCards: 0,
        tuanPhuPlayed: 0,
        longestChain: 1,
        dinhBenefits: [],
        stock: { roads: 14, boats: 6, nhas: 4, dinhs: 4, xuongNghes: 3, dikes: 3 },
      },
    ],
    myHand: {
      raw: { Lua: 0, Tre: 0, Gom: 0, To: 0, Ca: 0 },
      caFresh: 0,
      caSpoiling: 0,
      goods: { LuaSilk: 0, GomMen: 0, Mam: 0 },
      huongUoc: [],
    },
    bank: {
      raw: { Lua: 19, Tre: 19, Gom: 19, To: 19, Ca: 19 },
      goods: { LuaSilk: 12, GomMen: 12, Mam: 12 },
      huongUocRemaining: 25,
    },
    activeHoiLangs: [
      {
        type: 'DuongLangDaiNhat',
        stealable: true,
        holderId: null,
        progressByPlayer: { p1: '1/5', p2: '1/5', p3: '1/5', p4: '1/5' },
      },
      {
        type: 'BachNghe',
        stealable: false,
        holderId: null,
        progressByPlayer: { p1: '3/4 ô', p2: '2/4 ô', p3: '2/4 ô', p4: '2/4 ô' },
      },
    ],
    tradeOffers: [],
    logs: [
      {
        id: 'ls-1',
        turn: 1,
        timestamp: '23:05',
        eventCode: 'SETUP_STEP',
        category: 'system',
        message: 'Lượt đặt ngược chiều: Chọn 1 đỉnh trống (cách mọi nhà ≥ 2 cạnh) để đặt Nhà thứ 2 + Đường (chưa được đặt Thuyền) và nhận tài nguyên khởi đầu.',
      },
    ],
    legalActions: {
      canRollDice: false,
      canEndPhase: false,
      canOpenTrade: false,
      canBuildRoad: true,
      canBuildBoat: false, // Thuyền không được đặt trong lúc chuẩn bị
      canBuildNha: true,
      canUpgradeDinh: false,
      canAttachXuongNghe: false,
      canBuildDike: false,
      canBuyHuongUoc: false,
      craftableGoods: [],
      legalVertexIds: [V_LEGAL_1, V_LEGAL_2, V_LEGAL_3],
      legalRoadEdgeIds: [E_LEGAL_ROAD_1],
      legalBoatEdgeIds: [],
      legalDikeHexIds: [],
      legalNuocLonHexIds: [],
      legalUpgradeVertexIds: [],
      legalXuongNgheVertexIds: [],
    },
  },

  rollfirst: {
    scenarioId: 'rollfirst',
    scenarioLabel: 'Chọn người đi đầu · Tung 2 xúc xắc',
    roomCode: 'SH-4090',
    round: 0,
    turnNumber: 1,
    phase: 'RollFirstPlayer',
    phaseSecondsRemaining: 45,
    phaseSecondsTotal: 45,
    currentPlayerId: 'p1',
    myPlayerId: 'p1',
    lastDice: null,
    choPhienMarketTradesLeft: 2,
    choPhienFreeTradeSeconds: 120,
    botSpeed: 1,
    tiles: BASE_TILES.map((t) => ({
      ...t,
      hasNuocLon: t.type === 'DongHoang',
      hasDike: false,
      dikeOwnerId: undefined,
    })),
    riverEdgeIds: riverEdges,
    buildings: [],
    edges: [],
    players: [
      {
        id: 'p1',
        name: 'Bạn (Nguyễn Cường)',
        color: '#C0392B',
        clanId: 'ThoCa',
        isBot: false,
        presence: 'Active',
        missedTurns: 0,
        publicVp: 0,
        totalRawCards: 0,
        totalGoodsCards: 0,
        totalHuongUocCards: 0,
        tuanPhuPlayed: 0,
        longestChain: 0,
        dinhBenefits: [],
        stock: { roads: 15, boats: 6, nhas: 5, dinhs: 4, xuongNghes: 3, dikes: 3 },
      },
      {
        id: 'p2',
        name: 'Cô Ba (Bot Khó)',
        color: '#1E6FA8',
        clanId: 'ThuongLai',
        isBot: true,
        botDifficulty: 'Kho',
        presence: 'Active',
        missedTurns: 0,
        publicVp: 0,
        totalRawCards: 0,
        totalGoodsCards: 0,
        totalHuongUocCards: 0,
        tuanPhuPlayed: 0,
        longestChain: 0,
        dinhBenefits: [],
        stock: { roads: 15, boats: 6, nhas: 5, dinhs: 4, xuongNghes: 3, dikes: 3 },
      },
      {
        id: 'p3',
        name: 'Bác Tư (Bot Thường)',
        color: '#D4880F',
        clanId: 'LyTruong',
        isBot: true,
        botDifficulty: 'Thuong',
        presence: 'Active',
        missedTurns: 0,
        publicVp: 0,
        totalRawCards: 0,
        totalGoodsCards: 0,
        totalHuongUocCards: 0,
        tuanPhuPlayed: 0,
        longestChain: 0,
        dinhBenefits: [],
        stock: { roads: 15, boats: 6, nhas: 5, dinhs: 4, xuongNghes: 3, dikes: 3 },
      },
      {
        id: 'p4',
        name: 'Cậu Sáu (Bot Khó)',
        color: '#2E7D32',
        clanId: 'ChaiLuoi',
        isBot: true,
        botDifficulty: 'Kho',
        presence: 'Active',
        missedTurns: 0,
        publicVp: 0,
        totalRawCards: 0,
        totalGoodsCards: 0,
        totalHuongUocCards: 0,
        tuanPhuPlayed: 0,
        longestChain: 0,
        dinhBenefits: [],
        stock: { roads: 15, boats: 6, nhas: 5, dinhs: 4, xuongNghes: 3, dikes: 3 },
      },
    ],
    myHand: {
      raw: { Lua: 0, Tre: 0, Gom: 0, To: 0, Ca: 0 },
      caFresh: 0,
      caSpoiling: 0,
      goods: { LuaSilk: 0, GomMen: 0, Mam: 0 },
      huongUoc: [],
    },
    bank: {
      raw: { Lua: 19, Tre: 19, Gom: 19, To: 19, Ca: 19 },
      goods: { LuaSilk: 12, GomMen: 12, Mam: 12 },
      huongUocRemaining: 25,
    },
    activeHoiLangs: [
      {
        type: 'DuongLangDaiNhat',
        stealable: true,
        holderId: null,
        progressByPlayer: { p1: '0/5', p2: '0/5', p3: '0/5', p4: '0/5' },
      },
      {
        type: 'BachNghe',
        stealable: false,
        holderId: null,
        progressByPlayer: { p1: '0/4 ô', p2: '0/4 ô', p3: '0/4 ô', p4: '0/4 ô' },
      },
    ],
    tradeOffers: [],
    logs: [
      {
        id: 'lrf-1',
        turn: 1,
        timestamp: '23:00',
        eventCode: 'ROLL_FIRST_PLAYER',
        category: 'dice',
        actorName: 'Hệ thống',
        message: 'Tung 2 xúc xắc tranh quyền đi đầu — tổng cao nhất đi trước, hòa thì tung lại trước khi đặt Nhà khởi đầu.',
      },
    ],
    legalActions: {
      canRollDice: true,
      canEndPhase: false,
      canOpenTrade: false,
      canBuildRoad: false,
      canBuildBoat: false,
      canBuildNha: false,
      canUpgradeDinh: false,
      canAttachXuongNghe: false,
      canBuildDike: false,
      canBuyHuongUoc: false,
      craftableGoods: [],
      legalVertexIds: [],
      legalRoadEdgeIds: [],
      legalBoatEdgeIds: [],
      legalDikeHexIds: [],
      legalNuocLonHexIds: [],
      legalUpgradeVertexIds: [],
      legalXuongNgheVertexIds: [],
    },
  },
};

// Tạo thêm các trạng thái bàn chơi sẵn có để trải nghiệm nhanh từng pha
export function getScenarioState(key: string): PlayerViewDto {
  const base = JSON.parse(JSON.stringify(SCENARIO_PRESETS.normal)) as PlayerViewDto;
  switch (key) {
    case 'rollfirst':
      return JSON.parse(JSON.stringify(SCENARIO_PRESETS.rollfirst)) as PlayerViewDto;
    case 'setup':
      return JSON.parse(JSON.stringify(SCENARIO_PRESETS.setup)) as PlayerViewDto;
    case 'nuoclon':
      base.scenarioId = 'nuoclon';
      base.scenarioLabel = 'Nước lớn (Ra 7) · Bỏ thẻ & Dời lũ';
      base.phase = 'NuocLonDiscard';
      base.phaseSecondsRemaining = 24;
      base.phaseSecondsTotal = 30;
      base.lastDice = [4, 3];
      base.discardRequiredCount = 7; // đang có 14 thẻ (11 thô + 3 hàng quý > 7) -> bỏ 7 (làm tròn xuống của 14/2)
      base.logs.unshift({
        id: 'l-flood',
        turn: 11,
        timestamp: '23:20',
        eventCode: 'NUOC_LON_TRIGGERED',
        category: 'flood',
        actorName: 'Hệ thống',
        message: 'Tung ra 7! Nước lớn tràn về: Bạn giữ 14 thẻ (11 thô + 3 hàng quý > 7) phải bỏ 7 thẻ trong 30 giây, sau đó dời Nước lớn sang ô không có Đê để nhận 1 tài nguyên Phù sa.',
      });
      return base;
    case 'dinh':
      base.scenarioId = 'dinh';
      base.scenarioLabel = 'Nâng cấp Đình · Chọn quyền lợi';
      base.pendingDinhUpgradeVertexId = V_P1_NHA;
      return base;
    case 'chophien':
      base.scenarioId = 'chophien';
      base.scenarioLabel = 'Chợ phiên (Vòng 4) · 2:1 & Giao dịch tự do';
      base.round = 4;
      base.phase = 'ChoPhienMarket';
      base.choPhienMarketTradesLeft = 2;
      base.choPhienFreeTradeSeconds = 112;
      base.phaseSecondsRemaining = 112;
      base.phaseSecondsTotal = 120;
      base.logs.unshift({
        id: 'l-cp',
        turn: 16,
        timestamp: '23:22',
        eventCode: 'CHO_PHIEN_OPENED',
        category: 'chophien',
        message: 'Đã hết 4 vòng! Cả bàn họp CHỢ PHIÊN: Đổi Chợ 2:1 (tối đa 2 lần, Thương lái +1) rồi 2 phút giao dịch tự do.',
      });
      return base;
    case 'abandoned':
      base.scenarioId = 'abandoned';
      base.scenarioLabel = 'Làng bỏ hoang · Công trình ngừng sản xuất';
      base.players[3].presence = 'Abandoned';
      base.players[3].missedTurns = 3;
      base.players[3].totalRawCards = 0;
      base.players[3].totalGoodsCards = 0;
      base.players[3].totalHuongUocCards = 0;
      base.logs.unshift({
        id: 'l-ab',
        turn: 12,
        timestamp: '23:23',
        eventCode: 'PLAYER_ABANDONED',
        category: 'system',
        actorName: 'Cậu Sáu',
        actorColor: '#2E7D32',
        message: 'Cậu Sáu vắng 3 lượt liên tiếp → Làng bỏ hoang! Công trình vẫn chặn khoảng cách & đường dài nhất nhưng ngừng sản xuất, toàn bộ thẻ trả về ngân hàng.',
      });
      return base;
    case 'victory':
      base.scenarioId = 'victory';
      base.scenarioLabel = 'Chiến thắng · 10 Điểm danh tiếng';
      base.phase = 'Finished';
      base.winnerId = 'p1';
      base.players[0].publicVp = 10;
      base.players[0].vpBreakdown = {
        nha: 2,
        dinh: 4,
        hoiLang: 2,
        diemAn: 1,
        hangQuy: 1,
      };
      return base;
    default:
      return base;
  }
}

export const MOCK_REPLAY_STEPS: ReplayStepDto[] = [
  {
    stepIndex: 0,
    turn: 1,
    round: 0,
    phase: 'Setup',
    actorName: 'Nguyễn Cường (Thợ cả)',
    actorColor: '#C0392B',
    actionType: 'PlaceSetupBuilding',
    eventSummary: 'Đặt Nhà thứ nhất kề Đồng lúa (6), Lò gốm (4), Đồng lúa (5) + Đường nối xuống sông.',
    vpSnapshot: { p1: 1, p2: 0, p3: 0, p4: 0 },
    highlightHexId: 'H0',
  },
  {
    stepIndex: 1,
    turn: 2,
    round: 1,
    phase: 'RollDice',
    actorName: 'Cô Ba (Thương lái)',
    actorColor: '#1E6FA8',
    actionType: 'RollDiceAction',
    eventSummary: 'Tung xúc xắc được 8 (5 + 3). Lò gốm (8) và Bến cá (8) sản xuất tài nguyên.',
    dice: [5, 3],
    vpSnapshot: { p1: 2, p2: 2, p3: 2, p4: 2 },
    highlightHexId: 'H2',
  },
  {
    stepIndex: 2,
    turn: 5,
    round: 2,
    phase: 'BuildAndAction',
    actorName: 'Nguyễn Cường (Thợ cả)',
    actorColor: '#C0392B',
    actionType: 'AttachXuongNgheAction',
    eventSummary: 'Dùng quyền lợi Thợ cả gắn Xưởng nghề chỉ tốn 1 Tre + 1 Tơ (bỏ Gốm) và ủ 2 Cá → 1 Mắm (không bị ươn).',
    vpSnapshot: { p1: 3, p2: 2, p3: 2, p4: 2 },
    highlightHexId: 'H4',
  },
  {
    stepIndex: 3,
    turn: 7,
    round: 2,
    phase: 'NuocLonMove',
    actorName: 'Bác Tư (Lý trưởng)',
    actorColor: '#D4880F',
    actionType: 'MoveNuocLonAction',
    eventSummary: 'Tung ra 7! Nước lớn dời tới Lò gốm (6) — ô Đồng lúa (6) có Đê nên miễn nhiễm. Bác Tư nhận 1 Gốm Phù sa.',
    dice: [4, 3],
    vpSnapshot: { p1: 4, p2: 3, p3: 3, p4: 2 },
    highlightHexId: 'H10',
  },
  {
    stepIndex: 4,
    turn: 11,
    round: 3,
    phase: 'BuildAndAction',
    actorName: 'Nguyễn Cường (Thợ cả)',
    actorColor: '#C0392B',
    actionType: 'UpgradeDinhAction',
    eventSummary: 'Nâng cấp Đình làng (2 Lúa + 3 Gốm), chọn quyền lợi Bến thuyền (Thuyền chỉ tốn 1 Tre) và giành Đường làng dài nhất (*).',
    vpSnapshot: { p1: 6, p2: 5, p3: 4, p4: 3 },
    highlightHexId: 'H0',
  },
  {
    stepIndex: 5,
    turn: 16,
    round: 4,
    phase: 'ChoPhienMarket',
    actorName: 'Cả bàn (Chợ phiên)',
    actorColor: '#C98A1A',
    actionType: 'ChoPhienTradeAction',
    eventSummary: 'Họp Chợ phiên cuối vòng 4! Cô Ba (Thương lái) dùng đủ 3 lượt đổi 2:1; cả bàn giao dịch tự do 2 phút.',
    vpSnapshot: { p1: 8, p2: 7, p3: 5, p4: 4 },
    highlightHexId: 'H9',
  },
  {
    stepIndex: 6,
    turn: 19,
    round: 5,
    phase: 'Finished',
    actorName: 'Nguyễn Cường (Thợ cả)',
    actorColor: '#C0392B',
    actionType: 'RevealHiddenVpAction',
    eventSummary: 'Lật thẻ Bia tiến sĩ (+1đ ẩn) + 3 Hàng quý (+1đ) đạt tròn 10 Điểm danh tiếng — Chiến thắng!',
    vpSnapshot: { p1: 10, p2: 8, p3: 6, p4: 4 },
    highlightHexId: 'H5',
  },
];

export const MOCK_LEADERBOARD: LeaderboardEntryDto[] = [
  { rank: 1, playerName: 'Nguyễn Hùng Cường', favoriteClan: 'ThoCa', matches: 42, wins: 19, winRate: 45.2, avgVp: 9.1, avgDurationMin: 58, elo: 1640 },
  { rank: 2, playerName: 'Hoàng Việt Cường', favoriteClan: 'ThuongLai', matches: 38, wins: 15, winRate: 39.5, avgVp: 8.8, avgDurationMin: 62, elo: 1592 },
  { rank: 3, playerName: 'Cô Ba (Bot Khó)', favoriteClan: 'ThuongLai', matches: 120, wins: 34, winRate: 28.3, avgVp: 8.4, avgDurationMin: 54, elo: 1510 },
  { rank: 4, playerName: 'Minh Khôi', favoriteClan: 'LyTruong', matches: 29, wins: 9, winRate: 31.0, avgVp: 8.1, avgDurationMin: 67, elo: 1475 },
  { rank: 5, playerName: 'Cậu Sáu (Bot Khó)', favoriteClan: 'ChaiLuoi', matches: 120, wins: 31, winRate: 25.8, avgVp: 8.0, avgDurationMin: 56, elo: 1455 },
  { rank: 6, playerName: 'Linh Chi', favoriteClan: 'TamTang', matches: 24, wins: 6, winRate: 25.0, avgVp: 7.9, avgDurationMin: 64, elo: 1418 },
];

/** Kết quả mô phỏng cân bằng 1.000 ván (GDD mục 14.5: mỗi dòng họ 20%–30%) */
export const MOCK_CLAN_BALANCE: ClanBalanceStatDto[] = [
  { clanId: 'ThuongLai', name: 'Thương lái', botName: 'Cô Ba', simulatedGames: 1000, winRate: 26.8, avgScore: 8.6 },
  { clanId: 'ThoCa', name: 'Thợ cả', botName: 'Chú Năm', simulatedGames: 1000, winRate: 25.4, avgScore: 8.5 },
  { clanId: 'LyTruong', name: 'Lý trưởng', botName: 'Bác Tư', simulatedGames: 1000, winRate: 24.9, avgScore: 8.4 },
  { clanId: 'ChaiLuoi', name: 'Chài lưới', botName: 'Cậu Sáu', simulatedGames: 1000, winRate: 23.1, avgScore: 8.2 },
  { clanId: 'TamTang', name: 'Tằm tang', botName: 'Dì Bảy', simulatedGames: 1000, winRate: 22.8, avgScore: 8.1 },
];
