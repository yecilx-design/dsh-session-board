import { createRequire } from 'node:module';
import { dirname, join } from 'node:path';

// Options shown in Harness「设置 › 会话浮窗」. All fields volatile: changes apply live.
export const POSITIONS = ['top-right', 'bottom-right', 'top-left', 'bottom-left'];
export const SIZES = { small: 0.85, medium: 1, large: 1.15 };
export const SOUND_MODES = ['off', 'attention', 'all'];
export const DEFAULT_PREFS = {
  enabled: true,
  position: 'top-right',
  size: 'medium',
  reduceMotion: false,
  popups: true,
  details: true,
  sound: 'all',          // 默认“等你 + 完成”都响，可改
  maxRows: 5,
  maxAgeHours: 24,       // 隐藏超过 N 小时无活动的会话；0 = 不限制
  onlyFollowed: false,
  showSubagents: false,
};

async function loadSchemastery() {
  try { const m = await import('@deepseek-ai/schemastery'); return m.default ?? m; } catch {}
  const roots = [
    process.env.DSH_HOST_PACKAGE,
    process.argv[1],
    join(dirname(process.execPath), 'resources/app.asar/dsh/package.json'),
  ];
  for (const root of roots) {
    if (!root) continue;
    try { const m = createRequire(root)('@deepseek-ai/schemastery'); return m.default ?? m; } catch {}
  }
  return null;
}

const z = await loadSchemastery();
const choice = (values, fallback) => z.union(values.map(v => z.const(v))).default(fallback);

export const Config = z ? z.object({
  enabled: z.boolean().default(true).description('显示桌面会话浮窗').volatile(),
  position: choice(POSITIONS, 'top-right').description('停靠位置').volatile(),
  size: choice(Object.keys(SIZES), 'medium').description('大小').volatile(),
  reduceMotion: z.boolean().default(false).description('减少动态效果').volatile(),
  popups: z.boolean().default(true).description('有事时展开提醒').volatile(),
  details: z.boolean().default(true).description('显示任务标题与当前动作').volatile(),
  sound: choice(SOUND_MODES, 'all').description('提示音：关 / 仅等你 / 等你+完成').volatile(),
  maxRows: z.number().default(5).description('最多显示条数').volatile(),
  maxAgeHours: z.number().default(24).description('隐藏超过 N 小时无活动的会话（0=不限制）').volatile(),
  onlyFollowed: z.boolean().default(false).description('只看关注').volatile(),
  showSubagents: z.boolean().default(false).hidden(),
  dataDir: z.string().hidden(),
}) : undefined;

const read = value => (typeof value?.get === 'function' ? value.get() : value);

export function readPrefs(config = {}) {
  const prefs = {};
  for (const key of Object.keys(DEFAULT_PREFS)) {
    const value = read(config[key]);
    prefs[key] = value === undefined ? DEFAULT_PREFS[key] : value;
  }
  if (!POSITIONS.includes(prefs.position)) prefs.position = DEFAULT_PREFS.position;
  if (!Object.hasOwn(SIZES, prefs.size)) prefs.size = DEFAULT_PREFS.size;
  if (!SOUND_MODES.includes(prefs.sound)) prefs.sound = DEFAULT_PREFS.sound;
  if (!Number.isFinite(Number(prefs.maxAgeHours)) || Number(prefs.maxAgeHours) < 0) prefs.maxAgeHours = DEFAULT_PREFS.maxAgeHours;
  for (const key of ['enabled', 'reduceMotion', 'popups', 'details', 'onlyFollowed', 'showSubagents']) {
    prefs[key] = prefs[key] !== false && prefs[key] !== 'false' ? Boolean(prefs[key]) : false;
  }
  return prefs;
}
