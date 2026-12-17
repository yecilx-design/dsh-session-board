/**
 * DSH 会话浮窗 — Host 半（v3）。
 * 权威会话集合来自 workspaceRegistry：list() 的 sessionIds = 侧栏现存(非归档)会话；
 * archivedSessionIds 排除归档；sessionQuery.listSessions() 只取 header 做盘点；
 * 标题、空会话与最近提问时间读 sessionProjections 缓存，运行状态看当前 agent。
 * 启动路径不调用 readSession()。原子写 state.json，供原生 WPF helper 渲染。
 * 全局 session/event 维持实时状态。首次 csc 编译并拉起 helper。
 */
import { spawn, execFile } from 'node:child_process';
import { existsSync, mkdirSync, writeFileSync, renameSync, appendFileSync, readdirSync, unlinkSync, readFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { Config, readPrefs } from './settings.js';

export { Config };

const HERE = dirname(fileURLToPath(import.meta.url));
const PKG = join(HERE, '..');
const DSH_HOME = process.env.DSH_HOME || join(homedir(), '.dsh');
const DATA_DIR = join(DSH_HOME, 'dsh-session-board');
const STATE_FILE = join(DATA_DIR, 'state.json');
const SETTINGS_FILE = join(DATA_DIR, 'settings.json');
const LOG_FILE = join(DATA_DIR, 'plugin.log');
const RUNTIME_DIR = join(process.env.LOCALAPPDATA || join(homedir(), '.dsh'), 'dsh-session-board');
const HELPER_EXE = join(RUNTIME_DIR, 'helper.exe');
const HELPER_SRC = join(PKG, 'helper', 'helper.cs');
const FOCUS_PS = join(PKG, 'helper', 'focus-window.ps1');

const FW = 'C:\\Windows\\Microsoft.NET\\Framework64\\v4.0.30319';
const CSC = join(FW, 'csc.exe');
const REFS = [
  join(FW, 'WPF', 'PresentationFramework.dll'),
  join(FW, 'WPF', 'PresentationCore.dll'),
  join(FW, 'WPF', 'WindowsBase.dll'),
  join(FW, 'System.Xaml.dll'),
  join(FW, 'System.dll'),
  join(FW, 'System.Core.dll'),
  join(FW, 'System.Web.Extensions.dll'),
];
const RANK = { attention: 0, error: 1, done: 2, running: 3, stopped: 4, idle: 5 };
const BLANK = new Set();

// —— 整合 session-board 窗口：数据目录 / 源码 / 编译引用 ——
const SB_DATA = join(RUNTIME_DIR, 'data');
const SB_SNAP_DIR = join(SB_DATA, 'snapshots');
const SB_PEER_DIR = join(SB_DATA, 'peers');
const ACTIVATE_REQ = join(SB_DATA, 'activate-request.json');
const WINDOW_SRC_DIR = join(PKG, 'helper', 'window');
const WINDOW_EXE = join(RUNTIME_DIR, 'sessionboard.exe');
const WINDOW_FILES = ['App.cs', 'Board.cs', 'Theme.cs', 'Native.cs', 'Ui.cs', 'Glass.cs', 'Composition.cs', 'MainWindow.cs', 'IslandWindow.cs'];
const WINMETA = 'C:\\Windows\\System32\\WinMetadata';
const WIN_REFS = [
  join(FW, 'WPF', 'PresentationFramework.dll'), join(FW, 'WPF', 'PresentationCore.dll'), join(FW, 'WPF', 'WindowsBase.dll'),
  join(FW, 'System.Xaml.dll'), join(FW, 'System.Runtime.dll'), join(FW, 'System.Runtime.WindowsRuntime.dll'),
  join(FW, 'System.Numerics.Vectors.dll'), join(WINMETA, 'Windows.Foundation.winmd'), join(WINMETA, 'Windows.UI.winmd'),
  join(FW, 'System.dll'), join(FW, 'System.Core.dll'), join(FW, 'System.Xml.dll'), join(FW, 'System.Numerics.dll'),
];

function log(m) {
  try { mkdirSync(DATA_DIR, { recursive: true }); appendFileSync(LOG_FILE, new Date().toISOString() + ' ' + m + '\n'); } catch { }
}
function sendJson(res, status, obj) {
  try { const b = Buffer.from(JSON.stringify(obj)); res.writeHead(status, { 'content-type': 'application/json', 'content-length': b.length }); res.end(b); } catch { }
}
function readBody(req) {
  return new Promise((resolve) => {
    let b = '';
    try { req.on('data', (c) => { b += c; if (b.length > 65536) resolve(''); }); req.on('end', () => resolve(b)); req.on('error', () => resolve('')); }
    catch { resolve(''); }
  });
}

export function apply(ctx, config = {}) {
  let prefs = readPrefs(config);
  const sessions = new Map();
  let child = null, publishTimer = null, seedTimer = null, lastSpawnAt = 0, spawnBackoffUntil = 0, pendingActivation = null, winBackoff = 0, winLast = 0;
  const offs = [];

  const getQuery = () => { try { return typeof ctx.get === 'function' ? ctx.get('sessionQuery') : undefined; } catch { return undefined; } };
  const getRegistry = () => { try { return typeof ctx.get === 'function' ? ctx.get('workspaceRegistry') : undefined; } catch { return undefined; } };
  const getProjections = () => { try { return typeof ctx.get === 'function' ? ctx.get('sessionProjections') : undefined; } catch { return undefined; } };
  const getAgents = () => { try { return typeof ctx.get === 'function' ? ctx.get('agents') : undefined; } catch { return undefined; } };

  // 只读持久投影缓存；没有缓存或旧格式时返回空摘要，不触发完整日志读取。
  function cachedSummary(projections, header) {
    const out = { title: '', blank: undefined, lastPromptAt: undefined };
    if (!projections || typeof projections.getProjectionsFromCache !== 'function') return out;
    let block;
    try {
      block = projections.getProjectionsFromCache(header, ['title', 'sessionListMetadata']);
      if (block === undefined) block = projections.getProjectionsFromCache(header, ['title'], { acceptLowerFormatVersion: true });
    } catch (e) { return out; }
    const values = (block && block.values) || {};
    const meta = values.sessionListMetadata;
    if (typeof values.title === 'string') out.title = values.title;
    if (meta && typeof meta.blank === 'boolean') out.blank = meta.blank;
    if (meta && typeof meta.lastPromptAt === 'number') out.lastPromptAt = meta.lastPromptAt;
    return out;
  }

  // 从 data 目录的 settings.json 覆盖偏好（UI 设置页写入）
  function applyStoredSettings() {
    prefs = readPrefs(config);
    try {
      if (!existsSync(SETTINGS_FILE)) return;
      const o = JSON.parse(readFileSync(SETTINGS_FILE, 'utf8')) || {};
      if (Number.isFinite(Number(o.maxAgeHours))) prefs.maxAgeHours = Number(o.maxAgeHours);
      if (Number.isFinite(Number(o.maxRows))) prefs.maxRows = Number(o.maxRows);
      if (typeof o.sound === 'string') prefs.sound = o.sound;
      if (typeof o.enabled === 'boolean') prefs.enabled = o.enabled;
      if (typeof o.onlyFollowed === 'boolean') prefs.onlyFollowed = o.onlyFollowed;
    } catch (e) { log('applyStoredSettings ' + e.message); }
  }
  applyStoredSettings();

  const touch = (id, patch) => {
    if (!id) return;
    const cur = sessions.get(id) || { id, title: '', detail: '', status: 'idle', since: Date.now(), updatedAt: Date.now(), lastActivity: 0, order: 9999, workspace: '', origin: '' };
    if (patch.status && patch.status !== cur.status) cur.since = Date.now();
    Object.assign(cur, patch);
    cur.updatedAt = Date.now();
    sessions.set(id, cur);
  };

  const snapshot = () => {
    const now = Date.now();
    const ageHours = Number(prefs.maxAgeHours);
    const LIMIT = Number.isFinite(ageHours) && ageHours > 0 ? ageHours * 3600 * 1000 : Infinity;
    const arr = [...sessions.values()]
      .filter((s) => (prefs.showSubagents || s.origin !== 'subagent')
        && !String(s.id).startsWith('mnemon-review-owner')
        && !(s.status === 'idle' && !s.title)
        && (s.status === 'running' || s.status === 'attention'
          || LIMIT === Infinity
          || (s.lastActivity > 0 && now - s.lastActivity <= LIMIT)))
      .map((s) => ({ id: s.id, title: s.title, detail: s.detail, status: s.status, since: s.since, updatedAt: s.updatedAt, lastActivity: s.lastActivity || 0, workspace: s.workspace || '', order: s.order == null ? 9999 : s.order }))
      .sort((a, b) => (b.lastActivity - a.lastActivity) || (b.updatedAt - a.updatedAt));
    return { v: 1, at: now, settings: { position: prefs.position, size: prefs.size, sound: prefs.sound, details: prefs.details, maxRows: prefs.maxRows, maxAgeHours: prefs.maxAgeHours }, sessions: arr };
  };

  let lastWriteError = '';
  let lastWriteLogAt = 0;
  function noteWriteError(e) {
    const msg = String((e && e.message) || e);
    const now = Date.now();
    if (msg === lastWriteError || now - lastWriteLogAt < 60000) return;
    lastWriteError = msg;
    lastWriteLogAt = now;
    log('write ' + msg);
  }
  function tryAtomicWrite(file, obj) {
    try {
      atomicWrite(file, obj);
    } catch (e) {
      noteWriteError(e);
      try {
        unlinkSync(file + '.' + process.pid + '.tmp');
      } catch {
      }
    }
  }

  const publish = () => {
    try {
      mkdirSync(DATA_DIR, { recursive: true });
      tryAtomicWrite(STATE_FILE, snapshot());
    } catch (e) {
      log('publish ' + e.message);
    }
    try {
      writeSbData(snapshot().sessions);
    } catch (e) {
      log('sbdata ' + e.message);
    }
  };

  // 会话 id → session-board 的文件名键（id- 前缀，仅小写字母/数字/-，其余转义）
  function identityKey(id) {
    let out = 'id-';
    for (const ch of String(id)) { out += (/[a-z0-9-]/.test(ch)) ? ch : ('_' + ('000' + ch.charCodeAt(0).toString(16)).slice(-4)); }
    return out;
  }
  function markOf(status) {
    return status === 'attention' ? 'needs_input' : status === 'error' ? 'failed' : status === 'done' ? 'unread' : status === 'running' ? 'working' : 'idle';
  }
  function atomicWrite(file, obj) {
    const tmp = file + '.' + process.pid + '.tmp';
    writeFileSync(tmp, JSON.stringify(obj));
    renameSync(tmp, file);
  }
  // 把会话写成 session-board 窗口认的文件协议（WriterSnapshot v2 + PeerSnapshot v2）
  function writeSbData(list) {
    const now = Date.now();
    mkdirSync(SB_SNAP_DIR, { recursive: true }); mkdirSync(SB_PEER_DIR, { recursive: true });
    const stars = readStars();
    const src = prefs.onlyFollowed ? (list || []).filter((s) => stars.get(s.id) === true) : (list || []);
    const rows = src.map((s) => ({ id: s.id, title: s.title || s.workspace || '未命名会话', project: s.workspace || '', isRunning: s.status === 'running', mark: markOf(s.status), lastActivityAt: s.lastActivity || s.updatedAt || 0, link: null, starred: stars.get(s.id) === true }));
    tryAtomicWrite(join(SB_SNAP_DIR, 'dsh.json'), { version: 2, requestedAt: now, writtenAt: now, checkedAt: now, error: null, rows });
    const byId = new Map((list || []).map((s) => [s.id, s]));
    const seen = new Set();
    for (const r of rows) {
      const fn = identityKey(r.id) + '.json'; seen.add(fn);
      const s = byId.get(r.id) || {};
      tryAtomicWrite(join(SB_PEER_DIR, fn), { version: 2, id: r.id, at: now, running: r.isRunning, turnId: null, activity: s.detail || '', answer: '' });
    }
    try { for (const f of readdirSync(SB_PEER_DIR)) { if (f.endsWith('.json') && !seen.has(f)) { try { unlinkSync(join(SB_PEER_DIR, f)); } catch { } } } } catch { }
  }

  // 读取窗口写下的关注（stars/*.json：{version,id,starred}）
  function readStars() {
    const map = new Map();
    try {
      const dir = join(SB_DATA, 'stars');
      if (existsSync(dir)) {
        for (const f of readdirSync(dir)) {
          if (!f.endsWith('.json')) continue;
          try { const o = JSON.parse(readFileSync(join(dir, f), 'utf8')); if (o && o.id) map.set(String(o.id), !!o.starred); } catch { }
        }
      }
    } catch { }
    return map;
  }

  // 窗口点击条目 → 写 activate-request.json；Host 轮询它来打开对应会话
  function pollActivateRequest() {
    try {
      if (!existsSync(ACTIVATE_REQ)) return;
      const raw = readFileSync(ACTIVATE_REQ, 'utf8');
      try { unlinkSync(ACTIVATE_REQ); } catch { }
      let id = ''; try { id = String((JSON.parse(raw) || {}).id || ''); } catch { }
      if (!id) return;
      pendingActivation = { id, at: Date.now() };
      // 点开一个“已完成未读”的会话 → 视为已读（清 unread）
      const s = sessions.get(id);
      if (s && s.status === 'done') { s.status = 'idle'; s.updatedAt = Date.now(); }
      focusMain();
      log('activate request ' + id);
      publish();
    } catch (e) { log('pollActivate ' + e.message); }
  }

  // 从会话列表与持久投影缓存刷新到内存：只读 header，不读完整日志，并防重入。
  let seeding = false;
  async function seed() {
    if (seeding) return;
    seeding = true;
    try {
      await seedOnce();
    } catch (e) {
      log('seed ' + e.message);
    } finally {
      seeding = false;
    }
  }

  async function seedOnce() {
    const q = getQuery();
    if (!q || typeof q.listSessions !== 'function') return;
    const reg = getRegistry();
    const orderMap = new Map();
    const wsMap = new Map();
    let archived = new Set();
    try {
      if (reg) {
        if (Array.isArray(reg.archivedSessionIds)) archived = new Set(reg.archivedSessionIds);
        if (typeof reg.list === 'function') {
          const wss = reg.list() || [];
          let k = 0;
          for (const w of wss) {
            const ids = w.sessionIds || w.sessions || [];
            for (const sid of ids) {
              if (!orderMap.has(sid)) { orderMap.set(sid, k++); wsMap.set(sid, w.name || w.title || w.id || ''); }
            }
          }
        }
      }
    } catch (e) { log('registry ' + e.message); }

    try {
      const list = await q.listSessions();
      if (!Array.isArray(list)) return;
      const projections = getProjections();
      const agents = getAgents();
      for (const it of list) {
        const h = (it && it.header) || {};
        const id = h.id || h.sessionId;
        if (!id) continue;
        if (String(id).startsWith('mnemon-review-owner')) continue;
        if (archived.has(id)) continue;
        if (BLANK.has(id)) continue;
        const summary = cachedSummary(projections, h);
        if (summary.blank === true) { BLANK.add(id); sessions.delete(id); continue; }
        if (orderMap.size > 0 && !orderMap.has(id)) continue; // 只在“侧栏现存会话”里
        let cur = sessions.get(id);
        if (!cur) {
          cur = { id, title: '', detail: '', status: 'idle', since: Date.now(), updatedAt: Date.now(), lastActivity: 0, order: orderMap.has(id) ? orderMap.get(id) : 9999, workspace: wsMap.get(id) || '', origin: h.origin || '' };
          sessions.set(id, cur);
        } else {
          if (orderMap.has(id)) cur.order = orderMap.get(id);
          if (wsMap.get(id)) cur.workspace = wsMap.get(id);
          if (!cur.origin) cur.origin = h.origin || '';
        }
        if (!cur.title && summary.title) cur.title = summary.title;
        if (!cur.title && (h.title || h.name)) cur.title = h.title || h.name;
        if (summary.lastPromptAt !== undefined) {
          if (summary.lastPromptAt > (cur.lastActivity || 0)) cur.lastActivity = summary.lastPromptAt;
          if (summary.lastPromptAt > cur.updatedAt) cur.updatedAt = summary.lastPromptAt;
        }
        const agent = agents && typeof agents.get === 'function' ? agents.get(id) : undefined;
        if (agent && agent.status === 'running' && cur.status === 'idle') cur.status = 'running';
      }
      // 对账：已归档、或已不在侧栏(且非活跃)的会话，从内存移除
      for (const [sid, s] of [...sessions.entries()]) {
        if (archived.has(sid)) { sessions.delete(sid); continue; }
        if (orderMap.size > 0 && !orderMap.has(sid)) sessions.delete(sid);
      }
      publish();
    } catch (e) { log('seed ' + e.message); }
  }

  const onSessionEvent = (session, event) => {
    try {
      const id = session?.id || session?.header?.id;
      if (!id) return;
      const origin = session?.header?.origin || '';
      const cur = sessions.get(id) || { id, title: session?.header?.title || '', detail: '', status: 'idle', since: Date.now(), updatedAt: Date.now(), lastActivity: 0, order: 9999, workspace: '', origin };
      cur.origin = origin || cur.origin;
      cur.lastActivity = Date.now();
      const type = event?.type;
      const d = event?.data || {};
      if (type === 'session/title') { if (d.title) cur.title = String(d.title); }
      else if (type === 'turn/start') { cur.status = 'running'; cur.detail = ''; }
      else if (type === 'tool/call') { cur.detail = d.title || d.name || d.toolName || '工具调用'; if (cur.status !== 'attention') cur.status = 'running'; }
      else if (type === 'approval/asked') { cur.detail = '需要批准：' + (d.reason || d.toolName || '工具调用'); cur.status = 'attention'; }
      else if (type === 'approval/decided') { if (cur.status === 'attention') cur.status = 'running'; cur.detail = ''; }
      else if (type === 'turn/end') {
        const r = d.reason;
        const kind = typeof r === 'string' ? r : (r && typeof r === 'object' && typeof r.kind === 'string' ? r.kind : '');
        cur.status = (kind === '' || kind === 'completed') ? 'done'
          : (kind === 'aborted' || kind === 'interrupted' || kind === 'forked') ? 'stopped'
            : 'error';
        cur.detail = '';
      }
      sessions.set(id, cur);
      publish();
    } catch (e) { log('session/event ' + e.message); }
  };

  const sub = (name, cb) => { try { const off = ctx.on(name, cb, { global: true }); if (typeof off === 'function') offs.push(off); } catch (e) { log('on ' + name + ' ' + e.message); } };
  sub('session/event', onSessionEvent);
  sub('agent/status', ({ agent, status } = {}) => {
    const id = agent?.session?.id; if (!id) return;
    const cur = sessions.get(id);
    if (status === 'running') touch(id, { status: 'running' });
    else if (status === 'idle') {
      // 不要把“完成/出错/等你”覆盖成空闲：done 要留到用户查看或该会话再次运行
      if (!cur || cur.status === 'running' || cur.status === 'idle') touch(id, { status: 'idle' });
    }
    publish();
  });
  sub('agent/error', ({ agent } = {}) => { const id = agent?.session?.id; if (id) { touch(id, { status: 'error' }); publish(); } });
  sub('agent/disposed', ({ agent } = {}) => { const id = agent?.session?.id; if (id) { sessions.delete(id); publish(); } });

  function focusMain() {
    try { if (process.platform !== 'win32') return; execFile('powershell', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', FOCUS_PS, '-ProcessId', String(process.ppid)], () => { }); }
    catch (e) { log('focus ' + e.message); }
  }

  function readWindowJson() { try { const p = join(SB_DATA, 'window.json'); if (existsSync(p)) return JSON.parse(readFileSync(p, 'utf8')) || {}; } catch { } return {}; }
  function saveSettings(o) {
    try {
      const data = {};
      if ('maxAgeHours' in o) data.maxAgeHours = Number(o.maxAgeHours);
      if ('maxRows' in o) data.maxRows = Number(o.maxRows);
      if ('sound' in o) data.sound = String(o.sound);
      if ('onlyFollowed' in o) data.onlyFollowed = !!o.onlyFollowed;
      if ('enabled' in o) data.enabled = !!o.enabled;
      if (Object.keys(data).length) writeFileSync(SETTINGS_FILE, JSON.stringify(data));
      applyStoredSettings();
    } catch (e) { log('saveSettings ' + e.message); }
    let restart = false;
    try {
      const p = join(SB_DATA, 'window.json'); const w = readWindowJson(); let changed = false;
      if (typeof o.mode === 'string' && (o.mode === 'island' || o.mode === 'full') && w.mode !== o.mode) { w.mode = o.mode; changed = true; }
      if (typeof o.islandDock === 'string') { const v = o.islandDock; if (v !== (w.islandDock || '')) { if (v) w.islandDock = v; else delete w.islandDock; changed = true; } }
      if (changed) { mkdirSync(SB_DATA, { recursive: true }); writeFileSync(p, JSON.stringify(w)); restart = true; }
    } catch (e) { log('saveWindow ' + e.message); }
    publish();
    if (restart) { try { if (child && child.exitCode === null) child.kill(); } catch { } child = null; winBackoff = 0; }
    // 启用/停用：关掉就结束窗口且不再拉起；打开就恢复
    if (prefs.enabled === false) { try { if (child && child.exitCode === null) child.kill(); } catch { } child = null; }
    else { try { winBackoff = 0; ensureWindow(); } catch { } }
  }

  try {
    ctx.inject(['webServer'], (webCtx) => {
      const reg = (path, handler) => { try { webCtx.effect(() => webCtx.webServer.register({ kind: 'exact', path, handler })); } catch (e) { log('route ' + path + ' ' + e.message); } };
      reg('/dsh-session-board/state', (req, res) => { const s = snapshot(); sendJson(res, 200, { ok: true, settings: s.settings, sessions: s.sessions }); });
      reg('/dsh-session-board/activate', async (req, res) => {
        const method = String((req && req.method) || 'GET').toUpperCase();
        if (method === 'POST') {
          const body = await readBody(req);
          let id = ''; try { id = String((JSON.parse(body) || {}).id || ''); } catch { }
          if (!id) { sendJson(res, 400, { ok: false, reason: 'no-id' }); return; }
          pendingActivation = { id, at: Date.now() }; focusMain(); sendJson(res, 200, { ok: true }); return;
        }
        const p = pendingActivation; pendingActivation = null; sendJson(res, 200, p ? { id: p.id } : { id: null });
      });
      reg('/dsh-session-board/settings', async (req, res) => {
        const method = String((req && req.method) || 'GET').toUpperCase();
        if (method === 'GET') { const w = readWindowJson(); sendJson(res, 200, { enabled: prefs.enabled !== false, maxAgeHours: prefs.maxAgeHours, maxRows: prefs.maxRows, sound: prefs.sound, onlyFollowed: !!prefs.onlyFollowed, mode: w.mode === 'full' ? 'full' : 'island', islandDock: w.islandDock || '' }); return; }
        const body = await readBody(req); let o = {}; try { o = JSON.parse(body) || {}; } catch { }
        saveSettings(o); sendJson(res, 200, { ok: true });
      });
    });
  } catch (e) { log('inject webServer ' + e.message); }

  function ensureHelper() {
    try {
      if (Date.now() < spawnBackoffUntil) return;
      if (!existsSync(HELPER_EXE)) {
        mkdirSync(RUNTIME_DIR, { recursive: true });
        const args = ['/nologo', '/target:winexe', '/out:' + HELPER_EXE, ...REFS.map((r) => '/r:' + r), HELPER_SRC];
        const p = spawn(CSC, args, { windowsHide: true, stdio: 'ignore' });
        p.on('error', (e) => log('csc ' + e.message)); p.on('exit', (c) => log('csc exit ' + c));
        lastSpawnAt = Date.now(); spawnBackoffUntil = Date.now() + 5000; return;
      }
      if (child && child.exitCode === null) return;
      const env = { ...process.env }; delete env.ELECTRON_RUN_AS_NODE;
      child = spawn(HELPER_EXE, [], { detached: true, windowsHide: true, stdio: 'ignore', env });
      child.on('error', (e) => { log('spawn helper ' + e.message); child = null; });
      child.on('exit', (c) => { log('helper exit ' + c); child = null; if (Date.now() - lastSpawnAt < 5000) spawnBackoffUntil = Date.now() + 60000; });
      child.unref(); lastSpawnAt = Date.now();
    } catch (e) { log('ensureHelper ' + e.message); }
  }

  // 编译并启动 session-board 窗口（.NET Framework + WinMetadata）；失败则回退自研 helper
  function ensureWindow() {
    try {
      if (process.platform !== 'win32') return;
      if (prefs.enabled === false) { try { if (child && child.exitCode === null) child.kill(); } catch { } child = null; return; }
      if (child && child.exitCode === null) return;
      if (Date.now() < winBackoff) return;
      if (!existsSync(WINDOW_EXE)) {
        mkdirSync(RUNTIME_DIR, { recursive: true });
        const args = ['/nologo', '/target:winexe', '/optimize+', '/utf8output', '/codepage:65001', '/out:' + WINDOW_EXE, '/win32manifest:' + join(WINDOW_SRC_DIR, 'app.manifest'), ...WIN_REFS.map((r) => '/r:' + r), ...WINDOW_FILES.map((f) => join(WINDOW_SRC_DIR, f))];
        const p = spawn(CSC, args, { windowsHide: true, stdio: 'ignore' });
        winLast = Date.now(); winBackoff = Date.now() + 8000;
        p.on('error', (e) => log('win csc ' + e.message));
        p.on('exit', (c) => { log('win csc exit ' + c); if (c !== 0 || !existsSync(WINDOW_EXE)) { log('window build failed -> fallback self helper'); winBackoff = Date.now() + 30000; ensureHelper(); } });
        return;
      }
      mkdirSync(SB_DATA, { recursive: true });
      const env = { ...process.env }; delete env.ELECTRON_RUN_AS_NODE;
      child = spawn(WINDOW_EXE, ['--data', SB_DATA], { detached: true, windowsHide: true, stdio: 'ignore', env });
      child.on('error', (e) => { log('spawn window ' + e.message); child = null; });
      child.on('exit', (c) => { log('window exit ' + c); child = null; if (Date.now() - winLast < 5000) winBackoff = Date.now() + 60000; });
      child.unref(); winLast = Date.now();
    } catch (e) { log('ensureWindow ' + e.message); }
  }

  try { ctx.on('loader/volatile-update', () => { try { prefs = readPrefs(config); publish(); } catch (e) { log('volatile ' + e.message); } }, { global: true }); } catch { }

  mkdirSync(DATA_DIR, { recursive: true });
  mkdirSync(SB_SNAP_DIR, { recursive: true });
  mkdirSync(SB_PEER_DIR, { recursive: true });
  // 首次安装：默认浮窗形态（island）；窗口读到后自己记住，不再覆盖
  try { const wf = join(SB_DATA, 'window.json'); if (!existsSync(wf)) writeFileSync(wf, JSON.stringify({ mode: 'island' })); } catch { }
  publish();
  void seed();
  ensureWindow();
  publishTimer = setInterval(() => { publish(); ensureWindow(); pollActivateRequest(); }, 10000);
  seedTimer = setInterval(() => { void seed(); }, 10000);

  ctx.effect(() => () => {
    try { clearInterval(publishTimer); } catch { }
    try { clearInterval(seedTimer); } catch { }
    for (const off of offs) { try { off(); } catch { } }
    try { if (child && child.exitCode === null) child.kill(); } catch { }
  }, 'dsh-session-board cleanup');
}
