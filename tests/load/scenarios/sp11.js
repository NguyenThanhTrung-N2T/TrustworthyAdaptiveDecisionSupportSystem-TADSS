// SP-11 (cổng hiệu năng G-E của RiskAdjusted, methodology): tải LT-01 (cùng hồ sơ 'lt01' của config/modes.json) gửi thẳng TADSS của stack perf,
// chỉ đổi lịch sử khách theo VARIANT để so A (chỉ Default) với B (định tuyến khách có thiệt hại sang RiskAdjusted + shadow). Chạy tay theo RUNBOOK mục 8, không thuộc evaluator.
//   real        : khách thành viên có thiệt hại (không đến / hủy muộn) theo tỷ lệ ADVERSE_SHARE (mặc định 0.27, lấy từ dữ liệu SmashCourt như perf/stack/distribution.reference.json), còn lại sạch
//   all-adverse : mọi khách là thành viên có thiệt hại (xấu nhất cho RiskAdjusted)
//   events20    : như all-adverse, kèm đủ 20 sự kiện có ngày (payload lớn nhất của contract v3)
import { scenarioOptions, sendDecision, summaryOutput } from '../lib/run.js';
import { buildPayload, formatLocal, uuid } from '../lib/payload.js';

const VARIANT = (__ENV.VARIANT || 'real').toLowerCase();
const ADVERSE_SHARE = Number(__ENV.ADVERSE_SHARE || 0.27);
const SAMPLE_ONLY = Number(__ENV.SAMPLE_ONLY || 0);
const DAY_MS = 86400000;
const MAX_EVENTS = 20;
// 20 sự kiện, mới nhất trước; số sự kiện mỗi loại không vượt bộ đếm cùng loại (kiểm ở runtime)
const EVENT_TYPES = [
  'NO_SHOW', 'COMPLETED', 'LATE_CANCELLED', 'COMPLETED', 'CANCELLED',
  'COMPLETED', 'NO_SHOW', 'COMPLETED', 'PAYMENT_EXPIRED', 'COMPLETED',
  'CANCELLED', 'COMPLETED', 'LATE_CANCELLED', 'COMPLETED', 'NO_SHOW',
  'COMPLETED', 'CANCELLED', 'COMPLETED', 'COMPLETED', 'COMPLETED',
];
const COUNTER_OF = {
  COMPLETED: 'completedCount',
  NO_SHOW: 'noShowCount',
  LATE_CANCELLED: 'lateCancelledCount',
  CANCELLED: 'cancelledCount',
  PAYMENT_EXPIRED: 'paymentExpiredCount',
};

if (!['real', 'all-adverse', 'events20'].includes(VARIANT)) {
  throw new Error(`VARIANT phải là real | all-adverse | events20, nhận '${VARIANT}'`);
}
if (!(ADVERSE_SHARE >= 0 && ADVERSE_SHARE <= 1)) {
  throw new Error(`ADVERSE_SHARE phải trong [0, 1], nhận '${__ENV.ADVERSE_SHARE}'`);
}

export const options = scenarioOptions('lt01');

function randomInt(min, max) {
  return min + Math.floor(Math.random() * (max - min + 1));
}

// Khách vãng lai của bảng trộn thành thành viên hạng STANDARD (vãng lai không có lịch sử nên không thể có thiệt hại)
function asMember(body, now) {
  body.customer = {
    customerId: uuid(),
    isGuest: false,
    tier: 'STANDARD',
    memberSince: formatLocal(now - randomInt(30, 900) * DAY_MS),
    history: { completedCount: randomInt(0, 40), noShowCount: 0, cancelledCount: randomInt(0, 5), lateCancelledCount: 0, paymentExpiredCount: 0, lastCompletedAt: null },
  };
  body.channel = 'ONLINE';
}

function makeAdverse(history) {
  history.noShowCount = randomInt(1, 3);
  history.lateCancelledCount = randomInt(0, 2);
}

function makeClean(history) {
  history.noShowCount = 0;
  history.lateCancelledCount = 0;
}

// Đủ 20 sự kiện cách nhau 15 ngày tính lùi từ lúc gửi; khách là thành viên từ trước sự kiện cũ nhất
function addEvents(customer, now) {
  const history = customer.history;
  history.events = EVENT_TYPES.map((type, index) => ({ type, occurredAt: formatLocal(now - (index + 1) * 15 * DAY_MS) }));
  for (const type of EVENT_TYPES) {
    const counter = COUNTER_OF[type];
    const needed = EVENT_TYPES.filter((candidate) => candidate === type).length;
    history[counter] = Math.max(history[counter] || 0, needed);
  }
  customer.memberSince = formatLocal(now - (MAX_EVENTS + 2) * 15 * DAY_MS);
}

// Trả { body, cells } như buildPayload; cells thêm 'ADVERSE' | 'CLEAN' | 'GUEST' để test kiểm tỷ lệ
export function buildVariantPayload() {
  const now = Date.now();
  const { body, cells } = buildPayload(now);
  if (VARIANT === 'real') {
    if (body.customer.isGuest) {
      return { body, cells: [...cells, 'GUEST'] };
    }
    const adverse = Math.random() < ADVERSE_SHARE;
    (adverse ? makeAdverse : makeClean)(body.customer.history);
    return { body, cells: [...cells, adverse ? 'ADVERSE' : 'CLEAN'] };
  }
  if (body.customer.isGuest) {
    asMember(body, now);
  }
  makeAdverse(body.customer.history);
  if (VARIANT === 'events20') {
    addEvents(body.customer, now);
  }
  return { body, cells: [...cells, 'ADVERSE'] };
}

export default function () {
  if (SAMPLE_ONLY > 0) {
    for (let index = 0; index < SAMPLE_ONLY; index += 1) {
      console.log(JSON.stringify(buildVariantPayload()));
    }
    return;
  }
  sendDecision({ body: buildVariantPayload().body });
}

export function handleSummary(data) {
  return summaryOutput(data);
}
